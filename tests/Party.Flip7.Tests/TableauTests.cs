namespace Party.Flip7.Tests;

/// <summary>The draw-order view keeps live and spent cards interleaved as they landed.</summary>
public class TableauTests
{
    private static string Describe(Tableau t) =>
        string.Join(",", t.InDrawOrder.Select(l => (l.Spent ? "~" : "") + l.Card switch
        {
            NumberCard n => n.Value.ToString(),
            ActionCard a => a.Kind.ToString(),
            _ => "?",
        }));

    [Test]
    public async Task A_spent_card_keeps_its_place()
    {
        var t = new Tableau();
        t.Add(new NumberCard(5));
        t.Add(new ActionCard(ActionKind.SecondChance));
        t.Add(new NumberCard(8));
        t.Spend(new ActionCard(ActionKind.SecondChance));
        t.AddSpent(new NumberCard(5));

        await Assert.That(Describe(t)).IsEqualTo("5,~SecondChance,8,~5");
        await Assert.That(t.Cards.Count).IsEqualTo(2);
        await Assert.That(t.Spent.Count).IsEqualTo(2);
    }

    [Test]
    public async Task A_card_laid_spent_lands_in_sequence()
    {
        var t = new Tableau();
        t.Add(new NumberCard(2));
        t.AddSpent(new ActionCard(ActionKind.FlipThree));
        t.Add(new NumberCard(4));

        await Assert.That(Describe(t)).IsEqualTo("2,~FlipThree,4");
    }

    [Test]
    public async Task Remove_and_clear_keep_the_order_in_step()
    {
        var t = new Tableau();
        t.Add(new NumberCard(1));
        t.Add(new NumberCard(2));
        t.Remove(new NumberCard(1));

        await Assert.That(Describe(t)).IsEqualTo("2");

        t.Clear();
        await Assert.That(t.InDrawOrder).IsEmpty();
    }
}
