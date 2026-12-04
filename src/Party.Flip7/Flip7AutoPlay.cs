namespace Party.Flip7;

/// <summary>How a player has asked their own turns to be played for them.</summary>
public enum AutoPlayMode
{
    /// <summary>Every decision waits for the player.</summary>
    Off,

    /// <summary>Hit while a held Second Chance covers a bust; hand control back once it's spent.</summary>
    WhileSecondChance,

    /// <summary>Hit no matter what, until the line busts, freezes or makes a Flip 7.</summary>
    Always,

    /// <summary>Hit until the line holds <see cref="AutoPlayPreference.Target"/> number cards, then stay.</summary>
    UntilCards,

    /// <summary>Hit until the line would bank at least <see cref="AutoPlayPreference.Target"/> points, then stay.</summary>
    UntilScore,
}

/// <summary>A player's auto-play setting. <see cref="Target"/> only means something for the two "until" modes.</summary>
public sealed record AutoPlayPreference(AutoPlayMode Mode, int Target = 0)
{
    public static readonly AutoPlayPreference Off = new(AutoPlayMode.Off);
}

/// <summary>What auto-play would do on this turn.</summary>
public enum AutoPlayDecision
{
    /// <summary>Leave the decision to the player.</summary>
    Wait,
    Hit,
    Stay,
}

/// <summary>
/// The auto-play strategy as a pure function of a preference and a line, so it can be tested on
/// its own and reused by anything else that needs to play a turn, such as a computer seat.
/// </summary>
public static class Flip7AutoPlay
{
    /// <summary>The fewest number cards a target can name. Staying needs a card down, so never 0.</summary>
    public const int MinCardTarget = 1;

    /// <summary>The most number cards a target can name. Seven is a Flip 7, which <see cref="AutoPlayMode.Always"/> already chases.</summary>
    public const int MaxCardTarget = Flip7Rules.Flip7Count - 1;

    /// <summary>The lowest score target. Above zero, so reaching it means there's a card down to stay on.</summary>
    public const int MinScoreTarget = 1;

    /// <summary>The highest score target: a whole game's worth in one round.</summary>
    public const int MaxScoreTarget = Flip7Rules.WinningScore;

    /// <summary>Whether this preference is one the room will accept.</summary>
    public static bool IsValid(AutoPlayPreference preference) => preference.Mode switch
    {
        AutoPlayMode.Off or AutoPlayMode.WhileSecondChance or AutoPlayMode.Always => true,
        AutoPlayMode.UntilCards => preference.Target is >= MinCardTarget and <= MaxCardTarget,
        AutoPlayMode.UntilScore => preference.Target is >= MinScoreTarget and <= MaxScoreTarget,
        _ => false,
    };

    /// <summary>What to do on an active player's turn, given their line as it stands.</summary>
    public static AutoPlayDecision Decide(AutoPlayPreference preference, Tableau tableau) => preference.Mode switch
    {
        AutoPlayMode.WhileSecondChance => tableau.HasSecondChance ? AutoPlayDecision.Hit : AutoPlayDecision.Wait,
        AutoPlayMode.Always => AutoPlayDecision.Hit,
        AutoPlayMode.UntilCards => tableau.NumberCount < preference.Target ? AutoPlayDecision.Hit : AutoPlayDecision.Stay,
        AutoPlayMode.UntilScore => Flip7Rules.Score(tableau, busted: false) < preference.Target
            ? AutoPlayDecision.Hit
            : AutoPlayDecision.Stay,
        _ => AutoPlayDecision.Wait,
    };
}
