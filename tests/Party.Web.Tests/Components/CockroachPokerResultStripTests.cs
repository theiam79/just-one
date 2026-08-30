using AngleSharp.Dom;
using Bunit;
using Party.CockroachPoker;
using Party.Web.Components.Game;
using Party.Web.Services;

namespace Party.Web.Tests.Components;

/// <summary>
/// The reveal. Everything in this game is deniable right up until the card is turned over, and
/// this strip is the moment it stops being: the sentence that says who was lying, the card that
/// proves it, and the chain re-read with the answer in hand. It is also the only screen in the
/// game that is worth arguing over, which is why it persists rather than flashing past — the
/// tests below pin both halves of that, the wording and the staying.
/// </summary>
public class CockroachPokerResultStripTests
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
    private static Creature[] Faces(params (int Index, Creature Face)[] named)
    {
        var faces = Enumerable.Repeat(Creature.Toad, 12).ToArray();
        foreach (var (index, face) in named)
        {
            faces[index] = face;
        }

        return faces;
    }

    /// <summary>
    /// Three seats and a deck written out card by card. Dealing goes one at a time from the leader,
    /// so Alice holds ids 0, 3, 6, 9, Bob holds 1, 4, 7, 10 and Carol holds 2, 5, 8, 11.
    /// </summary>
    private static CockroachPokerRoom Started(params (int Index, Creature Face)[] named)
    {
        IReadOnlyList<Card> deck = [.. Faces(named).Select((c, i) => new Card(i, c, (Colour)(i % 8)))];
        var room = new CockroachPokerRoom("TEST", _ => deck, new FirstChoice());
        foreach (var (id, name) in new[] { (Alice, "Alice"), (Bob, "Bob"), (Carol, "Carol") })
        {
            room.Join(id, name);
            room.PlayerConnected(id);
        }

        room.StartGame(Alice);
        return room;
    }

    /// <summary>Alice's first card, offered to Bob under some claim, and Bob's answer to it.</summary>
    private static CockroachPokerRoom Resolved(Creature actual, Creature claim, bool believed)
    {
        var room = Started((0, actual));
        room.Offer(Alice, 0, Bob, claim);
        room.Call(Bob, believed);
        return room;
    }

    private static IRenderedComponent<CockroachPokerResultStrip> Render(
        BunitContext ctx, CockroachPokerRoom room, Guid viewer) =>
        ctx.Render<CockroachPokerResultStrip>(p => p.Add(x => x.View, CockroachPokerView.Build(room, viewer)));

    private static string Verdict(IRenderedComponent<CockroachPokerResultStrip> strip) =>
        strip.Find(".cpverdict").TextContent;

    /// <summary>An element's text with the markup's own indentation collapsed away.</summary>
    private static string Flat(IElement element) =>
        string.Join(' ', element.TextContent.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

    /// <summary>
    /// A link's pieces, in the order they are said.
    /// </summary>
    /// <remarks>
    /// A <c>.cplink</c> is an inline-flex row with a gap, so the space between the name, the arrow
    /// and the claim is the stylesheet's and not the markup's — the razor file has no whitespace
    /// between them to assert on. Comparing the pieces keeps the test about what the row says.
    /// </remarks>
    private static string Pieces(IElement element) =>
        string.Join(' ', element.Descendants<IText>().Select(t => t.Data.Trim()).Where(s => s.Length > 0));

    // ---- the four phrasings ----
    //
    // Two independent axes — whether the claim was true, and whether the caller believed it — so
    // there are four sentences and not two. Collapsing them into "right" and "wrong" would lose
    // the half people came for, which is whether they were lied to.

    [Test]
    public async Task The_truth_believed_reads_as_the_truth_believed()
    {
        using var ctx = new BunitContext();
        var strip = Render(ctx, Resolved(Creature.Rat, Creature.Rat, believed: true), Alice);

        await Assert.That(Verdict(strip)).IsEqualTo("It really is a rat. Bob called it right — Alice takes it.");
    }

    [Test]
    public async Task A_lie_that_was_believed_names_what_it_really_was()
    {
        using var ctx = new BunitContext();
        var strip = Render(ctx, Resolved(Creature.Rat, Creature.Bat, believed: true), Alice);

        await Assert.That(Verdict(strip)).IsEqualTo("It's a rat, not a bat. Bob believed it — Bob takes it.");
    }

    [Test]
    public async Task A_lie_that_was_doubted_is_a_bluff_called()
    {
        using var ctx = new BunitContext();
        var strip = Render(ctx, Resolved(Creature.Rat, Creature.Bat, believed: false), Alice);

        await Assert.That(Verdict(strip)).IsEqualTo("It's a rat, not a bat. Bob called the bluff — Alice takes it.");
    }

    [Test]
    public async Task The_truth_doubted_costs_the_doubter()
    {
        using var ctx = new BunitContext();
        var strip = Render(ctx, Resolved(Creature.Rat, Creature.Rat, believed: false), Alice);

        await Assert.That(Verdict(strip)).IsEqualTo("It really is a rat. Bob doubted it — Bob takes it.");
    }

    [Test]
    public async Task Everyone_reads_the_same_sentence()
    {
        // The reveal is the one moment in this game with no per-viewer half at all, and a strip
        // that said something subtly different to the person who was lied to would be a channel.
        using var ctx = new BunitContext();
        var room = Resolved(Creature.Scorpion, Creature.Bat, believed: false);

        var sentences = new[] { Alice, Bob, Carol }.Select(v => Verdict(Render(ctx, room, v))).ToList();

        await Assert.That(sentences.Distinct()).Count().IsEqualTo(1);
    }

    // ---- the card ----

    [Test]
    public async Task The_card_is_turned_over_and_shown_face_up()
    {
        using var ctx = new BunitContext();
        var strip = Render(ctx, Resolved(Creature.Scorpion, Creature.Bat, believed: false), Carol);

        var card = strip.Find(".cpstrip .cpcard");

        await Assert.That(card.ClassList).Contains("flipping");
        await Assert.That(card.ClassList).Contains(CockroachPokerCard.Tint(Creature.Scorpion));
        await Assert.That(card.ClassList).DoesNotContain("back");
        await Assert.That(card.TextContent).Contains(CockroachPokerCard.Glyph(Creature.Scorpion));
        await Assert.That(card.TextContent).Contains("Scorpion");
    }

    [Test]
    public async Task The_revealed_card_keeps_its_colour_pip_and_says_it_means_nothing()
    {
        // Colour is what tells two rats apart and nothing else, and the strip is the first place
        // anyone sees the card's colour at all — so the disclaimer travels with it.
        using var ctx = new BunitContext();
        var strip = Render(ctx, Resolved(Creature.Rat, Creature.Rat, believed: true), Alice);

        var pip = strip.Find(".cpstrip .cppip");

        await Assert.That(pip.GetAttribute("title")).Contains("counts for nothing in the rules");
    }

    // ---- the chain, re-read ----

    /// <summary>
    /// Alice tells the truth about a toad, Bob looks and passes it on as a rat, and Carol calls the
    /// bluff — so the chain holds one honest link and one lie, and only the reveal can tell them
    /// apart.
    /// </summary>
    private static CockroachPokerRoom PassedOn(bool peek)
    {
        var room = Started();
        room.Offer(Alice, 0, Bob, Creature.Toad);
        room.PassItOn(Bob, peek);
        room.HandOn(Bob, Carol, Creature.Rat);
        room.Call(Carol, believed: false);
        return room;
    }

    [Test]
    public async Task Every_claim_in_the_chain_is_marked_against_the_card()
    {
        using var ctx = new BunitContext();
        var strip = Render(ctx, PassedOn(peek: true), Alice);

        var links = strip.FindAll(".cplink");

        await Assert.That(links).Count().IsEqualTo(2);
        await Assert.That(links[0].ClassList).Contains("true");
        await Assert.That(links[1].ClassList).Contains("lie");
        await Assert.That(Pieces(links[0])).IsEqualTo("Alice → Bob “a toad” ✓");
        await Assert.That(Pieces(links[1])).IsEqualTo("Bob 👁 → Carol “a rat” ✗");
    }

    [Test]
    public async Task A_blind_passer_is_marked_wrong_but_not_called_a_liar()
    {
        // The distinction the tooltip carries: they were wrong, and they said so at the time, in
        // public, and the chain recorded it.
        using var ctx = new BunitContext();
        var strip = Render(ctx, PassedOn(peek: false), Alice);

        var blind = strip.FindAll(".cplink")[1];

        await Assert.That(blind.ClassList).Contains("lie");
        await Assert.That(blind.GetAttribute("title")).Contains("without having looked");
        await Assert.That(Pieces(blind)).IsEqualTo("Bob 🚫👁 → Carol “a rat” ✗");
    }

    [Test]
    public async Task The_offerers_own_claim_is_judged_too()
    {
        // They were the one person who knew, so theirs is the line worth reading first — and the
        // one a strip that only judged the passers would quietly let off.
        using var ctx = new BunitContext();
        var strip = Render(ctx, Resolved(Creature.Rat, Creature.Bat, believed: false), Alice);

        var link = strip.Find(".cplink");

        await Assert.That(link.ClassList).Contains("lie");
        await Assert.That(link.GetAttribute("title")).Contains("knowing it's a rat");
    }

    // ---- and it stays ----

    [Test]
    public async Task The_strip_stays_up_while_the_next_round_is_played()
    {
        // Nothing about this moment is fleeting: the card is face up in front of somebody from now
        // on, so the argument about what Bob said can be had while looking at the evidence.
        using var ctx = new BunitContext();
        var room = Resolved(Creature.Rat, Creature.Rat, believed: true);   // Alice called right, Alice leads

        await Assert.That(room.Phase).IsEqualTo(CockroachPokerPhase.Offering);
        await Assert.That(Verdict(Render(ctx, room, Bob)))
            .IsEqualTo("It really is a rat. Bob called it right — Alice takes it.");

        room.Offer(Alice, 3, Carol, Creature.Bat);   // mid-round, nobody has called yet

        await Assert.That(Verdict(Render(ctx, room, Bob)))
            .IsEqualTo("It really is a rat. Bob called it right — Alice takes it.");
    }

    [Test]
    public async Task The_next_resolution_replaces_it()
    {
        using var ctx = new BunitContext();
        var room = Resolved(Creature.Rat, Creature.Rat, believed: true);

        room.Offer(Alice, 3, Carol, Creature.Bat);
        room.Call(Carol, believed: false);

        var strip = Render(ctx, room, Bob);

        await Assert.That(Verdict(strip))
            .IsEqualTo("It's a toad, not a bat. Carol called the bluff — Alice takes it.");
        await Assert.That(strip.FindAll(".cplink")).Count().IsEqualTo(1);
    }

    [Test]
    public async Task There_is_nothing_to_show_before_the_first_call()
    {
        using var ctx = new BunitContext();

        await Assert.That(Render(ctx, Started(), Alice).FindAll(".cpstrip")).IsEmpty();
    }
}
