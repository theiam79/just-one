using System.Text.RegularExpressions;
using Bunit;
using Party.CockroachPoker;
using Party.Web.Components.Game;
using Party.Web.Services;

namespace Party.Web.Tests.Components;

/// <summary>
/// The holder's screen, and the only test file in this app whose subject is an absence.
/// </summary>
/// <remarks>
/// The panel is handed the whole view, and the view legitimately carries a secret for some
/// viewers (<c>MyPeek</c>) — just never for this one. So the interesting assertions here are not
/// "it says the right thing" but "there is nothing in the DOM that a person with the page source
/// open could use". A leak does not have to be visible to be a leak: a <c>title=</c>, a class
/// name, an attribute order, a stray glyph in an <c>aria-hidden</c> span are all perfectly
/// readable to anybody who wants to win badly enough. Hence full-markup comparison rather than
/// <c>TextContent</c>.
/// <para>
/// And hence one world per creature rather than two. A leak does not have to be uniform: a single
/// line that reads differently, or is titled differently, for a single creature is a perfect read
/// on that creature, and a two-world differential sails straight past it.
/// </para>
/// </remarks>
public class CockroachPokerRespondPanelTests
{
    private static readonly Guid Alice = Guid.Parse("00000000-0000-0000-0000-000000000001");
    private static readonly Guid Bob = Guid.Parse("00000000-0000-0000-0000-000000000002");
    private static readonly Guid Carol = Guid.Parse("00000000-0000-0000-0000-000000000003");

    private static readonly (Guid Id, string Name)[] Seats = [(Alice, "Alice"), (Bob, "Bob"), (Carol, "Carol")];

    /// <summary>A Random that always takes the first option, so Alice always leads.</summary>
    private sealed class FirstChoice : Random
    {
        public override int Next(int maxValue) => 0;
    }

    /// <summary>
    /// Three seats and twelve cards written out by hand. The room deals one at a time from the
    /// leader, so seat <c>s</c> holds deck positions <c>s, s+3, s+6, s+9</c> — which is how the
    /// tests below know that card 0 is the one Alice slides across the table.
    /// </summary>
    private static CockroachPokerRoom Room(params Creature[] faces)
    {
        IReadOnlyList<Card> deck = [.. faces.Select((c, i) => new Card(i, c, (Colour)(i % 8)))];
        var room = new CockroachPokerRoom("TEST", _ => deck, new FirstChoice());
        foreach (var (id, name) in Seats)
        {
            room.Join(id, name);
            room.PlayerConnected(id);
        }

        room.StartGame(Alice);
        return room;
    }

    /// <summary>
    /// Eight games that differ by exactly one bit: the creature on the card Alice is about to
    /// offer. Same ids, same colours, same seats, same everything else.
    /// </summary>
    private static CockroachPokerRoom World(Creature hidden) =>
        Room(hidden, Creature.Toad, Creature.Toad, Creature.Toad, Creature.Toad, Creature.Toad,
            Creature.Toad, Creature.Toad, Creature.Toad, Creature.Toad, Creature.Toad, Creature.Toad);

    /// <summary>Alice offers card 0 to Bob. Bob may still pass it to Carol.</summary>
    private static CockroachPokerRoom Offered(Creature hidden, Creature claim)
    {
        var room = World(hidden);
        room.Offer(Alice, 0, Bob, claim);
        return room;
    }

    /// <summary>
    /// Alice offers, Bob looks and hands it to Carol — who is the last pair of hands on the table
    /// and so has no Pass button coming.
    /// </summary>
    private static CockroachPokerRoom Cornered(Creature hidden, Creature claim)
    {
        var room = Offered(hidden, Creature.Fly);
        room.PassItOn(Bob, peek: true);
        room.HandOn(Bob, Carol, claim);
        return room;
    }

    private static IRenderedComponent<CockroachPokerRespondPanel> Render(
        BunitContext ctx, CockroachPokerRoom room, Guid viewer, Action<Action<CockroachPokerRoom>>? act = null) =>
        ctx.Render<CockroachPokerRespondPanel>(p => p
            .Add(x => x.View, CockroachPokerView.Build(room, viewer))
            .Add(x => x.Act, act ?? (_ => { })));

    /// <summary>Blazor's per-render event-handler ids, which are plumbing rather than content.</summary>
    private const string HandlerId = @"blazor:(\w+)=""\d+""";

    /// <summary>
    /// One viewer's whole screen, attributes included, with Blazor's event-handler ids blanked.
    /// </summary>
    /// <remarks>
    /// Those ids count up across every render a <see cref="BunitContext"/> performs, so eight
    /// renders in one context differ by construction and a raw comparison would fail for a reason
    /// that has nothing to do with the cards. The attribute <em>names</em> are kept, so a handler
    /// that appeared or vanished between two worlds — which really would be a tell — still shows.
    /// </remarks>
    private static string Screen(BunitContext ctx, CockroachPokerRoom room, Guid viewer) =>
        Regex.Replace(Render(ctx, room, viewer).Markup, HandlerId, @"blazor:$1=""#""");

    // ---- the leak tests ----

    /// <summary>
    /// Every creature word, matched whole rather than as a substring so that a class or a player
    /// name cannot raise a false alarm, plus the eight glyphs — which are what a leak through an
    /// <c>aria-hidden</c> span would look like.
    /// </summary>
    private static IReadOnlyList<Creature> CreaturesNamedIn(string markup) =>
    [
        .. Creatures.All.Where(c =>
            markup.Contains(CockroachPokerCard.Glyph(c), StringComparison.Ordinal)
            || Regex.IsMatch(markup, $@"\b{Regex.Escape(Creatures.Name(c))}\b", RegexOptions.IgnoreCase)),
    ];

    [Test]
    [Arguments(Creature.Fly)]
    [Arguments(Creature.Scorpion)]
    [Arguments(Creature.StinkBug)]
    public async Task The_holder_is_shown_the_same_screen_in_all_eight_worlds(Creature claim)
    {
        using var ctx = new BunitContext();

        // The full markup, attributes included. TextContent would miss a title= — and a title= is
        // the single most likely place for a well-meaning edit to put the answer, because it feels
        // like a tooltip rather than like the DOM.
        var screens = Creatures.All
            .Select(hidden => Screen(ctx, Offered(hidden, claim), Bob))
            .ToList();

        await Assert.That(screens.Distinct().Count()).IsEqualTo(1);

        // The guard, so this is agreement about eight worlds and not about eight identical games:
        // Alice offered the card, so her view really does carry a different creature in each one.
        var offerer = Creatures.All
            .Select(hidden => CockroachPokerView.Build(Offered(hidden, claim), Alice).MyPeek)
            .ToList();

        await Assert.That(offerer.Distinct().Count()).IsEqualTo(Creatures.All.Count);
    }

    [Test]
    [Arguments(Creature.Fly)]
    [Arguments(Creature.Rat)]
    public async Task The_screen_names_the_claim_and_no_other_creature(Creature claim)
    {
        using var ctx = new BunitContext();

        foreach (var hidden in Creatures.All)
        {
            var markup = Render(ctx, Offered(hidden, claim), Bob).Markup;

            // Exactly one creature is on this screen and it is the one somebody said out loud.
            // Asserting the claim is present as well as that the rest are absent, because a panel
            // that rendered nothing at all would otherwise pass this test perfectly.
            await Assert.That(CreaturesNamedIn(markup)).IsEquivalentTo(new[] { claim });
        }
    }

    [Test]
    public async Task A_cornered_holder_is_told_only_the_claim_that_reached_them()
    {
        // The chain is two links long here, so the panel has a second creature within reach — the
        // claim Alice made to Bob. It is the current claim the holder is judging, and only that.
        using var ctx = new BunitContext();

        foreach (var hidden in Creatures.All)
        {
            var markup = Render(ctx, Cornered(hidden, Creature.Rat), Carol).Markup;

            await Assert.That(CreaturesNamedIn(markup)).IsEquivalentTo(new[] { Creature.Rat });
        }
    }

    [Test]
    public async Task A_cornered_holder_sees_the_same_screen_in_all_eight_worlds()
    {
        using var ctx = new BunitContext();

        var screens = Creatures.All
            .Select(hidden => Screen(ctx, Cornered(hidden, Creature.Rat), Carol))
            .ToList();

        await Assert.That(screens.Distinct().Count()).IsEqualTo(1);

        // The same guard, and a sharper one: Bob looked on his way past, so there is a client in
        // this room holding each of the eight answers while Carol's screen stays put.
        var peeker = Creatures.All
            .Select(hidden => CockroachPokerView.Build(Cornered(hidden, Creature.Rat), Bob).MyPeek)
            .ToList();

        await Assert.That(peeker.Distinct().Count()).IsEqualTo(Creatures.All.Count);
    }

    [Test]
    public async Task The_table_watching_the_holder_learns_nothing_either()
    {
        // Alice offered this card and knows exactly what it is: her view carries MyPeek. The panel
        // must not put that on her screen, because her screen is the one she streams.
        using var ctx = new BunitContext();

        foreach (var viewer in new[] { Alice, Carol })
        {
            var screens = Creatures.All
                .Select(hidden => Screen(ctx, Offered(hidden, Creature.Fly), viewer))
                .ToList();

            await Assert.That(screens.Distinct().Count()).IsEqualTo(1);
            await Assert.That(CreaturesNamedIn(screens[0])).IsEquivalentTo(new[] { Creature.Fly });
        }
    }

    // ---- what is on the screen ----

    [Test]
    public async Task The_two_calls_are_always_there()
    {
        using var ctx = new BunitContext();

        // Whether passing is on offer or not, the call is: it is the one move the holder always
        // has, and a screen that could show neither would be a dead end.
        foreach (var (room, holder) in new[]
                 {
                     (Offered(Creature.Bat, Creature.Fly), Bob),
                     (Cornered(Creature.Bat, Creature.Rat), Carol),
                 })
        {
            var panel = Render(ctx, room, holder);

            await Assert.That(panel.Find(".cpcall .btn.ok").TextContent.Trim()).IsEqualTo("It's true");
            await Assert.That(panel.Find(".cpcall .btn.bad").TextContent.Trim()).IsEqualTo("It's a lie");
        }
    }

    [Test]
    public async Task A_holder_who_may_pass_gets_both_ways_of_passing()
    {
        using var ctx = new BunitContext();
        var panel = Render(ctx, Offered(Creature.Bat, Creature.Fly), Bob);

        var secondary = panel.Find(".cpsecondary");
        await Assert.That(secondary.QuerySelectorAll("button")).Count().IsEqualTo(2);
        await Assert.That(secondary.TextContent).Contains("Pass it on");
        await Assert.That(secondary.TextContent).Contains("pass without looking");
    }

    [Test]
    public async Task A_cornered_holder_gets_the_sentence_instead_of_the_buttons()
    {
        // Said on the screen as well as in the feed, so nobody hunts for a button that was never
        // going to be there. Eligibility is arithmetic over the public chain, so this line can
        // never appear for a reason the table cannot work out for itself.
        using var ctx = new BunitContext();
        var panel = Render(ctx, Cornered(Creature.Bat, Creature.Rat), Carol);

        await Assert.That(panel.FindAll(".cpsecondary button")).IsEmpty();
        await Assert.That(panel.Find(".cpsecondary").TextContent)
            .Contains("Everyone's seen this one — you have to call it.");
    }

    [Test]
    public async Task Everyone_but_the_holder_gets_the_claim_and_no_decision()
    {
        using var ctx = new BunitContext();
        var panel = Render(ctx, Offered(Creature.Bat, Creature.Fly), Carol);

        await Assert.That(panel.Find(".cpflight h2").TextContent).IsEqualTo("Alice says this is a fly.");
        await Assert.That(panel.FindAll(".cpcall")).IsEmpty();
        await Assert.That(panel.FindAll(".cpsecondary")).IsEmpty();
        await Assert.That(panel.Find(".cpwait").TextContent)
            .IsEqualTo("Waiting for Bob to call it, or pass it on.");
    }

    [Test]
    public async Task No_card_reaches_this_panel_and_none_leaves_it()
    {
        // The back is a plain span, not CockroachPokerCard, and the distinction is the point: that
        // span cannot be handed a Card, so it cannot leak one.
        using var ctx = new BunitContext();
        var panel = Render(ctx, Offered(Creature.Bat, Creature.Fly), Bob);

        var back = panel.Find(".cpcard");
        await Assert.That(back.ClassList).Contains("back");
        await Assert.That(back.TextContent).IsEqualTo(string.Empty);
        await Assert.That(panel.FindAll(".cpcard")).Count().IsEqualTo(1);
        await Assert.That(panel.FindAll(".cppip")).IsEmpty();
    }

    // ---- and it does what it says ----

    [Test]
    [Arguments(true, "It's true")]
    [Arguments(false, "It's a lie")]
    public async Task Each_call_button_declares_what_it_says_on_it(bool believed, string label)
    {
        using var ctx = new BunitContext();
        var room = Offered(Creature.Bat, Creature.Fly);
        var moves = new List<Action<CockroachPokerRoom>>();

        Render(ctx, room, Bob, moves.Add)
            .FindAll(".cpcall button").Single(b => b.TextContent.Trim() == label).Click();

        // Held rather than run: Act takes the room lock and re-renders every circuit, so a test
        // that let it fire would be testing the harness. Run it by hand against the room instead.
        moves.Single()(room);

        await Assert.That(room.LastResolution!.Believed).IsEqualTo(believed);
        await Assert.That(room.LastResolution.CallerId).IsEqualTo(Bob);
    }
}
