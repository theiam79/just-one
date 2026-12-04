using static Party.Flip7.Tests.TestGame;

namespace Party.Flip7.Tests;

/// <summary>
/// Whole games played by bots on real shuffled decks, as a guard against anything that could
/// stall or throw over thousands of moves — and as a readout of how the levels compare, for tuning.
/// Seeded, so every run plays the same games.
/// </summary>
public class BotSimulationTests
{
    /// <summary>How each kind of bot fared across the simulated games.</summary>
    private sealed record Stats(string Label)
    {
        public int Rounds { get; set; }
        public int Busts { get; set; }
        public int Points { get; set; }
        public int Wins { get; set; }
        public double BustRate => Rounds == 0 ? 0 : (double)Busts / Rounds;
        public double PointsPerRound => Rounds == 0 ? 0 : (double)Points / Rounds;
    }

    /// <summary>
    /// Plays one game to the end: Alice hosts and auto-plays to 25 points; the bots play
    /// themselves through <see cref="Flip7Room.StepBot"/>, as the web driver would.
    /// </summary>
    private static (Flip7Room Room, Dictionary<Guid, string> Bots) PlayGame(int seed, params BotLevel[] levels) =>
        Play(seed, room => levels.ToDictionary(level => room.AddBot(Alice, level), level => level.ToString()));

    private static (Flip7Room Room, Dictionary<Guid, string> Bots) PlayGame(int seed, params BotPersona[] personas) =>
        Play(seed, room => personas.ToDictionary(persona => room.AddPersona(Alice, persona.Id), persona => persona.Name));

    /// <param name="seat">Seats the bots and labels each one for the tally.</param>
    private static (Flip7Room Room, Dictionary<Guid, string> Bots) Play(int seed, Func<Flip7Room, Dictionary<Guid, string>> seat)
    {
        var room = Flip7Room.Standard("SIM", new Random(seed));
        room.Join(Alice, "Alice");
        room.PlayerConnected(Alice);
        room.SetAutoPlay(Alice, new AutoPlayPreference(AutoPlayMode.UntilScore, 25));
        var bots = seat(room);
        room.StartGame(Alice);

        for (var moves = 0; room.Phase is not Flip7Phase.GameOver; moves++)
        {
            if (moves > 20_000)
            {
                throw new InvalidOperationException($"Seed {seed}: the game never finished.");
            }

            if (room.WaitingOnBot)
            {
                room.StepBot();
            }
            else if (room.Phase is Flip7Phase.RoundResult)
            {
                Tally?.Invoke(room, bots);
                room.NextRound(Alice);
            }
            else if (room.PendingChoice is { } choice && choice.ChooserId == Alice)
            {
                room.ChooseTarget(Alice, room.LegalChoiceTargets[0]);
            }
            else
            {
                throw new InvalidOperationException($"Seed {seed}: stalled in {room.Phase} on {room.Round?.CurrentPlayerId}.");
            }
        }

        Tally?.Invoke(room, bots);
        return (room, bots);
    }

    /// <summary>Set by a test that wants each finished round's results.</summary>
    [ThreadStatic]
    private static Action<Flip7Room, Dictionary<Guid, string>>? Tally;

    [Test]
    [Arguments(BotLevel.Cautious, BotLevel.Balanced, BotLevel.Greedy, BotLevel.Shark)]
    [Arguments(BotLevel.Random, BotLevel.Wildcard, BotLevel.Random, BotLevel.Wildcard)]
    [Arguments(BotLevel.Greedy, BotLevel.Greedy)]
    public async Task Bots_play_whole_games_to_a_winner_without_stalling(BotLevel[] levels)
    {
        for (var seed = 0; seed < 25; seed++)
        {
            var (room, _) = PlayGame(seed, levels);

            await Assert.That(room.Winner).IsNotNull();
        }
    }

    [Test]
    public async Task Personas_play_whole_games_to_a_winner_without_stalling()
    {
        for (var seed = 0; seed < 25; seed++)
        {
            var (room, _) = PlayGame(seed, [.. BotPersona.All]);

            await Assert.That(room.Winner).IsNotNull();
        }
    }

    [Test]
    public async Task The_levels_play_to_character()
    {
        var stats = Simulate(200, seed => PlayGame(seed, BotLevel.Cautious, BotLevel.Balanced, BotLevel.Greedy, BotLevel.Shark));

        // The one ordering that defines the levels: how readily each one busts.
        await Assert.That(stats["Cautious"].BustRate).IsLessThan(stats["Balanced"].BustRate);
        await Assert.That(stats["Balanced"].BustRate).IsLessThan(stats["Greedy"].BustRate);
    }

    [Test]
    public async Task The_personas_play_to_character()
    {
        var stats = Simulate(200, seed => PlayGame(seed, [.. BotPersona.All]));

        // The two extremes of the cast, which should never be mistaken for each other.
        await Assert.That(stats[BotPersona.Mabel.Name].BustRate).IsLessThan(stats[BotPersona.Lou.Name].BustRate);
        await Assert.That(stats[BotPersona.Mabel.Name].BustRate).IsLessThan(stats[BotPersona.Professor.Name].BustRate);
    }

    /// <summary>Plays the games, tallies every bot by its label, and prints the table — the readout for tuning.</summary>
    private static Dictionary<string, Stats> Simulate(int games, Action<int> play)
    {
        var stats = new Dictionary<string, Stats>();
        Stats For(string label) => stats.TryGetValue(label, out var s) ? s : stats[label] = new Stats(label);

        Tally = (room, bots) =>
        {
            if (room.Phase is Flip7Phase.GameOver)
            {
                if (room.Winner is { } winner && bots.TryGetValue(winner, out var won))
                {
                    For(won).Wins++;
                }

                return;
            }

            foreach (var (id, label) in bots)
            {
                var s = For(label);
                s.Rounds++;
                s.Busts += room.Round![id].Status == RoundStatus.Busted ? 1 : 0;
                s.Points += room.RoundScores[^1].GetValueOrDefault(id);
            }
        };

        try
        {
            for (var seed = 0; seed < games; seed++)
            {
                play(seed);
            }
        }
        finally
        {
            Tally = null;
        }

        foreach (var s in stats.Values)
        {
            Console.WriteLine($"{s.Label,-14} rounds {s.Rounds,5}  bust {s.BustRate,6:P1}  pts/round {s.PointsPerRound,5:F1}  wins {s.Wins,3}");
        }

        return stats;
    }
}
