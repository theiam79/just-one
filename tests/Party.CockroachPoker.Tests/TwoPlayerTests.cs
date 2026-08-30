using static Party.CockroachPoker.Tests.TestGame;

namespace Party.CockroachPoker.Tests;

/// <summary>
/// The head-to-head variant, which is a different game wearing the same rules.
/// </summary>
/// <remarks>
/// Two things change at the deal and nothing changes afterwards. Ten cards go out of the game face
/// down, because with only two hands a full deck is perfectly countable and knowing exactly what
/// your opponent holds is knowing exactly when they are lying; and it takes five of a creature
/// rather than four, because each player is holding nearly half of what is left.
/// <para>
/// Everything else falls out of arithmetic that was already there. Passing dies on its own —
/// the seats minus the offerer minus the holder is the empty set — so there is no branch anywhere
/// for "two players cannot pass", and the very first receiver has to call. Nothing in this game
/// says any creature must reach the threshold either: with ten cards gone, a whole creature can be
/// missing, and the loss that ends the game is then simply whoever runs out of cards first.
/// </para>
/// </remarks>
public class TwoPlayerTests
{
    [Test]
    public async Task Ten_cards_are_counted_out_of_the_game_and_not_shown_while_it_runs()
    {
        var room = Lobby(2);
        room.StartGame(Alice);

        await Assert.That(room.RemovedCount).IsEqualTo(10);
        await Assert.That(room.HandCount(Alice)).IsEqualTo(27);
        await Assert.That(room.HandCount(Bob)).IsEqualTo(27);
        await Assert.That(room.SetThreshold).IsEqualTo(5);

        // That ten are gone is public; which ten is the entire point of removing them, so the
        // engine — not a view, and not a component — is what refuses to hand them over.
        await Assert.That(room.RemovedCards).IsEmpty();
    }

    [Test]
    public async Task Nobody_wrote_a_two_player_rule_the_general_arithmetic_just_runs_out()
    {
        var room = Lobby(2);
        room.StartGame(Alice);
        var card = room.HandOf(Alice)[0];
        room.Offer(Alice, card.Id, Bob, Bat);

        // The same function that leaves four names on the table at six players leaves none here,
        // because the offerer has held it and the holder cannot pass it to themselves. There is no
        // seat-count branch in it, which is why there is no seat count it can be wrong about.
        await Assert.That(CockroachPokerRules.Eligible(room.Order, [Alice, Bob])).IsEmpty();
        await Assert.That(room.EligibleTargets(Bob)).IsEmpty();
        await Assert.That(room.Pass!.HolderMustCall).IsTrue();
    }

    [Test]
    public async Task A_creature_nobody_was_dealt_is_not_a_problem()
    {
        // Twelve cards: ten out of the game and one each. Six of the eight creatures never appear
        // at all, so no set can ever complete — and the game still ends, on the only other rule
        // there is.
        var room = StartedOn(Deck(Bat, Bat, Bat, Bat, Bat, Bat, Bat, Bat, Bat, Bat, Rat, Rat), 2);
        room.Offer(Alice, room.CardOf(Alice, Rat), Bob, Rat);
        room.Call(Bob, believed: true);

        await Assert.That(room.LoserId).IsEqualTo(Alice);
        await Assert.That(room.Loss).IsEqualTo(LossReason.EmptyHand);
        await Assert.That(room.LosingCreature).IsNull();
        await Assert.That(room.RoundNumber).IsEqualTo(1);

        // Nothing anywhere counted up to five, and nothing needed to.
        foreach (var id in room.Order)
        {
            await Assert.That(CockroachPokerRules.Biggest(room.PileOf(id).Select(c => c.Creature)))
                .IsLessThan(room.SetThreshold);
        }

        await Assert.That(room.RemovedCards.Any(c => c.Creature == Scorp)).IsFalse();
    }

    [Test]
    public async Task A_head_to_head_game_is_over_inside_fifty_four_rounds()
    {
        var room = Lobby(2);
        room.StartGame(Alice);
        PlayOut(room);

        // Every round spends exactly one card out of the leader's hand and never returns one, and
        // fifty-four is all there are, so the bound is the deal rather than an accident of the
        // shuffle: the player who takes the fifty-fourth card has nothing to lead with.
        await Assert.That(room.Phase).IsEqualTo(CockroachPokerPhase.GameOver);
        await Assert.That(room.LoserId).IsNotNull();
        await Assert.That(room.RoundNumber).IsLessThanOrEqualTo(54);
    }

    [Test]
    public async Task The_removed_ten_turn_up_at_the_end_and_were_never_in_anybody_s_hands()
    {
        var room = Lobby(2);
        room.StartGame(Alice);
        PlayOut(room);

        var removed = room.RemovedCards;
        await Assert.That(removed.Count).IsEqualTo(10);

        var inPlay = room.Order
            .SelectMany(id => room.FinalHands[id].Concat(room.PileOf(id)))
            .Select(c => c.Id)
            .ToList();
        await Assert.That(inPlay.Count).IsEqualTo(54);
        await Assert.That(removed.Any(c => inPlay.Contains(c.Id))).IsFalse();

        // Sixty-four cards, each in exactly one place, from the deal to the last call.
        await Assert.That(inPlay.Concat(removed.Select(c => c.Id)).Distinct().Count()).IsEqualTo(64);
    }

    /// <summary>
    /// Plays a head-to-head game to its end on the dullest policy there is: claim what you are
    /// really giving away, and doubt whatever you are told.
    /// </summary>
    /// <remarks>
    /// Doubting an honest claim is always the wrong call, so the card stays with the doubter and
    /// the lead alternates — which is the longest a game can be made to run, and so the one worth
    /// putting the round bound against. The counter is a tripwire: a real termination bug would
    /// otherwise hang the suite instead of failing it.
    /// </remarks>
    private static void PlayOut(CockroachPokerRoom room)
    {
        for (var guard = 0; room.Phase is not CockroachPokerPhase.GameOver; guard++)
        {
            if (guard > CockroachPokerDeck.CardsPerDeck * 2)
            {
                throw new InvalidOperationException($"The game was still going after {guard} moves.");
            }

            if (room.Phase is CockroachPokerPhase.Offering)
            {
                var leader = room.LeaderId!.Value;
                var card = room.HandOf(leader)[0];
                room.Offer(leader, card.Id, room.Order.First(id => id != leader), card.Creature);
            }
            else
            {
                room.Call(room.Pass!.HolderId, believed: false);
            }
        }
    }
}
