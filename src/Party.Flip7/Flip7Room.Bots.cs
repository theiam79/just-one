using Party.Core;

namespace Party.Flip7;

/// <summary>
/// Computer-controlled seats. A bot is a player the room drives itself, but not instantly: the
/// pump stops on a bot's decision exactly as it would on a person's (<see cref="WaitingOnBot"/>),
/// and something outside the room — the web layer's driver, on a short delay — calls
/// <see cref="StepBot"/> to play it. That keeps every move followable at the table.
/// </summary>
public sealed partial class Flip7Room
{
    private static readonly string[] BotNames =
        ["Chip", "Pixel", "Widget", "Sprocket", "Gizmo", "Bolt", "Rivet", "Byte", "Cog", "Nova", "Echo", "Dot"];

    private readonly Dictionary<Guid, BotSeat> _bots = [];

    /// <summary>The bot the pump last stopped on, if it stopped on one.</summary>
    private Guid? _awaitingBot;

    /// <summary>How many decks this game is played with — part of the public makeup bots reason from.</summary>
    private int _decks = 1;

    /// <summary>
    /// A bot's settings. <see cref="Level"/> is what the host picked and everyone sees; for Random
    /// and Wildcard, <see cref="ActingAs"/> is the secret concrete level it's really playing.
    /// </summary>
    private sealed class BotSeat(BotLevel level, BotLevel actingAs)
    {
        public BotLevel Level { get; } = level;
        public BotLevel ActingAs { get; set; } = actingAs;

        /// <summary>This round's multiplier on loss aversion — the per-round wobble that keeps it unreadable.</summary>
        public double Mood { get; set; } = 1;
    }

    /// <summary>Seats a bot of the given level. Host-only, in the lobby. Returns its id.</summary>
    public Guid AddBot(Guid callerId, BotLevel level)
    {
        RequirePhase(Flip7Phase.Lobby);
        RequireHostPowers(callerId);
        if (!Enum.IsDefined(level))
        {
            throw new GameRuleException("That isn't a bot level.");
        }

        var id = Guid.NewGuid();
        AddBotSeat(id, NextBotName());
        _bots[id] = new BotSeat(level, level is BotLevel.Random or BotLevel.Wildcard ? PickLevel() : level);
        return id;
    }

    /// <summary>Unseats a bot. Host-only, in the lobby.</summary>
    public void RemoveBot(Guid callerId, Guid botId)
    {
        RequirePhase(Flip7Phase.Lobby);
        RequireHostPowers(callerId);
        if (!_bots.Remove(botId))
        {
            throw new GameRuleException("That isn't a bot.");
        }

        Leave(botId);
    }

    public bool IsBot(Guid id) => _bots.ContainsKey(id);

    /// <summary>The level the host picked for this bot — Random and Wildcard as such, never what they rolled.</summary>
    public BotLevel? BotLevelOf(Guid id) => _bots.TryGetValue(id, out var bot) ? bot.Level : null;

    /// <summary>
    /// Whether the round is waiting on a bot to move. False while nobody real is connected: bots
    /// don't play on to an empty room, and pick up again as soon as someone's back.
    /// </summary>
    public bool WaitingOnBot =>
        _awaitingBot is not null && Phase is (Flip7Phase.Dealing or Flip7Phase.Turns) && AnyHumanConnected;

    /// <summary>
    /// Plays exactly one move for the bot the round is waiting on — a target for its card, or hit
    /// or stay on its turn — then lets the round run on. Does nothing if no bot is owed a move, so
    /// a late or doubled call from the driver is harmless.
    /// </summary>
    public void StepBot()
    {
        if (!WaitingOnBot || _awaitingBot is not { } id || !_bots.TryGetValue(id, out var bot))
        {
            return;
        }

        var profile = BotProfile.For(bot.ActingAs);
        var table = SnapshotFor(id);

        if (PendingChoice is { } choice && choice.ChooserId == id)
        {
            ChooseTarget(id, Flip7BotBrain.ChooseTarget(profile, bot.Mood, table, choice, LegalTargets(choice), _rng));
            return;
        }

        if (Round?.CurrentPlayerId == id)
        {
            if (Flip7BotBrain.HitOrStay(profile, bot.Mood, table, _rng) is AutoPlayDecision.Stay)
            {
                Stay(id);
            }
            else
            {
                Hit(id);
            }
        }
    }

    /// <summary>
    /// The round as <paramref name="botId"/> can see it from its seat: every face-up line and the
    /// standings. The deck and discard pile are deliberately left out.
    /// </summary>
    public TableSnapshot SnapshotFor(Guid botId) => new(
        botId,
        [.. Round!.Order.Select(id => new SeatSnapshot(
            id,
            Round[id].Status,
            [.. Round[id].Tableau.Cards],
            [.. Round[id].Tableau.Spent],
            _totals.GetValueOrDefault(id)))],
        _decks);

    /// <summary>A fresh mood for every bot each round, and a fresh secret level for a Wildcard.</summary>
    private void RollBotMoods()
    {
        foreach (var bot in _bots.Values)
        {
            if (bot.Level is BotLevel.Wildcard)
            {
                bot.ActingAs = PickLevel();
            }

            var swing = BotProfile.For(bot.ActingAs).MoodSwing;
            bot.Mood = 1 + swing * (2 * _rng.NextDouble() - 1);
        }
    }

    private BotLevel PickLevel() => BotProfile.Concrete[_rng.Next(BotProfile.Concrete.Count)];

    private string NextBotName()
    {
        var taken = Players.Select(p => p.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
        return BotNames.FirstOrDefault(n => !taken.Contains(n))
            ?? Enumerable.Range(2, MaxPlayers).Select(n => $"Bot {n}").First(n => !taken.Contains(n));
    }
}
