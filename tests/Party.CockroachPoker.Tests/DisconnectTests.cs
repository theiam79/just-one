using static Party.CockroachPoker.Tests.TestGame;

namespace Party.CockroachPoker.Tests;

/// <summary>
/// Absence. This game is always waiting on exactly one person, so one closed laptop stalls
/// everybody — and the table plays for whoever has gone rather than sitting there.
/// </summary>
/// <remarks>
/// The two halves of that are equally load-bearing. The table plays uniformly at random, so being
/// away is worth a coin flip and no more; every draw comes from the room's injected
/// <c>Random</c>, which is why the tests below can name the exact card, target, claim and verdict
/// the machine picks rather than settling for "something legal happened".
/// <para>
/// And it stops. A room everybody walked away from freezes where it stood: no auto-play, no
/// narration, no deadline. Playing it out to a conclusion would pin a loss on somebody who was
/// not there to lose it, which in a one-loser game is the whole result.
/// </para>
/// <para>
/// Going away is not leaving the game. A player who has gone keeps their hand and their pile,
/// stays in <c>Order</c>, is still a legal target and can still lose — because cards that vanished
/// would break the 64-card invariant, and a player who could not be handed a card would make
/// walking away a winning move.
/// </para>
/// </remarks>
public class DisconnectTests
{
    [Test]
    public async Task A_holder_who_drops_gets_a_coin_flip_and_this_one_believes()
    {
        // Scripted(0) is the coin: the first draw after StartGame is the auto-call's.
        var room = StartedWith(new Scripted(0), [Rat], [], []);
        room.Offer(Alice, room.CardOf(Alice, Rat), Bob, Rat);

        room.PlayerDisconnected(Bob);

        await Assert.That(room.LastResolution!.CallerId).IsEqualTo(Bob);
        await Assert.That(room.LastResolution.Believed).IsTrue();
        await Assert.That(room.LastResolution.CallWasRight).IsTrue();
        // Believing a truth is a correct call, so the claimant eats their own honest card.
        await Assert.That(room.Piled(Alice, Rat)).IsEqualTo(1);
        await Assert.That(room.Piled(Bob, Rat)).IsEqualTo(0);
        await Assert.That(room.LeaderId).IsEqualTo(Alice);
        await Assert.That(room.Phase).IsEqualTo(CockroachPokerPhase.Offering);
        await Assert.That(room.Logged(
            CockroachPokerLogKind.Away,
            "Bob is away — says Alice is telling the truth. (away)")).IsTrue();
    }

    [Test]
    public async Task The_same_coin_lands_the_other_way_and_the_table_keeps_playing()
    {
        var room = StartedWith(new Scripted(1), [Rat], [], []);
        room.Offer(Alice, room.CardOf(Alice, Rat), Bob, Rat);

        room.PlayerDisconnected(Bob);

        // Doubting a truth is a wrong call, so the rat lands on the man who wasn't there.
        await Assert.That(room.Piled(Bob, Rat)).IsEqualTo(1);
        await Assert.That(room.LeaderId).IsEqualTo(Bob);
        await Assert.That(room.Logged(
            CockroachPokerLogKind.Away,
            "Bob is away — calls Alice a liar. (away)")).IsTrue();

        // The lead follows the card, so it has landed on somebody who is still gone — and the
        // pump keeps standing in until it reaches a decision somebody is actually there to make.
        await Assert.That(room.Phase).IsEqualTo(CockroachPokerPhase.Responding);
        await Assert.That(room.Pass!.OffererId).IsEqualTo(Bob);
        await Assert.That(room.WaitingOn).IsEqualTo(Alice);
        await Assert.That(room.Logged(
            CockroachPokerLogKind.Away,
            "Bob is away — slides a card to Alice, calling it a cockroach. (away)")).IsTrue();
    }

    [Test]
    public async Task A_leader_who_drops_makes_an_offer_that_is_legal_in_every_part()
    {
        // The third card in her hand, the second of the two people she may give it to, and the
        // fourth of the eight creatures: three independent draws, all three pinned.
        var room = StartedWith(new Scripted(2, 1, 3), [Roach, Bat, Fly], [], []);

        room.PlayerDisconnected(Alice);

        await Assert.That(room.Phase).IsEqualTo(CockroachPokerPhase.Responding);
        await Assert.That(room.Pass!.OffererId).IsEqualTo(Alice);
        await Assert.That(room.Pass.HolderId).IsEqualTo(Carol);
        await Assert.That(room.Pass.ClaimantId).IsEqualTo(Alice);
        await Assert.That(room.Pass.Claim).IsEqualTo(Rat);

        // The card really left her hand, and it is the one the draw named: she is a peeker from
        // the moment she offers, so her own eyes are the proof of which card went.
        await Assert.That(room.PeekOf(Alice)).IsEqualTo(Fly);
        await Assert.That(room.Held(Alice, Fly)).IsEqualTo(0);
        await Assert.That(room.HandCount(Alice)).IsEqualTo(21);

        // Legal in the two ways an offer can fail to be: not to herself, and to somebody playing.
        await Assert.That(room.Pass.HolderId).IsNotEqualTo(Alice);
        await Assert.That(room.Order).Contains(room.Pass.HolderId);
        await Assert.That(room.Logged(
            CockroachPokerLogKind.Away,
            "Alice is away — slides a card to Carol, calling it a rat. (away)")).IsTrue();
    }

    [Test]
    public async Task A_committed_passer_who_drops_hands_it_on_to_somebody_who_has_not_held_it()
    {
        // Bob has already committed and looked; going away now cannot take the commitment back,
        // and the only questions left — who and what — are answered by the draw.
        var room = StartedWith(new Scripted(1, 5), [Toad], [], [], []);
        room.Offer(Alice, room.CardOf(Alice, Toad), Bob, Rat);
        room.PassItOn(Bob, peek: true);

        room.PlayerDisconnected(Bob);

        await Assert.That(room.Phase).IsEqualTo(CockroachPokerPhase.Responding);
        await Assert.That(room.Pass!.HolderId).IsEqualTo(Dave);
        await Assert.That(room.Pass.ClaimantId).IsEqualTo(Bob);
        await Assert.That(room.Pass.Claim).IsEqualTo(Spider);

        // The target came out of the eligible set rather than out of Order: Dave had not held it.
        await Assert.That(room.Pass.Visited).IsEquivalentTo(new[] { Alice, Bob });
        await Assert.That(room.Pass.Visited).DoesNotContain(Dave);

        var link = room.Pass.Chain[^1];
        await Assert.That(link.ClaimantId).IsEqualTo(Bob);
        await Assert.That(link.ToId).IsEqualTo(Dave);
        await Assert.That(link.Sight).IsEqualTo(ClaimSight.Peeked);

        // He looked before he went, and going away does not un-see a card.
        await Assert.That(room.PeekOf(Bob)).IsEqualTo(Toad);
        await Assert.That(room.Logged(
            CockroachPokerLogKind.Away,
            "Bob is away — slides it to Dave, calling it a spider. (away)")).IsTrue();
    }

    [Test]
    public async Task The_room_is_never_left_waiting_on_somebody_who_has_gone()
    {
        // Three of the four have gone, so every decision but Alice's is the table's. However deep
        // the chain of absentees runs — and it can run several rounds — the room always comes back
        // to rest on the one person who can answer.
        var room = StartedWith(new Scripted(), [], [], [], []);
        room.PlayerDisconnected(Bob);
        room.PlayerDisconnected(Carol);
        room.PlayerDisconnected(Dave);

        var moves = 0;
        while (room.Phase is not CockroachPokerPhase.GameOver && moves++ < 300)
        {
            await Assert.That(room.WaitingOn).IsEqualTo(Alice);
            if (room.Phase is CockroachPokerPhase.Offering)
            {
                room.Offer(Alice, room.HandOf(Alice)[0].Id, Bob, Roach);
            }
            else
            {
                room.Call(Alice, believed: true);
            }
        }

        // It finished, rather than running out of the loop's patience.
        await Assert.That(room.Phase).IsEqualTo(CockroachPokerPhase.GameOver);
        await Assert.That(room.WaitingOn).IsNull();
    }

    [Test]
    public async Task Everybody_going_freezes_the_room_exactly_where_it_stood()
    {
        var room = Started3([Rat], [], []);
        var before = room.Narrations();

        room.PlayerDisconnected(Bob);
        room.PlayerDisconnected(Carol);
        room.PlayerDisconnected(Alice);   // and now there is nobody at all

        // Not one thing moved: no phase change, no narration, no deadline, no cards spent.
        await Assert.That(room.Phase).IsEqualTo(CockroachPokerPhase.Offering);
        await Assert.That(room.WaitingOn).IsEqualTo(Alice);
        await Assert.That(room.RoundNumber).IsEqualTo(1);
        await Assert.That(room.HandCount(Alice)).IsEqualTo(22);
        await Assert.That(room.LastResolution).IsNull();
        await Assert.That(room.DecisionDeadline).IsNull();
        await Assert.That(room.Narrations()).IsEquivalentTo(before);
    }

    [Test]
    public async Task A_room_that_freezes_mid_decision_holds_the_card_where_it_is()
    {
        // The holder goes last, so there is nobody left to call for him. The card stays face down
        // in front of Bob rather than being resolved by a machine into an empty room.
        var room = Started3([Rat], [], []);
        room.Offer(Alice, room.CardOf(Alice, Rat), Bob, Rat);
        var before = room.Narrations();

        room.PlayerDisconnected(Alice);
        room.PlayerDisconnected(Carol);
        room.PlayerDisconnected(Bob);

        await Assert.That(room.Phase).IsEqualTo(CockroachPokerPhase.Responding);
        await Assert.That(room.Pass!.HolderId).IsEqualTo(Bob);
        await Assert.That(room.LastResolution).IsNull();
        await Assert.That(room.DecisionDeadline).IsNull();
        await Assert.That(room.Narrations()).IsEquivalentTo(before);
    }

    [Test]
    public async Task The_person_we_were_waiting_on_coming_back_is_asked_rather_than_played_for()
    {
        var room = Started3([Rat], [], []);
        room.PlayerDisconnected(Bob);
        room.PlayerDisconnected(Carol);
        room.PlayerDisconnected(Alice);
        var frozen = room.Narrations();

        room.PlayerConnected(Alice);

        // Her decision was frozen, not forfeited, so it is still hers to make.
        await Assert.That(room.Phase).IsEqualTo(CockroachPokerPhase.Offering);
        await Assert.That(room.WaitingOn).IsEqualTo(Alice);
        await Assert.That(room.Narrations()).IsEquivalentTo(frozen);

        // And when she makes it, it is her card and her claim that go into the round — the two
        // who are still away are played for from there, as they would have been all along.
        room.Offer(Alice, room.CardOf(Alice, Rat), Bob, Rat);
        await Assert.That(room.HandCount(Alice)).IsEqualTo(21);
        await Assert.That(room.LastResolution!.ClaimantId).IsEqualTo(Alice);
        await Assert.That(room.LastResolution.CallerId).IsEqualTo(Bob);
    }

    [Test]
    public async Task One_bystander_coming_back_starts_the_frozen_decision_again()
    {
        // Three rats are already in front of Bob and Alice is holding the fourth. She offers it,
        // everybody goes, and the room stops with the card face down in front of him — and then
        // one person opens their laptop, which is all it takes.
        var room = StartedWith(new Scripted(1), [Rat, Rat], [Rat, Rat, Toad], []);
        room.Land(Alice, Bob, Rat);
        room.Land(Bob, Bob, Rat);
        room.Land(Bob, Bob, Rat);
        room.Land(Bob, Alice, Toad);   // the lead comes back round to Alice
        room.Offer(Alice, room.CardOf(Alice, Rat), Bob, Rat);

        room.PlayerDisconnected(Alice);
        room.PlayerDisconnected(Carol);
        room.PlayerDisconnected(Bob);
        var frozen = room.Narrations().Length;
        await Assert.That(room.Phase).IsEqualTo(CockroachPokerPhase.Responding);

        room.PlayerConnected(Carol);   // a bystander, and one is enough

        // It picks up from exactly there: the decision that gets played is Bob's, on that card.
        await Assert.That(room.Narrations()[frozen])
            .IsEqualTo("Bob is away — calls Alice a liar. (away)");
        await Assert.That(room.Phase).IsEqualTo(CockroachPokerPhase.GameOver);
        await Assert.That(room.LoserId).IsEqualTo(Bob);
        await Assert.That(room.LosingCreature).IsEqualTo(Rat);
    }

    [Test]
    public async Task Every_line_the_table_plays_for_somebody_says_that_it_did()
    {
        var room = StartedWith(new Scripted(), [], [], []);
        room.PlayerDisconnected(Bob);
        room.PlayerDisconnected(Carol);

        var moves = 0;
        while (room.Phase is not CockroachPokerPhase.GameOver && moves++ < 8)
        {
            if (room.Phase is CockroachPokerPhase.Offering)
            {
                room.Offer(Alice, room.HandOf(Alice)[0].Id, Bob, Roach);
            }
            else
            {
                room.Call(Alice, believed: true);
            }
        }

        // A machine-made decision shows up as a pause whatever we do, so labelling it costs
        // nothing and takes away the edge that would otherwise go to whoever was watching closely.
        var played = room.Tagged().Where(t => t.StartsWith($"{CockroachPokerLogKind.Away}|")).ToList();
        await Assert.That(played).IsNotEmpty();
        await Assert.That(played.All(t => t.EndsWith("(away)"))).IsTrue();

        // And the converse: nothing Alice did herself is dressed up as the table doing it.
        await Assert.That(played.Any(t => t.StartsWith($"{CockroachPokerLogKind.Away}|Alice"))).IsFalse();
    }

    [Test]
    public async Task A_second_tab_keeps_you_at_the_table()
    {
        var room = Started3([Rat], [], []);
        room.Offer(Alice, room.CardOf(Alice, Rat), Bob, Rat);
        room.PlayerConnected(Bob);      // two circuits open
        room.PlayerDisconnected(Bob);   // one of them closes

        await Assert.That(room.Phase).IsEqualTo(CockroachPokerPhase.Responding);
        await Assert.That(room.WaitingOn).IsEqualTo(Bob);
        await Assert.That(room.LastResolution).IsNull();
    }

    [Test]
    public async Task Sitting_a_player_out_does_not_take_their_cards_off_the_table()
    {
        var room = Started3([Rat], [Toad], []);
        var hand = room.HandOf(Bob).Select(c => c.Id).ToArray();

        room.PlayerDisconnected(Bob);
        room.BenchPlayer(Alice, Bob);

        await Assert.That(room.Players.Single(p => p.Id == Bob).IsSpectator).IsTrue();
        await Assert.That(room.Order).Contains(Bob);
        await Assert.That(room.HandOf(Bob).Select(c => c.Id)).IsEquivalentTo(hand);

        room.PlayerConnected(Bob);

        await Assert.That(room.Players.Single(p => p.Id == Bob).IsSpectator).IsFalse();
        await Assert.That(room.HandOf(Bob).Select(c => c.Id)).IsEquivalentTo(hand);
    }

    [Test]
    public async Task A_player_who_is_sitting_out_is_still_a_target_and_can_still_lose()
    {
        // The point of the whole arrangement. If being away took you off the table, closing your
        // laptop on three rats would be the strongest move in the game.
        var room = StartedWith(new Scripted(1), [Rat, Rat], [Rat, Rat, Toad], []);
        room.Land(Alice, Bob, Rat);
        room.Land(Bob, Bob, Rat);
        room.Land(Bob, Bob, Rat);
        room.Land(Bob, Alice, Toad);

        room.PlayerDisconnected(Bob);
        room.BenchPlayer(Alice, Bob);
        await Assert.That(room.Players.Single(p => p.Id == Bob).IsSpectator).IsTrue();
        await Assert.That(room.Piled(Bob, Rat)).IsEqualTo(3);

        room.Offer(Alice, room.CardOf(Alice, Rat), Bob, Rat);

        await Assert.That(room.Phase).IsEqualTo(CockroachPokerPhase.GameOver);
        await Assert.That(room.LoserId).IsEqualTo(Bob);
        await Assert.That(room.Loss).IsEqualTo(LossReason.FourOfAKind);
        await Assert.That(room.LosingCreature).IsEqualTo(Rat);
    }
}
