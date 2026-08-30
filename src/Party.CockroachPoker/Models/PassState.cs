namespace Party.CockroachPoker;

/// <summary>
/// One card's journey from a hand to somebody's pile: who put it in play, who has held it, who
/// looked, and everything anyone has said about it — plus the card itself.
/// </summary>
/// <remarks>
/// Internal for the same reason as <see cref="PlayerCards"/>. The public projection the web layer
/// actually gets is <see cref="InFlight"/>, which has no field a creature could sit in.
/// <para>
/// <see cref="Visited"/> and <see cref="Peekers"/> are two nearly-identical sets that mean
/// different things, and confusing them is the trap the rulebook sets. Visited tracks
/// <em>holding</em> and decides eligibility: a player who passed on without peeking is in it,
/// because a physical card is never handed back to hands it has already been in. Peekers tracks
/// <em>looking</em> and decides who may see the face; it is never used for eligibility.
/// </para>
/// <para>
/// <see cref="ClaimantId"/> and <see cref="Claim"/> are the <em>current</em> claim — the one the
/// holder is being asked to judge — and they move down the chain with the card. The original
/// offerer stays put in <see cref="OffererId"/> and is of no rules consequence after the first
/// hand-off: a correct call punishes whoever last spoke, never whoever started it.
/// </para>
/// </remarks>
internal sealed class PassState
{
    /// <summary>The secret this whole game is about. Read in exactly one place, at the reveal.</summary>
    public required Card Card { get; init; }

    /// <summary>Whose hand it came out of. Fixed for the round, and a peeker from the start.</summary>
    public required Guid OffererId { get; init; }

    /// <summary>Who said what it is, most recently — the one who eats it if the holder calls right.</summary>
    public Guid ClaimantId { get; set; }

    /// <summary>What they said it is. What it actually is lives on <see cref="Card"/> and stays there.</summary>
    public Creature Claim { get; set; }

    /// <summary>Who it is in front of right now, and therefore who the room is waiting on.</summary>
    public Guid HolderId { get; set; }

    /// <summary>Offerer first, then each player as they pass it on. Ordered, because the chain is shown.</summary>
    public List<Guid> Visited { get; } = [];

    /// <summary>Who has earned the right to see the face: the offerer, plus everyone who chose to look.</summary>
    public HashSet<Guid> Peekers { get; } = [];

    /// <summary>Every claim made about this card, in order, exactly as the table heard them.</summary>
    public List<ClaimLink> Chain { get; } = [];
}
