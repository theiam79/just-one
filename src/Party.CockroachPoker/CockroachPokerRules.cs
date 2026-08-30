namespace Party.CockroachPoker;

/// <summary>
/// The rules of Cockroach Poker as pure functions. Every one of them takes creatures rather than
/// cards, so a colour cannot reach a rules decision even by mistake.
/// </summary>
/// <remarks>
/// That signature is the whole design: it is not a convention the room politely follows but the
/// only thing these functions can be called with. Nothing here reads a card, an id, a seat's
/// connection state or the clock, so every one of them is answerable from a scrap of paper — and
/// the room stays a state machine that decides <em>when</em> to ask, never <em>what</em> the answer is.
/// </remarks>
public static class CockroachPokerRules
{
    /// <summary>How many of one creature it takes to lose the standard three-to-six-player game.</summary>
    public const int StandardThreshold = 4;

    /// <summary>
    /// The head-to-head number. Higher because ten cards are out of the game and each player holds
    /// nearly half the deck, so four would arrive almost at once.
    /// </summary>
    public const int HeadToHeadThreshold = 5;

    /// <summary>Four of a creature loses; head to head, where ten cards are out, it takes five.</summary>
    /// <remarks>
    /// Read once, at <c>StartGame</c>, and then frozen on the room. A game that loses players down
    /// to two is not the two-player variant — nobody removed ten cards from it — and moving the
    /// threshold under the survivors would change the game they are already halfway through.
    /// </remarks>
    public static int SetThresholdFor(int seats) =>
        seats == 2 ? HeadToHeadThreshold : StandardThreshold;

    /// <summary>Whether the caller judged the claim in front of them correctly.</summary>
    /// <remarks>
    /// <paramref name="believed"/> is belief in a claim rather than an assertion about the card,
    /// which is why the whole thing collapses to one equality: being right means believing a truth
    /// or doubting a lie, and the two mistakes are the same mistake.
    /// </remarks>
    public static bool CallIsRight(Creature actual, Creature claim, bool believed) =>
        believed == (actual == claim);

    /// <summary>
    /// Who ends up with the card. A correct call punishes the player who handed it over — the
    /// <em>immediate</em> claimant, never whoever first put it in play.
    /// </summary>
    /// <remarks>
    /// This is the single most-often-mis-stated rule in this game; several published summaries,
    /// Wikipedia's German article among them, say the card goes back to the original offerer.
    /// That reading makes passing entirely free — a passer could bluff with no downside — and
    /// there would be no game left. It is a named function so the test that pins it is one line.
    /// </remarks>
    public static Guid Taker(bool callWasRight, Guid claimantId, Guid holderId) =>
        callWasRight ? claimantId : holderId;

    /// <summary>The creature this pile has too many of, or null.</summary>
    /// <remarks>
    /// Greater-or-equal rather than equal, so the check is a statement about the pile rather than
    /// about the card that just landed — it cannot be stepped over by an off-by-one somewhere else.
    /// Two creatures can never reach the threshold together, because it is asked after every single
    /// placement, so taking the first is taking the only one.
    /// </remarks>
    public static Creature? CompletedSet(IEnumerable<Creature> pile, int threshold) =>
        pile.GroupBy(c => c)
            .Where(g => g.Count() >= threshold)
            .Select(g => (Creature?)g.Key)
            .FirstOrDefault();

    /// <summary>A pile grouped and counted by creature, biggest first, then alphabetical.</summary>
    /// <remarks>
    /// Biggest first because the threat is what anyone reads a pile for; alphabetical after that so
    /// a pile with two threes does not reshuffle itself under the reader when an unrelated card
    /// lands. Creatures with none are absent rather than zero: the table shows what is there.
    /// </remarks>
    public static IReadOnlyList<CreaturePile> Piles(IEnumerable<Creature> pile) =>
        [.. pile.GroupBy(c => c)
                .Select(g => new CreaturePile(g.Key, g.Count()))
                .OrderByDescending(p => p.Count).ThenBy(p => p.Creature)];

    /// <summary>How many of their commonest creature somebody has, and so how close they are to out.</summary>
    public static int Biggest(IEnumerable<Creature> pile)
    {
        var piles = Piles(pile);
        return piles.Count == 0 ? 0 : piles[0].Count;
    }

    /// <summary>
    /// Who the card may go to next: anyone in the game who is not already in
    /// <paramref name="visited"/>.
    /// </summary>
    /// <remarks>
    /// There is no "and not yourself" term here because the current holder is <em>not</em> in
    /// <paramref name="visited"/> — that set is "has held it and let it go", grown at each
    /// hand-off — so the caller supplies it. <c>CockroachPokerRoom.EligibleTargets</c> appends
    /// the holder for exactly that reason, and its own remark explains the split; keeping the
    /// two facts apart is what lets a two-player game need no special case.
    /// <para>
    /// Deliberately a function of the game's fixed seat list and the chain alone, and of nothing
    /// about who is connected. Eligibility is public arithmetic over public sets, so "everyone's
    /// seen it — you have to call" is derivable by every player at the table and, once a pass
    /// begins, cannot change under anybody. A Pass button offered here is never retracted.
    /// </para>
    /// </remarks>
    public static IReadOnlyList<Guid> Eligible(IReadOnlyList<Guid> order, IReadOnlyList<Guid> visited) =>
        [.. order.Where(id => !visited.Contains(id))];
}
