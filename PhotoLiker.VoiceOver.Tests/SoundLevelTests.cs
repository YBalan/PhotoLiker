namespace PhotoLiker.VoiceOver.Tests;

/// <summary>
/// How loud the sound of a video is, asked for one reason: a screen recording made with the microphone off has a sound track that holds only silence, and the speech models write words for silence. The reading of
/// ffmpeg's words is tested on its own; the measuring is done by the real ffmpeg on short videos (those tests do nothing where it is not there).
/// </summary>
public class SoundLevelTests
{
    private static string Wav(TempFolder folder, string name, float amplitude, double seconds = 2, int rate = 16000)
    {
        var path = folder.File(name);
        WavFile.Write(path, [.. Enumerable.Range(0, (int)(rate * seconds)).Select(i => amplitude * (float)Math.Sin(2 * Math.PI * 440 * i / rate))], rate);
        return path;
    }

    // ── What ffmpeg says ────────────────────────────────────────────────────

    [Theory]
    [InlineData("[Parsed_volumedetect_0 @ 000001fbaa731a80] mean_volume: -52.7 dB", -52.7)]
    [InlineData("[Parsed_volumedetect_0 @ 000001fbaa731a80] mean_volume: -91.0 dB\n[Parsed_volumedetect_0 @ 000001fbaa731a80] max_volume: -80.1 dB", -91.0)]
    [InlineData("mean_volume: -20.5 dB", -20.5)]
    [InlineData("mean_volume: -0.0 dB", 0.0)]
    [InlineData("mean_volume: -inf dB", -100.0)] // exact silence
    [InlineData("mean_volume: -150.3 dB", -100.0)] // under what is told apart
    public void TheMeanLevel_IsRead_FromWhatVolumedetectWrites(string messages, double expected) =>
        Assert.Equal(expected, SoundLevel.ParseMean(messages)!.Value, 0.0001);

    [Theory]
    [InlineData("")]
    [InlineData("Stream map '0:a:0' matches no streams")]
    [InlineData("mean_volume: loud dB")]
    public void WhenNoLevelIsWritten_ThereIsNone(string messages) => Assert.Null(SoundLevel.ParseMean(messages));

    [Fact]
    public void ASoundTrackIsLookedAt_OnlyWhenItIsSoThinThatItCanHardlyHoldSound()
    {
        Assert.False(SoundLevel.IsThin(0)); // the file did not say how thin it is
        Assert.True(SoundLevel.IsThin(1_000)); // AAC that holds silence
        Assert.True(SoundLevel.IsThin(SoundLevel.ThinTrackBitsPerSecond));
        Assert.False(SoundLevel.IsThin(SoundLevel.ThinTrackBitsPerSecond + 1));
        Assert.False(SoundLevel.IsThin(128_000)); // a track with sound in it: nobody reads all of it to be sure
    }

    [Fact]
    public void TheLimitOfSilence_IsTheOneTheVideoSearchUses()
    {
        // A video is silent in both or in neither: this is the mean level (dB) of SpeechIndexingJob.SilenceDb
        Assert.Equal(-50, SoundLevel.SilenceDb);
    }

    // ── Measured by ffmpeg ──────────────────────────────────────────────────

    [Fact]
    public async Task ATrackOfSilence_IsBelowTheLimit_ASoundIsAbove_AndAVideoWithNoTrackHasNoLevel()
    {
        if (RealFfmpeg.Path is null)
            return;

        using var folder = new TempFolder();
        var silent = RealFfmpeg.MakeVideo(folder.Path, "silent.mp4", 2, Wav(folder, "zero.wav", 0f))!;
        var quiet = RealFfmpeg.MakeVideo(folder.Path, "quiet.mp4", 2, Wav(folder, "quiet.wav", 0.001f))!; // a hum of about -63 dB
        var talk = RealFfmpeg.MakeVideo(folder.Path, "talk.mp4", 2, Wav(folder, "talk.wav", 0.3f))!;
        var none = RealFfmpeg.MakeVideo(folder.Path, "none.mp4", 2)!;

        var silentDb = await SoundLevel.MeanDbAsync(silent, RealFfmpeg.Path, CancellationToken.None);
        var quietDb = await SoundLevel.MeanDbAsync(quiet, RealFfmpeg.Path, CancellationToken.None);
        var talkDb = await SoundLevel.MeanDbAsync(talk, RealFfmpeg.Path, CancellationToken.None);

        Assert.NotNull(silentDb);
        Assert.True(silentDb <= SoundLevel.SilenceDb, $"silence is {silentDb} dB");
        Assert.True(quietDb <= SoundLevel.SilenceDb, $"a hum is {quietDb} dB");
        Assert.True(talkDb > SoundLevel.SilenceDb, $"a sound is {talkDb} dB");
        Assert.InRange(talkDb!.Value, -25, -5);

        Assert.Null(await SoundLevel.MeanDbAsync(none, RealFfmpeg.Path, CancellationToken.None)); // there is no sound track to measure
    }

    [Fact]
    public async Task AVideoThatCannotBeRead_HasNoLevel_AndWithNoFfmpegTheWorkSaysSo()
    {
        if (RealFfmpeg.Path is null)
            return;

        using var folder = new TempFolder();
        var broken = folder.File("broken.mp4");
        await File.WriteAllTextAsync(broken, "this is not a video");

        Assert.Null(await SoundLevel.MeanDbAsync(broken, RealFfmpeg.Path, CancellationToken.None));
        Assert.Null(await SoundLevel.MeanDbAsync(folder.File("missing.mp4"), RealFfmpeg.Path, CancellationToken.None));

        var failure = await Assert.ThrowsAsync<VoiceOverException>(() => SoundLevel.MeanDbAsync(broken, folder.File("no-such-ffmpeg.exe"), CancellationToken.None));
        Assert.Equal(VoiceOverFailure.NoFfmpeg, failure.Reason);
    }
}
