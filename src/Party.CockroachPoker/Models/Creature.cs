namespace Party.CockroachPoker;

/// <summary>
/// The eight creatures. A closed set of eight with no data of its own — matched by equality,
/// counted into piles, named in a claim — so an enum rather than a record.
/// </summary>
/// <remarks>
/// The printed names live in <see cref="Creatures"/> so the engine, the feed and the UI can
/// never drift apart on whether it is "Stink bug" or "stinkbug". It is "Stink bug": two words,
/// small b, exactly as the rulebook's card key prints it.
/// </remarks>
public enum Creature { Cockroach, Bat, Fly, Rat, Scorpion, Spider, StinkBug, Toad }

/// <summary>
/// The eight creatures as the players meet them: an order to render in, and the printed names.
/// </summary>
/// <remarks>
/// Everything here is presentation, which is why none of it lives on <see cref="Creature"/>'s side
/// of a rules decision. It is a single table so that a claim in the feed, a button in the claim
/// picker and a reveal line are incapable of disagreeing about what a creature is called.
/// </remarks>
public static class Creatures
{
    /// <summary>
    /// The eight, in a fixed order. The claim picker renders this order every single time and
    /// never re-sorts it: on a shared call, a button that moves is a tell about what the person
    /// clicking it knows.
    /// </summary>
    public static readonly IReadOnlyList<Creature> All = [.. Enum.GetValues<Creature>()];

    /// <summary>How a creature reads mid-sentence: "it really is a stink bug".</summary>
    public static string Name(Creature c) => c switch
    {
        Creature.StinkBug => "stink bug",
        _ => c.ToString().ToLowerInvariant(),
    };

    /// <summary>How a creature reads on a button or at the start of a sentence.</summary>
    public static string Title(Creature c) => c switch
    {
        Creature.StinkBug => "Stink bug",
        _ => c.ToString(),
    };

    /// <summary>All eight take "a" and none takes "an", which is why nothing here does article logic.</summary>
    public static string WithArticle(Creature c) => $"a {Name(c)}";
}
