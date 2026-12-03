namespace PhotoLiker.VoiceOver
{
    /// <summary>Why a step of the voice-over failed, so that the window can word it for the person (the message of the exception is English and for the log).</summary>
    public enum VoiceOverFailure
    {
        /// <summary>No ffmpeg to run.</summary>
        NoFfmpeg,

        /// <summary>The video has no sound to hear.</summary>
        NoSound,

        /// <summary>ffmpeg could not read the video or write the sound.</summary>
        SoundFailed,

        /// <summary>A model file or a program that a step needs is not there (or is not whole).</summary>
        ModelMissing,

        /// <summary>The speech or speaker models could not work out the sound.</summary>
        AnalysisFailed,

        /// <summary>The translation service did not answer as it should.</summary>
        TranslationFailed,

        /// <summary>A voice could not say a text.</summary>
        VoiceFailed,

        /// <summary>FilmCraft is not installed (or is not where it was said to be).</summary>
        FilmCraftMissing,

        /// <summary>FilmCraft refused a command or could not write the video.</summary>
        FilmCraftFailed,

        /// <summary>A step was asked for before the one it needs was done.</summary>
        NotReady,

        /// <summary>FilmCraft has no decoder for the video (an old camera or a DivX file); it has to be converted first.</summary>
        VideoNotSupported,

        /// <summary>A file of the work could not be written because another program has it open (a player that was used to hear it).</summary>
        FileInUse,

        /// <summary>ffmpeg could not make the picture of the finished video H.265 (the video that FilmCraft wrote is as it was).</summary>
        VideoFailed,
    }

    /// <summary>A step of the voice-over that could not be done, with the reason as a value (see <see cref="VoiceOverFailure"/>).</summary>
    public sealed class VoiceOverException : Exception
    {
        public VoiceOverException(string message, VoiceOverFailure reason, Exception? inner = null)
            : base(message, inner) => Reason = reason;

        public VoiceOverFailure Reason { get; }
    }

    /// <summary>
    /// A chat service declined to answer for the text it was given (its safety rules: not a fault of the connection or of the key, and sometimes a mistake: a talk about repairing a fridge was declined as "bio").
    /// The function that asks the service throws this; the translator then asks for smaller pieces of the text, down to one line, and leaves a line that is still declined untranslated.
    /// </summary>
    public sealed class ServiceDeclinedException(string message, Exception? inner = null) : Exception(message, inner);

    /// <summary>How far a step is: its name, the part of it that is done (0 to 1, or -1 when it cannot tell) and, when there is one, what it is working on.</summary>
    public readonly record struct StepProgress(VoiceOverStep Step, double Fraction, string? Detail = null);

    /// <summary>The steps of the work, in the order they are done.</summary>
    public enum VoiceOverStep
    {
        /// <summary>The sound of the video, as 16 kHz mono.</summary>
        Sound,

        /// <summary>The words, with their times.</summary>
        Transcribe,

        /// <summary>Who speaks when.</summary>
        Speakers,

        /// <summary>The words and the speakers put together.</summary>
        Script,

        /// <summary>The text in another language.</summary>
        Translate,

        /// <summary>The voice, one phrase at a time.</summary>
        Voice,

        /// <summary>The voice track and the subtitles.</summary>
        Track,

        /// <summary>The finished video.</summary>
        Video,
    }
}
