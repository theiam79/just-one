using static Party.CockroachPoker.Tests.TestGame;

namespace Party.CockroachPoker.Tests;

/// <summary>
/// The end of the road: when everybody in the game has already had the card, the holder has to
/// decide, and the Pass button is not a button that is there but disabled — it was never coming.
/// </summary>
/// <remarks>
/// Whether it is coming is arithmetic over two public sets, the frozen seat list and the chain, so
/// every player at the table can work it out for themselves and nobody is ever surprised by it.
/// That is also why it cannot move under anybody: connections come and go and the host sits people
/// out, but none of that touches either set, so an affordance offered here is never retracted.
/// <para>
/// It needs no special case for two players. Order minus the offerer minus the holder is empty on
/// the very first hand-off, so head to head is just the general rule arriving early.
/// </para>
/// </remarks>
public class ForcedCallTests
{
    /// <summary>Walks a card from Alice all the way round a four-player table to Dave.</summary>
    private static CockroachPokerRoom RoundTheTable()
    {
        var room = Started4([Toad], [], [], []);
        room.Offer(Alice, room.CardOf(Alice, Toad), Bob, Rat);
        room.PassItOn(Bob, peek: true);
        room.HandOn(Bob, Carol, Bat);
        room.PassItOn(Carol, peek: true);
        room.HandOn(Carol, Dave, Fly);
        return room;
    }

    [Test]
    public async Task At_the_end_of_the_chain_there_is_nowhere_left_to_pass()
    {
        // T6. Dave's eligible set is {Alice, Bob, Carol} minus everyone who has held it, which is
        // all of them, minus himself.
        var room = RoundTheTable();

        await Assert.That(room.EligibleTargets(Dave)).IsEmpty();
        await Assert.That(room.MayPass(Dave)).IsFalse();
        await Assert.That(room.Pass!.HolderMustCall).IsTrue();

        var error = ExpectRuleError(() => room.PassItOn(Dave, peek: true));

        await Assert.That(error.Message).IsEqualTo("Everyone's seen this one — you have to call it.");
        await Assert.That(room.Phase).IsEqualTo(CockroachPokerPhase.Responding);
    }

    [Test]
    public async Task A_forced_holder_can_still_call_it_either_way()
    {
        // Forced means forced to decide, not forced into an answer.
        var room = RoundTheTable();
        room.Call(Dave, believed: false);

        await Assert.That(room.Piled(Carol, Toad)).IsEqualTo(1);
        await Assert.That(room.LeaderId).IsEqualTo(Carol);
    }

    [Test]
    public async Task At_three_players_the_second_receiver_is_always_forced()
    {
        // T10. Bob has exactly one place to send it, and whoever that is has none.
        var room = Started3([Toad], [], []);
        room.Offer(Alice, room.CardOf(Alice, Toad), Bob, Rat);

        await Assert.That(room.EligibleTargets(Bob)).IsEquivalentTo(new[] { Carol });
        await Assert.That(room.Pass!.HolderMustCall).IsFalse();

        room.PassItOn(Bob, peek: true);
        room.HandOn(Bob, Carol, Bat);

        await Assert.That(room.MayPass(Carol)).IsFalse();
        await Assert.That(room.Pass!.HolderMustCall).IsTrue();
    }

    [Test]
    public async Task Head_to_head_the_very_first_receiver_is_forced_with_no_special_case_for_it()
    {
        var room = Started2([], [Toad], []);
        room.Offer(Alice, room.CardOf(Alice, Toad), Bob, Rat);

        await Assert.That(room.EligibleTargets(Bob)).IsEmpty();
        await Assert.That(room.Pass!.HolderMustCall).IsTrue();

        var error = ExpectRuleError(() => room.PassItOn(Bob, peek: false));

        await Assert.That(error.Message).IsEqualTo("Everyone's seen this one — you have to call it.");
    }

    [Test]
    public async Task Whether_the_holder_must_call_is_settled_before_they_are_asked()
    {
        // Read once per holder, at the moment the card arrives, and it says the same thing for as
        // long as they hold it. It only ever becomes true by the chain growing, never under a
        // holder who is already looking at the question.
        var room = Started4([Toad], [], [], []);
        room.Offer(Alice, room.CardOf(Alice, Toad), Bob, Rat);
        await Assert.That(room.Pass!.HolderMustCall).IsFalse();

        room.PassItOn(Bob, peek: true);
        await Assert.That(room.Pass!.HolderMustCall).IsFalse();

        room.HandOn(Bob, Carol, Bat);
        await Assert.That(room.Pass!.HolderMustCall).IsFalse();

        room.PassItOn(Carol, peek: true);
        await Assert.That(room.Pass!.HolderMustCall).IsFalse();

        room.HandOn(Carol, Dave, Fly);
        await Assert.That(room.Pass!.HolderMustCall).IsTrue();
    }

    [Test]
    public async Task A_bystander_dropping_does_not_close_the_chain()
    {
        // Absence changes nothing about the rules, and this is where that matters most: if going
        // away took a seat out of the eligible set, closing your laptop would shorten everyone
        // else's chain and the holder's Pass button would vanish mid-thought.
        var room = Started4([Toad], [], [], []);
        room.Offer(Alice, room.CardOf(Alice, Toad), Bob, Rat);
        room.PassItOn(Bob, peek: true);

        room.PlayerDisconnected(Dave);

        await Assert.That(room.EligibleTargets(Bob)).IsEquivalentTo(new[] { Carol, Dave });
        await Assert.That(room.Pass!.HolderMustCall).IsFalse();
    }

    [Test]
    public async Task An_away_player_is_still_somewhere_to_pass_it()
    {
        // And the pass really goes through: the table simply plays their answer for them. Under
        // FirstChoice every draw is the first option, so Dave believes a claim of "fly" about a
        // toad, gets it wrong, and eats it.
        var room = Started4([Toad], [], [], []);
        room.Offer(Alice, room.CardOf(Alice, Toad), Bob, Rat);
        room.PassItOn(Bob, peek: true);
        room.PlayerDisconnected(Dave);
        room.HandOn(Bob, Dave, Fly);

        await Assert.That(room.Piled(Dave, Toad)).IsEqualTo(1);
        await Assert.That(room.LeaderId).IsEqualTo(Dave);
    }

    [Test]
    public async Task A_bystander_sitting_out_does_not_close_the_chain_either()
    {
        // Carol walks out after Bob has already committed to passing. She keeps her seat and her
        // cards, so she keeps her place in the chain — the card still has somewhere to go.
        var room = Started3([Toad], [], []);
        room.Offer(Alice, room.CardOf(Alice, Toad), Bob, Rat);
        room.PassItOn(Bob, peek: true);

        room.Leave(Carol);

        await Assert.That(room.EligibleTargets(Bob)).IsEquivalentTo(new[] { Carol });
        room.HandOn(Bob, Carol, Bat);

        await Assert.That(room.Phase).IsEqualTo(CockroachPokerPhase.Responding);
        await Assert.That(room.WaitingOn).IsEqualTo(Carol);
    }

    [Test]
    public async Task A_latecomer_watching_does_not_lengthen_the_chain()
    {
        // The whole deck was dealt before he arrived, so Dave is a spectator rather than a seat,
        // and eligibility reads Order rather than the roster.
        var room = Started3([Toad], [], []);
        room.Join(Dave, "Dave");
        room.PlayerConnected(Dave);
        room.Offer(Alice, room.CardOf(Alice, Toad), Bob, Rat);
        room.PassItOn(Bob, peek: true);
        room.HandOn(Bob, Carol, Bat);

        await Assert.That(room.Order).DoesNotContain(Dave);
        await Assert.That(room.EligibleTargets(Carol)).IsEmpty();

        var error = ExpectRuleError(() => room.PassItOn(Carol, peek: true));

        await Assert.That(error.Message).IsEqualTo("Everyone's seen this one — you have to call it.");
    }

    [Test]
    public async Task Nobody_but_the_holder_has_anywhere_to_pass_it()
    {
        var room = Started4([Toad], [], [], []);
        room.Offer(Alice, room.CardOf(Alice, Toad), Bob, Rat);

        await Assert.That(room.EligibleTargets(Alice)).IsEmpty();
        await Assert.That(room.EligibleTargets(Carol)).IsEmpty();
        await Assert.That(room.MayPass(Alice)).IsFalse();
    }

    [Test]
    public async Task Between_rounds_there_is_nothing_to_pass_at_all()
    {
        var room = Started4([Toad], [], [], []);
        room.Land(Alice, Bob, Toad);

        await Assert.That(room.Order.All(id => room.EligibleTargets(id).Count == 0)).IsTrue();
    }
}
