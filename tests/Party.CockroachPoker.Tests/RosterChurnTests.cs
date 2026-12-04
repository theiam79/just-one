using static Party.CockroachPoker.Tests.TestGame;

namespace Party.CockroachPoker.Tests;

/// <summary>
/// What a game does while the roster moves under it. There is always exactly one person everyone
/// else is waiting on, so this game cannot shrug any of it off.
/// </summary>
/// <remarks>
/// The answer is the same one every time, and it is a rules answer rather than a roster answer:
/// <c>Order</c> is frozen at the deal and is the authority afterwards. Sitting somebody out does
/// not take their hand, their pile or their place in the chain, so the arithmetic every player is
/// doing at the table — who can still be passed to, how close somebody is to four — never moves
/// under them because of something that happened to a wifi connection.
/// <para>
/// The invariant underneath all of it is that the 64 cards are conserved. A player whose cards
/// vanished when they walked out would take a rat count with them, and a player who could not be
/// handed a card could not lose, which in a one-loser game would make walking away the winning
/// move. So churn moves seats around and never moves a card.
/// </para>
/// </remarks>
public class RosterChurnTests
{
    /// <summary>Every card in the game, wherever it currently is. Always 64.</summary>
    private static int CardsAccountedFor(CockroachPokerRoom room) =>
        room.Order.Sum(id => room.HandCount(id) + room.FaceUpOf(id).Count)
        + (room.CardInFlight ? 1 : 0)
        + room.RemovedCount;

    [Test]
    public async Task Sitting_out_a_holder_who_is_still_connected_plays_their_card_for_them()
    {
        // Their tab is open but they've walked off: connected, yet nobody is going to answer.
        var room = StartedWith(new Scripted(0), [Rat], [], []);
        room.Offer(Alice, room.CardOf(Alice, Rat), Bob, Rat);
        await Assert.That(room.WaitingOn).IsEqualTo(Bob);

        room.BenchPlayer(Alice, Bob);

        await Assert.That(room.LastResolution!.CallerId).IsEqualTo(Bob);
    }

    [Test]
    public async Task Once_back_a_player_sat_out_at_the_screen_is_asked_again()
    {
        var room = StartedWith(new Scripted(0), [Rat, Rat], [], []);
        room.BenchPlayer(Alice, Bob);
        room.ReturnFromBench(Bob, Bob);
        room.Offer(Alice, room.CardOf(Alice, Rat), Bob, Rat);

        await Assert.That(room.WaitingOn).IsEqualTo(Bob);
    }

    [Test]
    public async Task Sitting_out_the_holder_changes_nothing_because_dropping_already_played_for_them()
    {
        // Going away is itself what hands the decision to the table — so by the time the host sits
        // an away player out, the round is over. For them, sitting out is the host tidying up.
        var room = StartedWith(new Scripted(0), [Rat], [], []);
        room.Offer(Alice, room.CardOf(Alice, Rat), Bob, Rat);
        room.PlayerDisconnected(Bob);

        var round = room.RoundNumber;
        await Assert.That(room.LastResolution!.CallerId).IsEqualTo(Bob);

        room.BenchPlayer(Alice, Bob);

        await Assert.That(room.RoundNumber).IsEqualTo(round);
        await Assert.That(room.Phase).IsEqualTo(CockroachPokerPhase.Offering);
        await Assert.That(room.LastResolution.CallerId).IsEqualTo(Bob);
        await Assert.That(room.Logged(
            CockroachPokerLogKind.Info,
            "Bob is sitting out — the table plays their cards.")).IsTrue();
    }

    [Test]
    public async Task Sitting_out_the_leader_is_the_same_story_and_anyone_may_do_it()
    {
        var room = StartedWith(new Scripted(2, 1, 3), [Roach, Bat, Fly], [], []);

        room.PlayerDisconnected(Alice);   // her offer is made for her the moment she drops
        await Assert.That(room.Phase).IsEqualTo(CockroachPokerPhase.Responding);
        await Assert.That(room.Pass!.HolderId).IsEqualTo(Carol);

        // Alice is the host and Alice is the one who has gone, so Bob may drive rather than let
        // the room sit there with a button nobody can press.
        room.BenchPlayer(Bob, Alice);

        await Assert.That(room.Players.Single(p => p.Id == Alice).IsSpectator).IsTrue();
        await Assert.That(room.Order).Contains(Alice);
        await Assert.That(room.Pass!.HolderId).IsEqualTo(Carol);
        await Assert.That(room.WaitingOn).IsEqualTo(Carol);
    }

    [Test]
    public async Task A_leaver_keeps_their_seat_their_cards_and_their_place_in_the_game()
    {
        var room = Started3([Rat], [Toad], []);
        var hand = room.HandOf(Bob).Select(c => c.Id).ToArray();

        room.Leave(Bob);

        await Assert.That(room.Players.Count).IsEqualTo(3);
        await Assert.That(room.Players.Single(p => p.Id == Bob).IsSpectator).IsTrue();
        await Assert.That(room.Order).Contains(Bob);
        await Assert.That(room.HandOf(Bob).Select(c => c.Id)).IsEquivalentTo(hand);
        await Assert.That(room.Logged(
            CockroachPokerLogKind.Info,
            "Bob is sitting out — the table plays their cards.")).IsTrue();

        // And he is still somewhere a card can go, which is the point of keeping the seat.
        room.Offer(Alice, room.CardOf(Alice, Rat), Bob, Rat);
        await Assert.That(room.Pass!.HolderId).IsEqualTo(Bob);
    }

    [Test]
    public async Task A_leaver_in_the_lobby_frees_the_seat_for_somebody_else()
    {
        var room = Lobby(6);

        room.Leave(Frank);

        await Assert.That(room.Players.Count).IsEqualTo(5);
        room.Join(Guid.NewGuid(), "Gary");   // the sixth chair is genuinely free
        await Assert.That(room.Players.Count).IsEqualTo(6);
    }

    [Test]
    public async Task A_benched_player_who_comes_back_answers_for_themselves_again()
    {
        var room = Started3([Rat], [], []);
        room.PlayerDisconnected(Bob);
        room.BenchPlayer(Alice, Bob);
        room.PlayerConnected(Bob);

        await Assert.That(room.Players.Single(p => p.Id == Bob).IsSpectator).IsFalse();

        room.Offer(Alice, room.CardOf(Alice, Rat), Bob, Rat);

        // Nobody played it for him: the room is waiting, and the call is his.
        await Assert.That(room.Phase).IsEqualTo(CockroachPokerPhase.Responding);
        await Assert.That(room.WaitingOn).IsEqualTo(Bob);
        room.Call(Bob, believed: true);
        await Assert.That(room.Piled(Alice, Rat)).IsEqualTo(1);
    }

    [Test]
    public async Task The_bench_re_arms_if_they_drop_again_and_the_table_plays_for_them_again()
    {
        // A flaky circuit must not quietly put somebody back in charge of their own decisions.
        var room = StartedWith(new Scripted(0), [Rat], [], []);
        room.PlayerDisconnected(Bob);
        room.BenchPlayer(Alice, Bob);
        room.PlayerConnected(Bob);
        room.PlayerDisconnected(Bob);

        await Assert.That(room.Players.Single(p => p.Id == Bob).IsSpectator).IsTrue();

        room.Offer(Alice, room.CardOf(Alice, Rat), Bob, Rat);

        await Assert.That(room.LastResolution!.CallerId).IsEqualTo(Bob);
        await Assert.That(room.Piled(Alice, Rat)).IsEqualTo(1);
    }

    [Test]
    public async Task All_sixty_four_cards_are_still_there_however_the_roster_churns()
    {
        var room = StartedWith(new Scripted(), [Toad], [], [], []);
        await Assert.That(CardsAccountedFor(room)).IsEqualTo(CockroachPokerDeck.CardsPerDeck);

        room.Join(Erin, "Erin");           // a latecomer, with no cards to add or take away
        room.PlayerConnected(Erin);
        await Assert.That(CardsAccountedFor(room)).IsEqualTo(CockroachPokerDeck.CardsPerDeck);

        room.PlayerDisconnected(Dave);
        room.BenchPlayer(Alice, Dave);     // sat out, still holding sixteen
        await Assert.That(CardsAccountedFor(room)).IsEqualTo(CockroachPokerDeck.CardsPerDeck);

        room.Offer(Alice, room.CardOf(Alice, Toad), Bob, Rat);   // one card between hands
        await Assert.That(CardsAccountedFor(room)).IsEqualTo(CockroachPokerDeck.CardsPerDeck);

        room.PassItOn(Bob, peek: true);
        room.PlayerConnected(Dave);        // back mid-chain, and back in the game
        await Assert.That(CardsAccountedFor(room)).IsEqualTo(CockroachPokerDeck.CardsPerDeck);

        room.HandOn(Bob, Carol, Bat);
        room.Leave(Carol);                 // walks out holding it
        await Assert.That(CardsAccountedFor(room)).IsEqualTo(CockroachPokerDeck.CardsPerDeck);

        room.Call(Carol, believed: false);
        await Assert.That(CardsAccountedFor(room)).IsEqualTo(CockroachPokerDeck.CardsPerDeck);

        room.PlayerDisconnected(Bob);      // and the table plays the next one for him
        await Assert.That(CardsAccountedFor(room)).IsEqualTo(CockroachPokerDeck.CardsPerDeck);

        // Through all of that the game is the four people who were dealt in, and nobody else.
        await Assert.That(room.Order).IsEquivalentTo(new[] { Alice, Bob, Carol, Dave });
        await Assert.That(room.HandCount(Erin)).IsEqualTo(0);
    }

    [Test]
    public async Task Churn_never_moves_a_pile_or_a_hand_from_one_seat_to_another()
    {
        // The narrower half of the invariant above: cards are conserved per seat, not just in
        // total, so a seat emptying out cannot quietly top somebody else's rat count up.
        var room = Started3([Rat], [Toad, Toad], []);
        room.Land(Alice, Bob, Rat);

        var carol = room.HandOf(Carol).Select(c => c.Id).ToArray();
        var bobsPile = room.PileOf(Bob).Select(c => c.Id).ToArray();

        room.PlayerDisconnected(Carol);
        room.BenchPlayer(Alice, Carol);
        room.PlayerConnected(Carol);
        room.Leave(Carol);

        await Assert.That(room.HandOf(Carol).Select(c => c.Id)).IsEquivalentTo(carol);
        await Assert.That(room.PileOf(Bob).Select(c => c.Id)).IsEquivalentTo(bobsPile);
        await Assert.That(room.Piled(Bob, Rat)).IsEqualTo(1);
        await Assert.That(room.Piled(Alice, Rat)).IsEqualTo(0);
    }
}
