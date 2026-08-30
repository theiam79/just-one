using static Party.CockroachPoker.Tests.TestGame;

namespace Party.CockroachPoker.Tests;

/// <summary>
/// The four things that are true after every move of every game, whatever anybody does.
/// </summary>
/// <remarks>
/// The rest of the suite asks whether a particular move did the right thing. This file asks
/// something weaker and much harder to break by accident: whatever the moves were, is the table
/// still a table? Sixty-four cards are still sixty-four cards; no card is in two places; a hand
/// only ever gets smaller, by exactly one, exactly when a round resolves; and the seat list the
/// game was dealt to has not quietly moved underneath it.
/// <para>
/// Those four are what the design leans on when it argues the game must finish, and they are why
/// it does: cards are never created, so the hands drain, so somebody eventually leads with nothing
/// and is out. A leak anywhere — a card returned to a hand, a forfeited pile, a round that spends
/// two — would not fail any single-move test. It would show up here, as a game that never ends.
/// </para>
/// <para>
/// Everything below is driven by <see cref="Play"/>, which walks a whole game through the public
/// API on a rotating counter rather than a Random: an invariant that has to be told its seed
/// before it can be reproduced is not much of an invariant. It lies most of the time, peeks half
/// the time it passes, blind-passes the other half, and calls both ways, so a single walk covers
/// every shape of round the room has.
/// </para>
/// </remarks>
public class InvariantTests
{
    /// <summary>
    /// Every card the deck handed out, wherever it is: in a hand, face up in a pile, in the air
    /// between two players, or in the ten set aside head to head. There is no fifth place, which
    /// is the entire claim.
    /// </summary>
    private static int CardsAccountedFor(CockroachPokerRoom room) =>
        room.Order.Sum(id => room.HandCount(id) + room.FaceUpOf(id).Count)
        + (room.CardInFlight ? 1 : 0)
        + room.RemovedCount;

    // ---- conservation ----

    [Test]
    [Arguments(2)]
    [Arguments(3)]
    [Arguments(4)]
    [Arguments(5)]
    [Arguments(6)]
    public async Task Sixty_four_cards_are_still_sixty_four_after_every_single_move(int players)
    {
        var room = Lobby(players);
        room.StartGame(Alice);

        var counts = new List<int> { CardsAccountedFor(room) };
        Play(room, r => counts.Add(CardsAccountedFor(r)));

        await Assert.That(counts.Distinct().ToArray()).IsEquivalentTo(new[] { CockroachPokerDeck.CardsPerDeck });
        await Assert.That(room.Phase).IsEqualTo(CockroachPokerPhase.GameOver);

        // The count is taken often enough for the claim to mean something: a whole game's worth of
        // offers, peeks, hand-ons and calls, not three moves and a shrug.
        await Assert.That(counts.Count).IsGreaterThan(20);
    }

    [Test]
    public async Task No_card_is_ever_in_two_places_at_once()
    {
        // Counting cards proves nothing about a card that got itself duplicated: the totals stay
        // right if one card leaves a hand and two land in a pile. So this counts identities.
        var room = Lobby(4);
        room.StartGame(Alice);

        var intact = new List<bool>();
        Play(room, r =>
        {
            // Every card anybody can point at. The one in the air is nowhere on this list, which
            // is why the expected total drops by one while it is up there.
            var ids = r.Order.SelectMany(id => r.HandOf(id).Concat(r.FaceUpOf(id))).Select(c => c.Id).ToList();
            var expected = CockroachPokerDeck.CardsPerDeck - (r.CardInFlight ? 1 : 0);
            intact.Add(ids.Count == expected && ids.Distinct().Count() == expected);
        });

        await Assert.That(intact.Distinct().ToArray()).IsEquivalentTo(new[] { true });
    }

    // ---- one card per round ----

    [Test]
    [Arguments(2)]
    [Arguments(3)]
    [Arguments(6)]
    public async Task The_hands_shrink_by_exactly_one_card_per_resolved_round(int players)
    {
        var room = Lobby(players);
        room.StartGame(Alice);
        var dealt = room.Order.Sum(room.HandCount);

        // A round costs the table exactly one hand card: the leader's, spent at the offer and
        // never returned, wherever the chain takes it and however the call goes.
        var rounds = 0;
        Resolution? last = null;
        var offBy = new List<int>();
        Play(room, r =>
        {
            if (!ReferenceEquals(r.LastResolution, last))
            {
                last = r.LastResolution;
                rounds++;
            }

            var held = r.Order.Sum(r.HandCount);
            offBy.Add(held - (dealt - rounds - (r.CardInFlight ? 1 : 0)));
        });

        await Assert.That(offBy.Distinct().ToArray()).IsEquivalentTo(new[] { 0 });

        // And the other half of the same fact, read off the piles: one card lands per round, so
        // the piles between them hold exactly one card per round that has been played.
        await Assert.That(room.Order.Sum(id => room.FaceUpOf(id).Count)).IsEqualTo(rounds);
        await Assert.That(room.LastResolution!.RoundNumber).IsEqualTo(rounds);
    }

    // ---- termination ----

    [Test]
    [Arguments(2, 54)]
    [Arguments(3, 64)]
    [Arguments(4, 64)]
    [Arguments(5, 64)]
    [Arguments(6, 64)]
    public async Task A_game_cannot_outlast_the_cards_it_was_dealt(int players, int bound)
    {
        var room = Lobby(players);
        room.StartGame(Alice);
        Play(room, _ => { });

        // Nothing in this game is scored and nothing has to be reached; it ends because the hands
        // run down. The bound is therefore the deal itself — 64 cards, or 54 once ten are out —
        // and no arrangement of bluffs, passes or lucky calls can stretch a round past a card.
        await Assert.That(room.Phase).IsEqualTo(CockroachPokerPhase.GameOver);
        await Assert.That(room.LastResolution!.RoundNumber).IsLessThanOrEqualTo(bound);
        await Assert.That(room.LoserId).IsNotNull();
    }

    [Test]
    public async Task A_game_ends_with_one_loser_and_everybody_else_still_standing()
    {
        var room = Lobby(5);
        room.StartGame(Alice);
        Play(room, _ => { });

        // The termination bound is only worth having if what it terminates in is a finished game:
        // a named loser, a reason, nothing in the air, and nobody being waited on.
        await Assert.That(room.LoserId).IsNotNull();
        await Assert.That(room.Loss).IsNotNull();
        await Assert.That(room.Order.Count(id => id == room.LoserId)).IsEqualTo(1);
        await Assert.That(room.CardInFlight).IsFalse();
        await Assert.That(room.WaitingOn).IsNull();
    }

    // ---- the seat list ----

    [Test]
    public async Task The_seat_list_is_settled_at_the_deal_and_never_moves_again()
    {
        var room = Lobby(4);
        room.StartGame(Alice);
        var order = room.Order.ToArray();

        var steady = new List<bool>();
        Play(room, r => steady.Add(r.Order.SequenceEqual(order)));

        await Assert.That(order).IsEquivalentTo(new[] { Alice, Bob, Carol, Dave });
        await Assert.That(steady.Distinct().ToArray()).IsEquivalentTo(new[] { true });
        await Assert.That(room.Order).IsEquivalentTo(order);
    }

    [Test]
    public async Task Nothing_the_roster_does_mid_game_moves_the_seat_list()
    {
        var room = Started4([Rat, Bat], [Bat], [Fly], [Toad]);
        var order = room.Order.ToArray();

        // Everything the roster can do to a room in one go, to somebody who is not on the clock:
        // walk out, drop, be sat out by the host, come back, and arrive far too late.
        room.Leave(Carol);
        room.PlayerDisconnected(Dave);
        room.BenchPlayer(Alice, Dave);
        room.PlayerConnected(Dave);
        room.Join(Erin, "Erin");
        room.PlayerConnected(Erin);

        await Assert.That(room.Order).IsEquivalentTo(order);
        await Assert.That(room.Order).DoesNotContain(Erin);

        // Carol left and Dave was sat out, and both are still in the game holding cards — a seat
        // that could empty is a seat somebody could vacate to dodge a loss.
        await Assert.That(room.Order).Contains(Carol);
        await Assert.That(room.Order).Contains(Dave);
        await Assert.That(room.HandCount(Carol)).IsGreaterThan(0);

        room.Offer(Alice, room.CardOf(Alice, Rat), Carol, Rat);
        await Assert.That(room.Pass!.HolderId).IsEqualTo(Carol);
        await Assert.That(room.Order).IsEquivalentTo(order);
    }

    [Test]
    public async Task The_seat_list_survives_the_game_it_was_dealt_for()
    {
        var room = Lobby(3);
        room.StartGame(Alice);
        var order = room.Order.ToArray();
        Play(room, _ => { });

        // Including past the end: the result screen names winners out of this list, so it has to
        // outlive the last card.
        await Assert.That(room.Phase).IsEqualTo(CockroachPokerPhase.GameOver);
        await Assert.That(room.Order).IsEquivalentTo(order);
        await Assert.That(room.FinalHands.Keys.ToArray()).IsEquivalentTo(order);
    }

    // ---- the walk ----

    /// <summary>
    /// Plays a started game out to its end through nothing but public moves, calling
    /// <paramref name="after"/> once after every one of them.
    /// </summary>
    /// <remarks>
    /// The step counter drives every choice, so the walk is the same on every machine and every
    /// run, and it is deliberately a bad player: the claim is picked out of the eight without
    /// reference to the card, so it is a lie seven times in eight, and the calls go both ways
    /// regardless. What matters is only that it exercises all four moves — and that the room
    /// itself decides when there is nothing left to pass, which is what stops the walk from
    /// needing to know any rules of its own.
    /// </remarks>
    private static void Play(CockroachPokerRoom room, Action<CockroachPokerRoom> after)
    {
        for (var step = 0; room.Phase is not CockroachPokerPhase.GameOver; step++)
        {
            if (step > 2000)
            {
                throw new InvalidOperationException("The walk never reached a game over; the termination argument is wrong.");
            }

            switch (room.Phase)
            {
                case CockroachPokerPhase.Offering:
                {
                    var leader = room.LeaderId!.Value;
                    var hand = room.HandOf(leader);
                    var targets = room.Order.Where(id => id != leader).ToList();
                    room.Offer(
                        leader,
                        hand[step % hand.Count].Id,
                        targets[step % targets.Count],
                        Creatures.All[step % Creatures.All.Count]);
                    break;
                }

                case CockroachPokerPhase.Responding:
                {
                    var holder = room.Pass!.HolderId;
                    if (step % 3 == 0 && room.MayPass(holder))
                    {
                        room.PassItOn(holder, peek: step % 2 == 0);
                    }
                    else
                    {
                        room.Call(holder, believed: step % 2 == 0);
                    }

                    break;
                }

                case CockroachPokerPhase.Passing:
                {
                    var holder = room.Pass!.HolderId;
                    var targets = room.EligibleTargets(holder);
                    room.HandOn(holder, targets[step % targets.Count], Creatures.All[(step + 3) % Creatures.All.Count]);
                    break;
                }

                default:
                    throw new InvalidOperationException($"The walk cannot play a room that is in {room.Phase}.");
            }

            after(room);
        }
    }
}
