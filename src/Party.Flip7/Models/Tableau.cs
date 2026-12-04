namespace Party.Flip7;

/// <summary>
/// The cards face up in front of one player this round — their "line".
/// </summary>
/// <remarks>
/// Supports removal, not just appending, because Second Chance takes its own card and the
/// duplicate back out of the line. Everything in front of a player lives here, including
/// cards that never score (a Freeze stays in front of the player it froze until the round
/// ends, and a held Second Chance is not worth points), so that end-of-round cleanup and
/// mid-round reshuffles can reason about where every card physically is.
/// </remarks>
public sealed class Tableau
{
    private readonly List<Card> _cards = [];
    private readonly List<Card> _spent = [];
    private readonly List<LaidCard> _laid = [];

    public IReadOnlyList<Card> Cards => _cards;

    /// <summary>
    /// Cards that were played and used up but stay face up until the round ends — a spent Second
    /// Chance, shown struck through/translucent so the table remembers it saved a bust. Not part
    /// of <see cref="Cards"/>, so nothing counts them for score or treats them as still held.
    /// </summary>
    public IReadOnlyList<Card> Spent => _spent;

    /// <summary>
    /// Everything in front of the player, live and spent together, in the order it landed — so a
    /// Flip Three sits before the three cards it dealt, and a spent Second Chance stays where it
    /// was drawn rather than jumping to the end.
    /// </summary>
    public IReadOnlyList<LaidCard> InDrawOrder => _laid;

    public void Add(Card card)
    {
        _cards.Add(card);
        _laid.Add(new LaidCard(card, Spent: false));
    }

    public bool Remove(Card card)
    {
        if (!_cards.Remove(card))
        {
            return false;
        }

        _laid.RemoveAt(IndexOfLive(card));
        return true;
    }

    /// <summary>Moves a card out of the live line but keeps it on the table, marked as used.</summary>
    public void Spend(Card card)
    {
        if (_cards.Remove(card))
        {
            _spent.Add(card);
            var at = IndexOfLive(card);
            _laid[at] = _laid[at] with { Spent = true };
        }
    }

    /// <summary>
    /// Lays a card straight onto the table as spent, without it ever being part of the live line —
    /// a Flip Three that fired here, kept in front of the target so the table remembers it.
    /// </summary>
    public void AddSpent(Card card)
    {
        _spent.Add(card);
        _laid.Add(new LaidCard(card, Spent: true));
    }

    public bool IsEmpty => _cards.Count == 0;

    public IEnumerable<NumberCard> Numbers => _cards.OfType<NumberCard>();

    public IEnumerable<ModifierCard> Modifiers => _cards.OfType<ModifierCard>();

    /// <summary>
    /// How many number cards are down. A line can never hold a duplicate — you bust or spend a
    /// Second Chance first — so this is also the count of *distinct* numbers, which is what
    /// Flip 7 is measured against.
    /// </summary>
    public int NumberCount => Numbers.Count();

    public bool HasNumber(int value) => Numbers.Any(n => n.Value == value);

    public bool HasSecondChance => _cards.Any(c => c is ActionCard { Kind: ActionKind.SecondChance });

    public Card? SecondChance => _cards.FirstOrDefault(c => c is ActionCard { Kind: ActionKind.SecondChance });

    public void Clear()
    {
        _cards.Clear();
        _spent.Clear();
        _laid.Clear();
    }

    // Cards are records, so any live copy of the same face is as good as another.
    private int IndexOfLive(Card card) => _laid.FindIndex(l => !l.Spent && l.Card == card);
}

/// <summary>A card on the table, and whether it has been used up (see <see cref="Tableau.Spent"/>).</summary>
public sealed record LaidCard(Card Card, bool Spent);
