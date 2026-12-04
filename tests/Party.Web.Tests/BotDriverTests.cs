using Microsoft.Extensions.Time.Testing;
using Party.Core;
using Party.Flip7;
using Party.Web.Services;

namespace Party.Web.Tests;

/// <summary>
/// The driver plays a Flip 7 room's bots one move at a time, a beat apart. Driven by a fake clock,
/// so each test decides exactly when that beat has passed.
/// </summary>
public class BotDriverTests
{
    private static readonly Guid Alice = Guid.Parse("00000000-0000-0000-0000-000000000001");
    private static readonly TimeSpan Beat = TimeSpan.FromSeconds(1);

    /// <summary>
    /// Alice hosts with two bots on a stacked deck (5, 1, 2, then zeroes). Started through the
    /// handle, so the driver hears about it — the first bot is up.
    /// </summary>
    private static (RoomHandle<Flip7Room> Handle, FakeTimeProvider Clock, Guid First, Guid Second) Started()
    {
        var deck = new List<Card> { new NumberCard(5), new NumberCard(1), new NumberCard(2) };
        deck.AddRange(Enumerable.Repeat(new NumberCard(0), 100));
        var handle = new RoomHandle<Flip7Room>("TEST", GameType.Flip7, new Flip7Room("TEST", _ => deck, new Random(42)));
        var clock = new FakeTimeProvider();
        _ = new BotDriver(handle, clock, Beat);

        Guid first = default, second = default;
        handle.Mutate(r =>
        {
            r.Join(Alice, "Alice");
            r.PlayerConnected(Alice);
            first = r.AddBot(Alice, BotLevel.Balanced);
            second = r.AddBot(Alice, BotLevel.Balanced);
            r.StartGame(Alice);
        });

        return (handle, clock, first, second);
    }

    private static Guid? Current(RoomHandle<Flip7Room> handle) => handle.Read(r => r.Round?.CurrentPlayerId);

    /// <summary>The move runs as a continuation of the fake timer; give it a moment to land.</summary>
    private static async Task<bool> Eventually(Func<bool> condition)
    {
        for (var i = 0; i < 100 && !condition(); i++)
        {
            await Task.Delay(10);
        }

        return condition();
    }

    [Test]
    public async Task A_bot_moves_only_once_the_beat_has_passed()
    {
        var (handle, clock, first, second) = Started();

        clock.Advance(Beat - TimeSpan.FromMilliseconds(1));
        await Task.Delay(50);
        await Assert.That(Current(handle)).IsEqualTo(first);

        clock.Advance(TimeSpan.FromMilliseconds(1));
        await Assert.That(await Eventually(() => Current(handle) == second)).IsTrue();
    }

    [Test]
    public async Task Bots_play_one_beat_apart_and_stop_when_a_person_is_up()
    {
        var (handle, clock, _, second) = Started();

        clock.Advance(Beat);
        await Assert.That(await Eventually(() => Current(handle) == second)).IsTrue();

        clock.Advance(Beat);
        await Assert.That(await Eventually(() => Current(handle) == Alice)).IsTrue();

        clock.Advance(Beat * 5);   // nothing left for the bots to do
        await Task.Delay(50);
        await Assert.That(Current(handle)).IsEqualTo(Alice);
        await Assert.That(handle.Read(r => r.WaitingOnBot)).IsFalse();
    }

    [Test]
    public async Task A_closed_room_plays_no_more()
    {
        var (handle, clock, first, _) = Started();

        handle.Close();
        clock.Advance(Beat * 3);
        await Task.Delay(50);

        await Assert.That(Current(handle)).IsEqualTo(first);
    }

    [Test]
    public async Task A_room_switched_to_another_game_plays_no_more()
    {
        var (handle, clock, first, _) = Started();

        handle.MarkSuperseded();
        clock.Advance(Beat * 3);
        await Task.Delay(50);

        await Assert.That(Current(handle)).IsEqualTo(first);
    }

    [Test]
    public async Task Bots_wait_while_nobody_is_connected_and_pick_up_on_return()
    {
        var (handle, clock, first, second) = Started();
        handle.Mutate(r => r.PlayerDisconnected(Alice));

        clock.Advance(Beat * 3);
        await Task.Delay(50);
        await Assert.That(Current(handle)).IsEqualTo(first);

        handle.Mutate(r => r.PlayerConnected(Alice));
        clock.Advance(Beat);
        await Assert.That(await Eventually(() => Current(handle) == second)).IsTrue();
    }
}
