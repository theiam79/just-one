namespace Party.CockroachPoker;

/// <summary>
/// The categories Cockroach Poker tags its <see cref="Party.Core.NarrationEntry"/> lines with.
/// Each doubles as a CSS class the feed panel styles by, so the strings are part of the contract.
/// Prefixed, because "info", "draw" and "stay" are already taken and generic — except
/// <see cref="Info"/>, which is deliberately the app's shared neutral category.
/// </summary>
/// <remarks>
/// A category is as public as the line it tags, so it is bound by the same rule: it must be a
/// function of public state only. Tagging a line <see cref="Reveal"/> a beat early, or letting a
/// category vary with the face of the card in flight, leaks through the stylesheet just as surely
/// as printing the creature would.
/// </remarks>
public static class CockroachPokerLogKind
{
    /// <summary>Somebody said what a card is. Says nothing about whether it is true.</summary>
    public const string Claim = "cp-claim";

    /// <summary>Somebody looked, or pointedly did not. Never what they saw.</summary>
    public const string Peek = "cp-peek";

    /// <summary>A holder's declaration, made and locked before the card turns over.</summary>
    public const string Call = "cp-call";

    /// <summary>The card, face up at last, and who was right. The only lines that read it.</summary>
    public const string Reveal = "cp-reveal";

    /// <summary>One short of out. Public arithmetic over public piles, and the game's tension.</summary>
    public const string Danger = "cp-danger";

    /// <summary>It's over, and who it is over for.</summary>
    public const string Loss = "cp-loss";

    /// <summary>The table played somebody's card for them, and says so.</summary>
    public const string Away = "cp-away";

    /// <summary>The shared neutral category, styled once for the whole app.</summary>
    public const string Info = "info";
}
