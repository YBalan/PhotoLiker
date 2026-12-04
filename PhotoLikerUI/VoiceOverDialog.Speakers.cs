using PhotoLiker.VoiceOver;

namespace PhotoLikerUI
{
    /// <summary>
    /// The speaker of each line, picked from a list in the grid (and, for the lines that are picked, in the menu of the right button), and the speakers of the script: one is added when a script that was written by hand needs
    /// another voice, and one that says nothing is taken away. Each of these can be taken back (<see cref="UndoCorrection"/>).
    /// </summary>
    internal sealed partial class VoiceOverDialog
    {
        /// <summary>A speaker in the list of the grid: the number the line holds, and what the person reads.</summary>
        internal sealed record SpeakerChoice(int Number, string Label);

        internal readonly Button AddSpeakerButton = new();
        private readonly ToolStripMenuItem _speakerItem = new();
        private List<SpeakerChoice> _speakerChoices = [];

        /// <summary>The speakers the list of the grid offers, in the order of their numbers.</summary>
        internal IReadOnlyList<SpeakerChoice> SpeakerChoices => _speakerChoices;

        /// <summary>How a speaker is called: the name that was given, else "Speaker 2" in the language of the window (the library keeps its own, in English).</summary>
        internal static string LabelOfSpeaker(Script script, int number) =>
            script.Speakers.FirstOrDefault(s => s.Number == number) is { } speaker && !string.IsNullOrWhiteSpace(speaker.Name) ? speaker.Name.Trim() : string.Format(VoiceOverStrings.SpeakerLabelFormat, number + 1);

        // The x at the end of a speaker's row is on for one that says nothing (and not the only one): it follows the lines as they are given to others, and not only when the rows of the speakers are made again
        private void UpdateRemoveSpeakerButtons(bool idle)
        {
            const string prefix = "SpeakerRemove";
            foreach (var button in SpeakersPanel.Controls.OfType<Button>())
            {
                if (button.Name.StartsWith(prefix, StringComparison.Ordinal) && int.TryParse(button.Name.AsSpan(prefix.Length), out var number))
                    button.Enabled = idle && _script is { } script && script.Speakers.Count > 1 && !script.Lines.Any(l => l.Speaker == number);
            }
        }

        private DataGridViewComboBoxColumn MakeSpeakerColumn() => new()
        {
            Name = "Speaker",
            HeaderText = VoiceOverStrings.ColumnSpeaker,
            Width = 118,
            DisplayStyle = DataGridViewComboBoxDisplayStyle.DropDownButton,
            FlatStyle = FlatStyle.Flat,
            DisplayMember = nameof(SpeakerChoice.Label),
            ValueMember = nameof(SpeakerChoice.Number),
            ValueType = typeof(int),
            DataSource = _speakerChoices,
            SortMode = DataGridViewColumnSortMode.NotSortable,
            ToolTipText = VoiceOverStrings.HintSpeakerColumn,
        };

        // The list of the grid is the speakers of the script (and any speaker a line has that the list forgot), by the name they have now
        private void RefreshSpeakerChoices()
        {
            var script = _script;
            var numbers = script is null ? [] : script.Speakers.Select(s => s.Number).Union(script.Lines.Select(l => l.Speaker)).Distinct().Order().ToList();
            _speakerChoices = [.. numbers.Select(n => new SpeakerChoice(n, LabelOfSpeaker(script!, n)))];
            if (ScriptGrid.Columns["Speaker"] is not DataGridViewComboBoxColumn column)
                return;

            var was = _fillingGrid;
            _fillingGrid = true;
            try
            {
                column.DataSource = _speakerChoices;
            }
            finally
            {
                _fillingGrid = was;
            }

            ScriptGrid.InvalidateColumn(column.Index);
        }

        private void WireSpeakerEvents()
        {
            // A speaker that is picked in the list is taken in at once, not when the cell is let go of
            ScriptGrid.CurrentCellDirtyStateChanged += (_, _) =>
            {
                if (ScriptGrid.IsCurrentCellDirty && ScriptGrid.CurrentCell?.OwningColumn?.Name == "Speaker")
                    ScriptGrid.CommitEdit(DataGridViewDataErrorContexts.Commit);
            };
            ScriptGrid.CellValueChanged += (_, e) =>
            {
                if (!_fillingGrid && e.RowIndex >= 0 && e.ColumnIndex >= 0 && ScriptGrid.Columns[e.ColumnIndex].Name == "Speaker")
                    ApplySpeakerCell(e.RowIndex);
            };
            ScriptGrid.DataError += (_, e) => e.ThrowException = false; // a value that is not in the list is put back by the next refresh: no window of the grid's own
            AddSpeakerButton.Click += (_, _) => AddSpeaker();

            _speakerItem.Text = VoiceOverStrings.MenuSpeaker;
        }

        // The cell of a line holds another speaker than the line has: the line is given to them
        private void ApplySpeakerCell(int row)
        {
            if (_script is not { } script || row < 0 || row >= script.Lines.Count)
                return;

            if (ScriptGrid.Rows[row].Cells["Speaker"].Value is not int number)
            {
                UpdateRow(row);
                return;
            }

            if (script.Lines[row].Speaker == number)
                return;

            PushSnapshot();
            ScriptEditor.SetSpeaker(script, [row], number);
            SaveScript();
            LinesChanged(script.Speakers.Count);
        }

        /// <summary>Gives the lines at these places to a speaker of the script.</summary>
        internal void SetSpeakerOf(IReadOnlyList<int> rows, int speaker)
        {
            if (IsRunning || _script is not { } script || rows.Count == 0 || script.Speakers.All(s => s.Number != speaker))
                return;

            CommitTyping();
            StopSound();
            PushSnapshot();
            var speakers = script.Speakers.Count;
            if (ScriptEditor.SetSpeaker(script, rows, speaker) == 0)
            {
                _undo.Pop(); // nothing was changed
                return;
            }

            SaveScript();
            foreach (var row in rows)
                UpdateRow(row);
            LinesChanged(speakers);
        }

        /// <summary>Adds a speaker to the script (a script that is not started yet is started first). Returns the number of the speaker, -1 when it was not added.</summary>
        internal int AddSpeaker()
        {
            if (IsRunning || _video is null)
                return -1;

            CommitTyping();
            var script = EnsureHandScript();
            PushSnapshot();
            var speaker = ScriptEditor.AddSpeaker(script);
            SaveScript();
            RebuildSpeakers();
            RefreshSpeakerChoices();
            UpdateEnabled();
            SetStatus(string.Format(VoiceOverStrings.StatusSpeakerAddedFormat, LabelOfSpeaker(script, speaker.Number)));
            if (SpeakersPanel.Controls.Find($"SpeakerName{speaker.Number}", false) is [{ } name, ..])
            {
                (SpeakersPanel.Parent as ScrollableControl)?.ScrollControlIntoView(name);
                name.Focus();
            }

            return speaker.Number;
        }

        /// <summary>Takes a speaker away; a speaker that some line is said by stays (the person is told).</summary>
        internal bool RemoveSpeaker(int number)
        {
            if (IsRunning || _script is not { } script)
                return false;

            if (script.Lines.Any(l => l.Speaker == number))
            {
                SetStatus(string.Format(VoiceOverStrings.StatusSpeakerBusyFormat, LabelOfSpeaker(script, number)), failure: true);
                return false;
            }

            if (script.Speakers.Count <= 1 || script.Speakers.All(s => s.Number != number))
                return false;

            PushSnapshot();
            ScriptEditor.RemoveSpeaker(script, number);
            SaveScript();
            RebuildSpeakers();
            RefreshSpeakerChoices();
            UpdateEnabled();
            return true;
        }

        // The menu of the right button: the speakers, and a new one, for the lines that are picked
        private void FillSpeakerMenu()
        {
            _speakerItem.DropDownItems.Clear();
            if (_script is not { } script)
                return;

            var rows = SelectedLines;
            var current = rows.Select(r => script.Lines[r].Speaker).Distinct().ToList();
            foreach (var choice in _speakerChoices)
            {
                var number = choice.Number;
                var item = new ToolStripMenuItem(choice.Label) { Checked = current.Count == 1 && current[0] == number };
                item.Click += (_, _) => SetSpeakerOf(SelectedLines, number);
                _speakerItem.DropDownItems.Add(item);
            }

            _speakerItem.DropDownItems.Add(new ToolStripSeparator());
            var added = new ToolStripMenuItem(VoiceOverStrings.MenuNewSpeaker);
            added.Click += (_, _) =>
            {
                var picked = SelectedLines;
                if (AddSpeaker() is var number and >= 0 && picked.Count > 0)
                    SetSpeakerOf(picked, number);
            };
            _speakerItem.DropDownItems.Add(added);
        }
    }
}
