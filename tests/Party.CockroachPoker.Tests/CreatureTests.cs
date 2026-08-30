using static Party.CockroachPoker.Tests.TestGame;

namespace Party.CockroachPoker.Tests;

/// <summary>
/// What the eight creatures are called, which is the one thing in this game that three separate
/// places have to agree about and none of them can check.
/// </summary>
/// <remarks>
/// A claim is made on a button, repeated in the feed, and read back at the reveal. If those three
/// ever disagreed — "Stink bug" on the button and "stinkbug" in the line that judges it — a player
/// would have to work out for themselves that they are the same creature, in a game where the
/// whole question is whether to trust a word. That is why the printed names are one table rather
/// than three <c>ToString</c> calls, and it is why the table is pinned here.
/// <para>
/// Seven of the eight would survive being generated from the enum. The stink bug is the one that
/// would not, so it is the one every case below is really about.
/// </para>
/// </remarks>
public class CreatureTests
{
    [Test]
    public async Task There_are_eight_of_them_and_the_order_never_moves()
    {
        // The claim picker renders this order every single time: on a shared call, a button that
        // moved would be a tell about what the person reaching for it knows.
        await Assert.That(Creatures.All.Count).IsEqualTo(8);
        await Assert.That(Creatures.All.Distinct().Count()).IsEqualTo(8);
        await Assert.That(Creatures.All).IsEquivalentTo(Enum.GetValues<Creature>());
        await Assert.That(Creatures.All[0]).IsEqualTo(Creature.Cockroach);
    }

    [Test]
    [Arguments(Creature.Cockroach, "cockroach", "Cockroach")]
    [Arguments(Creature.Bat, "bat", "Bat")]
    [Arguments(Creature.Fly, "fly", "Fly")]
    [Arguments(Creature.Rat, "rat", "Rat")]
    [Arguments(Creature.Scorpion, "scorpion", "Scorpion")]
    [Arguments(Creature.Spider, "spider", "Spider")]
    [Arguments(Creature.StinkBug, "stink bug", "Stink bug")]
    [Arguments(Creature.Toad, "toad", "Toad")]
    public async Task Each_one_reads_the_way_the_rulebook_prints_it(Creature creature, string name, string title)
    {
        // Two words and a small b, exactly as the card key prints it — never "stinkbug", and never
        // the enum member's own spelling.
        await Assert.That(Creatures.Name(creature)).IsEqualTo(name);
        await Assert.That(Creatures.Title(creature)).IsEqualTo(title);
    }

    [Test]
    public async Task Every_one_of_them_takes_the_same_article()
    {
        // All eight take "a" and none takes "an", which is the reason nothing anywhere in this
        // game does article logic — and the reason a ninth creature would need thinking about.
        foreach (var creature in Creatures.All)
        {
            await Assert.That(Creatures.WithArticle(creature)).IsEqualTo($"a {Creatures.Name(creature)}");
        }
    }

    [Test]
    public async Task The_feed_calls_a_stink_bug_a_stink_bug()
    {
        // The table and the narration wired together, on the one creature whose name is not its
        // enum member. Every line the room writes about a creature comes through Creatures, so
        // this is what stops a reveal reading "It really is a stinkbug".
        var room = StartedOn(Deck(Stink, Bat, Bat, Bat, Bat, Bat, Bat, Bat, Bat), 3);
        room.Offer(Alice, room.CardOf(Alice, Stink), Bob, Stink);

        await Assert.That(room.Logged(
            CockroachPokerLogKind.Claim,
            "Alice slides a card to Bob and calls it a stink bug.")).IsTrue();

        room.Call(Bob, believed: false);

        await Assert.That(room.Logged(
            CockroachPokerLogKind.Reveal,
            "It really is a stink bug — Bob got it wrong and takes it.")).IsTrue();
    }
}
