using System.Reflection;
using Bunit;
using Microsoft.AspNetCore.Components;
using Party.CockroachPoker;
using Party.Web.Components.Game;

namespace Party.Web.Tests.Components;

/// <summary>
/// One card, always face up. Two of the tests here are about what it draws; the last one is about
/// what it cannot be asked to do.
/// </summary>
public class CockroachPokerCardTests
{
    private static IRenderedComponent<CockroachPokerCard> Render(
        BunitContext ctx, Card card, bool selected = false) =>
        ctx.Render<CockroachPokerCard>(p => p
            .Add(x => x.Card, card)
            .Add(x => x.Selected, selected));

    private static Card Of(Creature creature, Colour colour = Colour.Amber) =>
        new(Id: 0, creature, colour);

    [Test]
    public async Task Every_creature_reads_as_its_glyph_and_its_printed_name()
    {
        // Glyph and word, not glyph alone: the eight are small, similar and rendered differently
        // on every platform, and a claim is a sentence about a word.
        using var ctx = new BunitContext();

        foreach (var creature in Creatures.All)
        {
            var face = Render(ctx, Of(creature)).Find(".cpcard");

            await Assert.That(face.TextContent).Contains(CockroachPokerCard.Glyph(creature));
            await Assert.That(face.TextContent).Contains(Creatures.Title(creature));
        }
    }

    [Test]
    public async Task Each_creature_gets_its_own_tint_class()
    {
        // A card, a claim button and a pile column naming the same creature have to agree on its
        // colour, so they all read it off the one Tint table.
        using var ctx = new BunitContext();

        foreach (var creature in Creatures.All)
        {
            await Assert.That(Render(ctx, Of(creature)).Find(".cpcard").ClassList)
                .Contains(CockroachPokerCard.Tint(creature));
        }

        // Eight creatures, eight distinct classes — otherwise "each" would be a word about nothing.
        await Assert.That(Creatures.All.Select(CockroachPokerCard.Tint).Distinct().Count()).IsEqualTo(8);
    }

    [Test]
    public async Task Stink_bug_is_one_word_in_a_class_and_two_in_a_sentence()
    {
        // The one creature whose printed name has a space in it, and so the one that would break
        // a class name built naively out of ToString.
        using var ctx = new BunitContext();
        var face = Render(ctx, Of(Creature.StinkBug)).Find(".cpcard");

        await Assert.That(face.ClassList).Contains("bug-stinkbug");
        await Assert.That(face.TextContent).Contains("Stink bug");
    }

    [Test]
    public async Task The_colour_pip_says_out_loud_that_it_means_nothing()
    {
        // Eight colours on a table full of people counting things is an invitation to count them.
        // The tooltip heads that off before anybody starts.
        using var ctx = new BunitContext();

        foreach (var colour in Enum.GetValues<Colour>())
        {
            var pip = Render(ctx, Of(Creature.Rat, colour)).Find(".cppip");

            await Assert.That(pip.ClassList).Contains(CockroachPokerCard.Pip(colour));
            await Assert.That(pip.GetAttribute("title")).IsEqualTo(CockroachPokerCard.PipTitle(colour));
        }

        await Assert.That(Enum.GetValues<Colour>().Select(CockroachPokerCard.Pip).Distinct().Count())
            .IsEqualTo(8);
    }

    [Test]
    public async Task Every_class_that_carries_a_colour_is_prefixed()
    {
        // Both families name things in ordinary English — "rat", "red" — in a stylesheet three
        // games share, so both are prefixed and the stylesheet's own selectors are written that
        // way. An unprefixed class here would silently resolve to no tint at all: the rule would
        // not exist, --bug and --pip would fall back to grey, and every card in the game would
        // look correct-but-drab rather than broken. Cheap to assert, invisible to eyeball.
        await Assert.That(Creatures.All.All(c => CockroachPokerCard.Tint(c).StartsWith("bug-", StringComparison.Ordinal)))
            .IsTrue();
        await Assert.That(Enum.GetValues<Colour>().All(c => CockroachPokerCard.Pip(c).StartsWith("pip-", StringComparison.Ordinal)))
            .IsTrue();
    }

    [Test]
    public async Task A_picked_card_is_marked_selected()
    {
        using var ctx = new BunitContext();

        await Assert.That(Render(ctx, Of(Creature.Toad), selected: true).Find(".cpcard").ClassList)
            .Contains("sel");
        await Assert.That(Render(ctx, Of(Creature.Toad)).Find(".cpcard").ClassList)
            .DoesNotContain("sel");
    }

    /// <summary>
    /// The test that exists to record that there is nothing to test.
    /// </summary>
    /// <remarks>
    /// There is no "face down" case below because there is no face-down mode: <c>Card</c> is a
    /// non-nullable parameter and there is no <c>FaceDown</c> flag, so a hidden card is not a
    /// state this component has. The three screens that need one write a plain
    /// <c>&lt;span class="cpcard back"&gt;</c> instead, which cannot be handed a <c>Card</c> and
    /// so cannot leak one.
    /// <para>
    /// A boolean like <c>FaceDown</c> gets passed the wrong way round exactly once, and in this
    /// game one wrong render is the whole match — so the absence is load-bearing and worth a test
    /// that fails if somebody adds it back. What this asserts is therefore the parameter list
    /// itself, and that no combination of the flags that <em>do</em> exist can stop the face being
    /// drawn.
    /// </para>
    /// </remarks>
    [Test]
    public async Task There_is_no_face_down_mode_because_there_is_no_way_to_ask_for_one()
    {
        var parameters = typeof(CockroachPokerCard).GetProperties()
            .Where(p => p.GetCustomAttribute<ParameterAttribute>() is not null)
            .Select(p => p.Name)
            .OrderBy(name => name, StringComparer.Ordinal)
            .ToList();

        await Assert.That(parameters).IsEquivalentTo(new[] { "Card", "Selected" });

        // Non-nullable, so "render it with no card" is a compile error rather than a branch that
        // has to remember to draw a back.
        var card = typeof(CockroachPokerCard).GetProperty(nameof(CockroachPokerCard.Card))!;
        await Assert.That(new NullabilityInfoContext().Create(card).WriteState)
            .IsEqualTo(NullabilityState.NotNull);

        // And the one flag that does exist is about the player's own choice rather than about the
        // card: turn it on and the creature is still there in words.
        using var ctx = new BunitContext();
        var face = Render(ctx, Of(Creature.Scorpion), selected: true).Find(".cpcard");

        await Assert.That(face.ClassList).DoesNotContain("back");
        await Assert.That(face.TextContent).Contains(CockroachPokerCard.Glyph(Creature.Scorpion));
        await Assert.That(face.TextContent).Contains("Scorpion");
    }
}
