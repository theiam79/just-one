using Party.Core;

namespace Party.NahMate;

/// <summary>The last card somebody took, and how many chips came with it. Public: the whole table watched.</summary>
public sealed record TakenCard(Guid TakerId, int Card, int Chips);

/// <summary>Everything one player is entitled to know that the table is not.</summary>
/// <param name="Chips">My chip count, or null if I was never dealt in.</param>
public sealed record PrivateKnowledge(int? Chips);

/// <summary>
/// The full rules state machine for one Nah Mate room. Purely synchronous and not thread-safe:
/// the web layer serializes access behind a lock and handles change notification.
/// </summary>
/// <remarks>
/// THE INFORMATION BARRIER. Two things here are secret, and each has exactly one way out:
/// <list type="bullet">
///   <item>chip totals — <see cref="SecretsFor"/> for the viewer's own, and <see cref="Standings"/>
///   for everyone's once the game is over</item>
///   <item>the nine cards removed unseen — <see cref="RemovedCards"/>, at game over and never before</item>
/// </list>
/// There is deliberately no "chips for this player" accessor. Taken cards, the card in the middle
/// and the chips on it are all face up at a real table, and are public here.
/// <para>
/// <see cref="Order"/> is frozen at <see cref="StartGame"/>. A player who leaves or is sat out
/// stays in it, keeps their cards and chips, is played for, and is scored like everyone else.
/// </para>
/// </remarks>
public sealed class NahMateRoom : RoomBase
{
    public const int MinPlayers = NahMateRules.MinPlayers;
    public const int MaxPlayers = NahMateRules.MaxPlayers;

    /// <summary>Off by default. When set, whoever is deciding is played for after this long.</summary>
    public const int MinDecisionSeconds = 15;
    public const int MaxDecisionSeconds = 120;

    private readonly Func<IReadOnlyList<int>> _deckFactory;
    private readonly Random _rng;
    private readonly Func<DateTimeOffset> _now;

    private readonly Dictionary<Guid, List<int>> _cards = [];
    private readonly Dictionary<Guid, int> _chips = [];
    private readonly List<int> _removed = [];
    private readonly Queue<int> _stock = new();
    private List<Guid> _order = [];

    // Which decision the room is on, and which one last had its clock started — so a bystander's
    // reconnect, which pumps the room, can't hand the player on the clock a fresh deadline.
    private int _decisionSeq;
    private int _armedSeq;

    public NahMateRoom(string code, Func<IReadOnlyList<int>> deckFactory, Random rng, Func<DateTimeOffset>? clock = null)
        : base(code)
    {
        _deckFactory = deckFactory;
        _rng = rng;
        _now = clock ?? (() => DateTimeOffset.UtcNow);
    }

    public static NahMateRoom Standard(string code, Random rng) => new(code, NahMateDeck.Shuffled(rng), rng);

    protected override int MinSeats => MinPlayers;

    protected override int MaxSeats => MaxPlayers;

    /// <summary>Chips are dealt once at the start and there is one round, so a latecomer watches until the next game.</summary>
    protected override bool DealsInNewPlayers => Phase is NahMatePhase.Lobby;

    protected override bool SeatsAreFree => Phase is NahMatePhase.Lobby or NahMatePhase.GameOver;

    protected override void OnPlayerSidelined(Guid id)
    {
        if (Phase is NahMatePhase.Playing && _order.Contains(id))
        {
            Narrate($"{Name(id)} is sitting out — the table plays for them.", NahMateLogKind.Info);
        }

        Pump();
    }

    protected override void OnConnectionChanged(Guid id) => Pump();

    // ---- What the whole table can see ----

    public NahMatePhase Phase { get; private set; } = NahMatePhase.Lobby;

    /// <summary>Everyone dealt in, in turn order.</summary>
    public IReadOnlyList<Guid> Order => _order;

    /// <summary>The card face up in the middle, or null outside a game.</summary>
    public int? CurrentCard { get; private set; }

    /// <summary>Chips sitting on the current card.</summary>
    public int Pot { get; private set; }

    /// <summary>Whose decision it is.</summary>
    public Guid? TurnId { get; private set; }

    /// <summary>Cards still face down in the deck, not counting the one in the middle.</summary>
    public int CardsLeft => _stock.Count;

    /// <summary>How many chips each player started with this game.</summary>
    public int StartingChips { get; private set; }

    public TakenCard? LastTake { get; private set; }

    public int DecisionTimerSeconds { get; private set; }

    public DateTimeOffset? DecisionDeadline { get; private set; }

    public Guid? WaitingOn => Phase is NahMatePhase.Playing ? TurnId : null;

    /// <summary>A player's taken cards, sorted. Face up, so anyone may look.</summary>
    public IReadOnlyList<int> CardsOf(Guid playerId) =>
        _cards.TryGetValue(playerId, out var cards) ? [.. cards.Order()] : [];

    // ---- The secrets ----

    /// <summary>What this one viewer knows that the table doesn't: their own chips.</summary>
    public PrivateKnowledge SecretsFor(Guid viewerId) =>
        new(_chips.TryGetValue(viewerId, out var chips) ? chips : null);

    /// <summary>The final scoreboard, chips and all. Empty until the game is over.</summary>
    public IReadOnlyList<Standing> Standings { get; private set; } = [];

    /// <summary>The nine cards nobody played with. Empty until the game is over.</summary>
    public IReadOnlyList<int> RemovedCards =>
        Phase is NahMatePhase.GameOver ? [.. _removed.Order()] : [];

    // ---- Game flow ----

    /// <summary>Sets how long each decision gets, or 0 for no clock. A lobby setting.</summary>
    public void SetDecisionTimer(Guid callerId, int seconds)
    {
        RequirePhase(NahMatePhase.Lobby);
        RequireHostPowers(callerId);
        if (seconds != 0 && seconds is < MinDecisionSeconds or > MaxDecisionSeconds)
        {
            throw new GameRuleException($"Pick a decision timer between {MinDecisionSeconds} and {MaxDecisionSeconds} seconds, or 0 for none.");
        }

        DecisionTimerSeconds = seconds;
    }

    /// <summary>Deals the chips, sets nine cards aside unseen, and turns the first card over for a random player.</summary>
    public void StartGame(Guid callerId)
    {
        RequirePhase(NahMatePhase.Lobby);
        RequireHostPowers(callerId);
        RequireEnoughPlayers();
        ClearSpectators();

        var deck = _deckFactory();
        if (deck.Count <= NahMateDeck.Removed)
        {
            throw new GameRuleException("There aren't enough cards to play.");
        }

        _order = [.. Seated.Select(p => p.Id)];
        StartingChips = NahMateRules.StartingChips(_order.Count);
        _cards.Clear();
        _chips.Clear();
        foreach (var id in _order)
        {
            _cards[id] = [];
            _chips[id] = StartingChips;
        }

        _removed.Clear();
        _removed.AddRange(deck.Take(NahMateDeck.Removed));
        _stock.Clear();
        foreach (var card in deck.Skip(NahMateDeck.Removed))
        {
            _stock.Enqueue(card);
        }

        LastTake = null;
        Standings = [];
        TurnId = _order[_rng.Next(_order.Count)];
        Phase = NahMatePhase.Playing;
        Narrate(
            $"{_order.Count} players, {StartingChips} chips each, {_stock.Count} cards in play and {NahMateDeck.Removed} set aside unseen. {Name(TurnId.Value)} goes first.",
            NahMateLogKind.Info);
        FlipNext();
        Pump();
    }

    /// <summary>Takes the card and every chip on it. The taker then decides on the next card.</summary>
    public void Take(Guid callerId)
    {
        RequireTurn(callerId);
        ApplyTake(callerId, auto: null);
        Pump();
    }

    /// <summary>Pays a chip onto the card and passes the decision to the next player.</summary>
    public void Pass(Guid callerId)
    {
        RequireTurn(callerId);
        if (_chips[callerId] == 0)
        {
            throw new GameRuleException("You're out of chips — you have to take it.");
        }

        ApplyPass(callerId);
        Pump();
    }

    /// <summary>The decider's clock ran out. Only acts if it really is their deadline, and it has really passed.</summary>
    public void DecisionTimeUp(Guid playerId, DateTimeOffset deadline)
    {
        if (WaitingOn != playerId || DecisionDeadline != deadline || _now() < deadline)
        {
            return;
        }

        DecisionDeadline = null;
        AutoPlay(playerId, AutoReason.TimedOut);
        Pump();
    }

    /// <summary>Back to the lobby with everything cleared, which also re-hides the chips and the removed nine.</summary>
    public void PlayAgain(Guid callerId)
    {
        RequirePhase(NahMatePhase.GameOver);
        RequireHostPowers(callerId);

        _cards.Clear();
        _chips.Clear();
        _removed.Clear();
        _stock.Clear();
        _order = [];
        CurrentCard = null;
        Pot = 0;
        TurnId = null;
        LastTake = null;
        Standings = [];
        StartingChips = 0;
        DecisionDeadline = null;
        Phase = NahMatePhase.Lobby;
        ClearSpectators();
    }

    // ---- The moves, once they are known to be legal ----

    private void ApplyTake(Guid id, AutoReason? auto)
    {
        var card = CurrentCard!.Value;
        var pot = Pot;
        _cards[id].Add(card);
        _chips[id] += pot;
        LastTake = new TakenCard(id, card, pot);
        CurrentCard = null;
        Pot = 0;

        var with = pot switch
        {
            0 => "",
            1 => " and 1 chip",
            _ => $" and {pot} chips",
        };
        var why = auto switch
        {
            AutoReason.Away => " (away)",
            AutoReason.TimedOut => " (out of time)",
            _ => "",
        };
        Narrate($"{Name(id)}{why} took {card}{with}.", auto is null ? NahMateLogKind.Take : NahMateLogKind.Away);

        if (_stock.Count == 0)
        {
            End();
            return;
        }

        FlipNext();   // and it's still their go
    }

    private void ApplyPass(Guid id)
    {
        _chips[id]--;
        Pot++;
        TurnId = _order[(_order.IndexOf(id) + 1) % _order.Count];
        BeginDecision();
    }

    private void FlipNext()
    {
        CurrentCard = _stock.Dequeue();
        Pot = 0;
        BeginDecision();
    }

    private void End()
    {
        Phase = NahMatePhase.GameOver;
        TurnId = null;
        DecisionDeadline = null;
        Standings = NahMateRules.Rank(_order.Select(id => (id, (IReadOnlyList<int>)_cards[id], _chips[id])));

        var winners = Standings.Where(s => s.Place == 1).Select(s => Name(s.Id)).ToList();
        var best = Standings[0];
        var names = winners.Count == 1 ? winners[0] : $"{string.Join(", ", winners.Take(winners.Count - 1))} and {winners[^1]}";
        Narrate(
            $"That's the last card. {names} {(winners.Count == 1 ? "wins" : "share the win")} on {best.Score} ({best.CardPoints} in cards, {best.Chips} chips).",
            NahMateLogKind.End);
    }

    // ---- Playing for people who aren't here ----

    private enum AutoReason
    {
        Away,
        TimedOut,
    }

    /// <summary>
    /// Keeps the game moving past anyone who isn't deciding: plays for players who are away or sat
    /// out, freezes if nobody in the game is connected at all, and starts the clock on a real person.
    /// </summary>
    /// <remarks>
    /// Terminates: every auto-pass spends a chip and every auto-take uses up a card, and both are finite.
    /// </remarks>
    private void Pump()
    {
        while (Phase is NahMatePhase.Playing && TurnId is { } id)
        {
            if (!_order.Any(IsConnected))
            {
                DecisionDeadline = null;   // nobody here — don't play the game out without them
                return;
            }

            if (IsPresent(id))
            {
                ArmDeadline();
                return;
            }

            AutoPlay(id, AutoReason.Away);
        }
    }

    /// <summary>The simple rule: say nah while there are chips to say it with, otherwise take it.</summary>
    private void AutoPlay(Guid id, AutoReason why)
    {
        if (_chips[id] > 0)
        {
            ApplyPass(id);
        }
        else
        {
            ApplyTake(id, why);
        }
    }

    private void BeginDecision()
    {
        DecisionDeadline = null;
        _decisionSeq++;
    }

    private void ArmDeadline()
    {
        if (_armedSeq == _decisionSeq && (DecisionTimerSeconds == 0 || DecisionDeadline is not null))
        {
            return;
        }

        _armedSeq = _decisionSeq;
        DecisionDeadline = DecisionTimerSeconds > 0 ? _now().AddSeconds(DecisionTimerSeconds) : null;
    }

    // ---- Helpers ----

    private bool IsConnected(Guid id) => Players.FirstOrDefault(p => p.Id == id)?.IsConnected ?? false;

    /// <summary>
    /// Here and able to decide: connected, not sat out by the host while their tab sat open, and
    /// not gone for good. Anyone else is played for.
    /// </summary>
    private bool IsPresent(Guid id) =>
        Players.FirstOrDefault(p => p.Id == id) is { IsConnected: true, SatOutWhilePresent: false, HasLeft: false };

    private string Name(Guid id) => Players.FirstOrDefault(p => p.Id == id)?.Name ?? "A player";

    private void RequirePhase(NahMatePhase phase)
    {
        if (Phase != phase)
        {
            throw new GameRuleException(phase switch
            {
                NahMatePhase.Lobby => "The game has already started.",
                NahMatePhase.Playing => "There's no game in progress.",
                _ => "The game isn't over yet.",
            });
        }
    }

    private void RequireTurn(Guid callerId)
    {
        RequirePhase(NahMatePhase.Playing);
        GetPlayer(callerId);
        if (TurnId != callerId)
        {
            throw new GameRuleException("It's not your turn.");
        }
    }
}
