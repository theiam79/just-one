using Party.Core;
using static Party.Flip7.Tests.TestGame;

namespace Party.Flip7.Tests;

/// <summary>
/// A player's opt-in auto-play: hit while a Second Chance covers them, hit no matter what, or hit
/// to a number-card or score target and then stay. Each auto-hit is the same one-card go as a
/// manual Hit, so a run only continues on that player's later turns.
/// </summary>
/// <remarks>
/// <see cref="TestGame.Started3"/> deals Bob, Carol, Alice in that order, and Bob takes the first turn.
/// </remarks>
public class AutoPlayTests
{
    private static readonly AutoPlayPreference WhileCovered = new(AutoPlayMode.WhileSecondChance);
    private static readonly AutoPlayPreference Always = new(AutoPlayMode.Always);

    private static AutoPlayPreference UntilCards(int n) => new(AutoPlayMode.UntilCards, n);

    private static AutoPlayPreference UntilScore(int x) => new(AutoPlayMode.UntilScore, x);

    // ---- Setting it ----

    [Test]
    public async Task It_is_off_by_default_so_a_held_second_chance_just_waits()
    {
        var room = Started3(Num(5), Num(1), Num(2), SecondChance);
        room.Hit(Bob);       // Bob holds a Second Chance; turn -> Carol
        room.Stay(Carol);
        room.Stay(Alice);    // only Bob left — his turn, but nothing is taken for him

        await Assert.That(room.AutoPlayFor(Bob)).IsEqualTo(AutoPlayPreference.Off);
        await Assert.That(room.Round!.CurrentPlayerId).IsEqualTo(Bob);
        await Assert.That(room.LineOf(Bob).HasSecondChance).IsTrue();
        await Assert.That(room.NumbersOf(Bob)).IsEquivalentTo(new[] { 5 });
    }

    [Test]
    public async Task The_room_reports_the_preference_back()
    {
        var room = Started3(Num(5), Num(1), Num(2));
        room.SetAutoPlay(Carol, UntilScore(30));   // not Carol's turn, so nothing happens yet

        await Assert.That(room.AutoPlayFor(Carol)).IsEqualTo(UntilScore(30));
        await Assert.That(room.AutoPlayFor(Bob)).IsEqualTo(AutoPlayPreference.Off);
    }

    [Test]
    [Arguments(AutoPlayMode.UntilCards, 0)]
    [Arguments(AutoPlayMode.UntilCards, 7)]
    [Arguments(AutoPlayMode.UntilScore, 0)]
    [Arguments(AutoPlayMode.UntilScore, 201)]
    public async Task A_target_out_of_range_is_rejected(AutoPlayMode mode, int target)
    {
        var room = Started3(Num(5), Num(1), Num(2));

        ExpectRuleError(() => room.SetAutoPlay(Carol, new AutoPlayPreference(mode, target)));
        await Assert.That(room.AutoPlayFor(Carol)).IsEqualTo(AutoPlayPreference.Off);
    }

    [Test]
    public async Task Someone_not_in_the_room_cannot_set_it()
    {
        var room = Started3(Num(5), Num(1), Num(2));

        ExpectRuleError(() => room.SetAutoPlay(Dave, Always));
        await Assert.That(room.AutoPlayFor(Dave)).IsEqualTo(AutoPlayPreference.Off);
    }

    // ---- While a Second Chance covers them ----

    [Test]
    public async Task With_no_second_chance_the_covered_mode_still_waits()
    {
        var room = Started3(Num(5), Num(1), Num(2));
        room.SetAutoPlay(Bob, WhileCovered);   // on, but Bob holds no Second Chance

        // Bob is up first and uncovered, so his turn waits for a real decision.
        await Assert.That(room.Round!.CurrentPlayerId).IsEqualTo(Bob);
        await Assert.That(room.NumbersOf(Bob)).IsEquivalentTo(new[] { 5 });
    }

    [Test]
    public async Task While_covered_it_takes_cards_and_stops_once_the_cover_is_spent()
    {
        var room = Started3(Num(5), Num(1), Num(2), SecondChance, Num(5));
        room.Hit(Bob);                            // Bob holds a Second Chance
        room.SetAutoPlay(Bob, WhileCovered);
        room.Stay(Carol);
        room.Stay(Alice);                         // turn returns to Bob → auto-hit draws the second 5

        // The duplicate spent the Second Chance; Bob survives, and with the cover gone the run stops
        // and hands the decision back.
        await Assert.That(room.LineOf(Bob).HasSecondChance).IsFalse();
        await Assert.That(room.LineOf(Bob).Spent.Count).IsEqualTo(2);   // the spent card and its duplicate
        await Assert.That(room.StatusOf(Bob)).IsEqualTo(RoundStatus.Active);
        await Assert.That(room.Round!.CurrentPlayerId).IsEqualTo(Bob);
    }

    [Test]
    public async Task A_safe_run_keeps_going_until_the_cover_is_spent()
    {
        var room = Started3(
            Num(5), Num(1), Num(2),   // deal
            SecondChance,             // Bob holds it
            Num(6), Num(7), Num(5));  // auto-hits: 6, 7, then a duplicate 5 spends the cover
        room.Hit(Bob);
        room.SetAutoPlay(Bob, WhileCovered);
        room.Stay(Carol);
        room.Stay(Alice);            // Bob is the only one left: 6, 7 taken, then 5 spends the cover

        await Assert.That(room.NumbersOf(Bob)).IsEquivalentTo(new[] { 5, 6, 7 });
        await Assert.That(room.LineOf(Bob).HasSecondChance).IsFalse();
        await Assert.That(room.LineOf(Bob).Spent.Count).IsEqualTo(2);   // the spent card and its duplicate
        await Assert.That(room.Round!.CurrentPlayerId).IsEqualTo(Bob);   // now waiting
    }

    [Test]
    public async Task Turning_it_off_stops_the_auto_hits()
    {
        var room = Started3(Num(5), Num(1), Num(2), SecondChance);
        room.Hit(Bob);                            // Bob holds a Second Chance
        room.SetAutoPlay(Bob, WhileCovered);
        room.SetAutoPlay(Bob, AutoPlayPreference.Off);   // changed their mind before it mattered
        room.Stay(Carol);
        room.Stay(Alice);

        // Off again, so Bob's turn waits even though he's still covered.
        await Assert.That(room.Round!.CurrentPlayerId).IsEqualTo(Bob);
        await Assert.That(room.LineOf(Bob).HasSecondChance).IsTrue();
    }

    [Test]
    public async Task An_auto_drawn_action_card_still_waits_for_a_human_to_place_it()
    {
        // Two players are still in, so a Freeze Bob auto-draws needs a target — the run must pause
        // for him to choose rather than auto-place it.
        var room = Started3(
            Num(5), Num(1), Num(2),   // deal
            SecondChance,             // Bob holds it
            Num(6),                   // Carol takes a card, stays active
            Freeze);                  // Bob auto-draws this
        room.Hit(Bob);
        room.SetAutoPlay(Bob, WhileCovered);
        room.Hit(Carol);             // Carol active with 1, 6
        room.Stay(Alice);            // turn -> Bob; auto-hit draws the Freeze -> needs a target

        await Assert.That(room.PendingChoice).IsNotNull();
        await Assert.That(room.PendingChoice!.ChooserId).IsEqualTo(Bob);
        await Assert.That(room.StatusOf(Bob)).IsEqualTo(RoundStatus.Active);   // not auto-frozen
    }

    // ---- Always (yolo) ----

    [Test]
    public async Task Always_takes_one_card_a_turn_and_passes_the_turn_on()
    {
        var room = Started3(Num(5), Num(1), Num(2), Num(6));
        room.SetAutoPlay(Bob, Always);   // Bob's turn now: takes the 6 straight away

        await Assert.That(room.NumbersOf(Bob)).IsEquivalentTo(new[] { 5, 6 });
        await Assert.That(room.Round!.CurrentPlayerId).IsEqualTo(Carol);
    }

    [Test]
    public async Task Always_keeps_hitting_with_no_cover_until_it_busts()
    {
        var room = Started3(Num(5), Num(1), Num(2), Num(6), Num(7), Num(5));
        room.SetAutoPlay(Bob, Always);   // takes the 6
        room.Stay(Carol);
        room.Stay(Alice);                // Bob alone: 7, then the duplicate 5

        await Assert.That(room.StatusOf(Bob)).IsEqualTo(RoundStatus.Busted);
    }

    [Test]
    public async Task Always_stops_on_a_flip_7()
    {
        var room = Started3(
            Num(5), Num(1), Num(2),                            // deal
            Num(6),                                            // Bob's first auto-hit
            Num(7), Num(8), Num(9), Num(10), Num(11));         // Bob alone: seven different numbers
        room.SetAutoPlay(Bob, Always);
        room.Stay(Carol);
        room.Stay(Alice);

        await Assert.That(room.Round!.Flip7PlayerId).IsEqualTo(Bob);
        await Assert.That(room.RoundScores[^1][Bob]).IsEqualTo(5 + 6 + 7 + 8 + 9 + 10 + 11 + Flip7Rules.Flip7Bonus);
    }

    // ---- To a target, then stay ----

    [Test]
    public async Task Until_cards_hits_to_exactly_the_target_then_stays()
    {
        var room = Started3(Num(5), Num(1), Num(2), Num(6), Num(7), Num(8));
        room.SetAutoPlay(Bob, UntilCards(3));   // 1 number → takes the 6
        room.Stay(Carol);
        room.Stay(Alice);                       // Bob alone: takes the 7, then stays on three

        await Assert.That(room.StatusOf(Bob)).IsEqualTo(RoundStatus.Stayed);
        await Assert.That(room.RoundScores[^1][Bob]).IsEqualTo(5 + 6 + 7);   // the round's over: what he banked
    }

    [Test]
    public async Task A_target_already_met_stays_at_once_and_reads_like_a_manual_stay()
    {
        var room = Started3(Num(5), Num(1), Num(2));
        room.SetAutoPlay(Bob, UntilScore(5));   // Bob is on 5 already

        await Assert.That(room.StatusOf(Bob)).IsEqualTo(RoundStatus.Stayed);
        await Assert.That(room.Round!.CurrentPlayerId).IsEqualTo(Carol);
        await Assert.That(room.Feed.OfType<NarrationEntry>().Last().Text).IsEqualTo("Bob stays.");   // nothing gives the preference away
    }

    [Test]
    public async Task Until_score_counts_modifiers_like_the_scoreboard_does()
    {
        var room = Started3(Num(5), Num(1), Num(2), Mod(ModifierKind.Plus10));
        room.SetAutoPlay(Bob, UntilScore(12));   // 5 < 12 → takes the +10, now 15
        room.Stay(Carol);
        room.Stay(Alice);                        // Bob's turn again: 15 ≥ 12, so he stays

        await Assert.That(room.StatusOf(Bob)).IsEqualTo(RoundStatus.Stayed);
        await Assert.That(room.RoundScores[^1][Bob]).IsEqualTo(15);   // stayed on the 5 and the +10
    }

    [Test]
    public async Task Until_score_keeps_hitting_below_the_target()
    {
        var room = Started3(Num(5), Num(1), Num(2), Num(4), Num(3));
        room.SetAutoPlay(Bob, UntilScore(12));   // 5 → takes the 4
        room.Stay(Carol);
        room.Stay(Alice);                        // Bob alone: 9 → takes the 3, then 12 → stays

        await Assert.That(room.StatusOf(Bob)).IsEqualTo(RoundStatus.Stayed);
        await Assert.That(room.RoundScores[^1][Bob]).IsEqualTo(12);   // 5 + 4 + 3, exactly on target
    }
}
