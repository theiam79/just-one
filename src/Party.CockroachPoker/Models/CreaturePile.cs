namespace Party.CockroachPoker;

/// <summary>
/// One creature and how many of it somebody has face up. A pile is only ever read grouped —
/// "three rats" is the fact players act on; which three rats has never mattered to anyone.
/// </summary>
/// <remarks>
/// A struct because it is two words of data with value semantics, built in eights and thrown
/// away on every render. Ordering is the producer's business rather than this type's:
/// <see cref="CockroachPokerRules.Piles"/> sorts biggest first so a table, a target button and a
/// danger badge all read the threat off the front of the same list.
/// </remarks>
public readonly record struct CreaturePile(Creature Creature, int Count);
