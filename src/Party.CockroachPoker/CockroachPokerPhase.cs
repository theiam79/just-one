namespace Party.CockroachPoker;

public enum CockroachPokerPhase
{
    Lobby,
    /// <summary>The leader is choosing a card, somebody to give it to, and what to call it.</summary>
    Offering,
    /// <summary>
    /// A card is face down in front of the holder: call it, or commit to passing it on. The two
    /// are separate moves, and the commitment is what earns the look — a holder who could look
    /// first and then decide is playing a different, broken game.
    /// </summary>
    Responding,
    /// <summary>
    /// The holder has committed to passing and (unless they went blind) has seen the card. There
    /// is no way back to <see cref="Responding"/>; the only choices left are who and what.
    /// </summary>
    Passing,
    GameOver,
}
