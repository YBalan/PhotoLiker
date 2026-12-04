using System.IO.Compression;
using PhotoLiker.Shared;

namespace PhotoLiker.VoiceOver
{
    /// <summary>A voice of the Kokoro model: the name the model knows it by (its first letter is the accent, the second the sex: <c>af_heart</c> is an American woman), what to call it, and who speaks it.</summary>
    /// <param name="Language">The two letter code of the language it speaks.</param>
    /// <param name="Phonemes">The language as the phonemizer names it ("en-us", "en-gb", "fr-fr", "es", "it").</param>
    public sealed record KokoroVoice(string Id, string Language, string Phonemes, string Name, string Gender, string Accent);

    /// <summary>One file that has to be downloaded to use the Kokoro voices: where from, how big, the SHA-256 it was tested with.</summary>
    public sealed record KokoroFile(string What, string Url, long Bytes, string Sha256);

    /// <summary>
    /// The Kokoro voices (Kokoro-82M by hexgrad, an open model of 82 million parameters, Apache-2.0; the voices are trained on audio that is public domain or licensed Apache, MIT and the like, and two of them on CC BY
    /// recordings). They run on the processor with ONNX Runtime and nothing leaves the computer. What is downloaded, once, to the <c>kokoro</c> folder of the models folder, each file checked against its SHA-256:
    /// the model (the half precision file of the kokoro-onnx project: as fast as the full one on a processor and half its size), the voices of that project, and MisakiSharp, the C# port of misaki, the phonemizer
    /// the model was trained with (Apache-2.0; it is 69 MB because it has the dictionaries of Chinese and Japanese too, which is why it is not shipped with the program but downloaded by whoever wants these voices).
    /// </summary>
    public static class KokoroCatalog
    {
        public const string EngineVersion = "Kokoro-82M v1.0";

        /// <summary>The sample rate of the sound the model makes.</summary>
        public const int SampleRate = 24000;

        /// <summary>The model takes at most this many sounds at a time (the start and the end marks are two more).</summary>
        public const int MaximumTokens = 510;

        public const string ModelFileName = "kokoro-v1.0.fp16.onnx";
        public const string VoicesFileName = "voices-v1.0.bin";
        public const string PhonemizerFileName = "MisakiSharp.dll";

        /// <summary>The path of the phonemizer in the package that is downloaded.</summary>
        internal const string PhonemizerEntry = "lib/netstandard2.0/MisakiSharp.dll";

        public static KokoroFile Model { get; } = new("Kokoro model", "https://github.com/thewh1teagle/kokoro-onnx/releases/download/model-files-v1.1/kokoro-v1.0.fp16.onnx", 163527961,
            "f3a290d384fbb27966d462905c71a46cef9e5fd00516b40df32a0b4afe77ac96");

        public static KokoroFile VoiceFile { get; } = new("Kokoro voices", "https://github.com/thewh1teagle/kokoro-onnx/releases/download/model-files-v1.1/voices-v1.0.bin", 28214398,
            "bca610b8308e8d99f32e6fe4197e7ec01679264efed0cac9140fe9c29f1fbf7d");

        public static KokoroFile Phonemizer { get; } = new("MisakiSharp 2.2.0", "https://api.nuget.org/v3-flatcontainer/misakisharp/2.2.0/misakisharp.2.2.0.nupkg", 69280086,
            "c590870b16782306e3e7f5446dca29a12caa0cd067c6f9a34b8736534615cb50");

        private static KokoroVoice Voice(string id, string language, string phonemes, string name, string accent) =>
            new(id, language, phonemes, name, id[1] == 'f' ? "Female" : "Male", accent);

        /// <summary>
        /// The voices that are offered, best first and a woman and a man in turn (the speakers of a script are given the next one that is not used). The ones the model has and that are not here are the
        /// languages the program has no use for (Japanese, Chinese, Hindi, Portuguese) and the voices its author rates lowest.
        /// </summary>
        public static IReadOnlyList<KokoroVoice> All { get; } =
        [
            Voice("af_heart", "en", "en-us", "Heart", "American"),
            Voice("am_michael", "en", "en-us", "Michael", "American"),
            Voice("af_bella", "en", "en-us", "Bella", "American"),
            Voice("am_fenrir", "en", "en-us", "Fenrir", "American"),
            Voice("af_nicole", "en", "en-us", "Nicole", "American"),
            Voice("am_puck", "en", "en-us", "Puck", "American"),
            Voice("bf_emma", "en", "en-gb", "Emma", "British"),
            Voice("bm_george", "en", "en-gb", "George", "British"),
            Voice("af_aoede", "en", "en-us", "Aoede", "American"),
            Voice("bm_fable", "en", "en-gb", "Fable", "British"),
            Voice("af_kore", "en", "en-us", "Kore", "American"),
            Voice("bf_isabella", "en", "en-gb", "Isabella", "British"),
            Voice("af_sarah", "en", "en-us", "Sarah", "American"),
            Voice("ff_siwis", "fr", "fr-fr", "Siwis", "French"),
            Voice("ef_dora", "es", "es", "Dora", "Spanish"),
            Voice("em_alex", "es", "es", "Alex", "Spanish"),
            Voice("em_santa", "es", "es", "Santa", "Spanish"),
            Voice("if_sara", "it", "it", "Sara", "Italian"),
            Voice("im_nicola", "it", "it", "Nicola", "Italian"),
        ];

        /// <summary>The languages the voices speak.</summary>
        public static IReadOnlyList<string> Languages { get; } = [.. All.Select(v => v.Language).Distinct()];

        public static string Folder(string modelsFolder) => Path.Combine(modelsFolder, "kokoro");

        public static string ModelPath(string modelsFolder) => Path.Combine(Folder(modelsFolder), ModelFileName);

        public static string VoicesPath(string modelsFolder) => Path.Combine(Folder(modelsFolder), VoicesFileName);

        public static string PhonemizerPath(string modelsFolder) => Path.Combine(Folder(modelsFolder), "misaki", PhonemizerFileName);

        /// <summary>Whether everything the voices need is on this computer.</summary>
        public static bool IsInstalled(string modelsFolder) =>
            File.Exists(ModelPath(modelsFolder)) && File.Exists(VoicesPath(modelsFolder)) && File.Exists(PhonemizerPath(modelsFolder));

        /// <summary>The voice that has this name, null for a voice that is not Kokoro's.</summary>
        public static KokoroVoice? Find(VoiceInfo voice) =>
            voice.Engine == KokoroEngine.EngineId ? All.FirstOrDefault(v => v.Id == voice.Id) : null;

        /// <summary>The voices of a language (a two letter code) as the program lists them.</summary>
        public static IReadOnlyList<VoiceInfo> VoicesOf(string language) =>
            [.. All.Where(v => v.Language == language.ToLowerInvariant()).Select(v => new VoiceInfo(KokoroEngine.EngineId, v.Id, $"{v.Name} ({v.Accent})", v.Language, v.Gender))];

        /// <summary>How many bytes have to be downloaded to use these voices: all of it, or nothing when it is there (the files are the same for every voice).</summary>
        public static long BytesToDownload(string modelsFolder, IEnumerable<VoiceInfo> voices) =>
            voices.Any(v => Find(v) is not null) ? Missing(modelsFolder).Sum(f => f.Bytes) : 0;

        private static IEnumerable<KokoroFile> Missing(string modelsFolder)
        {
            if (!File.Exists(ModelPath(modelsFolder)))
                yield return Model;
            if (!File.Exists(VoicesPath(modelsFolder)))
                yield return VoiceFile;
            if (!File.Exists(PhonemizerPath(modelsFolder)))
                yield return Phonemizer;
        }

        /// <summary>The files are of these licences, to be told when they are asked for and kept beside them.</summary>
        public const string LicenceNote =
            "Kokoro-82M by hexgrad (the model and its voices): Apache-2.0, https://huggingface.co/hexgrad/Kokoro-82M. " +
            "The ONNX files and the voice file are the ones of the kokoro-onnx project (MIT), https://github.com/thewh1teagle/kokoro-onnx. " +
            "MisakiSharp (the phonemizer, a C# port of misaki): Apache-2.0, https://www.nuget.org/packages/MisakiSharp. " +
            "The French voice (ff_siwis) is trained on SIWIS recordings, CC BY 4.0.";

        /// <summary>
        /// Downloads what is not there (the voices of this model are all in the same files), each to a ".part" file that is checked against its SHA-256 and moved when it is right; the phonemizer comes in a package
        /// of which the one library is taken out.
        /// </summary>
        /// <exception cref="VoiceOverException">A file did not come whole or is not the file that was tested (<see cref="VoiceOverFailure.ModelMissing"/>).</exception>
        public static Task DownloadAsync(string modelsFolder, HttpClient http, IProgress<DownloadStatus>? progress, CancellationToken cancellationToken) =>
            DownloadAsync(modelsFolder, http, Model, VoiceFile, Phonemizer, progress, cancellationToken);

        // The files are parameters so that a test can give some of its own
        internal static async Task DownloadAsync(string modelsFolder, HttpClient http, KokoroFile model, KokoroFile voices, KokoroFile phonemizer, IProgress<DownloadStatus>? progress, CancellationToken cancellationToken)
        {
            Directory.CreateDirectory(Folder(modelsFolder));
            if (!File.Exists(VoicesPath(modelsFolder)))
                await PiperCatalog.FetchAsync(http, voices.Url, VoicesPath(modelsFolder), voices.Sha256, voices.What, voices.Bytes, progress, cancellationToken).ConfigureAwait(false);
            if (!File.Exists(PhonemizerPath(modelsFolder)))
                await FetchPhonemizerAsync(modelsFolder, http, phonemizer, progress, cancellationToken).ConfigureAwait(false);
            // The model is the largest and comes last: a file that is not there makes the voices unusable, so the others are not left waiting for it
            if (!File.Exists(ModelPath(modelsFolder)))
                await PiperCatalog.FetchAsync(http, model.Url, ModelPath(modelsFolder), model.Sha256, model.What, model.Bytes, progress, cancellationToken).ConfigureAwait(false);

            AtomicFile.Write(Path.Combine(Folder(modelsFolder), "LICENCES.txt"), LicenceNote + Environment.NewLine);
        }

        private static async Task FetchPhonemizerAsync(string modelsFolder, HttpClient http, KokoroFile package, IProgress<DownloadStatus>? progress, CancellationToken cancellationToken)
        {
            var zip = Path.Combine(Folder(modelsFolder), "misaki.nupkg");
            var target = PhonemizerPath(modelsFolder);
            await PiperCatalog.FetchAsync(http, package.Url, zip, package.Sha256, package.What, package.Bytes, progress, cancellationToken).ConfigureAwait(false);
            var part = target + ".part";
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                using (var archive = ZipFile.OpenRead(zip))
                {
                    var entry = archive.GetEntry(PhonemizerEntry)
                        ?? throw new VoiceOverException($"{package.What} has no {PhonemizerEntry}.", VoiceOverFailure.ModelMissing);
                    entry.ExtractToFile(part, overwrite: true);
                }

                AtomicFile.Replace(part, target);
            }
            catch (Exception ex) when (ex is InvalidDataException or IOException)
            {
                throw new VoiceOverException($"{package.What} could not be unpacked: {ex.Message}", VoiceOverFailure.ModelMissing, ex);
            }
            finally
            {
                AtomicFile.TryDelete(part);
                AtomicFile.TryDelete(zip);
            }
        }
    }
}
