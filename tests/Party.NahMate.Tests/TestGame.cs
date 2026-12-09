namespace Party.NahMate.Tests;

/// <summary>Builders for Nah Mate rooms in known states.</summary>
/// <remarks>
/// Decks are stacked, not seeded: a test names the cards that will be played, in order, and the
/// nine removed cards are padded from numbers it didn't mention. Players are connected, because
/// a disconnected player is played for and would play the test for you.
/// </remarks>
internal static class TestGame
{
    public static readonly Guid Alice = Guid.Parse("00000000-0000-0000-0000-000000000001");
    public static readonly Guid Bob = Guid.Parse("00000000-0000-0000-0000-000000000002");
    public static readonly Guid Carol = Guid.Parse("00000000-0000-0000-0000-000000000003");
    public static readonly Guid Dave = Guid.Parse("00000000-0000-0000-0000-000000000004");
    public static readonly Guid Erin = Guid.Parse("00000000-0000-0000-0000-000000000005");
    public static readonly Guid Frank = Guid.Parse("00000000-0000-0000-0000-000000000006");
    public static readonly Guid Gina = Guid.Parse("00000000-0000-0000-0000-000000000007");
    public static readonly Guid Hank = Guid.Parse("00000000-0000-0000-0000-000000000008");

    public static readonly IReadOnlyList<(Guid Id, string Name)> Seats =
    [
        (Alice, "Alice"), (Bob, "Bob"), (Carol, "Carol"), (Dave, "Dave"),
        (Erin, "Erin"), (Frank, "Frank"), (Gina, "Gina"), (Hank, "Hank"),
    ];

    /// <summary>A Random that always takes the first option, so Alice always goes first.</summary>
    public sealed class FirstChoice : Random
    {
        public override int Next(int maxValue) => 0;
    }

    /// <summary>A clock the test moves by hand.</summary>
    public sealed class TestClock
    {
        public DateTimeOffset Now { get; set; } = new(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);

        public DateTimeOffset Read() => Now;

        public void Advance(TimeSpan by) => Now += by;
    }

    /// <summary>
    /// A deck whose played cards are exactly <paramref name="inPlay"/>, in order, after nine
    /// removed cards drawn from the numbers the test didn't use.
    /// </summary>
    public static Func<IReadOnlyList<int>> Deck(params int[] inPlay)
    {
        var removed = NahMateDeck.All().Except(inPlay).Take(NahMateDeck.Removed);
        IReadOnlyList<int> deck = [.. removed, .. inPlay];
        return () => deck;
    }

    /// <summary>The cards the stacked deck removed, for tests about the reveal.</summary>
    public static IReadOnlyList<int> RemovedFrom(params int[] inPlay) =>
        [.. NahMateDeck.All().Except(inPlay).Take(NahMateDeck.Removed)];

    /// <summary>A lobby with the first <paramref name="players"/> seats joined and connected.</summary>
    public static NahMateRoom Lobby(int players, Func<IReadOnlyList<int>>? deck = null, TestClock? clock = null)
    {
        var room = new NahMateRoom(
            "TEST",
            deck ?? NahMateDeck.Shuffled(new Random(1)),
            new FirstChoice(),
            clock is null ? null : clock.Read);
        foreach (var (id, name) in Seats.Take(players))
        {
            room.Join(id, name);
            room.PlayerConnected(id);
        }

        return room;
    }

    /// <summary>A started game. Alice is first to decide on the first card of <paramref name="inPlay"/>.</summary>
    public static NahMateRoom Started(int players, params int[] inPlay)
    {
        var room = Lobby(players, inPlay.Length == 0 ? null : Deck(inPlay));
        room.StartGame(Alice);
        return room;
    }

    public static int ChipsOf(NahMateRoom room, Guid id) => room.SecretsFor(id).Chips!.Value;
}
