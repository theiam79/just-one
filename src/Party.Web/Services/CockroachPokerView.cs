using Party.CockroachPoker;

namespace Party.Web.Services;

/// <summary>One seat as the table sees them. Everything here is public knowledge.</summary>
/// <remarks>
/// Note <see cref="HandCount"/> rather than a hand. Nobody's cards are anybody else's business,
/// and this record is built once per seat inside a loop — precisely the place where an accessor
/// of the shape "give me this owner's hand" would be reached for. The room does not offer one.
/// </remarks>
/// <param name="IsInGame">Dealt into this game. A player sat out is still in it and still holds cards.</param>
/// <param name="HasHeldIt">In the chain's visited set, so the card cannot come back to them this round. Public.</param>
/// <param name="HasSeenIt">In the chain's peekers, so they have looked. Public: peeking is visible across a table.</param>
public sealed record CockroachPokerPlayerView(
    Guid Id,
    string Name,
    bool IsHost,
    bool IsConnected,
    bool IsSpectator,
    bool IsBenched,
    bool IsInGame,
    int HandCount,
    IReadOnlyList<Card> FaceUp,
    bool IsLeader,
    bool IsHolder,
    bool HasHeldIt,
    bool HasSeenIt,
    int SetThreshold)
{
    /// <summary>
    /// Their pile grouped and counted by creature, biggest first.
    /// </summary>
    /// <remarks>
    /// A UI that buries this changes the game's difficulty: at a real table, three cockroaches
    /// sitting in front of somebody is the first thing everyone notices.
    /// </remarks>
    public IReadOnlyList<CreaturePile> Piles => CockroachPokerRules.Piles(FaceUp.Select(c => c.Creature));

    public int Biggest => CockroachPokerRules.Biggest(FaceUp.Select(c => c.Creature));

    /// <summary>One more of something they already have and they are out.</summary>
    public bool InDanger => IsInGame && Biggest == SetThreshold - 1;

    /// <summary>
    /// Nothing left to lead with. Not a loss yet — it becomes one the moment any card lands in
    /// front of them, whichever way the call went.
    /// </summary>
    public bool OutOfCards => IsInGame && HandCount == 0;
}

/// <summary>
/// An immutable, per-viewer snapshot of a Cockroach Poker room, taken under the room lock.
/// </summary>
/// <remarks>
/// This file is the information boundary in the web layer: everything a component renders comes
/// through here, so anything this record carries is a thing somebody can be shown. It is the
/// exact opposite of Flip 7's snapshot, which says outright that it hides nothing because every
/// card in that game is face up — here almost everything is hidden from almost everybody.
/// <para>
/// What this class does <em>not</em> do is decide any of it. The room's secret state lives in
/// internal types this assembly cannot even name, the public in-flight projection has no field a
/// creature could sit in, and exactly two properties below can carry a secret —
/// <see cref="MyHand"/> and <see cref="MyPeek"/>, both named for the viewer, both fed by the one
/// call to <c>SecretsFor</c> in <see cref="Build"/>. A boundary that has to be re-implemented
/// correctly in every future edit to this file is a boundary that will eventually be got wrong.
/// </para>
/// </remarks>
public sealed record CockroachPokerView
{
    // ---- the room ----

    public required string Code { get; init; }
    public required CockroachPokerPhase Phase { get; init; }
    public required Guid MyId { get; init; }
    public required IReadOnlyList<CockroachPokerPlayerView> Players { get; init; }
    public required bool HasHostPowers { get; init; }
    public required bool IAmSpectator { get; init; }
    public required string? HostName { get; init; }

    /// <summary>How many of one creature it takes to lose here: four, or five head to head.</summary>
    public required int SetThreshold { get; init; }

    public required int RoundNumber { get; init; }

    /// <summary>How many cards were set aside head to head. That it happened is public; which ones is not.</summary>
    public required int RemovedCount { get; init; }

    public required Guid? LeaderId { get; init; }

    // ---- my own cards: the only two properties on this record that can carry a secret ----

    /// <summary>
    /// My hand, sorted so it reads as a hand rather than as the order it was dealt in. Never
    /// anybody else's — the room has no accessor that would give me one.
    /// </summary>
    public required IReadOnlyList<Card> MyHand { get; init; }

    /// <summary>
    /// What the card in flight really is, if I have earned it: I offered it, or I chose to look
    /// before passing it on.
    /// </summary>
    /// <remarks>
    /// Null for everyone else — including, above all, the holder who is about to call it, who has
    /// to judge the claim without seeing what they are judging. That null is the game.
    /// </remarks>
    public required Creature? MyPeek { get; init; }

    // ---- the card in flight ----

    public required InFlight? InFlight { get; init; }

    /// <summary>
    /// Who I may give it to right now, already filtered for the chain and for myself. Empty
    /// unless the room is actually waiting on me.
    /// </summary>
    public required IReadOnlyList<CockroachPokerPlayerView> MyTargets { get; init; }

    // ---- what just happened, and how it ended ----

    public required Resolution? LastResolution { get; init; }
    public required Guid? LoserId { get; init; }
    public required LossReason? Loss { get; init; }
    public required Creature? LosingCreature { get; init; }

    /// <summary>
    /// Every remaining hand, once the game is over and it can hurt nobody.
    /// </summary>
    /// <remarks>
    /// Empty before that, and phase-gated in the room's own accessor rather than here: it is a
    /// rule about the cards, not a decision about a screen. Do not gate it a second time — a
    /// second gate is a second thing that can disagree with the first.
    /// </remarks>
    public required IReadOnlyDictionary<Guid, IReadOnlyList<Card>> FinalHands { get; init; }

    /// <summary>The ten set aside head to head. Empty until the game is over, and gated in the engine.</summary>
    public required IReadOnlyList<Card> RemovedCards { get; init; }

    // ---- the clock ----

    public required int DecisionTimerSeconds { get; init; }
    public required DateTimeOffset? DecisionDeadline { get; init; }
    public required Guid? WaitingOnId { get; init; }

    // ---- computed ----

    public CockroachPokerPlayerView? Me => Players.FirstOrDefault(p => p.Id == MyId);

    public CockroachPokerPlayerView? Seat(Guid id) => Players.FirstOrDefault(p => p.Id == id);

    public bool IAmLeader => LeaderId == MyId;
    public bool IAmHolder => InFlight?.HolderId == MyId;
    public bool IAmWaitedOn => WaitingOnId == MyId;
    public bool IAmInGame => Me is { IsInGame: true };
    public bool ILost => LoserId == MyId;
    public bool IsOver => Phase is CockroachPokerPhase.GameOver;

    /// <summary>
    /// Whether the Pass affordance should be there at all. Eligibility is arithmetic over public
    /// sets and is fixed for the whole chain, so a Pass button offered here is never retracted.
    /// </summary>
    public bool MayPass => IAmHolder
        && Phase is CockroachPokerPhase.Responding
        && InFlight is { HolderMustCall: false };

    public IReadOnlyList<CockroachPokerPlayerView> InGame => [.. Players.Where(p => p.IsInGame)];

    /// <summary>
    /// Everyone except the loser, in seat order — seat order specifically, because any other
    /// order would imply a ranking and this game does not have one.
    /// </summary>
    public IReadOnlyList<CockroachPokerPlayerView> Winners => [.. InGame.Where(p => p.Id != LoserId)];

    public string NameOf(Guid id) => Seat(id)?.Name ?? "Someone";

    /// <summary>The seats, as the shared player list wants them.</summary>
    public IReadOnlyList<RosterEntry> Roster =>
        [.. Players.Select(p => new RosterEntry(p.Id, p.Name, p.IsHost, p.IsConnected, p.IsSpectator, p.IsBenched))];

    public static CockroachPokerView Build(CockroachPokerRoom room, Guid viewerId)
    {
        var me = room.Players.FirstOrDefault(p => p.Id == viewerId);
        var host = room.Host;
        var pass = room.Pass;

        // -----------------------------------------------------------------------------------
        // Exactly ONE call in this method touches anything private, and it is scoped to the
        // viewer. If you find yourself writing a second — above all inside the loop below, where
        // a per-seat SecretsFor(p.Id) would read as harmless — you are about to break the game.
        var secrets = room.SecretsFor(viewerId);
        // -----------------------------------------------------------------------------------

        var players = room.Players
            .Select(p => new CockroachPokerPlayerView(
                p.Id,
                p.Name,
                p.IsHost,
                p.IsConnected,
                p.IsSpectator,
                p.BenchedForInactivity && p.IsSpectator, // sitting out right now, not merely flagged
                room.Order.Contains(p.Id),
                room.HandCount(p.Id),                    // a count, never the cards
                room.FaceUpOf(p.Id),
                room.LeaderId == p.Id,
                pass?.HolderId == p.Id,
                pass?.Visited.Contains(p.Id) ?? false,
                pass?.Peekers.Contains(p.Id) ?? false,
                room.SetThreshold))
            .ToList();

        // Offering is "anyone but me"; passing is "anyone the chain has not been through", which
        // the room works out — including the holder, who is not eligible to hand it to themselves.
        // Away players are in both lists: absence changes nothing about the rules here, and a
        // target that vanished when somebody's wifi dropped would be a tell about the roster
        // rather than about the cards.
        var targets = room.WaitingOn == viewerId
            ? room.Phase switch
            {
                CockroachPokerPhase.Offering =>
                    [.. room.Order.Where(id => id != viewerId).Select(id => players.First(p => p.Id == id))],
                CockroachPokerPhase.Passing =>
                    [.. room.EligibleTargets(viewerId).Select(id => players.First(p => p.Id == id))],
                _ => (IReadOnlyList<CockroachPokerPlayerView>)[],
            }
            : [];

        return new CockroachPokerView
        {
            Code = room.Code,
            Phase = room.Phase,
            MyId = viewerId,
            Players = players,
            HasHostPowers = (me?.IsHost ?? false) || host is null || !host.IsConnected,
            IAmSpectator = me?.IsSpectator ?? true,
            HostName = host?.Name,
            SetThreshold = room.SetThreshold,
            RoundNumber = room.RoundNumber,
            RemovedCount = room.RemovedCount,
            LeaderId = room.LeaderId,
            // Grouped by creature so a hand reads the way a fanned hand does, and so the card
            // somebody is looking for is where they left it after the last round shuffled nothing.
            MyHand = [.. secrets.Hand.OrderBy(c => c.Creature).ThenBy(c => c.Colour)],
            MyPeek = secrets.InFlight,
            InFlight = pass,
            MyTargets = targets,
            LastResolution = room.LastResolution,
            LoserId = room.LoserId,
            Loss = room.Loss,
            LosingCreature = room.LosingCreature,
            FinalHands = room.FinalHands,      // phase-gated in the engine; do not gate it again
            RemovedCards = room.RemovedCards,  // likewise
            DecisionTimerSeconds = room.DecisionTimerSeconds,
            DecisionDeadline = room.DecisionDeadline,
            WaitingOnId = room.WaitingOn,
        };
    }
}
