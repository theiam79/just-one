using static Party.CockroachPoker.Tests.TestGame;

namespace Party.CockroachPoker.Tests;

/// <summary>
/// What happens to a card once it stops being the offerer's problem.
/// </summary>
/// <remarks>
/// The rule this file exists for is the one everybody gets wrong: a correct call is paid for by
/// whoever <em>last</em> handed the card over, never by whoever first put it in play. Read it the
/// other way and passing costs nothing — you could lie freely on somebody else's card and let them
/// carry it — and the game has no middle left.
/// <para>
/// The other half is the walk itself. A physical card is never handed back into a pair of hands it
/// has already been in, so the chain is a strictly shrinking set of places it can still go, and
/// that set is arithmetic every player at the table can do for themselves. Holding is what puts
/// you in it; looking has nothing to do with it.
/// </para>
/// </remarks>
public class PassChainTests
{
    /// <summary>Somebody who was never dealt into this game and never will be.</summary>
    private static readonly Guid Stranger = Guid.Parse("00000000-0000-0000-0000-0000000000ff");

    /// <summary>The offer that opens every chain here: Alice's one toad, called a rat.</summary>
    private static void OpenWithAToad(CockroachPokerRoom room) =>
        room.Offer(Alice, room.CardOf(Alice, Toad), Bob, Rat);

    [Test]
    public async Task A_correct_call_is_paid_for_by_the_last_claimant_and_not_by_the_offerer()
    {
        // T4, and the single most important assertion in the suite. Alice lies about a toad;
        // Bob looks, sees a toad, and tells Carol the truth; Carol believes him and is right.
        // Bob said it last, so Bob owns it — Alice is long out of the story.
        var room = Started4([Toad], [], [], []);
        OpenWithAToad(room);
        room.PassItOn(Bob, peek: true);
        room.HandOn(Bob, Carol, Toad);
        room.Call(Carol, believed: true);

        await Assert.That(room.Piled(Bob, Toad)).IsEqualTo(1);
        await Assert.That(room.PileOf(Alice)).IsEmpty();
        await Assert.That(room.PileOf(Carol)).IsEmpty();
        await Assert.That(room.LastResolution!.TakerId).IsEqualTo(Bob);
        await Assert.That(room.LastResolution.ClaimantId).IsEqualTo(Bob);
        await Assert.That(room.LastResolution.CallWasRight).IsTrue();
    }

    [Test]
    public async Task An_earlier_claim_that_happened_to_be_true_counts_for_nothing()
    {
        // T5. Alice's "it's a rat" was the truth, and it is worth exactly nothing to Carol: the
        // only claim on trial is the one in front of her, which is Bob's. She believes a lie, so
        // she takes it — Alice's honesty neither saves her nor implicates Bob.
        var room = Started4([Rat], [], [], []);
        room.Offer(Alice, room.CardOf(Alice, Rat), Bob, Rat);
        room.PassItOn(Bob, peek: true);
        room.HandOn(Bob, Carol, Toad);
        room.Call(Carol, believed: true);

        await Assert.That(room.Piled(Carol, Rat)).IsEqualTo(1);
        await Assert.That(room.PileOf(Alice)).IsEmpty();
        await Assert.That(room.PileOf(Bob)).IsEmpty();
        await Assert.That(room.LastResolution!.CallWasRight).IsFalse();
        await Assert.That(room.LeaderId).IsEqualTo(Carol);
    }

    [Test]
    public async Task Only_the_last_claimant_is_on_the_hook_however_long_the_chain()
    {
        // Three hand-offs deep, with two liars behind Carol. Dave calls right; Carol pays.
        var room = Started4([Toad], [], [], []);
        OpenWithAToad(room);
        room.PassItOn(Bob, peek: true);
        room.HandOn(Bob, Carol, Bat);
        room.PassItOn(Carol, peek: true);
        room.HandOn(Carol, Dave, Fly);
        room.Call(Dave, believed: false);

        await Assert.That(room.Piled(Carol, Toad)).IsEqualTo(1);
        await Assert.That(room.PileOf(Alice)).IsEmpty();
        await Assert.That(room.PileOf(Bob)).IsEmpty();
        await Assert.That(room.PileOf(Dave)).IsEmpty();
        await Assert.That(room.LeaderId).IsEqualTo(Carol);
    }

    [Test]
    public async Task It_cannot_go_back_to_the_offerer()
    {
        // T7. Alice is in the visited set from the moment she slid it, not from a hand-off.
        var room = Started4([Toad], [], [], []);
        OpenWithAToad(room);
        room.PassItOn(Bob, peek: true);

        var error = ExpectRuleError(() => room.HandOn(Bob, Alice, Bat));

        await Assert.That(error.Message).IsEqualTo("Alice has already seen this card — pick someone who hasn't.");
        await Assert.That(room.EligibleTargets(Bob)).IsEquivalentTo(new[] { Carol, Dave });
    }

    [Test]
    public async Task It_cannot_go_back_to_somebody_who_held_it_earlier()
    {
        // T8. Only Dave is left; Bob is spent.
        var room = Started4([Toad], [], [], []);
        OpenWithAToad(room);
        room.PassItOn(Bob, peek: true);
        room.HandOn(Bob, Carol, Bat);
        room.PassItOn(Carol, peek: true);

        var error = ExpectRuleError(() => room.HandOn(Carol, Bob, Fly));

        await Assert.That(error.Message).IsEqualTo("Bob has already seen this card — pick someone who hasn't.");
        await Assert.That(room.EligibleTargets(Carol)).IsEquivalentTo(new[] { Dave });
    }

    [Test]
    public async Task Passing_without_looking_still_uses_somebody_up()
    {
        // T9, and the trap the rulebook sets: visited means "held it", not "saw it". Bob learned
        // nothing, but the card has been in his hands and a card never goes back where it was.
        var room = Started4([Toad], [], [], []);
        OpenWithAToad(room);
        room.PassItOn(Bob, peek: false);
        room.HandOn(Bob, Carol, Bat);
        room.PassItOn(Carol, peek: true);

        var error = ExpectRuleError(() => room.HandOn(Carol, Bob, Fly));

        await Assert.That(error.Message).IsEqualTo("Bob has already seen this card — pick someone who hasn't.");
        await Assert.That(room.Pass!.Visited).IsEquivalentTo(new[] { Alice, Bob });
        await Assert.That(room.Pass.Peekers).DoesNotContain(Bob);
    }

    [Test]
    public async Task A_blind_pass_shrinks_the_eligible_set_exactly_as_a_look_does()
    {
        // The other face of T9: not only is Bob refused as a target afterwards, he is gone from
        // the set the next holder is offered. Looking buys knowledge, not a smaller footprint.
        var room = Started4([Toad], [], [], []);
        OpenWithAToad(room);
        await Assert.That(room.EligibleTargets(Bob)).IsEquivalentTo(new[] { Carol, Dave });

        room.PassItOn(Bob, peek: false);
        room.HandOn(Bob, Carol, Bat);

        await Assert.That(room.EligibleTargets(Carol)).IsEquivalentTo(new[] { Dave });
    }

    [Test]
    public async Task The_chain_records_who_said_what_to_whom_and_whether_they_knew()
    {
        var room = Started4([Toad], [], [], []);
        OpenWithAToad(room);
        room.PassItOn(Bob, peek: true);
        room.HandOn(Bob, Carol, Bat);
        room.PassItOn(Carol, peek: false);
        room.HandOn(Carol, Dave, Fly);

        var chain = room.Pass!.Chain;

        await Assert.That(chain.Count).IsEqualTo(3);
        await Assert.That(chain[0]).IsEqualTo(new ClaimLink(Alice, Bob, Rat, ClaimSight.Own));
        await Assert.That(chain[1]).IsEqualTo(new ClaimLink(Bob, Carol, Bat, ClaimSight.Peeked));
        await Assert.That(chain[2]).IsEqualTo(new ClaimLink(Carol, Dave, Fly, ClaimSight.Blind));
    }

    [Test]
    public async Task The_offerer_stays_put_while_the_claim_moves_on()
    {
        var room = Started4([Toad], [], [], []);
        OpenWithAToad(room);
        room.PassItOn(Bob, peek: true);
        room.HandOn(Bob, Carol, Bat);

        var pass = room.Pass!;

        await Assert.That(pass.OffererId).IsEqualTo(Alice);
        await Assert.That(pass.ClaimantId).IsEqualTo(Bob);
        await Assert.That(pass.HolderId).IsEqualTo(Carol);
        await Assert.That(pass.Claim).IsEqualTo(Bat);
    }

    [Test]
    public async Task Visited_grows_by_exactly_one_per_hand_off_offerer_first()
    {
        var room = Started4([Toad], [], [], []);
        OpenWithAToad(room);
        await Assert.That(room.Pass!.Visited.SequenceEqual(new[] { Alice })).IsTrue();

        room.PassItOn(Bob, peek: true);
        // Committing is not holding it any less: nothing moves until the card does.
        await Assert.That(room.Pass!.Visited.SequenceEqual(new[] { Alice })).IsTrue();

        room.HandOn(Bob, Carol, Bat);
        await Assert.That(room.Pass!.Visited.SequenceEqual(new[] { Alice, Bob })).IsTrue();

        room.PassItOn(Carol, peek: true);
        room.HandOn(Carol, Dave, Fly);
        await Assert.That(room.Pass!.Visited.SequenceEqual(new[] { Alice, Bob, Carol })).IsTrue();
    }

    [Test]
    public async Task Six_players_make_a_chain_five_claims_deep()
    {
        // The cap is the chain rather than the deck: at six, one card is five decisions long.
        var room = Started([Toad], [], [], [], [], []);
        OpenWithAToad(room);
        foreach (var (from, to) in new[] { (Bob, Carol), (Carol, Dave), (Dave, Erin), (Erin, Frank) })
        {
            room.PassItOn(from, peek: true);
            room.HandOn(from, to, Bat);
        }

        var pass = room.Pass!;

        await Assert.That(pass.Chain.Count).IsEqualTo(5);
        await Assert.That(pass.HolderId).IsEqualTo(Frank);
        await Assert.That(pass.Visited.SequenceEqual(new[] { Alice, Bob, Carol, Dave, Erin })).IsTrue();
        await Assert.That(pass.HolderMustCall).IsTrue();
        await Assert.That(room.EligibleTargets(Frank)).IsEmpty();
    }

    [Test]
    public async Task You_cannot_hand_it_to_yourself()
    {
        var room = Started4([Toad], [], [], []);
        OpenWithAToad(room);
        room.PassItOn(Bob, peek: true);

        var error = ExpectRuleError(() => room.HandOn(Bob, Bob, Bat));

        await Assert.That(error.Message).IsEqualTo("You have to give it to somebody else.");
        await Assert.That(room.EligibleTargets(Bob)).DoesNotContain(Bob);
    }

    [Test]
    public async Task You_cannot_hand_it_to_somebody_who_is_not_in_the_game()
    {
        var room = Started4([Toad], [], [], []);
        OpenWithAToad(room);
        room.PassItOn(Bob, peek: true);

        var error = ExpectRuleError(() => room.HandOn(Bob, Stranger, Bat));

        await Assert.That(error.Message).IsEqualTo("They're not in this game.");
    }

    [Test]
    public async Task Nobody_but_the_holder_can_move_the_card()
    {
        var room = Started4([Toad], [], [], []);
        OpenWithAToad(room);
        room.PassItOn(Bob, peek: true);

        var error = ExpectRuleError(() => room.HandOn(Carol, Dave, Bat));

        await Assert.That(error.Message).IsEqualTo("That card isn't with you.");
        await Assert.That(room.Pass!.HolderId).IsEqualTo(Bob);
    }

    [Test]
    public async Task A_chain_still_only_costs_the_table_one_card()
    {
        // Whatever route it takes, exactly one card leaves exactly one hand and lands in exactly
        // one pile. Passing multiplies the decisions, never the cards.
        var room = Started4([Toad], [], [], []);
        var before = room.Order.Sum(room.HandCount);
        OpenWithAToad(room);
        room.PassItOn(Bob, peek: true);
        room.HandOn(Bob, Carol, Bat);
        room.PassItOn(Carol, peek: true);
        room.HandOn(Carol, Dave, Fly);
        room.Call(Dave, believed: true);

        await Assert.That(room.Order.Sum(room.HandCount)).IsEqualTo(before - 1);
        await Assert.That(room.Order.Sum(id => room.PileOf(id).Count)).IsEqualTo(1);
        await Assert.That(room.CardInFlight).IsFalse();
        await Assert.That(room.Pass).IsNull();
    }
}
