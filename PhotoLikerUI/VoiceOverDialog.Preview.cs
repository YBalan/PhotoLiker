using PhotoLiker.VoiceOver;

namespace PhotoLikerUI
{
    /// <summary>
    /// The preview of the video at the right of the script: when a line is picked, the video goes to the place where it is said (paused on the picture the first time; a video that is playing goes on playing from there).
    /// The ticks on its slider are the starts of the lines, and what is said in the place where it is, is shown under the picture. The player is made when a line is first picked: the engine of VLC is not started for
    /// a person who never picks one, and it is asked for (downloaded) the first time it is wanted.
    /// </summary>
    internal sealed partial class VoiceOverDialog
    {
        private IVideoPreview? _preview;
        private Task<bool>? _previewStart;

        /// <summary>The small player; null until a line was first picked (or when there is no player on this computer).</summary>
        internal IVideoPreview? Preview => _preview;

        /// <summary>Shows what the main window says about a model or an engine that is being downloaded for this window (its progress), which is behind this window while it is open.</summary>
        internal void ShowModelStatus(string text)
        {
            if (!IsDisposed)
                SetStatus(text);
        }

        /// <summary>The note that stands where the player will be, until it is made, and instead of it when there is no player on this computer (for the tests).</summary>
        internal Label PreviewNote => _previewNote;

        /// <summary>The line that is picked in the script (the row the cursor is in, when it is selected: a click, an arrow key; of many that are picked, the one that was clicked last), or -1 when none is.</summary>
        internal int PickedLine => ScriptGrid.CurrentRow is { Selected: true } current ? current.Index : ScriptGrid.SelectedRows.Count > 0 ? ScriptGrid.SelectedRows.Cast<DataGridViewRow>().Min(r => r.Index) : -1;

        /// <summary>The lines that are picked (a click picks one; Ctrl and Shift pick more), by their place in the script, in order.</summary>
        internal IReadOnlyList<int> SelectedLines => [.. ScriptGrid.SelectedRows.Cast<DataGridViewRow>().Select(r => r.Index).Order()];

        // A line was picked (a click, an arrow key): the video goes to it
        private async Task OnLinePickedAsync()
        {
            if (_fillingGrid || _loading)
                return;

            UpdateEnabled();
            if (PickedLine is var row and >= 0)
                await ShowInPreviewAsync(row);
        }

        /// <summary>Puts the video of the window at the place where a line starts.</summary>
        internal async Task ShowInPreviewAsync(int row)
        {
            if (_video is null || _script is not { } script || row < 0 || row >= script.Lines.Count || IsDisposed)
                return;

            if (_recordState is RecordState.Starting or RecordState.Recording)
                return; // the video is run by the recording: a click on a line does not move it

            try
            {
                if (!await EnsurePreviewAsync() || IsDisposed || _preview is not { } preview)
                    return;

                await preview.ShowAtAsync(_video, (long)Math.Round(script.Lines[row].Start * 1000));
                preview.SetCaption(script.Lines[row].Text);
                Timeline.PlayheadMs = (long)Math.Round(script.Lines[row].Start * 1000);
            }
            catch (Exception ex) when (ex is IOException or InvalidOperationException or NotSupportedException or DllNotFoundException or BadImageFormatException)
            {
                if (!IsDisposed)
                    SetStatus(string.Format(VoiceOverStrings.FailOtherFormat, ex.Message), failure: true);
            }
        }

        /// <summary>
        /// Shows the video in the preview and plays it from its start. This is how a video is looked at without hearing it first (a video that has no sound has no lines to pick, and so nothing else would start
        /// the player). The first time it makes the player, which asks for the engine of VLC when it is not there.
        /// </summary>
        internal async Task PlayVideoAsync()
        {
            if (_video is not { } video || IsDisposed || _recordState != RecordState.Idle)
                return;

            try
            {
                if (!await EnsurePreviewAsync() || IsDisposed || _preview is not { } preview)
                    return;

                await preview.PlayFromAsync(video, 0);
            }
            catch (Exception ex) when (ex is IOException or InvalidOperationException or NotSupportedException or DllNotFoundException or BadImageFormatException)
            {
                if (!IsDisposed)
                    SetStatus(string.Format(VoiceOverStrings.FailOtherFormat, ex.Message), failure: true);
            }
            finally
            {
                if (!IsDisposed)
                    UpdatePreviewStart();
            }
        }

        // The button that starts the video stands under the note until there is a player; it stays away when there is no video, and when the person said no to the player that is not installed
        private void UpdatePreviewStart()
        {
            var declined = _previewStart is { IsCompletedSuccessfully: true, Result: false };
            var show = _video is not null && _preview is null && !declined;
            if (_previewStartBar.Visible != show)
                _previewStartBar.Visible = show;
            PlayVideoButton.Enabled = show && _recordState == RecordState.Idle;
        }

        // The player, made once: the question about the engine is asked once too (a no is a no until the window is opened again)
        private Task<bool> EnsurePreviewAsync() => _previewStart ??= StartPreviewAsync();

        private async Task<bool> StartPreviewAsync()
        {
            if (_env.EnsureVideoEngine is { } ensure && !await ensure())
            {
                if (!IsDisposed)
                    _previewNote.Text = VoiceOverStrings.PreviewNoPlayer;
                return false;
            }

            if (IsDisposed)
                return false;

            var preview = _env.NewPreview?.Invoke() ?? new VideoPlayerPanel { Compact = true };
            preview.View.Dock = DockStyle.Fill;
            preview.Volume = _videoVolume; // the video's own sound is as loud as it was set here, apart from the recording
            preview.KeepCaptionRoom = true; // a line comes and goes with the words: the picture is not to jump with it
            preview.Failed += (message, _) =>
            {
                if (!IsDisposed)
                    SetStatus(message, failure: true);
            };
            preview.TimeChanged += at =>
            {
                preview.SetCaption(LineAt(at)?.Text);
                Timeline.PlayheadMs = at;
            };
            preview.SaidAt = LineTextAt;
            _previewHost.Controls.Add(preview.View);
            _previewNote.Visible = false;
            ApplyTheme(_dark); // the controls of the player are coloured like the rest of the window
            _preview = preview;
            UpdatePreviewMarks();
            UpdatePreviewStart();
            return true;
        }

        private string? LineTextAt(long milliseconds) => LineAt(milliseconds)?.Text;

        /// <summary>The line that is said at a place of the video (milliseconds): the last that has started, while it is said and a little after.</summary>
        private ScriptLine? LineAt(long milliseconds)
        {
            var seconds = milliseconds / 1000.0;
            return _script?.Lines.LastOrDefault(line => line.Start - 0.05 <= seconds && seconds <= line.End + 0.3);
        }

        /// <summary>The ticks of the slider are the starts of the lines.</summary>
        private void UpdatePreviewMarks() => _preview?.SetMarks(_script?.Lines.Select(line => (long)Math.Round(line.Start * 1000)).ToList() ?? []);

        /// <summary>The video of the window is another: the old one is let go of (a file that is shown cannot be moved), and the ticks are the new lines'.</summary>
        private async Task ResetPreviewAsync()
        {
            if (_preview is not { } preview)
                return;

            await preview.StopAsync();
            preview.SetCaption(null);
            UpdatePreviewMarks();

            // The player is there already, so the new video is shown in it at once (paused on its first picture): with no sound there is nothing to hear and no line to pick, and the player has nothing else to start
            if (_video is { } video && !IsDisposed)
            {
                try
                {
                    await preview.ShowAtAsync(video, 0);
                }
                catch (Exception ex) when (ex is IOException or InvalidOperationException or NotSupportedException or DllNotFoundException or BadImageFormatException)
                {
                    if (!IsDisposed)
                        SetStatus(string.Format(VoiceOverStrings.FailOtherFormat, ex.Message), failure: true);
                }
            }
        }
    }
}
