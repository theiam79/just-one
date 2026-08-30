using static Party.CockroachPoker.Tests.TestGame;

namespace Party.CockroachPoker.Tests;

/// <summary>
/// The two property tests, which are the only ones here that could catch a leak nobody thought of.
/// </summary>
/// <remarks>
/// Every other test in this project asserts something a person wrote down: this line reads like
/// this, that door returns null. A side channel is by definition the thing nobody wrote down —
/// a category that shifts, an ordering that changes, a line that appears half a beat early — and
/// no amount of grepping for the word "scorpion" will find one.
/// <para>
/// So both tests here are differential. Run the same game twice with one bit changed and compare
/// everything the table can see: change the hidden card and the public record must be identical
/// to the byte until the moment it is turned over; change the colours, which by construction
/// cannot reach a rules predicate, and nothing at all may move.
/// </para>
/// <para>
/// Note that the comparison goes through a flattened rendering rather than through record
/// equality. <see cref="InFlight"/> is a record, but its lists are compared by reference, so two
/// rooms' projections would never be equal however identical their contents — which would make
/// the assertion pass, and mean nothing.
/// </para>
/// </remarks>
public class LeakTests
{
    /// <summary>
    /// Two rooms, one card apart: the same nine positions, the same colours, the same ids, and a
    /// different creature at the position Alice is about to play.
    /// </summary>
    private static CockroachPokerRoom World(Creature hidden) =>
        StartedOn(Deck(hidden, Toad, Toad, Toad, Toad, Toad, Toad, Toad, Toad), 3);

    /// <summary>Alice offers her first card, Bob looks and passes it to Carol, who has to call.</summary>
    private static Action<CockroachPokerRoom>[] ScriptFor(Creature claim) =>
    [
        room => room.Offer(Alice, room.HandOf(Alice)[0].Id, Bob, claim),
        room => room.PassItOn(Bob, peek: true),
        room => room.HandOn(Bob, Carol, claim),
    ];

    [Test]
    // A lie in every world but one, so seven of the eight even share an outcome.
    [Arguments(Creature.Fly)]
    // The truth in one world and a lie in the other seven: the same doubt is a good call in one
    // and a bad one in the rest, and the card ends up in front of different people.
    [Arguments(Creature.Scorpion)]
    public async Task The_table_cannot_tell_the_eight_worlds_apart_until_the_card_turns_over(Creature claim)
    {
        // One world per creature rather than a chosen pair, because a leak does not have to be
        // uniform to be a leak: a single line that reads differently, or is tagged differently,
        // for a single creature is a perfect read on that creature and two rooms would miss it.
        var worlds = Creatures.All.Select(World).ToList();
        await AllAgree(worlds);

        foreach (var step in ScriptFor(claim))
        {
            foreach (var world in worlds)
            {
                step(world);
            }

            await AllAgree(worlds);

            // Carol has to call this thing and has earned nothing, so she is told nothing — in
            // every world, which is the only way they can look alike from where she sits.
            foreach (var world in worlds)
            {
                await Assert.That(world.PeekOf(Carol)).IsNull();
            }
        }

        foreach (var world in worlds)
        {
            world.Call(Carol, believed: false);
        }

        // Everything said before the card turned over is identical, category included: a line that
        // moved, or was tagged differently, would be a tell through the stylesheet.
        foreach (var world in worlds)
        {
            await Assert.That(Joined(Before(world))).IsEqualTo(Joined(Before(worlds[0])));
        }

        // And the reveal is where they part — eight cards, eight sentences, no two alike.
        await Assert.That(worlds.Select(Reveal).Distinct().Count()).IsEqualTo(Creatures.All.Count);
        await Assert.That(worlds.Select(PublicState).Distinct().Count()).IsEqualTo(Creatures.All.Count);
    }

    [Test]
    public async Task The_outcome_can_turn_on_the_card_while_everything_said_beforehand_matched()
    {
        var scorpion = World(Scorp);
        var bat = World(Bat);

        // The claim is the truth in one world and a lie in the other, so the same doubt is a good
        // call in one and a bad one in the other. The test above says none of that showed until
        // the reveal; this one says there was something to show — otherwise it is agreement about
        // eight identical games.
        foreach (var step in ScriptFor(Scorp))
        {
            step(scorpion);
            step(bat);
        }

        scorpion.Call(Carol, believed: false);
        bat.Call(Carol, believed: false);

        await Assert.That(scorpion.LastResolution!.TakerId).IsEqualTo(Carol);
        await Assert.That(bat.LastResolution!.TakerId).IsEqualTo(Bob);
        await Assert.That(scorpion.LastResolution.CallWasRight).IsFalse();
        await Assert.That(bat.LastResolution.CallWasRight).IsTrue();
    }

    [Test]
    public async Task A_peeker_learns_the_card_and_the_public_record_of_the_peek_does_not()
    {
        var worlds = Creatures.All.Select(World).ToList();
        foreach (var step in ScriptFor(Fly))
        {
            foreach (var world in worlds)
            {
                step(world);
            }
        }

        // Bob learned eight different things…
        await Assert.That(worlds.Select(world => world.PeekOf(Bob)).Distinct().Count()).IsEqualTo(Creatures.All.Count);

        // …and the table's record of him looking is the same sentence, in the same category,
        // eight times over. "Bob has a long look" would be a leak; so would a claim the engine
        // picked for him out of what he saw.
        foreach (var world in worlds)
        {
            await Assert.That(Joined(Before(world))).IsEqualTo(Joined(Before(worlds[0])));
            await Assert.That(Flat(world.Pass)).IsEqualTo(Flat(worlds[0].Pass));
        }
    }

    /// <summary>Every world shows the table exactly what every other world does.</summary>
    private static async Task AllAgree(List<CockroachPokerRoom> worlds)
    {
        foreach (var world in worlds)
        {
            await Assert.That(PublicState(world)).IsEqualTo(PublicState(worlds[0]));
        }
    }

    [Test]
    public async Task Recolouring_the_whole_deck_changes_nothing_that_matters()
    {
        var baseline = PlayOut(i => (Colour)(i % 8));
        var colours = new List<Colour>();

        // Eight rotations and a reversal — nine relabellings of the same eight colours. Every one
        // of them is a different deck by the letter and the same game by the rules, which is what
        // it means for colour to be decorative.
        foreach (var shift in Enumerable.Range(0, 8))
        {
            var room = PlayOut(i => (Colour)((i + shift) % 8));
            await Assert.That(Outcome(room)).IsEqualTo(Outcome(baseline));
            colours.Add(room.LastResolution!.Card.Colour);
        }

        var reversed = PlayOut(i => (Colour)(7 - (i % 8)));
        await Assert.That(Outcome(reversed)).IsEqualTo(Outcome(baseline));
        colours.Add(reversed.LastResolution!.Card.Colour);

        // The permutations really did move the colours about, so the nine agreements above are
        // agreements about nine different decks rather than nine runs of the same one.
        await Assert.That(colours.Distinct().Count()).IsGreaterThan(1);
    }

    [Test]
    public async Task A_recoloured_deck_is_a_different_deck()
    {
        var baseline = PlayOut(i => (Colour)(i % 8));
        var shifted = PlayOut(i => (Colour)((i + 3) % 8));

        // The guard on the test above: the piles hold the same creatures in the same order and
        // not the same cards, so "nothing changed" is a claim about the rules and not about the
        // deck being accidentally identical.
        await Assert.That(PiledCreatures(baseline, Bob)).IsEqualTo(PiledCreatures(shifted, Bob));
        await Assert.That(PiledColours(baseline, Bob)).IsNotEqualTo(PiledColours(shifted, Bob));
    }

    // ---- the game the colour test replays ----

    /// <summary>Four rats, four toads and four bats, dealt one at a time round three seats.</summary>
    private static readonly Creature[] Faces =
    [
        Rat, Toad, Bat, Rat, Toad, Bat, Rat, Toad, Bat, Rat, Toad, Bat,
    ];

    private static Func<int, IReadOnlyList<Card>> Recoloured(Func<int, Colour> colour) =>
        _ => [.. Faces.Select((c, i) => new Card(i, c, colour(i)))];

    /// <summary>
    /// A whole scripted game: Alice feeds Bob rats, Bob feeds Alice toads, and Bob's fourth rat
    /// ends it. Both of them pass through the one-short warning on the way, so the replay covers
    /// the danger line as well as the loss.
    /// </summary>
    private static CockroachPokerRoom PlayOut(Func<int, Colour> colour)
    {
        var room = StartedOn(Recoloured(colour), 3);
        room.Land(Alice, Bob, Rat);
        room.Land(Bob, Alice, Toad);
        room.Land(Alice, Bob, Rat);
        room.Land(Bob, Alice, Toad);
        room.Land(Alice, Bob, Rat);
        room.Land(Bob, Alice, Toad);
        room.Land(Alice, Bob, Rat);
        return room;
    }

    private static string Outcome(CockroachPokerRoom room)
    {
        string[] lines =
        [
            $"loser {Who(room.LoserId)}",
            $"loss {room.Loss}",
            $"creature {room.LosingCreature}",
            $"rounds {room.RoundNumber}",
            $"last {Flat(room.LastResolution)}",
            .. room.Order.Select(id => $"pile {Who(id)} {PiledCreatures(room, id)}"),
            .. room.Tagged(),
        ];

        return string.Join("\n", lines);
    }

    private static string PiledCreatures(CockroachPokerRoom room, Guid id) =>
        string.Join(" ", room.FaceUpOf(id).Select(c => c.Creature));

    private static string PiledColours(CockroachPokerRoom room, Guid id) =>
        string.Join(" ", room.FaceUpOf(id).Select(c => c.Colour));

    // ---- everything the table can see, rendered ----

    private static string PublicState(CockroachPokerRoom room)
    {
        string[] lines =
        [
            $"phase {room.Phase}",
            $"round {room.RoundNumber}",
            $"threshold {room.SetThreshold}",
            $"removed {room.RemovedCount}",
            $"leader {Who(room.LeaderId)}",
            $"waiting {Who(room.WaitingOn)}",
            $"in flight {room.CardInFlight}",
            $"pass {Flat(room.Pass)}",
            $"last {Flat(room.LastResolution)}",
            .. room.Order.Select(id =>
                $"seat {Who(id)} hand {room.HandCount(id)} pile [{Show(room.FaceUpOf(id))}]"
                + $" targets [{string.Join(" ", room.EligibleTargets(id).Select(t => Who(t)))}]"
                + $" may-pass {room.MayPass(id)}"),
            .. room.Tagged(),
        ];

        return string.Join("\n", lines);
    }

    private static string Show(IReadOnlyList<Card> cards) =>
        string.Join(" ", cards.Select(c => $"{c.Creature}/{c.Colour}#{c.Id}"));

    private static string Flat(InFlight? pass) =>
        pass is null
            ? "none"
            : $"offerer {Who(pass.OffererId)} holder {Who(pass.HolderId)} claimant {Who(pass.ClaimantId)}"
              + $" claim {pass.Claim}"
              + $" visited [{string.Join(" ", pass.Visited.Select(id => Who(id)))}]"
              + $" peekers [{string.Join(" ", pass.Peekers.Select(id => Who(id)))}]"
              + $" chain [{string.Join(" ", pass.Chain.Select(l => $"{Who(l.ClaimantId)}>{Who(l.ToId)}:{l.Claim}:{l.Sight}"))}]"
              + $" must-call {pass.HolderMustCall} committed {pass.HolderCommitted}";

    private static string Flat(Resolution? result) =>
        result is null
            ? "none"
            : $"round {result.RoundNumber} card {result.Card.Creature} claimant {Who(result.ClaimantId)}"
              + $" claim {result.Claim} caller {Who(result.CallerId)} believed {result.Believed}"
              + $" right {result.CallWasRight} taker {Who(result.TakerId)}";

    private static string Who(Guid? id) =>
        id is { } known ? Seats.FirstOrDefault(s => s.Id == known).Name ?? known.ToString() : "nobody";

    // ---- the feed, cut at the reveal ----

    private static string[] Before(CockroachPokerRoom room) =>
        [.. room.Tagged().TakeWhile(line => !IsReveal(line))];

    private static string Reveal(CockroachPokerRoom room) => room.Tagged().First(IsReveal);

    private static bool IsReveal(string line) =>
        line.StartsWith($"{CockroachPokerLogKind.Reveal}|", StringComparison.Ordinal);

    private static string Joined(string[] lines) => string.Join("\n", lines);
}
