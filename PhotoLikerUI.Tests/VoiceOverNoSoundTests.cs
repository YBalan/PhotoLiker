using PhotoLiker.VoiceOver;

namespace PhotoLikerUI.Tests;

/// <summary>
/// A video with no sound in the Computer voice window: it says so, what hears it is left off, and the video can be played without being heard first. And the other things of the same turn: the button that takes
/// all the lines away, and the progress bar that must not move the window when a step begins.
/// </summary>
public sealed partial class VoiceOverDialogTests
{
    private static Label InfoLabelOf(VoiceOverDialog dialog) => Ui.Controls<Label>(dialog).First(l => l.Text == dialog.InfoText);

    // ── No sound to hear ────────────────────────────────────────────────────

    [Fact]
    public void AVideoWithNoSound_SaysSo_AndHearingIsLeftOff_UntilASoundIsPickedForIt()
    {
        var silent = SilentVideo();
        if (silent is null)
            return;

        var recording = Recording();
        var (environment, _) = Env();
        using var _ = TestFfmpeg.Use();
        Ui.Run(() => Create(silent, environment), async form =>
        {
            var dialog = (VoiceOverDialog)form;
            await Opened(dialog);

            // The length, and in another colour that there is no sound track
            Assert.EndsWith(VoiceOverStrings.InfoNoSound, dialog.InfoText);
            Assert.NotEqual(VoiceOverStrings.InfoUnknown + " · " + VoiceOverStrings.InfoNoSound, dialog.InfoText); // the length of the video was found, as it is for one with sound
            Assert.NotEqual(SystemColors.GrayText, InfoLabelOf(dialog).ForeColor);

            // What hears the sound of the video is grayed, and the tip says why; what the lines written by hand and the recordings use is not
            Assert.False(dialog.ListenButton.Enabled);
            Assert.False(dialog.SpeakersNumeric.Enabled);
            Assert.False(dialog.NormalizeCheck.Enabled);
            Assert.Equal(VoiceOverStrings.HintListenNoSound, ToolTipOf(dialog, dialog.ListenButton));
            Assert.True(dialog.LanguageCombo.Enabled);
            Assert.True(dialog.HearWithCombo.Enabled);
            Assert.True(dialog.AddLineButton.Enabled);
            Assert.True(dialog.ImportSubtitlesButton.Enabled);

            // A sound that was recorded for the video by itself can be heard: it is something to hear
            dialog.AskAudioPath = (_, _, _) => recording;
            dialog.BrowseAudio();
            Assert.True(dialog.ListenButton.Enabled);
            Assert.True(dialog.SpeakersNumeric.Enabled);
            Assert.True(dialog.NormalizeCheck.Enabled);
            Assert.Equal(VoiceOverStrings.HintListen, ToolTipOf(dialog, dialog.ListenButton));

            dialog.ClearAudio();
            Assert.False(dialog.ListenButton.Enabled);
            Assert.Equal(VoiceOverStrings.HintListenNoSound, ToolTipOf(dialog, dialog.ListenButton));
        }, seconds: 90);
    }

    [Fact]
    public void AVideoWithSound_HasItsLengthOnly_AndCanBeHeard()
    {
        var video = Video();
        if (video is null)
            return;

        var (environment, _) = Env();
        using var _ = TestFfmpeg.Use();
        Ui.Run(() => Create(video, environment), async form =>
        {
            var dialog = (VoiceOverDialog)form;
            await Opened(dialog);

            Assert.DoesNotContain(VoiceOverStrings.InfoNoSound, dialog.InfoText);
            Assert.Equal(SystemColors.GrayText, InfoLabelOf(dialog).ForeColor);
            Assert.True(dialog.ListenButton.Enabled);
            Assert.True(dialog.SpeakersNumeric.Enabled);
            Assert.True(dialog.NormalizeCheck.Enabled);
            Assert.Equal(VoiceOverStrings.HintListen, ToolTipOf(dialog, dialog.ListenButton));
        }, seconds: 90);
    }

    [Fact]
    public void AnotherVideo_TakesTheNoSoundNoteAway()
    {
        var silent = SilentVideo();
        var talk = Video();
        if (silent is null || talk is null)
            return;

        var (environment, _) = Env();
        using var _ = TestFfmpeg.Use();
        Ui.Run(() => Create(silent, environment), async form =>
        {
            var dialog = (VoiceOverDialog)form;
            await Opened(dialog);
            Assert.False(dialog.ListenButton.Enabled);

            await dialog.OpenVideoAsync(talk);
            Assert.DoesNotContain(VoiceOverStrings.InfoNoSound, dialog.InfoText);
            Assert.True(dialog.ListenButton.Enabled);

            await dialog.OpenVideoAsync(silent);
            Assert.EndsWith(VoiceOverStrings.InfoNoSound, dialog.InfoText);
            Assert.False(dialog.ListenButton.Enabled);
        }, seconds: 90);
    }

    // ── Playing the video without hearing it ────────────────────────────────

    [Fact]
    public void TheVideo_CanBePlayedFromItsStart_WithNoLineToPick_AndThePlayerTakesTheButtonsPlace()
    {
        var silent = SilentVideo();
        if (silent is null)
            return;

        var (environment, doubles) = Env();
        using var _ = TestFfmpeg.Use();
        Ui.Run(() => Create(silent, environment), async form =>
        {
            var dialog = (VoiceOverDialog)form;
            await Opened(dialog);

            // No sound, so no lines and nothing to pick: the note stands where the player will be, and the button that starts the video is under it
            Assert.Empty(dialog.ScriptGrid.Rows);
            Assert.Null(dialog.Preview);
            Assert.True(dialog.PreviewNote.Visible);
            Assert.True(dialog.PlayVideoButton.Visible);
            Assert.True(dialog.PlayVideoButton.Enabled);
            Assert.Equal(VoiceOverStrings.HintPlayVideo, ToolTipOf(dialog, dialog.PlayVideoButton));

            dialog.PlayVideoButton.PerformClick();
            Assert.True(await Ui.Until(() => doubles.Preview?.PlayedFrom.Count == 1, 10000), "the video was told to play");
            var preview = doubles.Preview!;

            Assert.Equal([0L], preview.PlayedFrom);
            Assert.Equal(silent, preview.CurrentFile);
            Assert.True(preview.IsPlaying);
            Assert.Same(preview, dialog.Preview);
            Assert.Contains(preview, Ui.Controls<Control>(dialog));
            Assert.False(dialog.PreviewNote.Visible);
            Assert.False(dialog.PlayVideoButton.Visible); // the player has its own buttons now
        }, seconds: 90);
    }

    [Fact]
    public void TheVideoOfAHeardScript_CanBePlayedWithoutPickingALine()
    {
        var video = Video();
        if (video is null)
            return;

        var (environment, doubles) = Env();
        using var _ = TestFfmpeg.Use();
        Ui.Run(() => Create(video, environment), async form =>
        {
            var dialog = await HeardDialog((VoiceOverDialog)form);
            Assert.Null(dialog.Preview);
            Assert.True(dialog.PlayVideoButton.Visible);

            await dialog.PlayVideoAsync();

            Assert.Equal([0L], doubles.Preview!.PlayedFrom);
            Assert.Empty(doubles.Preview.Shown); // it was played, not only shown at a line
            Assert.False(dialog.PlayVideoButton.Visible);
        }, seconds: 180);
    }

    [Fact]
    public void WithNoVideo_ThereIsNothingToPlay()
    {
        var (environment, doubles) = Env();
        using var _ = TestFfmpeg.Use();
        Ui.Run(() => Create(null, environment), async form =>
        {
            var dialog = (VoiceOverDialog)form;
            Assert.True(await Ui.Until(() => dialog.StatusText == VoiceOverStrings.StatusPickVideo, 10000), dialog.StatusText);

            Assert.False(dialog.PlayVideoButton.Visible);
            await dialog.PlayVideoAsync();
            Assert.Null(doubles.Preview);
        });
    }

    [Fact]
    public void WhenThePlayerIsNotThere_PlayingSaysSo_AndTheButtonGoesAway()
    {
        var silent = SilentVideo();
        if (silent is null)
            return;

        var asked = 0;
        var (environment, doubles) = Env(videoEngine: () =>
        {
            asked++;
            return Task.FromResult(false);
        });
        using var _ = TestFfmpeg.Use();
        Ui.Run(() => Create(silent, environment), async form =>
        {
            var dialog = (VoiceOverDialog)form;
            await Opened(dialog);
            Assert.True(dialog.PlayVideoButton.Visible);

            await dialog.PlayVideoAsync();

            Assert.Equal(1, asked);
            Assert.Null(doubles.Preview);
            Assert.True(dialog.PreviewNote.Visible);
            Assert.Equal(VoiceOverStrings.PreviewNoPlayer, dialog.PreviewNote.Text);
            Assert.False(dialog.PlayVideoButton.Visible); // a no is a no until the window is opened again: the button would only ask again for nothing
        }, seconds: 90);
    }

    [Fact]
    public void AnotherVideo_IsShownAtOnce_InThePlayerThatIsThereAlready()
    {
        var first = SilentVideo("first.mp4");
        var second = SilentVideo("second.mp4");
        if (first is null || second is null)
            return;

        var (environment, doubles) = Env();
        using var _ = TestFfmpeg.Use();
        Ui.Run(() => Create(first, environment), async form =>
        {
            var dialog = (VoiceOverDialog)form;
            await Opened(dialog);
            await dialog.PlayVideoAsync();
            var preview = doubles.Preview!;
            Assert.Equal(first, preview.CurrentFile);

            await dialog.OpenVideoAsync(second);

            // The old one was let go of and the new one is in the player, on its first picture: with no sound and no lines, nothing else would put it there
            Assert.True(preview.Stops >= 1);
            Assert.Equal(second, preview.CurrentFile);
            Assert.Equal(0L, preview.Shown[^1]);
            Assert.False(dialog.PlayVideoButton.Visible);
        }, seconds: 90);
    }

    // ── Taking all the lines away ───────────────────────────────────────────

    [Fact]
    public void RemoveAll_TakesEveryLineAway_AfterAsking_AndUndoBringsThemBack()
    {
        var video = TenSeconds();
        if (video is null)
            return;

        var (environment, _) = Env();
        using var _ = TestFfmpeg.Use();
        Ui.Run(() => Create(video, environment), async form =>
        {
            var dialog = await FiveLines((VoiceOverDialog)form);
            var before = Words(dialog);
            Assert.True(dialog.ClearLinesButton.Enabled);
            Assert.Equal(VoiceOverStrings.ClearLines, dialog.ClearLinesButton.AccessibleName);
            Assert.Equal("", dialog.ClearLinesButton.Text); // a picture only, as the others of the row are

            // Asked first: the question says how many there are, and a no leaves everything as it is
            var questions = new List<string>();
            var answer = false;
            dialog.AskYesNo = question =>
            {
                questions.Add(question);
                return answer;
            };
            dialog.ClearLinesButton.PerformClick();
            Assert.Equal([string.Format(VoiceOverStrings.ConfirmClearLinesFormat, 5)], questions);
            Assert.Equal(before, Words(dialog));
            Assert.Equal(5, dialog.ScriptGrid.Rows.Count);

            // A yes takes all five away: the script, the grid, the file of the work, and the empty script note comes back
            answer = true;
            dialog.ClearLinesButton.PerformClick();
            Assert.Equal(2, questions.Count);
            Assert.Empty(dialog.Script!.Lines);
            Assert.Empty(dialog.ScriptGrid.Rows);
            Assert.Empty(Script.Load(dialog.Work!.ScriptPath)!.Lines);
            Assert.Equal(string.Format(VoiceOverStrings.StatusLinesClearedFormat, 5), dialog.StatusText);
            Assert.Contains(Ui.Controls<Label>(dialog), l => l.Visible && l.Text == VoiceOverStrings.ScriptEmptyNoSound);
            Assert.False(dialog.ClearLinesButton.Enabled); // nothing left to take away
            Assert.True(dialog.UndoLinesButton.Enabled);
            Assert.False(dialog.VoiceButton.Enabled);

            // Nothing to take away: nothing is asked
            Assert.False(dialog.ClearLines());
            Assert.Equal(2, questions.Count);

            // Undo brings back all five, in the grid and in the file
            dialog.UndoLinesButton.PerformClick();
            Assert.Equal(before, Words(dialog));
            Assert.Equal(5, dialog.ScriptGrid.Rows.Count);
            AssertGridShowsScript(dialog);
            Assert.Equal(before, Script.Load(dialog.Work.ScriptPath)!.Lines.Select(l => l.Text));
            Assert.True(dialog.ClearLinesButton.Enabled);
        }, seconds: 90);
    }

    [Fact]
    public void RemoveAll_IsOffWhileAStepRuns_AndWithNoLines_AndIsInTheMenuOfTheLinesToo()
    {
        var video = Video();
        if (video is null)
            return;

        var (environment, doubles) = Env();
        doubles.Recognizer.Gate = new TaskCompletionSource();
        using var _ = TestFfmpeg.Use();
        Ui.Run(() => Create(video, environment), async form =>
        {
            var dialog = (VoiceOverDialog)form;
            await Opened(dialog);
            Assert.False(dialog.ClearLinesButton.Enabled); // no script yet

            // The step holds the window: nothing is asked and nothing is taken
            var questions = 0;
            dialog.AskYesNo = _ =>
            {
                questions++;
                return true;
            };
            var hearing = dialog.ListenAsync();
            Assert.True(await Ui.Until(() => doubles.Recognizer.Calls == 1 && dialog.IsRunning, 60000), dialog.StatusText);
            Assert.False(dialog.ClearLinesButton.Enabled);
            Assert.False(dialog.ClearLines());
            Assert.Equal(0, questions);

            doubles.Recognizer.Gate.SetResult();
            Assert.True(await hearing, dialog.StatusText);
            Assert.True(dialog.ClearLinesButton.Enabled);

            // The menu of the right button has it, with the same words
            var menu = Assert.IsType<ContextMenuStrip>(dialog.ScriptGrid.ContextMenuStrip);
            var item = menu.Items.OfType<ToolStripMenuItem>().Single(i => i.Text == VoiceOverStrings.ClearLines);
            item.PerformClick();
            Assert.Equal(1, questions);
            Assert.Empty(dialog.Script!.Lines);
        }, seconds: 180);
    }

    // ── The progress bar does not move the window ───────────────────────────

    [Fact]
    public void TheWindow_StaysWhereItIs_WhenAStepShowsItsProgressBar()
    {
        var video = Video();
        if (video is null)
            return;

        var (environment, doubles) = Env();
        doubles.Recognizer.Gate = new TaskCompletionSource();
        using var _ = TestFfmpeg.Use();
        Ui.Run(() => Roomy(Create(video, environment)), async form =>
        {
            var dialog = (VoiceOverDialog)form;
            await Opened(dialog);
            Assert.False(dialog.ProgressVisible);
            dialog.PerformLayout();
            var before = Places(dialog);

            // A step that is held: the bar is there, and what is above it, beside it and under it has not moved by a pixel
            var hearing = dialog.ListenAsync();
            Assert.True(await Ui.Until(() => doubles.Recognizer.Calls == 1 && dialog.IsRunning && dialog.ProgressVisible, 60000), dialog.StatusText);
            dialog.PerformLayout();
            Assert.Equal(before, Places(dialog));

            doubles.Recognizer.Gate.SetResult();
            await hearing;
            Assert.False(dialog.ProgressVisible);
            dialog.PerformLayout();
            Assert.Equal(before, Places(dialog));
        }, seconds: 180);
    }

    // ── A sound track that holds only silence (a screen recording made with the microphone off) ──

    [Fact]
    public void AVideoWhoseSoundTrackHoldsOnlySilence_IsShownLikeOneWithNoSound_AndWhatHearsItIsLeftOff()
    {
        if (TestFfmpeg.Path is null)
            return;

        var micOff = TestFfmpeg.MakeMp4WithSilentTrack(_folder.Path, "mic-off.mp4");
        var recording = Recording();
        var (environment, doubles) = Env();
        using var _ = TestFfmpeg.Use();
        Ui.Run(() => Create(micOff, environment), async form =>
        {
            var dialog = (VoiceOverDialog)form;
            await Opened(dialog);
            await dialog.SoundChecked;

            // There is a sound track (it is not "no sound track"), and it is told apart from one that has sound: the same note and colour as for a video with no track, in its own words
            Assert.EndsWith(VoiceOverStrings.InfoSilent, dialog.InfoText);
            Assert.DoesNotContain(VoiceOverStrings.InfoNoSound, dialog.InfoText);
            Assert.NotEqual(SystemColors.GrayText, InfoLabelOf(dialog).ForeColor);
            Assert.False(dialog.ListenButton.Enabled);
            Assert.False(dialog.SpeakersNumeric.Enabled);
            Assert.False(dialog.NormalizeCheck.Enabled);
            Assert.Equal(VoiceOverStrings.HintListenSilent, ToolTipOf(dialog, dialog.ListenButton));
            Assert.True(dialog.LanguageCombo.Enabled);
            Assert.True(dialog.AddLineButton.Enabled);
            Assert.True(dialog.PlayVideoButton.Visible); // and it can be looked at without being heard

            // Asked anyway (Do everything is not grayed), it stops before a model is asked to write words for the silence
            Assert.False(await dialog.ListenAsync());
            Assert.Equal(VoiceOverStrings.StatusNoSoundWrite, dialog.StatusText);
            Assert.Equal(0, doubles.Recognizer.Calls);
            Assert.False(await dialog.DoAllAsync());
            Assert.Equal(VoiceOverStrings.StatusNoSoundWrite, dialog.StatusText);
            Assert.Equal(0, doubles.Recognizer.Calls);

            // A sound that was picked for the video is something to hear
            dialog.AskAudioPath = (_, _, _) => recording;
            dialog.BrowseAudio();
            Assert.True(dialog.ListenButton.Enabled);
            Assert.Equal(VoiceOverStrings.HintListen, ToolTipOf(dialog, dialog.ListenButton));
            dialog.ClearAudio();
            Assert.False(dialog.ListenButton.Enabled);
            Assert.Equal(VoiceOverStrings.HintListenSilent, ToolTipOf(dialog, dialog.ListenButton));
        }, seconds: 120);
    }

    [Fact]
    public void ATrackThatIsThinButLoud_IsNotTakenForSilence_AndATrackWithRealSoundIsNotMeasuredAtAll()
    {
        if (TestFfmpeg.Path is null)
            return;

        var thin = TestFfmpeg.MakeMp4WithThinLoudTrack(_folder.Path, "thin.mp4");
        var talk = Video()!;
        var (environment, _) = Env();
        using var _ = TestFfmpeg.Use();
        Ui.Run(() => Create(thin, environment), async form =>
        {
            var dialog = (VoiceOverDialog)form;
            await Opened(dialog);
            await dialog.SoundChecked; // the measuring is done

            Assert.DoesNotContain(VoiceOverStrings.InfoSilent, dialog.InfoText);
            Assert.DoesNotContain(VoiceOverStrings.InfoNoSound, dialog.InfoText);
            Assert.Equal(SystemColors.GrayText, InfoLabelOf(dialog).ForeColor);
            Assert.True(dialog.ListenButton.Enabled);

            // A track that is not thin is not read through at all: there is nothing to wait for
            await dialog.OpenVideoAsync(talk);
            Assert.True(dialog.SoundChecked.IsCompletedSuccessfully);
            Assert.True(dialog.ListenButton.Enabled);
        }, seconds: 120);
    }

    [Fact]
    public void ThePlainVideoThatIsOpenedAfterASilentOne_IsNotSilent()
    {
        if (TestFfmpeg.Path is null)
            return;

        var micOff = TestFfmpeg.MakeMp4WithSilentTrack(_folder.Path, "mic-off.mp4");
        var talk = Video()!;
        var (environment, _) = Env();
        using var _ = TestFfmpeg.Use();
        Ui.Run(() => Create(micOff, environment), async form =>
        {
            var dialog = (VoiceOverDialog)form;
            await Opened(dialog);
            await dialog.SoundChecked;
            Assert.False(dialog.ListenButton.Enabled);

            await dialog.OpenVideoAsync(talk);
            await dialog.SoundChecked;
            Assert.DoesNotContain(VoiceOverStrings.InfoSilent, dialog.InfoText);
            Assert.True(dialog.ListenButton.Enabled);
            Assert.Equal(VoiceOverStrings.HintListen, ToolTipOf(dialog, dialog.ListenButton));

            await dialog.OpenVideoAsync(micOff);
            await dialog.SoundChecked;
            Assert.EndsWith(VoiceOverStrings.InfoSilent, dialog.InfoText);
            Assert.False(dialog.ListenButton.Enabled);
        }, seconds: 150);
    }

    // ── The folder of the recordings ────────────────────────────────────────

    [Fact]
    public void TheRecordingsFolder_IsOpenedByAPictureButton_RightAfterPlayRecordings_AndIsMadeWhenItIsAsked()
    {
        var video = Video();
        if (video is null)
            return;

        var (environment, _) = Env();
        var opened = new List<string>();
        using var _ = TestFfmpeg.Use();
        Ui.Run(() => Create(video, environment), async form =>
        {
            var dialog = (VoiceOverDialog)form;
            dialog.OpenAction = opened.Add;
            await Opened(dialog);

            // A picture and no words, with its name and what it does in the tip, in the row of the recording right after the button that plays the pieces
            var button = dialog.OpenRecordingsButton;
            Assert.True(button.Enabled);
            Assert.Equal(string.Empty, button.Text);
            Assert.NotNull(button.Image);
            Assert.Equal(VoiceOverStrings.OpenRecordings, button.AccessibleName);
            Assert.Equal(VoiceOverStrings.OpenRecordings + Environment.NewLine + VoiceOverStrings.HintOpenRecordings, ToolTipOf(dialog, button));
            Assert.Same(dialog.PlayRecordingsButton.Parent, button.Parent);
            var row = button.Parent!.Controls.Cast<Control>().ToList();
            Assert.Equal(row.IndexOf(dialog.PlayRecordingsButton) + 1, row.IndexOf(button));

            // The folder is made when it is asked for, so that it opens before anything is recorded
            var folder = dialog.Work!.RecordingsFolder;
            Assert.False(Directory.Exists(folder));
            button.PerformClick();
            Assert.Equal([folder], opened);
            Assert.True(Directory.Exists(folder));

            // Again: the folder that is there is opened, and nothing is made twice
            opened.Clear();
            button.PerformClick();
            Assert.Equal([folder], opened);
        }, seconds: 90);
    }

    [Fact]
    public void WithNoVideo_ThereIsNoFolderOfRecordingsToOpen_AndNoFinishedVideoToPlay()
    {
        var (environment, _) = Env();
        using var _ = TestFfmpeg.Use();
        Ui.Run(() => Create(null, environment), async form =>
        {
            var dialog = (VoiceOverDialog)form;
            Assert.True(await Ui.Until(() => dialog.StatusText == VoiceOverStrings.StatusPickVideo, 10000), dialog.StatusText);

            Assert.False(dialog.OpenRecordingsButton.Enabled);
            Assert.False(dialog.PlayResultButton.Enabled);
        }, seconds: 60);
    }

    [Fact]
    public void TheRecordRow_StillFitsAtTheSmallestWindow_WithTheFolderButtonInIt()
    {
        var (environment, _) = Env();
        Ui.Run(() => Create(null, environment), async form =>
        {
            var dialog = (VoiceOverDialog)form;
            dialog.ClientSize = new Size(Math.Min(dialog.MinimumSize.Width, dialog.ClientSize.Width), dialog.ClientSize.Height);
            dialog.PerformLayout();

            var row = dialog.OpenRecordingsButton.Parent!;
            Assert.Same(dialog.RecordButton.Parent, row);
            Assert.True(row.ClientRectangle.Contains(dialog.OpenRecordingsButton.Bounds), "the button is inside the row");
            Assert.True(row.ClientRectangle.Contains(dialog.VideoVolumeLabel.Bounds), "what is after it is too");
            await Task.CompletedTask;
        }, seconds: 60);
    }

    // ── The finished video ──────────────────────────────────────────────────

    [Fact]
    public void PlayTheFinishedVideo_IsBesideMakeTheVideo_WaitsForTheVideo_AndPlaysItInThePlayerOfWindows()
    {
        var video = Video();
        if (video is null)
            return;

        var finished = TestFfmpeg.MakeMp4(_folder.Path, "finished.mp4", "2020-01-01T00:00:00Z", seconds: 2, sound: true); // what FilmCraft would write
        var (environment, doubles) = Env();
        doubles.Film.FinishedVideo = finished;
        var opened = new List<string>();
        using var _ = TestFfmpeg.Use();
        Ui.Run(() => Create(video, environment, settings: new VoiceOverSettings { Engine = "tone", FilmCraftPath = FakeProgram(), Original = OriginalSound.Mute }), async form =>
        {
            var dialog = await HeardDialog((VoiceOverDialog)form);
            dialog.OpenAction = opened.Add;

            // A picture and no words, between the button that makes the video and the one that saves its sound, inside the column of the steps
            var button = dialog.PlayResultButton;
            Assert.Equal(string.Empty, button.Text);
            Assert.NotNull(button.Image);
            Assert.Equal(VoiceOverStrings.PlayResult, button.AccessibleName);
            Assert.Equal(VoiceOverStrings.PlayResult + Environment.NewLine + VoiceOverStrings.HintPlayResult, ToolTipOf(dialog, button));
            Assert.Same(dialog.MakeVideoButton.Parent, button.Parent);
            var row = button.Parent!.Controls.Cast<Control>().ToList();
            Assert.Equal(row.IndexOf(dialog.MakeVideoButton) + 1, row.IndexOf(button));
            Assert.Equal(row.IndexOf(button) + 1, row.IndexOf(dialog.SaveAudioButton));
            Assert.True(button.Parent.ClientRectangle.Contains(dialog.SaveAudioButton.Bounds), "the three buttons are in the row");

            // There is no video to play before it is made
            Assert.False(button.Enabled);
            Assert.True(await dialog.VoiceAsync(), dialog.StatusText);
            Assert.False(button.Enabled);

            Assert.True(await dialog.MakeVideoAsync(), dialog.StatusText);
            Assert.True(button.Enabled);
            button.PerformClick();
            Assert.Equal([dialog.Work!.OutputPath], opened);
            Assert.True(File.Exists(opened[0]));

            // The file is gone (taken away in Explorer): it says so, and starts nothing
            File.Delete(dialog.Work.OutputPath);
            opened.Clear();
            button.PerformClick();
            Assert.Empty(opened);
            Assert.Equal(VoiceOverStrings.StatusNoResultVideo, dialog.StatusText);
        }, seconds: 180);
    }

    // Where the parts of the window are: the three columns and the line under them with the buttons
    private static List<Rectangle> Places(VoiceOverDialog dialog) =>
    [
        dialog.StepsSplit.Bounds,
        dialog.ScriptGrid.RectangleToScreen(dialog.ScriptGrid.ClientRectangle),
        dialog.PreviewSplit.RectangleToScreen(dialog.PreviewSplit.ClientRectangle),
        dialog.StopButton.RectangleToScreen(dialog.StopButton.ClientRectangle),
        dialog.CloseButton.RectangleToScreen(dialog.CloseButton.ClientRectangle),
    ];
}
