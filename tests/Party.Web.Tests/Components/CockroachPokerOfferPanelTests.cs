using AngleSharp.Dom;
using Bunit;
using Party.CockroachPoker;
using Party.Web.Components.Game;
using Party.Web.Services;

namespace Party.Web.Tests.Components;

/// <summary>
/// The leader's composer. Two things are being pinned here and they pull in opposite directions:
/// the room must never see a half-made offer, and the player must never be able to send an
/// incomplete one. Both fall out of the same design — three fields on this component and a single
/// call to <c>Act</c> at the end — so the tests that matter most are the one that counts the
/// change notifications while a card is being chosen and the one that counts the calls when the
/// button is finally pressed.
/// </summary>
public class CockroachPokerOfferPanelTests
{
    private static readonly Guid Alice = Guid.Parse("00000000-0000-0000-0000-000000000001");
    private static readonly Guid Bob = Guid.Parse("00000000-0000-0000-0000-000000000002");
    private static readonly Guid Carol = Guid.Parse("00000000-0000-0000-0000-000000000003");

    /// <summary>A Random that always takes the first option, so Alice always deals herself the lead.</summary>
    private sealed class FirstChoice : Random
    {
        public override int Next(int maxValue) => 0;
    }

    /// <summary>Twelve cards, all toads except the ones a test actually cares about.</summary>
    private static Creature[] Deck(params (int Index, Creature Face)[] named)
    {
        var faces = Enumerable.Repeat(Creature.Toad, 12).ToArray();
        foreach (var (index, face) in named)
        {
            faces[index] = face;
        }

        return faces;
    }

    /// <summary>
    /// Three seats and a deck written out card by card. The room deals one at a time from the
    /// leader, so Alice holds ids 0, 3, 6, 9, Bob holds 1, 4, 7, 10 and Carol holds the rest —
    /// which is how the script below knows whose hand each id is in.
    /// </summary>
    private static CockroachPokerRoom Started(Creature[] faces)
    {
        IReadOnlyList<Card> deck = [.. faces.Select((c, i) => new Card(i, c, (Colour)(i % 8)))];
        var room = new CockroachPokerRoom("TEST", _ => deck, new FirstChoice());
        foreach (var (id, name) in new[] { (Alice, "Alice"), (Bob, "Bob"), (Carol, "Carol") })
        {
            room.Join(id, name);
            room.PlayerConnected(id);
        }

        room.StartGame(Alice);
        return room;
    }

    /// <summary>
    /// A room where Alice is on the clock and Bob is one rat from losing — the position the danger
    /// counts on the target buttons exist for.
    /// </summary>
    /// <remarks>
    /// Bob gets there the way a real player does. Alice lies to him once and he believes it, which
    /// makes him leader; then he lies about his own cards twice and Alice doubts him twice, and a
    /// correct call sends the card back to whoever handed it over. Finally he tells the truth and
    /// Alice doubts that, so the card lands on her and the lead comes back with it.
    /// </remarks>
    private static CockroachPokerRoom Cornered()
    {
        var room = Started(Deck(
            (0, Creature.Rat), (1, Creature.Rat), (4, Creature.Rat),
            (3, Creature.Spider), (9, Creature.Fly)));

        room.Offer(Alice, 0, Bob, Creature.Bat);
        room.Call(Bob, believed: true);        // wrong, so Bob keeps the rat and leads

        foreach (var id in new[] { 1, 4 })
        {
            room.Offer(Bob, id, Alice, Creature.Bat);
            room.Call(Alice, believed: false); // right, so it goes back to Bob — two more rats
        }

        room.Offer(Bob, 7, Alice, Creature.Toad);
        room.Call(Alice, believed: false);     // wrong about the truth, so Alice takes it and leads
        return room;
    }

    private static CockroachPokerView ViewFor(CockroachPokerRoom room) =>
        CockroachPokerView.Build(room, Alice);

    private static IRenderedComponent<CockroachPokerOfferPanel> Render(
        BunitContext ctx, CockroachPokerRoom room, Action<Action<CockroachPokerRoom>> act) =>
        ctx.Render<CockroachPokerOfferPanel>(p => p
            .Add(x => x.View, ViewFor(room))
            .Add(x => x.Act, act));

    private static IElement Send(IRenderedComponent<CockroachPokerOfferPanel> panel) =>
        panel.Find("button.btn.primary");

    private static IElement Target(IRenderedComponent<CockroachPokerOfferPanel> panel, string name) =>
        panel.FindAll(".cptarget").Single(b => b.QuerySelector(".player-name")!.TextContent == name);

    private static IElement Claim(IRenderedComponent<CockroachPokerOfferPanel> panel, Creature creature) =>
        panel.FindAll(".cpclaim").Single(b => b.TextContent.Contains(Creatures.Title(creature)));

    /// <summary>An element's text with the markup's own indentation collapsed away.</summary>
    private static string Flat(IElement element) =>
        string.Join(' ', element.TextContent.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

    [Test]
    public async Task Nothing_can_be_sent_until_all_three_choices_are_made()
    {
        using var ctx = new BunitContext();
        var panel = Render(ctx, Cornered(), _ => { });

        await Assert.That(Send(panel).HasAttribute("disabled")).IsTrue();

        panel.FindAll(".cphand .cpcard")[0].Click();
        await Assert.That(Send(panel).HasAttribute("disabled")).IsTrue();

        Target(panel, "Carol").Click();
        await Assert.That(Send(panel).HasAttribute("disabled")).IsTrue();

        Claim(panel, Creature.Rat).Click();
        await Assert.That(Send(panel).HasAttribute("disabled")).IsFalse();
    }

    [Test]
    public async Task A_target_alone_is_not_an_offer()
    {
        // The three rows are independent and can be revisited in any order, so "all three" has to
        // mean all three and not "the last one clicked".
        using var ctx = new BunitContext();
        var panel = Render(ctx, Cornered(), _ => { });

        Target(panel, "Bob").Click();
        Claim(panel, Creature.Fly).Click();

        await Assert.That(Send(panel).HasAttribute("disabled")).IsTrue();
    }

    [Test]
    public async Task Choosing_a_card_tells_the_room_nothing()
    {
        // The point of the whole component. Selection lives in three fields here, so composing an
        // offer raises no Changed and re-renders nobody else's screen — a half-made offer held in
        // room state would be observable, and the pause between picking a card and naming it is
        // itself a tell.
        using var ctx = new BunitContext();
        var room = Cornered();
        var handle = new RoomHandle<CockroachPokerRoom>("TEST", GameType.CockroachPoker, room);
        var changed = 0;
        handle.Changed += () => changed++;

        var panel = Render(ctx, room, action => handle.Mutate(action));
        panel.FindAll(".cphand .cpcard")[0].Click();
        Target(panel, "Bob").Click();
        Claim(panel, Creature.Rat).Click();

        await Assert.That(changed).IsEqualTo(0);
        await Assert.That(room.Phase).IsEqualTo(CockroachPokerPhase.Offering);
        await Assert.That(room.CardInFlight).IsFalse();

        // And the clicks did land, so the three assertions above are about a fully composed offer
        // rather than about a screen nobody touched.
        await Assert.That(Send(panel).HasAttribute("disabled")).IsFalse();
    }

    [Test]
    public async Task The_composed_offer_reaches_the_room_once_and_whole()
    {
        using var ctx = new BunitContext();
        var room = Cornered();
        var handle = new RoomHandle<CockroachPokerRoom>("TEST", GameType.CockroachPoker, room);
        var changed = 0;
        handle.Changed += () => changed++;

        var panel = Render(ctx, room, action => handle.Mutate(action));

        // Alice's hand reads fly, spider, toad — sorted by creature, as the view leaves it.
        panel.FindAll(".cphand .cpcard")[1].Click();
        Target(panel, "Carol").Click();
        Claim(panel, Creature.Rat).Click();
        Send(panel).Click();

        await Assert.That(changed).IsEqualTo(1);
        await Assert.That(room.Phase).IsEqualTo(CockroachPokerPhase.Responding);
        await Assert.That(room.Pass!.ClaimantId).IsEqualTo(Alice);
        await Assert.That(room.Pass!.HolderId).IsEqualTo(Carol);
        await Assert.That(room.Pass!.Claim).IsEqualTo(Creature.Rat);

        // The spider left her hand, and only the spider.
        await Assert.That(room.HandCount(Alice)).IsEqualTo(2);
        await Assert.That(room.SecretsFor(Alice).Hand.Select(c => c.Creature).Order().ToList())
            .IsEquivalentTo(new[] { Creature.Fly, Creature.Toad });
    }

    [Test]
    public async Task The_preview_reads_back_the_target_and_the_claim()
    {
        using var ctx = new BunitContext();
        var panel = Render(ctx, Cornered(), _ => { });

        await Assert.That(panel.Find(".cppreview").TextContent).IsEqualTo("Pick a card from your hand.");

        panel.FindAll(".cphand .cpcard")[0].Click();
        Target(panel, "Bob").Click();
        Claim(panel, Creature.StinkBug).Click();

        await Assert.That(panel.Find(".cppreview").TextContent).IsEqualTo("Tell Bob this is a stink bug.");
    }

    [Test]
    public async Task The_preview_never_says_whether_the_claim_is_true()
    {
        // Alice's second card really is a spider, and calling it a spider must read exactly like
        // calling it anything else: this is the one screen where telling the truth and lying have
        // to look identical.
        using var ctx = new BunitContext();
        var panel = Render(ctx, Cornered(), _ => { });

        panel.FindAll(".cphand .cpcard")[1].Click();
        Target(panel, "Bob").Click();
        Claim(panel, Creature.Spider).Click();
        var truth = panel.Find(".cppreview").TextContent;

        Claim(panel, Creature.Toad).Click();
        var lie = panel.Find(".cppreview").TextContent;

        await Assert.That(truth).IsEqualTo("Tell Bob this is a spider.");
        await Assert.That(lie).IsEqualTo("Tell Bob this is a toad.");
    }

    [Test]
    public async Task Target_buttons_carry_the_danger_they_are_in()
    {
        // Choosing whom to lie to is the game, and the piles are face up anyway — so the fact that
        // decides it is on the button rather than something to count off the table under a clock.
        using var ctx = new BunitContext();
        var panel = Render(ctx, Cornered(), _ => { });

        var bob = Target(panel, "Bob");
        await Assert.That(bob.ClassList).Contains("danger");
        await Assert.That(Flat(bob.QuerySelector(".badge.bad")!)).IsEqualTo("⚠ 3 rats");

        // Carol has taken nothing, so there is no count to carry and no warning to give.
        var carol = Target(panel, "Carol");
        await Assert.That(carol.ClassList).DoesNotContain("danger");
        await Assert.That(carol.QuerySelector(".badge")).IsNull();
    }

    [Test]
    public async Task Everyone_but_the_leader_is_a_target()
    {
        using var ctx = new BunitContext();
        var panel = Render(ctx, Cornered(), _ => { });

        await Assert.That(string.Join(", ", panel.FindAll(".cptarget")
            .Select(b => b.QuerySelector(".player-name")!.TextContent))).IsEqualTo("Bob, Carol");
    }

    [Test]
    public async Task All_eight_creatures_are_offered_in_their_fixed_order()
    {
        // A row that re-sorted itself would be a tempo tell: the hunt for a button is audible over
        // a shared call, and the truth must never be the easiest one to find.
        using var ctx = new BunitContext();
        var panel = Render(ctx, Cornered(), _ => { });

        await Assert.That(panel.FindAll(".cpclaim").Count).IsEqualTo(8);
        await Assert.That(string.Join(" · ", panel.FindAll(".cpclaim").Select(Flat)))
            .IsEqualTo(string.Join(" · ", Creatures.All.Select(
                c => $"{CockroachPokerCard.Glyph(c)} {Creatures.Title(c)}")));
    }

    [Test]
    public async Task A_picked_card_is_the_only_one_marked()
    {
        using var ctx = new BunitContext();
        var panel = Render(ctx, Cornered(), _ => { });

        panel.FindAll(".cphand .cpcard")[1].Click();

        var marked = panel.FindAll(".cphand .cpcard").Where(c => c.ClassList.Contains("sel")).ToList();
        await Assert.That(marked).Count().IsEqualTo(1);
        await Assert.That(marked[0].TextContent).Contains("Spider");
    }
}
