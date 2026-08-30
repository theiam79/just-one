namespace Party.CockroachPoker;

/// <summary>
/// The eight background colours each creature is printed in.
/// </summary>
/// <remarks>
/// Presentation only, and load-bearing only in that it makes each of the 64 cards distinct.
/// It has no rules function whatsoever, and that is enforced by shape rather than discipline:
/// every function in <see cref="CockroachPokerRules"/> takes <see cref="Creature"/>, never
/// <see cref="Card"/>, so a colour physically cannot reach one. Four cards of one colour in
/// front of a player is not a loss and never will be; four of one creature is.
/// </remarks>
public enum Colour { Amber, Blue, Green, Grey, Pink, Purple, Red, Teal }
