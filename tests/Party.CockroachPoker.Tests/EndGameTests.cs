using static Party.CockroachPoker.Tests.TestGame;

namespace Party.CockroachPoker.Tests;

/// <summary>
/// The end of one game and the start of the next.
/// </summary>
/// <remarks>
/// Two things happen at game over and nowhere else. Every hand is turned face up — it costs
/// nothing once the cards can no longer be played, and in a game built entirely out of lying it
/// settles the argument the last round started and shows the room was not making the cards up.
/// And the room stops, and stays stopped, until the host says otherwise.
/// <para>
/// Playing again is a reset rather than a rematch: nothing at all carries over. Not a pile, not
/// the lead, not the ten cards a head-to-head game set aside, not the seat list, and above all
/// not the loser's standing — one game's loser sits down for the next one exactly like everybody
/// else. Most of what follows is about that nothing, because a zone somebody forgot to clear is
/// invisible until the second game plays strangely.
/// </para>
/// </remarks>
public class EndGameTests
{
    // ---- while the game is still on ----

    [Test]
    public async Task No_hand_is_shown_while_a_single_card_can_still_be_played()
    {
        var room = Started3([Rat], [Rat, Rat, Rat], [Toad]);
        await Assert.That(room.FinalHands).IsEmpty();

        room.Land(Alice, Bob, Rat);
        room.Land(Bob, Bob, Rat);
        room.Land(Bob, Bob, Rat);

        // Bob is one rat from out, which is as close to the end as a game gets without being over.
        await Assert.That(room.Piled(Bob, Rat)).IsEqualTo(3);
        await Assert.That(room.Phase).IsEqualTo(CockroachPokerPhase.Offering);
        await Assert.That(room.FinalHands).IsEmpty();
    }

    // ---- the moment it ends ----

    [Test]
    public async Task Every_hand_is_turned_over_the_moment_somebody_is_out()
    {
        var room = BobLosesToRats();

        await Assert.That(room.Phase).IsEqualTo(CockroachPokerPhase.GameOver);
        await Assert.That(room.FinalHands.Count).IsEqualTo(3);
        foreach (var id in room.Order)
        {
            // The same cards their owner was looking at a moment ago, and now everybody is.
            await Assert.That(room.FinalHands[id].Select(c => c.Id).ToArray())
                .IsEquivalentTo(room.HandOf(id).Select(c => c.Id).ToArray());
        }
    }

    [Test]
    public async Task The_round_that_ended_it_is_left_on_the_table()
    {
        var room = BobLosesToRats();

        // The reveal has to survive the game ending, because the game ending is the reason to
        // look at it. Nothing else does: there is no card in the air and nobody is being waited on.
        await Assert.That(room.LastResolution!.TakerId).IsEqualTo(Bob);
        await Assert.That(room.LastResolution.Card.Creature).IsEqualTo(Rat);
        await Assert.That(room.LoserId).IsEqualTo(Bob);
        await Assert.That(room.Loss).IsEqualTo(LossReason.FourOfAKind);
        await Assert.That(room.LosingCreature).IsEqualTo(Rat);
        await Assert.That(room.Pass).IsNull();
        await Assert.That(room.CardInFlight).IsFalse();
        await Assert.That(room.WaitingOn).IsNull();
        await Assert.That(room.DecisionDeadline).IsNull();
    }

    // ---- playing again ----

    [Test]
    public async Task Playing_again_puts_the_room_back_in_its_lobby()
    {
        var room = BobLosesToRats();
        room.PlayAgain(Alice);

        await Assert.That(room.Phase).IsEqualTo(CockroachPokerPhase.Lobby);
        await Assert.That(room.WaitingOn).IsNull();
    }

    [Test]
    public async Task Playing_again_clears_every_zone_on_the_table()
    {
        var room = BobLosesToRats();
        room.PlayAgain(Alice);

        // Cards first: hands, piles, the air above the table and the pile nobody looked at.
        foreach (var id in new[] { Alice, Bob, Carol })
        {
            await Assert.That(room.HandOf(id)).IsEmpty();
            await Assert.That(room.HandCount(id)).IsEqualTo(0);
            await Assert.That(room.PileOf(id)).IsEmpty();
        }

        await Assert.That(room.CardInFlight).IsFalse();
        await Assert.That(room.Pass).IsNull();
        await Assert.That(room.RemovedCount).IsEqualTo(0);
        await Assert.That(room.RemovedCards).IsEmpty();
        await Assert.That(room.FinalHands).IsEmpty();

        // Then the bookkeeping, which is the half that is easy to leave behind: a stale loser or
        // a stale leader would only show up as a strange-looking second game.
        await Assert.That(room.Order).IsEmpty();
        await Assert.That(room.LeaderId).IsNull();
        await Assert.That(room.RoundNumber).IsEqualTo(0);
        await Assert.That(room.LastResolution).IsNull();
        await Assert.That(room.LoserId).IsNull();
        await Assert.That(room.Loss).IsNull();
        await Assert.That(room.LosingCreature).IsNull();
        await Assert.That(room.DecisionDeadline).IsNull();

        // The threshold is cleared too, but only a head-to-head game ever moves it off four, so
        // the assertion that means anything lives in the head-to-head test below.
    }

    [Test]
    public async Task Playing_again_and_starting_deals_a_whole_new_game()
    {
        var room = BobLosesToRats();
        room.PlayAgain(Alice);
        room.StartGame(Alice);

        await Assert.That(room.Phase).IsEqualTo(CockroachPokerPhase.Offering);
        await Assert.That(room.RoundNumber).IsEqualTo(1);
        await Assert.That(room.Order).IsEquivalentTo(new[] { Alice, Bob, Carol });
        await Assert.That(room.Order.Sum(room.HandCount)).IsEqualTo(64);
        foreach (var id in room.Order)
        {
            await Assert.That(room.PileOf(id)).IsEmpty();
        }
    }

    [Test]
    public async Task A_fresh_game_draws_its_own_leader_rather_than_keeping_the_last_one()
    {
        // Two scripted draws, one per deal: the room's first ask of the rng is always the leader.
        var room = Lobby(3, new Scripted(2, 1));
        room.StartGame(Alice);
        await Assert.That(room.LeaderId).IsEqualTo(Carol);

        Finish(room);
        room.PlayAgain(Alice);
        room.StartGame(Alice);

        await Assert.That(room.LeaderId).IsEqualTo(Bob);
    }

    [Test]
    public async Task The_player_who_lost_sits_down_for_the_next_game_like_anybody_else()
    {
        var room = BobLosesToRats();
        await Assert.That(room.LoserId).IsEqualTo(Bob);

        room.PlayAgain(Alice);
        room.StartGame(Alice);

        // No pile, no penalty, no shorter hand, and no mark on the room either.
        await Assert.That(room.LoserId).IsNull();
        await Assert.That(room.PileOf(Bob)).IsEmpty();
        await Assert.That(room.HandCount(Bob)).IsEqualTo(21);
        await Assert.That(room.Held(Bob, Rat)).IsEqualTo(3);

        // And he can take the lead and lose to the very same rats all over again.
        room.Land(Alice, Bob, Rat);
        await Assert.That(room.LeaderId).IsEqualTo(Bob);
        room.Land(Bob, Bob, Rat);
        room.Land(Bob, Bob, Rat);
        room.Land(Bob, Bob, Rat);
        await Assert.That(room.LoserId).IsEqualTo(Bob);
    }

    [Test]
    public async Task The_head_to_head_ten_are_taken_out_again_rather_than_remembered()
    {
        var room = Started2([], [Rat], [Rat, Rat, Rat, Rat]);
        Finish(room);
        await Assert.That(room.RemovedCards.Count).IsEqualTo(10);

        room.PlayAgain(Alice);

        // Back in the lobby they are not "still out", they are gone: the room is between games and
        // the next table may not even be a head-to-head one.
        await Assert.That(room.RemovedCount).IsEqualTo(0);

        // And the number they were playing to went with them: the lobby is not a head-to-head
        // lobby, it is a lobby, and the four people joining it must not be told five.
        await Assert.That(room.SetThreshold).IsEqualTo(CockroachPokerRules.StandardThreshold);

        room.StartGame(Alice);

        // Ten are out again — and out of sight again, which is the entire reason they are out.
        await Assert.That(room.RemovedCount).IsEqualTo(10);
        await Assert.That(room.RemovedCards).IsEmpty();
        await Assert.That(room.Order.Sum(room.HandCount)).IsEqualTo(54);
        await Assert.That(room.SetThreshold).IsEqualTo(5);
    }

    [Test]
    public async Task A_head_to_head_game_that_gains_a_third_player_stops_being_one()
    {
        var room = Lobby(2);
        room.StartGame(Alice);
        await Assert.That(room.SetThreshold).IsEqualTo(5);
        await Assert.That(room.RemovedCount).IsEqualTo(10);
        Finish(room);

        room.Join(Carol, "Carol");
        room.PlayerConnected(Carol);
        room.PlayAgain(Alice);
        room.StartGame(Alice);

        // The variant is a property of the table that sat down, not of the room. Three players,
        // so the whole deck is dealt and it takes four of a creature again.
        await Assert.That(room.Order.Count).IsEqualTo(3);
        await Assert.That(room.SetThreshold).IsEqualTo(4);
        await Assert.That(room.RemovedCount).IsEqualTo(0);
        await Assert.That(room.Order.Sum(room.HandCount)).IsEqualTo(64);
    }

    // ---- helpers ----

    /// <summary>Bob's fourth rat, landed from three different directions so the pile is really built.</summary>
    private static CockroachPokerRoom BobLosesToRats()
    {
        var room = Started3([Rat], [Rat, Rat, Rat], [Toad]);
        room.Land(Alice, Bob, Rat);   // the lead follows the card, so Bob leads from here
        room.Land(Bob, Bob, Rat);
        room.Land(Bob, Bob, Rat);
        room.Land(Bob, Bob, Rat);
        return room;
    }

    /// <summary>
    /// Plays honestly and credulously until somebody is out, whatever they were dealt.
    /// </summary>
    /// <remarks>
    /// The leader offers a real card under its real name and is believed, which is a correct call,
    /// so the card comes straight back to them and they lead again. It is the dullest possible
    /// game and that is what makes it a usable fixture: it needs no stacked deck, consumes nothing
    /// from the rng, and finishes inside the leader's hand however that hand was dealt — on their
    /// fourth of something if they are unlucky, and on their last card if they are not.
    /// </remarks>
    private static void Finish(CockroachPokerRoom room)
    {
        for (var guard = 0; room.Phase is not CockroachPokerPhase.GameOver; guard++)
        {
            if (guard > CockroachPokerDeck.CardsPerDeck)
            {
                throw new InvalidOperationException("A game of one card per round outlasted the deck.");
            }

            var leader = room.LeaderId!.Value;
            var card = room.HandOf(leader)[0];
            var straightMan = room.Order.First(id => id != leader);
            room.Offer(leader, card.Id, straightMan, card.Creature);
            room.Call(straightMan, believed: true);
        }
    }
}
