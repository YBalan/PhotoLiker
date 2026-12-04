using System.Globalization;
using PhotoLiker.VoiceOver;

namespace PhotoLikerUI
{
    /// <summary>What the window knows when it asks for a text to paste: how long the video is, who may say it, and whether there are lines already.</summary>
    internal sealed record PasteTextOffer(double VideoSeconds, IReadOnlyList<VoiceOverDialog.SpeakerChoice> Speakers, int Speaker, bool HasLines, bool Dark);

    /// <summary>A text that was pasted, cut into pieces, with how they are to be laid on the time.</summary>
    internal sealed record PasteTextRequest(IReadOnlyList<string> Pieces, int Speaker, double From, double To, double Gap, bool ByLetters, bool Replace);

    /// <summary>What is done to the times of the lines that are picked.</summary>
    internal enum TimesMode
    {
        /// <summary>Laid one after the other over a time again.</summary>
        Spread,

        /// <summary>Moved later or earlier.</summary>
        Shift,

        /// <summary>Fitted to a new start and a new end, the spaces between them in proportion.</summary>
        Stretch,
    }

    /// <summary>What the window knows when it asks what to do to the times: how many lines, whether none was picked (all of them are), and where they are.</summary>
    internal sealed record LineTimesOffer(int Count, bool All, double First, double Last, bool Dark);

    /// <summary>What the person asked to do to the times of the lines.</summary>
    internal sealed record LineTimesRequest(TimesMode Mode, double From, double To, double Gap, bool ByLetters, double Seconds, bool ToTheEnd);

    /// <summary>The small windows of the Computer voice window that ask for more than a question can: a text to paste, what to do to the times, and which subtitles of the video to take.</summary>
    internal static class LineDialogParts
    {
        public static TableLayoutPanel Root() => new() { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, ColumnCount = 1, Padding = new Padding(14, 12, 14, 10), Dock = DockStyle.Fill };

        public static FlowLayoutPanel Row(params Control[] controls)
        {
            var row = new FlowLayoutPanel { AutoSize = true, WrapContents = true, Margin = new Padding(0, 2, 0, 2) };
            row.Controls.AddRange(controls);
            return row;
        }

        public static Label Caption(string text) => new() { Text = text, AutoSize = true, Margin = new Padding(0, 6, 6, 0) };

        public static TextBox Box(int width, string text = "") => new() { Width = width, Text = text, Margin = new Padding(0, 3, 10, 0) };

        public static ComboBox Combo(int width) => new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = width, Margin = new Padding(0, 3, 10, 0) };

        // A list that is as wide as its longest item (the texts differ in each language of the window)
        public static void FitToItems(ComboBox combo)
        {
            var widest = combo.Items.Cast<object>().Select(item => TextRenderer.MeasureText(item.ToString() ?? string.Empty, combo.Font).Width).DefaultIfEmpty(0).Max();
            combo.Width = Math.Max(combo.Width, widest + SystemInformation.VerticalScrollBarWidth + 10);
        }

        public static void Setup(Form form, string title, bool dark, Control root, Button accept, Button cancel)
        {
            form.Text = title;
            form.StartPosition = FormStartPosition.CenterParent;
            form.Icon = DialogIcons.VoiceOver;
            form.FormBorderStyle = FormBorderStyle.FixedDialog;
            form.MinimizeBox = form.MaximizeBox = false;
            form.ShowInTaskbar = false;
            form.AutoScaleMode = AutoScaleMode.Font;
            form.AutoSize = true;
            form.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            form.Controls.Add(root);
            form.AcceptButton = accept;
            form.CancelButton = cancel;
            ThemeManager.Apply(form, dark);
            var inputBack = dark ? ThemeManager.DarkBackAlt : ThemeManager.LightBackAlt;
            foreach (var control in All(form))
            {
                if (control is Label or CheckBox or RadioButton or GroupBox)
                    control.BackColor = Color.Transparent;
                if (control is TextBox or ComboBox or ListBox)
                    control.BackColor = inputBack;
            }
        }

        private static IEnumerable<Control> All(Control root)
        {
            yield return root;
            foreach (Control child in root.Controls)
                foreach (var descendant in All(child))
                    yield return descendant;
        }

        public static FlowLayoutPanel Buttons(Button ok, Button cancel)
        {
            var buttons = new FlowLayoutPanel { AutoSize = true, FlowDirection = FlowDirection.RightToLeft, Dock = DockStyle.Fill, Margin = new Padding(0, 10, 0, 0) };
            buttons.Controls.Add(cancel);
            buttons.Controls.Add(ok);
            return buttons;
        }

        public static bool TryGap(string text, out double gap) =>
            double.TryParse(text.Trim().Replace(',', '.'), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out gap) && gap >= 0 && gap <= ScriptEditor.MaximumGapSeconds;
    }

    /// <summary>Asks for a text to say: the words, how to cut them into lines, the time they are to take, who says them.</summary>
    internal sealed class PasteTextDialog : Form
    {
        private readonly PasteTextOffer _offer;
        internal readonly TextBox TextBox = LineDialogParts.Box(480);
        internal readonly ComboBox SplitCombo = LineDialogParts.Combo(130);
        internal readonly ComboBox SpeakerCombo = LineDialogParts.Combo(130);
        internal readonly TextBox FromBox = LineDialogParts.Box(70);
        internal readonly TextBox ToBox = LineDialogParts.Box(70);
        internal readonly TextBox GapBox = LineDialogParts.Box(40, "0.3");
        internal readonly ComboBox ShareCombo = LineDialogParts.Combo(150);
        internal readonly CheckBox ReplaceCheck = new() { AutoSize = true, Margin = new Padding(0, 4, 0, 0) };
        internal readonly Label CountLabel = new() { AutoSize = true, Margin = new Padding(0, 6, 12, 0) };
        internal readonly Label ProblemLabel = new() { AutoSize = true, ForeColor = Color.Firebrick, Margin = new Padding(0, 6, 0, 0), MaximumSize = new Size(480, 0) };
        internal readonly Button OkButton = new() { Text = VoiceOverStrings.PasteOk, AutoSize = true, MinimumSize = new Size(100, 28) };
        private readonly Button _cancel = new() { Text = VoiceOverStrings.PasteCancel, DialogResult = DialogResult.Cancel, AutoSize = true, MinimumSize = new Size(90, 28) };

        public PasteTextDialog(PasteTextOffer offer)
        {
            _offer = offer;
            TextBox.Multiline = true;
            TextBox.AcceptsReturn = true;
            TextBox.ScrollBars = ScrollBars.Vertical;
            TextBox.Height = 180;
            TextBox.Margin = new Padding(0, 2, 0, 4);
            TextBox.MaxLength = 1_000_000;

            SplitCombo.Items.AddRange([VoiceOverStrings.PasteSentences, VoiceOverStrings.PasteParagraphs, VoiceOverStrings.PasteLines]);
            SplitCombo.SelectedIndex = 0;
            foreach (var choice in offer.Speakers)
                SpeakerCombo.Items.Add(choice.Label);
            SpeakerCombo.SelectedIndex = Math.Max(0, offer.Speakers.ToList().FindIndex(s => s.Number == offer.Speaker));
            ShareCombo.Items.AddRange([VoiceOverStrings.ShareByLetters, VoiceOverStrings.ShareEqually]);
            LineDialogParts.FitToItems(ShareCombo);
            ShareCombo.SelectedIndex = 0;
            FromBox.Text = Transcript.Format(0);
            ToBox.Text = offer.VideoSeconds > 0 ? Transcript.Format(offer.VideoSeconds) : string.Empty;
            ReplaceCheck.Text = VoiceOverStrings.PasteReplace;
            ReplaceCheck.Checked = offer.HasLines;
            ReplaceCheck.Visible = offer.HasLines;

            var root = LineDialogParts.Root();
            root.Controls.Add(LineDialogParts.Caption(VoiceOverStrings.PasteLabelText));
            root.Controls.Add(TextBox);
            root.Controls.Add(LineDialogParts.Row(LineDialogParts.Caption(VoiceOverStrings.PasteSplitBy), SplitCombo, LineDialogParts.Caption(VoiceOverStrings.PasteSpeaker), SpeakerCombo));
            root.Controls.Add(LineDialogParts.Row(LineDialogParts.Caption(VoiceOverStrings.PasteFrom), FromBox, LineDialogParts.Caption(VoiceOverStrings.PasteTo), ToBox, LineDialogParts.Caption(VoiceOverStrings.PasteGap), GapBox, ShareCombo));
            root.Controls.Add(ReplaceCheck);
            root.Controls.Add(LineDialogParts.Row(CountLabel, ProblemLabel));
            root.Controls.Add(LineDialogParts.Buttons(OkButton, _cancel));

            LineDialogParts.Setup(this, VoiceOverStrings.PasteTitle, offer.Dark, root, OkButton, _cancel);
            ProblemLabel.ForeColor = Color.Firebrick;
            TextBox.TextChanged += (_, _) => ShowCount();
            SplitCombo.SelectedIndexChanged += (_, _) => ShowCount();
            OkButton.Click += (_, _) =>
            {
                if (TryBuild(out var request))
                {
                    Request = request;
                    DialogResult = DialogResult.OK;
                }
            };
            ShowCount();
        }

        /// <summary>What was asked, once the window was closed with Make lines.</summary>
        public PasteTextRequest? Request { get; private set; }

        private IReadOnlyList<string> Pieces() => TextSplitter.Pieces(TextBox.Text, SplitCombo.SelectedIndex switch { 1 => SplitBy.Paragraph, 2 => SplitBy.Line, _ => SplitBy.Sentence });

        private void ShowCount() => CountLabel.Text = string.Format(VoiceOverStrings.PasteCountFormat, Pieces().Count);

        /// <summary>Reads the window; false (and says what is wrong) when there is no text, or the times are not times.</summary>
        internal bool TryBuild(out PasteTextRequest? request)
        {
            request = null;
            var pieces = Pieces();
            if (pieces.Count == 0)
            {
                ProblemLabel.Text = VoiceOverStrings.PasteNoText;
                return false;
            }

            if (!Transcript.TryParseTime(FromBox.Text, out var from) || !Transcript.TryParseTime(ToBox.Text, out var to) || to <= from || !LineDialogParts.TryGap(GapBox.Text, out var gap))
            {
                ProblemLabel.Text = VoiceOverStrings.PasteBadTime;
                return false;
            }

            ProblemLabel.Text = string.Empty;
            var speaker = _offer.Speakers.Count > 0 ? _offer.Speakers[Math.Clamp(SpeakerCombo.SelectedIndex, 0, _offer.Speakers.Count - 1)].Number : 0;
            request = new PasteTextRequest(pieces, speaker, from, to, gap, ShareCombo.SelectedIndex == 0, ReplaceCheck.Checked);
            return true;
        }
    }

    /// <summary>Asks what to do to the times of the lines that are picked: spread them over a time, move them, or stretch them to a new start and end.</summary>
    internal sealed class LineTimesDialog : Form
    {
        internal readonly RadioButton SpreadRadio = new() { Text = VoiceOverStrings.TimesSpread, AutoSize = true, Checked = true, Margin = new Padding(0, 6, 0, 0) };
        internal readonly RadioButton ShiftRadio = new() { Text = VoiceOverStrings.TimesShift, AutoSize = true, Margin = new Padding(0, 6, 0, 0) };
        internal readonly RadioButton StretchRadio = new() { Text = VoiceOverStrings.TimesStretch, AutoSize = true, Margin = new Padding(0, 6, 0, 0) };
        internal readonly TextBox SpreadFromBox = LineDialogParts.Box(70);
        internal readonly TextBox SpreadToBox = LineDialogParts.Box(70);
        internal readonly TextBox GapBox = LineDialogParts.Box(40, "0.3");
        internal readonly ComboBox ShareCombo = LineDialogParts.Combo(150);
        internal readonly TextBox SecondsBox = LineDialogParts.Box(60, "1");
        internal readonly CheckBox ToTheEndCheck = new() { Text = VoiceOverStrings.TimesAndAfter, AutoSize = true, Margin = new Padding(0, 4, 0, 0) };
        internal readonly TextBox StretchFromBox = LineDialogParts.Box(70);
        internal readonly TextBox StretchToBox = LineDialogParts.Box(70);
        internal readonly Label ProblemLabel = new() { AutoSize = true, ForeColor = Color.Firebrick, Margin = new Padding(0, 6, 0, 0), MaximumSize = new Size(470, 0) };
        internal readonly Button OkButton = new() { Text = VoiceOverStrings.TimesOk, AutoSize = true, MinimumSize = new Size(100, 28) };
        private readonly Button _cancel = new() { Text = VoiceOverStrings.PasteCancel, DialogResult = DialogResult.Cancel, AutoSize = true, MinimumSize = new Size(90, 28) };

        public LineTimesDialog(LineTimesOffer offer)
        {
            ShareCombo.Items.AddRange([VoiceOverStrings.ShareByLetters, VoiceOverStrings.ShareEqually]);
            LineDialogParts.FitToItems(ShareCombo);
            ShareCombo.SelectedIndex = 0;
            SpreadFromBox.Text = StretchFromBox.Text = Transcript.Format(offer.First);
            SpreadToBox.Text = StretchToBox.Text = Transcript.Format(offer.Last);

            var which = new Label
            {
                Text = string.Format(offer.All ? VoiceOverStrings.TimesAllFormat : VoiceOverStrings.TimesPickedFormat, offer.Count, Transcript.Format(offer.First), Transcript.Format(offer.Last)),
                AutoSize = true,
                MaximumSize = new Size(470, 0),
                Margin = new Padding(0, 0, 0, 4),
            };

            var root = LineDialogParts.Root();
            root.Controls.Add(which);
            root.Controls.Add(SpreadRadio);
            root.Controls.Add(LineDialogParts.Row(LineDialogParts.Caption(VoiceOverStrings.PasteFrom), SpreadFromBox, LineDialogParts.Caption(VoiceOverStrings.PasteTo), SpreadToBox, LineDialogParts.Caption(VoiceOverStrings.PasteGap), GapBox, ShareCombo));
            root.Controls.Add(ShiftRadio);
            root.Controls.Add(LineDialogParts.Row(SecondsBox, LineDialogParts.Caption(VoiceOverStrings.TimesSeconds)));
            root.Controls.Add(ToTheEndCheck);
            root.Controls.Add(StretchRadio);
            root.Controls.Add(LineDialogParts.Row(LineDialogParts.Caption(VoiceOverStrings.TimesFirstStarts), StretchFromBox, LineDialogParts.Caption(VoiceOverStrings.TimesLastEnds), StretchToBox));
            root.Controls.Add(ProblemLabel);
            root.Controls.Add(LineDialogParts.Buttons(OkButton, _cancel));

            LineDialogParts.Setup(this, VoiceOverStrings.TimesTitle, offer.Dark, root, OkButton, _cancel);
            ProblemLabel.ForeColor = Color.Firebrick;
            OkButton.Click += (_, _) =>
            {
                if (TryBuild(out var request))
                {
                    Request = request;
                    DialogResult = DialogResult.OK;
                }
            };
        }

        /// <summary>What was asked, once the window was closed with Apply.</summary>
        public LineTimesRequest? Request { get; private set; }

        /// <summary>Reads the window; false (and says what is wrong) when a time is not a time.</summary>
        internal bool TryBuild(out LineTimesRequest? request)
        {
            request = null;
            ProblemLabel.Text = VoiceOverStrings.TimesBad;
            if (ShiftRadio.Checked)
            {
                if (!double.TryParse(SecondsBox.Text.Trim().Replace(',', '.'), NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var seconds) || !double.IsFinite(seconds) || seconds == 0)
                    return false;

                request = new LineTimesRequest(TimesMode.Shift, 0, 0, 0, true, seconds, ToTheEndCheck.Checked);
            }
            else
            {
                var spread = SpreadRadio.Checked;
                if (!Transcript.TryParseTime(spread ? SpreadFromBox.Text : StretchFromBox.Text, out var from) || !Transcript.TryParseTime(spread ? SpreadToBox.Text : StretchToBox.Text, out var to) || to <= from)
                    return false;

                var gap = 0.0;
                if (spread && !LineDialogParts.TryGap(GapBox.Text, out gap))
                    return false;

                request = new LineTimesRequest(spread ? TimesMode.Spread : TimesMode.Stretch, from, to, gap, ShareCombo.SelectedIndex == 0, 0, false);
            }

            ProblemLabel.Text = string.Empty;
            return true;
        }
    }

    /// <summary>Asks which of the tracks of subtitles that are inside a video to take.</summary>
    internal sealed class SubtitleTrackDialog : Form
    {
        internal readonly ListBox TrackList = new() { Width = 460, Height = 120, IntegralHeight = false, Margin = new Padding(0, 4, 0, 4) };
        internal readonly Button OkButton = new() { Text = VoiceOverStrings.PickTrackOk, AutoSize = true, MinimumSize = new Size(100, 28), DialogResult = DialogResult.OK };
        private readonly Button _cancel = new() { Text = VoiceOverStrings.PasteCancel, DialogResult = DialogResult.Cancel, AutoSize = true, MinimumSize = new Size(90, 28) };

        public SubtitleTrackDialog(IReadOnlyList<string> tracks, int first, bool dark)
        {
            TrackList.Items.AddRange([.. tracks]);
            TrackList.SelectedIndex = Math.Clamp(first, 0, Math.Max(0, tracks.Count - 1));
            TrackList.DoubleClick += (_, _) => OkButton.PerformClick();

            var root = LineDialogParts.Root();
            root.Controls.Add(LineDialogParts.Caption(VoiceOverStrings.PickTrackLabel));
            root.Controls.Add(TrackList);
            root.Controls.Add(LineDialogParts.Buttons(OkButton, _cancel));
            LineDialogParts.Setup(this, VoiceOverStrings.PickTrackTitle, dark, root, OkButton, _cancel);
        }

        /// <summary>The place of the track that was picked in the list the window was given.</summary>
        public int Track => TrackList.SelectedIndex;
    }
}
