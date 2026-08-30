using Party.Core;

using static Party.CockroachPoker.Tests.TestGame;

namespace Party.CockroachPoker.Tests;

/// <summary>
/// Who is at this table, and when the answer is allowed to change.
/// </summary>
/// <remarks>
/// Two to six, because the box says so and because the cap is the chain rather than the deck: at
/// six, one card already makes five people sit through five decisions before anybody is forced to
/// call. Two is a real game rather than a degenerate one — the printed head-to-head variant — and
/// it is the only game in this app two people can play.
/// <para>
/// The whole deck is dealt before anybody acts, so there is nothing to deal a latecomer: they
/// watch until the next game. That single fact is what <c>DealsInNewPlayers</c> says and what
/// every "joined mid-game" case below is really testing. Its twin, <c>SeatsAreFree</c>, says that
/// a seat is only given up when there are no cards pointing at it.
/// </para>
/// </remarks>
public class RosterTests
{
    /// <summary>
    /// A finished game: four rats in front of Bob. On a deck of nothing but rats, so the room can
    /// go on to deal a differently-sized table afterwards.
    /// </summary>
    private static CockroachPokerRoom Finished()
    {
        var room = StartedOn(Deck([.. Enumerable.Repeat(Rat, CockroachPokerDeck.CardsPerDeck)]), 3);
        room.Land(Alice, Bob, Rat);
        room.Land(Bob, Bob, Rat);
        room.Land(Bob, Bob, Rat);
        room.Land(Bob, Bob, Rat);
        return room;
    }

    [Test]
    public async Task Two_at_the_table_is_a_game()
    {
        var room = Lobby(2);

        room.StartGame(Alice);

        await Assert.That(room.Phase).IsEqualTo(CockroachPokerPhase.Offering);
        await Assert.That(room.Order).IsEquivalentTo(new[] { Alice, Bob });
    }

    [Test]
    public async Task The_table_seats_six_and_the_seventh_is_turned_away()
    {
        var room = Lobby(6);

        var error = ExpectRuleError(() => room.Join(Guid.NewGuid(), "Gary"));

        await Assert.That(error.Message).IsEqualTo("This room is full (6 players max).");
        room.StartGame(Alice);
        await Assert.That(room.Order.Count).IsEqualTo(CockroachPokerRoom.MaxPlayers);
    }

    [Test]
    public async Task Joining_after_the_deal_means_watching_until_the_next_game()
    {
        var room = Started3([Rat], [], []);

        room.Join(Dave, "Dave");
        room.PlayerConnected(Dave);

        await Assert.That(room.Players.Single(p => p.Id == Dave).IsSpectator).IsTrue();
        await Assert.That(room.Order).DoesNotContain(Dave);
        await Assert.That(room.HandOf(Dave)).IsEmpty();
        await Assert.That(room.HandCount(Dave)).IsEqualTo(0);

        // And a seat that was never dealt in is not somewhere a card can go.
        var error = ExpectRuleError(() => room.Offer(Alice, room.CardOf(Alice, Rat), Dave, Rat));
        await Assert.That(error.Message).IsEqualTo("They're not in this game.");
    }

    [Test]
    public async Task Rejoining_keeps_your_seat_your_cards_and_your_place()
    {
        var room = Started3([Rat], [], []);

        room.Join(Bob, "Bobby");   // same person, second tab, new spelling

        await Assert.That(room.Players.Count).IsEqualTo(3);
        await Assert.That(room.Players.Single(p => p.Id == Bob).Name).IsEqualTo("Bobby");
        await Assert.That(room.Players.Single(p => p.Id == Bob).IsSpectator).IsFalse();
        await Assert.That(room.Order).Contains(Bob);
        await Assert.That(room.HandCount(Bob)).IsEqualTo(21);
    }

    [Test]
    public async Task Somebody_who_arrives_once_it_is_over_is_dealt_into_the_next_one()
    {
        var room = Finished();

        room.Join(Dave, "Dave");
        room.PlayerConnected(Dave);

        // The game is over but the cards are still on the table, so he is still watching.
        await Assert.That(room.Players.Single(p => p.Id == Dave).IsSpectator).IsTrue();

        room.PlayAgain(Alice);
        await Assert.That(room.Players.Single(p => p.Id == Dave).IsSpectator).IsFalse();

        room.StartGame(Alice);
        await Assert.That(room.Order).Contains(Dave);
        await Assert.That(room.HandCount(Dave)).IsEqualTo(16);
    }

    [Test]
    public async Task Leaving_the_lobby_gives_the_seat_back()
    {
        var room = Lobby3();

        room.Leave(Bob);

        await Assert.That(room.Players.Count).IsEqualTo(2);
    }

    [Test]
    public async Task Leaving_mid_game_keeps_the_seat_because_the_cards_still_point_at_it()
    {
        var room = Started3([Rat], [Toad], []);

        room.Leave(Bob);

        await Assert.That(room.Players.Count).IsEqualTo(3);
        await Assert.That(room.Players.Single(p => p.Id == Bob).IsSpectator).IsTrue();
        await Assert.That(room.Order).Contains(Bob);
        await Assert.That(room.HandCount(Bob)).IsEqualTo(21);
    }

    [Test]
    public async Task Leaving_once_it_is_over_gives_the_seat_back_again()
    {
        var room = Finished();

        room.Leave(Bob);

        await Assert.That(room.Players.Count).IsEqualTo(2);
    }

    [Test]
    public async Task The_host_role_moves_on_when_the_host_leaves_the_lobby()
    {
        var room = Lobby3();

        room.Leave(Alice);

        await Assert.That(room.Host!.Id).IsEqualTo(Bob);
    }

    [Test]
    public async Task The_host_role_moves_on_mid_game_even_though_the_seat_stays()
    {
        var room = Started3([Rat], [], []);

        room.Leave(Alice);

        await Assert.That(room.Host!.Id).IsEqualTo(Bob);
        await Assert.That(room.Players.Count).IsEqualTo(3);
        await Assert.That(room.Order).Contains(Alice);
    }

    [Test]
    public async Task A_room_switched_in_from_a_twelve_seat_game_seats_six_and_the_rest_watch()
    {
        // Join caps the roster at six, but a room arriving from a bigger game does not go through
        // Join — so the cap has to hold here too, or six people would be dealt into a table of one.
        var incoming = Enumerable.Range(1, 12)
            .Select(i => new Player
            {
                Id = Guid.Parse($"00000000-0000-0000-0000-0000000002{i:D2}"),
                Name = $"P{i}",
                IsHost = i == 1,
            })
            .ToList();

        var room = Empty();
        room.AdoptRoster(incoming);
        foreach (var p in incoming)
        {
            room.PlayerConnected(p.Id);
        }

        await Assert.That(room.Players.Count).IsEqualTo(12);
        await Assert.That(room.Players.Count(p => !p.IsSpectator)).IsEqualTo(CockroachPokerRoom.MaxPlayers);
        await Assert.That(room.Host!.Id).IsEqualTo(incoming[0].Id);

        room.StartGame(incoming[0].Id);
        await Assert.That(room.Order.Count).IsEqualTo(CockroachPokerRoom.MaxPlayers);
        await Assert.That(room.Order.Sum(room.HandCount)).IsEqualTo(CockroachPokerDeck.CardsPerDeck);
        await Assert.That(incoming.Skip(6).All(p => room.HandCount(p.Id) == 0)).IsTrue();
    }

    [Test]
    public async Task A_player_benched_while_away_does_not_hold_a_seat_for_the_next_game()
    {
        var room = Lobby3();
        room.PlayerDisconnected(Carol);
        room.BenchPlayer(Alice, Carol);

        room.StartGame(Alice);

        await Assert.That(room.Order).IsEquivalentTo(new[] { Alice, Bob });
        // Two dealt in is the head-to-head game, and it is that deal — ten cards out, five of a
        // creature to lose — because the threshold is read off the seats that actually sat down.
        await Assert.That(room.SetThreshold).IsEqualTo(CockroachPokerRules.HeadToHeadThreshold);
        await Assert.That(room.RemovedCount).IsEqualTo(CockroachPokerDeck.HeadToHeadRemoval);
    }

    [Test]
    public async Task A_room_of_two_with_one_of_them_benched_cannot_start()
    {
        // Otherwise a "full" room starts a game nobody can play.
        var room = Lobby(2);
        room.PlayerDisconnected(Bob);
        room.BenchPlayer(Alice, Bob);

        var error = ExpectRuleError(() => room.StartGame(Alice));

        await Assert.That(error.Message).IsEqualTo("Need at least 2 players to start.");
    }

    [Test]
    public async Task A_benched_player_who_is_back_by_the_deal_is_dealt_in()
    {
        var room = Lobby3();
        room.PlayerDisconnected(Carol);
        room.BenchPlayer(Alice, Carol);
        room.PlayerConnected(Carol);

        room.StartGame(Alice);

        await Assert.That(room.Order).IsEquivalentTo(new[] { Alice, Bob, Carol });
        await Assert.That(room.Players.Single(p => p.Id == Carol).BenchedForInactivity).IsFalse();
    }
}
