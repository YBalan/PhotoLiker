using PhotoLiker.Video;
using PhotoLiker.VoiceOver;

namespace PhotoLikerUI.Tests;

/// <summary>
/// Recording a voice while the video plays in the Computer voice window: the microphone to use, Record / Pause / Stop that run the video and the recording together, and the MP3 of each piece in the recordings
/// folder (the Audio of the video is not touched). The microphone and the player are stand-ins (a build machine has no sound card, and a test must not record the room); the MP3 is made by the real ffmpeg, so
/// these tests do nothing where it is not there.
/// </summary>
public sealed partial class VoiceOverDialogTests
{
    private const int MicRate = 16000;

    /// <summary>What a microphone gives while someone talks: a tone.</summary>
    private static short[] Voice(double seconds, double hertz = 440, double amplitude = 0.4) =>
        [.. Enumerable.Range(0, (int)(MicRate * seconds)).Select(i => (short)(amplitude * short.MaxValue * Math.Sin(2 * Math.PI * hertz * i / MicRate)))];

    // Opens the window and starts a recording from the beginning of the video
    private static async Task<(StandInPreview Preview, StandInMicrophone Microphone)> Recording(VoiceOverDialog dialog, Doubles doubles)
    {
        await Opened(dialog);
        await dialog.RecordAsync();
        Assert.Equal(VoiceOverDialog.RecordState.Recording, dialog.Recording);
        return (doubles.Preview!, doubles.Opened[^1]);
    }

    private static string WorkFolderOf(VoiceOverDialog dialog) => dialog.FolderBox.Text;

    // The files of the recordings folder, by name (none while there is no folder yet)
    private static string[] RecordedFilesOf(VoiceOverDialog dialog)
    {
        var folder = Path.Combine(WorkFolderOf(dialog), RecordingFiles.FolderName);
        return Directory.Exists(folder) ? [.. Directory.EnumerateFiles(folder).Select(f => Path.GetFileName(f)).Order(StringComparer.Ordinal)] : [];
    }

    // ── The microphones ─────────────────────────────────────────────────────

    [Fact]
    public void TheMicrophones_AreListedWithTheDefaultFirst_AndAreReadAgainWhenTheListIsOpened()
    {
        var (environment, doubles) = Env();
        Ui.Run(() => Create(null, environment), async form =>
        {
            var dialog = (VoiceOverDialog)form;

            Assert.Equal(["Default: Microphone A (pretend)", "Microphone A (pretend)", "Microphone B (pretend)"], dialog.MicrophoneCombo.Items.Cast<object>().Select(i => i.ToString()));
            Assert.Equal(0, dialog.MicrophoneCombo.SelectedIndex);
            Assert.Equal("", dialog.PickedMicrophone);

            doubles.Microphones = [.. doubles.Microphones, new MicrophoneInfo("mic-c", "Headset (pretend)", false)]; // a headset is plugged in
            dialog.FillMicrophones(); // what opening the list does
            Assert.Equal(4, dialog.MicrophoneCombo.Items.Count);
            Assert.Equal(0, dialog.MicrophoneCombo.SelectedIndex);
            await Task.CompletedTask;
        }, seconds: 60);
    }

    [Fact]
    public void TheMicrophoneThatWasPicked_IsUsed_AndKeptForTheNextTime()
    {
        var video = Video();
        if (video is null)
            return;

        var (environment, doubles) = Env();
        using var _ = TestFfmpeg.Use();
        Ui.Run(() => Create(video, environment), async form =>
        {
            var dialog = (VoiceOverDialog)form;
            await Opened(dialog);

            dialog.MicrophoneCombo.SelectedIndex = 2; // Microphone B
            Assert.Equal("mic-b", dialog.PickedMicrophone);
            await dialog.RecordAsync();

            Assert.Equal(["mic-b"], doubles.OpenedIds);
            dialog.PauseRecording();
            await dialog.StopRecordingAsync(); // nothing was said: no file, and the choice stays
        }, seconds: 120);

        Assert.Equal("mic-b", VoiceOverSettings.Load(SettingsFile).Microphone);
    }

    [Fact]
    public void TheMicrophoneThatWasKept_IsFoundAgain_AndWhenItIsNotThereTheDefaultIsUsedAndTheChoiceIsNotLost()
    {
        var video = Video();
        if (video is null)
            return;

        var (environment, doubles) = Env();
        using var _ = TestFfmpeg.Use();
        Ui.Run(() => Create(video, environment, settings: new VoiceOverSettings { Engine = "tone", FilmCraftPath = FakeProgram(), Microphone = "mic-b" }), async form =>
        {
            var dialog = (VoiceOverDialog)form;
            await Opened(dialog);
            Assert.Equal(2, dialog.MicrophoneCombo.SelectedIndex);

            doubles.Microphones = [doubles.Microphones[0]]; // the second one is unplugged
            dialog.FillMicrophones();

            Assert.Equal(0, dialog.MicrophoneCombo.SelectedIndex); // the default is shown
            Assert.Equal("mic-b", dialog.PickedMicrophone); // and the choice is not forgotten
            await dialog.RecordAsync();
            Assert.Equal([null], doubles.OpenedIds); // the default is what records, not a device that is not there
            dialog.PauseRecording();
            await dialog.StopRecordingAsync();
        }, seconds: 120);

        Assert.Equal("mic-b", VoiceOverSettings.Load(SettingsFile).Microphone);
    }

    [Fact]
    public void WithNoMicrophone_RecordCannotBePressed_AndSaysWhy_UntilOneIsPluggedIn()
    {
        var video = Video();
        if (video is null)
            return;

        var (environment, doubles) = Env();
        doubles.Microphones = [];
        Ui.Run(() => Create(video, environment), async form =>
        {
            var dialog = (VoiceOverDialog)form;
            await Opened(dialog);

            Assert.Equal([VoiceOverStrings.MicrophoneNone], dialog.MicrophoneCombo.Items.Cast<object>().Select(i => i.ToString()));
            Assert.False(dialog.RecordButton.Enabled);
            Assert.True(dialog.MicrophoneCombo.Enabled, "the list can be opened to look again");
            await dialog.RecordAsync();
            Assert.Equal(VoiceOverStrings.StatusRecordNoMicrophone, dialog.StatusText);
            Assert.Empty(doubles.Opened);

            doubles.Microphones = [new MicrophoneInfo("mic-a", "Microphone A (pretend)", true)];
            dialog.FillMicrophones();
            Assert.True(dialog.RecordButton.Enabled);
        }, seconds: 120);
    }

    [Fact]
    public void WithoutAVideo_NothingCanBeRecorded()
    {
        var (environment, doubles) = Env();
        Ui.Run(() => Create(null, environment), async form =>
        {
            var dialog = (VoiceOverDialog)form;

            Assert.False(dialog.RecordButton.Enabled);
            Assert.False(dialog.RecordPauseButton.Enabled);
            Assert.False(dialog.RecordStopButton.Enabled);
            await dialog.RecordAsync();
            Assert.Empty(doubles.Opened);
        }, seconds: 60);
    }

    // ── Record, pause, stop ─────────────────────────────────────────────────

    [Fact]
    public void Record_PlaysTheVideoAndRecordsTheMicrophone_Pause_StopsBoth_AndStop_KeepsEachPieceAsAnMp3_WithoutTouchingTheAudio()
    {
        var video = Video();
        if (video is null || TestFfmpeg.Path is null)
            return;

        var (environment, doubles) = Env();
        using var _ = TestFfmpeg.Use();
        Ui.Run(() => Create(video, environment), async form =>
        {
            var dialog = (VoiceOverDialog)form;
            await Opened(dialog);
            Assert.True(dialog.RecordButton.Enabled);
            Assert.Equal(VoiceOverStrings.RecordStart, dialog.RecordButton.Text);
            Assert.False(dialog.RecordPauseButton.Enabled);
            Assert.False(dialog.RecordStopButton.Enabled);

            await dialog.RecordAsync();

            var preview = doubles.Preview!;
            var microphone = doubles.Opened.Single();
            Assert.Equal(VoiceOverDialog.RecordState.Recording, dialog.Recording);
            Assert.Equal([0L], preview.PlayedFrom); // the video plays from its beginning
            Assert.True(preview.IsPlaying);
            Assert.True(preview.Locked, "the player takes no clicks while it is run by the recording");
            Assert.True(microphone.Started);
            Assert.Equal([null], doubles.OpenedIds); // the microphone Windows uses
            Assert.Equal(string.Format(VoiceOverStrings.StatusRecordingFormat, "0:00"), dialog.StatusText);

            // The window is locked as it is while a step runs, and only the recording's own buttons work
            Assert.False(dialog.BrowseButton.Enabled);
            Assert.False(dialog.ListenButton.Enabled);
            Assert.False(dialog.DoAllButton.Enabled);
            Assert.False(dialog.AudioBrowseButton.Enabled);
            Assert.False(dialog.MicrophoneCombo.Enabled);
            Assert.False(dialog.RecordButton.Enabled);
            Assert.True(dialog.RecordPauseButton.Enabled);
            Assert.True(dialog.RecordStopButton.Enabled);
            Assert.False(dialog.StopButton.Enabled, "that Stop is for the steps");
            Assert.True(dialog.IsRunning);

            microphone.Push(Voice(1.0, 440));
            preview.TimeMs = 1000;
            dialog.PauseRecording();

            Assert.Equal(VoiceOverDialog.RecordState.Paused, dialog.Recording);
            Assert.Equal(1, preview.Pauses);
            Assert.False(preview.IsPlaying);
            Assert.False(preview.Locked, "while it is paused the video can be moved");
            Assert.False(microphone.Started);
            Assert.True(microphone.Disposed);
            Assert.Equal(VoiceOverStrings.RecordContinue, dialog.RecordButton.Text);
            Assert.True(dialog.RecordButton.Enabled);
            Assert.False(dialog.RecordPauseButton.Enabled);
            Assert.True(dialog.RecordStopButton.Enabled);
            Assert.Equal(string.Format(VoiceOverStrings.StatusRecordPausedFormat, "0:01"), dialog.StatusText);
            Assert.Equal(1.0, dialog.Take!.Seconds, 2);

            // Continue goes on from where the video is
            await dialog.RecordAsync();
            Assert.Equal([0L, 1000L], preview.PlayedFrom);
            Assert.Equal(2, doubles.Opened.Count);
            var second = doubles.Opened[1];
            Assert.True(second.Started);
            second.Push(Voice(1.0, 880));
            preview.TimeMs = 2000;

            await dialog.StopRecordingAsync();

            Assert.Equal(VoiceOverDialog.RecordState.Idle, dialog.Recording);
            Assert.Equal(2, preview.Pauses); // the video was stopped with it
            Assert.False(preview.Locked);
            Assert.True(second.Disposed);

            // Each piece is an MP3 of its own in the recordings folder, named by the places of the video it was said at (no WAV is left, and no whole recording is made)
            Assert.Equal(["00-00-00.000 - 00-00-01.000.mp3", "00-00-01.000 - 00-00-02.000.mp3"], RecordedFilesOf(dialog));
            Assert.Empty(Directory.EnumerateFiles(WorkFolderOf(dialog), "recording-*"));
            Assert.Equal(string.Format(VoiceOverStrings.StatusRecordedFormat, "0:02", "00-00-00.000 - 00-00-01.000, 00-00-01.000 - 00-00-02.000"), dialog.StatusText);
            var recordings = Path.Combine(WorkFolderOf(dialog), RecordingFiles.FolderName);
            var first = Mp3Files.Read(Path.Combine(recordings, "00-00-00.000 - 00-00-01.000.mp3"), TestFfmpeg.Path);
            var second2 = Mp3Files.Read(Path.Combine(recordings, "00-00-01.000 - 00-00-02.000.mp3"), TestFfmpeg.Path);
            Assert.InRange(first.Seconds, 0.9, 1.2);
            Assert.InRange(second2.Seconds, 0.9, 1.2);
            Assert.InRange(Crossings(first.Samples, 0.2, 0.9, first.SampleRate) / 0.7, 850, 910); // 440 Hz in the first second
            Assert.InRange(Crossings(second2.Samples, 0.2, 0.9, second2.SampleRate) / 0.7, 1700, 1820); // and 880 Hz in the second

            // The recording is not the Audio of the video: that is as it was (none), and the window is free again
            Assert.Equal(string.Empty, dialog.AudioBox.Text);
            Assert.Null(new VoiceOverWork(WorkFolderOf(dialog), video, null).AlternativeAudio);
            Assert.False(dialog.RecordPlayButton.Enabled, "there is no Audio to listen to");
            Assert.True(dialog.HearRecordingsButton.Enabled, "but there are recordings to turn into words");
            Assert.True(dialog.BrowseButton.Enabled);
            Assert.True(dialog.ListenButton.Enabled);
            Assert.True(dialog.RecordButton.Enabled);
            Assert.Equal(VoiceOverStrings.RecordStart, dialog.RecordButton.Text);
            Assert.False(dialog.RecordPauseButton.Enabled);
            Assert.False(dialog.RecordStopButton.Enabled);
            Assert.True(dialog.MicrophoneCombo.Enabled);
            Assert.Equal("0:00", dialog.RecordTimeLabel.Text);
        }, seconds: 120);
    }

    private static int Crossings(float[] samples, double fromSeconds, double toSeconds, int rate)
    {
        var part = samples.Skip((int)(fromSeconds * rate)).Take((int)((toSeconds - fromSeconds) * rate)).ToArray();
        return Enumerable.Range(1, part.Length - 1).Count(i => part[i - 1] < 0 != part[i] < 0);
    }

    [Fact]
    public void AVideoThatIsMovedWhilePaused_BeginsANewPieceAtThatPlace_AndOneMovedBackGoesOverTheEarlierPieces()
    {
        var video = Video();
        if (video is null || TestFfmpeg.Path is null)
            return;

        var (environment, doubles) = Env();
        using var _ = TestFfmpeg.Use();
        Ui.Run(() => Create(video, environment), async form =>
        {
            var dialog = (VoiceOverDialog)form;
            var (preview, microphone) = await Recording(dialog, doubles);
            microphone.Push(Voice(2.0));
            preview.TimeMs = 2000;
            dialog.PauseRecording();

            preview.TimeMs = 5000; // moved forward while paused
            await dialog.RecordAsync();
            Assert.Equal(2.0, dialog.Take!.Seconds, 2); // the three seconds in between are not recorded: there is no silence made for them
            Assert.Equal(string.Format(VoiceOverStrings.StatusRecordingFormat, "0:05"), dialog.StatusText);
            doubles.Opened[1].Push(Voice(1.0, 880));
            preview.TimeMs = 6000;
            dialog.PauseRecording();

            preview.TimeMs = 1000; // moved back to a sentence that was not good
            await dialog.RecordAsync();
            Assert.Equal(string.Format(VoiceOverStrings.StatusRecordingOverFormat, "0:01"), dialog.StatusText); // it goes over what was recorded after that place
            doubles.Opened[2].Push(Voice(1.0, 880));
            preview.TimeMs = 2000;

            await dialog.StopRecordingAsync();

            // Nothing is thrown away: the three pieces are files, each at the places it was said at (the later one covers the earlier where they meet)
            Assert.Equal(["00-00-00.000 - 00-00-02.000.mp3", "00-00-01.000 - 00-00-02.000.mp3", "00-00-05.000 - 00-00-06.000.mp3"], RecordedFilesOf(dialog));
            Assert.Equal(["00-00-00.000 - 00-00-02.000.mp3", "00-00-01.000 - 00-00-02.000.mp3", "00-00-05.000 - 00-00-06.000.mp3"], dialog.Work!.Recordings().Select(p => Path.GetFileName(p.Path)));
        }, seconds: 120);
    }

    [Fact]
    public void ADifferenceOfAFewTenthsOfASecondBetweenTheVideoAndTheSound_IsKeptSilentlyAndNotTold()
    {
        var video = Video();
        if (video is null)
            return;

        var (environment, doubles) = Env();
        using var _ = TestFfmpeg.Use();
        Ui.Run(() => Create(video, environment), async form =>
        {
            var dialog = (VoiceOverDialog)form;
            var (preview, microphone) = await Recording(dialog, doubles);
            microphone.Push(Voice(1.0));
            preview.TimeMs = 1100; // the video needed a moment more to stop
            dialog.PauseRecording();

            await dialog.RecordAsync();

            Assert.Equal(1.0, dialog.Take!.Seconds, 2); // what was said so far; the gap of a tenth of a second is not recorded
            Assert.Equal(string.Format(VoiceOverStrings.StatusRecordingFormat, "0:01"), dialog.StatusText);
            dialog.PauseRecording();
            await dialog.StopRecordingAsync();
        }, seconds: 120);
    }

    [Fact]
    public void ARecordingWithNothingInIt_LeavesNoFile_AndTheAudioIsAsItWas_AndAnotherCanBeBegun()
    {
        var video = Video();
        if (video is null)
            return;

        var (environment, doubles) = Env();
        using var _ = TestFfmpeg.Use();
        Ui.Run(() => Create(video, environment), async form =>
        {
            var dialog = (VoiceOverDialog)form;
            await Opened(dialog);
            await dialog.RecordAsync();
            var preview = doubles.Preview!;
            var microphone = doubles.Opened.Single();
            dialog.PauseRecording();
            await dialog.StopRecordingAsync(); // nothing was said: a first try is thrown away
            Assert.Empty(RecordedFilesOf(dialog));
            Assert.Equal(string.Empty, dialog.AudioBox.Text);
            Assert.Equal(VoiceOverStrings.StatusRecordNothing, dialog.StatusText);

            preview.TimeMs = 0;
            await dialog.RecordAsync();
            Assert.Equal(VoiceOverDialog.RecordState.Recording, dialog.Recording);
            Assert.NotSame(microphone, doubles.Opened[^1]);
            dialog.PauseRecording();
            await dialog.StopRecordingAsync();
        }, seconds: 120);
    }

    [Fact]
    public void AVideoThatWasWatchedToItsEnd_IsRecordedFromItsBeginning_ButARecordingPausedNearTheEndGoesOnFromThere()
    {
        var video = Video();
        if (video is null || TestFfmpeg.Path is null)
            return;

        var (environment, doubles) = Env();
        using var _ = TestFfmpeg.Use();
        Ui.Run(() => Create(video, environment), async form =>
        {
            var dialog = (VoiceOverDialog)form;
            var (preview, microphone) = await Recording(dialog, doubles);
            preview.LengthMs = 2000;
            microphone.Push(Voice(1.5));
            preview.TimeMs = 1900; // paused near the end
            dialog.PauseRecording();

            await dialog.RecordAsync();
            Assert.Equal([0L, 1900L], preview.PlayedFrom); // goes on from there
            doubles.Opened[1].Push(Voice(0.1));
            await dialog.StopRecordingAsync();

            // A new recording of a video that is at its end begins at the beginning
            preview.TimeMs = 1950;
            await dialog.RecordAsync();
            Assert.Equal(0L, preview.PlayedFrom[^1]);
            dialog.PauseRecording();
            await dialog.StopRecordingAsync();
        }, seconds: 120);
    }

    [Fact]
    public void AnotherRecordingOverTheSamePlaces_NeverTakesTheFileOfAnEarlierOne()
    {
        var video = Video();
        if (video is null)
            return;

        var (environment, doubles) = Env();
        using var _ = TestFfmpeg.Use();
        Ui.Run(() => Create(video, environment), async form =>
        {
            var dialog = (VoiceOverDialog)form;
            var (preview, microphone) = await Recording(dialog, doubles);
            microphone.Push(Voice(1.0));
            preview.TimeMs = 1000;
            await dialog.StopRecordingAsync();
            Assert.Equal(["00-00-00.000 - 00-00-01.000.mp3"], RecordedFilesOf(dialog));

            preview.TimeMs = 0;
            await dialog.RecordAsync();
            doubles.Opened[^1].Push(Voice(1.0, 880));
            preview.TimeMs = 1000;
            await dialog.StopRecordingAsync();

            Assert.Equal(["00-00-00.000 - 00-00-01.000 (2).mp3", "00-00-00.000 - 00-00-01.000.mp3"], RecordedFilesOf(dialog)); // the first recording is still there, and the second has its own file
            Assert.Equal(string.Empty, dialog.AudioBox.Text);
        }, seconds: 120);
    }

    [Fact]
    public void WhenTheVideoEnds_TheRecordingIsFinishedWithIt()
    {
        var video = Video();
        if (video is null)
            return;

        var (environment, doubles) = Env();
        using var _ = TestFfmpeg.Use();
        Ui.Run(() => Create(video, environment), async form =>
        {
            var dialog = (VoiceOverDialog)form;
            var (preview, microphone) = await Recording(dialog, doubles);
            microphone.Push(Voice(1.0));
            preview.TimeMs = 2000;

            preview.RaiseEnded();

            Assert.True(await Ui.Until(() => dialog.Recording == VoiceOverDialog.RecordState.Idle && RecordedFilesOf(dialog).Any(f => f.EndsWith(".mp3")), 30000), dialog.StatusText);
            Assert.Equal(["00-00-00.000 - 00-00-01.000.mp3"], RecordedFilesOf(dialog));
            Assert.True(microphone.Disposed);
            Assert.False(preview.Locked);
        }, seconds: 120);
    }

    [Fact]
    public void AVideoThatIsEndedWhileNothingIsRecorded_DoesNothing()
    {
        var video = Video();
        if (video is null)
            return;

        var (environment, doubles) = Env();
        using var _ = TestFfmpeg.Use();
        Ui.Run(() => Create(video, environment), async form =>
        {
            var dialog = (VoiceOverDialog)form;
            var (preview, _) = await Recording(dialog, doubles);
            dialog.PauseRecording();

            preview.RaiseEnded(); // the player says it ended: a paused recording waits for the person

            Assert.Equal(VoiceOverDialog.RecordState.Paused, dialog.Recording);
            await dialog.StopRecordingAsync();
        }, seconds: 120);
    }

    // ── What can go wrong ───────────────────────────────────────────────────

    [Fact]
    public void ARecordingThatIsSilent_IsKeptAndTheWarningSaysWhatToCheck()
    {
        var video = Video();
        if (video is null)
            return;

        var (environment, doubles) = Env();
        using var _ = TestFfmpeg.Use();
        Ui.Run(() => Create(video, environment), async form =>
        {
            var dialog = (VoiceOverDialog)form;
            var (_, microphone) = await Recording(dialog, doubles);
            microphone.Push(new short[MicRate]); // a microphone that is off gives zeros

            await dialog.StopRecordingAsync();

            Assert.Equal(["00-00-00.000 - 00-00-01.000.mp3"], RecordedFilesOf(dialog)); // kept all the same: the person decides
            Assert.Equal(string.Format(VoiceOverStrings.StatusRecordedSilentFormat, "0:01", "00-00-00.000 - 00-00-01.000"), dialog.StatusText);
        }, seconds: 120);
    }

    [Fact]
    public void AVeryQuietVoice_IsToldAsQuiet_ButANormalOneIsNot()
    {
        var video = Video();
        if (video is null)
            return;

        var (environment, doubles) = Env();
        using var _ = TestFfmpeg.Use();
        Ui.Run(() => Create(video, environment), async form =>
        {
            var dialog = (VoiceOverDialog)form;
            var (_, microphone) = await Recording(dialog, doubles);
            microphone.Push(Voice(1.0, amplitude: 0.01)); // -40 dB
            await dialog.StopRecordingAsync();
            Assert.Equal(string.Format(VoiceOverStrings.StatusRecordedQuietFormat, "0:01", "00-00-00.000 - 00-00-01.000"), dialog.StatusText);

            await dialog.RecordAsync();
            doubles.Opened[^1].Push(Voice(1.0, amplitude: 0.2)); // -14 dB
            await dialog.StopRecordingAsync();
            Assert.Equal(string.Format(VoiceOverStrings.StatusRecordedFormat, "0:01", "00-00-00.000 - 00-00-01.000 (2)"), dialog.StatusText); // the second take of the same place has a number
        }, seconds: 120);
    }

    [Fact]
    public void AMicrophoneThatCannotBeOpened_IsToldAndTheVideoIsNotPlayed()
    {
        var video = Video();
        if (video is null)
            return;

        var (environment, doubles) = Env();
        doubles.OpenFails = new VoiceOverException("Access is denied.", VoiceOverFailure.SoundFailed);
        Ui.Run(() => Create(video, environment), async form =>
        {
            var dialog = (VoiceOverDialog)form;
            await Opened(dialog);

            await dialog.RecordAsync();

            Assert.Equal(VoiceOverDialog.RecordState.Idle, dialog.Recording);
            Assert.Equal(string.Format(VoiceOverStrings.FailRecordMicrophoneFormat, "Access is denied."), dialog.StatusText);
            Assert.Empty(doubles.Preview!.PlayedFrom);
            Assert.True(dialog.RecordButton.Enabled, "it can be tried again");
            Assert.True(dialog.BrowseButton.Enabled);
            Assert.Empty(RecordedFilesOf(dialog));
        }, seconds: 120);
    }

    [Fact]
    public void WhenThereIsNoVideoPlayer_NothingIsRecorded_AndTheStatusSaysWhy()
    {
        var video = Video();
        if (video is null)
            return;

        var (environment, doubles) = Env(videoEngine: () => Task.FromResult(false));
        Ui.Run(() => Create(video, environment), async form =>
        {
            var dialog = (VoiceOverDialog)form;
            await Opened(dialog);

            await dialog.RecordAsync();

            Assert.Equal(VoiceOverStrings.StatusRecordNoPlayer, dialog.StatusText);
            Assert.Equal(VoiceOverDialog.RecordState.Idle, dialog.Recording);
            Assert.Empty(doubles.Opened);
            Assert.Null(doubles.Preview);
            Assert.True(dialog.RecordButton.Enabled);
        }, seconds: 120);
    }

    [Fact]
    public void AVideoThatDoesNotStart_IsToldAndNothingIsKept()
    {
        var video = Video();
        if (video is null)
            return;

        var (environment, doubles) = Env();
        doubles.PreviewPlaysAtOnce = false; // the player says nothing and does not play
        Ui.Run(() => Create(video, environment), async form =>
        {
            var dialog = (VoiceOverDialog)form;
            await Opened(dialog);
            dialog.PlayerStartWait = TimeSpan.FromMilliseconds(300); // (the test does not wait twenty seconds)

            var started = dialog.RecordAsync();
            Assert.Equal(VoiceOverDialog.RecordState.Starting, dialog.Recording);
            Assert.Equal(VoiceOverStrings.StatusRecordStarting, dialog.StatusText);
            Assert.False(dialog.RecordButton.Enabled);
            Assert.False(dialog.RecordStopButton.Enabled);
            await started;

            Assert.Equal(VoiceOverStrings.StatusRecordNotStarted, dialog.StatusText);
            Assert.Equal(VoiceOverDialog.RecordState.Idle, dialog.Recording);
            Assert.All(doubles.Opened, m => Assert.True(!m.Started && m.Disposed)); // the microphone that was opened is let go of
            Assert.Empty(RecordedFilesOf(dialog));
            Assert.True(dialog.RecordButton.Enabled);
        }, seconds: 120);
    }

    [Fact]
    public void AVideoThatCannotBePlayed_IsToldAtOnceWithTheReasonOfThePlayer_AndNothingIsKept()
    {
        var video = Video();
        if (video is null)
            return;

        var (environment, doubles) = Env();
        doubles.PreviewFailsWith = "The video cannot be played (pretend).";
        Ui.Run(() => Create(video, environment), async form =>
        {
            var dialog = (VoiceOverDialog)form;
            await Opened(dialog);

            var began = Environment.TickCount64;
            await dialog.RecordAsync(); // the wait for a video to move is twenty seconds: this does not wait for it

            Assert.True(Environment.TickCount64 - began < 10000, "the failure of the player ends the wait");
            Assert.Equal("The video cannot be played (pretend).", dialog.StatusText); // the player's own words stay
            Assert.Equal(VoiceOverDialog.RecordState.Idle, dialog.Recording);
            Assert.Equal(1, doubles.Preview!.Stops); // and the video is let go of, so that it does not start by itself later
            Assert.All(doubles.Opened, m => Assert.True(!m.Started && m.Disposed));
            Assert.True(dialog.RecordButton.Enabled);
        }, seconds: 120);
    }

    [Fact]
    public void AMicrophoneThatStopsByItself_PausesTheRecording_KeepsWhatWasRecorded_AndStopStillSavesIt()
    {
        var video = Video();
        if (video is null || TestFfmpeg.Path is null)
            return;

        var (environment, doubles) = Env();
        using var _ = TestFfmpeg.Use();
        Ui.Run(() => Create(video, environment), async form =>
        {
            var dialog = (VoiceOverDialog)form;
            var (preview, microphone) = await Recording(dialog, doubles);
            microphone.Push(Voice(1.0));
            preview.TimeMs = 1000;

            microphone.Fail("The device was unplugged."); // raised on the thread of the device

            Assert.True(await Ui.Until(() => dialog.Recording == VoiceOverDialog.RecordState.Paused, 5000));
            Assert.Equal(string.Format(VoiceOverStrings.StatusRecordLostFormat, "The device was unplugged."), dialog.StatusText);
            Assert.False(preview.IsPlaying);
            Assert.False(preview.Locked);
            Assert.True(dialog.RecordButton.Enabled);
            Assert.Equal(1.0, dialog.Take!.Seconds, 2);

            await dialog.StopRecordingAsync();
            var piece = Assert.Single(dialog.Work!.Recordings());
            Assert.InRange(Mp3Files.Read(piece.Path, TestFfmpeg.Path).Seconds, 0.9, 1.1);
        }, seconds: 120);
    }

    [Fact]
    public void WhenTheMp3CannotBeMade_ThePieceIsKeptAsAWav_AndTheStatusIsTheUsualOne()
    {
        var video = Video();
        if (video is null)
            return;

        var (environment, doubles) = Env();
        var broken = new VoiceOverEnvironment
        {
            ModelsFolder = environment.ModelsFolder,
            Ai = environment.Ai,
            Ffmpeg = FailingFfmpeg(),
            NewPreview = environment.NewPreview,
            ListMicrophones = environment.ListMicrophones,
            OpenMicrophone = environment.OpenMicrophone,
            NewFilmCraft = environment.NewFilmCraft,
            FindFilmCraft = environment.FindFilmCraft,
        };
        Ui.Run(() => Create(video, broken), async form =>
        {
            var dialog = (VoiceOverDialog)form;
            var (_, microphone) = await Recording(dialog, doubles);
            microphone.Push(Voice(1.0));

            await dialog.StopRecordingAsync();

            var piece = Assert.Single(dialog.Work!.Recordings());
            Assert.Equal(".wav", Path.GetExtension(piece.Path));
            Assert.Equal(1.0, WavFile.Read(piece.Path).Seconds, 2); // the voice is not lost, and a WAV is read as well
            Assert.Equal(string.Empty, dialog.AudioBox.Text);
            Assert.Equal(string.Format(VoiceOverStrings.StatusRecordedFormat, "0:01", "00-00-00.000 - 00-00-01.000"), dialog.StatusText);
            Assert.Equal(VoiceOverDialog.RecordState.Idle, dialog.Recording);
            Assert.True(dialog.BrowseButton.Enabled);
        }, seconds: 120);
    }

    private string FailingFfmpeg()
    {
        var path = _folder.File("ffmpeg-fails.cmd");
        File.WriteAllText(path, "@echo off\r\necho no encoder 1>&2\r\nexit /b 1\r\n");
        return path;
    }

    [Fact]
    public void Closing_WhileRecording_FinishesAndKeepsThePieces_BeforeTheWindowGoes()
    {
        var video = Video();
        if (video is null)
            return;

        var (environment, doubles) = Env();
        using var _ = TestFfmpeg.Use();
        string folder = "";
        Ui.Run(() => Create(video, environment), async form =>
        {
            var dialog = (VoiceOverDialog)form;
            var (_, microphone) = await Recording(dialog, doubles);
            microphone.Push(Voice(1.0));
            folder = WorkFolderOf(dialog);

            dialog.Close();

            Assert.False(dialog.IsDisposed, "the window waits for the recording to be saved");
            Assert.True(await Ui.Until(() => RecordedFilesOf(dialog) is [var only] && only.EndsWith(".mp3"), 30000), string.Join(", ", RecordedFilesOf(dialog))); // the piece is an MP3, whole (the WAV goes when the MP3 is made), before the window goes
            Assert.True(microphone.Disposed);
        }, seconds: 120);

        Assert.Equal(["00-00-00.000 - 00-00-01.000.mp3"], Directory.EnumerateFiles(Path.Combine(folder, RecordingFiles.FolderName)).Select(f => Path.GetFileName(f)));
        Assert.Null(new VoiceOverWork(folder, video, null).AlternativeAudio);
    }

    [Fact]
    public void AWindowThatIsDisposedInTheMiddleOfARecording_LetsGoOfTheMicrophone_AndKeepsWhatWasSaid()
    {
        var video = Video();
        if (video is null)
            return;

        var (environment, doubles) = Env();
        string folder = "";
        Ui.Run(() => Create(video, environment), async form =>
        {
            var dialog = (VoiceOverDialog)form;
            var (_, microphone) = await Recording(dialog, doubles);
            microphone.Push(Voice(0.5));
            folder = WorkFolderOf(dialog);

            dialog.Dispose(); // not closed by the person: gone (a crash of the program around it, a test that ends)

            Assert.True(microphone.Disposed);
            Assert.False(microphone.Started);
            Assert.Empty(Directory.EnumerateFiles(folder, "recording-*"));
            var kept = Directory.EnumerateFiles(Path.Combine(folder, RecordingFiles.FolderName)).Select(f => Path.GetFileName(f)).ToList();
            Assert.Equal(["00-00-00.000 - 00-00-00.500.wav"], kept); // what was said is a piece of its own, as it was when it stopped
            await Task.CompletedTask;
        }, seconds: 120);
    }

    // ── The video and the window while recording ────────────────────────────

    [Fact]
    public void ALineThatIsPickedWhileRecording_DoesNotMoveTheVideo_ButOneThatIsPickedWhilePausedDoes()
    {
        var video = SilentVideo("ten.mp4", seconds: 10);
        if (video is null)
            return;

        var (environment, doubles) = Env();
        using var _ = TestFfmpeg.Use();
        Ui.Run(() => Create(video, environment), async form =>
        {
            var dialog = await FiveLines((VoiceOverDialog)form);
            await dialog.RecordAsync();
            var preview = doubles.Preview!;
            var shown = preview.Shown.Count;

            dialog.PickRow(3);
            await Task.Delay(200);
            Assert.Equal(shown, preview.Shown.Count); // the video is run by the recording

            dialog.PauseRecording();
            dialog.PickRow(1);
            Assert.True(await Ui.Until(() => preview.Shown.Count > shown, 5000));
            Assert.Equal(2000L, preview.Shown[^1]); // while it is paused the video goes to the line: the voice is recorded from there
            preview.TimeMs = preview.Shown[^1]; // (the real player is at the place it was sent to; the stand-in is told)

            await dialog.RecordAsync();
            Assert.Equal(2000L, preview.PlayedFrom[^1]);
            dialog.PauseRecording();
            await dialog.StopRecordingAsync();
        }, seconds: 180);
    }

    [Fact]
    public void WhileRecording_TheStepsAndTheLinesAreLocked_AndThePlaceOfEverythingElseIsAsItWas()
    {
        var video = SilentVideo("ten.mp4", seconds: 10);
        if (video is null)
            return;

        var (environment, doubles) = Env();
        using var _ = TestFfmpeg.Use();
        Ui.Run(() => Create(video, environment), async form =>
        {
            var dialog = await FiveLines((VoiceOverDialog)form);
            Assert.True(dialog.VoiceButton.Enabled);

            await dialog.RecordAsync();

            Assert.True(dialog.ScriptGrid.ReadOnly);
            Assert.False(dialog.VoiceButton.Enabled);
            Assert.False(dialog.AiAllButton.Enabled);
            Assert.False(dialog.TranslateAllButton.Enabled);
            Assert.False(dialog.AddLineButton.Enabled);
            Assert.False(await dialog.ListenAsync()); // a step does not start over a recording
            Assert.Equal(VoiceOverDialog.RecordState.Recording, dialog.Recording);

            dialog.PauseRecording();
            await dialog.StopRecordingAsync();
            Assert.True(dialog.VoiceButton.Enabled);
            Assert.False(dialog.ScriptGrid.ReadOnly);
        }, seconds: 180);
    }

    [Fact]
    public void ARecordingSaysWhereItIsAndHowLoudTheVoiceIs_WhileItGoes()
    {
        var video = Video();
        if (video is null)
            return;

        var (environment, doubles) = Env();
        using var _ = TestFfmpeg.Use();
        Ui.Run(() => Create(video, environment), async form =>
        {
            var dialog = (VoiceOverDialog)form;
            var (_, microphone) = await Recording(dialog, doubles);
            Assert.Equal(0, dialog.RecordLevel.Fill);

            // The voice goes on coming until the bar has shown it: the bar falls back when the voice stops, and a slow machine may not look in the short time it stays up
            microphone.Push(Voice(1.2, amplitude: 0.5));
            var seen = false;
            var until = Environment.TickCount64 + 10000;
            while (!seen && Environment.TickCount64 < until)
            {
                microphone.Push(Voice(0.1, amplitude: 0.5));
                seen = dialog.RecordLevel.Fill > 0.5;
                await Task.Delay(30);
            }

            Assert.True(seen, "a voice at -6 dB fills most of the bar");
            Assert.True(dialog.Take!.Seconds >= 1.2);
            Assert.True(await Ui.Until(() => dialog.RecordTimeLabel.Text != "0:00", 5000));

            dialog.PauseRecording();
            Assert.Equal(0, dialog.RecordLevel.Fill); // nothing is heard while it is paused
            Assert.Equal(VideoTime.Format((long)Math.Round(dialog.Take!.Seconds * 1000)), dialog.RecordTimeLabel.Text); // and the time is how much was recorded
            await dialog.StopRecordingAsync();
        }, seconds: 120);
    }

    [Fact]
    public void TheRecordRow_IsInTheWindowUnderTheAudio_WithItsTips_AndItsButtonsFitAtTheSmallestWindow()
    {
        var (environment, _) = Env();
        Ui.Run(() => Create(null, environment), async form =>
        {
            var dialog = (VoiceOverDialog)form;
            dialog.ClientSize = new Size(Math.Min(dialog.MinimumSize.Width, dialog.ClientSize.Width), dialog.ClientSize.Height);
            dialog.PerformLayout();

            var row = dialog.MicrophoneCombo.Parent!;
            Assert.Same(row, dialog.RecordButton.Parent);
            Assert.Same(dialog.AudioBox.Parent, row.Parent); // the same table as the Audio, and under it
            Assert.True(row.Top >= dialog.AudioBox.Bottom);
            foreach (Control control in row.Controls)
                Assert.True(row.ClientRectangle.Contains(control.Bounds), $"{control.Name}{control.GetType().Name} is inside the row at the smallest window");
            Assert.Equal(VoiceOverStrings.RecordStart, dialog.RecordButton.Text);
            Assert.NotNull(dialog.RecordButton.Image);
            Assert.NotNull(dialog.RecordPauseButton.Image);
            Assert.NotNull(dialog.RecordStopButton.Image);
            Assert.Same(row, dialog.RecordPlayButton.Parent);
            Assert.Same(row, dialog.VideoVolumeBar.Parent);
            Assert.Same(row, dialog.VideoVolumeLabel.Parent);
            Assert.NotNull(dialog.RecordPlayButton.Image);
            Assert.Equal(VoiceOverStrings.RecordPlay, dialog.RecordPlayButton.Text);
            Assert.False(dialog.RecordPlayButton.Enabled, "there is nothing to listen to yet");
            Assert.True(dialog.RecordPlayButton.Left > dialog.RecordStopButton.Left, "Play is after Stop");
            await Task.CompletedTask;
        }, seconds: 60);
    }

    // ── Listening to the recording ──────────────────────────────────────────

    private string SomeSound(string name = "voice.mp3")
    {
        var path = _folder.File(name);
        File.WriteAllBytes(path, new byte[64]); // the stand-in speakers do not read it: it only has to be there
        return path;
    }

    [Fact]
    public void ThePlayButton_IsOffUntilThereIsAnAudio_ListensToIt_ShowsHowFarItIs_AndStopsWhenPressedAgain()
    {
        var video = Video();
        if (video is null)
            return;

        var voice = SomeSound();
        var (environment, doubles) = Env();
        Ui.Run(() => Create(video, environment), async form =>
        {
            var dialog = (VoiceOverDialog)form;
            await Opened(dialog);
            Assert.False(dialog.RecordPlayButton.Enabled);
            Assert.Equal(VoiceOverStrings.RecordPlay, dialog.RecordPlayButton.Text);

            dialog.AskAudioPath = (_, _, _) => voice;
            dialog.BrowseAudio();
            Assert.True(dialog.RecordPlayButton.Enabled);

            await dialog.PlayRecordingAsync();

            var listened = doubles.Listened.Single();
            Assert.Equal(voice, listened.File);
            Assert.True(listened.Playing);
            Assert.True(dialog.IsListening);
            Assert.Equal(VoiceOverStrings.RecordPlayStop, dialog.RecordPlayButton.Text);
            Assert.True(dialog.RecordPlayButton.Enabled, "it is pressed again to stop");
            Assert.Equal(string.Format(VoiceOverStrings.StatusListeningFormat, "voice.mp3", "0:02"), dialog.StatusText);

            listened.Position = TimeSpan.FromSeconds(1.2);
            Assert.True(await Ui.Until(() => dialog.RecordTimeLabel.Text == "0:01", 10000), "the label tells how far the sound has gone");

            await dialog.PlayRecordingAsync();

            Assert.False(dialog.IsListening);
            Assert.False(listened.Playing);
            Assert.Equal(1, listened.Stops);
            Assert.True(listened.Disposed);
            Assert.Equal(VoiceOverStrings.RecordPlay, dialog.RecordPlayButton.Text);
            Assert.True(dialog.RecordPlayButton.Enabled);
            Assert.Equal("0:00", dialog.RecordTimeLabel.Text);

            await dialog.PlayRecordingAsync(); // and it can be listened to again, from the beginning
            Assert.Equal(2, doubles.Listened.Count);
            Assert.True(doubles.Listened[1].Playing);
        }, seconds: 120);
    }

    [Fact]
    public void ASoundThatPlaysToItsEnd_BringsTheButtonBack_AndOneThatTheDeviceTookAwayIsSaid()
    {
        var video = Video();
        if (video is null)
            return;

        var voice = SomeSound();
        var (environment, doubles) = Env();
        Ui.Run(() => Create(video, environment), async form =>
        {
            var dialog = (VoiceOverDialog)form;
            await Opened(dialog);
            dialog.AskAudioPath = (_, _, _) => voice;
            dialog.BrowseAudio();

            await dialog.PlayRecordingAsync();
            doubles.Listened[0].End(); // over, by itself (a thread of the device says so)
            Assert.True(await Ui.Until(() => !dialog.IsListening, 10000));
            Assert.Equal(string.Format(VoiceOverStrings.StatusListenedFormat, "voice.mp3"), dialog.StatusText);
            Assert.Equal(VoiceOverStrings.RecordPlay, dialog.RecordPlayButton.Text);
            Assert.True(dialog.RecordPlayButton.Enabled);
            Assert.True(doubles.Listened[0].Disposed);

            await dialog.PlayRecordingAsync();
            doubles.Listened[1].End(new IOException("the headphones were unplugged (pretend)"));
            Assert.True(await Ui.Until(() => !dialog.IsListening, 10000));
            Assert.Equal(string.Format(VoiceOverStrings.FailListenFormat, "the headphones were unplugged (pretend)"), dialog.StatusText);
            Assert.True(dialog.RecordPlayButton.Enabled);
        }, seconds: 120);
    }

    [Fact]
    public void ASoundThatIsGone_OrCannotBeOpened_IsSaid_AndNothingPlays()
    {
        var video = Video();
        if (video is null)
            return;

        var voice = SomeSound();
        var (environment, doubles) = Env();
        Ui.Run(() => Create(video, environment), async form =>
        {
            var dialog = (VoiceOverDialog)form;
            await Opened(dialog);
            dialog.AskAudioPath = (_, _, _) => voice;
            dialog.BrowseAudio();

            doubles.ListenFails = new VoiceOverException("There are no speakers (pretend).", VoiceOverFailure.SoundFailed);
            await dialog.PlayRecordingAsync();
            Assert.Equal(string.Format(VoiceOverStrings.FailListenFormat, "There are no speakers (pretend)."), dialog.StatusText);
            Assert.False(dialog.IsListening);
            Assert.True(dialog.RecordPlayButton.Enabled, "it can be tried again");
            Assert.Empty(doubles.Listened);

            doubles.ListenFails = null;
            File.Delete(voice);
            await dialog.PlayRecordingAsync();
            Assert.Equal(string.Format(VoiceOverStrings.StatusListenNoFileFormat, voice), dialog.StatusText);
            Assert.Empty(doubles.Listened);
        }, seconds: 120);
    }

    [Fact]
    public void TheAudio_IsListenedToWithTheVideoPaused_AndStopsWhenAVoiceIsRecordedOrTheAudioChanges()
    {
        var video = Video();
        if (video is null || TestFfmpeg.Path is null)
            return;

        var voice = SomeSound("voice.mp3");
        var other = SomeSound("other.wav");
        var (environment, doubles) = Env();
        using var _ = TestFfmpeg.Use();
        Ui.Run(() => Create(video, environment), async form =>
        {
            var dialog = (VoiceOverDialog)form;
            await Opened(dialog);
            dialog.AskAudioPath = (_, _, _) => voice;
            dialog.BrowseAudio();
            await dialog.RecordAsync();
            var preview = doubles.Preview!;
            var microphone = doubles.Opened[^1];
            Assert.False(dialog.RecordPlayButton.Enabled, "nothing is listened to while the voice is recorded");
            microphone.Push(Voice(1.0));
            preview.TimeMs = 1000;
            dialog.PauseRecording();
            Assert.False(dialog.RecordPlayButton.Enabled, "nor while it is paused");
            await dialog.StopRecordingAsync();
            Assert.Equal(voice, dialog.AudioBox.Text); // the recording did not take the place of the Audio
            Assert.True(dialog.RecordPlayButton.Enabled);

            var pauses = preview.Pauses;
            preview.IsPlaying = true; // the video is playing when the person wants to listen: its sound would be heard over the voice
            await dialog.PlayRecordingAsync();
            Assert.Equal(voice, doubles.Listened.Single().File); // the Audio, not the recording
            Assert.Equal(pauses + 1, preview.Pauses);
            Assert.False(preview.IsPlaying);

            // A new recording ends the listening
            await dialog.RecordAsync();
            Assert.False(dialog.IsListening);
            Assert.True(doubles.Listened[0].Disposed);
            Assert.False(dialog.RecordPlayButton.Enabled);
            await dialog.StopRecordingAsync();
            Assert.True(dialog.RecordPlayButton.Enabled);

            // So does another sound that is made the Audio, and taking it away
            await dialog.PlayRecordingAsync();
            Assert.True(dialog.IsListening);
            dialog.AskAudioPath = (_, _, _) => other;
            dialog.BrowseAudio();
            Assert.False(dialog.IsListening);
            Assert.True(doubles.Listened[^1].Disposed);
            await dialog.PlayRecordingAsync();
            Assert.Equal(other, doubles.Listened[^1].File);
            dialog.ClearAudio();
            Assert.False(dialog.IsListening);
            Assert.False(dialog.RecordPlayButton.Enabled, "there is no Audio to listen to");
        }, seconds: 180);
    }

    [Fact]
    public void AWindowThatGoesAway_WhileTheRecordingIsListenedTo_LetsGoOfTheSound()
    {
        var video = Video();
        if (video is null)
            return;

        var voice = SomeSound();
        var (environment, doubles) = Env();
        Ui.Run(() => Create(video, environment), async form =>
        {
            var dialog = (VoiceOverDialog)form;
            await Opened(dialog);
            dialog.AskAudioPath = (_, _, _) => voice;
            dialog.BrowseAudio();
            await dialog.PlayRecordingAsync();
            var listened = doubles.Listened.Single();

            dialog.Dispose();

            Assert.True(listened.Disposed);
            Assert.False(listened.Playing);
        }, seconds: 60);
    }

    [Fact]
    public void WhileTheRecordingPlays_TheBarShowsHowLoudItIs_AndIsEmptyAgainWhenItStopsOrEnds()
    {
        var video = Video();
        if (video is null)
            return;

        var voice = SomeSound();
        var (environment, doubles) = Env();
        Ui.Run(() => Create(video, environment), async form =>
        {
            var dialog = (VoiceOverDialog)form;
            await Opened(dialog);
            dialog.AskAudioPath = (_, _, _) => voice;
            dialog.BrowseAudio();
            await dialog.PlayRecordingAsync();
            var listened = doubles.Listened[0];
            Assert.Equal(0, dialog.RecordLevel.Fill);

            listened.Loudness = 0.5; // a constant: the bar is looked at when the machine gets to it
            Assert.True(await Ui.Until(() => dialog.RecordLevel.Fill > 0.5, 10000), "a sound at -6 dB fills most of the bar, as a voice that is recorded does");

            listened.Loudness = 0; // it goes quiet: the bar falls back
            Assert.True(await Ui.Until(() => dialog.RecordLevel.Fill == 0, 10000));

            listened.Loudness = 0.5;
            Assert.True(await Ui.Until(() => dialog.RecordLevel.Fill > 0.5, 10000));
            await dialog.PlayRecordingAsync(); // stopped by the person
            Assert.Equal(0, dialog.RecordLevel.Fill);

            await dialog.PlayRecordingAsync();
            var second = doubles.Listened[1];
            second.Loudness = 0.5;
            Assert.True(await Ui.Until(() => dialog.RecordLevel.Fill > 0.5, 10000));
            second.End(); // over by itself
            Assert.True(await Ui.Until(() => !dialog.IsListening, 10000));
            Assert.Equal(0, dialog.RecordLevel.Fill);
        }, seconds: 120);
    }

    // ── The volume of the video's own sound ─────────────────────────────────

    [Fact]
    public void TheVolumeOfTheVideo_IsSetApartFromTheRecording_ReachesThePlayer_EvenWhileRecording_AndIsKept()
    {
        var video = Video();
        if (video is null)
            return;

        var (environment, doubles) = Env();
        Ui.Run(() => Create(video, environment), async form =>
        {
            var dialog = (VoiceOverDialog)form;
            await Opened(dialog);
            Assert.Equal(80, dialog.VideoVolume); // as the player of the viewer starts
            Assert.Equal(80, dialog.VideoVolumeBar.Value);
            Assert.Equal("80 %", dialog.VideoVolumeLabel.Text);
            Assert.Same(dialog.RecordButton.Parent, dialog.VideoVolumeBar.Parent);

            // Said before the player is made: the player is made with it
            dialog.SetVideoVolume(35);
            Assert.Null(doubles.Preview);
            Assert.Equal("35 %", dialog.VideoVolumeLabel.Text);
            await dialog.RecordAsync();
            var preview = doubles.Preview!;
            Assert.Equal(35, preview.Volume);

            // Said while the voice is recorded: the slider is not locked with the rest of the window, and the player follows
            Assert.True(dialog.VideoVolumeBar.Enabled);
            dialog.SetVideoVolume(10);
            Assert.Equal(10, preview.Volume);
            Assert.Equal(10, dialog.VideoVolumeBar.Value);
            Assert.Equal("10 %", dialog.VideoVolumeLabel.Text);

            // Out of range is the nearest in range
            dialog.SetVideoVolume(250);
            Assert.Equal(100, preview.Volume);
            dialog.SetVideoVolume(-5);
            Assert.Equal(0, preview.Volume);
            dialog.SetVideoVolume(10);

            dialog.PauseRecording();
            await dialog.StopRecordingAsync(); // nothing was said: no file
        }, seconds: 120);

        Assert.Equal(10, VoiceOverSettings.Load(SettingsFile).VideoVolume);

        // And it is what the window starts with the next time
        var (second, again) = Env();
        Ui.Run(() => Create(video, second, settings: VoiceOverSettings.Load(SettingsFile)), async form =>
        {
            var dialog = (VoiceOverDialog)form;
            await Opened(dialog);
            Assert.Equal(10, dialog.VideoVolume);
            Assert.Equal(10, dialog.VideoVolumeBar.Value);
            Assert.Equal("10 %", dialog.VideoVolumeLabel.Text);
            await dialog.RecordAsync();
            Assert.Equal(10, again.Preview!.Volume);
            dialog.PauseRecording();
            await dialog.StopRecordingAsync();
        }, seconds: 120);
    }

    [Fact]
    public void TheVolumeSlider_IsMovedByTheMouse_AndTheVolumeIsTheOneUnderIt()
    {
        var video = Video();
        if (video is null)
            return;

        var (environment, doubles) = Env();
        Ui.Run(() => Create(video, environment), async form =>
        {
            var dialog = (VoiceOverDialog)form;
            await Opened(dialog);
            await dialog.RecordAsync();
            var bar = dialog.VideoVolumeBar;

            // A press in the middle of the bar (what the mouse does): half of the volume
            var middle = new MouseEventArgs(MouseButtons.Left, 1, bar.Width / 2, bar.Height / 2, 0);
            typeof(Control).GetMethod("OnMouseDown", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.Invoke(bar, [middle]);
            typeof(Control).GetMethod("OnMouseUp", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.Invoke(bar, [middle]);

            Assert.InRange(dialog.VideoVolume, 48, 52);
            Assert.Equal(dialog.VideoVolume, doubles.Preview!.Volume);
            Assert.Equal(string.Format(VoiceOverStrings.VideoVolumeFormat, dialog.VideoVolume), dialog.VideoVolumeLabel.Text);
            dialog.PauseRecording();
            await dialog.StopRecordingAsync();
        }, seconds: 120);
    }

    // ── The pieces ──────────────────────────────────────────────────────────

    [Fact]
    public void TheLevelMeter_IsOnAScaleOfDecibels_ComesUpAtOnce_AndGoesDownSlowly()
    {
        Assert.Equal(0, LevelMeter.FillOf(0));
        Assert.Equal(0, LevelMeter.FillOf(0.0005)); // below -60 dB
        Assert.Equal(1, LevelMeter.FillOf(1));
        Assert.Equal(2.0 / 3, LevelMeter.FillOf(0.1), 3); // -20 dB
        Assert.Equal(0.5, LevelMeter.FillOf(0.0316), 2); // -30 dB

        using var meter = new LevelMeter();
        meter.Push(1.0);
        Assert.Equal(1, meter.Fill);
        meter.Push(0);
        Assert.InRange(meter.Fill, 0.9, 0.95); // down by a little, not at once
        for (var i = 0; i < 20; i++)
            meter.Push(0);
        Assert.Equal(0, meter.Fill);
        meter.Push(0.5);
        meter.Clear();
        Assert.Equal(0, meter.Fill);
    }

    [Fact]
    public void ThePlayersBar_DoesNothingWhileItIsLocked_AndWorksAgainAfter()
    {
        Ui.Run(() => new Form { Size = new Size(500, 400) }, async form =>
        {
            using var panel = new VideoPlayerPanel { Compact = true, Dock = DockStyle.Fill };
            form.Controls.Add(panel);
            var buttons = Ui.Controls<Button>(panel).ToList();
            var bar = Ui.Controls<SeekBar>(panel).First(); // the slider of the video (the other is the volume)
            Assert.NotEmpty(buttons);
            Assert.All(buttons, b => Assert.True(b.Enabled));
            Assert.True(bar.Enabled);

            panel.Locked = true;
            Assert.True(panel.Locked);
            Assert.False(buttons.First(b => b.Text is "▶" or "⏸").Enabled);
            Assert.False(bar.Enabled);

            panel.Locked = false;
            Assert.True(buttons.First(b => b.Text is "▶" or "⏸").Enabled);
            Assert.True(bar.Enabled);
            await Task.CompletedTask;
        }, seconds: 60);
    }
}
