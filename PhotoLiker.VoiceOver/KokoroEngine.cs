using Microsoft.ML.OnnxRuntime;
using Microsoft.ML.OnnxRuntime.Tensors;
using PhotoLiker.Onnx;

namespace PhotoLiker.VoiceOver
{
    /// <summary>The Kokoro model at work: the sounds of a text and a style in, the sound out (a 24 kHz mono wave). A test gives its own.</summary>
    internal interface IKokoroModel
    {
        /// <summary>Says a text given as the numbers of its sounds (without the marks at its ends, which are put on here) with a style (<see cref="KokoroVoicePack.Width"/> numbers) at a speed.</summary>
        float[] Run(int[] tokens, float[] style, float speed);
    }

    /// <summary>The model, run by ONNX Runtime on the processor.</summary>
    internal sealed class KokoroOnnxModel : IKokoroModel, IDisposable
    {
        private readonly InferenceSession _session;
        private readonly string _tokensInput;

        internal KokoroOnnxModel(string modelPath)
        {
            // No arena (a model that is kept open sits on gigabytes of it, see OnnxSessions.Open) and the threads ONNX Runtime chooses
            _session = OnnxSessions.Open(modelPath, threads: 0);
            // The first export of the model called the sounds "tokens", the later ones "input_ids"
            _tokensInput = _session.InputMetadata.ContainsKey("input_ids") ? "input_ids" : "tokens";
        }

        public float[] Run(int[] tokens, float[] style, float speed)
        {
            // A mark at each end, a 0, is what the model was trained with
            var ids = new long[tokens.Length + 2];
            for (var i = 0; i < tokens.Length; i++)
                ids[i + 1] = tokens[i];

            using var results = _session.Run(
            [
                NamedOnnxValue.CreateFromTensor(_tokensInput, new DenseTensor<long>(ids, [1, ids.Length])),
                NamedOnnxValue.CreateFromTensor("style", new DenseTensor<float>(style, [1, style.Length])),
                NamedOnnxValue.CreateFromTensor("speed", new DenseTensor<float>(new[] { speed }, [1])),
            ]);
            return results.First().AsEnumerable<float>().ToArray();
        }

        public void Dispose() => _session.Dispose();
    }

    /// <summary>
    /// The model and the phonemizer for the whole program, kept open while they are used and a while after: opening the model takes 3 seconds and 500 MB, and the phonemizer reads its dictionaries
    /// for over a second the first time a language is used, and the engine is made again each time the window asks for one, so it can not hold them. They are let go of when nobody has asked for them for
    /// <see cref="IdleSeconds"/> seconds.
    /// </summary>
    internal static class KokoroSessions
    {
        internal static int IdleSeconds { get; set; } = 120;

        private static readonly object Gate = new();
        private static KokoroOnnxModel? _model;
        private static string? _modelPath;
        private static MisakiPhonemizer? _phonemizer;
        private static string? _phonemizerPath;
        private static int _users;
        private static Timer? _idle;

        /// <summary>The use of the model and the phonemizer by one caller; they are kept open until every lease is let go (a test makes a lease of its own, which has nothing to let go).</summary>
        internal sealed class Lease(IKokoroModel model, IKokoroPhonemizer phonemizer, Action? onRelease = null) : IDisposable
        {
            private int _released;

            internal IKokoroModel Model { get; } = model;

            internal IKokoroPhonemizer Phonemizer { get; } = phonemizer;

            public void Dispose()
            {
                if (Interlocked.Exchange(ref _released, 1) == 0)
                    onRelease?.Invoke();
            }
        }

        internal static Lease Acquire(string modelPath, string phonemizerPath)
        {
            lock (Gate)
            {
                // The phonemizer first: it is the one that can be missing or wrong, and opening the model is the long part
                if (_phonemizer is null || !string.Equals(_phonemizerPath, phonemizerPath, StringComparison.OrdinalIgnoreCase))
                {
                    _phonemizer = new MisakiPhonemizer(phonemizerPath);
                    _phonemizerPath = phonemizerPath;
                }

                if (_model is null || !string.Equals(_modelPath, modelPath, StringComparison.OrdinalIgnoreCase))
                {
                    _model?.Dispose();
                    _model = new KokoroOnnxModel(modelPath);
                    _modelPath = modelPath;
                }

                _users++;
                _idle?.Dispose();
                _idle = null;
                return new Lease(_model, _phonemizer, Release);
            }
        }

        private static void Release()
        {
            lock (Gate)
            {
                if (--_users > 0)
                    return;

                _idle?.Dispose();
                _idle = new Timer(_ => Close(), null, TimeSpan.FromSeconds(IdleSeconds), Timeout.InfiniteTimeSpan);
            }
        }

        private static void Close()
        {
            lock (Gate)
            {
                if (_users > 0)
                    return;

                _model?.Dispose();
                _model = null;
                _modelPath = null;
                _phonemizer = null;
                _phonemizerPath = null;
                _idle?.Dispose();
                _idle = null;
            }
        }

        /// <summary>Whether the model is open now (for the tests).</summary>
        internal static bool IsOpen
        {
            get
            {
                lock (Gate)
                    return _model is not null;
            }
        }

        /// <summary>Lets go of the model and the phonemizer now, when nobody is using them (for the tests).</summary>
        internal static void CloseNow() => Close();
    }

    /// <summary>
    /// The Kokoro voices (see <see cref="KokoroCatalog"/>): a small neural model that runs on the processor with ONNX Runtime, in English (American and British), French, Spanish and Italian; not in Ukrainian or
    /// Russian, which have Piper. A text is turned into phonemes by MisakiSharp, the phonemes into numbers, and the model makes the wave from them with the style of the voice; the silence it leaves before and after
    /// is cut down to what Piper leaves, so that the lines of the voice track begin where their lines do. The voices are listed for a language whether the files are on this computer or not;
    /// <see cref="KokoroCatalog.DownloadAsync(string, HttpClient, IProgress{DownloadStatus}?, CancellationToken)"/> gets them.
    /// </summary>
    public sealed class KokoroEngine : IVoiceEngine
    {
        public const string EngineId = "kokoro";

        /// <summary>A text of more sounds than this is said in pieces (the model is at its best below 200 and hurries above 400; its limit is 510).</summary>
        internal const int PieceTokens = 300;

        /// <summary>The silence kept before the voice and after it, in seconds (Piper leaves 0.15 after).</summary>
        internal const double LeadSeconds = 0.02;
        internal const double TailSeconds = 0.12;

        /// <summary>The pause between two pieces of a long line, in seconds.</summary>
        internal const double PieceGapSeconds = 0.12;

        private readonly string _modelsFolder;
        private readonly IKokoroPhonemizer? _phonemizerOverride;
        private readonly IKokoroModel? _modelOverride;
        private readonly object _gate = new();
        private KokoroVoicePack? _voices;

        public KokoroEngine(string modelsFolder)
        {
            _modelsFolder = modelsFolder;
        }

        // A test gives its own phonemizer and model
        internal KokoroEngine(string modelsFolder, IKokoroPhonemizer phonemizer, IKokoroModel model, KokoroVoicePack? voices = null)
        {
            _modelsFolder = modelsFolder;
            _phonemizerOverride = phonemizer;
            _modelOverride = model;
            _voices = voices;
        }

        public string Id => EngineId;

        public Task<IReadOnlyList<VoiceInfo>> VoicesAsync(string language, CancellationToken cancellationToken) =>
            Task.FromResult(KokoroCatalog.VoicesOf(language));

        public Task SynthesizeAsync(string text, VoiceInfo voice, double speed, string wavPath, CancellationToken cancellationToken) =>
            Task.Run(() => Synthesize(text, voice, speed, wavPath, cancellationToken), cancellationToken);

        private void Synthesize(string text, VoiceInfo voice, double speed, string wavPath, CancellationToken cancellationToken)
        {
            var info = KokoroCatalog.Find(voice) ?? throw new VoiceOverException($"{voice.Title} is not a voice of Kokoro.", VoiceOverFailure.VoiceFailed);
            if (_modelOverride is null && !KokoroCatalog.IsInstalled(_modelsFolder))
                throw new VoiceOverException($"Kokoro or its voices are not downloaded ({info.Name}).", VoiceOverFailure.ModelMissing);

            var spoken = string.Join(' ', text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
            if (spoken.Length == 0)
                throw new VoiceOverException("There is nothing to say.", VoiceOverFailure.VoiceFailed);

            cancellationToken.ThrowIfCancellationRequested();
            using var lease = _modelOverride is not null && _phonemizerOverride is not null
                ? new KokoroSessions.Lease(_modelOverride, _phonemizerOverride)
                : KokoroSessions.Acquire(KokoroCatalog.ModelPath(_modelsFolder), KokoroCatalog.PhonemizerPath(_modelsFolder));
            var phonemes = lease.Phonemizer.Phonemize(spoken, info.Phonemes);
            var pieces = Pieces(string.Join(' ', phonemes.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)), PieceTokens)
                .Select(p => KokoroVocabulary.Tokens(p)).Where(t => t.Length > 0).ToList();
            if (pieces.Count == 0)
                throw new VoiceOverException($"The voice could not say \"{(spoken.Length > 40 ? spoken[..40] + "..." : spoken)}\": none of its sounds is one the model knows.", VoiceOverFailure.VoiceFailed);

            var pack = VoicePack();
            var pace = (float)Math.Clamp(speed, 0.5, 2.0);
            var wave = new List<float>();
            foreach (var tokens in pieces)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var piece = Trim(lease.Model.Run(tokens, pack.StyleFor(info.Id, tokens.Length), pace));
                if (wave.Count > 0)
                    wave.AddRange(new float[(int)(PieceGapSeconds * KokoroCatalog.SampleRate)]);
                wave.AddRange(piece);
            }

            var result = new float[(int)(LeadSeconds * KokoroCatalog.SampleRate) + wave.Count + (int)(TailSeconds * KokoroCatalog.SampleRate)];
            wave.CopyTo(result, (int)(LeadSeconds * KokoroCatalog.SampleRate));
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(wavPath))!);
            WavFile.Write(wavPath, result, KokoroCatalog.SampleRate);
        }

        private KokoroVoicePack VoicePack()
        {
            lock (_gate)
                return _voices ??= new KokoroVoicePack(KokoroCatalog.VoicesPath(_modelsFolder));
        }

        /// <summary>
        /// Cuts the phonemes of a long text into pieces of at most <paramref name="limit"/> characters: after a mark of punctuation when there is one in the last part of the piece (the model ends a piece
        /// with the fall of a sentence), else at a space, else wherever the piece is full.
        /// </summary>
        internal static IReadOnlyList<string> Pieces(string phonemes, int limit)
        {
            var pieces = new List<string>();
            var rest = phonemes.Trim();
            while (rest.Length > limit)
            {
                var cut = -1;
                for (var i = limit - 1; i >= limit / 2 && cut < 0; i--)
                {
                    if (rest[i] is '.' or '!' or '?' or ';' or ':' or ',' or '…')
                        cut = i + 1;
                }

                if (cut < 0)
                    cut = rest.LastIndexOf(' ', limit - 1) is var space and > 0 ? space : limit;

                pieces.Add(rest[..cut].Trim());
                rest = rest[cut..].TrimStart();
            }

            if (rest.Length > 0)
                pieces.Add(rest);
            return pieces;
        }

        /// <summary>
        /// Cuts the silence off the start and the end of the sound the model made (it leaves 50 to 100 ms before the voice and about 280 ms after it, which would move every line of the voice track late and
        /// leave less room for it). Silence is under 0.003 (a little less than -50 dB), measured over 10 ms; 10 ms before the first sound and 10 ms after the last are kept, so that no word is cut.
        /// </summary>
        internal static float[] Trim(float[] wave)
        {
            const int block = KokoroCatalog.SampleRate / 100;
            const float silence = 0.003f;
            var first = -1;
            var last = -1;
            for (var start = 0; start < wave.Length; start += block)
            {
                var end = Math.Min(start + block, wave.Length);
                var peak = 0f;
                for (var i = start; i < end; i++)
                    peak = Math.Max(peak, Math.Abs(wave[i]));
                if (peak >= silence)
                {
                    if (first < 0)
                        first = start;
                    last = end;
                }
            }

            if (first < 0)
                return wave;

            first = Math.Max(0, first - block);
            last = Math.Min(wave.Length, last + block);
            return wave[first..last];
        }
    }
}
