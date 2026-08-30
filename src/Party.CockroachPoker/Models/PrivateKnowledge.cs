namespace Party.CockroachPoker;

/// <summary>Everything one player is entitled to know that the table is not.</summary>
/// <remarks>
/// Named throughout from the viewer's point of view, because there is only ever one viewer: the
/// room builds this in <c>SecretsFor(viewerId)</c> and nothing else constructs one. Bundling both
/// secrets into a single return keeps the number of doors out of the room at one, which is the
/// number a reader can check.
/// <para>
/// <c>InFlight</c> is a <see cref="Creature"/>? rather than a <see cref="Card"/>: a peeker learns
/// what the card is, and does not need to know its colour — and a bare creature cannot be spread
/// into markup as a card object by a component that was handed it in a hurry. It is null for
/// everyone who has not earned it, including and especially the holder who is about to call.
/// </para>
/// </remarks>
/// <param name="Hand">My cards. Empty for a spectator, and for anyone the game has never dealt to.</param>
/// <param name="InFlight">What the card in flight really is, if I offered it or chose to look.</param>
public sealed record PrivateKnowledge(IReadOnlyList<Card> Hand, Creature? InFlight);
