namespace Party.CockroachPoker;

/// <summary>The two ways to lose. There is no third, and no way to win except by not losing.</summary>
public enum LossReason
{
    /// <summary>
    /// Too many of one creature face up. The name is the standard game's; head to head it takes
    /// five, so anything that puts the count in front of a player reads it off the room's
    /// <c>SetThreshold</c> rather than off this name.
    /// </summary>
    FourOfAKind,

    /// <summary>
    /// They took a card and had nothing left to give. Checked only on the taker, and only after
    /// the card has landed — being out of cards is not itself a loss, it is a loss the moment the
    /// lead comes back round to you.
    /// </summary>
    EmptyHand,
}
