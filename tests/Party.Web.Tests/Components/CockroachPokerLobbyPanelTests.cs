using AngleSharp.Dom;
using Bunit;
using Party.CockroachPoker;
using Party.Core;
using Party.Web.Components.Game;
using Party.Web.Services;

namespace Party.Web.Tests.Components;

/// <summary>
/// The last screen on which anybody can be told anything for free. Three things have to land here
/// or the first round is spent working them out: what the game is, that six seats is a hard limit
/// and the seventh person is watching, and — at two players — that the rules about to be dealt are
/// a different printed game from the one everybody else's six-handed memory holds.
/// </summary>
public class CockroachPokerLobbyPanelTests
{
    private static readonly Guid Alice = Guid.Parse("00000000-0000-0000-0000-000000000001");
    private static readonly Guid Bob = Guid.Parse("00000000-0000-0000-0000-000000000002");

    /// <summary>Enough names for a full table and two people standing behind it.</summary>
    private static readonly IReadOnlyList<(Guid Id, string Name)> Seats =
    [
        (Alice, "Alice"),
        (Bob, "Bob"),
        (Guid.Parse("00000000-0000-0000-0000-000000000003"), "Carol"),
        (Guid.Parse("00000000-0000-0000-0000-000000000004"), "Dave"),
        (Guid.Parse("00000000-0000-0000-0000-000000000005"), "Erin"),
        (Guid.Parse("00000000-0000-0000-0000-000000000006"), "Frank"),
        (Guid.Parse("00000000-0000-0000-0000-000000000007"), "Gina"),
        (Guid.Parse("00000000-0000-0000-0000-000000000008"), "Hank"),
    ];

    /// <summary>
    /// A room in its lobby with the first <paramref name="count"/> of the names above, all present.
    /// </summary>
    /// <remarks>
    /// The deck factory is never called: nothing here starts a game, and a lobby that asked for a
    /// deck before the host pressed the button would be a bug worth failing on rather than a
    /// fixture to work around.
    /// </remarks>
    private static CockroachPokerRoom Lobby(int count)
    {
        var room = new CockroachPokerRoom("TEST", _ => [], new Random(42));

        // Join refuses a seventh player outright, so a room holding more people than this game has
        // seats can only have arrived from a bigger one — which is precisely the situation the
        // watching note exists for, and the only way to build it.
        if (count > CockroachPokerRoom.MaxPlayers)
        {
            room.AdoptRoster(
                [.. Seats.Take(count).Select((s, i) => new Player { Id = s.Id, Name = s.Name, IsHost = i == 0 })]);
        }
        else
        {
            foreach (var (id, name) in Seats.Take(count))
            {
                room.Join(id, name);
            }
        }

        foreach (var (id, _) in Seats.Take(count))
        {
            room.PlayerConnected(id);
        }

        return room;
    }

    private static IRenderedComponent<CockroachPokerLobbyPanel> Render(
        BunitContext ctx, CockroachPokerRoom room, Guid viewer, Action<Action<CockroachPokerRoom>>? act = null) =>
        ctx.Render<CockroachPokerLobbyPanel>(p => p
            .Add(x => x.View, CockroachPokerView.Build(room, viewer))
            .Add(x => x.Act, act ?? (_ => { })));

    /// <summary>An element's text with the markup's own indentation collapsed away.</summary>
    private static string Flat(IElement element) =>
        string.Join(' ', element.TextContent.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

    private static IElement Start(IRenderedComponent<CockroachPokerLobbyPanel> panel) =>
        panel.FindAll("button").Single(b => b.TextContent.Trim() == "Start game");

    // ---- the head-to-head warning ----

    [Test]
    public async Task Two_players_are_told_they_are_playing_the_other_game()
    {
        // Both differences — the ten that go out, and the fifth card — change how the whole hand is
        // played, so they have to arrive before the deal rather than be discovered after it.
        using var ctx = new BunitContext();
        var line = Render(ctx, Lobby(2), Alice).FindAll("p.hint").Single(p => p.TextContent.Contains("Head to head"));

        await Assert.That(Flat(line)).IsEqualTo(
            "Head to head: 10 cards go out of the game unseen — so neither of you can count the deck "
            + "perfectly — and it takes 5 of a creature to lose, not 4.");
    }

    [Test]
    public async Task A_third_player_turns_it_back_into_the_standard_game()
    {
        using var ctx = new BunitContext();

        await Assert.That(Render(ctx, Lobby(3), Alice).Markup).DoesNotContain("Head to head");
    }

    [Test]
    public async Task On_your_own_there_is_nothing_to_say_about_head_to_head_yet()
    {
        using var ctx = new BunitContext();

        await Assert.That(Render(ctx, Lobby(1), Alice).Markup).DoesNotContain("Head to head");
    }

    // ---- the people who will be watching ----

    [Test]
    public async Task A_seventh_player_is_named_as_a_watcher()
    {
        // "We're waiting for Gina" versus Gina wondering why the game started without them: the
        // whole value of the line is that it uses her name.
        using var ctx = new BunitContext();
        var note = Render(ctx, Lobby(7), Alice).Find(".cpnote");

        await Assert.That(Flat(note)).IsEqualTo("Cockroach Poker seats 6 — Gina is watching this one.");
    }

    [Test]
    public async Task Two_watchers_are_named_as_a_sentence()
    {
        using var ctx = new BunitContext();
        var note = Render(ctx, Lobby(8), Alice).Find(".cpnote");

        await Assert.That(Flat(note)).IsEqualTo("Cockroach Poker seats 6 — Gina and Hank are watching this one.");
    }

    [Test]
    public async Task A_full_table_is_not_told_anybody_is_watching()
    {
        using var ctx = new BunitContext();

        await Assert.That(Render(ctx, Lobby(6), Alice).FindAll(".cpnote")).IsEmpty();
    }

    [Test]
    public async Task The_watcher_is_told_it_too()
    {
        // She is the one person who most needs to know, and she is reading her own name in it.
        using var ctx = new BunitContext();
        var note = Render(ctx, Lobby(7), Seats[6].Id).Find(".cpnote");

        await Assert.That(Flat(note)).Contains("Gina is watching this one.");
    }

    // ---- the clock belongs to the host ----

    [Test]
    public async Task The_host_is_offered_the_four_timer_choices()
    {
        using var ctx = new BunitContext();
        var buttons = Render(ctx, Lobby(3), Alice).FindAll(".timer-option button").Select(b => b.TextContent.Trim());

        await Assert.That(buttons).IsEquivalentTo(new[] { "off", "15s", "30s", "45s" });
    }

    [Test]
    public async Task Nobody_else_is_offered_the_clock_at_all()
    {
        // Not merely disabled: a timer nobody but the host can set is chrome on everybody else's
        // screen, and the line they get instead says whose screen the button is actually on.
        using var ctx = new BunitContext();
        var panel = Render(ctx, Lobby(3), Bob);

        await Assert.That(panel.FindAll(".timer-option")).IsEmpty();
        await Assert.That(panel.FindAll("button")).IsEmpty();
        await Assert.That(panel.Markup).Contains("Waiting for Alice to start the game…");
    }

    [Test]
    public async Task Picking_a_clock_sets_it_on_the_room()
    {
        using var ctx = new BunitContext();
        var room = Lobby(3);
        var panel = Render(ctx, room, Alice, a => a(room));

        panel.FindAll(".timer-option button").Single(b => b.TextContent.Trim() == "30s").Click();

        await Assert.That(room.DecisionTimerSeconds).IsEqualTo(30);
    }

    [Test]
    public async Task Off_is_the_default_and_says_what_off_means()
    {
        using var ctx = new BunitContext();
        var panel = Render(ctx, Lobby(3), Alice);

        var chosen = panel.FindAll(".timer-option button").Single(b => b.ClassList.Contains("primary"));

        await Assert.That(chosen.TextContent.Trim()).IsEqualTo("off");
        await Assert.That(panel.Markup).Contains("Anyone who's away is played for straight away.");
    }

    // ---- starting ----

    [Test]
    public async Task Start_is_dead_until_somebody_else_turns_up()
    {
        using var ctx = new BunitContext();
        var panel = Render(ctx, Lobby(1), Alice);

        await Assert.That(Start(panel).HasAttribute("disabled")).IsTrue();
        await Assert.That(Flat(panel.Find(".phase-card"))).Contains("You need at least 2 players (1 more to go).");
    }

    [Test]
    public async Task A_second_player_is_enough_to_deal()
    {
        using var ctx = new BunitContext();
        var panel = Render(ctx, Lobby(2), Alice);

        await Assert.That(Start(panel).HasAttribute("disabled")).IsFalse();
        await Assert.That(panel.Markup).DoesNotContain("more to go");
    }

    [Test]
    public async Task A_watcher_does_not_count_towards_the_two()
    {
        // Seated is what the room will actually deal to, and a spectator is a chair rather than a
        // seat — so a lobby of one player and one watcher must not offer to start.
        using var ctx = new BunitContext();
        var room = Lobby(1);
        room.Join(Bob, "Bob");           // in the room, but never connected
        room.BenchPlayer(Alice, Bob);    // and sat out, so the deal would skip him

        await Assert.That(Start(Render(ctx, room, Alice)).HasAttribute("disabled")).IsTrue();
    }

    [Test]
    public async Task Pressing_start_deals()
    {
        using var ctx = new BunitContext();
        var room = new CockroachPokerRoom(
            "TEST",
            _ => [.. Enumerable.Range(0, 12).Select(i => new Card(i, Creature.Toad, (Colour)(i % 8)))],
            new Random(42));
        foreach (var (id, name) in Seats.Take(3))
        {
            room.Join(id, name);
            room.PlayerConnected(id);
        }

        Render(ctx, room, Alice, a => a(room)).FindAll("button").Single(b => b.TextContent.Trim() == "Start game").Click();

        await Assert.That(room.Phase).IsEqualTo(CockroachPokerPhase.Offering);
    }
}
