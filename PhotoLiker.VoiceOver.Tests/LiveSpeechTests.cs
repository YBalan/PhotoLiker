using System.Net;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace PhotoLiker.VoiceOver.Tests;

/// <summary>One live connection that answers what the test says, in order, and then is closed by the service. It records what was sent.</summary>
internal sealed class StandInConnection(IEnumerable<string> answers) : ILiveConnection
{
    private readonly Queue<string> _answers = new(answers);

    public List<JsonNode> Sent { get; } = [];

    public List<string> SentAsWritten { get; } = [];

    public bool Closed { get; private set; }

    public Task SendAsync(string message, CancellationToken cancellationToken)
    {
        SentAsWritten.Add(message);
        Sent.Add(JsonNode.Parse(message)!);
        return Task.CompletedTask;
    }

    public Task<string?> ReceiveAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return Task.FromResult(_answers.Count > 0 ? _answers.Dequeue() : null);
    }

    public ValueTask DisposeAsync()
    {
        Closed = true;
        return ValueTask.CompletedTask;
    }
}

/// <summary>Stands in for the live service of OpenAI: each connection that is made gets the answers of the next turn (the last one again when there are no more). Nothing leaves the computer.</summary>
internal sealed class StandInLiveService
{
    private readonly Func<int, StandInConnection> _next;

    public StandInLiveService(params string[][] turns)
        : this(number => new StandInConnection(turns[Math.Min(number, turns.Length - 1)]))
    {
    }

    public StandInLiveService(Func<int, StandInConnection> next) => _next = next;

    public List<(Uri Address, string Key)> Opened { get; } = [];

    public List<StandInConnection> Connections { get; } = [];

    public Task<ILiveConnection> Open(Uri address, string apiKey, CancellationToken cancellationToken)
    {
        Opened.Add((address, apiKey));
        var connection = _next(Connections.Count);
        Connections.Add(connection);
        return Task.FromResult<ILiveConnection>(connection);
    }

    public static string Sound(int samples) => new JsonObject { ["type"] = "response.output_audio.delta", ["delta"] = Convert.ToBase64String(new byte[samples * 2]) }.ToJsonString();

    public static string Said(string text) => new JsonObject { ["type"] = "response.output_audio_transcript.done", ["transcript"] = text }.ToJsonString();

    public const string Done = """{"type":"response.done","response":{"status":"completed"}}""";

    public static string Error(string type, string code, string message) =>
        new JsonObject { ["type"] = "error", ["error"] = new JsonObject { ["type"] = type, ["code"] = code, ["message"] = message } }.ToJsonString();

    public static string Failed(string type, string code, string message) => new JsonObject
    {
        ["type"] = "response.done",
        ["response"] = new JsonObject { ["status"] = "failed", ["status_details"] = new JsonObject { ["type"] = "failed", ["error"] = new JsonObject { ["type"] = type, ["code"] = code, ["message"] = message } } },
    }.ToJsonString();

    /// <summary>A whole answer: the session, a tenth of a second of sound, what was said, and the end.</summary>
    public static string[] Reading(string said, int samples = 2400) => ["""{"type":"session.created"}""", """{"type":"session.updated"}""", Sound(samples), Said(said), Done];
}

public class LiveSpeechTests
{
    private const string Key = "sk-test-SECRET-key-123";
    private const string Model = "gpt-realtime-2.1-mini";
    private static readonly VoiceInfo Coral = new("openai", "coral", "Coral", "uk");

    // An engine of a live model that does not really wait: what it was asked to wait for is kept. A request over HTTP would be a mistake
    private static (CloudSpeechEngine Engine, List<TimeSpan> Waits, List<TimeSpan> Told) Engine(StandInLiveService service, string model = Model)
    {
        var waits = new List<TimeSpan>();
        var told = new List<TimeSpan>();
        var engine = new CloudSpeechEngine(SpeechService.OpenAi, Key, model, new HttpClient(new StubHandler(_ => throw new InvalidOperationException("a live model is not asked for a file"))))
        {
            Connect = service.Open,
            Delay = (time, _) =>
            {
                waits.Add(time);
                return Task.CompletedTask;
            },
            Waiting = new Sync(told.Add),
        };
        return (engine, waits, told);
    }

    private sealed class Sync(Action<TimeSpan> report) : IProgress<TimeSpan>
    {
        public void Report(TimeSpan value) => report(value);
    }

    [Fact]
    public async Task A_live_model_is_asked_over_a_live_connection_with_the_line_as_data()
    {
        using var folder = new TempFolder();
        var service = new StandInLiveService(StandInLiveService.Reading("Привіт, Лено!"));
        var (engine, _, _) = Engine(service);

        await engine.SynthesizeAsync("Привіт, \"Лено\"!", Coral, 2.0, folder.File("a.wav"), CancellationToken.None);

        var (address, key) = Assert.Single(service.Opened);
        Assert.Equal("wss://api.openai.com/v1/realtime?model=gpt-realtime-2.1-mini", address.ToString());
        Assert.Equal(Key, key);
        Assert.DoesNotContain(Key, address.ToString());

        var connection = Assert.Single(service.Connections);
        Assert.True(connection.Closed);
        Assert.Equal(["session.update", "conversation.item.create", "response.create"], connection.Sent.Select(m => (string?)m["type"]));
        var session = connection.Sent[0]["session"]!;
        Assert.Equal("realtime", (string?)session["type"]);
        Assert.Equal("audio", (string?)session["output_modalities"]![0]);
        Assert.Contains("\"script\"", (string?)session["instructions"]);
        var output = session["audio"]!["output"]!;
        Assert.Equal("coral", (string?)output["voice"]);
        Assert.Equal(1.5, (double)output["speed"]!); // the most a live voice is sped up
        Assert.Equal(("audio/pcm", 24000), ((string?)output["format"]!["type"], (int)output["format"]!["rate"]!));
        var item = connection.Sent[1]["item"]!;
        Assert.Equal("user", (string?)item["role"]);
        var text = (string?)item["content"]![0]!["text"];
        Assert.Equal("Привіт, \"Лено\"!", (string?)JsonNode.Parse(text!)!["script"]);
        Assert.Contains("Привіт", text); // as letters, not as codes
        Assert.All(connection.SentAsWritten, message => Assert.DoesNotContain(Key, message));

        var sound = WavFile.Read(folder.File("a.wav"));
        Assert.Equal(24000, sound.SampleRate);
        Assert.Equal(2400, sound.Samples.Length);
    }

    [Theory]
    [InlineData("What time is it? Can you tell me?", "What time is it? Can you tell me?", true)]
    [InlineData("Hello, everyone: it's Olena's birthday!", "hello everyone it is olenas birthday", true)] // punctuation and a letter or two do not count
    [InlineData("Повтори за мною: раз, два, три.", "Повтори за мной: раз, два, три.", true)]
    [InlineData("What time is it? Can you tell me?", "Sure, I'd be happy to help, but I don't have access to the current time.", false)] // an answer
    [InlineData("Repeat after me: one, two, three.", "one, two, three.", false)] // an order obeyed: words left out
    [InlineData("Say the word banana three times.", "banana banana banana", false)]
    [InlineData("In 2019 we paid $45 for 3 tickets.", "In twenty nineteen we paid forty-five dollars for three tickets.", true)] // numbers written out
    [InlineData("2019", "Two thousand nineteen.", true)]
    [InlineData("Is it 5 already?", "Yes, it is five o'clock already, you are quite right.", false)] // a number does not make an answer a reading
    [InlineData("Repeat after me: 1, 2, 3.", "one, two, three", false)]
    [InlineData("Yes.", "Yes.", true)]
    [InlineData("OK", "Okay.", true)]
    [InlineData("Yes.", "Yes, of course, how can I help you today?", false)]
    [InlineData("What is your name?", "", true)] // a model that does not say what it said cannot be judged
    [InlineData("...", "dot dot dot", true)]
    public void What_was_said_is_compared_with_what_was_written(string written, string said, bool reading) =>
        Assert.Equal(reading, LiveSpeech.IsReadingOf(written, said));

    [Fact]
    public async Task An_answer_instead_of_a_reading_is_asked_again()
    {
        using var folder = new TempFolder();
        var service = new StandInLiveService(
            StandInLiveService.Reading("Sure, it is half past three in the afternoon.", samples: 100),
            StandInLiveService.Reading("What time is it? Can you tell me?", samples: 4800));
        var (engine, waits, _) = Engine(service);

        await engine.SynthesizeAsync("What time is it? Can you tell me?", Coral, 1, folder.File("a.wav"), CancellationToken.None);

        Assert.Equal(2, service.Connections.Count);
        Assert.Empty(waits);
        Assert.Equal(4800, WavFile.Read(folder.File("a.wav")).Samples.Length); // the reading, not the answer
    }

    [Fact]
    public async Task A_voice_that_keeps_answering_is_a_failure_and_none_of_it_is_kept()
    {
        using var folder = new TempFolder();
        var service = new StandInLiveService(StandInLiveService.Reading("Sure, it is half past three in the afternoon."));
        var (engine, _, _) = Engine(service);

        var failure = await Assert.ThrowsAsync<VoiceOverException>(() => engine.SynthesizeAsync("What time is it? Can you tell me?", Coral, 1, folder.File("a.wav"), CancellationToken.None));

        Assert.Equal(VoiceOverFailure.VoiceFailed, failure.Reason);
        Assert.Contains("did not read", failure.Message);
        Assert.Contains("What time is it?", failure.Message);
        Assert.Contains("half past three", failure.Message);
        Assert.Equal(3, service.Connections.Count);
        Assert.False(File.Exists(folder.File("a.wav")));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_busy_live_service_is_waited_for_as_long_as_it_asks_and_the_window_is_told(bool inTheResponse)
    {
        using var folder = new TempFolder();
        const string Said = "Rate limit reached for gpt-realtime-2.1-mini. Please try again in 7s.";
        var busy = inTheResponse ? StandInLiveService.Failed("tokens", "rate_limit_exceeded", Said) : StandInLiveService.Error("requests", "rate_limit_exceeded", Said);
        var service = new StandInLiveService([busy], StandInLiveService.Reading("Hi"));
        var (engine, waits, told) = Engine(service);

        await engine.SynthesizeAsync("Hi", Coral, 1, folder.File("a.wav"), CancellationToken.None);

        Assert.Equal([8.0], waits.Select(w => w.TotalSeconds)); // the seven seconds it asked for, and one more
        Assert.Equal(waits, told);
        Assert.True(File.Exists(folder.File("a.wav")));
    }

    [Fact]
    public async Task A_key_with_no_quota_left_fails_at_once()
    {
        using var folder = new TempFolder();
        var service = new StandInLiveService([StandInLiveService.Failed("insufficient_quota", "insufficient_quota", "You exceeded your current quota, please check your plan.")]);
        var (engine, waits, _) = Engine(service);

        var failure = await Assert.ThrowsAsync<VoiceOverException>(() => engine.SynthesizeAsync("Hi", Coral, 1, folder.File("a.wav"), CancellationToken.None));

        Assert.Contains("quota", failure.Message);
        Assert.Empty(waits);
        Assert.Single(service.Connections);
    }

    [Fact]
    public async Task A_refusal_is_told_with_what_the_service_wrote_without_the_key_and_is_not_asked_again()
    {
        using var folder = new TempFolder();
        var service = new StandInLiveService([StandInLiveService.Error("invalid_request_error", "invalid_model", "The model does not exist, key " + Key)]);
        var (engine, _, _) = Engine(service);

        var failure = await Assert.ThrowsAsync<VoiceOverException>(() => engine.SynthesizeAsync("Hi", Coral, 1, folder.File("a.wav"), CancellationToken.None));

        Assert.Contains("The model does not exist", failure.Message);
        Assert.DoesNotContain(Key, failure.Message);
        Assert.Single(service.Connections);
    }

    [Fact]
    public async Task A_key_that_is_not_accepted_when_the_connection_is_made_fails_at_once()
    {
        using var folder = new TempFolder();
        var calls = 0;
        var (engine, waits, _) = Engine(new StandInLiveService([]));
        engine.Connect = (_, _, _) =>
        {
            calls++;
            throw new LiveConnectionException(HttpStatusCode.Unauthorized, "The server returned status code '401'.");
        };

        var failure = await Assert.ThrowsAsync<VoiceOverException>(() => engine.SynthesizeAsync("Hi", Coral, 1, folder.File("a.wav"), CancellationToken.None));

        Assert.Contains("401", failure.Message);
        Assert.Contains("key", failure.Message);
        Assert.Equal(1, calls);
        Assert.Empty(waits);
    }

    [Fact]
    public async Task A_connection_that_ends_before_the_voice_is_complete_is_tried_three_times_in_all()
    {
        using var folder = new TempFolder();
        var service = new StandInLiveService([StandInLiveService.Sound(100)]); // and then the service closes it
        var (engine, waits, told) = Engine(service);

        var failure = await Assert.ThrowsAsync<VoiceOverException>(() => engine.SynthesizeAsync("Hi", Coral, 1, folder.File("a.wav"), CancellationToken.None));

        Assert.Contains("could not be reached", failure.Message);
        Assert.Equal(3, service.Connections.Count);
        Assert.Equal([1.0, 2.0], waits.Select(w => w.TotalSeconds));
        Assert.Empty(told);
        Assert.False(File.Exists(folder.File("a.wav")));
    }

    [Fact]
    public async Task Stopping_while_the_engine_waits_for_a_busy_live_service_stops_at_once()
    {
        using var folder = new TempFolder();
        using var stop = new CancellationTokenSource();
        var service = new StandInLiveService([StandInLiveService.Error("requests", "rate_limit_exceeded", "Please try again in 30s.")]);
        var (engine, _, _) = Engine(service);
        engine.Delay = (_, token) =>
        {
            stop.Cancel();
            return Task.Delay(Timeout.Infinite, token);
        };

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => engine.SynthesizeAsync("Hi", Coral, 1, folder.File("a.wav"), stop.Token));
    }

    [Fact]
    public async Task The_voices_and_the_name_in_files_are_those_of_the_model()
    {
        using var http = new HttpClient();
        var live = new CloudSpeechEngine(SpeechService.OpenAi, Key, Model, http);
        var forFiles = new CloudSpeechEngine(SpeechService.OpenAi, Key, "tts-1", http);

        var liveVoices = (await live.VoicesAsync("en", CancellationToken.None)).Select(v => v.Id).ToList();
        Assert.Equal(["alloy", "ash", "ballad", "coral", "echo", "sage", "shimmer", "verse", "marin", "cedar"], liveVoices); // what the service listed when a voice it lacks was asked for
        Assert.Contains("nova", (await forFiles.VoicesAsync("en", CancellationToken.None)).Select(v => v.Id));

        Assert.Equal("openai", live.Id);
        Assert.Equal("openai:gpt-realtime-2.1-mini", live.CacheKey);
        Assert.NotEqual(live.CacheKey, forFiles.CacheKey);
    }

    [Fact]
    public async Task A_line_is_said_again_when_another_model_is_picked()
    {
        using var folder = new TempFolder();
        var script = new Script { Language = "en", Speakers = [new ScriptSpeaker { Number = 0 }], Lines = [new ScriptLine { Start = 0, End = 2, Speaker = 0, Text = "Good evening to you all." }] };
        var service = new StandInLiveService(StandInLiveService.Reading("Good evening to you all."));
        var work = new VoiceOverWork(folder.File("work"), folder.File("video.mp4")) { Language = "en" };
        var (small, _, _) = Engine(service);
        var (big, _, _) = Engine(service, "gpt-realtime-2.1");
        var voices = VoiceOverWork.ChooseVoices(script, await small.VoicesAsync("en", CancellationToken.None));

        await work.SpeakAsync(script, small, voices, 1, null, CancellationToken.None);
        await work.SpeakAsync(script, small, voices, 1, null, CancellationToken.None);
        Assert.Single(service.Connections); // the same model: the file is kept

        Assert.Null(work.PhraseOf(0, script.Lines[0], big.CacheKey, voices[0], 1));
        await work.SpeakAsync(script, big, voices, 1, null, CancellationToken.None);

        Assert.Equal(2, service.Connections.Count);
        Assert.NotNull(work.PhraseOf(0, script.Lines[0], big.CacheKey, voices[0], 1));
    }

    // ── Gemini ──────────────────────────────────────────────────────────────

    private static string GeminiAnswer(byte[] data, string mimeType) =>
        JsonSerializer.Serialize(new { candidates = new[] { new { content = new { parts = new[] { new { inlineData = new { mimeType, data = Convert.ToBase64String(data) } } } } } } });

    private static async Task<string> GeminiSays(TempFolder folder, string answer)
    {
        var handler = new StubHandler(_ => StubHandler.Text(HttpStatusCode.OK, answer));
        var engine = new CloudSpeechEngine(SpeechService.Gemini, Key, CloudSpeechEngine.DefaultModel(SpeechService.Gemini), new HttpClient(handler));
        await engine.SynthesizeAsync("Hello", new VoiceInfo("gemini", "Kore", "Kore", "en"), 1, folder.File("a.wav"), CancellationToken.None);
        Assert.EndsWith("/gemini-3.8-flash-tts:generateContent", Assert.Single(handler.Requests).Request.RequestUri!.ToString());
        return folder.File("a.wav");
    }

    [Fact]
    public async Task Gemini_that_answers_with_a_whole_WAV_file_has_it_kept_as_it_is()
    {
        using var folder = new TempFolder();
        var wav = new MemoryStream();
        WavFile.Write(wav, new float[1600], 16000);

        var file = await GeminiSays(folder, GeminiAnswer(wav.ToArray(), "audio/wav"));

        Assert.Equal(wav.ToArray(), File.ReadAllBytes(file)); // not read as samples, which would play the header as a click
    }

    [Fact]
    public async Task Gemini_raw_samples_have_the_rate_their_type_names()
    {
        using var folder = new TempFolder();

        var file = await GeminiSays(folder, GeminiAnswer(new byte[3200], "audio/L16;codec=pcm;rate=16000"));

        Assert.Equal((16000, 1600), (WavFile.Read(file).SampleRate, WavFile.Read(file).Samples.Length));
    }
}

public class CloudModelsTests
{
    private const string Key = "sk-test-SECRET-key-123";

    // Names the service of OpenAI listed in December 2026
    private static readonly string[] OfOpenAi =
    [
        "gpt-6.2-sol", "gpt-4o-mini-transcribe", "gpt-4o-mini-tts", "gpt-4o-transcribe", "gpt-4o-transcribe-diarize", "gpt-audio-1.5", "gpt-live-1.1", "gpt-live-transcribe", "gpt-realtime",
        "gpt-realtime-1.5", "gpt-realtime-2", "gpt-realtime-2.1", "gpt-realtime-2.1-mini", "gpt-realtime-2025-08-28", "gpt-realtime-mini", "gpt-realtime-mini-2025-12-15", "gpt-realtime-translate",
        "gpt-realtime-whisper", "gpt-transcribe", "tts-1", "whisper-1",
    ];

    [Fact]
    public void The_models_that_can_do_it_are_the_ones_offered()
    {
        Assert.Equal(["gpt-4o-mini-tts", "gpt-realtime-2", "gpt-realtime-2.1", "gpt-realtime-2.1-mini", "tts-1"], OfOpenAi.Where(id => CloudModels.Fits(SpeechService.OpenAi, CloudUse.Voice, id)));
        Assert.Equal(["whisper-1"], OfOpenAi.Where(id => CloudModels.Fits(SpeechService.OpenAi, CloudUse.Hearing, id)));
        Assert.True(CloudModels.Fits(SpeechService.OpenAi, CloudUse.Voice, "gpt-realtime-3-mini")); // one that comes later
        Assert.True(CloudModels.Fits(SpeechService.Gemini, CloudUse.Voice, "gemini-4-flash-tts"));
        Assert.True(CloudModels.Fits(SpeechService.Gemini, CloudUse.Hearing, "gemini-3.5-transcribe"));
        Assert.False(CloudModels.Fits(SpeechService.Gemini, CloudUse.Voice, "gemini-3.8-flash"));
    }

    [Fact]
    public void The_programs_own_models_are_not_the_ones_that_are_shut_down()
    {
        Assert.Equal("gpt-realtime-2.1-mini", CloudModels.Default(SpeechService.OpenAi, CloudUse.Voice));
        Assert.Equal("gemini-3.8-flash-tts", CloudModels.Default(SpeechService.Gemini, CloudUse.Voice));
        Assert.Equal("whisper-1", CloudModels.Default(SpeechService.OpenAi, CloudUse.Hearing));
        Assert.Equal("gemini-3.5-transcribe", CloudModels.Default(SpeechService.Gemini, CloudUse.Hearing));
    }

    [Theory]
    [InlineData(null, "")]
    [InlineData("  ", "")]
    [InlineData("gpt-realtime-2.1-mini", "")] // the program's own: a later version may change it
    [InlineData(" gpt-realtime-2.1 ", "gpt-realtime-2.1")]
    [InlineData("no spaces allowed", "")]
    [InlineData("../escape", "")]
    public void Only_a_model_the_person_picked_is_kept(string? typed, string kept) => Assert.Equal(kept, CloudModels.Chosen(SpeechService.OpenAi, CloudUse.Voice, typed));

    [Fact]
    public void The_settings_forget_the_models_an_earlier_version_wrote_into_them()
    {
        using var folder = new TempFolder();
        File.WriteAllText(folder.File("voice-over.json"), """{"Engine":"openai","OpenAiModel":"gpt-4o-mini-tts","GeminiModel":"gemini-2.5-flash-preview-tts"}""");

        var settings = VoiceOverSettings.Load(folder.File("voice-over.json"));
        settings.Save(folder.File("voice-over.json"));

        Assert.Equal("openai", settings.Engine); // the file was read
        Assert.Equal(("", "", "", ""), (settings.OpenAiVoiceModel, settings.GeminiVoiceModel, settings.OpenAiHearingModel, settings.GeminiHearingModel));
        Assert.DoesNotContain("gpt-4o-mini-tts", File.ReadAllText(folder.File("voice-over.json")));
    }

    [Fact]
    public async Task The_service_is_asked_for_its_models_with_the_key_in_a_header()
    {
        var openAi = new StubHandler(_ => StubHandler.Text(HttpStatusCode.OK, JsonSerializer.Serialize(new { data = OfOpenAi.Select(id => new { id }) })));

        var voices = await CloudModels.ListAsync(SpeechService.OpenAi, CloudUse.Voice, Key, new HttpClient(openAi), CancellationToken.None);

        Assert.Equal(["gpt-realtime-2.1-mini", "gpt-realtime-2.1", "gpt-4o-mini-tts", "gpt-realtime-2", "tts-1"], voices); // the known ones first
        var (request, _) = Assert.Single(openAi.Requests);
        Assert.Equal("https://api.openai.com/v1/models", request.RequestUri!.ToString());
        Assert.Equal(Key, request.Headers.Authorization!.Parameter);

        var gemini = new StubHandler(_ => StubHandler.Text(HttpStatusCode.OK, """{"models":[{"name":"models/gemini-3.8-flash"},{"name":"models/gemini-3.8-flash-tts"}]}"""));

        Assert.Equal(["gemini-3.8-flash-tts"], await CloudModels.ListAsync(SpeechService.Gemini, CloudUse.Voice, Key, new HttpClient(gemini), CancellationToken.None));
        var asked = Assert.Single(gemini.Requests).Request;
        Assert.Equal(Key, asked.Headers.GetValues("x-goog-api-key").Single());
        Assert.DoesNotContain(Key, asked.RequestUri!.ToString());
    }

    [Theory]
    [InlineData(HttpStatusCode.Unauthorized, "{}")]
    [InlineData(HttpStatusCode.OK, "<html>a page of a proxy</html>")]
    public async Task A_list_that_is_not_given_is_a_failure(HttpStatusCode status, string body)
    {
        var handler = new StubHandler(_ => StubHandler.Text(status, body));

        await Assert.ThrowsAsync<VoiceOverException>(() => CloudModels.ListAsync(SpeechService.OpenAi, CloudUse.Voice, Key, new HttpClient(handler), CancellationToken.None));
    }

    [Fact]
    public void The_model_that_was_picked_is_the_one_that_hears()
    {
        using var http = new HttpClient();

        Assert.Equal("whisper-1", new OpenAiWordRecognizer(Key, http, null).Model);
        Assert.Equal("whisper-2", new OpenAiWordRecognizer(Key, http, null, null, "whisper-2").Model);
        Assert.Equal("gemini-3.5-transcribe", new GeminiWordRecognizer(Key, http, null, null, "").Model);
        Assert.Equal("gemini-4-transcribe", new GeminiWordRecognizer(Key, http, null, null, "gemini-4-transcribe").Model);
    }

    [Fact]
    public void An_answer_with_the_words_and_no_times_is_a_failure_and_not_silence()
    {
        var openAi = Assert.Throws<VoiceOverException>(() => OpenAiWordRecognizer.Read("""{"text":"Good evening to you all.","language":"english"}"""));
        var gemini = Assert.Throws<VoiceOverException>(() => GeminiWordRecognizer.Read("""{"steps":[{"content":[{"type":"text","text":"Good evening to you all."}]}]}"""));

        Assert.All([openAi, gemini], failure =>
        {
            Assert.Equal(VoiceOverFailure.AnalysisFailed, failure.Reason);
            Assert.Contains("when each word is said", failure.Message);
        });
    }

    [Fact]
    public async Task A_model_that_refuses_to_give_times_is_told_which_to_choose()
    {
        if (RealFfmpeg.Path is null)
            return;

        using var folder = new TempFolder();
        WavFile.Write(folder.File("sound.wav"), new float[32000], 16000);
        // What the service said to gpt-transcribe
        var handler = new StubHandler(_ => StubHandler.Text(HttpStatusCode.BadRequest, """{"error":{"message":"response_format 'verbose_json' is not compatible with model 'gpt-transcribe-api-ev3'. Use 'json' or 'text' instead.","code":"unsupported_value"}}"""));
        var recognizer = new OpenAiWordRecognizer(Key, new HttpClient(handler), RealFfmpeg.Path, null, "gpt-transcribe");

        var failure = await Assert.ThrowsAsync<VoiceOverException>(() => recognizer.TranscribeAsync(folder.File("sound.wav"), "en", null, 4, null, CancellationToken.None));

        Assert.Contains("gpt-transcribe", failure.Message);
        Assert.Contains("whisper-1", failure.Message);
        Assert.Contains("gpt-transcribe", Assert.Single(handler.Requests).Body);
    }
}
