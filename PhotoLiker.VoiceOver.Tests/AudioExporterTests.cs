namespace PhotoLiker.VoiceOver.Tests;

public class AudioExporterTests
{
    private static string Tone(TempFolder folder, string name, double hertz, double seconds, float amplitude = 0.3f, int rate = 16000)
    {
        var path = folder.File(name);
        WavFile.Write(path, [.. Enumerable.Range(0, (int)(rate * seconds)).Select(i => amplitude * (float)Math.Sin(2 * Math.PI * hertz * i / rate))], rate);
        return path;
    }

    [Fact]
    public async Task The_sound_of_the_video_is_saved_as_wav_mp3_or_flac_and_is_as_long_as_the_video()
    {
        if (RealFfmpeg.Path is null)
            return;

        using var folder = new TempFolder();
        var finished = RealFfmpeg.MakeVideo(folder.Path, "finished.mp4", 3, Tone(folder, "voice.wav", 300, 3, rate: 48000), "libx264")!; // 48 kHz, as FilmCraft writes it
        var exporter = new AudioExporter(RealFfmpeg.Path);

        await exporter.ExportAsync(finished, folder.File("out.wav"), CancellationToken.None);
        await exporter.ExportAsync(finished, folder.File("out.mp3"), CancellationToken.None);
        await exporter.ExportAsync(finished, folder.File("OUT.FLAC"), CancellationToken.None);

        Assert.InRange(WavFile.Read(folder.File("out.wav")).Seconds, 2.9, 3.2);
        Assert.Matches(@"Audio: mp3", RealFfmpeg.Describe(folder.File("out.mp3")));
        Assert.Matches(@"Duration: 00:00:0[23]\.", RealFfmpeg.Describe(folder.File("out.mp3")));
        Assert.Matches(@"Audio: flac", RealFfmpeg.Describe(folder.File("OUT.FLAC")));
        Assert.Matches(@"Duration: 00:00:0[23]\.", RealFfmpeg.Describe(folder.File("OUT.FLAC")));
        Assert.True(new FileInfo(folder.File("out.mp3")).Length < new FileInfo(folder.File("out.wav")).Length / 3); // the one that is small
        Assert.Empty(Directory.EnumerateFiles(folder.Path, "*.part")); // nothing is left over
    }

    [Fact]
    public async Task The_first_track_is_the_one_that_is_saved_not_the_original_that_comes_after_it()
    {
        if (RealFfmpeg.Path is null)
            return;

        using var folder = new TempFolder();
        // The voice is quiet and the original loud: told apart by how loud the saved sound is
        var finished = RealFfmpeg.MakeVideo(folder.Path, "finished.mp4", 3, Tone(folder, "voice.wav", 300, 3, amplitude: 0.05f), "libx264")!;
        await new SecondAudioTrack(RealFfmpeg.Path).AddAsync(finished, Tone(folder, "orig.wav", 440, 3, amplitude: 0.6f), "en", "uk", CancellationToken.None);

        await new AudioExporter(RealFfmpeg.Path).ExportAsync(finished, folder.File("out.wav"), CancellationToken.None);

        Assert.InRange(WavFile.Read(folder.File("out.wav")).Samples.Max(Math.Abs), 0.03, 0.09);
    }

    [Fact]
    public async Task What_can_not_be_saved_is_said_and_nothing_is_left_behind()
    {
        if (RealFfmpeg.Path is null)
            return;

        using var folder = new TempFolder();
        var finished = RealFfmpeg.MakeVideo(folder.Path, "finished.mp4", 2, Tone(folder, "voice.wav", 300, 2), "libx264")!;
        var silent = RealFfmpeg.MakeVideo(folder.Path, "silent.mp4", 2)!;
        var exporter = new AudioExporter(RealFfmpeg.Path);

        var wrongKind = await Assert.ThrowsAsync<VoiceOverException>(() => exporter.ExportAsync(finished, folder.File("out.m4a"), CancellationToken.None));
        Assert.Equal(VoiceOverFailure.SoundFailed, wrongKind.Reason);
        Assert.Contains(".wav", wrongKind.Message);

        var gone = await Assert.ThrowsAsync<VoiceOverException>(() => exporter.ExportAsync(folder.File("nothing.mp4"), folder.File("out.wav"), CancellationToken.None));
        Assert.Equal(VoiceOverFailure.NotReady, gone.Reason);

        var noSound = await Assert.ThrowsAsync<VoiceOverException>(() => exporter.ExportAsync(silent, folder.File("out.wav"), CancellationToken.None));
        Assert.Equal(VoiceOverFailure.NoSound, noSound.Reason);

        Assert.False(File.Exists(folder.File("out.wav")));
        Assert.False(File.Exists(folder.File("out.m4a")));
        Assert.Empty(Directory.EnumerateFiles(folder.Path, "*.part"));
    }

    [Fact]
    public async Task A_file_that_another_program_has_open_is_said_and_is_not_overwritten()
    {
        if (RealFfmpeg.Path is null)
            return;

        using var folder = new TempFolder();
        var finished = RealFfmpeg.MakeVideo(folder.Path, "finished.mp4", 2, Tone(folder, "voice.wav", 300, 2), "libx264")!;
        File.WriteAllText(folder.File("out.wav"), "an old one");
        using var open = new FileStream(folder.File("out.wav"), FileMode.Open, FileAccess.Read, FileShare.Read); // a player has it

        var failure = await Assert.ThrowsAsync<VoiceOverException>(() => new AudioExporter(RealFfmpeg.Path).ExportAsync(finished, folder.File("out.wav"), CancellationToken.None));

        Assert.Equal(VoiceOverFailure.FileInUse, failure.Reason);
        Assert.Contains("out.wav", failure.Message);
        open.Close();
        Assert.Equal("an old one", File.ReadAllText(folder.File("out.wav")));
        Assert.Empty(Directory.EnumerateFiles(folder.Path, "*.part"));
    }

    [Fact]
    public async Task The_work_saves_the_audio_of_the_finished_video_under_the_name_of_the_video_and_the_language_and_only_when_the_video_is_made()
    {
        if (RealFfmpeg.Path is null)
            return;

        using var folder = new TempFolder();
        var video = RealFfmpeg.MakeVideo(folder.Path, "Birthday.mp4", 3, Tone(folder, "sound.wav", 440, 3), "libx264")!;
        var work = new VoiceOverWork(folder.File("work"), video, RealFfmpeg.Path);

        Assert.Equal("Birthday.uk.wav", work.AudioFileName("uk"));
        Assert.Equal("Birthday.en.mp3", work.AudioFileName("EN", ".mp3"));
        Assert.Equal("Birthday.und.wav", work.AudioFileName(""));

        var notYet = await Assert.ThrowsAsync<VoiceOverException>(() => work.ExportAudioAsync(folder.File("out.wav"), CancellationToken.None));
        Assert.Equal(VoiceOverFailure.NotReady, notYet.Reason);

        Directory.CreateDirectory(work.Folder);
        File.Copy(RealFfmpeg.MakeVideo(folder.Path, "finished.mp4", 3, Tone(folder, "voice.wav", 300, 3), "libx264")!, work.OutputPath);
        await work.ExportAudioAsync(folder.File("out.wav"), CancellationToken.None);

        Assert.InRange(WavFile.Read(folder.File("out.wav")).Seconds, 2.9, 3.2);
    }
}
