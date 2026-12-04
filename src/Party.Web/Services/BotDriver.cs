using Party.Core;
using Party.Flip7;

namespace Party.Web.Services;

/// <summary>
/// Plays a Flip 7 room's bots, one move at a time, a beat apart so the table can follow along.
/// </summary>
/// <remarks>
/// The room never plays a bot by itself: its pump stops on a bot's decision just as it does on a
/// person's. The driver watches the room's change event — raised outside the lock, and only ever
/// used here to schedule — and when a bot is owed a move, plays it after <see cref="MoveDelay"/>.
/// That move changes the room, which raises the event again, which schedules the next. At most one
/// move is ever pending, and a move that finds nothing to do is a no-op, so a stray wake-up is
/// harmless. It stops for good once the room closes or is switched to another game.
/// </remarks>
public sealed class BotDriver
{
    /// <summary>The pause before each bot move: long enough to see the card land.</summary>
    public static readonly TimeSpan DefaultMoveDelay = TimeSpan.FromSeconds(1);

    private readonly RoomHandle<Flip7Room> _handle;
    private readonly TimeProvider _time;
    private int _scheduled;
    private volatile bool _stopped;

    public BotDriver(RoomHandle<Flip7Room> handle, TimeProvider time, TimeSpan? moveDelay = null)
    {
        _handle = handle;
        _time = time;
        MoveDelay = moveDelay ?? DefaultMoveDelay;
        handle.Changed += Wake;
        handle.Superseded += Stop;
    }

    public TimeSpan MoveDelay { get; }

    private void Stop()
    {
        _stopped = true;
        _handle.Changed -= Wake;
        _handle.Superseded -= Stop;
    }

    private void Wake()
    {
        if (_stopped || _handle.IsClosed || !_handle.Read(r => r.WaitingOnBot))
        {
            return;
        }

        // Already a move on the way: it will look again once it has played.
        if (Interlocked.CompareExchange(ref _scheduled, 1, 0) != 0)
        {
            return;
        }

        _ = PlayAfterDelay();
    }

    private async Task PlayAfterDelay()
    {
        try
        {
            await Task.Delay(MoveDelay, _time);
        }
        finally
        {
            Interlocked.Exchange(ref _scheduled, 0);
        }

        if (_stopped || _handle.IsClosed)
        {
            return;
        }

        try
        {
            // Raises Changed on the way out, which schedules the next move if there is one.
            _handle.Mutate(r => r.StepBot());
        }
        catch (GameRuleException)
        {
            // The room moved on underneath us (closed, say). Nothing to play.
        }
    }
}
