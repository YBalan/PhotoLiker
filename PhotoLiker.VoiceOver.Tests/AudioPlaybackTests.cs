namespace PhotoLiker.VoiceOver.Tests;

/// <summary>
/// Listening to a sound file. A build machine has no speakers (and a Windows Server may have no Media Foundation), so what is checked everywhere is that a sound that cannot be played is a
/// <see cref="VoiceOverException"/> and never a crash; playing for real is for a person who sets <c>PHOTOLIKER_TEST_SPEAKERS=1</c> (the sound it plays is silence: nothing is heard).
/// </summary>
public class AudioPlaybackTests
{
    [Fact]
    public void A_file_that_is_not_there_cannot_be_opened_for_listening_and_it_is_said_not_thrown_at_the_window()
    {
        using var folder = new TempFolder();

        var failure = Assert.Throws<VoiceOverException>(() => AudioPlayer.Open(folder.File("nothing.mp3")));

        Assert.Equal(VoiceOverFailure.SoundFailed, failure.Reason);
    }

    [Fact]
    public void A_file_that_is_not_a_sound_cannot_be_opened_for_listening()
    {
        using var folder = new TempFolder();
        var path = folder.File("words.mp3");
        File.WriteAllText(path, "This is not a sound, only words.");

        var failure = Assert.Throws<VoiceOverException>(() => AudioPlayer.Open(path));

        Assert.Equal(VoiceOverFailure.SoundFailed, failure.Reason);
    }

    // Digital silence as an MP3 (the sound of the real-speakers tests: it makes no noise), or a tone so faint (-46 dB by default) that it cannot be heard but can be measured
    private static async Task<string> SilentMp3(TempFolder folder, double seconds = 1.0, double amplitude = 0)
    {
        var wav = folder.File("silence.wav");
        using (var recording = new VoiceRecording(wav, 16000))
        {
            recording.Begin(0);
            recording.Add([.. Enumerable.Range(0, (int)(16000 * seconds)).Select(i => (short)(amplitude * short.MaxValue * Math.Sin(2 * Math.PI * 440 * i / 16000)))]);
            await recording.FinishAsync(folder.File("silence.mp3"), RealFfmpeg.Path, CancellationToken.None);
        }

        return folder.File("silence.mp3");
    }

    /// <summary>The real speakers, for a person who wants to see it work on their computer: set <c>PHOTOLIKER_TEST_SPEAKERS=1</c>. The sound is silence, but the sound card is opened for a second.</summary>
    [Fact]
    public async Task The_real_speakers_play_a_file_to_its_end_and_say_so_once()
    {
        if (Environment.GetEnvironmentVariable("PHOTOLIKER_TEST_SPEAKERS") != "1" || RealFfmpeg.Path is null)
            return;

        using var folder = new TempFolder();
        var mp3 = await SilentMp3(folder);
        using var playback = AudioPlayer.Open(mp3);
        var finished = new TaskCompletionSource<Exception?>();
        var times = 0;
        playback.Finished += reason =>
        {
            times++;
            finished.TrySetResult(reason);
        };

        Assert.InRange(playback.Length.TotalSeconds, 0.9, 1.3);
        playback.Play();
        var done = await Task.WhenAny(finished.Task, Task.Delay(10000));

        Assert.Same(finished.Task, done);
        Assert.Null(await finished.Task);
        Assert.InRange(playback.Position.TotalSeconds, 0.8, 1.3);
        await Task.Delay(300);
        Assert.Equal(1, times);
    }

    [Fact]
    public async Task The_real_speakers_tell_how_loud_what_they_play_is()
    {
        if (Environment.GetEnvironmentVariable("PHOTOLIKER_TEST_SPEAKERS") != "1" || RealFfmpeg.Path is null)
            return;

        using var folder = new TempFolder();
        var mp3 = await SilentMp3(folder, seconds: 1.5, amplitude: 0.005); // -46 dB: nothing is heard
        using var playback = AudioPlayer.Open(mp3);
        Assert.Equal(0, playback.TakeLevel()); // nothing has been played yet

        playback.Play();
        await Task.Delay(700);
        var level = playback.TakeLevel();

        Assert.InRange(level, 0.003, 0.009); // the amplitude that was put in, as the MP3 gives it back
        Assert.True(playback.TakeLevel() < level, "the level is of what was played since it was last asked");
    }

    [Fact]
    public async Task The_real_speakers_are_silent_after_Stop_and_do_not_say_it_is_over()
    {
        if (Environment.GetEnvironmentVariable("PHOTOLIKER_TEST_SPEAKERS") != "1" || RealFfmpeg.Path is null)
            return;

        using var folder = new TempFolder();
        var mp3 = await SilentMp3(folder, seconds: 5);
        using var playback = AudioPlayer.Open(mp3);
        var times = 0;
        playback.Finished += _ => times++;

        playback.Play();
        await Task.Delay(500);
        playback.Stop();
        var at = playback.Position;
        await Task.Delay(700);

        Assert.InRange(at.TotalSeconds, 0.2, 2.5);
        Assert.Equal(at, playback.Position); // it did not go on
        Assert.Equal(0, times);
    }
}
