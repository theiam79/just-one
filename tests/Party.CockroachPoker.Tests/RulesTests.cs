using static Party.CockroachPoker.Tests.TestGame;

namespace Party.CockroachPoker.Tests;

/// <summary>
/// The rules as arithmetic, away from the state machine.
/// </summary>
/// <remarks>
/// Every one of these is answerable from a scrap of paper, which is exactly why they are worth
/// pinning separately: <see cref="CockroachPokerRules.Taker"/> in particular is the most
/// often-mis-stated rule in this game, and a room test that happened to agree with a wrong version
/// of it would look like a passing test about passing cards.
/// </remarks>
public class RulesTests
{
    private static readonly Guid Claimant = Alice;
    private static readonly Guid Holder = Bob;

    [Test]
    public async Task Head_to_head_takes_five_of_a_creature()
    {
        await Assert.That(CockroachPokerRules.SetThresholdFor(2)).IsEqualTo(5);
    }

    [Test]
    [Arguments(3)]
    [Arguments(4)]
    [Arguments(5)]
    [Arguments(6)]
    public async Task Everything_else_takes_four(int seats)
    {
        await Assert.That(CockroachPokerRules.SetThresholdFor(seats)).IsEqualTo(4);
    }

    [Test]
    public async Task Believing_the_truth_is_right()
    {
        await Assert.That(CockroachPokerRules.CallIsRight(Rat, Rat, believed: true)).IsTrue();
    }

    [Test]
    public async Task Doubting_the_truth_is_wrong()
    {
        await Assert.That(CockroachPokerRules.CallIsRight(Rat, Rat, believed: false)).IsFalse();
    }

    [Test]
    public async Task Believing_a_lie_is_wrong()
    {
        await Assert.That(CockroachPokerRules.CallIsRight(Toad, Rat, believed: true)).IsFalse();
    }

    [Test]
    public async Task Doubting_a_lie_is_right()
    {
        await Assert.That(CockroachPokerRules.CallIsRight(Toad, Rat, believed: false)).IsTrue();
    }

    [Test]
    public async Task A_right_call_hands_the_card_to_whoever_last_spoke()
    {
        await Assert.That(CockroachPokerRules.Taker(callWasRight: true, Claimant, Holder)).IsEqualTo(Claimant);
    }

    [Test]
    public async Task A_wrong_call_leaves_the_card_with_the_caller()
    {
        await Assert.That(CockroachPokerRules.Taker(callWasRight: false, Claimant, Holder)).IsEqualTo(Holder);
    }

    [Test]
    public async Task The_taker_does_not_depend_on_who_started_the_chain()
    {
        // Stated the other way round on purpose: swap the two roles and the answer swaps with them,
        // which is what "the immediate claimant, never the original offerer" actually means.
        await Assert.That(CockroachPokerRules.Taker(callWasRight: true, Holder, Claimant)).IsEqualTo(Holder);
        await Assert.That(CockroachPokerRules.Taker(callWasRight: false, Holder, Claimant)).IsEqualTo(Claimant);
    }

    [Test]
    public async Task A_pile_is_grouped_and_counted_by_creature()
    {
        var piles = CockroachPokerRules.Piles([Rat, Toad, Rat, Bat, Rat, Toad]);

        await Assert.That(piles.Count).IsEqualTo(3);
        await Assert.That(piles[0]).IsEqualTo(new CreaturePile(Rat, 3));
        await Assert.That(piles[1]).IsEqualTo(new CreaturePile(Toad, 2));
        await Assert.That(piles[2]).IsEqualTo(new CreaturePile(Bat, 1));
    }

    [Test]
    public async Task Equal_piles_fall_into_creature_order_so_they_do_not_reshuffle_under_the_reader()
    {
        var piles = CockroachPokerRules.Piles([Toad, Toad, Bat, Bat]);

        await Assert.That(piles[0].Creature).IsEqualTo(Bat);
        await Assert.That(piles[1].Creature).IsEqualTo(Toad);
    }

    [Test]
    public async Task An_empty_pile_groups_into_nothing()
    {
        await Assert.That(CockroachPokerRules.Piles([]).Count).IsEqualTo(0);
        await Assert.That(CockroachPokerRules.Biggest([])).IsEqualTo(0);
    }

    [Test]
    public async Task Biggest_is_the_commonest_creature_not_the_number_of_kinds()
    {
        await Assert.That(CockroachPokerRules.Biggest([Rat, Rat, Bat, Fly, Toad])).IsEqualTo(2);
    }

    [Test]
    public async Task A_pile_one_short_completes_no_set()
    {
        await Assert.That(CockroachPokerRules.CompletedSet([Rat, Rat, Rat], 4)).IsNull();
    }

    [Test]
    public async Task A_pile_at_the_threshold_completes_a_set()
    {
        await Assert.That(CockroachPokerRules.CompletedSet([Rat, Rat, Rat, Rat], 4)).IsEqualTo(Rat);
    }

    [Test]
    public async Task Four_of_a_creature_is_survivable_when_the_threshold_is_five()
    {
        await Assert.That(CockroachPokerRules.CompletedSet([Rat, Rat, Rat, Rat], 5)).IsNull();
        await Assert.That(CockroachPokerRules.CompletedSet([Rat, Rat, Rat, Rat, Rat], 5)).IsEqualTo(Rat);
    }

    [Test]
    public async Task Three_of_every_creature_completes_nothing()
    {
        var pile = Creatures.All.SelectMany(c => Enumerable.Repeat(c, 3));

        await Assert.That(CockroachPokerRules.CompletedSet(pile, 4)).IsNull();
    }

    [Test]
    public async Task Everyone_who_has_not_held_it_is_eligible()
    {
        var order = new[] { Alice, Bob, Carol, Dave };

        await Assert.That(CockroachPokerRules.Eligible(order, [Alice])).IsEquivalentTo(new[] { Bob, Carol, Dave });
    }

    [Test]
    public async Task Eligibility_keeps_the_seat_order_it_was_given()
    {
        var order = new[] { Alice, Bob, Carol, Dave };

        await Assert.That(CockroachPokerRules.Eligible(order, [Carol]).SequenceEqual(new[] { Alice, Bob, Dave })).IsTrue();
    }

    [Test]
    public async Task Nobody_is_eligible_once_everybody_has_held_it()
    {
        var order = new[] { Alice, Bob, Carol };

        await Assert.That(CockroachPokerRules.Eligible(order, order)).IsEmpty();
    }

    [Test]
    public async Task A_visitor_who_is_not_in_the_game_excludes_nobody()
    {
        var order = new[] { Alice, Bob };

        await Assert.That(CockroachPokerRules.Eligible(order, [Frank])).IsEquivalentTo(new[] { Alice, Bob });
    }
}
