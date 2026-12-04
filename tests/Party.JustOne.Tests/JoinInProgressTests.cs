using static Party.JustOne.Tests.TestGame;

namespace Party.JustOne.Tests;

/// <summary>
/// Someone arriving mid-game watches the round they walked into, writes clues from the next one,
/// and goes to the back of the guessing line.
/// </summary>
public class JoinInProgressTests
{
    private static readonly Guid Erin = Guid.Parse("00000000-0000-0000-0000-000000000005");

    private static void Arrive(GameRoom room, Guid id, string name)
    {
        room.Join(id, name);
        room.PlayerConnected(id);
    }

    private static Guid NextRound(GameRoom room)
    {
        room.SkipRound(Alice);
        room.NextRound(Alice);
        return room.Round!.GuesserId;
    }

    [Test]
    public async Task A_joiner_watches_the_round_they_arrive_in()
    {
        var room = Started3();
        Arrive(room, Dave, "Dave");
        room.PickNumber(Alice, 1);

        await Assert.That(room.Round!.ExpectedWriters).DoesNotContain(Dave);
    }

    [Test]
    public async Task A_joiner_writes_clues_from_the_next_round()
    {
        var room = Started3();
        Arrive(room, Dave, "Dave");
        var guesser = NextRound(room);
        room.PickNumber(guesser, 1);

        await Assert.That(room.Players.Single(p => p.Id == Dave).IsSpectator).IsFalse();
        await Assert.That(room.Round!.ExpectedWriters).Contains(Dave);
    }

    [Test]
    public async Task A_joiner_guesses_only_after_everyone_already_playing()
    {
        // Alice guesses round 1 and goes to the back of the line; Dave arrives after her, so he's
        // behind her — Bob, Carol, then Alice again, then Dave.
        var room = Started3();
        Arrive(room, Dave, "Dave");

        var order = new List<Guid> { room.Round!.GuesserId };
        for (var i = 0; i < 4; i++)
        {
            order.Add(NextRound(room));
        }

        await Assert.That(order).IsEquivalentTo(new[] { Alice, Bob, Carol, Alice, Dave }, TUnit.Assertions.Enums.CollectionOrdering.Matching);
    }

    [Test]
    public async Task Joiners_from_the_same_round_queue_in_arrival_order()
    {
        var room = Started3();
        NextRound(room);                 // Bob guessing
        Arrive(room, Dave, "Dave");
        Arrive(room, Erin, "Erin");

        var order = new List<Guid>();
        for (var i = 0; i < 5; i++)
        {
            order.Add(NextRound(room));
        }

        await Assert.That(order).IsEquivalentTo(new[] { Carol, Alice, Bob, Dave, Erin }, TUnit.Assertions.Enums.CollectionOrdering.Matching);
    }

    [Test]
    public async Task A_joiner_who_is_away_waits()
    {
        var room = Started3();
        room.Join(Dave, "Dave");         // never connected
        NextRound(room);

        await Assert.That(room.Players.Single(p => p.Id == Dave).IsSpectator).IsTrue();
    }

    [Test]
    public async Task Someone_who_left_mid_game_is_not_dealt_back_in()
    {
        var room = Started3();
        room.Leave(Carol);               // still connected, but gone
        NextRound(room);

        await Assert.That(room.Players.Single(p => p.Id == Carol).IsSpectator).IsTrue();
    }
}
