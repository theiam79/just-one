namespace Party.NahMate;

/// <summary>The deck: one card of every number from 3 to 35.</summary>
/// <remarks>
/// A card is nothing but its number, so the deck is a list of ints. The room takes it from a
/// factory so a test can stack an exact order instead of a shuffle.
/// </remarks>
public static class NahMateDeck
{
    public const int Lowest = 3;
    public const int Highest = 35;

    /// <summary>33 cards.</summary>
    public const int Size = Highest - Lowest + 1;

    /// <summary>Taken off the top unseen before play, so nobody can count which numbers are left.</summary>
    public const int Removed = 9;

    /// <summary>Every number, in order.</summary>
    public static IReadOnlyList<int> All() => [.. Enumerable.Range(Lowest, Size)];

    /// <summary>The production deck factory: all 33, shuffled afresh for each game.</summary>
    public static Func<IReadOnlyList<int>> Shuffled(Random rng) => () =>
    {
        var cards = All().ToArray();
        Shuffle(cards, rng);
        return cards;
    };

    /// <summary>Fisher–Yates, in place — copied per game rather than shared, as the other decks do.</summary>
    public static void Shuffle<T>(IList<T> items, Random rng)
    {
        for (var i = items.Count - 1; i > 0; i--)
        {
            var j = rng.Next(i + 1);
            (items[i], items[j]) = (items[j], items[i]);
        }
    }
}
