namespace Party.Flip7;

/// <summary>
/// How a bot decides. Pure functions of a profile, its mood this round, the public table and a
/// random source, so every decision can be tested against a hand-built table.
/// </summary>
/// <remarks>
/// Everything is an expected-value comparison in points: what the next card is worth against what
/// a bust would cost, weighted by the bot's <see cref="BotProfile.LossAversion"/> and nudged by its
/// <paramref name="mood"/> on the round. A small <see cref="BotProfile.MistakeRate"/> overrides the
/// math with a gut call, so no bot is perfectly predictable.
/// </remarks>
public static class Flip7BotBrain
{
    /// <summary>A lead this big (either way) makes a game-reading bot tighten up or loosen up.</summary>
    public const int ComfortableLead = 50;

    /// <summary>Hit or stay on the bot's own turn. Never stays on an empty line.</summary>
    /// <param name="mood">This round's multiplier on loss aversion, near 1.</param>
    public static AutoPlayDecision HitOrStay(BotProfile profile, double mood, TableSnapshot table, Random rng)
    {
        var me = table.Mine;
        if (me.Line.Count == 0)
        {
            return AutoPlayDecision.Hit;   // can't stay on nothing
        }

        // Covered: a bust only spends the Second Chance, so the line is safe either way.
        if (me.HasSecondChance)
        {
            return AutoPlayDecision.Hit;
        }

        // Banking now reaches the winning score: no card is worth that.
        if (me.Projected >= Flip7Rules.WinningScore)
        {
            return AutoPlayDecision.Stay;
        }

        var odds = Flip7Odds.From(table, profile.TableAware);
        var lossWeight = profile.LossAversion * mood;

        if (profile.ReadsTheGame)
        {
            var rival = table.Others.Select(s => s.Projected).DefaultIfEmpty(0).Max();

            // Someone will reach the winning score this round and finish above me: staying loses.
            if (rival >= Flip7Rules.WinningScore && rival > me.Projected)
            {
                return AutoPlayDecision.Hit;
            }

            var bestOtherTotal = table.Others.Select(s => s.Total).DefaultIfEmpty(0).Max();
            if (me.Total - bestOtherTotal >= ComfortableLead)
            {
                lossWeight *= 1.3;   // protect the lead
            }
            else if (bestOtherTotal - me.Total >= ComfortableLead)
            {
                lossWeight *= 0.75;   // need to catch up
            }
        }

        var value = HitValue(odds, me, profile.ChaseFlip7From, lossWeight);
        var decision = value > 0 ? AutoPlayDecision.Hit : AutoPlayDecision.Stay;

        if (rng.NextDouble() < profile.MistakeRate)
        {
            decision = decision is AutoPlayDecision.Hit ? AutoPlayDecision.Stay : AutoPlayDecision.Hit;
        }

        return decision;
    }

    /// <summary>
    /// Who a bot plays a card on: a Freeze or Flip Three it turned up, or a spare Second Chance it
    /// has to give away. <paramref name="legal"/> is never empty.
    /// </summary>
    public static Guid ChooseTarget(
        BotProfile profile, double mood, TableSnapshot table, PendingChoice choice, IReadOnlyList<Guid> legal, Random rng)
    {
        if (legal.Count == 1)
        {
            return legal[0];
        }

        if (rng.NextDouble() < profile.MistakeRate)
        {
            return legal[rng.Next(legal.Count)];
        }

        var seats = legal.Select(table.Seat).ToList();
        return choice switch
        {
            { Kind: ChoiceKind.SecondChanceRecipient } => GiveSecondChance(seats),
            { Card: ActionCard { Kind: ActionKind.Freeze } } => Freeze(profile, mood, table, seats),
            _ => FlipThree(profile, mood, table, seats),
        };
    }

    /// <summary>A spare Second Chance goes to whoever it helps least: the player furthest behind.</summary>
    private static Guid GiveSecondChance(List<SeatSnapshot> seats) =>
        seats.OrderBy(s => s.Projected).First().Id;

    /// <summary>
    /// A Freeze ends someone's round on what they have. On an opponent, it's worth whatever they'd
    /// have gained by carrying on — so the best victim is a strong player with a small, safe line,
    /// not a big risky one (freezing that would only save them from busting). On itself, it's worth
    /// it when the bot would rather stop anyway.
    /// </summary>
    private static Guid Freeze(BotProfile profile, double mood, TableSnapshot table, List<SeatSnapshot> seats)
    {
        var best = seats[0].Id;
        var bestScore = double.MinValue;
        foreach (var seat in seats)
        {
            var odds = Flip7Odds.From(table, profile.TableAware, seat.Id);
            double score;
            if (seat.Id == table.Me)
            {
                // Locking my own line in is worth whatever hitting on would cost me.
                score = -HitValue(odds, seat, profile.ChaseFlip7From, profile.LossAversion * mood);
            }
            else
            {
                // What they'd expect to gain by playing on — which the freeze denies them.
                score = HitValue(odds, seat, chaseFrom: 6, lossWeight: 1) * Threat(profile, seat);
            }

            if (score > bestScore)
            {
                (best, bestScore) = (seat.Id, score);
            }
        }

        return best;
    }

    /// <summary>
    /// A Flip Three forces three cards on someone. On an opponent it's worth the line it's likely to
    /// cost them. On itself it's a gamble on the bonus, which only a bot willing to take that much
    /// three-card risk will make.
    /// </summary>
    private static Guid FlipThree(BotProfile profile, double mood, TableSnapshot table, List<SeatSnapshot> seats)
    {
        Guid? bestOpponent = null;
        var bestDamage = double.MinValue;
        foreach (var seat in seats.Where(s => s.Id != table.Me))
        {
            var odds = Flip7Odds.From(table, profile.TableAware, seat.Id);
            var damage = (1 - odds.SurviveThree(seat)) * seat.LineScore * Threat(profile, seat);
            if (damage > bestDamage)
            {
                (bestOpponent, bestDamage) = (seat.Id, damage);
            }
        }

        var mine = seats.FirstOrDefault(s => s.Id == table.Me);
        if (mine is not null)
        {
            var odds = Flip7Odds.From(table, profile.TableAware);
            var risk = 1 - odds.SurviveThree(mine);
            var willing = profile.SelfFlipThreeRisk > 0 && (mine.HasSecondChance || risk <= profile.SelfFlipThreeRisk);
            if (willing || bestOpponent is null)
            {
                // Three cards' gain against the line it might lose (none, with a Second Chance to spend).
                var loss = mine.HasSecondChance ? 0 : risk * mine.LineScore * profile.LossAversion * mood;
                var selfValue = (1 - risk) * 3 * odds.ExpectedGain(mine, profile.ChaseFlip7From) - loss;
                if (bestOpponent is null || selfValue > bestDamage)
                {
                    return mine.Id;
                }
            }
        }

        return bestOpponent ?? seats[0].Id;
    }

    /// <summary>The value of one more card in points: expected gain against a weighted chance of losing the line.</summary>
    private static double HitValue(Flip7Odds odds, SeatSnapshot seat, int chaseFrom, double lossWeight) =>
        odds.ExpectedGain(seat, chaseFrom) - odds.BustChance(seat) * seat.LineScore * lossWeight;

    /// <summary>How much an opponent's standing matters, from 1 (not at all) to 1 + LeaderFocus × 2 (they're at the finish).</summary>
    private static double Threat(BotProfile profile, SeatSnapshot seat) =>
        1 + profile.LeaderFocus * 2 * Math.Min(1, (double)seat.Total / Flip7Rules.WinningScore);
}
