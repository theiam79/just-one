namespace Party.Core;

/// <summary>
/// A seat in a room.
/// </summary>
/// <remarks>
/// Nothing here is specific to a game: a seat, whether they're the host, whether they're
/// watching rather than playing, and how many browser tabs they have open.
/// </remarks>
public sealed class Player
{
    public required Guid Id { get; init; }
    public required string Name { get; set; }
    public bool IsHost { get; set; }

    /// <summary>
    /// A computer-controlled seat. It never connects, so it is never "away"; it is never handed
    /// the host's role or sat out; and it doesn't follow the room into a game without bots.
    /// </summary>
    public bool IsBot { get; init; }

    /// <summary>Joined mid-game; watches until the next game starts.</summary>
    public bool IsSpectator { get; set; }

    /// <summary>
    /// Sat out by the host, rather than being skipped every round. Unlike a mid-game spectator
    /// this persists across games while they stay away. For a player who was away it lifts as soon
    /// as they reconnect; see <see cref="SatOutWhilePresent"/> for one who wasn't.
    /// </summary>
    public bool BenchedForInactivity { get; set; }

    /// <summary>
    /// Sat out by the host while their session was still open — they walked away from the screen.
    /// Reconnecting proves nothing here, so this bench lifts only when they say they're back (or
    /// the host deals them back in), and it holds across games until then.
    /// </summary>
    public bool SatOutWhilePresent { get; set; }

    /// <summary>
    /// Left mid-game. The seat is kept as a spectator so scores and history still resolve, but
    /// they've gone: nothing should deal them back in.
    /// </summary>
    public bool HasLeft { get; set; }

    /// <summary>Number of live circuits (browser tabs) for this player; maintained by the web layer.</summary>
    public int ConnectionCount { get; set; }

    public bool IsConnected => ConnectionCount > 0;
}
