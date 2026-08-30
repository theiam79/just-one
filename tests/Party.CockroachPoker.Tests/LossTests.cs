using static Party.CockroachPoker.Tests.TestGame;

namespace Party.CockroachPoker.Tests;

/// <summary>
/// The set: too many of one creature in front of you and the game is over.
/// </summary>
/// <remarks>
/// Everything here turns on the check being about a <em>pile</em> rather than about a card. Four
/// of a creature is fatal; four of a colour is nothing, three of every creature in the game is
/// nothing, and head to head — where ten cards are out and each player holds half the deck — the
/// number is five. The one card that ends it is the one that lands, so the check runs the instant
/// it lands and the loser never gets the lead they would otherwise have taken with it.
/// <para>
/// Piles are built here out of real rounds rather than by reaching into the room, so each of these
/// is also, incidentally, a demonstration that a pile can get into that state at all.
/// </para>
/// </remarks>
public class LossTests
{
    /// <summary>
    /// Bob's fourth rat, landed from Carol's hand so that somebody else holds the lead when it
    /// arrives — otherwise "the loser never leads" would be true for a reason that isn't the rule.
    /// </summary>
    private static CockroachPokerRoom BobsFourthRat()
    {
        var room = Started3([Rat], [Rat, Rat, Bat], [Rat]);
        room.Land(Alice, Bob, Rat);    // the lead follows the card, so Bob leads from here
        room.Land(Bob, Bob, Rat);
        room.Land(Bob, Bob, Rat);
        room.Land(Bob, Carol, Bat);    // hand the lead to Carol, who has the fatal rat
        room.Land(Carol, Bob, Rat);
        return room;
    }

    [Test]
    public async Task Three_of_a_creature_is_only_a_warning()
    {
        var room = Started3([Rat], [Rat, Rat, Bat], [Rat]);
        room.Land(Alice, Bob, Rat);
        room.Land(Bob, Bob, Rat);
        room.Land(Bob, Bob, Rat);

        await Assert.That(room.Piled(Bob, Rat)).IsEqualTo(3);
        await Assert.That(room.LoserId).IsNull();
        await Assert.That(room.Phase).IsEqualTo(CockroachPokerPhase.Offering);
    }

    [Test]
    public async Task The_fourth_of_a_creature_ends_the_game_where_it_lands()
    {
        var room = BobsFourthRat();

        await Assert.That(room.Phase).IsEqualTo(CockroachPokerPhase.GameOver);
        await Assert.That(room.LoserId).IsEqualTo(Bob);
        await Assert.That(room.Loss).IsEqualTo(LossReason.FourOfAKind);
        await Assert.That(room.LosingCreature).IsEqualTo(Rat);
        await Assert.That(room.Piled(Bob, Rat)).IsEqualTo(4);
    }

    [Test]
    public async Task The_loser_never_gets_the_lead_the_card_would_have_given_them()
    {
        var room = BobsFourthRat();

        // Carol led into the fatal round and still does. Taking a card is what makes you the
        // leader, and Bob's fourth rat never got that far: the set is checked before the lead moves.
        await Assert.That(room.LeaderId).IsEqualTo(Carol);
        await Assert.That(room.WaitingOn).IsNull();
        await Assert.That(room.DecisionDeadline).IsNull();
    }

    [Test]
    public async Task Nothing_is_left_in_flight_once_the_game_is_over()
    {
        var room = BobsFourthRat();

        await Assert.That(room.CardInFlight).IsFalse();
        await Assert.That(room.Pass).IsNull();
    }

    [Test]
    public async Task One_player_loses_and_everybody_else_wins()
    {
        var room = BobsFourthRat();

        // There is no score and no ranking in this game: the loser is the only distinguished seat.
        await Assert.That(room.Order.Count(id => id == room.LoserId)).IsEqualTo(1);
        await Assert.That(room.Order.Where(id => id != room.LoserId)).IsEquivalentTo(new[] { Alice, Carol });
    }

    [Test]
    public async Task A_set_and_an_empty_hand_at_once_is_reported_as_the_set()
    {
        // Twelve cards, four each: small enough that Bob can spend his whole hand and still be
        // handed a fourth rat by Carol on the round after his last card leaves him.
        var room = StartedOn(
            Deck(
                Rat, Rat, Rat,
                Bat, Rat, Bat,
                Bat, Spider, Bat,
                Bat, Toad, Bat),
            3);

        room.Land(Alice, Bob, Rat);
        room.Land(Bob, Bob, Rat);
        room.Land(Bob, Bob, Rat);
        room.Land(Bob, Bob, Spider);
        room.Land(Bob, Carol, Toad);   // Bob's last card, and it goes to somebody else
        await Assert.That(room.HandCount(Bob)).IsEqualTo(0);

        room.Land(Carol, Bob, Rat);

        // Both conditions are true of the same player at the same instant. The set is the louder
        // of the two and the one the rulebook names, so it is the one reported.
        await Assert.That(room.LoserId).IsEqualTo(Bob);
        await Assert.That(room.HandCount(Bob)).IsEqualTo(0);
        await Assert.That(room.Loss).IsEqualTo(LossReason.FourOfAKind);
        await Assert.That(room.LosingCreature).IsEqualTo(Rat);
        await Assert.That(room.Logged(
            CockroachPokerLogKind.Loss,
            "Bob takes their fourth rat. Bob loses — everyone else wins.")).IsTrue();
    }

    [Test]
    public async Task Three_of_every_single_creature_is_twenty_four_cards_and_no_loss()
    {
        // The one deal the interleaver cannot lay out, because naming all eight creatures leaves
        // it nothing to pad with — so this hand-rolls the round-the-table deal instead.
        var bob = new[] { Roach, Roach, Bat, Bat, Bat, Bat }
            .Concat(new[] { Fly, Rat, Scorp, Spider, Stink, Toad }.SelectMany(c => new[] { c, c, c }))
            .ToArray();
        var room = StartedOn(Stack([Roach, .. Filler(23)], bob, Filler(24)), 3);

        room.Land(Alice, Bob, Roach);   // Bob's first cockroach, and the lead with it
        room.Land(Bob, Bob, Roach);
        foreach (var creature in Creatures.All)
        {
            for (var n = 0; n < (creature == Roach ? 1 : 3); n++)
            {
                room.Land(Bob, Bob, creature);
            }
        }

        await Assert.That(room.PileOf(Bob).Count).IsEqualTo(24);
        foreach (var creature in Creatures.All)
        {
            await Assert.That(room.Piled(Bob, creature)).IsEqualTo(3);
        }

        // Twenty-four cards in front of him and he is in no danger at all: the threshold is a
        // statement about one creature, never about the size of the pile.
        await Assert.That(room.LoserId).IsNull();
        await Assert.That(room.Phase).IsEqualTo(CockroachPokerPhase.Offering);
    }

    [Test]
    public async Task Four_of_one_colour_is_not_a_set()
    {
        // Colour is decorative, and the rules functions take creatures so it physically cannot
        // reach this decision. The card numbering makes every fourth deck position share a colour,
        // which is what lets Alice land four of them.
        var room = StartedOn(
            Stack(
                [Roach, Toad, Bat, Toad, Fly, Toad, Rat, Toad],
                Filler(8),
                Filler(8),
                Filler(8)),
            4);

        room.Land(Alice, Alice, Roach);
        room.Land(Alice, Alice, Bat);
        room.Land(Alice, Alice, Fly);
        room.Land(Alice, Alice, Rat);

        var pile = room.PileOf(Alice);
        await Assert.That(pile.Count).IsEqualTo(4);
        await Assert.That(pile.Select(c => c.Colour).Distinct().Count()).IsEqualTo(1);
        await Assert.That(pile.Select(c => c.Creature).Distinct().Count()).IsEqualTo(4);
        await Assert.That(room.LoserId).IsNull();
        await Assert.That(room.Phase).IsEqualTo(CockroachPokerPhase.Offering);
    }

    [Test]
    public async Task Head_to_head_a_fourth_of_a_creature_is_survivable()
    {
        var room = HeadToHead();
        room.Land(Alice, Bob, Rat);
        room.Land(Bob, Bob, Rat);
        room.Land(Bob, Bob, Rat);
        room.Land(Bob, Bob, Rat);

        await Assert.That(room.SetThreshold).IsEqualTo(5);
        await Assert.That(room.Piled(Bob, Rat)).IsEqualTo(4);
        await Assert.That(room.LoserId).IsNull();
        await Assert.That(room.Phase).IsEqualTo(CockroachPokerPhase.Offering);
    }

    [Test]
    public async Task Head_to_head_the_fifth_is_the_one_that_ends_it()
    {
        var room = HeadToHead();
        room.Land(Alice, Bob, Rat);
        room.Land(Bob, Bob, Rat);
        room.Land(Bob, Bob, Rat);
        room.Land(Bob, Bob, Rat);
        room.Land(Bob, Alice, Toad);   // pass the lead back so the fifth arrives from outside
        room.Land(Alice, Bob, Rat);

        await Assert.That(room.LoserId).IsEqualTo(Bob);
        await Assert.That(room.Loss).IsEqualTo(LossReason.FourOfAKind);
        await Assert.That(room.LosingCreature).IsEqualTo(Rat);
        await Assert.That(room.Piled(Bob, Rat)).IsEqualTo(5);

        // The enum's name is the standard game's; what a player is told counts up to the room's
        // own threshold, so head to head this reads "fifth".
        await Assert.That(room.Logged(
            CockroachPokerLogKind.Loss,
            "Bob takes their fifth rat. Bob loses — everyone else wins.")).IsTrue();
    }

    /// <summary>
    /// Two players, five cards each behind the removed ten: Alice holds two rats to give away and
    /// Bob three to pile on himself, which is a fifth rat between them.
    /// </summary>
    private static CockroachPokerRoom HeadToHead() =>
        StartedOn(
            Deck(
                Bat, Bat, Bat, Bat, Bat, Bat, Bat, Bat, Bat, Bat,
                Rat, Rat,
                Rat, Rat,
                Bat, Rat,
                Bat, Toad,
                Bat, Bat),
            2);

    /// <summary>
    /// Cards nobody plays, in a creature no test in this file counts. Hands are dealt to capacity
    /// whatever a test asks for, and the padding must not quietly complete anybody's set.
    /// </summary>
    private static Creature[] Filler(int count) => [.. Enumerable.Repeat(Stink, count)];

    /// <summary>
    /// Deals equal-length hands round the table one card at a time, exactly as the room does.
    /// </summary>
    /// <remarks>
    /// <see cref="TestGame.Deal"/> is the tool for this everywhere else and is better at it —
    /// it pads to the real deal sizes and guarantees the padding cannot add to a creature a test
    /// is counting. It cannot help here, because these two tests name every creature there is
    /// (or need a hand shorter than a real deal makes), and a deck with nothing left to pad with
    /// is one the interleaver refuses.
    /// </remarks>
    private static Func<int, IReadOnlyList<Card>> Stack(params Creature[][] hands) => _ =>
        Cards(Enumerable.Range(0, hands[0].Length).SelectMany(i => hands.Select(h => h[i])));
}
