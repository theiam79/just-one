using System.Reflection;
using static Party.CockroachPoker.Tests.TestGame;

namespace Party.CockroachPoker.Tests;

/// <summary>
/// The information barrier, tested from outside the room the way a player meets it.
/// </summary>
/// <remarks>
/// There are three secrets here and exactly three doors: a hand leaves through
/// <c>SecretsFor</c> and, once it can hurt nobody, <c>FinalHands</c>; the face of the card in
/// flight leaves through <c>SecretsFor</c> and only to somebody who earned it; the head-to-head
/// ten leave through <c>RemovedCards</c> when the game is over. Everything below either walks a
/// secret up to a door and checks it stops, or walks the whole public surface looking for a
/// second door somebody added by accident.
/// <para>
/// The most valuable test in the file is the last one, and it is the least readable: a reflection
/// sweep over every public member of the room, invoked with every player's id, asserting that
/// exactly one of them ever hands back somebody's hand. It exists because the barrier is a
/// property of the room's <em>shape</em> — the reason there is no <c>HandOf(ownerId)</c> is that
/// inside a <c>Players.Select</c> loop that is the line somebody writes by accident — and a shape
/// is not something the other tests in this file can notice changing.
/// </para>
/// </remarks>
public class HiddenInformationTests
{
    [Test]
    public async Task The_face_of_the_card_reaches_only_the_people_who_earned_it()
    {
        var room = Started4([Scorp], [Toad], [Toad], [Toad]);
        room.Offer(Alice, room.CardOf(Alice, Scorp), Bob, Toad);

        // It came out of her own hand, so Alice has known all along.
        await Assert.That(room.PeekOf(Alice)).IsEqualTo(Scorp);
        // And above all not the holder, who has to judge a claim without seeing what he's judging.
        await Assert.That(room.PeekOf(Bob)).IsNull();
        await Assert.That(room.PeekOf(Carol)).IsNull();
        await Assert.That(room.PeekOf(Dave)).IsNull();

        room.PassItOn(Bob, peek: true);
        await Assert.That(room.PeekOf(Bob)).IsEqualTo(Scorp);
        await Assert.That(room.PeekOf(Carol)).IsNull();
        await Assert.That(room.PeekOf(Dave)).IsNull();

        room.HandOn(Bob, Carol, Toad);
        // Bob keeps what he paid a commitment for; Carol, holding it now, is back to nothing.
        await Assert.That(room.PeekOf(Bob)).IsEqualTo(Scorp);
        await Assert.That(room.PeekOf(Carol)).IsNull();
        await Assert.That(room.PeekOf(Dave)).IsNull();

        room.PassItOn(Carol, peek: false);
        // She committed without looking, which is the entire value of a blind pass: she can say
        // she doesn't know and be telling the truth. Passing on must not quietly show it to her.
        await Assert.That(room.PeekOf(Carol)).IsNull();

        room.HandOn(Carol, Dave, Toad);
        await Assert.That(room.PeekOf(Dave)).IsNull();
        await Assert.That(room.PeekOf(Carol)).IsNull();
        await Assert.That(room.PeekOf(Alice)).IsEqualTo(Scorp);
        await Assert.That(room.PeekOf(Bob)).IsEqualTo(Scorp);

        room.Call(Dave, believed: false);

        // Nothing is in flight, so there is nothing to be entitled to. The card is public now,
        // but as a card in a pile rather than as anybody's private knowledge.
        foreach (var (id, _) in Seats.Take(4))
        {
            await Assert.That(room.PeekOf(id)).IsNull();
        }
    }

    [Test]
    public async Task A_blind_passer_never_learns_what_they_passed_on()
    {
        var room = Started3([Scorp], [Toad], [Toad]);
        room.Offer(Alice, room.CardOf(Alice, Scorp), Bob, Toad);
        room.PassItOn(Bob, peek: false);
        room.HandOn(Bob, Carol, Toad);
        room.Call(Carol, believed: true);

        // Not while it was his, not after he let it go, and not after everybody saw it turn over:
        // the reveal is a public fact about a pile, not a late delivery of private knowledge.
        await Assert.That(room.PeekOf(Bob)).IsNull();
        await Assert.That(room.LastResolution!.Card.Creature).IsEqualTo(Scorp);
    }

    [Test]
    public async Task A_hand_belongs_to_exactly_one_person()
    {
        var room = Started4([Scorp, Scorp], [Toad, Toad], [Rat, Rat], [Bat, Bat]);

        // The interleaver put two of each creature in one named hand, so a hand that turned up in
        // somebody else's <c>SecretsFor</c> would show as a count in the wrong place.
        (Guid Id, Creature Creature)[] owners = [(Alice, Scorp), (Bob, Toad), (Carol, Rat), (Dave, Bat)];
        foreach (var (owner, creature) in owners)
        {
            foreach (var (id, _) in Seats.Take(4))
            {
                await Assert.That(room.Held(id, creature)).IsEqualTo(id == owner ? 2 : 0);
            }
        }

        // No card is in two hands at once, and the count everyone may know matches the cards only
        // the owner may see.
        var everything = new List<int>();
        foreach (var (id, _) in Seats.Take(4))
        {
            await Assert.That(room.HandOf(id).Count).IsEqualTo(room.HandCount(id));
            everything.AddRange(room.HandOf(id).Select(c => c.Id));
        }

        await Assert.That(everything.Distinct().Count()).IsEqualTo(everything.Count);
    }

    [Test]
    public async Task A_hand_handed_out_is_a_copy_rather_than_the_hand_itself()
    {
        var room = Started3([Scorp], [Toad], [Toad]);
        var before = room.HandOf(Alice);
        room.Offer(Alice, room.CardOf(Alice, Scorp), Bob, Toad);

        // The list a viewer was given last render must not quietly restate itself as the game
        // moves — the room hands out a snapshot, not a window into its own state.
        await Assert.That(before.Count).IsEqualTo(room.HandOf(Alice).Count + 1);
        await Assert.That(before.Any(c => c.Creature == Scorp)).IsTrue();
    }

    [Test]
    public async Task Somebody_who_joined_mid_game_is_shown_nothing()
    {
        var room = Started3([Scorp], [Toad], [Toad]);
        room.Join(Dave, "Dave");
        room.PlayerConnected(Dave);
        room.Offer(Alice, room.CardOf(Alice, Scorp), Bob, Toad);

        // He is watching, not playing: there was nothing to deal him and there is nothing he has
        // earned. Note he is not in Order either, which is what keeps him off every target list.
        await Assert.That(room.Order).DoesNotContain(Dave);
        await Assert.That(room.HandOf(Dave)).IsEmpty();
        await Assert.That(room.PeekOf(Dave)).IsNull();
        await Assert.That(room.HandCount(Dave)).IsEqualTo(0);
        await Assert.That(room.FaceUpOf(Dave)).IsEmpty();
        await Assert.That(room.EligibleTargets(Dave)).IsEmpty();
        await Assert.That(room.MayPass(Dave)).IsFalse();
    }

    [Test]
    public async Task An_id_the_room_has_never_heard_of_is_shown_nothing()
    {
        var room = Started3([Scorp], [Toad], [Toad]);
        room.Offer(Alice, room.CardOf(Alice, Scorp), Bob, Toad);
        var stranger = Guid.NewGuid();

        // Every door takes an id and none of them checks it against a roster first, so the answer
        // for an id that was never in the game has to be "nothing" rather than a throw or a null.
        await Assert.That(room.HandOf(stranger)).IsEmpty();
        await Assert.That(room.PeekOf(stranger)).IsNull();
        await Assert.That(room.HandCount(stranger)).IsEqualTo(0);
        await Assert.That(room.FaceUpOf(stranger)).IsEmpty();
        await Assert.That(room.EligibleTargets(stranger)).IsEmpty();
    }

    [Test]
    public async Task The_removed_ten_stay_removed_until_the_game_is_over()
    {
        var room = Started2([], [Rat], [Rat, Rat, Rat, Rat]);

        // That ten went out is public — it changes how you count — and which ten is the reason
        // they went out at all.
        await Assert.That(room.RemovedCount).IsEqualTo(10);
        await Assert.That(room.RemovedCards).IsEmpty();

        room.Land(Alice, Bob, Rat);
        await Assert.That(room.RemovedCards).IsEmpty();

        Finish(room);

        await Assert.That(room.Phase).IsEqualTo(CockroachPokerPhase.GameOver);
        await Assert.That(room.RemovedCards.Count).IsEqualTo(10);

        // And they really were out of the game: nobody held one and nobody was landed one.
        var inPlay = room.Order
            .SelectMany(id => room.FinalHands[id].Concat(room.FaceUpOf(id)))
            .Select(c => c.Id)
            .ToHashSet();
        await Assert.That(room.RemovedCards.Any(c => inPlay.Contains(c.Id))).IsFalse();
        await Assert.That(inPlay.Count + room.RemovedCards.Count).IsEqualTo(64);
    }

    [Test]
    public async Task Nothing_is_set_aside_when_more_than_two_sit_down()
    {
        var room = Started3([Rat], [Rat, Rat, Rat], [Toad]);
        room.Land(Alice, Bob, Rat);
        room.Land(Bob, Bob, Rat);

        await Assert.That(room.RemovedCount).IsEqualTo(0);

        room.Land(Bob, Bob, Rat);
        room.Land(Bob, Bob, Rat);

        await Assert.That(room.Phase).IsEqualTo(CockroachPokerPhase.GameOver);
        await Assert.That(room.RemovedCards).IsEmpty();
    }

    [Test]
    public async Task Every_hand_stays_private_right_up_to_the_last_card()
    {
        var room = Started2([], [Rat], [Rat, Rat, Rat, Rat]);
        await Assert.That(room.FinalHands).IsEmpty();

        room.Land(Alice, Bob, Rat);
        room.Land(Bob, Bob, Rat);
        room.Land(Bob, Bob, Rat);
        room.Land(Bob, Bob, Rat);

        // One rat short: the game is still on, so the hands are still nobody's business.
        await Assert.That(room.Phase).IsEqualTo(CockroachPokerPhase.Offering);
        await Assert.That(room.FinalHands).IsEmpty();

        room.Land(Bob, Bob, Rat);

        // Over — and now everything is shown, which is worth more in a bluffing game than
        // anywhere else in this app: it settles the argument and shows the server wasn't cheating.
        await Assert.That(room.Phase).IsEqualTo(CockroachPokerPhase.GameOver);
        await Assert.That(room.FinalHands.Count).IsEqualTo(2);
        foreach (var id in room.Order)
        {
            await Assert.That(room.FinalHands[id].Count).IsEqualTo(room.HandCount(id));
        }
    }

    [Test]
    public async Task Playing_again_makes_both_of_them_secret_again()
    {
        var room = Started2([], [Rat], [Rat, Rat, Rat, Rat]);
        Finish(room);
        await Assert.That(room.FinalHands.Count).IsEqualTo(2);
        await Assert.That(room.RemovedCards.Count).IsEqualTo(10);

        room.PlayAgain(Alice);

        // Both gates are phase gates, so going back to the lobby closes them — and the cards
        // themselves are gone, so there is nothing left behind either to leak into the next game.
        await Assert.That(room.Phase).IsEqualTo(CockroachPokerPhase.Lobby);
        await Assert.That(room.FinalHands).IsEmpty();
        await Assert.That(room.RemovedCards).IsEmpty();
        await Assert.That(room.HandOf(Alice)).IsEmpty();
        await Assert.That(room.PeekOf(Alice)).IsNull();
    }

    [Test]
    public async Task Exactly_one_public_member_of_the_room_ever_hands_back_a_hand()
    {
        var room = Started4([Scorp], [Toad], [Toad], [Toad]);
        room.Offer(Alice, room.CardOf(Alice, Scorp), Bob, Toad);
        room.PassItOn(Bob, peek: true);
        room.HandOn(Bob, Carol, Toad);

        var held = room.Order.SelectMany(room.HandOf).Select(c => c.Id).ToHashSet();
        var found = Sweep(room);

        // A member that returns a hand is not automatically a leak — SecretsFor returns one, and
        // that is the door. What matters is that there is only ever the one, because reflection
        // cannot tell "give me the viewer's hand" from "give me this owner's hand" and neither,
        // three months from now, can a reader skimming a Players.Select loop.
        var doors = found.Where(f => f.Cards.Any(c => held.Contains(c.Id))).Select(f => f.Member).Distinct();
        await Assert.That(doors).IsEquivalentTo(new[] { nameof(CockroachPokerRoom.SecretsFor) });

        // …and the sweep can actually see a card, so the assertion above isn't passing by walking
        // an empty graph.
        await Assert.That(found.Any(f => f.Cards.Count > 0)).IsTrue();
    }

    [Test]
    public async Task The_card_in_flight_is_not_reachable_as_a_card_from_anywhere()
    {
        var room = Started4([Scorp], [Toad], [Toad], [Toad]);
        var before = room.HandOf(Alice).Select(c => c.Id).ToHashSet();
        room.Offer(Alice, room.CardOf(Alice, Scorp), Bob, Toad);
        room.PassItOn(Bob, peek: true);
        room.HandOn(Bob, Carol, Toad);

        // The one card that left a hand this round is the one in flight, which is derivable from
        // Alice's own knowledge and from hers alone.
        before.ExceptWith(room.HandOf(Alice).Select(c => c.Id));
        var inFlight = before.Single();

        // Not to the holder, not to a bystander, and not even to the two people who have seen it:
        // a peeker is told a Creature, never a Card, so there is no id and no colour to hand out
        // and nothing a component could spread into markup as an object.
        foreach (var read in Sweep(room))
        {
            await Assert.That(read.Cards.Select(c => c.Id)).DoesNotContain(inFlight);
        }
    }

    /// <summary>Plays the rats out until the head-to-head fifth ends it.</summary>
    private static void Finish(CockroachPokerRoom room)
    {
        while (room.Phase is not CockroachPokerPhase.GameOver)
        {
            room.Land(room.LeaderId!.Value, Bob, Rat);
        }
    }

    /// <summary>
    /// Every public read on the room, invoked with every player's id, and every card that comes
    /// back out.
    /// </summary>
    /// <remarks>
    /// Only members that return something and take nothing but ids are called, which is exactly
    /// the set a view builder can reach for while rendering a seat — and, not incidentally, means
    /// nothing here can move the game on. <c>object</c>'s own members are skipped so the walk
    /// never wanders into reflection's own object graph.
    /// </remarks>
    private static List<(string Member, IReadOnlyList<Card> Cards)> Sweep(CockroachPokerRoom room)
    {
        var results = new List<(string, IReadOnlyList<Card>)>();
        var ids = room.Order.Append(Guid.NewGuid()).ToList();
        const BindingFlags Public = BindingFlags.Public | BindingFlags.Instance;

        foreach (var property in typeof(CockroachPokerRoom).GetProperties(Public))
        {
            if (property.GetMethod is null || property.GetIndexParameters().Length > 0)
            {
                continue;
            }

            results.Add((property.Name, Harvest(property.GetValue(room))));
        }

        foreach (var method in typeof(CockroachPokerRoom).GetMethods(Public))
        {
            var parameters = method.GetParameters();
            if (method.IsSpecialName
                || method.DeclaringType == typeof(object)
                || method.ReturnType == typeof(void)
                || parameters.Length == 0
                || parameters.Any(p => p.ParameterType != typeof(Guid)))
            {
                continue;
            }

            foreach (var id in ids)
            {
                var args = parameters.Select(_ => (object)id).ToArray();
                results.Add((method.Name, Harvest(method.Invoke(room, args))));
            }
        }

        return results;
    }

    private static IReadOnlyList<Card> Harvest(object? value)
    {
        var found = new List<Card>();
        Walk(value, found, new HashSet<object>(ReferenceEqualityComparer.Instance), 0);
        return found;
    }

    private static void Walk(object? value, List<Card> found, HashSet<object> seen, int depth)
    {
        if (value is null || depth > 8)
        {
            return;
        }

        if (value is Card card)
        {
            found.Add(card);
            return;
        }

        if (value is string or Type or Delegate || value.GetType() is { IsPrimitive: true } or { IsEnum: true }
            || value is Guid or DateTime or DateTimeOffset or TimeSpan or decimal)
        {
            return;
        }

        if (!seen.Add(value))
        {
            return;
        }

        if (value is System.Collections.IEnumerable items)
        {
            foreach (var item in items)
            {
                Walk(item, found, seen, depth + 1);
            }

            return;
        }

        foreach (var property in value.GetType().GetProperties(BindingFlags.Public | BindingFlags.Instance))
        {
            if (property.GetMethod is not null && property.GetIndexParameters().Length == 0)
            {
                Walk(property.GetValue(value), found, seen, depth + 1);
            }
        }
    }
}
