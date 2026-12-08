using System.Net.Http.Headers;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace PhotoLiker.VoiceOver
{
    /// <summary>What a model of a speech service is asked to do in this program.</summary>
    public enum CloudUse
    {
        /// <summary>Say the lines (step 6).</summary>
        Voice,

        /// <summary>Hear the words and when each is said (step 2).</summary>
        Hearing,
    }

    /// <summary>
    /// The models of the speech services. A service retires its models every year or two (the voices OpenAI and Gemini had in 2026 are shut down within months of each other), so no model is fixed: the window has a
    /// box where one is picked from the list the service gives, or typed. Only a model the person picked is kept in the settings, so that a later version of the program can change its own choice for everyone else.
    /// </summary>
    public static partial class CloudModels
    {
        private const string Models = "https://api.openai.com/v1/models";
        private const string GeminiModels = "https://generativelanguage.googleapis.com/v1beta/models?pageSize=1000";

        /// <summary>The longest name of a model that is taken.</summary>
        private const int LongestName = 100;

        /// <summary>The model that is used when the person has picked none.</summary>
        public static string Default(SpeechService service, CloudUse use) => Known(service, use)[0];

        /// <summary>The models that were known to work when this was written, the default first: what the box offers before the service has been asked.</summary>
        public static IReadOnlyList<string> Known(SpeechService service, CloudUse use) => (service, use) switch
        {
            (SpeechService.OpenAi, CloudUse.Voice) => ["gpt-realtime-2.1-mini", "gpt-realtime-2.1"],
            (SpeechService.Gemini, CloudUse.Voice) => ["gemini-3.8-flash-tts", "gemini-3.8-flash-lite-tts"],
            (SpeechService.OpenAi, CloudUse.Hearing) => ["whisper-1"],
            _ => ["gemini-3.5-transcribe"],
        };

        /// <summary>Whether a text can be the name of a model: letters, digits and . - _ : / only (it goes into an address).</summary>
        public static bool IsName(string? name) =>
            !string.IsNullOrEmpty(name) && name.Length <= LongestName && char.IsAsciiLetterOrDigit(name[0]) && name.All(c => char.IsAsciiLetterOrDigit(c) || c is '.' or '-' or '_' or ':' or '/');

        /// <summary>What is kept for what the person picked or typed: the name, or nothing when it is the program's own choice (or is no name).</summary>
        public static string Chosen(SpeechService service, CloudUse use, string? typed)
        {
            var name = (typed ?? string.Empty).Trim();
            return IsName(name) && !name.Equals(Default(service, use), StringComparison.Ordinal) ? name : string.Empty;
        }

        /// <summary>The model to ask: the one that was picked, else the default.</summary>
        public static string ToAsk(SpeechService service, CloudUse use, string? picked) => Chosen(service, use, picked) is { Length: > 0 } name ? name : Default(service, use);

        /// <summary>Whether a model of a service's list is one the program can use for this. A name that is new to the program is taken when it looks like one: the box is there for the models that come later.</summary>
        internal static bool Fits(SpeechService service, CloudUse use, string id)
        {
            bool Has(string part) => id.Contains(part, StringComparison.OrdinalIgnoreCase);

            if (service == SpeechService.Gemini)
                return use == CloudUse.Voice ? Has("tts") : Has("transcribe");

            if (use == CloudUse.Voice)
                return Has("tts") || (CloudSpeechEngine.IsLive(id) && !Has("whisper") && !Has("translate") && !Has("transcribe") && !AnswersInsteadOfReading().IsMatch(id));

            // OpenAI's newer transcription models write the words but not when each is said (tried: gpt-transcribe refuses the request for it), and the live ones take no file
            return (Has("whisper") || Has("transcribe")) && !Has("realtime") && !Has("live") && !id.StartsWith("gpt-4o", StringComparison.OrdinalIgnoreCase) && !id.Equals("gpt-transcribe", StringComparison.OrdinalIgnoreCase);
        }

        // The first live models answer a question that is a line of the script instead of reading it (tried in December 2026): they are not offered
        [GeneratedRegex(@"^gpt-realtime(-mini|-1\.5)?(-\d{4}-\d{2}-\d{2})?$", RegexOptions.IgnoreCase)]
        private static partial Regex AnswersInsteadOfReading();

        /// <summary>The models the service has now for this, for the key of the person (asking costs nothing): the known ones first, then the others by name.</summary>
        /// <exception cref="VoiceOverException">The service did not give a list (<see cref="VoiceOverFailure.VoiceFailed"/>).</exception>
        public static async Task<IReadOnlyList<string>> ListAsync(SpeechService service, CloudUse use, string apiKey, HttpClient http, CancellationToken cancellationToken)
        {
            try
            {
                using var request = new HttpRequestMessage(HttpMethod.Get, service == SpeechService.OpenAi ? Models : GeminiModels);
                if (service == SpeechService.OpenAi)
                    request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", apiKey);
                else
                    request.Headers.Add("x-goog-api-key", apiKey);

                using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                timeout.CancelAfter(TimeSpan.FromSeconds(30));
                using var response = await http.SendAsync(request, timeout.Token).ConfigureAwait(false);
                if (!response.IsSuccessStatusCode)
                    throw new VoiceOverException($"The service said {(int)response.StatusCode} {response.ReasonPhrase} when asked for its models.", VoiceOverFailure.VoiceFailed);

                using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync(timeout.Token).ConfigureAwait(false));
                var (list, name) = service == SpeechService.OpenAi ? ("data", "id") : ("models", "name");
                var had = document.RootElement.GetProperty(list).EnumerateArray()
                    .Select(m => m.GetProperty(name).GetString() ?? string.Empty)
                    .Select(id => id.StartsWith("models/", StringComparison.OrdinalIgnoreCase) ? id["models/".Length..] : id)
                    .Where(id => IsName(id) && Fits(service, use, id))
                    .Distinct(StringComparer.Ordinal)
                    .ToList();

                var known = Known(service, use).Where(k => had.Contains(k, StringComparer.Ordinal)).ToList();
                return [.. known, .. had.Except(known, StringComparer.Ordinal).Order(StringComparer.Ordinal)];
            }
            catch (Exception ex) when (ex is HttpRequestException or JsonException or KeyNotFoundException or InvalidOperationException || (ex is OperationCanceledException && !cancellationToken.IsCancellationRequested))
            {
                throw new VoiceOverException("The service did not give its models.", VoiceOverFailure.VoiceFailed, ex);
            }
        }
    }
}
