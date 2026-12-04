namespace Party.Flip7;

/// <summary>What a host picks when seating a bot.</summary>
public enum BotLevel
{
    /// <summary>Hates losing a line; stays early, never turns a Flip Three on itself.</summary>
    Cautious,

    /// <summary>Weighs a bust against what the next card is worth, at face value.</summary>
    Balanced,

    /// <summary>Shrugs off busts and races for the Flip 7 bonus, Flip Three on itself included.</summary>
    Greedy,

    /// <summary>Reads the whole table and the standings, and rarely blunders.</summary>
    Shark,

    /// <summary>One of the four above, picked in secret when it's seated and kept all game.</summary>
    Random,

    /// <summary>One of the four above, picked in secret afresh every round.</summary>
    Wildcard,
}

/// <summary>
/// The tunable knobs behind a bot's play. A <see cref="BotLevel"/> is a preset of these; anything
/// that tweaks them (a persona, say) is just another preset.
/// </summary>
/// <param name="LossAversion">How heavily a bust's lost line counts against the next card's value. 1 is face value.</param>
/// <param name="ChaseFlip7From">
/// How many numbers down before the +15 starts pulling it on. 6 values only the bonus one card away;
/// 5 is greedy; 7 ignores it.
/// </param>
/// <param name="SelfFlipThreeRisk">The most three-card bust risk it accepts to play a Flip Three on itself. 0 never does.</param>
/// <param name="TableAware">
/// Counts every card face up on the table as gone, not just its own. Never the discard pile or
/// anything from earlier rounds — that would be card counting.
/// </param>
/// <param name="LeaderFocus">0–1: how much the standings steer who it plays action cards on.</param>
/// <param name="ReadsTheGame">Pushes when someone's about to win, loosens when well behind, tightens when well ahead.</param>
/// <param name="MoodSwing">How far each round's mood can nudge its loss aversion either way, as a fraction.</param>
/// <param name="MistakeRate">Chance per decision of a gut call that ignores the math entirely.</param>
public sealed record BotProfile(
    double LossAversion,
    int ChaseFlip7From,
    double SelfFlipThreeRisk,
    bool TableAware,
    double LeaderFocus,
    bool ReadsTheGame,
    double MoodSwing,
    double MistakeRate)
{
    public static readonly BotProfile Cautious = new(
        LossAversion: 1.6, ChaseFlip7From: 7, SelfFlipThreeRisk: 0, TableAware: false,
        LeaderFocus: 0.2, ReadsTheGame: false, MoodSwing: 0.15, MistakeRate: 0.04);

    public static readonly BotProfile Balanced = new(
        LossAversion: 1.0, ChaseFlip7From: 6, SelfFlipThreeRisk: 0.15, TableAware: false,
        LeaderFocus: 0.4, ReadsTheGame: false, MoodSwing: 0.2, MistakeRate: 0.05);

    public static readonly BotProfile Greedy = new(
        LossAversion: 0.6, ChaseFlip7From: 5, SelfFlipThreeRisk: 0.5, TableAware: false,
        LeaderFocus: 0.3, ReadsTheGame: false, MoodSwing: 0.25, MistakeRate: 0.07);

    public static readonly BotProfile Shark = new(
        LossAversion: 1.0, ChaseFlip7From: 6, SelfFlipThreeRisk: 0.25, TableAware: true,
        LeaderFocus: 0.9, ReadsTheGame: true, MoodSwing: 0.1, MistakeRate: 0.01);

    /// <summary>The levels a Random or Wildcard bot draws from.</summary>
    public static readonly IReadOnlyList<BotLevel> Concrete =
        [BotLevel.Cautious, BotLevel.Balanced, BotLevel.Greedy, BotLevel.Shark];

    /// <summary>The preset for a concrete level. Random and Wildcard resolve to one of these first.</summary>
    public static BotProfile For(BotLevel level) => level switch
    {
        BotLevel.Cautious => Cautious,
        BotLevel.Balanced => Balanced,
        BotLevel.Greedy => Greedy,
        BotLevel.Shark => Shark,
        _ => throw new ArgumentOutOfRangeException(nameof(level), level, "Resolve Random and Wildcard to a concrete level first."),
    };
}
