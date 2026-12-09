using System.Reflection;
using Party.Core;
using static Party.NahMate.Tests.TestGame;

namespace Party.NahMate.Tests;

/// <summary>Chip totals and the removed nine stay hidden until the last card is taken.</summary>
public class HiddenInformationTests
{
    [Test]
    public async Task Each_player_learns_only_their_own_chips()
    {
        var room = Started(3, 20, 21);
        room.Pass(Alice);

        await Assert.That(room.SecretsFor(Alice).Chips).IsEqualTo(10);
        await Assert.That(room.SecretsFor(Bob).Chips).IsEqualTo(11);
    }

    [Test]
    public async Task Someone_never_dealt_in_has_no_chips()
    {
        var room = Started(3, 20, 21);
        room.Join(Dave, "Dave");

        await Assert.That(room.SecretsFor(Dave).Chips).IsNull();
    }

    [Test]
    public async Task No_public_member_reports_a_chip_count()
    {
        // The two gated doors are the only places chips may appear. Anything else on the room
        // whose name mentions chips is a new door, and a new door needs a reason.
        var allowed = new[] { nameof(NahMateRoom.SecretsFor), nameof(NahMateRoom.StartingChips), nameof(NahMateRoom.Standings) };
        var doors = typeof(NahMateRoom)
            .GetMembers(BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static)
            .Where(m => m is not MethodInfo { IsSpecialName: true })   // property getters are covered by the property
            .Where(m => m.Name.Contains("Chip", StringComparison.OrdinalIgnoreCase))
            .Select(m => m.Name)
            .Except(allowed)
            .ToList();

        await Assert.That(doors).IsEmpty();
    }

    [Test]
    public async Task Standings_and_removed_cards_are_empty_while_playing()
    {
        var room = Started(3, 20, 21);
        room.Take(Alice);

        await Assert.That(room.Standings).IsEmpty();
        await Assert.That(room.RemovedCards).IsEmpty();
    }

    [Test]
    public async Task Everything_is_revealed_at_the_end()
    {
        var room = Started(3, 20);
        room.Take(Alice);

        await Assert.That(room.Standings.Count).IsEqualTo(3);
        await Assert.That(room.RemovedCards).IsEquivalentTo(RemovedFrom(20));
    }

    [Test]
    public async Task Passes_are_not_narrated()
    {
        var room = Started(3, 20, 21);
        var before = room.Feed.Count;

        room.Pass(Alice);
        room.Pass(Bob);

        await Assert.That(room.Feed.Count).IsEqualTo(before);
    }

    [Test]
    public async Task Takes_are_narrated_with_the_chips_that_came_with_them()
    {
        var room = Started(3, 20, 21);
        room.Pass(Alice);
        room.Take(Bob);

        var line = (NarrationEntry)room.Feed[^1];
        await Assert.That(line.Text).IsEqualTo("Bob took 20 and 1 chip.");
        await Assert.That(line.Category).IsEqualTo(NahMateLogKind.Take);
    }
}
