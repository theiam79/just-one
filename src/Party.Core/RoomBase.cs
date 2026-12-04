namespace Party.Core;

/// <summary>
/// The roster every room has, whatever is being played on it: who is here, who is the host,
/// who is watching, and who has wandered off.
/// </summary>
/// <remarks>
/// Deliberately not a universal game: there is no shared phase, no shared score, and no shared
/// notion of a round. Just One's phases mean nothing to a push-your-luck flip/bust/stay loop
/// and vice versa, so each game keeps its own state machine and this owns only the seats.
/// <para>
/// The connection handling is the fiddly part and the reason this is worth sharing. The bench
/// is <em>sticky</em>: it lifts while a player is genuinely connected and re-arms the moment
/// they drop, so a flaky circuit can't quietly deal them back in.
/// </para>
/// </remarks>
public abstract class RoomBase(string code)
{
    private readonly List<Player> _players = [];
    private readonly List<FeedEntry> _feed = [];
    private long _feedSeq;

    public const int MaxNameLength = 20;

    /// <summary>Longest a single chat message may be; anything over is trimmed to fit.</summary>
    public const int MaxChatLength = 500;

    /// <summary>How many recent feed lines a room keeps. Old ones scroll off — the feed is ephemeral.</summary>
    private const int FeedHistory = 300;

    public string Code { get; } = code;

    public IReadOnlyList<Player> Players => _players;

    public Player? Host => _players.FirstOrDefault(p => p.IsHost);

    /// <summary>
    /// The room's one feed, oldest first: chat and the game's play-by-play in a single stream.
    /// Shared by every game — chat is just people talking, and a game drops its narration in
    /// alongside so both scroll together. Never cleared per round; old lines fall off the end.
    /// </summary>
    public IReadOnlyList<FeedEntry> Feed => _feed;

    /// <summary>
    /// Posts a chat message from someone in the room. Blank messages are ignored and over-long
    /// ones are trimmed, so this never rejects a real attempt to talk — anyone seated or watching
    /// can chat.
    /// </summary>
    public void PostChat(Guid callerId, string text)
    {
        var sender = GetPlayer(callerId);   // must be in the room to talk in it
        text = text.Trim();
        if (text.Length == 0)
        {
            return;
        }

        if (text.Length > MaxChatLength)
        {
            text = text[..MaxChatLength];
        }

        Append(new ChatEntry(_feedSeq, sender.Id, sender.Name, text));
    }

    /// <summary>
    /// Drops a line of game narration into the feed — the play-by-play, shown apart from chat but
    /// in the same stream. The game names the category; the UI styles by it.
    /// </summary>
    protected void Narrate(string text, string category = "info") =>
        Append(new NarrationEntry(_feedSeq, text, category));

    private void Append(FeedEntry entry)
    {
        _feed.Add(entry);
        _feedSeq++;
        if (_feed.Count > FeedHistory)
        {
            _feed.RemoveAt(0);
        }
    }

    /// <summary>Fewest players this game will start with.</summary>
    protected abstract int MinSeats { get; }

    /// <summary>Most seats this game's table holds.</summary>
    protected abstract int MaxSeats { get; }

    /// <summary>
    /// Whether someone arriving right now is dealt in. When false they watch until the next
    /// game — which is every game's answer to "you can't join a hand already in progress".
    /// </summary>
    protected abstract bool DealsInNewPlayers { get; }

    /// <summary>
    /// Whether a player leaving gives up their seat outright. While a game is running the seat
    /// is kept, because scores and history still point at it.
    /// </summary>
    protected abstract bool SeatsAreFree { get; }

    /// <summary>
    /// Called when a player stops being expected to do anything — they left, or the host sat
    /// them out — while a game is in progress. Each game unblocks itself here: Just One stops
    /// waiting on their clue, Flip 7 banks their line so the turn can move on.
    /// </summary>
    protected virtual void OnPlayerSidelined(Guid id)
    {
    }

    /// <summary>
    /// Called after a player's connection count changes. A turn-based game uses this to play on
    /// rather than stall on someone who has gone.
    /// </summary>
    protected virtual void OnConnectionChanged(Guid id)
    {
    }

    public Player Join(Guid id, string name)
    {
        name = name.Trim();
        if (name.Length > MaxNameLength)
        {
            name = name[..MaxNameLength];
        }

        var existing = _players.FirstOrDefault(p => p.Id == id);
        if (existing is not null)
        {
            existing.HasLeft = false;   // they've come back to the seat they left
            if (name.Length > 0)
            {
                existing.Name = name;
            }

            return existing;
        }

        if (name.Length == 0)
        {
            throw new GameRuleException("Enter a name first.");
        }

        if (_players.Count >= MaxSeats)
        {
            throw new GameRuleException($"This room is full ({MaxSeats} players max).");
        }

        var player = new Player
        {
            Id = id,
            Name = name,
            IsHost = _players.Count == 0,
            IsSpectator = !DealsInNewPlayers,
        };
        _players.Add(player);
        return player;
    }

    /// <summary>
    /// Seats a computer-controlled player. The game decides when that's allowed and drives the
    /// seat itself; this only enforces what every seat obeys — the table's size.
    /// </summary>
    protected Player AddBotSeat(Guid id, string name)
    {
        if (_players.Count >= MaxSeats)
        {
            throw new GameRuleException($"This room is full ({MaxSeats} players max).");
        }

        var bot = new Player { Id = id, Name = name, IsBot = true, IsSpectator = !DealsInNewPlayers };
        _players.Add(bot);
        return bot;
    }

    /// <summary>Whether any real person is here to watch. Bots wait for one rather than play to an empty room.</summary>
    protected bool AnyHumanConnected => _players.Any(p => !p.IsBot && p.IsConnected);

    /// <summary>
    /// Takes on an existing roster when a room switches games: the same people, the same host, a
    /// clean slate otherwise. Seats up to this game's limit; anyone over it watches until a seat
    /// frees. Connection is re-established as each player's circuit re-opens on the new game.
    /// </summary>
    public void AdoptRoster(IReadOnlyList<Player> incoming)
    {
        // Bots belong to the game that seated them; the next game may not know how to play them.
        foreach (var p in incoming.Where(p => !p.IsBot))
        {
            var seated = DealsInNewPlayers && _players.Count(q => !q.IsSpectator) < MaxSeats;
            _players.Add(new Player
            {
                Id = p.Id,
                Name = p.Name,
                IsHost = p.IsHost,
                IsSpectator = !seated,
            });
        }
    }

    public void Leave(Guid id)
    {
        var player = _players.FirstOrDefault(p => p.Id == id);
        if (player is null)
        {
            return;
        }

        if (SeatsAreFree || player.IsSpectator)
        {
            _players.Remove(player);
        }
        else
        {
            // Mid-game: keep the seat (scores still point at it) but stop expecting anything.
            player.IsSpectator = true;
            player.HasLeft = true;
            OnPlayerSidelined(id);
        }

        if (player.IsHost)
        {
            player.IsHost = false;
            // Never a bot: it can't press anything a host needs to press.
            var next = _players.FirstOrDefault(p => !p.IsSpectator && !p.IsBot) ?? _players.FirstOrDefault(p => !p.IsBot);
            if (next is not null)
            {
                next.IsHost = true;
            }
        }
    }

    /// <summary>
    /// Sits a player out so the host doesn't have to work around them every round.
    /// </summary>
    /// <remarks>
    /// Two flavours, decided by whether they're connected. An <em>away</em> player's bench is
    /// sticky — it lifts while they're actually connected and re-arms if they drop again — and
    /// clears once a new game starts with them present. A player who is still connected (the
    /// tab is open but nobody's there) can't be judged by their connection, so their bench lasts
    /// until they say they're back via <see cref="ReturnFromBench"/>, across games if need be.
    /// </remarks>
    public void BenchPlayer(Guid callerId, Guid targetId)
    {
        RequireHostPowers(callerId);
        var player = _players.FirstOrDefault(p => p.Id == targetId)
            ?? throw new GameRuleException("That player isn't in this room.");

        if (player.IsBot)
        {
            throw new GameRuleException("Bots are never away — remove it in the lobby instead.");
        }

        if (player.IsSpectator)
        {
            throw new GameRuleException("They're already sitting out.");
        }

        player.IsSpectator = true;
        player.BenchedForInactivity = true;
        player.SatOutWhilePresent = player.IsConnected;
        OnPlayerSidelined(targetId);
    }

    /// <summary>
    /// Lifts a bench: the player saying they're back, or the host dealing them back in. They play
    /// again from the next round, exactly as a reconnecting away player does.
    /// </summary>
    public void ReturnFromBench(Guid callerId, Guid targetId)
    {
        if (callerId != targetId)
        {
            RequireHostPowers(callerId);
        }

        var player = GetPlayer(targetId);
        if (!player.BenchedForInactivity)
        {
            throw new GameRuleException("They're not sitting out.");
        }

        player.BenchedForInactivity = false;
        player.SatOutWhilePresent = false;
        player.IsSpectator = false;
        OnConnectionChanged(targetId);
    }

    public void PlayerConnected(Guid id)
    {
        var player = _players.FirstOrDefault(p => p.Id == id);
        if (player is null)
        {
            return;
        }

        player.ConnectionCount++;
        if (player.BenchedForInactivity && !player.SatOutWhilePresent)
        {
            // They're back — playing again from the next round. The bench decision itself is
            // kept so a brief reconnect doesn't discard it; it re-arms below if they drop again,
            // and ClearSpectators retires it once a new game starts with them here.
            player.IsSpectator = false;
        }

        OnConnectionChanged(id);
    }

    public void PlayerDisconnected(Guid id)
    {
        var player = _players.FirstOrDefault(p => p.Id == id);
        if (player is null || player.ConnectionCount == 0)
        {
            return;
        }

        player.ConnectionCount--;
        if (player.BenchedForInactivity && !player.IsConnected)
        {
            // Away again, and the host already sat them out: don't make them re-do it.
            player.IsSpectator = true;
        }

        OnConnectionChanged(id);
    }

    /// <summary>
    /// Whether a new game would leave this player sitting out: benched and still away, or sat out
    /// at the screen and not yet back.
    /// </summary>
    protected static bool StaysBenched(Player p) =>
        p.BenchedForInactivity && (!p.IsConnected || p.SatOutWhilePresent);

    /// <summary>
    /// A watcher a game that deals people in between rounds should seat: here, watching, and
    /// watching only because they arrived mid-game. Not someone sat out, not someone whose seat
    /// was kept after they left, and never a bot.
    /// </summary>
    protected static bool IsWaitingToJoin(Player p) =>
        p.IsSpectator && !p.IsBot && !p.HasLeft && p.IsConnected && !p.BenchedForInactivity;

    /// <summary>
    /// Moves a player's seat to just before another's. Seat order is what turn rotations walk, so
    /// this is how a game puts a newcomer at the back of the line.
    /// </summary>
    protected void MoveSeatBefore(Guid id, Guid beforeId)
    {
        var player = _players.FirstOrDefault(p => p.Id == id);
        if (player is null || id == beforeId || !_players.Any(p => p.Id == beforeId))
        {
            return;
        }

        _players.Remove(player);
        _players.Insert(_players.FindIndex(p => p.Id == beforeId), player);
    }

    /// <summary>Everyone who would be dealt into a game starting now.</summary>
    protected IEnumerable<Player> Seated => _players.Where(p => !p.IsSpectator);

    /// <summary>
    /// Brings spectators in as players for a new game — except anyone benched for inactivity
    /// who is still away, who stays out until they actually come back. Players who are back
    /// have their bench retired, so the next game is a clean slate for them.
    /// </summary>
    protected void ClearSpectators()
    {
        var seated = 0;
        foreach (var p in _players)
        {
            if (StaysBenched(p))
            {
                continue;   // still away-benched; keeps watching and doesn't fill a seat
            }

            // Seat up to the table's limit; anyone over it keeps watching. Normally Join already
            // caps the roster, but a room switched from a bigger game can arrive over the limit.
            p.IsSpectator = seated >= MaxSeats;
            p.BenchedForInactivity = false;
            p.SatOutWhilePresent = false;
            p.HasLeft = false;
            if (!p.IsSpectator)
            {
                seated++;
            }
        }
    }

    /// <summary>Refuses to start a game nobody could actually play.</summary>
    protected void RequireEnoughPlayers()
    {
        // Players benched while away sit the next game out, so they don't count towards the
        // minimum — otherwise a "full" room could start a game nobody can actually play.
        if (_players.Count(p => !StaysBenched(p)) < MinSeats)
        {
            throw new GameRuleException($"Need at least {MinSeats} players to start.");
        }
    }

    protected Player GetPlayer(Guid id) =>
        _players.FirstOrDefault(p => p.Id == id) ?? throw new GameRuleException("You're not in this room.");

    /// <summary>Anyone actually playing, as opposed to watching.</summary>
    protected void RequireSeated(Guid callerId)
    {
        if (GetPlayer(callerId).IsSpectator)
        {
            throw new GameRuleException("Spectators can't do that — you're in next game!");
        }
    }

    /// <summary>
    /// Whether this caller may use a host power right now: they're the host, or the host is
    /// away so anyone may drive rather than let the game stall. False for a stranger.
    /// </summary>
    public bool CanActAsHost(Guid callerId)
    {
        var caller = _players.FirstOrDefault(p => p.Id == callerId);
        if (caller is null)
        {
            return false;
        }

        if (caller.IsHost)
        {
            return true;
        }

        var host = Host;
        return host is null || !host.IsConnected;
    }

    /// <summary>Host-only, but if the host is disconnected anyone may drive so the game never stalls.</summary>
    protected void RequireHostPowers(Guid callerId)
    {
        GetPlayer(callerId);   // must at least be in the room
        if (CanActAsHost(callerId))
        {
            return;
        }

        throw new GameRuleException($"Only the host ({Host!.Name}) can do that.");
    }
}
