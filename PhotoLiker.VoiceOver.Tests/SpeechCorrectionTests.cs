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

    [Fact]
    public void What_the_person_wrote_about_the_recording_is_in_the_instructions_after_the_names_and_the_rules_are_kept()
    {
        var glossary = Glossary.Parse("Zlata = Zlato");

        var text = SpeechCorrection.SystemText("Ukrainian", glossary, "Two languages mixed.\nThe girl is Zlata, a child of five.");

        Assert.Contains("tells you more about it", text);
        Assert.EndsWith("What they wrote:\nTwo languages mixed.\nThe girl is Zlata, a child of five.", text); // the last thing the AI reads, word for word
        Assert.True(text.IndexOf("These names and terms", StringComparison.Ordinal) < text.IndexOf("tells you more about it", StringComparison.Ordinal));
        Assert.Contains("answer with the corrected text only", text); // said again, so that a note cannot ask for a translation
        Assert.Contains("Answer with the corrected text only", text);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("  \r\n\t ")]
    public void Nothing_written_changes_nothing_in_the_instructions(string? notes)
    {
        Assert.Equal(SpeechCorrection.SystemText("English", []), SpeechCorrection.SystemText("English", [], notes));
        Assert.DoesNotContain("tells you more about it", SpeechCorrection.SystemText("English", [], notes));
    }

    [Fact]
    public void The_notes_are_cleaned_line_ends_made_the_same_and_blank_space_taken_off()
    {
        Assert.Equal("one\ntwo\n\nthree", SpeechCorrection.CleanNotes("  \r\none\r\ntwo\r\n\r\nthree\r  \n"));
        Assert.Equal(string.Empty, SpeechCorrection.CleanNotes(null));
        Assert.Equal(string.Empty, SpeechCorrection.CleanNotes(" \n "));
    }

    [Fact]
    public void Notes_longer_than_the_most_are_cut_and_not_through_a_pair_of_surrogates()
    {
        var cut = SpeechCorrection.CleanNotes(new string('a', SpeechCorrection.MaximumNotes + 300));
        Assert.Equal(SpeechCorrection.MaximumNotes, cut.Length);

        // The last character that fits is the first half of a letter that is two characters long: it is left out
        var text = new string('a', SpeechCorrection.MaximumNotes - 1) + "\U0001F600" + "b";
        var cleaned = SpeechCorrection.CleanNotes(text);
        Assert.Equal(SpeechCorrection.MaximumNotes - 1, cleaned.Length);
        Assert.All(cleaned, c => Assert.False(char.IsSurrogate(c)));

        // Short notes are not touched
        Assert.Equal("short", SpeechCorrection.CleanNotes("short"));
        Assert.Equal(1500, SpeechCorrection.MaximumNotes);
    }

    [Fact]
    public void The_notes_that_are_given_to_the_model_have_the_same_limit_whatever_is_passed()
    {
        var text = SpeechCorrection.SystemText("English", [], new string('x', 5000));

        var written = text[(text.IndexOf("What they wrote:\n", StringComparison.Ordinal) + "What they wrote:\n".Length)..];
        Assert.Equal(SpeechCorrection.MaximumNotes, written.Length);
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
