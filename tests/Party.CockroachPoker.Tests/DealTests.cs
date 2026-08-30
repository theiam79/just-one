using Party.Core;
using static Party.CockroachPoker.Tests.TestGame;

namespace Party.CockroachPoker.Tests;

/// <summary>
/// The deal, which is the whole of the game's setup: there is no draw pile, no discard and no
/// second deal, so every card anybody will ever play is in somebody's hand before the first offer.
/// </summary>
/// <remarks>
/// The counts matter more here than they look. Hand sizes are public — you can count a hand across
/// a table — and running out of cards is one of the two ways to lose, so an uneven deal is a real
/// handicap rather than a rounding detail. It goes round one card at a time from the leader, which
/// is the only division nobody has to have explained to them.
/// </remarks>
public class DealTests
{
    private static string[] Info(CockroachPokerRoom room) =>
        [.. room.Feed.OfType<NarrationEntry>()
                .Where(e => e.Category == CockroachPokerLogKind.Info)
                .Select(e => e.Text)];

    private static CockroachPokerRoom Start(int players, Random? rng = null)
    {
        var room = Lobby(players, rng);
        room.StartGame(Alice);
        return room;
    }

    [Test]
    [Arguments(3)]
    [Arguments(4)]
    [Arguments(5)]
    [Arguments(6)]
    public async Task Every_card_ends_up_in_a_hand(int players)
    {
        var room = Start(players);

        await Assert.That(room.Order.Sum(room.HandCount)).IsEqualTo(64);
        await Assert.That(room.RemovedCount).IsEqualTo(0);
    }

    [Test]
    public async Task Head_to_head_ten_go_out_of_the_game_and_the_rest_are_dealt()
    {
        var room = Start(2);

        await Assert.That(room.RemovedCount).IsEqualTo(10);
        await Assert.That(room.Order.Sum(room.HandCount)).IsEqualTo(54);
    }

    [Test]
    [Arguments(2, new[] { 27, 27 })]
    [Arguments(3, new[] { 22, 21, 21 })]
    [Arguments(4, new[] { 16, 16, 16, 16 })]
    [Arguments(5, new[] { 13, 13, 13, 13, 12 })]
    [Arguments(6, new[] { 11, 11, 11, 11, 10, 10 })]
    public async Task Hands_come_out_the_size_the_table_makes_them(int players, int[] expected)
    {
        var room = Start(players);

        await Assert.That(room.Order.Select(room.HandCount).SequenceEqual(expected)).IsTrue();
    }

    [Test]
    public async Task The_odd_cards_land_on_the_leader_and_the_seats_after_them()
    {
        // Sixty-four across six is ten each and four over, and the deal walks round from the
        // leader, so the four extras are the first four seats it reaches.
        var room = Start(6);

        await Assert.That(room.LeaderId).IsEqualTo(room.Order[0]);
        await Assert.That(room.Order.Take(4).Select(room.HandCount).All(n => n == 11)).IsTrue();
        await Assert.That(room.Order.Skip(4).Select(room.HandCount).All(n => n == 10)).IsTrue();
    }

    [Test]
    [Arguments(2)]
    [Arguments(3)]
    [Arguments(4)]
    [Arguments(5)]
    [Arguments(6)]
    public async Task Nobody_is_dealt_nothing(int players)
    {
        var room = Start(players);

        await Assert.That(room.Order.All(id => room.HandCount(id) > 0)).IsTrue();
    }

    [Test]
    public async Task The_leader_is_one_of_the_seats_and_the_table_is_told_who()
    {
        // The third seat, so it can't be mistaken for a default of "the host goes first".
        var room = Start(3, new Scripted(2));

        await Assert.That(room.LeaderId).IsEqualTo(Carol);
        await Assert.That(Info(room).Any(line => line.EndsWith("Carol leads."))).IsTrue();
    }

    [Test]
    public async Task The_threshold_is_fixed_by_the_seat_count_at_the_deal()
    {
        await Assert.That(Start(2).SetThreshold).IsEqualTo(5);
        await Assert.That(Start(3).SetThreshold).IsEqualTo(4);
    }

    [Test]
    public async Task The_game_opens_with_the_leader_offering()
    {
        var room = Start(3);

        await Assert.That(room.Phase).IsEqualTo(CockroachPokerPhase.Offering);
        await Assert.That(room.RoundNumber).IsEqualTo(1);
        await Assert.That(room.WaitingOn).IsEqualTo(room.LeaderId);
        await Assert.That(room.Pass).IsNull();
    }

    [Test]
    public async Task Order_is_the_seats_as_they_were_when_the_game_started()
    {
        var room = Start(3);

        await Assert.That(room.Order.SequenceEqual(new[] { Alice, Bob, Carol })).IsTrue();
    }

    [Test]
    public async Task The_room_the_app_actually_builds_deals_a_real_deck()
    {
        // Every other test in this project hands the room a deck it stacked. Standard is the
        // constructor RoomManager calls, and the only place the shuffle and the deal are wired
        // together — so if that wiring were wrong, nothing else here would notice.
        var room = CockroachPokerRoom.Standard("TEST", new Random(20260830));
        room.Seat(4);
        room.StartGame(Alice);

        await Assert.That(room.Order.Sum(room.HandCount)).IsEqualTo(CockroachPokerDeck.CardsPerDeck);
        await Assert.That(room.Order.SelectMany(room.HandOf).Select(c => c.Id).Distinct().Count())
            .IsEqualTo(CockroachPokerDeck.CardsPerDeck);
        foreach (var creature in Creatures.All)
        {
            await Assert.That(room.Order.Sum(id => room.Held(id, creature)))
                .IsEqualTo(CockroachPokerDeck.CopiesPerCreature);
        }
    }

    [Test]
    public async Task Two_is_the_fewest_that_can_play()
    {
        var room = Lobby(1);

        var error = ExpectRuleError(() => room.StartGame(Alice));

        await Assert.That(error.Message).IsEqualTo("Need at least 2 players to start.");
    }

    [Test]
    public async Task A_deck_too_small_to_go_round_is_refused()
    {
        // Unreachable with any real deck; it is here because the guard is the only thing standing
        // between a mis-wired deck factory and a hand that was silently dealt nothing.
        var room = Room(Deck(Rat, Bat), 3);

        var error = ExpectRuleError(() => room.StartGame(Alice));

        await Assert.That(error.Message).IsEqualTo("There aren't enough cards to deal everyone a hand.");
    }
}
