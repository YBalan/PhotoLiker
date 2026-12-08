using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using PhotoLiker.Shared;

namespace PhotoLiker.VoiceOver
{
    /// <summary>
    /// Step 2 on the Internet: the words of the sound heard by a service of the Internet (OpenAI or Gemini), with the key of the person, instead of by Whisper on this computer.
    /// The sound of the video (or of the separate audio) is sent to the service, which is what the window says before it is used. A long sound is sent in pieces (a service takes a file of only so many MB or minutes):
    /// each piece is cut where the sound is quietest, kept as a small MP3, and its words are put back at their places in time. What differs between the services is the request and the answer, and nothing else:
    /// the key is sent in a header and never in an address, and is taken out of every message.
    /// </summary>
    public abstract class CloudWordRecognizer(string apiKey, HttpClient http, string? ffmpeg, Func<string, string?>? languageCodeOf) : IWordRecognizer
    {
        /// <summary>How long a piece is sent as, at most (a piece of ten minutes is a few MB as MP3, and under every limit of time a service has).</summary>
        internal const double PieceSeconds = 600;

        /// <summary>A sound that is no longer than this is sent whole: cutting off a last piece of a few minutes only makes one request more.</summary>
        internal const double WholeSeconds = 720;

        /// <summary>How far from the place where a piece should end the quietest moment is looked for, in seconds.</summary>
        internal const double SearchSeconds = 20;

        /// <summary>The bit rate of the MP3 that is sent (speech at 16 kHz: all that the service hears is kept).</summary>
        internal const int Kbps = 48;

        /// <summary>The key of the person, for the request of the service only.</summary>
        protected string ApiKey => apiKey;

        public async Task<Transcript> TranscribeAsync(string wavPath, string language, string? prompt, int threads, IProgress<double>? progress, CancellationToken cancellationToken)
        {
            var sound = WavFile.Read(wavPath);
            var pieces = Plan(sound.Samples, sound.SampleRate);
            var words = new List<Word>();
            var asked = string.Equals(language, "auto", StringComparison.OrdinalIgnoreCase) || string.IsNullOrWhiteSpace(language) ? null : language.Trim().ToLowerInvariant();
            var heard = asked;
            progress?.Report(0);

            var folder = Path.Combine(Path.GetTempPath(), "PhotoLikerHear_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);
            try
            {
                for (var i = 0; i < pieces.Count; i++)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    var (start, end) = pieces[i];
                    var from = (int)Math.Round(start * sound.SampleRate);
                    var to = Math.Min(sound.Samples.Length, (int)Math.Round(end * sound.SampleRate));
                    var wav = Path.Combine(folder, $"piece{i}.wav");
                    var mp3 = Path.Combine(folder, $"piece{i}.mp3");
                    WavFile.Write(wav, sound.Samples[from..to], sound.SampleRate);
                    await Mp3Files.EncodeAsync(wav, mp3, ffmpeg, cancellationToken, Kbps).ConfigureAwait(false);

                    // The language the first piece was heard in is the one the others are asked in: a piece that is mostly music would not be taken for another language
                    var answer = await AskAsync(mp3, heard, prompt, cancellationToken).ConfigureAwait(false);
                    heard ??= answer.Language is { Length: > 0 } name ? languageCodeOf?.Invoke(name) ?? name : null;
                    words.AddRange(answer.Words.Select(w => w with { Start = w.Start + start, End = w.End + start }));
                    progress?.Report((i + 1.0) / pieces.Count);
                }
            }
            finally
            {
                try
                {
                    Directory.Delete(folder, recursive: true);
                }
                catch (IOException)
                {
                    // left in the temporary folder
                }
            }

            return new Transcript { Language = heard ?? string.Empty, Duration = sound.Seconds, Words = words };
        }

        /// <summary>
        /// The words of one piece (an MP3 file) heard by the service, and the language it says it heard (as it says it: a name or a code) when it says. <paramref name="language"/> is the code of the language
        /// when it is known (asked for, or heard in the piece before), null when the service is left to hear it; <paramref name="prompt"/> is the names and terms that are likely.
        /// </summary>
        protected abstract Task<(string? Language, List<Word> Words)> AskAsync(string mp3, string? language, string? prompt, CancellationToken cancellationToken);

        /// <summary>
        /// The pieces the sound is sent as, from second to second: the whole of it when it is not long, else pieces of about <see cref="PieceSeconds"/> that end where the sound is quietest near that place
        /// (in a pause between two words, not in a word). A sound with nothing in it (shorter than a fifth of a second) has none.
        /// </summary>
        internal static IReadOnlyList<(double Start, double End)> Plan(float[] samples, int sampleRate)
        {
            var total = (double)samples.Length / sampleRate;
            if (total < 0.2)
                return [];

            if (total <= WholeSeconds)
                return [(0, total)];

            var cuts = new List<double> { 0 };
            var target = PieceSeconds;
            while (total - target > WholeSeconds - PieceSeconds)
            {
                cuts.Add(QuietestNear(samples, sampleRate, target));
                target = cuts[^1] + PieceSeconds;
            }

            cuts.Add(total);
            return [.. cuts.Zip(cuts.Skip(1), (a, b) => (a, b))];
        }

        // The middle of the quietest tenth of a second within SearchSeconds of the place
        private static double QuietestNear(float[] samples, int sampleRate, double seconds)
        {
            var window = Math.Max(1, sampleRate / 10);
            var from = Math.Max(0, (int)((seconds - SearchSeconds) * sampleRate));
            var to = Math.Min(samples.Length - window, (int)((seconds + SearchSeconds) * sampleRate));
            var best = Math.Clamp((int)(seconds * sampleRate), 0, Math.Max(0, samples.Length - window));
            var quietest = double.MaxValue;
            for (var at = from; at <= to; at += Math.Max(1, window / 2))
            {
                var energy = 0.0;
                for (var i = at; i < at + window; i++)
                    energy += (double)samples[i] * samples[i];

                if (energy < quietest)
                {
                    quietest = energy;
                    best = at;
                }
            }

            return (best + window / 2.0) / sampleRate;
        }

        /// <summary>Told, each time the service says "too many requests", how long the program waits before it asks again (the window shows it, so that a long wait is not taken for a hang).</summary>
        public IProgress<TimeSpan>? Waiting { get; set; }

        /// <summary>How the program waits (a test does not).</summary>
        internal Func<TimeSpan, CancellationToken, Task> Delay { get; set; } = Task.Delay;

        /// <summary>
        /// Sends a request and gives the answer of the service whatever it is: a service that is busy (it says "too many requests": waited for as long as it asks, up to eight times) or has a hiccup (and a connection
        /// that fails) is asked again, up to three times; any other answer is the answer. A service that cannot be reached, or does not answer in five minutes, is a failure of the hearing.
        /// </summary>
        protected async Task<(HttpStatusCode Status, string Reason, string Body)> PostAsync(Func<HttpRequestMessage> request, CancellationToken cancellationToken)
        {
            int hiccups = 0, crowded = 0;
            while (true)
            {
                TimeSpan wait;
                try
                {
                    using var message = request();
                    using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                    timeout.CancelAfter(TimeSpan.FromMinutes(5));
                    using var response = await http.SendAsync(message, timeout.Token).ConfigureAwait(false);
                    var body = await response.Content.ReadAsStringAsync(timeout.Token).ConfigureAwait(false);
                    var answer = (response.StatusCode, response.ReasonPhrase ?? string.Empty, body);
                    if (response.IsSuccessStatusCode)
                        return answer;

                    if (response.StatusCode == HttpStatusCode.TooManyRequests)
                    {
                        if (crowded >= BusyService.MaxWaits || BusyService.WaitFor(response, body, crowded) is not { } busy)
                            return answer;

                        crowded++;
                        wait = busy;
                        Waiting?.Report(wait);
                    }
                    else if (response.StatusCode is HttpStatusCode.RequestTimeout or >= HttpStatusCode.InternalServerError && ++hiccups < 3)
                    {
                        wait = TimeSpan.FromSeconds(hiccups);
                    }
                    else
                    {
                        return answer;
                    }
                }
                catch (HttpRequestException ex)
                {
                    if (++hiccups >= 3)
                        throw new VoiceOverException("The transcription service could not be reached: " + Scrub(ex.Message), VoiceOverFailure.AnalysisFailed, ex);
                    wait = TimeSpan.FromSeconds(hiccups);
                }
                catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
                {
                    if (++hiccups >= 3)
                        throw new VoiceOverException("The transcription service did not answer in time.", VoiceOverFailure.AnalysisFailed);
                    wait = TimeSpan.FromSeconds(hiccups);
                }

                await Delay(wait, cancellationToken).ConfigureAwait(false);
            }
        }

        /// <summary>The failure of the hearing that an answer that is no success is, with what the service said (cut short, and with the key taken out).</summary>
        protected VoiceOverException Refused((HttpStatusCode Status, string Reason, string Body) answer) =>
            new($"The transcription service said {(int)answer.Status} {answer.Reason}: {Scrub(Shorten(answer.Body))}", VoiceOverFailure.AnalysisFailed);

        /// <summary>
        /// The words with the punctuation that the text has: the list of words of a service has none ("Hello" and not "Hello,"), the text has all. Each word takes the word of the text that is the same without its
        /// punctuation (looked for among the next few, so that a dash or a number that is written differently does not lose the rest); a word with no match stays as the service wrote it.
        /// </summary>
        internal static List<Word> Punctuated(IReadOnlyList<(string Word, double Start, double End)> timed, string text)
        {
            var tokens = text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
            var cores = tokens.Select(Core).ToArray();
            var words = new List<Word>(timed.Count);
            var next = 0;
            foreach (var (word, start, end) in timed)
            {
                var core = Core(word);
                var found = -1;
                for (var j = next; j < Math.Min(tokens.Length, next + 4) && found < 0; j++)
                {
                    if (core.Length > 0 && cores[j] == core)
                        found = j;
                }

                if (found >= 0)
                    next = found + 1;
                words.Add(new Word(found >= 0 ? tokens[found] : word.Trim(), start, end));
            }

            return words;
        }

        // A word without what is round it that is not a letter or a digit ("(Zlata," is "zlata"), in lower case
        private static string Core(string word)
        {
            var from = 0;
            var to = word.Length;
            while (from < to && !char.IsLetterOrDigit(word[from]))
                from++;
            while (to > from && !char.IsLetterOrDigit(word[to - 1]))
                to--;
            return word[from..to].ToLower(CultureInfo.InvariantCulture);
        }

        private static string Shorten(string text) => text.Length > 300 ? text[..300] + "..." : text;

        /// <summary>The text with the key taken out: a service may say what it was sent.</summary>
        protected string Scrub(string text) => string.IsNullOrEmpty(apiKey) ? text : text.Replace(apiKey, "***", StringComparison.Ordinal);

        public void Dispose()
        {
        }
    }

    /// <summary>
    /// OpenAI's transcription, by a model that gives a time for every word (<c>whisper-1</c> is the only one of theirs that does; another can be picked when there is one). The service takes 25 MB a file, which a piece
    /// of ten minutes is far from; it remembers the last words of a prompt, so the names and terms that are likely are sent as one.
    /// </summary>
    /// <param name="languageCodeOf">The code of a language by the name the service gives it ("russian" is "ru"), null when this program does not know it; null for no way to tell (the name is kept as it is).</param>
    public sealed class OpenAiWordRecognizer(string apiKey, HttpClient http, string? ffmpeg, Func<string, string?>? languageCodeOf = null, string? model = null) : CloudWordRecognizer(apiKey, http, ffmpeg, languageCodeOf)
    {
        /// <summary>The model that is asked: the one that was picked, else the program's own.</summary>
        public string Model { get; } = CloudModels.ToAsk(SpeechService.OpenAi, CloudUse.Hearing, model);

        internal const string Address = "https://api.openai.com/v1/audio/transcriptions";

        /// <summary>The service remembers only the last 224 tokens of a prompt: about this many characters are sent.</summary>
        internal const int PromptCharacters = 700;

        /// <summary>The request for one piece (an MP3 file): the model, the answer with the time of each word, the language when it is known, and the names and terms that are likely.</summary>
        internal HttpRequestMessage Request(string mp3, string? language, string? prompt)
        {
            var form = new MultipartFormDataContent
            {
                { new StringContent(Model), "model" },
                { new StringContent("verbose_json"), "response_format" },
                { new StringContent("word"), "timestamp_granularities[]" },
                { new StringContent("0"), "temperature" },
            };
            if (language is { Length: 2 }) // the service asks for the two letter code
                form.Add(new StringContent(language), "language");
            if (!string.IsNullOrWhiteSpace(prompt))
                form.Add(new StringContent(prompt.Length > PromptCharacters ? prompt[^PromptCharacters..] : prompt), "prompt");

            var file = new ByteArrayContent(File.ReadAllBytes(mp3));
            file.Headers.ContentType = new MediaTypeHeaderValue("audio/mpeg");
            form.Add(file, "file", "sound.mp3");

            var request = new HttpRequestMessage(HttpMethod.Post, Address) { Content = form };
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", ApiKey);
            return request;
        }

        protected override async Task<(string? Language, List<Word> Words)> AskAsync(string mp3, string? language, string? prompt, CancellationToken cancellationToken)
        {
            var answer = await PostAsync(() => Request(mp3, language, prompt), cancellationToken).ConfigureAwait(false);
            if (answer.Status is >= HttpStatusCode.OK and < HttpStatusCode.MultipleChoices)
                return Read(answer.Body);

            // A model that writes the words but not when each is said refuses the form of answer that has the times
            throw answer.Status == HttpStatusCode.BadRequest && answer.Body.Contains("verbose_json", StringComparison.Ordinal) ? NoTimes() : Refused(answer);
        }

        private VoiceOverException NoTimes() =>
            new($"The model {Model} of OpenAI does not say when each word is said, which the lines need. Choose whisper-1 as the model, or hear with another choice.", VoiceOverFailure.AnalysisFailed);

        /// <summary>The words of an answer (<c>verbose_json</c>) and the language the service says it heard (its name, "russian"); an answer that is not one is a failure.</summary>
        internal static (string? Language, List<Word> Words) Read(string json)
        {
            try
            {
                using var document = JsonDocument.Parse(json);
                var root = document.RootElement;
                var text = root.TryGetProperty("text", out var t) && t.ValueKind == JsonValueKind.String ? t.GetString() ?? string.Empty : string.Empty;
                var language = root.TryGetProperty("language", out var l) && l.ValueKind == JsonValueKind.String ? l.GetString() : null;
                var timed = new List<(string Word, double Start, double End)>();
                if (root.TryGetProperty("words", out var list) && list.ValueKind == JsonValueKind.Array)
                {
                    foreach (var item in list.EnumerateArray())
                    {
                        var word = item.GetProperty("word").GetString();
                        if (!string.IsNullOrWhiteSpace(word))
                            timed.Add((word, item.GetProperty("start").GetDouble(), item.GetProperty("end").GetDouble()));
                    }
                }

                // What is only music or noise in brackets, or the credits the model writes for silence, is no speech
                if (WhisperWordRecognizer.Clean(text).Length == 0)
                    return (language, []);

                // Words in the text and no list of words at all: the model does not tell their times, and "nothing was said" would be wrong
                return root.TryGetProperty("words", out _)
                    ? (language, Punctuated(timed, text))
                    : throw new VoiceOverException("The model does not say when each word is said, which the lines need. Choose whisper-1 as the model, or hear with another choice.", VoiceOverFailure.AnalysisFailed);
            }
            catch (Exception ex) when (ex is JsonException or KeyNotFoundException or InvalidOperationException or FormatException)
            {
                throw new VoiceOverException("The transcription service did not answer as it should: " + ex.Message, VoiceOverFailure.AnalysisFailed, ex);
            }
        }
    }
}
