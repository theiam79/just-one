using static Party.CockroachPoker.Tests.TestGame;

namespace Party.CockroachPoker.Tests;

/// <summary>
/// The decision clock: off unless the lobby turns it on, and then only ever running on somebody
/// who is actually sitting there thinking.
/// </summary>
/// <remarks>
/// A deadline is armed for the person being waited on and for nobody else, which is what makes
/// <c>DecisionTimeUp</c> safe to expose at all: it is self-checking and idempotent, so a client
/// racing a decision that has already been made, reporting somebody else's clock, or jumping the
/// gun by a second, changes nothing. Every one of those is a real thing a browser tab does.
/// <para>
/// The subtle case is the one that is not about time at all. Every connection change pumps the
/// room, and an arm-on-every-pump would hand the player on the clock a fresh full-length deadline
/// each time anybody else's wifi hiccuped — a way to stall the table forever without touching a
/// button. So a decision is armed once. The single exception is a room that froze with nobody in
/// it: the freeze clears the deadline, so there is nothing left standing to protect.
/// </para>
/// </remarks>
public class DecisionTimerTests
{
    /// <summary>A started three-player game with the clock set before the deal, as the lobby must.</summary>
    /// <remarks>
    /// Built the long way round rather than through <c>StartedWith</c>, because the timer is a
    /// lobby setting and there is no lobby left once a game has started. The first scripted value
    /// is the leader draw; budget from there.
    /// </remarks>
    private static CockroachPokerRoom Timed(int seconds, TestClock clock, Random? rng = null)
    {
        var room = Room(Deal([Rat, Bat, Fly], [], []), 3, rng ?? new Scripted(), clock.Read);
        room.SetDecisionTimer(Alice, seconds);
        room.StartGame(Alice);
        return room;
    }

    private static string RangeMessage =>
        $"Pick a decision timer between {CockroachPokerRoom.MinDecisionSeconds} and "
        + $"{CockroachPokerRoom.MaxDecisionSeconds} seconds, or 0 for none.";

    [Test]
    public async Task Off_unless_somebody_asks_for_it()
    {
        var lobby = Lobby3();
        await Assert.That(lobby.DecisionTimerSeconds).IsEqualTo(0);

        var room = Started3([Rat], [], []);
        await Assert.That(room.DecisionTimerSeconds).IsEqualTo(0);
        await Assert.That(room.DecisionDeadline).IsNull();
    }

    [Test]
    public async Task Only_the_host_can_set_it_and_only_in_the_lobby()
    {
        var room = Lobby3();

        var notHost = ExpectRuleError(() => room.SetDecisionTimer(Bob, 30));
        await Assert.That(notHost.Message).IsEqualTo("Only the host (Alice) can do that.");

        room.SetDecisionTimer(Alice, 30);
        room.StartGame(Alice);

        // It cannot change under a chain already in progress.
        var late = ExpectRuleError(() => room.SetDecisionTimer(Alice, 45));
        await Assert.That(late.Message).IsEqualTo("That move isn't available right now.");
        await Assert.That(room.DecisionTimerSeconds).IsEqualTo(30);
    }

    [Test]
    public async Task It_takes_off_or_a_time_in_range_and_nothing_else()
    {
        var room = Lobby3();

        room.SetDecisionTimer(Alice, 0);
        await Assert.That(room.DecisionTimerSeconds).IsEqualTo(0);
        room.SetDecisionTimer(Alice, CockroachPokerRoom.MinDecisionSeconds);
        room.SetDecisionTimer(Alice, CockroachPokerRoom.MaxDecisionSeconds);

        var tooShort = ExpectRuleError(() => room.SetDecisionTimer(Alice, CockroachPokerRoom.MinDecisionSeconds - 1));
        await Assert.That(tooShort.Message).IsEqualTo(RangeMessage);
        var tooLong = ExpectRuleError(() => room.SetDecisionTimer(Alice, CockroachPokerRoom.MaxDecisionSeconds + 1));
        await Assert.That(tooLong.Message).IsEqualTo(RangeMessage);

        // A refusal leaves the setting where it was rather than half-applying it.
        await Assert.That(room.DecisionTimerSeconds).IsEqualTo(CockroachPokerRoom.MaxDecisionSeconds);
    }

    [Test]
    public async Task The_person_being_waited_on_gets_the_clock()
    {
        var clock = new TestClock();
        var room = Timed(30, clock);

        await Assert.That(room.WaitingOn).IsEqualTo(Alice);
        await Assert.That(room.DecisionDeadline).IsEqualTo(clock.Now.AddSeconds(30));
    }

    [Test]
    public async Task No_timer_means_no_deadline()
    {
        var room = Timed(0, new TestClock());

        await Assert.That(room.DecisionDeadline).IsNull();
    }

    [Test]
    public async Task Running_out_of_time_plays_the_holders_call_and_labels_it_as_such()
    {
        // 0 is the leader draw; 1 is the coin the auto-call is decided on.
        var clock = new TestClock();
        var room = Timed(30, clock, new Scripted(0, 1));
        room.Offer(Alice, room.CardOf(Alice, Rat), Bob, Rat);
        var deadline = room.DecisionDeadline!.Value;
        await Assert.That(deadline).IsEqualTo(clock.Now.AddSeconds(30));

        clock.Advance(TimeSpan.FromSeconds(30));
        room.DecisionTimeUp(Bob, deadline);

        // He doubted a truthful claim, which is a wrong call however it was arrived at.
        await Assert.That(room.LastResolution!.CallerId).IsEqualTo(Bob);
        await Assert.That(room.LastResolution.Believed).IsFalse();
        await Assert.That(room.Piled(Bob, Rat)).IsEqualTo(1);
        await Assert.That(room.LeaderId).IsEqualTo(Bob);
        await Assert.That(room.Logged(
            CockroachPokerLogKind.Away,
            "Bob is out of time — calls Alice a liar. (out of time)")).IsTrue();

        // An idle player who is here and one who has gone are different facts about the table,
        // which is why this is not the "(away)" label — but the clock starts again either way.
        await Assert.That(room.DecisionDeadline).IsEqualTo(clock.Now.AddSeconds(30));
    }

    [Test]
    public async Task An_early_fire_does_nothing()
    {
        var clock = new TestClock();
        var room = Timed(30, clock);
        var deadline = room.DecisionDeadline!.Value;

        // A client jumping the gun must not cut a decision short.
        room.DecisionTimeUp(Alice, deadline);

        await Assert.That(room.Phase).IsEqualTo(CockroachPokerPhase.Offering);
        await Assert.That(room.WaitingOn).IsEqualTo(Alice);
        await Assert.That(room.DecisionDeadline).IsEqualTo(deadline);
    }

    [Test]
    public async Task A_deadline_the_room_has_already_moved_past_does_nothing()
    {
        var clock = new TestClock();
        var room = Timed(30, clock);
        var stale = room.DecisionDeadline!.Value;

        room.Offer(Alice, room.CardOf(Alice, Rat), Bob, Rat);
        var bobs = room.DecisionDeadline!.Value;
        clock.Advance(TimeSpan.FromSeconds(31));
        room.DecisionTimeUp(Alice, stale);   // Alice is not on the clock any more

        await Assert.That(room.Phase).IsEqualTo(CockroachPokerPhase.Responding);
        await Assert.That(room.WaitingOn).IsEqualTo(Bob);
        await Assert.That(room.DecisionDeadline).IsEqualTo(bobs);
        await Assert.That(room.LastResolution).IsNull();
    }

    [Test]
    public async Task A_fire_on_somebody_elses_behalf_does_nothing()
    {
        var clock = new TestClock();
        var room = Timed(30, clock);
        var deadline = room.DecisionDeadline!.Value;

        clock.Advance(TimeSpan.FromSeconds(31));
        room.DecisionTimeUp(Bob, deadline);   // Bob has no clock; only the leader does

        await Assert.That(room.Phase).IsEqualTo(CockroachPokerPhase.Offering);
        await Assert.That(room.WaitingOn).IsEqualTo(Alice);
        await Assert.That(room.DecisionDeadline).IsEqualTo(deadline);
    }

    [Test]
    public async Task A_fire_with_a_deadline_the_room_never_set_does_nothing()
    {
        var clock = new TestClock();
        var room = Timed(30, clock);

        clock.Advance(TimeSpan.FromSeconds(31));
        room.DecisionTimeUp(Alice, clock.Now);   // a time of the caller's own invention

        await Assert.That(room.Phase).IsEqualTo(CockroachPokerPhase.Offering);
        await Assert.That(room.WaitingOn).IsEqualTo(Alice);
    }

    [Test]
    public async Task A_timeout_reported_when_nobody_is_being_waited_for_does_nothing()
    {
        var lobby = Lobby3();
        lobby.DecisionTimeUp(Alice, new DateTimeOffset(2026, 1, 1, 12, 0, 0, TimeSpan.Zero));

        await Assert.That(lobby.Phase).IsEqualTo(CockroachPokerPhase.Lobby);
        await Assert.That(lobby.Order).IsEmpty();
    }

    [Test]
    public async Task A_deadline_only_ever_belongs_to_somebody_who_is_actually_here()
    {
        // Two of the three have gone, so the room stands in for them the moment it is their turn
        // and never pauses on them. Whenever there is a clock at all it is Alice's, which is what
        // lets the person on the clock be the one who reports it running out.
        var clock = new TestClock();
        var room = Timed(30, clock);
        room.PlayerDisconnected(Bob);
        room.PlayerDisconnected(Carol);

        var moves = 0;
        while (room.Phase is not CockroachPokerPhase.GameOver && moves++ < 300)
        {
            await Assert.That(room.WaitingOn).IsEqualTo(Alice);
            await Assert.That(room.DecisionDeadline).IsEqualTo(clock.Now.AddSeconds(30));
            if (room.Phase is CockroachPokerPhase.Offering)
            {
                room.Offer(Alice, room.HandOf(Alice)[0].Id, Bob, Roach);
            }
            else
            {
                room.Call(Alice, believed: true);
            }
        }

        await Assert.That(room.Phase).IsEqualTo(CockroachPokerPhase.GameOver);
        await Assert.That(room.DecisionDeadline).IsNull();
    }

    [Test]
    public async Task A_bystander_reconnecting_does_not_restart_the_clock()
    {
        // Otherwise closing and reopening a tab in the corner would be a way to give the person
        // thinking an unlimited amount of time to think.
        var clock = new TestClock();
        var room = Timed(30, clock);
        var deadline = room.DecisionDeadline!.Value;

        room.PlayerDisconnected(Carol);
        await Assert.That(room.DecisionDeadline).IsEqualTo(deadline);

        clock.Advance(TimeSpan.FromSeconds(20));
        room.PlayerConnected(Carol);

        await Assert.That(room.DecisionDeadline).IsEqualTo(deadline);
    }

    [Test]
    public async Task A_room_that_froze_with_nobody_in_it_gets_a_fresh_clock_when_somebody_returns()
    {
        // The one re-arm that is right. The freeze cleared the deadline, so there is nothing
        // standing that a fresh one could shorten — and coming back to a clock that expired while
        // the room was empty would be a timeout nobody could have answered.
        var clock = new TestClock();
        var room = Timed(30, clock);

        room.PlayerDisconnected(Bob);
        room.PlayerDisconnected(Carol);
        room.PlayerDisconnected(Alice);
        await Assert.That(room.DecisionDeadline).IsNull();

        clock.Advance(TimeSpan.FromMinutes(5));
        room.PlayerConnected(Alice);

        await Assert.That(room.WaitingOn).IsEqualTo(Alice);
        await Assert.That(room.DecisionDeadline).IsEqualTo(clock.Now.AddSeconds(30));
    }

    [Test]
    public async Task Every_transition_hands_the_clock_to_the_next_person()
    {
        var clock = new TestClock();
        var room = Timed(30, clock);
        var opening = room.DecisionDeadline!.Value;

        clock.Advance(TimeSpan.FromSeconds(10));
        room.Offer(Alice, room.CardOf(Alice, Rat), Bob, Rat);
        await Assert.That(room.DecisionDeadline).IsEqualTo(clock.Now.AddSeconds(30));
        await Assert.That(room.DecisionDeadline).IsNotEqualTo(opening);

        clock.Advance(TimeSpan.FromSeconds(10));
        room.PassItOn(Bob, peek: true);
        await Assert.That(room.DecisionDeadline).IsEqualTo(clock.Now.AddSeconds(30));

        clock.Advance(TimeSpan.FromSeconds(10));
        room.HandOn(Bob, Carol, Bat);
        await Assert.That(room.DecisionDeadline).IsEqualTo(clock.Now.AddSeconds(30));

        clock.Advance(TimeSpan.FromSeconds(10));
        room.Call(Carol, believed: true);
        await Assert.That(room.LeaderId).IsEqualTo(Carol);
        await Assert.That(room.DecisionDeadline).IsEqualTo(clock.Now.AddSeconds(30));
    }
}
