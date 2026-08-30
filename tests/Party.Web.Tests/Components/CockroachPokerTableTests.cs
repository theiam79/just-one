using AngleSharp.Dom;
using Bunit;
using Party.CockroachPoker;
using Party.Web.Components.Game;
using Party.Web.Services;

namespace Party.Web.Tests.Components;

/// <summary>
/// The board. In a game where almost nothing is public, the handful of things that are — how many
/// cards somebody still has to give, what they have been made to take, and where the card is right
/// now — is the whole of what anyone has to reason with, so all of it has to be on screen and none
/// of it may be anything more.
/// </summary>
public class CockroachPokerTableTests
{
    private static readonly Guid Alice = Guid.Parse("00000000-0000-0000-0000-000000000001");
    private static readonly Guid Bob = Guid.Parse("00000000-0000-0000-0000-000000000002");
    private static readonly Guid Carol = Guid.Parse("00000000-0000-0000-0000-000000000003");

    /// <summary>A Random that always takes the first option, so Alice always deals herself the lead.</summary>
    private sealed class FirstChoice : Random
    {
        public override int Next(int maxValue) => 0;
    }

    /// <summary>Twelve cards, all toads except the ones a test actually cares about.</summary>
    private static Creature[] Deck(params (int Index, Creature Face)[] named)
    {
        var faces = Enumerable.Repeat(Creature.Toad, 12).ToArray();
        foreach (var (index, face) in named)
        {
            faces[index] = face;
        }

        return faces;
    }

    /// <summary>
    /// Three seats and a deck written out card by card. Dealing goes one at a time from the leader,
    /// so Alice holds ids 0, 3, 6, 9, Bob holds 1, 4, 7, 10 and Carol holds 2, 5, 8, 11.
    /// </summary>
    private static CockroachPokerRoom Started(params (int Index, Creature Face)[] named)
    {
        IReadOnlyList<Card> deck = [.. Deck(named).Select((c, i) => new Card(i, c, (Colour)(i % 8)))];
        var room = new CockroachPokerRoom("TEST", _ => deck, new FirstChoice());
        foreach (var (id, name) in new[] { (Alice, "Alice"), (Bob, "Bob"), (Carol, "Carol") })
        {
            room.Join(id, name);
            room.PlayerConnected(id);
        }

        room.StartGame(Alice);
        return room;
    }

    /// <summary>Alice lies to Bob and he believes her, so he keeps the card and the lead with it.</summary>
    private static void AliceFools(CockroachPokerRoom room, int cardId)
    {
        room.Offer(Alice, cardId, Bob, Creature.Bat);
        room.Call(Bob, believed: true);
    }

    /// <summary>
    /// Bob, leading, lies about one of his own cards and Alice doubts him — a correct call sends
    /// the card back to whoever handed it over, so it lands in Bob's own pile and he leads again.
    /// The cheapest way to build a pile in front of one player.
    /// </summary>
    private static void BobKeeps(CockroachPokerRoom room, int cardId)
    {
        room.Offer(Bob, cardId, Alice, Creature.Bat);
        room.Call(Alice, believed: false);
    }

    private static IRenderedComponent<CockroachPokerTable> Render(
        BunitContext ctx, CockroachPokerRoom room, Guid viewer) =>
        ctx.Render<CockroachPokerTable>(p => p.Add(x => x.View, CockroachPokerView.Build(room, viewer)));

    private static IElement Seat(IRenderedComponent<CockroachPokerTable> table, string name) =>
        table.FindAll(".cpseat").Single(s => s.QuerySelector(".player-name")!.TextContent == name);

    /// <summary>
    /// The hand stack is always the last one in a seat; a holder's seat also carries the in-flight
    /// card, which is drawn first because that is where it sits on a real table.
    /// </summary>
    private static string HandCount(IElement seat) =>
        seat.QuerySelectorAll(".cpstack").Last().QuerySelector(".cpcount")!.TextContent;

    private static IElement Set(IElement seat, Creature creature) =>
        seat.QuerySelectorAll(".cpset").Single(s => s.ClassList.Contains(CockroachPokerCard.Tint(creature)));

    [Test]
    public async Task Everyone_in_the_game_gets_a_seat()
    {
        using var ctx = new BunitContext();

        await Assert.That(Render(ctx, Started(), Alice).FindAll(".cpseat")).Count().IsEqualTo(3);
    }

    [Test]
    public async Task A_watcher_who_was_never_dealt_in_gets_no_seat()
    {
        // A spectator has no cards, no pile and nothing to show; the roster below the stage is
        // where they exist.
        using var ctx = new BunitContext();
        var room = Started();
        room.Join(Guid.NewGuid(), "Dave");

        await Assert.That(Render(ctx, room, Alice).FindAll(".cpseat")).Count().IsEqualTo(3);
    }

    [Test]
    public async Task Every_seat_says_how_many_cards_are_still_in_that_hand()
    {
        // Countable across a real table, so countable here — for everyone, not just for yourself.
        using var ctx = new BunitContext();
        var room = Started();
        AliceFools(room, 0);

        var table = Render(ctx, room, Carol);
        await Assert.That(HandCount(Seat(table, "Alice"))).IsEqualTo("3");
        await Assert.That(HandCount(Seat(table, "Bob"))).IsEqualTo("4");
        await Assert.That(HandCount(Seat(table, "Carol"))).IsEqualTo("4");
    }

    [Test]
    public async Task A_pile_is_grouped_by_creature_and_counted_against_the_threshold()
    {
        using var ctx = new BunitContext();
        var room = Started((0, Creature.Rat), (1, Creature.Rat), (4, Creature.Rat));
        AliceFools(room, 0);
        BobKeeps(room, 1);
        BobKeeps(room, 4);
        BobKeeps(room, 7);      // a toad, so the pile now has two creatures in it

        var seat = Seat(Render(ctx, room, Alice), "Bob");
        await Assert.That(seat.QuerySelectorAll(".cpset")).Count().IsEqualTo(2);

        // Biggest first, because the front of the list is the threat.
        await Assert.That(string.Join(" ", seat.QuerySelectorAll(".cpset .cpsetcount").Select(c => c.TextContent)))
            .IsEqualTo("3/4 1/4");
        await Assert.That(Set(seat, Creature.Rat).QuerySelector(".cpsetcount")!.TextContent).IsEqualTo("3/4");
        await Assert.That(Set(seat, Creature.Toad).QuerySelector(".cpsetcount")!.TextContent).IsEqualTo("1/4");
    }

    [Test]
    public async Task The_column_the_card_just_landed_in_is_marked_and_nobody_elses_is()
    {
        // The last beat of the reveal. The strip turns the card over at the top of the screen and
        // the column it grew is marked down here, so the eye has somewhere to go — and it is a
        // column rather than a card because a pile is counts by the time it is drawn.
        using var ctx = new BunitContext();
        var room = Started((4, Creature.Rat));
        AliceFools(room, 0);    // a toad into Bob's pile, and the lead with it
        BobKeeps(room, 4);      // a rat, and Bob is the one who ends up taking it

        var table = Render(ctx, room, Alice);
        var bob = Seat(table, "Bob");

        await Assert.That(Set(bob, Creature.Rat).ClassList).Contains("landed");
        // The toad he took a moment earlier is not marked again: this is about the card that has
        // just this instant been turned over, not about everything he has ever been given.
        await Assert.That(Set(bob, Creature.Toad).ClassList).DoesNotContain("landed");
        await Assert.That(table.FindAll(".cpset.landed")).Count().IsEqualTo(1);
    }

    [Test]
    public async Task Nothing_is_marked_as_landed_before_the_first_card_turns_over()
    {
        using var ctx = new BunitContext();

        await Assert.That(Render(ctx, Started(), Alice).FindAll(".cpset.landed")).IsEmpty();
    }

    [Test]
    public async Task An_empty_pile_says_so_rather_than_drawing_a_frame()
    {
        using var ctx = new BunitContext();

        await Assert.That(Seat(Render(ctx, Started(), Alice), "Carol").TextContent).Contains("nothing yet");
    }

    [Test]
    public async Task One_short_of_the_set_turns_the_pile_and_the_seat_dangerous()
    {
        using var ctx = new BunitContext();
        var room = Started((0, Creature.Rat), (1, Creature.Rat), (4, Creature.Rat));
        AliceFools(room, 0);
        BobKeeps(room, 1);
        BobKeeps(room, 4);

        var seat = Seat(Render(ctx, room, Alice), "Bob");
        await Assert.That(Set(seat, Creature.Rat).ClassList).Contains("danger");
        await Assert.That(Set(seat, Creature.Rat).ClassList).DoesNotContain("dead");
        await Assert.That(seat.ClassList).Contains("danger");
    }

    [Test]
    public async Task Two_short_of_the_set_is_not_dangerous_yet()
    {
        using var ctx = new BunitContext();
        var room = Started((0, Creature.Rat), (1, Creature.Rat));
        AliceFools(room, 0);
        BobKeeps(room, 1);

        var seat = Seat(Render(ctx, room, Alice), "Bob");
        await Assert.That(Set(seat, Creature.Rat).ClassList).DoesNotContain("danger");
        await Assert.That(seat.ClassList).DoesNotContain("danger");
    }

    [Test]
    public async Task The_set_that_ended_the_game_is_shown_dead()
    {
        using var ctx = new BunitContext();
        var room = Started((0, Creature.Rat), (1, Creature.Rat), (4, Creature.Rat), (7, Creature.Rat));
        AliceFools(room, 0);
        BobKeeps(room, 1);
        BobKeeps(room, 4);
        BobKeeps(room, 7);

        await Assert.That(room.Phase).IsEqualTo(CockroachPokerPhase.GameOver);

        var seat = Seat(Render(ctx, room, Alice), "Bob");
        await Assert.That(Set(seat, Creature.Rat).QuerySelector(".cpsetcount")!.TextContent).IsEqualTo("4/4");
        await Assert.That(Set(seat, Creature.Rat).ClassList).Contains("dead");
        await Assert.That(Set(seat, Creature.Rat).ClassList).DoesNotContain("danger");
    }

    [Test]
    public async Task The_leader_is_marked()
    {
        using var ctx = new BunitContext();
        var table = Render(ctx, Started(), Alice);

        await Assert.That(Seat(table, "Alice").TextContent).Contains("leads");
        await Assert.That(Seat(table, "Alice").ClassList).Contains("leader");
        await Assert.That(Seat(table, "Bob").TextContent).DoesNotContain("leads");
    }

    [Test]
    public async Task Holding_the_card_beats_leading_the_round()
    {
        // Two different facts about two different seats, and mid-round they are never the same
        // seat: the lead is whose round it is, the card is what everybody is looking at.
        using var ctx = new BunitContext();
        var room = Started();
        room.Offer(Alice, 0, Bob, Creature.Bat);

        var table = Render(ctx, room, Carol);
        await Assert.That(Seat(table, "Bob").TextContent).Contains("has it");
        await Assert.That(Seat(table, "Bob").ClassList).Contains("holder");
        await Assert.That(Seat(table, "Alice").TextContent).Contains("leads");
    }

    [Test]
    public async Task The_card_in_flight_sits_in_the_holders_seat_and_nowhere_else()
    {
        using var ctx = new BunitContext();
        var room = Started();
        room.Offer(Alice, 0, Bob, Creature.Bat);

        var table = Render(ctx, room, Carol);
        var flight = Seat(table, "Bob").QuerySelectorAll(".cpstack")
            .Where(s => s.QuerySelector(".cpcount")!.TextContent == "in flight").ToList();

        await Assert.That(flight).Count().IsEqualTo(1);
        await Assert.That(flight[0].QuerySelectorAll(".cpcard.back")).Count().IsEqualTo(1);
        await Assert.That(Seat(table, "Alice").TextContent).DoesNotContain("in flight");
        await Assert.That(Seat(table, "Carol").TextContent).DoesNotContain("in flight");
    }

    [Test]
    public async Task The_card_in_flight_is_a_back_on_the_holders_own_screen_too()
    {
        // The one rule this component cannot bend. A holder who could read the card would simply
        // never call wrong, so the face is not on the table for anybody — the component that draws
        // a card face cannot even be reached from here.
        using var ctx = new BunitContext();
        var room = Started((0, Creature.Rat));
        room.Offer(Alice, 0, Bob, Creature.Bat);

        foreach (var viewer in new[] { Alice, Bob, Carol })
        {
            var seat = Seat(Render(ctx, room, viewer), "Bob");
            await Assert.That(seat.TextContent).DoesNotContain("Rat");
            await Assert.That(seat.TextContent).DoesNotContain("Bat");
        }
    }

    [Test]
    public async Task A_seat_that_has_already_held_the_card_says_so()
    {
        using var ctx = new BunitContext();
        var room = Started();
        room.Offer(Alice, 0, Bob, Creature.Bat);
        room.PassItOn(Bob, peek: true);
        room.HandOn(Bob, Carol, Creature.Fly);

        var table = Render(ctx, room, Alice);
        await Assert.That(Seat(table, "Bob").TextContent).Contains("seen it");
        await Assert.That(Seat(table, "Carol").TextContent).DoesNotContain("seen it");
    }

    [Test]
    public async Task A_sidelined_player_keeps_their_seat_and_their_cards()
    {
        // Benching means the table plays your cards, not that you are out. Hiding the seat would
        // make somebody's wifi look like a win.
        using var ctx = new BunitContext();
        var room = Started();
        room.PlayerDisconnected(Carol);
        room.BenchPlayer(Alice, Carol);

        var seat = Seat(Render(ctx, room, Alice), "Carol");
        await Assert.That(seat.TextContent).Contains("sitting out");
        await Assert.That(seat.ClassList).Contains("away");
        await Assert.That(HandCount(seat)).IsEqualTo("4");
        await Assert.That(seat.QuerySelector(".dot")!.ClassList).Contains("off");
    }

    [Test]
    public async Task A_player_with_nothing_left_to_lead_with_is_on_the_brink()
    {
        // Not a loss yet: it becomes one the moment any card lands there, whichever way it lands.
        using var ctx = new BunitContext();
        var room = Started((0, Creature.Rat), (1, Creature.Rat));
        AliceFools(room, 0);
        BobKeeps(room, 1);
        BobKeeps(room, 4);
        BobKeeps(room, 7);
        BobKeeps(room, 10);     // Bob's last card comes straight back to his own pile

        await Assert.That(room.Phase).IsEqualTo(CockroachPokerPhase.GameOver);

        var seat = Seat(Render(ctx, room, Alice), "Bob");
        await Assert.That(HandCount(seat)).IsEqualTo("0");
        await Assert.That(seat.ClassList).Contains("brink");
    }

    [Test]
    public async Task Your_own_seat_is_marked_as_yours()
    {
        using var ctx = new BunitContext();
        var room = Started();

        await Assert.That(Seat(Render(ctx, room, Carol), "Carol").ClassList).Contains("me");
        await Assert.That(Seat(Render(ctx, room, Carol), "Carol").TextContent).Contains("you");
        await Assert.That(Seat(Render(ctx, room, Carol), "Bob").ClassList).DoesNotContain("me");
    }

    [Test]
    public async Task An_away_player_is_shown_away()
    {
        using var ctx = new BunitContext();
        var room = Started();
        room.PlayerDisconnected(Carol);

        var seat = Seat(Render(ctx, room, Alice), "Carol");
        await Assert.That(seat.ClassList).Contains("away");
        await Assert.That(seat.QuerySelector(".dot")!.ClassList).Contains("off");
    }

    [Test]
    public async Task Nobody_elses_hand_is_ever_drawn_as_anything_but_backs()
    {
        // The counterpart to the pile assertions: everything face up on this table is either a
        // card back or a card that is genuinely face up in front of somebody.
        using var ctx = new BunitContext();
        var room = Started((1, Creature.Scorpion), (4, Creature.Scorpion));

        var table = Render(ctx, room, Alice);
        await Assert.That(table.Markup).DoesNotContain("Scorpion");
        foreach (var card in Seat(table, "Bob").QuerySelectorAll(".cpcard"))
        {
            await Assert.That(card.ClassList).Contains("back");
        }
    }
}
