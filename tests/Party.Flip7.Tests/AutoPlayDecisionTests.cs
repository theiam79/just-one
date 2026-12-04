using static Party.Flip7.Tests.TestGame;

namespace Party.Flip7.Tests;

/// <summary>The auto-play strategy on its own: a preference and a line in, a decision out.</summary>
public class AutoPlayDecisionTests
{
    private static Tableau Line(params Card[] cards)
    {
        var tableau = new Tableau();
        foreach (var card in cards)
        {
            tableau.Add(card);
        }

        return tableau;
    }

    private static AutoPlayDecision Decide(AutoPlayMode mode, int target, Tableau line) =>
        Flip7AutoPlay.Decide(new AutoPlayPreference(mode, target), line);

    [Test]
    public async Task Off_always_waits() =>
        await Assert.That(Decide(AutoPlayMode.Off, 0, Line(Num(5), SecondChance))).IsEqualTo(AutoPlayDecision.Wait);

    [Test]
    public async Task While_second_chance_hits_only_when_covered()
    {
        await Assert.That(Decide(AutoPlayMode.WhileSecondChance, 0, Line(Num(5), SecondChance))).IsEqualTo(AutoPlayDecision.Hit);
        await Assert.That(Decide(AutoPlayMode.WhileSecondChance, 0, Line(Num(5)))).IsEqualTo(AutoPlayDecision.Wait);
    }

    [Test]
    public async Task Always_hits_however_full_the_line()
    {
        var line = Line(Num(1), Num(2), Num(3), Num(4), Num(5), Num(6));

        await Assert.That(Decide(AutoPlayMode.Always, 0, line)).IsEqualTo(AutoPlayDecision.Hit);
    }

    [Test]
    public async Task Until_cards_counts_numbers_only()
    {
        // A modifier and an action card don't count toward the target.
        var line = Line(Num(5), Mod(ModifierKind.Plus4), SecondChance);

        await Assert.That(Decide(AutoPlayMode.UntilCards, 2, line)).IsEqualTo(AutoPlayDecision.Hit);
        await Assert.That(Decide(AutoPlayMode.UntilCards, 1, line)).IsEqualTo(AutoPlayDecision.Stay);
    }

    [Test]
    public async Task Until_score_compares_the_line_as_it_would_bank()
    {
        var line = Line(Num(5), Num(3), Times2, Mod(ModifierKind.Plus2));   // (5 + 3) × 2 + 2 = 18

        await Assert.That(Decide(AutoPlayMode.UntilScore, 19, line)).IsEqualTo(AutoPlayDecision.Hit);
        await Assert.That(Decide(AutoPlayMode.UntilScore, 18, line)).IsEqualTo(AutoPlayDecision.Stay);
    }

    [Test]
    public async Task An_empty_line_never_stays_on_a_target()
    {
        await Assert.That(Decide(AutoPlayMode.UntilCards, Flip7AutoPlay.MinCardTarget, Line())).IsEqualTo(AutoPlayDecision.Hit);
        await Assert.That(Decide(AutoPlayMode.UntilScore, Flip7AutoPlay.MinScoreTarget, Line())).IsEqualTo(AutoPlayDecision.Hit);
    }

    [Test]
    [Arguments(AutoPlayMode.Off, 0, true)]
    [Arguments(AutoPlayMode.Always, 0, true)]
    [Arguments(AutoPlayMode.UntilCards, 1, true)]
    [Arguments(AutoPlayMode.UntilCards, 6, true)]
    [Arguments(AutoPlayMode.UntilCards, 7, false)]
    [Arguments(AutoPlayMode.UntilScore, 1, true)]
    [Arguments(AutoPlayMode.UntilScore, 200, true)]
    [Arguments(AutoPlayMode.UntilScore, 0, false)]
    [Arguments((AutoPlayMode)99, 0, false)]
    public async Task Validity_follows_the_target_ranges(AutoPlayMode mode, int target, bool valid) =>
        await Assert.That(Flip7AutoPlay.IsValid(new AutoPlayPreference(mode, target))).IsEqualTo(valid);
}
