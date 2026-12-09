using Bunit;
using Party.NahMate;
using Party.Web.Components.Game;
using Party.Web.Services;

namespace Party.Web.Tests.Components;

public class NahMateComponentTests
{
    private static readonly Guid Alice = Guid.Parse("00000000-0000-0000-0000-000000000001");
    private static readonly Guid Bob = Guid.Parse("00000000-0000-0000-0000-000000000002");
    private static readonly Guid Carol = Guid.Parse("00000000-0000-0000-0000-000000000003");

    private sealed class FirstChoice : Random
    {
        public override int Next(int maxValue) => 0;
    }

    /// <summary>Three players, Alice first; nine removed cards from 3–11, then <paramref name="inPlay"/>.</summary>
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

    private static BunitContext Context()
    {
        var ctx = new BunitContext();
        ctx.JSInterop.Mode = JSRuntimeMode.Loose;
        ctx.JSInterop.Setup<bool>("party.getFlag", _ => true).SetResult(false);
        return ctx;
    }

    private static IRenderedComponent<NahMateTurnPanel> Turn(BunitContext ctx, NahMateRoom room, Guid viewer) =>
        ctx.Render<NahMateTurnPanel>(p => p
            .Add(x => x.View, NahMateView.Build(room, viewer))
            .Add(x => x.Act, a => a(room)));

    [Test]
    public async Task Cards_are_sorted_and_grouped_into_runs()
    {
        using var ctx = Context();
        var cards = ctx.Render<NahMateCards>(p => p.Add(x => x.Cards, new[] { 30, 23, 5, 22, 3, 24 }));

        var runs = cards.FindAll(".nmrun")
            .Select(r => string.Join('-', r.QuerySelectorAll(".nmcard").Select(c => c.TextContent)))
            .ToList();

        await Assert.That(runs).IsEquivalentTo(new[] { "3", "5", "22-23-24", "30" });
    }

    [Test]
    public async Task Only_a_runs_lowest_card_is_drawn_as_counting()
    {
        using var ctx = Context();
        var cards = ctx.Render<NahMateCards>(p => p.Add(x => x.Cards, new[] { 22, 23, 24 }));

        var free = cards.FindAll(".nmcard.free").Select(c => c.TextContent).ToList();

        await Assert.That(free).IsEquivalentTo(new[] { "23", "24" });
    }

    [Test]
    public async Task The_decider_gets_both_buttons_and_everyone_else_waits()
    {
        using var ctx = Context();
        var room = Started(20, 21);

        var mine = Turn(ctx, room, Alice);
        var theirs = Turn(ctx, room, Bob);

        await Assert.That(mine.FindAll(".nmactions button").Count).IsEqualTo(2);
        await Assert.That(theirs.FindAll(".nmactions button")).IsEmpty();
        await Assert.That(theirs.Find(".waiting").TextContent).Contains("Alice is deciding");
    }

    [Test]
    public async Task Nah_is_disabled_once_you_are_out_of_chips()
    {
        using var ctx = Context();
        var room = Started(20, 21);
        for (var i = 0; i < 11; i++)
        {
            room.Pass(Alice);
            room.Pass(Bob);
            room.Pass(Carol);
        }

        var panel = Turn(ctx, room, Alice);
        var nah = panel.FindAll(".nmactions button")[1];

        await Assert.That(nah.HasAttribute("disabled")).IsTrue();
        await Assert.That(panel.Markup).Contains("you have to take it");
    }

    [Test]
    public async Task Pressing_take_takes_the_card()
    {
        using var ctx = Context();
        var room = Started(20, 21);

        Turn(ctx, room, Alice).FindAll(".nmactions button")[0].Click();

        await Assert.That(room.CardsOf(Alice)).IsEquivalentTo(new[] { 20 });
    }

    [Test]
    public async Task The_table_shows_everyone_else_and_no_chip_counts()
    {
        using var ctx = Context();
        var room = Started(20, 21);
        room.Pass(Alice);
        room.Take(Bob);

        var table = ctx.Render<NahMateTable>(p => p.Add(x => x.View, NahMateView.Build(room, Alice)));

        var names = table.FindAll(".nmseat .player-name").Select(n => n.TextContent).ToList();
        await Assert.That(names).IsEquivalentTo(new[] { "Bob", "Carol" });
        await Assert.That(table.Markup).DoesNotContain("chip");
    }

    [Test]
    public async Task The_result_lists_everyone_best_first_with_their_chips()
    {
        using var ctx = Context();
        var room = Started(20);
        room.Take(Alice);

        var result = ctx.Render<NahMateResultPanel>(p => p
            .Add(x => x.View, NahMateView.Build(room, Bob))
            .Add(x => x.Act, _ => { })
            .Add(x => x.OnSwitchGame, _ => { }));

        var names = result.FindAll(".nmstanding .player-name").Select(n => n.TextContent).ToList();
        await Assert.That(names[2]).IsEqualTo("Alice");
        await Assert.That(result.Find("h2").TextContent).IsEqualTo("Bob and Carol share the win!");
        await Assert.That(result.FindAll(".nmremoved .nmcard").Count).IsEqualTo(9);
    }
}
