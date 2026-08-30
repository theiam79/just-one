namespace Party.CockroachPoker;

/// <summary>One seat's cards: the hand nobody else sees, and the pile everybody does.</summary>
/// <remarks>
/// Internal on purpose. Party.Web is a different assembly, so no view, no component and no
/// component test can compile a reference to a hand. That is a compiler guarantee rather than a
/// review guarantee, and it is the outermost layer of this game's information barrier. (Flip 7
/// already does this with its own <c>FlipThreeState</c>, so the shape is not new here.)
/// <para>
/// The two lists are mutable and owned by the room, which is the only thing that ever holds one.
/// Cards move between them exactly once each and only ever in one direction — hand to flight to
/// somebody's pile — because nothing in this game is ever returned, discarded or reshuffled.
/// </para>
/// </remarks>
internal sealed class PlayerCards
{
    /// <summary>What they can still offer. Runs out, and running out is one of the two ways to lose.</summary>
    public List<Card> Hand { get; } = [];

    /// <summary>What they have been made to keep. Grows by exactly one card per resolved round.</summary>
    public List<Card> FaceUp { get; } = [];
}
