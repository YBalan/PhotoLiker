namespace PhotoLiker.VoiceOver.Tests;

/// <summary>What is done to many lines at once: a pasted text cut into lines and laid over a time, lines moved, stretched or spread, speakers, the voice fitted to the time, subtitles that tell who speaks, and the subtitles inside a video.</summary>
public class LineToolsTests
{
    private static ScriptLine Line(double start, double end, string text, int speaker = 0, string spoken = "") => new() { Start = start, End = end, Speaker = speaker, Text = text, Spoken = spoken };

    private static Script ScriptOf(params ScriptLine[] lines)
    {
        var script = ScriptEditor.NewByHand("en");
        script.Lines.AddRange(lines);
        return script;
    }

    // ── A pasted text cut into pieces ──────────────────────────────────────

    [Fact]
    public void A_text_is_cut_into_its_sentences()
    {
        Assert.Equal(["Hello there.", "How are you?", "I am fine!"], TextSplitter.Pieces("Hello there. How are you? I am fine!", SplitBy.Sentence));
        Assert.Equal(["Привіт, світе.", "Як справи?", "Добре!"], TextSplitter.Pieces("Привіт, світе. Як справи? Добре!", SplitBy.Sentence));
        Assert.Equal(["No full stop at the end"], TextSplitter.Pieces("No full stop at the end", SplitBy.Sentence));
    }

    [Theory]
    [InlineData("Dr. Smith went home. He slept.", "Dr. Smith went home.|He slept.")]
    [InlineData("J. R. Tolkien wrote it. Yes.", "J. R. Tolkien wrote it.|Yes.")]
    [InlineData("It costs 3.5 dollars. Cheap.", "It costs 3.5 dollars.|Cheap.")]
    [InlineData("Wait... what? No!", "Wait... what?|No!")]
    [InlineData("Is it? Yes... It is.", "Is it?|Yes...|It is.")]
    [InlineData("List: apples, etc. and more. Done.", "List: apples, etc. and more.|Done.")]
    [InlineData("He said \"Go.\" Then he left.", "He said \"Go.\"|Then he left.")]
    [InlineData("\"Really?!\" she asked. Yes.", "\"Really?!\" she asked.|Yes.")]
    [InlineData("Visit www.site.com today. Thanks.", "Visit www.site.com today.|Thanks.")]
    [InlineData("Вона народилася у 1990 р. в м. Києві. Вона щаслива.", "Вона народилася у 1990 р. в м. Києві.|Вона щаслива.")]
    [InlineData("Що? навіщо? Тому.", "Що? навіщо?|Тому.")]
    [InlineData("Wait… then go.", "Wait… then go.")]
    public void A_sentence_does_not_end_at_an_abbreviation_an_initial_a_number_or_a_small_letter(string text, string expected) =>
        Assert.Equal(expected.Split('|'), TextSplitter.Pieces(text, SplitBy.Sentence));

    [Fact]
    public void A_paragraph_ends_a_sentence_and_the_breaks_of_a_text_that_was_wrapped_do_not()
    {
        Assert.Equal(["First paragraph", "Second one."], TextSplitter.Pieces("First paragraph\n\nSecond one.", SplitBy.Sentence));
        Assert.Equal(["This is one sentence.", "And two."], TextSplitter.Pieces("This is one\nsentence. And\r\ntwo.", SplitBy.Sentence));
    }

    [Fact]
    public void A_text_is_cut_into_its_paragraphs_or_its_lines()
    {
        Assert.Equal(["A. B.", "C wrapped here."], TextSplitter.Pieces("A. B.\n\n\n  C wrapped\nhere.  ", SplitBy.Paragraph));
        Assert.Equal(["one", "two", "three"], TextSplitter.Pieces("one\n\n two \r\nthree\n", SplitBy.Line));
        Assert.Equal(["A.", "B."], TextSplitter.Pieces("A." + (char)0x2028 + "B.", SplitBy.Line)); // the line separator of a text pasted from a web page
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("  \n \r\n  ")]
    public void Nothing_is_no_pieces(string? text)
    {
        foreach (var by in Enum.GetValues<SplitBy>())
            Assert.Empty(TextSplitter.Pieces(text, by));
    }

    // ── When each piece is said ────────────────────────────────────────────

    [Fact]
    public void The_time_is_shared_by_the_letters_of_the_pieces_or_equally()
    {
        var times = ScriptEditor.Times(["aaaa", "bb"], 0, 6, 0);
        Assert.Equal([(0.0, 4.0), (4.0, 6.0)], times.Select(t => (Math.Round(t.Start, 6), Math.Round(t.End, 6))));

        times = ScriptEditor.Times(["aaaa", "bb"], 0, 6, 0, byLetters: false);
        Assert.Equal([(0.0, 3.0), (3.0, 6.0)], times.Select(t => (Math.Round(t.Start, 6), Math.Round(t.End, 6))));

        // The silence between them comes out of the time that is shared
        times = ScriptEditor.Times(["aaaa", "bb"], 1, 7, 0.5);
        Assert.Equal(1, times[0].Start, 6);
        Assert.Equal(times[0].End + 0.5, times[1].Start, 6);
        Assert.Equal(7, times[1].End, 6);
        Assert.Equal(2 * (times[1].End - times[1].Start), times[0].End - times[0].Start, 6); // four letters to two
    }

    [Fact]
    public void A_short_piece_is_given_the_least_a_line_can_be_and_the_others_share_the_rest()
    {
        var times = ScriptEditor.Times(["a", new string('b', 28)], 0, 1, 0);
        Assert.Equal(ScriptEditor.MinimumSeconds, times[0].End - times[0].Start, 6);
        Assert.Equal(1, times[1].End, 6);
        Assert.Equal(times[0].End, times[1].Start, 6);
    }

    [Fact]
    public void When_there_is_too_little_room_the_silences_give_way_first()
    {
        var times = ScriptEditor.Times(["a", "b", "c"], 0, 1, 0.5);
        Assert.Equal(0.35, times[1].Start - times[0].End, 6); // the silence was made smaller: the three lines keep their least length
        Assert.All(times, t => Assert.True(t.End - t.Start >= ScriptEditor.MinimumSeconds - 1e-9));
        Assert.Equal(1, times[2].End, 6);

        // With less room than the lines can have, they still do not run over each other and end where the time does
        times = ScriptEditor.Times(["a", "b", "c"], 0, 0.25, 1);
        Assert.Equal(0.25, times[2].End, 6);
        Assert.True(times[0].End <= times[1].Start + 1e-9 && times[1].End <= times[2].Start + 1e-9);
        Assert.Empty(ScriptEditor.Times([], 0, 5, 0));
    }

    [Fact]
    public void Pieces_are_laid_as_lines_of_a_speaker_and_the_old_lines_are_kept_or_taken_away()
    {
        var script = ScriptOf(Line(0, 1, "old"));
        var first = ScriptEditor.Spread(script, ["One.", "Two."], 1, 10, 14, 0, byLetters: true, replace: false);
        Assert.Equal(["old", "One.", "Two."], script.Lines.Select(l => l.Text));
        Assert.Equal(1, first);
        Assert.Equal([1, 1], script.Lines.Skip(1).Select(l => l.Speaker));
        Assert.Contains(script.Speakers, s => s.Number == 1); // the speaker is made when the script has none by that number
        Assert.Equal((10.0, 14.0), (script.Lines[1].Start, script.Lines[2].End));

        first = ScriptEditor.Spread(script, ["Only."], 0, 0, 3, 0, byLetters: true, replace: true);
        Assert.Equal(["Only."], script.Lines.Select(l => l.Text));
        Assert.Equal(0, first);
        Assert.Equal(-1, ScriptEditor.Spread(script, [], 0, 0, 3, 0, true, replace: true));
        Assert.Empty(script.Lines);
    }

    [Fact]
    public void Pieces_laid_among_lines_that_are_kept_are_put_in_the_order_of_their_start()
    {
        var script = ScriptOf(Line(0, 1, "a"), Line(20, 21, "z"));
        var first = ScriptEditor.Spread(script, ["m1", "m2"], 0, 5, 9, 0, true, replace: false);
        Assert.Equal(["a", "m1", "m2", "z"], script.Lines.Select(l => l.Text));
        Assert.Equal(1, first);
    }

    [Fact]
    public void Lines_are_laid_over_a_time_again_and_keep_their_order()
    {
        var script = ScriptOf(Line(0, 1, "aaaa"), Line(2, 3, "bb"), Line(9, 10, "kept"));
        Assert.True(ScriptEditor.Respread(script, [1, 0, 1, 7], 10, 16, 0, byLetters: true)); // places twice, or that are not lines, are counted once or not at all
        Assert.Equal((10.0, 14.0), (Math.Round(script.Lines[0].Start, 6), Math.Round(script.Lines[0].End, 6)));
        Assert.Equal((14.0, 16.0), (Math.Round(script.Lines[1].Start, 6), Math.Round(script.Lines[1].End, 6)));
        Assert.Equal((9.0, 10.0), (script.Lines[2].Start, script.Lines[2].End)); // the one that was not picked is not touched

        Assert.False(ScriptEditor.Respread(script, [], 0, 5, 0, true));
        Assert.False(ScriptEditor.Respread(script, [0], 5, 5, 0, true)); // no time
        Assert.True(ScriptEditor.Respread(script, [0, 1], 0, 6, 0, byLetters: false));
        Assert.Equal((0.0, 3.0), (script.Lines[0].Start, script.Lines[0].End));
    }

    // ── Moved, stretched ───────────────────────────────────────────────────

    [Fact]
    public void Lines_are_moved_later_or_earlier_but_not_before_the_start_of_the_video()
    {
        var script = ScriptOf(Line(1, 2, "a"), Line(3, 4, "b"), Line(5, 6, "c"));
        Assert.Equal(2.5, ScriptEditor.Shift(script, [1, 2], 2.5));
        Assert.Equal([(1.0, 2.0), (5.5, 6.5), (7.5, 8.5)], script.Lines.Select(l => (l.Start, l.End)));

        // Earlier: the first of them reaches the start of the video and they all stop there
        Assert.Equal(-1, ScriptEditor.Shift(script, [0], -4));
        Assert.Equal((0.0, 1.0), (script.Lines[0].Start, script.Lines[0].End));

        Assert.Equal(0, ScriptEditor.Shift(script, [], 3));
        Assert.Equal(0, ScriptEditor.Shift(script, [9], 3));
    }

    [Fact]
    public void Lines_are_stretched_to_a_new_time_and_the_spaces_between_them_stay_in_proportion()
    {
        var script = ScriptOf(Line(10, 12, "a"), Line(14, 16, "b"), Line(18, 20, "c"));

        // 10..20 becomes 5..35 (three times as long): a drift that grows with the time is mended
        Assert.True(ScriptEditor.Stretch(script, [0, 1, 2], 5, 35));
        Assert.Equal([(5.0, 11.0), (17.0, 23.0), (29.0, 35.0)], script.Lines.Select(l => (Math.Round(l.Start, 6), Math.Round(l.End, 6))));

        Assert.False(ScriptEditor.Stretch(script, [0], 5, 5)); // the end is not after the start
        Assert.False(ScriptEditor.Stretch(script, [0], -1, 5));
        Assert.False(ScriptEditor.Stretch(script, [], 1, 5));
        Assert.False(ScriptEditor.Stretch(ScriptOf(Line(3, 3, "a")), [0], 1, 5)); // nothing to stretch
    }

    // ── Many lines ─────────────────────────────────────────────────────────

    [Fact]
    public void Several_lines_are_taken_away_and_the_one_that_is_next_to_the_first_is_given()
    {
        var script = ScriptOf(Line(0, 1, "a"), Line(1, 2, "b"), Line(2, 3, "c"), Line(3, 4, "d"), Line(4, 5, "e"));
        Assert.Equal(1, ScriptEditor.DeleteMany(script, [3, 1, 1, 9])); // places twice, or that are not lines, count once or not at all
        Assert.Equal(["a", "c", "e"], script.Lines.Select(l => l.Text));

        Assert.Equal(0, ScriptEditor.DeleteMany(script, [1, 2])); // the one after the first is gone too: the last one is next to it
        Assert.Equal(["a"], script.Lines.Select(l => l.Text));
        Assert.Equal(-1, ScriptEditor.DeleteMany(script, [0]));
        Assert.Equal(-1, ScriptEditor.DeleteMany(script, [0]));
    }

    [Fact]
    public void A_run_of_lines_is_joined_into_the_first()
    {
        var script = ScriptOf(Line(0, 1, "a"), Line(1, 2, "b"), Line(2, 3, "c"), Line(3, 4, "d"));
        Assert.True(ScriptEditor.MergeRange(script, 1, 3));
        Assert.Equal(["a", "b c d"], script.Lines.Select(l => l.Text));
        Assert.Equal((1.0, 4.0), (script.Lines[1].Start, script.Lines[1].End));
        Assert.False(ScriptEditor.MergeRange(script, 1, 1));
        Assert.False(ScriptEditor.MergeRange(script, 1, 5));
        Assert.False(ScriptEditor.MergeRange(script, -1, 1));
    }

    [Fact]
    public void A_line_is_added_where_the_player_is_by_the_speaker_who_is_said_there()
    {
        var script = ScriptOf(Line(0, 2, "a", speaker: 0), Line(4, 6, "b", speaker: 1), Line(10, 12, "c", speaker: 0));
        script.Speakers.Add(new ScriptSpeaker { Number = 1 });

        var at = ScriptEditor.AddAt(script, 5, 60);
        Assert.Equal(2, at);
        Assert.Equal((5.0, 7.0, 1), (script.Lines[2].Start, script.Lines[2].End, script.Lines[2].Speaker)); // the speaker of the line that starts before it
        Assert.Equal(["a", "b", "", "c"], script.Lines.Select(l => l.Text));

        Assert.Equal(1, ScriptEditor.AddAt(script, 0, 60)); // where a line starts already: after it, as lines that start together stay in the order they were made
        Assert.Equal(0, script.Lines[1].Speaker);

        // Close to the end of the video it is as long as the video leaves
        at = ScriptEditor.AddAt(script, 59, 60);
        Assert.Equal((59.0, 60.0), (script.Lines[at].Start, script.Lines[at].End));
        // Past the end of the video (the length is not known, or the time is beyond it): the usual length
        at = ScriptEditor.AddAt(script, 100, 60);
        Assert.Equal(102.0, script.Lines[at].End);
        Assert.Equal(0, ScriptEditor.AddAt(ScriptEditor.NewByHand("en"), -3, 0)); // a time before the start is the start
    }

    // ── Speakers ───────────────────────────────────────────────────────────

    [Fact]
    public void A_speaker_is_added_with_the_next_number_and_taken_away_when_no_line_is_theirs()
    {
        var script = ScriptOf(Line(0, 1, "a", speaker: 0));
        var added = ScriptEditor.AddSpeaker(script);
        Assert.Equal(1, added.Number);
        Assert.Equal(0, ScriptEditor.AddSpeaker(new Script()).Number); // an empty list starts at 0
        Assert.Equal(2, ScriptEditor.AddSpeaker(script).Number);

        script.Lines[0].Speaker = 2;
        Assert.False(ScriptEditor.RemoveSpeaker(script, 2)); // a line is theirs
        Assert.True(ScriptEditor.RemoveSpeaker(script, 1));
        Assert.Equal([0, 2], script.Speakers.Select(s => s.Number));
        Assert.True(ScriptEditor.RemoveSpeaker(script, 0));
        Assert.False(ScriptEditor.RemoveSpeaker(script, 2)); // the only one that is left
        Assert.False(ScriptEditor.RemoveSpeaker(script, 7)); // not there
    }

    [Fact]
    public void Lines_are_given_to_a_speaker_and_the_speaker_is_made_when_there_is_none_by_that_number()
    {
        var script = ScriptOf(Line(0, 1, "a"), Line(1, 2, "b"), Line(2, 3, "c", speaker: 4));
        Assert.Equal(1, ScriptEditor.SetSpeaker(script, [1, 2, 8], 4)); // the third is theirs already, and there is no line 8
        Assert.Equal([0, 4, 4], script.Lines.Select(l => l.Speaker));
        Assert.Contains(script.Speakers, s => s.Number == 4);
        Assert.Equal(0, ScriptEditor.SetSpeaker(script, [1], 4)); // already theirs
    }

    // ── The voice and the time ─────────────────────────────────────────────

    [Fact]
    public void The_voice_that_fits_runs_a_little_faster_or_runs_on_is_told_apart()
    {
        // The voices are 1.0, 2.0 (3.0 room: fits), 2.5 (a 2.0 room: 1.25 times faster), 4 (a 2.0 room: more than 1.3), 1.0 (the last one: all the room it needs)
        var script = ScriptOf(Line(0, 3, "a"), Line(3, 6, "b"), Line(6, 8, "c"), Line(8, 10, "d"), Line(10, 12, "e"), Line(12, 13, "none"));
        var check = VoiceFit.Check(script, [1.0, 2.0, 2.5, 4.0, 1.0, null]);

        Assert.Equal([LineFit.Fits, LineFit.Fits, LineFit.SpedUp, LineFit.RunsOn, LineFit.Fits, LineFit.NoVoice], check.Select(c => c.Fit));
        Assert.Equal(3, check[0].Room, 6);
        Assert.Equal(2.5 / 2.0, check[2].Speed, 6);
        Assert.Equal(1.3, check[3].Speed, 6); // it is sped up as far as it may be and still runs on
        Assert.Equal(1, check[1].Speed);
        Assert.Equal(0, check[4].Room); // the last one that has a voice has the rest of the video
        Assert.Equal(0, check[5].Voice);
    }

    [Fact]
    public void The_voice_that_runs_on_pushes_the_next_phrase_later_as_the_track_does()
    {
        var script = ScriptOf(Line(0, 2, "a"), Line(1, 3, "b"), Line(30, 31, "c"));
        var check = VoiceFit.Check(script, [4.0, 1.0, 1.0]); // 4 s of voice in a time that is 1 s before the next line (overlapping lines are said one after the other)

        Assert.Equal(LineFit.RunsOn, check[0].Fit);
        Assert.Equal(0, check[0].Start);
        Assert.Equal(1.3, check[0].Speed, 6);
        Assert.Equal(4.0 / 1.3 + 0.15, check[1].Start, 6); // it begins when the first is over (said at its faster pace), and a little gap
        Assert.Equal(LineFit.Fits, check[1].Fit);

        // A line that is pushed past the line after it has no room at all: it runs on
        var pushed = VoiceFit.Check(ScriptOf(Line(0, 2, "a"), Line(1, 3, "b"), Line(3, 5, "c")), [4.0, 1.0, 1.0]);
        Assert.Equal(LineFit.RunsOn, pushed[1].Fit);

        // A room that is next to none cannot be used to say it faster: it runs on at its own pace
        var tight = VoiceFit.Check(ScriptOf(Line(0, 1, "a"), Line(0.1, 1, "b")), [2.0, 1.0]);
        Assert.Equal(LineFit.RunsOn, tight[0].Fit);
        Assert.Equal(1, tight[0].Speed);
    }

    [Fact]
    public void Writing_the_voice_back_gives_each_line_the_time_of_its_voice_and_pushes_the_ones_after_a_long_voice()
    {
        var script = ScriptOf(Line(0, 10, "a"), Line(2, 3, "b"), Line(20, 21, "none"), Line(30, 31, "c"));
        var changed = VoiceFit.Apply(script, [2.0, 3.0, null, 1.5]);

        Assert.Equal(3, changed);
        Assert.Equal((0.0, 2.0), (script.Lines[0].Start, script.Lines[0].End));
        Assert.Equal(2.15, script.Lines[1].Start, 6); // the voice of the first runs to 2.0 and a little gap
        Assert.Equal(5.15, script.Lines[1].End, 6);
        Assert.Equal((20.0, 21.0), (script.Lines[2].Start, script.Lines[2].End)); // no voice: not touched
        Assert.Equal((30.0, 31.5), (script.Lines[3].Start, script.Lines[3].End));

        // A line that is as it should be is not counted
        Assert.Equal(0, VoiceFit.Apply(script, [2.0, 3.0, null, 1.5]));
    }

    // ── How the voice as a whole goes with the lines and the video ──────────

    [Fact]
    public void Each_line_knows_where_its_voice_ends_and_where_the_next_one_begins()
    {
        var script = ScriptOf(Line(0, 3, "a"), Line(3, 6, "b"), Line(6, 8, "c"), Line(8, 10, "d"));
        var check = VoiceFit.Check(script, [1.0, null, 2.6, 4.0]);

        Assert.Equal(1.0, check[0].End, 6); // fits: its own length
        Assert.Equal(6.0, check[0].NextStart); // the next that has a voice (the second has none)
        Assert.Equal(6.0 + 2.6 / 1.3, check[2].End, 6); // 2.6 s in the 2 s that are left is said 1.3 times faster (too long even so, it runs on)
        Assert.Equal(8.0, check[2].NextStart);
        Assert.Null(check[3].NextStart); // the last one has the rest of the video
        Assert.Equal(check[1].Start, check[1].End, 6); // no voice: it ends where it begins
    }

    [Fact]
    public void A_voice_that_is_longer_than_the_lines_is_told_by_how_much_and_where_it_ends_after_the_video()
    {
        // Spanish after Ukrainian: four lines of 3 s said in 4.2 s each
        var script = ScriptOf(Line(0, 3, "a"), Line(3, 6, "b"), Line(6, 9, "c"), Line(9, 12, "d"));
        var check = VoiceFit.Check(script, [4.2, 4.2, 4.2, 4.2]);
        var summary = VoiceFit.Summarize(script, check, 12);

        Assert.Equal(4, summary.Voiced);
        Assert.Equal(3, summary.RunsOn); // the last one has all the room it needs
        Assert.Equal(0, summary.SpedUp);
        Assert.Equal(16.8, summary.VoiceSeconds, 6);
        Assert.Equal(12.0, summary.LineSeconds, 6);
        Assert.Equal(0.4, summary.Pace, 6); // 40 % longer
        Assert.Equal(check[3].End, summary.VoiceEnd, 6);
        Assert.True(summary.EndsAfterVideo);
        Assert.Equal(summary.VoiceEnd - 12, summary.PastEnd, 6);
        Assert.False(summary.AllFit);
        Assert.True(summary.MostLate > 1); // the voices that run on pushed the last one later than its line
        Assert.Equal(check[3].Start - 9, summary.MostLate, 6);
    }

    [Fact]
    public void A_voice_that_is_shorter_than_the_lines_is_told_too_and_nothing_is_wrong_with_it()
    {
        var script = ScriptOf(Line(0, 3, "a"), Line(3, 6, "b"), Line(6, 9, "c"), Line(9, 12, "d"));
        var summary = VoiceFit.Summarize(script, VoiceFit.Check(script, [2.0, 2.0, 2.0, 2.0]), 14);

        Assert.Equal(-1.0 / 3, summary.Pace, 6);
        Assert.Equal(11.0, summary.VoiceEnd, 6);
        Assert.Equal(-3.0, summary.PastEnd, 6);
        Assert.True(summary.EndsBeforeVideo);
        Assert.False(summary.EndsAfterVideo);
        Assert.True(summary.AllFit); // shorter is not a lack of fit: every line is said in its time
        Assert.Equal(0, summary.MostLate);
    }

    [Fact]
    public void A_voice_that_ends_within_a_second_of_the_video_is_not_before_or_after_it()
    {
        var script = ScriptOf(Line(0, 3, "a"), Line(3, 6, "b"));
        var summary = VoiceFit.Summarize(script, VoiceFit.Check(script, [2.5, 2.5]), 6.5); // ends at 5.5

        Assert.Equal(-1.0, summary.PastEnd, 6);
        Assert.False(summary.EndsBeforeVideo); // a second is the least that is told
        Assert.False(summary.EndsAfterVideo);
    }

    [Fact]
    public void A_video_whose_length_is_not_known_has_no_end_to_run_past()
    {
        var script = ScriptOf(Line(0, 1, "a"), Line(1, 2, "b"));
        var summary = VoiceFit.Summarize(script, VoiceFit.Check(script, [5.0, 5.0]), 0);

        Assert.Equal(0, summary.PastEnd);
        Assert.False(summary.EndsAfterVideo);
        Assert.False(summary.AllFit == false && summary.RunsOn == 0); // the first runs on; the video has nothing to do with it
        Assert.Equal(1, summary.RunsOn);
    }

    [Fact]
    public void Lines_that_have_words_and_no_voice_are_counted_and_the_ones_with_nothing_to_say_are_not()
    {
        var script = ScriptOf(Line(0, 3, "a"), Line(3, 6, "b"), Line(6, 9, "   "), Line(9, 12, "d", spoken: "dd"));
        var summary = VoiceFit.Summarize(script, VoiceFit.Check(script, [2.0, null, null, null]), 12);

        Assert.Equal(1, summary.Voiced);
        Assert.Equal(2, summary.NotVoiced); // the second and the fourth; the third says nothing
        Assert.Equal(3.0, summary.LineSeconds, 6); // only the line that has a voice counts for the time
    }

    [Fact]
    public void Nothing_is_told_when_no_line_has_a_voice()
    {
        var script = ScriptOf(Line(0, 3, "a"));
        var summary = VoiceFit.Summarize(script, VoiceFit.Check(script, [null]), 10);

        Assert.False(summary.Any);
        Assert.Equal(0, summary.PastEnd);
        Assert.False(summary.AllFit);
        Assert.Equal(1, summary.NotVoiced);
    }

    [Fact]
    public void Lines_said_a_little_faster_to_fit_are_counted_apart_from_the_ones_that_run_on()
    {
        var script = ScriptOf(Line(0, 2, "a"), Line(2, 4, "b"), Line(4, 6, "c"));
        var summary = VoiceFit.Summarize(script, VoiceFit.Check(script, [2.4, 1.0, 1.0]), 6); // 2.4 in 2 s: 1.2 times faster

        Assert.Equal(1, summary.SpedUp);
        Assert.Equal(0, summary.RunsOn);
        Assert.False(summary.AllFit); // faster is a fit, but not a clean one
        Assert.False(summary.EndsAfterVideo);
    }

    [Fact]
    public async Task What_the_check_says_is_what_the_voice_track_does()
    {
        using var folder = new TempFolder();
        var script = ScriptOf(Line(0, 2, "a"), Line(1, 3, "b"), Line(2.5, 5, "c"), Line(6, 8, "d"));
        var seconds = new[] { 1.0, 1.5, 2.2, 0.8 };
        var phrases = new List<string?>();
        for (var i = 0; i < seconds.Length; i++)
        {
            var file = folder.File($"{i}.wav");
            var count = (int)(24000 * seconds[i]);
            WavFile.Write(file, [.. Enumerable.Range(0, count).Select(n => 0.4f * (float)Math.Sin(2 * Math.PI * 300 * n / 24000.0))], 24000);
            phrases.Add(file);
        }

        // The length of a phrase is measured as the track sees it (the little silence at its ends is left out)
        var measured = await VoiceFit.MeasureAsync(phrases, null, CancellationToken.None);
        Assert.All(measured.Zip(seconds), pair => Assert.InRange(pair.First!.Value, pair.Second - 0.01, pair.Second + 0.07));

        var check = VoiceFit.Check(script, measured);
        var placed = await VoiceTrack.BuildAsync(script, phrases, folder.File("voice.wav"), new VoiceTrackOptions(), 10, RealFfmpeg.Path, null, CancellationToken.None);

        // The phrases that were not sped up are placed where the check says (a phrase that is sped up needs ffmpeg and is the same to within what the filter does)
        Assert.Equal(check.Count, placed.Count);
        for (var i = 0; i < placed.Count; i++)
            Assert.Equal(check[i].Start, placed[i].Start, 2);
    }

    [Fact]
    public async Task A_phrase_that_is_not_there_or_is_silent_has_no_length()
    {
        using var folder = new TempFolder();
        var silent = folder.File("silent.wav");
        WavFile.Write(silent, new float[24000], 24000);
        var tone = folder.File("tone.wav");
        WavFile.Write(tone, [.. Enumerable.Range(0, 12000).Select(n => 0.4f * (float)Math.Sin(2 * Math.PI * 300 * n / 24000.0))], 24000);

        var measured = await VoiceFit.MeasureAsync([null, folder.File("gone.wav"), silent, tone], null, CancellationToken.None);
        Assert.Equal([null, null, null], measured.Take(3));
        Assert.InRange(measured[3]!.Value, 0.5, 0.6);
    }

    [Fact]
    public async Task An_mp3_phrase_is_measured_too()
    {
        if (RealFfmpeg.Path is null)
            return;

        using var folder = new TempFolder();
        var wav = folder.File("p.wav");
        WavFile.Write(wav, [.. Enumerable.Range(0, 48000).Select(n => 0.4f * (float)Math.Sin(2 * Math.PI * 300 * n / 24000.0))], 24000);
        var mp3 = folder.File("p.mp3");
        await Mp3Files.EncodeAsync(wav, mp3, RealFfmpeg.Path, CancellationToken.None);

        var measured = await VoiceFit.MeasureAsync([mp3, wav], RealFfmpeg.Path, CancellationToken.None);
        Assert.InRange(measured[0]!.Value, 1.9, 2.2); // an MP3 adds a little silence at its start
        Assert.InRange(measured[1]!.Value, 1.99, 2.1);
    }

    // ── Subtitles that tell who speaks ─────────────────────────────────────

    private static string Srt(params (string Time, string Text)[] cues) =>
        string.Concat(cues.Select((c, i) => $"{i + 1}\n{c.Time}\n{c.Text}\n\n"));

    [Fact]
    public void Names_in_front_of_the_words_are_the_speakers_and_a_name_in_capitals_is_written_as_a_name()
    {
        var content = Srt(
            ("00:00:01,000 --> 00:00:02,000", "ANNA: Good morning."),
            ("00:00:02,500 --> 00:00:04,000", "[Ivan]: Hello, Anna."),
            ("00:00:04,500 --> 00:00:05,500", "(Anna): How are you?"),
            ("00:00:06,000 --> 00:00:07,000", "Fine."),
            ("00:00:07,500 --> 00:00:09,000", "[IVAN] And you?"));

        var result = SubtitleReader.ParseSpeakers(content)!;
        Assert.Equal(["Anna", "Ivan"], result.Names);
        Assert.Equal([0, 1, 0, 0, 1], result.Cues.Select(c => c.Speaker)); // "Fine." goes on with the one who spoke
        Assert.Equal(["Good morning.", "Hello, Anna.", "How are you?", "Fine.", "And you?"], result.Cues.Select(c => c.Text));
        Assert.Equal((1.0, 2.0), (result.Cues[0].Start, result.Cues[0].End));
    }

    [Fact]
    public void A_sound_or_a_gesture_in_brackets_is_not_a_name()
    {
        var content = Srt(
            ("00:00:01,000 --> 00:00:02,000", "[laughs] What?"),
            ("00:00:02,500 --> 00:00:04,000", "[MUSIC PLAYING]"),
            ("00:00:04,500 --> 00:00:05,500", "(sighs) Fine."),
            ("00:00:06,000 --> 00:00:07,000", "Note: this is not a speaker."),
            ("00:00:08,000 --> 00:00:09,000", "A very long phrase in capitals that is not a name: Hello."));

        Assert.Null(SubtitleReader.ParseSpeakers(content)); // nothing tells who speaks
    }

    [Fact]
    public void A_dash_says_that_another_person_speaks_and_a_cue_with_two_of_them_is_cut_in_two()
    {
        var content = Srt(
            ("00:00:01,000 --> 00:00:03,000", "- Are you coming?\n- No, I am not."),
            ("00:00:04,000 --> 00:00:05,000", "- Why not?"),
            ("00:00:06,000 --> 00:00:07,000", "Because."),
            ("00:00:08,000 --> 00:00:09,000", "-Fine then."));

        var result = SubtitleReader.ParseSpeakers(content)!;
        Assert.Equal([null, null], result.Names);
        Assert.Equal(["Are you coming?", "No, I am not.", "Why not?", "Because.", "Fine then."], result.Cues.Select(c => c.Text));
        Assert.Equal([0, 1, 0, 0, 1], result.Cues.Select(c => c.Speaker));

        // The time of the cue is shared by the letters of its parts, one after the other
        var (first, second) = (result.Cues[0], result.Cues[1]);
        Assert.Equal(1.0, first.Start, 6);
        Assert.Equal(first.End, second.Start, 6);
        Assert.Equal(3.0, second.End, 6);
        Assert.Equal(first.Text.Count(char.IsLetter) / (double)(first.Text.Count(char.IsLetter) + second.Text.Count(char.IsLetter)) * 2.0, first.End - first.Start, 2);
    }

    [Fact]
    public void A_file_that_has_no_marks_has_no_speakers_to_tell()
    {
        Assert.Null(SubtitleReader.ParseSpeakers(Srt(("00:00:01,000 --> 00:00:02,000", "Just words."), ("00:00:03,000 --> 00:00:04,000", "-5 degrees."))));
        Assert.Null(SubtitleReader.ParseSpeakers(string.Empty));
    }

    [Fact]
    public void The_speakers_of_a_script_that_is_replaced_keep_their_voices()
    {
        var found = SubtitleReader.ParseSpeakers(Srt(("00:00:01,000 --> 00:00:02,000", "ANNA: Hi."), ("00:00:03,000 --> 00:00:04,000", "IVAN: Hello.")))!;
        var before = new[] { new ScriptSpeaker { Number = 0, Name = "Mum", Voice = "piper|a" }, new ScriptSpeaker { Number = 1, Voice = "piper|b" }, new ScriptSpeaker { Number = 2, Name = "Gone" } };

        var script = ScriptEditor.FromSpokenCues(found, "en", before);
        Assert.Equal(["Anna", "Ivan"], script.Speakers.Select(s => s.Name)); // the names of the file are the names
        Assert.Equal(["piper|a", "piper|b"], script.Speakers.Select(s => s.Voice)); // the voices the person chose stay
        Assert.Equal([0, 1], script.Lines.Select(l => l.Speaker));
        Assert.Equal("en", script.Language);

        // A speaker that the file does not name keeps the name the person gave
        var dashes = SubtitleReader.ParseSpeakers(Srt(("00:00:01,000 --> 00:00:03,000", "- Hi.\n- Hello.")))!;
        Assert.Equal(["Mum", string.Empty], ScriptEditor.FromSpokenCues(dashes, "en", before).Speakers.Select(s => s.Name));
    }

    // ── The subtitles inside a video ───────────────────────────────────────

    private const string Described = """
        Input #0, matroska,webm, from 'film.mkv':
          Metadata:
            title           : A film
          Duration: 00:01:30.00, start: 0.000000, bitrate: 1200 kb/s
          Stream #0:0(eng): Video: h264 (High), yuv420p(progressive), 1280x720, 25 fps, 25 tbr (default)
            Metadata:
              title           : Main
          Stream #0:1(ukr): Audio: aac (LC), 48000 Hz, stereo, fltp (default)
          Stream #0:2(eng): Subtitle: subrip (default)
            Metadata:
              title           : English SDH
          Stream #0:3(ukr): Subtitle: ass
          Stream #0:4[0x4](und): Subtitle: hdmv_pgs_subtitle, 1920x1080
            Metadata:
              title           : Forced
          Stream #0:5: Subtitle: mov_text (tx3g / 0x67337874), 0 kb/s
        At least one output file must be specified
        """;

    [Fact]
    public void The_tracks_of_subtitles_are_read_from_what_ffmpeg_says_of_a_file()
    {
        var streams = SubtitleStreams.Parse(Described);

        Assert.Equal([2, 3, 4, 5], streams.Select(s => s.Stream));
        Assert.Equal(["subrip", "ass", "hdmv_pgs_subtitle", "mov_text"], streams.Select(s => s.Codec));
        Assert.Equal(["eng", "ukr", "und", string.Empty], streams.Select(s => s.Language));
        Assert.Equal(["English SDH", string.Empty, "Forced", string.Empty], streams.Select(s => s.Title)); // the title of the video stream is not theirs
        Assert.Equal([true, true, false, true], streams.Select(s => s.IsText)); // a picture of words cannot be taken as text
        Assert.Equal(["en", "uk", string.Empty, string.Empty], streams.Select(s => s.LanguageCode));
        Assert.Empty(SubtitleStreams.Parse("Stream #0:0: Video: h264\nStream #0:1: Audio: aac"));
        Assert.Empty(SubtitleStreams.Parse(string.Empty));
    }

    [Fact]
    public void A_track_is_described_for_the_person_who_chooses_it()
    {
        var streams = SubtitleStreams.Parse(Described);
        Assert.Equal("English SDH, English (subrip)", streams[0].Describe(code => code == "en" ? "English" : code));
        Assert.Equal("uk (ass)", streams[1].Describe());
        Assert.Equal("Forced, und (hdmv_pgs_subtitle)", streams[2].Describe());
        Assert.Equal("mov_text", streams[3].Describe());
    }

    [Fact]
    public async Task The_subtitles_of_a_real_video_are_listed_and_taken_out_as_text()
    {
        if (RealFfmpeg.Path is null)
            return;

        using var folder = new TempFolder();
        var silent = RealFfmpeg.MakeVideo(folder.Path, "film.mp4", 6)!;
        var srt = folder.File("in.srt");
        File.WriteAllText(srt, Srt(("00:00:01,000 --> 00:00:02,500", "Привіт, світе."), ("00:00:03,000 --> 00:00:04,000", "Як справи?")), new System.Text.UTF8Encoding(false));
        var withSubtitles = folder.File("with.mp4");
        RealFfmpeg.Execute("-i", silent, "-i", srt, "-c", "copy", "-c:s", "mov_text", "-metadata:s:s:0", "language=ukr", "-metadata:s:s:0", "title=Українські", withSubtitles);

        Assert.Empty(await SubtitleStreams.ListAsync(silent, RealFfmpeg.Path, CancellationToken.None));
        var streams = await SubtitleStreams.ListAsync(withSubtitles, RealFfmpeg.Path, CancellationToken.None);
        var stream = Assert.Single(streams);
        Assert.Equal("mov_text", stream.Codec);
        Assert.Equal("uk", stream.LanguageCode);
        Assert.True(stream.IsText);

        var cues = SubtitleReader.Parse(await SubtitleStreams.ExtractAsync(withSubtitles, stream, RealFfmpeg.Path, CancellationToken.None));
        Assert.Equal(["Привіт, світе.", "Як справи?"], cues.Select(c => c.Text));
        Assert.Equal(1.0, cues[0].Start, 2);
        Assert.Equal(2.5, cues[0].End, 2);
    }

    [Fact]
    public async Task A_track_of_pictures_is_refused_with_a_reason()
    {
        var picture = new SubtitleStream(4, "hdmv_pgs_subtitle", "eng", string.Empty);
        var failure = await Assert.ThrowsAsync<VoiceOverException>(() => SubtitleStreams.ExtractAsync("film.mkv", picture, null, CancellationToken.None));
        Assert.Contains("pictures", failure.Message);
    }
}
