using PhotoLiker.Shared;

namespace PhotoLiker.VoiceOver
{
    /// <summary>What happens to the sound of the video under the new voice.</summary>
    public enum OriginalSound
    {
        /// <summary>It stays as it is.</summary>
        Keep,

        /// <summary>It is lowered (by <see cref="VoiceOverSettings.OriginalDb"/>): the music and the noise of the place are still there, the old voice is only a murmur.</summary>
        Lower,

        /// <summary>It is taken away: the new voice is all there is.</summary>
        Mute,
    }

    /// <summary>The values of the window, kept between two uses in <c>voice-over.json</c> (not the video, the speakers or the lines: those are of the video and are in its folder).</summary>
    public sealed class VoiceOverSettings
    {
        /// <summary>The language of the speech in the video: "auto", or a code ("uk", "ru", "en").</summary>
        public string SourceLanguage { get; set; } = "auto";

        /// <summary>The language the new voice speaks: "" for the language of the video, else a code ("uk", "ru", "en").</summary>
        public string TargetLanguage { get; set; } = "";

        /// <summary>How many voices there are in the video: 0 lets the program decide.</summary>
        public int Speakers { get; set; }

        /// <summary>The sound is made louder where it is quiet before it is heard.</summary>
        public bool NormalizeSound { get; set; } = true;

        /// <summary>The names and terms (see <see cref="Glossary"/>), one per line.</summary>
        public string Glossary { get; set; } = "";

        /// <summary>The voice engine: "piper", "windows", "openai" or "gemini".</summary>
        public string Engine { get; set; } = PiperEngine.EngineId;

        /// <summary>How fast the voices speak: 1 is their own pace.</summary>
        public double Speed { get; set; } = 1.0;

        public string OpenAiModel { get; set; } = CloudSpeechEngine.DefaultModel(SpeechService.OpenAi);

        public string GeminiModel { get; set; } = CloudSpeechEngine.DefaultModel(SpeechService.Gemini);

        /// <summary>What happens to the sound of the video: it is taken away by default (the new voice is all there is), so that the old voice is not heard under the new one.</summary>
        public OriginalSound Original { get; set; } = OriginalSound.Mute;

        /// <summary>How much the sound of the video is lowered (in dB, below 0).</summary>
        public double OriginalDb { get; set; } = -18;

        /// <summary>The loudness of the finished video in LUFS; 0 for not changing it.</summary>
        public double LoudnessLufs { get; set; } = -14;

        /// <summary>The subtitles are drawn into the picture (off by default: the file of subtitles, .srt, is written beside the video either way).</summary>
        public bool BurnSubtitles { get; set; }

        /// <summary>The finished video also has the original sound (the sound of the video, or the alternative audio) as a second audio track, untouched, to switch to in a player. The new voice is the first track, the one that plays.</summary>
        public bool KeepOriginalTrack { get; set; }

        /// <summary>The quality of the picture of the finished video (the CRF of x264: lower is better and bigger). Not in the window: change it in the file if 20 is not what you want.</summary>
        public int VideoCrf { get; set; } = 20;

        /// <summary>FilmCraft's program, when the person picked it (empty: it is looked for in the usual places).</summary>
        public string FilmCraftPath { get; set; } = "";

        /// <summary>How wide the column of steps is, in pixels (the splitter between it and the script); 0 is the usual width. Kept so that the window opens as it was left.</summary>
        public int StepsWidth { get; set; }

        /// <summary>How wide the column at the right of the script (the preview and the corrections) is, in pixels; 0 is the usual width.</summary>
        public int SideWidth { get; set; }

        /// <summary>How high the preview of the video is, in pixels (the splitter between it and the corrections); 0 is the usual height.</summary>
        public int PreviewHeight { get; set; }

        /// <summary>How high the list of speakers under the script is, in pixels (the splitter between it and the script); 0 is the usual height.</summary>
        public int SpeakersHeight { get; set; }

        public const double MinSpeed = 0.7;
        public const double MaxSpeed = 1.5;

        /// <summary>The settings with every value inside its range.</summary>
        public VoiceOverSettings Normalized()
        {
            SourceLanguage = string.IsNullOrWhiteSpace(SourceLanguage) ? "auto" : SourceLanguage.Trim().ToLowerInvariant();
            TargetLanguage = (TargetLanguage ?? "").Trim().ToLowerInvariant();
            Speakers = Math.Clamp(Speakers, 0, 8);
            Glossary ??= "";
            Engine = new[] { PiperEngine.EngineId, WindowsVoiceEngine.EngineId, "openai", "gemini" }.Contains(Engine) ? Engine : PiperEngine.EngineId;
            Speed = double.IsFinite(Speed) ? Math.Clamp(Speed, MinSpeed, MaxSpeed) : 1.0;
            OpenAiModel = string.IsNullOrWhiteSpace(OpenAiModel) ? CloudSpeechEngine.DefaultModel(SpeechService.OpenAi) : OpenAiModel.Trim();
            GeminiModel = string.IsNullOrWhiteSpace(GeminiModel) ? CloudSpeechEngine.DefaultModel(SpeechService.Gemini) : GeminiModel.Trim();
            OriginalDb = double.IsFinite(OriginalDb) ? Math.Clamp(OriginalDb, -60, 0) : -18;
            LoudnessLufs = double.IsFinite(LoudnessLufs) ? Math.Clamp(LoudnessLufs, -40, 0) : -14;
            VideoCrf = Math.Clamp(VideoCrf, 10, 35);
            StepsWidth = Math.Clamp(StepsWidth, 0, 5000);
            SideWidth = Math.Clamp(SideWidth, 0, 5000);
            PreviewHeight = Math.Clamp(PreviewHeight, 0, 5000);
            SpeakersHeight = Math.Clamp(SpeakersHeight, 0, 5000);
            FilmCraftPath ??= "";
            return this;
        }

        public static VoiceOverSettings Load(string path) => SettingsFile.Load(path, (VoiceOverSettings s) => s.Normalized());

        public bool Save(string path) => SettingsFile.Save(path, Normalized());
    }
}
