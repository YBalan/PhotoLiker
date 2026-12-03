using PhotoLiker.VoiceOver;

namespace PhotoLikerUI
{
    /// <summary>
    /// What a voice says as an example of itself (the button beside the voice of a speaker): the first words that the speaker says, when the voice would say them in its own language, else a short greeting in the language of the voice.
    /// The greetings are in the language of the voice, not of the window: a voice that has only its own language would read another one with a foreign accent.
    /// </summary>
    internal static class VoiceSamples
    {
        /// <summary>The example is no longer than this many characters (a line is cut at a word): a voice of a service on the Internet charges for what it says.</summary>
        internal const int MaxCharacters = 140;

        private static readonly Dictionary<string, string> Greetings = new(StringComparer.OrdinalIgnoreCase)
        {
            ["en"] = "Hello! This is how my voice sounds.",
            ["uk"] = "Привіт! Ось так звучить мій голос.",
            ["ru"] = "Привет! Вот так звучит мой голос.",
            ["de"] = "Hallo! So klingt meine Stimme.",
            ["fr"] = "Bonjour ! Voici comment sonne ma voix.",
            ["es"] = "¡Hola! Así suena mi voz.",
            ["it"] = "Ciao! Ecco come suona la mia voce.",
            ["pt"] = "Olá! É assim que a minha voz soa.",
            ["pl"] = "Cześć! Tak brzmi mój głos.",
            ["cs"] = "Ahoj! Takhle zní můj hlas.",
            ["nl"] = "Hallo! Zo klinkt mijn stem.",
            ["tr"] = "Merhaba! Sesim böyle çıkıyor.",
        };

        /// <summary>The text of the example of the voice that speaks for <paramref name="speaker"/>, in the language <paramref name="code"/> (the language of the voice).</summary>
        public static string TextFor(Script script, int speaker, string code)
        {
            foreach (var line in script.Lines.Where(l => l.Speaker == speaker))
            {
                // What the voice would say: the translation into its language, or the words of the video when that is the language of the voice (else they would be read in a language the voice does not speak)
                var text = !string.IsNullOrWhiteSpace(line.Spoken) ? line.Spoken
                    : code.Length == 0 || string.Equals(code, script.Language, StringComparison.OrdinalIgnoreCase) ? line.Text
                    : string.Empty;
                text = Shorten(text);
                if (text.Length > 0)
                    return text;
            }

            return Greeting(code);
        }

        /// <summary>A short greeting in the language (English for a language that has none here).</summary>
        public static string Greeting(string code) => Greetings.TryGetValue(code, out var text) ? text : Greetings["en"];

        // The first words, at most MaxCharacters, cut where a sentence ends or else at a word
        private static string Shorten(string text)
        {
            text = string.Join(' ', text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
            if (text.Length <= MaxCharacters)
                return text;

            var cut = text.LastIndexOfAny(['.', '!', '?', '…'], MaxCharacters - 1);
            if (cut < 20)
                cut = text.LastIndexOf(' ', MaxCharacters - 1);
            return cut > 0 ? text[..(text[cut] == ' ' ? cut : cut + 1)].TrimEnd() : text[..MaxCharacters];
        }
    }
}
