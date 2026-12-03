namespace PhotoLiker.VoiceOver.Tests;

/// <summary>The replicas (the phrases the voice says) and the voice track kept as MP3 instead of WAV: a fourth of the size, made and read by ffmpeg. The tests that need ffmpeg do nothing where it is not there.</summary>
public class StoredAudioTests
{
    private static string Tone(TempFolder folder, string name, double hertz, double seconds, int sampleRate = 24000)
    {
        var path = folder.File(name);
        WavFile.Write(path, [.. Enumerable.Range(0, (int)(sampleRate * seconds)).Select(i => 0.4f * (float)Math.Sin(2 * Math.PI * hertz * i / sampleRate))], sampleRate);
        return path;
    }

    private static string StandIn(TempFolder folder, string script)
    {
        var path = folder.File("ffmpeg-stand-in.cmd");
        File.WriteAllText(path, "@echo off\r\n" + script + "\r\n");
        return path;
    }

    private static Script Talk(int lines) => new()
    {
        Language = "en",
        Speakers = [new ScriptSpeaker { Number = 0 }, new ScriptSpeaker { Number = 1 }],
        Lines = [.. Enumerable.Range(0, lines).Select(i => new ScriptLine { Start = 0.5 + 2.5 * i, End = 2.5 + 2.5 * i, Speaker = i % 2, Text = "Line number " + i })],
    };

    private static async Task<(VoiceOverWork Work, Script Script, ToneEngine Engine, IReadOnlyDictionary<int, VoiceInfo> Voices)> WorkOfAsync(TempFolder folder, AudioFileFormat storeAs, int lines = 3, string? ffmpeg = null)
    {
        var video = folder.File("Birthday.mp4");
        File.WriteAllText(video, "video");
        var work = new VoiceOverWork(folder.File("work"), video, ffmpeg ?? RealFfmpeg.Path) { Language = "en", StoreAs = storeAs };
        var engine = new ToneEngine();
        var script = Talk(lines);
        var voices = VoiceOverWork.ChooseVoices(script, await engine.VoicesAsync("en", CancellationToken.None));
        return (work, script, engine, voices);
    }

    private static List<string> FilesIn(string folder) => [.. Directory.EnumerateFiles(folder).Select(f => Path.GetFileName(f)!).Order()];

    // ── The files ───────────────────────────────────────────────────────────

    [Fact]
    public async Task A_sound_kept_as_MP3_has_its_length_and_its_rate_and_its_pitch_and_takes_a_fourth_of_the_room()
    {
        if (RealFfmpeg.Path is null)
            return;

        using var folder = new TempFolder();
        var wav = Tone(folder, "tone.wav", 440, 3.2);

        await Mp3Files.EncodeAsync(wav, folder.File("tone.mp3"), RealFfmpeg.Path, CancellationToken.None);
        var original = WavFile.Read(wav);
        var back = Mp3Files.Read(folder.File("tone.mp3"), RealFfmpeg.Path);

        Assert.Equal(24000, back.SampleRate);
        Near(original.Seconds, back.Seconds, 0.06); // the encoder's delay is taken off: the sound begins and ends where it did
        Assert.True(new FileInfo(folder.File("tone.mp3")).Length * 3 < new FileInfo(wav).Length, "an MP3 of speech is a fourth of the WAV");
        Assert.InRange(Rms(back.Samples) / Rms(original.Samples), 0.95, 1.05); // the same loudness
        Assert.InRange(Crossings(back.Samples) / (double)Crossings(original.Samples), 0.97, 1.03); // and the same pitch
        Assert.Equal(["tone.mp3", "tone.wav"], FilesIn(folder.Path)); // no half made file is left
    }

    private static void Near(double expected, double actual, double tolerance) => Assert.InRange(actual, expected - tolerance, expected + tolerance);

    private static double Rms(float[] samples) => Math.Sqrt(samples.Sum(s => (double)s * s) / samples.Length);

    private static int Crossings(float[] samples) => Enumerable.Range(1, samples.Length - 1).Count(i => samples[i - 1] < 0 != samples[i] < 0);

    [Fact]
    public async Task More_files_than_one_run_of_ffmpeg_takes_are_all_decoded_each_as_what_it_is()
    {
        if (RealFfmpeg.Path is null)
            return;

        using var folder = new TempFolder();
        var lengths = new[] { 0.5, 1.0, 1.5 };
        var files = new List<string>();
        for (var i = 0; i < lengths.Length; i++)
            await Mp3Files.EncodeAsync(Tone(folder, $"s{i}.wav", 200 + 100 * i, lengths[i]), folder.File($"s{i}.mp3"), RealFfmpeg.Path, CancellationToken.None);

        for (var i = 0; i < Mp3Files.Chunk + 6; i++)
        {
            var copy = folder.File($"copy{i:00}.mp3");
            File.Copy(folder.File($"s{i % 3}.mp3"), copy);
            files.Add(copy);
        }

        files.Add(files[0]); // a file named twice is read once
        var sound = await Mp3Files.DecodeAsync(files, RealFfmpeg.Path, CancellationToken.None);

        Assert.Equal(Mp3Files.Chunk + 6, sound.Count);
        for (var i = 0; i < Mp3Files.Chunk + 6; i++)
            Near(lengths[i % 3], sound[folder.File($"copy{i:00}.mp3")].Seconds, 0.06);
    }

    [Fact]
    public async Task A_file_that_is_not_there_or_not_sound_is_told_not_thrown_as_a_crash()
    {
        if (RealFfmpeg.Path is null)
            return;

        using var folder = new TempFolder();
        File.WriteAllText(folder.File("broken.mp3"), "this is not sound at all, only some words that a decoder cannot make anything of");

        var missing = await Assert.ThrowsAsync<VoiceOverException>(() => Mp3Files.DecodeAsync([folder.File("none.mp3")], RealFfmpeg.Path, CancellationToken.None));
        var broken = await Assert.ThrowsAsync<VoiceOverException>(() => Mp3Files.DecodeAsync([folder.File("broken.mp3")], RealFfmpeg.Path, CancellationToken.None));

        Assert.Equal(VoiceOverFailure.SoundFailed, missing.Reason);
        Assert.Equal(VoiceOverFailure.SoundFailed, broken.Reason);
    }

    [Fact]
    public async Task When_ffmpeg_cannot_make_the_MP3_the_failure_is_told_and_nothing_is_left()
    {
        using var folder = new TempFolder();
        var wav = Tone(folder, "tone.wav", 440, 1);

        var failure = await Assert.ThrowsAsync<VoiceOverException>(() => Mp3Files.EncodeAsync(wav, folder.File("tone.mp3"), StandIn(folder, "echo Unknown encoder 'libmp3lame' 1>&2\r\nexit /b 1"), CancellationToken.None));

        Assert.Equal(VoiceOverFailure.SoundFailed, failure.Reason);
        Assert.Contains("libmp3lame", failure.Message);
        Assert.Equal(["ffmpeg-stand-in.cmd", "tone.wav"], FilesIn(folder.Path));
    }

    // ── The replicas ────────────────────────────────────────────────────────

    [Fact]
    public async Task With_MP3_the_voice_leaves_an_MP3_for_each_line_and_nothing_else()
    {
        if (RealFfmpeg.Path is null)
            return;

        using var folder = new TempFolder();
        var (work, script, engine, voices) = await WorkOfAsync(folder, AudioFileFormat.Mp3);

        var phrases = await work.SpeakAsync(script, engine, voices, 1, null, CancellationToken.None);

        Assert.Equal(3, phrases.Count);
        Assert.All(phrases, p => Assert.True(Mp3Files.Is(p) && File.Exists(p)));
        Assert.Equal(phrases.Select(p => Path.GetFileName(p)!).Order(), FilesIn(work.PhrasesFolder)); // no WAV, no half made file
        Assert.All(phrases, p => Assert.Matches(@"^\d{4}-.+-[0-9a-f]{10}\.mp3$", Path.GetFileName(p)!));
        Assert.Equal(3, engine.Said.Count);

        // The phrase is the sound that the voice said (the tone is as long as its text)
        Near(script.Lines[0].Text.Length * 0.05, Mp3Files.Read(phrases[0]!, RealFfmpeg.Path).Seconds, 0.06);
    }

    [Fact]
    public async Task A_line_that_is_not_changed_is_not_said_again_and_a_changed_one_costs_one_line()
    {
        if (RealFfmpeg.Path is null)
            return;

        using var folder = new TempFolder();
        var (work, script, engine, voices) = await WorkOfAsync(folder, AudioFileFormat.Mp3);
        var first = await work.SpeakAsync(script, engine, voices, 1, null, CancellationToken.None);
        var stamps = first.Select(f => File.GetLastWriteTimeUtc(f!)).ToList();

        var second = await work.SpeakAsync(script, engine, voices, 1, null, CancellationToken.None);
        Assert.Equal(first, second);
        Assert.Equal(3, engine.Said.Count); // nothing said again
        Assert.Equal(stamps, second.Select(f => File.GetLastWriteTimeUtc(f!)).ToList()); // and nothing made again

        script.Lines[1].Text = "A line that is different now.";
        var third = await work.SpeakAsync(script, engine, voices, 1, null, CancellationToken.None);
        Assert.Equal(4, engine.Said.Count);
        Assert.Equal(first[0], third[0]);
        Assert.NotEqual(first[1], third[1]);
        Assert.False(File.Exists(first[1]!)); // what was said for the old words is not kept
        Assert.Equal(3, FilesIn(work.PhrasesFolder).Count);
    }

    [Fact]
    public async Task A_change_of_what_the_files_are_kept_as_does_not_say_everything_again_and_the_next_phrases_are_kept_as_asked()
    {
        if (RealFfmpeg.Path is null)
            return;

        using var folder = new TempFolder();
        var (work, script, engine, voices) = await WorkOfAsync(folder, AudioFileFormat.Wav);
        var wavs = await work.SpeakAsync(script, engine, voices, 1, null, CancellationToken.None);
        Assert.All(wavs, p => Assert.EndsWith(".wav", p));

        work.StoreAs = AudioFileFormat.Mp3;
        var again = await work.SpeakAsync(script, engine, voices, 1, null, CancellationToken.None);
        Assert.Equal(wavs, again); // the WAV files that are there are right: used as they are
        Assert.Equal(3, engine.Said.Count);
        Assert.Equal(wavs[2], work.PhraseOf(2, script.Lines[2], engine.Id, voices[script.Lines[2].Speaker], 1));

        script.Lines[2].Text = "Changed, and kept as MP3 now.";
        var changed = await work.SpeakAsync(script, engine, voices, 1, null, CancellationToken.None);
        Assert.Equal(4, engine.Said.Count);
        Assert.EndsWith(".mp3", changed[2]);
        Assert.EndsWith(".wav", changed[0]);

        // And back: the MP3 that is there is used as it is
        work.StoreAs = AudioFileFormat.Wav;
        var back = await work.SpeakAsync(script, engine, voices, 1, null, CancellationToken.None);
        Assert.Equal(changed, back);
        Assert.Equal(4, engine.Said.Count);
    }

    [Fact]
    public async Task The_play_button_finds_the_MP3_of_a_line_and_nothing_for_a_line_that_was_changed()
    {
        if (RealFfmpeg.Path is null)
            return;

        using var folder = new TempFolder();
        var (work, script, engine, voices) = await WorkOfAsync(folder, AudioFileFormat.Mp3);
        var phrases = await work.SpeakAsync(script, engine, voices, 1, null, CancellationToken.None);

        for (var i = 0; i < 3; i++)
            Assert.Equal(phrases[i], work.PhraseOf(i, script.Lines[i], engine.Id, voices[script.Lines[i].Speaker], 1));

        Assert.Null(work.PhraseOf(0, new ScriptLine { Start = 0, End = 1, Speaker = 0, Text = "Other words" }, engine.Id, voices[0], 1));
        Assert.Null(work.PhraseOf(0, script.Lines[0], engine.Id, voices[0], 1.2)); // another pace
    }

    [Fact]
    public async Task What_another_voice_said_is_kept_when_the_voice_is_changed_and_nothing_is_said_again_on_the_way_back()
    {
        if (RealFfmpeg.Path is null)
            return;

        using var folder = new TempFolder();
        var (work, script, engine, voices) = await WorkOfAsync(folder, AudioFileFormat.Mp3);
        await work.SpeakAsync(script, engine, voices, 1, null, CancellationToken.None);
        var another = voices.ToDictionary(v => v.Key, v => new VoiceInfo("tone", "other", "Other", "en"));
        var others = await work.SpeakAsync(script, engine, another, 1, null, CancellationToken.None);

        Assert.Equal(6, Directory.EnumerateFiles(work.PhrasesFolder, "*.mp3").Count()); // the first voice's phrases are kept: going back to that voice says nothing again
        var back = await work.SpeakAsync(script, engine, voices, 1, null, CancellationToken.None);
        Assert.Equal(6, engine.Said.Count);
        Assert.NotEqual(others, back);
        Assert.Empty(Directory.EnumerateFiles(work.PhrasesFolder, "*.wav"));
    }

    [Fact]
    public async Task When_ffmpeg_cannot_make_the_MP3_the_line_is_told_to_be_one_that_could_not_be_said_and_no_half_made_file_is_left()
    {
        using var folder = new TempFolder();
        var (work, script, engine, voices) = await WorkOfAsync(folder, AudioFileFormat.Mp3, ffmpeg: StandIn(folder, "echo no encoder 1>&2\r\nexit /b 1"));

        var failure = await Assert.ThrowsAsync<VoiceOverException>(() => work.SpeakAsync(script, engine, voices, 1, null, CancellationToken.None));

        Assert.Equal(VoiceOverFailure.VoiceFailed, failure.Reason);
        Assert.Contains("WAV", failure.Message); // it says what to do
        Assert.Empty(FilesIn(work.PhrasesFolder));
    }

    [Fact]
    public async Task Stopping_in_the_middle_leaves_the_phrases_that_were_made_whole_and_nothing_half_made_and_the_next_run_goes_on_from_there()
    {
        if (RealFfmpeg.Path is null)
            return;

        using var folder = new TempFolder();
        var (work, script, tones, voices) = await WorkOfAsync(folder, AudioFileFormat.Mp3, lines: 6);
        using var stop = new CancellationTokenSource();
        var engine = new StoppingEngine(tones, stop, after: 3);

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => work.SpeakAsync(script, engine, voices, 1, null, stop.Token));

        Assert.DoesNotContain(FilesIn(work.PhrasesFolder), f => f.Contains(".part"));
        var made = FilesIn(work.PhrasesFolder).Count;
        Assert.InRange(made, 0, 3);

        var phrases = await work.SpeakAsync(script, tones, voices, 1, null, CancellationToken.None);
        Assert.Equal(6, phrases.Count(p => p is not null && File.Exists(p)));
        Assert.Equal(6, FilesIn(work.PhrasesFolder).Count);
    }

    // An engine that asks for the stop when it has said some lines
    private sealed class StoppingEngine(ToneEngine inner, CancellationTokenSource stop, int after) : IVoiceEngine
    {
        public string Id => inner.Id;

        public Task<IReadOnlyList<VoiceInfo>> VoicesAsync(string language, CancellationToken cancellationToken) => inner.VoicesAsync(language, cancellationToken);

        public async Task SynthesizeAsync(string text, VoiceInfo voice, double speed, string wavPath, CancellationToken cancellationToken)
        {
            await inner.SynthesizeAsync(text, voice, speed, wavPath, cancellationToken);
            if (inner.Said.Count >= after)
                stop.Cancel();
        }
    }

    // ── The voice track ─────────────────────────────────────────────────────

    [Fact]
    public async Task The_voice_track_kept_as_MP3_is_the_one_that_is_found_and_has_the_length_of_the_video_and_the_WAV_of_before_is_gone()
    {
        if (RealFfmpeg.Path is null)
            return;

        using var folder = new TempFolder();
        var (work, script, engine, voices) = await WorkOfAsync(folder, AudioFileFormat.Wav);
        var phrases = await work.SpeakAsync(script, engine, voices, 1, null, CancellationToken.None);
        await work.BuildTrackAsync(script, phrases, 8, new VoiceTrackOptions(), null, CancellationToken.None);
        Assert.Equal(work.CanonicalVoicePath, work.VoicePath);
        Assert.EndsWith(".wav", work.VoicePath);

        work.StoreAs = AudioFileFormat.Mp3;
        var placed = await work.BuildTrackAsync(script, phrases, 8, new VoiceTrackOptions(), null, CancellationToken.None);

        Assert.Equal(Path.Combine(work.Folder, "voice.en.mp3"), work.VoicePath);
        Assert.Equal(work.CanonicalVoicePath, work.VoicePath);
        Assert.Equal(["subtitles.en.srt", "voice.en.mp3"], FilesIn(work.Folder).Where(f => f.StartsWith("voice.") || f.StartsWith("subtitles.")).ToList()); // the WAV track is gone; no half made track
        Assert.DoesNotContain(FilesIn(work.Folder), f => f.Contains(".part"));
        Near(8.0, Mp3Files.Read(work.VoicePath, RealFfmpeg.Path).Seconds, 0.06);
        Assert.Equal(3, placed.Count);
        Assert.True(File.Exists(work.SubtitlesPath));
    }

    [Fact]
    public async Task The_phrases_are_in_the_same_places_whether_they_are_kept_as_WAV_or_as_MP3_even_when_there_are_many()
    {
        if (RealFfmpeg.Path is null)
            return;

        // More lines than one run of ffmpeg decodes (so that the track is built from more than one run), and some that run into the next line (so that they are sped up)
        const int Lines = 30;
        using var folder = new TempFolder();
        var wavFolder = new TempFolder();
        try
        {
            var (wavWork, script, engine, voices) = await WorkOfAsync(wavFolder, AudioFileFormat.Wav, Lines);
            script.Lines[4].Text = "A line that is much longer than the time that it has before the next one begins, so it is made faster";
            var wavs = await wavWork.SpeakAsync(script, engine, voices, 1, null, CancellationToken.None);
            var wavPlaced = await wavWork.BuildTrackAsync(script, wavs, Lines * 2.5 + 2, new VoiceTrackOptions(), null, CancellationToken.None);

            var (mp3Work, _, mp3Engine, _) = await WorkOfAsync(folder, AudioFileFormat.Mp3, Lines);
            var mp3s = await mp3Work.SpeakAsync(script, mp3Engine, voices, 1, null, CancellationToken.None);
            var mp3Placed = await mp3Work.BuildTrackAsync(script, mp3s, Lines * 2.5 + 2, new VoiceTrackOptions(), null, CancellationToken.None);

            Assert.Equal(Lines, mp3Placed.Count);
            Assert.Equal(wavPlaced.Select(p => p.Line), mp3Placed.Select(p => p.Line));
            for (var i = 0; i < Lines; i++)
            {
                Near(wavPlaced[i].Start, mp3Placed[i].Start, 0.1); // the lines are where they are, to a tenth of a second
                Near(wavPlaced[i].End, mp3Placed[i].End, 0.1);
            }

            Assert.Equal(File.ReadAllText(wavWork.SubtitlesPath), File.ReadAllText(mp3Work.SubtitlesPath)); // and so are the subtitles
            Assert.True(new DirectoryInfo(mp3Work.PhrasesFolder).EnumerateFiles().Sum(f => f.Length) * 3 < new DirectoryInfo(wavWork.PhrasesFolder).EnumerateFiles().Sum(f => f.Length), "the replicas take a third of the room or less");
        }
        finally
        {
            wavFolder.Dispose();
        }
    }

    [Fact]
    public async Task When_ffmpeg_cannot_make_the_track_MP3_the_failure_is_told_the_old_track_is_as_it_was_and_no_half_made_file_is_left()
    {
        if (RealFfmpeg.Path is null)
            return;

        using var folder = new TempFolder();
        var (work, script, engine, voices) = await WorkOfAsync(folder, AudioFileFormat.Wav);
        var phrases = await work.SpeakAsync(script, engine, voices, 1, null, CancellationToken.None);
        await work.BuildTrackAsync(script, phrases, 8, new VoiceTrackOptions(), null, CancellationToken.None);
        var before = File.ReadAllBytes(work.VoicePath);

        // An ffmpeg that does all that the track needs (the phrases are WAV) except the MP3
        var broken = new VoiceOverWork(work.Folder, folder.File("Birthday.mp4"), StandIn(folder, "echo no encoder 1>&2\r\nexit /b 1")) { Language = "en", StoreAs = AudioFileFormat.Mp3 };
        var failure = await Assert.ThrowsAsync<VoiceOverException>(() => broken.BuildTrackAsync(script, phrases, 8, new VoiceTrackOptions(), null, CancellationToken.None));

        Assert.Equal(VoiceOverFailure.VoiceFailed, failure.Reason);
        Assert.Contains("WAV", failure.Message);
        Assert.Equal(Path.Combine(work.Folder, "voice.en.wav"), broken.VoicePath);
        Assert.Equal(before, File.ReadAllBytes(broken.VoicePath));
        Assert.DoesNotContain(FilesIn(work.Folder), f => f.Contains(".part"));
    }
}
