namespace PhotoLiker.VoiceOver.Tests;

public class SpeechCorrectionTests
{
    [Fact]
    public void The_instructions_say_what_a_written_down_recording_gets_wrong_and_what_is_to_be_left_as_it_is()
    {
        var text = SpeechCorrection.SystemText("Ukrainian", []);

        Assert.Contains("wrote down from a recording of speech", text);
        Assert.Contains("sounds like it", text);
        Assert.Contains("The text is in Ukrainian", text);
        Assert.Contains("Keep the words in their order and the lines as they are", text);
        Assert.Contains("do not translate", text);
        Assert.Contains("Answer with the corrected text only", text);
        Assert.DoesNotContain("scanner", text); // the instructions of the scan of a page are another thing
        Assert.DoesNotContain("These names and terms", text); // none were given
    }

    [Fact]
    public void The_names_and_terms_of_the_video_are_in_the_instructions_with_the_ways_they_were_written_wrong()
    {
        var glossary = Glossary.Parse("Olena Kovalchuk = Lena, Olenka\nKyiv\n# a note\nAndrii = Andrey");

        var text = SpeechCorrection.SystemText("English", glossary);

        Assert.Contains("These names and terms are spoken in the recording", text);
        Assert.Contains("Olena Kovalchuk (also heard as Lena, Olenka); Kyiv; Andrii (also heard as Andrey).", text);
        Assert.DoesNotContain("a note", text);
    }

    [Fact]
    public void No_more_than_sixty_names_are_given_to_the_model()
    {
        var glossary = Enumerable.Range(1, 100).Select(i => new GlossaryEntry($"Name{i}", [])).ToList();

        var text = SpeechCorrection.SystemText("English", glossary);

        Assert.Contains("Name60", text);
        Assert.DoesNotContain("Name61", text);
        Assert.Equal(60, SpeechCorrection.MaximumNames);
    }

    [Fact]
    public void An_entry_with_no_term_or_alias_text_is_left_out()
    {
        var glossary = new List<GlossaryEntry> { new(" ", ["x"]), new("Lviv", [" ", ""]), new("Kyiv", ["Kiev"]) };

        var text = SpeechCorrection.SystemText("English", glossary);

        Assert.Contains("Lviv; Kyiv (also heard as Kiev).", text);
    }

    [Theory]
    [InlineData("uk", "знайшов")]
    [InlineData("ua", "знайшов")]
    [InlineData("UK", "знайшов")]
    [InlineData("ru", "нашел")]
    [InlineData("en", "Sunday")]
    [InlineData("de", "Sunday")] // a language with no examples of its own is shown the English ones
    [InlineData("", "Sunday")]
    public void The_examples_are_in_the_language_of_the_text(string code, string expected)
    {
        var examples = SpeechCorrection.Examples(code);

        Assert.Equal(2, examples.Count);
        Assert.Contains(examples, pair => pair.Right.Contains(expected));
    }

    [Fact]
    public void In_every_example_the_changed_words_are_of_the_kind_the_guard_takes_and_the_lines_are_kept()
    {
        foreach (var code in new[] { "uk", "ru", "en" })
        {
            foreach (var (wrong, right) in SpeechCorrection.Examples(code))
            {
                Assert.NotEqual(wrong, right);
                var wrongWords = wrong.Split([' ', '\n'], StringSplitOptions.RemoveEmptyEntries);
                var rightWords = right.Split([' ', '\n'], StringSplitOptions.RemoveEmptyEntries);
                Assert.Equal(wrongWords.Length, rightWords.Length); // no word added or left out
                Assert.Equal(wrong.Count(c => c == '\n'), right.Count(c => c == '\n')); // the lines are the same
                foreach (var (a, b) in wrongWords.Zip(rightWords).Where(pair => pair.First != pair.Second))
                {
                    var core = (string s) => new string([.. s.Where(char.IsLetterOrDigit)]);
                    var distance = Levenshtein(core(a), core(b));
                    Assert.True(distance * 1.0 / Math.Max(core(a).Length, core(b).Length) <= 0.4, $"{a} -> {b} is more than the guard allows");
                }
            }
        }
    }

    private static int Levenshtein(string a, string b)
    {
        var row = Enumerable.Range(0, b.Length + 1).ToArray();
        for (var i = 1; i <= a.Length; i++)
        {
            var diagonal = row[0];
            row[0] = i;
            for (var j = 1; j <= b.Length; j++)
            {
                var above = row[j];
                row[j] = Math.Min(Math.Min(row[j] + 1, row[j - 1] + 1), diagonal + (a[i - 1] == b[j - 1] ? 0 : 1));
                diagonal = above;
            }
        }

        return row[b.Length];
    }
}
