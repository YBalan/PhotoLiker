namespace PhotoLiker.VoiceOver.Tests;

public class ScriptBuilderTests
{
    private static Transcript Say(params (string Text, double Start, double End)[] words) =>
        new() { Language = "en", Duration = words.Max(w => w.End), Words = [.. words.Select(w => new Word(w.Text, w.Start, w.End))] };

    [Fact]
    public void Words_of_one_speaker_close_together_are_one_line()
    {
        var transcript = Say(("Hello", 0.0, 0.4), ("there", 0.5, 0.9), ("my", 1.0, 1.2), ("friend", 1.3, 1.8));

        var script = ScriptBuilder.Fuse(transcript, [new SpeakerTurn(0, 2, 0)]);

        var line = Assert.Single(script.Lines);
        Assert.Equal("Hello there my friend", line.Text);
        Assert.Equal(0.0, line.Start);
        Assert.Equal(1.8, line.End);
    }

    [Fact]
    public void A_change_of_speaker_starts_a_line_in_the_middle_of_a_sentence_too()
    {
        var transcript = Say(("Well", 0.0, 0.3), ("yes", 0.4, 0.7), ("I", 0.8, 0.9), ("do", 1.0, 1.2));

        var script = ScriptBuilder.Fuse(transcript, [new SpeakerTurn(0, 0.75, 0), new SpeakerTurn(0.75, 1.3, 1)]);

        Assert.Equal(["Well yes", "I do"], script.Lines.Select(l => l.Text));
        Assert.Equal([0, 1], script.Lines.Select(l => l.Speaker));
        Assert.Equal(2, script.Speakers.Count);
    }

    [Fact]
    public void A_long_pause_starts_a_line()
    {
        var transcript = Say(("one", 0.0, 0.3), ("two", 2.0, 2.3));

        var script = ScriptBuilder.Fuse(transcript, [new SpeakerTurn(0, 3, 0)]);

        Assert.Equal(2, script.Lines.Count);
    }

    [Fact]
    public void A_sentence_that_ends_with_a_pause_starts_a_line_but_one_without_does_not()
    {
        var withPause = Say(("Hello.", 0.0, 0.4), ("Again", 0.9, 1.2));
        var without = Say(("Hello.", 0.0, 0.4), ("Again", 0.5, 0.8));
        var turn = new[] { new SpeakerTurn(0, 2, 0) };

        Assert.Equal(2, ScriptBuilder.Fuse(withPause, turn).Lines.Count);
        Assert.Single(ScriptBuilder.Fuse(without, turn).Lines);
    }

    [Fact]
    public void A_word_goes_to_the_turn_that_covers_most_of_it()
    {
        var turns = new[] { new SpeakerTurn(0, 1.1, 0), new SpeakerTurn(1.1, 3, 1) };

        Assert.Equal(0, ScriptBuilder.SpeakerOfWord(new Word("a", 0.9, 1.3), turns)); // 0.2 s in the first, 0.2 in the second: the first is found first
        Assert.Equal(1, ScriptBuilder.SpeakerOfWord(new Word("b", 1.0, 1.9), turns)); // 0.1 against 0.8
    }

    [Fact]
    public void A_word_between_turns_goes_to_the_nearest_when_it_is_close_and_to_nobody_when_it_is_not()
    {
        var turns = new[] { new SpeakerTurn(0, 1, 0), new SpeakerTurn(5, 6, 1) };

        Assert.Equal(0, ScriptBuilder.SpeakerOfWord(new Word("a", 1.2, 1.4), turns));
        Assert.Equal(1, ScriptBuilder.SpeakerOfWord(new Word("b", 4.5, 4.7), turns));
        Assert.Null(ScriptBuilder.SpeakerOfWord(new Word("c", 3, 3.2), turns));
    }

    [Fact]
    public void A_word_no_turn_covers_is_said_by_the_speaker_before_it()
    {
        var transcript = Say(("one", 0.0, 0.3), ("two", 0.4, 0.7), ("three", 3.0, 3.3));

        var script = ScriptBuilder.Fuse(transcript, [new SpeakerTurn(0, 1, 1)]);

        Assert.All(script.Lines, l => Assert.Equal(1, l.Speaker));
    }

    [Fact]
    public void With_no_turns_everything_is_said_by_the_first_speaker()
    {
        var script = ScriptBuilder.Fuse(Say(("only", 0, 0.5)), []);

        Assert.Equal(0, script.Lines[0].Speaker);
        Assert.Single(script.Speakers);
    }

    [Fact]
    public void A_text_that_says_nothing_makes_no_lines()
    {
        var script = ScriptBuilder.Fuse(new Transcript { Language = "en" }, []);

        Assert.Empty(script.Lines);
    }

    [Fact]
    public void A_long_run_of_sentences_is_cut_after_a_sentence_when_the_line_is_long_enough()
    {
        var words = new List<(string, double, double)>();
        var t = 0.0;
        for (var s = 0; s < 6; s++)
        {
            for (var w = 0; w < 5; w++)
            {
                words.Add(($"word{w}{(w == 4 ? "." : "")}", t, t + 0.3));
                t += 0.32;
            }
        }

        var script = ScriptBuilder.Fuse(Say([.. words]), [new SpeakerTurn(0, 100, 0)]);

        Assert.True(script.Lines.Count > 1);
        Assert.All(script.Lines, l => Assert.True(l.Text.Length <= ScriptBuilder.LineCharacters + 40));
    }
}

public class ScriptFileTests
{
    [Fact]
    public void A_script_is_kept_in_a_file_with_its_speakers_names_and_voices()
    {
        using var folder = new TempFolder();
        var script = new Script
        {
            Language = "uk",
            SpokenLanguage = "en",
            Speakers = [new ScriptSpeaker { Number = 0, Name = "Olena", Voice = "piper:en_US-amy-medium" }],
            Lines = [new ScriptLine { Start = 1, End = 2.5, Speaker = 0, Text = "Привіт", Spoken = "Hello" }],
        };

        script.Save(folder.File("s.json"));
        var read = Script.Load(folder.File("s.json"))!;

        Assert.Equal("uk", read.Language);
        Assert.Equal("en", read.SpokenLanguage);
        Assert.Equal("Olena", read.Speakers[0].Name);
        Assert.Equal("piper:en_US-amy-medium", read.Speakers[0].Voice);
        Assert.Equal("Hello", read.Lines[0].Spoken);
        Assert.Equal("Hello", read.Lines[0].ToSay);
        Assert.DoesNotContain("toSay", File.ReadAllText(folder.File("s.json")));
    }

    [Fact]
    public void The_letters_of_the_text_are_in_the_file_as_they_are_for_a_person_to_read()
    {
        using var folder = new TempFolder();
        new Script { Lines = [new ScriptLine { Text = "Привіт, світе! «Так»" }] }.Save(folder.File("s.json"));
        new Transcript { Words = [new Word("Привіт", 0, 1)] }.Save(folder.File("t.json"));

        Assert.Contains("Привіт, світе! «Так»", File.ReadAllText(folder.File("s.json")));
        Assert.Contains("Привіт", File.ReadAllText(folder.File("t.json")));
        Assert.Equal("Привіт, світе! «Так»", Script.Load(folder.File("s.json"))!.Lines[0].Text);
    }

    [Fact]
    public void A_line_that_was_not_translated_says_its_own_text()
    {
        Assert.Equal("Привіт", new ScriptLine { Text = "Привіт", Spoken = "  " }.ToSay);
    }

    [Fact]
    public void A_speaker_is_called_by_name_or_by_number()
    {
        var script = new Script { Speakers = [new ScriptSpeaker { Number = 0 }, new ScriptSpeaker { Number = 1, Name = " Mykola " }] };

        Assert.Equal("Speaker 1", script.LabelOf(0));
        Assert.Equal("Mykola", script.LabelOf(1));
        Assert.Equal("Speaker 6", script.LabelOf(5));
        Assert.Equal(2, script.Speakers.Count); // asking for a label does not make a speaker

        Assert.Equal(7, script.SpeakerOf(7).Number); // asking for the speaker does
        Assert.Equal(3, script.Speakers.Count);
    }

    [Fact]
    public void A_file_that_is_missing_or_broken_is_no_script()
    {
        using var folder = new TempFolder();
        File.WriteAllText(folder.File("bad.json"), "[1,2");

        Assert.Null(Script.Load(folder.File("none.json")));
        Assert.Null(Script.Load(folder.File("bad.json")));
    }
}

public class GlossaryTests
{
    [Fact]
    public void A_line_is_a_term_with_aliases_after_the_equals_sign()
    {
        var entries = Glossary.Parse("# my family\nOlena Kovalchuk = Lena, Olenka ; Alyona\n\nKyiv\n= nothing\n  Zlata  =  ");

        Assert.Equal(3, entries.Count);
        Assert.Equal("Olena Kovalchuk", entries[0].Term);
        Assert.Equal(["Lena", "Olenka", "Alyona"], entries[0].Aliases);
        Assert.Equal("Kyiv", entries[1].Term);
        Assert.Empty(entries[1].Aliases);
        Assert.Equal("Zlata", entries[2].Term);
    }

    [Fact]
    public void The_rows_of_a_table_are_the_lines_of_the_glossary_and_back()
    {
        var entries = new[]
        {
            Glossary.Entry(" Olena Kovalchuk ", "Lena,  Olenka ; Alyona, lena, Olena Kovalchuk"),
            Glossary.Entry("Kyiv", ""),
            Glossary.Entry("Zlata", null),
            Glossary.Entry("", "nothing"),
            Glossary.Entry("   ", null),
            Glossary.Entry("# a note", "x"),
            Glossary.Entry("A = B", "C = D"),
        };

        Assert.Equal(4, entries.Count(e => e is not null));
        Assert.Equal(["Lena", "Olenka", "Alyona"], entries[0]!.Aliases); // the same twice, and the term itself, are not aliases
        var text = Glossary.Format(entries.Where(e => e is not null)!);
        Assert.Equal("Olena Kovalchuk = Lena, Olenka, Alyona\nKyiv\nZlata\nA B = C D", text); // an = would be read as the start of the aliases

        var again = Glossary.Parse(text);
        Assert.Equal(["Olena Kovalchuk", "Kyiv", "Zlata", "A B"], again.Select(e => e.Term));
        Assert.Equal(["Lena", "Olenka", "Alyona"], again[0].Aliases);
        Assert.Equal("", Glossary.Format([]));
    }

    [Fact]
    public void The_hint_for_the_speech_model_is_the_terms()
    {
        Assert.Null(Glossary.Prompt([]));
        Assert.Equal("Olena Kovalchuk. Kyiv.", Glossary.Prompt(Glossary.Parse("Olena Kovalchuk = Lena\nKyiv")));
        Assert.True(Glossary.Prompt(Glossary.Parse(string.Join('\n', Enumerable.Range(0, 200).Select(i => "Term number " + i))))!.Length < 450);
    }

    private static IReadOnlyList<Correction> Propose(string text, string glossary) =>
        CorrectionProposer.Propose([new ScriptLine { Text = text }], Glossary.Parse(glossary));

    [Fact]
    public void An_alias_is_proposed_as_the_term()
    {
        var proposals = Propose("Today Lena and I went to the market.", "Olena = Lena");

        var one = Assert.Single(proposals);
        Assert.Equal("Lena", one.Original);
        Assert.Equal("Olena", one.Proposed);
        Assert.Equal(CorrectionReason.Alias, one.Reason);
        Assert.Equal(6, one.Index);
    }

    [Fact]
    public void A_term_in_the_wrong_case_or_with_a_joined_form_is_proposed_as_it_is_written_in_the_list()
    {
        var proposals = Propose("we live in kyiv, kyiv is big", "Kyiv");

        Assert.Equal(2, proposals.Count);
        Assert.All(proposals, p => Assert.Equal(CorrectionReason.Spelling, p.Reason));
    }

    [Fact]
    public void A_term_that_is_written_right_is_left_alone()
    {
        Assert.Empty(Propose("We live in Kyiv.", "Kyiv"));
        Assert.Empty(Propose("Nothing of the kind here.", "Olena Kovalchuk = Lena"));
    }

    [Fact]
    public void A_name_that_sounds_like_the_term_is_proposed()
    {
        // The model writes a name it has not met the way it sounds: Olena -> Alena (one letter), Kovalchuk -> Kovalchook
        var proposals = Propose("Hello Alena, how is Anna?", "Olena\nAnna");

        Assert.Contains(proposals, p => p.Original == "Alena" && p.Proposed == "Olena" && p.Reason == CorrectionReason.Similar);
        Assert.DoesNotContain(proposals, p => p.Original == "Anna");
    }

    [Fact]
    public void A_name_in_the_other_alphabet_is_the_same_name()
    {
        var latin = Propose("Привіт, Олена!", "Olena");
        var cyrillic = Propose("Hello Olena, how are you", "Олена");

        Assert.Contains(latin, p => p.Original == "Олена" && p.Proposed == "Olena");
        Assert.Contains(cyrillic, p => p.Original == "Olena" && p.Proposed == "Олена");
    }

    [Fact]
    public void A_short_word_is_never_taken_for_a_name_by_its_sound()
    {
        Assert.Empty(Propose("Tom went to the town", "Tim"));
    }

    [Fact]
    public void A_name_of_two_words_is_found_whole_and_the_longer_form_wins()
    {
        var proposals = Propose("Olenka Kovalchuk said hello to Olena", "Olena Kovalchuk = Olenka Kovalchuk\nOlena");

        Assert.Equal(["Olenka Kovalchuk"], proposals.Select(p => p.Original));
        Assert.Equal("Olena Kovalchuk", proposals[0].Proposed);
    }

    [Fact]
    public void Corrections_are_made_from_the_end_so_their_places_stay_right()
    {
        var lines = new List<ScriptLine> { new() { Text = "Lena met Lena and Lena" } };
        var proposals = CorrectionProposer.Propose(lines, Glossary.Parse("Olena = Lena"));
        Assert.Equal(3, proposals.Count);

        CorrectionProposer.Apply(lines, proposals);

        Assert.Equal("Olena met Olena and Olena", lines[0].Text);
    }

    [Fact]
    public void Only_the_corrections_that_are_given_are_made_and_a_changed_line_is_not_broken()
    {
        var lines = new List<ScriptLine> { new() { Text = "Lena met Lena" } };
        var proposals = CorrectionProposer.Propose(lines, Glossary.Parse("Olena = Lena"));

        CorrectionProposer.Apply(lines, [proposals[1]]);
        Assert.Equal("Lena met Olena", lines[0].Text);

        lines[0].Text = "Edited by hand";
        CorrectionProposer.Apply(lines, [proposals[0]]); // the words are not where they were: nothing happens
        Assert.Equal("Edited by hand", lines[0].Text);
    }

    [Fact]
    public void The_sure_corrections_of_a_name_are_the_places_where_its_own_aliases_stand_and_nothing_else()
    {
        var glossary = Glossary.Parse("Olena = Lena, Olenka\nKyiv\nMyron = Miron");
        var proposals = Propose("Lena met Olenka in kyiv, and Miron said Olenna came", "Olena = Lena, Olenka\nKyiv\nMyron = Miron");
        Assert.Contains(proposals, p => p.Reason == CorrectionReason.Spelling && p.Original == "kyiv"); // a guess of another kind is among the proposals ...
        Assert.Contains(proposals, p => p.Reason == CorrectionReason.Similar && p.Original == "Olenna"); // ... and so is one that only sounds alike

        var olena = CorrectionProposer.ExactFor(proposals, glossary[0]);
        var kyiv = CorrectionProposer.ExactFor(proposals, glossary[1]);
        var myron = CorrectionProposer.ExactFor(proposals, glossary[2]);

        Assert.Equal(["Lena", "Olenka"], olena.Select(c => c.Original)); // the aliases of the name: both of them
        Assert.All(olena, c => Assert.Equal("Olena", c.Proposed));
        Assert.Empty(kyiv); // written in another case: the person may mean it
        Assert.Equal(["Miron"], myron.Select(c => c.Original)); // the aliases of another name are not taken with it
        Assert.Equal(CorrectionReason.Similar, myron[0].Reason); // listed as "sounds alike" (it is the name that is looked at first), but it is the alias the person wrote
        Assert.DoesNotContain(olena.Concat(myron), c => c.Original == "Olenna"); // what only sounds alike, and is not an alias, is not sure
    }

    [Fact]
    public void The_sure_corrections_of_two_rows_with_the_same_name_are_told_apart_by_the_alias()
    {
        var lines = new List<ScriptLine> { new() { Text = "Lena and Lenka" } };
        var glossary = Glossary.Parse("Olena = Lena\nOlena = Lenka");
        var proposals = CorrectionProposer.Propose(lines, glossary);

        Assert.Equal(["Lena"], CorrectionProposer.ExactFor(proposals, glossary[0]).Select(c => c.Original));
        Assert.Equal(["Lenka"], CorrectionProposer.ExactFor(proposals, glossary[1]).Select(c => c.Original));
    }

    [Fact]
    public void An_alias_that_is_written_with_other_spaces_or_letters_is_still_that_alias()
    {
        var lines = new List<ScriptLine> { new() { Text = "We met Olenka  Kovalchuk today" } };
        var glossary = Glossary.Parse("Olena Kovalchuk = olenka kovalchuk");
        var proposals = CorrectionProposer.Propose(lines, glossary);

        Assert.Single(CorrectionProposer.ExactFor(proposals, glossary[0]));
        Assert.Empty(CorrectionProposer.ExactFor([], glossary[0]));
    }

    [Theory]
    [InlineData("kitten", "sitting", 3)]
    [InlineData("abc", "acb", 1)]
    [InlineData("", "abc", 3)]
    [InlineData("same", "same", 0)]
    public void The_distance_counts_a_swap_as_one_change(string a, string b, int expected) => Assert.Equal(expected, CorrectionProposer.Distance(a, b));

    [Fact]
    public void Letters_that_are_heard_alike_are_the_same_sound()
    {
        Assert.Equal(CorrectionProposer.Sound("Олена"), CorrectionProposer.Sound("Olena"));
        Assert.Equal(CorrectionProposer.Sound("Анна"), CorrectionProposer.Sound("Ana"));
        Assert.Equal(CorrectionProposer.Sound("Юрій"), CorrectionProposer.Sound("Yurii"));
    }
}
