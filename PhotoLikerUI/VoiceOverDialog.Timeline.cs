using PhotoLiker.VoiceOver;

namespace PhotoLikerUI
{
    /// <summary>
    /// The strip of the lines in the time of the video (<see cref="TimelineStrip"/>) and what it does to the script: a click on a block picks the line, a drag moves the lines that are picked or changes the start or the end
    /// of one, and a click on an empty place moves the video there. A drag is one change that can be taken back (Undo), and the lines go to their places in the order when it is over.
    /// </summary>
    internal sealed partial class VoiceOverDialog
    {
        /// <summary>The lines in the time of the video, above the grid.</summary>
        internal readonly TimelineStrip Timeline = new() { Name = "timelineStrip" };

        private bool _draggingLines;

        private void WireTimeline()
        {
            Timeline.LinePicked += OnTimelinePicked;
            Timeline.DragStarted += OnTimelineDragStarted;
            Timeline.LinesDragged += OnTimelineDragged;
            Timeline.DragFinished += OnTimelineDragFinished;
            Timeline.SeekRequested += async seconds => await SeekToAsync(seconds);
            VoiceFitLabel.SizeChanged += (_, _) => OnVoiceFitLabelResized();
        }

        // The strip shows the lines that there are, which of them are picked, and how long the video is
        private void RefreshTimeline()
        {
            Timeline.Dark = _dark;
            Timeline.SetLines(_script?.Lines ?? [], _videoSeconds, _fitInfo);
            Timeline.SetSelected(SelectedLines);
        }

        private void OnTimelinePicked(int index, bool add)
        {
            if (IsRunning || ScriptGrid.IsDisposed || index < 0 || index >= ScriptGrid.Rows.Count)
                return;

            if (!add)
            {
                PickRow(index);
                return;
            }

            // Ctrl: the line is added to the ones that are picked, or taken from them
            var row = ScriptGrid.Rows[index];
            if (row.Selected)
            {
                row.Selected = false;
            }
            else
            {
                // Moving the current cell picks only its row: the rows that were picked are picked again
                var kept = SelectedLines;
                ScriptGrid.CurrentCell = row.Cells["Text"];
                foreach (var other in kept)
                    ScriptGrid.Rows[other].Selected = true;
                row.Selected = true;
            }

            RefreshTimeline();
        }

        // A drag is one change: the script as it was is kept, and the lines are moved as the strip says until the block is let go
        private void OnTimelineDragStarted(IReadOnlyList<int> lines)
        {
            if (IsRunning || _script is null)
                return;

            CommitTyping();
            StopSound();
            PushSnapshot();
            _draggingLines = true;
        }

        private void OnTimelineDragged(IReadOnlyList<(int Index, double Start, double End)> changes)
        {
            if (!_draggingLines || _script is not { } script)
                return;

            foreach (var (index, start, end) in changes)
            {
                if (index < 0 || index >= script.Lines.Count)
                    continue;

                script.Lines[index].Start = start;
                script.Lines[index].End = end;
                UpdateRow(index);
            }

            MarkTimes();
        }

        private void OnTimelineDragFinished()
        {
            if (!_draggingLines || _script is not { } script)
                return;

            _draggingLines = false;
            if (_undo.Count > 0 && _undo.Peek() is { Script: { } before } && before == script.ToJson())
            {
                _undo.Pop(); // the block was let go where it was: nothing was changed
                UpdateEnabled();
                return;
            }

            var picked = SelectedLines.Select(r => script.Lines[r]).ToList();
            var moved = ScriptEditor.SortByStart(script);
            SaveScript();
            if (moved)
                Redisplay(script, picked);
            else
                UpdatePreviewMarks();
            MarkTimes();
            UpdateEnabled();
            SetStatus(string.Empty);
        }

        // An empty place of the strip was clicked: the video goes there (the player is made when it is first wanted)
        private async Task SeekToAsync(double seconds)
        {
            if (IsRunning || _video is not { } video || IsDisposed)
                return;

            try
            {
                if (!await EnsurePreviewAsync() || IsDisposed || _preview is not { } preview)
                    return;

                var milliseconds = (long)Math.Round(seconds * 1000);
                await preview.ShowAtAsync(video, milliseconds);
                Timeline.PlayheadMs = milliseconds;
            }
            catch (Exception ex) when (ex is IOException or InvalidOperationException or NotSupportedException or DllNotFoundException or BadImageFormatException)
            {
                if (!IsDisposed)
                    SetStatus(string.Format(VoiceOverStrings.FailOtherFormat, ex.Message), failure: true);
            }
        }

        /// <summary>Moves the video to a time of the strip (what a click on an empty place does).</summary>
        internal Task SeekAsync(double seconds) => SeekToAsync(seconds);
    }
}
