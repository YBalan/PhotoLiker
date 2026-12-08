using System.ComponentModel;
using PhotoLiker.VoiceOver;

namespace PhotoLikerUI
{
    /// <summary>
    /// The times of the lines as a person's work, beyond writing them in the grid: a text that is pasted is cut into lines and laid over a time; the lines that are picked are spread over a time, moved, or stretched to a new start
    /// and end; the voice is fitted to the time (and the lines whose voice does not fit are marked); and a time is taken from the place the video is at (so that a video with no sound can be marked as it plays).
    /// </summary>
    internal sealed partial class VoiceOverDialog
    {
        // The colours of an end that does not fit its voice: the voice is said a little faster to fit; it is too long and runs on (the same as the voice bars of the strip)
        private static readonly Color SpedUpColor = TimelineStrip.SpedUpColor;
        private static readonly Color RunsOnColor = TimelineStrip.RunsOnColor;

        internal readonly Button PasteTextButton = new();
        internal readonly Button LineTimesButton = new();
        internal readonly Button FitToVoiceButton = new();
        internal readonly Button AddHereButton = new();
        internal readonly Button StartHereButton = new();
        internal readonly Button EndHereButton = new();
        private readonly ToolStripMenuItem _pasteItem = new();
        private readonly ToolStripMenuItem _timesItem = new();

        // How long the voice of a line is (what the voice said, with the text it said): the lines whose voice does not fit are marked by it
        private readonly Dictionary<ScriptLine, (string Said, double Seconds)> _voiceLengths = [];

        // How the voice of each line goes with its time as it was last worked out (null while the voices are not known), and how the voice as a whole goes with the lines and the video
        private IReadOnlyList<VoiceFitInfo>? _fitInfo;
        private VoiceFitSummary? _fitSummary;
        private int _fitVersion;
        private int _fitLabelWidth;
        private string? _timelineTip;

        /// <summary>The words under the strip that tell whether the voice is longer or shorter than the lines and the video (not shown while no line has a voice).</summary>
        internal readonly Label VoiceFitLabel = new() { Name = "voiceFitLabel", AutoSize = false, Dock = DockStyle.Top, Visible = false, Margin = new Padding(0, 0, 0, 3), Padding = new Padding(2, 0, 0, 0) };

        /// <summary>How the voice as a whole goes with the lines and the video, as it is shown now (null when the voices are not known).</summary>
        internal VoiceFitSummary? VoiceFitOverall => _fitSummary;

        /// <summary>Asks for a text to paste (the window that does); a test answers it. Null when nothing was asked for.</summary>
        [Browsable(false), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        internal Func<PasteTextOffer, PasteTextRequest?>? AskPasteText { get; set; }

        /// <summary>Asks what to do to the times of the lines that are picked (the window that does); a test answers it.</summary>
        [Browsable(false), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        internal Func<LineTimesOffer, LineTimesRequest?>? AskTimes { get; set; }

        private void AddTimeTools(FlowLayoutPanel row)
        {
            MakeIconButton(PasteTextButton, AppIcons.PasteText, VoiceOverStrings.PasteText, VoiceOverStrings.HintPasteText, gapAfter: 8);
            MakeIconButton(LineTimesButton, AppIcons.LineTimes, VoiceOverStrings.LineTimes, VoiceOverStrings.HintLineTimes);
            MakeIconButton(FitToVoiceButton, AppIcons.FitToVoice, VoiceOverStrings.FitToVoice, VoiceOverStrings.HintFitToVoice, gapAfter: 8);
            MakeIconButton(AddHereButton, AppIcons.MarkAdd, VoiceOverStrings.AddHere, VoiceOverStrings.HintAddHere);
            MakeIconButton(StartHereButton, AppIcons.MarkStart, VoiceOverStrings.StartHere, VoiceOverStrings.HintStartHere);
            MakeIconButton(EndHereButton, AppIcons.MarkEnd, VoiceOverStrings.EndHere, VoiceOverStrings.HintEndHere);
            PasteTextButton.Name = "pasteTextButton";
            LineTimesButton.Name = "lineTimesButton";
            FitToVoiceButton.Name = "fitToVoiceButton";
            AddHereButton.Name = "addHereButton";
            StartHereButton.Name = "startHereButton";
            EndHereButton.Name = "endHereButton";
            row.Controls.AddRange([PasteTextButton, LineTimesButton, FitToVoiceButton, AddHereButton, StartHereButton, EndHereButton]);

            _pasteItem.Text = VoiceOverStrings.PasteText;
            _timesItem.Text = VoiceOverStrings.LineTimes;
        }

        private void WireTimeEvents()
        {
            PasteTextButton.Click += (_, _) => PasteText();
            LineTimesButton.Click += (_, _) => ChangeTimes();
            FitToVoiceButton.Click += async (_, _) => await FitToVoiceAsync();
            AddHereButton.Click += async (_, _) => await MarkFromPlayerAsync(PlayerMark.AddLine);
            StartHereButton.Click += async (_, _) => await MarkFromPlayerAsync(PlayerMark.Start);
            EndHereButton.Click += async (_, _) => await MarkFromPlayerAsync(PlayerMark.End);
            _pasteItem.Click += (_, _) => PasteText();
            _timesItem.Click += (_, _) => ChangeTimes();
        }

        private void UpdateTimeButtons(bool idle, bool haveVideo, bool haveScript)
        {
            var picked = PickedLine;
            PasteTextButton.Enabled = AddHereButton.Enabled = idle && haveVideo;
            LineTimesButton.Enabled = FitToVoiceButton.Enabled = idle && haveScript;
            StartHereButton.Enabled = EndHereButton.Enabled = idle && haveScript && picked >= 0;
            _pasteItem.Enabled = idle && haveVideo;
            _timesItem.Enabled = idle && haveScript;
        }

        // The end of a line is marked when its voice does not fit its time, and the two kinds of marks are told when a line has been added, moved or heard
        private void MarkTimes()
        {
            MarkOverlaps();
            MarkVoiceFit();
            RefreshTimeline();
        }

        // ── A text that is pasted ───────────────────────────────────────────

        /// <summary>
        /// Asks for a text and makes lines of it: cut into sentences, paragraphs or lines, laid one after the other over the time that was asked, by the length of the words (or equally). The lines there are may be replaced.
        /// Returns whether lines were made.
        /// </summary>
        internal bool PasteText()
        {
            if (IsRunning || _video is null)
                return false;

            CommitTyping();
            var choices = _speakerChoices.Count > 0 ? _speakerChoices : [new SpeakerChoice(0, string.Format(VoiceOverStrings.SpeakerLabelFormat, 1))];
            var speaker = PickedLine is >= 0 and var picked && _script is { } current && picked < current.Lines.Count ? current.Lines[picked].Speaker : choices[0].Number;
            var offer = new PasteTextOffer(_videoSeconds, choices, speaker, _script is { Lines.Count: > 0 }, _dark);
            PasteTextRequest? request;
            if (AskPasteText is { } answer)
            {
                request = answer(offer);
            }
            else
            {
                using var dialog = new PasteTextDialog(offer);
                request = dialog.ShowDialog(this) == DialogResult.OK ? dialog.Request : null;
            }

            if (request is null || request.Pieces.Count == 0)
                return false;

            if (request.Replace && _script is { Lines.Count: > 0 } existing && !Ask(string.Format(VoiceOverStrings.ConfirmPasteFormat, existing.Lines.Count, request.Pieces.Count)))
                return false;

            var script = EnsureHandScript();
            StopSound();
            PushSnapshot();
            var first = ScriptEditor.Spread(script, request.Pieces, request.Speaker, request.From, request.To, request.Gap, request.ByLetters, request.Replace);
            EnsureScriptLanguage(script);
            SaveScript();
            ShowScript(script, keepUndo: true);
            if (first >= 0)
                PickRow(first);
            SetStatus(string.Format(VoiceOverStrings.StatusPastedFormat, request.Pieces.Count, Transcript.Format(request.From), Transcript.Format(request.To)));
            return true;
        }

        // ── The times of the lines that are picked ──────────────────────────

        /// <summary>
        /// Asks what to do to the times of the lines that are picked (all of them when none is): lay them over a time again, move them, or stretch them to a new start and end. Returns whether the times were changed.
        /// </summary>
        internal bool ChangeTimes()
        {
            if (IsRunning || _script is not { Lines.Count: > 0 } script)
                return false;

            CommitTyping();
            var all = SelectedLines.Count == 0;
            var rows = all ? [.. Enumerable.Range(0, script.Lines.Count)] : SelectedLines;
            var offer = new LineTimesOffer(rows.Count, all, rows.Min(r => script.Lines[r].Start), rows.Max(r => script.Lines[r].End), _dark);
            LineTimesRequest? request;
            if (AskTimes is { } answer)
            {
                request = answer(offer);
            }
            else
            {
                using var dialog = new LineTimesDialog(offer);
                request = dialog.ShowDialog(this) == DialogResult.OK ? dialog.Request : null;
            }

            return request is not null && ApplyTimes(script, rows, request);
        }

        private bool ApplyTimes(Script script, IReadOnlyList<int> rows, LineTimesRequest request)
        {
            StopSound();
            var lines = rows.Select(r => script.Lines[r]).ToList();
            PushSnapshot();
            string status;
            switch (request.Mode)
            {
                case TimesMode.Spread when ScriptEditor.Respread(script, rows, request.From, request.To, request.Gap, request.ByLetters):
                    status = string.Format(VoiceOverStrings.StatusSpreadFormat, rows.Count, Transcript.Format(request.From), Transcript.Format(request.To));
                    break;
                case TimesMode.Shift:
                    var targets = request.ToTheEnd ? [.. Enumerable.Range(rows[0], script.Lines.Count - rows[0])] : rows;
                    var moved = ScriptEditor.Shift(script, targets, request.Seconds);
                    if (moved == 0)
                    {
                        _undo.Pop();
                        SetStatus(VoiceOverStrings.StatusShiftNone, failure: true);
                        return false;
                    }

                    lines = [.. targets.Select(r => script.Lines[r])];
                    status = string.Format(VoiceOverStrings.StatusShiftedFormat, targets.Count, moved.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture));
                    break;
                case TimesMode.Stretch when ScriptEditor.Stretch(script, rows, request.From, request.To):
                    status = string.Format(VoiceOverStrings.StatusStretchedFormat, rows.Count, Transcript.Format(request.From), Transcript.Format(request.To));
                    break;
                default:
                    _undo.Pop(); // nothing was changed
                    SetStatus(VoiceOverStrings.TimesBad, failure: true);
                    return false;
            }

            ScriptEditor.SortByStart(script);
            SaveScript();
            Redisplay(script, lines);
            SetStatus(status);
            return true;
        }

        // The lines are shown again (their times and their order may be others), with the lines that were picked picked again
        private void Redisplay(Script script, IReadOnlyList<ScriptLine> picked)
        {
            ShowScript(script, keepUndo: true);
            var rows = picked.Select(l => script.Lines.IndexOf(l)).Where(i => i >= 0).Order().ToList();
            if (rows.Count == 0)
                return;

            PickRow(rows[^1]);
            foreach (var row in rows)
                ScriptGrid.Rows[row].Selected = true;
        }

        // ── The voice and the time ──────────────────────────────────────────

        /// <summary>
        /// The lines begin and end where their voice does (see <see cref="VoiceFit.Apply"/>): the voice of each line is measured (what it said before, as it is now), the times are written to the lines, and the ones whose voice
        /// runs on push the next ones later. False when the voice has said none of the lines yet.
        /// </summary>
        internal async Task<bool> FitToVoiceAsync()
        {
            if (IsRunning || _script is not { Lines.Count: > 0 } script)
                return false;

            CommitTyping();
            if (await MeasureVoiceAsync() is not { } lengths)
            {
                SetStatus(VoiceOverStrings.StatusFitNoVoice, failure: true);
                return false;
            }

            if (IsDisposed || _script != script)
                return false;

            PushSnapshot();
            var changed = VoiceFit.Apply(script, lengths);
            if (changed == 0)
            {
                _undo.Pop();
                MarkVoiceFit();
                SetStatus(VoiceOverStrings.StatusFitNothing);
                return true;
            }

            ScriptEditor.SortByStart(script);
            SaveScript();
            Redisplay(script, SelectedLines.Select(r => script.Lines[r]).ToList());
            SetStatus(string.Format(VoiceOverStrings.StatusFittedFormat, changed));
            return true;
        }

        /// <summary>
        /// How long the voice of each line is, from the files of the phrases the voice has made for the lines as they are now (null for a line it has not said). Null when it has said none. What was found is kept to mark
        /// the lines whose voice does not fit.
        /// </summary>
        internal async Task<IReadOnlyList<double?>?> MeasureVoiceAsync()
        {
            if (_script is not { Lines.Count: > 0 } script || EnsureWork() is not { } work)
                return null;

            if (_voices.Count == 0)
                await RefreshVoicesAsync();

            var settings = ReadSettings();
            var engine = GetEngine(settings.Engine);
            var engineKey = engine?.CacheKey ?? settings.Engine;
            var chosen = VoiceOverWork.ChooseVoices(script, _voices);
            var join = VoiceOverWork.JoinCharactersOf(engine, settings.JoinLines);
            var files = new List<string?>();
            for (var i = 0; i < script.Lines.Count; i++)
                files.Add(chosen.TryGetValue(script.Lines[i].Speaker, out var voice) ? work.PhraseOf(script, i, engineKey, voice, settings.Speed, join) : null);

            if (files.All(f => f is null) || IsDisposed)
            {
                // Nothing is said in this language or with this voice (yet): what was shown of another one is not true of it
                if (!IsDisposed)
                    ForgetVoiceLengths();
                return null;
            }

            IReadOnlyList<double?> seconds;
            try
            {
                seconds = await VoiceFit.MeasureAsync(files, _env.Ffmpeg, _lifetime.Token);
            }
            catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException or VoiceOverException)
            {
                return null; // a file that is gone, or being written: the lines are not marked
            }

            if (IsDisposed || _script != script)
                return null;

            _voiceLengths.Clear();
            for (var i = 0; i < script.Lines.Count; i++)
            {
                if (seconds[i] is { } length)
                    _voiceLengths[script.Lines[i]] = (script.Lines[i].ToSay.Trim(), length);
            }

            MarkVoiceFit();
            RefreshTimeline(); // the bars of the strip are of these lengths
            return seconds;
        }

        /// <summary>The lengths of the voices that are known and are of the words the lines say now (null for the others).</summary>
        private List<double?> KnownVoiceLengths(Script script) =>
            [.. script.Lines.Select(l => _voiceLengths.TryGetValue(l, out var known) && known.Said == l.ToSay.Trim() ? (double?)known.Seconds : null)];

        /// <summary>The end of a line is orange when its voice is said faster to fit, and red when it is too long for its time; its tip says by how much.</summary>
        private void MarkVoiceFit()
        {
            if (_script is not { } script)
                return;

            var lengths = KnownVoiceLengths(script);
            var check = lengths.Any(l => l is not null) ? VoiceFit.Check(script, lengths) : null;
            _fitInfo = check;
            _fitSummary = check is null ? null : VoiceFit.Summarize(script, check, _videoSeconds);
            for (var row = 0; row < ScriptGrid.Rows.Count && row < script.Lines.Count; row++)
            {
                var cell = ScriptGrid.Rows[row].Cells["End"];
                var info = check?[row];
                (cell.Style.ForeColor, cell.ToolTipText) = info?.Fit switch
                {
                    LineFit.SpedUp => (SpedUpColor, string.Format(VoiceOverStrings.HintVoiceSpedUpFormat, info.Voice, info.Room, info.Speed)),
                    LineFit.RunsOn => (RunsOnColor, string.Format(VoiceOverStrings.HintVoiceRunsOnFormat, info.Voice, info.Room)),
                    _ => (Color.Empty, string.Empty),
                };
            }

            ShowVoiceFit();
        }

        // What was measured is of the voice that said it: when there is no voice for the lines as they are, nothing is shown of it
        private void ForgetVoiceLengths()
        {
            _voiceLengths.Clear();
            MarkVoiceFit();
            RefreshTimeline();
        }

        /// <summary>Says under the strip whether the voice is longer or shorter than the lines and the video, in the colour of how bad that is, and tells the strip's tip what its colours are.</summary>
        private void ShowVoiceFit()
        {
            var shown = _fitSummary is { } summary ? VoiceFitText.Of(summary) : null;
            VoiceFitLabel.Visible = shown is not null;
            if (shown is { } found)
            {
                VoiceFitLabel.Text = found.Text;
                VoiceFitLabel.ForeColor = found.Mood switch
                {
                    VoiceFitMood.Good => TimelineStrip.FitsColor,
                    VoiceFitMood.Warning => SpedUpColor,
                    VoiceFitMood.Bad => RunsOnColor,
                    _ => _dark ? ThemeManager.DarkFore : ThemeManager.LightFore,
                };
                FitLabelHeight();
            }


            // The tips are set when they change, not at every move of a dragged block (setting a tip that is showing hides it)
            var tip = shown is null ? VoiceOverStrings.HintTimeline : VoiceOverStrings.HintTimeline + "\n\n" + VoiceOverStrings.HintVoiceFit;
            if (tip != _timelineTip)
            {
                _timelineTip = tip;
                _toolTip.SetToolTip(Timeline, tip);
                _toolTip.SetToolTip(VoiceFitLabel, VoiceOverStrings.HintVoiceFit);
            }
        }

        // The label is as high as its words need at the width it has (two lines when they do not fit one)
        private void FitLabelHeight()
        {
            var width = Math.Max(120, VoiceFitLabel.Width - VoiceFitLabel.Padding.Horizontal);
            var size = TextRenderer.MeasureText(VoiceFitLabel.Text, VoiceFitLabel.Font, new Size(width, int.MaxValue), TextFormatFlags.WordBreak | TextFormatFlags.NoPadding);
            _fitLabelWidth = VoiceFitLabel.Width;
            VoiceFitLabel.Height = size.Height + 3;
        }

        private void OnVoiceFitLabelResized()
        {
            if (VoiceFitLabel.Visible && VoiceFitLabel.Width != _fitLabelWidth)
                FitLabelHeight();
        }

        /// <summary>
        /// Measures the voice of the lines as the files have it now (silently), so that the strip and the words under it show how it fits: a video that was voiced before shows it when it is opened, and another language,
        /// voice or pace shows its own.
        /// </summary>
        private async Task RefreshVoiceFitAsync()
        {
            if (IsDisposed || IsRunning || _script is not { Lines.Count: > 0 })
                return;

            try
            {
                await MeasureVoiceAsync();
            }
            catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException or VoiceOverException or OperationCanceledException or ObjectDisposedException)
            {
                // The files could not be read just now (or the window is closing): nothing is shown of them
            }
        }

        // The pace, the voice of a speaker or the way lines are said together was changed: measured again a moment after the last change (a pace that is turned up with the arrow is not measured at each step)
        private async void ScheduleVoiceFit()
        {
            if (_loading)
                return;

            var version = ++_fitVersion;
            try
            {
                await Task.Delay(400, _lifetime.Token);
                if (version == _fitVersion && !IsDisposed)
                    await RefreshVoiceFitAsync();
            }
            catch (OperationCanceledException)
            {
                // the window is closing
            }
        }

        // ── A time from the player ──────────────────────────────────────────

        /// <summary>What a time that is taken from the place the video is at is for.</summary>
        internal enum PlayerMark
        {
            /// <summary>A new line that starts there.</summary>
            AddLine,

            /// <summary>The start of the picked line.</summary>
            Start,

            /// <summary>The end of the picked line.</summary>
            End,
        }

        /// <summary>
        /// Takes a time from the place the video is at: a new line there, or the start or the end of the picked line. The player is opened first when there is none (it is not until a line is picked): then the person moves
        /// the video to the place, and asks again. Returns whether a time was taken.
        /// </summary>
        internal async Task<bool> MarkFromPlayerAsync(PlayerMark what)
        {
            if (IsRunning || _video is null)
                return false;

            if (_preview is null)
            {
                if (!await EnsurePreviewAsync() || IsDisposed || _preview is not { } opened)
                    return false;

                await opened.ShowAtAsync(_video, PickedLine >= 0 && _script is { } picked && PickedLine < picked.Lines.Count ? (long)Math.Round(picked.Lines[PickedLine].Start * 1000) : 0);
                SetStatus(VoiceOverStrings.StatusPlayerOpened);
                return false;
            }

            var seconds = _preview.TimeMs / 1000.0;
            if (what == PlayerMark.AddLine)
            {
                AddNewLine(script => ScriptEditor.AddAt(script, seconds, _videoSeconds));
                return true;
            }

            var row = PickedLine;
            if (_script is not { } script || row < 0 || row >= script.Lines.Count)
            {
                SetStatus(VoiceOverStrings.StatusPickLineFirst, failure: true);
                return false;
            }

            CommitTyping();
            EditTime(row, what == PlayerMark.Start, Transcript.Format(seconds), now: true);
            return true;
        }
    }
}
