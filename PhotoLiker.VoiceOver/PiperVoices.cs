using System.Diagnostics;
using System.Globalization;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using PhotoLiker.Shared;

namespace PhotoLiker.VoiceOver
{
    /// <summary>How far a download is: what it is, how many bytes are in, how many there will be.</summary>
    public readonly record struct DownloadStatus(string What, long Done, long Total);

    /// <summary>A person who speaks in a Piper voice file: a number in the file (a file of one speaker has only 0), the name, and whether it is a man or a woman.</summary>
    public sealed record PiperSpeaker(int Number, string Name, string Gender);

    /// <summary>
    /// A voice file of Piper (an ONNX model of the VITS kind, made by the Piper project of Michael Hansen, MIT; the voices are trained on recordings that their publishers allow to be used freely). It is one file of
    /// 63 or 77 MB and a small file of its settings. The files come from the rhasspy/piper-voices repository at a fixed revision and are checked against the SHA-256 they were tested with.
    /// </summary>
    public sealed record PiperModel(string Id, string Language, string Title, string Folder, long Bytes, string OnnxSha256, string JsonSha256, IReadOnlyList<PiperSpeaker> Speakers)
    {
        public const string Revision = "670c4b326e8dfbdbbe6c14a9c5f56d4bb93dcd05";

        public string OnnxUrl => $"https://huggingface.co/rhasspy/piper-voices/resolve/{Revision}/{Folder}/{Id}.onnx";

        public string JsonUrl => OnnxUrl + ".json";

        public int Megabytes => (int)Math.Round(Bytes / 1_000_000.0);
    }

    /// <summary>The voices that are offered, and where Piper and its voices are kept: <c>piper\engine</c> (the program, with its data) and <c>piper\voices</c> below the models folder.</summary>
    public static class PiperCatalog
    {
        public const string EngineVersion = "2023.11.14-2";
        public const string EngineUrl = "https://github.com/rhasspy/piper/releases/download/2023.11.14-2/piper_windows_amd64.zip";
        public const string EngineSha256 = "f3c58906402b24f3a96d92145f58acba6d86c9b5db896d207f78dc80811efcea";
        public const long EngineBytes = 22477236;

        private static PiperSpeaker[] One(string name, string gender) => [new PiperSpeaker(0, name, gender)];

        public static IReadOnlyList<PiperModel> All { get; } =
        [
            new("uk_UA-ukrainian_tts-medium", "uk", "Ukrainian TTS", "uk/uk_UA/ukrainian_tts/medium", 76735663,
                "7920419ac5f6fd8b6450520f24b52ed5a319cb53dd018fbcd71c9e079cbac84f", "4e96e72917ca9b94edc77d6ccfee03a73f450ba2fc1ca93c2e562bc014e5aa55",
                [new PiperSpeaker(0, "Lada", "Female"), new PiperSpeaker(1, "Mykyta", "Male"), new PiperSpeaker(2, "Tetiana", "Female")]),
            new("ru_RU-irina-medium", "ru", "Irina", "ru/ru_RU/irina/medium", 63201294,
                "8ff38212d23da300bbe3705c645e6e5b9475f0bfde01558eb17813e22acaaaaa", "c2ec28bb38e2b59e93b959b3e40348c1afebbd272f30fed5d41205d08e98a9d7", One("Irina", "Female")),
            new("ru_RU-denis-medium", "ru", "Denis", "ru/ru_RU/denis/medium", 63221984,
                "879bc365cb14d1380e3f5ed6044162ccf54c99f6161871569b7f830aec3ce841", "5891b94580ae739a8cdc5d17591db6800333f85164d13599aca893883d99b9eb", One("Denis", "Male")),
            new("ru_RU-dmitri-medium", "ru", "Dmitri", "ru/ru_RU/dmitri/medium", 63221984,
                "9ed9941bac7373f2ec1be36627e0e71a349a59ca5522d4363fd50701db05193a", "c3741c9c1558fc38e902fd80d39155c32a7d019d7d17e3a43eac66b7bd3fbe09", One("Dmitri", "Male")),
            new("ru_RU-ruslan-medium", "ru", "Ruslan", "ru/ru_RU/ruslan/medium", 63201294,
                "72a5f88e0b20928064eb45d88e1daa21f8af62d18613580d32cbb4aed48dcf7f", "706a4fb17bc304abd07809b552deae615e64dcbffbfbd09854ba37ca59e88117", One("Ruslan", "Male")),
            new("en_US-lessac-medium", "en", "Lessac", "en/en_US/lessac/medium", 63201294,
                "5efe09e69902187827af646e1a6e9d269dee769f9877d17b16b1b46eeaaf019f", "efe19c417bed055f2d69908248c6ba650fa135bc868b0e6abb3da181dab690a0", One("Lessac", "Female")),
            new("en_US-ryan-medium", "en", "Ryan", "en/en_US/ryan/medium", 63221984,
                "33b53106e049f68a51f014e4fa10bf5a04e0f7d6668692dc05228cc4554c1d71", "d29061675e660113d51f81650e922134d94cab750271f9ce2bcb05121f925a60", One("Ryan", "Male")),
            new("en_US-amy-medium", "en", "Amy", "en/en_US/amy/medium", 63221984,
                "cf9ccdec59f05adee47173f6fb4d89e8b0c5f30c178748d2572fe4efd1d2724c", "27490c2197e3e7b566b051fc0b1dae21200e72b44c209731419effdbbe0789e5", One("Amy", "Female")),
        ];

        public static string EngineFolder(string modelsFolder) => Path.Combine(modelsFolder, "piper", "engine");

        public static string EnginePath(string modelsFolder) => Path.Combine(EngineFolder(modelsFolder), "piper", "piper.exe");

        public static string VoicePath(string modelsFolder, PiperModel model) => Path.Combine(modelsFolder, "piper", "voices", model.Id + ".onnx");

        public static bool IsEngineInstalled(string modelsFolder) => File.Exists(EnginePath(modelsFolder));

        public static bool IsVoiceInstalled(string modelsFolder, PiperModel model) =>
            File.Exists(VoicePath(modelsFolder, model)) && File.Exists(VoicePath(modelsFolder, model) + ".json");

        /// <summary>The model that a voice is a speaker of, null for a voice that is not Piper's.</summary>
        public static PiperModel? ModelOf(VoiceInfo voice) =>
            voice.Engine == PiperEngine.EngineId ? All.FirstOrDefault(m => m.Id == voice.Id.Split('/')[0]) : null;

        /// <summary>How many bytes have to be downloaded to use these voices (the program too when it is not there).</summary>
        public static long BytesToDownload(string modelsFolder, IEnumerable<VoiceInfo> voices)
        {
            var models = voices.Select(ModelOf).OfType<PiperModel>().Distinct().ToList();
            return models.Where(m => !IsVoiceInstalled(modelsFolder, m)).Sum(m => m.Bytes) + (models.Count > 0 && !IsEngineInstalled(modelsFolder) ? EngineBytes : 0);
        }

        /// <summary>
        /// Downloads Piper (when it is not there) and the voice files of these voices (those that are not), each to a ".part" file that is checked against its SHA-256 and moved when it is right.
        /// </summary>
        /// <exception cref="VoiceOverException">A file did not come whole or is not the file that was tested (<see cref="VoiceOverFailure.ModelMissing"/>).</exception>
        public static Task DownloadAsync(string modelsFolder, IEnumerable<VoiceInfo> voices, HttpClient http, IProgress<DownloadStatus>? progress, CancellationToken cancellationToken) =>
            DownloadAsync(modelsFolder, voices.Select(ModelOf).OfType<PiperModel>().Distinct().ToList(), http, EngineUrl, EngineSha256, progress, cancellationToken);

        // The models, and the address and the checksum of the program, are parameters so that a test can give a program and voices of its own
        internal static async Task DownloadAsync(string modelsFolder, IReadOnlyList<PiperModel> models, HttpClient http, string engineUrl, string engineSha256, IProgress<DownloadStatus>? progress, CancellationToken cancellationToken)
        {
            if (models.Count > 0 && !IsEngineInstalled(modelsFolder))
            {
                var zip = Path.Combine(modelsFolder, "piper", "piper_windows_amd64.zip");
                await FetchAsync(http, engineUrl, zip, engineSha256, "Piper " + EngineVersion, EngineBytes, progress, cancellationToken).ConfigureAwait(false);
                var temporary = EngineFolder(modelsFolder) + ".new";
                try
                {
                    if (Directory.Exists(temporary))
                        Directory.Delete(temporary, recursive: true);
                    ZipFile.ExtractToDirectory(zip, temporary); // refuses an entry that would leave the folder
                    if (Directory.Exists(EngineFolder(modelsFolder)))
                        Directory.Delete(EngineFolder(modelsFolder), recursive: true);
                    Directory.Move(temporary, EngineFolder(modelsFolder));
                }
                finally
                {
                    AtomicFile.TryDelete(zip);
                    if (Directory.Exists(temporary))
                        Directory.Delete(temporary, recursive: true);
                }
            }

            foreach (var model in models.Where(m => !IsVoiceInstalled(modelsFolder, m)))
            {
                var onnx = VoicePath(modelsFolder, model);
                await FetchAsync(http, model.JsonUrl, onnx + ".json", model.JsonSha256, model.Title + " (settings)", 5000, progress, cancellationToken).ConfigureAwait(false);
                await FetchAsync(http, model.OnnxUrl, onnx, model.OnnxSha256, model.Title, model.Bytes, progress, cancellationToken).ConfigureAwait(false);
            }
        }

        internal static async Task FetchAsync(HttpClient http, string url, string path, string sha256, string what, long expectedBytes, IProgress<DownloadStatus>? progress, CancellationToken cancellationToken)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            var partial = path + ".part";
            try
            {
                using var response = await http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, cancellationToken).ConfigureAwait(false);
                response.EnsureSuccessStatusCode();
                var total = response.Content.Headers.ContentLength ?? expectedBytes;
                await using var source = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
                var saved = await FileDownload.SaveAsync(source, partial, done => progress?.Report(new DownloadStatus(what, done, Math.Max(total, done))), cancellationToken, hash: true).ConfigureAwait(false);
                if (!saved.Matches(sha256))
                    throw new VoiceOverException($"{what} is not the file that was tested (its SHA-256 is {saved.Sha256}).", VoiceOverFailure.ModelMissing);

                AtomicFile.Replace(partial, path);
            }
            catch (HttpRequestException ex)
            {
                throw new VoiceOverException($"{what} could not be downloaded: {ex.Message}", VoiceOverFailure.ModelMissing, ex);
            }
            finally
            {
                AtomicFile.TryDelete(partial);
            }
        }
    }

    /// <summary>
    /// The local neural voices: Piper (a small program, the models of its voices run on the processor, no GPU, nothing sent anywhere). It is started once for each phrase with the text on its standard input
    /// and writes a WAV file. The voices are listed for a language whether they are on this computer or not; <see cref="PiperCatalog.DownloadAsync"/> gets what is missing.
    /// </summary>
    public sealed class PiperEngine(string modelsFolder, string? executableOverride = null) : IVoiceEngine
    {
        public const string EngineId = "piper";

        public string Id => EngineId;

        private string Executable => string.IsNullOrWhiteSpace(executableOverride) ? PiperCatalog.EnginePath(modelsFolder) : executableOverride;

        public Task<IReadOnlyList<VoiceInfo>> VoicesAsync(string language, CancellationToken cancellationToken) => Task.FromResult<IReadOnlyList<VoiceInfo>>(
            [.. PiperCatalog.All.Where(m => m.Language == language.ToLowerInvariant())
                .SelectMany(m => m.Speakers.Select(s => new VoiceInfo(
                    EngineId,
                    m.Speakers.Count == 1 ? m.Id : $"{m.Id}/{s.Number}",
                    m.Speakers.Count == 1 ? $"{s.Name} ({m.Megabytes} MB)" : $"{s.Name} - {m.Title} ({m.Megabytes} MB)",
                    m.Language,
                    s.Gender)))]);

        public async Task SynthesizeAsync(string text, VoiceInfo voice, double speed, string wavPath, CancellationToken cancellationToken)
        {
            var model = PiperCatalog.ModelOf(voice) ?? throw new VoiceOverException($"{voice.Title} is not a voice of Piper.", VoiceOverFailure.VoiceFailed);
            var voiceFile = PiperCatalog.VoicePath(modelsFolder, model);
            if (!File.Exists(Executable) || !File.Exists(voiceFile) || !File.Exists(voiceFile + ".json"))
                throw new VoiceOverException($"Piper or the voice {model.Title} is not downloaded.", VoiceOverFailure.ModelMissing);

            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(wavPath))!);
            var start = new ProcessStartInfo(Executable)
            {
                // Piper finds its data (espeak-ng-data) beside itself
                WorkingDirectory = Path.GetDirectoryName(Executable)!,
                RedirectStandardInput = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true,
                StandardInputEncoding = new UTF8Encoding(false),
                StandardErrorEncoding = Encoding.UTF8,
            };

            // As a precaution nothing that is not plain ASCII reaches Piper (the Windows program may read its arguments and its input in the ANSI code page of the computer, and the folder of a family video
            // may have Ukrainian letters in its name): the sound is read from its standard output (raw 16 bit samples; the file is written here, by .NET, which knows every path), and the text goes in as one line
            // of JSON, whose letters are written as codes (backslash, u and four digits).
            foreach (var argument in new[]
            {
                "--model", voiceFile, "--config", SettingsForEngine(voiceFile), "--output-raw", "--json-input",
                // length_scale is how long each sound is: 1 is the voice's own, smaller is faster
                "--length_scale", (1.0 / Math.Clamp(speed, 0.5, 2.0)).ToString("0.###", CultureInfo.InvariantCulture),
                "--sentence_silence", "0.15",
            })
            {
                start.ArgumentList.Add(argument);
            }

            using var process = Process.Start(start) ?? throw new VoiceOverException("Piper did not start.", VoiceOverFailure.VoiceFailed);
            var messages = process.StandardError.ReadToEndAsync(CancellationToken.None);
            var sound = new MemoryStream();
            var output = process.StandardOutput.BaseStream.CopyToAsync(sound, CancellationToken.None);
            try
            {
                await process.StandardInput.WriteAsync(JsonLine(text, voice.Id.Contains('/') ? voice.Id[(voice.Id.IndexOf('/') + 1)..] : null).AsMemory(), cancellationToken).ConfigureAwait(false);
                process.StandardInput.Close();
                await process.WaitForExitAsync(cancellationToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                FfmpegProcess.Kill(process);
                throw;
            }

            await output.ConfigureAwait(false);
            var said = (await messages.ConfigureAwait(false)).Trim();
            if (process.ExitCode != 0 || sound.Length < 2)
            {
                // What Piper said is what is wanted: it is the reason (a model it could not read, a word it could not say)
                var reason = said.Length == 0 ? "it gave no message" : FfmpegProcess.LastMessage(said, process.ExitCode);
                throw new VoiceOverException($"Piper stopped with code 0x{process.ExitCode:X8}: {reason}", VoiceOverFailure.VoiceFailed);
            }

            var bytes = sound.GetBuffer().AsSpan(0, (int)sound.Length - (int)sound.Length % 2);
            var samples = new float[bytes.Length / 2];
            for (var i = 0; i < samples.Length; i++)
                samples[i] = BitConverter.ToInt16(bytes[(i * 2)..]) / 32768f;
            WavFile.Write(wavPath, samples, SampleRateOf(voiceFile + ".json"));
        }

        /// <summary>The line Piper is given for one phrase: JSON, with the speaker for a voice file that has several; one line (a line break would make it say two phrases) and nothing outside ASCII.</summary>
        internal static string JsonLine(string text, string? speaker)
        {
            var one = string.Join(' ', text.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries));
            var json = speaker is not null && int.TryParse(speaker, NumberStyles.None, CultureInfo.InvariantCulture, out var id)
                ? System.Text.Json.JsonSerializer.Serialize(new { text = one, speaker_id = id })
                : System.Text.Json.JsonSerializer.Serialize(new { text = one });
            return json + "\n";
        }

        /// <summary>
        /// The settings file that Piper is given for a voice. The program of 2023.11.14 stops when the list of phonemes in the settings (<c>phoneme_id_map</c>) has a name that is more than one character
        /// ("is not a single codepoint"), and the settings of newer voices (Ryan, Amy, Denis, Dmitri) have five of them: the two-letter sounds "aɪ", "aʊ", "ɔɪ", "eɪ" and "oʊ". This program looks every sound up one
        /// character at a time, so such a name could never be found: a copy without them (<c>.engine.json</c> beside the voice) is what it is given. The file that was downloaded stays as it is (its SHA-256 is
        /// checked); a voice that has no such name is given its own settings.
        /// </summary>
        internal static string SettingsForEngine(string voiceFile)
        {
            var original = voiceFile + ".json";
            JsonNode? root;
            try
            {
                root = JsonNode.Parse(File.ReadAllText(original));
            }
            catch (System.Text.Json.JsonException)
            {
                return original; // Piper says what is wrong with it
            }

            if (root is not JsonObject settings || settings["phoneme_id_map"] is not JsonObject phonemes)
                return original;
            var unusable = phonemes.Select(p => p.Key).Where(name => name.EnumerateRunes().Count() != 1).ToList();
            if (unusable.Count == 0)
                return original;

            foreach (var name in unusable)
                phonemes.Remove(name);
            var cleaned = voiceFile + ".engine.json";
            var text = root.ToJsonString(); // the letters are written as codes: the file is plain ASCII
            if (!File.Exists(cleaned) || File.ReadAllText(cleaned) != text)
                File.WriteAllText(cleaned, text);
            return cleaned;
        }

        /// <summary>How many samples a second the voice makes (the settings file of the voice says; 22050 is the rate of the medium voices).</summary>
        internal static int SampleRateOf(string settingsFile)
        {
            try
            {
                using var document = System.Text.Json.JsonDocument.Parse(File.ReadAllText(settingsFile));
                return document.RootElement.GetProperty("audio").GetProperty("sample_rate").GetInt32() is var rate and > 0 ? rate : 22050;
            }
            catch (Exception ex) when (ex is System.Text.Json.JsonException or KeyNotFoundException or InvalidOperationException or FormatException or IOException)
            {
                return 22050;
            }
        }

        /// <summary>The checksum of a file (upper case hexadecimal), for the tests and the About text.</summary>
        internal static string Sha256Of(string path)
        {
            using var stream = File.OpenRead(path);
            return Convert.ToHexString(SHA256.HashData(stream));
        }
    }
}
