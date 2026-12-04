using System.ComponentModel;
using PhotoLiker.Video;
using PhotoLiker.VoiceOver;

namespace PhotoLikerUI
{
    /// <summary>
    /// Lines that are taken from subtitles: from a file (.srt or .vtt), or from the subtitles that are inside the video (a film often has some). A file or a track that tells who speaks (a name in front of the words, the dash
    /// of a talk) may give the lines their speakers. The lines that were in the script are replaced, after asking, and Undo brings them back.
    /// </summary>
    internal sealed partial class VoiceOverDialog
    {
        internal readonly Button FromVideoButton = new();
        private readonly ToolStripMenuItem _fromVideoItem = new();
        private IReadOnlyList<SubtitleStream> _embedded = [];

        /// <summary>Asks which file of subtitles to take (the Open window of Windows); a test answers it. Gets the title, the kinds of file and the folder to begin in; null when nothing was picked.</summary>
        [Browsable(false), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        internal FilePrompt? AskSubtitlesToImport { get; set; }

        /// <summary>Asks which of the tracks of subtitles of the video to take: gets what each is called, and gives the place of the one that was picked (null when none was); a test answers it.</summary>
        [Browsable(false), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        internal Func<IReadOnlyList<string>, int?>? AskSubtitleTrack { get; set; }

        /// <summary>The tracks of subtitles that the video has inside it (none when it has none).</summary>
        internal IReadOnlyList<SubtitleStream> EmbeddedSubtitles => _embedded;

        private void AddSubtitleTools(FlowLayoutPanel row)
        {
            MakeButton(FromVideoButton, VoiceOverStrings.FromVideo, 120);
            FromVideoButton.Name = "fromVideoButton";
            _toolTip.SetToolTip(FromVideoButton, VoiceOverStrings.HintFromVideo);
            row.Controls.Add(FromVideoButton);
            _fromVideoItem.Text = VoiceOverStrings.FromVideo;
        }

        private void WireSubtitleEvents()
        {
            FromVideoButton.Click += async (_, _) => await ImportFromVideoAsync();
            _fromVideoItem.Click += async (_, _) => await ImportFromVideoAsync();
        }

        // What ffmpeg says of the subtitles inside the video that was opened (none when it says none, or cannot say)
        private async Task ReadEmbeddedSubtitlesAsync(string video)
        {
            IReadOnlyList<SubtitleStream> found = [];
            try
            {
                found = await SubtitleStreams.ListAsync(video, _env.Ffmpeg, _lifetime.Token);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                // A video ffmpeg cannot be run on has none to take: the other steps say what is wrong with it
            }

            if (_video == video)
                _embedded = found;
        }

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

            string text;
            try
            {
                text = SubtitleReader.ReadText(picked, LanguageHint());
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                SetStatus(string.Format(VoiceOverStrings.FailOtherFormat, ex.Message), failure: true);
                return false;
            }

            return TakeSubtitles(text, null);
        }

        /// <summary>
        /// Takes the lines from the subtitles that are inside the video: the only track that is text, or the one the person picks of many. Subtitles that are pictures of the words cannot be read. Returns whether the
        /// lines were taken.
        /// </summary>
        internal async Task<bool> ImportFromVideoAsync()
        {
            if (IsRunning || _video is not { } video)
                return false;

            if (_embedded.Count == 0)
            {
                SetStatus(VoiceOverStrings.StatusNoTracks, failure: true);
                return false;
            }

            var tracks = _embedded.Where(t => t.IsText).ToList();
            if (tracks.Count == 0)
            {
                SetStatus(VoiceOverStrings.StatusTrackPictures, failure: true);
                return false;
            }

            var track = tracks[0];
            if (tracks.Count > 1)
            {
                var names = tracks.Select(t => t.Describe(code => SpeechLanguages.Describe(code))).ToList();
                int? place;
                if (AskSubtitleTrack is { } answer)
                {
                    place = answer(names);
                }
                else
                {
                    using var dialog = new SubtitleTrackDialog(names, 0, _dark);
                    place = dialog.ShowDialog(this) == DialogResult.OK ? dialog.Track : null;
                }

                if (place is not { } picked || picked < 0 || picked >= tracks.Count)
                    return false;

                track = tracks[picked];
            }

            SetStatus(VoiceOverStrings.StatusTakingTrack);
            FromVideoButton.Enabled = false;
            string text;
            try
            {
                text = await SubtitleStreams.ExtractAsync(video, track, _env.Ffmpeg, _lifetime.Token);
            }
            catch (VoiceOverException ex)
            {
                SetStatus(string.Format(VoiceOverStrings.FailOtherFormat, ex.Message), failure: true);
                return false;
            }
            finally
            {
                if (!IsDisposed)
                    UpdateEnabled();
            }

            return !IsDisposed && TakeSubtitles(text, track.LanguageCode);
        }

        // The lines of subtitles that were read replace the lines of the script (after asking when there are some), with who says them when the subtitles tell and the person wants that
        private bool TakeSubtitles(string text, string? trackLanguage)
        {
            var cues = SubtitleReader.Parse(text);
            if (cues.Count == 0)
            {
                SetStatus(VoiceOverStrings.StatusImportNone, failure: true);
                return false;
            }

            if (_script is { Lines.Count: > 0 } existing && !Ask(string.Format(VoiceOverStrings.ConfirmImportFormat, existing.Lines.Count, cues.Count)))
                return false;

            // Names in front of the words, or the dash of a talk, say who speaks: the person says whether to make them the speakers of the lines
            var tellsSpeakers = SubtitleReader.ParseSpeakers(text);
            var withSpeakers = tellsSpeakers is not null && Ask(string.Format(VoiceOverStrings.ConfirmSpeakersFormat, tellsSpeakers.Names.Count, DescribeSpeakers(tellsSpeakers)));

            CommitTyping();
            var language = LanguageHint() ?? (string.IsNullOrEmpty(trackLanguage) ? null : trackLanguage) ?? SubtitleReader.GuessLanguage(string.Join(' ', cues.Select(c => c.Text))) ?? "en";
            var script = EnsureHandScript();
            PushSnapshot();
            ShowScript(withSpeakers ? ScriptEditor.FromSpokenCues(tellsSpeakers!, language, script.Speakers) : ScriptEditor.FromCues(cues, language, script.Speakers), keepUndo: true);
            SaveScript();
            SetStatus(string.Format(VoiceOverStrings.StatusImportedFormat, cues.Count, SpeechLanguages.Describe(language)));
            return true;
        }

        private static string DescribeSpeakers(SubtitleSpeakers speakers) =>
            string.Join(", ", speakers.Names.Select((name, number) => name ?? string.Format(VoiceOverStrings.SpeakerLabelFormat, number + 1)));
    }
}
