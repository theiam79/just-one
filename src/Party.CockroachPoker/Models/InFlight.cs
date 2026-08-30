namespace Party.CockroachPoker;

/// <summary>
/// The card in flight, as the whole table knows it.
/// </summary>
/// <remarks>
/// There is deliberately no field here for the card's creature: not a nullable one, not one the
/// UI "doesn't render", and no id either. A type that cannot name the secret cannot leak it,
/// however wrong a future <c>Build</c> gets. Everything that <em>is</em> here is public knowledge
/// at a physical table — every claim is spoken aloud, every hand-off is seen, and whether
/// somebody peeked is visible across the table.
/// <para>
/// It is projected from <see cref="PassState"/> on every read rather than stored, so it cannot go
/// stale, and it is the only thing about the live card that leaves this assembly. The face itself
/// leaves through one other door, <c>SecretsFor</c>, as a bare creature and only to somebody who
/// earned it.
/// </para>
/// </remarks>
/// <param name="OffererId">Whose hand it came out of. Historical after the first pass: they are not liable for a later claim.</param>
/// <param name="HolderId">Who it is in front of, and so who everybody is waiting for.</param>
/// <param name="ClaimantId">Who made the claim the holder has to judge.</param>
/// <param name="Claim">What somebody <em>said</em>. There is no Actual.</param>
/// <param name="Visited">Everyone who has held it, offerer first. Passing to them again is illegal.</param>
/// <param name="Peekers">Everyone who has looked. That they looked is public; what they saw is not.</param>
/// <param name="Chain">Every claim so far, in order.</param>
/// <param name="HolderMustCall">Nobody is left who hasn't seen it, so passing is not on offer. Fixed for the whole chain.</param>
/// <param name="HolderCommitted">The holder has committed to passing; there is no way back to a call.</param>
public sealed record InFlight(
    Guid OffererId,
    Guid HolderId,
    Guid ClaimantId,
    Creature Claim,
    IReadOnlyList<Guid> Visited,
    IReadOnlyList<Guid> Peekers,
    IReadOnlyList<ClaimLink> Chain,
    bool HolderMustCall,
    bool HolderCommitted);
