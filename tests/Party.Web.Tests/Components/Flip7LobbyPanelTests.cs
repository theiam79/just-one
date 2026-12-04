using Bunit;
using Party.Flip7;
using Party.Web.Components.Game;
using Party.Web.Services;

namespace Party.Web.Tests.Components;

/// <summary>The lobby is where a host seats bots: pick a level, add, and the table fills.</summary>
public class Flip7LobbyPanelTests
{
    private static readonly Guid Alice = Guid.Parse("00000000-0000-0000-0000-000000000001");
    private static readonly Guid Bob = Guid.Parse("00000000-0000-0000-0000-000000000002");

    private static Flip7Room Lobby()
    {
        var room = new Flip7Room("TEST", _ => [], new Random(42));
        room.Join(Alice, "Alice");
        room.Join(Bob, "Bob");
        room.PlayerConnected(Alice);
        room.PlayerConnected(Bob);
        return room;
    }

    private static IRenderedComponent<Flip7LobbyPanel> Render(BunitContext ctx, Flip7Room room, Guid viewer) =>
        ctx.Render<Flip7LobbyPanel>(p => p
            .Add(x => x.View, Flip7View.Build(room, viewer))
            .Add(x => x.Act, a => a(room)));

    private static IEnumerable<BotLevel?> BotLevels(Flip7Room room) =>
        room.Players.Where(p => p.IsBot).Select(p => room.BotLevelOf(p.Id));

    [Test]
    public async Task The_host_adds_a_balanced_bot_by_default()
    {
        using var ctx = new BunitContext();
        var room = Lobby();

        Render(ctx, room, Alice).Find(".bot-option button").Click();

        await Assert.That(BotLevels(room)).IsEquivalentTo(new BotLevel?[] { BotLevel.Balanced });
    }

    [Test]
    public async Task The_host_picks_the_level_before_adding()
    {
        using var ctx = new BunitContext();
        var room = Lobby();
        var panel = Render(ctx, room, Alice);

        panel.Find(".bot-option select").Change("Wildcard");
        panel.Find(".bot-option button").Click();

        await Assert.That(BotLevels(room)).IsEquivalentTo(new BotLevel?[] { BotLevel.Wildcard });
        await Assert.That(panel.Markup).Contains("afresh every round");
    }

    [Test]
    public async Task Every_level_is_offered()
    {
        using var ctx = new BunitContext();

        var options = Render(ctx, Lobby(), Alice).FindAll(".bot-option option").Select(o => o.GetAttribute("value") ?? "");

        await Assert.That(options).IsEquivalentTo(Enum.GetNames<BotLevel>());
    }

    [Test]
    public async Task Only_the_host_gets_the_bot_controls()
    {
        using var ctx = new BunitContext();

        await Assert.That(Render(ctx, Lobby(), Bob).FindAll(".bot-option")).IsEmpty();
    }

    [Test]
    public async Task A_full_table_cant_take_another_bot()
    {
        using var ctx = new BunitContext();
        var room = Lobby();
        while (room.Players.Count < Flip7Room.MaxPlayers)
        {
            room.AddBot(Alice, BotLevel.Balanced);
        }

        await Assert.That(Render(ctx, room, Alice).Find(".bot-option button").HasAttribute("disabled")).IsTrue();
    }
}
