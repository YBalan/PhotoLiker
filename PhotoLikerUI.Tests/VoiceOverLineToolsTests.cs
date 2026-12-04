using System.ComponentModel;
using System.Diagnostics;
using System.Reflection;
using System.Text;
using PhotoLiker.VoiceOver;

namespace PhotoLikerUI.Tests;

/// <summary>
/// The tools for many lines at once and for the time, in the Computer voice window: a text that is pasted, the lines that are picked together, the speaker of each line, the times (spread, moved, stretched, taken from
/// the player), the voice that is fitted to the time, the subtitles inside a video, and the strip of the lines in the time of the video.
/// </summary>
public sealed partial class VoiceOverDialogTests
{
    // Ten seconds with no sound: a text is written for it
    private string? TenSeconds() => SilentVideo("ten.mp4", seconds: 10);

    // Five lines of two seconds each over the ten seconds, as the window makes them of a pasted text
    private static async Task<VoiceOverDialog> FiveLines(VoiceOverDialog dialog)
    {
        await Opened(dialog);
        dialog.AskPasteText = offer => new PasteTextRequest(["One.", "Two.", "Three.", "Four.", "Five."], offer.Speaker, 0, 10, 0, false, false);
        Assert.True(dialog.PasteText());
        Assert.Equal(5, dialog.ScriptGrid.Rows.Count);
        return dialog;
    }

    // Picks these lines together (the first is the one that is current), as a person does with the keys or the mouse
    private static void SelectRows(VoiceOverDialog dialog, params int[] rows)
    {
        dialog.PickRow(rows[0]);
        dialog.ScriptGrid.ClearSelection();
        foreach (var row in rows)
            dialog.ScriptGrid.Rows[row].Selected = true;
    }

    // The play buttons of the speakers (the x that takes a speaker away is another kind of button, with its own rules)
    private static IEnumerable<Button> SampleButtons(VoiceOverDialog dialog) => dialog.SpeakersPanel.Controls.OfType<Button>().Where(b => !b.Name.StartsWith("SpeakerRemove", StringComparison.Ordinal));

    // The x at the end of the row of a speaker
    private static Button RemoveButtonOf(VoiceOverDialog dialog, int speaker) => dialog.SpeakersPanel.Controls.OfType<Button>().Single(b => b.Name == $"SpeakerRemove{speaker}");

    private static double[] StartsOf(VoiceOverDialog dialog) => [.. dialog.Script!.Lines.Select(l => l.Start)];

    private static double[] EndsOf(VoiceOverDialog dialog) => [.. dialog.Script!.Lines.Select(l => l.End)];

    private static string[] Words(VoiceOverDialog dialog) => [.. dialog.Script!.Lines.Select(l => l.Text)];

    // ── A text that is pasted ───────────────────────────────────────────

    [Fact]
    public void ATextThatIsPasted_BecomesLinesLaidOverTheTime_AndTheOldOnesAreReplacedAfterAsking_AndUndoBringsThemBack()
    {
        var video = TenSeconds();
        if (video is null)
            return;

        var (environment, _) = Env();
        using var _ = TestFfmpeg.Use();
        Ui.Run(() => Create(video, environment), async form =>
        {
            var dialog = (VoiceOverDialog)form;
            await Opened(dialog);
            Assert.True(dialog.PasteTextButton.Enabled);

            PasteTextOffer? offered = null;
            dialog.AskPasteText = offer =>
            {
                offered = offer;
                return new PasteTextRequest(["One.", "Two.", "Three.", "Four.", "Five."], offer.Speaker, 0, 10, 0, false, false);
            };
            Assert.True(dialog.PasteText());

            Assert.NotNull(offered);
            Assert.Equal(10, offered.VideoSeconds, 1);
            Assert.False(offered.HasLines);
            Assert.Single(offered.Speakers);
            Assert.Equal(["One.", "Two.", "Three.", "Four.", "Five."], Words(dialog));
            Assert.Equal([0, 2, 4, 6, 8], StartsOf(dialog));
            Assert.Equal([2, 4, 6, 8, 10], EndsOf(dialog));
            Assert.NotEmpty(dialog.Script!.Language);
            Assert.Equal(0, dialog.PickedLine);
            Assert.Equal(string.Format(VoiceOverStrings.StatusPastedFormat, 5, "0:00.000", "0:10.000"), dialog.StatusText);
            AssertGridShowsScript(dialog);
            Assert.Equal(Words(dialog), Script.Load(dialog.Work!.ScriptPath)!.Lines.Select(l => l.Text));

            // The lines that there are make the window ask before they are replaced: a no leaves everything as it was
            var questions = new List<string>();
            var answer = false;
            dialog.AskYesNo = question =>
            {
                questions.Add(question);
                return answer;
            };
            dialog.AskPasteText = offer =>
            {
                Assert.True(offer.HasLines);
                return new PasteTextRequest(["Only.", "Two more."], offer.Speaker, 1, 5, 0.5, true, true);
            };
            Assert.False(dialog.PasteText());
            Assert.Equal([string.Format(VoiceOverStrings.ConfirmPasteFormat, 5, 2)], questions);
            Assert.Equal(5, dialog.Script.Lines.Count);

            answer = true;
            Assert.True(dialog.PasteText());
            Assert.Equal(["Only.", "Two more."], Words(dialog));
            Assert.Equal(1, dialog.Script.Lines[0].Start, 3);
            Assert.Equal(5, dialog.Script.Lines[1].End, 3);
            Assert.Equal(0.5, dialog.Script.Lines[1].Start - dialog.Script.Lines[0].End, 3); // the silence that was asked for
            AssertGridShowsScript(dialog);

            // One step back, and the five lines are there again
            Assert.True(dialog.UndoCorrection());
            Assert.Equal(["One.", "Two.", "Three.", "Four.", "Five."], Words(dialog));
            AssertGridShowsScript(dialog);

            // Cancelled: nothing is made
            dialog.AskPasteText = _ => null;
            Assert.False(dialog.PasteText());
            Assert.Equal(5, dialog.Script!.Lines.Count);
        }, seconds: 180);
    }

    [Fact]
    public void ThePasteWindow_CutsTheTextAsAsked_AndGivesItsAnswerToTheWindow()
    {
        var offer = new PasteTextOffer(60, [new VoiceOverDialog.SpeakerChoice(0, "Speaker 1"), new VoiceOverDialog.SpeakerChoice(2, "Olena")], 2, true, false);
        Ui.Run(() => new PasteTextDialog(offer), form =>
        {
            var dialog = (PasteTextDialog)form;
            Assert.Null(dialog.Request); // nothing was answered yet
            Assert.Equal("Olena", dialog.SpeakerCombo.SelectedItem); // the speaker of the picked line is the one that is offered
            Assert.True(dialog.ReplaceCheck.Visible); // there are lines: they may be replaced
            Assert.Equal(Transcript.Format(60), dialog.ToBox.Text); // as long as the video

            // No text: the window says so and makes no request
            Assert.False(dialog.TryBuild(out var none));
            Assert.Null(none);
            Assert.Equal(VoiceOverStrings.PasteNoText, dialog.ProblemLabel.Text);

            // Cut by sentences, then by paragraphs; the count follows
            dialog.TextBox.Text = "First one. Second one.\r\n\r\nNext paragraph.";
            Assert.Equal(string.Format(VoiceOverStrings.PasteCountFormat, 3), dialog.CountLabel.Text);
            dialog.SplitCombo.SelectedIndex = 1;
            Assert.Equal(string.Format(VoiceOverStrings.PasteCountFormat, 2), dialog.CountLabel.Text);
            dialog.SplitCombo.SelectedIndex = 0;

            dialog.FromBox.Text = "0:02";
            dialog.ToBox.Text = "0:08";
            dialog.GapBox.Text = "0.5";
            dialog.ShareCombo.SelectedIndex = 1;
            Assert.True(dialog.TryBuild(out var request));
            Assert.Equal(["First one.", "Second one.", "Next paragraph."], request!.Pieces);
            Assert.Equal((2, 2.0, 8.0, 0.5, false, true), (request.Speaker, request.From, request.To, request.Gap, request.ByLetters, request.Replace));

            // A time that is not a time, or an end before the start: refused, and said
            dialog.ToBox.Text = "soon";
            Assert.False(dialog.TryBuild(out _));
            Assert.Equal(VoiceOverStrings.PasteBadTime, dialog.ProblemLabel.Text);
            dialog.ToBox.Text = "0:01";
            Assert.False(dialog.TryBuild(out _));
            return Task.CompletedTask;
        }, seconds: 30);
    }

    // ── Many lines picked together ──────────────────────────────────────

    [Fact]
    public void LinesThatArePickedTogether_AreJoinedWhenTheyFollowEachOther_AndTakenAwayTogether()
    {
        var video = TenSeconds();
        if (video is null)
            return;

        var (environment, _) = Env();
        using var _ = TestFfmpeg.Use();
        Ui.Run(() => Create(video, environment), async form =>
        {
            var dialog = await FiveLines((VoiceOverDialog)form);

            // Three that follow each other become one, from the start of the first to the end of the last
            SelectRows(dialog, 1, 2, 3);
            Assert.Equal([1, 2, 3], dialog.SelectedLines);
            Assert.True(dialog.MergeLinesButton.Enabled);
            dialog.MergeLines();
            Assert.Equal(3, dialog.Script!.Lines.Count);
            Assert.Equal(2, dialog.Script.Lines[1].Start, 3);
            Assert.Equal(8, dialog.Script.Lines[1].End, 3);
            Assert.Contains("Two.", dialog.Script.Lines[1].Text);
            Assert.Contains("Four.", dialog.Script.Lines[1].Text);
            Assert.Equal(["One.", dialog.Script.Lines[1].Text, "Five."], Words(dialog));
            AssertGridShowsScript(dialog);
            Assert.True(dialog.UndoCorrection()); // one step
            Assert.Equal(["One.", "Two.", "Three.", "Four.", "Five."], Words(dialog));
            AssertGridShowsScript(dialog);

            // Lines that do not follow each other cannot be joined: the window says so and changes nothing
            SelectRows(dialog, 0, 2);
            Assert.False(dialog.MergeLinesButton.Enabled);
            dialog.MergeLines();
            Assert.Equal(VoiceOverStrings.StatusJoinTogether, dialog.StatusText);
            Assert.Equal(5, dialog.Script.Lines.Count);

            // They can be taken away together, though, and the line that follows is picked
            SelectRows(dialog, 1, 3);
            Assert.True(dialog.DeleteLineButton.Enabled);
            dialog.DeleteLine();
            Assert.Equal(["One.", "Three.", "Five."], Words(dialog));
            AssertGridShowsScript(dialog);
            Assert.Equal(1, dialog.PickedLine);
            Assert.Equal(["One.", "Three.", "Five."], Script.Load(dialog.Work!.ScriptPath)!.Lines.Select(l => l.Text));

            Assert.True(dialog.UndoCorrection());
            Assert.Equal(["One.", "Two.", "Three.", "Four.", "Five."], Words(dialog));
            AssertGridShowsScript(dialog);
        }, seconds: 180);
    }

    // ── The speaker of each line ────────────────────────────────────────

    [Fact]
    public void TheSpeakerOfALine_IsPickedFromTheListOfTheGrid_AndASpeakerIsAddedAndTakenAway()
    {
        var video = TenSeconds();
        if (video is null)
            return;

        var (environment, _) = Env();
        using var _ = TestFfmpeg.Use();
        Ui.Run(() => Create(video, environment), async form =>
        {
            var dialog = await FiveLines((VoiceOverDialog)form);
            Assert.True(dialog.AddSpeakerButton.Enabled);
            Assert.Single(dialog.SpeakerChoices);

            // A new speaker: it is in the list, in the speakers' panel (its name box is picked), and a line can be given to them
            Assert.Equal(1, dialog.AddSpeaker());
            Assert.Equal(2, dialog.Script!.Speakers.Count);
            Assert.Equal(2, dialog.SpeakerChoices.Count);
            Assert.Contains(Ui.Controls<TextBox>(dialog.SpeakersPanel), t => t.Name == "SpeakerName1");
            Assert.Equal(string.Format(VoiceOverStrings.StatusSpeakerAddedFormat, dialog.Script.LabelOf(1)), dialog.StatusText);

            Assert.True(RemoveButtonOf(dialog, 1).Enabled); // nobody gave them a line yet
            Assert.False(RemoveButtonOf(dialog, 0).Enabled); // the first says all five
            dialog.ScriptGrid.Rows[2].Cells["Speaker"].Value = 1; // what picking them in the list does
            Assert.Equal([0, 0, 1, 0, 0], dialog.Script.Lines.Select(l => l.Speaker));
            Assert.False(RemoveButtonOf(dialog, 1).Enabled); // now they say a line: the x follows
            Assert.Equal(dialog.Script.LabelOf(1), dialog.ScriptGrid.Rows[2].Cells["Speaker"].FormattedValue);
            Assert.Equal([0, 0, 1, 0, 0], Script.Load(dialog.Work!.ScriptPath)!.Lines.Select(l => l.Speaker));

            // A speaker that says some lines stays: the window tells which one and why
            Assert.False(dialog.RemoveSpeaker(1));
            Assert.Equal(string.Format(VoiceOverStrings.StatusSpeakerBusyFormat, dialog.Script.LabelOf(1)), dialog.StatusText);
            Assert.Equal(2, dialog.Script.Speakers.Count);

            // The lines are given back to the first, and the one who says nothing goes
            dialog.SetSpeakerOf([2], 0);
            Assert.All(dialog.Script.Lines, l => Assert.Equal(0, l.Speaker));
            Assert.True(RemoveButtonOf(dialog, 1).Enabled); // and it follows the lines back
            Assert.True(dialog.RemoveSpeaker(1));
            Assert.Single(dialog.Script.Speakers);
            Assert.Single(dialog.SpeakerChoices);
            Assert.False(dialog.RemoveSpeaker(0)); // the last one cannot go

            // Undo brings the speaker back, and each step is one
            Assert.True(dialog.UndoCorrection());
            Assert.Equal(2, dialog.Script.Speakers.Count);
            AssertGridShowsScript(dialog);
        }, seconds: 180);
    }

    [Fact]
    public void TheSpeakersOfTheGrid_AreCalledInTheLanguageOfTheWindow_UnlessTheyHaveANameOfTheirOwn()
    {
        var video = TenSeconds();
        if (video is null)
            return;

        var (environment, _) = Env();
        using var _ = TestFfmpeg.Use();
        using var ukrainian = PhotoLiker.Core.Loc.Use(PhotoLiker.Core.AppLanguage.Find("ua"));
        var unnamed = string.Format(VoiceOverStrings.SpeakerLabelFormat, 1);
        Assert.NotEqual("Speaker 1", unnamed); // the window speaks Ukrainian now
        Ui.Run(() => Create(video, environment), async form =>
        {
            var dialog = await FiveLines((VoiceOverDialog)form);
            Assert.Equal(unnamed, dialog.ScriptGrid.Rows[0].Cells["Speaker"].FormattedValue);
            Assert.Equal([unnamed], dialog.SpeakerChoices.Select(c => c.Label));

            Ui.Controls<TextBox>(dialog.SpeakersPanel).First(t => t.Name == "SpeakerName0").Text = "Olena";
            Assert.Equal("Olena", dialog.ScriptGrid.Rows[0].Cells["Speaker"].FormattedValue);

            dialog.AddSpeaker();
            Assert.Equal(["Olena", string.Format(VoiceOverStrings.SpeakerLabelFormat, 2)], dialog.SpeakerChoices.Select(c => c.Label));
            Assert.Equal(string.Format(VoiceOverStrings.StatusSpeakerAddedFormat, string.Format(VoiceOverStrings.SpeakerLabelFormat, 2)), dialog.StatusText);
        }, seconds: 120);
    }

    [Fact]
    public void TheMenuOfTheRightButton_GivesTheLinesThatArePickedToASpeaker_OrToANewOne()
    {
        var video = TenSeconds();
        if (video is null)
            return;

        var (environment, _) = Env();
        using var _ = TestFfmpeg.Use();
        Ui.Run(() => Create(video, environment), async form =>
        {
            var dialog = await FiveLines((VoiceOverDialog)form);
            dialog.AddSpeaker();
            var menu = dialog.ScriptGrid.ContextMenuStrip!;
            var opening = typeof(ToolStripDropDown).GetMethod("OnOpening", BindingFlags.Instance | BindingFlags.NonPublic)!;

            SelectRows(dialog, 0, 1);
            opening.Invoke(menu, [new CancelEventArgs()]);
            var speaker = menu.Items.OfType<ToolStripMenuItem>().First(i => i.Text == VoiceOverStrings.MenuSpeaker);
            Assert.True(speaker.Enabled);
            Assert.Equal([dialog.Script!.LabelOf(0), dialog.Script.LabelOf(1), null, VoiceOverStrings.MenuNewSpeaker], speaker.DropDownItems.Cast<ToolStripItem>().Select(i => i is ToolStripSeparator ? null : i.Text));
            Assert.True(((ToolStripMenuItem)speaker.DropDownItems[0]).Checked); // both say the first
            Assert.True(menu.Items.OfType<ToolStripMenuItem>().First(i => i.Text == VoiceOverStrings.MergeLines).Enabled);

            ((ToolStripMenuItem)speaker.DropDownItems[1]).PerformClick();
            Assert.Equal([1, 1, 0, 0, 0], dialog.Script.Lines.Select(l => l.Speaker));
            AssertGridShowsScript(dialog);

            // A new speaker from the menu is made, and the lines that are picked go to them
            SelectRows(dialog, 3, 4);
            opening.Invoke(menu, [new CancelEventArgs()]);
            ((ToolStripMenuItem)speaker.DropDownItems[^1]).PerformClick();
            Assert.Equal(3, dialog.Script.Speakers.Count);
            Assert.Equal([1, 1, 0, 2, 2], dialog.Script.Lines.Select(l => l.Speaker));
            AssertGridShowsScript(dialog);
        }, seconds: 180);
    }

    // ── The times of the lines ──────────────────────────────────────────

    [Fact]
    public void TheTimesOfThePickedLines_AreMoved_Stretched_AndSpreadAgain_EachInOneStepOfUndo()
    {
        var video = TenSeconds();
        if (video is null)
            return;

        var (environment, _) = Env();
        using var _ = TestFfmpeg.Use();
        Ui.Run(() => Create(video, environment), async form =>
        {
            var dialog = await FiveLines((VoiceOverDialog)form);
            LineTimesOffer? offered = null;
            LineTimesRequest? answer = null;
            dialog.AskTimes = offer =>
            {
                offered = offer;
                return answer;
            };
            Assert.True(dialog.LineTimesButton.Enabled);

            // Moved: the two lines that are picked go 1.5 s later (and now lie over the one after them, which is allowed)
            SelectRows(dialog, 1, 2);
            answer = new LineTimesRequest(TimesMode.Shift, 0, 0, 0, false, 1.5, false);
            Assert.True(dialog.ChangeTimes());
            Assert.Equal(new LineTimesOffer(2, false, 2, 6, false), offered);
            Assert.Equal([0, 3.5, 5.5, 6, 8], StartsOf(dialog));
            Assert.Equal([2, 5.5, 7.5, 8, 10], EndsOf(dialog));
            AssertGridShowsScript(dialog);
            Assert.Equal(1.5, Script.Load(dialog.Work!.ScriptPath)!.Lines[1].Start - 2, 3);
            Assert.Equal([1, 2], dialog.SelectedLines); // they stay picked
            Assert.True(dialog.UndoCorrection());
            Assert.Equal([0, 2, 4, 6, 8], StartsOf(dialog));

            // Moving by nothing is no change: the window says so
            answer = new LineTimesRequest(TimesMode.Shift, 0, 0, 0, false, 0, false);
            Assert.False(dialog.ChangeTimes());
            Assert.Equal(VoiceOverStrings.StatusShiftNone, dialog.StatusText);
            Assert.Equal([0, 2, 4, 6, 8], StartsOf(dialog));

            // Moved from the picked line to the last one: nothing is left behind
            SelectRows(dialog, 3);
            answer = new LineTimesRequest(TimesMode.Shift, 0, 0, 0, false, -1, true);
            Assert.True(dialog.ChangeTimes());
            Assert.Equal([0, 2, 4, 5, 7], StartsOf(dialog));
            Assert.True(dialog.UndoCorrection());

            // With none picked all of them are: stretched to a start and an end, each keeping its share
            dialog.ScriptGrid.ClearSelection();
            Assert.Empty(dialog.SelectedLines);
            answer = new LineTimesRequest(TimesMode.Stretch, 1, 6, 0, false, 0, false);
            Assert.True(dialog.ChangeTimes());
            Assert.Equal(new LineTimesOffer(5, true, 0, 10, false), offered);
            Assert.Equal([1, 2, 3, 4, 5], StartsOf(dialog));
            Assert.Equal([2, 3, 4, 5, 6], EndsOf(dialog));
            Assert.True(dialog.UndoCorrection());

            // Spread again over a time, with a silence between them
            dialog.ScriptGrid.ClearSelection();
            answer = new LineTimesRequest(TimesMode.Spread, 0, 10, 0.5, false, 0, false);
            Assert.True(dialog.ChangeTimes());
            Assert.Equal(0, dialog.Script!.Lines[0].Start, 3);
            Assert.Equal(1.6, dialog.Script.Lines[0].End, 3);
            Assert.Equal(2.1, dialog.Script.Lines[1].Start, 3);
            Assert.Equal(10, dialog.Script.Lines[4].End, 3);
            AssertGridShowsScript(dialog);

            // Cancelled: nothing changes
            var before = StartsOf(dialog);
            answer = null;
            Assert.False(dialog.ChangeTimes());
            Assert.Equal(before, StartsOf(dialog));
        }, seconds: 180);
    }

    [Fact]
    public void ALineThatIsMovedPastAnother_TakesItsPlaceInTheOrder()
    {
        var video = TenSeconds();
        if (video is null)
            return;

        var (environment, _) = Env();
        using var _ = TestFfmpeg.Use();
        Ui.Run(() => Create(video, environment), async form =>
        {
            var dialog = await FiveLines((VoiceOverDialog)form);
            dialog.AskTimes = _ => new LineTimesRequest(TimesMode.Shift, 0, 0, 0, false, 5, false);
            SelectRows(dialog, 0);

            Assert.True(dialog.ChangeTimes());
            Assert.Equal(["Two.", "Three.", "One.", "Four.", "Five."], Words(dialog));
            Assert.Equal([2, 4, 5, 6, 8], StartsOf(dialog));
            AssertGridShowsScript(dialog);
            Assert.Equal(2, dialog.PickedLine); // the line that was moved is still the picked one
            Assert.Equal(["Two.", "Three.", "One.", "Four.", "Five."], Script.Load(dialog.Work!.ScriptPath)!.Lines.Select(l => l.Text));
            Assert.True(dialog.UndoCorrection());
            Assert.Equal(["One.", "Two.", "Three.", "Four.", "Five."], Words(dialog));
        }, seconds: 180);
    }

    // ── The voice and the time ──────────────────────────────────────────

    [Fact]
    public void WhenTheVoiceIsLongerThanTheTime_TheEndIsMarked_AndFitToVoiceMovesTheLinesToWhereTheVoiceIs()
    {
        var video = TenSeconds();
        if (video is null)
            return;

        var (environment, _) = Env();
        using var _ = TestFfmpeg.Use();
        Ui.Run(() => Create(video, environment), async form =>
        {
            var dialog = (VoiceOverDialog)form;
            await Opened(dialog);
            Assert.False(await dialog.FitToVoiceAsync()); // no lines yet

            // The first line is said in 0.4 s of room but its words take 1.6 s; the second is short
            dialog.AddLine();
            Type(dialog, 0, "Text", "Hello there my friend how are you today.");
            Type(dialog, 0, "End", "0:00.5");
            dialog.AddLine();
            Type(dialog, 1, "Text", "Second one.");
            Type(dialog, 1, "Start", "0:01.0");
            Type(dialog, 1, "End", "0:02.0");

            // The voice has not said them yet: there is nothing to fit, and the window says so
            Assert.False(await dialog.FitToVoiceAsync());
            Assert.Equal(VoiceOverStrings.StatusFitNoVoice, dialog.StatusText);

            Assert.True(await dialog.VoiceAsync(), dialog.StatusText);
            var lengths = await dialog.MeasureVoiceAsync();
            Assert.NotNull(lengths);
            Assert.Equal(1.6, lengths[0]!.Value, 1);
            Assert.Equal(0.44, lengths[1]!.Value, 1);

            // The end of the first line is red (its voice runs on into the next), and says how long the voice and the room are; the second fits and is not marked
            var first = dialog.ScriptGrid.Rows[0].Cells["End"];
            Assert.NotEqual(Color.Empty, first.Style.ForeColor);
            Assert.False(string.IsNullOrEmpty(first.ToolTipText));
            Assert.Equal(Color.Empty, dialog.ScriptGrid.Rows[1].Cells["End"].Style.ForeColor);
            Assert.True(string.IsNullOrEmpty(dialog.ScriptGrid.Rows[1].Cells["End"].ToolTipText));

            // Fitted: each line begins and ends where its voice does, the second one after the first
            Assert.True(await dialog.FitToVoiceAsync());
            var script = dialog.Script!;
            Assert.Equal(0, script.Lines[0].Start, 3);
            Assert.Equal(1.6, script.Lines[0].End, 1);
            Assert.True(script.Lines[1].Start >= script.Lines[0].End);
            Assert.Equal(0.44, script.Lines[1].End - script.Lines[1].Start, 1);
            AssertGridShowsScript(dialog);
            Assert.Equal(Color.Empty, dialog.ScriptGrid.Rows[0].Cells["End"].Style.ForeColor); // no longer marked

            Assert.True(dialog.UndoCorrection());
            Assert.Equal(0.5, dialog.Script!.Lines[0].End, 3);
            Assert.Equal(1.0, dialog.Script.Lines[1].Start, 3);

            // The lines are there as they were: fitting them twice is the same as once (the second time there is nothing to change)
            Assert.True(await dialog.FitToVoiceAsync());
            var fitted = EndsOf(dialog);
            Assert.True(await dialog.FitToVoiceAsync());
            Assert.Equal(fitted, EndsOf(dialog));
            Assert.Equal(VoiceOverStrings.StatusFitNothing, dialog.StatusText);
        }, seconds: 240);
    }

    [Fact]
    public void TheVoiceThatIsLongerThanItsTime_IsSaidUnderTheStrip_AndDrawnOnIt_AndGoesWhenTheVoiceDoesNotExistForTheLanguage()
    {
        var video = TenSeconds();
        if (video is null)
            return;

        var (environment, _) = Env();
        using var _ = TestFfmpeg.Use();
        Ui.Run(() => Create(video, environment), async form =>
        {
            var dialog = (VoiceOverDialog)form;
            await Opened(dialog);
            Assert.False(dialog.VoiceFitLabel.Visible); // no voice yet: nothing to say about it
            Assert.Empty(dialog.Timeline.VoiceBars());

            // The first line has 0.5 s and a second line begins at 1.0 s, but the words of the first take 1.6 s: it runs on; the second is short and fits
            dialog.AddLine();
            Type(dialog, 0, "Text", "Hello there my friend how are you today.");
            Type(dialog, 0, "End", "0:00.5");
            dialog.AddLine();
            Type(dialog, 1, "Text", "Second one.");
            Type(dialog, 1, "Start", "0:01.0");
            Type(dialog, 1, "End", "0:02.0");
            Assert.False(dialog.VoiceFitLabel.Visible); // lines alone say nothing about a voice

            Assert.True(await dialog.VoiceAsync(), dialog.StatusText);

            // The words: the voice takes 2.0 s and the lines 1.5 s, and one line runs on, in red
            var summary = dialog.VoiceFitOverall;
            Assert.NotNull(summary);
            Assert.Equal(1, summary.RunsOn);
            Assert.True(dialog.VoiceFitLabel.Visible);
            Assert.Equal(VoiceFitText.Of(summary)!.Value.Text, dialog.VoiceFitLabel.Text);
            Assert.Contains(string.Format(VoiceOverStrings.VoiceFitRunOnFormat, 1), dialog.VoiceFitLabel.Text);
            Assert.Equal(TimelineStrip.RunsOnColor, dialog.VoiceFitLabel.ForeColor);

            // The strip: a bar for each voice; the first sticks out past the second line, the second is in its time
            var bars = dialog.Timeline.VoiceBars();
            Assert.Equal([LineFit.RunsOn, LineFit.Fits], bars.Select(b => b.Fit));
            Assert.NotNull(bars[0].Overhang);
            Assert.Null(bars[1].Overhang);
            Assert.True(bars[1].Band.Left > bars[1].Lane.Left); // laid where the voice begins, not at the left edge

            // Fitting the lines to the voice makes every line fit: green words, and nothing sticks out
            Assert.True(await dialog.FitToVoiceAsync());
            Assert.Contains(VoiceOverStrings.VoiceFitAllFit, dialog.VoiceFitLabel.Text);
            Assert.Equal(TimelineStrip.FitsColor, dialog.VoiceFitLabel.ForeColor);
            Assert.All(dialog.Timeline.VoiceBars(), b => Assert.Null(b.Overhang));

            // Another language has no voice yet: what was shown of this one is not shown of it
            var first = dialog.VoiceLanguageCombo.SelectedIndex;
            PickVoiceLanguage(dialog, "de");
            await WaitUntil(() => !dialog.VoiceFitLabel.Visible);
            Assert.False(dialog.VoiceFitLabel.Visible);
            Assert.Empty(dialog.Timeline.VoiceBars());
            Assert.Null(dialog.VoiceFitOverall);

            // ... and when the first one is picked again, the voice that is there is measured and shown at once, without saying it again
            dialog.VoiceLanguageCombo.SelectedIndex = first;
            await WaitUntil(() => dialog.VoiceFitLabel.Visible);
            Assert.True(dialog.VoiceFitLabel.Visible);
            Assert.Equal(2, dialog.Timeline.VoiceBars().Count);
        }, seconds: 240);
    }

    // Waits for something that happens a moment after a change of the window (a measuring that is done in the background)
    private static async Task WaitUntil(Func<bool> done)
    {
        for (var i = 0; i < 60 && !done(); i++)
            await Task.Delay(100);
    }

    // ── A time from the player ──────────────────────────────────────────

    [Fact]
    public void ATimeFromThePlayer_IsTheStartTheEndOrANewLine_AndThePlayerIsOpenedFirstWhenThereIsNone()
    {
        var video = TenSeconds();
        if (video is null)
            return;

        var (environment, doubles) = Env();
        using var _ = TestFfmpeg.Use();
        Ui.Run(() => Create(video, environment), async form =>
        {
            var dialog = (VoiceOverDialog)form;
            await Opened(dialog);
            Assert.True(dialog.AddHereButton.Enabled);
            Assert.False(dialog.StartHereButton.Enabled || dialog.EndHereButton.Enabled); // no line is picked: there is none

            // There is no player yet (none was needed): it is made, and the person is told to move the video to the place and ask again
            Assert.Null(doubles.Preview);
            Assert.False(await dialog.MarkFromPlayerAsync(VoiceOverDialog.PlayerMark.AddLine));
            Assert.NotNull(doubles.Preview);
            Assert.Equal(VoiceOverStrings.StatusPlayerOpened, dialog.StatusText);
            Assert.Equal(0, dialog.Script?.Lines.Count ?? 0);
            var player = doubles.Preview;

            dialog.AskPasteText = offer => new PasteTextRequest(["One.", "Two.", "Three.", "Four.", "Five."], offer.Speaker, 0, 10, 0, false, false);
            Assert.True(dialog.PasteText());
            Assert.True(dialog.StartHereButton.Enabled && dialog.EndHereButton.Enabled); // a line is picked

            // The start of the picked line is where the video is
            dialog.PickRow(1);
            player.TimeMs = 2500;
            Assert.True(await dialog.MarkFromPlayerAsync(VoiceOverDialog.PlayerMark.Start));
            Assert.Equal(2.5, dialog.Script!.Lines[1].Start, 3);
            Assert.Equal("0:02.500", dialog.ScriptGrid.Rows[1].Cells["Start"].Value);

            // The end of it
            player.TimeMs = 3800;
            Assert.True(await dialog.MarkFromPlayerAsync(VoiceOverDialog.PlayerMark.End));
            Assert.Equal(3.8, dialog.Script.Lines[1].End, 3);
            AssertGridShowsScript(dialog);

            // A time before the start is no end: the line is left as it is
            player.TimeMs = 1000;
            await dialog.MarkFromPlayerAsync(VoiceOverDialog.PlayerMark.End);
            Assert.Equal(3.8, dialog.Script.Lines[1].End, 3);

            // A new line that begins there: it is in its place in the order
            player.TimeMs = 9000;
            Assert.True(await dialog.MarkFromPlayerAsync(VoiceOverDialog.PlayerMark.AddLine));
            Assert.Equal(6, dialog.Script.Lines.Count);
            Assert.Equal(9, dialog.Script.Lines[^1].Start, 3);
            Assert.Equal(5, dialog.PickedLine);
            AssertGridShowsScript(dialog);

            // The player says where the video is: the strip of the lines shows it
            player.RaiseTime(4200);
            Assert.Equal(4200, dialog.Timeline.PlayheadMs);
        }, seconds: 180);
    }

    // ── The subtitles that are inside the video ─────────────────────────

    // A video of ten seconds with the subtitles of these files inside it (a track for each), as the video of a film has
    private string? VideoWithSubtitles(string name, params (string Language, string Subtitles)[] tracks)
    {
        var silent = SilentVideo("base-" + name, seconds: 10);
        if (silent is null)
            return null;

        var output = _folder.File(name);
        var start = new ProcessStartInfo(TestFfmpeg.Path!) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardError = true, RedirectStandardInput = true };
        foreach (var argument in new[] { "-hide_banner", "-loglevel", "error", "-y", "-i", silent })
            start.ArgumentList.Add(argument);
        for (var i = 0; i < tracks.Length; i++)
        {
            var file = WriteSubtitles($"track{i}-{name}.srt", tracks[i].Subtitles);
            start.ArgumentList.Add("-i");
            start.ArgumentList.Add(file);
        }

        start.ArgumentList.Add("-map");
        start.ArgumentList.Add("0:v");
        for (var i = 0; i < tracks.Length; i++)
        {
            start.ArgumentList.Add("-map");
            start.ArgumentList.Add((i + 1).ToString());
        }

        foreach (var argument in new[] { "-c", "copy", "-c:s", "mov_text" })
            start.ArgumentList.Add(argument);
        for (var i = 0; i < tracks.Length; i++)
        {
            start.ArgumentList.Add($"-metadata:s:s:{i}");
            start.ArgumentList.Add("language=" + tracks[i].Language);
        }

        start.ArgumentList.Add(output);
        using var process = Process.Start(start)!;
        process.StandardInput.Close();
        var messages = process.StandardError.ReadToEnd();
        process.WaitForExit();
        Assert.True(process.ExitCode == 0 && File.Exists(output), "ffmpeg put the subtitles in the video: " + messages);
        return output;
    }

    private const string FirstTrack = "1\r\n00:00:01,000 --> 00:00:03,000\r\nGood morning.\r\n\r\n2\r\n00:00:04,000 --> 00:00:06,000\r\nHow are you?\r\n";
    private const string SecondTrack = "1\r\n00:00:02,000 --> 00:00:04,000\r\nBonjour.\r\n";

    [Fact]
    public void TheSubtitlesInsideAVideo_BecomeTheLines_AndTheTrackIsAskedForWhenThereAreMany()
    {
        if (TestFfmpeg.Path is null)
            return;

        var video = VideoWithSubtitles("film.mp4", ("eng", FirstTrack), ("fra", SecondTrack));
        var (environment, _) = Env();
        using var _ = TestFfmpeg.Use();
        Ui.Run(() => Create(video, environment), async form =>
        {
            var dialog = (VoiceOverDialog)form;
            await Opened(dialog);
            Assert.True(await Ui.Until(() => dialog.EmbeddedSubtitles.Count == 2, 15000), "the tracks were found");
            Assert.True(await Ui.Until(() => dialog.FromVideoButton.Enabled, 5000));

            // Two tracks: the window asks which one, naming each; no answer is no change
            IReadOnlyList<string>? asked = null;
            int? place = null;
            dialog.AskSubtitleTrack = names =>
            {
                asked = names;
                return place;
            };
            Assert.False(await dialog.ImportFromVideoAsync());
            Assert.Equal(2, asked!.Count);
            Assert.Equal(0, dialog.Script?.Lines.Count ?? 0);

            place = 1;
            Assert.True(await dialog.ImportFromVideoAsync(), dialog.StatusText);
            Assert.Equal(["Bonjour."], Words(dialog));
            Assert.Equal(2, dialog.Script!.Lines[0].Start, 3);
            Assert.Equal(4, dialog.Script.Lines[0].End, 3);
            Assert.Equal("fr", dialog.Script.Language); // the language the track is in
            AssertGridShowsScript(dialog);

            // The other track after it replaces these (the window asks before it does), and Undo brings the first back
            dialog.AskYesNo = _ => true;
            place = 0;
            Assert.True(await dialog.ImportFromVideoAsync(), dialog.StatusText);
            Assert.Equal(["Good morning.", "How are you?"], Words(dialog));
            Assert.Equal([1.0, 4.0], StartsOf(dialog));
            Assert.Equal("en", dialog.Script.Language);
            Assert.Equal(["Good morning.", "How are you?"], Script.Load(dialog.Work!.ScriptPath)!.Lines.Select(l => l.Text));
            Assert.True(dialog.UndoCorrection());
            Assert.Equal(["Bonjour."], Words(dialog));
        }, seconds: 240);
    }

    [Fact]
    public void AVideoWithOneTrackOfSubtitles_GivesItsLinesWithoutAsking_AndOneWithNoneSaysSo()
    {
        if (TestFfmpeg.Path is null)
            return;

        var one = VideoWithSubtitles("one.mp4", ("eng", FirstTrack));
        var none = SilentVideo("none.mp4", seconds: 3);
        var (environment, _) = Env();
        using var _ = TestFfmpeg.Use();
        Ui.Run(() => Create(one, environment), async form =>
        {
            var dialog = (VoiceOverDialog)form;
            await Opened(dialog);
            Assert.True(await Ui.Until(() => dialog.EmbeddedSubtitles.Count == 1, 15000), "the track was found");
            dialog.AskSubtitleTrack = _ => throw new InvalidOperationException("one track is not asked about");

            Assert.True(await dialog.ImportFromVideoAsync(), dialog.StatusText);
            Assert.Equal(["Good morning.", "How are you?"], Words(dialog));
            Assert.Equal(string.Format(VoiceOverStrings.StatusImportedFormat, 2, PhotoLiker.Video.SpeechLanguages.Describe("en")), dialog.StatusText);
        }, seconds: 180);

        var (second, _) = Env();
        Ui.Run(() => Create(none, second), async form =>
        {
            var dialog = (VoiceOverDialog)form;
            await Opened(dialog);
            Assert.Empty(dialog.EmbeddedSubtitles);
            Assert.False(dialog.FromVideoButton.Enabled);
            Assert.False(await dialog.ImportFromVideoAsync());
            Assert.Equal(VoiceOverStrings.StatusNoTracks, dialog.StatusText);
        }, seconds: 120);
    }

    [Fact]
    public void SubtitlesThatNameWhoSpeaks_GiveTheirNamesToTheSpeakers_WhenThePersonSaysYes()
    {
        var video = TenSeconds();
        if (video is null)
            return;

        var file = WriteSubtitles("names.srt", "1\r\n00:00:01,000 --> 00:00:03,000\r\nANNA: Good morning.\r\n\r\n2\r\n00:00:04,000 --> 00:00:06,000\r\nIVAN: Hello, Anna.\r\n");
        var (environment, _) = Env();
        using var _ = TestFfmpeg.Use();
        Ui.Run(() => Create(video, environment), async form =>
        {
            var dialog = (VoiceOverDialog)form;
            await Opened(dialog);
            dialog.AskSubtitlesToImport = (_, _, _) => file;
            var questions = new List<string>();
            var answer = false;
            dialog.AskYesNo = question =>
            {
                questions.Add(question);
                return answer;
            };

            // A no: the lines are taken, all said by the first speaker, and the window asked once
            Assert.True(dialog.ImportSubtitles());
            Assert.Equal([string.Format(VoiceOverStrings.ConfirmSpeakersFormat, 2, "Anna, Ivan")], questions);
            Assert.Equal(2, dialog.Script!.Lines.Count);
            Assert.Single(dialog.Script.Speakers);
            Assert.All(dialog.Script.Lines, l => Assert.Equal(0, l.Speaker));
            Assert.True(dialog.UndoCorrection());
            Assert.Empty(dialog.Script.Lines);

            // A yes: the names are the names of the speakers, and each line is said by who the file says
            answer = true;
            questions.Clear();
            Assert.True(dialog.ImportSubtitles());
            Assert.Equal([string.Format(VoiceOverStrings.ConfirmSpeakersFormat, 2, "Anna, Ivan")], questions);
            Assert.Equal(["Good morning.", "Hello, Anna."], Words(dialog));
            Assert.Equal(["Anna", "Ivan"], dialog.Script!.Speakers.Select(s => s.Name));
            Assert.Equal([0, 1], dialog.Script.Lines.Select(l => l.Speaker));
            Assert.Equal("Ivan", dialog.ScriptGrid.Rows[1].Cells["Speaker"].FormattedValue);
            Assert.Equal(["Anna", "Ivan"], dialog.SpeakerChoices.Select(c => c.Label));
            AssertGridShowsScript(dialog);
        }, seconds: 180);
    }

    // ── The strip of the lines in the time of the video ─────────────────

    // A place on the strip at a time of the video, on the track (the first row of the lines)
    private static Point OnStrip(VoiceOverDialog dialog, double seconds, int offset = 0)
    {
        dialog.Timeline.HitAt(new Point(0, 40)); // lays the strip out for the width it has now
        return new Point((int)Math.Round(dialog.Timeline.Model.ToX(seconds)) + offset, dialog.Timeline.Height - 8);
    }

    [Fact]
    public void TheStrip_ShowsTheLines_APressOnABlockPicksIt_AndControlAddsToThePicked()
    {
        var video = TenSeconds();
        if (video is null)
            return;

        var (environment, _) = Env();
        using var _ = TestFfmpeg.Use();
        Ui.Run(() => Create(video, environment), async form =>
        {
            var dialog = await FiveLines((VoiceOverDialog)form);
            var strip = dialog.Timeline;
            Assert.True(strip.Visible);
            strip.HitAt(new Point(0, 40)); // lays the blocks out
            Assert.Equal(5, strip.Blocks.Count);

            // What is under a place
            Assert.Equal(new TimelineHit(1, TimelinePart.Body), strip.HitAt(OnStrip(dialog, 3)));
            Assert.Equal(new TimelineHit(2, TimelinePart.StartEdge), strip.HitAt(OnStrip(dialog, 4, 2)));
            Assert.Equal(new TimelineHit(3, TimelinePart.EndEdge), strip.HitAt(OnStrip(dialog, 8, -2)));

            strip.PressAt(OnStrip(dialog, 5));
            strip.ReleaseAt(OnStrip(dialog, 5));
            Assert.Equal(2, dialog.PickedLine);
            Assert.Equal([2], dialog.SelectedLines);

            strip.PressAt(OnStrip(dialog, 9), control: true);
            strip.ReleaseAt(OnStrip(dialog, 9));
            Assert.Equal([2, 4], dialog.SelectedLines);

            strip.PressAt(OnStrip(dialog, 9), control: true); // Control again takes it from the picked ones
            Assert.Equal([2], dialog.SelectedLines);

            // The strip is painted (a block for each line, in the colour of its speaker) in the light colours and in the dark ones
            foreach (var dark in new[] { false, true })
            {
                strip.Dark = dark;
                using var picture = new Bitmap(strip.Width, strip.Height);
                strip.DrawToBitmap(picture, new Rectangle(Point.Empty, strip.Size));
                var colours = new HashSet<int>();
                for (var x = 0; x < picture.Width; x += 3)
                    colours.Add(picture.GetPixel(x, picture.Height - 8).ToArgb());
                Assert.True(colours.Count >= 2, "blocks and their edges are drawn");
            }
        }, seconds: 180);
    }

    [Fact]
    public void ADragOnTheStrip_MovesTheBlocks_ChangesAnEdge_AndIsOneStepOfUndo()
    {
        var video = TenSeconds();
        if (video is null)
            return;

        var (environment, _) = Env();
        using var _ = TestFfmpeg.Use();
        Ui.Run(() => Create(video, environment), async form =>
        {
            var dialog = await FiveLines((VoiceOverDialog)form);
            var strip = dialog.Timeline;

            // The body of a block: the line goes 1 s later, with the movement in steps as a mouse makes it
            var from = OnStrip(dialog, 3);
            strip.PressAt(from);
            strip.MoveTo(OnStrip(dialog, 3.3));
            strip.MoveTo(OnStrip(dialog, 3.7));
            strip.MoveTo(OnStrip(dialog, 4));
            strip.ReleaseAt(OnStrip(dialog, 4));
            Assert.Equal(3, dialog.Script!.Lines[1].Start, 1);
            Assert.Equal(5, dialog.Script.Lines[1].End, 1);
            Assert.Equal(2, dialog.Script.Lines[1].End - dialog.Script.Lines[1].Start, 3); // its length stays
            AssertGridShowsScript(dialog);
            Assert.Equal(dialog.Script.Lines[1].Start, Script.Load(dialog.Work!.ScriptPath)!.Lines[1].Start, 3);
            Assert.True(dialog.UndoCorrection()); // all the steps of the drag are one
            Assert.Equal([0, 2, 4, 6, 8], StartsOf(dialog));

            // The edge where a block starts: only the start goes, the end stays
            strip.PressAt(OnStrip(dialog, 4, 2));
            strip.MoveTo(OnStrip(dialog, 4.5, 2));
            strip.ReleaseAt(OnStrip(dialog, 4.5, 2));
            Assert.Equal(4.5, dialog.Script.Lines[2].Start, 1);
            Assert.Equal(6, dialog.Script.Lines[2].End, 3);

            // The edge where a block ends
            strip.PressAt(OnStrip(dialog, 8, -2));
            strip.MoveTo(OnStrip(dialog, 7.5, -2));
            strip.ReleaseAt(OnStrip(dialog, 7.5, -2));
            Assert.Equal(6, dialog.Script.Lines[3].Start, 3);
            Assert.Equal(7.5, dialog.Script.Lines[3].End, 1);
            AssertGridShowsScript(dialog);

            // A press that goes nowhere changes nothing and makes no step of Undo
            var steps = StartsOf(dialog);
            strip.PressAt(OnStrip(dialog, 1));
            strip.ReleaseAt(OnStrip(dialog, 1));
            Assert.Equal(steps, StartsOf(dialog));
        }, seconds: 180);
    }

    [Fact]
    public void ABlockDraggedPastAnother_TakesItsPlaceInTheOrder_AndTheBlocksThatArePickedMoveTogether()
    {
        var video = TenSeconds();
        if (video is null)
            return;

        var (environment, _) = Env();
        using var _ = TestFfmpeg.Use();
        Ui.Run(() => Create(video, environment), async form =>
        {
            var dialog = await FiveLines((VoiceOverDialog)form);
            var strip = dialog.Timeline;

            strip.PressAt(OnStrip(dialog, 1));
            strip.MoveTo(OnStrip(dialog, 3));
            strip.MoveTo(OnStrip(dialog, 6));
            strip.ReleaseAt(OnStrip(dialog, 6));
            Assert.Equal(["Two.", "Three.", "One.", "Four.", "Five."], Words(dialog));
            Assert.Equal(5, dialog.Script!.Lines[2].Start, 1);
            Assert.Equal(2, dialog.PickedLine);
            AssertGridShowsScript(dialog);
            Assert.True(dialog.UndoCorrection());
            Assert.Equal(["One.", "Two.", "Three.", "Four.", "Five."], Words(dialog));

            // Two that are picked move together, keeping the room between them
            SelectRows(dialog, 3, 4);
            strip.PressAt(OnStrip(dialog, 7));
            strip.MoveTo(OnStrip(dialog, 6));
            strip.ReleaseAt(OnStrip(dialog, 6));
            Assert.Equal(5, dialog.Script.Lines[3].Start, 1);
            Assert.Equal(7, dialog.Script.Lines[4].Start, 1);
            Assert.Equal(2, dialog.Script.Lines[4].Start - dialog.Script.Lines[3].Start, 3);
        }, seconds: 180);
    }

    [Fact]
    public void AnEmptyPlaceOfTheStrip_MovesTheVideoThere_AndTheWheelZoomsIn()
    {
        var video = TenSeconds();
        if (video is null)
            return;

        var (environment, doubles) = Env();
        using var _ = TestFfmpeg.Use();
        Ui.Run(() => Create(video, environment), async form =>
        {
            var dialog = (VoiceOverDialog)form;
            await Opened(dialog);
            dialog.AskPasteText = offer => new PasteTextRequest(["One.", "Two."], offer.Speaker, 0, 4, 0, false, false);
            Assert.True(dialog.PasteText());
            var strip = dialog.Timeline;
            Assert.Equal(10, strip.Model.Duration, 1); // the strip is as long as the video

            strip.PressAt(OnStrip(dialog, 7));
            strip.ReleaseAt(OnStrip(dialog, 7));
            Assert.True(await Ui.Until(() => doubles.Preview is { Shown.Count: > 0 }, 10000), "the video went there");
            Assert.InRange(doubles.Preview!.Shown[^1], 6800, 7200);
            Assert.InRange(strip.PlayheadMs, 6800, 7200);

            // The wheel: a step in shows less of the time, round the place of the pointer, and a step out shows more
            var whole = strip.Model.ViewSpan;
            strip.WheelAt(OnStrip(dialog, 3), 120);
            Assert.True(strip.Model.ViewSpan < whole);
            var zoomed = strip.Model.ViewSpan;
            strip.WheelAt(OnStrip(dialog, 3), -120);
            Assert.True(strip.Model.ViewSpan > zoomed);
        }, seconds: 180);
    }
}

/// <summary>The geometry of the strip of the lines (the time and the pixels, the rows of the blocks, what a place is on, where a dragged time snaps), apart from any window.</summary>
public sealed class TimelineModelTests
{
    private static ScriptLine Line(double start, double end) => new() { Start = start, End = end, Text = "x" };

    private static TimelineModel Of(double seconds, int width, params (double Start, double End)[] lines)
    {
        var model = new TimelineModel { Width = width };
        model.SetLines([.. lines.Select(l => Line(l.Start, l.End))], seconds);
        return model;
    }

    [Fact]
    public void ThePixelsAndTheTime_GoBothWays_AndTheWholeVideoIsShownAtFirst()
    {
        var model = Of(10, 600, (0, 2));
        Assert.Equal(10, model.Duration);
        Assert.Equal((0, 10), (model.ViewStart, model.ViewSpan));
        Assert.Equal(300, model.ToX(5), 6);
        Assert.Equal(5, model.ToTime(300), 6);

        model.ZoomAt(5, 0.5); // the time under the pointer stays under it
        Assert.Equal(5, model.ViewSpan, 6);
        Assert.Equal(300, model.ToX(5), 6);
        Assert.Equal(2.5, model.ViewStart, 6);
        Assert.Equal(0, model.ToX(2.5), 6);
    }

    [Fact]
    public void Zooming_StopsAtTheWholeVideoAndAtTheLeastTime_AndPanningStaysInsideTheVideo()
    {
        var model = Of(10, 600, (0, 2));
        model.ZoomAt(1, 4);
        Assert.Equal(10, model.ViewSpan, 6); // not wider than the video
        for (var i = 0; i < 20; i++)
            model.ZoomAt(1, 0.5);
        Assert.Equal(TimelineModel.MinimumSpan, model.ViewSpan, 6);

        model.Pan(-100);
        Assert.Equal(0, model.ViewStart, 6);
        model.Pan(100);
        Assert.Equal(10 - TimelineModel.MinimumSpan, model.ViewStart, 6);
        model.SetViewStart(3);
        Assert.Equal(3, model.ViewStart, 6);
        model.Reveal(1);
        Assert.True(model.ViewStart <= 1);
        model.Reveal(9.9);
        Assert.True(model.ViewStart + model.ViewSpan >= 9.9);
    }

    [Fact]
    public void TheWindowOnTheTime_StaysWhereItWasWhenTheLinesChange_ButFollowsTheWholeWhenItShowedTheWhole()
    {
        var lines = new List<ScriptLine> { Line(0, 2) };
        var model = new TimelineModel { Width = 600 };
        model.SetLines(lines, 10);
        lines.Add(Line(11, 12)); // a line past the end of the video makes the time longer
        model.SetLines(lines, 10);
        Assert.Equal((0, 12), (model.ViewStart, model.ViewSpan)); // it showed all, so it shows all

        model.ZoomAt(6, 0.5);
        var (start, span) = (model.ViewStart, model.ViewSpan);
        model.SetLines(lines, 12);
        Assert.Equal((start, span), (model.ViewStart, model.ViewSpan)); // it was zoomed: it stays

        model.SetLines([], 0);
        Assert.Equal(10, model.Duration); // a strip with nothing to show is ten seconds
    }

    [Fact]
    public void LinesThatLieOverEachOther_AreOnRowsAboveEachOther_UpToTheMost()
    {
        var model = Of(10, 600, (0, 2), (1, 3), (2, 4));
        Assert.Equal([0, 1, 0], model.Layout().Select(b => b.Lane)); // the third starts when the first is over

        var crowd = Of(10, 600, (0, 9), (0.1, 9), (0.2, 9), (0.3, 9), (0.4, 9), (0.5, 9));
        var blocks = crowd.Layout();
        Assert.Equal([0, 1, 2, 3, 3, 3], blocks.Select(b => b.Lane));
        Assert.Equal(TimelineModel.MaximumLanes, crowd.LaneCount(blocks));
        Assert.Equal([0, 1, 2, 3, 4, 5], blocks.Select(b => b.Index)); // in the order of the script

        Assert.Equal(1, model.LaneCount([]));
    }

    [Fact]
    public void WhatIsUnderAPlace_IsTheBodyOrAnEdgeOfABlock_OrNothing_AndANarrowBlockKeepsItsMiddle()
    {
        var model = Of(10, 600, (2, 4), (6, 6.1));
        var blocks = model.Layout();
        Assert.Equal(new TimelineHit(0, TimelinePart.Body), model.HitTest(model.ToX(3), 0, blocks));
        Assert.Equal(new TimelineHit(0, TimelinePart.StartEdge), model.HitTest(model.ToX(2) + 2, 0, blocks));
        Assert.Equal(new TimelineHit(0, TimelinePart.EndEdge), model.HitTest(model.ToX(4) - 2, 0, blocks));
        Assert.Equal(new TimelineHit(-1, TimelinePart.None), model.HitTest(model.ToX(5), 0, blocks));
        Assert.Equal(new TimelineHit(-1, TimelinePart.None), model.HitTest(model.ToX(3), 1, blocks)); // another row

        // A block of 6 px has an edge on each side and something in the middle
        var narrow = model.ToX(6.05);
        Assert.Equal(TimelinePart.Body, model.HitTest(narrow, 0, blocks).Part);
        Assert.Equal(TimelinePart.StartEdge, model.HitTest(model.ToX(6) + 0.5, 0, blocks).Part);
        Assert.Equal(TimelinePart.EndEdge, model.HitTest(model.ToX(6.1) - 0.5, 0, blocks).Part);
    }

    [Fact]
    public void ADraggedTime_SnapsToTheEdgesOfOtherLinesTheVideoAndThePlayer_WhenItIsCloseEnough()
    {
        var model = Of(10, 600, (1, 2), (5, 6), (8, 9)); // 60 px a second: 7 px are 0.117 s
        Assert.Equal(5, model.Snap(5.1, [0]), 6); // near the start of another line
        Assert.Equal(6, model.Snap(5.9, [0]), 6); // near its end
        Assert.Equal(4.7, model.Snap(4.7, [0]), 6); // too far
        Assert.Equal(5.1, model.Snap(5.1, [0, 1]), 6); // the line that is dragged is not a place to snap to
        Assert.Equal(0, model.Snap(0.05, [0]), 6); // the start of the video
        Assert.Equal(10, model.Snap(9.95, [0]), 6); // its end
        Assert.Equal(3.5, model.Snap(3.45, [0], playhead: 3.5), 6); // the place of the player

        // Moved as a whole: the start does not go before the video; either end snaps
        var moved = model.Moved(1, 2, -5, [0]);
        Assert.Equal((0, 1), moved);
        var snappedEnd = model.Moved(1, 2, 3.95, [0]); // the end would be at 5.95, near the end of another
        Assert.Equal(6, snappedEnd.End, 6);
        Assert.Equal(1, snappedEnd.End - snappedEnd.Start, 6); // its length stays

        // An edge cannot pass the other, and a line is never shorter than the least
        Assert.Equal(2 - ScriptEditor.MinimumSeconds, model.StartAt(5, 2, [0]), 6);
        Assert.Equal(0, model.StartAt(-3, 2, [0]), 6);
        Assert.Equal(1 + ScriptEditor.MinimumSeconds, model.EndAt(0, 1, [0]), 6);
    }

    [Fact]
    public void TheMarksOfTheTimeScale_AreFarEnoughApartWhateverTheZoom()
    {
        var model = Of(10, 600, (0, 2));
        Assert.Equal(1, model.MarkStep(50), 6); // 60 px a second
        model.ZoomAt(5, 0.1);
        Assert.True(model.MarkStep(50) < 1);
        var long_ = Of(7200, 600, (0, 2));
        Assert.True(long_.MarkStep(50) >= 600);
    }
}

/// <summary>The voice of the lines on the strip: a bar for each where it really is, what sticks out past the next line in red, and the place after the video when the voice goes on into it.</summary>
public sealed class TimelineVoiceTests
{
    private static Script ScriptOf(params (double Start, double End)[] lines)
    {
        var script = ScriptEditor.NewByHand("en");
        script.Lines.AddRange(lines.Select(l => new ScriptLine { Start = l.Start, End = l.End, Text = "x" }));
        return script;
    }

    // A strip 600 pixels wide in a window of its own, filled with the lines and how their voices (null for none) go with them
    private static void WithStrip(double video, double?[] voices, (double Start, double End)[] lines, Action<TimelineStrip, Script> body)
    {
        Ui.Run(() => new Form { ClientSize = new Size(600, 70) }, form =>
        {
            var script = ScriptOf(lines);
            var strip = new TimelineStrip { Left = 0, Top = 0, Width = 600, Height = 66 };
            form.Controls.Add(strip);
            strip.SetLines(script.Lines, video, voices.Any(v => v is not null) ? VoiceFit.Check(script, voices) : null);
            body(strip, script);
            return Task.CompletedTask;
        });
    }

    private static Bitmap Picture(TimelineStrip strip)
    {
        var picture = new Bitmap(strip.Width, strip.Height);
        strip.DrawToBitmap(picture, new Rectangle(Point.Empty, strip.Size));
        return picture;
    }

    private static Color At(Bitmap picture, RectangleF area) => picture.GetPixel((int)(area.X + area.Width / 2), (int)(area.Y + area.Height / 2));

    private static void AssertColor(Color expected, Color actual) =>
        Assert.True(Math.Abs(expected.R - actual.R) <= 3 && Math.Abs(expected.G - actual.G) <= 3 && Math.Abs(expected.B - actual.B) <= 3, $"Expected {expected} but the strip has {actual}.");

    [Fact]
    public void TheVoiceOfEachLine_IsABarWhereItReallyIs_AndWhatSticksOutPastTheNextLineIsApart()
    {
        // 2.0 s fit in 3; 4.2 s in 3 are too long even 1.3 times faster (3.23 s: it ends 0.23 s after the next line begins); the third is pushed to where the second is over
        WithStrip(10, [2.0, 4.2, 1.0], [(0, 3), (3, 6), (6, 9)], (strip, _) =>
        {
            var bars = strip.VoiceBars();
            Assert.Equal([LineFit.Fits, LineFit.RunsOn, LineFit.Fits], bars.Select(b => b.Fit));
            var model = strip.Model;

            Assert.Equal(model.ToX(0), bars[0].Band.Left, 1);
            Assert.Equal(model.ToX(2.0) - model.ToX(0), bars[0].Band.Width, 1);
            Assert.Null(bars[0].Overhang);

            // The part that is in time ends where the next line begins; the part that sticks out goes on to where the voice ends
            Assert.Equal(model.ToX(3), bars[1].Band.Left, 1);
            Assert.Equal(model.ToX(6) - model.ToX(3), bars[1].Band.Width, 1);
            Assert.NotNull(bars[1].Overhang);
            Assert.Equal(model.ToX(6), bars[1].Overhang!.Value.Left, 1);
            Assert.Equal(model.ToX(3 + 4.2 / 1.3) - model.ToX(6), bars[1].Overhang!.Value.Width, 1);

            // The third does not begin with its line: it begins when the one before it is over (and a little gap)
            Assert.Equal(model.ToX(3 + 4.2 / 1.3 + 0.15), bars[2].Band.Left, 1);
            Assert.True(bars[2].Band.Left > model.ToX(6));
            Assert.Null(bars[2].Overhang);
        });
    }

    [Fact]
    public void TheBars_AreInTheColourOfHowTheVoiceFits_AndWhatSticksOutIsRed()
    {
        // The first is said 1.2 times faster to fit (amber), the second runs on (red, and the part that sticks out is taller), the third fits (green)
        WithStrip(10, [3.6, 4.2, 1.0], [(0, 3), (3, 6), (6, 9)], (strip, _) =>
        {
            var bars = strip.VoiceBars();
            Assert.Equal([LineFit.SpedUp, LineFit.RunsOn, LineFit.Fits], bars.Select(b => b.Fit));
            using var picture = Picture(strip);

            AssertColor(TimelineStrip.SpedUpColor, At(picture, bars[0].Band));
            AssertColor(TimelineStrip.RunsOnColor, At(picture, bars[1].Band));
            AssertColor(TimelineStrip.RunsOnColor, At(picture, bars[1].Overhang!.Value));
            AssertColor(TimelineStrip.FitsColor, At(picture, bars[2].Band));

            // The part that sticks out reaches up the row, to be seen at once: a red wash above the bar, where the row has nothing else
            var over = bars[1].Overhang!.Value;
            var y = (int)(bars[1].Lane.Y + 4);
            var washed = picture.GetPixel((int)(over.X + over.Width / 2), y);
            var plain = picture.GetPixel((int)(over.Right + 8), y); // the same block of the next line, where nothing sticks out
            Assert.True(washed.R - plain.R >= 12 && washed.B <= plain.B, $"The part that sticks out is not washed with red: {washed} over {plain}.");
        });
    }

    [Fact]
    public void WhenTheVoiceGoesOnAfterTheVideo_TheStripGoesOnToo_AndThePlaceAfterTheVideoIsMarked()
    {
        // The video is 10 s and its only line ends at 3, but its voice takes 6 s from 9.0 (a line that begins at 9)
        WithStrip(10, [2.0, 6.0], [(0, 3), (9, 10)], (strip, _) =>
        {
            var model = strip.Model;
            Assert.Equal(10, model.VideoSeconds);
            Assert.True(model.Duration > 14.9); // 9 + 6 s: the strip shows all of it
            Assert.Equal(model.Duration, model.ViewSpan, 6);

            var bars = strip.VoiceBars();
            Assert.NotNull(bars[1].Overhang); // past the end of the video: the last line has the rest of the video, and no more
            Assert.Equal(model.ToX(10), bars[1].Overhang!.Value.Left, 1);

            using var picture = Picture(strip);
            static bool Reddish(Color c) => c.R - c.G > 25 && c.R - c.B > 25; // the hatching is a see-through red: a tint of the grey it is on
            var after = Enumerable.Range((int)model.ToX(10) + 4, (int)(model.ToX(model.Duration) - model.ToX(10)) - 6).SelectMany(x => Enumerable.Range(22, 20).Select(y => picture.GetPixel(x, y))).Count(Reddish);
            var before = Enumerable.Range((int)model.ToX(4), (int)(model.ToX(8) - model.ToX(4))).SelectMany(x => Enumerable.Range(22, 20).Select(y => picture.GetPixel(x, y))).Count(Reddish);
            Assert.True(after > 40, $"The place after the video is not marked: {after} red points.");
            Assert.Equal(0, before); // the empty place inside the video is not
        });
    }

    [Fact]
    public void WithNoVoice_TheStripIsAsItWas_AndAVoiceThatEndsInsideTheVideoLeavesItsLengthAlone()
    {
        WithStrip(10, [null, null], [(0, 3), (4, 6)], (strip, _) =>
        {
            Assert.Empty(strip.VoiceBars());
            Assert.Equal(10, strip.Model.Duration);
        });

        WithStrip(10, [2.0, 1.0], [(0, 3), (4, 6)], (strip, _) =>
        {
            Assert.Equal(2, strip.VoiceBars().Count);
            Assert.Equal(10, strip.Model.Duration); // nothing sticks out past the video
            Assert.All(strip.VoiceBars(), b => Assert.Null(b.Overhang));
        });
    }

    [Fact]
    public void TheEndOfTheVideo_StaysThePlaceToSnapTo_AndTheEndOfTheVoiceIsNot()
    {
        var model = new TimelineModel { Width = 600 };
        model.SetLines([new ScriptLine { Start = 0, End = 3, Text = "x" }], 10, voiceEnd: 14);

        Assert.Equal(14, model.Duration, 6);
        Assert.Equal(10, model.VideoSeconds, 6);
        Assert.Equal((0, 14), (model.ViewStart, model.ViewSpan));
        Assert.Equal(10, model.Snap(9.95, [0]), 6); // the end of the video
        Assert.Equal(13.95, model.Snap(13.95, [0]), 6); // not where the voice ends

        // A voice that is over before the video is does not change the length of the time
        model.SetLines([new ScriptLine { Start = 0, End = 3, Text = "x" }], 10, voiceEnd: 8);
        Assert.Equal(10, model.Duration, 6);
    }
}

/// <summary>The words under the strip that say whether the voice is longer or shorter than the lines and the video.</summary>
public sealed class VoiceFitTextTests
{
    private static VoiceFitSummary Summary(int voiced = 4, int notVoiced = 0, int spedUp = 0, int runsOn = 0, double voice = 12, double lines = 12, double end = 12, double video = 12, double late = 0) =>
        new(voiced, notVoiced, spedUp, runsOn, voice, lines, end, video, late);

    [Fact]
    public void ALongerVoice_SaysByHowMuch_WhereItEndsAfterTheVideo_AndHowManyLinesRunOn_InRed()
    {
        var (text, mood) = VoiceFitText.Of(Summary(runsOn: 3, voice: 16.8, end: 14.4, late: 1.1))!.Value;

        Assert.Equal(VoiceFitMood.Bad, mood);
        Assert.Contains(string.Format(VoiceOverStrings.VoiceFitPaceLongerFormat, "0:17", "0:12", 40), text);
        Assert.Contains(string.Format(VoiceOverStrings.VoiceFitAfterEndFormat, "0:02"), text);
        Assert.Contains(string.Format(VoiceOverStrings.VoiceFitRunOnFormat, 3), text);
        Assert.Contains(string.Format(VoiceOverStrings.VoiceFitLateFormat, "0:01"), text);
        Assert.DoesNotContain(VoiceOverStrings.VoiceFitAllFit, text);
    }

    [Fact]
    public void AShorterVoice_SaysSo_WhereItEndsBeforeTheVideo_AndIsNotAWarning()
    {
        var (text, mood) = VoiceFitText.Of(Summary(voice: 8, end: 11, video: 14))!.Value;

        Assert.Equal(VoiceFitMood.Good, mood); // every line is said in its time
        Assert.Contains(string.Format(VoiceOverStrings.VoiceFitPaceShorterFormat, "0:08", "0:12", 33), text);
        Assert.Contains(string.Format(VoiceOverStrings.VoiceFitBeforeEndFormat, "0:03"), text);
        Assert.Contains(VoiceOverStrings.VoiceFitAllFit, text);
    }

    [Fact]
    public void AVoiceThatIsAboutAsLongAsTheLines_AndEndsWithTheVideo_SaysNothingOfTheEnd()
    {
        var (text, _) = VoiceFitText.Of(Summary(voice: 12.2, end: 11.5))!.Value;

        Assert.Contains(string.Format(VoiceOverStrings.VoiceFitPaceSameFormat, "0:12", "0:12"), text);
        Assert.DoesNotContain(string.Format(VoiceOverStrings.VoiceFitBeforeEndFormat, "0:00"), text);
        Assert.DoesNotContain(string.Format(VoiceOverStrings.VoiceFitAfterEndFormat, "0:00"), text);
    }

    [Fact]
    public void LinesSaidFasterAreAWarning_LinesWithNoVoiceYetAreOnlyToldAbout_AndNoVoiceSaysNothing()
    {
        var (faster, warning) = VoiceFitText.Of(Summary(spedUp: 2))!.Value;
        Assert.Equal(VoiceFitMood.Warning, warning);
        Assert.Contains(string.Format(VoiceOverStrings.VoiceFitSpedUpFormat, 2), faster);
        Assert.DoesNotContain(VoiceOverStrings.VoiceFitAllFit, faster);

        var (some, neutral) = VoiceFitText.Of(Summary(notVoiced: 3))!.Value;
        Assert.Equal(VoiceFitMood.Neutral, neutral);
        Assert.Contains(string.Format(VoiceOverStrings.VoiceFitNotVoicedFormat, 3), some);

        Assert.Null(VoiceFitText.Of(Summary(voiced: 0, voice: 0, lines: 0, end: 0)));
    }

    [Fact]
    public void TheLengthsAreMinutesAndSeconds_WithHoursWhenThereAreSome()
    {
        Assert.Equal("1:05", VoiceFitText.Clock(65));
        Assert.Equal("0:00", VoiceFitText.Clock(0.4));
        Assert.Equal("0:00", VoiceFitText.Clock(-3));
        Assert.Equal("1:02:05", VoiceFitText.Clock(3725));
        Assert.Equal("10:00", VoiceFitText.Clock(599.6)); // rounded, not cut
    }
}
