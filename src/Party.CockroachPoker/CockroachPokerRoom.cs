using Party.Core;

namespace Party.CockroachPoker;

/// <summary>
/// The full rules state machine for one Cockroach Poker room. Purely synchronous and not
/// thread-safe: the web layer serializes access behind a lock and handles change notification.
/// </summary>
/// <remarks>
/// THE INFORMATION BARRIER, in one place so it is discoverable from this file.
/// Three things in this room are secret, and there are exactly three ways out:
/// <list type="bullet">
///   <item>a player's hand — <see cref="SecretsFor"/>, and <see cref="FinalHands"/> at game over</item>
///   <item>the in-flight card's face — <see cref="SecretsFor"/>, for the offerer and the peekers</item>
///   <item>the ten cards set aside head to head — <see cref="RemovedCards"/>, at game over and never before</item>
/// </list>
/// No public member returns another player's cards. There is deliberately no accessor of the
/// shape "give me this owner's hand", because inside a <c>Players.Select</c> loop that is exactly
/// the line somebody writes by accident. If you are about to add one: don't.
/// <para>
/// Both phase gates are here rather than in the view, because they are rules about the cards and
/// not decisions about a screen: a second front end, or a test, would otherwise have to remember
/// to re-implement them.
/// </para>
/// <para>
/// Unlike Flip 7, this pump has almost nothing to do. There are no cascades here: every single
/// transition needs a human, because every single transition is a bluff. It exists only to play
/// for people who aren't here, and to stop when nobody is.
/// </para>
/// <para>
/// <see cref="Order"/> is frozen at <see cref="StartGame"/> and is the authority for the rest of
/// the game — who may be offered a card, who counts for eligibility, whose loss conditions are
/// checked. <c>Seated</c> is not consulted again, because a player the host has sat out is still
/// holding cards and can still lose; absence changes nothing at all about the rules.
/// </para>
/// </remarks>
public sealed class CockroachPokerRoom : RoomBase
{
    public const int MinPlayers = 2;

    /// <summary>
    /// The box says 2–6 and the cap is the chain rather than the deck: at six players one card
    /// already makes five people sit through five decisions before anybody is forced to call.
    /// A room switched over from a bigger game arrives with more people than seats; the extras
    /// watch, which <c>ClearSpectators</c> already handles.
    /// </summary>
    public const int MaxPlayers = 6;

    /// <summary>Off by default. When set, whoever the room is waiting on is auto-played after this long.</summary>
    public const int MinDecisionSeconds = 15;
    public const int MaxDecisionSeconds = 120;

    private readonly Func<int, IReadOnlyList<Card>> _deckFactory;
    private readonly Random _rng;
    private readonly Func<DateTimeOffset> _now;

    /// <summary>Everyone dealt in, by id. Keyed rather than indexed because seats never move here.</summary>
    private readonly Dictionary<Guid, PlayerCards> _cards = [];

    /// <summary>The head-to-head ten. Nobody has looked at these, which is the whole reason they exist.</summary>
    private readonly List<Card> _removed = [];

    private List<Guid> _order = [];
    private PassState? _pass;

    /// <summary>
    /// Which decision the room is on, counting up forever. Paired with <see cref="_armedSeq"/> it
    /// answers "has this particular decision already had its clock started?", which is not the
    /// same question as "is there a deadline" — see <see cref="ArmDeadline"/>.
    /// </summary>
    private int _decisionSeq;

    private int _armedSeq;

    public CockroachPokerRoom(
        string code,
        Func<int, IReadOnlyList<Card>> deckFactory,
        Random rng,
        Func<DateTimeOffset>? clock = null)
        : base(code)
    {
        _deckFactory = deckFactory;
        _rng = rng;
        _now = clock ?? (() => DateTimeOffset.UtcNow);
    }

    /// <summary>A room that plays with a real, shuffled deck.</summary>
    public static CockroachPokerRoom Standard(string code, Random rng) =>
        new(code, CockroachPokerDeck.Shuffled(rng), rng);

    protected override int MinSeats => MinPlayers;

    protected override int MaxSeats => MaxPlayers;

    /// <summary>The whole deck is dealt at the start, so there is nothing to deal a latecomer.</summary>
    protected override bool DealsInNewPlayers => Phase is CockroachPokerPhase.Lobby;

    protected override bool SeatsAreFree =>
        Phase is CockroachPokerPhase.Lobby or CockroachPokerPhase.GameOver;

    /// <summary>
    /// They left, or the host sat them out. They keep their hand and their pile and stay in the
    /// game — cards cannot vanish without breaking the 64-card invariant, and a player who cannot
    /// be handed a card cannot lose, which in a one-loser game would make walking away a winning
    /// move.
    /// </summary>
    /// <remarks>
    /// The pump is what actually plays for them, and it asks whether they are <em>connected</em>
    /// and not sat out at the screen. A player the host sat out while their tab was still open is
    /// treated as gone; an away player whose bench lifted on reconnecting is back and may act. So
    /// this narrates the change and pumps; whether that plays a card depends on whether anyone is
    /// waiting on somebody who has actually gone.
    /// </remarks>
    protected override void OnPlayerSidelined(Guid id)
    {
        if (Phase is CockroachPokerPhase.Offering or CockroachPokerPhase.Responding or CockroachPokerPhase.Passing)
        {
            Narrate($"{Name(id)} is sitting out — the table plays their cards.", CockroachPokerLogKind.Info);
        }

        Pump();
    }

    /// <summary>
    /// The game is always waiting on exactly one person, so a dropped circuit stalls everyone.
    /// Play on rather than stall — and stop entirely if nobody at all is left watching.
    /// </summary>
    protected override void OnConnectionChanged(Guid id) => Pump();

    // ---- What the whole table can see ----

    public CockroachPokerPhase Phase { get; private set; } = CockroachPokerPhase.Lobby;

    /// <summary>
    /// The card in flight as public knowledge, or null between rounds. Projected on every read
    /// rather than stored, so it cannot disagree with the state it is projected from.
    /// </summary>
    public InFlight? Pass => _pass is { } p
        ? new InFlight(
            p.OffererId,
            p.HolderId,
            p.ClaimantId,
            p.Claim,
            [.. p.Visited],
            [.. p.Peekers],
            [.. p.Chain],
            !MayPass(p.HolderId),
            Phase is CockroachPokerPhase.Passing)
        : null;

    /// <summary>Whoever took the last card. There is no rotation — the game follows the card.</summary>
    public Guid? LeaderId { get; private set; }

    /// <summary>1-based, and one per card resolved rather than one per pass.</summary>
    public int RoundNumber { get; private set; }

    /// <summary>
    /// How many of one creature it takes to lose here. Fixed at <see cref="StartGame"/> from the
    /// seat count and never moved again, so a game that loses players down to two is still the
    /// game those players started.
    /// </summary>
    public int SetThreshold { get; private set; } = CockroachPokerRules.StandardThreshold;

    /// <summary>Who is in this game, frozen at <see cref="StartGame"/>. The authority for everything.</summary>
    public IReadOnlyList<Guid> Order => _order;

    /// <summary>The round just played, still on the table. Persists until the next card resolves.</summary>
    public Resolution? LastResolution { get; private set; }

    public Guid? LoserId { get; private set; }

    public LossReason? Loss { get; private set; }

    /// <summary>Which creature did for them, or null when they simply ran out of cards.</summary>
    public Creature? LosingCreature { get; private set; }

    /// <summary>How long each decision gets before the table plays it, or 0 for no timer.</summary>
    public int DecisionTimerSeconds { get; private set; }

    /// <summary>Armed only for somebody who is actually here; an away player is played at once.</summary>
    public DateTimeOffset? DecisionDeadline { get; private set; }

    /// <summary>The one person the room is waiting for, which is never more than one.</summary>
    public Guid? WaitingOn => Phase switch
    {
        CockroachPokerPhase.Offering => LeaderId,
        CockroachPokerPhase.Responding or CockroachPokerPhase.Passing => _pass?.HolderId,
        _ => null,
    };

    /// <summary>How many cards were set aside head to head. That it happened is public; which ones is not.</summary>
    public int RemovedCount => _removed.Count;

    /// <summary>Whether a card is between hands right now — a count for the conservation check, never a card.</summary>
    public bool CardInFlight => _pass is not null;

    /// <summary>How many cards somebody is holding. Public: you can count a hand across a table.</summary>
    public int HandCount(Guid playerId) => _cards.TryGetValue(playerId, out var cards) ? cards.Hand.Count : 0;

    /// <summary>What is face up in front of somebody. Public: it is face up in front of them.</summary>
    public IReadOnlyList<Card> FaceUpOf(Guid playerId) =>
        _cards.TryGetValue(playerId, out var cards) ? [.. cards.FaceUp] : [];

    /// <summary>
    /// Who the holder may hand the card to next. Empty for anybody who is not the holder, and
    /// between rounds.
    /// </summary>
    /// <remarks>
    /// The holder is added to the visited set for this question only. <c>Visited</c> itself means
    /// "has held it and let it go", which is what the chain shows and what a hand-off appends to;
    /// "and not to yourself" is a separate, permanent fact about the person being asked. Keeping
    /// them apart is why a two-player game needs no special case: order minus the offerer minus
    /// the holder is empty, so the very first receiver is forced to call.
    /// <para>
    /// A function of the frozen seat list and the chain alone, and of nothing about who is
    /// connected — so a Pass button offered here is never retracted, and "everyone's seen it, you
    /// have to call" is arithmetic every player at the table can do for themselves.
    /// </para>
    /// </remarks>
    public IReadOnlyList<Guid> EligibleTargets(Guid holderId) =>
        _pass is { } p && p.HolderId == holderId
            ? CockroachPokerRules.Eligible(_order, [.. p.Visited, holderId])
            : [];

    /// <summary>Whether passing is on offer at all, or whether the chain has run out of room.</summary>
    public bool MayPass(Guid holderId) => EligibleTargets(holderId).Count > 0;

    /// <summary>
    /// Everything this one player is entitled to know that the table is not: their own hand, and
    /// the face of the card in flight if they have earned it — by taking it out of their own hand,
    /// or by choosing to look before passing it on.
    /// </summary>
    /// <remarks>
    /// Null for everyone else, including and above all the current holder, who must call or commit
    /// to passing before they may look. That null is the game: a holder who could see the card
    /// would simply never call wrong, and there would be nothing left to play.
    /// <para>
    /// Returns the <em>creature</em> rather than the card. A peeker learns what it is; they do not
    /// need its colour, and a <c>Creature?</c> cannot be spread into markup as a card object.
    /// </para>
    /// </remarks>
    public PrivateKnowledge SecretsFor(Guid viewerId) => new(
        _cards.TryGetValue(viewerId, out var mine) ? [.. mine.Hand] : [],
        _pass is { } p && p.Peekers.Contains(viewerId) ? p.Card.Creature : null);

    /// <summary>
    /// Every hand still held, once the game is over and it can hurt nobody. Empty before that.
    /// </summary>
    /// <remarks>
    /// Worth more in a bluffing game than anywhere else in this app: it settles the arguments the
    /// last round started, and it demonstrates that the server was not making the cards up.
    /// </remarks>
    public IReadOnlyDictionary<Guid, IReadOnlyList<Card>> FinalHands =>
        Phase is CockroachPokerPhase.GameOver
            ? _order.ToDictionary(id => id, id => (IReadOnlyList<Card>)[.. _cards[id].Hand])
            : new Dictionary<Guid, IReadOnlyList<Card>>();

    /// <summary>
    /// The ten cards taken out of a head-to-head game before the deal. Empty until the game is
    /// over — that is the entire point of removing them — and then visible to everyone.
    /// </summary>
    public IReadOnlyList<Card> RemovedCards =>
        Phase is CockroachPokerPhase.GameOver ? [.. _removed] : [];

    // ---- Game flow ----

    /// <summary>
    /// Sets how long each decision gets, or 0 to turn the clock off. A lobby setting so it cannot
    /// change under a chain already in progress; an away player is auto-played at once, so a timer
    /// only ever bites somebody who is present and thinking.
    /// </summary>
    public void SetDecisionTimer(Guid callerId, int seconds)
    {
        RequirePhase(CockroachPokerPhase.Lobby);
        RequireHostPowers(callerId);
        if (seconds != 0 && seconds is < MinDecisionSeconds or > MaxDecisionSeconds)
        {
            throw new GameRuleException($"Pick a decision timer between {MinDecisionSeconds} and {MaxDecisionSeconds} seconds, or 0 for none.");
        }

        DecisionTimerSeconds = seconds;
    }

    /// <summary>
    /// Deals the whole deck out and hands the lead to a random seat.
    /// </summary>
    /// <remarks>
    /// Head to head, ten cards go out of the game face down first: with only two hands, the
    /// survivors of a full deck are perfectly countable, and knowing exactly what your opponent
    /// holds is knowing exactly when they are lying. Twenty-seven each and it takes five of a
    /// creature rather than four, because each player is holding nearly half the deck.
    /// <para>
    /// The deal goes round one card at a time from the leader rather than in blocks, so that when
    /// the count does not divide evenly the extra cards land on the seats that act first — the
    /// same way anybody deals at a table, and the only division nobody has to explain.
    /// </para>
    /// </remarks>
    public void StartGame(Guid callerId)
    {
        RequirePhase(CockroachPokerPhase.Lobby);
        RequireHostPowers(callerId);
        RequireEnoughPlayers();
        ClearSpectators();

        var order = Seated.Select(p => p.Id).ToList();
        var threshold = CockroachPokerRules.SetThresholdFor(order.Count);
        var removal = order.Count == MinPlayers ? CockroachPokerDeck.HeadToHeadRemoval : 0;
        var deck = _deckFactory(order.Count);
        if (deck.Count < removal + order.Count)
        {
            throw new GameRuleException("There aren't enough cards to deal everyone a hand.");
        }

        _order = order;
        SetThreshold = threshold;
        _cards.Clear();
        _removed.Clear();
        foreach (var id in _order)
        {
            _cards[id] = new PlayerCards();
        }

        var stock = new Queue<Card>(deck);
        for (var i = 0; i < removal; i++)
        {
            // Off the top, unseen, and not looked at again until the game is over.
            _removed.Add(stock.Dequeue());
        }

        var leaderSeat = _rng.Next(_order.Count);
        LeaderId = _order[leaderSeat];

        for (var seat = leaderSeat; stock.Count > 0; seat = (seat + 1) % _order.Count)
        {
            _cards[_order[seat]].Hand.Add(stock.Dequeue());
        }

        RoundNumber = 1;
        Phase = CockroachPokerPhase.Offering;
        NarrateDeal(deck.Count - removal);
        BeginDecision();
        Pump();
    }

    /// <summary>
    /// The leader slides one of their cards to somebody and says what it is.
    /// </summary>
    /// <remarks>
    /// Atomic on purpose: the card, the victim and the claim are composed on the client and the
    /// room only ever sees a complete, legal offer. A half-made offer held in server state would
    /// be observable — the pause between picking a card and naming it is itself a tell.
    /// <para>
    /// There is no <c>RequireSeated</c> guard, here or anywhere else in this game. <c>Order</c> is
    /// the authority, so a player sat out mid-game may still act if they come back; a spectator
    /// who was never dealt in is caught by the turn check, because they can never be the leader.
    /// </para>
    /// </remarks>
    public void Offer(Guid callerId, int cardId, Guid targetId, Creature claim)
    {
        RequirePhase(CockroachPokerPhase.Offering);
        if (callerId != LeaderId)
        {
            throw new GameRuleException("It's not your turn to give a card.");
        }

        RequireTarget(callerId, targetId);
        RequireClaim(claim);
        var card = _cards[callerId].Hand.FirstOrDefault(c => c.Id == cardId)
            ?? throw new GameRuleException("That card isn't in your hand.");

        ApplyOffer(callerId, card, targetId, claim, null);
        Pump();
    }

    /// <summary>
    /// The holder's declaration, which both judges the claim and accepts the consequences.
    /// </summary>
    /// <remarks>
    /// One method and one transition, because that is what the rulebook describes: the call is
    /// made before the card is picked up, so there is no separate accept and no state in which a
    /// holder has taken the card but not yet said anything about it.
    /// <para>
    /// <paramref name="believed"/> is belief in a claim rather than an assertion about the card —
    /// true for "that really is a bat", false for calling the claimant a liar — which is why it
    /// is not called <c>isTrue</c>. The holder is judging a person, not a card they cannot see.
    /// </para>
    /// </remarks>
    public void Call(Guid callerId, bool believed)
    {
        RequirePhase(CockroachPokerPhase.Responding);
        RequireHolder(callerId);
        Resolve(believed, null);
        Pump();
    }

    /// <summary>
    /// Commits the holder to passing the card on, with or without looking at it first.
    /// </summary>
    /// <remarks>
    /// The commitment is what earns the look, and it is irrevocable: after this the phase is
    /// <see cref="CockroachPokerPhase.Passing"/> and <see cref="Call"/> is unreachable. A holder
    /// who could look and then decide whether to call would never call wrong, and the game would
    /// be over.
    /// <para>
    /// Passing blind is a real move rather than a lapse — it is the only way to make a claim you
    /// can honestly say you know nothing about, and the table is told you did it.
    /// </para>
    /// </remarks>
    public void PassItOn(Guid callerId, bool peek)
    {
        RequirePhase(CockroachPokerPhase.Responding);
        RequireHolder(callerId);
        if (!MayPass(callerId))
        {
            throw new GameRuleException("Everyone's seen this one — you have to call it.");
        }

        if (peek)
        {
            // The moment the card becomes visible to them, and it is downstream of a commitment
            // they can no longer take back.
            _pass!.Peekers.Add(callerId);
            Narrate($"{Name(callerId)} has a look.", CockroachPokerLogKind.Peek);
        }
        else
        {
            Narrate($"{Name(callerId)} passes it on without looking.", CockroachPokerLogKind.Peek);
        }

        Phase = CockroachPokerPhase.Passing;
        BeginDecision();
        Pump();
    }

    /// <summary>
    /// Hands the committed card on to somebody who has not held it, with a fresh claim.
    /// </summary>
    /// <remarks>
    /// No claim is ever illegal on rules grounds: it may repeat the claim that came in, it may be
    /// the truth, and it may name a creature somebody else is already three-quarters dead from.
    /// The only rejection is a value outside the eight, which — <see cref="Creature"/> being an
    /// enum — means somebody cast a bad int.
    /// </remarks>
    public void HandOn(Guid callerId, Guid targetId, Creature claim)
    {
        RequirePhase(CockroachPokerPhase.Passing);
        RequireHolder(callerId);
        RequireTarget(callerId, targetId);
        if (_pass!.Visited.Contains(targetId))
        {
            throw new GameRuleException($"{Name(targetId)} has already seen this card — pick someone who hasn't.");
        }

        RequireClaim(claim);
        ApplyHandOn(callerId, targetId, claim, null);
        Pump();
    }

    /// <summary>
    /// Reports that the decision on the clock has run out. Self-checking and idempotent: it acts
    /// only if that exact player is still being waited on past that exact deadline, so a stale or
    /// early fire — a client racing a decision that has already been made — does nothing. Only the
    /// player on the clock ever has a deadline to report, because one is armed only for somebody
    /// who is here.
    /// </summary>
    public void DecisionTimeUp(Guid playerId, DateTimeOffset deadline)
    {
        if (Phase is not (CockroachPokerPhase.Offering or CockroachPokerPhase.Responding or CockroachPokerPhase.Passing))
        {
            return;
        }

        if (WaitingOn != playerId || DecisionDeadline != deadline || _now() < deadline)
        {
            return;
        }

        DecisionDeadline = null;
        AutoPlay(playerId, AutoReason.TimedOut);
        Pump();
    }

    /// <summary>
    /// Back to the lobby with everything cleared, which is also what makes the hands and the
    /// removed ten private again — both are gated on the phase, and the phase has moved.
    /// </summary>
    /// <remarks>
    /// It leaves the room indistinguishable from one nobody has played on yet, apart from the
    /// roster and the feed: those are the two things everybody can see and would notice losing.
    /// <see cref="DecisionTimerSeconds"/> survives on purpose — it is a lobby setting the host
    /// chose, not a fact about the game just finished.
    /// </remarks>
    public void PlayAgain(Guid callerId)
    {
        RequirePhase(CockroachPokerPhase.GameOver);
        RequireHostPowers(callerId);

        _cards.Clear();
        _removed.Clear();
        _order = [];
        _pass = null;
        LastResolution = null;
        LoserId = null;
        Loss = null;
        LosingCreature = null;
        RoundNumber = 0;
        LeaderId = null;
        DecisionDeadline = null;

        // The threshold belongs to the table that sat down, not to the room, so a lobby that has
        // just watched a head-to-head game must not go on advertising five of a creature to the
        // four people now joining it. Back to the number a room has before anybody has dealt.
        SetThreshold = CockroachPokerRules.StandardThreshold;
        Phase = CockroachPokerPhase.Lobby;
        ClearSpectators();
    }

    // ---- The moves, once they are known to be legal ----

    private void ApplyOffer(Guid offererId, Card card, Guid targetId, Creature claim, AutoReason? auto)
    {
        var hand = _cards[offererId].Hand;
        hand.Remove(card);

        var pass = new PassState
        {
            Card = card,
            OffererId = offererId,
            ClaimantId = offererId,
            Claim = claim,
            HolderId = targetId,
        };
        pass.Visited.Add(offererId);
        pass.Peekers.Add(offererId);
        pass.Chain.Add(new ClaimLink(offererId, targetId, claim, ClaimSight.Own));

        _pass = pass;
        Phase = CockroachPokerPhase.Responding;

        Narrate(
            auto is { } why
                ? $"{Because(offererId, why)} slides a card to {Name(targetId)}, calling it {Creatures.WithArticle(claim)}. {Label(why)}"
                : $"{Name(offererId)} slides a card to {Name(targetId)} and calls it {Creatures.WithArticle(claim)}.",
            Category(auto, CockroachPokerLogKind.Claim));

        if (hand.Count == 0)
        {
            // Public — hand counts are — and the game's central tension: from here the next card
            // that lands in front of them ends it.
            Narrate($"{Name(offererId)} has played their last card.", CockroachPokerLogKind.Info);
        }

        NarrateForcedCall(targetId);
        BeginDecision();
    }

    private void ApplyHandOn(Guid holderId, Guid targetId, Creature claim, AutoReason? auto)
    {
        var pass = _pass!;

        // Holding, not looking: a blind passer is visited too, because a physical card is never
        // handed back into a pair of hands it has already been in.
        var sight = pass.Peekers.Contains(holderId) ? ClaimSight.Peeked : ClaimSight.Blind;
        pass.Visited.Add(holderId);
        pass.Chain.Add(new ClaimLink(holderId, targetId, claim, sight));
        pass.ClaimantId = holderId;
        pass.Claim = claim;
        pass.HolderId = targetId;
        Phase = CockroachPokerPhase.Responding;

        Narrate(
            auto is { } why
                ? $"{Because(holderId, why)} slides it to {Name(targetId)}, calling it {Creatures.WithArticle(claim)}. {Label(why)}"
                : $"{Name(holderId)} slides it to {Name(targetId)} and calls it {Creatures.WithArticle(claim)}.",
            Category(auto, CockroachPokerLogKind.Claim));

        NarrateForcedCall(targetId);
        BeginDecision();
    }

    /// <summary>
    /// Turns the card over and puts it in front of whoever the call earned it for.
    /// </summary>
    /// <remarks>
    /// The order of what follows is normative rather than incidental, because the feed is the
    /// only record of what happened and it must read in the order it happened: the declaration
    /// (locked before anyone sees the card), then the card lands, then the reveal, then the set
    /// check, then the danger line, then the lead, then the empty hand.
    /// <para>
    /// <c>_pass</c> is cleared before either loss check, so a finished game can never be holding a
    /// card in flight. Both checks land on the same player — the taker is always the next leader —
    /// so two people can never go out at once and there is no tie to break. Somebody who both
    /// completes a set and empties their hand is reported as the set, which is the louder of the
    /// two and the rulebook's own ordering.
    /// </para>
    /// </remarks>
    private void Resolve(bool believed, AutoReason? auto)
    {
        var pass = _pass!;
        var card = pass.Card;
        var right = CockroachPokerRules.CallIsRight(card.Creature, pass.Claim, believed);
        var taker = CockroachPokerRules.Taker(right, pass.ClaimantId, pass.HolderId);

        // Public, and emitted before the reveal so the feed reads in the order it happened.
        Narrate(
            auto is { } why
                ? believed
                    ? $"{Because(pass.HolderId, why)} says {Name(pass.ClaimantId)} is telling the truth. {Label(why)}"
                    : $"{Because(pass.HolderId, why)} calls {Name(pass.ClaimantId)} a liar. {Label(why)}"
                : believed
                    ? $"{Name(pass.HolderId)} says {Name(pass.ClaimantId)} is telling the truth."
                    : $"{Name(pass.HolderId)} calls {Name(pass.ClaimantId)} a liar.",
            Category(auto, CockroachPokerLogKind.Call));

        _cards[taker].FaceUp.Add(card);
        LastResolution = new Resolution(
            RoundNumber, card, pass.ClaimantId, pass.Claim, pass.HolderId, believed, right, taker, [.. pass.Chain]);
        _pass = null;
        DecisionDeadline = null;

        // THE ONLY LINE IN THE GAME THAT READS THE IN-FLIGHT CARD'S CREATURE, and it runs strictly
        // after the card is in a pile — that is, after it is genuinely face up.
        NarrateReveal(LastResolution);

        // (1) The set, checked the instant the card lands. The taker never gets to lead.
        if (CockroachPokerRules.CompletedSet(PileCreatures(taker), SetThreshold) is { } creature)
        {
            End(taker, LossReason.FourOfAKind, creature);
            return;
        }

        // (2) One short of out, counted on the creature that just landed so the warning fires once
        //     per creature per player and names the one that moved. Public — the piles are on the
        //     table — and emitted before any loss line, so a feed never reads "Bob loses" and only
        //     then "that's Bob's third".
        if (PileCreatures(taker).Count(c => c == card.Creature) == SetThreshold - 1)
        {
            Narrate($"That's {Name(taker)}'s {Ordinal(SetThreshold - 1)} {Creatures.Name(card.Creature)}.",
                CockroachPokerLogKind.Danger);
        }

        // (3) The taker becomes leader, and only then is an empty hand fatal: being out of cards
        //     is not a loss until the lead comes back round to you.
        LeaderId = taker;
        if (_cards[taker].Hand.Count == 0)
        {
            End(taker, LossReason.EmptyHand, null);
            return;
        }

        RoundNumber++;
        Phase = CockroachPokerPhase.Offering;
        BeginDecision();
    }

    /// <summary>
    /// Ends the game, and the only place <see cref="Phase"/> is set to
    /// <see cref="CockroachPokerPhase.GameOver"/> — so <c>SeatsAreFree</c> and
    /// <c>DealsInNewPlayers</c> can never disagree with it about whether the game is finished.
    /// </summary>
    private void End(Guid loserId, LossReason reason, Creature? creature)
    {
        LoserId = loserId;
        Loss = reason;
        LosingCreature = creature;
        DecisionDeadline = null;
        Phase = CockroachPokerPhase.GameOver;

        Narrate(
            reason is LossReason.FourOfAKind
                ? $"{Name(loserId)} takes their {Ordinal(SetThreshold)} {Creatures.Name(creature!.Value)}. {Name(loserId)} loses — everyone else wins."
                : $"{Name(loserId)} has nothing left to give. {Name(loserId)} loses — everyone else wins.",
            CockroachPokerLogKind.Loss);
    }

    // ---- The pump ----

    /// <summary>
    /// Plays on rather than waiting for somebody who isn't here.
    /// </summary>
    /// <remarks>
    /// Much thinner than Flip 7's, and for a structural reason: Cockroach Poker has no cascades.
    /// Every transition needs a human because every transition is a bluff — there is no equivalent
    /// of a dealt action card resolving itself. So this only ever stands in for absent players, and
    /// keeps doing so, because one auto-play hands the lead to whoever took the card, who may also
    /// be away.
    /// <para>
    /// It terminates. Every auto-play while offering spends a hand card or ends the game; every
    /// auto-play while responding resolves the round, spending the card the leader already
    /// committed; every auto-play while passing grows the visited set strictly towards the forced
    /// call, which is bounded by the seat count. Hand cards are finite and never increase, so the
    /// loop is bounded by the deal: 64 rounds, or 54 head to head.
    /// </para>
    /// </remarks>
    private void Pump()
    {
        while (Phase is CockroachPokerPhase.Offering or CockroachPokerPhase.Responding or CockroachPokerPhase.Passing)
        {
            if (WaitingOn is not { } id)
            {
                return;   // defensive: never null in these three phases
            }

            // Nobody is here at all. Freeze exactly where we are: no auto-play, no narration, no
            // state change. A room everyone walked away from must not play itself to a conclusion
            // and pin the loss on somebody who wasn't there. Anyone reconnecting resumes it via
            // OnConnectionChanged; otherwise the janitor sweeps the room after an hour.
            if (!_order.Any(IsConnected))
            {
                DecisionDeadline = null;
                return;
            }

            // Connected isn't enough: the host may have sat out someone whose tab is still open
            // because they walked away from it. The table plays for them just the same.
            if (IsConnected(id) && !IsSittingOut(id))
            {
                ArmDeadline();   // stop: a real person is being asked
                return;
            }

            AutoPlay(id, AutoReason.Away);
        }
    }

    /// <summary>Why the table played somebody's card for them.</summary>
    private enum AutoReason
    {
        Away,
        TimedOut,
    }

    /// <summary>
    /// Plays for somebody who isn't answering — uniformly at random, every time.
    /// </summary>
    /// <remarks>
    /// The uniformity is the point, not laziness. A present player with no read on a claim gets a
    /// coin flip, so a coin flip is exactly what targeting an absent player should be worth. Any
    /// deterministic default is a perfect read: "an away player always believes you" makes them a
    /// free card, and a fixed claim would be a lie seven times in eight. A committed passer who
    /// has already peeked is played the same way, so nothing about the card leaks through the
    /// claim the machine picks.
    /// <para>
    /// Responding always calls and never passes: calling ends the round, while auto-passing would
    /// prolong it and could go on to stall the next player too.
    /// </para>
    /// </remarks>
    private void AutoPlay(Guid id, AutoReason why)
    {
        switch (Phase)
        {
            case CockroachPokerPhase.Offering:
            {
                // Never empty: a leader with no cards lost at the resolution that made them one.
                var hand = _cards[id].Hand;
                var card = hand[_rng.Next(hand.Count)];
                var targets = _order.Where(other => other != id).ToList();
                ApplyOffer(id, card, targets[_rng.Next(targets.Count)], RandomCreature(), why);
                return;
            }

            case CockroachPokerPhase.Responding:
                Resolve(_rng.Next(2) == 0, why);
                return;

            case CockroachPokerPhase.Passing:
            {
                // Never empty: committing to a pass required somewhere to pass it to.
                var targets = EligibleTargets(id);
                ApplyHandOn(id, targets[_rng.Next(targets.Count)], RandomCreature(), why);
                return;
            }
        }
    }

    private Creature RandomCreature() => Creatures.All[_rng.Next(Creatures.All.Count)];

    // ---- The decision clock ----

    /// <summary>
    /// Called on every transition into a state that waits for somebody. It does not arm anything:
    /// whether there is a person to arm it for is <see cref="Pump"/>'s business, and it is asked
    /// again on every connection change.
    /// </summary>
    private void BeginDecision()
    {
        DecisionDeadline = null;
        _decisionSeq++;
    }

    /// <summary>
    /// Starts the clock on the person being waited for, once.
    /// </summary>
    /// <remarks>
    /// The sequence pair is what stops a bystander's reconnect — which pumps the room like any
    /// other connection change — from quietly handing the player on the clock a fresh full-length
    /// deadline every time somebody's wifi hiccups. The one case that <em>does</em> deserve a
    /// re-arm is a room that froze with nobody connected: the freeze clears the deadline, so when
    /// the waited-for player comes back there is nothing left to leave standing.
    /// </remarks>
    private void ArmDeadline()
    {
        if (_armedSeq == _decisionSeq && (DecisionTimerSeconds == 0 || DecisionDeadline is not null))
        {
            return;
        }

        _armedSeq = _decisionSeq;
        DecisionDeadline = DecisionTimerSeconds > 0 ? _now().AddSeconds(DecisionTimerSeconds) : null;
    }

    // ---- Narration ----

    private void NarrateDeal(int dealt)
    {
        // The head-to-head line is fixed prose because the head-to-head deal is: one 64-card deck,
        // ten out, twenty-seven each, every time.
        Narrate(
            _order.Count == MinPlayers
                ? $"Ten cards are set aside face down, unseen. Twenty-seven each — five of one creature and you're out. {Name(LeaderId!.Value)} leads."
                : $"{dealt} cards dealt out — {HandSizes()} each. Four of one creature in front of you and you're out. {Name(LeaderId!.Value)} leads.",
            CockroachPokerLogKind.Info);
    }

    /// <summary>"16", or "10 or 11" when the deck doesn't divide evenly across the seats.</summary>
    private string HandSizes()
    {
        var counts = _order.Select(HandCount).ToList();
        var least = counts.Min();
        var most = counts.Max();
        return least == most ? $"{least}" : $"{least} or {most}";
    }

    /// <summary>
    /// Says so when the chain has run out of room, so the holder is not left hunting for a Pass
    /// button that was never going to be there. Eligibility is arithmetic over public sets and
    /// cannot change mid-chain, so this line can never appear for a reason the table can't see.
    /// </summary>
    private void NarrateForcedCall(Guid holderId)
    {
        if (!MayPass(holderId))
        {
            Narrate($"Everyone's seen it — {Name(holderId)} has to call.", CockroachPokerLogKind.Info);
        }
    }

    /// <summary>
    /// The card, at last. Four phrasings from two independent halves: what it was, which turns on
    /// the claim being true, and who takes it, which turns on the call being right. It also
    /// retroactively marks every claim in the chain — that is a designed channel rather than an
    /// accident, and the reason turning a card over is worth watching.
    /// </summary>
    private void NarrateReveal(Resolution r)
    {
        var truth = r.Card.Creature == r.Claim
            ? $"It really is {Creatures.WithArticle(r.Claim)}"
            : $"It's {Creatures.WithArticle(r.Card.Creature)}, not {Creatures.WithArticle(r.Claim)}";

        var outcome = r.CallWasRight
            ? $"{Name(r.CallerId)} called it right, and {Name(r.ClaimantId)} takes it."
            : $"{Name(r.CallerId)} got it wrong and takes it.";

        Narrate($"{truth} — {outcome}", CockroachPokerLogKind.Reveal);
    }

    /// <summary>
    /// An auto-played line is tagged as one, always. A machine-made decision shows up as a pause
    /// whatever we do, so saying it out loud costs nothing and removes the advantage that would
    /// otherwise go to whoever happened to be watching the feed closely.
    /// </summary>
    private static string Label(AutoReason why) => why is AutoReason.Away ? "(away)" : "(out of time)";

    private string Because(Guid id, AutoReason why) =>
        $"{Name(id)} is {(why is AutoReason.Away ? "away" : "out of time")} —";

    private static string Category(AutoReason? auto, string ifHuman) =>
        auto is null ? ifHuman : CockroachPokerLogKind.Away;

    /// <summary>
    /// Only ever asked for a count one either side of a threshold, and the thresholds are 4 and 5.
    /// The fallback exists so a future house rule cannot make this throw.
    /// </summary>
    private static string Ordinal(int n) => n switch
    {
        3 => "third",
        4 => "fourth",
        5 => "fifth",
        _ => $"{n}th",
    };

    // ---- Internals ----

    /// <summary>
    /// Somebody's pile as bare creatures, which is all the rules ever want of it. Named for the
    /// pile rather than for creatures because <c>Creatures</c> is the printed-names table.
    /// </summary>
    private IEnumerable<Creature> PileCreatures(Guid id) => _cards[id].FaceUp.Select(c => c.Creature);

    private bool IsConnected(Guid id) => Players.FirstOrDefault(p => p.Id == id)?.IsConnected ?? false;

    private bool IsSittingOut(Guid id) => Players.FirstOrDefault(p => p.Id == id)?.SatOutWhilePresent ?? false;

    private string Name(Guid id) => Players.FirstOrDefault(p => p.Id == id)?.Name ?? "A player";

    private void RequirePhase(CockroachPokerPhase phase)
    {
        if (Phase != phase)
        {
            throw new GameRuleException("That move isn't available right now.");
        }
    }

    private void RequireHolder(Guid callerId)
    {
        if (_pass!.HolderId != callerId)
        {
            throw new GameRuleException("That card isn't with you.");
        }
    }

    private void RequireTarget(Guid callerId, Guid targetId)
    {
        if (targetId == callerId)
        {
            throw new GameRuleException("You have to give it to somebody else.");
        }

        if (!_order.Contains(targetId))
        {
            throw new GameRuleException("They're not in this game.");
        }
    }

    private static void RequireClaim(Creature claim)
    {
        if (!Enum.IsDefined(claim))
        {
            throw new GameRuleException("Name one of the eight creatures.");
        }
    }
}
