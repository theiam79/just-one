using static Party.CockroachPoker.Tests.TestGame;

namespace Party.CockroachPoker.Tests;

/// <summary>
/// The trade the whole game hangs on: you may look at the card, but only after you have given up
/// the right to call it.
/// </summary>
/// <remarks>
/// Get the order wrong — let a holder look and then decide — and nobody ever calls wrong again;
/// there is no bluff left to make and no reason to make one. So the null in
/// <c>SecretsFor(holder).InFlight</c> during <c>Responding</c> is not a piece of caution about a
/// screen, it is the rule, and it is checked here at every point where somebody might come to
/// know something they have not paid for.
/// <para>
/// The commitment runs the other way too. Committing is irrevocable, and it is irrevocable by
/// construction rather than by a guard: the phase has moved, so <c>Call</c> is unreachable. That
/// a holder committed, and whether they looked, are both public — a peek is visible across a
/// table. What they saw is not.
/// </para>
/// </remarks>
public class CommitmentTests
{
    /// <summary>Alice's one toad, slid to Bob and called a rat. Alice knows; nobody else does.</summary>
    private static CockroachPokerRoom Offered()
    {
        var room = Started4([Toad], [], [], []);
        room.Offer(Alice, room.CardOf(Alice, Toad), Bob, Rat);
        return room;
    }

    [Test]
    public async Task The_holder_cannot_see_the_card_they_are_being_asked_to_judge()
    {
        // T11. The offerer knows because it came out of her own hand; the holder is judging a
        // person, not a card, and that is the entire game.
        var room = Offered();

        await Assert.That(room.PeekOf(Alice)).IsEqualTo(Toad);
        await Assert.That(room.PeekOf(Bob)).IsNull();
        await Assert.That(room.PeekOf(Carol)).IsNull();
        await Assert.That(room.PeekOf(Dave)).IsNull();
        await Assert.That(room.Phase).IsEqualTo(CockroachPokerPhase.Responding);
    }

    [Test]
    public async Task No_holder_anywhere_down_a_chain_gets_a_free_look()
    {
        // T11 again, at every hand-off rather than only the first: arriving in front of somebody
        // never tells them anything, however many people have already seen it.
        var room = Offered();
        await Assert.That(room.PeekOf(Bob)).IsNull();

        room.PassItOn(Bob, peek: true);
        room.HandOn(Bob, Carol, Bat);
        await Assert.That(room.PeekOf(Carol)).IsNull();

        room.PassItOn(Carol, peek: true);
        room.HandOn(Carol, Dave, Fly);
        await Assert.That(room.PeekOf(Dave)).IsNull();
        await Assert.That(room.Pass!.HolderMustCall).IsTrue();
    }

    [Test]
    public async Task Committing_to_the_pass_is_what_buys_the_look()
    {
        var room = Offered();
        room.PassItOn(Bob, peek: true);

        await Assert.That(room.Phase).IsEqualTo(CockroachPokerPhase.Passing);
        await Assert.That(room.PeekOf(Bob)).IsEqualTo(Toad);
        await Assert.That(room.Pass!.HolderCommitted).IsTrue();
    }

    [Test]
    public async Task Committing_without_looking_buys_nothing_and_is_meant_to()
    {
        // A blind pass is a move rather than a lapse: it is the only way to make a claim you can
        // honestly say you know nothing about.
        var room = Offered();
        room.PassItOn(Bob, peek: false);

        await Assert.That(room.Phase).IsEqualTo(CockroachPokerPhase.Passing);
        await Assert.That(room.PeekOf(Bob)).IsNull();
        await Assert.That(room.Pass!.Peekers).DoesNotContain(Bob);
        await Assert.That(room.Pass.HolderCommitted).IsTrue();
    }

    [Test]
    public async Task Calling_after_committing_to_the_pass_is_refused()
    {
        // T12. Not by a guard that could be forgotten — by the phase, which has moved.
        var room = Offered();
        room.PassItOn(Bob, peek: true);

        var error = ExpectRuleError(() => room.Call(Bob, believed: false));

        await Assert.That(error.Message).IsEqualTo("That move isn't available right now.");
        await Assert.That(room.Phase).IsEqualTo(CockroachPokerPhase.Passing);
        await Assert.That(room.Pass!.HolderId).IsEqualTo(Bob);
    }

    [Test]
    public async Task Committing_a_second_time_is_refused_too()
    {
        // Including the version that would matter — committing blind and then coming back for the
        // look you decided you could do without.
        var room = Offered();
        room.PassItOn(Bob, peek: false);

        var error = ExpectRuleError(() => room.PassItOn(Bob, peek: true));

        await Assert.That(error.Message).IsEqualTo("That move isn't available right now.");
        await Assert.That(room.PeekOf(Bob)).IsNull();
    }

    [Test]
    public async Task A_blind_passer_never_finds_out_what_it_was_from_the_room()
    {
        // Not while the next holder has it, and not when it is over: the reveal is public, and it
        // reaches Bob the same way it reaches everybody else, through the pile and the resolution.
        var room = Offered();
        room.PassItOn(Bob, peek: false);
        room.HandOn(Bob, Carol, Bat);
        await Assert.That(room.PeekOf(Bob)).IsNull();

        room.PassItOn(Carol, peek: true);
        room.HandOn(Carol, Dave, Fly);
        await Assert.That(room.PeekOf(Bob)).IsNull();

        room.Call(Dave, believed: true);
        await Assert.That(room.PeekOf(Bob)).IsNull();
        await Assert.That(room.LastResolution!.Card.Creature).IsEqualTo(Toad);
    }

    [Test]
    public async Task A_peeker_goes_on_seeing_it_after_they_have_handed_it_on()
    {
        // They paid for it and it is theirs to trade on: knowing what Carol is holding is most of
        // what makes Bob's claim worth anything.
        var room = Offered();
        room.PassItOn(Bob, peek: true);
        room.HandOn(Bob, Carol, Bat);

        await Assert.That(room.PeekOf(Bob)).IsEqualTo(Toad);
        await Assert.That(room.PeekOf(Alice)).IsEqualTo(Toad);
        await Assert.That(room.PeekOf(Carol)).IsNull();
    }

    [Test]
    public async Task The_peek_closes_for_everybody_once_the_card_is_face_up()
    {
        var room = Offered();
        room.PassItOn(Bob, peek: true);
        room.HandOn(Bob, Carol, Bat);
        room.Call(Carol, believed: false);

        await Assert.That(room.PeekOf(Alice)).IsNull();
        await Assert.That(room.PeekOf(Bob)).IsNull();
        await Assert.That(room.CardInFlight).IsFalse();
    }

    [Test]
    public async Task That_somebody_looked_is_public_and_what_they_saw_is_not()
    {
        // The two halves of a peek at a physical table: everyone sees the head go down, nobody
        // else sees the card.
        var room = Offered();
        room.PassItOn(Bob, peek: true);
        room.HandOn(Bob, Carol, Bat);

        var pass = room.Pass!;

        await Assert.That(pass.Peekers).IsEquivalentTo(new[] { Alice, Bob });
        await Assert.That(pass.Chain[1].Sight).IsEqualTo(ClaimSight.Peeked);
        await Assert.That(room.PeekOf(Carol)).IsNull();
        await Assert.That(room.PeekOf(Dave)).IsNull();
    }

    [Test]
    public async Task A_blind_pass_is_public_as_well()
    {
        var room = Offered();
        room.PassItOn(Bob, peek: false);
        room.HandOn(Bob, Carol, Bat);

        await Assert.That(room.Pass!.Peekers).IsEquivalentTo(new[] { Alice });
        await Assert.That(room.Pass.Chain[1].Sight).IsEqualTo(ClaimSight.Blind);
        await Assert.That(room.Logged(CockroachPokerLogKind.Peek, "Bob passes it on without looking.")).IsTrue();
    }

    [Test]
    public async Task A_holder_who_has_to_call_cannot_buy_a_look_at_all()
    {
        // The forced call is the one place where a look would be free of consequence, so it is
        // also the one place it must be impossible.
        var room = Started3([Toad], [], []);
        room.Offer(Alice, room.CardOf(Alice, Toad), Bob, Rat);
        room.PassItOn(Bob, peek: true);
        room.HandOn(Bob, Carol, Bat);

        ExpectRuleError(() => room.PassItOn(Carol, peek: true));

        await Assert.That(room.PeekOf(Carol)).IsNull();
        await Assert.That(room.Pass!.Peekers).DoesNotContain(Carol);
    }

    [Test]
    public async Task Only_the_holder_can_commit_to_anything()
    {
        var room = Offered();

        var error = ExpectRuleError(() => room.PassItOn(Carol, peek: true));

        await Assert.That(error.Message).IsEqualTo("That card isn't with you.");
        await Assert.That(room.PeekOf(Carol)).IsNull();
        await Assert.That(room.Phase).IsEqualTo(CockroachPokerPhase.Responding);
    }

    [Test]
    public async Task Only_the_holder_can_call()
    {
        var room = Offered();

        var error = ExpectRuleError(() => room.Call(Carol, believed: true));

        await Assert.That(error.Message).IsEqualTo("That card isn't with you.");
        await Assert.That(room.Phase).IsEqualTo(CockroachPokerPhase.Responding);
    }

    [Test]
    public async Task A_refused_call_leaves_the_holder_exactly_where_they_were()
    {
        // Nothing about a rejected move may move the game on, least of all the peek: an attempt
        // that throws must not be a cheap way to find out anything.
        var room = Offered();

        ExpectRuleError(() => room.Call(Alice, believed: true));

        await Assert.That(room.Phase).IsEqualTo(CockroachPokerPhase.Responding);
        await Assert.That(room.Pass!.HolderId).IsEqualTo(Bob);
        await Assert.That(room.Pass.HolderCommitted).IsFalse();
        await Assert.That(room.PeekOf(Bob)).IsNull();
        await Assert.That(room.LastResolution).IsNull();
    }

    [Test]
    public async Task Committing_is_not_undone_by_the_table_churning_around_the_holder()
    {
        // Connections come and go and each one pumps the room. None of that reopens a decision
        // somebody has already made: Bob committed, and the only questions left are who and what.
        var room = Offered();
        room.PassItOn(Bob, peek: true);
        room.PlayerDisconnected(Alice);
        room.PlayerConnected(Alice);

        await Assert.That(room.Phase).IsEqualTo(CockroachPokerPhase.Passing);
        await Assert.That(room.PeekOf(Bob)).IsEqualTo(Toad);

        var error = ExpectRuleError(() => room.Call(Bob, believed: true));

        await Assert.That(error.Message).IsEqualTo("That move isn't available right now.");
    }
}
