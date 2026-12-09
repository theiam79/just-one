using AngleSharp.Dom;
using Bunit;
using Party.CockroachPoker;
using Party.Web.Components.Game;
using Party.Web.Services;

namespace Party.Web.Tests.Components;

/// <summary>
/// The end. One player loses and everybody else wins, equally — the rulebook gives no score — so
/// the two things this screen must get right are saying exactly what happened, and not inventing
/// a ranking to fill the silence where a score would be. The numbers people will still want are
/// fenced off as statistics, and everything that was hidden for the last hour is finally shown,
/// which in a bluffing game is the only way anyone can see the server was not making it up.
/// </summary>
public class CockroachPokerResultPanelTests
{
    private static readonly Guid Alice = Guid.Parse("00000000-0000-0000-0000-000000000001");
    private static readonly Guid Bob = Guid.Parse("00000000-0000-0000-0000-000000000002");
    private static readonly Guid Carol = Guid.Parse("00000000-0000-0000-0000-000000000003");

    /// <summary>A Random that always takes the first option, so Alice always deals herself the lead.</summary>
    private sealed class FirstChoice : Random
    {
        public override int Next(int maxValue) => 0;
    }

    /// <summary>A deck written out card by card: toads, except where a test says otherwise.</summary>
    private static IReadOnlyList<Card> Deck(int size, params (int Index, Creature Face)[] named)
    {
        var faces = Enumerable.Repeat(Creature.Toad, size).ToArray();
        foreach (var (index, face) in named)
        {
            faces[index] = face;
        }

        return [.. faces.Select((c, i) => new Card(i, c, (Colour)(i % 8)))];
    }

    private static CockroachPokerRoom Started(IReadOnlyList<Card> deck, params (Guid Id, string Name)[] seats)
    {
        var room = new CockroachPokerRoom("TEST", _ => deck, new FirstChoice());
        foreach (var (id, name) in seats)
        {
            room.Join(id, name);
            room.PlayerConnected(id);
        }

        room.StartGame(Alice);
        return room;
    }

    /// <summary>
    /// Bob loses to four cockroaches, having been handed a toad first, and Carol is left holding a
    /// toad of her own.
    /// </summary>
    /// <remarks>
    /// Carol's single card is not decoration. Winners are listed in seat order and never sorted by
    /// pile size, and a test where every winner has an empty pile could not tell the two orders
    /// apart — Carol comes second here but would come first under any ranking.
    /// <para>
    /// Bob gets his cockroaches the way a real player does: he lies about his own cards and Alice
    /// doubts him each time, and a correct call sends the card back to whoever handed it over.
    /// </para>
    /// </remarks>
    private static CockroachPokerRoom LostToASet()
    {
        // Bob's four cards — ids 1, 4, 7 and 10 — are the cockroaches he cannot give away.
        var room = Started(
            Deck(12, (1, Creature.Cockroach), (4, Creature.Cockroach), (7, Creature.Cockroach), (10, Creature.Cockroach)),
            (Alice, "Alice"), (Bob, "Bob"), (Carol, "Carol"));

        room.Offer(Alice, 0, Carol, Creature.Bat);
        room.Call(Carol, believed: true);       // wrong, so Carol keeps the toad and leads

        room.Offer(Carol, 2, Bob, Creature.Bat);
        room.Call(Bob, believed: true);         // wrong again, so Bob keeps that one and leads

        foreach (var id in new[] { 1, 4, 7, 10 })
        {
            room.Offer(Bob, id, Alice, Creature.Bat);
            room.Call(Alice, believed: false);  // right, so each cockroach comes straight back
        }

        return room;
    }

    /// <summary>Bob gives away his last card and is left leading with nothing to lead with.</summary>
    private static CockroachPokerRoom LostToAnEmptyHand()
    {
        var room = Started(
            Deck(12, (1, Creature.Bat), (4, Creature.Fly), (7, Creature.Rat), (10, Creature.Scorpion)),
            (Alice, "Alice"), (Bob, "Bob"), (Carol, "Carol"));

        room.Offer(Alice, 0, Bob, Creature.Bat);
        room.Call(Bob, believed: true);         // wrong, so Bob keeps the toad and leads

        // Four different creatures, told truthfully and believed each time: a correct call sends
        // the card back to the claimant, so Bob empties his hand into his own pile without ever
        // completing a set.
        foreach (var (id, creature) in new[]
        {
            (1, Creature.Bat), (4, Creature.Fly), (7, Creature.Rat), (10, Creature.Scorpion),
        })
        {
            room.Offer(Bob, id, Alice, creature);
            room.Call(Alice, believed: true);
        }

        return room;
    }

    /// <summary>
    /// The two-player game, which is a different printed game: ten cards go out unseen and it takes
    /// five of a creature. Bob loses to five cockroaches.
    /// </summary>
    /// <remarks>
    /// The deck's first ten are removed, so Alice is dealt ids 10, 12, 14, 16, 18, 20 and Bob is
    /// dealt 11, 13, 15, 17, 19, 21.
    /// </remarks>
    private static CockroachPokerRoom HeadToHead()
    {
        var roaches = new[] { 11, 13, 15, 17, 19 }.Select(i => (i, Creature.Cockroach)).ToArray();
        var room = Started(Deck(22, roaches), (Alice, "Alice"), (Bob, "Bob"));

        room.Offer(Alice, 10, Bob, Creature.Bat);
        room.Call(Bob, believed: true);         // wrong, so Bob keeps the toad and leads

        foreach (var id in new[] { 11, 13, 15, 17, 19 })
        {
            room.Offer(Bob, id, Alice, Creature.Bat);
            room.Call(Alice, believed: false);
        }

        return room;
    }

    /// <summary>The panel needs JS to read the confetti preference; loose mode plus a stubbed flag.</summary>
    private static BunitContext Context(bool confetti = true)
    {
        var ctx = new BunitContext();
        ctx.JSInterop.Mode = JSRuntimeMode.Loose;
        ctx.JSInterop.Setup<bool>("party.getFlag", _ => true).SetResult(confetti);
        return ctx;
    }

    private static IRenderedComponent<CockroachPokerResultPanel> Render(
        BunitContext ctx, CockroachPokerRoom room, Guid viewer) =>
        ctx.Render<CockroachPokerResultPanel>(p => p
            .Add(x => x.View, CockroachPokerView.Build(room, viewer))
            .Add(x => x.Act, _ => { })
            .Add(x => x.OnSwitchGame, _ => { }));

    /// <summary>An element's text with the markup's own indentation collapsed away.</summary>
    private static string Flat(IElement element) =>
        string.Join(' ', element.TextContent.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

    // ---- the loser, and the reason ----

    [Test]
    public async Task A_completed_set_is_announced_with_the_creature_that_did_it()
    {
        using var ctx = Context();
        var panel = Render(ctx, LostToASet(), Alice);

        await Assert.That(panel.Find(".cploser").TextContent).IsEqualTo("Bob took their fourth cockroach.");
    }

    [Test]
    public async Task Head_to_head_it_is_the_fifth_and_not_the_fourth()
    {
        // The ordinal comes from the threshold this game was actually dealt with, so the sentence
        // matches the rules the lobby announced rather than a constant somebody hard-coded.
        using var ctx = Context();
        var panel = Render(ctx, HeadToHead(), Alice);

        await Assert.That(panel.Find(".cploser").TextContent).IsEqualTo("Bob took their fifth cockroach.");
    }

    [Test]
    public async Task An_empty_hand_is_announced_as_an_empty_hand()
    {
        using var ctx = Context();
        var panel = Render(ctx, LostToAnEmptyHand(), Alice);

        await Assert.That(panel.Find(".cploser").TextContent).IsEqualTo("Bob had nothing left to give.");
    }

    [Test]
    public async Task The_verdict_is_spelled_out_underneath()
    {
        using var ctx = Context();
        var panel = Render(ctx, LostToASet(), Alice);

        await Assert.That(panel.Markup).Contains("Bob loses. Everyone else wins.");
    }

    [Test]
    public async Task The_losers_pile_is_the_evidence()
    {
        using var ctx = Context();
        var panel = Render(ctx, LostToASet(), Alice);

        var set = panel.FindAll(".cpset").Single(s => s.ClassList.Contains(CockroachPokerCard.Tint(Creature.Cockroach)));

        await Assert.That(set.ClassList).Contains("dead");
        await Assert.That(set.QuerySelector(".cpsetcount")!.TextContent).IsEqualTo("4/4");
    }

    // ---- the winners ----

    [Test]
    public async Task Everyone_who_did_not_lose_is_a_winner_in_seat_order()
    {
        // Seat order specifically. Carol has a card face up and Alice has none, so a panel that
        // ranked the survivors by pile size — the only ordering anyone would reach for — would put
        // Carol first, and would be presenting a result this game does not have.
        using var ctx = Context();
        var panel = Render(ctx, LostToASet(), Alice);

        var winners = panel.FindAll(".cpwinners .badge").Select(b => b.TextContent);

        await Assert.That(string.Join(", ", winners)).IsEqualTo("Alice, Carol");
    }

    [Test]
    public async Task The_loser_is_not_among_them()
    {
        using var ctx = Context();
        var panel = Render(ctx, LostToASet(), Bob);

        await Assert.That(panel.FindAll(".cpwinners .badge").Select(b => b.TextContent)).DoesNotContain("Bob");
    }

    // ---- statistics, fenced ----

    [Test]
    public async Task The_numbers_are_fenced_off_as_statistics()
    {
        using var ctx = Context();
        var stats = Render(ctx, LostToASet(), Alice).Find("details.cpstats");

        await Assert.That(stats.QuerySelector("summary")!.TextContent).IsEqualTo("Just for interest");
        await Assert.That(Flat(stats)).Contains("There's no score in this game — these are statistics, not a result.");
    }

    [Test]
    public async Task Every_player_gets_a_line_of_statistics_in_seat_order()
    {
        using var ctx = Context();
        var lines = Render(ctx, LostToASet(), Alice)
            .Find("details.cpstats")
            .QuerySelectorAll("p")
            .Skip(1)                       // the "not a result" disclaimer
            .Select(Flat)
            .ToList();

        await Assert.That(lines).Count().IsEqualTo(3);
        await Assert.That(lines[0]).IsEqualTo("Alice — 0 cards taken, worst pile 0 of 4");
        await Assert.That(lines[1]).IsEqualTo("Bob — 5 cards taken, worst pile 4 of 4");
        await Assert.That(lines[2]).IsEqualTo("Carol — 1 card taken, worst pile 1 of 4");
    }

    // ---- the reveal ----

    [Test]
    public async Task What_everyone_was_holding_is_finally_shown()
    {
        using var ctx = Context();
        var reveal = Render(ctx, LostToASet(), Alice).Find("details.cpreveal");

        await Assert.That(reveal.QuerySelector("summary")!.TextContent).IsEqualTo("What everyone was holding");

        // Alice and Carol kept three toads each; Bob gave away everything he had.
        await Assert.That(reveal.QuerySelectorAll(".cpcard")).Count().IsEqualTo(6);
        await Assert.That(reveal.QuerySelectorAll(".player-name").Select(p => p.TextContent))
            .IsEquivalentTo(new[] { "Alice", "Bob", "Carol" });
        await Assert.That(Flat(reveal)).Contains("nothing left");
    }

    [Test]
    public async Task A_hand_is_only_ever_shown_once_the_game_is_over()
    {
        // Not this panel's decision — the room's accessor is phase-gated — but this is the screen
        // that would show it, so this is where it is worth pinning that FinalHands is what fills it.
        using var ctx = Context();
        var room = LostToASet();

        await Assert.That(room.FinalHands).Count().IsEqualTo(3);
        await Assert.That(room.FinalHands[Bob]).IsEmpty();
        await Assert.That(room.FinalHands[Alice]).Count().IsEqualTo(3);
    }

    [Test]
    public async Task Head_to_head_also_shows_the_ten_that_were_never_in_play()
    {
        // The removed ten are the reason the head-to-head threshold is five, and showing them is
        // the only way either player can confirm the deck was not stacked against them.
        using var ctx = Context();
        var reveal = Render(ctx, HeadToHead(), Alice).Find("details.cpreveal");

        await Assert.That(reveal.QuerySelectorAll(".player-name").Select(p => p.TextContent))
            .Contains("Out of the game before the deal");
        await Assert.That(Flat(reveal)).Contains("The 10 that were never in play.");
        await Assert.That(Flat(reveal)).Contains("it takes 5 of a creature head to head, and not 4");
    }

    [Test]
    public async Task A_three_handed_game_has_nothing_set_aside_to_show()
    {
        using var ctx = Context();
        var reveal = Render(ctx, LostToASet(), Alice).Find("details.cpreveal");

        await Assert.That(Flat(reveal)).DoesNotContain("never in play");
    }

    // ---- confetti ----

    [Test]
    public async Task Everyone_but_the_loser_gets_the_confetti()
    {
        // Five screens erupt and one doesn't, which is the shape of the game and funnier than
        // sparing anybody's feelings would have been.
        using var ctx = Context();
        var room = LostToASet();

        await Assert.That(Render(ctx, room, Alice).FindAll(".confetti")).Count().IsEqualTo(1);
        await Assert.That(Render(ctx, room, Carol).FindAll(".confetti")).Count().IsEqualTo(1);
    }

    [Test]
    public async Task The_loser_is_spared_the_celebration()
    {
        using var ctx = Context();
        var panel = Render(ctx, LostToASet(), Bob);

        await Assert.That(panel.FindAll(".confetti")).IsEmpty();
        await Assert.That(panel.Markup).Contains("You're the one holding the bag");
    }

    [Test]
    public async Task Muting_it_leaves_the_celebration_off_for_the_winners_too()
    {
        using var ctx = Context(confetti: false);

        await Assert.That(Render(ctx, LostToASet(), Alice).FindAll(".confetti")).IsEmpty();
    }

    [Test]
    public async Task The_mute_toggle_is_always_offered()
    {
        using var ctx = Context();

        await Assert.That(Render(ctx, LostToASet(), Bob).FindAll(".confetti-toggle")).Count().IsEqualTo(1);
    }

    // ---- what happens next ----

    [Test]
    public async Task The_host_is_offered_the_other_games_and_never_this_one()
    {
        // Switching to the game everyone is already in would be a Play again button with a worse
        // name, and the row is driven off GameInfo.All so a fourth game appears here for free.
        using var ctx = Context();
        var buttons = Render(ctx, LostToASet(), Alice)
            .FindAll(".switch-games button")
            .Select(b => b.TextContent)
            .ToList();

        await Assert.That(buttons).IsEquivalentTo(new[] { "Just One", "Flip 7", "Nah Mate" });
        await Assert.That(buttons).DoesNotContain("Cockroach Poker");
    }

    [Test]
    public async Task Everyone_else_is_told_who_they_are_waiting_for()
    {
        using var ctx = Context();
        var panel = Render(ctx, LostToASet(), Bob);

        await Assert.That(panel.FindAll(".switch-games")).IsEmpty();
        await Assert.That(panel.Markup).Contains("Waiting for Alice to start another game…");
    }
}
