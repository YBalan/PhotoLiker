using System.Globalization;
using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace PhotoLiker.VoiceOver
{
    /// <summary>
    /// Step 2 heard by a transcription model of Gemini (<c>gemini-3.5-transcribe</c>, which can give a time for every word, unless another is picked), with the Gemini key of the person. The MP3 of a piece goes inside the request (a piece of ten minutes
    /// is a few MB; the service takes 100 MB, but only 30 minutes of sound when it is asked for the time of every word). Three things are different from OpenAI: the words are asked with the verbatim mode, in which the service takes
    /// no list of names and terms (the names the person gave are used by the AI correction later, not here); the request asks the service not to keep it (<c>store</c> is true unless it is said, and the service
    /// keeps the sound for weeks); and the service does not always say which language it heard, so a language it did not name is told from the words (see <see cref="GuessLanguage"/>).
    /// </summary>
    /// <param name="languageCodeOf">The code of a language by the name the service gives it ("russian" is "ru"), null when this program does not know it; null for no way to tell (the name is kept as it is).</param>
    public sealed class GeminiWordRecognizer(string apiKey, HttpClient http, string? ffmpeg, Func<string, string?>? languageCodeOf = null, string? model = null) : CloudWordRecognizer(apiKey, http, ffmpeg, languageCodeOf)
    {
        /// <summary>The model that is asked: the one that was picked, else the program's own.</summary>
        public string Model { get; } = CloudModels.ToAsk(SpeechService.Gemini, CloudUse.Hearing, model);

        internal const string Address = "https://generativelanguage.googleapis.com/v1beta/interactions";

        /// <summary>The form of the request and the answer the service is asked for (the service changes them from one revision to the next).</summary>
        internal const string Revision = "2026-05-20";

        /// <summary>The request for one piece (the bytes of an MP3 file): the sound, the time of every word, the language when it is known, and no keeping of it.</summary>
        internal HttpRequestMessage Request(byte[] mp3, string? language)
        {
            var transcription = new JsonObject
            {
                ["mode"] = new JsonObject { ["type"] = "verbatim", ["timestamp_granularities"] = new JsonArray("word") },
            };
            if (language is { Length: > 0 })
                transcription["language_codes"] = new JsonArray(language);

            var body = new JsonObject
            {
                ["model"] = Model,
                ["input"] = new JsonArray(new JsonObject { ["type"] = "audio", ["data"] = Convert.ToBase64String(mp3), ["mime_type"] = "audio/mpeg" }),
                ["generation_config"] = new JsonObject { ["transcription_config"] = transcription },
                ["store"] = false,
            };

            var request = new HttpRequestMessage(HttpMethod.Post, Address) { Content = new StringContent(body.ToJsonString(), Encoding.UTF8, "application/json") };
            request.Headers.Add("x-goog-api-key", ApiKey);
            request.Headers.Add("Api-Revision", Revision);
            return request;
        }

        protected override async Task<(string? Language, List<Word> Words)> AskAsync(string mp3, string? language, string? prompt, CancellationToken cancellationToken)
        {
            var bytes = await File.ReadAllBytesAsync(mp3, cancellationToken).ConfigureAwait(false);
            var answer = await PostAsync(() => Request(bytes, language), cancellationToken).ConfigureAwait(false);

            // A refusal of the request as it is made may be the code of the language, as this program writes it ("uk"): asked once more, with the service left to hear the language
            if (answer.Status == HttpStatusCode.BadRequest && language is { Length: > 0 })
                answer = await PostAsync(() => Request(bytes, null), cancellationToken).ConfigureAwait(false);
            if (answer.Status is < HttpStatusCode.OK or >= HttpStatusCode.MultipleChoices)
                throw Refused(answer);

            var (heard, words, text) = ReadWithText(answer.Body);
            if (language is not null || words.Count == 0)
                return (heard, words);

            // The language is what the next pieces are asked in and what the translation goes from: a guess that is not sure is not made
            var code = heard ?? GuessLanguage(text);
            return code is null
                ? throw new VoiceOverException("Gemini did not say which language it heard. Choose the language of the talk in the language box above, instead of letting it be detected, and hear it again.", VoiceOverFailure.AnalysisFailed)
                : (code, words);
        }

        /// <summary>The words of an answer and the language the service says it heard, when it says; an answer that is not one is a failure.</summary>
        internal static (string? Language, List<Word> Words) Read(string json)
        {
            var (language, words, _) = ReadWithText(json);
            return (language, words);
        }

        private static (string? Language, List<Word> Words, string Text) ReadWithText(string json)
        {
            try
            {
                using var document = JsonDocument.Parse(json);
                if (document.RootElement.ValueKind == JsonValueKind.Object && document.RootElement.TryGetProperty("error", out var error) && error.ValueKind == JsonValueKind.Object)
                    throw new InvalidOperationException(error.TryGetProperty("message", out var message) && message.ValueKind == JsonValueKind.String ? message.GetString() : "an error");

                var text = new StringBuilder();
                var timed = new List<(string Word, double Start, double End)>();
                string? language = null;
                Walk(document.RootElement, text, timed, ref language);

                var all = text.ToString().Trim();
                // What is only music or noise in brackets, or the credits the model writes for silence, is no speech
                if (WhisperWordRecognizer.Clean(all).Length == 0)
                    return (language, [], all);

                // Words in the text and none with a time: the model does not tell their times, and "nothing was said" would be wrong
                return timed.Count > 0
                    ? (language, Punctuated(timed, all), all)
                    : throw new VoiceOverException("The model does not say when each word is said, which the lines need. Choose gemini-3.5-transcribe as the model, or hear with another choice.", VoiceOverFailure.AnalysisFailed);
            }
            catch (Exception ex) when (ex is JsonException or KeyNotFoundException or InvalidOperationException or FormatException)
            {
                throw new VoiceOverException("The transcription service did not answer as it should: " + ex.Message, VoiceOverFailure.AnalysisFailed, ex);
            }
        }

        // The answer is a list of steps, each with pieces of content; the text is in the pieces of the type "text", and the words with their times are the "word_info" notes of them.
        // Found wherever they are, so that a form of the answer that is not quite the one expected is read too
        private static void Walk(JsonElement element, StringBuilder text, List<(string Word, double Start, double End)> timed, ref string? language)
        {
            switch (element.ValueKind)
            {
                case JsonValueKind.Array:
                    foreach (var item in element.EnumerateArray())
                        Walk(item, text, timed, ref language);
                    break;

                case JsonValueKind.Object:
                    var type = element.TryGetProperty("type", out var t) && t.ValueKind == JsonValueKind.String ? t.GetString() : null;
                    if (type == "word_info")
                    {
                        var word = element.GetProperty("text").GetString();
                        if (!string.IsNullOrWhiteSpace(word))
                            timed.Add((word, Seconds(element.GetProperty("start_offset")), Seconds(element.GetProperty("end_offset"))));
                        return;
                    }

                    if (type == "text" && element.TryGetProperty("text", out var piece) && piece.ValueKind == JsonValueKind.String)
                        text.Append(text.Length > 0 ? " " : string.Empty).Append(piece.GetString());

                    foreach (var property in element.EnumerateObject())
                    {
                        if (language is null && property.Value.ValueKind == JsonValueKind.String && property.Name is "language_code" or "language" or "languageCode")
                            language = Code(property.Value.GetString());
                        else if (property.Value.ValueKind is JsonValueKind.Object or JsonValueKind.Array)
                            Walk(property.Value, text, timed, ref language);
                    }

                    break;
            }
        }

        // "0.100s" (a length of time as the service writes it), or a plain number of seconds
        private static double Seconds(JsonElement value) =>
            value.ValueKind == JsonValueKind.Number
                ? value.GetDouble()
                : double.Parse((value.GetString() ?? throw new FormatException("a time that is not there")).TrimEnd('s', 'S'), NumberStyles.Float, CultureInfo.InvariantCulture);

        // "uk-UA" is "uk"; a name ("ukrainian") is left to the program to tell
        private static string? Code(string? language)
        {
            if (string.IsNullOrWhiteSpace(language))
                return null;

            return language.Trim().Split('-', '_')[0].ToLowerInvariant();
        }

        /// <summary>
        /// The language of a text that the service did not name: Ukrainian or Russian by the letters only they have, and the languages of their own scripts (Korean, Japanese, Chinese, Arabic, Hebrew, Greek); English when
        /// the words are mostly the little words of English. Null when it is not sure (a text in the Latin script that is not English could be any of twenty languages): the person is asked to choose the language.
        /// </summary>
        internal static string? GuessLanguage(string text)
        {
            int cyrillic = 0, latin = 0, hangul = 0, kana = 0, han = 0, arabic = 0, hebrew = 0, greek = 0;
            bool ukrainian = false, russian = false;
            foreach (var c in text)
            {
                if (!char.IsLetter(c))
                    continue;

                switch (c)
                {
                    case >= 'Ѐ' and <= 'ӿ':
                        cyrillic++;
                        ukrainian |= "іїєґІЇЄҐ".Contains(c);
                        russian |= "ыэъЫЭЪ".Contains(c);
                        break;
                    case >= '가' and <= '힯' or >= 'ᄀ' and <= 'ᇿ':
                        hangul++;
                        break;
                    case >= '぀' and <= 'ヿ':
                        kana++;
                        break;
                    case >= '一' and <= '鿿':
                        han++;
                        break;
                    case >= '؀' and <= 'ۿ':
                        arabic++;
                        break;
                    case >= '֐' and <= '׿':
                        hebrew++;
                        break;
                    case >= 'Ͱ' and <= 'Ͽ':
                        greek++;
                        break;
                    case >= 'A' and <= 'z' or >= 'À' and <= 'ɏ':
                        latin++;
                        break;
                }
            }

            var most = new[] { cyrillic, latin, hangul, kana, han, arabic, hebrew, greek }.Max();
            if (most == 0)
                return null;
            if (most == cyrillic)
                return ukrainian && !russian ? "uk" : russian && !ukrainian ? "ru" : null;
            if (most == hangul)
                return "ko";
            if (most == kana || (most == han && kana > 0))
                return "ja";
            if (most == han)
                return "zh";
            if (most == arabic)
                return "ar";
            if (most == hebrew)
                return "he";
            if (most == greek)
                return "el";

            var tokens = text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).Select(w => w.Trim('.', ',', '!', '?', ';', ':', '"', '\'', '(', ')').ToLowerInvariant()).ToArray();
            var little = tokens.Count(w => EnglishLittleWords.Contains(w));
            return tokens.Length >= 3 && little * 4 >= tokens.Length ? "en" : null;
        }

        private static readonly HashSet<string> EnglishLittleWords =
        [
            "the", "and", "is", "are", "was", "were", "of", "to", "in", "it", "that", "this", "you", "i", "we", "he", "she", "they", "for", "on", "with", "have", "has", "not", "but", "so", "what", "be", "do", "at",
        ];
    }
}
