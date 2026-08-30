namespace Party.CockroachPoker;

/// <summary>
/// Builds Cockroach Poker decks: eight creatures in eight colours, exactly once each.
/// </summary>
/// <remarks>
/// The deck is data — a flat list of cards — so the room takes it from a factory and a test can
/// hand it an exact, stacked sequence instead of a shuffle.
/// <para>
/// Fisher–Yates is copied from <c>Flip7Deck</c> rather than hoisted into Party.Core. Core's own
/// remark says it is deliberately not a universal game framework, and seven lines of duplication
/// is cheaper than the precedent of a shared rules helper.
/// </para>
/// </remarks>
public static class CockroachPokerDeck
{
    /// <summary>The whole deck. There is only ever one, at every table size.</summary>
    public const int CardsPerDeck = 64;

    /// <summary>How many of each creature exist, which is what makes four of them a real threat.</summary>
    public const int CopiesPerCreature = 8;

    /// <summary>Cards set aside unseen before a head-to-head deal, so neither player can count perfectly.</summary>
    public const int HeadToHeadRemoval = 10;

    /// <summary>The 64 faces, unshuffled and unnumbered: every creature in every colour, once.</summary>
    public static IReadOnlyList<(Creature Creature, Colour Colour)> Faces() =>
        [.. from c in Creatures.All from col in Enum.GetValues<Colour>() select (c, col)];

    /// <summary>The production deck: all 64, shuffled, then numbered in post-shuffle order.</summary>
    /// <remarks>
    /// The order of those two steps is the whole point, and it is easy to get backwards. Number
    /// the faces as they are built and ids 0–7 are all cockroaches, 8–15 all bats: the id
    /// <em>is</em> the card, and every hand a player can see the ids of is face up. Shuffle first
    /// and an id says nothing but "the nth card off the top".
    /// <para>
    /// Takes the seat count and ignores it. The signature matches Flip 7's <c>Shuffled</c>, which
    /// does scale with the table, so the constructor, the test seam and RoomManager's call site
    /// read the same across both games.
    /// </para>
    /// </remarks>
    public static Func<int, IReadOnlyList<Card>> Shuffled(Random rng) => _ =>
    {
        var faces = Faces().ToArray();
        Shuffle(faces, rng);
        return [.. faces.Select((f, i) => new Card(i, f.Creature, f.Colour))];
    };

    /// <summary>Fisher–Yates, in place: every permutation equally likely, given a fair source.</summary>
    public static void Shuffle<T>(IList<T> items, Random rng)
    {
        for (var i = items.Count - 1; i > 0; i--)
        {
            var j = rng.Next(i + 1);
            (items[i], items[j]) = (items[j], items[i]);
        }
    }
}
