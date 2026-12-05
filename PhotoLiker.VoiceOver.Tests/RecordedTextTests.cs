namespace PhotoLiker.VoiceOver.Tests;

/// <summary>
/// The words that the person said into the microphone: the recordings are heard like the video is, the words are put at the places of the video their files say, and each goes on the line of the script it was
/// said in (the column My voice, <see cref="ScriptLine.Recorded"/>). The recognizer is a stand-in; the sound is made ready by the real ffmpeg, so those tests do nothing where it is not there.
/// </summary>
public class RecordedTextTests
{
    private static Word W(string text, double start, double end) => new(text, start, end);

    private static Script ScriptOf(params (double Start, double End, string Text)[] lines)
    {
        var script = new Script { Language = "uk", Speakers = [new ScriptSpeaker { Number = 0 }] };
        script.Lines.AddRange(lines.Select(l => new ScriptLine { Start = l.Start, End = l.End, Text = l.Text }));
        return script;
    }

    private static RecordedPart Part(string name, double start, double end) => new(name, start, end);

    // ── Which line a word is on ─────────────────────────────────────────────

    [Fact]
    public void Every_word_goes_on_the_line_whose_time_it_is_said_in_and_the_words_of_a_line_are_one_text_in_the_order_they_were_said()
    {
        var script = ScriptOf((0, 4, "first"), (4, 8, "second"), (10, 12, "third"));

        var lines = RecordedText.Lay(script, [W("two", 4.5, 4.9), W("one", 0.5, 0.9), W("and", 1.0, 1.2), W("again", 6.0, 6.5), W("three", 10.5, 11)]);

        Assert.Equal(3, lines);
        Assert.Equal(["one and", "two again", "three"], script.Lines.Select(l => l.Recorded));
        Assert.Equal(["first", "second", "third"], script.Lines.Select(l => l.Text)); // nothing else is touched
        Assert.All(script.Lines, l => Assert.Equal("", l.Spoken));
    }

    [Fact]
    public void A_word_said_where_no_line_is_goes_on_the_nearest_line_so_that_nothing_that_was_said_is_lost()
    {
        var script = ScriptOf((10, 12, "a"), (20, 22, "b"));

        RecordedText.Lay(script, [W("early", 1, 1.5), W("between", 12.5, 13), W("nearer-b", 18.5, 19), W("late", 60, 61)]);

        Assert.Equal(["early between", "nearer-b late"], script.Lines.Select(l => l.Recorded));
    }

    [Fact]
    public void A_word_is_judged_by_its_middle_and_a_line_that_ends_where_the_next_begins_does_not_take_its_words()
    {
        var script = ScriptOf((0, 5, "a"), (5, 10, "b"));

        RecordedText.Lay(script, [W("across", 4.0, 5.6), W("after", 5.0, 5.4)]); // the middle of the first is 4.8, of the second 5.2

        Assert.Equal(["across", "after"], script.Lines.Select(l => l.Recorded));
    }

    [Fact]
    public void Lines_that_overlap_give_the_word_to_the_first_one()
    {
        var script = ScriptOf((0, 6, "a"), (4, 9, "b"));

        RecordedText.Lay(script, [W("both", 4.5, 5.0)]);

        Assert.Equal(["both", ""], script.Lines.Select(l => l.Recorded));
    }

    [Fact]
    public void What_the_column_held_before_is_replaced_by_the_words_that_are_there_now()
    {
        var script = ScriptOf((0, 4, "a"), (4, 8, "b"));
        script.Lines[0].Recorded = "an old text";
        script.Lines[1].Recorded = "another old text";

        var lines = RecordedText.Lay(script, [W("new", 5, 5.5)]);

        Assert.Equal(1, lines);
        Assert.Equal(["", "new"], script.Lines.Select(l => l.Recorded));
    }

    [Fact]
    public void No_words_empty_the_column_and_a_script_without_lines_takes_nothing()
    {
        var script = ScriptOf((0, 4, "a"));
        script.Lines[0].Recorded = "old";

        Assert.Equal(0, RecordedText.Lay(script, []));
        Assert.Equal("", script.Lines[0].Recorded);
        Assert.Equal(0, RecordedText.Lay(new Script(), [W("lost", 1, 2)]));
    }

    [Fact]
    public void Words_with_no_letters_are_not_put_on_a_line()
    {
        var script = ScriptOf((0, 4, "a"));

        RecordedText.Lay(script, [W("  ", 1, 1.2), W("word ", 2, 2.5)]);

        Assert.Equal("word", script.Lines[0].Recorded);
    }

    // ── What the pieces say together ────────────────────────────────────────

    [Fact]
    public void A_piece_that_was_recorded_later_covers_the_words_of_the_earlier_one_that_it_reaches_and_not_the_rest()
    {
        var first = (Part("a", 0, 10), (IReadOnlyList<Word>)[W("one", 1, 1.5), W("two", 4, 4.5), W("three", 8, 8.5)]);
        var again = (Part("b", 3, 6), (IReadOnlyList<Word>)[W("TWO", 3.5, 4.2)]); // the middle of the sentence was said again

        var words = RecordedText.Combine([first, again]);

        Assert.Equal(["one", "TWO", "three"], words.Select(w => w.Text));
    }

    [Fact]
    public void Pieces_that_were_recorded_out_of_the_order_of_the_video_give_their_words_in_the_order_of_the_video()
    {
        var late = (Part("a", 50, 60), (IReadOnlyList<Word>)[W("last", 51, 52)]);
        var early = (Part("b", 5, 10), (IReadOnlyList<Word>)[W("first", 6, 7), W("second", 7.5, 8)]);

        var words = RecordedText.Combine([late, early]);

        Assert.Equal(["first", "second", "last"], words.Select(w => w.Text));
    }

    // ── Hearing the files ───────────────────────────────────────────────────

    /// <summary>A recognizer of the tests: gives the words it is told to for each file in the order it is asked, and remembers what it was asked and how long the sound it was given is.</summary>
    private sealed class Listening(params Word[][] answers) : IWordRecognizer
    {
        public List<(string Language, string? Prompt, int Threads, double Seconds, int Rate)> Asked { get; } = [];

        public Task<Transcript> TranscribeAsync(string wavPath, string language, string? prompt, int threads, IProgress<double>? progress, CancellationToken cancellationToken)
        {
            var sound = WavFile.Read(wavPath);
            Asked.Add((language, prompt, threads, sound.Seconds, sound.SampleRate));
            progress?.Report(0.5);
            var answer = Asked.Count <= answers.Length ? answers[Asked.Count - 1] : [];
            return Task.FromResult(new Transcript { Language = "uk", Duration = sound.Seconds, Words = [.. answer] });
        }

        public void Dispose()
        {
        }
    }

    // Progress that reports where it is told (the framework's one posts to the thread pool, so what it reports is not there yet when the test looks)
    private sealed class Immediate(Action<double> report) : IProgress<double>
    {
        public void Report(double value) => report(value);
    }

    private sealed class Failing(Exception error) : IWordRecognizer
    {
        public Task<Transcript> TranscribeAsync(string wavPath, string language, string? prompt, int threads, IProgress<double>? progress, CancellationToken cancellationToken) => throw error;

        public void Dispose()
        {
        }
    }

    // A piece of the recordings folder: a WAV of tone (the recognizer is a stand-in, but the sound is read for real), written at the given time so that the order they were made in is known
    private static string Piece(VoiceOverWork work, double start, double end, DateTime written, int rate = 48000)
    {
        Directory.CreateDirectory(work.RecordingsFolder);
        var path = Path.Combine(work.RecordingsFolder, RecordingFiles.Stem(start, end) + ".wav");
        WavFile.Write(path, [.. Enumerable.Range(0, (int)((end - start) * rate)).Select(i => (float)(0.3 * Math.Sin(2 * Math.PI * 300 * i / rate)))], rate);
        File.SetLastWriteTimeUtc(path, written);
        return path;
    }

    private static VoiceOverWork WorkWithVideo(TempFolder folder)
    {
        var video = folder.File("v.mp4");
        File.WriteAllText(video, "video");
        return new VoiceOverWork(folder.File("work"), video, RealFfmpeg.Path);
    }

    [Fact]
    public async Task Recordings_with_no_words_in_them_give_no_language()
    {
        if (RealFfmpeg.Path is null)
            return;

        using var folder = new TempFolder();
        var work = WorkWithVideo(folder);
        Piece(work, 1, 2, new DateTime(2026, 12, 5, 10, 0, 0, DateTimeKind.Utc));

        var speech = await work.HearRecordingsAsync(new Listening(), "auto", [], false, 1, null, CancellationToken.None);

        Assert.Empty(speech.Words);
        Assert.Equal("", speech.Language); // nothing was heard, so there is nothing to say it was in
    }

    [Fact]
    public async Task Every_recording_is_heard_as_16_kHz_sound_and_its_words_are_put_at_the_places_of_the_video_its_name_says()
    {
        if (RealFfmpeg.Path is null)
            return;

        using var folder = new TempFolder();
        var work = WorkWithVideo(folder);
        Piece(work, 30, 32, new DateTime(2026, 12, 5, 11, 0, 0, DateTimeKind.Utc));
        Piece(work, 5, 8, new DateTime(2026, 12, 5, 10, 0, 0, DateTimeKind.Utc));
        var recognizer = new Listening([W("early", 0.4, 0.9)], [W("later", 0.5, 1.0), W("words", 1.2, 1.8)]); // the answers come in the order the pieces are asked
        var progress = new List<double>();

        var speech = await work.HearRecordingsAsync(recognizer, "uk", [], false, 3, new Immediate(progress.Add), CancellationToken.None);

        Assert.Equal(2, speech.Pieces);
        Assert.Equal("uk", speech.Language); // the language the recognizer heard the person speak in
        // The piece that was made first is heard first (the later one covers it): 5 s to 8 s
        Assert.Equal([3.0, 2.0], recognizer.Asked.Select(a => Math.Round(a.Seconds, 1)));
        Assert.All(recognizer.Asked, a =>
        {
            Assert.Equal(16000, a.Rate);
            Assert.Equal("uk", a.Language);
            Assert.Equal(3, a.Threads);
        });
        Assert.Equal(["early", "later", "words"], speech.Words.Select(w => w.Text));
        Assert.InRange(speech.Words[0].Start, 5.3, 5.5); // 0.4 s into the piece that begins at 5 s
        Assert.InRange(speech.Words[1].Start, 30.4, 30.6);
        Assert.All(speech.Words, w => Assert.True(w.End <= 32.0 + 0.001));
        Assert.False(File.Exists(Path.Combine(work.Folder, "recording-read.wav")), "the sound that was made for the recognizer is not left behind");
        Assert.True(progress.Count > 0 && progress.Max() <= 1.0);
        Assert.Equal(1.0, progress.Max(), 3);
    }

    [Fact]
    public async Task The_language_and_the_names_of_the_glossary_are_given_to_the_recognizer()
    {
        if (RealFfmpeg.Path is null)
            return;

        using var folder = new TempFolder();
        var work = WorkWithVideo(folder);
        Piece(work, 0, 1, DateTime.UtcNow);
        var recognizer = new Listening();

        await work.HearRecordingsAsync(recognizer, "auto", Glossary.Parse("Lena = Лена"), false, 2, null, CancellationToken.None);

        var asked = Assert.Single(recognizer.Asked);
        Assert.Equal("auto", asked.Language);
        Assert.Contains("Lena", asked.Prompt ?? "");
    }

    [Fact]
    public async Task A_word_that_the_model_puts_past_the_end_of_its_piece_is_kept_inside_it()
    {
        if (RealFfmpeg.Path is null)
            return;

        using var folder = new TempFolder();
        var work = WorkWithVideo(folder);
        Piece(work, 10, 12, DateTime.UtcNow);

        var speech = await work.HearRecordingsAsync(new Listening([W("long", 1.5, 4.0)]), "uk", [], false, 1, null, CancellationToken.None);

        Assert.All(speech.Words, w => Assert.InRange(w.End, 10, 12));
    }

    [Fact]
    public async Task With_no_recordings_nothing_is_heard_and_the_person_is_told()
    {
        using var folder = new TempFolder();
        var work = WorkWithVideo(folder);
        var recognizer = new Listening();

        var failure = await Assert.ThrowsAsync<VoiceOverException>(() => work.HearRecordingsAsync(recognizer, "uk", [], false, 1, null, CancellationToken.None));

        Assert.Equal(VoiceOverFailure.NotReady, failure.Reason);
        Assert.Empty(recognizer.Asked);
    }

    [Fact]
    public async Task A_recognizer_that_fails_is_a_failure_of_the_analysis_that_names_the_file_and_leaves_no_sound_behind()
    {
        if (RealFfmpeg.Path is null)
            return;

        using var folder = new TempFolder();
        var work = WorkWithVideo(folder);
        Piece(work, 3, 4, DateTime.UtcNow);

        var failure = await Assert.ThrowsAsync<VoiceOverException>(() => work.HearRecordingsAsync(new Failing(new InvalidOperationException("the model is broken")), "uk", [], false, 1, null, CancellationToken.None));

        Assert.Equal(VoiceOverFailure.AnalysisFailed, failure.Reason);
        Assert.Contains("00-00-03.000 - 00-00-04.000", failure.Message);
        Assert.Contains("the model is broken", failure.Message);
        Assert.False(File.Exists(Path.Combine(work.Folder, "recording-read.wav")));
    }

    [Fact]
    public async Task Stopping_ends_the_hearing_and_leaves_the_recordings_and_no_sound_behind()
    {
        if (RealFfmpeg.Path is null)
            return;

        using var folder = new TempFolder();
        var work = WorkWithVideo(folder);
        var piece = Piece(work, 3, 4, DateTime.UtcNow);
        using var stop = new CancellationTokenSource();
        await stop.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => work.HearRecordingsAsync(new Listening(), "uk", [], false, 1, null, stop.Token));

        Assert.True(File.Exists(piece));
        Assert.False(File.Exists(Path.Combine(work.Folder, "recording-read.wav")));
    }

    // ── The column and the other things done to lines ───────────────────────

    [Fact]
    public void The_column_is_kept_with_the_script_and_a_script_from_before_it_has_none()
    {
        var script = ScriptOf((0, 4, "a"));
        script.Lines[0].Recorded = "what I said";

        var back = Script.FromJson(script.ToJson());

        Assert.Equal("what I said", back!.Lines[0].Recorded);
        var old = Script.FromJson("""{ "language": "uk", "lines": [ { "start": 0, "end": 1, "text": "x", "spoken": "y" } ] }""");
        Assert.Equal("", old!.Lines[0].Recorded);
    }

    [Fact]
    public void A_line_that_is_cut_in_two_shares_what_was_said_over_it_and_joined_again_it_is_whole()
    {
        var script = ScriptOf((0, 10, "one two three four"));
        script.Lines[0].Recorded = "uno dos tres cuatro";

        var second = ScriptEditor.Split(script, 0, false, 7); // after "one two"

        Assert.Equal(1, second);
        Assert.Equal("one two", script.Lines[0].Text);
        Assert.Equal("three four", script.Lines[1].Text);
        Assert.False(string.IsNullOrWhiteSpace(script.Lines[0].Recorded));
        Assert.False(string.IsNullOrWhiteSpace(script.Lines[1].Recorded));
        Assert.Equal("uno dos tres cuatro", string.Join(' ', script.Lines.Select(l => l.Recorded)));

        Assert.True(ScriptEditor.Merge(script, 0));
        Assert.Equal("uno dos tres cuatro", script.Lines[0].Recorded);
    }

    [Fact]
    public void Joining_a_line_with_one_that_has_no_words_of_the_person_keeps_the_words_there_are()
    {
        var script = ScriptOf((0, 2, "a"), (2, 4, "b"));
        script.Lines[1].Recorded = "only the second";

        ScriptEditor.Merge(script, 0);

        Assert.Equal("only the second", script.Lines[0].Recorded);
    }
}
