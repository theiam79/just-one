namespace Party.Flip7;

/// <summary>
/// A named bot with a fixed character: a preset of <see cref="BotProfile"/> knobs with a face on
/// it. Unlike a <see cref="BotLevel"/>, a persona is always the same opponent — sit down with Lucky
/// Lou and you know what you're in for, even if you can't predict any one card.
/// </summary>
/// <param name="Id">A stable key, for the UI to name it by.</param>
/// <param name="Name">Its name at the table. Short enough to be a player name.</param>
/// <param name="Emoji">Its mark next to its style.</param>
/// <param name="Style">One word for how it plays.</param>
/// <param name="Tagline">A line about it, shown when picking it.</param>
public sealed record BotPersona(string Id, string Name, string Emoji, string Style, string Tagline, BotProfile Profile)
{
    public static readonly BotPersona Mabel = new(
        "mabel", "Grandma Mabel", "🧶", "careful",
        "Banks anything over a dozen. Has never busted in her life (she says).",
        new(LossAversion: 2.2, ChaseFlip7From: 7, SelfFlipThreeRisk: 0, TableAware: false,
            LeaderFocus: 0.1, ReadsTheGame: false, MoodSwing: 0.05, MistakeRate: 0.02));

    public static readonly BotPersona Lou = new(
        "lou", "Lucky Lou", "🎲", "reckless",
        "Believes in streaks. Turns a Flip Three on himself just to feel something.",
        new(LossAversion: 0.35, ChaseFlip7From: 5, SelfFlipThreeRisk: 0.8, TableAware: false,
            LeaderFocus: 0.2, ReadsTheGame: false, MoodSwing: 0.3, MistakeRate: 0.1));

    public static readonly BotPersona Professor = new(
        "professor", "The Professor", "🎓", "by the book",
        "Pure expected value, every single time. No nerves, no hunches, no mercy for the leader either.",
        new(LossAversion: 1.0, ChaseFlip7From: 6, SelfFlipThreeRisk: 0.2, TableAware: true,
            LeaderFocus: 0.3, ReadsTheGame: false, MoodSwing: 0, MistakeRate: 0));

    public static readonly BotPersona Viper = new(
        "viper", "Viper", "🐍", "cutthroat",
        "Plays the scoreboard, not the cards. Your big line is her favourite target.",
        new(LossAversion: 1.1, ChaseFlip7From: 6, SelfFlipThreeRisk: 0.1, TableAware: true,
            LeaderFocus: 1.0, ReadsTheGame: true, MoodSwing: 0.1, MistakeRate: 0.02));

    public static readonly BotPersona Jess = new(
        "jess", "Jackpot Jess", "💎", "bonus hunter",
        "Only the Flip 7 counts. Anything less is a warm-up.",
        new(LossAversion: 0.8, ChaseFlip7From: 4, SelfFlipThreeRisk: 0.6, TableAware: true,
            LeaderFocus: 0.3, ReadsTheGame: false, MoodSwing: 0.15, MistakeRate: 0.04));

    public static readonly BotPersona Max = new(
        "max", "Moody Max", "🌦️", "moody",
        "Bold one round, timid the next. Even Max doesn't know which you'll get.",
        new(LossAversion: 1.0, ChaseFlip7From: 6, SelfFlipThreeRisk: 0.3, TableAware: false,
            LeaderFocus: 0.4, ReadsTheGame: false, MoodSwing: 0.6, MistakeRate: 0.05));

    public static readonly BotPersona Rae = new(
        "rae", "Rookie Rae", "🐣", "rookie",
        "Still learning the rules. Unpredictable — mostly by accident.",
        new(LossAversion: 1.0, ChaseFlip7From: 7, SelfFlipThreeRisk: 0, TableAware: false,
            LeaderFocus: 0, ReadsTheGame: false, MoodSwing: 0.4, MistakeRate: 0.25));

    /// <summary>Every persona, in the order the host is offered them: gentlest first.</summary>
    public static readonly IReadOnlyList<BotPersona> All = [Rae, Mabel, Max, Professor, Jess, Lou, Viper];

    /// <summary>The persona with this <see cref="Id"/>, or null.</summary>
    public static BotPersona? Find(string id) => All.FirstOrDefault(p => p.Id == id);
}
