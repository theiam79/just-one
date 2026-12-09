namespace Party.NahMate;

/// <summary>
/// The categories Nah Mate tags its <see cref="Party.Core.NarrationEntry"/> lines with. Each
/// doubles as a CSS class the feed styles by, so the strings are part of the contract.
/// </summary>
/// <remarks>
/// There is deliberately no category for a pass. Chip totals are hidden, and a feed with a line
/// per "nah" would let anyone scroll back and count them — the pot growing in the middle is all
/// the table gets, the same as watching chips slide across a real one.
/// </remarks>
public static class NahMateLogKind
{
    /// <summary>Somebody took the card, and whatever chips were sitting on it.</summary>
    public const string Take = "nm-take";

    /// <summary>The table took a card for somebody who is away or ran out of time.</summary>
    public const string Away = "nm-away";

    /// <summary>The last card has gone; scores and who won.</summary>
    public const string End = "nm-end";

    /// <summary>The shared neutral category, styled once for the whole app.</summary>
    public const string Info = "info";
}
