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

    /// <summary>The codec of the picture of the finished video.</summary>
    public enum FinalVideoCodec
    {
        /// <summary>H.265 (HEVC): the same look in a file about half the size. Not every old player reads it. FilmCraft has no H.265 encoder of its own, so ffmpeg makes this one (see <see cref="VideoRecoder"/>).</summary>
        H265,

        /// <summary>H.264 (AVC): what every player, phone and site reads. FilmCraft writes it as it is.</summary>
        H264,
    }

    /// <summary>Where the words of the video are heard (step 2).</summary>
    public enum HearingService
    {
        /// <summary>Whisper on this computer, with a model that is downloaded once. Nothing leaves the computer.</summary>
        Local,

        /// <summary>OpenAI's transcription, with the key of the person: the sound is sent over the Internet (see <see cref="OpenAiWordRecognizer"/>).</summary>
        OpenAi,

        /// <summary>Gemini's transcription, with the Gemini key of the person: the sound is sent over the Internet (see <see cref="GeminiWordRecognizer"/>).</summary>
        Gemini,
    }

    /// <summary>The kind of the audio file that is saved from the finished video.</summary>
    public enum AudioFileFormat
    {
        /// <summary>MP3: much smaller, and what YouTube Studio and every player take.</summary>
        Mp3,

        /// <summary>WAV: everything as it is (16 bit PCM), and big.</summary>
        Wav,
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

        /// <summary>The voice engine: "piper", "kokoro", "windows", "openai" or "gemini".</summary>
        public string Engine { get; set; } = PiperEngine.EngineId;

        /// <summary>How fast the voices speak: 1 is their own pace.</summary>
        public double Speed { get; set; } = 1.0;

        /// <summary>
        /// Lines of one speaker that follow each other are said in one go, so that they sound like one story and not like separate sentences: for the voices that read a text as a whole (OpenAI, Gemini; Piper and
        /// the voices of Windows say each line alone anyway). The sound is cut back into the lines, and each is put where its own line begins (see <see cref="LineGroups"/>).
        /// </summary>
        public bool JoinLines { get; set; } = true;

        /// <summary>
        /// The model of OpenAI that says the lines, when the person picked one: empty is the program's own choice (see <see cref="CloudModels"/>), which a later version may change. The same for the three below.
        /// </summary>
        public string OpenAiVoiceModel { get; set; } = "";

        /// <summary>The model of Gemini that says the lines; empty for the program's own.</summary>
        public string GeminiVoiceModel { get; set; } = "";

        /// <summary>The model of OpenAI that hears the words; empty for the program's own.</summary>
        public string OpenAiHearingModel { get; set; } = "";

        /// <summary>The model of Gemini that hears the words; empty for the program's own.</summary>
        public string GeminiHearingModel { get; set; } = "";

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

        /// <summary>
        /// FilmCraft lays the recordings (the pieces of voice recorded while the video played, in the folder <c>recordings</c> of the work) on a track of the timeline, each at the place of the video in its name.
        /// They are your own voice over the video: the setting for the sound of the video does not touch them. When there are none this does nothing. Off by default: the recordings are mostly read as text, not put into the video.
        /// </summary>
        public bool RecordingsAtTheirTimes { get; set; }

        /// <summary>The codec of the finished video: H.265 (the usual) or H.264.</summary>
        public FinalVideoCodec VideoCodec { get; set; } = FinalVideoCodec.H265;

        /// <summary>The kind of the audio file that Save the audio offers first: MP3 (the usual) or WAV.</summary>
        public AudioFileFormat AudioFormat { get; set; } = AudioFileFormat.Mp3;

        /// <summary>Where the words are heard: on this computer (the usual) or by OpenAI or Gemini, with the key of the person.</summary>
        public HearingService HearWith { get; set; } = HearingService.Local;

        /// <summary>
        /// The quality of the picture of the finished video (the CRF of x264: lower is better and bigger; H.265 is made with <see cref="VideoRecoder.H265Crf"/> of this, which looks the same). Not in the window,
        /// but kept: change it in the file if 20 is not what you want.
        /// </summary>
        public int VideoCrf { get; set; } = 20;

        /// <summary>FilmCraft's program, when the person picked it (empty: it is looked for in the usual places).</summary>
        public string FilmCraftPath { get; set; } = "";

        /// <summary>The microphone the voice is recorded with (what Windows calls it, see <see cref="MicrophoneInfo.Id"/>); empty for the one Windows uses.</summary>
        public string Microphone { get; set; } = "";

        /// <summary>How loud the video's own sound is in the small player (0 to 100), while a voice is recorded and when the video is watched: separate from the recording, which is as loud as it was said.</summary>
        public int VideoVolume { get; set; } = 80;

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
            Engine = new[] { PiperEngine.EngineId, KokoroEngine.EngineId, WindowsVoiceEngine.EngineId, "openai", "gemini" }.Contains(Engine) ? Engine : PiperEngine.EngineId;
            Speed = double.IsFinite(Speed) ? Math.Clamp(Speed, MinSpeed, MaxSpeed) : 1.0;
            OpenAiVoiceModel = CloudModels.Chosen(SpeechService.OpenAi, CloudUse.Voice, OpenAiVoiceModel);
            GeminiVoiceModel = CloudModels.Chosen(SpeechService.Gemini, CloudUse.Voice, GeminiVoiceModel);
            OpenAiHearingModel = CloudModels.Chosen(SpeechService.OpenAi, CloudUse.Hearing, OpenAiHearingModel);
            GeminiHearingModel = CloudModels.Chosen(SpeechService.Gemini, CloudUse.Hearing, GeminiHearingModel);
            OriginalDb = double.IsFinite(OriginalDb) ? Math.Clamp(OriginalDb, -60, 0) : -18;
            LoudnessLufs = double.IsFinite(LoudnessLufs) ? Math.Clamp(LoudnessLufs, -40, 0) : -14;
            VideoCodec = Enum.IsDefined(VideoCodec) ? VideoCodec : FinalVideoCodec.H265;
            AudioFormat = Enum.IsDefined(AudioFormat) ? AudioFormat : AudioFileFormat.Mp3;
            HearWith = Enum.IsDefined(HearWith) ? HearWith : HearingService.Local;
            VideoCrf = Math.Clamp(VideoCrf, 10, 35);
            StepsWidth = Math.Clamp(StepsWidth, 0, 5000);
            SideWidth = Math.Clamp(SideWidth, 0, 5000);
            PreviewHeight = Math.Clamp(PreviewHeight, 0, 5000);
            SpeakersHeight = Math.Clamp(SpeakersHeight, 0, 5000);
            FilmCraftPath ??= "";
            Microphone = (Microphone ?? "").Trim();
            VideoVolume = Math.Clamp(VideoVolume, 0, 100);
            return this;
        }

        public static VoiceOverSettings Load(string path) => SettingsFile.Load(path, (VoiceOverSettings s) => s.Normalized());

        public bool Save(string path) => SettingsFile.Save(path, Normalized());
    }
}
