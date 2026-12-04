using System.Text;

namespace PhotoLiker.VoiceOver.Tests;

/// <summary>A script that was not heard: written by hand, or taken from subtitles (a video with no sound has no other way to get one).</summary>
public class HandMadeScriptTests
{
    private static ScriptLine Line(double start, double end, string text, int speaker = 0, string spoken = "") => new() { Start = start, End = end, Speaker = speaker, Text = text, Spoken = spoken };

    private static Script ScriptOf(params ScriptLine[] lines)
    {
        var script = ScriptEditor.NewByHand("en");
        script.Lines.AddRange(lines);
        return script;
    }

    // ── Reading a time ─────────────────────────────────────────────────────

    [Theory]
    [InlineData("1:05.250", 65.25)]
    [InlineData("1:05", 65)]
    [InlineData("65.25", 65.25)]
    [InlineData("65,25", 65.25)]
    [InlineData("0:00.000", 0)]
    [InlineData("  2:03  ", 123)]
    [InlineData("1:02:03.5", 3723.5)]
    [InlineData("125:30", 7530)]
    [InlineData(".5", 0.5)]
    public void A_time_is_read_as_a_person_writes_it(string text, double expected)
    {
        Assert.True(Transcript.TryParseTime(text, out var seconds));
        Assert.Equal(expected, seconds, 6);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData(null)]
    [InlineData("abc")]
    [InlineData("-1")]
    [InlineData("-0:05")]
    [InlineData("1:75")] // seconds are less than 60 when there are minutes before them
    [InlineData("1:60:00")]
    [InlineData("1:2:3:4")]
    [InlineData("1e3")]
    [InlineData("NaN")]
    [InlineData("1::2")]
    [InlineData("1:05.2.5")]
    public void Something_that_is_no_time_is_not_read(string? text) => Assert.False(Transcript.TryParseTime(text, out _));

    [Fact]
    public void A_time_that_is_shown_is_read_back_as_it_was()
    {
        foreach (var seconds in new[] { 0.0, 0.5, 65.25, 599.999, 3723.5 })
        {
            Assert.True(Transcript.TryParseTime(Transcript.Format(seconds), out var back));
            Assert.Equal(seconds, back, 3);
        }
    }

    // ── Subtitles ──────────────────────────────────────────────────────────

    [Fact]
    public void An_srt_file_gives_its_cues_without_the_marks_of_the_format()
    {
        var srt = (char)0xFEFF + "1\r\n00:00:01,500 --> 00:00:03,000\r\n<i>Hello</i> there,\r\n{\\an8}my &amp; friend.\r\n\r\n2\r\n00:00:04,000 --> 00:00:06,250\r\n- Where were you?\r\n- At home.\r\n\r\n3\r\n00:00:07,000 --> 00:00:08,000\r\n\r\n\r\n4\r\n00:01:00,000 --> 00:01:02,000\r\n-5 degrees\r\n";

        var cues = SubtitleReader.Parse(srt);

        Assert.Equal(3, cues.Count); // the third has no words
        Assert.Equal(new Cue(1.5, 3.0, "Hello there, my & friend."), cues[0]);
        Assert.Equal(new Cue(4.0, 6.25, "Where were you? At home."), cues[1]);
        Assert.Equal(new Cue(60, 62, "-5 degrees"), cues[2]); // a dash that is a minus is not the dash of a talk
    }

    [Fact]
    public void A_vtt_file_gives_its_cues_with_or_without_hours_and_ignores_what_is_not_a_cue()
    {
        const string vtt = "WEBVTT\n\nNOTE this is a comment\nand its second line\n\nSTYLE\n::cue { color: red }\n\nintro\n00:01.000 --> 00:03.500 align:start position:10%\n<v Anna>Good <c.yellow>morning</c>.\n\n01:00:00.250 --> 01:00:02.000\nAn hour in.\n";

        var cues = SubtitleReader.Parse(vtt);

        Assert.Equal([new Cue(1, 3.5, "Good morning."), new Cue(3600.25, 3602, "An hour in.")], cues);
    }

    [Fact]
    public void Cues_are_put_in_the_order_of_their_times_and_one_that_ends_before_it_begins_is_left_out()
    {
        var cues = SubtitleReader.Parse("1\n00:00:05,000 --> 00:00:06,000\nlater\n\n2\n00:00:01,000 --> 00:00:02,000\nearlier\n\n3\n00:00:09,000 --> 00:00:08,000\nbackwards\n\n4\n00:00:01,000 --> 00:00:01,500\nsame start\n");

        Assert.Equal(["earlier", "same start", "later"], cues.Select(c => c.Text)); // the order of the file is kept for cues that begin together
    }

    [Fact]
    public void Text_that_has_no_cue_in_it_gives_none()
    {
        Assert.Empty(SubtitleReader.Parse(""));
        Assert.Empty(SubtitleReader.Parse("just some words\n\nand some more"));
    }

    [Fact]
    public void A_file_is_read_as_UTF8_with_or_without_the_mark_UTF16_or_an_old_code_page()
    {
        using var folder = new TempFolder();
        const string text = "1\n00:00:01,000 --> 00:00:02,000\nПривіт, світе\n";

        File.WriteAllBytes(folder.File("plain.srt"), new UTF8Encoding(false).GetBytes(text));
        File.WriteAllBytes(folder.File("bom.srt"), new UTF8Encoding(true).GetPreamble().Concat(Encoding.UTF8.GetBytes(text)).ToArray());
        File.WriteAllBytes(folder.File("utf16.srt"), Encoding.Unicode.GetPreamble().Concat(Encoding.Unicode.GetBytes(text)).ToArray());
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        File.WriteAllBytes(folder.File("old.srt"), Encoding.GetEncoding(1251).GetBytes(text));
        File.WriteAllBytes(folder.File("latin.srt"), Encoding.GetEncoding(1252).GetBytes("1\n00:00:01,000 --> 00:00:02,000\nCafé, señor\n"));

        Assert.Equal(text, SubtitleReader.ReadText(folder.File("plain.srt"), "uk"));
        Assert.Equal(text, SubtitleReader.ReadText(folder.File("bom.srt"), null));
        Assert.Equal(text, SubtitleReader.ReadText(folder.File("utf16.srt"), null));
        Assert.Equal(text, SubtitleReader.ReadText(folder.File("old.srt"), "uk")); // Windows-1251 is what a file of Cyrillic letters that is not UTF-8 is
        Assert.Equal(text, SubtitleReader.ReadText(folder.File("old.srt"), "ru"));
        Assert.Contains("Café, señor", SubtitleReader.ReadText(folder.File("latin.srt"), "en"));
        Assert.Equal("uk", SubtitleReader.GuessLanguage("Привіт, як справи? Я їду до Києва"));
    }

    [Fact]
    public void The_cues_become_the_lines_of_a_script_and_the_speakers_that_were_there_are_kept()
    {
        var speakers = new[] { new ScriptSpeaker { Number = 0, Name = "Anna", Voice = "piper:amy" }, new ScriptSpeaker { Number = 1, Name = "Boris" } };

        var script = ScriptEditor.FromCues([new Cue(1, 2, "One."), new Cue(3, 4, "Two.")], "UK ", speakers);

        Assert.Equal("uk", script.Language);
        Assert.Equal(["One.", "Two."], script.Lines.Select(l => l.Text));
        Assert.All(script.Lines, l => Assert.Equal(0, l.Speaker));
        Assert.Equal(["Anna", "Boris"], script.Speakers.Select(s => s.Name));
        Assert.Equal("piper:amy", script.Speakers[0].Voice);

        var fresh = ScriptEditor.FromCues([new Cue(1, 2, "One.")], "en");
        Assert.Single(fresh.Speakers); // one speaker when there were none
    }

    // ── Adding and taking away ─────────────────────────────────────────────

    [Fact]
    public void A_line_is_added_after_the_one_that_is_picked_and_starts_a_little_after_its_end()
    {
        var script = ScriptOf(Line(0, 2, "one", speaker: 1), Line(10, 12, "three"));

        var at = ScriptEditor.Add(script, 0, 60);

        Assert.Equal(1, at);
        Assert.Equal(["one", "", "three"], script.Lines.Select(l => l.Text));
        Assert.Equal(2.2, script.Lines[1].Start, 3);
        Assert.Equal(4.2, script.Lines[1].End, 3);
        Assert.Equal(1, script.Lines[1].Speaker); // the speaker of the line it follows
        Assert.Contains(script.Speakers, s => s.Number == 1); // and the script knows that speaker
    }

    [Fact]
    public void With_no_line_picked_a_line_is_added_at_the_end_and_in_an_empty_script_at_the_start()
    {
        var script = ScriptOf(Line(0, 2, "one"), Line(3, 5, "two"));

        Assert.Equal(2, ScriptEditor.Add(script, -1, 60));
        Assert.Equal(5.2, script.Lines[2].Start, 3);

        var empty = ScriptEditor.NewByHand("en");
        Assert.Equal(0, ScriptEditor.Add(empty, -1, 60));
        Assert.Equal(0, empty.Lines[0].Start);
        Assert.Equal(ScriptEditor.NewLineSeconds, empty.Lines[0].End);
        Assert.Equal(0, empty.Lines[0].Speaker);
    }

    [Fact]
    public void A_line_added_near_the_end_of_the_video_is_laid_back_over_the_line_before_it_which_is_allowed()
    {
        var script = ScriptOf(Line(0, 9.5, "long"));

        var at = ScriptEditor.Add(script, 0, 10);

        Assert.Equal(10, script.Lines[at].End);
        Assert.Equal(8, script.Lines[at].Start, 3); // two seconds before the end of the video, over the end of the line before
        Assert.Equal([false, true], ScriptEditor.Overlapping(script));

        // A video shorter than a new line
        var tiny = ScriptEditor.NewByHand("en");
        ScriptEditor.Add(tiny, -1, 1.5);
        Assert.Equal(0, tiny.Lines[0].Start);
        Assert.Equal(1.5, tiny.Lines[0].End);
    }

    [Fact]
    public void A_line_added_where_the_video_has_no_room_is_laid_back_but_never_before_the_line_it_follows()
    {
        var script = ScriptOf(Line(5, 6, "anchor"), Line(6.5, 7, "later"));

        var at = ScriptEditor.Add(script, 0, 7); // starts at 6.2, would end at 8.2: past the end of the 7 second video

        Assert.Equal(["anchor", "", "later"], script.Lines.Select(l => l.Text));
        Assert.Equal((5.0, 7.0), (script.Lines[at].Start, script.Lines[at].End)); // as far back as the line it follows begins

        // A line that is already past the end of the video: the new one is not made to fit what is not there
        var late = ScriptOf(Line(8, 9, "past the end"));
        var next = ScriptEditor.Add(late, 0, 5);
        Assert.Equal((9.2, 11.2), (Math.Round(late.Lines[next].Start, 6), Math.Round(late.Lines[next].End, 6)));
    }

    [Fact]
    public void A_line_added_in_front_of_a_line_that_starts_sooner_is_put_where_its_time_says()
    {
        var script = ScriptOf(Line(0, 2, "one"), Line(2.1, 4, "two"));

        var at = ScriptEditor.Add(script, 0, 60); // starts at 2.2: after "two" begins

        Assert.Equal(2, at);
        Assert.Equal(["one", "two", ""], script.Lines.Select(l => l.Text));
    }

    [Fact]
    public void A_line_is_taken_away_and_the_next_one_is_the_one_that_is_picked()
    {
        var script = ScriptOf(Line(0, 1, "a"), Line(1, 2, "b"), Line(2, 3, "c"));

        Assert.Equal(1, ScriptEditor.Delete(script, 1));
        Assert.Equal(["a", "c"], script.Lines.Select(l => l.Text));
        Assert.Equal(0, ScriptEditor.Delete(script, 1)); // the last one: the one before it
        Assert.Equal(-1, ScriptEditor.Delete(script, 0)); // none left
        Assert.Equal(-1, ScriptEditor.Delete(script, 0));
        Assert.Equal(-1, ScriptEditor.Delete(script, 5));
    }

    // ── Cutting and joining ────────────────────────────────────────────────

    [Fact]
    public void A_line_is_cut_where_the_cursor_is_and_the_time_is_shared_by_the_letters()
    {
        var script = ScriptOf(Line(10, 20, "Hello there. How are you today?", speaker: 1));

        var at = ScriptEditor.Split(script, 0, inSpoken: false, caret: 12); // after "Hello there."

        Assert.Equal(1, at);
        Assert.Equal(["Hello there.", "How are you today?"], script.Lines.Select(l => l.Text));
        Assert.All(script.Lines, l => Assert.Equal(1, l.Speaker));
        Assert.Equal(10, script.Lines[0].Start);
        Assert.Equal(script.Lines[0].End, script.Lines[1].Start, 6);
        Assert.Equal(20, script.Lines[1].End);
        Assert.Equal(10 + 10 * 10.0 / 24, script.Lines[0].End, 6); // 10 of the 24 letters are before the cut
    }

    [Fact]
    public void Without_a_cursor_a_line_is_cut_at_the_space_nearest_the_middle()
    {
        var script = ScriptOf(Line(0, 8, "one two three four"));

        ScriptEditor.Split(script, 0, inSpoken: false, caret: -1);

        Assert.Equal(["one two", "three four"], script.Lines.Select(l => l.Text));
    }

    [Fact]
    public void A_line_cut_at_its_very_start_or_end_leaves_an_empty_line_that_has_a_tenth_of_the_time_at_least()
    {
        var script = ScriptOf(Line(0, 10, "Hello there"));

        ScriptEditor.Split(script, 0, inSpoken: false, caret: 11);
        Assert.Equal(["Hello there", ""], script.Lines.Select(l => l.Text));
        Assert.Equal(9, script.Lines[1].Start, 6);

        var front = ScriptOf(Line(0, 10, "Hello there"));
        ScriptEditor.Split(front, 0, inSpoken: false, caret: 0);
        Assert.Equal(["", "Hello there"], front.Lines.Select(l => l.Text));
        Assert.Equal(1, front.Lines[1].Start, 6);
    }

    [Fact]
    public void A_line_with_a_translation_is_cut_in_both_texts_and_in_the_other_translations()
    {
        var line = Line(0, 10, "Yes. No.", spoken: "Так. Ні.");
        line.OtherSpoken = new Dictionary<string, string> { ["de"] = "Ja. Nein." };
        var script = ScriptOf(line);

        // The cursor is in the text of the voice: it is cut there, and the original and the translations at the word that is as far into them
        ScriptEditor.Split(script, 0, inSpoken: true, caret: 4);

        Assert.Equal(["Так.", "Ні."], script.Lines.Select(l => l.Spoken));
        Assert.Equal(["Yes.", "No."], script.Lines.Select(l => l.Text));
        Assert.Equal("Ja.", script.Lines[0].OtherSpoken!["de"]);
        Assert.Equal("Nein.", script.Lines[1].OtherSpoken!["de"]);

        // The cursor in the original, with a translation: the translation is cut at the word nearest the same share
        var again = ScriptOf(Line(0, 10, "Hello there. How are you?", spoken: "Привіт. Як ти?"));
        ScriptEditor.Split(again, 0, inSpoken: false, caret: 12);
        Assert.Equal(["Hello there.", "How are you?"], again.Lines.Select(l => l.Text));
        Assert.Equal(["Привіт.", "Як ти?"], again.Lines.Select(l => l.Spoken));
        Assert.Null(again.Lines[0].OtherSpoken);
    }

    [Fact]
    public void A_cursor_in_the_voice_text_of_a_line_that_has_none_cuts_the_text()
    {
        var script = ScriptOf(Line(0, 4, "one two"));

        ScriptEditor.Split(script, 0, inSpoken: true, caret: 3);

        Assert.Equal(["one", "two"], script.Lines.Select(l => l.Text));
        Assert.All(script.Lines, l => Assert.Equal("", l.Spoken));
    }

    [Fact]
    public void Two_lines_are_joined_into_one_that_has_both_texts_and_the_time_of_both()
    {
        var script = ScriptOf(Line(1, 2, "Hello", speaker: 2), Line(3, 5, "there", speaker: 0), Line(6, 7, "x"));

        Assert.True(ScriptEditor.Merge(script, 0));

        Assert.Equal(["Hello there", "x"], script.Lines.Select(l => l.Text));
        Assert.Equal(1, script.Lines[0].Start);
        Assert.Equal(5, script.Lines[0].End);
        Assert.Equal(2, script.Lines[0].Speaker); // the speaker of the first
        Assert.Equal("", script.Lines[0].Spoken);
        Assert.False(ScriptEditor.Merge(script, 1)); // no line after the last
        Assert.False(ScriptEditor.Merge(script, -1));
    }

    [Fact]
    public void Joining_lines_keeps_the_latest_end_even_when_the_second_is_inside_the_first_and_joins_the_translations()
    {
        var a = Line(0, 10, "A", spoken: "А");
        a.OtherSpoken = new Dictionary<string, string> { ["de"] = "Ah", ["fr"] = "Ah!" };
        var b = Line(2, 3, "B", spoken: "Б");
        b.OtherSpoken = new Dictionary<string, string> { ["de"] = "Beh" };
        var script = ScriptOf(a, b);

        ScriptEditor.Merge(script, 0);

        var joined = script.Lines[0];
        Assert.Equal(10, joined.End);
        Assert.Equal("А Б", joined.Spoken);
        Assert.Equal("Ah Beh", joined.OtherSpoken!["de"]);
        Assert.False(joined.OtherSpoken.ContainsKey("fr")); // half a translation is not kept
    }

    [Fact]
    public void Joining_a_line_that_has_a_translation_with_one_that_has_none_says_the_other_as_it_is()
    {
        var script = ScriptOf(Line(0, 1, "Hello", spoken: "Привіт"), Line(1, 2, "world"));

        ScriptEditor.Merge(script, 0);

        Assert.Equal("Привіт world", script.Lines[0].Spoken);
        Assert.Equal("Hello world", script.Lines[0].Text);
    }

    // ── Times ──────────────────────────────────────────────────────────────

    [Fact]
    public void The_start_moves_alone_and_pushes_the_end_when_it_goes_past_it()
    {
        var script = ScriptOf(Line(10, 14, "a"));

        ScriptEditor.SetStart(script, 0, 11);
        Assert.Equal((11.0, 14.0), (script.Lines[0].Start, script.Lines[0].End));

        ScriptEditor.SetStart(script, 0, 20); // past the end: the line keeps its length (3 s)
        Assert.Equal((20.0, 23.0), (script.Lines[0].Start, script.Lines[0].End));
    }

    [Fact]
    public void The_end_must_be_after_the_start()
    {
        var script = ScriptOf(Line(10, 14, "a"));

        Assert.False(ScriptEditor.SetEnd(script, 0, 10));
        Assert.False(ScriptEditor.SetEnd(script, 0, 3));
        Assert.Equal(14, script.Lines[0].End);
        Assert.True(ScriptEditor.SetEnd(script, 0, 17.5));
        Assert.Equal(17.5, script.Lines[0].End);
    }

    [Fact]
    public void The_lines_are_put_in_the_order_of_their_start_and_overlaps_are_told()
    {
        var script = ScriptOf(Line(5, 6, "c"), Line(0, 5.5, "a"), Line(1, 2, "b"));

        Assert.True(ScriptEditor.SortByStart(script));
        Assert.Equal(["a", "b", "c"], script.Lines.Select(l => l.Text));
        Assert.False(ScriptEditor.SortByStart(script)); // already in order
        Assert.Equal([false, true, true], ScriptEditor.Overlapping(script)); // "b" is inside "a", "c" starts before "a" ends
        Assert.Equal([false, false], ScriptEditor.Overlapping(ScriptOf(Line(0, 1, "x"), Line(1, 2, "y")))); // one that begins as the other ends is no overlap
    }

    // ── A script like this goes through the steps after it ─────────────────

    [Fact]
    public async Task A_script_that_was_written_by_hand_is_said_and_laid_on_a_track_as_long_as_the_video_with_subtitles_made_of_it()
    {
        using var folder = new TempFolder();
        var work = new VoiceOverWork(folder.File("work"), folder.File("silent.mp4")) { Language = "en" };
        var script = ScriptEditor.FromCues([new Cue(1, 3, "Hello there."), new Cue(5, 7, "Second one.")], "en");
        var engine = new ToneEngine();
        var voices = VoiceOverWork.ChooseVoices(script, await engine.VoicesAsync("en", CancellationToken.None));

        var phrases = await work.SpeakAsync(script, engine, voices, 1, null, CancellationToken.None);
        var placed = await work.BuildTrackAsync(script, phrases, 10, new VoiceTrackOptions(), null, CancellationToken.None);

        Assert.Equal(["Hello there.", "Second one."], engine.Said.Select(s => s.Text));
        Assert.Equal(10, WavFile.Read(work.VoicePath).Seconds, 2);
        Assert.Equal(2, placed.Count);
        Assert.InRange(placed[0].Start, 1.0, 1.1); // each line begins where the person put it
        Assert.InRange(placed[1].Start, 5.0, 5.1);
        var srt = File.ReadAllText(work.SubtitlesPath);
        Assert.Contains("Hello there.", srt);
        Assert.Contains("Second one.", srt);
    }

    [Fact]
    public async Task Lines_that_overlap_are_said_one_after_the_other_and_none_is_lost()
    {
        using var folder = new TempFolder();
        var work = new VoiceOverWork(folder.File("work"), folder.File("silent.mp4")) { Language = "en" };
        var script = ScriptOf(Line(1, 4, "First line"), Line(2, 5, "Second line, laid over the first"));
        var engine = new ToneEngine();
        var voices = VoiceOverWork.ChooseVoices(script, await engine.VoicesAsync("en", CancellationToken.None));

        var phrases = await work.SpeakAsync(script, engine, voices, 1, null, CancellationToken.None);
        var placed = await work.BuildTrackAsync(script, phrases, 10, new VoiceTrackOptions(), null, CancellationToken.None);

        Assert.Equal(2, placed.Count);
        Assert.True(placed[1].Start >= placed[0].End, "the second begins when the first is over"); // no two voices at once
    }
}
