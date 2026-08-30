using System.Collections;
using System.Globalization;
using System.Reflection;
using Party.CockroachPoker;
using Party.Web.Services;

namespace Party.Web.Tests;

/// <summary>
/// The web layer's half of the information barrier. Every one of these tests is about what the
/// snapshot does <em>not</em> contain.
/// </summary>
public class CockroachPokerViewTests
{
    private static readonly Guid Alice = Guid.Parse("00000000-0000-0000-0000-000000000001");
    private static readonly Guid Bob = Guid.Parse("00000000-0000-0000-0000-000000000002");
    private static readonly Guid Carol = Guid.Parse("00000000-0000-0000-0000-000000000003");
    private static readonly Guid Dave = Guid.Parse("00000000-0000-0000-0000-000000000004");
    private static readonly Guid Erin = Guid.Parse("00000000-0000-0000-0000-000000000005");

    private static readonly (Guid Id, string Name)[] Seats =
        [(Alice, "Alice"), (Bob, "Bob"), (Carol, "Carol"), (Dave, "Dave"), (Erin, "Erin")];

    /// <summary>A Random that always takes the first option, so Alice always leads.</summary>
    private sealed class FirstChoice : Random
    {
        public override int Next(int maxValue) => 0;
    }

    /// <summary>
    /// A started game on a deck the test wrote out card by card. The room deals one at a time
    /// from the leader, so seat <c>s</c> of <c>n</c> ends up holding positions <c>s, s+n, s+2n…</c>
    /// — which is how each test below knows whose hand a given id landed in.
    /// </summary>
    private static CockroachPokerRoom Started(int players, params Creature[] faces)
    {
        IReadOnlyList<Card> deck = [.. faces.Select((c, i) => new Card(i, c, (Colour)(i % 8)))];
        var room = new CockroachPokerRoom("TEST", _ => deck, new FirstChoice());
        foreach (var (id, name) in Seats.Take(players))
        {
            room.Join(id, name);
            room.PlayerConnected(id);
        }

        room.StartGame(Alice);
        return room;
    }

    /// <summary>
    /// Four seats, twelve cards, and the only difference between two worlds is the creature on
    /// card 0 — the one Alice is about to slide across the table. Everything else, ids and
    /// colours included, is identical.
    /// </summary>
    private static CockroachPokerRoom World(Creature hidden) =>
        Started(4, hidden, Creature.Toad, Creature.Toad, Creature.Toad, Creature.Toad, Creature.Toad,
            Creature.Toad, Creature.Toad, Creature.Toad, Creature.Toad, Creature.Toad, Creature.Toad);

    /// <summary>Alice offers card 0; Bob looks and passes; Carol passes blind; Dave is stuck with it.</summary>
    private static Action<CockroachPokerRoom>[] Script =>
    [
        room => room.Offer(Alice, 0, Bob, Creature.Fly),
        room => room.PassItOn(Bob, peek: true),
        room => room.HandOn(Bob, Carol, Creature.Fly),
        room => room.PassItOn(Carol, peek: false),
        room => room.HandOn(Carol, Dave, Creature.Rat),
    ];

    [Test]
    public async Task Two_seats_that_have_not_earned_it_cannot_tell_the_eight_worlds_apart()
    {
        // One world per creature rather than a chosen pair. A leak does not have to be uniform to
        // be a leak: a single value that shifts for a single creature is a perfect read on that
        // creature, and two worlds would sail straight past it.
        //
        // The comparison goes through a flattened rendering rather than through record equality,
        // because CockroachPokerView is full of IReadOnlyList properties and a record compares
        // those by reference — two views built from two rooms would never be equal however
        // identical their contents, so the assertion would pass and mean nothing.
        var worlds = Creatures.All.Select(World).ToList();
        await Blind(worlds);

        foreach (var step in Script)
        {
            foreach (var world in worlds)
            {
                step(world);
            }

            await Blind(worlds);
        }

        // Dave has to call this thing having earned nothing, and Carol chose not to look.
        foreach (var world in worlds)
        {
            world.Call(Dave, believed: false);
        }

        // And now they part: the card is face up in somebody's pile, so eight worlds are eight
        // different tables. This is the guard on everything above — without it the assertions
        // would be agreement about eight identical games.
        await Assert.That(worlds.Select(w => Flat(CockroachPokerView.Build(w, Dave))).Distinct().Count())
            .IsEqualTo(Creatures.All.Count);
    }

    /// <summary>Carol and Dave see exactly the same room in every world, to the character.</summary>
    private static async Task Blind(List<CockroachPokerRoom> worlds)
    {
        foreach (var viewer in new[] { Carol, Dave })
        {
            foreach (var world in worlds)
            {
                await Assert.That(Flat(CockroachPokerView.Build(world, viewer)))
                    .IsEqualTo(Flat(CockroachPokerView.Build(worlds[0], viewer)));
            }
        }
    }

    [Test]
    public async Task The_two_seats_that_did_earn_it_can_tell_them_apart()
    {
        // The other half of the differential: the offerer and the peeker are told eight different
        // things, so the eight worlds really are eight worlds.
        var worlds = Creatures.All.Select(World).ToList();
        foreach (var step in Script.Take(2))
        {
            foreach (var world in worlds)
            {
                step(world);
            }
        }

        await Assert.That(worlds.Select(w => Flat(CockroachPokerView.Build(w, Alice))).Distinct().Count())
            .IsEqualTo(Creatures.All.Count);
        await Assert.That(worlds.Select(w => Flat(CockroachPokerView.Build(w, Bob))).Distinct().Count())
            .IsEqualTo(Creatures.All.Count);
    }

    [Test]
    public async Task Only_the_offerer_and_the_people_who_looked_are_told_what_it_is()
    {
        var room = World(Creature.Scorpion);
        var all = new[] { Alice, Bob, Carol, Dave };

        static Creature? Peek(CockroachPokerRoom room, Guid id) => CockroachPokerView.Build(room, id).MyPeek;

        room.Offer(Alice, 0, Bob, Creature.Fly);
        await Assert.That(Peek(room, Alice)).IsEqualTo(Creature.Scorpion);

        // Bob is holding it and about to decide about it, which is exactly why he may not see it.
        await Assert.That(all.Where(id => id != Alice).Select(id => Peek(room, id)).Any(c => c is not null)).IsFalse();

        room.PassItOn(Bob, peek: true);
        await Assert.That(Peek(room, Bob)).IsEqualTo(Creature.Scorpion);
        await Assert.That(Peek(room, Carol)).IsNull();

        room.HandOn(Bob, Carol, Creature.Fly);

        // Looking is not something you stop having done.
        await Assert.That(Peek(room, Bob)).IsEqualTo(Creature.Scorpion);
        await Assert.That(Peek(room, Carol)).IsNull();

        room.PassItOn(Carol, peek: false);
        room.HandOn(Carol, Dave, Creature.Rat);

        // Carol passed it on blind and can go on truthfully saying she has no idea.
        await Assert.That(Peek(room, Carol)).IsNull();
        await Assert.That(Peek(room, Dave)).IsNull();
        await Assert.That(Peek(room, Alice)).IsEqualTo(Creature.Scorpion);
    }

    [Test]
    public async Task A_hand_is_only_ever_my_own_and_everybody_elses_is_a_number()
    {
        var room = World(Creature.Scorpion);
        var view = CockroachPokerView.Build(room, Bob);

        // Bob's own three cards, and three counts for the other three seats.
        await Assert.That(view.MyHand.Count).IsEqualTo(3);
        await Assert.That(view.MyHand.Select(c => c.Id)).IsEquivalentTo(new[] { 1, 5, 9 });
        foreach (var seat in view.Players)
        {
            await Assert.That(seat.HandCount).IsEqualTo(3);
        }

        // And the same room from Alice's seat hands over her cards and nobody else's.
        await Assert.That(CockroachPokerView.Build(room, Alice).MyHand.Select(c => c.Id))
            .IsEquivalentTo(new[] { 0, 4, 8 });
    }

    [Test]
    public async Task My_hand_is_grouped_by_creature_rather_than_left_in_dealt_order()
    {
        // Alice is dealt a toad, then a bat, then a toad. A hand that reorders itself under you
        // between rounds is a hand you misclick.
        var room = Started(3, Creature.Toad, Creature.Fly, Creature.Fly, Creature.Bat, Creature.Fly,
            Creature.Fly, Creature.Toad, Creature.Fly, Creature.Fly);

        await Assert.That(CockroachPokerView.Build(room, Alice).MyHand.Select(c => c.Creature))
            .IsEquivalentTo(new[] { Creature.Bat, Creature.Toad, Creature.Toad });
    }

    [Test]
    public async Task A_spectator_gets_no_hand_and_no_seat_in_the_game()
    {
        var room = World(Creature.Scorpion);
        room.Join(Erin, "Erin");
        room.PlayerConnected(Erin);

        var view = CockroachPokerView.Build(room, Erin);
        await Assert.That(view.IAmSpectator).IsTrue();
        await Assert.That(view.MyHand).IsEmpty();
        await Assert.That(view.MyPeek).IsNull();
        await Assert.That(view.IAmInGame).IsFalse();
        await Assert.That(view.Players.Single(p => p.Id == Erin).IsInGame).IsFalse();
        await Assert.That(view.InGame.Count).IsEqualTo(4);
    }

    [Test]
    public async Task An_offer_may_go_to_anybody_else_including_the_people_who_have_gone()
    {
        var room = World(Creature.Scorpion);

        // Dave shut his laptop. He is still holding cards, is still a legal target, and can still
        // lose — making absence a shield would turn walking away into a winning move.
        room.PlayerDisconnected(Dave);

        var view = CockroachPokerView.Build(room, Alice);
        await Assert.That(view.IAmWaitedOn).IsTrue();
        await Assert.That(view.MyTargets.Select(p => p.Name)).IsEquivalentTo(new[] { "Bob", "Carol", "Dave" });
        await Assert.That(view.MyTargets.Any(p => p.Id == Alice)).IsFalse();

        // And nobody else is offered a target list at all.
        await Assert.That(CockroachPokerView.Build(room, Bob).MyTargets).IsEmpty();
    }

    [Test]
    public async Task A_pass_may_not_go_back_to_anyone_the_card_has_already_been_to()
    {
        var room = World(Creature.Scorpion);
        room.Offer(Alice, 0, Bob, Creature.Fly);
        room.PassItOn(Bob, peek: true);

        var view = CockroachPokerView.Build(room, Bob);
        await Assert.That(view.MyTargets.Select(p => p.Name)).IsEquivalentTo(new[] { "Carol", "Dave" });
        await Assert.That(view.Players.Single(p => p.Id == Alice).HasHeldIt).IsTrue();
        await Assert.That(view.Players.Single(p => p.Id == Bob).HasSeenIt).IsTrue();
        await Assert.That(view.Players.Single(p => p.Id == Carol).HasSeenIt).IsFalse();
    }

    [Test]
    public async Task Passing_is_not_on_offer_once_the_card_has_been_everywhere()
    {
        // Three seats, so the second receiver is always the last one who has not held it.
        var room = Started(3, Creature.Scorpion, Creature.Toad, Creature.Toad, Creature.Toad,
            Creature.Toad, Creature.Toad, Creature.Toad, Creature.Toad, Creature.Toad);

        var bob = CockroachPokerView.Build(room, Bob);
        await Assert.That(bob.MayPass).IsFalse();   // nothing in flight yet

        room.Offer(Alice, 0, Bob, Creature.Fly);
        await Assert.That(CockroachPokerView.Build(room, Bob).MayPass).IsTrue();
        await Assert.That(CockroachPokerView.Build(room, Carol).MayPass).IsFalse();  // not the holder

        room.PassItOn(Bob, peek: true);
        room.HandOn(Bob, Carol, Creature.Fly);

        var carol = CockroachPokerView.Build(room, Carol);
        await Assert.That(carol.IAmHolder).IsTrue();
        await Assert.That(carol.InFlight!.HolderMustCall).IsTrue();
        await Assert.That(carol.MayPass).IsFalse();
        await Assert.That(carol.MyTargets).IsEmpty();
    }

    [Test]
    public async Task The_seats_are_projected_into_piles_winners_and_a_roster()
    {
        // Alice gives away her only card truthfully, Bob believes her, so it comes straight back
        // and she has nothing left to lead with.
        var room = Started(3, Creature.Fly, Creature.Toad, Creature.Bat);
        room.Offer(Alice, 0, Bob, Creature.Fly);
        room.Call(Bob, believed: true);

        var view = CockroachPokerView.Build(room, Carol);
        await Assert.That(view.IsOver).IsTrue();
        await Assert.That(view.LoserId).IsEqualTo(Alice);
        await Assert.That(view.Loss).IsEqualTo(LossReason.EmptyHand);
        await Assert.That(view.LosingCreature).IsNull();

        var alice = view.Players.Single(p => p.Id == Alice);
        await Assert.That(alice.Piles).IsEquivalentTo(new[] { new CreaturePile(Creature.Fly, 1) });
        await Assert.That(alice.OutOfCards).IsTrue();
        await Assert.That(alice.InDanger).IsFalse();

        // Seat order, and no ranking — this game does not have one.
        await Assert.That(view.Winners.Select(p => p.Name)).IsEquivalentTo(new[] { "Bob", "Carol" });
        await Assert.That(view.Roster.Select(r => r.Name)).IsEquivalentTo(new[] { "Alice", "Bob", "Carol" });
        await Assert.That(view.Roster.Single(r => r.Id == Alice).IsHost).IsTrue();
        await Assert.That(view.NameOf(Bob)).IsEqualTo("Bob");
        await Assert.That(view.NameOf(Erin)).IsEqualTo("Someone");

        // Both of these are gated in the engine and passed straight through here.
        await Assert.That(view.FinalHands.Count).IsEqualTo(3);
        await Assert.That(view.FinalHands[Alice]).IsEmpty();
        await Assert.That(view.RemovedCards).IsEmpty();
    }

    [Test]
    public async Task Nothing_is_revealed_until_the_game_is_actually_over()
    {
        var room = World(Creature.Scorpion);
        var view = CockroachPokerView.Build(room, Dave);

        await Assert.That(view.FinalHands).IsEmpty();
        await Assert.That(view.RemovedCards).IsEmpty();
        await Assert.That(view.LastResolution).IsNull();
    }

    // ---- the reflection tripwire ----

    /// <summary>
    /// Walks the whole public property graph of <see cref="CockroachPokerView"/> and pins every
    /// route by which a <see cref="Creature"/> can reach a component.
    /// </summary>
    /// <remarks>
    /// This catches carelessness, not malice. Somebody adding a convenience property that happens
    /// to reach into the wrong place fails here and has to come and read the list; somebody
    /// determined to leak the card can encode it in an int. It is worth having anyway, because
    /// carelessness is what actually happens.
    /// <para>
    /// The assertion is set equality rather than a subset, so deleting one of these is a failure
    /// too — every entry below is load-bearing for a component that has to render it.
    /// </para>
    /// </remarks>
    [Test]
    public async Task Only_the_allow_listed_routes_can_carry_a_creature()
    {
        // Each of these is a list of the same seats, and a seat carries its face-up pile and the
        // same pile regrouped. Both are public: they are lying face up on the table.
        string[] seats = ["Me", "Players[]", "MyTargets[]", "InGame[]", "Winners[]"];

        string[] allowed =
        [
            .. seats.SelectMany(s => new[] { $"{s}.FaceUp[].Creature", $"{s}.Piles[].Creature" }),

            // Mine, and mine alone.
            "MyHand[].Creature",

            // The peek, if this viewer earned it.
            "MyPeek",

            // What somebody said, and what everybody said before them. Claims are spoken aloud.
            "InFlight.Claim",
            "InFlight.Chain[].Claim",

            // The reveal, which only exists once the card is face up in a pile.
            "LastResolution.Card.Creature",
            "LastResolution.Claim",
            "LastResolution.Chain[].Claim",

            // How it ended, and the two piles that are opened up afterwards. Both are phase-gated
            // in the engine, so they are empty until they cannot hurt anybody.
            "LosingCreature",
            "FinalHands{}[].Creature",
            "RemovedCards[].Creature",
        ];

        var found = CreatureRoutes(typeof(CockroachPokerView), "", []).Order(StringComparer.Ordinal).ToList();
        await Assert.That(found).IsEquivalentTo(allowed.Order(StringComparer.Ordinal).ToList());
    }

    /// <summary>Every path from a type down to a <see cref="Creature"/>, rendered as prose.</summary>
    private static IEnumerable<string> CreatureRoutes(Type type, string path, HashSet<Type> seen)
    {
        type = Nullable.GetUnderlyingType(type) ?? type;

        if (type == typeof(Creature))
        {
            return [path];
        }

        if (Dictionary(type) is { } value)
        {
            return CreatureRoutes(value, $"{path}{{}}", seen);
        }

        if (Element(type) is { } item)
        {
            return CreatureRoutes(item, $"{path}[]", seen);
        }

        // Stop at anything the two projects do not own — Guid and DateTimeOffset have property
        // graphs of their own, and none of them goes anywhere near a creature.
        if (type.IsEnum || !Ours(type) || !seen.Add(type))
        {
            return [];
        }

        return type
            .GetProperties(BindingFlags.Public | BindingFlags.Instance)
            .Where(p => p.GetIndexParameters().Length == 0)
            .SelectMany(p => CreatureRoutes(p.PropertyType, path.Length == 0 ? p.Name : $"{path}.{p.Name}", [.. seen]))
            .ToList();
    }

    private static bool Ours(Type type) =>
        type.Assembly == typeof(CockroachPokerView).Assembly || type.Assembly == typeof(Creature).Assembly;

    private static Type? Dictionary(Type type) => type
        .GetInterfaces()
        .Append(type)
        .Where(i => i.IsGenericType && i.GetGenericTypeDefinition() == typeof(IReadOnlyDictionary<,>))
        .Select(i => i.GetGenericArguments()[1])
        .FirstOrDefault();

    private static Type? Element(Type type) =>
        type == typeof(string) || !typeof(IEnumerable).IsAssignableFrom(type)
            ? null
            : type.GetInterfaces()
                .Append(type)
                .Where(i => i.IsGenericType && i.GetGenericTypeDefinition() == typeof(IEnumerable<>))
                .Select(i => i.GetGenericArguments()[0])
                .FirstOrDefault();

    // ---- the flattened rendering the differential tests compare ----

    private static string Flat(CockroachPokerView view)
    {
        string[] lines =
        [
            $"code {view.Code} phase {view.Phase} me {Who(view.MyId)}",
            $"host {view.HostName} powers {view.HasHostPowers} spectator {view.IAmSpectator}",
            $"threshold {view.SetThreshold} round {view.RoundNumber} removed {view.RemovedCount}",
            $"leader {Who(view.LeaderId)} waiting {Who(view.WaitingOnId)}",
            $"hand [{Show(view.MyHand)}]",
            $"peek {view.MyPeek?.ToString() ?? "none"}",
            $"in flight {Flat(view.InFlight)}",
            $"targets [{string.Join(" ", view.MyTargets.Select(p => p.Name))}]",
            $"last {Flat(view.LastResolution)}",
            $"loser {Who(view.LoserId)} loss {view.Loss} creature {view.LosingCreature}",
            $"final hands [{string.Join(" ", view.FinalHands.OrderBy(e => e.Key).Select(e => $"{Who(e.Key)}:{Show(e.Value)}"))}]",
            $"removed cards [{Show(view.RemovedCards)}]",
            $"timer {view.DecisionTimerSeconds} deadline {view.DecisionDeadline?.ToString("O", CultureInfo.InvariantCulture) ?? "none"}",
            $"flags {view.IAmLeader} {view.IAmHolder} {view.IAmWaitedOn} {view.IAmInGame} {view.ILost} {view.IsOver} {view.MayPass}",
            $"winners [{string.Join(" ", view.Winners.Select(p => p.Name))}]",
            $"in game [{string.Join(" ", view.InGame.Select(p => p.Name))}]",
            $"roster [{string.Join(" ", view.Roster.Select(r => $"{r.Name}/{r.IsHost}/{r.IsConnected}/{r.IsSpectator}/{r.IsBenched}"))}]",
            .. view.Players.Select(Flat),
        ];

        return string.Join("\n", lines);
    }

    private static string Flat(CockroachPokerPlayerView p) =>
        $"seat {p.Name} host {p.IsHost} connected {p.IsConnected} spectator {p.IsSpectator} benched {p.IsBenched}"
        + $" in game {p.IsInGame} hand {p.HandCount} pile [{Show(p.FaceUp)}]"
        + $" piles [{string.Join(" ", p.Piles.Select(x => $"{x.Creature}x{x.Count}"))}]"
        + $" leader {p.IsLeader} holder {p.IsHolder} held {p.HasHeldIt} seen {p.HasSeenIt}"
        + $" biggest {p.Biggest} danger {p.InDanger} out {p.OutOfCards} threshold {p.SetThreshold}";

    private static string Flat(InFlight? pass) =>
        pass is null
            ? "none"
            : $"offerer {Who(pass.OffererId)} holder {Who(pass.HolderId)} claimant {Who(pass.ClaimantId)}"
              + $" claim {pass.Claim}"
              + $" visited [{string.Join(" ", pass.Visited.Select(Who))}]"
              + $" peekers [{string.Join(" ", pass.Peekers.Select(Who))}]"
              + $" chain [{string.Join(" ", pass.Chain.Select(l => $"{Who(l.ClaimantId)}>{Who(l.ToId)}:{l.Claim}:{l.Sight}"))}]"
              + $" must call {pass.HolderMustCall} committed {pass.HolderCommitted}";

    private static string Flat(Resolution? result) =>
        result is null
            ? "none"
            : $"round {result.RoundNumber} card {result.Card.Creature}/{result.Card.Colour}#{result.Card.Id}"
              + $" claimant {Who(result.ClaimantId)} claim {result.Claim} caller {Who(result.CallerId)}"
              + $" believed {result.Believed} right {result.CallWasRight} taker {Who(result.TakerId)}"
              + $" chain [{string.Join(" ", result.Chain.Select(l => $"{Who(l.ClaimantId)}>{Who(l.ToId)}:{l.Claim}:{l.Sight}"))}]";

    private static string Show(IReadOnlyList<Card> cards) =>
        string.Join(" ", cards.Select(c => $"{c.Creature}/{c.Colour}#{c.Id}"));

    private static string Who(Guid id) =>
        Seats.FirstOrDefault(s => s.Id == id).Name ?? id.ToString();

    private static string Who(Guid? id) => id is { } known ? Who(known) : "nobody";
}
