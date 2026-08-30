using Party.Core;

namespace Party.CockroachPoker.Tests;

/// <summary>
/// Builders for Cockroach Poker rooms in known states.
/// </summary>
/// <remarks>
/// Hands are stacked, not seeded. Flip 7 stacks a draw pile because there is one and its tests are
/// about what comes off it; here the whole deck is dealt before anybody acts, so "stacking" means
/// controlling <em>who holds what</em> — "give Bob his fourth cockroach", "leave Alice with one
/// card". <see cref="Deal"/> interleaves the hands a test asks for back into the room's real
/// one-at-a-time deal order and pads the rest from creatures no test hand mentions, so the tests
/// run through the production deal path rather than around it — and the padding can never quietly
/// complete somebody's set.
/// <para>
/// That interleaving is the one piece of cleverness in this file, and a bug in it would silently
/// invalidate every test that uses it, so it has its own file (<c>TestGameTests</c>). Do not skip it.
/// </para>
/// <para>
/// The deck a test builds is 64 numbered cards but is <em>not</em> a legal deck: padding repeats a
/// creature as often as it needs to. That is deliberate and costs nothing, because the room only
/// ever asks the deck for a list — nothing in the rules counts how many bats exist. The one thing
/// a stacked deck must keep is unique ids, since that is what makes a card removable from a hand.
/// </para>
/// <para>
/// Players must be connected. A disconnected player is auto-played, which would otherwise play
/// whole rounds of the test for you.
/// </para>
/// <para>
/// Note what is <em>not</em> here: no back door to a hand or to the card in flight. Tests read them
/// through <c>SecretsFor</c>, the same door the web layer uses — so every test that inspects a
/// secret is also a test of the gate.
/// </para>
/// </remarks>
internal static class TestGame
{
    public static readonly Guid Alice = Guid.Parse("00000000-0000-0000-0000-000000000001");
    public static readonly Guid Bob = Guid.Parse("00000000-0000-0000-0000-000000000002");
    public static readonly Guid Carol = Guid.Parse("00000000-0000-0000-0000-000000000003");
    public static readonly Guid Dave = Guid.Parse("00000000-0000-0000-0000-000000000004");
    public static readonly Guid Erin = Guid.Parse("00000000-0000-0000-0000-000000000005");
    public static readonly Guid Frank = Guid.Parse("00000000-0000-0000-0000-000000000006");

    /// <summary>
    /// The six, in the order they are seated. A room of n players is the first n of these, so
    /// Alice is always the host and — under the default Random — always the leader.
    /// </summary>
    public static readonly IReadOnlyList<(Guid Id, string Name)> Seats =
    [
        (Alice, "Alice"),
        (Bob, "Bob"),
        (Carol, "Carol"),
        (Dave, "Dave"),
        (Erin, "Erin"),
        (Frank, "Frank"),
    ];

    // Terse aliases so a stacked hand reads as a hand.
    public const Creature Roach = Creature.Cockroach;
    public const Creature Bat = Creature.Bat;
    public const Creature Fly = Creature.Fly;
    public const Creature Rat = Creature.Rat;
    public const Creature Scorp = Creature.Scorpion;
    public const Creature Spider = Creature.Spider;
    public const Creature Stink = Creature.StinkBug;
    public const Creature Toad = Creature.Toad;

    private const string Code = "TEST";

    // ---- randomness ----

    /// <summary>A Random that always takes the first option, so a test knows who leads.</summary>
    /// <remarks><c>Random.Next(int)</c> is virtual, so overriding it is honoured by the base class.</remarks>
    private sealed class FirstChoice : Random
    {
        public override int Next(int maxValue) => 0;
    }

    /// <summary>
    /// A Random that plays a scripted sequence and then falls back to zero, so a test can say
    /// exactly which card an auto-play picks and which way its coin lands.
    /// </summary>
    /// <remarks>
    /// Values are folded into range rather than rejected, because the room asks for draws of
    /// several different widths in one turn and a test scripting "the second target" should not
    /// have to know how many creatures there are.
    /// </remarks>
    public sealed class Scripted(params int[] values) : Random
    {
        private int _at;

        public override int Next(int maxValue)
        {
            var value = _at < values.Length ? values[_at++] : 0;
            return maxValue <= 0 ? 0 : ((value % maxValue) + maxValue) % maxValue;
        }
    }

    /// <summary>
    /// Pins the leader to seat 0 and hands every later draw to the test's own Random.
    /// </summary>
    /// <remarks>
    /// The interleaver lays the deck out for a leader in seat 0, because that is the seat the deal
    /// starts from; a test that wants to script an auto-play would otherwise have to spend its
    /// first scripted value on the leader draw and re-lay its hands. The room's very first draw
    /// after <c>StartGame</c> is the leader, because a stacked deck factory never touches the rng.
    /// </remarks>
    private sealed class LeaderFirst(Random rest) : Random
    {
        private bool _taken;

        public override int Next(int maxValue)
        {
            if (_taken)
            {
                return rest.Next(maxValue);
            }

            _taken = true;
            return 0;
        }
    }

    /// <summary>A clock the test moves by hand, for anything that waits.</summary>
    public sealed class TestClock
    {
        public DateTimeOffset Now { get; set; } = new(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);

        /// <summary>Pass this to a room as its clock.</summary>
        public DateTimeOffset Read() => Now;

        public void Advance(TimeSpan by) => Now += by;
    }

    // ---- decks ----

    private static readonly int Colours = Enum.GetValues<Colour>().Length;

    /// <summary>Numbers a bare run of faces into a deck. Colours cycle; nothing in the rules reads them.</summary>
    public static IReadOnlyList<Card> Cards(IEnumerable<Creature> faces) =>
        [.. faces.Select((c, i) => new Card(i, c, (Colour)(i % Colours)))];

    /// <summary>A deck factory that hands back exactly these faces, whatever the seat count.</summary>
    public static Func<int, IReadOnlyList<Card>> Deck(params Creature[] faces)
    {
        var deck = Cards(faces);
        return _ => deck;
    }

    /// <summary>
    /// One real, shuffled deck, fixed for the life of the test run. For tests that care about
    /// seats, sizes and phases rather than about who holds what.
    /// </summary>
    private static readonly IReadOnlyList<Card> PlainDeck = CockroachPokerDeck.Shuffled(new Random(20260830))(0);

    private static readonly Func<int, IReadOnlyList<Card>> Plain = _ => PlainDeck;

    /// <summary>
    /// The interleaver: a deck that deals the named hands to the seats that asked for them.
    /// </summary>
    /// <remarks>
    /// The room deals one card at a time round the table from the leader, so seat <c>s</c> gets
    /// deck positions <c>s, s + n, s + 2n …</c>. This lays the requested creatures into exactly
    /// those positions, in order, and fills every position nobody asked for from the creatures no
    /// hand named — so a test that says "Alice holds three rats" gets three rats and not a fourth,
    /// however many cards the padding has to invent.
    /// <para>
    /// It assumes the leader is in seat 0, which is what <see cref="FirstChoice"/> and
    /// <see cref="LeaderFirst"/> guarantee. A test that wants a different leader wants a plain
    /// deck, not a stacked one, because "which seat" and "which cards" would otherwise be two
    /// halves of the same setting.
    /// </para>
    /// </remarks>
    public static Func<int, IReadOnlyList<Card>> Deal(params Creature[][] hands) =>
        DealAfterRemoving([], hands);

    /// <summary>Same, with the head-to-head ten named as well. The removal comes off the top first.</summary>
    public static Func<int, IReadOnlyList<Card>> DealAfterRemoving(Creature[] removed, params Creature[][] hands) => seats =>
    {
        if (hands.Length != seats)
        {
            throw new InvalidOperationException($"The deal was stacked for {hands.Length} hands but {seats} players sat down.");
        }

        var removal = seats == CockroachPokerRoom.MinPlayers ? CockroachPokerDeck.HeadToHeadRemoval : 0;
        if (removed.Length > removal)
        {
            throw new InvalidOperationException($"{removed.Length} cards were named for a removal of {removal}.");
        }

        // Anything a test named is off the padding menu, wherever it named it: that is the whole
        // guarantee — padding cannot add to a creature somebody is counting.
        var spoken = hands.SelectMany(h => h).Concat(removed).ToHashSet();
        var padding = Creatures.All.Where(c => !spoken.Contains(c)).ToList();
        if (padding.Count == 0)
        {
            throw new InvalidOperationException("A stacked deal must leave at least one creature unnamed to pad with.");
        }

        var total = CockroachPokerDeck.CardsPerDeck;
        var dealt = total - removal;
        for (var seat = 0; seat < seats; seat++)
        {
            var capacity = (dealt / seats) + (seat < dealt % seats ? 1 : 0);
            if (hands[seat].Length > capacity)
            {
                throw new InvalidOperationException($"Seat {seat} is dealt {capacity} cards; the test asked for {hands[seat].Length}.");
            }
        }

        // One padding cursor per seat, plus one for the removed pile, so each of them walks the
        // unnamed creatures round-robin instead of everybody sharing one run of toads.
        var pad = new int[seats + 1];
        var faces = new List<Creature>(total);
        for (var i = 0; i < removal; i++)
        {
            faces.Add(i < removed.Length ? removed[i] : Pad(padding, pad, seats));
        }

        var taken = new int[seats];
        for (var k = 0; k < dealt; k++)
        {
            var seat = k % seats;
            faces.Add(taken[seat] < hands[seat].Length ? hands[seat][taken[seat]++] : Pad(padding, pad, seat));
        }

        return Cards(faces);
    };

    private static Creature Pad(List<Creature> padding, int[] cursors, int index) =>
        padding[cursors[index]++ % padding.Count];

    // ---- rooms ----

    /// <summary>A room nobody has joined, on a deck nothing has stacked.</summary>
    public static CockroachPokerRoom Empty(Random? rng = null, Func<DateTimeOffset>? clock = null) =>
        new(Code, Plain, rng ?? new FirstChoice(), clock);

    /// <summary>Seats the first n of <see cref="Seats"/>, connected, Alice first and so host.</summary>
    public static CockroachPokerRoom Seat(this CockroachPokerRoom room, int players)
    {
        foreach (var (id, name) in Seats.Take(players))
        {
            room.Join(id, name);
            room.PlayerConnected(id);
        }

        return room;
    }

    /// <summary>A lobby of n connected players on the given deck.</summary>
    public static CockroachPokerRoom Room(
        Func<int, IReadOnlyList<Card>> deck,
        int players,
        Random? rng = null,
        Func<DateTimeOffset>? clock = null) =>
        new CockroachPokerRoom(Code, deck, rng ?? new FirstChoice(), clock).Seat(players);

    /// <summary>A lobby of n connected players on a real shuffled deck.</summary>
    public static CockroachPokerRoom Lobby(int players, Random? rng = null, Func<DateTimeOffset>? clock = null) =>
        Empty(rng, clock).Seat(players);

    /// <summary>Alice (host), Bob and Carol in the lobby, all connected.</summary>
    public static CockroachPokerRoom Lobby3() => Lobby(3);

    public static CockroachPokerRoom Lobby4() => Lobby(4);

    /// <summary>Started, with each seat holding exactly the creatures named. Alice leads.</summary>
    public static CockroachPokerRoom Started(params Creature[][] hands) =>
        StartedWith(new FirstChoice(), hands);

    public static CockroachPokerRoom Started3(Creature[] alice, Creature[] bob, Creature[] carol) =>
        Started(alice, bob, carol);

    public static CockroachPokerRoom Started4(Creature[] alice, Creature[] bob, Creature[] carol, Creature[] dave) =>
        Started(alice, bob, carol, dave);

    /// <summary>The head-to-head variant: ten removed, twenty-seven each, from the hands you name.</summary>
    public static CockroachPokerRoom Started2(Creature[] removed, Creature[] alice, Creature[] bob)
    {
        var room = new CockroachPokerRoom(Code, DealAfterRemoving(removed, alice, bob), new FirstChoice()).Seat(2);
        room.StartGame(Alice);
        return room;
    }

    /// <summary>Same as <see cref="Started"/>, with a Random the test controls — for auto-play tests.</summary>
    public static CockroachPokerRoom StartedWith(Random rng, params Creature[][] hands) =>
        StartedWith(rng, null, hands);

    /// <summary>Same again, with a clock the test controls — for the decision timer.</summary>
    public static CockroachPokerRoom StartedWith(Random rng, Func<DateTimeOffset>? clock, params Creature[][] hands)
    {
        var room = new CockroachPokerRoom(Code, Deal(hands), new LeaderFirst(rng), clock).Seat(hands.Length);
        room.StartGame(Alice);
        return room;
    }

    /// <summary>A started game on a deck the test built itself, for when the hands don't matter.</summary>
    public static CockroachPokerRoom StartedOn(
        Func<int, IReadOnlyList<Card>> deck,
        int players,
        Random? rng = null,
        Func<DateTimeOffset>? clock = null)
    {
        var room = new CockroachPokerRoom(Code, deck, rng ?? new FirstChoice(), clock).Seat(players);
        room.StartGame(Alice);
        return room;
    }

    // ---- reading ----

    /// <summary>Somebody's hand, through the one door the web layer uses.</summary>
    public static IReadOnlyList<Card> HandOf(this CockroachPokerRoom room, Guid id) => room.SecretsFor(id).Hand;

    public static IReadOnlyList<Card> PileOf(this CockroachPokerRoom room, Guid id) => room.FaceUpOf(id);

    /// <summary>How many of a creature somebody has face up — the count a loss is measured in.</summary>
    public static int Piled(this CockroachPokerRoom room, Guid id, Creature creature) =>
        room.FaceUpOf(id).Count(c => c.Creature == creature);

    /// <summary>How many of a creature somebody still holds.</summary>
    public static int Held(this CockroachPokerRoom room, Guid id, Creature creature) =>
        room.HandOf(id).Count(c => c.Creature == creature);

    /// <summary>What the card in flight is, as far as this viewer is entitled to know.</summary>
    public static Creature? PeekOf(this CockroachPokerRoom room, Guid id) => room.SecretsFor(id).InFlight;

    /// <summary>The id of a card of that creature in somebody's hand — the thing an offer names.</summary>
    public static int CardOf(this CockroachPokerRoom room, Guid holder, Creature creature) =>
        (room.HandOf(holder).FirstOrDefault(c => c.Creature == creature)
            ?? throw new InvalidOperationException($"No {Creatures.Name(creature)} in that hand.")).Id;

    /// <summary>The feed's narration lines, oldest first.</summary>
    public static string[] Narrations(this CockroachPokerRoom room) =>
        [.. room.Feed.OfType<NarrationEntry>().Select(e => e.Text)];

    /// <summary>
    /// The same lines with their categories welded on, as <c>category|text</c>. For the leak tests,
    /// where a category that shifted with the hidden card would be a side channel just as surely as
    /// the wording.
    /// </summary>
    public static string[] Tagged(this CockroachPokerRoom room) =>
        [.. room.Feed.OfType<NarrationEntry>().Select(e => $"{e.Category}|{e.Text}")];

    /// <summary>Whether that exact line was narrated under that exact category.</summary>
    public static bool Logged(this CockroachPokerRoom room, string category, string text) =>
        room.Feed.OfType<NarrationEntry>().Any(e => e.Category == category && e.Text == text);

    // ---- acting ----

    /// <summary>
    /// Plays one honest round that lands a known creature in front of somebody.
    /// </summary>
    /// <remarks>
    /// Two shapes, because the leader is whoever took the last card and so a run of these has to be
    /// able to land twice on the same player. To land it on somebody else, the giver offers it
    /// truthfully and the taker doubts, so the doubter eats it. To land it on the giver themselves,
    /// the giver offers it truthfully to anybody and that player believes them — a correct call,
    /// which sends the card back to the claimant.
    /// <para>
    /// Built out of real moves rather than by poking at private state, so a test that sets up
    /// "three rats in front of Bob" is also, incidentally, a test that three rats can get there.
    /// </para>
    /// </remarks>
    public static void Land(this CockroachPokerRoom room, Guid giver, Guid taker, Creature creature)
    {
        if (room.Phase is not CockroachPokerPhase.Offering)
        {
            throw new InvalidOperationException($"A round can only be landed from Offering; the room is {room.Phase}.");
        }

        if (room.LeaderId != giver)
        {
            throw new InvalidOperationException("Only the leader can give a card away.");
        }

        var card = room.CardOf(giver, creature);
        if (taker == giver)
        {
            var straightMan = room.Order.First(id => id != giver);
            room.Offer(giver, card, straightMan, creature);
            room.Call(straightMan, believed: true);
            return;
        }

        room.Offer(giver, card, taker, creature);
        room.Call(taker, believed: false);
    }

    public static GameRuleException ExpectRuleError(Action action)
    {
        try
        {
            action();
        }
        catch (GameRuleException ex)
        {
            return ex;
        }

        throw new InvalidOperationException("Expected a GameRuleException, but the action succeeded.");
    }
}
