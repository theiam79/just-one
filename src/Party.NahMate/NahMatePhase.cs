namespace Party.NahMate;

public enum NahMatePhase
{
    Lobby,

    /// <summary>A card is face up in the middle and one player is deciding: take it, or pay to pass.</summary>
    Playing,

    GameOver,
}
