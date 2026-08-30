using static Party.CockroachPoker.Tests.TestGame;

namespace Party.CockroachPoker.Tests;

/// <summary>
/// The other way to lose: running out of cards, which is only fatal at the moment somebody makes
/// you the leader.
/// </summary>
/// <remarks>
/// Being out of cards is not itself a loss, and the difference is the whole subtlety. A player
/// holding nothing is a full member of the table — they can be given a card, they can look at it,
/// they can pass it on and they can call — and they can sit like that through round after round
/// while everybody else plays. What they cannot do is take a card, because taking one makes them
/// the leader and the leader has to give something away.
/// <para>
/// So the same act, on the same empty hand, is safe or fatal depending on nothing but who ends up
/// with the card: call right and it goes back to the claimant, call wrong and it is yours.
/// </para>
/// </remarks>
public class EmptyHandTests
{
    /// <summary>
    /// Six cards, two each. Alice hands one to Bob, takes one from him, and is left with a single
    /// card and the lead — which is the position every test in this file starts from.
    /// </summary>
    private static CockroachPokerRoom AliceOnHerLastCard()
    {
        var room = StartedOn(Deck(Rat, Bat, Toad, Rat, Bat, Toad), 3);
        room.Land(Alice, Bob, Rat);   // Bob doubts a true claim and eats it, so Bob leads
        room.Land(Bob, Alice, Bat);   // and hands the lead straight back
        return room;
    }

    /// <summary>The same table one round later, with Alice's last card in front of Carol.</summary>
    private static CockroachPokerRoom AliceOutOfCards()
    {
        var room = AliceOnHerLastCard();
        room.Land(Alice, Carol, Rat);
        return room;
    }

    [Test]
    public async Task Giving_away_your_last_card_and_being_believed_ends_the_game()
    {
        var room = AliceOnHerLastCard();
        room.Offer(Alice, room.CardOf(Alice, Rat), Carol, Rat);
        room.Call(Carol, believed: true);

        // A right call sends the card back to whoever claimed it, and Alice has nothing to follow
        // it with.
        await Assert.That(room.Phase).IsEqualTo(CockroachPokerPhase.GameOver);
        await Assert.That(room.LoserId).IsEqualTo(Alice);
        await Assert.That(room.Loss).IsEqualTo(LossReason.EmptyHand);
        await Assert.That(room.LosingCreature).IsNull();
        await Assert.That(room.HandCount(Alice)).IsEqualTo(0);
        await Assert.That(room.Logged(
            CockroachPokerLogKind.Loss,
            "Alice has nothing left to give. Alice loses — everyone else wins.")).IsTrue();
    }

    [Test]
    public async Task Giving_away_your_last_card_and_being_doubted_does_not()
    {
        var room = AliceOnHerLastCard();
        room.Offer(Alice, room.CardOf(Alice, Rat), Carol, Rat);
        room.Call(Carol, believed: false);

        // The identical move, and Alice is fine: the card stayed with Carol, and so did the lead.
        await Assert.That(room.Phase).IsEqualTo(CockroachPokerPhase.Offering);
        await Assert.That(room.LoserId).IsNull();
        await Assert.That(room.HandCount(Alice)).IsEqualTo(0);
        await Assert.That(room.LeaderId).IsEqualTo(Carol);
    }

    [Test]
    public async Task A_player_with_nothing_left_can_still_be_given_a_card()
    {
        var room = AliceOutOfCards();
        room.Offer(Carol, room.CardOf(Carol, Toad), Alice, Toad);

        // Nothing about an empty hand shields you from being handed the next problem.
        await Assert.That(room.HandCount(Alice)).IsEqualTo(0);
        await Assert.That(room.Pass!.HolderId).IsEqualTo(Alice);
        await Assert.That(room.WaitingOn).IsEqualTo(Alice);
    }

    [Test]
    public async Task A_player_with_nothing_left_can_still_look_and_pass_it_on()
    {
        var room = AliceOutOfCards();
        room.Offer(Carol, room.CardOf(Carol, Toad), Alice, Toad);

        await Assert.That(room.MayPass(Alice)).IsTrue();
        await Assert.That(room.EligibleTargets(Alice)).IsEquivalentTo(new[] { Bob });

        room.PassItOn(Alice, peek: true);
        await Assert.That(room.PeekOf(Alice)).IsEqualTo(Toad);

        room.HandOn(Alice, Bob, Rat);   // a lie, which she is perfectly entitled to tell
        room.Call(Bob, believed: true);

        // Bob believed a lie, so Bob keeps it. Alice held a card, looked at it, lied about it and
        // walked away from the round without a card to her name.
        await Assert.That(room.Piled(Bob, Toad)).IsEqualTo(1);
        await Assert.That(room.LoserId).IsNull();
        await Assert.That(room.HandCount(Alice)).IsEqualTo(0);
    }

    [Test]
    public async Task Calling_right_on_an_empty_hand_is_safe()
    {
        var room = AliceOutOfCards();
        room.Offer(Carol, room.CardOf(Carol, Toad), Alice, Toad);
        room.Call(Alice, believed: true);

        // Right, so it goes back to Carol — and Carol still has a card to lead with.
        await Assert.That(room.LoserId).IsNull();
        await Assert.That(room.Phase).IsEqualTo(CockroachPokerPhase.Offering);
        await Assert.That(room.LeaderId).IsEqualTo(Carol);
        await Assert.That(room.Piled(Alice, Toad)).IsEqualTo(0);
        await Assert.That(room.HandCount(Alice)).IsEqualTo(0);
    }

    [Test]
    public async Task Calling_wrong_on_an_empty_hand_is_fatal()
    {
        var room = AliceOutOfCards();
        room.Offer(Carol, room.CardOf(Carol, Toad), Alice, Toad);
        room.Call(Alice, believed: false);

        // The same card, the same empty hand, the other declaration: Alice takes it, and taking it
        // is what makes her the leader of a round she cannot open.
        await Assert.That(room.LoserId).IsEqualTo(Alice);
        await Assert.That(room.Loss).IsEqualTo(LossReason.EmptyHand);
        await Assert.That(room.LosingCreature).IsNull();
        await Assert.That(room.Piled(Alice, Toad)).IsEqualTo(1);
    }

    [Test]
    public async Task Your_last_card_is_only_fatal_if_it_finds_its_way_back_to_you()
    {
        var room = AliceOnHerLastCard();
        room.Offer(Alice, room.CardOf(Alice, Rat), Bob, Rat);
        room.PassItOn(Bob, peek: false);
        room.HandOn(Bob, Carol, Bat);
        room.Call(Carol, believed: false);

        // Carol doubted a lie, which is a right call — and a right call punishes whoever last
        // spoke, so Alice's own last card lands on Bob. She is out of cards and out of danger.
        await Assert.That(room.LoserId).IsNull();
        await Assert.That(room.HandCount(Alice)).IsEqualTo(0);
        await Assert.That(room.Piled(Bob, Rat)).IsEqualTo(2);
        await Assert.That(room.LeaderId).IsEqualTo(Bob);
    }

    [Test]
    public async Task A_player_with_nothing_left_sits_through_round_after_round_unharmed()
    {
        // Bob leads, so the deal starts at him and Alice — last of the three — is dealt the short
        // hand. Four rats for her, five bats for Bob and five toads for Carol, which keeps every
        // pile well clear of four of anything.
        var room = StartedOn(
            Deck([.. Enumerable.Range(0, 14).Select(i => (i % 3) switch { 0 => Bat, 1 => Toad, _ => Rat })]),
            3,
            new Scripted(1));

        await Assert.That(room.LeaderId).IsEqualTo(Bob);
        await Assert.That(room.HandCount(Alice)).IsEqualTo(4);

        // Alice spends her four, taking the lead back from Bob and Carol in turn to do it.
        room.Land(Bob, Alice, Bat);
        room.Land(Alice, Carol, Rat);
        room.Land(Carol, Alice, Toad);
        room.Land(Alice, Bob, Rat);
        room.Land(Bob, Alice, Bat);
        room.Land(Alice, Carol, Rat);
        room.Land(Carol, Alice, Toad);
        room.Land(Alice, Bob, Rat);

        await Assert.That(room.HandCount(Alice)).IsEqualTo(0);
        await Assert.That(room.LoserId).IsNull();

        // Five more rounds between Bob and Carol. Alice is neither leader nor holder in any of
        // them, and an empty hand is nothing at all until somebody makes her take a card.
        for (var round = 0; round < 5; round++)
        {
            if (room.LeaderId == Bob)
            {
                room.Land(Bob, Carol, Bat);
            }
            else
            {
                room.Land(Carol, Bob, Toad);
            }

            await Assert.That(room.LoserId).IsNull();
            await Assert.That(room.HandCount(Alice)).IsEqualTo(0);
            await Assert.That(room.LeaderId).IsNotEqualTo(Alice);
        }

        await Assert.That(room.Phase).IsEqualTo(CockroachPokerPhase.Offering);
        await Assert.That(room.RoundNumber).IsEqualTo(14);
    }
}
