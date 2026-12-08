using System.Runtime.Versioning;
using System.Speech.Synthesis;

namespace PhotoLiker.VoiceOver
{
    /// <summary>A voice that can say a text: which engine has it, what it is called, the language it speaks (a two letter code: "uk", "ru", "en") and, when the engine says so, whether it is a man's or a woman's.</summary>
    public sealed record VoiceInfo(string Engine, string Id, string Title, string Language, string? Gender = null)
    {
        /// <summary>How the voice is kept in a file of settings: the engine and the voice, so that the same name of two engines is not mixed up.</summary>
        public string Key => $"{Engine}:{Id}";

        /// <summary>"male" or "female" when the engine says whether the voice is a man's or a woman's, else empty.</summary>
        public string Sex => Gender is null ? string.Empty : Gender.Contains("female", StringComparison.OrdinalIgnoreCase) ? "female" : Gender.Contains("male", StringComparison.OrdinalIgnoreCase) ? "male" : string.Empty;

        /// <summary>
        /// The name of the voice alone, as it is fit for a name of a file: what the title says without the size of its model ("Ryan (63 MB)" is "Ryan"), the name of the model after a dash ("Lada - Ukrainian TTS" is "Lada")
        /// and the "Microsoft" in front of the voices of Windows.
        /// </summary>
        public string ShortName
        {
            get
            {
                var name = Title;
                if (name.IndexOf(" - ", StringComparison.Ordinal) is > 0 and var dash)
                    name = name[..dash];
                name = System.Text.RegularExpressions.Regex.Replace(name, @"\s*\([^)]*\)\s*$", string.Empty).Trim();
                if (name.StartsWith("Microsoft ", StringComparison.OrdinalIgnoreCase))
                    name = name["Microsoft ".Length..];
                name = ForFileName(name);
                return name.Length > 0 ? name : ForFileName(Id) is { Length: > 0 } id ? id : "voice";
            }
        }

        /// <summary>
        /// The voice as it is written in the names of the files it makes: its name and, when the engine says, its sex: <c>Ryan-male</c>, <c>Zira-female</c>, <c>Alloy</c> (a service that does not say). Two voices of
        /// one script are told apart by it, and a person sees which voice a file was made with.
        /// </summary>
        public string FileLabel => Sex.Length > 0 ? ShortName + "-" + Sex : ShortName;

        // No character a name of a file cannot have, nor the ones this program puts between the parts of a name (a plus joins the voices of a script, brackets are for the number of a track)
        private static string ForFileName(string text)
        {
            var bad = Path.GetInvalidFileNameChars().Concat(new[] { '+', '(', ')' }).ToHashSet();
            var clean = new string([.. text.Where(c => !bad.Contains(c))]);
            return System.Text.RegularExpressions.Regex.Replace(clean, @"\s+", " ").Trim(' ', '.');
        }
    }

    /// <summary>Something that says a text with a voice and writes it as a WAV file: Piper on the processor, the voices of Windows, a speech service of the Internet. A test gives its own.</summary>
    public interface IVoiceEngine
    {
        /// <summary>Short and stable: "piper", "kokoro", "windows", "openai", "gemini".</summary>
        string Id { get; }

        /// <summary>
        /// What the engine is in the name of a file it made: <see cref="Id"/>, and for a service also the model, so that a line is said again when another model is picked and not taken from what the one before said.
        /// </summary>
        string CacheKey => Id;

        /// <summary>The voices that can be used now for a language (a two letter code), best first. Empty when there are none (no voice of that language is installed, no key is given).</summary>
        Task<IReadOnlyList<VoiceInfo>> VoicesAsync(string language, CancellationToken cancellationToken);

        /// <summary>
        /// Says <paramref name="text"/> and writes the WAV file. <paramref name="speed"/> is how fast: 1 is the voice's own pace, 1.2 is a fifth faster.
        /// </summary>
        /// <exception cref="VoiceOverException">The voice could not say it (<see cref="VoiceOverFailure.VoiceFailed"/>), or the engine is not there (<see cref="VoiceOverFailure.ModelMissing"/>).</exception>
        Task SynthesizeAsync(string text, VoiceInfo voice, double speed, string wavPath, CancellationToken cancellationToken);

        /// <summary>
        /// How many characters at the most the engine can say in one go and keep one tone through: a speech service of the Internet reads a text as a whole, so lines of a story said together sound like one story
        /// (see <see cref="LineGroups"/>). 0 (the usual) is an engine that says every line by itself anyway: Piper and the voices of Windows go sentence by sentence, so nothing is gained by joining lines for them.
        /// </summary>
        int JoinCharacters => 0;
    }

    /// <summary>The voices Windows has (SAPI, what Narrator and the old speech features use): nothing to download, but only the languages that were installed (Ukrainian usually is not).</summary>
    public sealed class WindowsVoiceEngine : IVoiceEngine
    {
        public const string EngineId = "windows";

        public string Id => EngineId;

        public Task<IReadOnlyList<VoiceInfo>> VoicesAsync(string language, CancellationToken cancellationToken) => Task.Run(() => Voices(language), cancellationToken);

        public static IReadOnlyList<VoiceInfo> Voices(string language)
        {
            if (!OperatingSystem.IsWindows())
                return [];

            return Installed(language);
        }

        [SupportedOSPlatform("windows")]
        private static IReadOnlyList<VoiceInfo> Installed(string language)
        {
            try
            {
                using var synthesizer = new SpeechSynthesizer();
                return synthesizer.GetInstalledVoices()
                    .Where(v => v.Enabled && string.Equals(v.VoiceInfo.Culture.TwoLetterISOLanguageName, language, StringComparison.OrdinalIgnoreCase))
                    // The older "Desktop" voices of the same name come after the newer ones; a stable order by name otherwise
                    .Select(v => new VoiceInfo(EngineId, v.VoiceInfo.Name, v.VoiceInfo.Name, language.ToLowerInvariant(), v.VoiceInfo.Gender.ToString()))
                    .OrderBy(v => v.Title.Contains("Desktop", StringComparison.OrdinalIgnoreCase))
                    .ThenBy(v => v.Title, StringComparer.OrdinalIgnoreCase)
                    .ToList();
            }
            catch (Exception ex) when (ex is InvalidOperationException or System.Runtime.InteropServices.COMException or PlatformNotSupportedException)
            {
                return [];
            }
        }

        public Task SynthesizeAsync(string text, VoiceInfo voice, double speed, string wavPath, CancellationToken cancellationToken) => Task.Run(() =>
        {
            if (!OperatingSystem.IsWindows())
                throw new VoiceOverException("The voices of Windows are only there on Windows.", VoiceOverFailure.ModelMissing);

            cancellationToken.ThrowIfCancellationRequested();
            Speak(text, voice, speed, wavPath);
        }, cancellationToken);

        [SupportedOSPlatform("windows")]
        private static void Speak(string text, VoiceInfo voice, double speed, string wavPath)
        {
            try
            {
                using var synthesizer = new SpeechSynthesizer();
                synthesizer.SelectVoice(voice.Id);
                // The rate of SAPI is a whole number from -10 to 10, each step about a tenth of the pace; 1 is the voice's own
                synthesizer.Rate = Math.Clamp((int)Math.Round((speed - 1.0) * 10), -10, 10);
                Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(wavPath))!);
                synthesizer.SetOutputToWaveFile(wavPath);
                synthesizer.Speak(text);
            }
            catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or System.Runtime.InteropServices.COMException or IOException)
            {
                throw new VoiceOverException($"The voice {voice.Title} could not say the text: {ex.Message}", VoiceOverFailure.VoiceFailed, ex);
            }
        }
    }
}
