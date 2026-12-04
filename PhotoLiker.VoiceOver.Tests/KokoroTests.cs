using System.IO.Compression;
using System.Net;
using System.Security.Cryptography;
using System.Text;

namespace PhotoLiker.VoiceOver.Tests;

/// <summary>What the Kokoro tests make: a voice file (a NumPy archive) of their own, whose row r is all r, and stand-ins for the phonemizer and the model.</summary>
internal static class KokoroStandIns
{
    /// <summary>Two control characters, which no phonemizer writes and the model does not know.</summary>
    internal static string Controls { get; } = new string([(char)1, (char)2]);

    internal static string Sha(byte[] data) => Convert.ToHexString(SHA256.HashData(data)).ToLowerInvariant();

    /// <summary>A <c>.npy</c> file the way NumPy writes it (version 1): a header of text padded to a multiple of 64 bytes, then the numbers.</summary>
    internal static byte[] Npy(Func<int, float> valueOfRow, string shape = "(510, 1, 256)", string descr = "<f4", int rows = 510)
    {
        var header = $"{{'descr': '{descr}', 'fortran_order': False, 'shape': {shape}, }}";
        var padded = header.PadRight(((10 + header.Length + 1 + 63) / 64) * 64 - 10 - 1) + "\n";
        using var stream = new MemoryStream();
        stream.Write([0x93, (byte)'N', (byte)'U', (byte)'M', (byte)'P', (byte)'Y', 1, 0, (byte)(padded.Length & 0xFF), (byte)(padded.Length >> 8)]);
        stream.Write(Encoding.ASCII.GetBytes(padded));
        for (var row = 0; row < rows; row++)
        {
            for (var column = 0; column < 256; column++)
                stream.Write(BitConverter.GetBytes(valueOfRow(row)));
        }

        return stream.ToArray();
    }

    /// <summary>A voice file of the given voices, each a table whose row r is all r (so which row was used shows in the first number).</summary>
    internal static string VoiceFile(string folder, params string[] voices)
    {
        var path = Path.Combine(folder, "voices.bin");
        using var stream = File.Create(path);
        using var zip = new ZipArchive(stream, ZipArchiveMode.Create);
        foreach (var voice in voices)
        {
            using var entry = zip.CreateEntry(voice + ".npy").Open();
            entry.Write(Npy(row => row));
        }

        return path;
    }

    internal sealed class Phonemizer(Func<string, string, string>? make = null) : IKokoroPhonemizer
    {
        public List<(string Text, string Language)> Asked { get; } = [];

        public string Phonemize(string text, string language)
        {
            Asked.Add((text, language));
            return make is null ? text.ToLowerInvariant() : make(text, language);
        }
    }

    /// <summary>Says a half second of a tone with 0.1 s of silence before it and 0.1 s after (what the real model does, a little): the pieces and the style it was given are kept.</summary>
    internal sealed class Model(double toneSeconds = 0.3) : IKokoroModel
    {
        public List<(int[] Tokens, float StyleFirst, float Speed)> Calls { get; } = [];

        public float[] Run(int[] tokens, float[] style, float speed)
        {
            Calls.Add((tokens, style[0], speed));
            var silence = new float[(int)(0.1 * KokoroCatalog.SampleRate)];
            var tone = Enumerable.Range(0, (int)(toneSeconds * KokoroCatalog.SampleRate)).Select(i => 0.2f * MathF.Sin(i * 0.2f)).ToArray();
            return [.. silence, .. tone, .. silence];
        }
    }
}

public class KokoroCatalogTests
{
    [Fact]
    public void Every_file_has_a_checksum_an_address_and_a_size()
    {
        foreach (var file in new[] { KokoroCatalog.Model, KokoroCatalog.VoiceFile, KokoroCatalog.Phonemizer })
        {
            Assert.Matches("^[0-9a-f]{64}$", file.Sha256);
            Assert.StartsWith("https://", file.Url);
            Assert.True(file.Bytes > 1_000_000);
            Assert.NotEmpty(file.What);
        }

        // The half precision file: as fast as the full one on a processor, and half its size
        Assert.EndsWith("kokoro-v1.0.fp16.onnx", KokoroCatalog.Model.Url);
        Assert.Contains("model-files-v1.1", KokoroCatalog.Model.Url);
        Assert.Contains("2.2.0", KokoroCatalog.Phonemizer.Url);
    }

    [Fact]
    public void The_voices_are_of_the_four_languages_a_man_and_a_woman_of_each_but_French()
    {
        Assert.Equal(KokoroCatalog.All.Count, KokoroCatalog.All.Select(v => v.Id).Distinct().Count());
        Assert.Equal(["en", "fr", "es", "it"], KokoroCatalog.Languages);
        foreach (var voice in KokoroCatalog.All)
        {
            // Two letters tell the accent and the sex: af_heart is an American woman
            Assert.Equal(voice.Gender == "Female", voice.Id[1] == 'f');
            Assert.Matches("^(en-us|en-gb|fr-fr|es|it)$", voice.Phonemes);
            Assert.StartsWith(voice.Language == "en" ? "en" : voice.Phonemes, voice.Phonemes);
        }

        foreach (var language in new[] { "en", "es", "it" })
        {
            var genders = KokoroCatalog.All.Where(v => v.Language == language).Select(v => v.Gender).Distinct().ToList();
            Assert.Contains("Male", genders);
            Assert.Contains("Female", genders);
        }

        // Best first, a woman and then a man: the first two speakers of a script get both
        Assert.Equal(["af_heart", "am_michael"], KokoroCatalog.All.Take(2).Select(v => v.Id));
    }

    [Fact]
    public async Task The_voices_of_a_language_are_listed_and_the_languages_the_model_has_not_are_empty()
    {
        var engine = new KokoroEngine("nowhere");

        var english = await engine.VoicesAsync("en", CancellationToken.None);
        Assert.Equal("kokoro:af_heart", english[0].Key);
        Assert.Equal("Heart (American)", english[0].Title);
        Assert.Equal("Heart", english[0].ShortName);
        Assert.Equal("Heart-female", english[0].FileLabel);
        Assert.Contains(english, v => v.Id == "bf_emma" && v.Gender == "Female");
        Assert.Equal(KokoroCatalog.All.Count(v => v.Language == "es"), (await engine.VoicesAsync("ES", CancellationToken.None)).Count);

        // Ukrainian and Russian are what the model was never taught; German and Polish are not in it either
        foreach (var language in new[] { "uk", "ru", "de", "pl" })
            Assert.Empty(await engine.VoicesAsync(language, CancellationToken.None));
    }

    [Fact]
    public void What_is_missing_is_counted_in_bytes_and_a_voice_of_another_engine_needs_nothing()
    {
        using var folder = new TempFolder();
        var heart = new VoiceInfo("kokoro", "af_heart", "Heart", "en");
        var total = KokoroCatalog.Model.Bytes + KokoroCatalog.VoiceFile.Bytes + KokoroCatalog.Phonemizer.Bytes;

        Assert.Equal(total, KokoroCatalog.BytesToDownload(folder.Path, [heart]));
        Assert.Equal(0, KokoroCatalog.BytesToDownload(folder.Path, [new VoiceInfo("piper", "en_US-ryan-medium", "Ryan", "en")]));
        Assert.Equal(0, KokoroCatalog.BytesToDownload(folder.Path, []));

        Directory.CreateDirectory(KokoroCatalog.Folder(folder.Path));
        File.WriteAllText(KokoroCatalog.VoicesPath(folder.Path), "x");
        Assert.Equal(total - KokoroCatalog.VoiceFile.Bytes, KokoroCatalog.BytesToDownload(folder.Path, [heart]));
        Assert.False(KokoroCatalog.IsInstalled(folder.Path));

        File.WriteAllText(KokoroCatalog.ModelPath(folder.Path), "x");
        Directory.CreateDirectory(Path.GetDirectoryName(KokoroCatalog.PhonemizerPath(folder.Path))!);
        File.WriteAllText(KokoroCatalog.PhonemizerPath(folder.Path), "x");
        Assert.True(KokoroCatalog.IsInstalled(folder.Path));
        Assert.Equal(0, KokoroCatalog.BytesToDownload(folder.Path, [heart]));
    }

    [Fact]
    public void The_licences_are_told_with_the_files()
    {
        Assert.Contains("Apache-2.0", KokoroCatalog.LicenceNote);
        Assert.Contains("hexgrad", KokoroCatalog.LicenceNote);
        Assert.Contains("MisakiSharp", KokoroCatalog.LicenceNote);
        Assert.Contains("CC BY", KokoroCatalog.LicenceNote);
    }
}

public class KokoroDownloadTests
{
    private static byte[] PhonemizerPackage()
    {
        using var stream = new MemoryStream();
        using (var zip = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach (var (name, text) in new[] { (KokoroCatalog.PhonemizerEntry, "pretend library"), ("README.md", "readme"), ("lib/netstandard2.0/Other.dll", "other") })
            {
                using var writer = new StreamWriter(zip.CreateEntry(name).Open());
                writer.Write(text);
            }
        }

        return stream.ToArray();
    }

    [Fact]
    public async Task The_model_the_voices_and_the_phonemizer_are_downloaded_checked_and_put_in_place()
    {
        using var folder = new TempFolder();
        var model = Encoding.UTF8.GetBytes("pretend model");
        var voices = Encoding.UTF8.GetBytes("pretend voices");
        var package = PhonemizerPackage();
        using var http = new HttpClient(new StubHandler(request => request.RequestUri!.AbsolutePath switch
        {
            var p when p.EndsWith("model.onnx") => StubHandler.Bytes(model),
            var p when p.EndsWith("voices.bin") => StubHandler.Bytes(voices),
            var p when p.EndsWith("misaki.nupkg") => StubHandler.Bytes(package),
            _ => new HttpResponseMessage(HttpStatusCode.NotFound),
        }));
        var seen = new List<string>();

        await KokoroCatalog.DownloadAsync(folder.Path, http,
            new KokoroFile("Model", "https://example.test/model.onnx", model.Length, KokoroStandIns.Sha(model)),
            new KokoroFile("Voices", "https://example.test/voices.bin", voices.Length, KokoroStandIns.Sha(voices)),
            new KokoroFile("Phonemizer", "https://example.test/misaki.nupkg", package.Length, KokoroStandIns.Sha(package)),
            new Progress<DownloadStatus>(s => seen.Add(s.What)), CancellationToken.None);

        Assert.True(KokoroCatalog.IsInstalled(folder.Path));
        Assert.Equal(model, File.ReadAllBytes(KokoroCatalog.ModelPath(folder.Path)));
        Assert.Equal(voices, File.ReadAllBytes(KokoroCatalog.VoicesPath(folder.Path)));
        // Of the package only the library is kept
        Assert.Equal("pretend library", File.ReadAllText(KokoroCatalog.PhonemizerPath(folder.Path)));
        Assert.Empty(Directory.EnumerateFiles(folder.Path, "*.nupkg", SearchOption.AllDirectories));
        Assert.Empty(Directory.EnumerateFiles(folder.Path, "*.part", SearchOption.AllDirectories));
        Assert.Contains("Kokoro-82M", File.ReadAllText(Path.Combine(KokoroCatalog.Folder(folder.Path), "LICENCES.txt")));
        Assert.Contains("Model", seen);
        Assert.Contains("Voices", seen);
        Assert.Contains("Phonemizer", seen);
    }

    [Fact]
    public async Task What_is_already_there_is_not_downloaded_again()
    {
        using var folder = new TempFolder();
        Directory.CreateDirectory(Path.GetDirectoryName(KokoroCatalog.PhonemizerPath(folder.Path))!);
        foreach (var file in new[] { KokoroCatalog.ModelPath(folder.Path), KokoroCatalog.VoicesPath(folder.Path), KokoroCatalog.PhonemizerPath(folder.Path) })
            File.WriteAllText(file, "x");
        var handler = new StubHandler(_ => new HttpResponseMessage(HttpStatusCode.InternalServerError));

        await KokoroCatalog.DownloadAsync(folder.Path, new HttpClient(handler), KokoroCatalog.Model, KokoroCatalog.VoiceFile, KokoroCatalog.Phonemizer, null, CancellationToken.None);

        Assert.Empty(handler.Requests);
    }

    [Fact]
    public async Task A_file_that_is_not_the_one_that_was_tested_is_refused_and_leaves_nothing_of_it()
    {
        using var folder = new TempFolder();
        var voices = Encoding.UTF8.GetBytes("pretend voices");
        using var http = new HttpClient(new StubHandler(_ => StubHandler.Bytes(Encoding.UTF8.GetBytes("something else"))));

        var failure = await Assert.ThrowsAsync<VoiceOverException>(() => KokoroCatalog.DownloadAsync(folder.Path, http,
            KokoroCatalog.Model, new KokoroFile("Voices", "https://example.test/voices.bin", voices.Length, KokoroStandIns.Sha(voices)), KokoroCatalog.Phonemizer, null, CancellationToken.None));

        Assert.Equal(VoiceOverFailure.ModelMissing, failure.Reason);
        Assert.Contains("Voices", failure.Message);
        Assert.False(File.Exists(KokoroCatalog.VoicesPath(folder.Path)));
        Assert.Empty(Directory.EnumerateFiles(folder.Path, "*.part", SearchOption.AllDirectories));
    }

    [Fact]
    public async Task A_package_without_the_library_is_a_failure_and_leaves_no_package_behind()
    {
        using var folder = new TempFolder();
        using var stream = new MemoryStream();
        using (var zip = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
        {
            using var writer = new StreamWriter(zip.CreateEntry("README.md").Open());
            writer.Write("nothing here");
        }

        var package = stream.ToArray();
        var voices = Encoding.UTF8.GetBytes("v");
        using var http = new HttpClient(new StubHandler(request => StubHandler.Bytes(request.RequestUri!.AbsolutePath.EndsWith("voices.bin") ? voices : package)));

        var failure = await Assert.ThrowsAsync<VoiceOverException>(() => KokoroCatalog.DownloadAsync(folder.Path, http,
            KokoroCatalog.Model, new KokoroFile("Voices", "https://example.test/voices.bin", voices.Length, KokoroStandIns.Sha(voices)),
            new KokoroFile("Phonemizer", "https://example.test/misaki.nupkg", package.Length, KokoroStandIns.Sha(package)), null, CancellationToken.None));

        Assert.Equal(VoiceOverFailure.ModelMissing, failure.Reason);
        Assert.Contains(KokoroCatalog.PhonemizerEntry, failure.Message);
        Assert.False(File.Exists(KokoroCatalog.PhonemizerPath(folder.Path)));
        Assert.Empty(Directory.EnumerateFiles(folder.Path, "*.nupkg", SearchOption.AllDirectories));
    }

    [Fact]
    public async Task Stopping_stops_the_download()
    {
        using var folder = new TempFolder();
        using var stop = new CancellationTokenSource();
        await stop.CancelAsync();
        using var http = new HttpClient(new StubHandler(_ => StubHandler.Bytes([1, 2, 3])));

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => KokoroCatalog.DownloadAsync(folder.Path, http, null, stop.Token));
        Assert.False(KokoroCatalog.IsInstalled(folder.Path));
    }
}

public class KokoroVoicePackTests
{
    [Fact]
    public void A_style_is_the_row_of_the_voice_that_the_number_of_sounds_names()
    {
        using var folder = new TempFolder();
        var pack = new KokoroVoicePack(KokoroStandIns.VoiceFile(folder.Path, "af_heart", "am_michael"));

        Assert.Equal(["af_heart", "am_michael"], pack.Names());
        var style = pack.StyleFor("af_heart", 37);
        Assert.Equal(256, style.Length);
        // A text of n sounds uses row n - 1 (the rows of the test voice hold their own number)
        Assert.All(style, v => Assert.Equal(36f, v));
        Assert.Equal(0f, pack.StyleFor("af_heart", 1)[0]);
        Assert.Equal(509f, pack.StyleFor("am_michael", 510)[255]);
        // More sounds than the voice has rows: the last row; none: the first
        Assert.Equal(509f, pack.StyleFor("af_heart", 900)[0]);
        Assert.Equal(0f, pack.StyleFor("af_heart", 0)[0]);
    }

    [Fact]
    public void A_voice_the_file_has_not_is_said_so()
    {
        using var folder = new TempFolder();
        var pack = new KokoroVoicePack(KokoroStandIns.VoiceFile(folder.Path, "af_heart"));

        var failure = Assert.Throws<VoiceOverException>(() => pack.StyleFor("bf_emma", 10));

        Assert.Equal(VoiceOverFailure.ModelMissing, failure.Reason);
        Assert.Contains("bf_emma", failure.Message);
    }

    [Fact]
    public void A_file_that_is_not_a_voice_file_is_refused()
    {
        using var folder = new TempFolder();
        var text = Path.Combine(folder.Path, "text.bin");
        File.WriteAllText(text, "not a zip");

        Assert.Equal(VoiceOverFailure.ModelMissing, Assert.Throws<VoiceOverException>(() => new KokoroVoicePack(text).StyleFor("af_heart", 5)).Reason);
    }

    [Theory]
    [InlineData("(510, 1, 256)", "<f8", "floats")]
    [InlineData("(510, 1, 255)", "<f4", "130050")]
    [InlineData("(100, 1, 256)", "<f4", "25600")]
    public void An_array_of_another_kind_or_size_is_refused(string shape, string descr, string said)
    {
        var rows = shape.StartsWith("(100") ? 100 : 510;
        using var stream = new MemoryStream(KokoroStandIns.Npy(row => row, shape, descr, rows));

        var failure = Assert.Throws<FormatException>(() => KokoroVoicePack.ReadNpy(stream));

        Assert.Contains(said, failure.Message);
    }

    [Fact]
    public void A_file_that_is_not_numpy_is_refused()
    {
        using var stream = new MemoryStream("just some text, long enough to have a header".Select(c => (byte)c).ToArray());

        Assert.Contains("NumPy", Assert.Throws<FormatException>(() => KokoroVoicePack.ReadNpy(stream)).Message);
    }
}

public class KokoroSoundsTests
{
    [Fact]
    public void The_model_knows_the_sounds_it_was_taught_with_the_numbers_it_was_taught()
    {
        Assert.Equal(114, KokoroVocabulary.Count);

        // A few of the numbers of the model's own table
        Assert.Equal([43, 44, 45], KokoroVocabulary.Tokens("abc"));
        Assert.Equal([16], KokoroVocabulary.Tokens(" "));
        Assert.Equal([4, 5, 6, 3], KokoroVocabulary.Tokens(".!?,"));
        Assert.True(KokoroVocabulary.Knows('a'));
        Assert.False(KokoroVocabulary.Knows('\n'));
    }

    [Fact]
    public void A_sound_that_is_not_in_the_table_is_left_out_and_not_guessed()
    {
        Assert.Equal([43, 44], KokoroVocabulary.Tokens("a\nb\t"));
        Assert.Empty(KokoroVocabulary.Tokens("\u0001\u0002"));
        Assert.Empty(KokoroVocabulary.Tokens(string.Empty));
    }

    [Fact]
    public void A_long_text_is_cut_after_punctuation_then_at_a_space_then_where_it_is_full()
    {
        var sentences = string.Join(' ', Enumerable.Repeat("aaaa bbbb cccc.", 6)); // 6 x 14 characters and 5 spaces

        var pieces = KokoroEngine.Pieces(sentences, 40);

        Assert.All(pieces, p => Assert.True(p.Length <= 40));
        Assert.All(pieces, p => Assert.EndsWith(".", p));
        Assert.Equal(sentences, string.Join(' ', pieces));

        // No punctuation: at a space
        var words = string.Join(' ', Enumerable.Repeat("abcd", 30));
        var cut = KokoroEngine.Pieces(words, 40);
        Assert.All(cut, p => Assert.True(p.Length <= 40));
        Assert.Equal(words, string.Join(' ', cut));

        // No space either: where the piece is full
        var run = new string('a', 100);
        Assert.Equal([40, 40, 20], KokoroEngine.Pieces(run, 40).Select(p => p.Length));

        Assert.Equal(["short"], KokoroEngine.Pieces("short", 40));
        Assert.Empty(KokoroEngine.Pieces("   ", 40));
    }

    [Fact]
    public void The_silence_before_and_after_the_voice_is_cut_to_a_little_more_than_a_block()
    {
        const int block = KokoroCatalog.SampleRate / 100;
        var wave = new float[KokoroCatalog.SampleRate];
        for (var i = 10 * block; i < 40 * block; i++)
            wave[i] = 0.2f * MathF.Sin(i * 0.2f);

        var trimmed = KokoroEngine.Trim(wave);

        // The tone is blocks 10 to 39: one block more is kept on each side
        Assert.Equal(32 * block, trimmed.Length);
        Assert.Equal(0f, trimmed[0]);
        Assert.Contains(trimmed[(block * 2)..(block * 3)], s => Math.Abs(s) > 0.1f);

        // Nothing but silence is left as it is, and a quiet murmur under the limit counts as silence
        Assert.Equal(KokoroCatalog.SampleRate, KokoroEngine.Trim(new float[KokoroCatalog.SampleRate]).Length);
        Assert.Equal(KokoroCatalog.SampleRate, KokoroEngine.Trim(Enumerable.Repeat(0.002f, KokoroCatalog.SampleRate).ToArray()).Length);
    }
}

public class KokoroEngineTests
{
    private static (KokoroEngine Engine, KokoroStandIns.Phonemizer Phonemizer, KokoroStandIns.Model Model, TempFolder Folder) Make(double toneSeconds = 0.3)
    {
        var folder = new TempFolder();
        var phonemizer = new KokoroStandIns.Phonemizer();
        var model = new KokoroStandIns.Model(toneSeconds);
        var pack = new KokoroVoicePack(KokoroStandIns.VoiceFile(folder.Path, "af_heart", "bf_emma", "ff_siwis"));
        return (new KokoroEngine(folder.Path, phonemizer, model, pack), phonemizer, model, folder);
    }

    private static VoiceInfo Voice(string id) => KokoroCatalog.VoicesOf(KokoroCatalog.All.First(v => v.Id == id).Language).First(v => v.Id == id);

    [Fact]
    public async Task A_line_is_said_by_the_model_in_the_voice_and_written_as_a_24_kHz_wave_with_a_little_silence_either_side()
    {
        var (engine, phonemizer, model, folder) = Make();
        using var _ = folder;
        var wav = Path.Combine(folder.Path, "out", "line.wav");

        await engine.SynthesizeAsync("Hello,\r\n  world!", Voice("af_heart"), 1.0, wav, CancellationToken.None);

        // The text goes to the phonemizer in one line, in the language of the voice (an American voice: en-us)
        Assert.Equal([("Hello, world!", "en-us")], phonemizer.Asked);
        var call = Assert.Single(model.Calls);
        Assert.Equal(KokoroVocabulary.Tokens("hello, world!"), call.Tokens);
        // Row n - 1 of the voice for n sounds
        Assert.Equal(call.Tokens.Length - 1, call.StyleFirst);
        Assert.Equal(1f, call.Speed);

        var pcm = WavFile.Read(wav);
        Assert.Equal(24000, pcm.SampleRate);
        // 0.02 s of lead, the tone with a block of silence each side (0.32 s), 0.12 s of tail
        Assert.Equal(0.02 + 0.32 + 0.12, pcm.Samples.Length / 24000.0, 3);
    }

    [Fact]
    public async Task The_voice_decides_the_language_the_text_is_read_in()
    {
        var (engine, phonemizer, _, folder) = Make();
        using var _ = folder;

        await engine.SynthesizeAsync("Hello", Voice("bf_emma"), 1.0, Path.Combine(folder.Path, "a.wav"), CancellationToken.None);
        await engine.SynthesizeAsync("Bonjour", Voice("ff_siwis"), 1.0, Path.Combine(folder.Path, "b.wav"), CancellationToken.None);

        Assert.Equal([("Hello", "en-gb"), ("Bonjour", "fr-fr")], phonemizer.Asked);
    }

    [Theory]
    [InlineData(1.2, 1.2f)]
    [InlineData(0.1, 0.5f)]
    [InlineData(9.0, 2.0f)]
    public async Task The_speed_is_the_models_own_between_half_and_twice(double asked, float given)
    {
        var (engine, _, model, folder) = Make();
        using var _ = folder;

        await engine.SynthesizeAsync("Hello", Voice("af_heart"), asked, Path.Combine(folder.Path, "a.wav"), CancellationToken.None);

        Assert.Equal(given, Assert.Single(model.Calls).Speed);
    }

    [Fact]
    public async Task A_long_line_is_said_in_pieces_with_a_pause_between_them()
    {
        var (engine, _, model, folder) = Make();
        using var _ = folder;
        var sentence = string.Join(' ', Enumerable.Repeat("word", 12)) + ".";
        var text = string.Join(' ', Enumerable.Repeat(sentence, 20)); // 20 sentences of 54 characters

        var wav = Path.Combine(folder.Path, "long.wav");
        await engine.SynthesizeAsync(text, Voice("af_heart"), 1.0, wav, CancellationToken.None);

        Assert.True(model.Calls.Count >= 4);
        Assert.All(model.Calls, c => Assert.InRange(c.Tokens.Length, 1, KokoroEngine.PieceTokens));
        Assert.All(model.Calls, c => Assert.True(c.Tokens.Length < KokoroCatalog.MaximumTokens));
        // Every piece has its own style: the row of its own length
        Assert.All(model.Calls, c => Assert.Equal(c.Tokens.Length - 1, c.StyleFirst));
        var expected = 0.02 + model.Calls.Count * 0.32 + (model.Calls.Count - 1) * KokoroEngine.PieceGapSeconds + 0.12;
        Assert.Equal(expected, WavFile.Read(wav).Samples.Length / 24000.0, 3);
    }

    [Fact]
    public async Task A_text_with_nothing_the_model_knows_is_a_failure_that_says_so()
    {
        var folder = new TempFolder();
        using var _ = folder;
        var engine = new KokoroEngine(folder.Path, new KokoroStandIns.Phonemizer((_, _) => "\u0001\u0002"), new KokoroStandIns.Model(),
            new KokoroVoicePack(KokoroStandIns.VoiceFile(folder.Path, "af_heart")));

        var failure = await Assert.ThrowsAsync<VoiceOverException>(() => engine.SynthesizeAsync("Hello", Voice("af_heart"), 1.0, Path.Combine(folder.Path, "a.wav"), CancellationToken.None));

        Assert.Equal(VoiceOverFailure.VoiceFailed, failure.Reason);
        Assert.Contains("Hello", failure.Message);
        Assert.False(File.Exists(Path.Combine(folder.Path, "a.wav")));
    }

    [Fact]
    public async Task Nothing_to_say_and_a_voice_of_another_engine_are_failures()
    {
        var (engine, _, model, folder) = Make();
        using var _ = folder;

        Assert.Equal(VoiceOverFailure.VoiceFailed, (await Assert.ThrowsAsync<VoiceOverException>(() => engine.SynthesizeAsync(" \r\n ", Voice("af_heart"), 1.0, Path.Combine(folder.Path, "a.wav"), CancellationToken.None))).Reason);
        var other = await Assert.ThrowsAsync<VoiceOverException>(() => engine.SynthesizeAsync("Hi", new VoiceInfo("piper", "en_US-ryan-medium", "Ryan", "en"), 1.0, Path.Combine(folder.Path, "a.wav"), CancellationToken.None));
        Assert.Equal(VoiceOverFailure.VoiceFailed, other.Reason);
        Assert.Contains("not a voice of Kokoro", other.Message);
        Assert.Empty(model.Calls);
    }

    [Fact]
    public async Task Without_the_files_the_voice_says_they_are_not_downloaded()
    {
        using var folder = new TempFolder();

        var failure = await Assert.ThrowsAsync<VoiceOverException>(() => new KokoroEngine(folder.Path).SynthesizeAsync("Hi", Voice("af_heart"), 1.0, Path.Combine(folder.Path, "a.wav"), CancellationToken.None));

        Assert.Equal(VoiceOverFailure.ModelMissing, failure.Reason);
        Assert.Contains("not downloaded", failure.Message);
    }

    [Fact]
    public async Task Stopping_between_the_pieces_stops_the_voice_and_writes_nothing()
    {
        var (engine, _, _, folder) = Make();
        using var _ = folder;
        using var stop = new CancellationTokenSource();
        await stop.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => engine.SynthesizeAsync("Hello", Voice("af_heart"), 1.0, Path.Combine(folder.Path, "a.wav"), stop.Token));
        Assert.False(File.Exists(Path.Combine(folder.Path, "a.wav")));
    }

    [Fact]
    public void An_engine_of_this_program_is_not_one_that_reads_a_text_as_a_whole()
    {
        // Lines are said one by one (the model is at its best on a sentence or two); joining the lines of a speaker is for the services
        Assert.Equal(0, ((IVoiceEngine)new KokoroEngine("x")).JoinCharacters);
        Assert.Equal("kokoro", new KokoroEngine("x").Id);
    }
}

// The model that is kept open between two lines is one for the whole program: the tests that look at whether it is open (or open it) must not run at the same time
[Collection("Kokoro sessions")]
public class KokoroSessionsTests
{
    private sealed class Counting : IKokoroModel
    {
        public float[] Run(int[] tokens, float[] style, float speed) => [];
    }

    [Fact]
    public void A_lease_of_its_own_has_nothing_to_let_go_of()
    {
        KokoroSessions.CloseNow(); // an earlier test may have left the real model open for its idle time
        var lease = new KokoroSessions.Lease(new Counting(), new KokoroStandIns.Phonemizer());

        lease.Dispose();
        lease.Dispose();

        Assert.False(KokoroSessions.IsOpen);
    }
}

/// <summary>The Kokoro files of this computer (the program downloads them to its models folder, or <c>PHOTOLIKER_TEST_MODELS</c> has them); the tests that need them do nothing where they are not there.</summary>
internal static class RealKokoro
{
    internal static string? Folder { get; } = KokoroCatalog.IsInstalled(RealModels.Folder) ? RealModels.Folder : null;
}

[Collection("Kokoro sessions")]
public class KokoroRealModelTests(Xunit.Abstractions.ITestOutputHelper output)
{
    private static async Task<(float[] Samples, double Seconds)> SayAsync(string folder, string text, string voice)
    {
        var info = KokoroCatalog.VoicesOf(KokoroCatalog.All.First(v => v.Id == voice).Language).First(v => v.Id == voice);
        var wav = Path.Combine(folder, $"{voice}-{Guid.NewGuid():N}.wav");
        var watch = System.Diagnostics.Stopwatch.StartNew();
        await new KokoroEngine(RealKokoro.Folder!).SynthesizeAsync(text, info, 1.0, wav, CancellationToken.None);
        var took = watch.Elapsed.TotalSeconds;
        var pcm = WavFile.Read(wav);
        Assert.Equal(24000, pcm.SampleRate);
        return (pcm.Samples, took);
    }

    [Fact]
    public void The_voice_file_has_every_voice_that_the_catalog_offers_with_the_shape_the_model_wants()
    {
        if (RealKokoro.Folder is null)
            return;

        var pack = new KokoroVoicePack(KokoroCatalog.VoicesPath(RealKokoro.Folder));
        var names = pack.Names();

        Assert.Equal(54, names.Count);
        foreach (var voice in KokoroCatalog.All)
        {
            Assert.Contains(voice.Id, names);
            var style = pack.StyleFor(voice.Id, 80);
            Assert.Equal(256, style.Length);
            Assert.Contains(style, v => v != 0f);
        }
    }

    [Fact]
    public void The_downloaded_files_are_the_ones_that_were_tested()
    {
        if (RealKokoro.Folder is null)
            return;

        static string Hash(string path) { using var s = File.OpenRead(path); return Convert.ToHexString(SHA256.HashData(s)).ToLowerInvariant(); }
        Assert.Equal(KokoroCatalog.Model.Sha256, Hash(KokoroCatalog.ModelPath(RealKokoro.Folder)));
        Assert.Equal(KokoroCatalog.VoiceFile.Sha256, Hash(KokoroCatalog.VoicesPath(RealKokoro.Folder)));
    }

    [Fact]
    public void The_phonemizer_gives_phonemes_the_model_knows_for_each_of_the_four_languages()
    {
        if (RealKokoro.Folder is null)
            return;

        var phonemizer = new MisakiPhonemizer(KokoroCatalog.PhonemizerPath(RealKokoro.Folder));
        foreach (var (language, text) in new[]
        {
            ("en-us", "Hello everyone! It is Olena's birthday today."),
            ("en-gb", "Hello everyone! It is Olena's birthday today."),
            ("fr-fr", "Bonjour tout le monde, c'est l'anniversaire d'Olena."),
            ("es", "Hola a todos, hoy es el cumpleanos de Olena."),
            ("it", "Ciao a tutti, oggi e il compleanno di Olena."),
        })
        {
            var phonemes = phonemizer.Phonemize(text, language);

            Assert.NotEmpty(phonemes);
            // Most of what it wrote is a sound of the model (a mark or two that the model has not is left out)
            var known = phonemes.Count(KokoroVocabulary.Knows);
            Assert.True(known >= phonemes.Length * 0.9, $"{language}: {phonemes}");
            Assert.NotEqual(text, phonemes);
        }

        // An American and a British voice do not say the same word the same way
        Assert.NotEqual(phonemizer.Phonemize("water and tomato", "en-us"), phonemizer.Phonemize("water and tomato", "en-gb"));
        // The same call twice is the same (the phonemizer is kept)
        Assert.Equal(phonemizer.Phonemize("Good morning.", "en-us"), phonemizer.Phonemize("Good morning.", "en-us"));
    }

    [Fact]
    public void A_file_that_is_not_the_phonemizer_is_refused()
    {
        using var folder = new TempFolder();
        var fake = Path.Combine(folder.Path, "Fake.dll");
        File.WriteAllText(fake, "this is not a library");

        Assert.Equal(VoiceOverFailure.ModelMissing, Assert.Throws<VoiceOverException>(() => new MisakiPhonemizer(fake)).Reason);
        Assert.Equal(VoiceOverFailure.ModelMissing, Assert.Throws<VoiceOverException>(() => new MisakiPhonemizer(Path.Combine(folder.Path, "missing.dll"))).Reason);
    }

    [Fact]
    public async Task A_line_is_said_for_real_in_English_with_the_silence_cut_and_at_a_speed_the_program_can_use()
    {
        if (RealKokoro.Folder is null)
            return;

        using var folder = new TempFolder();
        await SayAsync(folder.Path, "Warm up.", "af_heart"); // the first run opens the model

        var lines = new[]
        {
            "Hello everyone! It is Olena's birthday today, and we have all come to congratulate her.",
            "Thank you for coming. The cake is already on the table, and the tea will be ready in a moment.",
            "Yes.",
        };
        double speech = 0, took = 0;
        foreach (var line in lines)
        {
            var (samples, seconds) = await SayAsync(folder.Path, line, "af_heart");
            speech += samples.Length / 24000.0;
            took += seconds;
            output.WriteLine($"  {samples.Length / 24000.0:0.00} s of speech in {seconds:0.00} s: {line[..Math.Min(30, line.Length)]}");

            // A voice, not silence or noise: a level of speech, with a little silence before it and not much after
            var rms = Math.Sqrt(samples.Average(s => (double)s * s));
            Assert.InRange(rms, 0.02, 0.2);
            Assert.InRange(Array.FindIndex(samples, s => Math.Abs(s) > 0.01) / 24000.0, 0.0, 0.15);
            Assert.InRange((samples.Length - Array.FindLastIndex(samples, s => Math.Abs(s) > 0.01)) / 24000.0, 0.1, 0.25);
        }

        Assert.InRange(speech, 8, 20);
        // Faster than the speech it makes (measured on a 12 core processor without a GPU: about half its length)
        Assert.True(took < speech * 1.5, $"{speech:0.0} s of speech took {took:0.0} s");
        output.WriteLine($"Kokoro: {speech:0.0} s of speech in {took:0.0} s (real-time factor {took / speech:0.00})");
    }

    [Fact]
    public async Task Two_voices_do_not_sound_alike_and_the_other_languages_speak_too()
    {
        if (RealKokoro.Folder is null)
            return;

        using var folder = new TempFolder();
        var (woman, _) = await SayAsync(folder.Path, "Good morning, how are you today?", "af_heart");
        var (man, _) = await SayAsync(folder.Path, "Good morning, how are you today?", "am_michael");
        var (french, _) = await SayAsync(folder.Path, "Bonjour, comment allez-vous aujourd'hui?", "ff_siwis");
        var (spanish, _) = await SayAsync(folder.Path, "Buenos dias, como esta usted hoy?", "ef_dora");
        var (italian, _) = await SayAsync(folder.Path, "Buongiorno, come sta oggi?", "if_sara");

        Assert.NotEqual(woman.Length, man.Length);
        foreach (var samples in new[] { woman, man, french, spanish, italian })
            Assert.InRange(samples.Length / 24000.0, 1.0, 8.0);
    }

    [Fact]
    public async Task The_work_says_the_lines_of_two_speakers_in_two_voices_and_puts_them_on_a_voice_track()
    {
        if (RealKokoro.Folder is null)
            return;

        using var folder = new TempFolder();
        var work = new VoiceOverWork(folder.File("work"), folder.File("video.mp4")) { Language = "en" };
        var script = new Script
        {
            Language = "en",
            Speakers = [new ScriptSpeaker { Number = 0 }, new ScriptSpeaker { Number = 1 }],
            Lines =
            [
                new ScriptLine { Start = 0, End = 4, Speaker = 0, Text = "Hello everyone, it is Olena's birthday today." },
                new ScriptLine { Start = 5, End = 9, Speaker = 1, Text = "Thank you for coming, the tea will be ready in a moment." },
                new ScriptLine { Start = 10, End = 12, Speaker = 0, Text = "Yes, of course." },
            ],
        };
        var engine = new KokoroEngine(RealKokoro.Folder);
        var chosen = VoiceOverWork.ChooseVoices(script, await engine.VoicesAsync("en", CancellationToken.None));
        Assert.NotEqual(chosen[0].Key, chosen[1].Key);

        var phrases = await work.SpeakAsync(script, engine, chosen, 1.0, null, CancellationToken.None);

        Assert.Equal(3, phrases.Count);
        Assert.All(phrases, p => Assert.True(File.Exists(p), p));
        Assert.Equal(Path.GetFileName(phrases[0]!)[5..].Split('-')[0], Path.GetFileName(phrases[2]!)[5..].Split('-')[0]); // the first speaker's two lines are in her one voice
        output.WriteLine(string.Join(", ", phrases.Select(p => Path.GetFileName(p))));

        await work.BuildTrackAsync(script, phrases, 14, new VoiceTrackOptions(), null, CancellationToken.None);
        var track = WavFile.Read(work.VoicePath);
        Assert.Equal(14.0, track.Seconds, 1);
        Assert.True(track.Samples.Max(Math.Abs) > 0.05f, "the track has a voice in it");
    }

    [Fact]
    public async Task The_model_is_kept_open_for_the_next_line_and_let_go_of_when_nobody_asks()
    {
        if (RealKokoro.Folder is null)
            return;

        var was = KokoroSessions.IdleSeconds;
        try
        {
            KokoroSessions.IdleSeconds = 1;
            using var folder = new TempFolder();
            await SayAsync(folder.Path, "One.", "af_heart");
            Assert.True(KokoroSessions.IsOpen);

            // Another engine of the same folder (the window makes one each time) is not slowed by opening it all again
            var watch = System.Diagnostics.Stopwatch.StartNew();
            await SayAsync(folder.Path, "Hello again.", "af_heart");
            Assert.True(watch.Elapsed.TotalSeconds < 2.5, $"{watch.Elapsed.TotalSeconds:0.0} s for a short line");

            await Task.Delay(2500);
            Assert.False(KokoroSessions.IsOpen);

            // And it opens again by itself
            await SayAsync(folder.Path, "Two.", "af_heart");
            Assert.True(KokoroSessions.IsOpen);
        }
        finally
        {
            KokoroSessions.IdleSeconds = was;
            KokoroSessions.CloseNow();
        }
    }
}
