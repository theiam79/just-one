namespace Party.CockroachPoker;

/// <summary>
/// One of the 64 cards.
/// </summary>
/// <remarks>
/// Unlike Flip 7's <c>Card</c> — a plain value record precisely so two 5s are interchangeable —
/// this one carries an <see cref="Id"/>. It has to: a hand may hold five rats and the offerer
/// has to name <em>which</em> one, and the UI keys a hand and a pile on it.
/// <para>
/// The id is handed out <em>after</em> the shuffle, in dealt order, and that ordering is
/// load-bearing rather than tidiness. Built creature-by-creature, ids 0–7 would all be
/// cockroaches and the id would <em>be</em> the answer. Shuffle first, number afterwards, always
/// — and note that the card in flight publishes no id at all (see <see cref="InFlight"/>), so
/// even the residual "which seat did this come from" channel is closed.
/// </para>
/// <para>
/// Every (creature, colour) pair exists exactly once, so <c>hand.Remove(card)</c> is an exact
/// check and <c>@key="card"</c> gives a correct DOM diff. A second deck would silently break
/// both; <c>DeckTests.Every_card_is_unique</c> guards it.
/// </para>
/// </remarks>
/// <param name="Id">Its place in the shuffled deck, and the handle a player names it by.</param>
/// <param name="Creature">The only part of a card the rules can see.</param>
/// <param name="Colour">Decoration, and the reason no two cards are the same card.</param>
public sealed record Card(int Id, Creature Creature, Colour Colour);
