using static Party.Flip7.Tests.TestGame;

namespace Party.Flip7.Tests;

/// <summary>
/// Whole games played by bots on real shuffled decks, as a guard against anything that could
/// stall or throw over thousands of moves — and as a readout of how the levels compare, for tuning.
/// Seeded, so every run plays the same games.
/// </summary>
public class BotSimulationTests
{
    /// <summary>How each level fared across the simulated games.</summary>
    private sealed record LevelStats(BotLevel Level)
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
    private static (Flip7Room Room, Dictionary<Guid, BotLevel> Bots) PlayGame(int seed, params BotLevel[] levels)
    {
        var room = Flip7Room.Standard("SIM", new Random(seed));
        room.Join(Alice, "Alice");
        room.PlayerConnected(Alice);
        room.SetAutoPlay(Alice, new AutoPlayPreference(AutoPlayMode.UntilScore, 25));
        var bots = levels.ToDictionary(level => room.AddBot(Alice, level), level => level);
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
    private static Action<Flip7Room, Dictionary<Guid, BotLevel>>? Tally;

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
    public async Task The_levels_play_to_character()
    {
        var stats = BotProfile.Concrete.ToDictionary(level => level, level => new LevelStats(level));
        Tally = (room, bots) =>
        {
            if (room.Phase is Flip7Phase.GameOver)
            {
                if (room.Winner is { } winner && bots.TryGetValue(winner, out var won))
                {
                    stats[won].Wins++;
                }

                return;
            }

            foreach (var (id, level) in bots)
            {
                var s = stats[level];
                s.Rounds++;
                s.Busts += room.Round![id].Status == RoundStatus.Busted ? 1 : 0;
                s.Points += room.RoundScores[^1].GetValueOrDefault(id);
            }
        };

        try
        {
            for (var seed = 0; seed < 200; seed++)
            {
                PlayGame(seed, BotLevel.Cautious, BotLevel.Balanced, BotLevel.Greedy, BotLevel.Shark);
            }
        }
        finally
        {
            Tally = null;
        }

        foreach (var s in stats.Values)
        {
            Console.WriteLine($"{s.Level,-9} rounds {s.Rounds,5}  bust {s.BustRate,6:P1}  pts/round {s.PointsPerRound,5:F1}  wins {s.Wins,3}");
        }

        // The one ordering that defines the levels: how readily each one busts.
        await Assert.That(stats[BotLevel.Cautious].BustRate).IsLessThan(stats[BotLevel.Balanced].BustRate);
        await Assert.That(stats[BotLevel.Balanced].BustRate).IsLessThan(stats[BotLevel.Greedy].BustRate);
    }
}
