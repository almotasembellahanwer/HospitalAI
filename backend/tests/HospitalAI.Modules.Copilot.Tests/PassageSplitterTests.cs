using System.Globalization;
using HospitalAI.Modules.Copilot.Application;

namespace HospitalAI.Modules.Copilot.Tests;

public sealed class PassageSplitterTests
{
    [Fact]
    public void A_short_text_is_one_passage()
    {
        Assert.Equal(["Cough for two days."], Split("Cough for two days."));
    }

    [Fact]
    public void A_long_text_is_cut_at_1000_characters_with_150_repeated()
    {
        var text = string.Concat(Enumerable.Range(0, 400).Select(i => i.ToString("D5", CultureInfo.InvariantCulture)));

        var passages = PassageSplitter.Split(text);

        Assert.Equal([(0, 1000), (850, 1000), (1700, 300)], passages.Select(p => (p.Start, p.Length)));
    }

    [Fact]
    public void A_paragraph_end_is_preferred_to_a_sentence_end()
    {
        var text = new string('a', 700) + "\n\n" + new string('b', 100) + ". " + new string('c', 600);

        Assert.Equal(new string('a', 700) + "\n\n", Split(text)[0]);
    }

    [Theory]
    [InlineData(". ")]
    [InlineData("? ")]
    [InlineData("! ")]
    [InlineData("؟ ")]
    public void A_sentence_end_is_preferred_to_a_cut_in_a_word(string end)
    {
        var text = new string('a', 700) + end + new string('b', 600);

        Assert.Equal(new string('a', 700) + end, Split(text)[0]);
    }

    [Fact]
    public void A_break_near_the_start_does_not_make_a_tiny_passage()
    {
        var text = "Ok.\n" + new string('a', 1500);

        Assert.Equal(1000, Split(text)[0].Length);
    }

    [Fact]
    public void Passages_of_only_whitespace_are_dropped()
    {
        var text = new string('a', 900) + new string(' ', 2000) + "end";

        var passages = Split(text);

        Assert.All(passages, p => Assert.False(string.IsNullOrWhiteSpace(p)));
        Assert.EndsWith("end", passages[^1], StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("\U0001F600")]
    [InlineData("\U0001F468‍\U0001F469‍\U0001F467")]
    [InlineData("é")]
    [InlineData("بَ")]
    public void A_joined_character_is_never_cut(string grapheme)
    {
        for (var padding = 0; padding < 12; padding++)
        {
            var text = new string('a', padding) + string.Concat(Enumerable.Repeat(grapheme, 1200));
            var boundaries = StringInfo.ParseCombiningCharacters(text).Append(text.Length).ToHashSet();

            var passages = PassageSplitter.Split(text);

            Assert.All(passages, p =>
            {
                Assert.InRange(p.Length, 1, 1000);
                Assert.Contains(p.Start, boundaries);
                Assert.Contains(p.Start + p.Length, boundaries);
            });
            AssertNothingLeftOut(text, passages);
        }
    }

    [Fact]
    public void A_joined_character_longer_than_a_passage_is_cut_between_code_points()
    {
        var text = "a" + string.Concat(Enumerable.Repeat("\U0001D165", 1500));

        var passages = PassageSplitter.Split(text);

        Assert.All(passages, p =>
        {
            Assert.InRange(p.Length, 1, 1000);
            Assert.False(char.IsLowSurrogate(text[p.Start]));
            Assert.False(char.IsHighSurrogate(text[p.Start + p.Length - 1]));
        });
        AssertNothingLeftOut(text, passages);
    }

    private static void AssertNothingLeftOut(string text, IReadOnlyList<PassageSpan> passages)
    {
        var covered = 0;
        foreach (var passage in passages)
        {
            Assert.InRange(passage.Start, 0, covered);
            covered = passage.Start + passage.Length;
        }

        Assert.Equal(text.Length, covered);
    }

    private static string[] Split(string text) =>
        [.. PassageSplitter.Split(text).Select(p => text.Substring(p.Start, p.Length))];
}
