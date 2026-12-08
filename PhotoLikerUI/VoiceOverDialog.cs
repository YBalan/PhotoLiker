using System.ComponentModel;
using PhotoLiker.Video;
using PhotoLiker.VoiceOver;

namespace PhotoLikerUI
{
    /// <summary>
    /// The Computer voice window (card #71): a video with speech becomes a video with a new voice. Three groups of steps, left to right and top to bottom: hear the video (the sound, the words with their
    /// times, who speaks when, the two put together as a script that can be corrected, with the names and terms of the glossary proposed for the words that were written wrong), give it a voice (in another language
    /// if wanted: the translation by an AI service, the voice by Piper, Windows or a speech service, one voice for each speaker) and make the video (FilmCraft puts the voice under the video, adds the subtitles
    /// and evens the loudness out). The work is done by <see cref="VoiceOverWork"/>, which has no window; see <see cref="VoiceOverDialog.Run"/> for the part that works.
    /// </summary>
    internal sealed partial class VoiceOverDialog : Form
    {
        private readonly string? _firstVideo;
        private readonly string _settingsFile;
        private readonly bool _dark;
        private readonly VoiceOverEnvironment _env;
        private readonly ToolTip _toolTip = new() { AutoPopDelay = 15000, InitialDelay = 400 };

        // The video and the folder
        internal readonly TextBox VideoBox = new();
        internal readonly Button BrowseButton = new();
        internal readonly TextBox FolderBox = new();
        internal readonly Button FolderButton = new();
        internal readonly Button OpenFolderButton = new();
        internal readonly TextBox AudioBox = new();
        internal readonly Button AudioBrowseButton = new();
        internal readonly Button AudioClearButton = new();
        private readonly Label _infoLabel = new();

        // 1. Hear
        internal readonly ComboBox HearWithCombo = new(); // where the words are heard: on this computer (Whisper), by OpenAI or by Gemini
        internal readonly ComboBox LanguageCombo = new();
        internal readonly NumericUpDown SpeakersNumeric = new() { Minimum = 0, Maximum = 8, Width = 56, TextAlign = HorizontalAlignment.Right, Margin = new Padding(0, 1, 6, 1) };
        internal readonly CheckBox NormalizeCheck = new();
        internal readonly Button ListenButton = new();
        internal readonly Button PlayVideoButton = new(); // shows the video in the preview and plays it, without the video being heard first
        internal readonly DataGridView NamesGrid = new();
        internal readonly Button AddPeopleButton = new();

        // The script and what goes with it
        internal readonly DataGridView ScriptGrid = new();
        internal readonly TableLayoutPanel SpeakersPanel = new();
        internal readonly CheckedListBox CorrectionsList = new();
        internal readonly Button ApplyCorrectionsButton = new();
        private readonly Label _scriptEmpty = new();

        // The AI that corrects the lines, and the preview of the video
        internal readonly Label AiLabel = new();
        internal readonly ComboBox AiCombo = new();
        internal readonly Button AiLineButton = new();
        internal readonly Button AiAllButton = new();
        internal readonly WrappedPlaceholderTextBox AiNotesBox = new();
        private readonly Label _aiNotesLabel = new();
        private readonly Panel _previewHost = new();
        private readonly Label _previewNote = new();
        private readonly TableLayoutPanel _previewStartBar = new();

        // 2. Voice (the AI services and Translate are beside the AI buttons above the script)
        internal readonly ComboBox VoiceLanguageCombo = new();
        internal readonly ComboBox EngineCombo = new();
        internal readonly Button AiServicesButton = new();
        internal readonly NumericUpDown SpeedNumeric = new() { Minimum = (decimal)VoiceOverSettings.MinSpeed, Maximum = (decimal)VoiceOverSettings.MaxSpeed, Increment = 0.05m, DecimalPlaces = 2, Value = 1, Width = 64, TextAlign = HorizontalAlignment.Right, Margin = new Padding(0, 1, 6, 1) };
        internal readonly Button TranslateLineButton = new();
        internal readonly Button TranslateAllButton = new();
        internal readonly Button VoiceButton = new();
        internal readonly Button OpenReplicasButton = new();

        // 3. Video
        internal readonly ComboBox OriginalCombo = new();
        internal readonly NumericUpDown OriginalDbNumeric = new() { Minimum = -60, Maximum = 0, Width = 56, TextAlign = HorizontalAlignment.Right, Margin = new Padding(0, 1, 6, 1) };
        internal readonly NumericUpDown LoudnessNumeric = new() { Minimum = -40, Maximum = 0, Width = 56, TextAlign = HorizontalAlignment.Right, Margin = new Padding(0, 1, 6, 1) };
        internal readonly ComboBox VideoCodecCombo = new(); // how the picture of the finished video is written (H.265 or H.264)
        internal readonly ComboBox AudioFormatCombo = new(); // the kind of file Save the audio offers first (MP3 or WAV)
        internal readonly CheckBox BurnCheck = new();
        internal readonly CheckBox OriginalTrackCheck = new();
        internal readonly CheckBox RecordingsCheck = new();
        internal readonly CheckBox JoinLinesCheck = new();
        internal readonly Button ExportSubtitlesButton = new();

        // FilmCraft: the link to its page, where it is, and the two things it is asked to make
        internal readonly LinkLabel FilmCraftLink = new();
        internal readonly Label FilmCraftLabel = new();
        internal readonly Button FilmCraftFindButton = new();
        internal readonly Button MakeVideoButton = new();
        internal readonly Button SaveProjectButton = new();
        internal readonly Button SaveAudioButton = new();
        internal readonly Button OpenProjectButton = new();
        internal readonly Button PlayResultButton = new(); // plays the finished video in the video player of Windows (icon only: it sits beside Make the video)

        // The work
        internal readonly Button DoAllButton = new();
        internal readonly Button StopButton = new();
        internal readonly Button CloseButton = new();
        private readonly ProgressBar _progress = new();
        private readonly Label _statusLabel = new();

        private bool _loading = true;

        // The preloader: a cover over the window with a moving bar, while the video, its subtitles, its script and the voices are being read (the window is made at once, and these take a moment)
        internal readonly Panel LoadingPanel = new();
        private readonly Label _loadingLabel = new();
        private readonly ProgressBar _loadingBar = new();
        private readonly TableLayoutPanel _loadingCard = new();

        /// <summary>The part of the screen the window may use when it is made: the working area of the screen the mouse is on. A test of the 1024 x 768 screen of the GitHub runner gives its own, so that the window is made as it is there.</summary>
        internal static Func<Rectangle> WorkingAreaOfScreen { get; set; } = () => Screen.FromPoint(MousePosition).WorkingArea;

        /// <param name="videoPath">The video to give a voice; null opens the window empty and asks for one.</param>
        /// <param name="settingsFile">Where the values of the window are kept between two uses.</param>
        /// <param name="environment">What the window needs from the program around it: the models and where they come from, the keys of the AI services, FilmCraft.</param>
        public VoiceOverDialog(string? videoPath, bool dark, string settingsFile, VoiceOverEnvironment environment)
        {
            _firstVideo = videoPath;
            _dark = dark;
            _settingsFile = settingsFile;
            _env = environment;

            Text = VoiceOverStrings.DialogTitle;
            FormBorderStyle = FormBorderStyle.Sizable;
            Icon = DialogIcons.VoiceOver;
            StartPosition = FormStartPosition.CenterParent;
            ShowInTaskbar = false;
            MinimizeBox = false;

            // Big enough for the steps, the script and the preview, but never bigger than the screen it opens on (a laptop has 768 lines)
            var screen = WorkingAreaOfScreen();
            MinimumSize = new Size(Math.Min(1240, screen.Width - 40), Math.Min(700, screen.Height - 60));
            ClientSize = new Size(Math.Min(1500, screen.Width - 60), Math.Min(1020, screen.Height - 100));

            var root = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 4, Padding = new Padding(10) };
            root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            root.Controls.Add(BuildTop(), 0, 0);
            root.Controls.Add(BuildBody(), 0, 1);
            root.Controls.Add(BuildStatus(), 0, 2);
            root.Controls.Add(BuildButtons(), 0, 3);
            Controls.Add(root);
            BuildLoading();
            Controls.Add(LoadingPanel);
            LoadingPanel.BringToFront();

            CancelButton = CloseButton;
            FillCombos();
            FillAiCombo();
            FillMicrophones();
            Apply(VoiceOverSettings.Load(settingsFile));
            WireEvents();
            ConfigureGrid();
            ApplyTheme(dark);
            _loading = false;
            ShowNoVideo();
            RefreshFilmCraft();
            UpdateEnabled();
            if (videoPath is not null)
                ShowLoading(VoiceOverStrings.LoadingVideo); // it is there from the first picture of the window, not after it

            Shown += async (_, _) =>
            {
                try
                {
                    ArrangeSplitters();
                }
                catch (Exception ex) when (ex is InvalidOperationException or ArgumentException)
                {
                    // A window too small for its splitters leaves them where they are: the window still opens the video (it did not, once, on a screen of 768 lines)
                }

                await OpenAsync();
            };
            FormClosing += (_, e) => OnClosing(e);
            Disposed += (_, _) =>
            {
                // A form can be disposed twice (when it is closed, and by whoever made it), so nothing here may mind being done again
                _toolTip.Dispose();
                _running?.Cancel();
                AbandonRecording();
                StopRecordingPlayback();
                _playPicture?.Dispose();
                _stopListenPicture?.Dispose();
                StopSound();
                _soundTimer.Dispose();
                AiLineButton.Image?.Dispose();
                TranslateLineButton.Image?.Dispose();
                foreach (var button in _iconButtons)
                    button.Image?.Dispose();
            };
        }

        /// <summary>The finished video, once one was made (what the window hands back).</summary>
        public string? SavedPath { get; private set; }

        /// <summary>The preloader is up: the video and what goes with it are being read.</summary>
        internal bool IsLoading => _loadingUp;

        // Kept apart from the panel's own Visible, which says no until the window is shown
        private bool _loadingUp;

        /// <summary>The words the preloader shows.</summary>
        internal string LoadingText => _loadingLabel.Text;

        private void BuildLoading()
        {
            LoadingPanel.Name = "loadingPanel";
            LoadingPanel.Dock = DockStyle.Fill;
            LoadingPanel.Visible = false;

            _loadingLabel.AutoSize = true;
            _loadingLabel.Font = new Font(SystemFonts.MessageBoxFont ?? SystemFonts.DefaultFont, FontStyle.Bold);
            _loadingLabel.Anchor = AnchorStyles.None;
            _loadingLabel.Margin = new Padding(0, 0, 0, 10);
            _loadingBar.Style = ProgressBarStyle.Marquee;
            _loadingBar.MarqueeAnimationSpeed = 0; // it moves while the cover is up
            _loadingBar.Size = new Size(LogicalToDeviceUnits(320), LogicalToDeviceUnits(10));
            _loadingBar.Anchor = AnchorStyles.None;
            _loadingBar.Margin = new Padding(0);

            _loadingCard.AutoSize = true;
            _loadingCard.ColumnCount = 1;
            _loadingCard.RowCount = 2;
            _loadingCard.Controls.Add(_loadingLabel, 0, 0);
            _loadingCard.Controls.Add(_loadingBar, 0, 1);
            LoadingPanel.Controls.Add(_loadingCard);
            LoadingPanel.Resize += (_, _) => CenterLoading();
            _loadingCard.SizeChanged += (_, _) => CenterLoading();
        }

        // The words and the bar are in the middle of the window
        private void CenterLoading() => _loadingCard.Location = new Point(Math.Max(0, (LoadingPanel.ClientSize.Width - _loadingCard.Width) / 2), Math.Max(0, (LoadingPanel.ClientSize.Height - _loadingCard.Height) / 2));

        /// <summary>Covers the window with the preloader (the words say what is being read); what it covers cannot be clicked.</summary>
        private void ShowLoading(string text)
        {
            _loadingLabel.Text = text;
            _loadingUp = true;
            LoadingPanel.Visible = true;
            LoadingPanel.BringToFront();
            _loadingBar.MarqueeAnimationSpeed = 30;
            CenterLoading();
        }

        // What is being read now (the preloader stays up)
        private void SetLoading(string text)
        {
            if (!_loadingUp)
                return;

            _loadingLabel.Text = text;
            CenterLoading();
            LoadingPanel.Update();
        }

        private void HideLoading()
        {
            if (IsDisposed)
                return;

            _loadingUp = false;
            _loadingBar.MarqueeAnimationSpeed = 0;
            LoadingPanel.Visible = false;
        }

        // ── Building the window ─────────────────────────────────────────────

        private static Label Caption(string text) => new() { Text = text, AutoSize = true, Anchor = AnchorStyles.Left, Margin = new Padding(0, 4, 8, 2) };

        private static Label Heading(string text) => new()
        {
            Text = text,
            AutoSize = true,
            Font = new Font(SystemFonts.MessageBoxFont ?? SystemFonts.DefaultFont, FontStyle.Bold),
            Margin = new Padding(0, 6, 0, 2),
        };

        private static Button MakeButton(Button button, string text, int minimumWidth = 88)
        {
            button.Text = text;
            button.AutoSize = true;
            button.MinimumSize = new Size(minimumWidth, 26);
            button.Margin = new Padding(0, 1, 6, 1);
            return button;
        }

        private readonly List<Button> _iconButtons = [];

        /// <summary>
        /// A button that shows a picture and no words, so that a row of many is small: its name is the first line of its tip, and what a screen reader says. <paramref name="gapAfter"/> is the room to leave after it,
        /// to tell one kind of tool from the next.
        /// </summary>
        private Button MakeIconButton(Button button, Func<Bitmap> picture, string name, string hint, int gapAfter = 0)
        {
            button.Text = string.Empty;
            button.AccessibleName = name;
            button.Image = AppIcons.Sized(LogicalToDeviceUnits(16), picture);
            button.ImageAlign = ContentAlignment.MiddleCenter;
            button.AutoSize = false;
            button.MinimumSize = Size.Empty;
            button.Size = new Size(LogicalToDeviceUnits(32), LogicalToDeviceUnits(28));
            button.Margin = new Padding(0, 1, LogicalToDeviceUnits(4 + gapAfter), 1);
            _toolTip.SetToolTip(button, name + Environment.NewLine + hint);
            _iconButtons.Add(button);
            return button;
        }

        private TableLayoutPanel BuildTop()
        {
            var row = new TableLayoutPanel { Dock = DockStyle.Top, AutoSize = true, ColumnCount = 4, RowCount = 5, Margin = new Padding(0) };
            row.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            row.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            row.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            row.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));

            VideoBox.ReadOnly = true;
            VideoBox.Dock = DockStyle.Fill;
            VideoBox.Margin = new Padding(0, 2, 6, 2);
            MakeButton(BrowseButton, VoiceOverStrings.Browse);
            _toolTip.SetToolTip(BrowseButton, VoiceOverStrings.HintBrowse);
            _infoLabel.AutoSize = true;
            _infoLabel.Margin = new Padding(0, 2, 0, 2);

            FolderBox.Dock = DockStyle.Fill;
            FolderBox.Margin = new Padding(0, 2, 6, 2);
            MakeButton(FolderButton, VoiceOverStrings.Browse);
            MakeButton(OpenFolderButton, VoiceOverStrings.OpenFolder);
            var folderCaption = Caption(VoiceOverStrings.LabelFolder);
            _toolTip.SetToolTip(folderCaption, VoiceOverStrings.HintFolder);
            _toolTip.SetToolTip(FolderBox, VoiceOverStrings.HintFolder);
            _toolTip.SetToolTip(FolderButton, VoiceOverStrings.HintBrowseFolder);
            _toolTip.SetToolTip(OpenFolderButton, VoiceOverStrings.HintOpenFolder);

            // A sound that was recorded for the video by itself, used instead of the sound of the video (empty: the sound of the video)
            AudioBox.ReadOnly = true;
            AudioBox.Dock = DockStyle.Fill;
            AudioBox.Margin = new Padding(0, 2, 6, 2);
            AudioBox.PlaceholderText = VoiceOverStrings.AudioOfTheVideo;
            MakeButton(AudioBrowseButton, VoiceOverStrings.Browse);
            MakeButton(AudioClearButton, VoiceOverStrings.AudioClear);
            var audioCaption = Caption(VoiceOverStrings.LabelAudio);
            _toolTip.SetToolTip(audioCaption, VoiceOverStrings.HintAudio);
            _toolTip.SetToolTip(AudioBox, VoiceOverStrings.HintAudio);
            _toolTip.SetToolTip(AudioBrowseButton, VoiceOverStrings.HintAudio);
            _toolTip.SetToolTip(AudioClearButton, VoiceOverStrings.HintAudioClear);

            row.Controls.Add(Caption(VoiceOverStrings.LabelVideo), 0, 0);
            row.Controls.Add(VideoBox, 1, 0);
            row.Controls.Add(BrowseButton, 2, 0);
            row.Controls.Add(_infoLabel, 1, 1);
            row.Controls.Add(audioCaption, 0, 2);
            row.Controls.Add(AudioBox, 1, 2);
            row.Controls.Add(AudioBrowseButton, 2, 2);
            row.Controls.Add(AudioClearButton, 3, 2);

            // A voice recorded while the video plays here becomes the Audio above
            var recordCaption = Caption(VoiceOverStrings.LabelRecord);
            _toolTip.SetToolTip(recordCaption, VoiceOverStrings.HintRecord);
            var recordBar = BuildRecordBar();
            row.Controls.Add(recordCaption, 0, 3);
            row.Controls.Add(recordBar, 1, 3);
            row.SetColumnSpan(recordBar, 3);

            row.Controls.Add(folderCaption, 0, 4);
            row.Controls.Add(FolderBox, 1, 4);
            row.Controls.Add(FolderButton, 2, 4);
            row.Controls.Add(OpenFolderButton, 3, 4);
            return row;
        }

        // The three columns are divided by splitters that can be dragged: the steps | the script | the preview over the corrections. Where they are is kept (see ArrangeSplitters)
        internal readonly SplitContainer StepsSplit = new();
        internal readonly SplitContainer ScriptSplit = new();
        internal readonly SplitContainer PreviewSplit = new();
        internal readonly SplitContainer SpeakersSplit = new();

        internal const int DefaultStepsWidth = 380;
        internal const int DefaultSideWidth = 360;
        internal const int DefaultPreviewHeight = 262;
        internal const int DefaultSpeakersHeight = 150;

        /// <summary>The height the script column needs: the title, the notes, the row of tools and the timeline, and the smallest sizes of the script and of the speakers under them (120 + 70 and a bar). A lower window scrolls it.</summary>
        internal const int MinimumScriptColumnHeight = 520;

        private int _stepsWidth, _sideWidth, _previewHeight, _speakersHeight; // pixels; 0 is the usual size
        private bool _arranging, _arranged;

        private SplitContainer BuildBody()
        {
            StepsSplit.Dock = DockStyle.Fill;
            StepsSplit.Margin = new Padding(0, 4, 0, 0);
            StepsSplit.FixedPanel = FixedPanel.Panel1; // a window made bigger gives the room to the script
            StepsSplit.Panel1.Controls.Add(BuildSteps());

            ScriptSplit.Dock = DockStyle.Fill;
            ScriptSplit.FixedPanel = FixedPanel.Panel2;
            ScriptSplit.Panel1.Controls.Add(Scrolling(BuildScript(), MinimumScriptColumnHeight));
            ScriptSplit.Panel2.Controls.Add(BuildSide());
            StepsSplit.Panel2.Controls.Add(ScriptSplit);

            foreach (var split in new[] { StepsSplit, ScriptSplit, PreviewSplit, SpeakersSplit })
            {
                split.SplitterWidth = 7;
                split.TabStop = false;
                split.SplitterMoved += (_, _) => OnSplitterMoved();
            }

            return StepsSplit;
        }

        /// <summary>
        /// Puts the splitters where the person left them (or at the usual places), once the window has its size: a splitter cannot be given a place that the size of its container does not allow, so the places
        /// are kept inside what the smallest sizes of the panels leave. Done when the window is shown; the places are read back when a splitter is moved.
        /// </summary>
        private void ArrangeSplitters()
        {
            _arranging = true;
            try
            {
                SetMinimums(StepsSplit, 280, 520); // 520: what the script and the side need, the smallest sizes of the two panels of the next splitter and its bar
                Place(StepsSplit, _stepsWidth > 0 ? _stepsWidth : DefaultStepsWidth);

                // The inner splitter lives in the panel that the first one has just made: its size is known once that has been laid out
                StepsSplit.Panel2.PerformLayout();
                ScriptSplit.PerformLayout();
                SetMinimums(ScriptSplit, 300, 200);
                Place(ScriptSplit, ScriptSplit.Width - ScriptSplit.SplitterWidth - (_sideWidth > 0 ? _sideWidth : DefaultSideWidth));

                PreviewSplit.PerformLayout();
                SetMinimums(PreviewSplit, 140, 90);
                Place(PreviewSplit, _previewHeight > 0 ? _previewHeight : DefaultPreviewHeight);

                // The speakers are the lower part of the script's column: the splitter is placed from the bottom
                ScriptSplit.Panel1.PerformLayout();
                SpeakersSplit.PerformLayout();
                SetMinimums(SpeakersSplit, 120, 70);
                Place(SpeakersSplit, SpeakersSplit.Height - SpeakersSplit.SplitterWidth - (_speakersHeight > 0 ? _speakersHeight : DefaultSpeakersHeight));
            }
            finally
            {
                _arranging = false;
                _arranged = true;
            }
        }

        // The smallest sizes of the two panels of a splitter, as far as its container has room for both: a container that is too small for them (a low window) is given what it can hold, so that arranging the
        // splitters never fails for the size of a window. Both are lowered first (lowering never asks the splitter to move), then raised one after the other, each to what fits.
        private static void SetMinimums(SplitContainer split, int first, int second)
        {
            var room = (split.Orientation == Orientation.Vertical ? split.Width : split.Height) - split.SplitterWidth;
            if (room < first + second)
            {
                first = Math.Max(0, room * first / (first + second));
                second = Math.Max(0, room - first);
            }

            split.Panel1MinSize = 0;
            split.Panel2MinSize = 0;
            split.Panel1MinSize = first;
            split.Panel2MinSize = second;
        }

        // A place for a splitter, inside what its panels' smallest sizes allow (a window that is small gives less than was asked for)
        private static void Place(SplitContainer split, int distance)
        {
            var size = split.Orientation == Orientation.Vertical ? split.Width : split.Height;
            var most = size - split.Panel2MinSize - split.SplitterWidth;
            var least = split.Panel1MinSize;
            if (most < least)
                return; // the container is too small for both panels: it is left as it is

            split.SplitterDistance = Math.Clamp(distance, least, most);
        }

        // A splitter was moved by the person: where the three are now is what the window is left as
        private void OnSplitterMoved()
        {
            if (!_arranged || _arranging)
                return;

            _stepsWidth = StepsSplit.SplitterDistance;
            _sideWidth = ScriptSplit.Width - ScriptSplit.SplitterDistance - ScriptSplit.SplitterWidth;
            _previewHeight = PreviewSplit.SplitterDistance;
            _speakersHeight = SpeakersSplit.Height - SpeakersSplit.SplitterDistance - SpeakersSplit.SplitterWidth;
        }

        // The three groups of steps, one under the other (a panel that scrolls when the window is low)
        private Panel BuildSteps()
        {
            // One column that is as wide as the panel (a flow panel gives each group the width of its widest control), one row for each group, as high as the group is. The column is as high as all the groups
            // together and sits in a panel that scrolls: a window that is too low for the groups gets a scroll bar (a table that scrolls by itself did not show one, and the last button was cut off)
            var steps = new Panel { Dock = DockStyle.Fill, AutoScroll = true, Margin = new Padding(0) };
            var column = new TableLayoutPanel { Dock = DockStyle.Top, AutoSize = true, ColumnCount = 1, Margin = new Padding(0) };
            column.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            foreach (var group in new[] { BuildHear(), BuildNames(), BuildVoice(), BuildVideoGroup(), BuildFilmCraft() })
            {
                group.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
                group.Margin = new Padding(0, 0, 8, 4); // not against the splitter
                group.Width = 340;
                column.RowStyles.Add(new RowStyle(SizeType.AutoSize));
                column.Controls.Add(group, 0, column.RowStyles.Count - 1);
            }

            column.RowCount = column.RowStyles.Count;
            steps.Controls.Add(column);
            return steps;
        }

        // A column that is never lower than <minimumHeight> and scrolls when its window is lower (a laptop screen has 768 lines): squeezed below that, the script and the speakers would have no room at all
        private Panel Scrolling(Control column, int minimumHeight)
        {
            var scroller = new Panel { Dock = DockStyle.Fill, AutoScroll = true, Margin = new Padding(0) };
            scroller.AutoScrollMinSize = new Size(0, LogicalToDeviceUnits(minimumHeight));
            column.Dock = DockStyle.Fill;
            scroller.Controls.Add(column);
            return scroller;
        }

        private static TableLayoutPanel Group(int rows)
        {
            var table = new TableLayoutPanel { AutoSize = true, ColumnCount = 1, RowCount = rows, Margin = new Padding(0, 0, 0, 4), Width = 340 };
            table.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            return table;
        }

        private static FlowLayoutPanel Line() => new() { AutoSize = true, WrapContents = false, Margin = new Padding(0), Dock = DockStyle.Top };

        // A control with its caption over it, at the left: the controls of the steps are all one under the other, each with its caption on top
        // A caption on the left of a box (a row of the height of the box) with a tip on both; <paramref name="gap"/> is the room after it
        private FlowLayoutPanel SideField(string caption, Control box, string tip, int gap)
        {
            var field = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(0, 0, gap, 3) };
            var label = new Label { Text = caption, AutoSize = true, Margin = new Padding(0, 5, 4, 0) };
            box.Margin = new Padding(0);
            field.Controls.Add(label);
            field.Controls.Add(box);
            _toolTip.SetToolTip(label, tip);
            _toolTip.SetToolTip(box, tip);
            return field;
        }

        private TableLayoutPanel Field(string caption, Control box, string tip)
        {
            var field = new TableLayoutPanel { AutoSize = true, ColumnCount = 1, RowCount = 2, Margin = new Padding(0, 0, 12, 3) };
            var label = new Label { Text = caption, AutoSize = true, Margin = new Padding(0, 1, 0, 1) };
            box.Margin = new Padding(0);
            field.Controls.Add(label, 0, 0);
            field.Controls.Add(box, 0, 1);
            _toolTip.SetToolTip(label, tip);
            _toolTip.SetToolTip(box, tip);
            return field;
        }

        private TableLayoutPanel BuildHear()
        {
            var group = Group(4);

            // The heading and where the words are heard, on one row ("1. Hear the video with [This computer]"): a row of its own would not fit in the column
            HearWithCombo.DropDownStyle = ComboBoxStyle.DropDownList;
            HearWithCombo.Width = 150;
            HearWithCombo.DropDownWidth = 200; // the list is as wide as its longest line, though the box is not
            var heading = Line();
            var title = Heading(VoiceOverStrings.GroupHear);
            title.Margin = new Padding(0, 6, 8, 2);
            heading.Controls.Add(title);
            var hearWith = SideField(VoiceOverStrings.LabelHearWith, HearWithCombo, VoiceOverStrings.HintHearWith, 0);
            hearWith.Margin = new Padding(0, 2, 0, 0);
            heading.Controls.Add(hearWith);
            group.Controls.Add(heading, 0, 0);
            group.Controls.Add(BuildModelRow(CloudUse.Hearing), 0, 1); // there while a service hears

            LanguageCombo.DropDownStyle = ComboBoxStyle.DropDownList;
            LanguageCombo.Width = 230;
            var first = Line();
            first.Controls.Add(Field(VoiceOverStrings.LabelLanguage, LanguageCombo, VoiceOverStrings.HintLanguage));
            first.Controls.Add(Field(VoiceOverStrings.LabelSpeakers, SpeakersNumeric, VoiceOverStrings.HintSpeakers));
            group.Controls.Add(first, 0, 2);

            MakeButton(ListenButton, VoiceOverStrings.Listen);
            _toolTip.SetToolTip(ListenButton, VoiceOverStrings.HintListen);
            NormalizeCheck.Text = VoiceOverStrings.CheckNormalize;
            NormalizeCheck.AutoSize = true;
            NormalizeCheck.Margin = new Padding(6, 5, 0, 0); // level with the button it is beside
            _toolTip.SetToolTip(NormalizeCheck, VoiceOverStrings.HintNormalize);
            var second = Line();
            second.Controls.Add(ListenButton);
            second.Controls.Add(HearRecordingsButton);
            second.Controls.Add(NormalizeCheck);
            group.Controls.Add(second, 0, 3);
            return group;
        }

        private TableLayoutPanel BuildNames()
        {
            var group = Group(3);
            group.Controls.Add(Heading(VoiceOverStrings.GroupNames), 0, 0);

            // A table to edit: the name or term the way it is to be written, the other ways it is said or written, and a button that takes the row away
            NamesGrid.Name = "namesGrid";
            NamesGrid.Height = 98;
            NamesGrid.Dock = DockStyle.Top;
            NamesGrid.Margin = new Padding(0, 0, 0, 3);
            NamesGrid.AllowUserToAddRows = true;
            NamesGrid.AllowUserToDeleteRows = false;
            NamesGrid.AllowUserToResizeRows = false;
            NamesGrid.MultiSelect = false;
            NamesGrid.RowHeadersVisible = false;
            NamesGrid.EditMode = DataGridViewEditMode.EditOnEnter;
            NamesGrid.SelectionMode = DataGridViewSelectionMode.CellSelect;
            NamesGrid.ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.AutoSize;
            NamesGrid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Term", HeaderText = VoiceOverStrings.ColumnNameTerm, AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill, FillWeight = 45, SortMode = DataGridViewColumnSortMode.NotSortable });
            NamesGrid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Aliases", HeaderText = VoiceOverStrings.ColumnAliases, AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill, FillWeight = 55, SortMode = DataGridViewColumnSortMode.NotSortable });
            // The sure corrections of the row at once: its aliases written as the name, wherever they stand in the script. The button shows how many places that is ("✓ 3") and is not there when there are none
            NamesGrid.Columns.Add(new DataGridViewButtonColumn { Name = "Apply", HeaderText = string.Empty, Width = 48, FlatStyle = FlatStyle.Flat, Resizable = DataGridViewTriState.False, SortMode = DataGridViewColumnSortMode.NotSortable, ToolTipText = VoiceOverStrings.HintApplyName });
            NamesGrid.Columns.Add(new DataGridViewButtonColumn { Name = "Remove", HeaderText = string.Empty, Width = 28, FlatStyle = FlatStyle.Flat, Resizable = DataGridViewTriState.False, SortMode = DataGridViewColumnSortMode.NotSortable, ToolTipText = VoiceOverStrings.HintRemoveName, Text = RemoveGlyph, UseColumnTextForButtonValue = true });

            // The empty row at the end is where a new name is typed: it has no button (nothing to take away); and a row with no sure correction has no button to make them
            NamesGrid.CellPainting += (_, e) =>
            {
                if (e.RowIndex < 0 || e.ColumnIndex < 0)
                    return;

                var column = NamesGrid.Columns[e.ColumnIndex].Name;
                var row = NamesGrid.Rows[e.RowIndex];
                if ((column == "Remove" && row.IsNewRow) || (column == "Apply" && (row.IsNewRow || string.IsNullOrEmpty(e.Value as string))))
                {
                    e.Paint(e.CellBounds, DataGridViewPaintParts.Background | DataGridViewPaintParts.Border);
                    e.Handled = true;
                }
            };
            _toolTip.SetToolTip(NamesGrid, VoiceOverStrings.HintNames);
            group.Controls.Add(NamesGrid, 0, 1);
            MakeButton(AddPeopleButton, VoiceOverStrings.AddPeople, 130);
            _toolTip.SetToolTip(AddPeopleButton, VoiceOverStrings.HintAddPeople);
            var line = Line();
            line.Controls.Add(AddPeopleButton);
            group.Controls.Add(line, 0, 2);
            return group;
        }

        private TableLayoutPanel BuildVoice()
        {
            var group = Group(6);
            group.Controls.Add(Heading(VoiceOverStrings.GroupVoice), 0, 0);

            VoiceLanguageCombo.DropDownStyle = ComboBoxStyle.DropDownList;
            VoiceLanguageCombo.Width = 200;
            var language = Line();
            language.Controls.Add(Field(VoiceOverStrings.LabelVoiceLanguage, VoiceLanguageCombo, VoiceOverStrings.HintVoiceLanguage));
            language.Controls.Add(Field(VoiceOverStrings.LabelSpeed, SpeedNumeric, VoiceOverStrings.HintSpeed));
            group.Controls.Add(language, 0, 1);

            EngineCombo.DropDownStyle = ComboBoxStyle.DropDownList;
            EngineCombo.Width = 290;
            var engine = Line();
            engine.Controls.Add(Field(VoiceOverStrings.LabelEngine, EngineCombo, VoiceOverStrings.HintEngine));
            group.Controls.Add(engine, 0, 2);
            group.Controls.Add(BuildModelRow(CloudUse.Voice), 0, 3); // there while a service says the lines

            // Lines that follow each other said in one go (the voices that read a text as a whole), so that a story does not sound like separate sentences
            JoinLinesCheck.Text = VoiceOverStrings.CheckJoinLines;
            JoinLinesCheck.AutoSize = true;
            JoinLinesCheck.Margin = new Padding(0, 3, 0, 3);
            _toolTip.SetToolTip(JoinLinesCheck, VoiceOverStrings.HintJoinLines);
            var join = Line();
            join.Controls.Add(JoinLinesCheck);
            group.Controls.Add(join, 0, 4);

            MakeButton(VoiceButton, VoiceOverStrings.Voice, 170);
            _toolTip.SetToolTip(VoiceButton, VoiceOverStrings.HintVoice);
            MakeButton(OpenReplicasButton, VoiceOverStrings.OpenFolder, 100); // right after the button that makes the files: shows where they are
            _toolTip.SetToolTip(OpenReplicasButton, VoiceOverStrings.HintOpenReplicas);
            var buttons = Line();
            buttons.Controls.Add(VoiceButton);
            buttons.Controls.Add(OpenReplicasButton);
            group.Controls.Add(buttons, 0, 5);
            return group;
        }

        private TableLayoutPanel BuildVideoGroup()
        {
            var group = Group(6);
            group.Controls.Add(Heading(VoiceOverStrings.GroupVideo), 0, 0);

            OriginalCombo.DropDownStyle = ComboBoxStyle.DropDownList;
            OriginalCombo.Width = 128;
            var sound = Line();
            sound.Controls.Add(Field(VoiceOverStrings.LabelOriginal, OriginalCombo, VoiceOverStrings.HintOriginal));
            sound.Controls.Add(Field(VoiceOverStrings.LabelOriginalDb, OriginalDbNumeric, VoiceOverStrings.HintOriginal));
            sound.Controls.Add(Field(VoiceOverStrings.LabelLoudness, LoudnessNumeric, VoiceOverStrings.HintLoudness));
            group.Controls.Add(sound, 0, 1);

            // What the results are made as: the picture of the video (H.265 or H.264) and the file that Save the audio offers first (MP3 or WAV). The words are beside the boxes, not over them, to take one row of the
            // column and not two: the steps are as high as the window is meant to be (see the test of the scroll bar)
            VideoCodecCombo.DropDownStyle = ComboBoxStyle.DropDownList;
            VideoCodecCombo.Width = 68;
            AudioFormatCombo.DropDownStyle = ComboBoxStyle.DropDownList;
            AudioFormatCombo.Width = 62;
            var formats = Line();
            formats.Controls.Add(SideField(VoiceOverStrings.LabelVideoCodec, VideoCodecCombo, VoiceOverStrings.HintVideoCodec, 14));
            formats.Controls.Add(SideField(VoiceOverStrings.LabelAudioFormat, AudioFormatCombo, VoiceOverStrings.HintAudioFormat, 0));
            group.Controls.Add(formats, 0, 2);

            BurnCheck.Text = VoiceOverStrings.CheckBurn;
            BurnCheck.AutoSize = true;
            BurnCheck.Margin = new Padding(0, 3, 0, 3);
            _toolTip.SetToolTip(BurnCheck, VoiceOverStrings.HintBurn);
            var burn = Line();
            burn.Controls.Add(BurnCheck);
            group.Controls.Add(burn, 0, 3);

            // The original sound as a second audio track of the finished video (the new voice is the first, the one that plays)
            OriginalTrackCheck.Text = VoiceOverStrings.CheckOriginalTrack;
            OriginalTrackCheck.AutoSize = true;
            OriginalTrackCheck.Margin = new Padding(0, 3, 0, 3);
            _toolTip.SetToolTip(OriginalTrackCheck, VoiceOverStrings.HintOriginalTrack);
            var track = Line();
            track.Controls.Add(OriginalTrackCheck);
            group.Controls.Add(track, 0, 4);

            MakeButton(ExportSubtitlesButton, VoiceOverStrings.ExportSubtitles, 170);
            _toolTip.SetToolTip(ExportSubtitlesButton, VoiceOverStrings.HintExportSubtitles);
            var export = Line();
            export.Controls.Add(ExportSubtitlesButton);
            group.Controls.Add(export, 0, 5);
            return group;
        }

        // FilmCraft does the last step: its name is a link to its page (where it is downloaded from), then whether it is found (and the button to find it), then the two things it is asked to make
        private TableLayoutPanel BuildFilmCraft()
        {
            var group = Group(4);

            FilmCraftLink.Text = VoiceOverStrings.FilmCraftLink;
            FilmCraftLink.AutoSize = true;
            FilmCraftLink.Font = new Font(SystemFonts.MessageBoxFont ?? SystemFonts.DefaultFont, FontStyle.Bold);
            FilmCraftLink.Margin = new Padding(0, 6, 6, 2);
            FilmCraftLink.LinkBehavior = LinkBehavior.HoverUnderline;
            _toolTip.SetToolTip(FilmCraftLink, VoiceOverStrings.HintFilmCraftLink);
            FilmCraftLabel.AutoSize = true;
            FilmCraftLabel.Margin = new Padding(0, 8, 8, 0);
            MakeButton(FilmCraftFindButton, VoiceOverStrings.FilmCraftFind, 70);
            _toolTip.SetToolTip(FilmCraftFindButton, VoiceOverStrings.HintFilmCraftFind);
            var where = Line();
            where.Controls.Add(FilmCraftLink);
            where.Controls.Add(FilmCraftLabel);
            where.Controls.Add(FilmCraftFindButton);
            group.Controls.Add(where, 0, 0);

            // The pieces of voice that were recorded to the video go on the timeline, each at the place of the video in its name
            RecordingsCheck.Text = VoiceOverStrings.CheckRecordings;
            RecordingsCheck.AutoSize = true;
            RecordingsCheck.Margin = new Padding(0, 3, 0, 3);
            _toolTip.SetToolTip(RecordingsCheck, VoiceOverStrings.HintRecordings);
            var recordings = Line();
            recordings.Controls.Add(RecordingsCheck);
            group.Controls.Add(recordings, 0, 1);

            MakeButton(MakeVideoButton, VoiceOverStrings.MakeVideo, 120);
            MakeButton(SaveProjectButton, VoiceOverStrings.SaveProject, 120);
            _toolTip.SetToolTip(MakeVideoButton, VoiceOverStrings.HintMakeVideo);
            _toolTip.SetToolTip(SaveProjectButton, VoiceOverStrings.HintSaveProject);
            // The sound of the finished video as a file of its own, for YouTube Studio (it is taken from the video, so it is there once the video is made)
            MakeButton(SaveAudioButton, VoiceOverStrings.SaveAudio, 150);
            _toolTip.SetToolTip(SaveAudioButton, VoiceOverStrings.HintSaveAudio);
            // The finished video is played right beside the button that makes it (a picture and no words: the row is as wide as it can be)
            MakeIconButton(PlayResultButton, AppIcons.PlayFinished, VoiceOverStrings.PlayResult, VoiceOverStrings.HintPlayResult, gapAfter: 4);
            PlayResultButton.Name = "playResultButton";
            var make = Line();
            make.Controls.Add(MakeVideoButton);
            make.Controls.Add(PlayResultButton);
            make.Controls.Add(SaveAudioButton);
            group.Controls.Add(make, 0, 2);

            // The button that opens the project is right beside the one that saves it. FilmCraft has no file association: the project is opened by starting FilmCraft with its file
            MakeButton(OpenProjectButton, VoiceOverStrings.OpenProject, 110);
            _toolTip.SetToolTip(OpenProjectButton, VoiceOverStrings.HintOpenProject);
            var save = Line();
            save.Controls.Add(SaveProjectButton);
            save.Controls.Add(OpenProjectButton);
            group.Controls.Add(save, 0, 3);
            return group;
        }

        private TableLayoutPanel BuildScript()
        {
            var panel = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 6, Margin = new Padding(4, 0, 4, 0) };
            panel.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            panel.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            panel.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            panel.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            panel.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            panel.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            panel.Controls.Add(BuildScriptHeader(), 0, 0);
            panel.Controls.Add(BuildAiNotes(), 0, 1);
            panel.Controls.Add(BuildLineTools(), 0, 2); // what is done to the lines: add, cut, join, take away, take from subtitles
            Timeline.Dock = DockStyle.Top; // the lines in the time of the video
            Timeline.Margin = new Padding(0, 0, 0, 4);
            _toolTip.SetToolTip(Timeline, VoiceOverStrings.HintTimeline);
            panel.Controls.Add(Timeline, 0, 3);

            // Under the strip, when the voice is known: is it longer or shorter than the lines and the video (nothing is there, and no room is taken, until it is)
            panel.Controls.Add(VoiceFitLabel, 0, 4);

            // The grid, with the words that are said while there is nothing in it laid over it
            var host = new Panel { Dock = DockStyle.Fill, Margin = new Padding(0) };
            ScriptGrid.Dock = DockStyle.Fill;
            _scriptEmpty.Text = VoiceOverStrings.ScriptEmpty;
            _scriptEmpty.AutoSize = false;
            _scriptEmpty.Dock = DockStyle.Fill;
            _scriptEmpty.TextAlign = ContentAlignment.MiddleCenter;
            host.Controls.Add(_scriptEmpty);
            host.Controls.Add(ScriptGrid);
            _scriptEmpty.BringToFront();
            _toolTip.SetToolTip(ScriptGrid, VoiceOverStrings.HintScript);

            // The speakers are under the grid, and the bar between them can be dragged (the list of speakers scrolls when there are more than it has room for)
            SpeakersSplit.Orientation = Orientation.Horizontal;
            SpeakersSplit.Dock = DockStyle.Fill;
            SpeakersSplit.Margin = new Padding(0);
            SpeakersSplit.FixedPanel = FixedPanel.Panel2; // a window made higher gives the room to the script
            SpeakersSplit.Panel1.Controls.Add(host);
            SpeakersSplit.Panel2.Controls.Add(BuildSpeakers());
            panel.Controls.Add(SpeakersSplit, 0, 5);
            return panel;
        }

        // What the person tells the AI about this video (more context, or the problem): a few lines under the AI buttons that use it, kept with the video
        private TableLayoutPanel BuildAiNotes()
        {
            var field = new TableLayoutPanel { Dock = DockStyle.Top, AutoSize = true, ColumnCount = 1, RowCount = 2, Margin = new Padding(0, 0, 0, 4) };
            field.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));

            _aiNotesLabel.Text = VoiceOverStrings.LabelAiNotes;
            _aiNotesLabel.AutoSize = true;
            _aiNotesLabel.Margin = new Padding(0, 2, 0, 1);

            AiNotesBox.Name = "aiNotesBox";
            AiNotesBox.Multiline = true;
            AiNotesBox.AcceptsReturn = true;
            AiNotesBox.ScrollBars = ScrollBars.Vertical;
            AiNotesBox.WordWrap = true;
            AiNotesBox.MaxLength = SpeechCorrection.MaximumNotes;
            AiNotesBox.Hint = VoiceOverStrings.PlaceholderAiNotes;
            AiNotesBox.Dock = DockStyle.Top;
            AiNotesBox.Height = 54; // three lines
            AiNotesBox.Margin = new Padding(0);
            _toolTip.SetToolTip(_aiNotesLabel, VoiceOverStrings.HintAiNotes);
            _toolTip.SetToolTip(AiNotesBox, VoiceOverStrings.HintAiNotes);

            field.Controls.Add(_aiNotesLabel, 0, 0);
            field.Controls.Add(AiNotesBox, 0, 1);
            return field;
        }

        // The title of the script, with the AI that works on its lines: which AI, the one that is picked, all of them, the keys of the AI services, and the translation (which the AI services do too)
        private FlowLayoutPanel BuildScriptHeader()
        {
            var header = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, WrapContents = true, Margin = new Padding(0) };
            var title = Heading(VoiceOverStrings.GroupScript);
            title.Margin = new Padding(0, 6, 12, 2);

            AiLabel.Text = VoiceOverStrings.LabelAi;
            AiLabel.AutoSize = true;
            AiLabel.Margin = new Padding(0, 7, 4, 0);
            AiCombo.Name = "aiCombo";
            AiCombo.DropDownStyle = ComboBoxStyle.DropDownList;
            AiCombo.Width = 140; // the name of a service is long: the list that drops down is wider (DropDownWidth)
            AiCombo.DropDownWidth = 340; // the name of a service with its model is longer than the box
            AiCombo.Margin = new Padding(0, 3, 6, 0);
            _toolTip.SetToolTip(AiLabel, VoiceOverStrings.HintAi);
            _toolTip.SetToolTip(AiCombo, VoiceOverStrings.HintAi);

            MakeButton(AiLineButton, VoiceOverStrings.AiLine, 64);
            MakeButton(AiAllButton, VoiceOverStrings.AiAll, 76);
            AiLineButton.Name = "aiLineButton";
            AiAllButton.Name = "aiAllButton";
            foreach (var button in new[] { AiLineButton, AiAllButton })
            {
                button.ImageAlign = ContentAlignment.MiddleLeft;
                button.TextImageRelation = TextImageRelation.ImageBeforeText;
                button.Margin = new Padding(0, 2, 6, 0);
            }

            MakeButton(AiServicesButton, VoiceOverStrings.AiServices, 100);
            MakeButton(TranslateLineButton, VoiceOverStrings.Translate, 80);
            MakeButton(TranslateAllButton, VoiceOverStrings.TranslateAll, 96);
            TranslateLineButton.Name = "translateLineButton";
            TranslateAllButton.Name = "translateAllButton";
            AiServicesButton.Margin = new Padding(0, 2, 6, 0);
            foreach (var button in new[] { TranslateLineButton, TranslateAllButton })
            {
                // The picture of a translation, as the sparkle is the picture of the AI: the line that is picked, and all of them
                button.ImageAlign = ContentAlignment.MiddleLeft;
                button.TextImageRelation = TextImageRelation.ImageBeforeText;
                button.Margin = new Padding(0, 2, 6, 0);
            }

            _toolTip.SetToolTip(AiLineButton, VoiceOverStrings.HintAiLine);
            _toolTip.SetToolTip(AiAllButton, VoiceOverStrings.HintAiAll);
            _toolTip.SetToolTip(AiServicesButton, VoiceOverStrings.HintAiServices);
            _toolTip.SetToolTip(TranslateLineButton, VoiceOverStrings.HintTranslate);
            _toolTip.SetToolTip(TranslateAllButton, VoiceOverStrings.HintTranslateAll);
            header.Controls.AddRange([title, AiLabel, AiCombo, AiLineButton, AiAllButton, AiServicesButton, TranslateLineButton, TranslateAllButton]);
            return header;
        }

        // The right column: the video at the line that is picked, and (under a splitter) the corrections of the names and terms
        private SplitContainer BuildSide()
        {
            PreviewSplit.Orientation = Orientation.Horizontal;
            PreviewSplit.Dock = DockStyle.Fill;
            PreviewSplit.FixedPanel = FixedPanel.Panel1; // the corrections take what a bigger window gives

            var top = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2, Margin = new Padding(0) };
            top.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            top.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            top.Controls.Add(Heading(VoiceOverStrings.GroupPreview), 0, 0);

            // The player is made when it is first needed (the engine of VLC is not started for a person who never picks a line); until then, and when there is no player, a note stands in its place
            _previewHost.Dock = DockStyle.Fill;
            _previewHost.Margin = new Padding(0, 0, 0, 0);
            _previewNote.Dock = DockStyle.Fill;
            _previewNote.TextAlign = ContentAlignment.MiddleCenter;
            _previewNote.Text = VoiceOverStrings.PreviewHint;
            _previewHost.Controls.Add(_previewNote);

            // Before the player is there (and with no line to pick, a video with no sound has none) the video is started by this button, under the note; the player's own buttons take over
            MakeButton(PlayVideoButton, PlayGlyph + "  " + VoiceOverStrings.PlayVideo, 150);
            PlayVideoButton.Margin = new Padding(0, 0, 0, 12);
            _toolTip.SetToolTip(PlayVideoButton, VoiceOverStrings.HintPlayVideo);
            _previewStartBar.Dock = DockStyle.Bottom;
            _previewStartBar.AutoSize = true;
            _previewStartBar.ColumnCount = 3;
            _previewStartBar.RowCount = 1;
            _previewStartBar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
            _previewStartBar.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            _previewStartBar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
            _previewStartBar.Controls.Add(PlayVideoButton, 1, 0);
            _previewStartBar.Visible = false;
            _previewHost.Controls.Add(_previewStartBar);
            top.Controls.Add(_previewHost, 0, 1);

            PreviewSplit.Panel1.Controls.Add(top);
            PreviewSplit.Panel2.Controls.Add(BuildCorrections());
            return PreviewSplit;
        }

        private TableLayoutPanel BuildSpeakers()
        {
            var group = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2, Margin = new Padding(0, 4, 0, 0) };
            group.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            group.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

            // The title of the speakers, with the button that adds one (a script that is written by hand may have more than the one it starts with)
            var heading = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, WrapContents = false, Margin = new Padding(0) };
            var title = Heading(VoiceOverStrings.GroupSpeakers);
            title.Margin = new Padding(0, 6, 12, 2);
            MakeButton(AddSpeakerButton, VoiceOverStrings.AddSpeaker, 100);
            AddSpeakerButton.Name = "addSpeakerButton";
            AddSpeakerButton.Margin = new Padding(0, 2, 0, 0);
            _toolTip.SetToolTip(AddSpeakerButton, VoiceOverStrings.HintAddSpeaker);
            heading.Controls.AddRange([title, AddSpeakerButton]);
            group.Controls.Add(heading, 0, 0);

            var scroll = new Panel { Dock = DockStyle.Fill, AutoScroll = true, Margin = new Padding(0) };
            SpeakersPanel.AutoSize = true;
            SpeakersPanel.ColumnCount = 6;
            SpeakersPanel.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            SpeakersPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 150));
            SpeakersPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 200));
            SpeakersPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 36)); // the button that plays an example of the voice
            SpeakersPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 32)); // the button that takes the speaker away
            SpeakersPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100)); // what is left over: the buttons keep their size
            SpeakersPanel.Dock = DockStyle.Top;
            scroll.Controls.Add(SpeakersPanel);
            group.Controls.Add(scroll, 0, 1);
            return group;
        }

        private TableLayoutPanel BuildCorrections()
        {
            var group = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 4, Margin = new Padding(0, 4, 0, 0) };
            group.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            group.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            group.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            group.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            group.Controls.Add(Heading(VoiceOverStrings.GroupCorrections), 0, 0);

            CorrectionsNote.AutoSize = true;
            CorrectionsNote.Visible = false;
            CorrectionsNote.MaximumSize = new Size(340, 0);
            CorrectionsNote.Margin = new Padding(0, 0, 0, 3);
            group.Controls.Add(CorrectionsNote, 0, 1);

            CorrectionsList.CheckOnClick = true;
            CorrectionsList.IntegralHeight = false;
            CorrectionsList.Dock = DockStyle.Fill;
            CorrectionsList.BorderStyle = BorderStyle.FixedSingle;
            group.Controls.Add(CorrectionsList, 0, 2);

            MakeButton(ApplyCorrectionsButton, VoiceOverStrings.ApplyCorrections, 170);
            ApplyCorrectionsButton.Margin = new Padding(0, 4, 0, 0);
            _toolTip.SetToolTip(ApplyCorrectionsButton, VoiceOverStrings.HintApplyCorrections);
            group.Controls.Add(ApplyCorrectionsButton, 0, 3);
            return group;
        }

        private TableLayoutPanel BuildStatus()
        {
            var status = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 1, AutoSize = true, Margin = new Padding(0, 6, 0, 0) };
            _statusLabel.AutoSize = true;
            _statusLabel.Text = EmptyStatus;
            _progress.Minimum = 0;
            status.Controls.Add(_statusLabel, 0, 0);
            return status;
        }

        private TableLayoutPanel BuildButtons()
        {
            var bottom = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 4, RowCount = 1, AutoSize = true, Margin = new Padding(0, 6, 0, 0) };
            bottom.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            for (var i = 0; i < 3; i++)
                bottom.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));

            foreach (var (button, text) in new[] { (DoAllButton, VoiceOverStrings.DoAll), (StopButton, VoiceOverStrings.Stop), (CloseButton, VoiceOverStrings.Close) })
            {
                button.Text = text;
                button.AutoSize = true;
                button.MinimumSize = new Size(110, 28);
                button.Margin = new Padding(4, 0, 0, 0);
            }

            _toolTip.SetToolTip(DoAllButton, VoiceOverStrings.HintDoAll);

            // The progress bar stands in the cell that was empty, at the left of the buttons: it takes no room of its own, so a step that begins (an example of a voice is one, and over in a moment) does not make
            // the window higher or lower under it, which is what made everything jump
            _progress.Height = 8;
            _progress.Anchor = AnchorStyles.Left | AnchorStyles.Right;
            _progress.Margin = new Padding(0, 0, 12, 0);
            _progress.Visible = false;
            bottom.Controls.Add(_progress, 0, 0);
            bottom.Controls.Add(DoAllButton, 1, 0);
            bottom.Controls.Add(StopButton, 2, 0);
            bottom.Controls.Add(CloseButton, 3, 0);
            return bottom;
        }

        // ── The values of the window ────────────────────────────────────────

        /// <summary>An item of a combo box: the value, shown as its text.</summary>
        private sealed class Choice<T>(T value, string text)
        {
            public T Value { get; } = value;

            public override string ToString() => text;
        }

        private static T Pick<T>(ComboBox combo, T fallback) => combo.SelectedItem is Choice<T> choice ? choice.Value : fallback;

        private static void Select<T>(ComboBox combo, T value)
        {
            foreach (var item in combo.Items)
            {
                if (item is Choice<T> choice && EqualityComparer<T>.Default.Equals(choice.Value, value))
                {
                    combo.SelectedItem = item;
                    return;
                }
            }

            if (combo.Items.Count > 0 && combo.SelectedIndex < 0)
                combo.SelectedIndex = 0;
        }

        private static readonly string[] VoiceLanguages = ["uk", "ru", "en", "de", "fr", "es", "pl", "it"];

        private void FillCombos()
        {
            LanguageCombo.Items.Add(new Choice<string>("auto", VoiceOverStrings.LanguageAuto));
            foreach (var language in SpeechLanguages.All)
                LanguageCombo.Items.Add(new Choice<string>(language.Code, language.ToString()));

            VoiceLanguageCombo.Items.Add(new Choice<string>("", VoiceOverStrings.SameLanguage));
            foreach (var code in VoiceLanguages)
                VoiceLanguageCombo.Items.Add(new Choice<string>(code, SpeechLanguages.Describe(code)));

            EngineCombo.Items.AddRange(
            [
                new Choice<string>(PiperEngine.EngineId, VoiceOverStrings.EnginePiper),
                new Choice<string>(KokoroEngine.EngineId, VoiceOverStrings.EngineKokoro),
                new Choice<string>(WindowsVoiceEngine.EngineId, VoiceOverStrings.EngineWindows),
                new Choice<string>("openai", VoiceOverStrings.EngineOpenAi),
                new Choice<string>("gemini", VoiceOverStrings.EngineGemini),
            ]);

            OriginalCombo.Items.AddRange(
            [
                new Choice<OriginalSound>(OriginalSound.Keep, VoiceOverStrings.OriginalKeep),
                new Choice<OriginalSound>(OriginalSound.Lower, VoiceOverStrings.OriginalLower),
                new Choice<OriginalSound>(OriginalSound.Mute, VoiceOverStrings.OriginalMute),
            ]);

            VideoCodecCombo.Items.AddRange(
            [
                new Choice<FinalVideoCodec>(FinalVideoCodec.H265, "H.265"),
                new Choice<FinalVideoCodec>(FinalVideoCodec.H264, "H.264"),
            ]);

            AudioFormatCombo.Items.AddRange(
            [
                new Choice<AudioFileFormat>(AudioFileFormat.Mp3, "MP3"),
                new Choice<AudioFileFormat>(AudioFileFormat.Wav, "WAV"),
            ]);

            HearWithCombo.Items.AddRange(
            [
                new Choice<HearingService>(HearingService.Local, VoiceOverStrings.HearLocal),
                new Choice<HearingService>(HearingService.OpenAi, VoiceOverStrings.HearOpenAi),
                new Choice<HearingService>(HearingService.Gemini, VoiceOverStrings.HearGemini),
            ]);
        }

        /// <summary>Puts the values of a settings file into the window.</summary>
        private void Apply(VoiceOverSettings settings)
        {
            var wasLoading = _loading;
            _loading = true;
            Select(LanguageCombo, settings.SourceLanguage);
            SpeakersNumeric.Value = settings.Speakers;
            NormalizeCheck.Checked = settings.NormalizeSound;
            NamesText = settings.Glossary;
            Select(VoiceLanguageCombo, settings.TargetLanguage);
            Select(EngineCombo, settings.Engine);
            SpeedNumeric.Value = (decimal)settings.Speed;
            Select(OriginalCombo, settings.Original);
            OriginalDbNumeric.Value = (decimal)settings.OriginalDb;
            OriginalDbNumeric.Enabled = settings.Original == OriginalSound.Lower;
            LoudnessNumeric.Value = (decimal)settings.LoudnessLufs;
            BurnCheck.Checked = settings.BurnSubtitles;
            OriginalTrackCheck.Checked = settings.KeepOriginalTrack;
            RecordingsCheck.Checked = settings.RecordingsAtTheirTimes;
            JoinLinesCheck.Checked = settings.JoinLines;
            Select(VideoCodecCombo, settings.VideoCodec);
            Select(AudioFormatCombo, settings.AudioFormat);
            Select(HearWithCombo, settings.HearWith);
            SetVideoVolume(settings.VideoVolume);
            _microphoneId = settings.Microphone;
            Select(MicrophoneCombo, _microphoneId);
            _videoCrf = settings.VideoCrf;
            _filmCraftPath = settings.FilmCraftPath;
            _stepsWidth = settings.StepsWidth;
            _sideWidth = settings.SideWidth;
            _previewHeight = settings.PreviewHeight;
            _speakersHeight = settings.SpeakersHeight;
            _models[(SpeechService.OpenAi, CloudUse.Voice)] = settings.OpenAiVoiceModel;
            _models[(SpeechService.Gemini, CloudUse.Voice)] = settings.GeminiVoiceModel;
            _models[(SpeechService.OpenAi, CloudUse.Hearing)] = settings.OpenAiHearingModel;
            _models[(SpeechService.Gemini, CloudUse.Hearing)] = settings.GeminiHearingModel;
            ShowModelBoxes();
            _loading = wasLoading;
        }

        private string _filmCraftPath = "";
        private int _videoCrf = new VoiceOverSettings().VideoCrf; // not in the window, but kept as it is in the file
        private bool _fillingNames;

        /// <summary>The names and terms of the table, as the lines of the glossary (<c>Name = alias, alias</c>); setting it fills the table.</summary>
        [Browsable(false), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        internal string NamesText
        {
            get => Glossary.Format(NameEntries());
            set
            {
                _fillingNames = true;
                try
                {
                    NamesGrid.Rows.Clear();
                    foreach (var entry in Glossary.Parse(value))
                        NamesGrid.Rows.Add(entry.Term, string.Join(", ", entry.Aliases));
                }
                finally
                {
                    _fillingNames = false;
                }
            }
        }

        // What takes a row of the table away (its picture on the button)
        private const string RemoveGlyph = "×";

        // What is before the number of sure corrections of a row on its button
        private const string ApplyGlyph = "✓";

        private IReadOnlyList<GlossaryEntry> NameEntries()
        {
            var entries = new List<GlossaryEntry>();
            foreach (DataGridViewRow row in NamesGrid.Rows)
            {
                if (!row.IsNewRow && Glossary.Entry(row.Cells["Term"].Value as string, row.Cells["Aliases"].Value as string) is { } entry)
                    entries.Add(entry);
            }

            return entries;
        }

        /// <summary>The settings of the window as they are now (a name that is still being typed counts: its cell is let go of first, so that closing the window or starting a step does not lose the last word).</summary>
        internal VoiceOverSettings ReadSettings()
        {
            NamesGrid.EndEdit();
            KeepModelBoxes();
            return new VoiceOverSettings
            {
                SourceLanguage = Pick(LanguageCombo, "auto"),
                TargetLanguage = Pick(VoiceLanguageCombo, ""),
                Speakers = (int)SpeakersNumeric.Value,
                NormalizeSound = NormalizeCheck.Checked,
                Glossary = NamesText,
                Engine = Pick(EngineCombo, PiperEngine.EngineId),
                Speed = (double)SpeedNumeric.Value,
                OpenAiVoiceModel = _models.GetValueOrDefault((SpeechService.OpenAi, CloudUse.Voice), ""),
                GeminiVoiceModel = _models.GetValueOrDefault((SpeechService.Gemini, CloudUse.Voice), ""),
                OpenAiHearingModel = _models.GetValueOrDefault((SpeechService.OpenAi, CloudUse.Hearing), ""),
                GeminiHearingModel = _models.GetValueOrDefault((SpeechService.Gemini, CloudUse.Hearing), ""),
                Original = Pick(OriginalCombo, OriginalSound.Mute),
                OriginalDb = (double)OriginalDbNumeric.Value,
                LoudnessLufs = (double)LoudnessNumeric.Value,
                BurnSubtitles = BurnCheck.Checked,
                KeepOriginalTrack = OriginalTrackCheck.Checked,
                RecordingsAtTheirTimes = RecordingsCheck.Checked,
                JoinLines = JoinLinesCheck.Checked,
                VideoCodec = Pick(VideoCodecCombo, FinalVideoCodec.H265),
                AudioFormat = Pick(AudioFormatCombo, AudioFileFormat.Mp3),
                HearWith = Pick(HearWithCombo, HearingService.Local),
                Microphone = _microphoneId,
                VideoVolume = _videoVolume,
                VideoCrf = _videoCrf,
                FilmCraftPath = _filmCraftPath,
                StepsWidth = _stepsWidth,
                SideWidth = _sideWidth,
                PreviewHeight = _previewHeight,
                SpeakersHeight = _speakersHeight,
            }.Normalized();
        }

        // ── Colours ─────────────────────────────────────────────────────────

        private void ApplyTheme(bool dark)
        {
            ThemeManager.Apply(this, dark);
            var inputBack = dark ? ThemeManager.DarkBackAlt : ThemeManager.LightBackAlt;
            foreach (var control in All(this))
            {
                if (control is Label or CheckBox)
                    control.BackColor = Color.Transparent;
                if (control is TextBox or NumericUpDown or ComboBox or CheckedListBox)
                    control.BackColor = inputBack;
            }

            _infoLabel.ForeColor = InfoColour;
            CorrectionsNote.ForeColor = SystemColors.GrayText;
            _scriptEmpty.ForeColor = SystemColors.GrayText;
            _scriptEmpty.BackColor = dark ? ThemeManager.DarkBackAlt : ThemeManager.LightBackAlt;
            _previewNote.ForeColor = SystemColors.GrayText;
            foreach (var split in new[] { StepsSplit, ScriptSplit, PreviewSplit, SpeakersSplit })
                split.BackColor = dark ? ThemeManager.DarkBorder : SystemColors.ControlDark; // the bar of a splitter is the colour of the container: it is seen against the panels
            _previewHost.BackColor = _previewNote.BackColor = _previewStartBar.BackColor = dark ? ThemeManager.DarkBackAlt : ThemeManager.LightBackAlt;
            foreach (var button in new[] { BrowseButton, FolderButton, OpenFolderButton, AudioBrowseButton, AudioClearButton, RecordButton, RecordPauseButton, RecordStopButton, RecordPlayButton, PlayRecordingsButton, HearRecordingsButton, OpenProjectButton, SaveAudioButton, ListenButton, PlayVideoButton, AddPeopleButton, ApplyCorrectionsButton, AiServicesButton, AiLineButton, AiAllButton, TranslateLineButton, TranslateAllButton, VoiceButton, OpenReplicasButton, OpenRecordingsButton, PlayResultButton, FilmCraftFindButton, ExportSubtitlesButton, MakeVideoButton, SaveProjectButton, DoAllButton, StopButton, CloseButton, AddLineButton, SplitLineButton, MergeLinesButton, DeleteLineButton, ClearLinesButton, ImportSubtitlesButton, UndoLinesButton, AddSpeakerButton, PasteTextButton, LineTimesButton, FitToVoiceButton, AddHereButton, StartHereButton, EndHereButton, FromVideoButton })
            {
                button.FlatStyle = dark ? FlatStyle.Flat : FlatStyle.Standard;
                if (dark)
                    button.FlatAppearance.BorderColor = ThemeManager.DarkBorder;
            }

            // The link to FilmCraft's page: blue, lighter on the dark theme
            FilmCraftLink.LinkColor = FilmCraftLink.ActiveLinkColor = FilmCraftLink.VisitedLinkColor = dark ? Color.FromArgb(120, 175, 255) : Color.FromArgb(0, 102, 204);

            // The sparkle of the AI buttons is violet and gold, lighter on the dark theme (the picture of the AI button of the text of a manuscript)
            var oldSparkle = AiLineButton.Image;
            AiLineButton.Image = AiAllButton.Image = RichDescriptionEditor.SparklePicture(dark);
            oldSparkle?.Dispose();
            var oldTranslate = TranslateLineButton.Image;
            TranslateLineButton.Image = TranslateAllButton.Image = TranslatePicture(dark);
            oldTranslate?.Dispose();

            LoadingPanel.BackColor = dark ? ThemeManager.DarkBack : ThemeManager.LightBack;
            _loadingLabel.ForeColor = dark ? ThemeManager.DarkFore : ThemeManager.LightFore;
            ThemeGrid(dark);
            Timeline.Dark = dark;
            Timeline.Invalidate();
            ShowVoiceFit(); // the words under the strip that are not red, amber or green are coloured like the rest
        }

        private void ThemeGrid(bool dark)
        {
            ThemeGrid(ScriptGrid, dark);
            ThemeGrid(NamesGrid, dark);
            ApplyColumnUse(); // the colours of a column that is turned off are the theme's
        }

        private static void ThemeGrid(DataGridView grid, bool dark)
        {
            var back = dark ? ThemeManager.DarkBackAlt : ThemeManager.LightBackAlt;
            var fore = dark ? ThemeManager.DarkFore : ThemeManager.LightFore;
            grid.EnableHeadersVisualStyles = false;
            grid.BackgroundColor = back;
            grid.GridColor = dark ? ThemeManager.DarkBorder : ThemeManager.LightBorder;
            grid.BorderStyle = BorderStyle.FixedSingle;
            grid.DefaultCellStyle.BackColor = back;
            grid.DefaultCellStyle.ForeColor = fore;
            grid.DefaultCellStyle.SelectionBackColor = dark ? ThemeManager.DarkHighlight : ThemeManager.LightHighlight;
            grid.DefaultCellStyle.SelectionForeColor = Color.White;
            grid.ColumnHeadersDefaultCellStyle.BackColor = dark ? ThemeManager.DarkBack : ThemeManager.LightBack;
            grid.ColumnHeadersDefaultCellStyle.ForeColor = fore;
            grid.ColumnHeadersDefaultCellStyle.SelectionBackColor = grid.ColumnHeadersDefaultCellStyle.BackColor;
            grid.ColumnHeadersDefaultCellStyle.SelectionForeColor = fore;
            grid.RowHeadersVisible = false;
            foreach (DataGridViewColumn column in grid.Columns)
            {
                if (column.Name is "Play" or "Remove" or "Apply")
                {
                    // The button of a line: the colours of the text, in the middle of its cell
                    column.DefaultCellStyle.ForeColor = fore;
                    column.DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleCenter;
                }
                else if (column.ReadOnly)
                {
                    column.DefaultCellStyle.ForeColor = dark ? Color.FromArgb(170, 170, 175) : SystemColors.GrayText;
                }
            }
        }

        private static IEnumerable<Control> All(Control root)
        {
            yield return root;
            foreach (Control child in root.Controls)
                foreach (var descendant in All(child))
                    yield return descendant;
        }

        private void ConfigureGrid()
        {
            ScriptGrid.AllowUserToAddRows = false;
            ScriptGrid.AllowUserToDeleteRows = false;
            ScriptGrid.AllowUserToResizeRows = false;
            ScriptGrid.MultiSelect = true; // Ctrl and Shift pick many lines: what is done to lines (take away, join, move in time, a speaker) is done to all of them
            ScriptGrid.SelectionMode = DataGridViewSelectionMode.FullRowSelect;
            ScriptGrid.EditMode = DataGridViewEditMode.EditOnEnter;
            ScriptGrid.AutoSizeRowsMode = DataGridViewAutoSizeRowsMode.AllCells;
            ScriptGrid.ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.AutoSize;
            ScriptGrid.DefaultCellStyle.WrapMode = DataGridViewTriState.True;
            // The first column is the button that plays the line (its text is the picture of the button: a triangle, a square while it plays)
            ScriptGrid.Columns.Add(new DataGridViewButtonColumn { Name = "Play", HeaderText = string.Empty, ReadOnly = true, Width = 34, FlatStyle = FlatStyle.Flat, Resizable = DataGridViewTriState.False, SortMode = DataGridViewColumnSortMode.NotSortable, ToolTipText = VoiceOverStrings.HintPlayLine });
            // The times are written by the person (1:05.250); a line starts and ends there in the video
            ScriptGrid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Start", HeaderText = VoiceOverStrings.ColumnStart, Width = 74, SortMode = DataGridViewColumnSortMode.NotSortable, ToolTipText = VoiceOverStrings.HintTimes });
            ScriptGrid.Columns.Add(new DataGridViewTextBoxColumn { Name = "End", HeaderText = VoiceOverStrings.ColumnEnd, Width = 74, SortMode = DataGridViewColumnSortMode.NotSortable, ToolTipText = VoiceOverStrings.HintTimes });
            // The speaker of the line is picked from the list of the speakers of the script (the cell holds the number of the speaker)
            ScriptGrid.Columns.Add(MakeSpeakerColumn());
            ScriptGrid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Text", HeaderText = VoiceOverStrings.ColumnText, AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill, FillWeight = 50, SortMode = DataGridViewColumnSortMode.NotSortable });
            // What the person said into the microphone (Hear recordings): a column of its own, right after what was said in the video, that is there once some line has such words
            ScriptGrid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Recorded", HeaderText = VoiceOverStrings.ColumnRecorded, AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill, FillWeight = 50, SortMode = DataGridViewColumnSortMode.NotSortable, Visible = false, ToolTipText = VoiceOverStrings.HintRecordedColumn });
            ScriptGrid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Spoken", HeaderText = VoiceOverStrings.ColumnSpoken, AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill, FillWeight = 50, SortMode = DataGridViewColumnSortMode.NotSortable });
            ConfigureColumnSwitches();
        }
    }

    /// <summary>
    /// What the Computer voice window needs from the program around it, so that a test can give it stand-ins (no model, no Internet, no FilmCraft) and the program gives it the real things: where the models are
    /// and how they are got (asking the person, downloading), the keys of the AI services, and how each step is done.
    /// </summary>
    internal sealed class VoiceOverEnvironment
    {
        /// <summary>The folder of the models (the Piper program and its voices are kept below it too).</summary>
        public required string ModelsFolder { get; init; }

        /// <summary>The keys of the AI services (the translation, the voices of OpenAI and Gemini).</summary>
        public required PhotoLiker.Manuscripts.Cloud.AiServiceSettings Ai { get; init; }

        /// <summary>The ffmpeg to use; null for the one that comes with the program.</summary>
        public string? Ffmpeg { get; init; }

        /// <summary>Stands in for the Internet when an AI service is asked (a test); null is the real one.</summary>
        public HttpMessageHandler? CloudHandler { get; init; }

        /// <summary>The Whisper model (its file), after asking for it and downloading it when it was not there; null when the person said no.</summary>
        public Func<Task<string?>>? EnsureSpeechModel { get; init; }

        /// <summary>The two models that tell the speakers apart, after asking and downloading; null when the person said no.</summary>
        public Func<Task<(string Segmentation, string Embedding)?>>? EnsureSpeakerModels { get; init; }

        /// <summary>The files of these voices (Piper and its voice files, or the Kokoro model, voices and phonemizer), after asking and downloading; false when the person said no.</summary>
        public Func<IReadOnlyList<VoiceInfo>, Task<bool>>? EnsureVoices { get; init; }

        public Func<string, IWordRecognizer> NewRecognizer { get; init; } = path => new WhisperWordRecognizer(path);

        public Func<string, string, IDiarizer> NewDiarizer { get; init; } = (segmentation, embedding) => new OnnxDiarizer(segmentation, embedding);

        /// <summary>A voice engine by its id, null to use the real ones.</summary>
        public Func<string, IVoiceEngine?>? NewEngine { get; init; }

        /// <summary>How the live connection of a voice of OpenAI is made, null for the real one (a test gives one that answers instead of the Internet).</summary>
        public Func<Uri, string, CancellationToken, Task<ILiveConnection>>? OpenLive { get; init; }

        /// <summary>What sends a text to the chat service and returns its answer, null to use the service that is picked in the AI services window.</summary>
        public Func<string, string, CancellationToken, Task<string>>? Chat { get; init; }

        /// <summary>The FilmCraft maker for the program at a path, null to start the real program.</summary>
        public Func<string, FilmCraftMaker>? NewFilmCraft { get; init; }

        /// <summary>The program of FilmCraft that has the window, given the command line program that was found (it is beside it); null when it is not there. A test says where it is, or that it is nowhere.</summary>
        public Func<string, string?> FindFilmCraftApp { get; init; } = FilmCraftLocator.FindApp;

        /// <summary>The names of the people who are named in the photos of the folder.</summary>
        public Func<IReadOnlyList<string>>? PeopleNames { get; init; }

        /// <summary>Where FilmCraft is, given the path the person picked (null for the usual places); null when it is not found. A test says where it is, or that it is nowhere.</summary>
        public Func<string?, string?> FindFilmCraft { get; init; } = FilmCraftLocator.Find;

        /// <summary>How many threads the speech model may use.</summary>
        public int Threads { get; init; } = Math.Max(2, Environment.ProcessorCount - 2);

        /// <summary>The language model on this computer that corrects the lines (and the list of words it reads with), after asking and downloading; false when the person said no. Null for no question (a test).</summary>
        public Func<Task<bool>>? EnsureTextFixModel { get; init; }

        /// <summary>The engine that plays videos (VLC's), after asking and downloading it when it is not there; false when the person said no. Null for no question (a test).</summary>
        public Func<Task<bool>>? EnsureVideoEngine { get; init; }

        /// <summary>Makes the small player that shows the video at the line that is picked; null for the real one (a test gives a stand-in).</summary>
        internal Func<IVideoPreview>? NewPreview { get; init; }

        /// <summary>The microphones of this computer, the default first; null for the real list (a test gives its own: a build machine has no sound card, and a test must not record the room).</summary>
        public Func<IReadOnlyList<MicrophoneInfo>>? ListMicrophones { get; init; }

        /// <summary>Opens a microphone by its id (null: the default one); null for the real one.</summary>
        public Func<string?, IMicrophone>? OpenMicrophone { get; init; }

        /// <summary>Opens a sound file for listening (the voice that was recorded); null for the real one (a test gives a stand-in: a build machine has no speakers, and a test must not make a noise).</summary>
        public Func<string, IAudioPlayback>? OpenPlayback { get; init; }
    }
}
