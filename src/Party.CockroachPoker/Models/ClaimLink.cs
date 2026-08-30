namespace Party.CockroachPoker;

/// <summary>One hand-off, exactly as the table heard it.</summary>
/// <remarks>
/// Public and complete: every element of it was said or seen out loud, so publishing the whole
/// chain gives away nothing the players at a physical table would not already have. It is also
/// what makes the reveal worth watching — turning the card over retroactively marks every link
/// in the chain true or false at once.
/// </remarks>
/// <param name="ClaimantId">Who spoke.</param>
/// <param name="ToId">Who they slid it to.</param>
/// <param name="Claim">What they called it. There is no field here for what it was.</param>
/// <param name="Sight">Whether they had any idea, which is public and is half the read.</param>
public sealed record ClaimLink(Guid ClaimantId, Guid ToId, Creature Claim, ClaimSight Sight);

/// <summary>Whether the person making a claim knew what they were talking about.</summary>
public enum ClaimSight
{
    /// <summary>It came out of their own hand.</summary>
    Own,
    /// <summary>They looked before passing it on.</summary>
    Peeked,
    /// <summary>They passed it on without looking — and can truthfully say they don't know.</summary>
    Blind,
}
