using static Party.CockroachPoker.Tests.TestGame;

namespace Party.CockroachPoker.Tests;

/// <summary>
/// Every move made at the wrong moment, or by the wrong person, and the exact sentence it gets back.
/// </summary>
/// <remarks>
/// The phase guard is first in every single action, and that ordering is the point of half this
/// file. A player whose client is a beat behind — the round resolved while they were reaching for
/// a button, somebody else called first — is not a cheat and must not be told they are; they are
/// told the move isn't available, which is true and is all they need. Only once the moment is
/// right does the room start asking who is speaking, and only then can it answer "not your turn"
/// or "that card isn't with you".
/// <para>
/// The messages are asserted in full rather than by substring. They are the entire error UI this
/// game has, they are read by people mid-bluff, and a test that accepts any sentence containing
/// "turn" will happily accept a worse one.
/// </para>
/// <para>
/// Nothing here should ever be caught by a client that is behaving: these are the answers to a
/// stale click, a raced double-tap, a spectator poking at the DOM, and a request with a made-up
/// id. Which is exactly why they are worth pinning — none of them is on a path anybody walks by
/// hand.
/// </para>
/// </remarks>
public class IllegalTransitionTests
{
    private const string WrongPhase = "That move isn't available right now.";
    private const string NotYourTurn = "It's not your turn to give a card.";
    private const string NotYourCard = "That card isn't with you.";
    private const string NotInTheRoom = "You're not in this room.";
    private const string NotTheHost = "Only the host (Alice) can do that.";

    /// <summary>Somebody who never joined at all — a stale browser tab, or a made-up id.</summary>
    private static readonly Guid Stranger = Guid.Parse("00000000-0000-0000-0000-0000000000ff");

    // ---- the phase matrix ----

    [Test]
    [Arguments(CockroachPokerPhase.Offering)]
    [Arguments(CockroachPokerPhase.Responding)]
    [Arguments(CockroachPokerPhase.Passing)]
    [Arguments(CockroachPokerPhase.GameOver)]
    public async Task Starting_a_game_that_has_already_been_dealt_is_refused(CockroachPokerPhase phase)
    {
        var room = RoomIn(phase);
        var error = ExpectRuleError(() => room.StartGame(Alice));

        // Including at game over, where the way back is PlayAgain and the lobby, not a second deal
        // on top of the finished one.
        await Assert.That(error.Message).IsEqualTo(WrongPhase);
    }

    [Test]
    [Arguments(CockroachPokerPhase.Offering)]
    [Arguments(CockroachPokerPhase.Responding)]
    [Arguments(CockroachPokerPhase.Passing)]
    [Arguments(CockroachPokerPhase.GameOver)]
    public async Task Moving_the_decision_clock_once_the_cards_are_out_is_refused(CockroachPokerPhase phase)
    {
        var room = RoomIn(phase);
        var error = ExpectRuleError(() => room.SetDecisionTimer(Alice, 30));

        await Assert.That(error.Message).IsEqualTo(WrongPhase);
        await Assert.That(room.DecisionTimerSeconds).IsEqualTo(0);
    }

    [Test]
    [Arguments(CockroachPokerPhase.Lobby)]
    [Arguments(CockroachPokerPhase.Responding)]
    [Arguments(CockroachPokerPhase.Passing)]
    [Arguments(CockroachPokerPhase.GameOver)]
    public async Task Offering_a_card_when_no_offer_is_wanted_is_refused(CockroachPokerPhase phase)
    {
        var room = RoomIn(phase);
        var error = ExpectRuleError(() => room.Offer(Alice, 0, Bob, Rat));

        // Responding and Passing are the interesting rows: a card is already in the air, and a
        // second one would be a second round running inside the first.
        await Assert.That(error.Message).IsEqualTo(WrongPhase);
    }

    [Test]
    [Arguments(CockroachPokerPhase.Lobby)]
    [Arguments(CockroachPokerPhase.Offering)]
    [Arguments(CockroachPokerPhase.Passing)]
    [Arguments(CockroachPokerPhase.GameOver)]
    public async Task Calling_when_there_is_nothing_to_call_is_refused(CockroachPokerPhase phase)
    {
        var room = RoomIn(phase);
        var error = ExpectRuleError(() => room.Call(Bob, believed: true));

        // Offering is "before anybody has offered anything"; Passing is the holder trying to take
        // their commitment back once they have seen the card, which is the whole game.
        await Assert.That(error.Message).IsEqualTo(WrongPhase);
    }

    [Test]
    [Arguments(CockroachPokerPhase.Lobby)]
    [Arguments(CockroachPokerPhase.Offering)]
    [Arguments(CockroachPokerPhase.Passing)]
    [Arguments(CockroachPokerPhase.GameOver)]
    public async Task Committing_to_a_pass_when_nothing_is_in_front_of_you_is_refused(CockroachPokerPhase phase)
    {
        var room = RoomIn(phase);
        var error = ExpectRuleError(() => room.PassItOn(Bob, peek: true));

        await Assert.That(error.Message).IsEqualTo(WrongPhase);
    }

    [Test]
    [Arguments(CockroachPokerPhase.Lobby)]
    [Arguments(CockroachPokerPhase.Offering)]
    [Arguments(CockroachPokerPhase.Responding)]
    [Arguments(CockroachPokerPhase.GameOver)]
    public async Task Handing_a_card_on_without_having_committed_to_it_is_refused(CockroachPokerPhase phase)
    {
        var room = RoomIn(phase);
        var error = ExpectRuleError(() => room.HandOn(Bob, Carol, Rat));

        // Responding is the row that matters: the holder is looking at the card face down and has
        // not yet said whether they are calling it. Passing has to be bought first.
        await Assert.That(error.Message).IsEqualTo(WrongPhase);
    }

    [Test]
    [Arguments(CockroachPokerPhase.Lobby)]
    [Arguments(CockroachPokerPhase.Offering)]
    [Arguments(CockroachPokerPhase.Responding)]
    [Arguments(CockroachPokerPhase.Passing)]
    public async Task Playing_again_before_anybody_has_lost_is_refused(CockroachPokerPhase phase)
    {
        var room = RoomIn(phase);
        var error = ExpectRuleError(() => room.PlayAgain(Alice));

        // The host cannot wipe a game in progress, which is the same rule as everywhere else in
        // the app: a reset is a thing you do to a finished game.
        await Assert.That(error.Message).IsEqualTo(WrongPhase);
    }

    // ---- the phase is asked about first ----

    [Test]
    public async Task The_phase_is_settled_before_the_room_asks_who_is_speaking()
    {
        // A stranger in the lobby gets told the game hasn't started, not that they are a stranger,
        // because the room never gets as far as looking them up.
        var lobby = Lobby3();
        await Assert.That(ExpectRuleError(() => lobby.Offer(Stranger, 0, Bob, Rat)).Message).IsEqualTo(WrongPhase);

        // And the mirror image: mid-game a stranger's host power fails on the phase too.
        var offering = RoomIn(CockroachPokerPhase.Offering);
        await Assert.That(ExpectRuleError(() => offering.StartGame(Stranger)).Message).IsEqualTo(WrongPhase);
    }

    [Test]
    public async Task The_phase_is_settled_before_the_room_goes_looking_for_the_card()
    {
        var room = RoomIn(CockroachPokerPhase.Responding);
        var error = ExpectRuleError(() => room.Offer(Alice, 9999, Bob, Rat));

        // Not "that card isn't in your hand": the offer was never going to be considered, and
        // saying which of two things is wrong with it would be answering a question nobody asked.
        await Assert.That(error.Message).IsEqualTo(WrongPhase);
    }

    // ---- a beat behind ----

    [Test]
    public async Task The_previous_leader_cannot_offer_once_the_lead_has_moved()
    {
        var room = Started3([Rat, Bat], [Bat], [Fly]);
        room.Offer(Alice, room.CardOf(Alice, Rat), Bob, Rat);
        room.Call(Bob, believed: false);   // wrong about a truthful claim, so Bob takes it and leads

        var error = ExpectRuleError(() => room.Offer(Alice, room.CardOf(Alice, Bat), Carol, Bat));

        await Assert.That(room.LeaderId).IsEqualTo(Bob);
        await Assert.That(error.Message).IsEqualTo(NotYourTurn);
    }

    [Test]
    public async Task A_second_call_on_a_round_that_has_already_resolved_is_refused()
    {
        var room = Started3([Rat], [Bat], [Fly]);
        room.Offer(Alice, room.CardOf(Alice, Rat), Bob, Rat);
        room.Call(Bob, believed: true);
        var resolution = room.LastResolution;

        // The double-tap. The round is over, the phase has moved on, and the second click must not
        // be able to resolve the same card twice.
        var error = ExpectRuleError(() => room.Call(Bob, believed: false));

        await Assert.That(error.Message).IsEqualTo(WrongPhase);
        await Assert.That(room.LastResolution).IsEqualTo(resolution);
        await Assert.That(room.Piled(Alice, Rat)).IsEqualTo(1);
    }

    // ---- people who are not in the game ----

    [Test]
    public async Task A_spectator_who_missed_the_deal_cannot_offer_a_card()
    {
        var room = Watched(RoomIn(CockroachPokerPhase.Offering));
        var error = ExpectRuleError(() => room.Offer(Dave, 0, Bob, Rat));

        // Nothing checks for spectators anywhere in this game: Order is the authority, and someone
        // who was never in it can never be the leader, so the turn check catches them for free.
        await Assert.That(error.Message).IsEqualTo(NotYourTurn);
    }

    [Test]
    public async Task A_spectator_cannot_touch_the_card_in_flight()
    {
        var responding = Watched(RoomIn(CockroachPokerPhase.Responding));
        await Assert.That(ExpectRuleError(() => responding.Call(Dave, believed: true)).Message).IsEqualTo(NotYourCard);
        await Assert.That(ExpectRuleError(() => responding.PassItOn(Dave, peek: true)).Message).IsEqualTo(NotYourCard);

        var passing = Watched(RoomIn(CockroachPokerPhase.Passing));
        await Assert.That(ExpectRuleError(() => passing.HandOn(Dave, Carol, Rat)).Message).IsEqualTo(NotYourCard);
    }

    [Test]
    public async Task A_spectator_cannot_deal_the_next_game_over_the_host_s_head()
    {
        var room = Watched(RoomIn(CockroachPokerPhase.GameOver));
        var error = ExpectRuleError(() => room.PlayAgain(Dave));

        // Watching is not a host power, and the host is here to use it.
        await Assert.That(error.Message).IsEqualTo(NotTheHost);
        await Assert.That(room.Phase).IsEqualTo(CockroachPokerPhase.GameOver);
    }

    [Test]
    public async Task A_stranger_gets_the_same_answers_the_table_would()
    {
        var offering = RoomIn(CockroachPokerPhase.Offering);
        await Assert.That(ExpectRuleError(() => offering.Offer(Stranger, 0, Bob, Rat)).Message).IsEqualTo(NotYourTurn);

        var responding = RoomIn(CockroachPokerPhase.Responding);
        await Assert.That(ExpectRuleError(() => responding.Call(Stranger, believed: true)).Message).IsEqualTo(NotYourCard);
        await Assert.That(ExpectRuleError(() => responding.PassItOn(Stranger, peek: false)).Message).IsEqualTo(NotYourCard);

        var passing = RoomIn(CockroachPokerPhase.Passing);
        await Assert.That(ExpectRuleError(() => passing.HandOn(Stranger, Carol, Rat)).Message).IsEqualTo(NotYourCard);
    }

    [Test]
    public async Task A_stranger_cannot_reach_a_host_power_at_all()
    {
        var lobby = Lobby3();
        await Assert.That(ExpectRuleError(() => lobby.StartGame(Stranger)).Message).IsEqualTo(NotInTheRoom);
        await Assert.That(ExpectRuleError(() => lobby.SetDecisionTimer(Stranger, 30)).Message).IsEqualTo(NotInTheRoom);

        // Host powers open up to anybody in the room when the host is away — but "anybody" has
        // always meant anybody at the table, and this one is not at it.
        var over = RoomIn(CockroachPokerPhase.GameOver);
        await Assert.That(ExpectRuleError(() => over.PlayAgain(Stranger)).Message).IsEqualTo(NotInTheRoom);
    }

    // ---- the clock, which is the exception ----

    [Test]
    public async Task A_clock_that_fires_at_the_wrong_moment_is_ignored_rather_than_refused()
    {
        // The one public member that does not throw. A timeout report is a client racing a
        // decision that has already been made, so the right answer is to do nothing quietly —
        // there is nobody to show an error to and nothing they could have done differently.
        var lobby = Lobby3();
        lobby.DecisionTimeUp(Alice, DateTimeOffset.UtcNow);
        await Assert.That(lobby.Phase).IsEqualTo(CockroachPokerPhase.Lobby);

        var room = RoomIn(CockroachPokerPhase.Responding);
        var before = room.Narrations().Length;
        room.DecisionTimeUp(Bob, DateTimeOffset.UtcNow);
        room.DecisionTimeUp(Alice, DateTimeOffset.UtcNow);

        await Assert.That(room.Phase).IsEqualTo(CockroachPokerPhase.Responding);
        await Assert.That(room.Narrations().Length).IsEqualTo(before);

        var over = RoomIn(CockroachPokerPhase.GameOver);
        over.DecisionTimeUp(Bob, DateTimeOffset.UtcNow);
        await Assert.That(over.Phase).IsEqualTo(CockroachPokerPhase.GameOver);
    }

    // ---- and none of it lands ----

    [Test]
    public async Task A_refused_move_leaves_no_mark_on_the_round_at_all()
    {
        var room = RoomIn(CockroachPokerPhase.Responding);
        var narrations = room.Narrations().Length;
        var hands = room.Order.Sum(room.HandCount);

        ExpectRuleError(() => room.Offer(Alice, 0, Carol, Fly));
        ExpectRuleError(() => room.HandOn(Bob, Carol, Fly));
        ExpectRuleError(() => room.StartGame(Alice));
        ExpectRuleError(() => room.PlayAgain(Alice));
        ExpectRuleError(() => room.SetDecisionTimer(Alice, 60));
        ExpectRuleError(() => room.Call(Carol, believed: true));

        // Same round, same holder, same claim, same hands, and not a word said about any of it.
        var pass = room.Pass!;
        await Assert.That(room.Phase).IsEqualTo(CockroachPokerPhase.Responding);
        await Assert.That(pass.HolderId).IsEqualTo(Bob);
        await Assert.That(pass.Claim).IsEqualTo(Rat);
        await Assert.That(room.Order.Sum(room.HandCount)).IsEqualTo(hands);
        await Assert.That(room.Narrations().Length).IsEqualTo(narrations);
        await Assert.That(room.PeekOf(Bob)).IsNull();
    }

    // ---- helpers ----

    /// <summary>A room sitting in each of the five phases, built out of nothing but legal moves.</summary>
    private static CockroachPokerRoom RoomIn(CockroachPokerPhase phase)
    {
        if (phase is CockroachPokerPhase.Lobby)
        {
            return Lobby3();
        }

        if (phase is CockroachPokerPhase.GameOver)
        {
            var finished = Started3([Rat], [Rat, Rat, Rat], [Toad]);
            finished.Land(Alice, Bob, Rat);
            finished.Land(Bob, Bob, Rat);
            finished.Land(Bob, Bob, Rat);
            finished.Land(Bob, Bob, Rat);
            return finished;
        }

        var room = Started3([Rat, Bat], [Bat], [Fly]);
        if (phase is CockroachPokerPhase.Offering)
        {
            return room;
        }

        room.Offer(Alice, room.CardOf(Alice, Rat), Bob, Rat);
        if (phase is CockroachPokerPhase.Passing)
        {
            room.PassItOn(Bob, peek: true);
        }

        return room;
    }

    /// <summary>Adds Dave, who arrived after the deal and so is watching rather than playing.</summary>
    private static CockroachPokerRoom Watched(CockroachPokerRoom room)
    {
        room.Join(Dave, "Dave");
        room.PlayerConnected(Dave);
        return room;
    }
}
