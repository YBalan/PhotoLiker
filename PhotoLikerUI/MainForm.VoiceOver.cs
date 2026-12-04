using PhotoLiker.Core;
using PhotoLiker.Effects.Models;
using PhotoLiker.Manuscripts.Cloud;
using PhotoLiker.Search;
using PhotoLiker.Video;
using PhotoLiker.VoiceOver;

namespace PhotoLikerUI
{
    /// <summary>The Computer voice button of the toolbar: opens the window that gives a video a new voice (see <see cref="VoiceOverDialog"/>).</summary>
    public partial class MainForm
    {
        private ToolStripButton _voiceOverButton = null!;

        // Not the client of the AI services (that one never follows a redirect, so that a key can not be sent on to another host): the files of the voices come by redirects (GitHub, Hugging Face)
        private static readonly HttpClient VoiceDownloads = new() { Timeout = Timeout.InfiniteTimeSpan };

        private void InitializeVoiceOver()
        {
            _voiceOverButton = new ToolStripButton(VoiceOverStrings.ButtonText)
            {
                Name = "voiceOverToolStripButton",
                DisplayStyle = ToolStripItemDisplayStyle.Image, // the text is still the accessible name
                Image = AppIcons.VoiceOver(),
                ToolTipText = VoiceOverStrings.ButtonTooltip,
            };
            _voiceOverButton.Click += (_, _) => VoiceOver();

            // The very last button of the toolbar, after Scan manuscripts
            toolStrip1.Items.Add(_voiceOverButton);
        }

        private void ApplyVoiceOverLanguage()
        {
            _voiceOverButton.Text = VoiceOverStrings.ButtonText;
            _voiceOverButton.ToolTipText = VoiceOverStrings.ButtonTooltip;
        }

        /// <summary>Where the window keeps its values (the languages, the voice, the loudness) between two uses: with the other files of the program.</summary>
        internal static string VoiceOverSettingsFile => Path.Combine(AppPaths.DataFolder, "voice-over.json");

        /// <summary>Opens the Computer voice window: for the video that is shown, or, when a photo is shown (or nothing), asking for a video first.</summary>
        private void VoiceOver()
        {
            var shown = pictureBox1.Tag as string;
            var video = shown is not null && File.Exists(shown) && MediaKinds.IsVideo(shown) ? shown : null;

            _voiceOverButton.Enabled = false;
            try
            {
                SetStatus(VoiceOverStrings.StatusOpening);
                using var dialog = CreateVoiceOverDialog(video);

                // How a model that this window asked for is coming (the speech model, the voices, the language model of the AI, the engine of the preview: some take minutes) is said in the status bar of the
                // main window, which is behind the dialog: the dialog shows it too
                ToolModelStatus += dialog.ShowModelStatus;
                try
                {
                    dialog.ShowDialog(this);
                }
                finally
                {
                    ToolModelStatus -= dialog.ShowModelStatus;
                }

                if (!string.IsNullOrWhiteSpace(dialog.SavedPath) && File.Exists(dialog.SavedPath))
                    SetStatus(string.Format(VoiceOverStrings.StatusDoneFormat, dialog.SavedPath));
            }
            catch (Exception ex)
            {
                SetStatus(string.Format(VoiceOverStrings.StatusError, ex.Message));
                MessageBox.Show(this, ex.Message, VoiceOverStrings.DialogTitle, MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            finally
            {
                _voiceOverButton.Enabled = true;
            }
        }

        /// <summary>Makes the window for a video (or for none, which asks for one when it opens); a test makes it without showing it, with the environment it wants.</summary>
        internal VoiceOverDialog CreateVoiceOverDialog(string? videoPath, VoiceOverEnvironment? environment = null) =>
            new(videoPath, _currentConfig.IsDarkTheme, VoiceOverSettingsFile, environment ?? NewVoiceOverEnvironment());

        /// <summary>What the window needs from the program: its models, the keys of the AI services, and the names of the people of the photos.</summary>
        private VoiceOverEnvironment NewVoiceOverEnvironment() => new()
        {
            ModelsFolder = _models.ModelsFolder,
            Ai = AiServiceSettings.Load(),
            EnsureSpeechModel = EnsureVoiceOverSpeechModelAsync,
            EnsureSpeakerModels = EnsureVoiceOverSpeakerModelsAsync,
            EnsureVoices = EnsureVoiceOverVoicesAsync,
            EnsureTextFixModel = EnsureManuscriptFixModelAsync, // the language model of the AI buttons is the one of the Scan manuscripts window
            EnsureVideoEngine = EnsureVideoEngineAsync, // the engine that plays the preview is the one that plays videos in the viewer
            PeopleNames = () => _folderSearch?.People.Names ?? [],
        };

        /// <summary>Asked before the voices of Piper or of Kokoro are downloaded. A test answers it.</summary>
        protected virtual bool ConfirmVoiceDownload(string voices, int megabytes, string engineId = PiperEngine.EngineId) =>
            MessageBox.Show(this, string.Format(engineId == KokoroEngine.EngineId ? VoiceOverStrings.DownloadKokoroFormat : VoiceOverStrings.DownloadVoicesFormat, voices, megabytes), VoiceOverStrings.DownloadVoicesTitle, MessageBoxButtons.OKCancel, MessageBoxIcon.Question) == DialogResult.OK;

        /// <summary>The Whisper model that is picked in the settings (the one the search of speech uses), after asking for it and downloading it if it is not there; null when the person says no.</summary>
        private async Task<string?> EnsureVoiceOverSpeechModelAsync()
        {
            var model = SpeechModel;
            var path = SpeechModels.PathOf(_models.ModelsFolder, model);
            if (SpeechModels.IsPresent(_models.ModelsFolder, model))
                return path;

            // The question is the one of the other models of the program: what it is, how big, where from (the file is not checked against a hash: Whisper.net's own downloader knows where it is)
            var asked = new ToolModel
            {
                Id = "whisper-" + model.Id,
                Title = model.Title,
                FolderName = "whisper",
                File = new ModelFile(Path.GetFileName(path), "https://huggingface.co/ggerganov/whisper.cpp", model.Megabytes),
                Sha256 = string.Empty,
                Origin = "Whisper by OpenAI, MIT, in the form of the whisper.cpp project",
            };
            if (!ConfirmToolModelDownload(ToolModelStrings.VoiceOverSpeechFeature, asked))
            {
                SetToolModelStatus(string.Format(ToolModelStrings.StatusDeclinedFormat, model.Title));
                return null;
            }

            try
            {
                var progress = new Progress<DownloadProgress>(p => SetToolModelStatus(string.Format(ToolModelStrings.StatusDownloadingFormat, model.Title, p.Done / 1_000_000, Math.Max(p.Total, model.Megabytes * 1_000_000L) / 1_000_000)));
                await SpeechModels.DownloadAsync(_models.ModelsFolder, model, progress, _toolModelStop.Token);
                SetToolModelStatus(string.Format(ToolModelStrings.StatusReadyFormat, model.Title));
                return path;
            }
            catch (OperationCanceledException)
            {
                return null;
            }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                SetToolModelStatus(string.Format(ToolModelStrings.StatusFailedFormat, model.Title, ex.Message));
                return null;
            }
        }

        /// <summary>The two models that tell the speakers apart (asked about once, for the first: a yes to it is a yes to the second).</summary>
        private async Task<(string Segmentation, string Embedding)?> EnsureVoiceOverSpeakerModelsAsync()
        {
            if (!await EnsureToolModelAsync(ToolModels.SpeakerSegmentation, ToolModelStrings.VoiceOverFeature, askAgain: true))
                return null;
            if (!await EnsureApprovedToolModelAsync(ToolModels.SpeakerEmbedding, ToolModelStrings.VoiceOverFeature))
                return null;

            return (ToolModels.SpeakerSegmentation.PathIn(_effects.ModelsFolder), ToolModels.SpeakerEmbedding.PathIn(_effects.ModelsFolder));
        }

        /// <summary>The files of these voices, from Piper (the program and the voice files) or from Kokoro (the model, the voice file and the phonemizer): what is not on this computer is asked about and downloaded, with the progress in the status bar.</summary>
        private async Task<bool> EnsureVoiceOverVoicesAsync(IReadOnlyList<VoiceInfo> voices)
        {
            var kokoro = voices.Where(v => v.Engine == KokoroEngine.EngineId).ToList();
            var piper = voices.Where(v => v.Engine == PiperEngine.EngineId).ToList();
            return await EnsureVoiceFilesAsync(KokoroEngine.EngineId, kokoro, KokoroCatalog.BytesToDownload(_models.ModelsFolder, kokoro),
                    (progress, token) => KokoroCatalog.DownloadAsync(_models.ModelsFolder, VoiceDownloads, progress, token))
                && await EnsureVoiceFilesAsync(PiperEngine.EngineId, piper, PiperCatalog.BytesToDownload(_models.ModelsFolder, piper),
                    (progress, token) => PiperCatalog.DownloadAsync(_models.ModelsFolder, piper, VoiceDownloads, progress, token));
        }

        private async Task<bool> EnsureVoiceFilesAsync(string engineId, IReadOnlyList<VoiceInfo> voices, long bytes, Func<IProgress<DownloadStatus>, CancellationToken, Task> download)
        {
            if (voices.Count == 0 || bytes == 0)
                return true;

            var names = string.Join(", ", voices.Select(v => v.Title.Split('(')[0].Trim()).Distinct());
            if (!ConfirmVoiceDownload(names, (int)Math.Ceiling(bytes / 1_000_000.0), engineId))
                return false;

            try
            {
                var progress = new Progress<DownloadStatus>(s => SetToolModelStatus(string.Format(VoiceOverStrings.StatusDownloadingFormat, s.What, s.Done / 1_000_000, s.Total / 1_000_000)));
                await download(progress, _toolModelStop.Token);
                return true;
            }
            catch (OperationCanceledException)
            {
                return false;
            }
            catch (VoiceOverException ex)
            {
                SetToolModelStatus(string.Format(VoiceOverStrings.FailModelFormat, ex.Message));
                return false;
            }
        }
    }
}
