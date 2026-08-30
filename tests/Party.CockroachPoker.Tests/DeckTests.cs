namespace Party.CockroachPoker.Tests;

/// <summary>
/// The deck is the one thing in this game nobody can check for themselves: the players see their
/// own hands and the piles, never the whole 64. So the composition is pinned here, and so is the
/// order of the two steps that build it — shuffle, then number.
/// </summary>
public class DeckTests
{
    private static IReadOnlyList<Card> Shuffled(int seed) => CockroachPokerDeck.Shuffled(new Random(seed))(0);

    [Test]
    public async Task Sixty_four_cards()
    {
        await Assert.That(CockroachPokerDeck.Faces().Count).IsEqualTo(64);
        await Assert.That(Shuffled(7).Count).IsEqualTo(CockroachPokerDeck.CardsPerDeck);
    }

    [Test]
    public async Task Eight_creatures_in_eight_colours()
    {
        var faces = CockroachPokerDeck.Faces();

        await Assert.That(faces.Select(f => f.Creature).Distinct().Count()).IsEqualTo(8);
        await Assert.That(faces.Select(f => f.Colour).Distinct().Count()).IsEqualTo(8);
    }

    [Test]
    public async Task Eight_of_every_creature()
    {
        var deck = Shuffled(11);

        foreach (var creature in Creatures.All)
        {
            await Assert.That(deck.Count(c => c.Creature == creature)).IsEqualTo(CockroachPokerDeck.CopiesPerCreature);
        }
    }

    [Test]
    public async Task Every_creature_and_colour_pair_exists_exactly_once()
    {
        // What makes hand.Remove(card) an exact check and @key="card" a correct DOM diff. A second
        // deck would silently break both, so the uniqueness is asserted rather than assumed.
        var pairs = Shuffled(3).Select(c => (c.Creature, c.Colour)).ToList();

        await Assert.That(pairs.Distinct().Count()).IsEqualTo(64);
    }

    [Test]
    public async Task Shuffling_is_a_permutation_of_the_faces()
    {
        var shuffled = Shuffled(19).Select(c => (c.Creature, c.Colour)).OrderBy(f => f.Creature).ThenBy(f => f.Colour);
        var faces = CockroachPokerDeck.Faces().OrderBy(f => f.Creature).ThenBy(f => f.Colour);

        await Assert.That(shuffled.SequenceEqual(faces)).IsTrue();
    }

    [Test]
    public async Task The_same_seed_deals_the_same_deck()
    {
        var first = Shuffled(2024);
        var second = Shuffled(2024);

        await Assert.That(first.SequenceEqual(second)).IsTrue();
    }

    [Test]
    public async Task Different_seeds_deal_different_decks()
    {
        await Assert.That(Shuffled(1).SequenceEqual(Shuffled(2))).IsFalse();
    }

    [Test]
    public async Task Ids_run_nought_to_sixty_three_in_deal_order()
    {
        var ids = Shuffled(5).Select(c => c.Id);

        await Assert.That(ids.SequenceEqual(Enumerable.Range(0, 64))).IsTrue();
    }

    [Test]
    public async Task Ids_are_handed_out_after_the_shuffle_and_not_before()
    {
        // The whole point, and easy to get backwards. Numbered as the faces are built, ids 0-7
        // would all be cockroaches — and every player can see the ids of every card in their hand,
        // so the id would simply be the answer. This is what "before" would have looked like:
        var unshuffled = CockroachPokerDeck.Faces().Take(8).Select(f => f.Creature).Distinct();
        await Assert.That(unshuffled.Count()).IsEqualTo(1);

        // And this is what it does look like. A run of eight consecutive ids is a run of eight
        // consecutive cards off a shuffled deck, so it has no business being one creature.
        var lowest = Shuffled(5).OrderBy(c => c.Id).Take(8).Select(c => c.Creature).Distinct();
        await Assert.That(lowest.Count()).IsGreaterThan(1);
    }

    [Test]
    public async Task No_deck_comes_out_sorted_by_creature()
    {
        // The same guarantee stated as a property rather than for one lucky seed: numbering before
        // the shuffle would make every one of these ascending.
        for (var seed = 0; seed < 25; seed++)
        {
            var creatures = Shuffled(seed).OrderBy(c => c.Id).Select(c => c.Creature).ToList();
            var sorted = creatures.OrderBy(c => c);

            await Assert.That(creatures.SequenceEqual(sorted)).IsFalse();
        }
    }
}
