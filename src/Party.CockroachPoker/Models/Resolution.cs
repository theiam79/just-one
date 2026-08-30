namespace Party.CockroachPoker;

/// <summary>What the table just watched happen. Only ever built after the card is face up.</summary>
/// <remarks>
/// The one public type in this game that carries a whole <see cref="Card"/>, colour and all, and
/// it is safe precisely because it cannot exist any earlier: the room constructs it inside
/// <c>Resolve</c>, after the card has landed in somebody's pile. There is no half-built
/// Resolution, and none at all for a card still in flight.
/// <para>
/// It keeps the <paramref name="Chain"/> so the reveal can retro-mark every claim in it true or
/// false. That is a designed channel rather than an accident — at a physical table, turning the
/// card over exposes the whole chain at once — and it is the game's only memory of the round just
/// played, which is why <c>LastResolution</c> persists until the next card resolves.
/// </para>
/// </remarks>
/// <param name="RoundNumber">Which card this was, 1-based, for the feed and the result strip.</param>
/// <param name="Card">What it really was. Public now, and only now.</param>
/// <param name="ClaimantId">Who last said what it was, and who takes it if the call was right.</param>
/// <param name="Claim">What they said. Kept beside the card so the strip can show the lie next to the truth.</param>
/// <param name="CallerId">The holder, who had to decide without looking.</param>
/// <param name="Believed">Their declaration: true for "that really is a bat", false for calling it a lie.</param>
/// <param name="CallWasRight">Whether that declaration matched the card.</param>
/// <param name="TakerId">Who ended up keeping it — the claimant if the call was right, otherwise the caller.</param>
/// <param name="Chain">Every claim made about this card, now all of them checkable.</param>
public sealed record Resolution(
    int RoundNumber,
    Card Card,
    Guid ClaimantId,
    Creature Claim,
    Guid CallerId,
    bool Believed,
    bool CallWasRight,
    Guid TakerId,
    IReadOnlyList<ClaimLink> Chain);
