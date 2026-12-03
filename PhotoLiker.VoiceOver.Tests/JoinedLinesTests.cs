namespace PhotoLiker.VoiceOver.Tests;

/// <summary>
/// A voice engine of the tests that sounds like a voice reading a story: every word is a tone as long as its letters, with a short silence between words and a longer one after a comma or the end of a
/// sentence, and a little silence at both ends. It counts what it was asked to say, and it reads a text as a whole (<see cref="IVoiceEngine.JoinCharacters"/>) unless it is told not to.
/// </summary>
internal sealed class StoryEngine(int joinCharacters = 600, string id = "story") : IVoiceEngine
{
    public const int SampleRate = 24000;

    public string Id => id;

    public int JoinCharacters => joinCharacters;

    public List<string> Said { get; } = [];

    /// <summary>When set, this is thrown instead of a sound.</summary>
    public Exception? Fail { get; set; }

    /// <summary>When set, this is the sound of every text (the length of it has nothing to do with what is said).</summary>
    public float[]? Always { get; set; }

    public Task<IReadOnlyList<VoiceInfo>> VoicesAsync(string language, CancellationToken cancellationToken) => Task.FromResult<IReadOnlyList<VoiceInfo>>(
        [new VoiceInfo(id, "low", "Low", language), new VoiceInfo(id, "high", "High", language)]);

    public Task SynthesizeAsync(string text, VoiceInfo voice, double speed, string wavPath, CancellationToken cancellationToken)
    {
        Said.Add(text);
        if (Fail is not null)
            throw Fail;

        WavFile.Write(wavPath, Always ?? Speech(text), SampleRate);
        return Task.CompletedTask;
    }

    /// <summary>The sound of a text read like a story (the voice says the words at a pace of 22 ms a letter unless another is given).</summary>
    public static float[] Speech(string text, double secondsPerLetter = 0.022)
    {
        var samples = new List<float>();
        void Silence(double seconds) => samples.AddRange(new float[(int)(SampleRate * seconds)]);
        Silence(0.1);
        foreach (var word in text.Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            var length = (int)(SampleRate * secondsPerLetter * word.Length);
            for (var i = 0; i < length; i++)
                samples.Add(0.4f * (float)Math.Sin(2 * Math.PI * 200 * i / SampleRate) * (0.6f + 0.4f * (float)Math.Sin(2 * Math.PI * 4 * i / SampleRate))); // a little loudness that comes and goes, like syllables

            Silence(word[^1] switch { '.' or '?' or '!' => 0.4, ',' or ';' => 0.18, _ => 0.07 });
        }

        Silence(0.1);
        return [.. samples];
    }

    /// <summary>How long the sound of a text is without the silence at its ends.</summary>
    public static double SpeechSeconds(string text) => (double)VoiceTrack.Trimmed(Speech(text), SampleRate).Length / SampleRate;
}

public class LineGroupsTests
{
    private static ScriptLine Line(double start, double end, int speaker, string text) => new() { Start = start, End = end, Speaker = speaker, Text = text };

    private static Script Of(params ScriptLine[] lines) => new() { Language = "en", Speakers = [new ScriptSpeaker { Number = 0 }, new ScriptSpeaker { Number = 1 }], Lines = [.. lines] };

    private static List<string> Shown(IReadOnlyList<LineGroup> groups) => [.. groups.Select(g => g.First == g.Last ? $"{g.First}" : $"{g.First}-{g.Last}")];

    [Fact]
    public void Lines_of_one_speaker_that_follow_each_other_closely_are_one_group()
    {
        var script = Of(Line(0, 2, 0, "One."), Line(2.5, 4, 0, "Two."), Line(4.2, 6, 0, "Three."));

        Assert.Equal(["0-2"], Shown(LineGroups.Of(script, 600)));
    }

    [Fact]
    public void Another_speaker_or_a_long_silence_starts_a_new_group()
    {
        var script = Of(Line(0, 2, 0, "One."), Line(2.2, 4, 0, "Two."), Line(4.2, 5, 1, "Three."), Line(5.1, 6, 1, "Four."), Line(9, 10, 1, "Five after a pause."), Line(10.5, 11, 0, "Six."));

        Assert.Equal(["0-1", "2-3", "4", "5"], Shown(LineGroups.Of(script, 600)));
    }

    [Fact]
    public void A_group_is_cut_at_the_most_characters_the_engine_keeps_one_tone_through_and_at_eight_lines()
    {
        var short8 = Of([.. Enumerable.Range(0, 10).Select(i => Line(i * 2, i * 2 + 1.5, 0, "Line " + i))]);
        Assert.Equal(["0-7", "8-9"], Shown(LineGroups.Of(short8, 600)));

        var text = new string('a', 30);
        var long3 = Of(Line(0, 1, 0, text), Line(1, 2, 0, text), Line(2, 3, 0, text));
        Assert.Equal(["0-1", "2"], Shown(LineGroups.Of(long3, 65))); // 30 + 1 + 30 fits, a third does not
        Assert.Equal(["0", "1", "2"], Shown(LineGroups.Of(long3, 30))); // lines that are as long as the limit are said alone
    }

    [Fact]
    public void A_line_with_nothing_to_say_is_a_group_of_its_own_and_breaks_the_story()
    {
        var script = Of(Line(0, 1, 0, "One."), Line(1, 2, 0, "Two."), Line(2, 3, 0, "  "), Line(3, 4, 0, "Four."), Line(4, 5, 0, "Five."));

        Assert.Equal(["0-1", "2", "3-4"], Shown(LineGroups.Of(script, 600)));
    }

    [Fact]
    public void An_engine_that_says_a_line_alone_has_a_group_for_every_line()
    {
        var script = Of(Line(0, 1, 0, "One."), Line(1, 2, 0, "Two."), Line(2, 3, 0, "Three."));

        Assert.Equal(["0", "1", "2"], Shown(LineGroups.Of(script, 0)));
    }

    [Fact]
    public void Every_line_is_in_one_group_in_order_and_the_group_of_a_line_is_found()
    {
        var script = Of([.. Enumerable.Range(0, 23).Select(i => Line(i * 1.2, i * 1.2 + 1, i / 5 % 2, i % 7 == 0 ? "" : "Some words of line " + i))]);

        var groups = LineGroups.Of(script, 120);

        Assert.Equal(Enumerable.Range(0, 23), groups.SelectMany(g => Enumerable.Range(g.First, g.Count)));
        Assert.All(groups, g => Assert.True(g.Count <= LineGroups.MaxLines));
        foreach (var g in groups)
            Assert.Equal(g, LineGroups.Containing(script, g.Last, 120));
    }

    [Fact]
    public void The_text_of_a_group_is_its_lines_as_they_are_said_with_a_space_between()
    {
        var script = Of(Line(0, 1, 0, "  Hello   there. "), Line(1, 2, 0, "How are\r\nyou?"));
        script.Lines[1].Spoken = "How are you, my friend?";

        Assert.Equal("Hello there. How are you, my friend?", LineGroups.TextOf(script, new LineGroup(0, 1)));
    }
}

public class GroupCutterTests
{
    private static float[] Whole(params string[] lines) => StoryEngine.Speech(string.Join(' ', lines));

    private static double Seconds(float[] piece) => (double)VoiceTrack.Trimmed(piece, StoryEngine.SampleRate).Length / StoryEngine.SampleRate;

    [Fact]
    public void Sentences_are_cut_at_the_pauses_between_them_and_every_piece_lasts_as_long_as_its_own_line_does_alone()
    {
        string[] lines = ["We went to the lake in the summer.", "The water was cold but we swam anyway.", "Then we had lunch."];
        var whole = Whole(lines);

        var pieces = GroupCutter.Cut(whole, StoryEngine.SampleRate, lines);

        Assert.NotNull(pieces);
        Assert.Equal(3, pieces.Count);
        Assert.Equal(whole.Length, pieces.Sum(p => p.Length)); // nothing is lost
        for (var i = 0; i < lines.Length; i++)
            Assert.InRange(Seconds(pieces[i]), StoryEngine.SpeechSeconds(lines[i]) - 0.08, StoryEngine.SpeechSeconds(lines[i]) + 0.08);
    }

    [Fact]
    public void Lines_that_stop_in_the_middle_of_a_sentence_are_cut_between_two_words_not_in_one()
    {
        // No full stop at the ends of the first two lines: the voice goes on, with only the gap between words there
        string[] lines = ["We went down to the old lake", "to see how the water looked", "in the early morning light."];
        var whole = Whole(lines);

        var pieces = GroupCutter.Cut(whole, StoryEngine.SampleRate, lines);

        Assert.NotNull(pieces);
        for (var i = 0; i < lines.Length; i++)
            Assert.InRange(Seconds(pieces[i]), StoryEngine.SpeechSeconds(lines[i]) - 0.12, StoryEngine.SpeechSeconds(lines[i]) + 0.12);

        // A word is whole in the piece it is in: the piece ends where a word has ended (its last sound is as loud as a word is, then silence), so a cut through a word would leave a tone that stops short
        var cut = pieces[0].Length;
        var around = whole[(cut - 240)..(cut + 240)];
        Assert.True(around.Count(v => Math.Abs(v) < 0.004f) > 100, "the cut is in a silence");
    }

    [Fact]
    public void Lines_that_are_said_at_different_paces_are_still_cut_at_their_pauses_not_where_the_letters_would_put_them()
    {
        // The voice is quick in the first line, slow in the second and quick again in the third: the share of the letters is far from the share of the time
        string[] lines = ["We went to the lake in the summer.", "The water was cold but we swam anyway.", "Then we had lunch on the grass."];
        double[] paces = [0.008, 0.05, 0.02];
        var whole = new List<float>();
        for (var i = 0; i < lines.Length; i++)
            whole.AddRange(StoryEngine.Speech(lines[i], paces[i]));

        var pieces = GroupCutter.Cut([.. whole], StoryEngine.SampleRate, lines);

        Assert.NotNull(pieces);
        for (var i = 0; i < lines.Length; i++)
            Assert.InRange(Seconds(pieces[i]), Seconds(StoryEngine.Speech(lines[i], paces[i])) - 0.1, Seconds(StoryEngine.Speech(lines[i], paces[i])) + 0.1);
    }

    [Fact]
    public void A_short_line_between_long_ones_is_found_too()
    {
        string[] lines = ["I opened the old wooden door of the house and went inside slowly.", "Nobody.", "The rooms were empty and the air smelled of dust and of apples."];
        var whole = Whole(lines);

        var pieces = GroupCutter.Cut(whole, StoryEngine.SampleRate, lines);

        Assert.NotNull(pieces);
        Assert.InRange(Seconds(pieces[1]), StoryEngine.SpeechSeconds(lines[1]) - 0.1, StoryEngine.SpeechSeconds(lines[1]) + 0.1);
    }

    [Fact]
    public void One_text_is_the_whole_sound_and_nothing_to_cut_is_nothing()
    {
        var whole = Whole("Just one line.");

        Assert.Same(whole, Assert.Single(GroupCutter.Cut(whole, StoryEngine.SampleRate, ["Just one line."])!));
        Assert.Null(GroupCutter.Cut(whole, StoryEngine.SampleRate, []));
    }

    [Fact]
    public void A_sound_that_cannot_be_the_text_is_not_cut_at_all()
    {
        string[] lines = ["A.", "This is a line that has a great many more letters than any second of sound could hold, said in no time at all, and then some more."];

        // Silence, noise too short for the words, and a sound that is far too long for them
        Assert.Null(GroupCutter.Cut(new float[48000], StoryEngine.SampleRate, lines));
        Assert.Null(GroupCutter.Cut([.. Enumerable.Range(0, 24000).Select(i => 0.4f * (float)Math.Sin(i * 0.05))], StoryEngine.SampleRate, lines));
        Assert.Null(GroupCutter.Cut([.. Enumerable.Range(0, 24000 * 60).Select(i => 0.4f * (float)Math.Sin(i * 0.05))], StoryEngine.SampleRate, ["Hi.", "Ho."]));
    }
}

/// <summary>The lines said in one go by the voice (see <see cref="LineGroups"/>), and the files that are made of the sound.</summary>
public class JoinedLinesTests
{
    private static string[] Story =>
    [
        "We went to the lake in the summer.",
        "The water was cold but we swam anyway,",
        "and afterwards we had lunch on the grass.",
        "Then it rained.",
    ];

    private static Script Told(int speaker = 0, int lines = 4) => new()
    {
        Language = "en",
        Speakers = [new ScriptSpeaker { Number = 0 }, new ScriptSpeaker { Number = 1 }],
        Lines = [.. Enumerable.Range(0, lines).Select(i => new ScriptLine { Start = 1 + 4.0 * i, End = 4 + 4.0 * i, Speaker = speaker, Text = Story[i % Story.Length] })],
    };

    private static async Task<(VoiceOverWork Work, IReadOnlyDictionary<int, VoiceInfo> Voices)> WorkAsync(TempFolder folder, Script script, StoryEngine engine, AudioFileFormat storeAs = AudioFileFormat.Wav)
    {
        var video = folder.File("Birthday.mp4");
        File.WriteAllText(video, "video");
        var work = new VoiceOverWork(folder.File("work"), video, RealFfmpeg.Path) { Language = "en", StoreAs = storeAs };
        return (work, VoiceOverWork.ChooseVoices(script, await engine.VoicesAsync("en", CancellationToken.None)));
    }

    private static double Seconds(string file) => WavFile.Read(file).Seconds;

    [Fact]
    public async Task A_run_of_lines_is_said_in_one_request_and_each_line_has_its_file_of_the_length_of_its_own_words()
    {
        using var folder = new TempFolder();
        var script = Told();
        var engine = new StoryEngine();
        var (work, voices) = await WorkAsync(folder, script, engine);

        var phrases = await work.SpeakAsync(script, engine, voices, 1, null, CancellationToken.None);

        Assert.Equal([string.Join(' ', Story)], engine.Said); // one request, all the lines
        Assert.Equal(4, phrases.Count);
        Assert.All(phrases, p => Assert.True(File.Exists(p)));
        for (var i = 0; i < 4; i++)
        {
            var pcm = WavFile.Read(phrases[i]!);
            var trimmed = (double)VoiceTrack.Trimmed(pcm.Samples, pcm.SampleRate).Length / pcm.SampleRate;
            Assert.InRange(trimmed, StoryEngine.SpeechSeconds(Story[i]) - 0.1, StoryEngine.SpeechSeconds(Story[i]) + 0.1);
        }

        Assert.DoesNotContain(Directory.EnumerateFiles(work.PhrasesFolder), f => f.Contains(".part")); // nothing half made is left
        Assert.Equal(4, Directory.EnumerateFiles(work.PhrasesFolder).Count());
    }

    [Fact]
    public async Task The_pieces_are_laid_on_the_voice_track_where_their_own_lines_begin()
    {
        using var folder = new TempFolder();
        var script = Told();
        var engine = new StoryEngine();
        var (work, voices) = await WorkAsync(folder, script, engine);
        var phrases = await work.SpeakAsync(script, engine, voices, 1, null, CancellationToken.None);

        var placed = await work.BuildTrackAsync(script, phrases, 20, new VoiceTrackOptions(), null, CancellationToken.None);

        Assert.Equal(4, placed.Count);
        for (var i = 0; i < 4; i++)
        {
            Assert.InRange(placed[i].Start, script.Lines[i].Start - 0.01, script.Lines[i].Start + 0.01);
            Assert.InRange(placed[i].End - placed[i].Start, StoryEngine.SpeechSeconds(Story[i]) - 0.12, StoryEngine.SpeechSeconds(Story[i]) + 0.12);
        }
    }

    [Fact]
    public async Task A_line_that_is_not_changed_is_not_said_again_and_a_change_of_one_line_says_the_run_again_once()
    {
        using var folder = new TempFolder();
        var script = Told();
        var engine = new StoryEngine();
        var (work, voices) = await WorkAsync(folder, script, engine);
        var first = await work.SpeakAsync(script, engine, voices, 1, null, CancellationToken.None);

        var again = await work.SpeakAsync(script, engine, voices, 1, null, CancellationToken.None);
        Assert.Equal(first, again);
        Assert.Single(engine.Said); // nothing was asked for again

        script.Lines[2].Text = "and afterwards we ate on the grass.";
        var changed = await work.SpeakAsync(script, engine, voices, 1, null, CancellationToken.None);
        Assert.Equal(2, engine.Said.Count); // one request for the whole run
        Assert.Contains("ate on the grass", engine.Said[1]);
        Assert.All(changed, p => Assert.True(File.Exists(p)));
        Assert.Equal(4, Directory.EnumerateFiles(work.PhrasesFolder).Count()); // what the run was before is gone
    }

    [Fact]
    public async Task Lines_of_another_speaker_are_a_run_of_their_own_and_said_with_their_own_voice()
    {
        using var folder = new TempFolder();
        var script = Told();
        script.Lines[2].Speaker = 1;
        script.Lines[3].Speaker = 1;
        var engine = new StoryEngine();
        var (work, voices) = await WorkAsync(folder, script, engine);

        await work.SpeakAsync(script, engine, voices, 1, null, CancellationToken.None);

        Assert.Equal([string.Join(' ', Story[..2]), string.Join(' ', Story[2..])], engine.Said);
    }

    [Fact]
    public async Task With_joining_off_or_an_engine_that_says_a_line_alone_every_line_is_a_request_as_before()
    {
        using var folder = new TempFolder();
        var script = Told();
        var engine = new StoryEngine();
        var (work, voices) = await WorkAsync(folder, script, engine);

        await work.SpeakAsync(script, engine, voices, 1, null, CancellationToken.None, joinLines: false);
        Assert.Equal(Story, engine.Said);

        using var other = new TempFolder();
        var alone = new StoryEngine(joinCharacters: 0);
        var (work2, voices2) = await WorkAsync(other, script, alone);
        await work2.SpeakAsync(script, alone, voices2, 1, null, CancellationToken.None);
        Assert.Equal(Story, alone.Said);
    }

    [Fact]
    public async Task A_run_that_cannot_be_cut_with_trust_is_said_line_by_line_and_is_not_asked_for_again()
    {
        using var folder = new TempFolder();
        var script = Told();
        var engine = new StoryEngine { Always = [.. Enumerable.Range(0, 24000 * 90).Select(i => 0.4f * (float)Math.Sin(i * 0.05))] }; // ninety seconds of one tone for a few sentences
        var (work, voices) = await WorkAsync(folder, script, engine);

        var phrases = await work.SpeakAsync(script, engine, voices, 1, null, CancellationToken.None);

        Assert.Equal(5, engine.Said.Count); // the run, then each of its lines
        Assert.Equal(string.Join(' ', Story), engine.Said[0]);
        Assert.Equal(Story, engine.Said.Skip(1));
        Assert.All(phrases, p => Assert.True(File.Exists(p)));

        await work.SpeakAsync(script, engine, voices, 1, null, CancellationToken.None);
        Assert.Equal(5, engine.Said.Count); // the files are named as the run's, so they are found
    }

    [Fact]
    public async Task The_file_of_a_line_of_a_run_is_found_for_hearing_until_a_line_beside_it_changes()
    {
        using var folder = new TempFolder();
        var script = Told();
        var engine = new StoryEngine();
        var (work, voices) = await WorkAsync(folder, script, engine);
        var phrases = await work.SpeakAsync(script, engine, voices, 1, null, CancellationToken.None);
        var voice = voices[0];

        Assert.Equal(phrases[1], work.PhraseOf(script, 1, engine.Id, voice, 1, engine.JoinCharacters));
        Assert.Null(work.PhraseOf(script, 1, engine.Id, voice, 1, 0)); // said alone it is another file, and was not made

        script.Lines[3].Text = "Then it rained a lot.";
        Assert.Null(work.PhraseOf(script, 1, engine.Id, voice, 1, engine.JoinCharacters)); // the run is not the same story now
    }

    [Fact]
    public async Task A_run_that_the_voice_could_not_say_is_told_with_the_lines_that_were_in_it()
    {
        using var folder = new TempFolder();
        var script = Told();
        var engine = new StoryEngine { Fail = new InvalidOperationException("the service is down") };
        var (work, voices) = await WorkAsync(folder, script, engine);

        var ex = await Assert.ThrowsAsync<VoiceOverException>(() => work.SpeakAsync(script, engine, voices, 1, null, CancellationToken.None));

        Assert.Equal(VoiceOverFailure.VoiceFailed, ex.Reason);
        Assert.Contains("Lines 1 to 4", ex.Message);
        Assert.Contains("the service is down", ex.Message);
        Assert.DoesNotContain(Directory.EnumerateFiles(work.PhrasesFolder), f => f.Contains(".part"));
    }

    [Fact]
    public async Task The_pieces_are_kept_as_MP3_when_the_files_are_MP3()
    {
        if (RealFfmpeg.Path is null)
            return;

        using var folder = new TempFolder();
        var script = Told();
        var engine = new StoryEngine();
        var (work, voices) = await WorkAsync(folder, script, engine, AudioFileFormat.Mp3);

        var phrases = await work.SpeakAsync(script, engine, voices, 1, null, CancellationToken.None);

        Assert.Single(engine.Said);
        Assert.All(phrases, p => Assert.True(Mp3Files.Is(p) && File.Exists(p)));
        Assert.DoesNotContain(Directory.EnumerateFiles(work.PhrasesFolder), f => f.Contains(".part") || f.EndsWith(".wav"));
        Assert.InRange(Mp3Files.Read(phrases[3]!, RealFfmpeg.Path).Seconds, 0.5, 6);
    }

    [Fact]
    public async Task The_progress_is_told_for_the_runs_and_ends_at_one()
    {
        using var folder = new TempFolder();
        var script = Told(lines: 4);
        var engine = new StoryEngine();
        var (work, voices) = await WorkAsync(folder, script, engine);
        var told = new List<double>();

        await work.SpeakAsync(script, engine, voices, 1, new Immediate(told.Add), CancellationToken.None);

        Assert.Equal(0, told[0]);
        Assert.Equal(1, told[^1]);
        Assert.Equal(told.Order(), told);
    }

    private sealed class Immediate(Action<double> report) : IProgress<double>
    {
        public void Report(double value) => report(value);
    }
}
