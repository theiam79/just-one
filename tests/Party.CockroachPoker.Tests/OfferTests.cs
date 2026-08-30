using static Party.CockroachPoker.Tests.TestGame;

namespace Party.CockroachPoker.Tests;

/// <summary>
/// The offer: a card, a victim and a word, all in the same breath.
/// </summary>
/// <remarks>
/// It is the only move that starts a round and the only one that ever spends a card out of a hand —
/// everything after it is about a card already in the air. The three parts arrive together on
/// purpose, because a room that held a half-made offer would be publishing the pause between
/// picking a card and finding the nerve to name it.
/// <para>
/// The guards below are the whole of what stands between the leader and a move the table could not
/// have watched happen at a real one, so each of them is pinned to its exact wording: these strings
/// are read by a player mid-bluff and are as much a part of the game as the rules they enforce.
/// </para>
/// </remarks>
public class OfferTests
{
    /// <summary>Alice leads holding three rats; Bob and Carol are there to be lied to.</summary>
    private static CockroachPokerRoom Table() => Started3([Rat, Rat, Rat], [Bat], [Fly]);

    [Test]
    public async Task Spends_exactly_the_card_it_names_and_nobody_else_s()
    {
        var room = Table();
        var held = room.HandOf(Alice).Count;
        var bobsHand = room.HandCount(Bob);
        // Three identical-looking rats, so an offer that went by creature rather than by id would
        // still pass every other assertion here.
        var chosen = room.HandOf(Alice).Last(c => c.Creature == Rat);

        room.Offer(Alice, chosen.Id, Bob, Rat);

        await Assert.That(room.HandOf(Alice).Count).IsEqualTo(held - 1);
        await Assert.That(room.HandOf(Alice).Any(c => c.Id == chosen.Id)).IsFalse();
        await Assert.That(room.Held(Alice, Rat)).IsEqualTo(2);
        // The card is in the air, not in Bob's hand — being given one is not receiving it.
        await Assert.That(room.HandCount(Bob)).IsEqualTo(bobsHand);
    }

    [Test]
    public async Task Leaves_the_offerer_alone_in_the_visited_set_and_alone_among_the_peekers()
    {
        var room = Table();
        room.Offer(Alice, room.CardOf(Alice, Rat), Bob, Toad);

        await Assert.That(room.Pass!.Visited).IsEquivalentTo(new[] { Alice });
        await Assert.That(room.Pass!.Peekers).IsEquivalentTo(new[] { Alice });
        await Assert.That(room.Pass!.OffererId).IsEqualTo(Alice);
        await Assert.That(room.Pass!.HolderId).IsEqualTo(Bob);
    }

    [Test]
    public async Task Publishes_the_claim_and_never_the_card()
    {
        var room = Table();
        room.Offer(Alice, room.CardOf(Alice, Rat), Bob, Toad);

        await Assert.That(room.Pass!.Claim).IsEqualTo(Toad);
        await Assert.That(room.Pass!.ClaimantId).IsEqualTo(Alice);
        await Assert.That(room.Pass!.HolderCommitted).IsFalse();
        await Assert.That(room.Pass!.HolderMustCall).IsFalse();
    }

    [Test]
    public async Task Opens_the_chain_with_the_offerer_speaking_from_their_own_hand()
    {
        var room = Table();
        room.Offer(Alice, room.CardOf(Alice, Rat), Bob, Toad);

        var chain = room.Pass!.Chain;
        await Assert.That(chain.Count).IsEqualTo(1);
        await Assert.That(chain[0]).IsEqualTo(new ClaimLink(Alice, Bob, Toad, ClaimSight.Own));
    }

    [Test]
    public async Task Hands_the_whole_decision_to_the_target()
    {
        var room = Table();
        room.Offer(Alice, room.CardOf(Alice, Rat), Bob, Rat);

        await Assert.That(room.Phase).IsEqualTo(CockroachPokerPhase.Responding);
        await Assert.That(room.WaitingOn).IsEqualTo(Bob);
        await Assert.That(room.LeaderId).IsEqualTo(Alice);   // the lead follows the card, not the offer
    }

    [Test]
    public async Task Puts_the_card_in_the_air_rather_than_in_anybody_s_pile()
    {
        var room = Table();
        room.Offer(Alice, room.CardOf(Alice, Rat), Bob, Rat);

        await Assert.That(room.CardInFlight).IsTrue();
        await Assert.That(room.Order.Sum(id => room.PileOf(id).Count)).IsEqualTo(0);
        await Assert.That(room.RoundNumber).IsEqualTo(1);
        await Assert.That(room.LastResolution).IsNull();
    }

    [Test]
    public async Task Offering_out_of_turn_is_refused()
    {
        var room = Table();

        var error = ExpectRuleError(() => room.Offer(Bob, room.CardOf(Bob, Bat), Carol, Bat));

        await Assert.That(error.Message).IsEqualTo("It's not your turn to give a card.");
    }

    [Test]
    public async Task Offering_to_yourself_is_refused()
    {
        var room = Table();

        var error = ExpectRuleError(() => room.Offer(Alice, room.CardOf(Alice, Rat), Alice, Rat));

        await Assert.That(error.Message).IsEqualTo("You have to give it to somebody else.");
    }

    [Test]
    public async Task Offering_to_somebody_who_never_sat_down_is_refused()
    {
        var room = Table();

        var error = ExpectRuleError(() => room.Offer(Alice, room.CardOf(Alice, Rat), Dave, Rat));

        await Assert.That(error.Message).IsEqualTo("They're not in this game.");
    }

    [Test]
    public async Task Offering_to_a_spectator_who_arrived_after_the_deal_is_refused()
    {
        var room = Table();
        room.Join(Dave, "Dave");
        room.PlayerConnected(Dave);

        // He is in the room and on the screen, but the whole deck was dealt before he got here.
        var error = ExpectRuleError(() => room.Offer(Alice, room.CardOf(Alice, Rat), Dave, Rat));

        await Assert.That(error.Message).IsEqualTo("They're not in this game.");
        await Assert.That(room.Order.Contains(Dave)).IsFalse();
    }

    [Test]
    public async Task Offering_a_card_out_of_somebody_else_s_hand_is_refused()
    {
        var room = Table();

        var error = ExpectRuleError(() => room.Offer(Alice, room.CardOf(Bob, Bat), Bob, Bat));

        await Assert.That(error.Message).IsEqualTo("That card isn't in your hand.");
    }

    [Test]
    public async Task Offering_a_card_that_does_not_exist_is_refused()
    {
        var room = Table();

        var error = ExpectRuleError(() => room.Offer(Alice, -1, Bob, Rat));

        await Assert.That(error.Message).IsEqualTo("That card isn't in your hand.");
    }

    [Test]
    public async Task A_refused_offer_leaves_the_round_exactly_where_it_was()
    {
        var room = Table();
        var held = room.HandOf(Alice).Count;

        ExpectRuleError(() => room.Offer(Alice, room.CardOf(Alice, Rat), Alice, Rat));
        ExpectRuleError(() => room.Offer(Alice, room.CardOf(Alice, Rat), Bob, (Creature)99));

        // Atomicity is the point of composing the offer on the client: a rejected one must not
        // leave a card missing from a hand, and above all must not leave one half in the air.
        await Assert.That(room.HandOf(Alice).Count).IsEqualTo(held);
        await Assert.That(room.Phase).IsEqualTo(CockroachPokerPhase.Offering);
        await Assert.That(room.Pass).IsNull();
        await Assert.That(room.CardInFlight).IsFalse();
        await Assert.That(room.WaitingOn).IsEqualTo(Alice);
    }

    [Test]
    public async Task A_leader_playing_their_last_card_says_so_out_loud()
    {
        // A deck of exactly three, so Alice's first offer is also her last card.
        var room = StartedOn(Deck(Rat, Bat, Fly), 3);
        room.Offer(Alice, room.CardOf(Alice, Rat), Bob, Rat);

        await Assert.That(room.HandCount(Alice)).IsEqualTo(0);
        await Assert.That(room.Logged(CockroachPokerLogKind.Info, "Alice has played their last card.")).IsTrue();
    }

    [Test]
    public async Task A_leader_with_cards_left_says_nothing_about_their_hand()
    {
        var room = Table();
        room.Offer(Alice, room.CardOf(Alice, Rat), Bob, Rat);

        await Assert.That(room.Narrations().Any(t => t.Contains("last card"))).IsFalse();
    }
}
