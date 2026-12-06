using PhotoLiker.VoiceOver;

namespace PhotoLikerUI.Tests;

/// <summary>
/// The button of each row of the names and terms: it writes the name in place of the aliases that the person wrote for it, wherever they stand in the script, and shows how many places that is. It makes only
/// the sure corrections; what only sounds alike, or is the name written in another case, stays in the list of corrections, which the person looks through.
/// </summary>
public sealed partial class VoiceOverDialogTests
{
    [Fact]
    public void EachRowOfTheNames_ShowsHowManySureCorrectionsItHas_MakesThemAtOnce_AndUndoTakesThemBack()
    {
        var video = Video();
        if (video is null)
            return;

        var (environment, _) = Env();
        using var _ = TestFfmpeg.Use();
        Ui.Run(() => Create(video, environment, settings: new VoiceOverSettings { Engine = "tone", Glossary = "Олена = Лена\nКиїв", FilmCraftPath = FakeProgram() }), async form =>
        {
            var dialog = await HeardDialog((VoiceOverDialog)form);
            var grid = dialog.NamesGrid;
            var apply = grid.Columns["Apply"]!.Index;
            Assert.Equal(grid.Columns["Aliases"]!.Index + 1, apply); // right after the aliases, before the button that takes the row away
            Assert.Equal(VoiceOverStrings.HintApplyName, grid.Columns["Apply"]!.ToolTipText);

            // The row whose alias stands in the script has the button, with the number of places; the row with nothing to make has none
            Assert.Single(dialog.Proposals);
            Assert.Equal("✓ 1", grid.Rows[0].Cells["Apply"].Value);
            Assert.Equal(string.Format(VoiceOverStrings.ApplyNameFormat, 1, "Олена"), grid.Rows[0].Cells["Apply"].ToolTipText);
            Assert.Equal(string.Empty, grid.Rows[1].Cells["Apply"].Value);
            Assert.Equal(string.Empty, grid.Rows[1].Cells["Apply"].ToolTipText);

            ClickCell(grid, 0, apply);

            Assert.Equal("Привіт, це Олена.", dialog.Script!.Lines[0].Text);
            Assert.Equal("Привіт, це Олена.", dialog.ScriptGrid.Rows[0].Cells["Text"].Value);
            Assert.Empty(dialog.Proposals);
            Assert.Equal(string.Empty, grid.Rows[0].Cells["Apply"].Value); // nothing left to make
            Assert.Equal(string.Format(VoiceOverStrings.StatusCorrectionsMadeFormat, 1), dialog.StatusText);
            Assert.Equal("Олена = Лена\nКиїв", dialog.NamesText); // the table itself is not touched

            ClickCell(grid, 0, apply); // pressed again: nothing is there to make
            Assert.Equal("Привіт, це Олена.", dialog.Script.Lines[0].Text);

            // It is one step of Undo, as the corrections of the list are
            Assert.True(dialog.UndoCorrection());
            Assert.Equal("Привіт, це Лена.", dialog.Script.Lines[0].Text);
            Assert.Equal("✓ 1", grid.Rows[0].Cells["Apply"].Value);
            Assert.False(dialog.UndoCorrection());
        }, seconds: 180);
    }

    [Fact]
    public void TheButtonOfARow_MakesOnlyTheExactAliases_TheNameInAnotherCaseStaysInTheListOfCorrections()
    {
        var video = Video();
        if (video is null)
            return;

        var (environment, _) = Env();
        using var _ = TestFfmpeg.Use();
        Ui.Run(() => Create(video, environment, settings: new VoiceOverSettings { Engine = "tone", Glossary = "лена", FilmCraftPath = FakeProgram() }), async form =>
        {
            var dialog = await HeardDialog((VoiceOverDialog)form);
            var grid = dialog.NamesGrid;
            var apply = grid.Columns["Apply"]!.Index;

            // "Лена" in the script is the name written with a capital: a correction of the list, a guess of the spelling, not an alias that the person gave
            var proposal = Assert.Single(dialog.Proposals);
            Assert.Equal(CorrectionReason.Spelling, proposal.Reason);
            Assert.Equal(string.Empty, grid.Rows[0].Cells["Apply"].Value);

            ClickCell(grid, 0, apply);

            Assert.Equal("Привіт, це Лена.", dialog.Script!.Lines[0].Text); // nothing was written
            Assert.Single(dialog.Proposals);
            Assert.Single(dialog.CorrectionsList.Items);
            Assert.False(dialog.UndoCorrection());

            // The list does it, when the person says so
            dialog.ApplyCorrections();
            Assert.Equal("Привіт, це лена.", dialog.Script.Lines[0].Text);
        }, seconds: 180);
    }

    [Fact]
    public void TheButtonOfARow_FollowsTheTable_WhenARowIsAddedOrItsAliasIsChanged_AndTheEmptyRowHasNone()
    {
        var video = Video();
        if (video is null)
            return;

        var (environment, _) = Env();
        using var _ = TestFfmpeg.Use();
        Ui.Run(() => Create(video, environment, settings: new VoiceOverSettings { Engine = "tone", FilmCraftPath = FakeProgram() }), async form =>
        {
            var dialog = await HeardDialog((VoiceOverDialog)form);
            var grid = dialog.NamesGrid;
            var apply = grid.Columns["Apply"]!.Index;
            Assert.Empty(dialog.Proposals);

            // A row is typed: its button appears when the cell is left
            var row = grid.Rows.Add("Олена", "Лена");
            EndEdit(grid, row, 1);
            Assert.Equal("✓ 1", grid.Rows[row].Cells["Apply"].Value);

            // The alias is changed to words that are not in the script: the button goes
            grid.Rows[row].Cells["Aliases"].Value = "Лєна";
            EndEdit(grid, row, 1);
            Assert.Equal(string.Empty, grid.Rows[row].Cells["Apply"].Value);

            // The empty row at the end is where a new name is typed: pressing there does nothing
            var empty = grid.Rows.Count - 1;
            Assert.True(grid.Rows[empty].IsNewRow);
            ClickCell(grid, empty, apply);
            Assert.Equal("Привіт, це Лена.", dialog.Script!.Lines[0].Text);

            // A row with two aliases that both stand in the script: the number is of all the places
            dialog.Script.Lines[0].Text = "Лена і Оленка, це Лена";
            grid.Rows[row].Cells["Aliases"].Value = "Лена, Оленка";
            EndEdit(grid, row, 1);
            Assert.Equal("✓ 3", grid.Rows[row].Cells["Apply"].Value);
            ClickCell(grid, row, apply);
            Assert.Equal("Олена і Олена, це Олена", dialog.Script.Lines[0].Text);
        }, seconds: 180);
    }

    [Fact]
    public void TheTableOfNames_HasRoomForTheButton_AndForTheNamesAtTheWidthOfTheSteps()
    {
        var (environment, _) = Env();
        Ui.Run(() => Roomy(Create(null, environment, settings: new VoiceOverSettings { Glossary = "Олена = Лена, Оленка" })), async form =>
        {
            var dialog = (VoiceOverDialog)form;
            dialog.PerformLayout();
            var grid = dialog.NamesGrid;

            Assert.True(grid.Columns["Apply"]!.Width >= 40, "the number of places and the tick are seen");
            Assert.True(grid.Columns["Term"]!.Width >= 100, $"the name has room ({grid.Columns["Term"]!.Width})");
            Assert.True(grid.Columns["Aliases"]!.Width >= 100, $"the aliases have room ({grid.Columns["Aliases"]!.Width})");
            Assert.True(grid.Columns.Cast<DataGridViewColumn>().Sum(c => c.Width) <= grid.ClientSize.Width + 2, "the columns are in the table, with no scroll bar of its own");
            await Task.CompletedTask;
        }, seconds: 60);
    }
}
