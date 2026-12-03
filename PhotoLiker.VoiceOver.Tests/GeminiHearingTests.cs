using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace PhotoLiker.VoiceOver.Tests;

/// <summary>Step 2 heard by Gemini's transcription instead of Whisper on this computer, with the Gemini key of the person. A stand-in for the Internet answers; nothing leaves the computer.</summary>
public class GeminiHearingTests
{
    private const string Key = "AIza-test-secret-key-1234";

    // The answer of the service as its documentation shows it: steps, the output of the model with the text, and the words with their times as notes of the text
    private static string Answer(string text, string? languageCode, params (string Word, string Start, string End)[] words)
    {
        var content = new JsonObject
        {
            ["type"] = "text",
            ["text"] = text,
            ["annotations"] = new JsonArray([.. words.Select(w => (JsonNode)new JsonObject { ["type"] = "word_info", ["text"] = w.Word, ["speaker"] = "spk_1", ["start_offset"] = w.Start, ["end_offset"] = w.End })]),
        };
        if (languageCode is not null)
            content["language_code"] = languageCode;

        return new JsonObject
        {
            ["id"] = "v1_abc",
            ["status"] = "completed",
            ["steps"] = new JsonArray(new JsonObject { ["id"] = "step_001", ["type"] = "model_output", ["content"] = new JsonArray(content) }),
        }.ToJsonString();
    }

    private static HttpResponseMessage Json(HttpStatusCode status, string body) => new(status) { Content = new StringContent(body, Encoding.UTF8, "application/json") };

    private static string Sound(TempFolder folder, double seconds, int rate = 16000, params double[] quietAt)
    {
        var samples = new float[(int)(seconds * rate)];
        for (var i = 0; i < samples.Length; i++)
            samples[i] = 0.3f * (float)Math.Sin(2 * Math.PI * 220 * i / rate);
        foreach (var at in quietAt)
            Array.Clear(samples, (int)((at - 0.1) * rate), (int)(0.2 * rate));

        var path = folder.File("sound.wav");
        WavFile.Write(path, samples, rate);
        return path;
    }

    private static GeminiWordRecognizer Recognizer(StubHandler handler, string? ffmpeg = null) =>
        new(Key, new HttpClient(handler), ffmpeg ?? RealFfmpeg.Path, name => name == "ukrainian" ? "uk" : name == "english" ? "en" : null);

    // ── The words ───────────────────────────────────────────────────────────

    [Fact]
    public void An_answer_is_read_as_words_with_the_times_the_service_writes_and_the_punctuation_of_its_text()
    {
        var (language, words) = GeminiWordRecognizer.Read(Answer("Привіт, це Лена. Добрий день!", "uk-UA",
            ("Привіт", "0.100s", "0.400s"), ("це", "0.450s", "0.600s"), ("Лена", "0.650s", "1s"), ("Добрий", "1.200s", "1.500s"), ("день", "1.550s", "1.900s")));

        Assert.Equal("uk", language); // "uk-UA" is the language "uk"
        Assert.Equal(["Привіт,", "це", "Лена.", "Добрий", "день!"], words.Select(w => w.Text));
        Assert.Equal([0.1, 0.45, 0.65, 1.2, 1.55], words.Select(w => w.Start));
        Assert.Equal([0.4, 0.6, 1.0, 1.5, 1.9], words.Select(w => w.End));
    }

    [Fact]
    public void An_answer_that_does_not_name_the_language_gives_none_and_a_time_that_is_a_number_is_read_too()
    {
        var json = """{"outputs":[{"type":"text","text":"Hello there","annotations":[{"type":"word_info","text":"Hello","start_offset":0.5,"end_offset":0.9},{"type":"word_info","text":"there","start_offset":1.0,"end_offset":1.4}]}]}""";

        var (language, words) = GeminiWordRecognizer.Read(json);

        Assert.Null(language);
        Assert.Equal(["Hello", "there"], words.Select(w => w.Text));
        Assert.Equal(1.0, words[1].Start);
    }

    [Theory]
    [InlineData("Thanks for watching!")]
    [InlineData("[Music]")]
    [InlineData("")]
    public void What_the_model_writes_for_silence_or_music_is_no_speech(string text)
    {
        var (_, words) = GeminiWordRecognizer.Read(Answer(text, null, ("Thanks", "0s", "1s"), ("for", "1s", "2s"), ("watching", "2s", "3s")));

        Assert.Empty(words);
    }

    [Theory]
    [InlineData("not json at all")]
    [InlineData("""{"error":{"code":400,"message":"The audio is too long"}}""")]
    [InlineData("""{"steps":[{"content":[{"type":"text","text":"a","annotations":[{"type":"word_info","text":"a","start_offset":"0.1s"}]}]}]}""")] // a word with no end
    [InlineData("""{"steps":[{"content":[{"type":"text","text":"a","annotations":[{"type":"word_info","text":"a","start_offset":"soon","end_offset":"0.5s"}]}]}]}""")] // a time that is no time
    public void An_answer_that_is_not_what_the_service_sends_is_a_failure_of_the_hearing(string body)
    {
        var failure = Assert.Throws<VoiceOverException>(() => GeminiWordRecognizer.Read(body));

        Assert.Equal(VoiceOverFailure.AnalysisFailed, failure.Reason);
    }

    [Fact]
    public void An_answer_with_no_words_is_a_sound_with_no_speech_and_is_not_a_failure()
    {
        var (_, words) = GeminiWordRecognizer.Read("""{"status":"completed","steps":[]}""");

        Assert.Empty(words);
    }

    // ── The language it did not name ────────────────────────────────────────

    [Theory]
    [InlineData("Привіт, це Лена. Їжак і єнот.", "uk")]
    [InlineData("Привет, это Лена. Съешь еще этих мягких булок.", "ru")]
    [InlineData("Мама мила раму", null)] // letters that Ukrainian and Russian share: not sure
    [InlineData("안녕하세요 여러분", "ko")]
    [InlineData("こんにちは みなさん", "ja")]
    [InlineData("大家好 欢迎收看", "zh")]
    [InlineData("This is the end of the video and we are done with it.", "en")]
    [InlineData("Das ist ein Haus mit einem Garten und einem Baum.", null)] // Latin letters that are not English: could be any of twenty languages
    [InlineData("", null)]
    [InlineData("123 456", null)]
    public void The_language_of_a_text_is_told_from_the_letters_only_when_it_is_sure(string text, string? expected) =>
        Assert.Equal(expected, GeminiWordRecognizer.GuessLanguage(text));

    // ── The request ─────────────────────────────────────────────────────────

    [Fact]
    public async Task The_sound_is_sent_inside_the_request_as_a_small_MP3_with_the_model_the_times_of_words_no_keeping_and_the_key_in_the_header_alone()
    {
        if (RealFfmpeg.Path is null)
            return;

        using var folder = new TempFolder();
        var handler = new StubHandler(_ => Json(HttpStatusCode.OK, Answer("Привіт, це Лена.", "uk-UA", ("Привіт", "0.100s", "0.400s"), ("це", "0.450s", "0.600s"), ("Лена", "0.650s", "1.000s"))));
        var progress = new List<double>();

        var transcript = await Recognizer(handler).TranscribeAsync(Sound(folder, 5), "uk", "Лена, Злата", 4, new Progress<double>(progress.Add), CancellationToken.None);

        var (request, text) = Assert.Single(handler.Requests);
        Assert.Equal(GeminiWordRecognizer.Address, request.RequestUri!.ToString());
        Assert.Equal(HttpMethod.Post, request.Method);
        Assert.Equal(Key, Assert.Single(request.Headers.GetValues("x-goog-api-key")));
        Assert.Equal(GeminiWordRecognizer.Revision, Assert.Single(request.Headers.GetValues("Api-Revision")));
        Assert.Null(request.Headers.Authorization);
        Assert.DoesNotContain(Key, request.RequestUri.ToString());
        Assert.DoesNotContain(Key, text); // the key goes in the header and nowhere else
        Assert.DoesNotContain("Злата", text); // the service takes no list of names with the times of words

        var body = JsonNode.Parse(text)!;
        Assert.Equal(GeminiWordRecognizer.Model, (string?)body["model"]);
        Assert.False((bool)body["store"]!); // the service does not keep the sound
        var audio = body["input"]![0]!;
        Assert.Equal("audio", (string?)audio["type"]);
        Assert.Equal("audio/mpeg", (string?)audio["mime_type"]);
        var mp3 = Convert.FromBase64String((string)audio["data"]!);
        Assert.True(mp3.Length > 1000);
        Assert.True((mp3[0] == (byte)'I' && mp3[1] == (byte)'D' && mp3[2] == (byte)'3') || mp3[0] == 0xFF, "an MP3 file");
        var transcription = body["generation_config"]!["transcription_config"]!;
        Assert.Equal("verbatim", (string?)transcription["mode"]!["type"]);
        Assert.Equal("word", (string?)transcription["mode"]!["timestamp_granularities"]![0]);
        Assert.Equal("uk", (string?)transcription["language_codes"]![0]);

        Assert.Equal("uk", transcript.Language);
        Assert.Equal(5.0, transcript.Duration, 2);
        Assert.Equal(["Привіт,", "це", "Лена."], transcript.Words.Select(w => w.Text));
        Assert.Equal(0, progress.First());
        Assert.Equal(1, progress.Last());
    }

    [Fact]
    public async Task With_no_language_asked_the_service_is_left_to_hear_it_and_the_program_gets_the_code_of_what_it_names()
    {
        if (RealFfmpeg.Path is null)
            return;

        using var folder = new TempFolder();
        var handler = new StubHandler(_ => Json(HttpStatusCode.OK, Answer("Привіт.", "uk-UA", ("Привіт", "0.1s", "0.5s"))));

        var transcript = await Recognizer(handler).TranscribeAsync(Sound(folder, 3), "auto", null, 4, null, CancellationToken.None);

        var (_, text) = Assert.Single(handler.Requests);
        Assert.Null(JsonNode.Parse(text)!["generation_config"]!["transcription_config"]!["language_codes"]);
        Assert.Equal("uk", transcript.Language);
    }

    [Fact]
    public async Task A_language_the_service_did_not_name_is_told_from_the_words_and_the_next_pieces_are_asked_in_it()
    {
        if (RealFfmpeg.Path is null)
            return;

        using var folder = new TempFolder();
        var calls = 0;
        var handler = new StubHandler(_ => Json(HttpStatusCode.OK, calls++ == 0
            ? Answer("Привіт, це Лена.", null, ("Привіт", "1.0s", "1.5s"), ("це", "1.6s", "1.8s"), ("Лена", "1.9s", "2.2s"), ("їжак", "2.3s", "2.6s"))
            : Answer("Добрий день.", null, ("Добрий", "2.0s", "2.5s"), ("день", "2.6s", "3.0s"))));

        var transcript = await Recognizer(handler).TranscribeAsync(Sound(folder, 730, quietAt: 605), "auto", null, 4, null, CancellationToken.None);

        Assert.Equal(2, handler.Requests.Count);
        Assert.Null(JsonNode.Parse(handler.Requests[0].Body)!["generation_config"]!["transcription_config"]!["language_codes"]);
        Assert.Equal("uk", (string?)JsonNode.Parse(handler.Requests[1].Body)!["generation_config"]!["transcription_config"]!["language_codes"]![0]);
        Assert.Equal("uk", transcript.Language);
        Assert.Equal(1.0, transcript.Words[0].Start);
        Assert.Equal(605 + 2.0, transcript.Words[4].Start, 0.2); // the second piece begins where the first was cut: in the pause
        Assert.Equal(730.0, transcript.Duration, 1);
    }

    [Fact]
    public async Task A_language_that_cannot_be_told_stops_after_the_first_piece_and_asks_the_person_to_choose_it()
    {
        if (RealFfmpeg.Path is null)
            return;

        using var folder = new TempFolder();
        var handler = new StubHandler(_ => Json(HttpStatusCode.OK, Answer("Das ist ein Haus mit einem Garten.", null, ("Das", "1s", "1.2s"), ("ist", "1.3s", "1.5s"), ("ein", "1.6s", "1.8s"), ("Haus", "1.9s", "2.3s"))));

        var failure = await Assert.ThrowsAsync<VoiceOverException>(() => Recognizer(handler).TranscribeAsync(Sound(folder, 730, quietAt: 605), "auto", null, 4, null, CancellationToken.None));

        Assert.Equal(VoiceOverFailure.AnalysisFailed, failure.Reason);
        Assert.Contains("Choose the language", failure.Message);
        Assert.Single(handler.Requests); // the second piece is not paid for
    }

    // ── What goes wrong ─────────────────────────────────────────────────────

    [Fact]
    public async Task A_language_code_the_service_refuses_is_asked_again_with_the_service_left_to_hear_the_language()
    {
        if (RealFfmpeg.Path is null)
            return;

        using var folder = new TempFolder();
        var calls = 0;
        var handler = new StubHandler(_ => calls++ == 0
            ? Json(HttpStatusCode.BadRequest, """{"error":{"message":"language_codes: uk is not supported"}}""")
            : Json(HttpStatusCode.OK, Answer("Привіт.", null, ("Привіт", "0.1s", "0.5s"))));

        var transcript = await Recognizer(handler).TranscribeAsync(Sound(folder, 3), "uk", null, 4, null, CancellationToken.None);

        Assert.Equal(2, handler.Requests.Count);
        Assert.NotNull(JsonNode.Parse(handler.Requests[0].Body)!["generation_config"]!["transcription_config"]!["language_codes"]);
        Assert.Null(JsonNode.Parse(handler.Requests[1].Body)!["generation_config"]!["transcription_config"]!["language_codes"]);
        Assert.Equal(["Привіт."], transcript.Words.Select(w => w.Text));
        Assert.Equal("uk", transcript.Language); // the language the person chose
    }

    [Fact]
    public async Task A_request_the_service_refuses_whatever_the_language_is_told_with_what_it_said_and_without_the_key()
    {
        if (RealFfmpeg.Path is null)
            return;

        using var folder = new TempFolder();
        var handler = new StubHandler(_ => Json(HttpStatusCode.BadRequest, "{\"error\":{\"code\":400,\"message\":\"API key not valid: " + Key + ".\",\"status\":\"INVALID_ARGUMENT\"}}"));

        var failure = await Assert.ThrowsAsync<VoiceOverException>(() => Recognizer(handler).TranscribeAsync(Sound(folder, 2), "uk", null, 4, null, CancellationToken.None));

        Assert.Equal(VoiceOverFailure.AnalysisFailed, failure.Reason);
        Assert.Contains("400", failure.Message);
        Assert.Contains("API key not valid", failure.Message);
        Assert.DoesNotContain(Key, failure.Message);
        Assert.Equal(2, handler.Requests.Count); // asked once more without the language, and no more than that
    }

    [Fact]
    public async Task A_key_that_is_not_accepted_is_told_and_is_not_asked_again()
    {
        if (RealFfmpeg.Path is null)
            return;

        using var folder = new TempFolder();
        var handler = new StubHandler(_ => Json(HttpStatusCode.Forbidden, "{\"error\":{\"message\":\"The key " + Key + " has no access\"}}"));

        var failure = await Assert.ThrowsAsync<VoiceOverException>(() => Recognizer(handler).TranscribeAsync(Sound(folder, 2), "auto", null, 4, null, CancellationToken.None));

        Assert.Contains("403", failure.Message);
        Assert.Contains("has no access", failure.Message);
        Assert.DoesNotContain(Key, failure.Message);
        Assert.Single(handler.Requests);
    }

    [Fact]
    public async Task A_service_that_is_busy_is_asked_again_and_the_answer_is_used()
    {
        if (RealFfmpeg.Path is null)
            return;

        using var folder = new TempFolder();
        var calls = 0;
        var handler = new StubHandler(_ => calls++ == 0 ? Json((HttpStatusCode)429, "{\"error\":{\"message\":\"slow down\"}}") : Json(HttpStatusCode.OK, Answer("Hi.", "en", ("Hi", "0s", "0.4s"))));

        var recognizer = Recognizer(handler);
        var waits = new List<double>();
        recognizer.Delay = (time, _) =>
        {
            waits.Add(time.TotalSeconds);
            return Task.CompletedTask;
        };
        var told = new List<double>();
        recognizer.Waiting = new SyncProgress(told.Add);

        var transcript = await recognizer.TranscribeAsync(Sound(folder, 2), "en", null, 4, null, CancellationToken.None);

        Assert.Equal(2, handler.Requests.Count);
        Assert.Equal(["Hi."], transcript.Words.Select(w => w.Text));
        Assert.Equal([5.0], waits); // no time was named: five seconds, and longer each time
        Assert.Equal(waits, told); // the window is told
    }

    [Fact]
    public async Task A_service_that_says_when_to_come_back_is_waited_for_that_long_and_a_key_with_no_quota_is_a_failure_at_once()
    {
        if (RealFfmpeg.Path is null)
            return;

        using var folder = new TempFolder();
        var calls = 0;
        var handler = new StubHandler(_ => calls++ == 0
            ? new HttpResponseMessage((HttpStatusCode)429) { Content = new StringContent("{}", Encoding.UTF8, "application/json"), Headers = { RetryAfter = new System.Net.Http.Headers.RetryConditionHeaderValue(TimeSpan.FromSeconds(20)) } }
            : Json(HttpStatusCode.OK, Answer("Hi.", "en", ("Hi", "0s", "0.4s"))));
        var recognizer = Recognizer(handler);
        var waits = new List<double>();
        recognizer.Delay = (time, _) =>
        {
            waits.Add(time.TotalSeconds);
            return Task.CompletedTask;
        };

        await recognizer.TranscribeAsync(Sound(folder, 2), "en", null, 4, null, CancellationToken.None);

        Assert.Equal([21.0], waits);

        var noQuota = new StubHandler(_ => Json((HttpStatusCode)429, "{\"error\":{\"message\":\"You exceeded your current quota\",\"code\":\"insufficient_quota\"}}"));
        var failure = await Assert.ThrowsAsync<VoiceOverException>(() => Recognizer(noQuota).TranscribeAsync(Sound(folder, 2), "en", null, 4, null, CancellationToken.None));
        Assert.Contains("429", failure.Message);
        Assert.Single(noQuota.Requests);
    }

    private sealed class SyncProgress(Action<double> report) : IProgress<TimeSpan>
    {
        public void Report(TimeSpan value) => report(value.TotalSeconds);
    }

    [Fact]
    public async Task A_service_that_cannot_be_reached_is_told_and_the_key_is_taken_out_of_the_message()
    {
        if (RealFfmpeg.Path is null)
            return;

        using var folder = new TempFolder();
        var handler = new StubHandler(_ => throw new HttpRequestException("connection to host failed for " + Key));

        var failure = await Assert.ThrowsAsync<VoiceOverException>(() => Recognizer(handler).TranscribeAsync(Sound(folder, 2), "en", null, 4, null, CancellationToken.None));

        Assert.Contains("could not be reached", failure.Message);
        Assert.DoesNotContain(Key, failure.Message);
        Assert.Equal(3, handler.Requests.Count);
    }

    // ── The settings ────────────────────────────────────────────────────────

    [Fact]
    public void Gemini_is_a_choice_of_where_the_words_are_heard_and_is_kept_by_its_name()
    {
        using var folder = new TempFolder();

        new VoiceOverSettings { HearWith = HearingService.Gemini }.Save(folder.File("s.json"));

        Assert.Equal(HearingService.Gemini, VoiceOverSettings.Load(folder.File("s.json")).HearWith);
        Assert.Contains("\"Gemini\"", File.ReadAllText(folder.File("s.json")));
    }
}
