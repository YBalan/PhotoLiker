using PhotoLiker.Video;
using PhotoLiker.VoiceOver;

namespace PhotoLikerUI.Tests;

/// <summary>
/// The recordings of the Computer voice window: every piece of voice between Record and Pause (or Stop) is a file of its own in the recordings folder of the work, named by the places of the VIDEO it begins and
/// ends at; the recording begins where the video is (also where the person moved it by hand); Hear recordings turns what was said into words in the column My voice, on the lines whose time it was said in; and a box
/// of the FilmCraft group has FilmCraft lay the pieces on its timeline at those places. The microphone, the player and the speech model are stand-ins; the MP3s are made and read by the real ffmpeg, so those tests do
/// nothing where it is not there.
/// </summary>
public sealed partial class VoiceOverDialogTests
{
    private static string RecordingsFolderOf(VoiceOverDialog dialog) => Path.Combine(WorkFolderOf(dialog), RecordingFiles.FolderName);

    // A recording that was made before (a file that is only there: the stand-in speakers do not read it)
    private static string PutRecording(VoiceOverDialog dialog, string name, DateTime? written = null)
    {
        Directory.CreateDirectory(RecordingsFolderOf(dialog));
        var path = Path.Combine(RecordingsFolderOf(dialog), name);
        File.WriteAllBytes(path, new byte[64]);
        if (written is { } when)
            File.SetLastWriteTimeUtc(path, when);
        return path;
    }

    // Says some seconds of voice into the stand-in microphone at a place of the video, and stops: one piece in the recordings folder
    private static async Task<StandInPreview> RecordedPiece(VoiceOverDialog dialog, Doubles doubles, double fromSeconds, double seconds)
    {
        await dialog.SeekAsync(fromSeconds);
        var preview = doubles.Preview!;
        preview.TimeMs = (long)(fromSeconds * 1000);
        await dialog.RecordAsync();
        doubles.Opened[^1].Push(Voice(seconds));
        preview.TimeMs = (long)((fromSeconds + seconds) * 1000);
        await dialog.StopRecordingAsync();
        return preview;
    }

    // ── Where the pieces go and what they are called ────────────────────────

    [Fact]
    public void ARecording_BeginsWhereTheVideoWasMovedByHand_AndEachPieceIsAnMp3_NamedByTheTimesOfTheVideo()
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

            // The person clicks the strip at 42 seconds: the player is made and shows the picture there
            await dialog.SeekAsync(42);
            var preview = doubles.Preview!;
            preview.TimeMs = 42000;

            await dialog.RecordAsync();
            Assert.Equal([42000L], preview.PlayedFrom); // the video plays from where it was put, not from the beginning
            Assert.Equal(string.Format(VoiceOverStrings.StatusRecordingFormat, "0:42"), dialog.StatusText);
            doubles.Opened[0].Push(Voice(1.0, 440));
            preview.TimeMs = 43000;
            dialog.PauseRecording(); // the first piece is over: 42 s to 43 s

            var pieces = Directory.EnumerateFiles(RecordingsFolderOf(dialog)).Select(Path.GetFileName).ToList();
            Assert.Equal(["00-00-42.000 - 00-00-43.000.wav"], pieces); // a file of its own, with the sound of that second only

            preview.TimeMs = 10000; // moved back by hand while paused
            await dialog.RecordAsync();
            Assert.Equal([42000L, 10000L], preview.PlayedFrom);
            doubles.Opened[1].Push(Voice(2.0, 880));
            preview.TimeMs = 12000;
            await dialog.StopRecordingAsync();

            var files = Directory.EnumerateFiles(RecordingsFolderOf(dialog)).Select(Path.GetFileName).Order().ToList();
            Assert.Equal(["00-00-10.000 - 00-00-12.000.mp3", "00-00-42.000 - 00-00-43.000.mp3"], files); // MP3s now, in the order of the video when sorted by name

            var second = Mp3Files.Read(Path.Combine(RecordingsFolderOf(dialog), "00-00-10.000 - 00-00-12.000.mp3"), TestFfmpeg.Path);
            Assert.InRange(second.Seconds, 1.9, 2.15); // two seconds, not twelve
            Assert.InRange(Crossings(second.Samples, 0.2, 1.8, second.SampleRate) / 1.6, 1700, 1820); // 880 Hz

            // The Audio of the video is not touched: the pieces are in the folder, and the status says where
            Assert.Equal("", dialog.AudioBox.Text);
            Assert.Null(dialog.Work!.AlternativeAudio);
            Assert.Empty(Directory.EnumerateFiles(WorkFolderOf(dialog), "recording-*"));
            Assert.Equal(string.Format(VoiceOverStrings.StatusRecordedFormat, "0:03", "00-00-42.000 - 00-00-43.000, 00-00-10.000 - 00-00-12.000"), dialog.StatusText);
            Assert.Equal(["00-00-10.000 - 00-00-12.000.mp3", "00-00-42.000 - 00-00-43.000.mp3"], dialog.Work!.Recordings().Select(p => Path.GetFileName(p.Path)));
            Assert.True(dialog.HearRecordingsButton.Enabled);
        }, seconds: 180);
    }

    [Fact]
    public void ANewRecording_AfterStop_AlsoBeginsWhereTheVideoIs_AndAddsItsPieceBesideTheEarlierOnes()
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
            await dialog.StopRecordingAsync();

            preview.TimeMs = 30000; // moved by hand after the first recording
            await dialog.RecordAsync();
            Assert.Equal(30000L, preview.PlayedFrom[^1]);
            doubles.Opened[^1].Push(Voice(1.0));
            preview.TimeMs = 31000;
            await dialog.StopRecordingAsync();

            Assert.Equal(["00-00-00.000 - 00-00-01.000.mp3", "00-00-30.000 - 00-00-31.000.mp3"], dialog.Work!.Recordings().Select(p => Path.GetFileName(p.Path)));
            Assert.Empty(Directory.EnumerateFiles(WorkFolderOf(dialog), "recording-*")); // no whole recording is kept: the pieces are all there is
            Assert.Equal("", dialog.AudioBox.Text);
        }, seconds: 180);
    }

    // ── Hear recordings: what was said, in the column My voice ─────────────

    [Fact]
    public void HearRecordings_IsOffWithNoRecordings_AndSaysSoWhenItIsForced()
    {
        var video = Video();
        if (video is null)
            return;

        var (environment, doubles) = Env();
        Ui.Run(() => Create(video, environment), async form =>
        {
            var dialog = (VoiceOverDialog)form;
            await Opened(dialog);

            Assert.False(dialog.HearRecordingsButton.Enabled);
            Assert.Equal(VoiceOverStrings.RecordHear, dialog.HearRecordingsButton.Text);
            Assert.False(await dialog.HearRecordingsAsync());

            Assert.Equal(VoiceOverStrings.StatusHearNoRecordings, dialog.StatusText);
            Assert.Equal(0, doubles.Recognizer.Calls);
            Assert.Empty(doubles.Listened);
        }, seconds: 60);
    }

    [Fact]
    public void HearRecordings_NeedsTheLines_AndSaysSoBeforeAnythingIsRead()
    {
        var video = Video();
        if (video is null)
            return;

        var (environment, doubles) = Env();
        Ui.Run(() => Create(video, environment), async form =>
        {
            var dialog = (VoiceOverDialog)form;
            await Opened(dialog);
            PutRecording(dialog, "00-00-10.000 - 00-00-20.000.mp3");
            dialog.FillMicrophones(); // the buttons look again (what opening the list does)
            Assert.True(dialog.HearRecordingsButton.Enabled);

            Assert.False(await dialog.HearRecordingsAsync());

            Assert.Equal(VoiceOverStrings.StatusNoScript, dialog.StatusText);
            Assert.Equal(0, doubles.Recognizer.Calls);
            Assert.False(dialog.ScriptGrid.Columns["Recorded"]!.Visible);
        }, seconds: 60);
    }

    [Fact]
    public void HearRecordings_PutsWhatWasSaid_OnTheLinesItWasSaidIn_InAColumnThatIsOnlyThereWhenItHasWords_AndLeavesTheRestOfTheLines()
    {
        var video = Video();
        if (video is null || TestFfmpeg.Path is null)
            return;

        var (environment, doubles) = Env();
        using var _ = TestFfmpeg.Use();
        Ui.Run(() => Create(video, environment, settings: new VoiceOverSettings { Engine = "tone", SourceLanguage = "auto" }), async form =>
        {
            var dialog = await HeardDialog((VoiceOverDialog)form);
            var lines = dialog.Script!.Lines;
            var column = dialog.ScriptGrid.Columns["Recorded"]!;
            Assert.False(column.Visible, "no one has said anything yet");
            Assert.Equal(VoiceOverStrings.ColumnRecorded, column.HeaderText);
            var texts = lines.Select(l => l.Text).ToList();
            var spoken = lines.Select(l => l.Spoken).ToList();
            var times = lines.Select(l => (l.Start, l.End)).ToList();
            Assert.True(lines[0].Start <= 0.4 && 0.4 < lines[0].End && lines[1].Start <= 1.4 && 1.4 < lines[1].End, "the words below are said in the first and in the second line");

            // The person says something over the first second and the second second of the video: two pieces. The speech model hears "said" at the same place of each (it knows nothing of the video)
            doubles.Recognizer.Words = [new Word("said", 0.3, 0.5)];
            await RecordedPiece(dialog, doubles, 0, 1.0);
            await RecordedPiece(dialog, doubles, 1.0, 1.0);
            Assert.Equal(["00-00-00.000 - 00-00-01.000.mp3", "00-00-01.000 - 00-00-02.000.mp3"], RecordedFilesOf(dialog));
            Assert.Equal("", dialog.AudioBox.Text);
            Assert.True(dialog.HearRecordingsButton.Enabled);
            var calls = doubles.Recognizer.Calls;
            doubles.Recognizer.Language = null;

            Assert.True(await dialog.HearRecordingsAsync(), dialog.StatusText);

            Assert.Equal(calls + 2, doubles.Recognizer.Calls); // each piece is read on its own
            Assert.Equal("auto", doubles.Recognizer.Language); // the language of the video, as set for Hear it
            Assert.Equal(["said", "said"], lines.Select(l => l.Recorded)); // the second piece begins at 1 s: its "said" is at 1.3 s, in the second line
            Assert.Equal(string.Format(VoiceOverStrings.StatusHeardRecordingsFormat, 2, 2, 2), dialog.StatusText);
            Assert.True(column.Visible);
            Assert.Equal("said", dialog.ScriptGrid.Rows[0].Cells["Recorded"].Value);
            Assert.Equal("said", dialog.ScriptGrid.Rows[1].Cells["Recorded"].Value);

            // Nothing else of the lines changed, and it is saved with the script
            Assert.Equal(texts, lines.Select(l => l.Text));
            Assert.Equal(spoken, lines.Select(l => l.Spoken));
            Assert.Equal(times, lines.Select(l => (l.Start, l.End)));
            Assert.Equal(["said", "said"], Script.Load(dialog.Work!.ScriptPath)!.Lines.Select(l => l.Recorded));
            Assert.False(File.Exists(Path.Combine(WorkFolderOf(dialog), "recording-read.wav")), "the sound that was read is not left behind");
            Assert.Equal(2, RecordedFilesOf(dialog).Length); // the recordings themselves are not touched
            Assert.False(dialog.IsRunning);
            Assert.True(dialog.HearRecordingsButton.Enabled);
        }, seconds: 240);
    }

    [Fact]
    public void WhatWasSaidWhereNoLineIs_GoesOnTheNearestLine_AndUndoTakesTheColumnBack()
    {
        var video = Video();
        if (video is null || TestFfmpeg.Path is null)
            return;

        var (environment, doubles) = Env();
        using var _ = TestFfmpeg.Use();
        Ui.Run(() => Create(video, environment), async form =>
        {
            var dialog = await HeardDialog((VoiceOverDialog)form);
            var lines = dialog.Script!.Lines;
            Assert.True(lines[0].End < 1.15 && lines[1].Start > 1.15, "1.15 s is between the two lines");

            doubles.Recognizer.Words = [new Word("between", 1.1, 1.2)]; // its middle, 1.15 s, is 0.15 s after the first line and 0.05 s before the second
            await RecordedPiece(dialog, doubles, 0, 2.0);
            Assert.True(await dialog.HearRecordingsAsync(), dialog.StatusText);

            Assert.Equal(["", "between"], lines.Select(l => l.Recorded));
            Assert.Equal(string.Format(VoiceOverStrings.StatusHeardRecordingsFormat, 1, 1, 1), dialog.StatusText);
            Assert.True(dialog.ScriptGrid.Columns["Recorded"]!.Visible);

            Assert.True(dialog.UndoCorrection());

            Assert.Equal(["", ""], dialog.Script!.Lines.Select(l => l.Recorded)); // the script is the one that was before: its lines are new objects
            Assert.False(dialog.ScriptGrid.Columns["Recorded"]!.Visible, "the column is gone again with its words");
            Assert.Equal(["", ""], Script.Load(dialog.Work!.ScriptPath)!.Lines.Select(l => l.Recorded));
        }, seconds: 240);
    }

    [Fact]
    public void HearRecordings_WithNoWordsInThem_SaysSo_AndTheColumnStaysHidden()
    {
        var video = Video();
        if (video is null || TestFfmpeg.Path is null)
            return;

        var (environment, doubles) = Env();
        using var _ = TestFfmpeg.Use();
        Ui.Run(() => Create(video, environment), async form =>
        {
            var dialog = await HeardDialog((VoiceOverDialog)form);
            doubles.Recognizer.Words = [];
            await RecordedPiece(dialog, doubles, 0, 1.0);

            Assert.True(await dialog.HearRecordingsAsync(), dialog.StatusText);

            Assert.Equal(string.Format(VoiceOverStrings.StatusHeardNoWordsFormat, 1), dialog.StatusText);
            Assert.False(dialog.ScriptGrid.Columns["Recorded"]!.Visible);
            Assert.All(dialog.Script!.Lines, l => Assert.Equal("", l.Recorded));
        }, seconds: 240);
    }

    [Fact]
    public void HearingTheRecordingsAgain_ReplacesTheColumn_AndAWordEditedByHandIsKeptWithTheScript()
    {
        var video = Video();
        if (video is null || TestFfmpeg.Path is null)
            return;

        var (environment, doubles) = Env();
        using var _ = TestFfmpeg.Use();
        Ui.Run(() => Create(video, environment), async form =>
        {
            var dialog = await HeardDialog((VoiceOverDialog)form);
            var lines = dialog.Script!.Lines;
            doubles.Recognizer.Words = [new Word("first", 0.3, 0.5)];
            await RecordedPiece(dialog, doubles, 0, 1.0);
            Assert.True(await dialog.HearRecordingsAsync(), dialog.StatusText);
            Assert.Equal(["first", ""], lines.Select(l => l.Recorded));

            Type(dialog, 0, "Recorded", "first, corrected"); // a typing mistake of the speech model, put right
            Assert.Equal("first, corrected", lines[0].Recorded);
            Assert.Equal("first, corrected", Script.Load(dialog.Work!.ScriptPath)!.Lines[0].Recorded);

            doubles.Recognizer.Words = [new Word("second", 0.3, 0.5)]; // the recordings are read once more, and what they say now is what the column has
            Assert.True(await dialog.HearRecordingsAsync(), dialog.StatusText);
            Assert.Equal(["second", ""], lines.Select(l => l.Recorded));
        }, seconds: 240);
    }

    [Fact]
    public void ALineThatIsCut_TakesItsMyVoiceTextWithIt_InTwoParts()
    {
        var video = Video();
        if (video is null)
            return;

        var (environment, _) = Env();
        using var _ = TestFfmpeg.Use();
        Ui.Run(() => Create(video, environment), async form =>
        {
            var dialog = await HeardDialog((VoiceOverDialog)form);
            Type(dialog, 0, "Text", "one two three four");
            Type(dialog, 0, "Recorded", "five six seven eight");
            Pick(dialog, 0);
            dialog.ScriptGrid.CurrentCell = dialog.ScriptGrid.Rows[0].Cells["Text"];
            Assert.True(dialog.ScriptGrid.BeginEdit(false));
            var editor = Assert.IsAssignableFrom<TextBox>(dialog.ScriptGrid.EditingControl);
            editor.SelectionStart = 7; // after "one two"

            dialog.SplitLine();

            var lines = dialog.Script!.Lines;
            Assert.Equal(["one two", "three four"], lines.Take(2).Select(l => l.Text));
            Assert.False(string.IsNullOrWhiteSpace(lines[0].Recorded));
            Assert.False(string.IsNullOrWhiteSpace(lines[1].Recorded));
            Assert.Equal("five six seven eight", string.Join(" ", lines[0].Recorded, lines[1].Recorded)); // nothing of what was said is lost
            Assert.Equal(lines[0].Recorded, dialog.ScriptGrid.Rows[0].Cells["Recorded"].Value);
            Assert.Equal(lines[1].Recorded, dialog.ScriptGrid.Rows[1].Cells["Recorded"].Value);
        }, seconds: 180);
    }

    [Fact]
    public void HearRecordings_WhenTheSpeechModelIsDeclined_OrTheServiceHasNoKey_SaysSo_AndReadsNothing()
    {
        var video = Video();
        if (video is null)
            return;

        var declined = false;
        var (environment, doubles) = Env(speechModel: () => Task.FromResult<string?>(declined ? null : "whisper.bin"));
        using var _ = TestFfmpeg.Use();
        Ui.Run(() => Create(video, environment), async form =>
        {
            var dialog = await HeardDialog((VoiceOverDialog)form);
            PutRecording(dialog, "00-00-10.000 - 00-00-20.000.mp3");
            dialog.FillMicrophones();
            var calls = doubles.Recognizer.Calls;

            declined = true; // the person does not want the model to be downloaded
            Assert.False(await dialog.HearRecordingsAsync());
            Assert.Equal(VoiceOverStrings.StatusModelDeclined, dialog.StatusText);

            declined = false;
            dialog.HearWithCombo.SelectedIndex = 1; // OpenAI: and there is no key
            Assert.False(await dialog.HearRecordingsAsync());
            Assert.Equal(string.Format(VoiceOverStrings.StatusNoKeyFormat, "OpenAI"), dialog.StatusText);

            Assert.Equal(calls, doubles.Recognizer.Calls);
            Assert.False(dialog.IsRunning);
            Assert.True(dialog.HearRecordingsButton.Enabled, "it can be tried again");
            Assert.False(dialog.ScriptGrid.Columns["Recorded"]!.Visible);
        }, seconds: 180);
    }

    [Fact]
    public void HearRecordings_CanBeStopped_WhileItRuns_AndTheWindowIsLockedUntilThen()
    {
        var video = Video();
        if (video is null || TestFfmpeg.Path is null)
            return;

        var (environment, doubles) = Env();
        using var _ = TestFfmpeg.Use();
        Ui.Run(() => Create(video, environment), async form =>
        {
            var dialog = await HeardDialog((VoiceOverDialog)form);
            await RecordedPiece(dialog, doubles, 0, 1.0);
            var calls = doubles.Recognizer.Calls;
            doubles.Recognizer.Gate = new TaskCompletionSource(); // the speech model takes its time

            var hearing = dialog.HearRecordingsAsync();
            Assert.True(await Ui.Until(() => doubles.Recognizer.Calls == calls + 1 && dialog.IsRunning, 60000), dialog.StatusText);
            Assert.False(dialog.HearRecordingsButton.Enabled, "one step at a time");
            Assert.False(dialog.RecordButton.Enabled);
            Assert.True(dialog.StopButton.Enabled);

            dialog.StopButton.PerformClick();

            Assert.False(await hearing);
            Assert.Equal(VoiceOverStrings.StatusStopped, dialog.StatusText);
            Assert.False(dialog.IsRunning);
            Assert.True(dialog.HearRecordingsButton.Enabled);
            Assert.False(File.Exists(Path.Combine(WorkFolderOf(dialog), "recording-read.wav")), "the sound that was being read is not left behind");
            Assert.All(dialog.Script!.Lines, l => Assert.Equal("", l.Recorded));
            Assert.False(dialog.ScriptGrid.Columns["Recorded"]!.Visible);
        }, seconds: 240);
    }

    // ── Play recordings: the pieces, one after the other, in the Record row ─

    [Fact]
    public void PlayRecordings_IsOffWithNoRecordings_AndSaysSoWhenItIsForced()
    {
        var video = Video();
        if (video is null)
            return;

        var (environment, doubles) = Env();
        Ui.Run(() => Create(video, environment), async form =>
        {
            var dialog = (VoiceOverDialog)form;
            await Opened(dialog);

            Assert.False(dialog.PlayRecordingsButton.Enabled);
            Assert.Equal(VoiceOverStrings.RecordPlayPieces, dialog.PlayRecordingsButton.Text);
            await dialog.PlayRecordingsAsync();

            Assert.Equal(VoiceOverStrings.StatusHearNoRecordings, dialog.StatusText);
            Assert.Empty(doubles.Listened);
            Assert.False(dialog.IsPlayingRecordings);
        }, seconds: 60);
    }

    [Fact]
    public void PlayRecordings_PlaysEveryRecordingInTheOrderOfTheVideo_ShowsTheTimeOfTheVideo_AndTakesThePictureToEach()
    {
        var video = Video();
        if (video is null)
            return;

        var (environment, doubles) = Env();
        Ui.Run(() => Create(video, environment), async form =>
        {
            var dialog = (VoiceOverDialog)form;
            await Opened(dialog);
            var late = PutRecording(dialog, "00-05-00.000 - 00-05-10.000.mp3");
            var first = PutRecording(dialog, "00-00-10.000 - 00-00-20.000.mp3");
            var middle = PutRecording(dialog, "00-01-00.000 - 00-01-04.000.wav");
            await dialog.SeekAsync(1); // the player is there
            var preview = doubles.Preview!;
            dialog.FillMicrophones(); // the buttons look again (what opening the list does)
            Assert.True(dialog.PlayRecordingsButton.Enabled);

            await dialog.PlayRecordingsAsync();

            Assert.True(dialog.IsPlayingRecordings);
            Assert.Equal(0, dialog.PlayingIndex);
            Assert.Equal([first], doubles.Listened.Select(l => l.File)); // the first of the video, not the first that was made
            Assert.True(doubles.Listened[0].Playing);
            Assert.Equal(VoiceOverStrings.RecordPlayStop, dialog.PlayRecordingsButton.Text);
            Assert.True(dialog.PlayRecordingsButton.Enabled, "pressed again, it stops");
            Assert.False(dialog.IsListening, "it is not the Audio that plays");
            Assert.False(dialog.RecordPlayButton.Enabled, "the Audio is not played at the same time");
            Assert.False(dialog.HearRecordingsButton.Enabled, "nor are the recordings turned into words meanwhile");
            Assert.True(dialog.RecordButton.Enabled, "and the window is not locked: a recording can still be begun");
            Assert.Equal(string.Format(VoiceOverStrings.StatusPlayingRecordingFormat, 1, 3, "0:10", "0:20"), dialog.StatusText);
            Assert.Equal(10000L, preview.Shown[^1]); // the picture is where the voice belongs

            doubles.Listened[0].Position = TimeSpan.FromSeconds(2.5);
            Assert.True(await Ui.Until(() => dialog.RecordTimeLabel.Text == "0:12", 10000), "the label tells the time of the VIDEO that is heard: 10 s and 2.5 s in");

            doubles.Listened[0].End(); // it is heard to its end: the next follows
            Assert.True(await Ui.Until(() => doubles.Listened.Count == 2, 10000));
            Assert.True(doubles.Listened[0].Disposed);
            Assert.Equal(middle, doubles.Listened[1].File);
            Assert.Equal(1, dialog.PlayingIndex);
            Assert.Equal(string.Format(VoiceOverStrings.StatusPlayingRecordingFormat, 2, 3, "1:00", "1:04"), dialog.StatusText);
            Assert.Equal(60000L, preview.Shown[^1]);
            Assert.True(dialog.IsPlayingRecordings);

            doubles.Listened[1].End();
            Assert.True(await Ui.Until(() => doubles.Listened.Count == 3, 10000));
            Assert.Equal(late, doubles.Listened[2].File);

            doubles.Listened[2].End(); // the last
            Assert.True(await Ui.Until(() => !dialog.IsPlayingRecordings, 10000));
            Assert.Equal(string.Format(VoiceOverStrings.StatusPlayedRecordingsFormat, 3), dialog.StatusText);
            Assert.Equal(VoiceOverStrings.RecordPlayPieces, dialog.PlayRecordingsButton.Text);
            Assert.True(dialog.PlayRecordingsButton.Enabled);
            Assert.True(dialog.HearRecordingsButton.Enabled);
            Assert.All(doubles.Listened, l => Assert.True(l.Disposed));
            Assert.Equal("0:00", dialog.RecordTimeLabel.Text);
            Assert.Equal(3, doubles.Listened.Count); // nothing more was opened
        }, seconds: 120);
    }

    [Fact]
    public void PlayRecordings_PressedAgain_StopsAtOnce_AndWhatTheStoppedSoundDoesLaterChangesNothing()
    {
        var video = Video();
        if (video is null)
            return;

        var (environment, doubles) = Env();
        Ui.Run(() => Create(video, environment), async form =>
        {
            var dialog = (VoiceOverDialog)form;
            await Opened(dialog);
            PutRecording(dialog, "00-00-10.000 - 00-00-20.000.mp3");
            PutRecording(dialog, "00-00-30.000 - 00-00-40.000.mp3");
            dialog.FillMicrophones();

            await dialog.PlayRecordingsAsync();
            var playing = doubles.Listened[0];
            await dialog.PlayRecordingsAsync(); // pressed again

            Assert.False(dialog.IsPlayingRecordings);
            Assert.False(playing.Playing);
            Assert.True(playing.Disposed);
            Assert.Equal(1, playing.Stops);
            Assert.Equal(VoiceOverStrings.RecordPlayPieces, dialog.PlayRecordingsButton.Text);
            Assert.True(dialog.PlayRecordingsButton.Enabled);

            playing.End(); // a sound that was already stopped says it ended
            await Task.Delay(300);
            Assert.Single(doubles.Listened); // the second recording is not started by it
            Assert.False(dialog.IsPlayingRecordings);

            await dialog.PlayRecordingsAsync(); // and they can be played again, from the first
            Assert.Equal(2, doubles.Listened.Count);
            Assert.EndsWith("00-00-10.000 - 00-00-20.000.mp3", doubles.Listened[1].File);
        }, seconds: 120);
    }

    [Fact]
    public void PlayRecordings_DoesNotRunWhileTheAudioPlays_AndTheAudioDoesNotWhileTheyArePlayed()
    {
        var video = Video();
        if (video is null)
            return;

        var sound = SomeSound();
        var (environment, doubles) = Env();
        Ui.Run(() => Create(video, environment), async form =>
        {
            var dialog = (VoiceOverDialog)form;
            await Opened(dialog);
            PutRecording(dialog, "00-00-10.000 - 00-00-20.000.mp3");
            dialog.AskAudioPath = (_, _, _) => sound;
            dialog.BrowseAudio();

            await dialog.PlayRecordingAsync();
            Assert.True(dialog.IsListening);
            Assert.False(dialog.PlayRecordingsButton.Enabled, "one sound at a time");
            Assert.False(dialog.HearRecordingsButton.Enabled);
            await dialog.PlayRecordingAsync();
            Assert.True(dialog.PlayRecordingsButton.Enabled);

            await dialog.PlayRecordingsAsync();
            Assert.True(dialog.IsPlayingRecordings);
            Assert.False(dialog.IsListening); // it is not the Audio that plays
            Assert.False(dialog.RecordPlayButton.Enabled);
            Assert.Equal(VoiceOverStrings.RecordPlay, dialog.RecordPlayButton.Text);
        }, seconds: 120);
    }

    [Fact]
    public void BeginningARecording_EndsPlayingTheRecordings_AndSoDoesClosingTheWindow()
    {
        var video = Video();
        if (video is null)
            return;

        var (environment, doubles) = Env();
        Ui.Run(() => Create(video, environment), async form =>
        {
            var dialog = (VoiceOverDialog)form;
            await Opened(dialog);
            PutRecording(dialog, "00-00-10.000 - 00-00-20.000.mp3");
            dialog.FillMicrophones();
            await dialog.PlayRecordingsAsync();
            var playing = doubles.Listened[0];

            await dialog.RecordAsync(); // a new voice is wanted

            Assert.False(dialog.IsPlayingRecordings);
            Assert.True(playing.Disposed);
            Assert.False(dialog.PlayRecordingsButton.Enabled, "nothing is played while a voice is recorded");
            Assert.False(dialog.HearRecordingsButton.Enabled, "nor turned into words");
            dialog.PauseRecording();
            await dialog.StopRecordingAsync(); // nothing was said
            await dialog.PlayRecordingsAsync();
            var again = doubles.Listened[^1];
            Assert.True(again.Playing);

            dialog.CloseButton.PerformClick(); // the window goes away while they are played
            await Task.CompletedTask;
        }, seconds: 120);

        Assert.True(doubles.Listened[^1].Disposed, "the sound is let go of when the window goes");
    }

    [Fact]
    public void ARecordingThatCannotBeOpened_IsSaid_AndTheRestAreNotPlayed()
    {
        var video = Video();
        if (video is null)
            return;

        var (environment, doubles) = Env();
        doubles.ListenFails = new VoiceOverException("no speakers (pretend)", VoiceOverFailure.SoundFailed);
        Ui.Run(() => Create(video, environment), async form =>
        {
            var dialog = (VoiceOverDialog)form;
            await Opened(dialog);
            PutRecording(dialog, "00-00-10.000 - 00-00-20.000.mp3");
            PutRecording(dialog, "00-00-30.000 - 00-00-40.000.mp3");
            dialog.FillMicrophones();

            await dialog.PlayRecordingsAsync();

            Assert.False(dialog.IsPlayingRecordings);
            Assert.Equal(string.Format(VoiceOverStrings.FailListenFormat, "no speakers (pretend)"), dialog.StatusText);
            Assert.True(dialog.PlayRecordingsButton.Enabled, "it can be tried again");
            Assert.Equal(VoiceOverStrings.RecordPlayPieces, dialog.PlayRecordingsButton.Text);
        }, seconds: 120);
    }

    [Fact]
    public void HearRecordings_StopsThePlayingOfTheRecordings_BeforeItReadsThem()
    {
        var video = Video();
        if (video is null || TestFfmpeg.Path is null)
            return;

        var (environment, doubles) = Env();
        using var _ = TestFfmpeg.Use();
        Ui.Run(() => Create(video, environment), async form =>
        {
            var dialog = await HeardDialog((VoiceOverDialog)form);
            doubles.Recognizer.Words = [new Word("said", 0.3, 0.5)];
            await RecordedPiece(dialog, doubles, 0, 1.0);
            await dialog.PlayRecordingsAsync();
            var playing = doubles.Listened[^1];
            Assert.True(dialog.IsPlayingRecordings);
            Assert.False(dialog.HearRecordingsButton.Enabled, "while they are played the button is off: Stop them first");

            await dialog.PlayRecordingsAsync(); // stopped
            Assert.True(await dialog.HearRecordingsAsync(), dialog.StatusText);

            Assert.True(playing.Disposed);
            Assert.Equal("said", dialog.Script!.Lines[0].Recorded);
        }, seconds: 240);
    }

    [Fact]
    public void ThePlayRecordingsButton_IsInTheRecordRow_AfterPlay_AndHearRecordingsIsInTheFirstStep_BesideHearAudio_AndTheyFitTheSmallestWindow()
    {
        var (environment, _) = Env();
        Ui.Run(() => Create(null, environment), async form =>
        {
            var dialog = (VoiceOverDialog)form;
            dialog.ClientSize = new Size(Math.Min(dialog.MinimumSize.Width, dialog.ClientSize.Width), dialog.ClientSize.Height);
            dialog.PerformLayout();

            // The Record row: after Play, before the time
            var row = dialog.MicrophoneCombo.Parent!;
            Assert.Same(row, dialog.PlayRecordingsButton.Parent);
            Assert.True(dialog.PlayRecordingsButton.Left > dialog.RecordPlayButton.Left, "after Play");
            Assert.True(dialog.RecordTimeLabel.Left > dialog.PlayRecordingsButton.Left, "and before the time");
            Assert.False(dialog.PlayRecordingsButton.Enabled, "there are no recordings yet");
            Assert.NotNull(dialog.PlayRecordingsButton.Image);
            Assert.Equal(VoiceOverStrings.RecordPlayPieces, dialog.PlayRecordingsButton.Text);
            foreach (Control control in row.Controls)
                Assert.True(row.ClientRectangle.Contains(control.Bounds), $"{control.Name}{control.GetType().Name} is inside the row at the smallest window");

            // The first step: Hear Audio, and Hear recordings beside it
            Assert.Equal(VoiceOverStrings.Listen, dialog.ListenButton.Text);
            Assert.Equal(VoiceOverStrings.RecordHear, dialog.HearRecordingsButton.Text);
            Assert.Same(dialog.ListenButton.Parent, dialog.HearRecordingsButton.Parent);
            Assert.True(dialog.HearRecordingsButton.Left > dialog.ListenButton.Left, "after Hear Audio");
            Assert.False(dialog.HearRecordingsButton.Enabled, "there are no recordings yet");
            var line = dialog.ListenButton.Parent!;
            foreach (Control control in line.Controls)
                Assert.True(line.Parent!.ClientRectangle.Right >= line.Left + control.Right, $"{control.Name}{control.GetType().Name} ends inside the column of the steps ({line.Left + control.Right} of {line.Parent.ClientRectangle.Right})");
            Assert.False(string.IsNullOrWhiteSpace(VoiceOverStrings.HintRecordHear));
            Assert.False(string.IsNullOrWhiteSpace(VoiceOverStrings.HintRecordPlayPieces));
            Assert.False(string.IsNullOrWhiteSpace(VoiceOverStrings.HintRecordedColumn));
            await Task.CompletedTask;
        }, seconds: 60);
    }

    // ── The box of the FilmCraft group ──────────────────────────────────────

    [Fact]
    public void TheRecordingsCheck_IsInTheFilmCraftGroup_OffByDefault_AndKeptBetweenTwoUses()
    {
        var (environment, _) = Env();
        Ui.Run(() => Create(null, environment, settings: new VoiceOverSettings()), async form =>
        {
            var dialog = (VoiceOverDialog)form;

            Assert.False(dialog.RecordingsCheck.Checked);
            Assert.Equal(VoiceOverStrings.CheckRecordings, dialog.RecordingsCheck.Text);
            Assert.Same(dialog.MakeVideoButton.Parent!.Parent, dialog.RecordingsCheck.Parent!.Parent); // with FilmCraft's own things
            Assert.True(dialog.RecordingsCheck.Parent!.Top < dialog.MakeVideoButton.Parent!.Top, "above the buttons that make the video");
            Assert.True(dialog.RecordingsCheck.Enabled);

            dialog.RecordingsCheck.Checked = true;
            dialog.CloseButton.PerformClick();
            await Task.CompletedTask;
        });

        Assert.True(VoiceOverSettings.Load(SettingsFile).RecordingsAtTheirTimes);

        Ui.Run(() => Create(null, environment, settings: VoiceOverSettings.Load(SettingsFile)), async form =>
        {
            Assert.True(((VoiceOverDialog)form).RecordingsCheck.Checked);
            await Task.CompletedTask;
        });
    }

    [Fact]
    public void SaveProject_LaysTheRecordingsAtTheirTimes_InTheOrderTheyWereMade_WhenTheBoxIsOn_AndSaysHowMany()
    {
        var video = Video();
        if (video is null)
            return;

        var (environment, doubles) = Env();
        using var _ = TestFfmpeg.Use();
        Ui.Run(() => Create(video, environment, settings: new VoiceOverSettings { Engine = "tone", FilmCraftPath = FakeProgram(), RecordingsAtTheirTimes = true }), async form =>
        {
            var dialog = await HeardDialog((VoiceOverDialog)form);
            Assert.True(await dialog.VoiceAsync());
            var later = PutRecording(dialog, "00-00-05.000 - 00-00-08.000.mp3", new DateTime(2026, 12, 5, 12, 0, 0, DateTimeKind.Utc));
            var earlier = PutRecording(dialog, "00-00-40.000 - 00-00-45.000.mp3", new DateTime(2026, 12, 5, 11, 0, 0, DateTimeKind.Utc));

            Assert.True(await dialog.SaveProjectAsync(), dialog.StatusText);

            Assert.Equal(new[] { dialog.Work!.Video, dialog.Work.VoicePath, earlier, later }.Select(Path.GetFullPath), doubles.Film.ImportedFiles.Select(Path.GetFullPath));
            Assert.Equal(["file.newSequenceFromClip", "timeline.place", "timeline.place", "timeline.place", "timeline.setTrack", "captions.import", "file.saveAs"], doubles.Film.Commands);
            Assert.EndsWith(" " + string.Format(VoiceOverStrings.StatusRecordingsLaidFormat, 2), dialog.StatusText);

            // With the box off the project is what it was
            dialog.RecordingsCheck.Checked = false;
            doubles.Film.Commands.Clear();
            doubles.Film.ImportedFiles.Clear();
            Assert.True(await dialog.SaveProjectAsync(), dialog.StatusText);
            Assert.Equal(2, doubles.Film.ImportedFiles.Count);
            Assert.Equal(["file.newSequenceFromClip", "timeline.place", "timeline.setTrack", "captions.import", "file.saveAs"], doubles.Film.Commands);
            Assert.DoesNotContain(VoiceOverStrings.StatusRecordingsLaidFormat.Replace("{0}", "2"), dialog.StatusText);
        }, seconds: 240);
    }

    [Fact]
    public void MakeVideo_WithRecordings_GivesThemToFilmCraft_AlsoWhenTheSoundOfTheVideoIsTakenAway()
    {
        var video = Video();
        if (video is null)
            return;

        var (environment, doubles) = Env();
        using var _ = TestFfmpeg.Use();
        Ui.Run(() => Create(video, environment, settings: new VoiceOverSettings { Engine = "tone", FilmCraftPath = FakeProgram(), Original = OriginalSound.Mute, RecordingsAtTheirTimes = true }), async form =>
        {
            var dialog = await HeardDialog((VoiceOverDialog)form);
            Assert.True(await dialog.VoiceAsync());
            var piece = PutRecording(dialog, "00-00-05.000 - 00-00-08.000.mp3");

            Assert.True(await dialog.MakeVideoAsync(), dialog.StatusText);

            Assert.Equal([3], doubles.Film.Imported);
            Assert.Equal(Path.GetFullPath(piece), Path.GetFullPath(doubles.Film.ImportedFiles[^1]));
            Assert.EndsWith(" " + string.Format(VoiceOverStrings.StatusRecordingsLaidFormat, 1), dialog.StatusText);
        }, seconds: 240);
    }

    // ── Where the player says the video is ──────────────────────────────────

    [Theory]
    [InlineData(0, true, 42000, -1, 99999, 42000)] // opened at 42 s and the engine still says 0: it is at 42 s for whoever asks
    [InlineData(41900, true, 42000, -1, 99999, 41900)] // near enough: the engine's own word
    [InlineData(5000, false, 42000, -1, 99999, 5000)] // a video that is not opening is where the engine says
    [InlineData(5000, false, 0, 30000, 200, 30000)] // moved by hand 0.2 s ago, and the engine has not got there yet
    [InlineData(30100, false, 0, 30000, 200, 30100)] // it has
    [InlineData(5000, false, 0, 30000, 1500, 5000)] // moved long ago and then played on: the engine's word
    [InlineData(5000, false, 0, -1, 0, 5000)] // never moved
    public void ThePlaceTheVideoIsAt_IsWhereItWasSent_UntilTheEngineHasGotThere(long engine, bool opening, long openedAt, long target, long sinceMs, long expected)
    {
        Assert.Equal(expected, VideoPlayerPanel.ReportedTime(engine, opening, openedAt, target, sinceMs));
    }
}
