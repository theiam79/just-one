using AngleSharp.Dom;
using Bunit;
using Party.CockroachPoker;
using Party.Web.Components.Game;
using Party.Web.Services;

namespace Party.Web.Tests.Components;

/// <summary>
/// The claim history, kept on screen for the whole round. It is the only evidence anybody has, and
/// every part of it was said out loud or watched across the table — who spoke, who they handed it
/// to, what they called it, and whether they had looked first. What they saw is not in it and
/// cannot be: a <see cref="ClaimLink"/> has no field for it.
/// </summary>
public class CockroachPokerChainTests
{
    private static readonly Guid Alice = Guid.Parse("00000000-0000-0000-0000-000000000001");
    private static readonly Guid Bob = Guid.Parse("00000000-0000-0000-0000-000000000002");
    private static readonly Guid Carol = Guid.Parse("00000000-0000-0000-0000-000000000003");
    private static readonly Guid Dave = Guid.Parse("00000000-0000-0000-0000-000000000004");

    private static readonly (Guid Id, string Name)[] Seats =
        [(Alice, "Alice"), (Bob, "Bob"), (Carol, "Carol"), (Dave, "Dave")];

    /// <summary>A Random that always takes the first option, so Alice always deals herself the lead.</summary>
    private sealed class FirstChoice : Random
    {
        public override int Next(int maxValue) => 0;
    }

    /// <summary>Four seats and twelve cards: Alice holds ids 0, 4, 8, Bob 1, 5, 9, and so on round.</summary>
    private static CockroachPokerRoom Started()
    {
        IReadOnlyList<Card> deck =
            [.. Enumerable.Range(0, 12).Select(i => new Card(i, Creature.Toad, (Colour)(i % 8)))];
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
    /// The three sights, one round: Alice puts a card in play out of her own hand, Bob looks before
    /// handing it on, and Carol hands it on without looking. Dave is left holding it.
    /// </summary>
    private static CockroachPokerRoom Chained()
    {
        var room = Started();
        room.Offer(Alice, 0, Bob, Creature.Fly);
        room.PassItOn(Bob, peek: true);
        room.HandOn(Bob, Carol, Creature.Fly);
        room.PassItOn(Carol, peek: false);
        room.HandOn(Carol, Dave, Creature.Rat);
        return room;
    }

    private static IRenderedComponent<CockroachPokerChain> Render(
        BunitContext ctx, CockroachPokerRoom room, Guid viewer) =>
        ctx.Render<CockroachPokerChain>(p => p.Add(x => x.View, CockroachPokerView.Build(room, viewer)));

    /// <summary>
    /// An element's text with the markup's own indentation collapsed away.
    /// </summary>
    /// <remarks>
    /// A link's pieces are spaced by the flex gap on <c>.cplink</c> rather than by whitespace, so
    /// the arrow and the sight mark arrive glued to the name they follow. That is what the DOM
    /// genuinely says, and asserting it is how a stray change to the separators gets noticed.
    /// </remarks>
    private static string Flat(IElement element) =>
        string.Join(' ', element.TextContent.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

    [Test]
    public async Task Every_hand_off_is_a_link_naming_who_said_what_to_whom()
    {
        using var ctx = new BunitContext();
        var links = Render(ctx, Chained(), Dave).FindAll(".cplink");

        await Assert.That(links).Count().IsEqualTo(3);
        await Assert.That(Flat(links[0])).IsEqualTo("Alice→ Bob “a fly”");
        await Assert.That(Flat(links[1])).IsEqualTo("Bob👁→ Carol “a fly”");
        await Assert.That(Flat(links[2])).IsEqualTo("Carol🚫👁→ Dave “a rat”");
    }

    [Test]
    public async Task The_chain_reads_in_the_order_it_happened()
    {
        using var ctx = new BunitContext();
        var chain = Render(ctx, Chained(), Alice).Find(".cpchain");

        await Assert.That(Flat(chain)).IsEqualTo(
            "Alice→ Bob “a fly”·Bob👁→ Carol “a fly”·Carol🚫👁→ Dave “a rat”");
    }

    [Test]
    public async Task A_peek_and_a_blind_pass_are_marked_differently()
    {
        using var ctx = new BunitContext();
        var links = Render(ctx, Chained(), Dave).FindAll(".cplink");

        await Assert.That(links[1].QuerySelector(".cpsight")!.TextContent).IsEqualTo("👁");
        await Assert.That(links[2].QuerySelector(".cpsight")!.TextContent).IsEqualTo("🚫👁");
    }

    [Test]
    public async Task The_card_coming_out_of_a_hand_carries_no_mark_at_all()
    {
        // "They knew" is not news about the first link — it is what the first link means.
        using var ctx = new BunitContext();
        var links = Render(ctx, Chained(), Dave).FindAll(".cplink");

        await Assert.That(links[0].QuerySelector(".cpsight")).IsNull();
    }

    [Test]
    public async Task Both_marks_say_what_they_mean_when_you_hover_them()
    {
        using var ctx = new BunitContext();
        var links = Render(ctx, Chained(), Dave).FindAll(".cplink");

        await Assert.That(links[1].QuerySelector(".cpsight")!.GetAttribute("title"))
            .IsEqualTo("Bob looked before passing it on");
        await Assert.That(links[2].QuerySelector(".cpsight")!.GetAttribute("title"))
            .IsEqualTo("Carol passed it on without looking");
    }

    [Test]
    public async Task A_single_claim_is_already_a_chain()
    {
        using var ctx = new BunitContext();
        var room = Started();
        room.Offer(Alice, 0, Bob, Creature.Scorpion);

        var links = Render(ctx, room, Bob).FindAll(".cplink");
        await Assert.That(links).Count().IsEqualTo(1);
        await Assert.That(Flat(links[0])).IsEqualTo("Alice→ Bob “a scorpion”");
    }

    [Test]
    public async Task Every_seat_reads_the_same_chain()
    {
        // It is the public record. A chain that differed by viewer would be a channel in itself,
        // whatever it said.
        using var ctx = new BunitContext();
        var room = Chained();
        var rendered = new[] { Alice, Bob, Carol, Dave }
            .Select(v => Render(ctx, room, v).Find(".cpchain").TextContent)
            .Distinct()
            .ToList();

        await Assert.That(rendered).Count().IsEqualTo(1);
    }

    [Test]
    public async Task Nothing_is_marked_true_or_false_while_the_card_is_still_face_down()
    {
        // The strip retro-marks the chain after the reveal, when it is finally allowed to know.
        // Doing it here would be the leak the whole game is arranged against.
        using var ctx = new BunitContext();
        var chain = Render(ctx, Chained(), Dave);

        await Assert.That(chain.FindAll(".cplink.true")).IsEmpty();
        await Assert.That(chain.FindAll(".cplink.lie")).IsEmpty();
    }

    [Test]
    public async Task There_is_no_chain_between_rounds()
    {
        using var ctx = new BunitContext();
        var room = Chained();
        room.Call(Dave, believed: false);

        await Assert.That(Render(ctx, room, Dave).FindAll(".cpchain")).IsEmpty();
    }
}
