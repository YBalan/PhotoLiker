using System.Reflection;

namespace PhotoLiker.VoiceOver
{
    /// <summary>Turns a text into the phonemes the Kokoro model reads: the sounds of the words in the notation it was trained with (a stress mark before a vowel, the punctuation kept for the pauses).</summary>
    internal interface IKokoroPhonemizer
    {
        /// <summary>The phonemes of a text in a language ("en-us", "en-gb", "fr-fr", "es", "it").</summary>
        string Phonemize(string text, string language);
    }

    /// <summary>
    /// The phonemizer of MisakiSharp (Apache-2.0), the C# port of misaki, which is the phonemizer Kokoro was trained with: a dictionary of English words (with the part of speech, so that "read" and "lead" are said
    /// as they are meant), numbers and money said in words, and for French, Spanish and Italian a table of what a speech synthesizer makes of each word. No Python and no espeak, nothing native.
    /// <para>
    /// The library is not part of the program: it is 69 MB because it carries the dictionaries of Chinese and Japanese too, so it is downloaded with the voices (see <see cref="KokoroCatalog"/>) and
    /// loaded from where it was put, and called by name here, so that the program builds and runs without it.
    /// </para>
    /// </summary>
    internal sealed class MisakiPhonemizer : IKokoroPhonemizer
    {
        private readonly Assembly _library;
        private readonly Dictionary<string, (object Instance, MethodInfo Method, bool Pair)> _made = new(StringComparer.Ordinal);
        private readonly object _gate = new();

        /// <exception cref="VoiceOverException">The file is not there or is not the library (<see cref="VoiceOverFailure.ModelMissing"/>).</exception>
        internal MisakiPhonemizer(string libraryPath)
        {
            if (!File.Exists(libraryPath))
                throw new VoiceOverException("The phonemizer of the Kokoro voices is not downloaded.", VoiceOverFailure.ModelMissing);

            try
            {
                _library = Assembly.LoadFrom(Path.GetFullPath(libraryPath));
            }
            catch (Exception ex) when (ex is BadImageFormatException or FileLoadException or IOException)
            {
                throw new VoiceOverException($"The phonemizer of the Kokoro voices could not be loaded: {ex.Message}", VoiceOverFailure.ModelMissing, ex);
            }
        }

        public string Phonemize(string text, string language)
        {
            lock (_gate)
            {
                try
                {
                    var (instance, method, pair) = Instance(language);
                    var result = method.Invoke(instance, [text]);
                    // The English phonemizer answers with the phonemes and the words they are of (a tuple), the others with the phonemes alone
                    return (pair ? result?.GetType().GetField("Item1")?.GetValue(result) as string : result as string) ?? string.Empty;
                }
                catch (TargetInvocationException ex) when (ex.InnerException is not null)
                {
                    throw new VoiceOverException($"The phonemizer could not read the text: {ex.InnerException.Message}", VoiceOverFailure.VoiceFailed, ex.InnerException);
                }
            }
        }

        private (object Instance, MethodInfo Method, bool Pair) Instance(string language)
        {
            if (_made.TryGetValue(language, out var known))
                return known;

            (object, MethodInfo, bool) made;
            if (language.StartsWith("en", StringComparison.Ordinal))
            {
                var type = _library.GetType("MisakiSharp.EnglishG2P") ?? throw Missing("EnglishG2P");
                var constructor = type.GetConstructors().OrderByDescending(c => c.GetParameters().Length).First();
                // Every other setting is left as the library has it
                var arguments = constructor.GetParameters().Select(p => p.Name == "british" ? language == "en-gb" : p.HasDefaultValue ? p.DefaultValue : null).ToArray();
                made = (constructor.Invoke(arguments), type.GetMethod("Phonemize", [typeof(string)]) ?? throw Missing("EnglishG2P.Phonemize"), true);
            }
            else
            {
                var type = _library.GetType("MisakiSharp.EspeakG2P") ?? throw Missing("EspeakG2P");
                var constructor = type.GetConstructor([typeof(string)]) ?? throw Missing("EspeakG2P(string)");
                made = (constructor.Invoke([language]), type.GetMethod("Phonemize", [typeof(string)]) ?? throw Missing("EspeakG2P.Phonemize"), false);
            }

            _made[language] = made;
            return made;
        }

        private static VoiceOverException Missing(string what) =>
            new($"The phonemizer that was downloaded is not the one that was tested ({what} is not in it).", VoiceOverFailure.ModelMissing);
    }
}
