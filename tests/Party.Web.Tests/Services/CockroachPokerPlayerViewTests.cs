using Party.CockroachPoker;
using Party.Web.Services;

namespace Party.Web.Tests.Services;

/// <summary>
/// The four projections a seat computes for itself: the pile grouped, the biggest group in it,
/// and the two ways a player can be one card from the end of the game.
/// </summary>
public class CockroachPokerPlayerViewTests
{
    private static CockroachPokerPlayerView Seat(
        int handCount,
        Creature[] pile,
        bool inGame = true,
        int threshold = 4) =>
        new(Guid.NewGuid(), "P", IsHost: false, IsConnected: true, IsSpectator: false, IsBenched: false,
            IsInGame: inGame, handCount,
            // Colours cycle so that the grouping below is grouping cards that genuinely differ.
            FaceUp: [.. pile.Select((c, i) => new Card(i, c, (Colour)(i % 8)))],
            IsLeader: false, IsHolder: false, HasHeldIt: false, HasSeenIt: false, threshold);

    [Test]
    public async Task A_pile_is_grouped_by_creature_biggest_first()
    {
        var seat = Seat(5, [Creature.Rat, Creature.Bat, Creature.Rat, Creature.Toad, Creature.Rat, Creature.Bat]);

        await Assert.That(seat.Piles).IsEquivalentTo(new[]
        {
            new CreaturePile(Creature.Rat, 3),
            new CreaturePile(Creature.Bat, 2),
            new CreaturePile(Creature.Toad, 1),
        });
    }

    [Test]
    public async Task Colour_does_not_split_a_group()
    {
        // Four rats in four colours are still four rats, which is the whole of the loss condition.
        var seat = Seat(5, [Creature.Rat, Creature.Rat, Creature.Rat, Creature.Rat]);

        await Assert.That(seat.Piles.Count).IsEqualTo(1);
        await Assert.That(seat.Biggest).IsEqualTo(4);
    }

    [Test]
    public async Task An_empty_pile_has_nothing_in_it_and_no_biggest_group()
    {
        var seat = Seat(5, []);

        await Assert.That(seat.Piles).IsEmpty();
        await Assert.That(seat.Biggest).IsEqualTo(0);
        await Assert.That(seat.InDanger).IsFalse();
    }

    [Test]
    public async Task Three_of_something_is_the_warning_and_two_is_not()
    {
        await Assert.That(Seat(5, [Creature.Rat, Creature.Rat, Creature.Rat]).InDanger).IsTrue();
        await Assert.That(Seat(5, [Creature.Rat, Creature.Rat]).InDanger).IsFalse();
    }

    [Test]
    public async Task Head_to_head_the_warning_waits_until_four()
    {
        // Ten cards are out of a two-player game, so it takes five of a creature to lose.
        await Assert.That(Seat(20, [Creature.Rat, Creature.Rat, Creature.Rat], threshold: 5).InDanger).IsFalse();
        await Assert.That(Seat(20, [Creature.Rat, Creature.Rat, Creature.Rat, Creature.Rat], threshold: 5).InDanger).IsTrue();
    }

    [Test]
    public async Task A_spectator_is_never_in_danger_and_never_out_of_cards()
    {
        // Somebody watching has no hand and no pile, and neither fact is about them.
        await Assert.That(Seat(0, [Creature.Rat, Creature.Rat, Creature.Rat], inGame: false).InDanger).IsFalse();
        await Assert.That(Seat(0, [], inGame: false).OutOfCards).IsFalse();
    }

    [Test]
    public async Task An_empty_hand_shows_before_it_costs_anything()
    {
        // Not a loss yet. It becomes one the moment any card lands in front of them — whichever
        // way the call went — which is why the flag is worth showing while it is still survivable.
        await Assert.That(Seat(0, [Creature.Rat]).OutOfCards).IsTrue();
        await Assert.That(Seat(1, [Creature.Rat]).OutOfCards).IsFalse();
    }
}
