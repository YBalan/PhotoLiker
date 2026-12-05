using System.Reflection;
using System.Text.Json;
using PhotoLiker.VoiceOver;

namespace PhotoLikerUI.Tests;

/// <summary>
/// The columns Said and Recorded of the script (Recorded is right after Said; each has a box in its heading that turns it off: greyed, not typed in, and not read when the lines are translated; a line with nothing
/// in Said is translated from Recorded), and the preloader that covers the window while the video and what goes with it are read.
/// </summary>
public sealed partial class VoiceOverDialogTests
{
    // A service that answers as asked ("EN: " before every text); the systems and the texts of what it was asked are kept
    private static Func<string, string, CancellationToken, Task<string>> Answering(List<(string System, string[] Texts)> asked) => (system, user, token) =>
    {
        var items = JsonSerializer.Deserialize<List<Dictionary<string, JsonElement>>>(user)!;
        asked.Add((system, [.. items.Select(i => i["text"].GetString()!)]));
        return Task.FromResult(JsonSerializer.Serialize(items.Select(i => new { id = i["id"].GetInt32(), text = "EN: " + i["text"].GetString() })));
    };

    // The dialog after the video was heard and the person said "said" over the first line (Hear recordings), so that the column Recorded is there
    private async Task<VoiceOverDialog> WithRecordedWords(VoiceOverDialog form, Doubles doubles)
    {
        var dialog = await HeardDialog(form);
        doubles.Recognizer.Words = [new Word("said", 0.3, 0.5)];
        await RecordedPiece(dialog, doubles, 0, 1.0);
        Assert.True(await dialog.HearRecordingsAsync(), dialog.StatusText);
        Assert.Equal(["said", ""], dialog.Script!.Lines.Select(l => l.Recorded));
        return dialog;
    }

    private static void ClickHeader(VoiceOverDialog dialog, string column, int x, MouseButtons button = MouseButtons.Left)
    {
        var method = typeof(DataGridView).GetMethod("OnColumnHeaderMouseClick", BindingFlags.Instance | BindingFlags.NonPublic)!;
        var index = dialog.ScriptGrid.Columns[column]!.Index;
        method.Invoke(dialog.ScriptGrid, [new DataGridViewCellMouseEventArgs(index, -1, x, 5, new MouseEventArgs(button, 1, x, 5, 0))]);
    }

    // ── The order, the boxes ────────────────────────────────────────────────

    [Fact]
    public void TheColumnRecorded_IsRightAfterSaid_AndBeforeToSay_AndIsCalledRecorded()
    {
        var (environment, _) = Env();
        Ui.Run(() => Create(null, environment), async form =>
        {
            var dialog = (VoiceOverDialog)form;

            Assert.Equal(["Play", "Start", "End", "Speaker", "Text", "Recorded", "Spoken"], dialog.ScriptGrid.Columns.Cast<DataGridViewColumn>().OrderBy(c => c.DisplayIndex).Select(c => c.Name));
            Assert.Equal("Recorded", dialog.ScriptGrid.Columns["Recorded"]!.HeaderText);
            Assert.Equal(VoiceOverStrings.ColumnRecorded, dialog.ScriptGrid.Columns["Recorded"]!.HeaderText);
            Assert.False(dialog.ScriptGrid.Columns["Recorded"]!.Visible, "it is there once there are words in it");
            Assert.False(string.IsNullOrWhiteSpace(dialog.ScriptGrid.Columns["Text"]!.ToolTipText));
            await Task.CompletedTask;
        }, seconds: 60);
    }

    [Fact]
    public void WhenTheRecordedWordsAreHeard_TheColumnShowsRightAfterSaid_WithItsWordsInIt()
    {
        var video = Video();
        if (video is null || TestFfmpeg.Path is null)
            return;

        var (environment, doubles) = Env();
        using var _ = TestFfmpeg.Use();
        Ui.Run(() => Create(video, environment), async form =>
        {
            var dialog = await WithRecordedWords((VoiceOverDialog)form, doubles);

            var visible = dialog.ScriptGrid.Columns.Cast<DataGridViewColumn>().Where(c => c.Visible).OrderBy(c => c.DisplayIndex).Select(c => c.Name);
            Assert.Equal(["Play", "Start", "End", "Speaker", "Text", "Recorded", "Spoken"], visible);
            Assert.Equal("said", dialog.ScriptGrid.Rows[0].Cells["Recorded"].Value);
            Assert.Equal("said", dialog.ScriptGrid.Rows[0].Cells[dialog.ScriptGrid.Columns["Text"]!.Index + 1].Value); // the cell after Said is Recorded
            AssertGridShowsScript(dialog);
        }, seconds: 240);
    }

    [Fact]
    public void TheBoxInTheHeadingOfSaid_TurnsTheColumnOff_Greyed_NotTypedIn_KeptWithTheScript_AndUndoBringsItBack()
    {
        var video = Video();
        if (video is null)
            return;

        var (environment, _) = Env();
        using var _ = TestFfmpeg.Use();
        Ui.Run(() => Create(video, environment), async form =>
        {
            var dialog = await HeardDialog((VoiceOverDialog)form);
            var said = dialog.ScriptGrid.Columns["Text"]!;
            Assert.True(dialog.ColumnUsed("Text"));
            Assert.False(said.ReadOnly);
            Assert.Equal(Color.Empty, said.DefaultCellStyle.ForeColor);

            ClickHeader(dialog, "Text", 8); // the box

            Assert.False(dialog.ColumnUsed("Text"));
            Assert.True(dialog.Script!.SaidOff);
            Assert.True(said.ReadOnly, "an off column is not typed in");
            Assert.NotEqual(Color.Empty, said.DefaultCellStyle.ForeColor);
            Assert.NotEqual(Color.Empty, said.DefaultCellStyle.BackColor);
            Assert.False(dialog.ScriptGrid.Columns["Spoken"]!.ReadOnly, "the others are as they were");
            Assert.True(dialog.Script.SaidOff && !dialog.Script.RecordedOff);
            Assert.Equal(string.Format(VoiceOverStrings.StatusColumnOffFormat, VoiceOverStrings.ColumnText), dialog.StatusText);
            Assert.True(Script.Load(dialog.Work!.ScriptPath)!.SaidOff, "it is kept with the script");
            Assert.True(dialog.UndoLinesButton.Enabled);
            Assert.Equal(["Привіт, це Лена.", "Добрий день."], dialog.Script.Lines.Select(l => l.Text)); // what was said is not touched

            ClickHeader(dialog, "Text", 60); // anywhere else in the heading does nothing
            Assert.False(dialog.ColumnUsed("Text"));

            Assert.True(dialog.UndoCorrection()); // taken back

            Assert.True(dialog.ColumnUsed("Text"));
            Assert.False(dialog.Script!.SaidOff);
            Assert.False(dialog.ScriptGrid.Columns["Text"]!.ReadOnly);
            Assert.Equal(Color.Empty, dialog.ScriptGrid.Columns["Text"]!.DefaultCellStyle.ForeColor);
            Assert.False(Script.Load(dialog.Work!.ScriptPath)!.SaidOff);
        }, seconds: 180);
    }

    [Fact]
    public void ARecordedColumnThatIsOff_IsGreyedToo_StaysOffWhenTheWindowIsOpenedAgain_AndTheRightButtonOffersTheSameSwitch()
    {
        var video = Video();
        if (video is null || TestFfmpeg.Path is null)
            return;

        var (environment, doubles) = Env();
        using var _ = TestFfmpeg.Use();
        string? work = null;
        Ui.Run(() => Create(video, environment), async form =>
        {
            var dialog = await WithRecordedWords((VoiceOverDialog)form, doubles);
            work = dialog.Work!.ScriptPath;
            var recorded = dialog.ScriptGrid.Columns["Recorded"]!;

            Assert.True(dialog.SetColumnUsed("Recorded", false));

            Assert.True(dialog.Script!.RecordedOff);
            Assert.True(recorded.ReadOnly);
            Assert.True(recorded.Visible, "it is still there: greyed, with its words");
            Assert.Equal("said", dialog.ScriptGrid.Rows[0].Cells["Recorded"].Value);
            Assert.True(dialog.SetColumnUsed("Recorded", false), "nothing changes when it is turned off again");
            Assert.False(dialog.SetColumnUsed("Spoken", false), "only the two columns of words can be turned off");
            Assert.False(dialog.SetColumnUsed("Nothing", false));
        }, seconds: 240);

        // The next time the window is opened on this video the column is off still
        Ui.Run(() => Create(video, environment), async form =>
        {
            var dialog = (VoiceOverDialog)form;
            await Opened(dialog);

            Assert.True(await Ui.Until(() => dialog.Script is not null, 90000));
            Assert.Equal(work, dialog.Work!.ScriptPath);
            Assert.False(dialog.ColumnUsed("Recorded"));
            Assert.True(dialog.ScriptGrid.Columns["Recorded"]!.ReadOnly);
            Assert.True(dialog.ScriptGrid.Columns["Recorded"]!.Visible);
            Assert.True(dialog.ColumnUsed("Text"));
        }, seconds: 120);
    }

    [Fact]
    public void ThePictureOfTheHeading_ShowsTheBox_TickedWhileTheColumnIsUsedAndEmptyWhenItIsOff()
    {
        var video = Video();
        if (video is null)
            return;

        var (environment, _) = Env();
        using var _ = TestFfmpeg.Use();
        Ui.Run(() => Create(video, environment), async form =>
        {
            var dialog = Roomy(await HeardDialog((VoiceOverDialog)form));
            var grid = dialog.ScriptGrid;
            var cell = grid.GetCellDisplayRectangle(grid.Columns["Text"]!.Index, -1, false);
            Assert.True(cell.Left >= 0 && cell.Width >= HeaderBoxPixels && cell.Right <= grid.Width && cell.Height > 0, $"the heading of Said is in view on this screen: {cell} of {grid.Size}");
            Bitmap Picture()
            {
                using var whole = new Bitmap(grid.Width, grid.Height);
                grid.DrawToBitmap(whole, new Rectangle(0, 0, grid.Width, grid.Height));
                return whole.Clone(new Rectangle(cell.Left, cell.Top, HeaderBoxPixels, cell.Height), whole.PixelFormat);
            }

            using var used = Picture();
            Assert.True(dialog.SetColumnUsed("Text", false));
            using var off = Picture();

            var differ = 0;
            for (var x = 0; x < used.Width; x++)
            {
                for (var y = 0; y < used.Height; y++)
                {
                    if (used.GetPixel(x, y) != off.GetPixel(x, y))
                        differ++;
                }
            }

            Assert.True(differ > 5, $"the box at the left of the heading looks different when the column is off ({differ} pixels differ)");
        }, seconds: 180);
    }

    private const int HeaderBoxPixels = 24; // the width of the box at the left of a heading (see HeaderBoxWidth)

    [Fact]
    public void TheHeadingBox_IsOnlyInTheFirstPixelsOfTheHeading()
    {
        Assert.True(VoiceOverDialog.InHeaderBox(0));
        Assert.True(VoiceOverDialog.InHeaderBox(23));
        Assert.False(VoiceOverDialog.InHeaderBox(24));
        Assert.False(VoiceOverDialog.InHeaderBox(-1));
    }

    [Fact]
    public void ACellOfAColumnThatIsOff_CannotBeTypedIn_AndTheOthersCan()
    {
        var video = Video();
        if (video is null)
            return;

        var (environment, _) = Env();
        using var _ = TestFfmpeg.Use();
        Ui.Run(() => Create(video, environment), async form =>
        {
            var dialog = await HeardDialog((VoiceOverDialog)form);
            Assert.True(dialog.SetColumnUsed("Text", false));

            dialog.ScriptGrid.CurrentCell = dialog.ScriptGrid.Rows[0].Cells["Text"];
            Assert.False(dialog.ScriptGrid.BeginEdit(false), "Said is off");
            dialog.ScriptGrid.CurrentCell = dialog.ScriptGrid.Rows[0].Cells["Spoken"];
            Assert.True(dialog.ScriptGrid.BeginEdit(false), "To say is not");
            dialog.ScriptGrid.EndEdit();

            // The grid is made read only while a step works and free again after it: the column that is off stays off
            await dialog.TranslateAsync(); // there is no service picked here: it says so
            Assert.True(dialog.ScriptGrid.Columns["Text"]!.ReadOnly);
            Assert.False(dialog.ScriptGrid.Columns["Spoken"]!.ReadOnly);
        }, seconds: 180);
    }

    // ── What is translated from ─────────────────────────────────────────────

    [Fact]
    public void Translate_TakesWhatWasRecorded_ForALineWithNothingInSaid_AndTellsTheLanguageOfTheRecording()
    {
        var video = Video();
        if (video is null)
            return;

        var asked = new List<(string System, string[] Texts)>();
        var (environment, _) = Env(chat: Answering(asked));
        using var _ = TestFfmpeg.Use();
        Ui.Run(() => Create(video, environment, settings: new VoiceOverSettings { Engine = "tone", TargetLanguage = "en" }), async form =>
        {
            var dialog = await HeardDialog((VoiceOverDialog)form);
            Type(dialog, 1, "Text", ""); // nothing was said in the video on the second line
            Type(dialog, 1, "Recorded", "recorded words");
            dialog.Script!.RecordedLanguage = "fr";

            Assert.True(await dialog.TranslateAsync(), dialog.StatusText);

            Assert.Equal(["EN: Привіт, це Лена.", "EN: recorded words"], dialog.Script.Lines.Select(l => l.Spoken));
            Assert.Equal("EN: recorded words", dialog.ScriptGrid.Rows[1].Cells["Spoken"].Value);
            Assert.Equal(2, asked.Count); // the two languages are asked for on their own
            Assert.Contains("Ukrainian into English", asked[0].System);
            Assert.Contains("from French into English", asked[1].System);
            Assert.Equal(["recorded words"], asked[1].Texts);
            Assert.Equal("", dialog.Script.Lines[1].Text); // Said is not filled from Recorded: only the translation is made from it
            Assert.Equal(string.Format(VoiceOverStrings.StatusTranslatedFormat, 2, "English (en)"), dialog.StatusText);
        }, seconds: 180);
    }

    [Fact]
    public void Translate_DoesNotReadAColumnThatIsOff_AndSaysSoWhenBothAreOff()
    {
        var video = Video();
        if (video is null)
            return;

        var asked = new List<(string System, string[] Texts)>();
        var (environment, _) = Env(chat: Answering(asked));
        using var _ = TestFfmpeg.Use();
        Ui.Run(() => Create(video, environment, settings: new VoiceOverSettings { Engine = "tone", TargetLanguage = "en" }), async form =>
        {
            var dialog = await HeardDialog((VoiceOverDialog)form);
            Type(dialog, 1, "Recorded", "recorded words");

            // Recorded is off: both lines are translated from Said
            Assert.True(dialog.SetColumnUsed("Recorded", false));
            Assert.True(await dialog.TranslateAsync(), dialog.StatusText);
            Assert.Equal(["EN: Привіт, це Лена.", "EN: Добрий день."], dialog.Script!.Lines.Select(l => l.Spoken));
            Assert.DoesNotContain(asked.SelectMany(a => a.Texts), t => t == "recorded words");

            // Said is off: the line that has recorded words is translated from them, the one that has none has nothing to say
            asked.Clear();
            Assert.True(dialog.SetColumnUsed("Recorded", true));
            Assert.True(dialog.SetColumnUsed("Text", false));
            Assert.True(await dialog.TranslateAsync(), dialog.StatusText);
            Assert.Equal(["", "EN: recorded words"], dialog.Script.Lines.Select(l => l.Spoken));
            Assert.Equal(["recorded words"], asked.SelectMany(a => a.Texts));

            // Both are off: nothing to translate, and the service is not asked
            asked.Clear();
            Assert.True(dialog.SetColumnUsed("Recorded", false));
            Assert.False(await dialog.TranslateAsync());
            Assert.Equal(VoiceOverStrings.StatusTranslateNoSource, dialog.StatusText);
            Assert.Empty(asked);
            Pick(dialog, 1);
            Assert.False(await dialog.TranslatePickedAsync());
            Assert.Equal(VoiceOverStrings.StatusTranslateNoText, dialog.StatusText);
            Assert.Empty(asked);
        }, seconds: 240);
    }

    [Fact]
    public void TranslateOneLine_TakesWhatWasRecorded_WhenSaidHasNothing_AndSaysThereIsNothingWhenNeitherHasWords()
    {
        var video = Video();
        if (video is null)
            return;

        var asked = new List<(string System, string[] Texts)>();
        var (environment, _) = Env(chat: Answering(asked));
        using var _ = TestFfmpeg.Use();
        Ui.Run(() => Create(video, environment, settings: new VoiceOverSettings { Engine = "tone", TargetLanguage = "en" }), async form =>
        {
            var dialog = await HeardDialog((VoiceOverDialog)form);
            Type(dialog, 0, "Text", "");
            Pick(dialog, 0);

            Assert.False(await dialog.TranslatePickedAsync());
            Assert.Equal(VoiceOverStrings.StatusTranslateNoText, dialog.StatusText); // nothing in Said, nothing in Recorded
            Assert.Empty(asked);

            Type(dialog, 0, "Recorded", "recorded line");
            Assert.True(await dialog.TranslatePickedAsync(), dialog.StatusText);

            Assert.Equal(["EN: recorded line", ""], dialog.Script!.Lines.Select(l => l.Spoken));
            Assert.Equal(["recorded line"], asked.SelectMany(a => a.Texts));
        }, seconds: 180);
    }

    // ── The preloader ───────────────────────────────────────────────────────

    [Fact]
    public void TheWindow_OpenedWithAVideo_HasThePreloaderUpFromTheFirstMoment_AndTakesItAwayWhenEverythingIsRead()
    {
        var video = Video();
        if (video is null)
            return;

        var (environment, _) = Env();
        using var _ = TestFfmpeg.Use();
        Ui.Run(() =>
        {
            var dialog = Create(video, environment);
            Assert.True(dialog.IsLoading, "it is up before the first picture of the window");
            Assert.Equal(VoiceOverStrings.LoadingVideo, dialog.LoadingText);
            Assert.Equal(DockStyle.Fill, dialog.LoadingPanel.Dock);
            Assert.Equal(0, dialog.Controls.GetChildIndex(dialog.LoadingPanel)); // over the rest of the window
            return dialog;
        }, async form =>
        {
            var dialog = (VoiceOverDialog)form;
            Assert.True(await Ui.Until(() => !dialog.IsLoading, 90000), "it goes when the video is read");
            Assert.False(dialog.LoadingPanel.Visible);
            Assert.NotNull(dialog.VideoPath);
            Assert.True(dialog.InfoText.Length > 0);
        }, seconds: 90);
    }

    [Fact]
    public void TheWindow_OpenedWithNoVideo_HasNoPreloader()
    {
        var (environment, _) = Env();
        Ui.Run(() =>
        {
            var dialog = Create(null, environment);
            Assert.False(dialog.IsLoading);
            return dialog;
        }, async form =>
        {
            Assert.False(((VoiceOverDialog)form).IsLoading);
            await Task.CompletedTask;
        }, seconds: 60);
    }

    [Fact]
    public void AnotherVideoThatIsOpened_PutsThePreloaderUpAgain_WithWhatIsBeingRead_UntilItIsAllThere()
    {
        var video = Video();
        if (video is null)
            return;

        var (environment, _) = Env();
        using var _ = TestFfmpeg.Use();
        Ui.Run(() => Create(null, environment), async form =>
        {
            var dialog = (VoiceOverDialog)form;
            Assert.False(dialog.IsLoading);

            var opening = dialog.OpenVideoAsync(video);

            Assert.True(dialog.IsLoading, "up the moment the video is asked for");
            Assert.Equal(VoiceOverStrings.LoadingVideo, dialog.LoadingText);
            await opening;

            Assert.False(dialog.IsLoading);
            Assert.False(dialog.LoadingPanel.Visible);
            Assert.Equal(video, dialog.VideoPath);
        }, seconds: 90);
    }

    [Fact]
    public void ThePreloader_StaysUpWhileTheScriptAndTheVoicesOfAnEarlierRunAreLoaded_AndGoesWhenTheyAreThere()
    {
        var video = Video();
        if (video is null)
            return;

        var (environment, _) = Env();
        using var _ = TestFfmpeg.Use();
        string? path = null;
        Ui.Run(() => Create(video, environment), async form =>
        {
            var dialog = await HeardDialog((VoiceOverDialog)form);
            path = dialog.VideoPath;
        }, seconds: 120);

        // A second window on the same video has a script to load, and the voices to list for it
        Ui.Run(() => Create(video, environment), async form =>
        {
            var dialog = (VoiceOverDialog)form;
            Assert.True(dialog.IsLoading);

            Assert.True(await Ui.Until(() => !dialog.IsLoading, 90000));
            Assert.Equal(2, dialog.Script?.Lines.Count); // the script is there when the cover goes
            Assert.Equal(path, dialog.VideoPath);
            Assert.NotEmpty(dialog.Voices); // and the voices of the engine, listed for it
        }, seconds: 120);
    }
}
