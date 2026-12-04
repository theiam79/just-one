using static Party.Flip7.Tests.TestGame;

namespace Party.Flip7.Tests;

/// <summary>
/// The bot's odds and decisions against hand-built tables. A single deck throughout: 94 cards,
/// one 0 and n copies of each number n. Profiles have mistakes switched off and a neutral mood,
/// so each test sees only the math.
/// </summary>
public class BotBrainTests
{
    private static readonly Guid Me = Guid.Parse("00000000-0000-0000-0000-0000000000b0");

    private static BotProfile Sure(BotProfile profile) => profile with { MistakeRate = 0 };

    private static SeatSnapshot Seat(Guid id, int total, params Card[] line) =>
        new(id, RoundStatus.Active, line, [], total);

    /// <summary>A seat on no points yet, holding just these numbers.</summary>
    private static SeatSnapshot Line(Guid id, params int[] numbers) =>
        Seat(id, 0, [.. numbers.Select(n => (Card)Num(n))]);

    private static TableSnapshot Table(params SeatSnapshot[] seats) => new(Me, seats, Decks: 1);

    private static AutoPlayDecision Decide(BotProfile profile, TableSnapshot table) =>
        Flip7BotBrain.HitOrStay(Sure(profile), 1, table, new Random(1));

    private static Guid Target(BotProfile profile, TableSnapshot table, Card card, ChoiceKind kind = ChoiceKind.ActionTarget) =>
        Flip7BotBrain.ChooseTarget(
            Sure(profile), 1, table, new PendingChoice(Me, card, kind), [.. table.Seats.Select(s => s.Id)], new Random(1));

    // ---- Odds: only the printed makeup and what's face up ----

    [Test]
    [Arguments(new[] { 1, 2, 3, 4, 5 }, 10, 89)]          // a cheap line: low numbers have few copies
    [Arguments(new[] { 11, 12 }, 21, 92)]
    [Arguments(new[] { 3, 7, 9, 11, 12 }, 37, 89)]        // an expensive one
    public async Task Bust_chance_is_unseen_copies_of_held_numbers_over_unseen_cards(int[] line, int danger, int unseen)
    {
        var table = Table(Line(Me, line));

        await Assert.That(Flip7Odds.From(table, tableAware: false).BustChance(table.Mine))
            .IsEqualTo((double)danger / unseen).Within(1e-9);
    }

    [Test]
    public async Task Only_a_table_aware_bot_counts_other_players_cards_as_gone()
    {
        var table = Table(Line(Me, 12), Line(Bob, 12), Line(Carol, 12));

        var ownLineOnly = Flip7Odds.From(table, tableAware: false).BustChance(table.Mine);
        var wholeTable = Flip7Odds.From(table, tableAware: true).BustChance(table.Mine);

        await Assert.That(ownLineOnly).IsEqualTo(11.0 / 93).Within(1e-9);
        await Assert.That(wholeTable).IsEqualTo(9.0 / 91).Within(1e-9);   // two more 12s are visibly out
    }

    [Test]
    public async Task Surviving_three_cards_is_likelier_on_a_cheap_line()
    {
        var cheap = Table(Line(Me, 1, 2));
        var dear = Table(Line(Me, 11, 12));

        var cheapSurvive = Flip7Odds.From(cheap, false).SurviveThree(cheap.Mine);
        var dearSurvive = Flip7Odds.From(dear, false).SurviveThree(dear.Mine);

        await Assert.That(cheapSurvive).IsGreaterThan(dearSurvive);
        await Assert.That(dearSurvive).IsLessThan(Math.Pow(1 - 21.0 / 92, 3) + 1e-9);   // each fresh number adds danger
    }

    [Test]
    public async Task One_number_from_a_flip_7_the_bonus_counts_toward_the_next_card()
    {
        var table = Table(Line(Me, 0, 1, 2, 3, 4, 5));
        var odds = Flip7Odds.From(table, false);

        var withBonus = odds.ExpectedGain(table.Mine, chaseFrom: 6);
        var without = odds.ExpectedGain(table.Mine, chaseFrom: 7);

        await Assert.That(withBonus - without)
            .IsEqualTo(Flip7Rules.Flip7Bonus * odds.FreshNumberChance(table.Mine)).Within(1e-9);
    }

    // ---- Hit or stay ----

    [Test]
    public async Task An_empty_line_always_hits() =>
        await Assert.That(Decide(BotProfile.Cautious, Table(Seat(Me, 0)))).IsEqualTo(AutoPlayDecision.Hit);

    [Test]
    public async Task A_held_second_chance_makes_even_a_dear_line_safe_to_hit()
    {
        var table = Table(Seat(Me, 0, Num(9), Num(10), Num(11), Num(12), SecondChance));

        await Assert.That(Decide(BotProfile.Cautious, table)).IsEqualTo(AutoPlayDecision.Hit);
    }

    [Test]
    public async Task Banking_a_win_beats_any_card()
    {
        var table = Table(Seat(Me, 195, Num(1), Num(2), Num(3)));   // 201 if it stays

        await Assert.That(Decide(BotProfile.Greedy, table)).IsEqualTo(AutoPlayDecision.Stay);
    }

    [Test]
    [Arguments(new[] { 1, 2 })]
    [Arguments(new[] { 6, 7 })]
    public async Task Every_level_hits_a_cheap_line(int[] line)
    {
        foreach (var profile in new[] { BotProfile.Cautious, BotProfile.Balanced, BotProfile.Greedy, BotProfile.Shark })
        {
            await Assert.That(Decide(profile, Table(Line(Me, line)))).IsEqualTo(AutoPlayDecision.Hit);
        }
    }

    [Test]
    public async Task Every_level_stays_on_a_dear_risky_line()
    {
        var table = Table(Line(Me, 3, 7, 9, 11, 12));   // 42 points at a 42% bust risk

        foreach (var profile in new[] { BotProfile.Cautious, BotProfile.Balanced, BotProfile.Greedy, BotProfile.Shark })
        {
            await Assert.That(Decide(profile, table)).IsEqualTo(AutoPlayDecision.Stay);
        }
    }

    [Test]
    public async Task The_levels_part_ways_on_a_middling_line()
    {
        var middling = Table(Line(Me, 4, 5, 6, 7));   // 22 points, 20% risk
        var bolder = Table(Line(Me, 5, 6, 7, 8));     // 26 points, 24% risk

        await Assert.That(Decide(BotProfile.Cautious, middling)).IsEqualTo(AutoPlayDecision.Stay);
        await Assert.That(Decide(BotProfile.Balanced, middling)).IsEqualTo(AutoPlayDecision.Hit);
        await Assert.That(Decide(BotProfile.Balanced, bolder)).IsEqualTo(AutoPlayDecision.Stay);
        await Assert.That(Decide(BotProfile.Greedy, bolder)).IsEqualTo(AutoPlayDecision.Hit);
    }

    [Test]
    public async Task A_shark_pushes_when_someone_is_about_to_win_and_a_naive_bot_does_not()
    {
        var table = Table(
            Seat(Me, 150, Num(9), Num(10), Num(11), Num(12)),   // 192 if it stays — short
            Seat(Bob, 190, Num(10), Num(5)));                    // 205 if he stays

        await Assert.That(Decide(BotProfile.Shark, table)).IsEqualTo(AutoPlayDecision.Hit);
        await Assert.That(Decide(BotProfile.Balanced, table)).IsEqualTo(AutoPlayDecision.Stay);
    }

    [Test]
    public async Task A_mistake_overrides_the_math()
    {
        var table = Table(Line(Me, 1, 2));
        var blunderer = BotProfile.Balanced with { MistakeRate = 1 };

        await Assert.That(Flip7BotBrain.HitOrStay(blunderer, 1, table, new Random(1))).IsEqualTo(AutoPlayDecision.Stay);
    }

    // ---- Targets ----

    [Test]
    public async Task A_greedy_bot_flips_three_on_its_own_fresh_line_and_a_cautious_one_never_does()
    {
        var table = Table(Line(Me, 1), Line(Bob, 2, 3));

        await Assert.That(Target(BotProfile.Greedy, table, FlipThree)).IsEqualTo(Me);
        await Assert.That(Target(BotProfile.Cautious, table, FlipThree)).IsEqualTo(Bob);
    }

    [Test]
    public async Task A_flip_three_goes_where_it_is_likeliest_to_cost_the_most()
    {
        var table = Table(Line(Me, 1, 2, 3, 4, 5, 6), Line(Bob, 1, 2), Line(Carol, 9, 10, 11, 12));

        await Assert.That(Target(BotProfile.Balanced, table, FlipThree)).IsEqualTo(Carol);
    }

    [Test]
    public async Task A_freeze_catches_a_leader_on_a_small_line_rather_than_saving_a_risky_one()
    {
        var table = Table(
            Seat(Me, 0, Num(6)),
            Seat(Bob, 150, Num(2)),                          // leading, barely started
            Seat(Carol, 20, Num(10), Num(11), Num(12)));     // big line, likely to bust on her own

        await Assert.That(Target(BotProfile.Shark, table, Freeze)).IsEqualTo(Bob);
    }

    [Test]
    public async Task A_freeze_denies_a_flip_7_one_card_away()
    {
        var table = Table(Seat(Me, 0, Num(4)), Line(Bob, 0, 1, 2, 3, 5, 6), Seat(Carol, 100, Num(3)));

        await Assert.That(Target(BotProfile.Balanced, table, Freeze)).IsEqualTo(Bob);
    }

    [Test]
    public async Task A_bot_on_a_risky_line_freezes_itself_to_lock_it_in()
    {
        var table = Table(Line(Me, 9, 10, 11, 12), Line(Bob, 1, 2));

        await Assert.That(Target(BotProfile.Balanced, table, Freeze)).IsEqualTo(Me);
    }

    [Test]
    public async Task A_spare_second_chance_goes_to_whoever_is_furthest_behind()
    {
        var table = Table(Seat(Me, 50, Num(5)), Seat(Bob, 120, Num(3)), Seat(Carol, 10, Num(4)));

        var target = Flip7BotBrain.ChooseTarget(
            Sure(BotProfile.Shark), 1, table, new PendingChoice(Me, SecondChance, ChoiceKind.SecondChanceRecipient),
            [Bob, Carol], new Random(1));

        await Assert.That(target).IsEqualTo(Carol);
    }

    [Test]
    public async Task A_mistaken_target_is_still_a_legal_one()
    {
        var table = Table(Line(Me, 1), Line(Bob, 2), Line(Carol, 3));
        var blunderer = BotProfile.Shark with { MistakeRate = 1 };

        for (var seed = 0; seed < 20; seed++)
        {
            var target = Flip7BotBrain.ChooseTarget(
                blunderer, 1, table, new PendingChoice(Me, Freeze, ChoiceKind.ActionTarget), [Bob, Carol], new Random(seed));
            await Assert.That(new[] { Bob, Carol }).Contains(target);
        }
    }
}
