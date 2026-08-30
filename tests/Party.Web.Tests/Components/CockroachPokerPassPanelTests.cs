using System.Text.RegularExpressions;
using Bunit;
using Party.CockroachPoker;
using Party.Web.Components.Game;
using Party.Web.Services;

namespace Party.Web.Tests.Components;

/// <summary>
/// The screen after the irrevocable commit — the one place in the game where a client is
/// deliberately told the answer, which makes it the one place where telling anybody else would be
/// easiest.
/// </summary>
/// <remarks>
/// Three viewers, three different entitlements, and the panel has to get all three right at once
/// from the same view record: the holder who looked (shown it), the holder who chose not to
/// (shown a back), and everybody else (shown a sentence and nothing else). The offerer is in that
/// last group and knows perfectly well what the card is — their <c>MyPeek</c> is set — so their
/// screen is the sharpest test in this file.
/// <para>
/// The claim row gets its own leak test even though it is somebody else's component, because this
/// is the only screen that renders it to a client that knows the truth. Eight worlds, one per
/// creature: a row that moved a button, added a class or changed a tooltip for one creature would
/// be a perfect read on that creature, and a two-world differential would miss it.
/// </para>
/// </remarks>
public class CockroachPokerPassPanelTests
{
    private static readonly Guid Alice = Guid.Parse("00000000-0000-0000-0000-000000000001");
    private static readonly Guid Bob = Guid.Parse("00000000-0000-0000-0000-000000000002");
    private static readonly Guid Carol = Guid.Parse("00000000-0000-0000-0000-000000000003");
    private static readonly Guid Dave = Guid.Parse("00000000-0000-0000-0000-000000000004");

    private static readonly (Guid Id, string Name)[] Seats =
        [(Alice, "Alice"), (Bob, "Bob"), (Carol, "Carol"), (Dave, "Dave")];

    /// <summary>A Random that always takes the first option, so Alice always leads.</summary>
    private sealed class FirstChoice : Random
    {
        public override int Next(int maxValue) => 0;
    }

    /// <summary>
    /// Four seats and sixteen cards written out by hand. The room deals one at a time from the
    /// leader, so card 0 is Alice's and is the one she slides across the table.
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
    /// Eight games one card apart: same ids, same colours, same seats, and a different creature
    /// at the position Alice offers.
    /// </summary>
    private static CockroachPokerRoom World(Creature hidden)
    {
        var faces = Enumerable.Repeat(Creature.Toad, 16).ToArray();
        faces[0] = hidden;
        return Room(faces);
    }

    /// <summary>Alice claims a fly; Bob commits to passing it on, having looked or not.</summary>
    private static CockroachPokerRoom Committed(Creature hidden, bool peek)
    {
        var room = World(hidden);
        room.Offer(Alice, 0, Bob, Creature.Fly);
        room.PassItOn(Bob, peek);
        return room;
    }

    private static IRenderedComponent<CockroachPokerPassPanel> Render(
        BunitContext ctx, CockroachPokerRoom room, Guid viewer) =>
        ctx.Render<CockroachPokerPassPanel>(p => p
            .Add(x => x.View, CockroachPokerView.Build(room, viewer))
            .Add(x => x.Act, _ => { }));

    /// <summary>
    /// Every creature word, matched whole so that a class or a player name cannot raise a false
    /// alarm, plus the eight glyphs — which are what a leak through an <c>aria-hidden</c> span
    /// looks like.
    /// </summary>
    private static IReadOnlyList<Creature> CreaturesNamedIn(string markup) =>
    [
        .. Creatures.All.Where(c =>
            markup.Contains(CockroachPokerCard.Glyph(c), StringComparison.Ordinal)
            || Regex.IsMatch(markup, $@"\b{Regex.Escape(Creatures.Name(c))}\b", RegexOptions.IgnoreCase)),
    ];

    private static string Squash(string text) => Regex.Replace(text, @"\s+", " ").Trim();

    /// <summary>Blazor's per-render event-handler ids, which are plumbing rather than content.</summary>
    private const string HandlerId = @"blazor:(\w+)=""\d+""";

    /// <summary>
    /// Markup with those ids blanked.
    /// </summary>
    /// <remarks>
    /// They count up across every render a <see cref="BunitContext"/> performs, so eight renders
    /// in one context differ by construction and a raw comparison would fail for a reason that has
    /// nothing to do with the cards. The attribute <em>names</em> survive, so a handler that
    /// appeared or vanished between two worlds — which really would be a tell — still shows.
    /// </remarks>
    private static string Stable(string markup) => Regex.Replace(markup, HandlerId, @"blazor:$1=""#""");

    // ---- the three entitlements ----

    [Test]
    public async Task The_peeker_is_shown_the_card_and_told_it_is_theirs_alone()
    {
        using var ctx = new BunitContext();

        foreach (var hidden in Creatures.All)
        {
            var secret = Render(ctx, Committed(hidden, peek: true), Bob).Find(".cpsecret");

            await Assert.That(secret.TextContent).Contains(CockroachPokerCard.Glyph(hidden));
            await Assert.That(secret.TextContent).Contains(Creatures.Title(hidden));
            await Assert.That(secret.TextContent).Contains("only you can see this");
        }
    }

    [Test]
    public async Task A_blind_passer_is_shown_a_back_and_told_they_did_not_look()
    {
        using var ctx = new BunitContext();

        foreach (var hidden in Creatures.All)
        {
            var panel = Render(ctx, Committed(hidden, peek: false), Bob);

            // No cpsecret at all rather than an empty one: there is nothing to be discreet about.
            await Assert.That(panel.FindAll(".cpsecret")).IsEmpty();

            var back = panel.Find(".cpflight .cpcard");
            await Assert.That(back.ClassList).Contains("back");
            await Assert.That(back.TextContent).IsEqualTo(string.Empty);
            await Assert.That(panel.Find(".cpflight").TextContent).Contains("You didn't look.");
        }
    }

    [Test]
    public async Task Everybody_else_is_told_only_that_it_is_being_looked_at()
    {
        using var ctx = new BunitContext();

        // Alice offered this card, so her own view carries MyPeek. Carol and Dave have earned
        // nothing. All three get the same screen, which is the point.
        foreach (var viewer in new[] { Alice, Carol, Dave })
        {
            foreach (var hidden in Creatures.All)
            {
                var panel = Render(ctx, Committed(hidden, peek: true), viewer);

                await Assert.That(panel.Find("h2").TextContent).IsEqualTo("Bob is looking at it…");
                await Assert.That(panel.Find(".cpwait").TextContent)
                    .IsEqualTo("Nothing happens until they pass it on.");
                await Assert.That(panel.FindAll(".cpsecret")).IsEmpty();
                await Assert.That(panel.FindAll(".cpclaims")).IsEmpty();

                // Not "no creature except the claim" — no creature at all. The claim is not on
                // this screen either, because there is no decision here to weigh it against.
                await Assert.That(CreaturesNamedIn(panel.Markup)).IsEmpty();
            }
        }
    }

    [Test]
    public async Task The_table_is_told_a_blind_pass_was_blind()
    {
        // Whether the holder looked is public — it is visible across a physical table — so the
        // sentence says which it was. "Looking at it" over a blind pass would be a lie everyone
        // can already see through.
        using var ctx = new BunitContext();
        var panel = Render(ctx, Committed(Creature.Bat, peek: false), Carol);

        await Assert.That(panel.Find("h2").TextContent)
            .IsEqualTo("Bob didn't look, and is picking who gets it…");
        await Assert.That(CreaturesNamedIn(panel.Markup)).IsEmpty();
    }

    [Test]
    public async Task The_watchers_screen_is_the_same_in_all_eight_worlds()
    {
        using var ctx = new BunitContext();

        // Full markup, attributes included: a title= is exactly where a well-meaning edit would
        // put the answer, because a tooltip does not feel like the DOM.
        foreach (var viewer in new[] { Alice, Carol, Dave })
        {
            var screens = Creatures.All
                .Select(hidden => Stable(Render(ctx, Committed(hidden, peek: true), viewer).Markup))
                .ToList();

            await Assert.That(screens.Distinct().Count()).IsEqualTo(1);
        }
    }

    // ---- the claim row, rendered to a client that knows ----

    [Test]
    [Arguments(true)]
    [Arguments(false)]
    public async Task The_claim_row_is_identical_in_all_eight_worlds(bool peek)
    {
        using var ctx = new BunitContext();

        var rows = new List<string>();
        var secrets = new List<string>();
        foreach (var hidden in Creatures.All)
        {
            var panel = Render(ctx, Committed(hidden, peek), Bob);
            rows.Add(Stable(panel.Find(".cpclaims").OuterHtml));
            secrets.Add(Squash(panel.Find(peek ? ".cpsecret" : ".cpflight").TextContent));
        }

        // Highlighting the truth would make telling it one tap and lying two, and over a shared
        // call that difference is audible. So would re-ordering the row, or a tooltip that only
        // the true creature carries.
        await Assert.That(rows.Distinct().Count()).IsEqualTo(1);

        // The guard: when Bob looked, the eight worlds really are eight different worlds and the
        // agreement above is about a row that could have moved. When he didn't, nothing on his
        // screen distinguishes them either — which is what passing blind means.
        await Assert.That(secrets.Distinct().Count()).IsEqualTo(peek ? Creatures.All.Count : 1);
    }

    [Test]
    public async Task The_eight_are_offered_in_creatures_all_order_every_time()
    {
        using var ctx = new BunitContext();

        foreach (var hidden in Creatures.All)
        {
            var buttons = Render(ctx, Committed(hidden, peek: true), Bob).FindAll(".cpclaim");

            await Assert.That(buttons.Select(b => Squash(b.TextContent)))
                .IsEquivalentTo(Creatures.All
                    .Select(c => $"{CockroachPokerCard.Glyph(c)} {Creatures.Title(c)}")
                    .ToArray());
        }
    }

    [Test]
    public async Task Only_the_claim_that_was_said_out_loud_is_marked()
    {
        using var ctx = new BunitContext();

        foreach (var hidden in Creatures.All)
        {
            var buttons = Render(ctx, Committed(hidden, peek: true), Bob).FindAll(".cpclaim");
            var marked = buttons.Where(b => b.ClassList.Contains("incoming")).ToList();

            // Alice said fly. That is public, so repeating it costs as long as naming anything
            // else — and nothing else on the row is marked at all, least of all the truth.
            await Assert.That(marked).Count().IsEqualTo(1);
            await Assert.That(Squash(marked[0].TextContent))
                .IsEqualTo($"{CockroachPokerCard.Glyph(Creature.Fly)} {Creatures.Title(Creature.Fly)}");
            await Assert.That(buttons.Where(b => b.ClassList.Contains("sel"))).IsEmpty();
        }
    }

    // ---- the rest of the holder's screen ----

    [Test]
    public async Task The_holder_is_offered_only_hands_the_card_has_not_been_in()
    {
        using var ctx = new BunitContext();
        var targets = Render(ctx, Committed(Creature.Bat, peek: true), Bob).FindAll(".cptarget");

        // Alice has held it and Bob is holding it, so the chain leaves two seats.
        await Assert.That(targets.Select(t => t.QuerySelector(".player-name")!.TextContent))
            .IsEquivalentTo(new[] { "Carol", "Dave" });
    }

    [Test]
    public async Task Nothing_is_sent_until_both_halves_are_chosen()
    {
        using var ctx = new BunitContext();
        var panel = Render(ctx, Committed(Creature.Bat, peek: true), Bob);

        // Half a hand-off held in room state would be visible to the people it is about, so the
        // two choices live in the component and go out together or not at all.
        await Assert.That(panel.Find(".cpcompose button.primary").HasAttribute("disabled")).IsTrue();
        await Assert.That(panel.Find(".cppreview").TextContent).IsEqualTo("Pick who gets it next.");
    }
}
