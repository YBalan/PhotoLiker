using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using PhotoLiker.Shared;

namespace PhotoLiker.VoiceOver
{
    /// <summary>The speech services that can say a text: the two that have a voice for it among those whose keys the program keeps (Claude has none).</summary>
    public enum SpeechService
    {
        OpenAi,
        Gemini,
    }

    /// <summary>
    /// A voice of a speech service of the Internet (OpenAI, Gemini), with the key of the person. The text of each phrase is sent to the service, which is what the window says before it is used.
    /// One place knows each service's request: the key is sent in a header and never in an address, and is taken out of every message. The voices are the service's own (they speak many languages). The model is
    /// the one the person picked or the program's own (<see cref="CloudModels"/>), because services retire their models. OpenAI has two ways to be asked, told by the name of the model: its live models
    /// (<c>gpt-realtime-…</c>) say a text over a live connection (<see cref="LiveSpeech"/>), the others by one request for a file.
    /// </summary>
    public sealed class CloudSpeechEngine(SpeechService service, string apiKey, string model, HttpClient http) : IVoiceEngine
    {
        public static string DefaultModel(SpeechService service) => CloudModels.Default(service, CloudUse.Voice);

        /// <summary>Whether a model of OpenAI is a live one, that is asked over a live connection and not for a file.</summary>
        public static bool IsLive(string model) => model.StartsWith("gpt-realtime", StringComparison.OrdinalIgnoreCase);

        /// <summary>How many times a live model is asked for a text before it is given up as not reading it.</summary>
        private const int Readings = 3;

        internal const string OpenAiSpeech = "https://api.openai.com/v1/audio/speech";
        internal const string GeminiBase = "https://generativelanguage.googleapis.com/v1beta/models";
        private const int GeminiSampleRate = 24000;

        private static readonly string[] OpenAiVoices = ["alloy", "ash", "ballad", "coral", "echo", "fable", "nova", "onyx", "sage", "shimmer"];
        private static readonly string[] LiveVoices = ["alloy", "ash", "ballad", "coral", "echo", "sage", "shimmer", "verse", "marin", "cedar"];
        private static readonly string[] GeminiVoices = ["Kore", "Puck", "Zephyr", "Charon", "Aoede", "Fenrir", "Leda", "Orus", "Callirrhoe", "Algenib"];

        private bool Live => service == SpeechService.OpenAi && IsLive(model);

        public string Id => service == SpeechService.OpenAi ? "openai" : "gemini";

        // Another model says a line differently: what one said is not taken for what another would say
        public string CacheKey => Id + ":" + model;

        // Both read a text as a whole, with the tone going on from a sentence to the next. Gemini keeps its voice for less of a long text (it drifts), so it is given less at a time
        public int JoinCharacters => service == SpeechService.OpenAi ? 600 : 400;

        public Task<IReadOnlyList<VoiceInfo>> VoicesAsync(string language, CancellationToken cancellationToken) => Task.FromResult<IReadOnlyList<VoiceInfo>>(
            [.. (service == SpeechService.Gemini ? GeminiVoices : Live ? LiveVoices : OpenAiVoices).Select(v => new VoiceInfo(Id, v, char.ToUpperInvariant(v[0]) + v[1..], language.ToLowerInvariant()))]);

        /// <summary>How a live connection is made (a test gives one that answers instead of the Internet).</summary>
        public Func<Uri, string, CancellationToken, Task<ILiveConnection>> Connect { get; set; } = WebSocketConnection.OpenAsync;

        internal HttpRequestMessage Request(string text, VoiceInfo voice, double speed)
        {
            if (service == SpeechService.OpenAi)
            {
                var body = new JsonObject { ["model"] = model, ["input"] = text, ["voice"] = voice.Id, ["response_format"] = "wav", ["speed"] = Math.Clamp(speed, 0.25, 4.0) };
                var request = new HttpRequestMessage(HttpMethod.Post, OpenAiSpeech) { Content = new StringContent(body.ToJsonString(), Encoding.UTF8, "application/json") };
                request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", apiKey);
                return request;
            }

            var gemini = new JsonObject
            {
                ["contents"] = new JsonArray(new JsonObject { ["parts"] = new JsonArray(new JsonObject { ["text"] = text }) }),
                ["generationConfig"] = new JsonObject
                {
                    ["responseModalities"] = new JsonArray("AUDIO"),
                    ["speechConfig"] = new JsonObject { ["voiceConfig"] = new JsonObject { ["prebuiltVoiceConfig"] = new JsonObject { ["voiceName"] = voice.Id } } },
                },
            };
            var geminiRequest = new HttpRequestMessage(HttpMethod.Post, $"{GeminiBase}/{Uri.EscapeDataString(model)}:generateContent") { Content = new StringContent(gemini.ToJsonString(), Encoding.UTF8, "application/json") };
            geminiRequest.Headers.Add("x-goog-api-key", apiKey);
            return geminiRequest;
        }

        /// <summary>
        /// Told, each time the service says "too many requests", how long the engine waits before it asks again (a key allows only so many requests in a minute, and a voice of every line is a request each).
        /// The window shows it, so that a long wait is not taken for a hang.
        /// </summary>
        public IProgress<TimeSpan>? Waiting { get; set; }

        /// <summary>How the engine waits (a test does not).</summary>
        internal Func<TimeSpan, CancellationToken, Task> Delay { get; set; } = Task.Delay;

        public async Task SynthesizeAsync(string text, VoiceInfo voice, double speed, string wavPath, CancellationToken cancellationToken)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(wavPath))!);
            if (Live)
            {
                await SayLiveAsync(text, voice, speed, wavPath, cancellationToken).ConfigureAwait(false);
                return;
            }

            int hiccups = 0, crowded = 0;
            while (true)
            {
                TimeSpan wait;
                try
                {
                    using var request = Request(text, voice, speed);
                    using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                    timeout.CancelAfter(TimeSpan.FromMinutes(2));
                    using var response = await http.SendAsync(request, timeout.Token).ConfigureAwait(false);
                    if (response.IsSuccessStatusCode)
                    {
                        await SaveAsync(response, wavPath, timeout.Token).ConfigureAwait(false);
                        return;
                    }

                    var said = await response.Content.ReadAsStringAsync(timeout.Token).ConfigureAwait(false);
                    if (response.StatusCode == HttpStatusCode.TooManyRequests)
                    {
                        // Too many requests for a minute: the service says when to come back, and the phrase waits for that (as often as it takes), unless there is no quota left at all
                        if (crowded >= BusyService.MaxWaits || BusyService.WaitFor(response, said, crowded) is not { } busy)
                            throw Refused(response, said);

                        crowded++;
                        wait = busy;
                        Waiting?.Report(wait);
                    }
                    else if (response.StatusCode is HttpStatusCode.RequestTimeout or >= HttpStatusCode.InternalServerError && ++hiccups < 3)
                    {
                        wait = TimeSpan.FromSeconds(hiccups); // the service has a hiccup: asked again
                    }
                    else
                    {
                        throw Refused(response, said);
                    }
                }
                catch (HttpRequestException ex)
                {
                    if (++hiccups >= 3)
                        throw new VoiceOverException("The speech service could not be reached: " + Scrub(ex.Message), VoiceOverFailure.VoiceFailed, ex);
                    wait = TimeSpan.FromSeconds(hiccups);
                }
                catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
                {
                    if (++hiccups >= 3)
                        throw new VoiceOverException("The speech service did not answer in time.", VoiceOverFailure.VoiceFailed);
                    wait = TimeSpan.FromSeconds(hiccups);
                }

                await Delay(wait, cancellationToken).ConfigureAwait(false);
            }
        }

        // A text said by a live model: one connection a text. A busy service is waited for and a hiccup asked again, as with a request; and a model that did not read the text as it is written (it answered
        // it, or left words out) is asked again, and after a few tries it is a failure: what is not in the script must never be put into the video
        private async Task SayLiveAsync(string text, VoiceInfo voice, double speed, string wavPath, CancellationToken cancellationToken)
        {
            int hiccups = 0, crowded = 0, misread = 0;
            while (true)
            {
                TimeSpan wait;
                try
                {
                    using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                    timeout.CancelAfter(TimeSpan.FromMinutes(2));
                    byte[] sound;
                    string said;
                    await using (var connection = await Connect(LiveSpeech.Address(model), apiKey, timeout.Token).ConfigureAwait(false))
                        (sound, said) = await LiveSpeech.SayAsync(connection, text, voice.Id, speed, timeout.Token).ConfigureAwait(false);

                    if (sound.Length < 2)
                        throw new VoiceOverException("The speech service sent no sound.", VoiceOverFailure.VoiceFailed);

                    if (!LiveSpeech.IsReadingOf(text, said))
                    {
                        if (++misread < Readings)
                            continue;

                        throw new VoiceOverException($"The voice of {model} did not read this as it is written: \"{Shorten(text)}\". It said: \"{Shorten(said)}\". Change the words a little, or choose another model.", VoiceOverFailure.VoiceFailed);
                    }

                    SaveSamples(sound, LiveSpeech.SampleRate, wavPath);
                    return;
                }
                catch (LiveRefusalException ex) when (ex.Code.Contains("rate_limit", StringComparison.OrdinalIgnoreCase) || ex.Code.Contains("quota", StringComparison.OrdinalIgnoreCase))
                {
                    if (crowded >= BusyService.MaxWaits || BusyService.WaitFor((RetryConditionHeaderValue?)null, ex.Code + " " + ex.Message, crowded) is not { } busy)
                        throw new VoiceOverException("The speech service said: " + Scrub(Shorten(ex.Message)), VoiceOverFailure.VoiceFailed, ex);

                    crowded++;
                    wait = busy;
                    Waiting?.Report(wait);
                }
                catch (LiveRefusalException ex)
                {
                    if (!ex.Code.Contains("server_error", StringComparison.OrdinalIgnoreCase) || ++hiccups >= 3)
                        throw new VoiceOverException("The speech service said: " + Scrub(Shorten(ex.Message)), VoiceOverFailure.VoiceFailed, ex);

                    wait = TimeSpan.FromSeconds(hiccups);
                }
                catch (LiveConnectionException ex) when (ex.Status == HttpStatusCode.TooManyRequests)
                {
                    if (crowded >= BusyService.MaxWaits || BusyService.WaitFor(ex.RetryAfter, string.Empty, crowded) is not { } busy)
                        throw new VoiceOverException("The speech service said 429 Too Many Requests.", VoiceOverFailure.VoiceFailed, ex);

                    crowded++;
                    wait = busy;
                    Waiting?.Report(wait);
                }
                catch (LiveConnectionException ex) when (ex.Status is { } status && status != HttpStatusCode.RequestTimeout && status < HttpStatusCode.InternalServerError)
                {
                    throw new VoiceOverException($"The speech service said {(int)status} {status}{(status == HttpStatusCode.Unauthorized ? ": the key was not accepted" : string.Empty)}.", VoiceOverFailure.VoiceFailed, ex);
                }
                catch (Exception ex) when (ex is LiveConnectionException or System.Net.WebSockets.WebSocketException or IOException or HttpRequestException)
                {
                    if (++hiccups >= 3)
                        throw new VoiceOverException("The speech service could not be reached: " + Scrub(ex.Message), VoiceOverFailure.VoiceFailed, ex);
                    wait = TimeSpan.FromSeconds(hiccups);
                }
                catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
                {
                    if (++hiccups >= 3)
                        throw new VoiceOverException("The speech service did not answer in time.", VoiceOverFailure.VoiceFailed);
                    wait = TimeSpan.FromSeconds(hiccups);
                }
                catch (Exception ex) when (ex is JsonException or KeyNotFoundException or InvalidOperationException or FormatException)
                {
                    throw new VoiceOverException("The speech service did not answer as it should: " + Scrub(ex.Message), VoiceOverFailure.VoiceFailed, ex);
                }

                await Delay(wait, cancellationToken).ConfigureAwait(false);
            }
        }

        private VoiceOverException Refused(HttpResponseMessage response, string said) =>
            new($"The speech service said {(int)response.StatusCode} {response.ReasonPhrase}: {Scrub(Shorten(said))}", VoiceOverFailure.VoiceFailed);

        // 16 bit samples of one channel, as a service sends them, written as a WAV file
        private static void SaveSamples(byte[] bytes, int sampleRate, string wavPath)
        {
            var samples = new float[bytes.Length / 2];
            for (var i = 0; i < samples.Length; i++)
                samples[i] = BitConverter.ToInt16(bytes, i * 2) / 32768f;
            WavFile.Write(wavPath, samples, sampleRate);
        }

        private async Task SaveAsync(HttpResponseMessage response, string wavPath, CancellationToken cancellationToken)
        {
            if (service == SpeechService.OpenAi)
            {
                await File.WriteAllBytesAsync(wavPath, await response.Content.ReadAsByteArrayAsync(cancellationToken).ConfigureAwait(false), cancellationToken).ConfigureAwait(false);
                return;
            }

            // Gemini answers with the sound as base64 in the first part that has data: a whole WAV file (the models from 3.8 on), or raw 16 bit samples of one channel (the ones before them)
            try
            {
                using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false));
                var inline = document.RootElement.GetProperty("candidates")[0].GetProperty("content").GetProperty("parts").EnumerateArray()
                    .Where(p => p.TryGetProperty("inlineData", out _)).Select(p => (JsonElement?)p.GetProperty("inlineData")).FirstOrDefault()
                    ?? throw new VoiceOverException("The speech service sent no sound.", VoiceOverFailure.VoiceFailed);
                var bytes = Convert.FromBase64String(inline.GetProperty("data").GetString() ?? throw new VoiceOverException("The speech service sent no sound.", VoiceOverFailure.VoiceFailed));
                if (bytes.Length > 12 && bytes.AsSpan(0, 4).SequenceEqual("RIFF"u8) && bytes.AsSpan(8, 4).SequenceEqual("WAVE"u8))
                    await File.WriteAllBytesAsync(wavPath, bytes, cancellationToken).ConfigureAwait(false);
                else
                    SaveSamples(bytes, RateOf(inline), wavPath);
            }
            catch (Exception ex) when (ex is JsonException or KeyNotFoundException or InvalidOperationException or FormatException or IndexOutOfRangeException)
            {
                throw new VoiceOverException("The speech service did not answer as it should: " + ex.Message, VoiceOverFailure.VoiceFailed, ex);
            }
        }

        // The rate of raw samples, as their type says it ("audio/L16;codec=pcm;rate=24000"), else the usual one of the service
        private static int RateOf(JsonElement inline) =>
            inline.TryGetProperty("mimeType", out var type) && type.GetString() is { } said && said.IndexOf("rate=", StringComparison.OrdinalIgnoreCase) is >= 0 and var at
                && int.TryParse(new string([.. said[(at + 5)..].TakeWhile(char.IsAsciiDigit)]), out var rate) && rate is >= 8000 and <= 192000
                    ? rate
                    : GeminiSampleRate;

        private static string Shorten(string text) => text.Length > 300 ? text[..300] + "..." : text;

        private string Scrub(string text) => string.IsNullOrEmpty(apiKey) ? text : text.Replace(apiKey, "***", StringComparison.Ordinal);
    }
}
