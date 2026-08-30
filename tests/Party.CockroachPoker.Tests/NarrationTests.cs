using static Party.CockroachPoker.Tests.TestGame;

namespace Party.CockroachPoker.Tests;

/// <summary>
/// The feed, line by line, because in this game it is the only record of what was said.
/// </summary>
/// <remarks>
/// Every other game in this app could lose its log and still be playable from the table. Here the
/// table shows piles and hand counts and nothing else: who claimed what, who looked, who called
/// whom a liar and what the card turned out to be all exist only as narration. So the exact text
/// is a feature rather than decoration, and so is the exact order — the declaration is locked
/// before the card turns over, and a feed that printed the reveal first would be describing a
/// different, easier game.
/// <para>
/// The categories are pinned alongside the text for the same reason they are pinned in
/// <c>LeakTests</c>: a category is a CSS class, which makes it as public as the sentence it tags.
/// </para>
/// </remarks>
public class NarrationTests
{
    [Test]
    [Arguments(3, "21 or 22")]
    [Arguments(4, "16")]
    [Arguments(5, "12 or 13")]
    [Arguments(6, "10 or 11")]
    public async Task The_deal_says_how_big_the_hands_are_and_who_starts(int players, string sizes)
    {
        var room = Lobby(players);
        room.StartGame(Alice);

        // Hand sizes are public — you can count a hand across a table — and an uneven deal is a
        // real handicap rather than a rounding detail, so the line says so out loud.
        await Assert.That(room.Logged(
            CockroachPokerLogKind.Info,
            $"64 cards dealt out — {sizes} each. Four of one creature in front of you and you're out. Alice leads.")).IsTrue();
    }

    [Test]
    public async Task Head_to_head_says_what_left_the_game_and_what_it_now_takes_to_lose()
    {
        var room = Lobby(2);
        room.StartGame(Alice);

        // That ten went out is public and changes how both players count; which ten is the whole
        // reason they went out, and no line ever names one.
        await Assert.That(room.Logged(
            CockroachPokerLogKind.Info,
            "Ten cards are set aside face down, unseen. Twenty-seven each — five of one creature and you're out. Alice leads.")).IsTrue();
    }

    [Test]
    public async Task An_offer_names_the_claim_and_never_the_card()
    {
        var room = Started3([Scorp], [Toad], [Toad]);
        room.Offer(Alice, room.CardOf(Alice, Scorp), Bob, Toad);

        // Built from the claim, never from the card — which is why this line, the most
        // leak-shaped in the game, is safe.
        await Assert.That(room.Logged(CockroachPokerLogKind.Claim, "Alice slides a card to Bob and calls it a toad.")).IsTrue();
        await Assert.That(room.Narrations().Any(t => t.Contains("scorpion"))).IsFalse();
    }

    [Test]
    public async Task A_look_is_logged_and_what_it_showed_is_not()
    {
        var room = Peeked();

        await Assert.That(room.Logged(CockroachPokerLogKind.Peek, "Bob has a look.")).IsTrue();

        // He really did see it — the line above is reporting something that happened…
        await Assert.That(room.PeekOf(Bob)).IsEqualTo(Scorp);
        // …and nothing in the feed says what. Not the peek line, not the claim he makes next.
        room.HandOn(Bob, Carol, Toad);
        await Assert.That(room.Narrations().Any(t => t.Contains("scorpion"))).IsFalse();

        room.Call(Carol, believed: true);

        // Once it is face up it is named exactly once, in the reveal, and nowhere earlier.
        await Assert.That(room.Narrations().Count(t => t.Contains("scorpion"))).IsEqualTo(1);
        await Assert.That(room.Logged(
            CockroachPokerLogKind.Reveal,
            "It's a scorpion, not a toad — Carol got it wrong and takes it.")).IsTrue();
    }

    [Test]
    public async Task Passing_blind_says_so()
    {
        var room = Started3([Scorp], [Toad], [Toad]);
        room.Offer(Alice, room.CardOf(Alice, Scorp), Bob, Toad);
        room.PassItOn(Bob, peek: false);

        // Broadcast on purpose: not looking is what buys the right to say you don't know.
        await Assert.That(room.Logged(CockroachPokerLogKind.Peek, "Bob passes it on without looking.")).IsTrue();
    }

    [Test]
    public async Task A_hand_on_reads_as_a_claim_of_its_own()
    {
        var room = Peeked();
        room.HandOn(Bob, Carol, Rat);

        // A fresh claim by a fresh claimant: nothing here refers back to what Alice said, because
        // Bob is the one Carol is judging now.
        await Assert.That(room.Logged(CockroachPokerLogKind.Claim, "Bob slides it to Carol and calls it a rat.")).IsTrue();
    }

    [Test]
    public async Task The_end_of_the_chain_is_announced_when_it_arrives()
    {
        var room = Peeked();
        await Assert.That(room.Logged(CockroachPokerLogKind.Info, "Everyone's seen it — Bob has to call.")).IsFalse();

        room.HandOn(Bob, Carol, Toad);

        // Three seats, three holders: Carol has nobody left to hand it to and is told so rather
        // than left hunting for a button that was never going to be there.
        await Assert.That(room.Logged(CockroachPokerLogKind.Info, "Everyone's seen it — Carol has to call.")).IsTrue();
    }

    [Test]
    public async Task Head_to_head_the_very_first_receiver_is_told_to_call()
    {
        var room = Started2([], [Rat], [Toad]);
        room.Offer(Alice, room.CardOf(Alice, Rat), Bob, Toad);

        // No special case in the engine: with two seats, everyone who could hold it already has.
        await Assert.That(room.Logged(CockroachPokerLogKind.Info, "Everyone's seen it — Bob has to call.")).IsTrue();
    }

    [Test]
    public async Task A_call_names_the_caller_the_claimant_and_the_verdict()
    {
        var believed = Called(Rat, Rat, believed: true);
        await Assert.That(believed.Logged(CockroachPokerLogKind.Call, "Bob says Alice is telling the truth.")).IsTrue();

        var doubted = Called(Rat, Rat, believed: false);
        await Assert.That(doubted.Logged(CockroachPokerLogKind.Call, "Bob calls Alice a liar.")).IsTrue();
    }

    [Test]
    [Arguments(Creature.Rat, true, "It really is a rat — Bob called it right, and Alice takes it.")]
    [Arguments(Creature.Rat, false, "It really is a rat — Bob got it wrong and takes it.")]
    [Arguments(Creature.Toad, true, "It's a rat, not a toad — Bob got it wrong and takes it.")]
    [Arguments(Creature.Toad, false, "It's a rat, not a toad — Bob called it right, and Alice takes it.")]
    public async Task The_reveal_reads_four_ways(Creature claim, bool believed, string expected)
    {
        // Two independent halves: what it was, which turns on the claim, and who takes it, which
        // turns on the call. Getting the halves the wrong way round would still read as English.
        var room = Called(Rat, claim, believed);

        await Assert.That(room.Logged(CockroachPokerLogKind.Reveal, expected)).IsTrue();
    }

    [Test]
    public async Task The_call_is_written_down_before_the_card_is_turned_over()
    {
        var room = Called(Rat, Toad, believed: true);

        // The order is the rule: the declaration is locked while the card is still face down, and
        // a feed that printed them the other way round would be describing a different game.
        await Assert.That(First(room, CockroachPokerLogKind.Call)).IsGreaterThanOrEqualTo(0);
        await Assert.That(First(room, CockroachPokerLogKind.Call))
            .IsLessThan(First(room, CockroachPokerLogKind.Reveal));
    }

    [Test]
    public async Task The_danger_line_fires_one_short_and_only_for_the_creature_that_just_landed()
    {
        var room = Loading();
        room.Land(Alice, Bob, Rat);
        room.Land(Bob, Bob, Rat);

        // Two of a kind is not news; the table can see them.
        await Assert.That(Lines(room, CockroachPokerLogKind.Danger)).IsEmpty();

        room.Land(Bob, Bob, Rat);
        await Assert.That(Lines(room, CockroachPokerLogKind.Danger)).IsEquivalentTo(new[] { "That's Bob's third rat." });

        room.Land(Bob, Bob, Toad);

        // A fourth card lands on a man sitting on three rats and nothing is said, because the
        // warning is about the creature that moved rather than about the state of his pile.
        await Assert.That(Lines(room, CockroachPokerLogKind.Danger).Length).IsEqualTo(1);

        room.Land(Bob, Bob, Rat);

        await Assert.That(Lines(room, CockroachPokerLogKind.Danger).Length).IsEqualTo(1);
        await Assert.That(room.Logged(
            CockroachPokerLogKind.Loss,
            "Bob takes their fourth rat. Bob loses — everyone else wins.")).IsTrue();
        await Assert.That(First(room, CockroachPokerLogKind.Danger))
            .IsLessThan(First(room, CockroachPokerLogKind.Loss));
    }

    [Test]
    public async Task The_danger_line_comes_before_the_loss_that_lands_with_it()
    {
        // Bob's third toad and his last card arrive in the same resolution, which is the one case
        // where the two lines are written a statement apart.
        var room = StartedOn(Deck(Rat, Toad, Bat, Bat, Toad, Bat, Bat, Toad, Bat), 3);
        room.Land(Alice, Bob, Rat);
        room.Land(Bob, Bob, Toad);
        room.Land(Bob, Bob, Toad);
        room.Land(Bob, Bob, Toad);

        await Assert.That(room.Loss).IsEqualTo(LossReason.EmptyHand);
        await Assert.That(room.Logged(CockroachPokerLogKind.Danger, "That's Bob's third toad.")).IsTrue();
        await Assert.That(room.Logged(
            CockroachPokerLogKind.Loss,
            "Bob has nothing left to give. Bob loses — everyone else wins.")).IsTrue();

        // Never "Bob loses" and only then "that's Bob's third".
        await Assert.That(First(room, CockroachPokerLogKind.Danger))
            .IsLessThan(First(room, CockroachPokerLogKind.Loss));
    }

    [Test]
    public async Task Head_to_head_the_loss_line_counts_to_five()
    {
        var room = Started2([], [Rat], [Rat, Rat, Rat, Rat]);
        while (room.Phase is not CockroachPokerPhase.GameOver)
        {
            room.Land(room.LeaderId!.Value, Bob, Rat);
        }

        // The threshold moved with the deal, and the sentence moved with it.
        await Assert.That(room.Logged(CockroachPokerLogKind.Danger, "That's Bob's fourth rat.")).IsTrue();
        await Assert.That(room.Logged(
            CockroachPokerLogKind.Loss,
            "Bob takes their fifth rat. Bob loses — everyone else wins.")).IsTrue();
    }

    [Test]
    public async Task Sitting_a_player_out_says_the_table_will_play_for_them()
    {
        var room = Started3([Scorp], [Toad], [Toad]);
        room.PlayerDisconnected(Bob);
        room.BenchPlayer(Alice, Bob);

        // Sitting out is not leaving: he keeps his hand and his pile and can still lose, so the
        // line says who is playing his cards rather than announcing that he is gone.
        await Assert.That(room.Logged(CockroachPokerLogKind.Info, "Bob is sitting out — the table plays their cards.")).IsTrue();
    }

    [Test]
    public async Task An_away_leaders_offer_is_labelled_as_the_table_playing_for_them()
    {
        var room = Started3([Scorp], [Toad], [Toad]);
        room.PlayerDisconnected(Alice);

        // A machine-made move shows up as a pause however it is logged, so saying so costs
        // nothing and stops the advantage going to whoever was watching the feed closely.
        await Assert.That(room.Logged(
            CockroachPokerLogKind.Away,
            "Alice is away — slides a card to Bob, calling it a cockroach. (away)")).IsTrue();
    }

    [Test]
    public async Task An_away_holders_call_is_labelled_too()
    {
        var room = Started3([Scorp], [Toad], [Toad]);
        room.Offer(Alice, room.CardOf(Alice, Scorp), Bob, Toad);
        room.PlayerDisconnected(Bob);

        await Assert.That(room.Logged(
            CockroachPokerLogKind.Away,
            "Bob is away — says Alice is telling the truth. (away)")).IsTrue();
    }

    [Test]
    public async Task An_away_committed_passers_hand_on_is_labelled_too()
    {
        var room = Started3([Scorp], [Toad], [Toad]);
        room.Offer(Alice, room.CardOf(Alice, Scorp), Bob, Toad);
        room.PassItOn(Bob, peek: true);
        room.PlayerDisconnected(Bob);

        // He had already looked, and the claim the table makes for him is drawn uniformly anyway,
        // so nothing about the card leaks through the machine's choice of creature.
        await Assert.That(room.Logged(
            CockroachPokerLogKind.Away,
            "Bob is away — slides it to Carol, calling it a cockroach. (away)")).IsTrue();
    }

    [Test]
    public async Task A_decision_that_runs_out_of_time_is_labelled_differently()
    {
        var clock = new TestClock();
        var room = Room(Deal([Scorp], [Toad], [Toad]), 3, clock: clock.Read);
        room.SetDecisionTimer(Alice, 15);
        room.StartGame(Alice);
        var deadline = room.DecisionDeadline!.Value;

        clock.Advance(TimeSpan.FromSeconds(15));
        room.DecisionTimeUp(Alice, deadline);

        // Same move, same uniform randomness, different label: an idle player who is here and one
        // who has gone are different facts about the table and both are worth publishing.
        await Assert.That(room.Logged(
            CockroachPokerLogKind.Away,
            "Alice is out of time — slides a card to Bob, calling it a cockroach. (out of time)")).IsTrue();
    }

    // ---- rooms these tests keep needing ----

    /// <summary>Alice's scorpion, offered to Bob as a toad, with Bob committed and looking.</summary>
    private static CockroachPokerRoom Peeked()
    {
        var room = Started3([Scorp], [Toad], [Toad]);
        room.Offer(Alice, room.CardOf(Alice, Scorp), Bob, Toad);
        room.PassItOn(Bob, peek: true);
        return room;
    }

    /// <summary>One card of Alice's, offered to Bob under a claim, and called.</summary>
    private static CockroachPokerRoom Called(Creature actual, Creature claim, bool believed)
    {
        var room = StartedOn(Deck(actual, Bat, Bat, Bat, Bat, Bat, Bat, Bat, Bat), 3);
        room.Offer(Alice, room.HandOf(Alice)[0].Id, Bob, claim);
        room.Call(Bob, believed);
        return room;
    }

    /// <summary>Alice holds one rat and Bob three, so the rats can pile up in front of Bob.</summary>
    private static CockroachPokerRoom Loading() =>
        StartedOn(Deck(Rat, Rat, Bat, Toad, Rat, Bat, Toad, Rat, Bat, Toad, Toad, Bat), 3);

    private static string[] Lines(CockroachPokerRoom room, string category) =>
        [.. room.Tagged()
                .Where(line => line.StartsWith($"{category}|", StringComparison.Ordinal))
                .Select(line => line[(category.Length + 1)..])];

    private static int First(CockroachPokerRoom room, string category) =>
        Array.FindIndex(room.Tagged(), line => line.StartsWith($"{category}|", StringComparison.Ordinal));
}
