using Bunit;
using Microsoft.AspNetCore.Components;
using Party.Web.Components.Game;
using Party.Web.Services;

namespace Party.Web.Tests.Components;

/// <summary>The rules behind the header's information button, for whichever game is on.</summary>
public class RulesInfoTests
{
    private static IRenderedComponent<RulesInfo> Render(BunitContext ctx, GameType game) =>
        ctx.Render<RulesInfo>(p => p.Add(x => x.Game, game));

    [Test]
    public async Task Every_game_has_rules()
    {
        using var ctx = new BunitContext();
        foreach (var game in Enum.GetValues<GameType>())
        {
            var info = Render(ctx, game);

            await Assert.That(info.Find(".rules-panel h3").TextContent).Contains(GameInfo.For(game).Name);
            await Assert.That(info.FindAll(".rules-list li").Count).IsGreaterThan(0);
        }
    }

    [Test]
    public async Task Clicking_pins_it_and_clicking_again_lets_go()
    {
        using var ctx = new BunitContext();
        var info = Render(ctx, GameType.Flip7);
        await Assert.That(info.FindAll(".pinned")).IsEmpty();

        info.Find(".rules-button").Click();
        await Assert.That(info.FindAll(".pinned")).Count().IsEqualTo(1);

        info.Find(".rules-button").Click();
        await Assert.That(info.FindAll(".pinned")).IsEmpty();
    }

    [Test]
    public async Task Escape_or_a_click_elsewhere_closes_it()
    {
        using var ctx = new BunitContext();
        var info = Render(ctx, GameType.NahMate);

        info.Find(".rules-button").Click();
        info.Find(".rules-info").KeyDown("Escape");
        await Assert.That(info.FindAll(".pinned")).IsEmpty();

        info.Find(".rules-button").Click();
        info.Find(".rules-backdrop").Click();
        await Assert.That(info.FindAll(".pinned")).IsEmpty();
    }

    [Test]
    public async Task The_room_header_shows_it()
    {
        using var ctx = new BunitContext();
        var chrome = ctx.Render<RoomChrome>(p => p
            .Add(x => x.Code, "TEST")
            .Add(x => x.Game, GameType.CockroachPoker)
            .Add(x => x.Logo, (RenderFragment)(b => b.AddContent(0, "Cockroach Poker"))));

        await Assert.That(chrome.Find(".rules-panel").TextContent).Contains("Cockroach Poker");
    }
}
