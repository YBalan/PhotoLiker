using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace PhotoLiker.VoiceOver
{
    /// <summary>The speech services that can say a text: the two that have a voice for it among those whose keys the program keeps (Claude has none).</summary>
    public enum SpeechService
    {
        OpenAi,
        Gemini,
    }

    /// <summary>
    /// A voice of a speech service of the Internet (OpenAI's text to speech, Gemini's), with the key of the person. The text of each phrase is sent to the service, which is what the window says before it is used.
    /// One place knows each service's request: the key is sent in a header and never in an address, and is taken out of every message. The voices are the service's own (they speak many languages); the model names
    /// are the ones that were known when this was written and the person can change them, because services rename their models.
    /// </summary>
    public sealed class CloudSpeechEngine(SpeechService service, string apiKey, string model, HttpClient http) : IVoiceEngine
    {
        public static string DefaultModel(SpeechService service) => service == SpeechService.OpenAi ? "gpt-4o-mini-tts" : "gemini-2.5-flash-preview-tts";

        internal const string OpenAiSpeech = "https://api.openai.com/v1/audio/speech";
        internal const string GeminiBase = "https://generativelanguage.googleapis.com/v1beta/models";
        private const int GeminiSampleRate = 24000;

        private static readonly string[] OpenAiVoices = ["alloy", "ash", "ballad", "coral", "echo", "fable", "nova", "onyx", "sage", "shimmer"];
        private static readonly string[] GeminiVoices = ["Kore", "Puck", "Zephyr", "Charon", "Aoede", "Fenrir", "Leda", "Orus", "Callirrhoe", "Algenib"];

        public string Id => service == SpeechService.OpenAi ? "openai" : "gemini";

        public Task<IReadOnlyList<VoiceInfo>> VoicesAsync(string language, CancellationToken cancellationToken) => Task.FromResult<IReadOnlyList<VoiceInfo>>(
            [.. (service == SpeechService.OpenAi ? OpenAiVoices : GeminiVoices).Select(v => new VoiceInfo(Id, v, char.ToUpperInvariant(v[0]) + v[1..], language.ToLowerInvariant()))]);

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

        public async Task SynthesizeAsync(string text, VoiceInfo voice, double speed, string wavPath, CancellationToken cancellationToken)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(wavPath))!);
            for (var attempt = 1; ; attempt++)
            {
                HttpResponseMessage response;
                try
                {
                    using var request = Request(text, voice, speed);
                    using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                    timeout.CancelAfter(TimeSpan.FromMinutes(2));
                    response = await http.SendAsync(request, timeout.Token).ConfigureAwait(false);
                    using (response)
                    {
                        if (response.IsSuccessStatusCode)
                        {
                            await SaveAsync(response, wavPath, timeout.Token).ConfigureAwait(false);
                            return;
                        }

                        // The service is busy or has a hiccup: asked again once; any other answer is the answer
                        var retry = attempt < 3 && response.StatusCode is HttpStatusCode.RequestTimeout or HttpStatusCode.TooManyRequests or >= HttpStatusCode.InternalServerError;
                        if (!retry)
                        {
                            var said = await response.Content.ReadAsStringAsync(CancellationToken.None).ConfigureAwait(false);
                            throw new VoiceOverException($"The speech service said {(int)response.StatusCode} {response.ReasonPhrase}: {Scrub(Shorten(said))}", VoiceOverFailure.VoiceFailed);
                        }
                    }
                }
                catch (HttpRequestException ex)
                {
                    if (attempt >= 3)
                        throw new VoiceOverException("The speech service could not be reached: " + Scrub(ex.Message), VoiceOverFailure.VoiceFailed, ex);
                }
                catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
                {
                    if (attempt >= 3)
                        throw new VoiceOverException("The speech service did not answer in time.", VoiceOverFailure.VoiceFailed);
                }

                await Task.Delay(TimeSpan.FromSeconds(attempt), cancellationToken).ConfigureAwait(false);
            }
        }

        private async Task SaveAsync(HttpResponseMessage response, string wavPath, CancellationToken cancellationToken)
        {
            if (service == SpeechService.OpenAi)
            {
                await File.WriteAllBytesAsync(wavPath, await response.Content.ReadAsByteArrayAsync(cancellationToken).ConfigureAwait(false), cancellationToken).ConfigureAwait(false);
                return;
            }

            // Gemini answers with the sound as base64 raw 16 bit samples (24 kHz, one channel) in the first part that has data
            try
            {
                using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false));
                var data = document.RootElement.GetProperty("candidates")[0].GetProperty("content").GetProperty("parts").EnumerateArray()
                    .Select(p => p.TryGetProperty("inlineData", out var inline) ? inline.GetProperty("data").GetString() : null).FirstOrDefault(d => d is not null)
                    ?? throw new VoiceOverException("The speech service sent no sound.", VoiceOverFailure.VoiceFailed);
                var bytes = Convert.FromBase64String(data);
                var samples = new float[bytes.Length / 2];
                for (var i = 0; i < samples.Length; i++)
                    samples[i] = BitConverter.ToInt16(bytes, i * 2) / 32768f;
                WavFile.Write(wavPath, samples, GeminiSampleRate);
            }
            catch (Exception ex) when (ex is JsonException or KeyNotFoundException or InvalidOperationException or FormatException or IndexOutOfRangeException)
            {
                throw new VoiceOverException("The speech service did not answer as it should: " + ex.Message, VoiceOverFailure.VoiceFailed, ex);
            }
        }

        private static string Shorten(string text) => text.Length > 300 ? text[..300] + "..." : text;

        private string Scrub(string text) => string.IsNullOrEmpty(apiKey) ? text : text.Replace(apiKey, "***", StringComparison.Ordinal);
    }
}
