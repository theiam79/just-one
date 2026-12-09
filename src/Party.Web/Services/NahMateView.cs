using Party.NahMate;

namespace Party.Web.Services;

/// <summary>One seat as the table sees it. Everything here is public: taken cards lie face up.</summary>
/// <remarks>
/// There is no chip count on this record, and there must never be one. It is built once per seat
/// in a loop, which is exactly where somebody would reach for "this player's chips" — and the room
/// offers no such thing to reach for.
/// </remarks>
/// <param name="IsInGame">Dealt into this game. A player who left or was sat out is still in it.</param>
/// <param name="Cards">Their taken cards, sorted.</param>
/// <param name="IsTurn">The card in the middle is theirs to decide on.</param>
public sealed record NahMatePlayerView(
    Guid Id,
    string Name,
    bool IsHost,
    bool IsConnected,
    bool IsSpectator,
    bool IsBenched,
    bool IsInGame,
    IReadOnlyList<int> Cards,
    bool IsTurn)
{
    public IReadOnlyList<IReadOnlyList<int>> Runs => NahMateRules.Runs(Cards);

    /// <summary>What their cards cost so far. Public arithmetic over public cards — but not their score, which needs chips.</summary>
    public int CardPoints => NahMateRules.CardPoints(Cards);
}

/// <summary>An immutable, per-viewer snapshot of a Nah Mate room, taken under the room lock.</summary>
/// <remarks>
/// The web layer's half of the information barrier. Exactly one property can carry a secret —
/// <see cref="MyChips"/>, fed by the one call to <c>SecretsFor</c> in <see cref="Build"/>. The
/// final <see cref="Standings"/> and <see cref="RemovedCards"/> are gated on the phase in the
/// engine, so they are passed straight through and not gated a second time here.
/// </remarks>
public sealed record NahMateView
{
    public required string Code { get; init; }
    public required NahMatePhase Phase { get; init; }
    public required Guid MyId { get; init; }

    /// <summary>In-game seats in turn order, then everyone watching.</summary>
    public required IReadOnlyList<NahMatePlayerView> Players { get; init; }

    public required bool HasHostPowers { get; init; }
    public required bool IAmSpectator { get; init; }
    public required string? HostName { get; init; }

    public required int? CurrentCard { get; init; }
    public required int Pot { get; init; }
    public required int CardsLeft { get; init; }
    public required int StartingChips { get; init; }
    public required Guid? TurnId { get; init; }
    public required TakenCard? LastTake { get; init; }

    /// <summary>My chips, or null if I'm not in this game. The only secret on this record.</summary>
    public required int? MyChips { get; init; }

    /// <summary>The scoreboard, chips and all. Empty until the game is over — gated in the engine.</summary>
    public required IReadOnlyList<Standing> Standings { get; init; }

    /// <summary>The nine never played. Empty until the game is over — gated in the engine.</summary>
    public required IReadOnlyList<int> RemovedCards { get; init; }

    public required int DecisionTimerSeconds { get; init; }
    public required DateTimeOffset? DecisionDeadline { get; init; }
    public required Guid? WaitingOnId { get; init; }

    // ---- computed ----

    public NahMatePlayerView? Me => Players.FirstOrDefault(p => p.Id == MyId);

    public NahMatePlayerView? Seat(Guid id) => Players.FirstOrDefault(p => p.Id == id);

    public IReadOnlyList<NahMatePlayerView> InGame => [.. Players.Where(p => p.IsInGame)];

    public bool IAmInGame => Me is { IsInGame: true };
    public bool IAmTurn => TurnId == MyId;
    public bool IAmWaitedOn => WaitingOnId == MyId;
    public bool IsOver => Phase is NahMatePhase.GameOver;

    /// <summary>It's my go and I can't pay to pass.</summary>
    public bool IMustTake => IAmTurn && MyChips == 0;

    /// <summary>My score as it stands: my cards less my chips. Only I can see it.</summary>
    public int? MyScore => IAmInGame && MyChips is { } chips ? NahMateRules.Score(Me!.Cards, chips) : null;

    /// <summary>How taking the card in the middle would move my score. Negative is good.</summary>
    public int? MyCostOfTaking => IAmInGame && CurrentCard is { } card
        ? NahMateRules.CostOfTaking(Me!.Cards, card, Pot)
        : null;

    public string NameOf(Guid id) => Seat(id)?.Name ?? "Someone";

    public IReadOnlyList<RosterEntry> Roster =>
        [.. Players.Select(p => new RosterEntry(p.Id, p.Name, p.IsHost, p.IsConnected, p.IsSpectator, p.IsBenched))];

    public static NahMateView Build(NahMateRoom room, Guid viewerId)
    {
        var me = room.Players.FirstOrDefault(p => p.Id == viewerId);
        var host = room.Host;

        // The one door to anything private, scoped to the viewer. Never call it per seat.
        var secrets = room.SecretsFor(viewerId);

        var order = room.Order.ToList();
        var players = room.Players
            .OrderBy(p => order.Contains(p.Id) ? order.IndexOf(p.Id) : int.MaxValue)
            .Select(p => new NahMatePlayerView(
                p.Id,
                p.Name,
                p.IsHost,
                p.IsConnected,
                p.IsSpectator,
                p.BenchedForInactivity && p.IsSpectator,
                order.Contains(p.Id),
                room.CardsOf(p.Id),
                room.TurnId == p.Id))
            .ToList();

        return new NahMateView
        {
            Code = room.Code,
            Phase = room.Phase,
            MyId = viewerId,
            Players = players,
            HasHostPowers = (me?.IsHost ?? false) || host is null || !host.IsConnected,
            IAmSpectator = me?.IsSpectator ?? true,
            HostName = host?.Name,
            CurrentCard = room.CurrentCard,
            Pot = room.Pot,
            CardsLeft = room.CardsLeft,
            StartingChips = room.StartingChips,
            TurnId = room.TurnId,
            LastTake = room.LastTake,
            MyChips = secrets.Chips,
            Standings = room.Standings,         // phase-gated in the engine
            RemovedCards = room.RemovedCards,   // likewise
            DecisionTimerSeconds = room.DecisionTimerSeconds,
            DecisionDeadline = room.DecisionDeadline,
            WaitingOnId = room.WaitingOn,
        };
    }
}
