namespace Party.Flip7;

/// <summary>
/// The cards one bot hasn't seen, by kind: the printed deck makeup less whatever it can see face
/// up. Every estimate a bot makes comes from here.
/// </summary>
/// <remarks>
/// The makeup is what's printed in the rules, so assuming it is fair game. Subtracting only what's
/// face up right now — never the discard pile — is the line between reading the table and counting
/// cards. After a reshuffle this is an approximation, exactly as it is for a person.
/// </remarks>
public sealed class Flip7Odds
{
    private readonly int[] _numbers = new int[NumberCard.MaxValue + 1];
    private int _plusValue;
    private int _times2;

    /// <summary>All unseen cards, of every kind.</summary>
    public int Total { get; private set; }

    /// <summary>Unseen copies of number <paramref name="value"/>.</summary>
    public int CopiesOf(int value) => _numbers[value];

    /// <summary>
    /// What <paramref name="table"/>'s bot hasn't seen, judging <paramref name="subject"/>'s line. Its
    /// own line and the subject's are always subtracted; the rest of the table only when it's
    /// <paramref name="tableAware"/>.
    /// </summary>
    public static Flip7Odds From(TableSnapshot table, bool tableAware, Guid? subject = null)
    {
        var odds = new Flip7Odds();
        foreach (var card in Flip7Deck.Copies(Math.Max(1, table.Decks)))
        {
            odds.Count(card, +1);
        }

        foreach (var seat in table.Seats)
        {
            if (tableAware || seat.Id == table.Me || seat.Id == subject)
            {
                foreach (var card in seat.Line.Concat(seat.Spent))
                {
                    odds.Count(card, -1);
                }
            }
        }

        return odds;
    }

    private void Count(Card card, int delta)
    {
        // Clamped at zero: a second deck, or a line built across a reshuffle, can show more copies
        // than one makeup holds. Better a slightly-off estimate than a negative one.
        switch (card)
        {
            case NumberCard n:
                _numbers[n.Value] = Math.Max(0, _numbers[n.Value] + delta);
                break;
            case ModifierCard { Kind: ModifierKind.Times2 }:
                _times2 = Math.Max(0, _times2 + delta);
                break;
            case ModifierCard m:
                _plusValue = Math.Max(0, _plusValue + delta * m.PlusValue);
                break;
        }

        Total = Math.Max(0, Total + delta);
    }

    /// <summary>Unseen cards that would bust this line: copies of numbers it already holds.</summary>
    public int Danger(SeatSnapshot seat) => seat.Numbers.Distinct().Sum(CopiesOf);

    /// <summary>The chance the next card busts this line.</summary>
    public double BustChance(SeatSnapshot seat) => Total == 0 ? 0 : (double)Danger(seat) / Total;

    /// <summary>The chance the next card is a number this line doesn't hold yet.</summary>
    public double FreshNumberChance(SeatSnapshot seat) =>
        Total == 0 ? 0 : (double)FreshNumbers(seat).Sum(CopiesOf) / Total;

    private static IEnumerable<int> FreshNumbers(SeatSnapshot seat)
    {
        var held = seat.Numbers.ToHashSet();
        return Enumerable.Range(0, NumberCard.MaxValue + 1).Where(v => !held.Contains(v));
    }

    /// <summary>
    /// The points the next card is expected to add, busts counted as adding nothing: fresh numbers
    /// (doubled under an x2), plus-modifiers, a further x2, and the Flip 7 bonus once it's in reach.
    /// </summary>
    /// <param name="chaseFrom">How many numbers down before the bonus starts to pull. See <see cref="BotProfile.ChaseFlip7From"/>.</param>
    public double ExpectedGain(SeatSnapshot seat, int chaseFrom = 6)
    {
        if (Total == 0)
        {
            return 0;
        }

        var doublings = seat.Line.Count(c => c is ModifierCard { Kind: ModifierKind.Times2 });
        var multiplier = 1 << doublings;
        var numberSum = seat.Numbers.Sum();

        var gain = FreshNumbers(seat).Sum(v => (double)CopiesOf(v) * v * multiplier)
            + _plusValue
            + _times2 * (double)numberSum * multiplier;
        gain /= Total;

        // The bonus: certain on the seventh number, and a fading pull further out for the greedy.
        var count = seat.NumberCount;
        if (count >= chaseFrom && count < Flip7Rules.Flip7Count)
        {
            gain += Flip7Rules.Flip7Bonus * Math.Pow(FreshNumberChance(seat), Flip7Rules.Flip7Count - count);
        }

        return gain;
    }

    /// <summary>
    /// The chance this line survives a Flip Three's three cards. Each fresh number it takes makes
    /// the next card a little more dangerous, so it isn't simply the one-card chance cubed.
    /// </summary>
    public double SurviveThree(SeatSnapshot seat)
    {
        double danger = Danger(seat);
        double unseen = Total;

        // How many new dangerous cards a fresh number brings: its remaining unseen copies.
        var fresh = FreshNumbers(seat).Select(CopiesOf).Where(c => c > 0).ToList();
        var freshTotal = fresh.Sum();
        var addedDanger = freshTotal == 0 ? 0 : fresh.Sum(c => (double)c * (c - 1)) / freshTotal;

        var survive = 1.0;
        for (var i = 0; i < 3 && unseen > 0; i++)
        {
            var bust = danger / unseen;
            survive *= 1 - bust;

            var safe = unseen - danger;
            var freshGivenSafe = safe <= 0 ? 0 : freshTotal / safe;
            danger += freshGivenSafe * addedDanger;
            unseen--;
        }

        return Math.Clamp(survive, 0, 1);
    }
}
