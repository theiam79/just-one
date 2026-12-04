namespace Party.Flip7;

/// <summary>One seat as anyone at the table can see it.</summary>
/// <param name="Line">Everything face up in front of them, a busted line included.</param>
/// <param name="Spent">Second Chances and the duplicates they absorbed, set aside face up.</param>
/// <param name="Total">Their banked game score before this round.</param>
public sealed record SeatSnapshot(Guid Id, RoundStatus Status, IReadOnlyList<Card> Line, IReadOnlyList<Card> Spent, int Total)
{
    public IEnumerable<int> Numbers => Line.OfType<NumberCard>().Select(n => n.Value);

    public int NumberCount => Line.Count(c => c is NumberCard);

    public bool HasSecondChance => Line.Any(c => c is ActionCard { Kind: ActionKind.SecondChance });

    public bool IsActive => Status == RoundStatus.Active;

    /// <summary>What this line banks if it stops now — zero once busted.</summary>
    public int LineScore
    {
        get
        {
            var tableau = new Tableau();
            foreach (var card in Line)
            {
                tableau.Add(card);
            }

            return Flip7Rules.Score(tableau, busted: Status == RoundStatus.Busted);
        }
    }

    /// <summary>Where they'd stand if the round ended now.</summary>
    public int Projected => Total + LineScore;
}

/// <summary>
/// The public state of a round from one bot's seat: the printed deck makeup (via
/// <see cref="Decks"/>), every face-up card, and the standings. Deliberately nothing else — no
/// discard pile, no deck order — so a bot can't count cards even by accident.
/// </summary>
public sealed record TableSnapshot(Guid Me, IReadOnlyList<SeatSnapshot> Seats, int Decks)
{
    public SeatSnapshot Seat(Guid id) => Seats.First(s => s.Id == id);

    public SeatSnapshot Mine => Seat(Me);

    public IEnumerable<SeatSnapshot> Others => Seats.Where(s => s.Id != Me);
}
