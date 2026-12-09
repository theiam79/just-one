using static Party.NahMate.Tests.TestGame;

namespace Party.NahMate.Tests;

/// <summary>Late arrivals, departures, people sitting out, and the decision clock.</summary>
public class RosterTests
{
    [Test]
    public async Task Someone_arriving_mid_game_watches_until_the_next_one()
    {
        var room = Started(3, 20, 21);
        room.Join(Dave, "Dave");
        room.PlayerConnected(Dave);

        await Assert.That(room.Players.Single(p => p.Id == Dave).IsSpectator).IsTrue();
        await Assert.That(room.Order).DoesNotContain(Dave);

        room.Take(Alice);
        room.Take(Alice);
        room.PlayAgain(Alice);
        room.StartGame(Alice);

        await Assert.That(room.Order).Contains(Dave);
    }

    [Test]
    public async Task An_away_player_says_nah_while_they_have_chips()
    {
        var room = Started(3, 20, 21);
        room.PlayerDisconnected(Bob);

        room.Pass(Alice);

        await Assert.That(ChipsOf(room, Bob)).IsEqualTo(10);
        await Assert.That(room.TurnId).IsEqualTo(Carol);
        await Assert.That(room.Pot).IsEqualTo(2);
    }

    [Test]
    public async Task An_away_player_with_no_chips_takes_it()
    {
        var room = Started(3, 20, 21);
        for (var i = 0; i < 11; i++)
        {
            room.Pass(Alice);
            room.Pass(Bob);
            room.Pass(Carol);
        }

        room.PlayerDisconnected(Alice);

        await Assert.That(room.CardsOf(Alice)).IsEquivalentTo([20]);
        // Then it's Alice's go on 21 with 33 chips: she says nah and it moves on to Bob.
        await Assert.That(room.CurrentCard).IsEqualTo(21);
        await Assert.That(room.TurnId).IsEqualTo(Bob);
        await Assert.That(room.Feed.OfType<Party.Core.NarrationEntry>().Last().Category).IsEqualTo(NahMateLogKind.Away);
    }

    [Test]
    public async Task A_player_who_leaves_keeps_their_cards_and_is_still_scored()
    {
        var room = Started(3, 20, 21);
        room.Take(Alice);
        room.Leave(Alice);

        await Assert.That(room.Order).Contains(Alice);
        await Assert.That(room.TurnId).IsEqualTo(Bob);   // Alice passed automatically on 21

        room.Take(Bob);
        await Assert.That(room.Standings.Select(s => s.Id)).Contains(Alice);
    }

    [Test]
    public async Task A_player_sat_out_at_the_screen_is_played_for()
    {
        var room = Started(3, 20, 21);
        room.Pass(Alice);
        room.BenchPlayer(Alice, Bob);

        await Assert.That(room.TurnId).IsEqualTo(Carol);
        await Assert.That(ChipsOf(room, Bob)).IsEqualTo(10);
    }

    [Test]
    public async Task Nobody_connected_freezes_the_game()
    {
        var room = Started(3, 20, 21);
        room.PlayerDisconnected(Bob);
        room.PlayerDisconnected(Carol);
        room.PlayerDisconnected(Alice);

        await Assert.That(room.TurnId).IsEqualTo(Alice);
        await Assert.That(room.Pot).IsEqualTo(0);
        await Assert.That(ChipsOf(room, Alice)).IsEqualTo(11);
    }

    [Test]
    public async Task Running_out_of_time_plays_for_you()
    {
        var clock = new TestClock();
        var room = Lobby(3, Deck(20, 21), clock);
        room.SetDecisionTimer(Alice, 30);
        room.StartGame(Alice);

        var deadline = room.DecisionDeadline!.Value;
        await Assert.That(deadline).IsEqualTo(clock.Now.AddSeconds(30));

        room.DecisionTimeUp(Alice, deadline);   // early: ignored
        await Assert.That(room.TurnId).IsEqualTo(Alice);

        clock.Advance(TimeSpan.FromSeconds(30));
        room.DecisionTimeUp(Alice, deadline);

        await Assert.That(room.TurnId).IsEqualTo(Bob);
        await Assert.That(ChipsOf(room, Alice)).IsEqualTo(10);
        await Assert.That(room.DecisionDeadline).IsEqualTo(clock.Now.AddSeconds(30));
    }

    [Test]
    public async Task A_bystander_reconnecting_does_not_reset_the_clock()
    {
        var clock = new TestClock();
        var room = Lobby(3, Deck(20, 21), clock);
        room.SetDecisionTimer(Alice, 30);
        room.StartGame(Alice);
        var deadline = room.DecisionDeadline;

        clock.Advance(TimeSpan.FromSeconds(10));
        room.PlayerDisconnected(Carol);
        room.PlayerConnected(Carol);

        await Assert.That(room.DecisionDeadline).IsEqualTo(deadline);
    }

    [Test]
    public async Task The_timer_is_a_lobby_setting_within_bounds()
    {
        var room = Lobby(3);

        await Assert.That(() => room.SetDecisionTimer(Alice, 5)).Throws<Party.Core.GameRuleException>();
        await Assert.That(() => room.SetDecisionTimer(Bob, 30)).Throws<Party.Core.GameRuleException>();

        room.StartGame(Alice);
        await Assert.That(() => room.SetDecisionTimer(Alice, 30)).Throws<Party.Core.GameRuleException>();
    }
}
