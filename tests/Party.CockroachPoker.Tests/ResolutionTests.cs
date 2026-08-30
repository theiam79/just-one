using static Party.CockroachPoker.Tests.TestGame;

namespace Party.CockroachPoker.Tests;

/// <summary>
/// Turning the card over: the four ways a round can end, and the one card that moves when it does.
/// </summary>
/// <remarks>
/// The truth table has two independent halves and it is worth saying which, because summaries of
/// this game routinely fuse them. What the card <em>is</em> decides nothing on its own; what the
/// caller <em>said</em> decides nothing on its own; the card goes to whoever was wrong about the
/// pair. So a truthful claim is not safe and a lie is not fatal — either can end up in either pile,
/// and all four cells below are reachable from the same card.
/// <para>
/// The other half of this file is bookkeeping, which is duller and is the reason the game finishes:
/// exactly one card leaves a hand and exactly one pile grows per round, the taker leads the next
/// one, and nothing is left in the air afterwards.
/// </para>
/// </remarks>
public class ResolutionTests
{
    /// <summary>Alice leads holding rats; the others hold a card each so nobody is short.</summary>
    private static CockroachPokerRoom Table() => Started3([Rat, Rat, Rat], [Bat], [Fly]);

    // ---- the truth table ----

    [Test]
    public async Task Believing_a_truthful_claim_sends_the_card_back_to_the_claimant()
    {
        var room = Table();
        room.Offer(Alice, room.CardOf(Alice, Rat), Bob, Rat);
        room.Call(Bob, believed: true);

        var result = room.LastResolution!;
        await Assert.That(result.CallWasRight).IsTrue();
        await Assert.That(result.TakerId).IsEqualTo(Alice);
        await Assert.That(room.Piled(Alice, Rat)).IsEqualTo(1);
        await Assert.That(room.PileOf(Bob)).IsEmpty();
    }

    [Test]
    public async Task Doubting_a_truthful_claim_leaves_the_doubter_holding_it()
    {
        var room = Table();
        room.Offer(Alice, room.CardOf(Alice, Rat), Bob, Rat);
        room.Call(Bob, believed: false);

        var result = room.LastResolution!;
        await Assert.That(result.CallWasRight).IsFalse();
        await Assert.That(result.TakerId).IsEqualTo(Bob);
        await Assert.That(room.Piled(Bob, Rat)).IsEqualTo(1);
        await Assert.That(room.PileOf(Alice)).IsEmpty();
    }

    [Test]
    public async Task Believing_a_lie_leaves_the_believer_holding_it()
    {
        var room = Table();
        room.Offer(Alice, room.CardOf(Alice, Rat), Bob, Toad);
        room.Call(Bob, believed: true);

        var result = room.LastResolution!;
        await Assert.That(result.CallWasRight).IsFalse();
        await Assert.That(result.TakerId).IsEqualTo(Bob);
        // He took a rat, whatever he was promised — the claim is not what lands.
        await Assert.That(room.Piled(Bob, Rat)).IsEqualTo(1);
        await Assert.That(room.Piled(Bob, Toad)).IsEqualTo(0);
    }

    [Test]
    public async Task Doubting_a_lie_sends_the_card_back_to_the_liar()
    {
        var room = Table();
        room.Offer(Alice, room.CardOf(Alice, Rat), Bob, Toad);
        room.Call(Bob, believed: false);

        var result = room.LastResolution!;
        await Assert.That(result.CallWasRight).IsTrue();
        await Assert.That(result.TakerId).IsEqualTo(Alice);
        await Assert.That(room.Piled(Alice, Rat)).IsEqualTo(1);
        await Assert.That(room.PileOf(Bob)).IsEmpty();
    }

    // ---- what happens next ----

    [Test]
    [Arguments(true)]
    [Arguments(false)]
    public async Task Whoever_takes_the_card_leads_the_next_round(bool believed)
    {
        var room = Table();
        room.Offer(Alice, room.CardOf(Alice, Rat), Bob, Rat);
        room.Call(Bob, believed);

        // No rotation anywhere in this game: the lead simply follows the card, which is why
        // whether Bob believed Alice decides who is asked the next question.
        await Assert.That(room.LeaderId).IsEqualTo(room.LastResolution!.TakerId);
        await Assert.That(room.LeaderId).IsEqualTo(believed ? Alice : Bob);
        await Assert.That(room.Phase).IsEqualTo(CockroachPokerPhase.Offering);
        await Assert.That(room.WaitingOn).IsEqualTo(room.LeaderId);
    }

    [Test]
    public async Task Nothing_is_left_in_the_air_once_the_card_has_landed()
    {
        var room = Table();
        room.Offer(Alice, room.CardOf(Alice, Rat), Bob, Rat);
        room.Call(Bob, believed: false);

        await Assert.That(room.Pass).IsNull();
        await Assert.That(room.CardInFlight).IsFalse();
        await Assert.That(room.EligibleTargets(Bob)).IsEmpty();
        await Assert.That(room.MayPass(Bob)).IsFalse();
        // Nobody is entitled to a peek at a card that is face up in front of everybody.
        await Assert.That(room.PeekOf(Alice)).IsNull();
        await Assert.That(room.PeekOf(Bob)).IsNull();
    }

    [Test]
    public async Task Exactly_one_card_leaves_a_hand_and_exactly_one_pile_grows()
    {
        var room = Table();
        var hands = room.Order.Sum(room.HandCount);

        room.Offer(Alice, room.CardOf(Alice, Rat), Bob, Rat);
        room.Call(Bob, believed: false);

        await Assert.That(room.Order.Sum(room.HandCount)).IsEqualTo(hands - 1);
        await Assert.That(room.Order.Sum(id => room.PileOf(id).Count)).IsEqualTo(1);
        await Assert.That(room.PileOf(Bob).Count).IsEqualTo(1);
    }

    [Test]
    public async Task The_arithmetic_holds_over_a_run_of_rounds()
    {
        var room = Started3([Rat], [Bat, Bat], [Fly]);
        var hands = room.Order.Sum(room.HandCount);

        room.Land(Alice, Bob, Rat);      // Bob doubts the truth and eats it, so Bob leads
        room.Land(Bob, Carol, Bat);
        room.Land(Carol, Alice, Fly);

        await Assert.That(room.Order.Sum(room.HandCount)).IsEqualTo(hands - 3);
        await Assert.That(room.Order.Sum(id => room.PileOf(id).Count)).IsEqualTo(3);
        await Assert.That(room.Piled(Bob, Rat)).IsEqualTo(1);
        await Assert.That(room.Piled(Carol, Bat)).IsEqualTo(1);
        await Assert.That(room.Piled(Alice, Fly)).IsEqualTo(1);
        await Assert.That(room.LeaderId).IsEqualTo(Alice);
    }

    [Test]
    public async Task The_round_number_counts_cards_resolved_rather_than_moves_made()
    {
        var room = Started3([Rat], [Bat], [Fly]);
        await Assert.That(room.RoundNumber).IsEqualTo(1);

        room.Offer(Alice, room.CardOf(Alice, Rat), Bob, Rat);
        room.PassItOn(Bob, peek: true);
        room.HandOn(Bob, Carol, Rat);
        // Three moves so far and the round has not moved, because no card has landed.
        await Assert.That(room.RoundNumber).IsEqualTo(1);

        room.Call(Carol, believed: true);
        await Assert.That(room.RoundNumber).IsEqualTo(2);

        room.Land(Bob, Carol, Bat);
        await Assert.That(room.RoundNumber).IsEqualTo(3);
    }

    // ---- what the resolution carries ----

    [Test]
    public async Task The_resolution_carries_the_card_that_actually_landed()
    {
        var room = Table();
        var offered = room.HandOf(Alice).First(c => c.Creature == Rat);
        room.Offer(Alice, offered.Id, Bob, Toad);
        room.Call(Bob, believed: true);

        var result = room.LastResolution!;
        // Colour and all, which is safe only here: a Resolution cannot exist before the card is
        // face up in somebody's pile.
        await Assert.That(result.Card).IsEqualTo(offered);
        await Assert.That(room.PileOf(Bob)[0]).IsEqualTo(offered);
    }

    [Test]
    public async Task The_resolution_carries_the_declaration_and_who_made_it()
    {
        var room = Table();
        room.Offer(Alice, room.CardOf(Alice, Rat), Bob, Toad);
        room.Call(Bob, believed: true);

        var result = room.LastResolution!;
        await Assert.That(result.RoundNumber).IsEqualTo(1);
        await Assert.That(result.ClaimantId).IsEqualTo(Alice);
        await Assert.That(result.Claim).IsEqualTo(Toad);
        await Assert.That(result.CallerId).IsEqualTo(Bob);
        await Assert.That(result.Believed).IsTrue();
        await Assert.That(result.CallWasRight).IsFalse();
        await Assert.That(result.TakerId).IsEqualTo(Bob);
    }

    [Test]
    public async Task The_resolution_carries_the_whole_chain_so_the_reveal_can_mark_all_of_it()
    {
        var room = Started4([Rat], [Bat], [Fly], [Toad]);
        room.Offer(Alice, room.CardOf(Alice, Rat), Bob, Rat);   // the truth
        room.PassItOn(Bob, peek: true);
        room.HandOn(Bob, Carol, Bat);                           // a lie, and he knew it
        room.PassItOn(Carol, peek: false);
        room.HandOn(Carol, Dave, Fly);                          // a lie, and she didn't know
        room.Call(Dave, believed: false);

        var chain = room.LastResolution!.Chain;
        await Assert.That(chain.Count).IsEqualTo(3);
        await Assert.That(chain[0]).IsEqualTo(new ClaimLink(Alice, Bob, Rat, ClaimSight.Own));
        await Assert.That(chain[1]).IsEqualTo(new ClaimLink(Bob, Carol, Bat, ClaimSight.Peeked));
        await Assert.That(chain[2]).IsEqualTo(new ClaimLink(Carol, Dave, Fly, ClaimSight.Blind));

        // Dave judged Carol, so Carol is who the correct call punishes — not Alice, who told the
        // truth three claims ago and has been out of it ever since.
        await Assert.That(room.LastResolution!.ClaimantId).IsEqualTo(Carol);
        await Assert.That(room.LastResolution!.TakerId).IsEqualTo(Carol);
    }

    [Test]
    public async Task The_resolution_is_a_snapshot_rather_than_a_window_on_the_next_round()
    {
        var room = Started3([Rat], [Bat, Bat], [Fly]);
        room.Land(Alice, Bob, Rat);
        var first = room.LastResolution!;

        room.Offer(Bob, room.CardOf(Bob, Bat), Carol, Bat);

        // A card is in the air again and the strip on the table still shows the last one, which is
        // what makes the round just played readable while the next is being decided.
        await Assert.That(room.LastResolution).IsEqualTo(first);
        await Assert.That(first.Chain.Count).IsEqualTo(1);
        await Assert.That(room.CardInFlight).IsTrue();

        room.Call(Carol, believed: false);
        await Assert.That(room.LastResolution).IsNotEqualTo(first);
        await Assert.That(room.LastResolution!.RoundNumber).IsEqualTo(2);
    }
}
