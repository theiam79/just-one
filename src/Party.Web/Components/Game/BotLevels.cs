using Party.Flip7;

namespace Party.Web.Components.Game;

/// <summary>How bot levels read in the UI: a short label and the one-line description behind it.</summary>
public static class BotLevels
{
    /// <summary>Every level, in the order the host is offered them.</summary>
    public static readonly IReadOnlyList<BotLevel> All =
        [BotLevel.Cautious, BotLevel.Balanced, BotLevel.Greedy, BotLevel.Shark, BotLevel.Random, BotLevel.Wildcard];

    public static string Label(BotLevel level) => level switch
    {
        BotLevel.Cautious => "Cautious",
        BotLevel.Balanced => "Balanced",
        BotLevel.Greedy => "Greedy",
        BotLevel.Shark => "Shark",
        BotLevel.Random => "Random",
        BotLevel.Wildcard => "Wildcard",
        _ => level.ToString(),
    };

    public static string Describe(BotLevel level) => level switch
    {
        BotLevel.Cautious => "Hates to bust: stays early and never Flip Threes itself.",
        BotLevel.Balanced => "Weighs the bust risk against what the next card is worth.",
        BotLevel.Greedy => "Shrugs off busts and races for the Flip 7 bonus.",
        BotLevel.Shark => "Reads the whole table and the scores, and rarely slips up.",
        BotLevel.Random => "One of the four, picked in secret for the whole game.",
        BotLevel.Wildcard => "One of the four, picked in secret afresh every round.",
        _ => "",
    };
}
