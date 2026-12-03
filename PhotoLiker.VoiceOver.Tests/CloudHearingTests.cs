using System.Net;
using System.Text;

namespace PhotoLiker.VoiceOver.Tests;

/// <summary>Step 2 heard by OpenAI's transcription instead of Whisper on this computer, with the key of the person. A stand-in for the Internet answers; nothing leaves the computer.</summary>
public class CloudHearingTests
{
    private const string Key = "sk-test-secret-key-1234";

    private static string Answer(string text, string language, params (string Word, double Start, double End)[] words) =>
        System.Text.Json.JsonSerializer.Serialize(new
        {
            task = "transcribe",
            language,
            duration = 5.0,
            text,
            words = words.Select(w => new { word = w.Word, start = w.Start, end = w.End }),
        });

    private static HttpResponseMessage Json(HttpStatusCode status, string body) => new(status) { Content = new StringContent(body, Encoding.UTF8, "application/json") };

    // A sound of this many seconds: a tone, with a quiet moment of a fifth of a second where it is asked for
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

    private static OpenAiWordRecognizer Recognizer(StubHandler handler, string? ffmpeg = null, Func<string, string?>? languageCodeOf = null) =>
        new(Key, new HttpClient(handler), ffmpeg ?? RealFfmpeg.Path, languageCodeOf ?? (name => name == "ukrainian" ? "uk" : name == "english" ? "en" : null));

    // ── The pieces ──────────────────────────────────────────────────────────

    [Fact]
    public void A_sound_that_is_not_long_is_sent_whole_and_a_sound_with_nothing_in_it_is_not_sent()
    {
        Assert.Equal([(0.0, 5.0)], OpenAiWordRecognizer.Plan(new float[5 * 100], 100));
        Assert.Equal([(0.0, OpenAiWordRecognizer.WholeSeconds)], OpenAiWordRecognizer.Plan(new float[(int)OpenAiWordRecognizer.WholeSeconds * 100], 100)); // twelve minutes is one piece
        Assert.Empty(OpenAiWordRecognizer.Plan(new float[10], 100)); // a tenth of a second
        Assert.Empty(OpenAiWordRecognizer.Plan([], 16000));
    }

    [Fact]
    public void A_long_sound_is_cut_in_pieces_of_about_ten_minutes_each_where_the_sound_is_quietest()
    {
        const int Rate = 100;
        var samples = new float[1800 * Rate];
        Array.Fill(samples, 0.3f);
        Array.Clear(samples, (int)(603.9 * Rate), (int)(0.2 * Rate)); // a pause near the first cut
        Array.Clear(samples, (int)(1195.0 * Rate), (int)(0.3 * Rate)); // and near the second, not at the place it was aimed at

        var pieces = OpenAiWordRecognizer.Plan(samples, Rate);

        Assert.Equal(3, pieces.Count);
        Assert.Equal(0, pieces[0].Start);
        Assert.Equal(604.0, pieces[0].End, 0.15); // in the pause, not in the middle of a word
        Assert.Equal(pieces[0].End, pieces[1].Start);
        Assert.Equal(1195.1, pieces[1].End, 0.2);
        Assert.Equal(pieces[1].End, pieces[2].Start);
        Assert.Equal(1800.0, pieces[2].End);
    }

    [Theory]
    [InlineData(725)]
    [InlineData(1300)]
    [InlineData(3600)]
    [InlineData(5431)]
    public void The_pieces_follow_each_other_cover_the_whole_sound_and_none_is_too_long_for_the_service(int seconds)
    {
        var pieces = OpenAiWordRecognizer.Plan(new float[seconds * 10], 10);

        Assert.Equal(0, pieces[0].Start);
        Assert.Equal(seconds, pieces[^1].End);
        for (var i = 1; i < pieces.Count; i++)
            Assert.Equal(pieces[i - 1].End, pieces[i].Start);
        Assert.All(pieces, p => Assert.InRange(p.End - p.Start, 1, OpenAiWordRecognizer.WholeSeconds + 1));
    }

    // ── The words ───────────────────────────────────────────────────────────

    [Fact]
    public void The_words_get_the_punctuation_that_the_text_has_because_the_list_of_words_of_the_service_has_none()
    {
        var words = OpenAiWordRecognizer.Punctuated(
            [("Привіт", 0.1, 0.4), ("це", 0.45, 0.6), ("Лена", 0.65, 1.0), ("Добрий", 1.2, 1.5), ("день", 1.55, 1.9)],
            "Привіт, це Лена. Добрий день!");

        Assert.Equal(["Привіт,", "це", "Лена.", "Добрий", "день!"], words.Select(w => w.Text));
        Assert.Equal([0.1, 0.45, 0.65, 1.2, 1.55], words.Select(w => w.Start));
        Assert.Equal([0.4, 0.6, 1.0, 1.5, 1.9], words.Select(w => w.End));
    }

    [Fact]
    public void A_word_that_the_text_writes_differently_keeps_the_words_after_it_in_step()
    {
        // The text has a dash and quotes the list does not have, and writes a number as a figure; the word with no match stays as the service wrote it
        var words = OpenAiWordRecognizer.Punctuated(
            [("He", 0, 1), ("said", 1, 2), ("twenty", 2, 3), ("five", 3, 4), ("yes", 4, 5)],
            "\"He said\" — 25 yes.");

        Assert.Equal(["\"He", "said\"", "twenty", "five", "yes."], words.Select(w => w.Text));
    }

    [Fact]
    public void An_answer_is_read_as_words_with_times_and_the_language_the_service_heard()
    {
        var (language, words) = OpenAiWordRecognizer.Read(Answer("Hello, world.", "english", ("Hello", 0.5, 0.9), ("world", 1.0, 1.4)));

        Assert.Equal("english", language);
        Assert.Equal(["Hello,", "world."], words.Select(w => w.Text));
        Assert.Equal(1.0, words[1].Start);
    }

    [Theory]
    [InlineData("Thanks for watching!")]
    [InlineData("[Music]")]
    [InlineData("Продолжение следует...")]
    [InlineData("")]
    public void What_the_model_writes_for_silence_or_music_is_no_speech(string text)
    {
        var (_, words) = OpenAiWordRecognizer.Read(Answer(text, "english", ("Thanks", 0, 1), ("for", 1, 2), ("watching", 2, 3)));

        Assert.Empty(words);
    }

    [Theory]
    [InlineData("not json at all")]
    [InlineData("{\"words\":[{\"word\":\"a\"}]}")] // a word with no time
    public void An_answer_that_is_not_what_the_service_sends_is_a_failure_of_the_hearing(string body)
    {
        var failure = Assert.Throws<VoiceOverException>(() => OpenAiWordRecognizer.Read(body));

        Assert.Equal(VoiceOverFailure.AnalysisFailed, failure.Reason);
    }

    [Fact]
    public void An_answer_with_no_words_is_a_sound_with_no_speech_and_is_not_a_failure()
    {
        var (_, words) = OpenAiWordRecognizer.Read("{\"text\":\"\",\"language\":\"english\"}");

        Assert.Empty(words);
    }

    // ── The request ─────────────────────────────────────────────────────────

    [Fact]
    public async Task The_sound_is_sent_as_a_small_MP3_with_the_model_the_language_and_the_names_and_the_key_in_the_header_alone()
    {
        if (RealFfmpeg.Path is null)
            return;

        using var folder = new TempFolder();
        var wav = Sound(folder, 5);
        var handler = new StubHandler(_ => Json(HttpStatusCode.OK, Answer("Привіт, це Лена.", "ukrainian", ("Привіт", 0.1, 0.4), ("це", 0.45, 0.6), ("Лена", 0.65, 1.0))));
        var progress = new List<double>();

        var transcript = await Recognizer(handler).TranscribeAsync(wav, "uk", "Лена, Злата", 4, new Progress<double>(progress.Add), CancellationToken.None);

        var (request, body) = Assert.Single(handler.Requests);
        Assert.Equal(OpenAiWordRecognizer.Address, request.RequestUri!.ToString());
        Assert.Equal(("Bearer", Key), (request.Headers.Authorization!.Scheme, request.Headers.Authorization.Parameter));
        Assert.DoesNotContain(Key, request.RequestUri.ToString());
        Assert.DoesNotContain(Key, body); // the key goes in the header and nowhere else
        Assert.Contains("name=model", body);
        Assert.Contains("whisper-1", body);
        Assert.Contains("verbose_json", body);
        Assert.Contains("timestamp_granularities[]", body);
        Assert.Contains("name=language", body);
        Assert.Contains("Лена, Злата", body); // the names and terms that are likely
        Assert.Contains("filename=sound.mp3", body);
        Assert.Contains("audio/mpeg", body);

        Assert.Equal("uk", transcript.Language);
        Assert.Equal(5.0, transcript.Duration, 2);
        Assert.Equal(["Привіт,", "це", "Лена."], transcript.Words.Select(w => w.Text));
        Assert.Equal(0, progress.First());
        Assert.Equal(1, progress.Last());
    }

    [Fact]
    public async Task With_no_language_asked_the_service_is_left_to_hear_it_and_the_program_gets_the_code_of_it()
    {
        if (RealFfmpeg.Path is null)
            return;

        using var folder = new TempFolder();
        var handler = new StubHandler(_ => Json(HttpStatusCode.OK, Answer("Hello.", "english", ("Hello", 0.1, 0.5))));

        var transcript = await Recognizer(handler).TranscribeAsync(Sound(folder, 3), "auto", null, 4, null, CancellationToken.None);

        var (_, body) = Assert.Single(handler.Requests);
        Assert.DoesNotContain("name=language", body);
        Assert.DoesNotContain("name=prompt", body);
        Assert.Equal("en", transcript.Language); // "english" is how the service says it
    }

    [Fact]
    public async Task A_long_sound_is_sent_in_pieces_each_asked_in_the_language_the_first_was_heard_in_and_the_times_are_put_back()
    {
        if (RealFfmpeg.Path is null)
            return;

        using var folder = new TempFolder();
        var wav = Sound(folder, 730, quietAt: 605);
        var calls = 0;
        var handler = new StubHandler(_ => Json(HttpStatusCode.OK, calls++ == 0
            ? Answer("First.", "ukrainian", ("First", 1.0, 1.5))
            : Answer("Second.", "ukrainian", ("Second", 2.0, 2.5))));
        var progress = new List<double>();

        var transcript = await Recognizer(handler).TranscribeAsync(wav, "auto", null, 4, new Progress<double>(progress.Add), CancellationToken.None);

        Assert.Equal(2, handler.Requests.Count);
        Assert.DoesNotContain("name=language", handler.Requests[0].Body);
        Assert.Contains("name=language", handler.Requests[1].Body); // the second piece is not left to guess
        Assert.Equal("uk", transcript.Language);
        Assert.Equal(["First.", "Second."], transcript.Words.Select(w => w.Text));
        Assert.Equal(1.0, transcript.Words[0].Start);
        Assert.Equal(605 + 2.0, transcript.Words[1].Start, 0.2); // the second piece begins where the first was cut: in the pause
        Assert.Equal(730.0, transcript.Duration, 1);
        await Task.Delay(100); // the progress is posted to the thread it was made on
        Assert.Contains(0.5, progress);
        Assert.Equal(1, progress[^1]);
    }

    // ── What goes wrong ─────────────────────────────────────────────────────

    [Fact]
    public async Task A_key_that_is_not_accepted_is_told_with_what_the_service_said_and_without_the_key()
    {
        if (RealFfmpeg.Path is null)
            return;

        using var folder = new TempFolder();
        var handler = new StubHandler(_ => Json(HttpStatusCode.Unauthorized, "{\"error\":{\"message\":\"Incorrect API key provided: " + Key + ".\"}}"));

        var failure = await Assert.ThrowsAsync<VoiceOverException>(() => Recognizer(handler).TranscribeAsync(Sound(folder, 2), "uk", null, 4, null, CancellationToken.None));

        Assert.Equal(VoiceOverFailure.AnalysisFailed, failure.Reason);
        Assert.Contains("401", failure.Message);
        Assert.Contains("Incorrect API key", failure.Message);
        Assert.DoesNotContain(Key, failure.Message);
        Assert.Single(handler.Requests); // a refusal is not asked again
    }

    [Fact]
    public async Task A_service_that_is_busy_is_asked_again_and_the_answer_is_used()
    {
        if (RealFfmpeg.Path is null)
            return;

        using var folder = new TempFolder();
        var calls = 0;
        var handler = new StubHandler(_ => calls++ == 0 ? Json((HttpStatusCode)429, "{\"error\":{\"message\":\"slow down\"}}") : Json(HttpStatusCode.OK, Answer("Hi.", "english", ("Hi", 0, 0.4))));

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
            : Json(HttpStatusCode.OK, Answer("Hi.", "english", ("Hi", 0, 0.4))));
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

        Assert.Equal(VoiceOverFailure.AnalysisFailed, failure.Reason);
        Assert.Contains("could not be reached", failure.Message);
        Assert.DoesNotContain(Key, failure.Message);
        Assert.Equal(3, handler.Requests.Count); // asked three times
    }

    [Fact]
    public async Task Stopping_while_the_service_is_working_stops_at_once()
    {
        if (RealFfmpeg.Path is null)
            return;

        using var folder = new TempFolder();
        using var stop = new CancellationTokenSource();
        var handler = new WaitingHandler(stop);

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => new OpenAiWordRecognizer(Key, new HttpClient(handler), RealFfmpeg.Path).TranscribeAsync(Sound(folder, 2), "en", null, 4, null, stop.Token));
    }

    // A service that never answers: the request is on its way when the person presses Stop
    private sealed class WaitingHandler(CancellationTokenSource stop) : HttpMessageHandler
    {
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            stop.Cancel();
            await Task.Delay(Timeout.Infinite, cancellationToken);
            return new HttpResponseMessage();
        }
    }

    [Fact]
    public async Task When_ffmpeg_cannot_make_the_MP3_nothing_is_sent_and_the_failure_is_told()
    {
        using var folder = new TempFolder();
        var broken = folder.File("ffmpeg-stand-in.cmd");
        File.WriteAllText(broken, "@echo off\r\necho no encoder 1>&2\r\nexit /b 1\r\n");
        var handler = new StubHandler(_ => Json(HttpStatusCode.OK, Answer("x", "english")));

        var failure = await Assert.ThrowsAsync<VoiceOverException>(() => Recognizer(handler, ffmpeg: broken).TranscribeAsync(Sound(folder, 2), "en", null, 4, null, CancellationToken.None));

        Assert.Equal(VoiceOverFailure.SoundFailed, failure.Reason);
        Assert.Empty(handler.Requests);
    }

    // ── The settings ────────────────────────────────────────────────────────

    [Fact]
    public void The_words_are_heard_on_this_computer_until_the_person_says_otherwise_and_the_choice_is_kept_by_its_name()
    {
        using var folder = new TempFolder();
        Assert.Equal(HearingService.Local, new VoiceOverSettings().HearWith);

        new VoiceOverSettings { HearWith = HearingService.OpenAi }.Save(folder.File("s.json"));

        Assert.Equal(HearingService.OpenAi, VoiceOverSettings.Load(folder.File("s.json")).HearWith);
        Assert.Contains("\"OpenAi\"", File.ReadAllText(folder.File("s.json")));
        Assert.Equal(HearingService.Local, new VoiceOverSettings { HearWith = (HearingService)77 }.Normalized().HearWith);
    }
}
