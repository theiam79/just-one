using static Party.CockroachPoker.Tests.TestGame;

namespace Party.CockroachPoker.Tests;

/// <summary>
/// Tests for the test helper, which is not as odd as it sounds.
/// </summary>
/// <remarks>
/// Every other file in this project asks the interleaver for a hand and then asserts something
/// about what follows. If the interleaver quietly dealt Alice's rats to Bob, or slipped a fourth
/// rat in as padding, those tests would keep passing while testing something nobody wrote them
/// for. So the deal is pinned here, at every table size, and so is the one helper that plays
/// rounds on a test's behalf.
/// </remarks>
public class TestGameTests
{
    /// <summary>Seat n asks for n + 1 of the nth creature, which is enough to tell the seats apart.</summary>
    private static Creature[][] Ladder(int seats) =>
        [.. Enumerable.Range(0, seats).Select(seat => Enumerable.Repeat(Creatures.All[seat], seat + 1).ToArray())];

    [Test]
    [Arguments(3)]
    [Arguments(4)]
    [Arguments(5)]
    [Arguments(6)]
    public async Task Each_seat_is_dealt_the_hand_it_asked_for(int seats)
    {
        var hands = Ladder(seats);
        var room = Started(hands);

        for (var seat = 0; seat < seats; seat++)
        {
            var dealt = room.HandOf(Seats[seat].Id).Take(hands[seat].Length).Select(c => c.Creature);
            await Assert.That(dealt).IsEquivalentTo(hands[seat]);
        }
    }

    [Test]
    [Arguments(3)]
    [Arguments(4)]
    [Arguments(5)]
    [Arguments(6)]
    public async Task Padding_never_adds_a_creature_a_test_named(int seats)
    {
        var hands = Ladder(seats);
        var room = Started(hands);

        // A test that asks for three rats is counting on there being three: a fourth arriving as
        // filler would make every set-completion test in the suite mean something else.
        for (var seat = 0; seat < seats; seat++)
        {
            var creature = Creatures.All[seat];
            var everywhere = Seats.Take(seats).Sum(s => room.Held(s.Id, creature));
            await Assert.That(everywhere).IsEqualTo(seat + 1);
        }
    }

    [Test]
    public async Task Head_to_head_deals_the_named_hands_behind_the_removed_ten()
    {
        Creature[] removed = [.. Enumerable.Repeat(Spider, CockroachPokerDeck.HeadToHeadRemoval)];
        var room = Started2(removed, [Rat, Rat, Rat], [Bat, Bat]);

        await Assert.That(room.RemovedCount).IsEqualTo(10);
        await Assert.That(room.HandOf(Alice).Take(3).Select(c => c.Creature)).IsEquivalentTo(new[] { Rat, Rat, Rat });
        await Assert.That(room.HandOf(Bob).Take(2).Select(c => c.Creature)).IsEquivalentTo(new[] { Bat, Bat });

        // The spiders were named for the removal, so none of them can have reached a hand.
        await Assert.That(room.Held(Alice, Spider)).IsEqualTo(0);
        await Assert.That(room.Held(Bob, Spider)).IsEqualTo(0);
        await Assert.That(room.Held(Alice, Rat) + room.Held(Bob, Rat)).IsEqualTo(3);
    }

    [Test]
    public async Task The_stacked_deal_still_deals_the_whole_deck()
    {
        var room = Started3([Rat], [Bat], [Fly]);

        var held = room.Order.Sum(room.HandCount);
        await Assert.That(held).IsEqualTo(CockroachPokerDeck.CardsPerDeck);
    }

    [Test]
    public async Task The_first_choice_random_makes_Alice_the_leader()
    {
        var room = Started3([Rat], [Bat], [Fly]);

        await Assert.That(room.LeaderId).IsEqualTo(Alice);
        await Assert.That(room.Phase).IsEqualTo(CockroachPokerPhase.Offering);
    }

    [Test]
    public async Task Landing_a_card_on_somebody_else_puts_it_in_front_of_them()
    {
        var room = Started3([Rat, Rat], [Bat], [Fly]);
        room.Land(Alice, Bob, Rat);

        await Assert.That(room.Piled(Bob, Rat)).IsEqualTo(1);
        await Assert.That(room.PileOf(Alice)).IsEmpty();
        await Assert.That(room.LeaderId).IsEqualTo(Bob);
        await Assert.That(room.Phase).IsEqualTo(CockroachPokerPhase.Offering);
    }

    [Test]
    public async Task Landing_a_card_on_the_giver_keeps_the_lead_where_it_is()
    {
        // The lead follows the card, so landing twice on the same player needs the second round to
        // come back to whoever it just went to.
        var room = Started3([Rat], [Bat, Bat, Bat], [Fly]);
        room.Land(Alice, Bob, Rat);
        room.Land(Bob, Bob, Bat);
        room.Land(Bob, Bob, Bat);

        await Assert.That(room.Piled(Bob, Rat)).IsEqualTo(1);
        await Assert.That(room.Piled(Bob, Bat)).IsEqualTo(2);
        await Assert.That(room.LeaderId).IsEqualTo(Bob);
    }

    [Test]
    public async Task Landing_spends_exactly_one_card_from_the_giver()
    {
        var room = Started3([Rat, Rat], [Bat], [Fly]);
        var before = room.HandCount(Alice);
        room.Land(Alice, Bob, Rat);

        await Assert.That(room.HandCount(Alice)).IsEqualTo(before - 1);
        await Assert.That(room.HandCount(Bob)).IsEqualTo(21);
    }

    [Test]
    public async Task A_hand_bigger_than_the_seat_gets_is_refused_rather_than_silently_trimmed()
    {
        // Twenty-two is seat zero's share of sixty-four across three; twenty-three is not.
        var tooMany = Enumerable.Repeat(Rat, 23).ToArray();

        var error = Assert.Throws<InvalidOperationException>(() => Started3(tooMany, [Bat], [Fly]));

        await Assert.That(error!.Message).Contains("asked for 23");
    }

    [Test]
    public async Task A_deal_that_names_all_eight_creatures_has_nothing_left_to_pad_with()
    {
        Creature[] everything = [.. Creatures.All];

        var error = Assert.Throws<InvalidOperationException>(() => Started3(everything, [], []));

        await Assert.That(error!.Message).Contains("at least one creature unnamed");
    }

    [Test]
    public async Task The_scripted_random_plays_its_sequence_and_then_takes_the_first_option()
    {
        var rng = new Scripted(2, 1);

        await Assert.That(rng.Next(3)).IsEqualTo(2);
        await Assert.That(rng.Next(3)).IsEqualTo(1);
        await Assert.That(rng.Next(3)).IsEqualTo(0);
    }
}
