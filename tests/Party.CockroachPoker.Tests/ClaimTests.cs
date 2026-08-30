using static Party.CockroachPoker.Tests.TestGame;

namespace Party.CockroachPoker.Tests;

/// <summary>
/// What you are allowed to say, which is very nearly everything.
/// </summary>
/// <remarks>
/// This file exists to pin an absence. There is exactly one illegal claim in Cockroach Poker and it
/// is not a rules violation at all — it is a value outside the eight creatures, which since
/// <see cref="Creature"/> is an enum can only arrive from somebody casting a bad int. Everything a
/// player could actually mean by a claim is legal: the truth, the same word that was just said to
/// you, a creature you hold none of, and above all the creature that would finish the person you
/// are handing it to.
/// <para>
/// It is worth a file of its own because "surely you can't say <em>that</em>" is the natural
/// instinct and every guard that acted on it would quietly remove a real move from the game. A
/// claim you are forbidden to repeat makes the incoming word a tell; a claim you are forbidden to
/// aim at somebody's third rat removes the whole endgame.
/// </para>
/// </remarks>
public class ClaimTests
{
    [Test]
    public async Task A_claim_may_simply_be_the_truth()
    {
        var room = Started3([Rat], [Bat], [Fly]);
        room.Offer(Alice, room.CardOf(Alice, Rat), Bob, Rat);

        await Assert.That(room.Pass!.Claim).IsEqualTo(Rat);
        await Assert.That(room.PeekOf(Alice)).IsEqualTo(Rat);
    }

    [Test]
    public async Task A_claim_may_repeat_the_one_that_came_in()
    {
        var room = Started4([Rat], [Bat], [Fly], [Toad]);
        room.Offer(Alice, room.CardOf(Alice, Rat), Bob, Scorp);
        room.PassItOn(Bob, peek: true);
        room.HandOn(Bob, Carol, Scorp);

        // "That's what I was told" is a real thing to say, and the only reason to forbid it would
        // be tidiness — which would then make the repeated word mean something it doesn't.
        await Assert.That(room.Pass!.Claim).IsEqualTo(Scorp);
        await Assert.That(room.Pass!.Chain[0].Claim).IsEqualTo(Scorp);
        await Assert.That(room.Pass!.Chain[1].Claim).IsEqualTo(Scorp);
    }

    [Test]
    public async Task A_peeker_may_pass_the_truth_on_unchanged()
    {
        var room = Started4([Rat], [Bat], [Fly], [Toad]);
        room.Offer(Alice, room.CardOf(Alice, Rat), Bob, Rat);
        room.PassItOn(Bob, peek: true);
        room.HandOn(Bob, Carol, Rat);
        room.Call(Carol, believed: true);

        await Assert.That(room.LastResolution!.CallWasRight).IsTrue();
        await Assert.That(room.Piled(Bob, Rat)).IsEqualTo(1);
    }

    [Test]
    public async Task A_blind_passer_may_name_anything_at_all()
    {
        var room = Started4([Rat], [Bat], [Fly], [Toad]);
        room.Offer(Alice, room.CardOf(Alice, Rat), Bob, Rat);
        room.PassItOn(Bob, peek: false);
        room.HandOn(Bob, Carol, Spider);

        // He has no idea what it is, which is exactly what makes the claim worth making — and the
        // table is told he didn't look, so the bluff is an honest one.
        await Assert.That(room.Pass!.Claim).IsEqualTo(Spider);
        await Assert.That(room.Pass!.Chain[1].Sight).IsEqualTo(ClaimSight.Blind);
        await Assert.That(room.PeekOf(Bob)).IsNull();
    }

    [Test]
    public async Task A_claim_may_name_a_creature_the_claimant_holds_none_of()
    {
        // Every bat in this deal is Bob's, so Alice is naming something she has never seen.
        var room = Started3([Rat], [Bat], [Fly]);
        await Assert.That(room.Held(Alice, Bat)).IsEqualTo(0);

        room.Offer(Alice, room.CardOf(Alice, Rat), Bob, Bat);

        await Assert.That(room.Pass!.Claim).IsEqualTo(Bat);
    }

    [Test]
    public async Task Every_one_of_the_eight_is_a_legal_claim()
    {
        // A fresh room each time, because an offer is not something you can make twice.
        foreach (var claim in Creatures.All)
        {
            var room = Started3([Rat], [Bat], [Fly]);
            room.Offer(Alice, room.CardOf(Alice, Rat), Bob, claim);

            await Assert.That(room.Pass!.Claim).IsEqualTo(claim);
            await Assert.That(room.Phase).IsEqualTo(CockroachPokerPhase.Responding);
        }
    }

    [Test]
    public async Task A_claim_may_name_the_creature_that_would_finish_the_player_it_is_aimed_at()
    {
        // Carol is one rat off losing, and saying "rat" to her is the sharpest legal move in the
        // game. A guard that stopped it would be removing the endgame, not protecting anybody.
        var room = Started3([Rat, Bat, Toad], [Fly], [Rat, Rat, Stink]);
        room.Land(Alice, Carol, Rat);
        room.Land(Carol, Carol, Rat);
        room.Land(Carol, Carol, Rat);
        room.Land(Carol, Alice, Stink);
        await Assert.That(room.Piled(Carol, Rat)).IsEqualTo(3);
        await Assert.That(room.SetThreshold).IsEqualTo(4);

        room.Offer(Alice, room.CardOf(Alice, Bat), Carol, Rat);

        await Assert.That(room.Pass!.Claim).IsEqualTo(Rat);
        await Assert.That(room.Pass!.HolderId).IsEqualTo(Carol);
        await Assert.That(room.Phase).IsEqualTo(CockroachPokerPhase.Responding);
    }

    [Test]
    public async Task Head_to_head_a_claim_may_name_a_creature_four_of_which_are_already_down()
    {
        // Four of a creature is only fatal below the head-to-head threshold, so this is the one
        // shape where a creature really is "four out" on the table and the game carries on.
        var room = Started2([], [Rat, Toad], [Rat, Rat, Rat, Bat]);
        room.Land(Alice, Bob, Rat);
        room.Land(Bob, Bob, Rat);
        room.Land(Bob, Bob, Rat);
        room.Land(Bob, Bob, Rat);

        await Assert.That(room.SetThreshold).IsEqualTo(5);
        await Assert.That(room.Piled(Bob, Rat)).IsEqualTo(4);
        await Assert.That(room.Phase).IsEqualTo(CockroachPokerPhase.Offering);
        await Assert.That(room.LeaderId).IsEqualTo(Bob);

        room.Offer(Bob, room.CardOf(Bob, Bat), Alice, Rat);

        await Assert.That(room.Pass!.Claim).IsEqualTo(Rat);
    }

    // ---- the one thing that is refused ----

    [Test]
    public async Task A_hand_on_naming_something_outside_the_eight_is_refused()
    {
        var room = Started4([Rat], [Bat], [Fly], [Toad]);
        room.Offer(Alice, room.CardOf(Alice, Rat), Bob, Rat);
        room.PassItOn(Bob, peek: true);

        var error = ExpectRuleError(() => room.HandOn(Bob, Carol, (Creature)99));

        await Assert.That(error.Message).IsEqualTo("Name one of the eight creatures.");
        // Refused, and the commitment he already made stands: he is still passing, still holding.
        await Assert.That(room.Phase).IsEqualTo(CockroachPokerPhase.Passing);
        await Assert.That(room.Pass!.HolderId).IsEqualTo(Bob);
        await Assert.That(room.Pass!.Claim).IsEqualTo(Rat);
    }

    [Test]
    [Arguments(-1)]
    [Arguments(8)]
    [Arguments(99)]
    public async Task A_creature_cast_from_a_bad_int_is_refused_whichever_side_of_the_range_it_falls(int value)
    {
        var room = Started3([Rat], [Bat], [Fly]);

        var error = ExpectRuleError(() => room.Offer(Alice, room.CardOf(Alice, Rat), Bob, (Creature)value));

        await Assert.That(error.Message).IsEqualTo("Name one of the eight creatures.");
        await Assert.That(room.Pass).IsNull();
    }

    // ---- and what a claim is once it is made ----

    [Test]
    public async Task A_claim_cannot_be_taken_back_once_the_card_has_moved()
    {
        var room = Started3([Rat, Bat], [Fly], [Toad]);
        room.Offer(Alice, room.CardOf(Alice, Rat), Bob, Toad);

        // Not "you already offered" but "there is nothing to offer": the round has moved on to
        // somebody else's decision, and Alice has no move at all until the card lands.
        var again = ExpectRuleError(() => room.Offer(Alice, room.CardOf(Alice, Bat), Bob, Rat));
        await Assert.That(again.Message).IsEqualTo("That move isn't available right now.");

        var chasing = ExpectRuleError(() => room.HandOn(Alice, Carol, Rat));
        await Assert.That(chasing.Message).IsEqualTo("That move isn't available right now.");

        await Assert.That(room.Pass!.Claim).IsEqualTo(Toad);
        await Assert.That(room.Pass!.Chain.Count).IsEqualTo(1);
    }

    [Test]
    public async Task A_claimant_who_has_let_the_card_go_cannot_speak_for_it_again()
    {
        var room = Started4([Rat], [Bat], [Fly], [Toad]);
        room.Offer(Alice, room.CardOf(Alice, Rat), Bob, Rat);
        room.PassItOn(Bob, peek: true);
        room.HandOn(Bob, Carol, Toad);
        room.PassItOn(Carol, peek: false);   // a card is on offer again, but it is Carol's to name

        var error = ExpectRuleError(() => room.HandOn(Bob, Dave, Fly));

        await Assert.That(error.Message).IsEqualTo("That card isn't with you.");
        await Assert.That(room.Pass!.Claim).IsEqualTo(Toad);
        await Assert.That(room.Pass!.ClaimantId).IsEqualTo(Bob);
    }
}
