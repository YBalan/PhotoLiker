using System.IO.Compression;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace PhotoLiker.VoiceOver.Tests;

/// <summary>A server of the Internet that answers from a table (an address begins with a key), and keeps the requests it was asked.</summary>
internal sealed class StubHandler(Func<HttpRequestMessage, HttpResponseMessage> answer) : HttpMessageHandler
{
    public List<(HttpRequestMessage Request, string Body)> Requests { get; } = [];

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        Requests.Add((request, request.Content is null ? "" : await request.Content.ReadAsStringAsync(cancellationToken)));
        return answer(request);
    }

    public static HttpResponseMessage Bytes(byte[] data) => new(HttpStatusCode.OK) { Content = new ByteArrayContent(data) };

    public static HttpResponseMessage Text(HttpStatusCode status, string text) => new(status) { Content = new StringContent(text, Encoding.UTF8, "application/json") };
}

public class PiperCatalogTests
{
    [Fact]
    public void Every_voice_has_a_checksum_an_address_at_a_fixed_revision_and_a_language_of_the_three()
    {
        Assert.NotEmpty(PiperCatalog.All);
        Assert.Equal(PiperCatalog.All.Count, PiperCatalog.All.Select(m => m.Id).Distinct().Count());
        foreach (var model in PiperCatalog.All)
        {
            Assert.Matches("^[0-9a-f]{64}$", model.OnnxSha256);
            Assert.Matches("^[0-9a-f]{64}$", model.JsonSha256);
            Assert.Contains(PiperModel.Revision, model.OnnxUrl);
            Assert.EndsWith(model.Id + ".onnx", model.OnnxUrl);
            Assert.EndsWith(".onnx.json", model.JsonUrl);
            Assert.Contains(model.Language, new[] { "uk", "ru", "en" });
            Assert.True(model.Bytes > 50_000_000);
            Assert.NotEmpty(model.Speakers);
            Assert.StartsWith(model.Language, model.Id);
        }

        Assert.Matches("^[0-9a-f]{64}$", PiperCatalog.EngineSha256);
        Assert.Contains(PiperCatalog.EngineVersion, PiperCatalog.EngineUrl);
    }

    [Fact]
    public void Each_of_the_three_languages_has_a_man_and_a_woman()
    {
        foreach (var language in new[] { "uk", "ru", "en" })
        {
            var genders = PiperCatalog.All.Where(m => m.Language == language).SelectMany(m => m.Speakers).Select(s => s.Gender).Distinct().ToList();
            Assert.Contains("Male", genders);
            Assert.Contains("Female", genders);
        }
    }

    [Fact]
    public async Task The_voices_of_a_language_are_listed_one_for_each_speaker_with_the_size_of_the_download()
    {
        var voices = await new PiperEngine("nowhere").VoicesAsync("uk", CancellationToken.None);

        Assert.Equal(3, voices.Count);
        Assert.All(voices, v => Assert.StartsWith("uk_UA-ukrainian_tts-medium/", v.Id));
        Assert.Contains(voices, v => v.Title.StartsWith("Mykyta") && v.Gender == "Male");
        Assert.All(voices, v => Assert.Contains("77 MB", v.Title));
        Assert.Equal("piper:" + voices[0].Id, voices[0].Key);
        Assert.Empty(await new PiperEngine("nowhere").VoicesAsync("de", CancellationToken.None));
        Assert.Equal(PiperCatalog.All.First(m => m.Id == "ru_RU-irina-medium"), PiperCatalog.ModelOf((await new PiperEngine("x").VoicesAsync("ru", CancellationToken.None)).First(v => v.Id == "ru_RU-irina-medium")));
    }

    [Fact]
    public void What_is_missing_is_counted_in_bytes()
    {
        using var folder = new TempFolder();
        var irina = new VoiceInfo("piper", "ru_RU-irina-medium", "Irina", "ru");
        var lessac = new VoiceInfo("piper", "en_US-lessac-medium", "Lessac", "en");

        Assert.Equal(PiperCatalog.EngineBytes + 63201294 * 2, PiperCatalog.BytesToDownload(folder.Path, [irina, lessac]));
        Assert.Equal(0, PiperCatalog.BytesToDownload(folder.Path, [new VoiceInfo("windows", "x", "x", "en")]));

        Directory.CreateDirectory(Path.GetDirectoryName(PiperCatalog.EnginePath(folder.Path))!);
        File.WriteAllText(PiperCatalog.EnginePath(folder.Path), "x");
        Assert.Equal(63201294 * 2, PiperCatalog.BytesToDownload(folder.Path, [irina, lessac]));
    }
}

public class PiperDownloadTests
{
    private static string Sha(byte[] data) => Convert.ToHexString(SHA256.HashData(data)).ToLowerInvariant();

    private static byte[] EngineZip()
    {
        using var stream = new MemoryStream();
        using (var zip = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach (var name in new[] { "piper/piper.exe", "piper/espeak-ng-data/voices.txt" })
            {
                using var writer = new StreamWriter(zip.CreateEntry(name).Open());
                writer.Write("content of " + name);
            }
        }

        return stream.ToArray();
    }

    [Fact]
    public async Task The_program_and_a_voice_are_downloaded_checked_and_put_in_place()
    {
        using var folder = new TempFolder();
        var zip = EngineZip();
        var onnx = Encoding.UTF8.GetBytes("pretend voice model");
        var json = Encoding.UTF8.GetBytes("{\"audio\":{\"sample_rate\":22050}}");
        var model = new PiperModel("en_US-test-medium", "en", "Test", "en/en_US/test/medium", onnx.Length, Sha(onnx), Sha(json), [new PiperSpeaker(0, "Test", "Female")]);
        using var http = new HttpClient(new StubHandler(request => request.RequestUri!.AbsolutePath switch
        {
            var p when p.EndsWith("engine.zip") => StubHandler.Bytes(zip),
            var p when p.EndsWith(".onnx.json") => StubHandler.Bytes(json),
            var p when p.EndsWith(".onnx") => StubHandler.Bytes(onnx),
            _ => new HttpResponseMessage(HttpStatusCode.NotFound),
        }));
        var seen = new List<string>();

        await PiperCatalog.DownloadAsync(folder.Path, [model], http, "https://example.test/engine.zip", Sha(zip), new Progress<DownloadStatus>(s => seen.Add(s.What)), CancellationToken.None);

        Assert.True(File.Exists(PiperCatalog.EnginePath(folder.Path)));
        Assert.True(File.Exists(Path.Combine(PiperCatalog.EngineFolder(folder.Path), "piper", "espeak-ng-data", "voices.txt")));
        Assert.True(PiperCatalog.IsVoiceInstalled(folder.Path, model));
        Assert.Equal(onnx, File.ReadAllBytes(PiperCatalog.VoicePath(folder.Path, model)));
        Assert.Empty(Directory.EnumerateFiles(folder.Path, "*.part", SearchOption.AllDirectories));
        Assert.Empty(Directory.EnumerateFiles(folder.Path, "*.zip", SearchOption.AllDirectories));
        Assert.Contains("Test", seen);
    }

    [Fact]
    public async Task What_is_already_there_is_not_downloaded_again()
    {
        using var folder = new TempFolder();
        var onnx = Encoding.UTF8.GetBytes("model");
        var model = new PiperModel("en_US-test-medium", "en", "Test", "en/en_US/test/medium", onnx.Length, Sha(onnx), Sha(onnx), [new PiperSpeaker(0, "Test", "Female")]);
        Directory.CreateDirectory(Path.GetDirectoryName(PiperCatalog.EnginePath(folder.Path))!);
        File.WriteAllText(PiperCatalog.EnginePath(folder.Path), "x");
        Directory.CreateDirectory(Path.GetDirectoryName(PiperCatalog.VoicePath(folder.Path, model))!);
        File.WriteAllText(PiperCatalog.VoicePath(folder.Path, model), "x");
        File.WriteAllText(PiperCatalog.VoicePath(folder.Path, model) + ".json", "x");
        var handler = new StubHandler(_ => new HttpResponseMessage(HttpStatusCode.InternalServerError));

        await PiperCatalog.DownloadAsync(folder.Path, [model], new HttpClient(handler), "https://example.test/e.zip", "00", null, CancellationToken.None);

        Assert.Empty(handler.Requests);
    }

    [Fact]
    public async Task A_file_that_is_not_the_one_that_was_tested_is_refused_and_leaves_nothing()
    {
        using var folder = new TempFolder();
        var onnx = Encoding.UTF8.GetBytes("model");
        var model = new PiperModel("en_US-test-medium", "en", "Test", "en/en_US/test/medium", onnx.Length, Sha(onnx), Sha(onnx), [new PiperSpeaker(0, "Test", "Female")]);
        Directory.CreateDirectory(Path.GetDirectoryName(PiperCatalog.EnginePath(folder.Path))!);
        File.WriteAllText(PiperCatalog.EnginePath(folder.Path), "x");
        using var http = new HttpClient(new StubHandler(_ => StubHandler.Bytes(Encoding.UTF8.GetBytes("something else"))));

        var failure = await Assert.ThrowsAsync<VoiceOverException>(() => PiperCatalog.DownloadAsync(folder.Path, [model], http, "https://example.test/e.zip", "00", null, CancellationToken.None));

        Assert.Equal(VoiceOverFailure.ModelMissing, failure.Reason);
        Assert.False(PiperCatalog.IsVoiceInstalled(folder.Path, model));
        Assert.Empty(Directory.EnumerateFiles(Path.Combine(folder.Path, "piper", "voices")));
    }

    [Fact]
    public async Task A_server_that_says_no_is_a_failure_that_says_which_file()
    {
        using var folder = new TempFolder();
        var model = PiperCatalog.All[1];
        Directory.CreateDirectory(Path.GetDirectoryName(PiperCatalog.EnginePath(folder.Path))!);
        File.WriteAllText(PiperCatalog.EnginePath(folder.Path), "x");
        using var http = new HttpClient(new StubHandler(_ => new HttpResponseMessage(HttpStatusCode.NotFound)));

        var failure = await Assert.ThrowsAsync<VoiceOverException>(() => PiperCatalog.DownloadAsync(folder.Path, [model], http, "https://example.test/e.zip", "00", null, CancellationToken.None));

        Assert.Equal(VoiceOverFailure.ModelMissing, failure.Reason);
        Assert.Contains(model.Title, failure.Message);
    }
}

public class PiperEngineTests
{
    // A stand-in for piper.exe: a batch file that writes down the arguments it was started with and the text it was given, and "says" a prepared raw sound on its standard output
    // (the bytes of the sound are only 0 and 1: the batch language would stop at a byte 26)
    private static (PiperEngine Engine, string Models) StandIn(TempFolder folder, PiperModel model, bool fail = false, int sampleRate = 16000, string? settings = null)
    {
        var models = folder.File("models");
        Directory.CreateDirectory(Path.GetDirectoryName(PiperCatalog.VoicePath(models, model))!);
        File.WriteAllText(PiperCatalog.VoicePath(models, model), "model");
        File.WriteAllText(PiperCatalog.VoicePath(models, model) + ".json", settings ?? "{\"audio\":{\"sample_rate\":" + sampleRate + "}}");
        File.WriteAllBytes(folder.File("says.raw"), [.. Enumerable.Repeat<byte>(0, 0).Concat(Enumerable.Range(0, sampleRate).SelectMany(_ => new byte[] { 0, 1 }))]);
        var script = folder.File("piper.cmd");
        File.WriteAllText(script, string.Join("\r\n",
            "@echo off",
            "echo %*> \"%~dp0args.txt\"",
            "more > \"%~dp0stdin.txt\"",
            fail ? "echo terminate called after throwing an instance of std::runtime_error 1>&2\r\nexit /b -1073740791" : "type \"%~dp0says.raw\"",
            ""));
        return (new PiperEngine(models, script), models);
    }

    [Fact]
    public async Task A_phrase_is_said_with_the_sound_read_from_piper_and_the_text_given_as_ascii_json()
    {
        using var folder = new TempFolder();
        var model = PiperCatalog.All.First(m => m.Id == "uk_UA-ukrainian_tts-medium");
        var (engine, _) = StandIn(folder, model);
        var voice = (await engine.VoicesAsync("uk", CancellationToken.None)).First(v => v.Title.StartsWith("Mykyta"));
        // The folder of the video has Ukrainian letters in its name, as a family's folders do: the path never reaches Piper
        var wav = Path.Combine(folder.Path, "Відео дня народження voice-over", "phrases", "0001.wav");

        await engine.SynthesizeAsync("Привіт, світе\r\nsecond line", voice, 1.2, wav, CancellationToken.None);

        var pcm = WavFile.Read(wav);
        Assert.Equal(16000, pcm.SampleRate); // the rate is the voice's own, from its settings file
        Assert.Equal(1.0, pcm.Seconds, 2);
        var args = File.ReadAllText(folder.File("args.txt"));
        Assert.Contains("--output-raw", args);
        Assert.Contains("--json-input", args);
        Assert.DoesNotContain("--output_file", args);
        Assert.DoesNotContain("--quiet", args);
        Assert.DoesNotContain("Відео", args);
        Assert.Contains("--length_scale 0.833", args);
        var input = File.ReadAllBytes(folder.File("stdin.txt"));
        Assert.All(input, b => Assert.True(b < 128, "the input is plain ASCII")); // the letters are written as codes
        var line = System.Text.Encoding.ASCII.GetString(input).Trim();
        using var json = System.Text.Json.JsonDocument.Parse(line);
        Assert.Equal("Привіт, світе second line", json.RootElement.GetProperty("text").GetString()); // one line, one phrase
        Assert.Equal(1, json.RootElement.GetProperty("speaker_id").GetInt32()); // Mykyta
    }

    // The settings of Ryan, Amy, Denis and Dmitri: the program of 2023.11.14 stops on them with: "aɪ" is not a single codepoint (ids=161,). The names x and X are both there (as in the real files:
    // a reader of JSON that ignores the case of a name would fail on them); the last one is a character outside the Basic Multilingual Plane, which is two UTF-16 units but one codepoint
    private const string TwoLetterSounds =
        "{\"audio\":{\"sample_rate\":22050},\"espeak\":{\"voice\":\"en-us\"},\"num_speakers\":1,\"inference\":{\"noise_scale\":0.667},"
        + "\"phoneme_id_map\":{\"_\":[0],\"x\":[5],\"X\":[6],\"a\":[14],\"\\u026a\":[74],\"a\\u026a\":[161],\"a\\u028a\":[162],\"\\u0254\\u026a\":[163],\"e\\u026a\":[164],\"o\\u028a\":[165],\"\\ud83d\\ude00\":[170]}}";

    [Fact]
    public void A_voice_with_two_letter_sounds_is_given_a_copy_of_its_settings_without_them()
    {
        using var folder = new TempFolder();
        var voice = folder.File("en_US-ryan-medium.onnx");
        File.WriteAllText(voice + ".json", TwoLetterSounds);
        var before = File.ReadAllBytes(voice + ".json");

        var settings = PiperEngine.SettingsForEngine(voice);

        Assert.Equal(voice + ".engine.json", settings);
        Assert.Equal(before, File.ReadAllBytes(voice + ".json")); // the downloaded file is as it was (its checksum is checked)
        var bytes = File.ReadAllBytes(settings);
        Assert.All(bytes, b => Assert.True(b < 128, "the copy is plain ASCII"));
        using var json = System.Text.Json.JsonDocument.Parse(bytes);
        var names = json.RootElement.GetProperty("phoneme_id_map").EnumerateObject().Select(p => p.Name).ToList();
        Assert.Equal(new[] { "_", "x", "X", "a", "\u026a", "\U0001F600" }, names); // every one-character name stays, the five of two characters are gone
        Assert.Equal(22050, json.RootElement.GetProperty("audio").GetProperty("sample_rate").GetInt32());
        Assert.Equal("en-us", json.RootElement.GetProperty("espeak").GetProperty("voice").GetString());
        Assert.Equal(1, json.RootElement.GetProperty("num_speakers").GetInt32());
        Assert.Equal(0.667, json.RootElement.GetProperty("inference").GetProperty("noise_scale").GetDouble());

        var written = File.GetLastWriteTimeUtc(settings);
        Thread.Sleep(30);
        Assert.Equal(settings, PiperEngine.SettingsForEngine(voice));
        Assert.Equal(written, File.GetLastWriteTimeUtc(settings)); // the same copy is not written again
    }

    [Theory]
    [InlineData("{\"audio\":{\"sample_rate\":16000},\"phoneme_id_map\":{\"a\":[1],\"b\":[2]}}")]
    [InlineData("{\"audio\":{\"sample_rate\":16000}}")]
    [InlineData("not json")]
    [InlineData("[1,2]")]
    public void A_voice_with_no_such_sound_is_given_its_own_settings(string text)
    {
        using var folder = new TempFolder();
        var voice = folder.File("v.onnx");
        File.WriteAllText(voice + ".json", text);

        Assert.Equal(voice + ".json", PiperEngine.SettingsForEngine(voice));
        Assert.False(File.Exists(voice + ".engine.json"));
    }

    [Fact]
    public async Task Piper_is_started_with_the_copy_of_the_settings_of_a_voice_that_has_two_letter_sounds()
    {
        using var folder = new TempFolder();
        var model = PiperCatalog.All.First(m => m.Id == "en_US-ryan-medium");
        var (engine, models) = StandIn(folder, model, settings: TwoLetterSounds);
        var voice = (await engine.VoicesAsync("en", CancellationToken.None)).First(v => v.Title.StartsWith("Ryan"));

        await engine.SynthesizeAsync("Hello", voice, 1, folder.File("out.wav"), CancellationToken.None);

        var args = File.ReadAllText(folder.File("args.txt"));
        Assert.Contains("--config " + PiperCatalog.VoicePath(models, model) + ".engine.json", args);
        Assert.DoesNotContain("--config " + PiperCatalog.VoicePath(models, model) + ".json", args);
        Assert.Equal(22050, WavFile.Read(folder.File("out.wav")).SampleRate); // the rate is read from the settings
    }

    [Fact]
    public void The_line_for_a_voice_of_one_speaker_has_no_speaker_and_quotes_are_safe()
    {
        var line = PiperEngine.JsonLine("He said \"hi\" — it's 5 < 6", null);

        Assert.EndsWith("\n", line);
        Assert.Single(line.TrimEnd().Split('\n'));
        using var json = System.Text.Json.JsonDocument.Parse(line);
        Assert.Equal("He said \"hi\" — it's 5 < 6", json.RootElement.GetProperty("text").GetString());
        Assert.False(json.RootElement.TryGetProperty("speaker_id", out _));
        Assert.All(line, c => Assert.True(c < 128));
    }

    [Theory]
    [InlineData("{\"audio\":{\"sample_rate\":16000}}", 16000)]
    [InlineData("{\"audio\":{}}", 22050)]
    [InlineData("not json", 22050)]
    [InlineData("{\"audio\":{\"sample_rate\":0}}", 22050)]
    public void The_rate_of_the_sound_is_read_from_the_settings_of_the_voice(string json, int expected)
    {
        using var folder = new TempFolder();
        File.WriteAllText(folder.File("v.json"), json);

        Assert.Equal(expected, PiperEngine.SampleRateOf(folder.File("v.json")));
        Assert.Equal(22050, PiperEngine.SampleRateOf(folder.File("none.json")));
    }

    [Fact]
    public async Task A_program_that_stops_is_a_failure_of_the_voice_that_shows_what_it_said_and_its_code()
    {
        using var folder = new TempFolder();
        var model = PiperCatalog.All.First(m => m.Id == "en_US-amy-medium");
        var (engine, _) = StandIn(folder, model, fail: true);
        var voice = (await engine.VoicesAsync("en", CancellationToken.None)).First(v => v.Title.StartsWith("Amy"));

        var failure = await Assert.ThrowsAsync<VoiceOverException>(() => engine.SynthesizeAsync("Hi", voice, 1, folder.File("out.wav"), CancellationToken.None));

        Assert.Equal(VoiceOverFailure.VoiceFailed, failure.Reason);
        Assert.Contains("0xC0000409", failure.Message);
        Assert.Contains("terminate called after throwing", failure.Message);
        Assert.False(File.Exists(folder.File("out.wav")));
    }

    [Fact]
    public async Task A_voice_or_a_program_that_is_not_downloaded_is_said_to_be_missing()
    {
        using var folder = new TempFolder();
        var engine = new PiperEngine(folder.File("models"));
        var voice = (await engine.VoicesAsync("en", CancellationToken.None))[0];

        var failure = await Assert.ThrowsAsync<VoiceOverException>(() => engine.SynthesizeAsync("Hi", voice, 1, folder.File("out.wav"), CancellationToken.None));
        var foreign = await Assert.ThrowsAsync<VoiceOverException>(() => engine.SynthesizeAsync("Hi", new VoiceInfo("windows", "David", "David", "en"), 1, folder.File("out.wav"), CancellationToken.None));

        Assert.Equal(VoiceOverFailure.ModelMissing, failure.Reason);
        Assert.Equal(VoiceOverFailure.VoiceFailed, foreign.Reason);
    }
}

public class WindowsVoiceEngineTests
{
    [Fact]
    public async Task The_voices_of_a_language_are_listed_and_one_of_them_says_a_text()
    {
        var engine = new WindowsVoiceEngine();
        var voices = await engine.VoicesAsync("en", CancellationToken.None);
        if (voices.Count == 0)
            return; // a Windows with no English voice (a server)

        using var folder = new TempFolder();
        Assert.All(voices, v => Assert.Equal("en", v.Language));

        await engine.SynthesizeAsync("This is a test.", voices[0], 1.0, folder.File("a.wav"), CancellationToken.None);
        await engine.SynthesizeAsync("This is a test.", voices[0], 1.5, folder.File("b.wav"), CancellationToken.None);

        var normal = WavFile.Read(folder.File("a.wav"));
        var fast = WavFile.Read(folder.File("b.wav"));
        Assert.True(normal.Seconds > 0.5);
        Assert.True(fast.Seconds < normal.Seconds);
    }

    [Fact]
    public async Task A_language_with_no_voice_has_an_empty_list()
    {
        Assert.Empty(await new WindowsVoiceEngine().VoicesAsync("zz", CancellationToken.None));
    }

    [Fact]
    public async Task A_voice_that_is_not_installed_is_a_failure_of_the_voice()
    {
        using var folder = new TempFolder();

        var failure = await Assert.ThrowsAsync<VoiceOverException>(() => new WindowsVoiceEngine().SynthesizeAsync("Hi", new VoiceInfo("windows", "No Such Voice", "No Such Voice", "en"), 1, folder.File("a.wav"), CancellationToken.None));

        Assert.Equal(VoiceOverFailure.VoiceFailed, failure.Reason);
    }
}

public class CloudSpeechTests
{
    private const string Key = "sk-test-SECRET-key-123";

    [Fact]
    public async Task OpenAI_is_asked_for_a_wav_with_the_key_in_a_header_and_not_in_the_address()
    {
        using var folder = new TempFolder();
        var wav = new MemoryStream();
        WavFile.Write(wav, new float[2400], 24000);
        var handler = new StubHandler(_ => StubHandler.Bytes(wav.ToArray()));
        var engine = new CloudSpeechEngine(SpeechService.OpenAi, Key, "gpt-4o-mini-tts", new HttpClient(handler));
        var voice = (await engine.VoicesAsync("uk", CancellationToken.None)).First(v => v.Id == "coral");

        await engine.SynthesizeAsync("Привіт", voice, 1.25, folder.File("a.wav"), CancellationToken.None);

        var (request, body) = Assert.Single(handler.Requests);
        Assert.Equal("https://api.openai.com/v1/audio/speech", request.RequestUri!.ToString());
        Assert.Equal("Bearer", request.Headers.Authorization!.Scheme);
        Assert.Equal(Key, request.Headers.Authorization.Parameter);
        Assert.DoesNotContain(Key, request.RequestUri.ToString());
        using var json = JsonDocument.Parse(body);
        Assert.Equal("gpt-4o-mini-tts", json.RootElement.GetProperty("model").GetString());
        Assert.Equal("Привіт", json.RootElement.GetProperty("input").GetString());
        Assert.Equal("coral", json.RootElement.GetProperty("voice").GetString());
        Assert.Equal("wav", json.RootElement.GetProperty("response_format").GetString());
        Assert.Equal(1.25, json.RootElement.GetProperty("speed").GetDouble());
        Assert.Equal(0.1, WavFile.Read(folder.File("a.wav")).Seconds, 2);
    }

    [Fact]
    public async Task Gemini_is_asked_for_audio_and_its_raw_samples_are_made_a_wav()
    {
        using var folder = new TempFolder();
        var pcm = new byte[4800];
        for (var i = 0; i < 2400; i++)
            BitConverter.GetBytes((short)(i % 100 * 100)).CopyTo(pcm, i * 2);
        var reply = JsonSerializer.Serialize(new { candidates = new[] { new { content = new { parts = new[] { new { inlineData = new { mimeType = "audio/L16;codec=pcm;rate=24000", data = Convert.ToBase64String(pcm) } } } } } } });
        var handler = new StubHandler(_ => StubHandler.Text(HttpStatusCode.OK, reply));
        var engine = new CloudSpeechEngine(SpeechService.Gemini, Key, "gemini-test-tts", new HttpClient(handler));
        var voice = (await engine.VoicesAsync("en", CancellationToken.None)).First(v => v.Id == "Kore");

        await engine.SynthesizeAsync("Hello", voice, 1, folder.File("a.wav"), CancellationToken.None);

        var (request, body) = Assert.Single(handler.Requests);
        Assert.Equal("https://generativelanguage.googleapis.com/v1beta/models/gemini-test-tts:generateContent", request.RequestUri!.ToString());
        Assert.Equal(Key, request.Headers.GetValues("x-goog-api-key").Single());
        Assert.DoesNotContain(Key, request.RequestUri.ToString());
        using var json = JsonDocument.Parse(body);
        Assert.Equal("AUDIO", json.RootElement.GetProperty("generationConfig").GetProperty("responseModalities")[0].GetString());
        Assert.Equal("Kore", json.RootElement.GetProperty("generationConfig").GetProperty("speechConfig").GetProperty("voiceConfig").GetProperty("prebuiltVoiceConfig").GetProperty("voiceName").GetString());
        var read = WavFile.Read(folder.File("a.wav"));
        Assert.Equal(24000, read.SampleRate);
        Assert.Equal(2400, read.Samples.Length);
    }

    [Fact]
    public async Task An_answer_that_says_no_is_a_failure_that_does_not_show_the_key()
    {
        using var folder = new TempFolder();
        var handler = new StubHandler(_ => StubHandler.Text(HttpStatusCode.Unauthorized, "{\"error\":\"Incorrect API key provided: " + Key + "\"}"));
        var engine = new CloudSpeechEngine(SpeechService.OpenAi, Key, "m", new HttpClient(handler));

        var failure = await Assert.ThrowsAsync<VoiceOverException>(() => engine.SynthesizeAsync("Hi", new VoiceInfo("openai", "alloy", "Alloy", "en"), 1, folder.File("a.wav"), CancellationToken.None));

        Assert.Equal(VoiceOverFailure.VoiceFailed, failure.Reason);
        Assert.Contains("401", failure.Message);
        Assert.DoesNotContain(Key, failure.Message);
        Assert.Single(handler.Requests); // a wrong key is not asked again
        Assert.False(File.Exists(folder.File("a.wav")));
    }

    private static HttpResponseMessage Busy(string body, int? retryAfter = null)
    {
        var response = new HttpResponseMessage(HttpStatusCode.TooManyRequests) { Content = new StringContent(body, System.Text.Encoding.UTF8, "application/json") };
        if (retryAfter is { } seconds)
            response.Headers.RetryAfter = new System.Net.Http.Headers.RetryConditionHeaderValue(TimeSpan.FromSeconds(seconds));
        return response;
    }

    private static readonly VoiceInfo Alloy = new("openai", "alloy", "Alloy", "en");

    // An engine that does not really wait: what it was asked to wait for is kept
    private static (CloudSpeechEngine Engine, List<TimeSpan> Waits, List<TimeSpan> Told) Engine(StubHandler handler, SpeechService service = SpeechService.OpenAi)
    {
        var waits = new List<TimeSpan>();
        var told = new List<TimeSpan>();
        var engine = new CloudSpeechEngine(service, Key, "m", new HttpClient(handler))
        {
            Delay = (time, _) =>
            {
                waits.Add(time);
                return Task.CompletedTask;
            },
            Waiting = new SyncProgress<TimeSpan>(told.Add),
        };
        return (engine, waits, told);
    }

    private sealed class SyncProgress<T>(Action<T> report) : IProgress<T>
    {
        public void Report(T value) => report(value);
    }

    private static byte[] OneWav()
    {
        var wav = new MemoryStream();
        WavFile.Write(wav, new float[240], 24000);
        return wav.ToArray();
    }

    [Fact]
    public async Task A_busy_service_is_asked_again()
    {
        using var folder = new TempFolder();
        var calls = 0;
        var (engine, waits, _) = Engine(new StubHandler(_ => ++calls < 3 ? StubHandler.Text(HttpStatusCode.TooManyRequests, "slow down") : StubHandler.Bytes(OneWav())));

        await engine.SynthesizeAsync("Hi", Alloy, 1, folder.File("a.wav"), CancellationToken.None);

        Assert.Equal(3, calls);
        Assert.True(File.Exists(folder.File("a.wav")));
        Assert.Equal([5.0, 10.0], waits.Select(w => w.TotalSeconds)); // a service that does not say when to come back is waited for longer each time
    }

    [Fact]
    public async Task A_service_that_says_when_to_come_back_in_a_header_is_waited_for_that_long_and_the_window_is_told()
    {
        using var folder = new TempFolder();
        var calls = 0;
        var (engine, waits, told) = Engine(new StubHandler(_ => ++calls < 3 ? Busy("{}", retryAfter: 7) : StubHandler.Bytes(OneWav())));

        await engine.SynthesizeAsync("Hi", Alloy, 1, folder.File("a.wav"), CancellationToken.None);

        Assert.Equal([8.0, 8.0], waits.Select(w => w.TotalSeconds)); // the seven seconds it asked for, and one more
        Assert.Equal(waits, told);
        Assert.True(File.Exists(folder.File("a.wav")));
    }

    [Theory]
    [InlineData("""{"error":{"code":429,"message":"Quota exceeded. Please retry in 32.07s.","status":"RESOURCE_EXHAUSTED","details":[{"@type":"type.googleapis.com/google.rpc.RetryInfo","retryDelay":"32s"}]}}""", 33.07)] // the first time it names: 32.07 seconds, and one more
    [InlineData("""{"error":{"message":"Rate limit reached for gpt-4o-mini-tts. Please try again in 20s. Visit ..."}}""", 21.0)]
    [InlineData("""{"error":{"message":"Rate limit reached. Please try again in 1m30s."}}""", 91.0)]
    [InlineData("""{"error":{"message":"Rate limit reached. Please try again in 350ms."}}""", 1.35)]
    public async Task A_service_that_says_when_to_come_back_in_its_answer_is_waited_for_that_long(string said, double seconds)
    {
        using var folder = new TempFolder();
        var calls = 0;
        var (engine, waits, _) = Engine(new StubHandler(_ => ++calls < 2 ? Busy(said) : StubHandler.Bytes(OneWav())));

        await engine.SynthesizeAsync("Hi", Alloy, 1, folder.File("a.wav"), CancellationToken.None);

        Assert.Equal(seconds, Assert.Single(waits).TotalSeconds, 0.01);
    }

    [Theory]
    [InlineData("""{"error":{"message":"You exceeded your current quota, please check your plan and billing details.","type":"insufficient_quota","code":"insufficient_quota"}}""")]
    [InlineData("""{"error":{"code":429,"message":"Quota exceeded for metric: generate_requests_per_day, limit: 15. Please retry in 20s.","status":"RESOURCE_EXHAUSTED","details":[{"quotaId":"GenerateRequestsPerDayPerProjectPerModel-FreeTier"}]}}""")]
    public async Task A_key_with_no_quota_left_is_a_failure_at_once_with_what_the_service_said(string said)
    {
        using var folder = new TempFolder();
        var (engine, waits, _) = Engine(new StubHandler(_ => Busy(said)));

        var failure = await Assert.ThrowsAsync<VoiceOverException>(() => engine.SynthesizeAsync("Hi", Alloy, 1, folder.File("a.wav"), CancellationToken.None));

        Assert.Equal(VoiceOverFailure.VoiceFailed, failure.Reason);
        Assert.Contains("429", failure.Message);
        Assert.Contains("quota", failure.Message, StringComparison.OrdinalIgnoreCase);
        Assert.Empty(waits); // it is the same a minute later
    }

    [Fact]
    public async Task A_service_that_wants_more_than_two_minutes_is_not_waited_for()
    {
        using var folder = new TempFolder();
        var (engine, waits, _) = Engine(new StubHandler(_ => Busy("{}", retryAfter: 3600)));

        var failure = await Assert.ThrowsAsync<VoiceOverException>(() => engine.SynthesizeAsync("Hi", Alloy, 1, folder.File("a.wav"), CancellationToken.None));

        Assert.Contains("429", failure.Message);
        Assert.Empty(waits);
    }

    [Fact]
    public async Task A_service_that_stays_busy_is_waited_for_eight_times_and_then_it_is_a_failure()
    {
        using var folder = new TempFolder();
        var handler = new StubHandler(_ => Busy("{}", retryAfter: 1));
        var (engine, waits, _) = Engine(handler);

        var failure = await Assert.ThrowsAsync<VoiceOverException>(() => engine.SynthesizeAsync("Hi", Alloy, 1, folder.File("a.wav"), CancellationToken.None));

        Assert.Contains("429", failure.Message);
        Assert.Equal(8, waits.Count);
        Assert.Equal(9, handler.Requests.Count);
    }

    [Fact]
    public async Task Stopping_while_the_engine_waits_for_a_busy_service_stops_at_once()
    {
        using var folder = new TempFolder();
        using var stop = new CancellationTokenSource();
        var (engine, _, _) = Engine(new StubHandler(_ => Busy("{}", retryAfter: 30)));
        engine.Delay = (_, token) =>
        {
            stop.Cancel(); // the person presses Stop while the program waits
            return Task.Delay(Timeout.Infinite, token);
        };

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => engine.SynthesizeAsync("Hi", Alloy, 1, folder.File("a.wav"), stop.Token));
    }

    [Fact]
    public async Task A_service_with_a_hiccup_is_asked_three_times_in_all_as_before()
    {
        using var folder = new TempFolder();
        var handler = new StubHandler(_ => StubHandler.Text(HttpStatusCode.BadGateway, "bad gateway"));
        var (engine, waits, told) = Engine(handler);

        var failure = await Assert.ThrowsAsync<VoiceOverException>(() => engine.SynthesizeAsync("Hi", Alloy, 1, folder.File("a.wav"), CancellationToken.None));

        Assert.Contains("502", failure.Message);
        Assert.Equal(3, handler.Requests.Count);
        Assert.Equal([1.0, 2.0], waits.Select(w => w.TotalSeconds));
        Assert.Empty(told); // the window is told of the waits of a busy service only
    }

    [Fact]
    public async Task Gemini_that_sends_no_sound_is_a_failure()
    {
        using var folder = new TempFolder();
        var handler = new StubHandler(_ => StubHandler.Text(HttpStatusCode.OK, "{\"candidates\":[{\"content\":{\"parts\":[{\"text\":\"sorry\"}]}}]}"));
        var engine = new CloudSpeechEngine(SpeechService.Gemini, Key, "m", new HttpClient(handler));

        var failure = await Assert.ThrowsAsync<VoiceOverException>(() => engine.SynthesizeAsync("Hi", new VoiceInfo("gemini", "Kore", "Kore", "en"), 1, folder.File("a.wav"), CancellationToken.None));

        Assert.Equal(VoiceOverFailure.VoiceFailed, failure.Reason);
    }

    [Fact]
    public void The_default_models_are_named_and_the_engines_have_their_own_ids()
    {
        Assert.False(string.IsNullOrWhiteSpace(CloudSpeechEngine.DefaultModel(SpeechService.OpenAi)));
        Assert.False(string.IsNullOrWhiteSpace(CloudSpeechEngine.DefaultModel(SpeechService.Gemini)));
        Assert.Equal("openai", new CloudSpeechEngine(SpeechService.OpenAi, "k", "m", new HttpClient()).Id);
        Assert.Equal("gemini", new CloudSpeechEngine(SpeechService.Gemini, "k", "m", new HttpClient()).Id);
    }
}
