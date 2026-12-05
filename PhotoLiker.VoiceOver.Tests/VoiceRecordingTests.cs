namespace PhotoLiker.VoiceOver.Tests;

/// <summary>
/// A voice that is recorded while a video plays: the sound is laid on the time of the video, so pauses, jumps and re-takes keep every word under its picture; it is made an MP3 in the end. Nothing here needs
/// a microphone (the sound is given to the recording by the test); the MP3 tests need ffmpeg and do nothing where it is not there.
/// </summary>
public class VoiceRecordingTests
{
    private const int Rate = 16000;

    /// <summary>A tone of <paramref name="seconds"/> (as the samples a microphone gives).</summary>
    private static short[] Tone(double hertz, double seconds, double amplitude = 0.4) =>
        [.. Enumerable.Range(0, (int)(Rate * seconds)).Select(i => (short)(amplitude * short.MaxValue * Math.Sin(2 * Math.PI * hertz * i / Rate)))];

    /// <summary>What a recording that is still open has so far, read from its file (the recording has the file open for writing: the test may read it).</summary>
    private static float[] Read(VoiceRecording recording)
    {
        recording.Flush();
        using var stream = new FileStream(recording.WavPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        return WavFile.Read(stream).Samples;
    }

    private static double Rms(float[] samples, double fromSeconds, double toSeconds, int rate = Rate)
    {
        var part = samples.Skip((int)(fromSeconds * rate)).Take((int)((toSeconds - fromSeconds) * rate)).ToArray();
        return Math.Sqrt(part.Sum(s => (double)s * s) / part.Length);
    }

    private static int Crossings(float[] samples, double fromSeconds, double toSeconds, int rate = Rate)
    {
        var part = samples.Skip((int)(fromSeconds * rate)).Take((int)((toSeconds - fromSeconds) * rate)).ToArray();
        return Enumerable.Range(1, part.Length - 1).Count(i => part[i - 1] < 0 != part[i] < 0);
    }

    private static string StandIn(TempFolder folder, string script)
    {
        var path = folder.File("ffmpeg-stand-in.cmd");
        File.WriteAllText(path, "@echo off\r\n" + script + "\r\n");
        return path;
    }

    // ── Where the sound goes ────────────────────────────────────────────────

    [Fact]
    public void A_recording_that_begins_at_the_start_is_as_long_as_the_sound_that_was_added()
    {
        using var folder = new TempFolder();
        using var recording = new VoiceRecording(folder.File("take.wav"), Rate);

        var began = recording.Begin(0);
        recording.Add(Tone(440, 1.0));

        Assert.True(began.Continued);
        Assert.Equal(1.0, recording.Seconds, 3);
        Assert.Equal(Rate, Read(recording).Length);
    }

    [Fact]
    public void A_part_that_goes_on_where_the_video_stopped_follows_the_sound_without_a_gap_or_a_cut()
    {
        using var folder = new TempFolder();
        using var recording = new VoiceRecording(folder.File("take.wav"), Rate);
        recording.Begin(0);
        recording.Add(Tone(440, 1.0));

        var began = recording.Begin(1.0); // paused at one second, goes on from there

        Assert.True(began.Continued);
        recording.Add(Tone(880, 1.0));
        Assert.Equal(2.0, recording.Seconds, 3);
        var samples = Read(recording);
        Assert.InRange(Crossings(samples, 0, 1), 870, 890); // 440 Hz
        Assert.InRange(Crossings(samples, 1, 2), 1750, 1770); // 880 Hz
    }

    [Fact]
    public void A_video_that_was_moved_forward_while_paused_leaves_the_place_it_skipped_silent_and_the_next_words_where_they_were_said()
    {
        using var folder = new TempFolder();
        using var recording = new VoiceRecording(folder.File("take.wav"), Rate);
        recording.Begin(0);
        recording.Add(Tone(440, 1.0));

        var began = recording.Begin(4.0); // jumped to four seconds

        Assert.Equal(3.0, began.PaddedSeconds, 3);
        Assert.Equal(0, began.ReplacedSeconds);
        recording.Add(Tone(880, 1.0));
        Assert.Equal(5.0, recording.Seconds, 3);
        var samples = Read(recording);
        Assert.True(Rms(samples, 0.1, 0.9) > 0.1);
        Assert.Equal(0, Rms(samples, 1.0, 4.0)); // what was skipped is silence
        Assert.InRange(Crossings(samples, 4, 5), 1750, 1770); // and the new words are under second four
    }

    [Fact]
    public void A_video_that_was_moved_back_records_over_what_was_said_after_that_place()
    {
        using var folder = new TempFolder();
        using var recording = new VoiceRecording(folder.File("take.wav"), Rate);
        recording.Begin(0);
        recording.Add(Tone(440, 3.0));

        var began = recording.Begin(1.0); // a bad sentence: back to second one

        Assert.Equal(2.0, began.ReplacedSeconds, 3);
        Assert.Equal(1.0, recording.Seconds, 3);
        recording.Add(Tone(880, 1.5));
        Assert.Equal(2.5, recording.Seconds, 3);
        var samples = Read(recording);
        Assert.InRange(Crossings(samples, 0, 1), 870, 890); // what came before the place is kept
        Assert.InRange(Crossings(samples, 1, 2.5), 2620, 2650); // and the rest is the new take (880 Hz, 1.5 seconds)
    }

    [Fact]
    public void The_place_is_kept_exactly_so_that_small_differences_do_not_add_up_over_many_pauses()
    {
        using var folder = new TempFolder();
        using var recording = new VoiceRecording(folder.File("take.wav"), Rate);
        recording.Begin(0);
        recording.Add(Tone(440, 1.0));
        recording.Begin(0.9); // the video stopped a tenth of a second before the sound did
        Assert.Equal(0.9, recording.Seconds, 3);
        recording.Add(Tone(440, 1.0));

        var padded = recording.Begin(2.0); // the next time it stopped a tenth of a second after

        Assert.Equal(0.1, padded.PaddedSeconds, 3);
        Assert.Equal(2.0, recording.Seconds, 3);
    }

    [Fact]
    public void A_first_part_that_begins_a_moment_after_the_video_started_is_laid_that_moment_in()
    {
        using var folder = new TempFolder();
        using var recording = new VoiceRecording(folder.File("take.wav"), Rate);

        var began = recording.Begin(0.3); // the video was already at 0.3 s when the microphone began

        Assert.Equal(0.3, began.PaddedSeconds, 3);
        recording.Add(Tone(440, 1.0));
        Assert.Equal(1.3, recording.Seconds, 3);
        Assert.Equal(0, Rms(Read(recording), 0, 0.3));
    }

    [Fact]
    public void A_big_gap_is_written_without_holding_it_all_in_memory_and_is_as_long_as_it_should()
    {
        using var folder = new TempFolder();
        using var recording = new VoiceRecording(folder.File("take.wav"), 8000);

        recording.Begin(1800); // half an hour in
        recording.Add(new short[8000]);
        recording.Flush();

        Assert.Equal(1801.0, recording.Seconds, 3);
        Assert.Equal(44 + 1801L * 8000 * 2, new FileInfo(recording.WavPath).Length);
    }

    [Fact]
    public void A_negative_place_is_the_beginning()
    {
        using var folder = new TempFolder();
        using var recording = new VoiceRecording(folder.File("take.wav"), Rate);

        Assert.True(recording.Begin(-5).Continued);
    }

    // ── The level ───────────────────────────────────────────────────────────

    [Fact]
    public void The_peak_is_the_loudest_sample_of_everything_and_the_level_is_the_loudest_since_it_was_asked()
    {
        using var folder = new TempFolder();
        using var recording = new VoiceRecording(folder.File("take.wav"), Rate);
        recording.Begin(0);

        recording.Add(Tone(440, 0.1, amplitude: 0.5));
        Assert.InRange(recording.TakeLevel(), 0.49, 0.51);
        Assert.Equal(0, recording.TakeLevel()); // asked again, nothing came in between

        recording.Add(Tone(440, 0.1, amplitude: 0.05));
        Assert.InRange(recording.TakeLevel(), 0.049, 0.051);
        Assert.InRange(recording.Peak, 0.49, 0.51); // the peak of the whole recording stays
    }

    [Fact]
    public void A_recording_of_silence_has_a_peak_of_zero()
    {
        using var folder = new TempFolder();
        using var recording = new VoiceRecording(folder.File("take.wav"), Rate);
        recording.Begin(0);
        recording.Add(new short[Rate]);

        Assert.Equal(0, recording.Peak);
        Assert.Equal(1.0, recording.Seconds, 3);
    }

    // ── The MP3 ─────────────────────────────────────────────────────────────

    [Fact]
    public async Task The_recording_becomes_an_MP3_of_its_length_and_pitch_and_the_WAV_is_gone()
    {
        if (RealFfmpeg.Path is null)
            return;

        using var folder = new TempFolder();
        var recording = new VoiceRecording(folder.File("take.wav"), Rate);
        recording.Begin(0);
        recording.Add(Tone(440, 1.5));
        recording.Begin(2.5); // a second of silence between
        recording.Add(Tone(880, 1.0));

        await recording.FinishAsync(folder.File("take.mp3"), RealFfmpeg.Path, CancellationToken.None);

        Assert.False(File.Exists(folder.File("take.wav")));
        var back = Mp3Files.Read(folder.File("take.mp3"), RealFfmpeg.Path);
        Assert.InRange(back.Seconds, 3.4, 3.6);
        Assert.InRange(Crossings(back.Samples, 0.2, 1.3, back.SampleRate) / 1.1, 850, 910); // 440 Hz: two crossings of zero in a cycle
        Assert.InRange(Crossings(back.Samples, 2.7, 3.4, back.SampleRate) / 0.7, 1700, 1820); // 880 Hz
        Assert.True(Rms(back.Samples, 1.7, 2.3, back.SampleRate) < 0.01, "the second between is silent");
        Assert.True(new FileInfo(folder.File("take.mp3")).Length < 3.5 * 128 * 1000 / 8 * 1.1, "128 kbit/s at most");
    }

    [Fact]
    public async Task A_microphone_that_works_at_a_rate_an_MP3_cannot_have_still_gives_an_MP3()
    {
        if (RealFfmpeg.Path is null)
            return;

        using var folder = new TempFolder();
        var recording = new VoiceRecording(folder.File("take.wav"), 96000); // an audio interface
        recording.Begin(0);
        recording.Add([.. Enumerable.Range(0, 96000).Select(i => (short)(0.4 * short.MaxValue * Math.Sin(2 * Math.PI * 440 * i / 96000.0)))]);

        await recording.FinishAsync(folder.File("take.mp3"), RealFfmpeg.Path, CancellationToken.None);

        var back = Mp3Files.Read(folder.File("take.mp3"), RealFfmpeg.Path);
        Assert.InRange(back.Seconds, 0.95, 1.1);
        Assert.InRange(Crossings(back.Samples, 0.1, 0.9, back.SampleRate) / 0.8, 850, 910); // 440 Hz again: the rate was changed, the pitch was not
    }

    [Fact]
    public async Task Nothing_recorded_is_told_and_leaves_no_file()
    {
        using var folder = new TempFolder();
        var recording = new VoiceRecording(folder.File("take.wav"), Rate);
        recording.Begin(0);

        var failure = await Assert.ThrowsAsync<VoiceOverException>(() => recording.FinishAsync(folder.File("take.mp3"), RealFfmpeg.Path, CancellationToken.None));

        Assert.Equal(VoiceOverFailure.SoundFailed, failure.Reason);
        Assert.Empty(Directory.EnumerateFiles(folder.Path));
    }

    [Fact]
    public async Task When_the_MP3_cannot_be_made_the_sound_is_kept_as_the_WAV()
    {
        using var folder = new TempFolder();
        var recording = new VoiceRecording(folder.File("take.wav"), Rate);
        recording.Begin(0);
        recording.Add(Tone(440, 1.0));

        var failure = await Assert.ThrowsAsync<VoiceOverException>(() => recording.FinishAsync(folder.File("take.mp3"), StandIn(folder, "echo no encoder 1>&2\r\nexit /b 1"), CancellationToken.None));

        Assert.Equal(VoiceOverFailure.SoundFailed, failure.Reason);
        Assert.True(File.Exists(folder.File("take.wav")), "the voice is not lost");
        Assert.False(File.Exists(folder.File("take.mp3")));
        var kept = WavFile.Read(folder.File("take.wav")); // and it is a whole WAV that anything can open
        Assert.Equal(1.0, kept.Seconds, 3);
        Assert.Equal(Rate, kept.SampleRate);
    }

    [Fact]
    public void A_recording_that_is_thrown_away_takes_its_file_with_it()
    {
        using var folder = new TempFolder();
        var recording = new VoiceRecording(folder.File("take.wav"), Rate);
        recording.Begin(0);
        recording.Add(Tone(440, 0.5));

        recording.Dispose();

        Assert.False(File.Exists(folder.File("take.wav")));
    }

    [Fact]
    public async Task Sound_that_comes_after_the_end_is_not_added()
    {
        using var folder = new TempFolder();
        var recording = new VoiceRecording(folder.File("take.wav"), Rate);
        recording.Begin(0);
        recording.Add(Tone(440, 1.0));
        await Assert.ThrowsAsync<VoiceOverException>(() => recording.FinishAsync(folder.File("take.mp3"), StandIn(folder, "exit /b 1"), CancellationToken.None));

        recording.Add(Tone(440, 1.0)); // a slow device

        Assert.Equal(1.0, WavFile.Read(folder.File("take.wav")).Seconds, 3);
        Assert.Throws<ObjectDisposedException>(() => recording.Begin(0));
    }

    [Fact]
    public void A_rate_that_is_not_one_of_a_sound_is_refused()
    {
        using var folder = new TempFolder();
        Assert.Throws<ArgumentOutOfRangeException>(() => new VoiceRecording(folder.File("take.wav"), 100));
    }

    [Fact]
    public async Task Sound_that_arrives_from_the_thread_of_a_device_while_the_window_reads_the_level_is_all_kept()
    {
        using var folder = new TempFolder();
        using var recording = new VoiceRecording(folder.File("take.wav"), Rate);
        recording.Begin(0);

        var chunk = Tone(440, 0.05);
        var device = Task.Run(() =>
        {
            for (var i = 0; i < 200; i++)
                recording.Add(chunk);
        });
        var window = Task.Run(() =>
        {
            while (!device.IsCompleted)
            {
                _ = recording.TakeLevel();
                _ = recording.Seconds;
            }
        });
        await Task.WhenAll(device, window);

        Assert.Equal(200 * chunk.Length, (long)Math.Round(recording.Seconds * Rate));
    }

    // ── The file names and the settings ─────────────────────────────────────

    [Fact]
    public void A_recording_is_named_after_the_time_it_began_and_never_takes_the_place_of_an_earlier_one()
    {
        using var folder = new TempFolder();
        var video = folder.File("Birthday.mp4");
        File.WriteAllText(video, "video");
        var work = new VoiceOverWork(folder.File("work"), video, null);
        var now = new DateTime(2026, 12, 5, 14, 30, 12);

        var first = work.NextRecordingStem(now);
        Assert.Equal(folder.File(Path.Combine("work", "recording-20261205-143012")), first);

        Directory.CreateDirectory(work.Folder);
        File.WriteAllText(first + ".mp3", "an earlier take");
        var second = work.NextRecordingStem(now);
        Assert.Equal(first + " (2)", second);

        File.WriteAllText(second + ".wav", "a take that could not be made an MP3");
        Assert.Equal(first + " (3)", work.NextRecordingStem(now));
    }

    [Fact]
    public void The_microphone_that_was_picked_is_kept_in_the_settings()
    {
        using var folder = new TempFolder();
        var file = folder.File("voice-over.json");

        new VoiceOverSettings { Microphone = "  {0.0.1.00000000}.{abc}  " }.Save(file);

        Assert.Equal("{0.0.1.00000000}.{abc}", VoiceOverSettings.Load(file).Microphone);
        Assert.Equal("", new VoiceOverSettings().Microphone);
        Assert.Equal("", new VoiceOverSettings { Microphone = null! }.Normalized().Microphone);

        // How loud the video's own sound is in the small player: 80 as the player of the viewer starts, and never outside 0 to 100
        Assert.Equal(80, new VoiceOverSettings().VideoVolume);
        new VoiceOverSettings { VideoVolume = 35 }.Save(file);
        Assert.Equal(35, VoiceOverSettings.Load(file).VideoVolume);
        Assert.Equal(100, new VoiceOverSettings { VideoVolume = 400 }.Normalized().VideoVolume);
        Assert.Equal(0, new VoiceOverSettings { VideoVolume = -3 }.Normalized().VideoVolume);
    }

    // ── The devices ─────────────────────────────────────────────────────────

    [Fact]
    public void Asking_for_the_microphones_never_throws_and_every_one_has_a_name_and_an_id()
    {
        var list = Microphones.List(); // none on a machine with no sound card: an empty list, not an error

        Assert.All(list, m =>
        {
            Assert.False(string.IsNullOrWhiteSpace(m.Id));
            Assert.False(string.IsNullOrWhiteSpace(m.Name));
        });
        Assert.Equal(list.Count, list.Select(m => m.Id).Distinct().Count());
        Assert.True(list.Count(m => m.IsDefault) <= 1);
        if (list.Count > 0 && list.Any(m => m.IsDefault))
            Assert.True(list[0].IsDefault, "the one Windows uses is first");
    }

    [Fact]
    public void A_device_that_is_not_there_is_a_failure_that_says_so_and_not_a_crash()
    {
        var failure = Assert.Throws<VoiceOverException>(() => Microphones.Open("{0.0.1.00000000}.{no-such-device}"));

        Assert.Equal(VoiceOverFailure.SoundFailed, failure.Reason);
    }

    /// <summary>
    /// The real microphone, for a person who wants to see it work on their computer: set <c>PHOTOLIKER_TEST_MICROPHONE=1</c>. It is not run otherwise, because it records the room for a third of a second
    /// (and a microphone light comes on).
    /// </summary>
    [Fact]
    public async Task The_real_microphone_gives_sound_at_its_own_rate_and_stops_when_it_is_told_to()
    {
        if (Environment.GetEnvironmentVariable("PHOTOLIKER_TEST_MICROPHONE") != "1" || Microphones.List().Count == 0)
            return;

        using var folder = new TempFolder();
        using var microphone = Microphones.Open(null);
        using var recording = new VoiceRecording(folder.File("take.wav"), microphone.SampleRate);
        var pieces = 0;
        microphone.Samples += (samples, count) =>
        {
            recording.Add(samples.AsSpan(0, count));
            pieces++;
        };

        recording.Begin(0);
        microphone.Start();
        await Task.Delay(400);
        microphone.Stop();
        var atStop = recording.Seconds;
        await Task.Delay(200);

        Assert.True(pieces > 0);
        Assert.InRange(atStop, 0.2, 0.6);
        Assert.Equal(atStop, recording.Seconds); // nothing came after Stop
    }
}
