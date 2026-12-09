namespace Party.NahMate;

/// <summary>One player's line on the final scoreboard.</summary>
/// <param name="Place">1 for the winner. Players tied on every tiebreak share a place.</param>
/// <param name="Score">What decides it, lowest first: <paramref name="CardPoints"/> minus <paramref name="Chips"/>.</param>
/// <param name="CardPoints">The cards' value, counting only the lowest card of each run.</param>
public sealed record Standing(Guid Id, int Place, int Score, int CardPoints, int Chips, IReadOnlyList<int> Cards);

/// <summary>The arithmetic of the game, kept apart from the room so it can be tested on its own.</summary>
public static class NahMateRules
{
    public const int MinPlayers = 3;
    public const int MaxPlayers = 7;

    /// <summary>
    /// Chips each, by table size. The box has 55; three to five players get 11 each, and bigger
    /// tables get fewer so the chips still go round.
    /// </summary>
    public static int StartingChips(int players) => players switch
    {
        <= 5 => 11,
        6 => 9,
        _ => 7,
    };

    /// <summary>
    /// The cards sorted and split into runs of consecutive numbers: 3, 5, 22, 23, 24, 30 is
    /// [3] [5] [22 23 24] [30].
    /// </summary>
    public static IReadOnlyList<IReadOnlyList<int>> Runs(IEnumerable<int> cards)
    {
        var runs = new List<IReadOnlyList<int>>();
        List<int>? current = null;
        foreach (var card in cards.Order())
        {
            if (current is not null && card == current[^1] + 1)
            {
                current.Add(card);
                continue;
            }

            current = [card];
            runs.Add(current);
        }

        return runs;
    }

    /// <summary>What the cards cost: only the lowest card of each run counts.</summary>
    public static int CardPoints(IEnumerable<int> cards) => Runs(cards).Sum(run => run[0]);

    /// <summary>The final score, lowest wins. Each chip left takes a point off.</summary>
    public static int Score(IEnumerable<int> cards, int chips) => CardPoints(cards) - chips;

    /// <summary>
    /// How much taking <paramref name="card"/> with <paramref name="pot"/> chips on it would change
    /// a score — negative is good. Filling a gap can make a card cost less than nothing.
    /// </summary>
    public static int CostOfTaking(IReadOnlyCollection<int> cards, int card, int pot) =>
        CardPoints([.. cards, card]) - CardPoints(cards) - pot;

    /// <summary>
    /// Ranks the table. Lowest score wins; a tie goes to whoever has more chips left, and then to
    /// whoever holds the highest card. Anyone still level after both shares the place.
    /// </summary>
    public static IReadOnlyList<Standing> Rank(IEnumerable<(Guid Id, IReadOnlyList<int> Cards, int Chips)> players)
    {
        var scored = players
            .Select(p => (p.Id, Cards: (IReadOnlyList<int>)[.. p.Cards.Order()], p.Chips,
                          Points: CardPoints(p.Cards), High: p.Cards.Count == 0 ? 0 : p.Cards.Max()))
            .Select(p => (p.Id, p.Cards, p.Chips, p.Points, p.High, Score: p.Points - p.Chips))
            .OrderBy(p => p.Score)
            .ThenByDescending(p => p.Chips)
            .ThenByDescending(p => p.High)
            .ToList();

        var standings = new List<Standing>(scored.Count);
        for (var i = 0; i < scored.Count; i++)
        {
            var p = scored[i];
            var place = i + 1;
            if (i > 0)
            {
                var prev = scored[i - 1];
                if (prev.Score == p.Score && prev.Chips == p.Chips && prev.High == p.High)
                {
                    place = standings[i - 1].Place;
                }
            }

            standings.Add(new Standing(p.Id, place, p.Score, p.Points, p.Chips, p.Cards));
        }

        return standings;
    }
}
