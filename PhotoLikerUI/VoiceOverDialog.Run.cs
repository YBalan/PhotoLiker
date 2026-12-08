using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using PhotoLiker.Core;
using PhotoLiker.Manuscripts.Cloud;
using PhotoLiker.Video;
using PhotoLiker.VoiceOver;

namespace PhotoLikerUI
{
    /// <summary>The part of the Computer voice window that works: reads the video, shows the script, and does the steps (hear, translate, say, make the video), each of which can be asked for by itself or all one after the other.</summary>
    internal sealed partial class VoiceOverDialog
    {
        private readonly CancellationTokenSource _lifetime = new();
        private CancellationTokenSource? _running;
        private string? _video;
        private double _videoSeconds;
        private bool _videoHasNoSound;
        private bool _videoSilent; // the video has a sound track, but it holds only silence (measured: see CheckSoundAsync)
        private CancellationTokenSource? _soundCheck;
        private VoiceOverWork? _work;
        private Script? _script;
        private IReadOnlyList<Correction> _proposals = [];
        private IReadOnlyList<VoiceInfo> _voices = [];
        private bool _fillingGrid, _fillingSpeakers;
        internal readonly Label CorrectionsNote = new();

        /// <summary>Asks which video to use (the Open window of Windows); a test answers it. Gets the title, the kinds of file and the folder to begin in; null when nothing was picked.</summary>
        internal delegate string? FilePrompt(string title, string filter, string folder);

        /// <summary>Asks for a folder (the folder window of Windows); a test answers it. Gets the title and the folder to begin in; null when nothing was picked.</summary>
        internal delegate string? FolderPrompt(string title, string folder);

        /// <summary>Asks where to save a file (the Save window of Windows); a test answers it. Gets the title, the kinds of file, the folder to begin in and the name to offer; null when nothing was picked.</summary>
        internal delegate string? SavePrompt(string title, string filter, string folder, string fileName);

        [Browsable(false), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        internal FilePrompt? AskVideoPath { get; set; }

        [Browsable(false), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        internal SavePrompt? AskSubtitlesPath { get; set; }

        [Browsable(false), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        internal FilePrompt? AskAudioPath { get; set; }

        [Browsable(false), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        internal SavePrompt? AskAudioSavePath { get; set; }

        /// <summary>Starts a program with arguments (a test stands in for it): the program and its arguments.</summary>
        [Browsable(false), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        internal Action<string, IReadOnlyList<string>>? StartProgram { get; set; }

        [Browsable(false), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        internal FilePrompt? AskProgramPath { get; set; }

        [Browsable(false), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        internal FolderPrompt? AskFolderPath { get; set; }

        /// <summary>Opens a folder in Explorer, a page in the browser (a test stands in for them).</summary>
        [Browsable(false), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        internal Action<string>? OpenAction { get; set; }

        /// <summary>Stands in for the AI services window (a test): gets the settings, may change them, and says what the window would have returned.</summary>
        [Browsable(false), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        internal Func<AiServiceSettings, DialogResult>? ShowAiServices { get; set; }

        /// <summary>The video the window works on.</summary>
        internal string? VideoPath => _video;

        internal Script? Script => _script;

        internal VoiceOverWork? Work
        {
            get
            {
                SyncWorkLanguage();
                return _work;
            }
        }

        // The files of the voice, the subtitles, the replicas and the finished video have the language of the voice in their names: the work is told which language that is now, whenever it is asked for
        // (the language is picked in the window, or comes from the video that was heard)
        // The voice (its name and sex) is in the names of the voice track and of the project, and the phrases: the voices of the speakers as they are now (what the voice step would use)
        private void SyncWorkLanguage()
        {
            if (_work is null)
                return;

            _work.Language = SubtitleLanguage();
            _work.VoiceLabel = _script is { Lines.Count: > 0 } script ? VoiceOverWork.LabelOf(script, VoiceOverWork.ChooseVoices(script, _voices)) : string.Empty;
        }

        internal IReadOnlyList<Correction> Proposals => _proposals;

        internal IReadOnlyList<VoiceInfo> Voices => _voices;

        /// <summary>A step is running, or a voice is being recorded: nothing else is started meanwhile (the video, its folder and the lines stay as they are).</summary>
        internal bool IsRunning => _running is not null || _recordState != RecordState.Idle;

        internal string StatusText => _statusLabel.Text == EmptyStatus ? string.Empty : _statusLabel.Text;

        internal string InfoText => _infoLabel.Text;

        internal bool ProgressVisible => _progress.Visible;

        internal ProgressBarStyle ProgressStyle => _progress.Style;

        /// <summary>The soft end of a step: it can not go on for a reason the person can mend (no key, no voice), and says so; not a failure of the program.</summary>
        private sealed class StepStop(string message) : Exception(message);

        // A label with no text is a little lower than one with some (it is measured another way): the line of the status keeps its height when it is cleared and when it is written, by holding a space instead of nothing,
        // so that the window under it does not move
        private const string EmptyStatus = " ";

        private void SetStatus(string text, bool failure = false)
        {
            _statusLabel.Text = text.Length == 0 ? EmptyStatus : text;
            _statusLabel.ForeColor = failure ? Color.FromArgb(220, 80, 70) : _dark ? ThemeManager.DarkFore : ThemeManager.LightFore;
        }

        private void ShowProgress(bool visible, bool marquee = true)
        {
            _progress.Visible = visible;
            _progress.Style = marquee ? ProgressBarStyle.Marquee : ProgressBarStyle.Continuous;
            if (!marquee)
                _progress.Value = 0;
        }

        private void SetFraction(double fraction)
        {
            _progress.Style = ProgressBarStyle.Continuous;
            _progress.Value = (int)Math.Clamp(fraction * _progress.Maximum, 0, _progress.Maximum);
        }

        // ── Events ──────────────────────────────────────────────────────────

        private void WireEvents()
        {
            BrowseButton.Click += async (_, _) => await BrowseAsync();
            FolderButton.Click += (_, _) => BrowseFolder();
            OpenFolderButton.Click += (_, _) => OpenWorkFolder();
            AudioBrowseButton.Click += (_, _) => BrowseAudio();
            AudioClearButton.Click += (_, _) => ClearAudio();
            WireRecordEvents();
            OpenProjectButton.Click += (_, _) => OpenProject();
            ListenButton.Click += async (_, _) => await ListenClickedAsync();
            PlayVideoButton.Click += async (_, _) => await PlayVideoAsync();
            AddPeopleButton.Click += (_, _) => AddPeople();
            ApplyCorrectionsButton.Click += (_, _) => ApplyCorrections();
            AiServicesButton.Click += async (_, _) => await OpenAiServicesAsync();
            TranslateLineButton.Click += async (_, _) => await TranslatePickedAsync();
            TranslateAllButton.Click += async (_, _) => await TranslateAsync();
            VoiceButton.Click += async (_, _) => await VoiceAsync();
            OpenReplicasButton.Click += (_, _) => OpenReplicasFolder();
            MakeVideoButton.Click += async (_, _) => await MakeVideoAsync();
            SaveProjectButton.Click += async (_, _) => await SaveProjectAsync();
            SaveAudioButton.Click += async (_, _) => await SaveAudioAsync();
            PlayResultButton.Click += (_, _) => PlayResultVideo();
            DoAllButton.Click += async (_, _) => await DoAllAsync();
            StopButton.Click += (_, _) => Stop();
            CloseButton.Click += (_, _) => Close();
            FilmCraftFindButton.Click += (_, _) => FindFilmCraft();
            ExportSubtitlesButton.Click += (_, _) => ExportSubtitles();
            FilmCraftLink.LinkClicked += (_, _) => OpenShell(FilmCraftLocator.RepositoryPage);
            EngineCombo.SelectedIndexChanged += async (_, _) =>
            {
                if (!_loading)
                    ShowModelBoxes();
                await OnVoiceSourceChangedAsync();
            };
            HearWithCombo.SelectedIndexChanged += (_, _) =>
            {
                if (!_loading)
                    ShowModelBoxes();
            };
            VoiceLanguageCombo.SelectedIndexChanged += async (_, _) => await OnVoiceLanguageChangedAsync();
            SpeedNumeric.ValueChanged += (_, _) => ScheduleVoiceFit(); // a faster or slower voice is a shorter or longer one
            JoinLinesCheck.CheckedChanged += (_, _) => ScheduleVoiceFit(); // lines said together are other files
            OriginalCombo.SelectedIndexChanged += (_, _) => OriginalDbNumeric.Enabled = Pick(OriginalCombo, OriginalSound.Mute) == OriginalSound.Lower;
            NamesGrid.CellEndEdit += (_, _) => OnNamesChanged();
            NamesGrid.CellContentClick += (_, e) => OnNamesClicked(e.RowIndex, e.ColumnIndex);
            ScriptGrid.CellEndEdit += (_, e) => OnCellEdited(e.RowIndex, e.ColumnIndex);
            ScriptGrid.SelectionChanged += async (_, _) => await OnLinePickedAsync();
            AiCombo.SelectedIndexChanged += (_, _) => OnAiPicked();
            AiLineButton.Click += async (_, _) => await FixPickedAsync();
            AiAllButton.Click += async (_, _) => await FixAllAsync();
            AiNotesBox.Leave += (_, _) => KeepAiNotes();
            WireLineEvents();
            WirePlay();
        }

        private void OnClosing(FormClosingEventArgs e)
        {
            // A voice that is being recorded is finished and kept first (it is not thrown away by a click on Close), and the window closes when that is done
            if (_recordState is RecordState.Recording or RecordState.Paused or RecordState.Saving && !IsDisposed)
            {
                e.Cancel = true;
                _closeAfterRecording = true;
                if (_recordState != RecordState.Saving)
                    _ = StopRecordingAsync();
                return;
            }

            _running?.Cancel();
            CancelSoundCheck();
            StopSound();
            KeepAiNotes();
            SaveSettings();
        }

        private void SaveSettings()
        {
            if (!_loading)
                ReadSettings().Save(_settingsFile);
        }

        private void UpdateEnabled()
        {
            SyncWorkLanguage();
            var idle = !IsRunning;
            var haveVideo = _video is not null;
            var haveScript = _script is { Lines.Count: > 0 };
            BrowseButton.Enabled = FolderButton.Enabled = idle;
            FolderBox.Enabled = idle;
            OpenFolderButton.Enabled = haveVideo;
            AudioBrowseButton.Enabled = idle && haveVideo;
            AudioClearButton.Enabled = idle && _work?.AlternativeAudio is not null;
            AudioBox.Enabled = idle;
            OpenProjectButton.Enabled = idle && _work is not null && File.Exists(_work.ProjectPath);
            // A video with no sound track has nothing to hear (unless a sound was picked for it in the Audio row): what hears it is left off. The language and where the words are heard stay, they are for the lines
            // that are written by hand and for the recordings
            var hearable = !NothingToHear || _work?.AlternativeAudio is not null;
            ListenButton.Enabled = idle && haveVideo && hearable;
            SpeakersNumeric.Enabled = NormalizeCheck.Enabled = idle && hearable;
            LanguageCombo.Enabled = HearWithCombo.Enabled = HearModelCombo.Enabled = idle;
            var listenTip = hearable ? VoiceOverStrings.HintListen : _videoHasNoSound ? VoiceOverStrings.HintListenNoSound : VoiceOverStrings.HintListenSilent;
            if (_toolTip.GetToolTip(ListenButton) != listenTip)
                _toolTip.SetToolTip(ListenButton, listenTip);
            NamesGrid.Enabled = AddPeopleButton.Enabled = idle;
            TranslateAllButton.Enabled = idle && haveScript;
            TranslateLineButton.Enabled = idle && haveScript && PickedLine >= 0;
            OpenReplicasButton.Enabled = haveVideo;
            VoiceButton.Enabled = idle && haveScript;
            ApplyCorrectionsButton.Enabled = idle && _proposals.Count > 0;
            AiAllButton.Enabled = idle && haveScript;
            AiLineButton.Enabled = idle && haveScript && PickedLine >= 0;
            AiCombo.Enabled = idle;
            AiNotesBox.Enabled = idle && haveVideo; // the notes are of a video: there is none to keep them with before one is opened
            VoiceLanguageCombo.Enabled = EngineCombo.Enabled = VoiceModelCombo.Enabled = SpeedNumeric.Enabled = AiServicesButton.Enabled = idle;
            JoinLinesCheck.Enabled = idle && GetEngine(Pick(EngineCombo, PiperEngine.EngineId)) is { JoinCharacters: > 0 }; // only a voice that reads a text as a whole gains from it
            OriginalCombo.Enabled = LoudnessNumeric.Enabled = BurnCheck.Enabled = OriginalTrackCheck.Enabled = RecordingsCheck.Enabled = FilmCraftFindButton.Enabled = VideoCodecCombo.Enabled = AudioFormatCombo.Enabled = idle;
            OriginalDbNumeric.Enabled = idle && Pick(OriginalCombo, OriginalSound.Mute) == OriginalSound.Lower;
            MakeVideoButton.Enabled = SaveProjectButton.Enabled = idle && _work is not null && File.Exists(_work.VoicePath);
            ExportSubtitlesButton.Enabled = idle && _work is not null && File.Exists(_work.SubtitlesPath);
            SaveAudioButton.Enabled = PlayResultButton.Enabled = idle && _work is not null && File.Exists(_work.OutputPath);
            DoAllButton.Enabled = idle && haveVideo;
            StopButton.Enabled = _running is not null; // a recording has its own Stop
            ScriptGrid.ReadOnly = !idle;
            UpdateRecordButtons();
            foreach (var sample in SpeakersPanel.Controls.OfType<Button>().Where(b => b.Name.StartsWith("SpeakerSample", StringComparison.Ordinal)))
                sample.Enabled = idle && _voices.Count > 0;

            UpdateLineButtons(idle, haveVideo, haveScript);

            // Letting the whole grid be edited again makes every column of it editable (the grid sets them all): the button is not a text to edit (the times are written, the speaker is picked)
            if (idle && ScriptGrid.Columns["Play"] is { } play)
                play.ReadOnly = true;
            ApplyColumnUse(); // and the columns that are turned off stay as they are

            Timeline.Enabled = idle;
            RefreshTimeline();
            UpdatePreviewStart();
        }

        // ── The video and the folder ────────────────────────────────────────

        private async Task OpenAsync()
        {
            try
            {
                if (_firstVideo is not null)
                    await OpenVideoAsync(_firstVideo);
                else
                    await BrowseAsync();
            }
            finally
            {
                HideLoading(); // whatever came of it, the cover does not stay
            }
        }

        private void ShowNoVideo()
        {
            VideoBox.Text = string.Empty;
            AudioBox.Text = string.Empty;
            ShowAiNotes(null);
            _embedded = [];
            _infoLabel.Text = VoiceOverStrings.NoVideo;
            ShowScript(null);
        }

        private static string KindsOfVideo => $"{VoiceOverStrings.FilterVideos}|{string.Join(';', MediaKinds.DefaultVideoExtensions.Select(extension => "*" + extension))}|{VoiceOverStrings.FilterAllFiles}|*.*";

        /// <summary>Asks for a video and reads it. Nothing changes when none is picked.</summary>
        internal async Task BrowseAsync()
        {
            if (IsRunning)
                return;

            var start = _video is null ? string.Empty : Path.GetDirectoryName(_video) ?? string.Empty;
            string? picked;
            if (AskVideoPath is { } prompt)
            {
                picked = prompt(VoiceOverStrings.PickTitle, KindsOfVideo, start);
            }
            else
            {
                using var dialog = new OpenFileDialog { Title = VoiceOverStrings.PickTitle, Filter = KindsOfVideo, InitialDirectory = Directory.Exists(start) ? start : string.Empty, CheckFileExists = true };
                picked = dialog.ShowDialog(this) == DialogResult.OK ? dialog.FileName : null;
            }

            if (picked is null)
            {
                if (_video is null)
                    SetStatus(VoiceOverStrings.StatusPickVideo);
                return;
            }

            await OpenVideoAsync(picked);
        }

        /// <summary>Makes the video the one the window works on: reads how long it is, takes the folder of its work, and shows the script that was made of it before, if there is one.</summary>
        internal async Task OpenVideoAsync(string path)
        {
            if (IsRunning)
                return;

            ShowLoading(VoiceOverStrings.LoadingVideo); // the preloader is up until everything the window shows of the video is there
            try
            {
                await ReadVideoAsync(path);
            }
            finally
            {
                HideLoading();
            }
        }

        // The length of the video, and, in orange, that it has no sound track (there is nothing to hear in it)
        private void ShowVideoInfo()
        {
            var length = _videoSeconds > 0 ? string.Format(VoiceOverStrings.InfoFormat, Transcript.Format(_videoSeconds)) : VoiceOverStrings.InfoUnknown;
            var note = _videoHasNoSound ? VoiceOverStrings.InfoNoSound : _videoSilent ? VoiceOverStrings.InfoSilent : null;
            _infoLabel.Text = note is null ? length : length + " · " + note;
            _infoLabel.ForeColor = InfoColour;
        }

        private Color InfoColour => NothingToHear ? Color.FromArgb(220, 120, 60) : SystemColors.GrayText;

        // The video has no sound track, or one that holds only silence: either way there is nothing to hear in it
        private bool NothingToHear => _videoHasNoSound || _videoSilent;

        /// <summary>The measuring of how loud the sound track is, while it goes on (it is done at once for a video that is not looked at, and for one with no track); a test waits for it.</summary>
        internal Task SoundChecked { get; private set; } = Task.CompletedTask;

        private void CancelSoundCheck()
        {
            var check = _soundCheck;
            _soundCheck = null;
            check?.Cancel();
        }

        /// <summary>
        /// Measures how loud the sound track of the video is, in the background, and when it holds only silence (a screen recording made with the microphone off has a track, but nothing on it) says so as it does for
        /// a video with no track: the length line, the Hear button and the empty script note. It is asked only for a track that is thin enough to be silent (see <see cref="SoundLevel.IsThin"/>): a video with
        /// real sound is not read through for this, which from a share of a router would take long. Does nothing when another video is opened meanwhile.
        /// </summary>
        private async Task CheckSoundAsync(string path)
        {
            CancelSoundCheck();
            var check = _soundCheck = CancellationTokenSource.CreateLinkedTokenSource(_lifetime.Token);
            double? level;
            try
            {
                level = await SoundLevel.MeanDbAsync(path, _env.Ffmpeg, check.Token);
            }
            catch (Exception ex) when (ex is OperationCanceledException or VoiceOverException or IOException or InvalidOperationException)
            {
                return; // nothing is known: the video is taken to have sound, as it was before
            }

            if (IsDisposed || check.IsCancellationRequested || _video != path || level is not { } db || db >= SoundLevel.SilenceDb)
                return;

            _videoSilent = true;
            ShowVideoInfo();
            if (_script is null || _script.Lines.Count == 0)
                _scriptEmpty.Text = VoiceOverStrings.ScriptEmptyNoSound;
            UpdateEnabled();
        }

        private async Task ReadVideoAsync(string path)
        {
            KeepAiNotes(); // of the video that is left
            SetStatus(VoiceOverStrings.StatusReading);
            _video = path;
            VideoBox.Text = path;
            FolderBox.Text = VoiceOverWork.DefaultFolder(path);
            _work = null;
            _videoSeconds = 0;
            _videoHasNoSound = false;
            CancelSoundCheck(); // of the video that is left
            SoundChecked = Task.CompletedTask;
            _videoSilent = false;
            _embedded = [];
            ShowVideoInfo();
            try
            {
                var info = await VideoProbe.ReadAsync(path, _lifetime.Token);
                _videoSeconds = info.DurationSeconds;
                _videoHasNoSound = string.IsNullOrWhiteSpace(info.Audio);
                ShowVideoInfo();
                if (!_videoHasNoSound && SoundLevel.IsThin(info.AudioBitsPerSecond))
                    SoundChecked = CheckSoundAsync(path); // goes on while the rest of the video is read
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                // A video that can not be probed may still be heard (ffmpeg is more forgiving than the header reader): only the length is not known
                ShowVideoInfo();
            }

            if (IsDisposed)
                return;

            SetLoading(VoiceOverStrings.LoadingSubtitles);
            await ReadEmbeddedSubtitlesAsync(path);
            if (IsDisposed)
                return;

            SetLoading(VoiceOverStrings.LoadingScript);
            _scriptEmpty.Text = NothingToHear ? VoiceOverStrings.ScriptEmptyNoSound : VoiceOverStrings.ScriptEmpty;
            LoadWorkOfFolder();
            await ResetPreviewAsync();

            // A script that was made before has lines that can be played with the voice that was chosen for them: the voices of the engine are listed for it
            if (_script is { Lines.Count: > 0 } && !IsDisposed)
            {
                SetLoading(VoiceOverStrings.LoadingVoices);
                await RefreshVoicesAsync();
                await RefreshVoiceFitAsync(); // a video that was voiced before shows at once how its voice fits
            }

            if (IsDisposed)
                return;

            SetStatus(string.Empty);
            UpdateEnabled();
        }

        private void BrowseFolder()
        {
            if (IsRunning)
                return;

            var start = FolderBox.Text;
            string? picked;
            if (AskFolderPath is { } prompt)
            {
                picked = prompt(VoiceOverStrings.PickFolderTitle, start);
            }
            else
            {
                using var dialog = new FolderBrowserDialog { Description = VoiceOverStrings.PickFolderTitle, SelectedPath = Directory.Exists(start) ? start : string.Empty };
                picked = dialog.ShowDialog(this) == DialogResult.OK ? dialog.SelectedPath : null;
            }

            if (picked is null)
                return;

            KeepAiNotes(); // they stay in the folder they were written for
            FolderBox.Text = picked;
            _work = null;
            LoadWorkOfFolder();
            UpdateEnabled();
        }

        private void OpenWorkFolder()
        {
            if (EnsureWork() is not { } work)
                return;

            Directory.CreateDirectory(work.Folder);
            OpenShell(work.Folder);
        }

        // A folder in Explorer or a page in the browser (a test stands in for both)
        private void OpenShell(string target)
        {
            if (OpenAction is { } open)
                open(target);
            else
                Process.Start(new ProcessStartInfo(target) { UseShellExecute = true });
        }

        // The folder with the sound file of each replica (the phrases that the voices said); it is made when it is asked for, so that it opens even before there is anything in it
        private void OpenReplicasFolder()
        {
            if (EnsureWork() is not { } work)
                return;

            Directory.CreateDirectory(work.PhrasesFolder);
            OpenShell(work.PhrasesFolder);
        }

        // The folder with the pieces of voice that were recorded (they are named by the time of the video they were said at); made when it is asked for, as the folder of the replicas is
        private void OpenRecordingsFolder()
        {
            if (EnsureWork() is not { } work)
                return;

            Directory.CreateDirectory(work.RecordingsFolder);
            OpenShell(work.RecordingsFolder);
        }

        // The finished video (the file Make the video wrote) is played by the video player of Windows. The small player of this window shows the video that is being worked on, and stays with it
        private void PlayResultVideo()
        {
            if (_work is not { } work || !File.Exists(work.OutputPath))
            {
                SetStatus(VoiceOverStrings.StatusNoResultVideo, failure: true);
                return;
            }

            OpenShell(work.OutputPath);
        }

        private VoiceOverWork? EnsureWork()
        {
            if (_video is null)
            {
                SetStatus(VoiceOverStrings.StatusPickVideo);
                return null;
            }

            var folder = FolderBox.Text.Trim();
            if (folder.Length == 0)
                folder = VoiceOverWork.DefaultFolder(_video);
            if (_work is null || _work.Folder != folder || _work.Video != _video)
                _work = new VoiceOverWork(folder, _video, _env.Ffmpeg);
            SyncWorkLanguage();
            return _work;
        }

        /// <summary>A folder that has the script of an earlier run of this video: the window goes on from it.</summary>
        private void LoadWorkOfFolder()
        {
            var work = EnsureWork();
            AudioBox.Text = work?.AlternativeAudio ?? string.Empty;
            ShowAiNotes(work);
            ShowScript(work is not null ? Script.Load(work.ScriptPath) : null);
        }

        // ── The sound ───────────────────────────────────────────────────────

        private static string KindsOfSound => $"{VoiceOverStrings.FilterSounds}|{string.Join(';', SoundExtensions.Select(extension => "*" + extension))}|{VoiceOverStrings.FilterAllFiles}|*.*";

        private static readonly string[] SoundExtensions = [".wav", ".mp3", ".m4a", ".aac", ".flac", ".ogg", ".opus", ".wma", ".aiff", ".mka"];

        /// <summary>Asks for a sound that was recorded for the video by itself, and uses it instead of the sound of the video (the words are heard in it the next time, and it goes into the finished video in place of the video's own sound).</summary>
        internal void BrowseAudio()
        {
            if (IsRunning || EnsureWork() is not { } work)
                return;

            var start = Path.GetDirectoryName(work.AlternativeAudio ?? work.Video) ?? string.Empty;
            string? picked;
            if (AskAudioPath is { } prompt)
            {
                picked = prompt(VoiceOverStrings.PickAudioTitle, KindsOfSound, start);
            }
            else
            {
                using var dialog = new OpenFileDialog { Title = VoiceOverStrings.PickAudioTitle, Filter = KindsOfSound, InitialDirectory = Directory.Exists(start) ? start : string.Empty, CheckFileExists = true };
                picked = dialog.ShowDialog(this) == DialogResult.OK ? dialog.FileName : null;
            }

            if (picked is null)
                return;

            UseAudio(work, picked);
            SetStatus(string.Format(VoiceOverStrings.StatusAudioPickedFormat, picked));
        }

        /// <summary>Goes back to the sound of the video.</summary>
        internal void ClearAudio()
        {
            if (IsRunning || EnsureWork() is not { } work || work.AlternativeAudio is null)
                return;

            UseAudio(work, null);
            SetStatus(VoiceOverStrings.StatusAudioCleared);
        }

        private void UseAudio(VoiceOverWork work, string? path)
        {
            StopRecordingPlayback(); // it is another sound now
            try
            {
                work.SetAlternativeAudio(path);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                SetStatus(string.Format(VoiceOverStrings.FailOtherFormat, ex.Message), failure: true);
                return;
            }

            AudioBox.Text = work.AlternativeAudio ?? string.Empty;
            UpdateEnabled();
        }

        // ── The script ──────────────────────────────────────────────────────

        /// <param name="script">The script to show (null for none).</param>
        /// <param name="keepUndo">Whether what can be taken back stays: it does when the lines are the same script after a change that can be taken back, not when they are another script.</param>
        private void ShowScript(Script? script, bool keepUndo = false)
        {
            StopSound();
            if (!ReferenceEquals(_script, script))
                _voiceLengths.Clear(); // how long the voices of the lines are was measured for the lines that were
            _script = script;
            // To say shows what the voice says in the language that is picked: the translation into it that was made before, not one into another language the video was given a voice in last time
            script?.UseSpokenLanguage(VoiceCode());
            if (!keepUndo)
                _undo.Clear(); // what is taken back is of the lines that were
            _fillingGrid = true;
            try
            {
                ScriptGrid.Rows.Clear();
                RefreshSpeakerChoices();
                if (script is not null)
                {
                    foreach (var line in script.Lines)
                        ScriptGrid.Rows.Add(RowOf(script, line));
                }
            }
            finally
            {
                _fillingGrid = false;
            }

            // No line is picked until the person picks one (the grid makes the first row the current one when rows are added, and says so while it is being let go of: not a pick)
            _fillingGrid = true;
            try
            {
                ScriptGrid.CurrentCell = null;
                ScriptGrid.ClearSelection();
            }
            finally
            {
                _fillingGrid = false;
            }

            _scriptEmpty.Visible = script is null || script.Lines.Count == 0;
            ShowRecordedColumn();
            RebuildSpeakers();
            RecomputeProposals();
            UpdatePreviewMarks();
            MarkTimes();
            UpdateEnabled();
        }

        private void RefreshTextColumns()
        {
            if (_script is null)
                return;

            _fillingGrid = true;
            for (var i = 0; i < _script.Lines.Count && i < ScriptGrid.Rows.Count; i++)
            {
                ScriptGrid.Rows[i].Cells["Text"].Value = _script.Lines[i].Text;
                ScriptGrid.Rows[i].Cells["Spoken"].Value = _script.Lines[i].Spoken;
                ScriptGrid.Rows[i].Cells["Recorded"].Value = _script.Lines[i].Recorded;
            }

            _fillingGrid = false;
            ShowRecordedColumn();
        }

        // The column of what the person said into the microphone is there while some line has such words (it is the third text beside the other two: not shown when empty everywhere)
        private void ShowRecordedColumn()
        {
            ScriptGrid.Columns["Recorded"]!.Visible = _script?.Lines.Any(l => !string.IsNullOrWhiteSpace(l.Recorded)) == true;
            ApplyColumnUse();
        }

        /// <param name="now">True when the lines are being worked on and the text typed in the cell is taken in (see <c>CommitTyping</c>), false when the grid says that a cell was let go of.</param>
        private void OnCellEdited(int row, int column, bool now = false)
        {
            if (_fillingGrid || _script is null || row < 0 || row >= _script.Lines.Count)
                return;

            var value = ScriptGrid.Rows[row].Cells[column].Value as string ?? string.Empty;
            switch (ScriptGrid.Columns[column].Name)
            {
                case "Text":
                    _script.Lines[row].Text = value;
                    RecomputeProposals();
                    break;
                case "Spoken":
                    _script.Lines[row].Spoken = value;
                    break;
                case "Recorded":
                    _script.Lines[row].Recorded = value;
                    break;
                case "Start" or "End":
                    EditTime(row, ScriptGrid.Columns[column].Name == "Start", value, now);
                    return; // it saves what it changed
                default:
                    return;
            }

            SaveScript();
        }

        private void SaveScript()
        {
            if (_script is null || EnsureWork() is not { } work)
                return;

            try
            {
                _script.Save(work.ScriptPath);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                SetStatus(string.Format(VoiceOverStrings.FailOtherFormat, ex.Message), failure: true);
            }
        }

        // ── The speakers: a name and a voice for each ───────────────────────

        private void RebuildSpeakers()
        {
            _fillingSpeakers = true;
            SpeakersPanel.SuspendLayout();
            try
            {
                foreach (Control control in SpeakersPanel.Controls)
                    control.Dispose();
                SpeakersPanel.Controls.Clear();
                SpeakersPanel.RowStyles.Clear();
                SpeakersPanel.RowCount = 0;

                if (_script is null || _script.Speakers.Count == 0)
                {
                    SpeakersPanel.RowCount = 1;
                    SpeakersPanel.Controls.Add(new Label { Text = VoiceOverStrings.NoSpeakersYet, AutoSize = true, ForeColor = SystemColors.GrayText, Margin = new Padding(0, 4, 0, 0) }, 0, 0);
                    SpeakersPanel.SetColumnSpan(SpeakersPanel.GetControlFromPosition(0, 0)!, 5);
                    return;
                }

                var row = 0;
                foreach (var speaker in _script.Speakers.OrderBy(s => s.Number))
                {
                    SpeakersPanel.RowStyles.Add(new RowStyle(SizeType.AutoSize));
                    SpeakersPanel.RowCount = row + 1;
                    var captured = speaker;

                    var label = new Label { Text = string.Format(VoiceOverStrings.SpeakerLabelFormat, speaker.Number + 1), AutoSize = true, Margin = new Padding(0, 6, 8, 0), Name = $"SpeakerLabel{speaker.Number}" };
                    var name = new TextBox { Text = speaker.Name, Dock = DockStyle.Fill, Margin = new Padding(0, 2, 6, 2), Name = $"SpeakerName{speaker.Number}", BackColor = _dark ? ThemeManager.DarkBackAlt : ThemeManager.LightBackAlt, ForeColor = _dark ? ThemeManager.DarkFore : ThemeManager.LightFore };
                    name.TextChanged += (_, _) =>
                    {
                        if (_fillingSpeakers)
                            return;
                        captured.Name = name.Text;
                        RefreshSpeakerChoices();
                        SaveScript();
                    };
                    _toolTip.SetToolTip(name, VoiceOverStrings.HintSpeakerName);

                    var voice = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Dock = DockStyle.Fill, Margin = new Padding(0, 2, 0, 2), Name = $"SpeakerVoice{speaker.Number}", BackColor = _dark ? ThemeManager.DarkBackAlt : ThemeManager.LightBackAlt, ForeColor = _dark ? ThemeManager.DarkFore : ThemeManager.LightFore };
                    voice.Items.Add(new Choice<string>("", VoiceOverStrings.VoiceAuto));
                    foreach (var v in _voices)
                        voice.Items.Add(new Choice<string>(v.Key, string.IsNullOrEmpty(v.Gender) ? v.Title : $"{v.Title}, {v.Gender}"));
                    Select(voice, speaker.Voice);
                    voice.SelectedIndexChanged += (_, _) =>
                    {
                        if (_fillingSpeakers)
                            return;
                        captured.Voice = Pick(voice, "");
                        SaveScript();
                        UpdateEnabled(); // the voice track and the project are named after the voices: the buttons are for the ones of this voice
                        ScheduleVoiceFit(); // another voice is another length
                    };
                    _toolTip.SetToolTip(voice, VoiceOverStrings.HintSpeakerVoice);

                    // Beside the voice: a button that says an example with it
                    var sample = new Button
                    {
                        Text = PlayGlyph,
                        Name = $"SpeakerSample{speaker.Number}",
                        Dock = DockStyle.Fill,
                        Margin = new Padding(4, 2, 0, 2),
                        Enabled = !IsRunning && _voices.Count > 0,
                        FlatStyle = _dark ? FlatStyle.Flat : FlatStyle.Standard,
                        BackColor = _dark ? ThemeManager.DarkBackAlt : SystemColors.Control,
                        ForeColor = _dark ? ThemeManager.DarkFore : SystemColors.ControlText,
                    };
                    if (_dark)
                        sample.FlatAppearance.BorderColor = ThemeManager.DarkBorder;
                    sample.Click += async (_, _) => await SampleAsync(captured.Number);
                    _toolTip.SetToolTip(sample, VoiceOverStrings.HintSpeakerSample);

                    SpeakersPanel.Controls.Add(label, 0, row);
                    SpeakersPanel.Controls.Add(name, 1, row);
                    SpeakersPanel.Controls.Add(voice, 2, row);
                    SpeakersPanel.Controls.Add(sample, 3, row);

                    // The button that takes the speaker away: for one that says nothing (a line that is said by them keeps them), and not the only one
                    var remove = new Button
                    {
                        Text = ((char)0x00D7).ToString(),
                        Name = $"SpeakerRemove{speaker.Number}",
                        Dock = DockStyle.Fill,
                        Margin = new Padding(4, 2, 0, 2),
                        Enabled = !IsRunning && _script.Speakers.Count > 1 && !_script.Lines.Any(l => l.Speaker == speaker.Number),
                        FlatStyle = _dark ? FlatStyle.Flat : FlatStyle.Standard,
                        BackColor = _dark ? ThemeManager.DarkBackAlt : SystemColors.Control,
                        ForeColor = _dark ? ThemeManager.DarkFore : SystemColors.ControlText,
                    };
                    if (_dark)
                        remove.FlatAppearance.BorderColor = ThemeManager.DarkBorder;
                    remove.Click += (_, _) => RemoveSpeaker(captured.Number);
                    _toolTip.SetToolTip(remove, VoiceOverStrings.HintRemoveSpeaker);
                    SpeakersPanel.Controls.Add(remove, 4, row);
                    row++;
                }
            }
            finally
            {
                SpeakersPanel.ResumeLayout();
                _fillingSpeakers = false;
            }
        }

        // ── The voices ──────────────────────────────────────────────────────

        private HttpClient CloudClient => _env.CloudHandler is { } handler ? CloudHttp.Create(handler) : CloudHttp.Shared;

        /// <summary>The two letter code of the language the voice speaks: the one that is picked, else the one of the video.</summary>
        internal string VoiceCode()
        {
            var picked = Pick(VoiceLanguageCombo, "");
            if (picked.Length > 0)
                return picked;
            if (_script is { Language.Length: > 0 })
                return _script.Language;
            var source = Pick(LanguageCombo, "auto");
            return source == "auto" ? string.Empty : source;
        }

        /// <summary>The language of the subtitles: the one the voice speaks (never empty: English when nothing is known).</summary>
        internal string SubtitleLanguage() => VoiceCode() is { Length: > 0 } code ? code : "en";

        /// <summary>Whether the voices of an engine are files that are downloaded the first time they are used (Piper and Kokoro).</summary>
        private static bool DownloadsItsVoices(string engineId) => engineId is PiperEngine.EngineId or KokoroEngine.EngineId;

        /// <summary>The engine of an id; null when it can not be had (no key for it).</summary>
        private IVoiceEngine? GetEngine(string id)
        {
            if (_env.NewEngine?.Invoke(id) is { } given)
                return given;

            return id switch
            {
                PiperEngine.EngineId => new PiperEngine(_env.ModelsFolder),
                KokoroEngine.EngineId => new KokoroEngine(_env.ModelsFolder),
                WindowsVoiceEngine.EngineId => new WindowsVoiceEngine(),
                "openai" => _env.Ai.Get(AiVendor.OpenAI) is { } account ? ServiceEngine(SpeechService.OpenAi, account.ApiKey) : null,
                "gemini" => _env.Ai.Get(AiVendor.Gemini) is { } account ? ServiceEngine(SpeechService.Gemini, account.ApiKey) : null,
                _ => null,
            };
        }

        private CloudSpeechEngine ServiceEngine(SpeechService service, string apiKey)
        {
            var engine = new CloudSpeechEngine(service, apiKey, ModelFor(service, CloudUse.Voice), CloudClient);
            if (_env.OpenLive is { } open)
                engine.Connect = open;
            return engine;
        }

        /// <summary>Another language for the voice: the translation into it that was made before is shown in To say (the ones into the other languages are kept aside), then what the voice and the files are for it.</summary>
        private async Task OnVoiceLanguageChangedAsync()
        {
            if (_loading)
                return;

            if (!IsRunning && _script is { Lines.Count: > 0 } script && script.UseSpokenLanguage(VoiceCode()))
            {
                RefreshTextColumns();
                SaveScript();
                var code = VoiceCode();
                var back = script.Lines.Count(l => !string.IsNullOrWhiteSpace(l.Spoken));
                if (back > 0)
                    SetStatus(string.Format(VoiceOverStrings.StatusSpokenBackFormat, SpeechLanguages.Describe(code), back));
                else
                    SetStatus(string.Equals(code, script.Language, StringComparison.OrdinalIgnoreCase) ? VoiceOverStrings.StatusSameLanguage : string.Format(VoiceOverStrings.StatusSpokenNoneFormat, SpeechLanguages.Describe(code)));
            }

            await OnVoiceSourceChangedAsync();
        }

        private async Task OnVoiceSourceChangedAsync()
        {
            if (_loading)
                return;

            await RefreshVoicesAsync();

            // Another language is another set of files (the voice, the subtitles, the video): what can be done with them is what the folder has for it
            if (!IsDisposed)
                UpdateEnabled();

            // ... and how long its voice is: one language is longer than another, and the strip shows by how much
            await RefreshVoiceFitAsync();
        }

        /// <summary>Lists the voices of the engine that is picked for the language of the voice, and gives each speaker's box the list.</summary>
        internal async Task RefreshVoicesAsync()
        {
            var id = Pick(EngineCombo, PiperEngine.EngineId);
            var code = VoiceCode();
            var engine = GetEngine(id);
            IReadOnlyList<VoiceInfo> voices = [];
            if (engine is not null && code.Length > 0)
            {
                try
                {
                    voices = await engine.VoicesAsync(code, _lifetime.Token);
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    voices = [];
                }
            }

            if (IsDisposed)
                return;

            _voices = voices;
            RebuildSpeakers();
            if (_script is not null && code.Length > 0 && !IsRunning)
            {
                if (engine is null)
                    SetStatus(string.Format(VoiceOverStrings.StatusNoKeyFormat, id == "openai" ? "OpenAI" : "Gemini"));
                else if (voices.Count == 0)
                    SetStatus(string.Format(VoiceOverStrings.StatusNoVoicesFormat, SpeechLanguages.Describe(code)));
            }
        }

        private async Task OpenAiServicesAsync()
        {
            if (IsRunning)
                return;

            var hadService = AiVendors.All.Any(_env.Ai.HasKey);
            var result = ShowAiServices is { } show ? show(_env.Ai) : ShowRealAiServices();
            if (result != DialogResult.OK || IsDisposed)
                return;

            // A person who had no service and gives a key for one has come to use it, so it is picked (as in the Scan manuscripts window)
            if (!hadService)
            {
                foreach (var vendor in AiVendors.All)
                {
                    if (!_env.Ai.HasKey(vendor))
                        continue;

                    _env.Ai.Engine = vendor;
                    SaveAiSettings();
                    break;
                }
            }

            FillAiCombo();
            await RefreshVoicesAsync();
        }

        private DialogResult ShowRealAiServices()
        {
            using var dialog = new AiServicesDialog(_env.Ai, _dark, CloudClient);
            return dialog.ShowDialog(this);
        }

        // ── Names and corrections ───────────────────────────────────────────

        private void AddPeople()
        {
            var names = _env.PeopleNames?.Invoke() ?? [];
            var have = NameEntries().SelectMany(g => g.Aliases.Prepend(g.Term)).ToHashSet(StringComparer.OrdinalIgnoreCase);
            var added = names.Where(n => !string.IsNullOrWhiteSpace(n) && have.Add(n.Trim())).Select(n => n.Trim()).ToList();
            if (added.Count == 0)
            {
                SetStatus(VoiceOverStrings.StatusNoPeople);
                return;
            }

            // New rows go above the empty row at the end of the table, where the person types a new name
            _fillingNames = true;
            try
            {
                foreach (var name in added)
                    NamesGrid.Rows.Add(name, string.Empty);
            }
            finally
            {
                _fillingNames = false;
            }

            try
            {
                // Shows the names that were added (the table is a few rows high)
                NamesGrid.FirstDisplayedScrollingRowIndex = Math.Max(0, NamesGrid.RowCount - 2);
            }
            catch (InvalidOperationException)
            {
                // the table is not shown yet (or all its rows fit): there is nothing to scroll
            }

            SetStatus(string.Format(VoiceOverStrings.StatusPeopleAddedFormat, added.Count));
            RecomputeProposals();
        }

        // A name or term of the table was typed: the corrections that the names propose are worked out again
        private void OnNamesChanged()
        {
            if (!_fillingNames)
                RecomputeProposals();
        }

        // The buttons at the end of a row of the names: the first makes the sure corrections of the row, the last takes the row away (the empty row at the end is where a new name is typed: it has nothing to do)
        private void OnNamesClicked(int row, int column)
        {
            if (_fillingNames || row < 0 || column < 0 || NamesGrid.Rows[row].IsNewRow || IsRunning)
                return;

            switch (NamesGrid.Columns[column].Name)
            {
                case "Apply":
                    ApplyNameCorrections(row);
                    break;
                case "Remove":
                    RemoveName(row);
                    break;
            }
        }

        private void RemoveName(int row)
        {
            _fillingNames = true;
            try
            {
                NamesGrid.Rows.RemoveAt(row);
            }
            finally
            {
                _fillingNames = false;
            }

            RecomputeProposals();
        }

        private static string ReasonText(CorrectionReason reason) => reason switch
        {
            CorrectionReason.Alias => VoiceOverStrings.ReasonAlias,
            CorrectionReason.Spelling => VoiceOverStrings.ReasonSpelling,
            _ => VoiceOverStrings.ReasonSimilar,
        };

        internal void RecomputeProposals()
        {
            _proposals = _script is null ? [] : CorrectionProposer.Propose(_script.Lines, NameEntries());
            CorrectionsList.Items.Clear();
            foreach (var correction in _proposals)
                CorrectionsList.Items.Add(string.Format(VoiceOverStrings.CorrectionFormat, correction.Line + 1, correction.Original, correction.Proposed, ReasonText(correction.Reason)), true);

            CorrectionsNote.Text = VoiceOverStrings.NoCorrections;
            CorrectionsNote.Visible = _script is { Lines.Count: > 0 } && _proposals.Count == 0;
            ShowSureCorrections();
            UpdateEnabled();
        }

        // The button of each row of the names shows how many sure corrections the row has (its aliases standing in the script: "✓ 3"); a row with none shows no button
        private void ShowSureCorrections()
        {
            foreach (DataGridViewRow row in NamesGrid.Rows)
            {
                if (row.IsNewRow)
                    continue;

                var entry = Glossary.Entry(row.Cells["Term"].Value as string, row.Cells["Aliases"].Value as string);
                var count = entry is null ? 0 : CorrectionProposer.ExactFor(_proposals, entry).Count;
                row.Cells["Apply"].Value = count > 0 ? ApplyGlyph + " " + count : string.Empty;
                row.Cells["Apply"].ToolTipText = count > 0 ? string.Format(VoiceOverStrings.ApplyNameFormat, count, entry!.Term) : string.Empty;
            }

            NamesGrid.InvalidateColumn(NamesGrid.Columns["Apply"]!.Index);
        }

        /// <summary>
        /// The button of a row of the names: writes the name in place of its aliases wherever they stand in the script (only what the person wrote as an alias of it: the words that merely sound alike, and
        /// the same name in another case, are left to the list of corrections, which the person looks through). It can be taken back with Undo.
        /// </summary>
        internal void ApplyNameCorrections(int row)
        {
            if (_script is null || IsRunning || row < 0 || row >= NamesGrid.Rows.Count || NamesGrid.Rows[row].IsNewRow)
                return;

            var cells = NamesGrid.Rows[row].Cells;
            if (Glossary.Entry(cells["Term"].Value as string, cells["Aliases"].Value as string) is not { } entry)
                return;

            MakeCorrections(CorrectionProposer.ExactFor(_proposals, entry));
        }

        /// <summary>Writes the ticked corrections into the text of the lines.</summary>
        internal void ApplyCorrections()
        {
            if (_script is null || IsRunning)
                return;

            MakeCorrections(_proposals.Where((_, i) => i < CorrectionsList.Items.Count && CorrectionsList.GetItemChecked(i)).ToList());
        }

        private void MakeCorrections(IReadOnlyList<Correction> accepted)
        {
            if (_script is null || accepted.Count == 0)
                return;

            var before = _script.Lines.Select(line => line.Text).ToArray();
            CorrectionProposer.Apply(_script.Lines, accepted);
            PushUndo(before);
            SaveScript();
            RefreshTextColumns();
            SetStatus(string.Format(VoiceOverStrings.StatusCorrectionsMadeFormat, accepted.Count));
            RecomputeProposals();
        }

        // ── FilmCraft ───────────────────────────────────────────────────────

        private string? FilmCraftProgram => _env.FindFilmCraft(_filmCraftPath);

        private void RefreshFilmCraft()
        {
            // After the link that says FilmCraft: where its program is (the whole path is the tip), or that it is not there
            var program = FilmCraftProgram;
            FilmCraftLabel.Text = program is null ? VoiceOverStrings.FilmCraftMissing : VoiceOverStrings.FilmCraftFound;
            FilmCraftLabel.ForeColor = program is null ? Color.FromArgb(220, 120, 60) : SystemColors.GrayText;
            _toolTip.SetToolTip(FilmCraftLabel, program is null ? VoiceOverStrings.HintFilmCraftLink : string.Format(VoiceOverStrings.FilmCraftFoundFormat, program));
        }

        /// <summary>
        /// Opens the project that was saved (<see cref="VoiceOverWork.ProjectPath"/>) in FilmCraft: Windows does not know the projects, so the program with the window (<c>filmcraft.exe</c>, beside the command line program)
        /// is started with the file as its argument. Returns whether FilmCraft was started.
        /// </summary>
        internal bool OpenProject()
        {
            if (IsRunning || EnsureWork() is not { } work)
                return false;

            if (!File.Exists(work.ProjectPath))
            {
                SetStatus(VoiceOverStrings.StatusNoProject);
                return false;
            }

            if (FilmCraftProgram is not { } program)
            {
                SetStatus(VoiceOverStrings.StatusFilmCraftMissing, failure: true);
                return false;
            }

            if (_env.FindFilmCraftApp(program) is not { } app)
            {
                SetStatus(string.Format(VoiceOverStrings.StatusNoFilmCraftAppFormat, FilmCraftLocator.AppFileName, Path.GetFileName(program)), failure: true);
                return false;
            }

            try
            {
                if (StartProgram is { } start)
                {
                    start(app, [work.ProjectPath]);
                }
                else
                {
                    var info = new ProcessStartInfo(app) { UseShellExecute = false, WorkingDirectory = Path.GetDirectoryName(app) ?? string.Empty };
                    info.ArgumentList.Add(work.ProjectPath);
                    using var process = Process.Start(info);
                }
            }
            catch (Exception ex) when (ex is Win32Exception or IOException or InvalidOperationException)
            {
                SetStatus(string.Format(VoiceOverStrings.FailOtherFormat, ex.Message), failure: true);
                return false;
            }

            SetStatus(string.Format(VoiceOverStrings.StatusProjectOpeningFormat, work.ProjectPath));
            return true;
        }

        private void FindFilmCraft()
        {
            if (IsRunning)
                return;

            var filter = $"{VoiceOverStrings.FilterPrograms}|{FilmCraftLocator.FileName}|{VoiceOverStrings.FilterAllFiles}|*.*";
            string? picked;
            if (AskProgramPath is { } prompt)
            {
                picked = prompt(VoiceOverStrings.PickFilmCraftTitle, filter, string.Empty);
            }
            else
            {
                using var dialog = new OpenFileDialog { Title = VoiceOverStrings.PickFilmCraftTitle, Filter = filter, CheckFileExists = true };
                picked = dialog.ShowDialog(this) == DialogResult.OK ? dialog.FileName : null;
            }

            if (picked is null)
                return;

            _filmCraftPath = picked;
            RefreshFilmCraft();
            SaveSettings();
            UpdateEnabled();
        }

        // ── The subtitles ───────────────────────────────────────────────────

        /// <summary>
        /// Saves a copy of the subtitles that were made (the file of the work folder, timed by the voice) where the person says, named after the video with the language in it (<c>Birthday.ua.srt</c>), so that a
        /// player or YouTube is given them as they are. Returns whether they were saved.
        /// </summary>
        internal bool ExportSubtitles()
        {
            if (IsRunning || EnsureWork() is not { } work)
                return false;

            if (!File.Exists(work.SubtitlesPath))
            {
                SetStatus(VoiceOverStrings.StatusNoSubtitles);
                return false;
            }

            var folder = Path.GetDirectoryName(Path.GetFullPath(work.Video)) ?? string.Empty;
            var name = work.SubtitlesFileName(SubtitleLanguage());
            var filter = $"{VoiceOverStrings.FilterSubtitles}|*.srt|{VoiceOverStrings.FilterAllFiles}|*.*";
            string? target;
            if (AskSubtitlesPath is { } prompt)
            {
                target = prompt(VoiceOverStrings.ExportSubtitlesTitle, filter, folder, name);
            }
            else
            {
                using var dialog = new SaveFileDialog { Title = VoiceOverStrings.ExportSubtitlesTitle, Filter = filter, InitialDirectory = Directory.Exists(folder) ? folder : string.Empty, FileName = name, DefaultExt = "srt", OverwritePrompt = true };
                target = dialog.ShowDialog(this) == DialogResult.OK ? dialog.FileName : null;
            }

            if (target is null)
                return false;

            try
            {
                work.ExportSubtitles(target);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or VoiceOverException)
            {
                SetStatus(string.Format(VoiceOverStrings.FailOtherFormat, ex.Message), failure: true);
                return false;
            }

            SetStatus(string.Format(VoiceOverStrings.StatusSubtitlesExportedFormat, target));
            return true;
        }

        // ── The audio for YouTube ───────────────────────────────────────────

        /// <summary>
        /// Saves the sound of the finished video (the new voice with the original under it as it was set) as an audio file where the person says (MP3 or WAV as the setting says, or FLAC; named after the video with the language
        /// of the voice, <c>Birthday.en.mp3</c>): YouTube Studio takes it as the audio of another language of the video. Returns whether it was saved.
        /// </summary>
        internal async Task<bool> SaveAudioAsync()
        {
            if (IsRunning || EnsureWork() is not { } work)
                return false;

            if (!File.Exists(work.OutputPath))
            {
                SetStatus(VoiceOverStrings.StatusNoVideoYet);
                return false;
            }

            var folder = Path.GetDirectoryName(Path.GetFullPath(work.Video)) ?? string.Empty;
            // The kind of file that the settings say is offered first (and its ending is the one that is added to a name typed without one)
            var format = Pick(AudioFormatCombo, AudioFileFormat.Mp3);
            var name = work.AudioFileName(SubtitleLanguage(), format);
            var filter = format == AudioFileFormat.Wav
                ? "WAV (*.wav)|*.wav|MP3 (*.mp3)|*.mp3|FLAC (*.flac)|*.flac"
                : "MP3 (*.mp3)|*.mp3|WAV (*.wav)|*.wav|FLAC (*.flac)|*.flac";
            string? target;
            if (AskAudioSavePath is { } prompt)
            {
                target = prompt(VoiceOverStrings.SaveAudioTitle, filter, folder, name);
            }
            else
            {
                using var dialog = new SaveFileDialog { Title = VoiceOverStrings.SaveAudioTitle, Filter = filter, InitialDirectory = Directory.Exists(folder) ? folder : string.Empty, FileName = name, DefaultExt = AudioExporter.Extension(format).TrimStart('.'), AddExtension = true, OverwritePrompt = true };
                target = dialog.ShowDialog(this) == DialogResult.OK ? dialog.FileName : null;
            }

            if (target is null)
                return false;

            return await RunAsync(async token =>
            {
                SetStatus(VoiceOverStrings.StatusSavingAudio);
                await work.ExportAudioAsync(target, token);
                SetStatus(string.Format(VoiceOverStrings.StatusAudioSavedFormat, target));
            });
        }

        // ── The steps ───────────────────────────────────────────────────────

        /// <summary>Stops the step that is running (the models and ffmpeg and FilmCraft are stopped with it).</summary>
        internal void Stop()
        {
            if (_running is { } running)
            {
                SetStatus(VoiceOverStrings.StatusStopped);
                running.Cancel();
            }
        }

        private string Describe(VoiceOverException ex) => ex.Reason switch
        {
            VoiceOverFailure.NoFfmpeg => VoiceOverStrings.FailNoFfmpeg,
            VoiceOverFailure.NoSound => VoiceOverStrings.FailNoSound,
            VoiceOverFailure.SoundFailed => string.Format(VoiceOverStrings.FailSoundFormat, ex.Message),
            VoiceOverFailure.ModelMissing => string.Format(VoiceOverStrings.FailModelFormat, ex.Message),
            VoiceOverFailure.AnalysisFailed => string.Format(VoiceOverStrings.FailAnalysisFormat, ex.Message),
            VoiceOverFailure.TranslationFailed => string.Format(VoiceOverStrings.FailTranslationFormat, ex.Message),
            VoiceOverFailure.VoiceFailed => string.Format(VoiceOverStrings.FailVoiceFormat, ex.Message),
            VoiceOverFailure.FilmCraftMissing => string.Format(VoiceOverStrings.FailFilmCraftMissingFormat, ex.Message),
            VoiceOverFailure.FilmCraftFailed or VoiceOverFailure.VideoNotSupported => string.Format(VoiceOverStrings.FailFilmCraftFormat, ex.Message),
            _ => string.Format(VoiceOverStrings.FailOtherFormat, ex.Message),
        };

        /// <summary>Does a step (or all of them) with the window locked, the progress shown and every way it can end told in the status line. Returns whether it was done.</summary>
        internal async Task<bool> RunAsync(Func<CancellationToken, Task> step)
        {
            if (IsRunning || IsDisposed)
                return false;

            _running = CancellationTokenSource.CreateLinkedTokenSource(_lifetime.Token);
            var token = _running.Token;
            ShowProgress(true);
            UpdateEnabled();
            SaveSettings();
            try
            {
                await step(token);
                return true;
            }
            catch (OperationCanceledException)
            {
                if (!IsDisposed)
                    SetStatus(VoiceOverStrings.StatusStopped);
                return false;
            }
            catch (StepStop stop)
            {
                if (!IsDisposed)
                    SetStatus(stop.Message, failure: true);
                return false;
            }
            catch (VoiceOverException ex)
            {
                if (!IsDisposed)
                    SetStatus(Describe(ex), failure: true);
                return false;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException or NotSupportedException or System.ComponentModel.Win32Exception)
            {
                if (!IsDisposed)
                    SetStatus(string.Format(VoiceOverStrings.FailOtherFormat, ex.Message), failure: true);
                return false;
            }
            finally
            {
                _running?.Dispose();
                _running = null;
                if (!IsDisposed)
                {
                    ShowProgress(false);
                    UpdateEnabled();
                }
            }
        }

        private VoiceOverWork RequireWork() => EnsureWork() ?? throw new StepStop(VoiceOverStrings.StatusPickVideo);

        private Script RequireScript()
        {
            var script = _script is { Lines.Count: > 0 } found ? found : throw new StepStop(VoiceOverStrings.StatusNoScript);
            EnsureScriptLanguage(script); // a script that was written has none until its words are looked at
            return script;
        }

        private IProgress<double> Fraction(string statusFormat) => new Progress<double>(fraction =>
        {
            if (IsDisposed)
                return;
            SetFraction(fraction);
            SetStatus(string.Format(statusFormat, (int)Math.Round(fraction * 100)));
        });

        /// <summary>The steps as the buttons do them; each returns whether it was done.</summary>
        internal Task<bool> ListenAsync() => RunAsync(ListenCoreAsync);

        /// <summary>The Translate all button: every line.</summary>
        internal Task<bool> TranslateAsync() => RunAsync(token => TranslateCoreAsync(token));

        /// <summary>The Translate button: the line that is picked, by itself.</summary>
        internal Task<bool> TranslatePickedAsync() => RunAsync(token => TranslateCoreAsync(token, PickedLine));

        internal Task<bool> VoiceAsync() => RunAsync(VoiceCoreAsync);

        internal Task<bool> MakeVideoAsync() => RunAsync(MakeVideoCoreAsync);

        internal Task<bool> SaveProjectAsync() => RunAsync(SaveProjectCoreAsync);

        internal Task<bool> DoAllAsync() => RunAsync(DoAllCoreAsync);

        /// <summary>Steps 1 to 4: the sound, the words, the speakers and the script.</summary>
        private async Task ListenCoreAsync(CancellationToken token)
        {
            var work = RequireWork();
            var settings = ReadSettings();

            // A sound track that holds only silence is not given to the models (they write words for silence): it is the same as a video with no sound, and says so before a model is asked for
            if (_videoSilent && work.AlternativeAudio is null)
            {
                if (_script is null)
                    ShowScript(ScriptEditor.NewByHand(LanguageHint()));
                throw new StepStop(VoiceOverStrings.StatusNoSoundWrite);
            }

            // Heard by OpenAI or Gemini: the key is needed, and the Whisper model is not (it is not asked for, nor downloaded)
            var cloud = settings.HearWith != HearingService.Local;
            var vendor = settings.HearWith == HearingService.Gemini ? AiVendor.Gemini : AiVendor.OpenAI;
            var vendorName = vendor == AiVendor.Gemini ? "Gemini" : "OpenAI";
            var account = cloud ? _env.Ai.Get(vendor) ?? throw new StepStop(string.Format(VoiceOverStrings.StatusNoKeyFormat, vendorName)) : null;
            var speechModel = !cloud && _env.EnsureSpeechModel is { } ensureSpeech ? await ensureSpeech() : null;
            var speakerModels = _env.EnsureSpeakerModels is { } ensureSpeakers ? await ensureSpeakers() : null;
            if ((!cloud && _env.EnsureSpeechModel is not null && speechModel is null) || (_env.EnsureSpeakerModels is not null && speakerModels is null))
                throw new StepStop(VoiceOverStrings.StatusModelDeclined);
            token.ThrowIfCancellationRequested();

            SetStatus(VoiceOverStrings.StatusSound);
            try
            {
                await work.ExtractSoundAsync(settings.NormalizeSound, token);
            }
            catch (VoiceOverException ex) when (ex.Reason == VoiceOverFailure.NoSound)
            {
                // There is nothing to hear: the person writes the lines (or takes them from subtitles). The script they start is there to write in, and one they have is left as it is
                if (_script is null)
                    ShowScript(ScriptEditor.NewByHand(LanguageHint()));
                throw new StepStop(VoiceOverStrings.StatusNoSoundWrite);
            }

            var glossary = Glossary.Parse(settings.Glossary);
            Transcript transcript;
            if (cloud)
                SetStatus(string.Format(VoiceOverStrings.StatusHearingCloudFormat, vendorName));
            using (var recognizer = cloud ? CloudRecognizer(vendor, account!.ApiKey, BusyProgress()) : await Task.Run(() => _env.NewRecognizer(speechModel ?? string.Empty), token))
                transcript = await work.TranscribeAsync(recognizer, settings.SourceLanguage, glossary, _env.Threads, Fraction(VoiceOverStrings.StatusHearingFormat), token);

            IReadOnlyList<SpeakerTurn> turns;
            using (var diarizer = await Task.Run(() => _env.NewDiarizer(speakerModels?.Segmentation ?? string.Empty, speakerModels?.Embedding ?? string.Empty), token))
                turns = await work.FindSpeakersAsync(diarizer, new DiarizerOptions { Speakers = settings.Speakers }, Fraction(VoiceOverStrings.StatusSpeakersFormat), token);

            SetStatus(VoiceOverStrings.StatusScript);
            ShowScript(work.BuildScript(transcript, turns));
            await RefreshVoicesAsync();
            SetStatus(string.Format(VoiceOverStrings.StatusHeardFormat, _script!.Lines.Count, _script.Speakers.Count, SpeechLanguages.Describe(_script.Language)));
        }

        // The transcription of OpenAI or of Gemini with the key of the person; the language it says it heard ("ukrainian") is given as the code of this program ("uk")
        private IWordRecognizer CloudRecognizer(AiVendor vendor, string apiKey, IProgress<TimeSpan> busy)
        {
            string? CodeOf(string name) => SpeechLanguages.All.FirstOrDefault(l => l.Name.Equals(name, StringComparison.OrdinalIgnoreCase))?.Code;
            CloudWordRecognizer recognizer = vendor == AiVendor.Gemini
                ? new GeminiWordRecognizer(apiKey, CloudClient, _env.Ffmpeg, CodeOf, ModelFor(SpeechService.Gemini, CloudUse.Hearing))
                : new OpenAiWordRecognizer(apiKey, CloudClient, _env.Ffmpeg, CodeOf, ModelFor(SpeechService.OpenAi, CloudUse.Hearing));
            recognizer.Waiting = busy; // a service that says "too many requests" is waited for, and the window says so
            return recognizer;
        }

        /// <summary>Step 5: the lines in the language the voice speaks (all of them, or only the line at <paramref name="onlyLine"/>).</summary>
        private async Task TranslateCoreAsync(CancellationToken token, int? onlyLine = null)
        {
            var script = RequireScript();
            var work = RequireWork();
            var code = VoiceCode();
            if (code.Length == 0 || string.Equals(code, script.Language, StringComparison.OrdinalIgnoreCase))
                throw new StepStop(VoiceOverStrings.StatusSameLanguage);
            if (onlyLine is { } picked && (picked < 0 || picked >= script.Lines.Count))
                throw new StepStop(VoiceOverStrings.StatusTranslatePickLine);
            if (onlyLine is { } row && string.IsNullOrWhiteSpace(script.SourceOf(script.Lines[row])))
                throw new StepStop(VoiceOverStrings.StatusTranslateNoText);
            if (onlyLine is null && !script.Lines.Any(l => !string.IsNullOrWhiteSpace(script.SourceOf(l))) && script.Lines.Count > 0)
                throw new StepStop(VoiceOverStrings.StatusTranslateNoSource); // Said and Recorded are both empty or turned off

            var chat = _env.Chat ?? ChatOfPickedService() ?? throw new StepStop(VoiceOverStrings.StatusNoService);
            var from = SpeechLanguages.Find(script.Language)?.Name ?? script.Language;
            var to = SpeechLanguages.Find(code)?.Name ?? code;
            var glossary = NameEntries();
            var fromRecorded = string.IsNullOrWhiteSpace(script.RecordedLanguage) ? null : SpeechLanguages.Find(script.RecordedLanguage)?.Name ?? script.RecordedLanguage;
            var declined = await work.TranslateAsync(script, new Translator(chat), from, to, code, glossary, Fraction(VoiceOverStrings.StatusTranslatingFormat), token, onlyLine is { } only ? [only] : null, fromRecorded);
            RefreshTextColumns();
            if (onlyLine is { } line)
            {
                // One line: it is told by its number, and the other lines (and what Do everything decides) are not touched
                SetStatus(
                    declined.Count == 0 ? string.Format(VoiceOverStrings.StatusTranslatedLineFormat, line + 1, SpeechLanguages.Describe(code)) : string.Format(VoiceOverStrings.StatusTranslateLineDeclinedFormat, line + 1),
                    failure: declined.Count > 0);
                return;
            }

            var translated = script.Lines.Count(l => !string.IsNullOrWhiteSpace(l.Spoken));
            if (declined.Count == 0)
            {
                _translationDeclined = null;
                SetStatus(string.Format(VoiceOverStrings.StatusTranslatedFormat, translated, SpeechLanguages.Describe(code)));
                return;
            }

            // The service declined some lines (its safety rules decline harmless words now and then): they have no translation, and the person is told which, and what to do
            var numbers = string.Join(", ", declined.Take(10).Select(row => row + 1)) + (declined.Count > 10 ? ", ..." : string.Empty);
            _translationDeclined = string.Format(VoiceOverStrings.StatusTranslatedDeclinedFormat, translated, SpeechLanguages.Describe(code), declined.Count, numbers);
            SetStatus(_translationDeclined, failure: true);
        }

        // What Translate said when the service declined some lines; null when it declined none (Do everything stops there: lines with no translation would be said in the old language)
        private string? _translationDeclined;

        /// <summary>The chat of the service that is picked; a service that declines to answer (its safety rules) is a <see cref="ServiceDeclinedException"/>, so that the translator can ask for smaller pieces.</summary>
        private Func<string, string, CancellationToken, Task<string>>? ChatOfPickedService()
        {
            if (_env.Ai.Active is not { } account)
                return null;

            var chat = new CloudChat(account.Vendor, account.ApiKey, account.Model, CloudClient) { Waiting = BusyProgress() }; // "too many requests" is waited for, and the window says so
            return async (system, user, token) =>
            {
                try
                {
                    return await chat.CompleteAsync(system, [new ChatTurn(false, user)], token);
                }
                catch (AiServiceException ex) when (ex.Declined)
                {
                    throw new ServiceDeclinedException(ex.Message, ex);
                }
            };
        }

        /// <summary>Steps 6 and 7: the voice says every line and the voice track and the subtitles are put together.</summary>
        private async Task VoiceCoreAsync(CancellationToken token)
        {
            var script = RequireScript();
            var work = RequireWork();
            var settings = ReadSettings();
            var id = settings.Engine;
            var code = VoiceCode();
            var engine = GetEngine(id) ?? throw new StepStop(string.Format(VoiceOverStrings.StatusNoKeyFormat, id == "openai" ? "OpenAI" : "Gemini"));
            await RefreshVoicesAsync();
            if (_voices.Count == 0)
                throw new StepStop(string.Format(VoiceOverStrings.StatusNoVoicesFormat, SpeechLanguages.Describe(code)));

            var chosen = VoiceOverWork.ChooseVoices(script, _voices);
            work.VoiceLabel = VoiceOverWork.LabelOf(script, chosen); // the voices were listed again just now: the track is named after the ones that say the lines
            if (DownloadsItsVoices(id) && _env.EnsureVoices is { } ensure && !await ensure([.. chosen.Values.DistinctBy(v => v.Key)]))
                throw new StepStop(VoiceOverStrings.StatusModelDeclined);
            token.ThrowIfCancellationRequested();

            var count = script.Lines.Count;
            var progress = new Progress<double>(fraction =>
            {
                if (IsDisposed)
                    return;
                SetFraction(fraction);
                SetStatus(string.Format(VoiceOverStrings.StatusVoicingFormat, Math.Min(count, (int)(fraction * count) + 1), count));
            });
            work.StoreAs = settings.AudioFormat; // the replicas and the voice track are kept as the audio file setting says
            if (engine is CloudSpeechEngine cloud)
                cloud.Waiting = BusyProgress(); // a service that says "too many requests" is waited for, and the window says so
            var phrases = await work.SpeakAsync(script, engine, chosen, settings.Speed, progress, token, settings.JoinLines);

            SetStatus(VoiceOverStrings.StatusTrack);
            var seconds = Math.Max(_videoSeconds, File.Exists(work.AudioPath) ? WavFile.Read(work.AudioPath).Seconds : 0);
            var placed = await work.BuildTrackAsync(script, phrases, seconds, new VoiceTrackOptions(), null, token);
            await MeasureVoiceAsync(); // the lines whose voice does not fit their time are marked
            // A track that another program had open (a player) could not be written over: it has a name of its own, and the person is told which
            SetStatus(Path.GetFileName(work.VoicePath) is var trackName && !string.Equals(trackName, Path.GetFileName(work.CanonicalVoicePath), StringComparison.OrdinalIgnoreCase)
                ? string.Format(VoiceOverStrings.StatusVoicedOtherNameFormat, placed.Count, trackName)
                : string.Format(VoiceOverStrings.StatusVoicedFormat, placed.Count));
        }

        /// <summary>Step 8: the finished video, by FilmCraft.</summary>
        private async Task MakeVideoCoreAsync(CancellationToken token)
        {
            var work = RequireWork();
            if (!File.Exists(work.VoicePath))
                throw new StepStop(VoiceOverStrings.StatusNoVoiceTrack);

            var program = FilmCraftProgram ?? throw new StepStop(VoiceOverStrings.StatusFilmCraftMissing);
            var maker = _env.NewFilmCraft?.Invoke(program) ?? FilmCraftMaker.For(program);
            var settings = ReadSettings();
            var note = new Progress<string>(_ =>
            {
                if (!IsDisposed)
                    SetStatus(VoiceOverStrings.StatusConverting);
            });
            ShowProgress(true);
            var progress = new Progress<double>(fraction =>
            {
                if (IsDisposed)
                    return;
                SetFraction(fraction);
                SetStatus(string.Format(VoiceOverStrings.StatusMakingVideoFormat, (int)Math.Round(fraction * 100)));
            });
            // FilmCraft writes H.264; the picture is made H.265 after it (that has a percentage of its own)
            var recoding = new Progress<double>(fraction =>
            {
                if (IsDisposed)
                    return;
                SetFraction(fraction);
                SetStatus(string.Format(VoiceOverStrings.StatusRecodingFormat, (int)Math.Round(fraction * 100)));
            });
            SetStatus(string.Format(VoiceOverStrings.StatusMakingVideoFormat, 0));
            await work.MakeVideoAsync(maker, settings, SubtitleLanguage(), withSubtitles: true, progress, note, token, _script is { Language.Length: > 0 } ? _script.Language : null, recoding);
            SavedPath = work.OutputPath;
            SetStatus(string.Format(VoiceOverStrings.StatusDoneFormat, work.OutputPath) + RecordingsLaidNote(work, settings));
        }

        /// <summary>The other way to end: the project that the video is made from is saved as a FilmCraft project file (in the folder of the work), to be opened and worked on in FilmCraft.</summary>
        private async Task SaveProjectCoreAsync(CancellationToken token)
        {
            var work = RequireWork();
            if (!File.Exists(work.VoicePath))
                throw new StepStop(VoiceOverStrings.StatusNoVoiceTrack);

            var program = FilmCraftProgram ?? throw new StepStop(VoiceOverStrings.StatusFilmCraftMissing);
            var maker = _env.NewFilmCraft?.Invoke(program) ?? FilmCraftMaker.For(program);
            SetStatus(VoiceOverStrings.StatusSavingProject);
            var settings = ReadSettings();
            await work.SaveProjectAsync(maker, settings, SubtitleLanguage(), withSubtitles: true, token);
            SetStatus(string.Format(VoiceOverStrings.StatusProjectSavedFormat, work.ProjectPath) + RecordingsLaidNote(work, settings));
        }

        // What is added to the end of the status of the video or the project: how many recordings were laid on its timeline (nothing when none)
        private static string RecordingsLaidNote(VoiceOverWork work, VoiceOverSettings settings) =>
            work.RecordingsToLay(settings) is { Count: > 0 } laid ? " " + string.Format(VoiceOverStrings.StatusRecordingsLaidFormat, laid.Count) : string.Empty;

        /// <summary>All the steps that are not done yet, one after the other; the first that does not go stops the rest.</summary>
        private async Task DoAllCoreAsync(CancellationToken token)
        {
            var work = RequireWork();
            if (_script is not { Lines.Count: > 0 })
                await ListenCoreAsync(token);
            if (_script is not { Lines.Count: > 0 })
                throw new StepStop(VoiceOverStrings.StatusNoScript);

            var code = VoiceCode();
            if (code.Length > 0 && !string.Equals(code, _script.Language, StringComparison.OrdinalIgnoreCase) && _script.Lines.All(l => string.IsNullOrWhiteSpace(l.Spoken)))
            {
                await TranslateCoreAsync(token);
                if (_translationDeclined is { } declined)
                    throw new StepStop(declined); // the lines that were declined would be said in the language of the video: the person decides first
            }

            await VoiceCoreAsync(token);
            await MakeVideoCoreAsync(token);
        }
    }
}
