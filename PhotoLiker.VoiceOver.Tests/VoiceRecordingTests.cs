namespace PhotoLiker.VoiceOver.Tests;

/// <summary>
/// A voice that is recorded while a video plays: every piece between Record and Pause (or Stop) is a file of its own, named by the places of the video it was said at, and made an MP3 in the end. Nothing here
/// needs a microphone (the sound is given to the recording by the test); the MP3 tests need ffmpeg and do nothing where it is not there.
/// </summary>
public class VoiceRecordingTests
{
    private const int Rate = 16000;

    /// <summary>A tone of <paramref name="seconds"/> (as the samples a microphone gives).</summary>
    private static short[] Tone(double hertz, double seconds, double amplitude = 0.4) =>
        [.. Enumerable.Range(0, (int)(Rate * seconds)).Select(i => (short)(amplitude * short.MaxValue * Math.Sin(2 * Math.PI * hertz * i / Rate)))];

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

    private static string Names(IEnumerable<RecordedPart> parts) => string.Join(" | ", parts.Select(p => Path.GetFileName(p.Path)));

    // ── Where the sound goes ────────────────────────────────────────────────

    [Fact]
    public void A_piece_is_a_file_named_by_the_places_of_the_video_it_begins_and_ends_at_and_holds_what_was_added()
    {
        using var folder = new TempFolder();
        using var recording = new VoiceRecording(folder.File("recordings"), Rate);

        var began = recording.Begin(42.0);
        recording.Add(Tone(440, 1.5));
        var part = recording.EndPart();

        Assert.True(began.Continued);
        Assert.NotNull(part);
        Assert.Equal("00-00-42.000 - 00-00-43.500.wav", Path.GetFileName(part.Path));
        Assert.Equal(42.0, part.Start, 3);
        Assert.Equal(43.5, part.End, 3);
        var kept = WavFile.Read(part.Path);
        Assert.Equal(1.5, kept.Seconds, 3);
        Assert.Equal(Rate, kept.SampleRate);
        Assert.InRange(Crossings(kept.Samples, 0.1, 1.4) / 1.3, 850, 910); // 440 Hz: the sound is as it was said, with no silence before it
        Assert.Equal(1.5, recording.Seconds, 3);
    }

    [Fact]
    public void A_pause_ends_a_piece_and_the_next_begins_at_the_place_the_video_is_moved_to()
    {
        using var folder = new TempFolder();
        using var recording = new VoiceRecording(folder.File("recordings"), Rate);
        recording.Begin(0);
        recording.Add(Tone(440, 1.0));
        recording.EndPart();

        var began = recording.Begin(120.25); // jumped to two minutes
        recording.Add(Tone(880, 0.5));
        recording.EndPart();

        Assert.True(began.Continued, "nothing was recorded there before");
        Assert.Equal("00-00-00.000 - 00-00-01.000.wav | 00-02-00.250 - 00-02-00.750.wav", Names(recording.Parts));
        Assert.Equal(1.5, recording.Seconds, 3); // the time between is not recorded: no silence is made
    }

    [Fact]
    public void A_piece_that_begins_before_the_end_of_an_earlier_one_says_how_much_of_it_it_goes_over_and_the_earlier_one_stays()
    {
        using var folder = new TempFolder();
        using var recording = new VoiceRecording(folder.File("recordings"), Rate);
        recording.Begin(0);
        recording.Add(Tone(440, 3.0));
        recording.EndPart();

        var began = recording.Begin(1.0); // a bad sentence: back to second one

        Assert.Equal(2.0, began.CoveredSeconds, 3);
        Assert.False(began.Continued);
        recording.Add(Tone(880, 1.5));
        recording.EndPart();
        Assert.Equal("00-00-00.000 - 00-00-03.000.wav | 00-00-01.000 - 00-00-02.500.wav", Names(recording.Parts));
        Assert.True(File.Exists(recording.Parts[0].Path), "the earlier piece is not thrown away");
    }

    [Fact]
    public void A_piece_that_begins_where_the_last_one_ended_goes_over_nothing()
    {
        using var folder = new TempFolder();
        using var recording = new VoiceRecording(folder.File("recordings"), Rate);
        recording.Begin(0);
        recording.Add(Tone(440, 1.0));

        var began = recording.Begin(1.0); // paused at one second, goes on from there (the open piece is ended by the next)

        Assert.True(began.Continued);
        Assert.Single(recording.Parts);
    }

    [Fact]
    public void The_places_are_kept_exactly_so_that_small_differences_do_not_add_up_over_many_pauses()
    {
        using var folder = new TempFolder();
        using var recording = new VoiceRecording(folder.File("recordings"), Rate);
        recording.Begin(10.0);
        recording.Add(Tone(440, 1.0));
        recording.EndPart();
        recording.Begin(11.9); // the video stopped a tenth of a second after the sound did
        recording.Add(Tone(440, 1.0));
        recording.EndPart();

        Assert.Equal("00-00-10.000 - 00-00-11.000.wav | 00-00-11.900 - 00-00-12.900.wav", Names(recording.Parts));
    }

    [Fact]
    public void A_place_far_into_the_video_costs_nothing_and_a_negative_place_is_the_beginning()
    {
        using var folder = new TempFolder();
        using var recording = new VoiceRecording(folder.File("recordings"), 8000);

        Assert.True(recording.Begin(-5).Continued);
        recording.Add(new short[8000]);
        recording.EndPart();
        recording.Begin(7200); // two hours in
        recording.Add(new short[8000]);
        var part = recording.EndPart();

        Assert.Equal("02-00-00.000 - 02-00-01.000.wav", Path.GetFileName(part!.Path));
        Assert.True(new FileInfo(part.Path).Length < 17000, "a second of sound, not two hours of silence");
        Assert.Equal(2.0, recording.Seconds, 3);
    }

    [Fact]
    public void A_click_of_the_button_is_not_a_recording()
    {
        using var folder = new TempFolder();
        using var recording = new VoiceRecording(folder.File("recordings"), Rate);
        recording.Begin(3.0);
        recording.Add(Tone(440, 0.02)); // a fiftieth of a second

        Assert.Null(recording.EndPart());
        Assert.Empty(recording.Parts);
        Assert.Equal(0, recording.Seconds);
        Assert.Empty(Directory.EnumerateFiles(folder.File("recordings")));
    }

    [Fact]
    public void Sound_that_comes_while_no_piece_is_open_is_not_wanted()
    {
        using var folder = new TempFolder();
        using var recording = new VoiceRecording(folder.File("recordings"), Rate);
        recording.Add(Tone(440, 1.0)); // before Begin
        recording.Begin(0);
        recording.Add(Tone(440, 1.0));
        recording.EndPart();

        recording.Add(Tone(440, 1.0)); // a slow device after Pause

        Assert.Equal(1.0, recording.Seconds, 3);
        Assert.Equal(1.0, WavFile.Read(recording.Parts[0].Path).Seconds, 3);
    }

    // ── The level ───────────────────────────────────────────────────────────

    [Fact]
    public void The_peak_is_the_loudest_sample_of_everything_and_the_level_is_the_loudest_since_it_was_asked()
    {
        using var folder = new TempFolder();
        using var recording = new VoiceRecording(folder.File("recordings"), Rate);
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
        using var recording = new VoiceRecording(folder.File("recordings"), Rate);
        recording.Begin(0);
        recording.Add(new short[Rate]);

        Assert.Equal(0, recording.Peak);
        Assert.Equal(1.0, recording.Seconds, 3);
    }

    // ── The MP3s ────────────────────────────────────────────────────────────

    [Fact]
    public async Task Every_piece_becomes_an_MP3_of_its_length_and_pitch_and_its_WAV_is_gone()
    {
        if (RealFfmpeg.Path is null)
            return;

        using var folder = new TempFolder();
        var recording = new VoiceRecording(folder.File("recordings"), Rate);
        recording.Begin(0);
        recording.Add(Tone(440, 1.5));
        recording.Begin(10.0);
        recording.Add(Tone(880, 1.0));

        var parts = await recording.FinishAsync(RealFfmpeg.Path, CancellationToken.None);

        Assert.Equal("00-00-00.000 - 00-00-01.500.mp3 | 00-00-10.000 - 00-00-11.000.mp3", Names(parts));
        Assert.Empty(Directory.EnumerateFiles(folder.File("recordings"), "*.wav"));
        var first = Mp3Files.Read(parts[0].Path, RealFfmpeg.Path);
        var second = Mp3Files.Read(parts[1].Path, RealFfmpeg.Path);
        Assert.InRange(first.Seconds, 1.4, 1.7);
        Assert.InRange(second.Seconds, 0.9, 1.2);
        Assert.InRange(Crossings(first.Samples, 0.2, 1.3, first.SampleRate) / 1.1, 850, 910); // 440 Hz: two crossings of zero in a cycle
        Assert.InRange(Crossings(second.Samples, 0.2, 0.9, second.SampleRate) / 0.7, 1700, 1820); // 880 Hz
        Assert.Equal(parts.Select(p => p.Path), recording.Parts.Select(p => p.Path));
    }

    [Fact]
    public async Task A_microphone_that_works_at_a_rate_an_MP3_cannot_have_still_gives_an_MP3()
    {
        if (RealFfmpeg.Path is null)
            return;

        using var folder = new TempFolder();
        var recording = new VoiceRecording(folder.File("recordings"), 96000); // an audio interface
        recording.Begin(0);
        recording.Add([.. Enumerable.Range(0, 96000).Select(i => (short)(0.4 * short.MaxValue * Math.Sin(2 * Math.PI * 440 * i / 96000.0)))]);

        var parts = await recording.FinishAsync(RealFfmpeg.Path, CancellationToken.None);

        var back = Mp3Files.Read(parts.Single().Path, RealFfmpeg.Path);
        Assert.InRange(back.Seconds, 0.95, 1.1);
        Assert.InRange(Crossings(back.Samples, 0.1, 0.9, back.SampleRate) / 0.8, 850, 910); // 440 Hz again: the rate was changed, the pitch was not
    }

    [Fact]
    public async Task Nothing_recorded_is_told_and_leaves_no_file()
    {
        using var folder = new TempFolder();
        var recording = new VoiceRecording(folder.File("recordings"), Rate);
        recording.Begin(0);

        var failure = await Assert.ThrowsAsync<VoiceOverException>(() => recording.FinishAsync(RealFfmpeg.Path, CancellationToken.None));

        Assert.Equal(VoiceOverFailure.SoundFailed, failure.Reason);
        Assert.Empty(Directory.EnumerateFiles(folder.File("recordings")));
    }

    [Fact]
    public async Task When_an_MP3_cannot_be_made_the_piece_stays_the_WAV_it_is()
    {
        using var folder = new TempFolder();
        var recording = new VoiceRecording(folder.File("recordings"), Rate);
        recording.Begin(2.0);
        recording.Add(Tone(440, 1.0));

        var parts = await recording.FinishAsync(StandIn(folder, "echo no encoder 1>&2\r\nexit /b 1"), CancellationToken.None);

        var part = Assert.Single(parts);
        Assert.Equal("00-00-02.000 - 00-00-03.000.wav", Path.GetFileName(part.Path));
        Assert.True(File.Exists(part.Path), "the voice is not lost");
        Assert.Equal(1.0, WavFile.Read(part.Path).Seconds, 3); // a whole WAV that anything can open
        Assert.Empty(Directory.EnumerateFiles(folder.File("recordings"), "*.mp3"));
    }

    [Fact]
    public async Task Sound_that_comes_after_the_end_is_not_added()
    {
        using var folder = new TempFolder();
        var recording = new VoiceRecording(folder.File("recordings"), Rate);
        recording.Begin(0);
        recording.Add(Tone(440, 1.0));
        var parts = await recording.FinishAsync(StandIn(folder, "exit /b 1"), CancellationToken.None);

        recording.Add(Tone(440, 1.0)); // a slow device

        Assert.Equal(1.0, WavFile.Read(parts.Single().Path).Seconds, 3);
        Assert.Throws<ObjectDisposedException>(() => recording.Begin(0));
    }

    [Fact]
    public void A_recording_that_is_let_go_of_keeps_the_pieces_it_has_and_the_open_one()
    {
        using var folder = new TempFolder();
        var recording = new VoiceRecording(folder.File("recordings"), Rate);
        recording.Begin(0);
        recording.Add(Tone(440, 1.0));
        recording.EndPart();
        recording.Begin(5.0);
        recording.Add(Tone(440, 0.5)); // the window was closed in the middle of it

        recording.Dispose();

        Assert.Equal(["00-00-00.000 - 00-00-01.000.wav", "00-00-05.000 - 00-00-05.500.wav"], RecordingFiles.List(folder.File("recordings")).Select(p => Path.GetFileName(p.Path)));
        Assert.Empty(Directory.EnumerateFiles(folder.File("recordings"), "*.part.wav"));
    }

    [Fact]
    public void A_folder_that_cannot_be_written_is_told_once_and_nothing_is_counted_as_recorded()
    {
        using var folder = new TempFolder();
        File.WriteAllText(folder.File("recordings"), "a file where the folder should be");
        using var recording = new VoiceRecording(folder.File("recordings"), Rate);

        recording.Begin(0);
        recording.Add(Tone(440, 1.0));

        Assert.False(string.IsNullOrWhiteSpace(recording.Problem));
        Assert.Equal(0, recording.Seconds);
        Assert.Empty(recording.Parts);
    }

    [Fact]
    public void A_rate_that_is_not_one_of_a_sound_is_refused()
    {
        using var folder = new TempFolder();
        Assert.Throws<ArgumentOutOfRangeException>(() => new VoiceRecording(folder.File("recordings"), 100));
    }

    [Fact]
    public async Task Sound_that_arrives_from_the_thread_of_a_device_while_the_window_reads_the_level_is_all_kept()
    {
        using var folder = new TempFolder();
        using var recording = new VoiceRecording(folder.File("recordings"), Rate);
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

    // ── The settings ────────────────────────────────────────────────────────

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
        using var recording = new VoiceRecording(folder.File("recordings"), microphone.SampleRate);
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
