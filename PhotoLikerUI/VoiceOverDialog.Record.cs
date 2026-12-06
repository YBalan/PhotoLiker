using System.Drawing.Drawing2D;
using PhotoLiker.Manuscripts.Cloud;
using PhotoLiker.Video;
using PhotoLiker.VoiceOver;

namespace PhotoLikerUI
{
    /// <summary>
    /// Records a voice while the video plays in the small player of the window (the person tells what is in the picture, or says the new words themselves): Record plays the video and records the microphone together,
    /// Pause stops both, Stop finishes the recording. Every piece between Record (or Continue) and Pause (or Stop) is kept as a file of its own in the recordings folder of the work, named by the places of the video it
    /// begins and ends at (see <see cref="RecordingFiles"/> and <see cref="VoiceRecording"/>), so a pause that is followed by a jump to another place still has every word under the picture it was said for. The
    /// recording is not the Audio of the video: Hear recordings turns the pieces into words (speech recognition, like Hear it) and writes them in the column My voice of the lines, and FilmCraft can lay them on the
    /// timeline. While a voice is recorded the window is locked like it is while a step runs, and the player takes no clicks (a video moved by hand would no longer be the one that is recorded for); while it is
    /// paused the video can be moved.
    /// </summary>
    internal sealed partial class VoiceOverDialog
    {
        /// <summary>Where a recording is: not begun, the video and the microphone are starting, recording, paused, or being made an MP3.</summary>
        internal enum RecordState
        {
            Idle,
            Starting,
            Recording,
            Paused,
            Saving,
        }

        /// <summary>The peak (0 to 1) below which a recording is only the noise of the room, or a microphone that is off: -50 dB.</summary>
        internal const double SilentPeak = 0.003;

        /// <summary>The peak below which a voice is very quiet: -30 dB (a voice that is spoken at a normal distance peaks at -20 dB or more).</summary>
        internal const double QuietPeak = 0.03;

        internal readonly ComboBox MicrophoneCombo = new();
        internal readonly Button RecordButton = new();
        internal readonly Button RecordPauseButton = new();
        internal readonly Button RecordStopButton = new();
        internal readonly Button RecordPlayButton = new();
        internal readonly Button PlayRecordingsButton = new(); // plays the pieces that were recorded, one after the other (in the Record row)
        internal readonly Button OpenRecordingsButton = new(); // shows the folder of those pieces in Explorer (a picture and no words, right after Play recordings)
        internal readonly Button HearRecordingsButton = new(); // turns the pieces into words (it is in the first step, beside Hear Audio)
        internal readonly Label RecordTimeLabel = new();
        internal readonly LevelMeter RecordLevel = new();
        internal readonly SeekBar VideoVolumeBar = new() { Width = 96, Maximum = 100 };
        internal readonly Label VideoVolumeLabel = new();

        private readonly System.Windows.Forms.Timer _recordTimer = new() { Interval = 100 };
        private RecordState _recordState;
        private VoiceRecording? _take;
        private IMicrophone? _microphone;
        private IVideoPreview? _watched; // the player whose end is listened for
        private string _microphoneId = ""; // what the person picked ("" for the one Windows uses); kept when that microphone is not plugged in just now
        private bool _microphonesFound;
        private bool _fillingMicrophones;
        private bool _closeAfterRecording;
        private int _videoVolume = 80; // how loud the video's own sound is in the small player (percent); kept in the settings
        private IAudioPlayback? _playback; // the recorded voice that is being listened to
        private IReadOnlyList<RecordedPart>? _pieces; // the recordings that are played one after the other (null when they are not)
        private int _pieceIndex;
        private bool _openingPlayback;
        private Bitmap? _playPicture; // the two pictures of the Play button (made with the window, in the colour of its text)
        private Bitmap? _stopListenPicture;

        internal RecordState Recording => _recordState;

        /// <summary>The recording that is being made (null when none); a test reads what it has.</summary>
        internal VoiceRecording? Take => _take;

        private FlowLayoutPanel BuildRecordBar()
        {
            MicrophoneCombo.DropDownStyle = ComboBoxStyle.DropDownList;
            MicrophoneCombo.Width = 260;
            MicrophoneCombo.DropDownWidth = 520;
            MicrophoneCombo.Margin = new Padding(0, 2, 10, 2);
            _toolTip.SetToolTip(MicrophoneCombo, VoiceOverStrings.HintMicrophone);

            MakeButton(RecordButton, VoiceOverStrings.RecordStart, 104);
            MakeButton(RecordPauseButton, VoiceOverStrings.RecordPause, 88);
            MakeButton(RecordStopButton, VoiceOverStrings.RecordStop, 80);
            foreach (var (button, picture) in new[] { (RecordButton, RecordPicture()), (RecordPauseButton, PausePicture(_dark)), (RecordStopButton, StopPicture(_dark)) })
            {
                button.Image = picture;
                button.ImageAlign = ContentAlignment.MiddleLeft;
                button.TextImageRelation = TextImageRelation.ImageBeforeText;
                _iconButtons.Add(button);
            }

            _toolTip.SetToolTip(RecordButton, VoiceOverStrings.HintRecordStart);
            _toolTip.SetToolTip(RecordPauseButton, VoiceOverStrings.HintRecordPause);
            _toolTip.SetToolTip(RecordStopButton, VoiceOverStrings.HintRecordStop);

            // Listening to what was recorded (the Audio of the video): the sound alone
            MakeButton(RecordPlayButton, VoiceOverStrings.RecordPlay, 92);
            RecordPlayButton.Margin = new Padding(16, 1, 6, 1); // a gap before it: it is another thing than the three of the recording (and it reads Stop while it plays, as the Stop of the recording does)
            RecordPlayButton.ImageAlign = ContentAlignment.MiddleLeft;
            RecordPlayButton.TextImageRelation = TextImageRelation.ImageBeforeText;
            _playPicture = PlayPicture(_dark);
            _stopListenPicture = StopPicture(_dark);

            // The pieces of voice that were recorded (the files of the recordings folder) are played one after the other, the picture going to the place of each
            MakeButton(PlayRecordingsButton, VoiceOverStrings.RecordPlayPieces, 136);
            PlayRecordingsButton.Margin = new Padding(0, 1, 6, 1);
            PlayRecordingsButton.ImageAlign = ContentAlignment.MiddleLeft;
            PlayRecordingsButton.TextImageRelation = TextImageRelation.ImageBeforeText;

            // The folder of the pieces, to see them, copy them or take one away: a picture only, so that the row stays as it was
            MakeIconButton(OpenRecordingsButton, AppIcons.RecordingsFolder, VoiceOverStrings.OpenRecordings, VoiceOverStrings.HintOpenRecordings);
            OpenRecordingsButton.Name = "openRecordingsButton";

            // The same pieces are turned into words by the first step's second button (Hear recordings): they go on the lines in the column Recorded
            MakeButton(HearRecordingsButton, VoiceOverStrings.RecordHear, 120);
            _toolTip.SetToolTip(HearRecordingsButton, VoiceOverStrings.HintRecordHear);
            ShowListeningState();

            RecordTimeLabel.AutoSize = false;
            RecordTimeLabel.Size = new Size(64, 24);
            RecordTimeLabel.TextAlign = ContentAlignment.MiddleCenter;
            RecordTimeLabel.Text = "0:00";
            RecordTimeLabel.Margin = new Padding(6, 1, 4, 1);
            RecordLevel.Margin = new Padding(4, 8, 0, 4);

            // How loud the video's own sound is in the small player, apart from the recording (a video heard loud is heard by the microphone too)
            var volumeCaption = new Label { Text = VoiceOverStrings.LabelVideoVolume, AutoSize = true, Margin = new Padding(14, 6, 4, 0) };
            VideoVolumeBar.Margin = new Padding(0, 3, 0, 0);
            VideoVolumeBar.Value = _videoVolume;
            VideoVolumeBar.HoverText = at => string.Format(VoiceOverStrings.VideoVolumeFormat, at);
            VideoVolumeLabel.AutoSize = false;
            VideoVolumeLabel.Size = new Size(48, 24);
            VideoVolumeLabel.TextAlign = ContentAlignment.MiddleLeft;
            VideoVolumeLabel.Text = string.Format(VoiceOverStrings.VideoVolumeFormat, _videoVolume);
            VideoVolumeLabel.Margin = new Padding(2, 1, 0, 1);
            foreach (Control control in new Control[] { volumeCaption, VideoVolumeBar, VideoVolumeLabel })
                _toolTip.SetToolTip(control, VoiceOverStrings.HintVideoVolume);

            var bar = new FlowLayoutPanel { AutoSize = true, WrapContents = false, FlowDirection = FlowDirection.LeftToRight, Margin = new Padding(0), Dock = DockStyle.Fill };
            bar.Controls.AddRange([MicrophoneCombo, RecordButton, RecordPauseButton, RecordStopButton, RecordPlayButton, PlayRecordingsButton, OpenRecordingsButton, RecordTimeLabel, RecordLevel, volumeCaption, VideoVolumeBar, VideoVolumeLabel]);
            return bar;
        }

        private void WireRecordEvents()
        {
            RecordButton.Click += async (_, _) => await RecordAsync();
            RecordPauseButton.Click += (_, _) => PauseRecording();
            RecordStopButton.Click += async (_, _) => await StopRecordingAsync();
            RecordPlayButton.Click += async (_, _) => await PlayRecordingAsync();
            PlayRecordingsButton.Click += async (_, _) => await PlayRecordingsAsync();
            OpenRecordingsButton.Click += (_, _) => OpenRecordingsFolder();
            HearRecordingsButton.Click += async (_, _) => await HearRecordingsAsync();
            VideoVolumeBar.Seek += at => SetVideoVolume((int)at);
            MicrophoneCombo.DropDown += (_, _) => FillMicrophones();
            MicrophoneCombo.SelectedIndexChanged += (_, _) =>
            {
                if (!_loading && !_fillingMicrophones && MicrophoneCombo.SelectedItem is Choice<string> choice)
                    _microphoneId = choice.Value;
            };
            _recordTimer.Tick += (_, _) => ShowRecordLevel();
        }

        // ── The microphones ─────────────────────────────────────────────────

        /// <summary>Reads the microphones again and shows them (the one that was picked stays picked if it is still there). The first is the default of Windows.</summary>
        internal void FillMicrophones()
        {
            var list = (_env.ListMicrophones ?? Microphones.List)();
            _fillingMicrophones = true;
            try
            {
                MicrophoneCombo.Items.Clear();
                _microphonesFound = list.Count > 0;
                if (!_microphonesFound)
                {
                    MicrophoneCombo.Items.Add(new Choice<string>("", VoiceOverStrings.MicrophoneNone));
                }
                else
                {
                    var usual = list.FirstOrDefault(m => m.IsDefault) ?? list[0];
                    MicrophoneCombo.Items.Add(new Choice<string>("", string.Format(VoiceOverStrings.MicrophoneDefaultFormat, usual.Name)));
                    foreach (var microphone in list)
                        MicrophoneCombo.Items.Add(new Choice<string>(microphone.Id, microphone.Name));
                }

                Select(MicrophoneCombo, _microphoneId);
            }
            finally
            {
                _fillingMicrophones = false;
            }

            if (!IsDisposed && IsHandleCreated)
                UpdateRecordButtons();
        }

        /// <summary>How loud the video's own sound is in the small player, in percent.</summary>
        internal int VideoVolume => _videoVolume;

        /// <summary>Sets how loud the video's own sound is in the small player (it is the player's own volume: the recording is not touched). Works while a voice is recorded too.</summary>
        internal void SetVideoVolume(int percent)
        {
            _videoVolume = Math.Clamp(percent, 0, 100);
            VideoVolumeBar.Value = _videoVolume;
            VideoVolumeLabel.Text = string.Format(VoiceOverStrings.VideoVolumeFormat, _videoVolume);
            if (_preview is { } preview)
                preview.Volume = _videoVolume;
        }

        /// <summary>The microphone that is picked: its id, "" for the one Windows uses.</summary>
        internal string PickedMicrophone => _microphoneId;

        private void UpdateRecordButtons()
        {
            var stepRunning = _running is not null;
            var state = _recordState;
            if ((_playback is not null || _pieces is not null) && (stepRunning || state != RecordState.Idle))
                StopRecordingPlayback(); // a step or a recording begins: the listening is over

            var ready = _video is not null && !stepRunning && _microphonesFound;
            RecordButton.Enabled = ready && state is RecordState.Idle or RecordState.Paused;
            RecordButton.Text = state == RecordState.Paused ? VoiceOverStrings.RecordContinue : VoiceOverStrings.RecordStart;
            _toolTip.SetToolTip(RecordButton, state == RecordState.Paused ? VoiceOverStrings.HintRecordContinue : VoiceOverStrings.HintRecordStart);
            RecordPauseButton.Enabled = state == RecordState.Recording;
            RecordStopButton.Enabled = state is RecordState.Recording or RecordState.Paused;
            MicrophoneCombo.Enabled = state == RecordState.Idle && !stepRunning;
            // The Audio of the video (a sound the person picked) can be listened to when there is such a file and nothing else is going on (and stopped while it plays)
            var quiet = state == RecordState.Idle && !stepRunning && !_openingPlayback;
            var listenable = quiet && _pieces is null && _work?.AlternativeAudio is not null;
            RecordPlayButton.Enabled = (_playback is not null && _pieces is null) || listenable;
            // The recordings are played one after the other (and stopped while they play), and turned into words, while nothing else is going on (a step, as Hear Audio is)
            var recordings = _work is { } work && work.Recordings().Count > 0;
            PlayRecordingsButton.Enabled = _pieces is not null || (quiet && _playback is null && recordings);
            HearRecordingsButton.Enabled = quiet && _playback is null && _pieces is null && recordings;
            OpenRecordingsButton.Enabled = _video is not null; // the folder is made when it is asked for (a recording is made into it, so it can be opened while one is made, as it is)
            if (state == RecordState.Idle && _take is null && _playback is null)
            {
                RecordTimeLabel.Text = "0:00";
                RecordLevel.Clear();
            }
        }

        // ── Record, pause, stop ─────────────────────────────────────────────

        /// <summary>
        /// Plays the video from where it is (the beginning of one that is not shown yet; the line that is picked) and records the microphone while it plays. After a Pause it goes on from where the video is then.
        /// </summary>
        internal async Task RecordAsync()
        {
            if (_recordState is not (RecordState.Idle or RecordState.Paused) || _running is not null || IsDisposed)
                return;

            if (EnsureWork() is not { } work || _video is not { } video)
            {
                SetStatus(VoiceOverStrings.StatusPickVideo);
                return;
            }

            if (!_microphonesFound)
            {
                SetStatus(VoiceOverStrings.StatusRecordNoMicrophone, failure: true);
                return;
            }

            StopRecordingPlayback(); // the sound that was recorded is not listened to while the next is recorded
            var before = _recordState;
            _recordState = RecordState.Starting;
            UpdateEnabled();
            SetStatus(VoiceOverStrings.StatusRecordStarting);
            IMicrophone? microphone = null;
            try
            {
                if (!await EnsurePreviewAsync() || IsDisposed || _preview is not { } preview)
                {
                    if (!IsDisposed)
                        SetStatus(VoiceOverStrings.StatusRecordNoPlayer, failure: true);
                    return;
                }

                if (!ReferenceEquals(_watched, preview))
                {
                    preview.Ended += OnWatchedVideoEnded;
                    _watched = preview;
                }

                var id = Pick(MicrophoneCombo, "") is { Length: > 0 } picked ? picked : null; // what is shown: a microphone that is not plugged in is not asked for (the default is used, and the choice is kept for when it is back)
                try
                {
                    microphone = await Task.Run(() => (_env.OpenMicrophone ?? Microphones.Open)(id)); // opening a device takes a moment: not on the thread of the window
                }
                catch (VoiceOverException ex)
                {
                    if (!IsDisposed)
                        SetStatus(string.Format(VoiceOverStrings.FailRecordMicrophoneFormat, ex.Message), failure: true);
                    return;
                }

                if (IsDisposed)
                    return;

                if (_take is not null && _take.SampleRate != microphone.SampleRate)
                {
                    SetStatus(string.Format(VoiceOverStrings.FailRecordMicrophoneFormat, "it works at another rate than the one this recording began with."), failure: true);
                    return;
                }

                var from = preview.CurrentFile == video ? preview.TimeMs : 0;
                if (_take is null && preview.LengthMs > 0 && from >= preview.LengthMs - 1000)
                    from = 0; // a video that has been watched to its end is recorded from its beginning, not from the last second (a recording that is paused near the end goes on from there)
                // The player tells by itself when it cannot play the video (and the window says why): the wait is not for the whole time then
                var cannotPlay = false;
                void MarkFailed(string message, bool engineProblem) => cannotPlay = true;
                bool moving;
                preview.Failed += MarkFailed;
                try
                {
                    await preview.PlayFromAsync(video, from);
                    moving = !IsDisposed && await WaitForPlayingAsync(preview, () => cannotPlay);
                }
                finally
                {
                    preview.Failed -= MarkFailed;
                }

                if (!moving || IsDisposed)
                {
                    if (!IsDisposed)
                    {
                        await preview.StopAsync(); // a video that is still opening must not start to play by itself later, with nothing recorded
                        if (!cannotPlay)
                            SetStatus(VoiceOverStrings.StatusRecordNotStarted, failure: true);
                    }

                    return;
                }

                // The video is moving: the voice is laid on the place it is at now (it needed a moment to start, which the sound must not lose)
                var place = Math.Max(from, preview.TimeMs);
                _take ??= new VoiceRecording(work.RecordingsFolder, microphone.SampleRate);
                var take = _take;
                var began = take.Begin(place / 1000.0);
                if (take.Problem is { } cannotWrite)
                {
                    // The folder of the recordings cannot be written: nothing is recorded that would be lost
                    preview.Pause();
                    SetStatus(string.Format(VoiceOverStrings.FailRecordFilesFormat, cannotWrite), failure: true);
                    return;
                }

                microphone.Samples += (samples, count) => take.Add(samples.AsSpan(0, count));
                microphone.Failed += OnMicrophoneFailed;
                microphone.Start();
                _microphone = microphone;
                microphone = null; // from now on it is the recording's, and let go of by it

                preview.Locked = true;
                _recordState = RecordState.Recording;
                _recordTimer.Start();
                var at = VideoTime.Format(place);
                SetStatus(began.CoveredSeconds >= VoiceRecording.NoticeSeconds ? string.Format(VoiceOverStrings.StatusRecordingOverFormat, at) : string.Format(VoiceOverStrings.StatusRecordingFormat, at));
            }
            catch (VoiceOverException ex)
            {
                _preview?.Pause();
                if (!IsDisposed)
                    SetStatus(string.Format(VoiceOverStrings.FailRecordMicrophoneFormat, ex.Message), failure: true);
            }
            finally
            {
                microphone?.Dispose();
                if (_recordState == RecordState.Starting)
                    _recordState = before;
                if (_recordState == RecordState.Idle && _take is { Seconds: 0 } empty)
                {
                    empty.Dispose(); // a start that did not come to anything leaves no file
                    _take = null;
                }

                if (!IsDisposed)
                    UpdateEnabled();
            }
        }

        /// <summary>How long the microphone waits for the video to be moving (the first start of the player after an install is seconds); a test shortens it.</summary>
        [System.ComponentModel.Browsable(false), System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
        internal TimeSpan PlayerStartWait { get; set; } = TimeSpan.FromSeconds(20);

        // The video is asked to play and the microphone waits until it does: a voice that began while the video was still opening would be early by as much as that took
        private async Task<bool> WaitForPlayingAsync(IVideoPreview preview, Func<bool> cannotPlay)
        {
            var until = DateTime.UtcNow + PlayerStartWait;
            while (!preview.IsPlaying)
            {
                if (DateTime.UtcNow > until || cannotPlay())
                    return false;
                await Task.Delay(20);
            }

            return true;
        }

        /// <summary>Pauses the video and the recording together.</summary>
        internal void PauseRecording()
        {
            if (_recordState != RecordState.Recording)
                return;

            _preview?.Pause();
            StopMicrophone();
            _take?.EndPart(); // what was said since Record is a recording of its own, from where the video was then to where it is now
            _take?.Flush();
            if (_preview is { } preview)
                preview.Locked = false;
            _recordState = RecordState.Paused;
            SetStatus(_take?.Problem is { } problem ? string.Format(VoiceOverStrings.FailRecordFilesFormat, problem) : string.Format(VoiceOverStrings.StatusRecordPausedFormat, VideoTime.Format(_preview?.TimeMs ?? 0)), failure: _take?.Problem is not null);
            ShowRecordLevel();
            UpdateEnabled();
        }

        /// <summary>Finishes the recording: every piece of it is made an MP3 in the recordings folder (the Audio of the video is not touched).</summary>
        internal async Task StopRecordingAsync()
        {
            if (_recordState is not (RecordState.Recording or RecordState.Paused) || _take is not { } take || _work is not { } work)
                return;

            if (_recordState == RecordState.Recording)
                _preview?.Pause();
            StopMicrophone();
            if (_preview is { } preview)
                preview.Locked = false;
            _recordTimer.Stop();
            var seconds = take.Seconds;
            var peak = take.Peak;

            _recordState = RecordState.Saving;
            ShowProgress(true);
            SetStatus(VoiceOverStrings.StatusRecordSaving);
            UpdateEnabled();
            try
            {
                var parts = await take.FinishAsync(_env.Ffmpeg, _lifetime.Token);
                if (IsDisposed)
                    return;

                var length = VideoTime.Format((long)Math.Round(seconds * 1000));
                var names = PartNames(parts);
                var told = peak < SilentPeak ? string.Format(VoiceOverStrings.StatusRecordedSilentFormat, length, names)
                    : peak < QuietPeak ? string.Format(VoiceOverStrings.StatusRecordedQuietFormat, length, names)
                    : string.Format(VoiceOverStrings.StatusRecordedFormat, length, names);
                SetStatus(take.Problem is { } problem ? told + " " + string.Format(VoiceOverStrings.FailRecordFilesFormat, problem) : told, failure: peak < SilentPeak || take.Problem is not null);
            }
            catch (VoiceOverException)
            {
                if (!IsDisposed)
                    SetStatus(take.Problem is { } problem ? string.Format(VoiceOverStrings.FailRecordFilesFormat, problem) : VoiceOverStrings.StatusRecordNothing, failure: true);
            }
            catch (OperationCanceledException)
            {
                // the window was closed while the pieces were made MP3: they stay the WAV files they are
            }
            finally
            {
                take.Dispose(); // the pieces stay: they are files of the work
                _take = null;
                _recordState = RecordState.Idle;
                if (!IsDisposed)
                {
                    ShowProgress(false);
                    RecordTimeLabel.Text = "0:00";
                    RecordLevel.Clear();
                    UpdateEnabled();
                    if (_closeAfterRecording)
                        BeginInvoke(Close);
                }
            }
        }

        // The video came to its end while a voice was recorded: the recording is finished with it
        private void OnWatchedVideoEnded()
        {
            if (_recordState == RecordState.Recording)
                _ = StopRecordingAsync();
        }

        // The device stopped by itself (unplugged, or taken away by Windows): what was recorded is kept, and the recording waits, as if it was paused
        private void OnMicrophoneFailed(Exception reason)
        {
            if (IsDisposed || !IsHandleCreated)
                return;

            BeginInvoke(() =>
            {
                if (_recordState != RecordState.Recording)
                    return;

                _preview?.Pause();
                StopMicrophone();
                _take?.EndPart();
                if (_preview is { } preview)
                    preview.Locked = false;
                _recordState = RecordState.Paused;
                SetStatus(string.Format(VoiceOverStrings.StatusRecordLostFormat, reason.Message), failure: true);
                UpdateEnabled();
            });
        }

        private void StopMicrophone()
        {
            var microphone = _microphone;
            _microphone = null;
            if (microphone is null)
                return;

            microphone.Stop();
            microphone.Dispose();
        }

        // ── Hearing the recordings ──────────────────────────────────────────

        /// <summary>
        /// Turns what the person said into the microphone into words: every recording (a piece of the recordings folder) is heard by the same speech recognition as the video is (this computer's Whisper, or OpenAI or
        /// Gemini as Hear it is set), and the words go on the lines whose time they were said in, into the column My voice. Returns whether it was done.
        /// </summary>
        internal Task<bool> HearRecordingsAsync() => RunAsync(HearRecordingsCoreAsync);

        private async Task HearRecordingsCoreAsync(CancellationToken token)
        {
            StopRecordingPlayback();
            var work = RequireWork();
            if (work.Recordings().Count == 0)
                throw new StepStop(VoiceOverStrings.StatusHearNoRecordings);

            var script = RequireScript(); // the words go on lines: the video is heard first (or the lines are written)
            var settings = ReadSettings();

            var cloud = settings.HearWith != HearingService.Local;
            var vendor = settings.HearWith == HearingService.Gemini ? AiVendor.Gemini : AiVendor.OpenAI;
            var vendorName = vendor == AiVendor.Gemini ? "Gemini" : "OpenAI";
            var account = cloud ? _env.Ai.Get(vendor) ?? throw new StepStop(string.Format(VoiceOverStrings.StatusNoKeyFormat, vendorName)) : null;
            var speechModel = !cloud && _env.EnsureSpeechModel is { } ensureSpeech ? await ensureSpeech() : null;
            if (!cloud && _env.EnsureSpeechModel is not null && speechModel is null)
                throw new StepStop(VoiceOverStrings.StatusModelDeclined);
            token.ThrowIfCancellationRequested();

            if (cloud)
                SetStatus(string.Format(VoiceOverStrings.StatusHearingCloudFormat, vendorName));
            RecordedSpeech speech;
            using (var recognizer = cloud ? CloudRecognizer(vendor, account!.ApiKey, BusyProgress()) : await Task.Run(() => _env.NewRecognizer(speechModel ?? string.Empty), token))
                speech = await work.HearRecordingsAsync(recognizer, settings.SourceLanguage, Glossary.Parse(settings.Glossary), settings.NormalizeSound, _env.Threads, Fraction(VoiceOverStrings.StatusHearingRecordingsFormat), token);

            // The column is written over what it had (the recordings are read again as they are now), and Undo brings the old one back
            PushSnapshot();
            if (speech.Words.Count > 0 && speech.Language.Length > 0)
                script.RecordedLanguage = speech.Language; // what the lines that are translated from these words are told they are in
            var lines = RecordedText.Lay(script, speech.Words);
            RefreshTextColumns();
            SaveScript();
            SetStatus(speech.Words.Count == 0
                ? string.Format(VoiceOverStrings.StatusHeardNoWordsFormat, speech.Pieces)
                : string.Format(VoiceOverStrings.StatusHeardRecordingsFormat, speech.Pieces, speech.Words.Count, lines));
        }

        // ── Playing the recordings ──────────────────────────────────────────

        /// <summary>
        /// Plays the recordings (the pieces of the recordings folder) one after the other in the order of the video, the picture going to the place of each; pressed while they play, it stops. The video is paused so that
        /// it is not heard over the voice.
        /// </summary>
        internal async Task PlayRecordingsAsync()
        {
            if (_pieces is not null)
            {
                StopRecordingPlayback();
                return;
            }

            if (_playback is not null || _openingPlayback || _recordState != RecordState.Idle || _running is not null || IsDisposed || _work is not { } work)
                return;

            var pieces = work.Recordings();
            if (pieces.Count == 0)
            {
                SetStatus(VoiceOverStrings.StatusHearNoRecordings);
                return;
            }

            _pieces = pieces;
            _pieceIndex = 0;
            await PlayPieceAsync();
        }

        /// <summary>The recordings are being played one after the other (a test asks).</summary>
        internal bool IsPlayingRecordings => _pieces is not null;

        /// <summary>The place, from 0, of the recording that is being played in the list of them.</summary>
        internal int PlayingIndex => _pieceIndex;

        // Plays the piece that is next: the picture goes to its place of the video first (when the player is there), and its sound follows
        private async Task PlayPieceAsync()
        {
            if (_pieces is not { } pieces || _pieceIndex >= pieces.Count || IsDisposed)
                return;

            var index = _pieceIndex;
            var part = pieces[index];
            if (!File.Exists(part.Path))
            {
                EndPlayingRecordings();
                SetStatus(string.Format(VoiceOverStrings.StatusListenNoFileFormat, part.Path), failure: true);
                UpdateEnabled();
                return;
            }

            var startMs = (long)Math.Round(part.Start * 1000);
            if (_preview is { } preview && _video is { } video)
            {
                try
                {
                    await preview.ShowAtAsync(video, startMs);
                }
                catch (Exception ex) when (ex is IOException or InvalidOperationException or NotSupportedException)
                {
                    // the picture stays where it was: the voice is what is wanted
                }

                if (IsDisposed || !ReferenceEquals(_pieces, pieces) || _pieceIndex != index)
                    return; // it was stopped meanwhile
            }

            var from = VideoTime.Format(startMs);
            var to = VideoTime.Format((long)Math.Round(part.End * 1000));
            if (!await StartPlaybackAsync(part.Path, _ => string.Format(VoiceOverStrings.StatusPlayingRecordingFormat, index + 1, pieces.Count, from, to)) && ReferenceEquals(_pieces, pieces) && _pieceIndex == index && !IsDisposed)
            {
                EndPlayingRecordings(); // it did not start (the status says why)
                UpdateEnabled();
            }
        }

        // A piece is over (or the device took it away): the next follows, or the list is done
        private void OnPieceFinished(Exception? reason)
        {
            var count = _pieces?.Count ?? 0;
            RetirePlayback();
            if (reason is not null)
            {
                EndPlayingRecordings();
                SetStatus(string.Format(VoiceOverStrings.FailListenFormat, reason.Message), failure: true);
                UpdateEnabled();
                return;
            }

            _pieceIndex++;
            if (_pieceIndex >= count)
            {
                EndPlayingRecordings();
                SetStatus(string.Format(VoiceOverStrings.StatusPlayedRecordingsFormat, count));
                UpdateEnabled();
                return;
            }

            _ = PlayPieceAsync();
        }

        // The list is over: nothing plays any more, and the buttons and the time are as they are when nothing is listened to
        private void EndPlayingRecordings()
        {
            _pieces = null;
            if (IsDisposed)
                return;

            ShowListeningState();
            if (_recordState == RecordState.Idle && _take is null)
            {
                RecordTimeLabel.Text = "0:00";
                RecordLevel.Clear();
            }
        }

        // ── Listening to the Audio ──────────────────────────────────────────

        /// <summary>Listens to the Audio of the video (a sound the person picked): the sound alone, from its beginning; pressed while it plays, it stops. The video is paused so that it is not heard over it.</summary>
        internal async Task PlayRecordingAsync()
        {
            if (_playback is not null)
            {
                StopRecordingPlayback();
                return;
            }

            if (_openingPlayback || _recordState != RecordState.Idle || _running is not null || IsDisposed || _work?.AlternativeAudio is not { } file)
                return;

            if (!File.Exists(file))
            {
                SetStatus(string.Format(VoiceOverStrings.StatusListenNoFileFormat, file), failure: true);
                return;
            }

            await StartPlaybackAsync(file, playback => string.Format(VoiceOverStrings.StatusListeningFormat, Path.GetFileName(file), VideoTime.Format((long)Math.Round(playback.Length.TotalMilliseconds))));
        }

        // Opens a sound file and plays it (as the sound alone: the video is paused). False when it did not start (the status says why, or the person began something else meanwhile)
        private async Task<bool> StartPlaybackAsync(string file, Func<IAudioPlayback, string> status)
        {
            StopSound(); // a line that is being played
            _preview?.Pause(); // the video would be heard over the voice
            _openingPlayback = true;
            UpdateRecordButtons();
            IAudioPlayback? opened = null;
            try
            {
                opened = await Task.Run(() => (_env.OpenPlayback ?? AudioPlayer.Open)(file)); // opening takes a moment (the sound card, the decoder): not on the thread of the window
                if (IsDisposed || _recordState != RecordState.Idle || _running is not null)
                    return false;

                var playback = opened;
                playback.Finished += reason =>
                {
                    if (!IsDisposed && IsHandleCreated)
                        BeginInvoke(() => OnPlaybackFinished(playback, reason));
                };
                playback.Play();
                _playback = playback;
                opened = null; // from now on it is the window's, and let go of by it
                _recordTimer.Start();
                ShowListeningState();
                ShowRecordLevel();
                SetStatus(status(playback));
                return true;
            }
            catch (VoiceOverException ex)
            {
                if (!IsDisposed)
                    SetStatus(string.Format(VoiceOverStrings.FailListenFormat, ex.Message), failure: true);
                return false;
            }
            finally
            {
                opened?.Dispose();
                _openingPlayback = false;
                if (!IsDisposed)
                    UpdateEnabled();
            }
        }

        /// <summary>The names of recordings for the status line: the first three (without their endings), and how many more.</summary>
        private static string PartNames(IReadOnlyList<RecordedPart> parts)
        {
            const int Listed = 3;
            var names = parts.Take(Listed).Select(p => Path.GetFileNameWithoutExtension(p.Path));
            return string.Join(", ", names) + (parts.Count > Listed ? $" (+{parts.Count - Listed})" : string.Empty);
        }

        // The sound is over by itself (or the device took it away)
        private void OnPlaybackFinished(IAudioPlayback playback, Exception? reason)
        {
            if (!ReferenceEquals(_playback, playback) || IsDisposed)
                return; // it was stopped by the person a moment before: they know

            if (_pieces is not null)
            {
                OnPieceFinished(reason);
                return;
            }

            var name = Path.GetFileName(_work?.AlternativeAudio ?? string.Empty);
            StopRecordingPlayback();
            SetStatus(reason is not null ? string.Format(VoiceOverStrings.FailListenFormat, reason.Message) : string.Format(VoiceOverStrings.StatusListenedFormat, name), failure: reason is not null);
            UpdateEnabled();
        }

        // Lets go of the sound that is played (the next one may follow)
        private void RetirePlayback()
        {
            if (_playback is not { } playback)
                return;

            _playback = null;
            if (_recordState == RecordState.Idle)
                _recordTimer.Stop();
            try
            {
                playback.Stop();
            }
            finally
            {
                playback.Dispose();
            }
        }

        /// <summary>Stops listening to the Audio, or to the recordings (nothing when nothing is listened to).</summary>
        internal void StopRecordingPlayback()
        {
            var pieces = _pieces;
            _pieces = null;
            if (_playback is null && pieces is null)
                return;

            RetirePlayback();
            if (IsDisposed)
                return;

            ShowListeningState();
            if (_recordState == RecordState.Idle && _take is null)
            {
                RecordTimeLabel.Text = "0:00";
                RecordLevel.Clear();
            }

            if (IsHandleCreated)
                UpdateRecordButtons(); // Hear recordings can be pressed again
        }

        /// <summary>The Audio is being listened to (a test asks).</summary>
        internal bool IsListening => _playback is not null && _pieces is null;

        // The button is a triangle, and a square while its sound plays
        private void ShowListeningState()
        {
            var playing = _playback is not null && _pieces is null;
            RecordPlayButton.Text = playing ? VoiceOverStrings.RecordPlayStop : VoiceOverStrings.RecordPlay;
            RecordPlayButton.Image = playing ? _stopListenPicture : _playPicture;
            _toolTip.SetToolTip(RecordPlayButton, playing ? VoiceOverStrings.HintRecordPlayStop : VoiceOverStrings.HintRecordPlay);
            var piecesPlaying = _pieces is not null;
            PlayRecordingsButton.Text = piecesPlaying ? VoiceOverStrings.RecordPlayStop : VoiceOverStrings.RecordPlayPieces;
            PlayRecordingsButton.Image = piecesPlaying ? _stopListenPicture : _playPicture;
            _toolTip.SetToolTip(PlayRecordingsButton, piecesPlaying ? VoiceOverStrings.HintRecordPlayStop : VoiceOverStrings.HintRecordPlayPieces);
        }

        /// <summary>The window goes away in the middle of a recording (or a test ends): the device is let go of and the sound is thrown away.</summary>
        private void AbandonRecording()
        {
            _recordTimer.Stop();
            StopMicrophone();
            _take?.Dispose();
            _take = null;
            _recordState = RecordState.Idle;
            _recordTimer.Dispose();
        }

        private void ShowRecordLevel()
        {
            if (_playback is { } playback)
            {
                // A recording that is played tells the time of the VIDEO that it belongs to
                var offset = _pieces is { } pieces && _pieceIndex < pieces.Count ? pieces[_pieceIndex].Start * 1000 : 0;
                RecordTimeLabel.Text = VideoTime.Format((long)Math.Round(offset + playback.Position.TotalMilliseconds));
                RecordLevel.Push(playback.TakeLevel()); // the bar shows how loud what is played is, as it shows how loud the voice is when it is recorded
                return;
            }

            if (_take is not { } take)
                return;

            RecordTimeLabel.Text = VideoTime.Format((long)Math.Round(take.Seconds * 1000));
            if (_recordState == RecordState.Recording)
                RecordLevel.Push(take.TakeLevel());
            else
                RecordLevel.Clear();
        }

        // ── The pictures of the buttons ─────────────────────────────────────

        /// <summary>A red disc (16 by 16).</summary>
        internal static Bitmap RecordPicture()
        {
            var bitmap = new Bitmap(16, 16);
            using var graphics = Graphics.FromImage(bitmap);
            graphics.SmoothingMode = SmoothingMode.AntiAlias;
            using var brush = new SolidBrush(Color.FromArgb(222, 60, 52));
            graphics.FillEllipse(brush, 2.5f, 2.5f, 11f, 11f);
            return bitmap;
        }

        /// <summary>A triangle (16 by 16), in the colour of the text.</summary>
        internal static Bitmap PlayPicture(bool dark)
        {
            var bitmap = new Bitmap(16, 16);
            using var graphics = Graphics.FromImage(bitmap);
            graphics.SmoothingMode = SmoothingMode.AntiAlias;
            using var brush = new SolidBrush(dark ? Color.FromArgb(225, 225, 230) : Color.FromArgb(50, 50, 56));
            graphics.FillPolygon(brush, [new PointF(4, 2.5f), new PointF(13.5f, 8), new PointF(4, 13.5f)]);
            return bitmap;
        }

        /// <summary>Two bars (16 by 16), in the colour of the text.</summary>
        internal static Bitmap PausePicture(bool dark)
        {
            var bitmap = new Bitmap(16, 16);
            using var graphics = Graphics.FromImage(bitmap);
            using var brush = new SolidBrush(dark ? Color.FromArgb(225, 225, 230) : Color.FromArgb(50, 50, 56));
            graphics.FillRectangle(brush, 3, 3, 3, 10);
            graphics.FillRectangle(brush, 10, 3, 3, 10);
            return bitmap;
        }

        /// <summary>A square (16 by 16), in the colour of the text.</summary>
        internal static Bitmap StopPicture(bool dark)
        {
            var bitmap = new Bitmap(16, 16);
            using var graphics = Graphics.FromImage(bitmap);
            using var brush = new SolidBrush(dark ? Color.FromArgb(225, 225, 230) : Color.FromArgb(50, 50, 56));
            graphics.FillRectangle(brush, 3, 3, 10, 10);
            return bitmap;
        }
    }
}
