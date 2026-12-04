using Party.Flip7;

namespace Party.Web.Components.Game;

/// <summary>
/// How bots read in the UI: a level's label and description, a persona's tagline, and the keys
/// one picker uses to offer both.
/// </summary>
public static class BotLevels
{
    /// <summary>Every level, in the order the host is offered them.</summary>
    public static readonly IReadOnlyList<BotLevel> All =
        [BotLevel.Cautious, BotLevel.Balanced, BotLevel.Greedy, BotLevel.Shark, BotLevel.Random, BotLevel.Wildcard];

    public static string Key(BotLevel level) => $"level:{level}";

    public static string Key(BotPersona persona) => $"persona:{persona.Id}";

    /// <summary>A <see cref="BotLevel"/> or <see cref="BotPersona"/> back from its key, or null if it's neither.</summary>
    public static object? Parse(string key) => key.Split(':', 2) switch
    {
        ["level", var name] when Enum.TryParse<BotLevel>(name, out var level) && Enum.IsDefined(level) => level,
        ["persona", var id] => BotPersona.Find(id),
        _ => null,
    };

    public static string Label(BotLevel level) => level.ToString();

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

    /// <summary>What the picker says about whatever is picked.</summary>
    public static string Describe(string key) => Parse(key) switch
    {
        BotPersona persona => $"{persona.Emoji} {persona.Tagline}",
        BotLevel level => Describe(level),
        _ => "",
    };
}
