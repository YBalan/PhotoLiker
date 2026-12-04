using System.ComponentModel;
using PhotoLiker.Video;
using PhotoLiker.VoiceOver;

namespace PhotoLikerUI
{
    /// <summary>
    /// The lines of the script as a person's work: a line is added, cut in two where the cursor is, joined with the next, taken away, moved in time (its Start and End are written in the grid), or all of them come from a file
    /// of subtitles. This is how a script is made for a video that has no sound (there is nothing to hear), or for words that are written already. Lines may lie over each other (the voice says them one after another; the
    /// start of such a line is shown in orange). Each of these can be taken back (<see cref="UndoCorrection"/>): the script as it was is kept before it is changed.
    /// </summary>
    internal sealed partial class VoiceOverDialog
    {
        private const int MaximumUndoSteps = 100;
        private static readonly Color OverlapColor = Color.FromArgb(214, 120, 20);

        internal readonly Button AddLineButton = new();
        internal readonly Button SplitLineButton = new();
        internal readonly Button MergeLinesButton = new();
        internal readonly Button DeleteLineButton = new();
        internal readonly Button ImportSubtitlesButton = new();
        internal readonly Button UndoLinesButton = new();
        private readonly ContextMenuStrip _lineMenu = new();
        private readonly ToolStripMenuItem _addItem = new();
        private readonly ToolStripMenuItem _splitItem = new();
        private readonly ToolStripMenuItem _mergeItem = new();
        private readonly ToolStripMenuItem _deleteItem = new();
        private readonly ToolStripMenuItem _importItem = new();

        /// <summary>Asks which file of subtitles to take (the Open window of Windows); a test answers it. Gets the title, the kinds of file and the folder to begin in; null when nothing was picked.</summary>
        [Browsable(false), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        internal FilePrompt? AskSubtitlesToImport { get; set; }

        /// <summary>Asks a question that is answered yes or no (a test answers it): gets the question.</summary>
        [Browsable(false), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        internal Func<string, bool>? AskYesNo { get; set; }

        // ── The row of buttons above the script ─────────────────────────────

        private FlowLayoutPanel BuildLineTools()
        {
            var row = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, WrapContents = true, Margin = new Padding(0, 0, 0, 3) };
            MakeButton(AddLineButton, VoiceOverStrings.AddLine, 80);
            MakeButton(SplitLineButton, VoiceOverStrings.SplitLine, 60);
            MakeButton(MergeLinesButton, VoiceOverStrings.MergeLines, 56);
            MakeButton(DeleteLineButton, VoiceOverStrings.DeleteLine, 60);
            MakeButton(ImportSubtitlesButton, VoiceOverStrings.ImportSubtitles, 130);
            MakeButton(UndoLinesButton, VoiceOverStrings.UndoLines, 60);
            AddLineButton.Name = "addLineButton";
            SplitLineButton.Name = "splitLineButton";
            MergeLinesButton.Name = "mergeLinesButton";
            DeleteLineButton.Name = "deleteLineButton";
            ImportSubtitlesButton.Name = "importSubtitlesButton";
            UndoLinesButton.Name = "undoLinesButton";
            _toolTip.SetToolTip(AddLineButton, VoiceOverStrings.HintAddLine);
            _toolTip.SetToolTip(SplitLineButton, VoiceOverStrings.HintSplitLine);
            _toolTip.SetToolTip(MergeLinesButton, VoiceOverStrings.HintMergeLines);
            _toolTip.SetToolTip(DeleteLineButton, VoiceOverStrings.HintDeleteLine);
            _toolTip.SetToolTip(ImportSubtitlesButton, VoiceOverStrings.HintImportSubtitles);
            _toolTip.SetToolTip(UndoLinesButton, VoiceOverStrings.HintUndoLines);
            row.Controls.AddRange([AddLineButton, SplitLineButton, MergeLinesButton, DeleteLineButton, ImportSubtitlesButton, UndoLinesButton]);

            // The same, under the right button of the mouse on a line
            _addItem.Text = VoiceOverStrings.AddLine;
            _addItem.ShortcutKeyDisplayString = "Insert";
            _splitItem.Text = VoiceOverStrings.SplitLine;
            _splitItem.ShortcutKeyDisplayString = "Ctrl+Enter";
            _mergeItem.Text = VoiceOverStrings.MergeLines;
            _deleteItem.Text = VoiceOverStrings.DeleteLine;
            _deleteItem.ShortcutKeyDisplayString = "Delete";
            _importItem.Text = VoiceOverStrings.ImportSubtitles;
            _lineMenu.Items.AddRange([_addItem, _splitItem, _mergeItem, _deleteItem, new ToolStripSeparator(), _importItem]);
            ScriptGrid.ContextMenuStrip = _lineMenu;
            return row;
        }

        private void WireLineEvents()
        {
            AddLineButton.Click += (_, _) => AddLine();
            SplitLineButton.Click += (_, _) => SplitLine();
            MergeLinesButton.Click += (_, _) => MergeLines();
            DeleteLineButton.Click += (_, _) => DeleteLine();
            ImportSubtitlesButton.Click += (_, _) => ImportSubtitles();
            UndoLinesButton.Click += (_, _) => UndoCorrection();
            _addItem.Click += (_, _) => AddLine();
            _splitItem.Click += (_, _) => SplitLine();
            _mergeItem.Click += (_, _) => MergeLines();
            _deleteItem.Click += (_, _) => DeleteLine();
            _importItem.Click += (_, _) => ImportSubtitles();

            // The right button picks the line it is on, as the left one does
            ScriptGrid.CellMouseDown += (_, e) =>
            {
                if (e.Button == MouseButtons.Right && e.RowIndex >= 0 && e.RowIndex < ScriptGrid.Rows.Count && !IsRunning)
                    PickRow(e.RowIndex);
            };
            _lineMenu.Opening += (_, _) =>
            {
                var idle = !IsRunning;
                var picked = PickedLine;
                _addItem.Enabled = _importItem.Enabled = idle && _video is not null;
                _splitItem.Enabled = _deleteItem.Enabled = idle && picked >= 0;
                _mergeItem.Enabled = idle && picked >= 0 && _script is { } script && picked < script.Lines.Count - 1;
                _lineMenu.Renderer = _dark ? new DarkToolStripRenderer() : new ToolStripProfessionalRenderer();
                _lineMenu.BackColor = _dark ? ThemeManager.DarkBackAlt : ThemeManager.LightBack;
                _lineMenu.ForeColor = _dark ? ThemeManager.DarkFore : ThemeManager.LightFore;
            };
        }

        private void UpdateLineButtons(bool idle, bool haveVideo, bool haveScript)
        {
            var picked = PickedLine;
            AddLineButton.Enabled = ImportSubtitlesButton.Enabled = idle && haveVideo;
            SplitLineButton.Enabled = DeleteLineButton.Enabled = idle && haveScript && picked >= 0;
            MergeLinesButton.Enabled = idle && haveScript && picked >= 0 && picked < _script!.Lines.Count - 1;
            UndoLinesButton.Enabled = idle && _undo.Count > 0;
        }

        // The keys of the script: Ctrl+Z takes the last change back, Ctrl+Enter cuts the line where the cursor is, Insert adds a line, Delete takes the picked one away (not while a cell is being typed in:
        // there they are the keys of the text)
        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if ((ScriptGrid.ContainsFocus || FocusedControl() == ScriptGrid) && !IsRunning)
            {
                var typing = ScriptGrid.IsCurrentCellInEditMode;
                if (keyData == (Keys.Control | Keys.Z) && FocusedControl() == ScriptGrid && !typing && UndoCorrection())
                    return true;
                if (keyData == (Keys.Control | Keys.Enter) && PickedLine >= 0)
                {
                    SplitLine();
                    return true;
                }

                if (keyData == Keys.Insert && !typing)
                {
                    AddLine();
                    return true;
                }

                if (keyData == Keys.Delete && !typing && PickedLine >= 0)
                {
                    DeleteLine();
                    return true;
                }
            }

            return base.ProcessCmdKey(ref msg, keyData);
        }

        // ── What is being typed ─────────────────────────────────────────────

        // The cell that is typed in (its column) and where the cursor is in it; nothing (null, -1) while no cell is typed in
        private (string? Column, int Caret) CurrentTyping() =>
            ScriptGrid.IsCurrentCellInEditMode && ScriptGrid.EditingControl is TextBox editor && ScriptGrid.CurrentCell is { } cell ? (cell.OwningColumn?.Name, editor.SelectionStart) : (null, -1);

        // What was typed in a cell becomes what the line says before anything is done to the lines. The grid says so when it loses the keyboard (as it does when a button is pressed), but not when the
        // lines are worked on from the keys, or by a test; the text that is in the box is taken into the cell, the box is made new (it is not changed any more), and the line gets it
        private void CommitTyping()
        {
            if (!ScriptGrid.IsCurrentCellInEditMode || ScriptGrid.CurrentCell is not { } cell)
                return;

            var (row, column) = (cell.RowIndex, cell.ColumnIndex);
            ScriptGrid.EndEdit();
            ScriptGrid.CancelEdit();
            OnCellEdited(row, column, now: true);
        }

        // ── Keeping how it was ──────────────────────────────────────────────

        // Keeps the script as it is now, before it is changed: Undo brings it back
        private void PushSnapshot()
        {
            if (_script is null)
                return;

            _undo.Push(new UndoStep(null, _script.ToJson()));
            if (_undo.Count > MaximumUndoSteps)
            {
                var newest = _undo.Take(MaximumUndoSteps).Reverse().ToList(); // the oldest is let go of
                _undo.Clear();
                foreach (var step in newest)
                    _undo.Push(step);
            }
        }

        // The script as it was before a change (see UndoStep): shown again, the line that was picked picked again when it is still there
        private void RestoreScript(string json)
        {
            if (Script.FromJson(json) is not { } restored)
                return;

            var picked = PickedLine;
            ShowScript(restored, keepUndo: true);
            SaveScript();
            if (restored.Lines.Count > 0)
                PickRow(Math.Clamp(picked, 0, restored.Lines.Count - 1));
            SetStatus(VoiceOverStrings.StatusUndone);
        }

        // ── The grid ────────────────────────────────────────────────────────

        private object[] RowOf(Script script, ScriptLine line) => [PlayGlyph, Transcript.Format(line.Start), Transcript.Format(line.End), script.LabelOf(line.Speaker), line.Text, line.Spoken];

        // The row of a line shows what the line is now
        private void UpdateRow(int row)
        {
            if (_script is null || row < 0 || row >= ScriptGrid.Rows.Count || row >= _script.Lines.Count)
                return;

            var values = RowOf(_script, _script.Lines[row]);
            var cells = ScriptGrid.Rows[row].Cells;
            _fillingGrid = true;
            try
            {
                for (var i = 0; i < values.Length; i++)
                    cells[i].Value = values[i];
            }
            finally
            {
                _fillingGrid = false;
            }
        }

        /// <summary>The start of a line that begins before an earlier line has ended is shown in orange (the voice says the two one after the other).</summary>
        private void MarkOverlaps()
        {
            if (_script is null)
                return;

            var overlapping = ScriptEditor.Overlapping(_script);
            for (var row = 0; row < ScriptGrid.Rows.Count && row < overlapping.Count; row++)
            {
                var cell = ScriptGrid.Rows[row].Cells["Start"];
                cell.Style.ForeColor = overlapping[row] ? OverlapColor : Color.Empty;
                cell.ToolTipText = overlapping[row] ? VoiceOverStrings.HintOverlap : string.Empty;
            }
        }

        /// <summary>Picks a line, with the cursor in its text (the row is picked, and what is typed next goes into the line).</summary>
        internal void PickRow(int row)
        {
            if (row < 0 || row >= ScriptGrid.Rows.Count)
                return;

            ScriptGrid.CurrentCell = ScriptGrid.Rows[row].Cells["Text"];
            ScriptGrid.Rows[row].Selected = true;
        }

        // What follows any change of the lines
        private void LinesChanged(int speakersBefore)
        {
            if (_script is null)
                return;

            _scriptEmpty.Visible = _script.Lines.Count == 0;
            if (_script.Speakers.Count != speakersBefore)
                RebuildSpeakers();
            RecomputeProposals();
            UpdatePreviewMarks();
            MarkOverlaps();
            UpdateEnabled();
        }

        // The script that the lines are put in: the one there is, or an empty one the person starts (the language they say the words are in, when they said)
        private Script EnsureHandScript()
        {
            if (_script is null)
                ShowScript(ScriptEditor.NewByHand(LanguageHint()));
            return _script!;
        }

        /// <summary>The language the person says the words are in (the box of the language of the video); null while it is left to be found out.</summary>
        private string? LanguageHint() => Pick(LanguageCombo, "auto") is var code && code != "auto" && code.Length > 0 ? code : null;

        // A script that was written has no language until the words are looked at (the voice, the translation and the subtitles need one)
        private void EnsureScriptLanguage(Script script)
        {
            if (script.Language.Length > 0)
                return;

            script.Language = LanguageHint() ?? SubtitleReader.GuessLanguage(string.Join(' ', script.Lines.Select(l => l.Text))) ?? "en";
            SaveScript();
        }

        // ── Add, cut, join, take away ───────────────────────────────────────

        /// <summary>Adds an empty line after the one that is picked (at the end when none is), and puts the cursor in it.</summary>
        internal void AddLine()
        {
            if (IsRunning || _video is null)
                return;

            CommitTyping();
            var script = EnsureHandScript();
            StopSound();
            PushSnapshot();
            var speakers = script.Speakers.Count;
            var at = ScriptEditor.Add(script, PickedLine, _videoSeconds);
            SaveScript();
            InsertRow(at);
            LinesChanged(speakers);
            PickRow(at);
        }

        /// <summary>Takes the picked line away; the one after it is picked.</summary>
        internal void DeleteLine()
        {
            var row = PickedLine;
            if (IsRunning || _script is not { } script || row < 0 || row >= script.Lines.Count)
                return;

            CommitTyping();
            StopSound();
            PushSnapshot();
            var next = ScriptEditor.Delete(script, row);
            SaveScript();
            _fillingGrid = true;
            try
            {
                ScriptGrid.Rows.RemoveAt(row);
            }
            finally
            {
                _fillingGrid = false;
            }

            LinesChanged(script.Speakers.Count);
            PickRow(next);
        }

        /// <summary>
        /// Cuts the picked line in two where the cursor is (in the Said or the To say box that is being typed in; with none, at the word nearest the middle): the time is shared by the letters on each side.
        /// </summary>
        internal void SplitLine()
        {
            var row = PickedLine;
            if (IsRunning || _script is not { } script || row < 0 || row >= script.Lines.Count)
                return;

            // The cursor is in the box that is typed in; its text becomes the text of the line first
            var inSpoken = false;
            var caret = -1;
            if (CurrentTyping() is ({ } column, var at) && ScriptGrid.CurrentCell?.RowIndex == row && column is "Text" or "Spoken")
                (inSpoken, caret) = (column == "Spoken", at);

            CommitTyping();
            if (inSpoken && string.IsNullOrWhiteSpace(script.Lines[row].Spoken))
                (inSpoken, caret) = (false, -1); // nothing to cut in an empty box: the line is cut in the middle

            StopSound();
            PushSnapshot();
            var second = ScriptEditor.Split(script, row, inSpoken, caret);
            SaveScript();
            UpdateRow(row);
            InsertRow(second);
            LinesChanged(script.Speakers.Count);
            PickRow(second);
        }

        /// <summary>Joins the picked line with the one after it.</summary>
        internal void MergeLines()
        {
            var row = PickedLine;
            if (IsRunning || _script is not { } script || row < 0 || row + 1 >= script.Lines.Count)
                return;

            CommitTyping();
            StopSound();
            PushSnapshot();
            ScriptEditor.Merge(script, row);
            SaveScript();
            UpdateRow(row);
            _fillingGrid = true;
            try
            {
                ScriptGrid.Rows.RemoveAt(row + 1);
            }
            finally
            {
                _fillingGrid = false;
            }

            LinesChanged(script.Speakers.Count);
            PickRow(row);
        }

        private void InsertRow(int at)
        {
            _fillingGrid = true;
            try
            {
                ScriptGrid.Rows.Insert(at, RowOf(_script!, _script!.Lines[at]));
            }
            finally
            {
                _fillingGrid = false;
            }
        }

        // ── The time of a line ──────────────────────────────────────────────

        // The Start or the End of a line was written in its cell
        private void EditTime(int row, bool start, string typed, bool now)
        {
            var script = _script!;
            var line = script.Lines[row];
            if (!Transcript.TryParseTime(typed, out var seconds))
            {
                UpdateRow(row);
                SetStatus(string.Format(VoiceOverStrings.StatusNotATimeFormat, typed.Trim()), failure: true);
                return;
            }

            if (Math.Abs((start ? line.Start : line.End) - seconds) < 0.0005)
            {
                UpdateRow(row); // the same time, written in the way the window shows it
                return;
            }

            PushSnapshot();
            if (start)
            {
                ScriptEditor.SetStart(script, row, seconds);
            }
            else if (!ScriptEditor.SetEnd(script, row, seconds))
            {
                _undo.Pop(); // nothing was changed
                UpdateRow(row);
                SetStatus(VoiceOverStrings.StatusEndBeforeStart, failure: true);
                return;
            }

            var moved = ScriptEditor.SortByStart(script);
            SaveScript();
            SetStatus(string.Empty);
            if (moved)
            {
                // The line went to another place in the order: the grid is made again, with the line still picked. When the grid itself says the cell was let go of (now is false) that waits until it is done:
                // it does not take its rows being changed from under it there
                void Show()
                {
                    var at = script.Lines.IndexOf(line);
                    if (IsDisposed || _script != script || at < 0)
                        return;

                    ShowScript(script, keepUndo: true);
                    PickRow(at);
                }

                if (now)
                    Show();
                else
                    BeginInvoke(Show);
                return;
            }

            UpdateRow(row);
            UpdatePreviewMarks();
            MarkOverlaps();
        }

        // ── Subtitles ───────────────────────────────────────────────────────

        private static string KindsOfSubtitles => $"{VoiceOverStrings.FilterSubtitlesImport}|*.srt;*.vtt|{VoiceOverStrings.FilterAllFiles}|*.*";

        /// <summary>
        /// Takes the lines from a file of subtitles (.srt or .vtt): each subtitle is a line with its times, said by the first speaker, in the language the person said the video is in (else the one the words are
        /// told to be in). The lines that were in the script are replaced (after asking), and the speakers stay. Returns whether the lines were taken.
        /// </summary>
        internal bool ImportSubtitles()
        {
            if (IsRunning || _video is null)
                return false;

            var start = Path.GetDirectoryName(_video) ?? string.Empty;
            string? picked;
            if (AskSubtitlesToImport is { } prompt)
            {
                picked = prompt(VoiceOverStrings.PickSubtitlesTitle, KindsOfSubtitles, start);
            }
            else
            {
                using var dialog = new OpenFileDialog { Title = VoiceOverStrings.PickSubtitlesTitle, Filter = KindsOfSubtitles, InitialDirectory = Directory.Exists(start) ? start : string.Empty, CheckFileExists = true };
                picked = dialog.ShowDialog(this) == DialogResult.OK ? dialog.FileName : null;
            }

            if (picked is null)
                return false;

            var hint = LanguageHint();
            string text;
            try
            {
                text = SubtitleReader.ReadText(picked, hint);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                SetStatus(string.Format(VoiceOverStrings.FailOtherFormat, ex.Message), failure: true);
                return false;
            }

            var cues = SubtitleReader.Parse(text);
            if (cues.Count == 0)
            {
                SetStatus(VoiceOverStrings.StatusImportNone, failure: true);
                return false;
            }

            if (_script is { Lines.Count: > 0 } existing && !Ask(string.Format(VoiceOverStrings.ConfirmImportFormat, existing.Lines.Count, cues.Count)))
                return false;

            CommitTyping();
            var language = hint ?? SubtitleReader.GuessLanguage(string.Join(' ', cues.Select(c => c.Text))) ?? "en";
            var script = EnsureHandScript();
            PushSnapshot();
            ShowScript(ScriptEditor.FromCues(cues, language, script.Speakers), keepUndo: true);
            SaveScript();
            SetStatus(string.Format(VoiceOverStrings.StatusImportedFormat, cues.Count, SpeechLanguages.Describe(language)));
            return true;
        }

        // ── Asking ──────────────────────────────────────────────────────────

        private bool Ask(string question) =>
            AskYesNo is { } answer ? answer(question) : MessageBox.Show(this, question, VoiceOverStrings.DialogTitle, MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes;

        // The Hear button: hearing makes the script anew, so what the person made of it (corrections, translations, lines written or imported) is not thrown away without asking
        private async Task ListenClickedAsync()
        {
            if (_script is { Lines.Count: > 0 } script && !Ask(string.Format(VoiceOverStrings.ConfirmHearAgainFormat, script.Lines.Count)))
                return;

            await ListenAsync();
        }
    }
}
