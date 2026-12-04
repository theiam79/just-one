using Party.Core;
using static Party.Flip7.Tests.TestGame;

namespace Party.Flip7.Tests;

/// <summary>Seating, unseating and driving bots: the room's side of computer players.</summary>
public class BotSeatTests
{
    /// <summary>Alice hosts alone, connected; nothing else seated yet.</summary>
    private static Flip7Room HostOnly(Flip7Room room)
    {
        room.Join(Alice, "Alice");
        room.PlayerConnected(Alice);
        return room;
    }

    /// <summary>Alice and two bots, game started. The deal runs bot, bot, Alice; the first bot is up first.</summary>
    private static (Flip7Room Room, Guid First, Guid Second) WithTwoBots(params Card[] cards)
    {
        var room = HostOnly(Stacked(cards));
        var first = room.AddBot(Alice, BotLevel.Balanced);
        var second = room.AddBot(Alice, BotLevel.Balanced);
        room.StartGame(Alice);
        return (room, first, second);
    }

    // ---- Seating ----

    [Test]
    public async Task The_host_seats_bots_with_their_own_names()
    {
        var room = HostOnly(Stacked());
        var chip = room.AddBot(Alice, BotLevel.Cautious);
        var pixel = room.AddBot(Alice, BotLevel.Wildcard);

        var bots = room.Players.Where(p => p.IsBot).ToList();
        await Assert.That(bots.Select(b => b.Id)).IsEquivalentTo(new[] { chip, pixel });
        await Assert.That(bots.Select(b => b.Name)).IsEquivalentTo(new[] { "Chip", "Pixel" });
        await Assert.That(bots.All(b => !b.IsSpectator && !b.IsHost)).IsTrue();
        await Assert.That(room.BotLevelOf(pixel)).IsEqualTo(BotLevel.Wildcard);   // never what it rolled
        await Assert.That(room.BotLevelOf(Alice)).IsNull();
    }

    [Test]
    public async Task A_bot_never_takes_a_name_already_at_the_table()
    {
        var room = HostOnly(Stacked());
        room.Join(Bob, "chip");

        var bot = room.AddBot(Alice, BotLevel.Balanced);

        await Assert.That(room.Players.Single(p => p.Id == bot).Name).IsEqualTo("Pixel");
    }

    [Test]
    public async Task Only_the_host_seats_or_unseats_bots()
    {
        var room = HostOnly(Stacked());
        room.Join(Bob, "Bob");
        room.PlayerConnected(Bob);
        var bot = room.AddBot(Alice, BotLevel.Balanced);

        ExpectRuleError(() => room.AddBot(Bob, BotLevel.Balanced));
        ExpectRuleError(() => room.RemoveBot(Bob, bot));
        await Assert.That(room.Players.Count(p => p.IsBot)).IsEqualTo(1);
    }

    [Test]
    public async Task Bots_count_toward_the_minimum_so_one_person_can_play()
    {
        var room = HostOnly(Stacked());
        room.AddBot(Alice, BotLevel.Balanced);
        ExpectRuleError(() => room.StartGame(Alice));   // two seats

        room.AddBot(Alice, BotLevel.Greedy);
        room.StartGame(Alice);

        await Assert.That(room.Phase).IsNotEqualTo(Flip7Phase.Lobby);
    }

    [Test]
    public async Task Bots_fill_seats_like_anyone_else()
    {
        var room = HostOnly(Stacked());
        for (var i = 1; i < Flip7Room.MaxPlayers; i++)
        {
            room.AddBot(Alice, BotLevel.Balanced);
        }

        ExpectRuleError(() => room.AddBot(Alice, BotLevel.Balanced));
        await Assert.That(room.Players.Count).IsEqualTo(Flip7Room.MaxPlayers);
        await Assert.That(room.Players.Select(p => p.Name).Distinct().Count()).IsEqualTo(Flip7Room.MaxPlayers);
    }

    [Test]
    public async Task Bots_are_only_seated_or_unseated_in_the_lobby()
    {
        var (room, first, _) = WithTwoBots(Num(5), Num(1), Num(2));

        ExpectRuleError(() => room.AddBot(Alice, BotLevel.Balanced));
        ExpectRuleError(() => room.RemoveBot(Alice, first));
        await Assert.That(room.IsBot(first)).IsTrue();
    }

    [Test]
    public async Task Removing_a_bot_frees_its_seat_and_a_person_cant_be_removed_that_way()
    {
        var room = HostOnly(Stacked());
        room.Join(Bob, "Bob");
        var bot = room.AddBot(Alice, BotLevel.Balanced);

        room.RemoveBot(Alice, bot);
        ExpectRuleError(() => room.RemoveBot(Alice, Bob));

        await Assert.That(room.Players.Any(p => p.Id == bot)).IsFalse();
        await Assert.That(room.IsBot(bot)).IsFalse();
    }

    [Test]
    public async Task A_persona_sits_down_under_its_own_name_numbered_if_it_is_already_here()
    {
        var room = HostOnly(Stacked());

        var first = room.AddPersona(Alice, "lou");
        var second = room.AddPersona(Alice, "lou");

        await Assert.That(room.Players.Single(p => p.Id == first).Name).IsEqualTo("Lucky Lou");
        await Assert.That(room.Players.Single(p => p.Id == second).Name).IsEqualTo("Lucky Lou 2");
        await Assert.That(room.BotPersonaOf(first)).IsEqualTo(BotPersona.Lou);
        await Assert.That(room.BotLevelOf(first)).IsNull();
        await Assert.That(room.IsBot(second)).IsTrue();
    }

    [Test]
    public async Task Personas_follow_the_same_seating_rules_as_any_bot()
    {
        var room = HostOnly(Stacked());
        room.Join(Bob, "Bob");
        var mabel = room.AddPersona(Alice, "mabel");

        ExpectRuleError(() => room.AddPersona(Bob, "mabel"));     // host only
        ExpectRuleError(() => room.AddPersona(Alice, "nobody"));  // no such persona
        room.RemoveBot(Alice, mabel);

        await Assert.That(room.Players.Any(p => p.IsBot)).IsFalse();
    }

    [Test]
    public async Task Every_persona_is_distinct_and_fits_at_the_table()
    {
        await Assert.That(BotPersona.All.Select(p => p.Id).Distinct().Count()).IsEqualTo(BotPersona.All.Count);
        await Assert.That(BotPersona.All.Select(p => p.Profile).Distinct().Count()).IsEqualTo(BotPersona.All.Count);
        foreach (var persona in BotPersona.All)
        {
            // Room for a " 20" suffix when a whole table of them sits down.
            await Assert.That(persona.Name.Length + 3).IsLessThanOrEqualTo(RoomBase.MaxNameLength);
            await Assert.That(BotPersona.Find(persona.Id)).IsEqualTo(persona);
        }
    }

    [Test]
    public async Task An_unknown_level_is_refused()
    {
        var room = HostOnly(Stacked());

        ExpectRuleError(() => room.AddBot(Alice, (BotLevel)99));
        await Assert.That(room.Players.Count).IsEqualTo(1);
    }

    // ---- A bot is a seat, never a person ----

    [Test]
    public async Task A_bot_cant_be_sat_out()
    {
        var room = HostOnly(Stacked());
        var bot = room.AddBot(Alice, BotLevel.Balanced);

        ExpectRuleError(() => room.BenchPlayer(Alice, bot));
        await Assert.That(room.Players.Single(p => p.Id == bot).IsSpectator).IsFalse();
    }

    [Test]
    public async Task The_host_role_skips_over_bots()
    {
        var room = HostOnly(Stacked());
        room.AddBot(Alice, BotLevel.Balanced);   // seated before Bob
        room.Join(Bob, "Bob");

        room.Leave(Alice);

        await Assert.That(room.Host?.Id).IsEqualTo(Bob);
    }

    [Test]
    public async Task With_only_bots_left_nobody_is_host()
    {
        var room = HostOnly(Stacked());
        room.AddBot(Alice, BotLevel.Balanced);

        room.Leave(Alice);

        await Assert.That(room.Host).IsNull();
    }

    [Test]
    public async Task Bots_stay_behind_when_the_room_switches_game()
    {
        var room = HostOnly(Stacked());
        room.AddBot(Alice, BotLevel.Balanced);
        var next = Stacked();

        next.AdoptRoster(room.Players);

        await Assert.That(next.Players.Select(p => p.Id)).IsEquivalentTo(new[] { Alice });
    }

    // ---- Waiting on a bot ----

    [Test]
    public async Task The_round_waits_on_a_bot_until_it_is_stepped()
    {
        var (room, first, second) = WithTwoBots(Num(5), Num(1), Num(2));

        await Assert.That(room.Round!.CurrentPlayerId).IsEqualTo(first);
        await Assert.That(room.WaitingOnBot).IsTrue();

        room.StepBot();   // an easy line: it hits, and the turn moves on to the next bot

        await Assert.That(room.LineOf(first).Cards.Count).IsEqualTo(2);
        await Assert.That(room.Round.CurrentPlayerId).IsEqualTo(second);
        await Assert.That(room.WaitingOnBot).IsTrue();
    }

    [Test]
    public async Task A_bots_card_waits_for_it_to_pick_a_target()
    {
        var (room, first, _) = WithTwoBots(Freeze, Num(1), Num(2));   // the first bot is dealt a Freeze

        await Assert.That(room.PendingChoice?.ChooserId).IsEqualTo(first);
        await Assert.That(room.WaitingOnBot).IsTrue();

        room.StepBot();

        await Assert.That(room.PendingChoice).IsNull();
        await Assert.That(room.Round!.Hands.Values.Count(h => h.Status == RoundStatus.Frozen)).IsEqualTo(1);
    }

    [Test]
    public async Task Stepping_when_no_bot_is_owed_a_move_does_nothing()
    {
        var (room, first, second) = WithTwoBots(Num(5), Num(1), Num(2));
        room.StepBot();
        room.StepBot();   // now Alice's turn

        await Assert.That(room.Round!.CurrentPlayerId).IsEqualTo(Alice);
        await Assert.That(room.WaitingOnBot).IsFalse();

        room.StepBot();

        await Assert.That(room.Round.CurrentPlayerId).IsEqualTo(Alice);
        await Assert.That(room.LineOf(Alice).Cards.Count).IsEqualTo(1);
        await Assert.That(new[] { first, second }).DoesNotContain(room.Round.CurrentPlayerId!.Value);
    }

    [Test]
    public async Task Bots_wait_for_a_person_to_be_watching()
    {
        var (room, first, _) = WithTwoBots(Num(5), Num(1), Num(2));

        room.PlayerDisconnected(Alice);
        await Assert.That(room.WaitingOnBot).IsFalse();

        room.StepBot();
        await Assert.That(room.LineOf(first).Cards.Count).IsEqualTo(1);   // didn't move

        room.PlayerConnected(Alice);
        await Assert.That(room.WaitingOnBot).IsTrue();
    }

    [Test]
    public async Task A_bot_has_no_turn_timer()
    {
        var room = HostOnly(Stacked(Num(5), Num(1), Num(2)));
        room.SetTurnTimer(Alice, 30);
        room.AddBot(Alice, BotLevel.Balanced);
        room.AddBot(Alice, BotLevel.Balanced);
        room.StartGame(Alice);

        await Assert.That(room.Round!.TurnDeadline).IsNull();
    }

    [Test]
    public async Task What_a_bot_sees_is_the_table_and_the_standings_only()
    {
        var (room, first, second) = WithTwoBots(Num(5), Num(1), Num(2));

        var table = room.SnapshotFor(first);

        await Assert.That(table.Me).IsEqualTo(first);
        await Assert.That(table.Seats.Select(s => s.Id)).IsEquivalentTo(new[] { first, second, Alice });
        await Assert.That(table.Mine.Numbers).IsEquivalentTo(new[] { 5 });
        await Assert.That(table.Decks).IsEqualTo(1);
    }
}
