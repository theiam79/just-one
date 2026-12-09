namespace Party.NahMate.Tests;

public class RulesTests
{
    [Test]
    [Arguments(3, 11)]
    [Arguments(4, 11)]
    [Arguments(5, 11)]
    [Arguments(6, 9)]
    [Arguments(7, 7)]
    public async Task Starting_chips_depend_on_the_table(int players, int chips)
    {
        await Assert.That(NahMateRules.StartingChips(players)).IsEqualTo(chips);
    }

    [Test]
    public async Task The_deck_is_every_number_from_3_to_35()
    {
        await Assert.That(NahMateDeck.All()).IsEquivalentTo(Enumerable.Range(3, 33));
        await Assert.That(NahMateDeck.Shuffled(new Random(7))().Order()).IsEquivalentTo(Enumerable.Range(3, 33));
    }

    [Test]
    public async Task Cards_split_into_sorted_runs()
    {
        var runs = NahMateRules.Runs([30, 23, 5, 22, 3, 24]);

        await Assert.That(runs.Count).IsEqualTo(4);
        await Assert.That(runs[0]).IsEquivalentTo([3]);
        await Assert.That(runs[1]).IsEquivalentTo([5]);
        await Assert.That(runs[2]).IsEquivalentTo([22, 23, 24]);
        await Assert.That(runs[3]).IsEquivalentTo([30]);
    }

    [Test]
    public async Task Only_the_lowest_card_of_a_run_counts()
    {
        await Assert.That(NahMateRules.CardPoints([27, 28, 29])).IsEqualTo(27);
        await Assert.That(NahMateRules.CardPoints([27, 29])).IsEqualTo(56);
        await Assert.That(NahMateRules.CardPoints([3, 5, 22, 23, 24, 30])).IsEqualTo(60);
        await Assert.That(NahMateRules.CardPoints([])).IsEqualTo(0);
    }

    [Test]
    public async Task Chips_come_off_the_score()
    {
        await Assert.That(NahMateRules.Score([10, 20], 7)).IsEqualTo(23);
        await Assert.That(NahMateRules.Score([], 11)).IsEqualTo(-11);
    }

    [Test]
    public async Task Filling_a_gap_can_make_a_card_worth_taking()
    {
        // 22 and 24 cost 46; with 23 they're one run costing 22.
        await Assert.That(NahMateRules.CostOfTaking([22, 24], 23, 0)).IsEqualTo(-24);
        await Assert.That(NahMateRules.CostOfTaking([10], 11, 3)).IsEqualTo(-3);
        await Assert.That(NahMateRules.CostOfTaking([10], 20, 4)).IsEqualTo(16);
    }

    [Test]
    public async Task Lowest_score_wins()
    {
        var a = Guid.NewGuid();
        var b = Guid.NewGuid();
        var standings = NahMateRules.Rank([(a, [30], 0), (b, [10], 0)]);

        await Assert.That(standings[0].Id).IsEqualTo(b);
        await Assert.That(standings[0].Place).IsEqualTo(1);
        await Assert.That(standings[1].Place).IsEqualTo(2);
    }

    [Test]
    public async Task A_tied_score_goes_to_more_chips()
    {
        var few = Guid.NewGuid();
        var many = Guid.NewGuid();
        // Both score 10: 12 - 2 and 15 - 5.
        var standings = NahMateRules.Rank([(few, [12], 2), (many, [15], 5)]);

        await Assert.That(standings[0].Id).IsEqualTo(many);
        await Assert.That(standings[1].Place).IsEqualTo(2);
    }

    [Test]
    public async Task Then_to_whoever_holds_the_highest_card()
    {
        var low = Guid.NewGuid();
        var high = Guid.NewGuid();
        // Both score 20 with 3 chips: 8 + 15 - 3, and 23 (a run 23-24-25) - 3.
        var standings = NahMateRules.Rank([(low, [8, 15], 3), (high, [23, 24, 25], 3)]);

        await Assert.That(standings[0].Id).IsEqualTo(high);
        await Assert.That(standings[1].Place).IsEqualTo(2);
    }

    [Test]
    public async Task Players_level_on_everything_share_the_place()
    {
        var a = Guid.NewGuid();
        var b = Guid.NewGuid();
        var c = Guid.NewGuid();
        var standings = NahMateRules.Rank([(a, [], 4), (b, [], 4), (c, [9], 0)]);

        await Assert.That(standings[0].Place).IsEqualTo(1);
        await Assert.That(standings[1].Place).IsEqualTo(1);
        await Assert.That(standings[2].Place).IsEqualTo(3);
    }
}
