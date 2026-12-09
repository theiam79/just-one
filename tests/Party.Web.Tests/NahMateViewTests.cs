using System.Reflection;
using Party.NahMate;
using Party.Web.Services;

namespace Party.Web.Tests;

/// <summary>The web layer's half of the barrier: a viewer's snapshot carries their own chips and nobody else's.</summary>
public class NahMateViewTests
{
    private static readonly Guid Alice = Guid.Parse("00000000-0000-0000-0000-000000000001");
    private static readonly Guid Bob = Guid.Parse("00000000-0000-0000-0000-000000000002");
    private static readonly Guid Carol = Guid.Parse("00000000-0000-0000-0000-000000000003");
    private static readonly Guid Dave = Guid.Parse("00000000-0000-0000-0000-000000000004");

    private sealed class FirstChoice : Random
    {
        public override int Next(int maxValue) => 0;
    }

    /// <summary>Three players; nine removed cards from 3–11, then <paramref name="inPlay"/>. Alice goes first.</summary>
    private static NahMateRoom Started(params int[] inPlay)
    {
        IReadOnlyList<int> deck = [.. Enumerable.Range(3, 9), .. inPlay];
        var room = new NahMateRoom("TEST", () => deck, new FirstChoice());
        foreach (var (id, name) in new[] { (Alice, "Alice"), (Bob, "Bob"), (Carol, "Carol") })
        {
            room.Join(id, name);
            room.PlayerConnected(id);
        }

        room.StartGame(Alice);
        return room;
    }

    [Test]
    public async Task A_seat_has_no_chip_count_on_it()
    {
        var chipy = typeof(NahMatePlayerView).GetProperties()
            .Where(p => p.Name.Contains("Chip", StringComparison.OrdinalIgnoreCase));

        await Assert.That(chipy).IsEmpty();
    }

    [Test]
    public async Task The_only_chips_on_the_view_are_mine_or_gated()
    {
        var chipy = typeof(NahMateView).GetProperties(BindingFlags.Public | BindingFlags.Instance)
            .Select(p => p.Name)
            .Where(n => n.Contains("Chip", StringComparison.OrdinalIgnoreCase))
            .Order();

        await Assert.That(chipy).IsEquivalentTo([nameof(NahMateView.MyChips), nameof(NahMateView.StartingChips)]);
    }

    [Test]
    public async Task Each_viewer_sees_their_own_chips()
    {
        var room = Started(20, 21);
        room.Pass(Alice);
        room.Pass(Bob);

        await Assert.That(NahMateView.Build(room, Alice).MyChips).IsEqualTo(10);
        await Assert.That(NahMateView.Build(room, Carol).MyChips).IsEqualTo(11);
    }

    [Test]
    public async Task A_watcher_has_no_chips_and_no_score()
    {
        var room = Started(20, 21);
        room.Join(Dave, "Dave");

        var view = NahMateView.Build(room, Dave);

        await Assert.That(view.MyChips).IsNull();
        await Assert.That(view.MyScore).IsNull();
        await Assert.That(view.IAmInGame).IsFalse();
        await Assert.That(view.Standings).IsEmpty();
    }

    [Test]
    public async Task Taken_cards_are_public_and_sorted()
    {
        var room = Started(24, 22, 23, 30);
        room.Take(Alice);
        room.Take(Alice);
        room.Take(Alice);

        var bobsView = NahMateView.Build(room, Bob);
        var alice = bobsView.Seat(Alice)!;

        await Assert.That(alice.Cards).IsEquivalentTo([22, 23, 24]);
        await Assert.That(alice.Runs.Count).IsEqualTo(1);
        await Assert.That(alice.CardPoints).IsEqualTo(22);
    }

    [Test]
    public async Task My_score_and_the_cost_of_taking_are_worked_out_for_me()
    {
        var room = Started(22, 24, 23);
        room.Take(Alice);           // 22
        room.Take(Alice);           // 24 — now deciding on 23, which joins them

        var view = NahMateView.Build(room, Alice);

        await Assert.That(view.MyScore).IsEqualTo(22 + 24 - 11);
        await Assert.That(view.MyCostOfTaking).IsEqualTo(-24);
        await Assert.That(view.IAmTurn).IsTrue();
        await Assert.That(view.IMustTake).IsFalse();
    }

    [Test]
    public async Task Seats_are_listed_in_turn_order_then_watchers()
    {
        var room = Started(20, 21);
        room.Join(Dave, "Dave");

        var ids = NahMateView.Build(room, Alice).Players.Select(p => p.Id);

        await Assert.That(ids).IsEquivalentTo([Alice, Bob, Carol, Dave]);
    }

    [Test]
    public async Task Everyone_sees_the_scoreboard_at_the_end()
    {
        var room = Started(20);
        room.Take(Alice);

        var view = NahMateView.Build(room, Bob);

        await Assert.That(view.IsOver).IsTrue();
        await Assert.That(view.Standings.Count).IsEqualTo(3);
        await Assert.That(view.RemovedCards).IsEquivalentTo(Enumerable.Range(3, 9));
    }
}
