using Microsoft.ML.OnnxRuntime;
using Microsoft.ML.OnnxRuntime.Tensors;
using PhotoLiker.Onnx;

namespace PhotoLiker.VoiceOver
{
    /// <summary>A stretch of one speaker talking: when it starts and ends (seconds from the start of the sound) and who (0 for the first voice heard, 1 for the next one, and so on).</summary>
    public sealed record SpeakerTurn(double Start, double End, int Speaker);

    /// <summary>What <see cref="IDiarizer"/> is asked to do.</summary>
    public sealed class DiarizerOptions
    {
        /// <summary>How many voices there are; 0 lets the program decide from how much the voices differ.</summary>
        public int Speakers { get; set; }

        /// <summary>
        /// When no number of voices is given: two stretches whose voices are closer than this (1 minus the cosine of their embeddings) are one voice. Lower finds more voices, higher fewer.
        /// </summary>
        public double Threshold { get; set; } = DefaultThreshold;

        public const double DefaultThreshold = 0.6;
    }

    /// <summary>Something that tells who speaks when in a sound. The pyannote and WeSpeaker models are the one there is; a test gives its own.</summary>
    public interface IDiarizer : IDisposable
    {
        /// <param name="wavPath">A 16 kHz mono WAV file.</param>
        /// <returns>The turns in order of time, the voices numbered in the order they are first heard.</returns>
        Task<IReadOnlyList<SpeakerTurn>> DiarizeAsync(string wavPath, DiarizerOptions options, IProgress<double>? progress, CancellationToken cancellationToken);
    }

    /// <summary>
    /// Step 3: who speaks when, with the models of pyannote and WeSpeaker run by ONNX Runtime on the processor (no Python). The sound is cut in pieces of 10 seconds; the segmentation model of pyannote
    /// (3.0) says for each 17 milliseconds of a piece which of up to three voices of that piece are talking (alone or two at once). What each of those voices sounds like, from the stretches where it talks,
    /// is a vector of 256 numbers from the speaker model (WeSpeaker ResNet34); the voices of all the pieces are put into groups by how alike they sound, and each group is one speaker of the video.
    /// </summary>
    public sealed class OnnxDiarizer : IDiarizer
    {
        private const int Window = 10 * Fbank.SampleRate;
        private const int Stride = 270; // the samples between two answers of the segmentation model
        private const int Receptive = 991; // the samples one answer is about
        private const int Slots = 3;
        private const double MinEmbeddingSeconds = 0.5; // less than this of one voice in a piece is only used when there is no more
        private const double MinTinySeconds = 0.25;
        private const double MinSpeakerSeconds = 1.0;
        private const double MergeGapSeconds = 0.5;
        private const double MinTurnSeconds = 0.2;
        private const int MaxItems = 1500;

        private readonly InferenceSession _segmentation;
        private readonly InferenceSession _embedding;
        private readonly Fbank _fbank = new();

        public OnnxDiarizer(string segmentationModel, string embeddingModel, int threads = 0)
        {
            _segmentation = OnnxSessions.Open(segmentationModel, threads);
            try
            {
                _embedding = OnnxSessions.Open(embeddingModel, threads);
            }
            catch
            {
                _segmentation.Dispose();
                throw;
            }
        }

        public Task<IReadOnlyList<SpeakerTurn>> DiarizeAsync(string wavPath, DiarizerOptions options, IProgress<double>? progress, CancellationToken cancellationToken) =>
            Task.Run(() =>
            {
                var pcm = WavFile.Read(wavPath);
                var samples = WavFile.Resample(pcm.Samples, pcm.SampleRate, Fbank.SampleRate);
                return Diarize(samples, options, progress, cancellationToken);
            }, cancellationToken);

        /// <summary>One voice of one piece: where it talks, the vector of how it sounds (null when there is too little of it) and the group it was put into.</summary>
        private sealed class Voice(int window, int slot)
        {
            public int Window { get; } = window;
            public int Slot { get; } = slot;
            public float[]? Embedding { get; set; }
            public double Seconds { get; set; }
            public int Group { get; set; } = -1;
        }

        internal IReadOnlyList<SpeakerTurn> Diarize(float[] samples, DiarizerOptions options, IProgress<double>? progress, CancellationToken cancellationToken)
        {
            var windows = (samples.Length + Window - 1) / Window;
            var masks = new int[windows][];
            for (var w = 0; w < windows; w++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var from = w * Window;
                var length = Math.Min(Window, samples.Length - from);
                masks[w] = length < Receptive + Stride ? [] : Segment(samples.AsSpan(from, length));
                progress?.Report(0.4 * (w + 1) / windows);
            }

            // The voices of every piece, each with how it sounds
            var voices = new List<Voice>();
            for (var w = 0; w < windows; w++)
            {
                for (var slot = 0; slot < Slots; slot++)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    var voice = new Voice(w, slot);
                    var ranges = Ranges(masks[w], slot, alone: true, Math.Min(Window, samples.Length - w * Window));
                    if (Total(ranges) < MinEmbeddingSeconds * Fbank.SampleRate)
                        ranges = Ranges(masks[w], slot, alone: false, Math.Min(Window, samples.Length - w * Window));
                    var total = Total(ranges);
                    if (total >= MinTinySeconds * Fbank.SampleRate)
                    {
                        voice.Seconds = (double)total / Fbank.SampleRate;
                        voice.Embedding = Embed(Gather(samples.AsSpan(w * Window), ranges, total));
                    }

                    if (voice.Embedding is not null)
                        voices.Add(voice);
                }

                progress?.Report(0.4 + 0.5 * (w + 1) / windows);
            }

            GroupVoices(voices, options);
            var turns = Turns(masks, voices, windows, samples.Length);
            progress?.Report(1);
            return Renumbered(turns);
        }

        /// <summary>For every answer of the segmentation model about a piece: which of the three voices talk (a bit each: 1, 2, 4), 0 for silence.</summary>
        private int[] Segment(ReadOnlySpan<float> piece)
        {
            var input = new DenseTensor<float>(piece.ToArray(), [1, 1, piece.Length]);
            using var results = _segmentation.Run([NamedOnnxValue.CreateFromTensor("input_values", input)]);
            var logits = results.First().AsTensor<float>();
            var frames = logits.Dimensions[1];
            var classes = logits.Dimensions[2];
            var masks = new int[frames];

            // The classes of pyannote 3.0 (powerset): nobody, voice 1, 2, 3, then the pairs 1+2, 1+3, 2+3
            ReadOnlySpan<int> bitsOf = [0, 1, 2, 4, 3, 5, 6];
            for (var f = 0; f < frames; f++)
            {
                var best = 0;
                for (var c = 1; c < classes; c++)
                {
                    if (logits[0, f, c] > logits[0, f, best])
                        best = c;
                }

                masks[f] = bitsOf[best];
            }

            return masks;
        }

        // The sample range (inside its piece) an answer of the segmentation model is about
        private static (int From, int To) FrameRange(int frame, int frames, int length)
        {
            var from = frame == 0 ? 0 : frame * Stride + (Receptive - Stride) / 2;
            var to = frame == frames - 1 ? length : frame * Stride + (Receptive - Stride) / 2 + Stride;
            return (Math.Min(from, length), Math.Min(to, length));
        }

        /// <summary>The ranges of a piece where a voice talks: alone, or (when <paramref name="alone"/> is false) at all, even with another.</summary>
        private static List<(int From, int To)> Ranges(int[] masks, int slot, bool alone, int length)
        {
            var result = new List<(int, int)>();
            var bit = 1 << slot;
            for (var f = 0; f < masks.Length; f++)
            {
                var on = alone ? masks[f] == bit : (masks[f] & bit) != 0;
                if (!on)
                    continue;

                var (from, to) = FrameRange(f, masks.Length, length);
                if (result.Count > 0 && result[^1].Item2 >= from)
                    result[^1] = (result[^1].Item1, to);
                else
                    result.Add((from, to));
            }

            return result;
        }

        private static int Total(List<(int From, int To)> ranges) => ranges.Sum(r => r.To - r.From);

        private static float[] Gather(ReadOnlySpan<float> piece, List<(int From, int To)> ranges, int total)
        {
            var result = new float[total];
            var at = 0;
            foreach (var (from, to) in ranges)
            {
                piece.Slice(from, to - from).CopyTo(result.AsSpan(at));
                at += to - from;
            }

            return result;
        }

        /// <summary>How a stretch of one voice sounds: the vector of the speaker model for it, of length 1.</summary>
        private float[] Embed(float[] samples)
        {
            var rows = _fbank.Compute(samples);
            var data = new float[rows.Length * Fbank.Bands];
            for (var r = 0; r < rows.Length; r++)
                Array.Copy(rows[r], 0, data, r * Fbank.Bands, Fbank.Bands);

            var input = new DenseTensor<float>(data, [1, rows.Length, Fbank.Bands]);
            using var results = _embedding.Run([NamedOnnxValue.CreateFromTensor("feats", input)]);
            var vector = results.First().AsEnumerable<float>().ToArray();
            var norm = MathF.Sqrt(vector.Sum(v => v * v));
            if (norm > 0)
            {
                for (var i = 0; i < vector.Length; i++)
                    vector[i] /= norm;
            }

            return vector;
        }

        private static double Distance(float[] a, float[] b)
        {
            double dot = 0;
            for (var i = 0; i < a.Length; i++)
                dot += a[i] * b[i];
            return 1 - dot;
        }

        /// <summary>Puts the voices into groups by how alike they sound (the average distance between the members, joined while it stays below the threshold or until there are as many as asked for).</summary>
        private static void GroupVoices(List<Voice> voices, DiarizerOptions options)
        {
            if (voices.Count > MaxItems)
            {
                // An hour of talk: the shortest voices wait, and are put with the nearest group afterwards
                var keep = voices.OrderByDescending(v => v.Seconds).Take(MaxItems).ToHashSet();
                Group(voices.Where(keep.Contains).ToList(), options);
                foreach (var voice in voices.Where(v => !keep.Contains(v)))
                    voice.Group = NearestGroup(voice, voices.Where(keep.Contains));
            }
            else
            {
                Group(voices, options);
            }

            MergeSmallGroups(voices);
        }

        private static void Group(List<Voice> voices, DiarizerOptions options)
        {
            var n = voices.Count;
            if (n == 0)
                return;

            var distance = new double[n, n];
            for (var i = 0; i < n; i++)
            {
                for (var j = i + 1; j < n; j++)
                    distance[i, j] = distance[j, i] = Distance(voices[i].Embedding!, voices[j].Embedding!);
            }

            var size = new int[n];
            var alive = new bool[n];
            var label = new int[n];
            for (var i = 0; i < n; i++)
            {
                size[i] = 1;
                alive[i] = true;
                label[i] = i;
            }

            var clusters = n;
            var wanted = Math.Max(0, options.Speakers);
            while (clusters > Math.Max(1, wanted))
            {
                var best = double.MaxValue;
                int bi = -1, bj = -1;
                for (var i = 0; i < n; i++)
                {
                    if (!alive[i])
                        continue;
                    for (var j = i + 1; j < n; j++)
                    {
                        if (alive[j] && distance[i, j] < best)
                        {
                            best = distance[i, j];
                            bi = i;
                            bj = j;
                        }
                    }
                }

                if (bi < 0 || (wanted == 0 && best > options.Threshold))
                    break;

                // bj joins bi: the distance to every other group is the average of the two, by how many members each has
                for (var k = 0; k < n; k++)
                {
                    if (!alive[k] || k == bi || k == bj)
                        continue;
                    distance[bi, k] = distance[k, bi] = (size[bi] * distance[bi, k] + size[bj] * distance[bj, k]) / (size[bi] + size[bj]);
                }

                size[bi] += size[bj];
                alive[bj] = false;
                for (var i = 0; i < n; i++)
                {
                    if (label[i] == bj)
                        label[i] = bi;
                }

                clusters--;
            }

            // Numbered by when they are first heard
            var order = new Dictionary<int, int>();
            for (var i = 0; i < n; i++)
            {
                if (!order.ContainsKey(label[i]))
                    order[label[i]] = order.Count;
                voices[i].Group = order[label[i]];
            }
        }

        private static int NearestGroup(Voice voice, IEnumerable<Voice> others)
        {
            var best = double.MaxValue;
            var group = 0;
            foreach (var other in others)
            {
                var d = Distance(voice.Embedding!, other.Embedding!);
                if (d < best)
                {
                    best = d;
                    group = other.Group;
                }
            }

            return group;
        }

        // A "voice" that talks for a second all together (a cough, a laugh, a noise the model took for a voice) is the nearest voice that talks more
        private static void MergeSmallGroups(List<Voice> voices)
        {
            while (true)
            {
                var seconds = voices.GroupBy(v => v.Group).ToDictionary(g => g.Key, g => g.Sum(v => v.Seconds));
                if (seconds.Count < 2)
                    return;

                var small = seconds.Where(s => s.Value < MinSpeakerSeconds).OrderBy(s => s.Value).Select(s => (int?)s.Key).FirstOrDefault();
                if (small is null)
                    return;

                var members = voices.Where(v => v.Group == small).ToList();
                var others = voices.Where(v => v.Group != small && seconds[v.Group] >= MinSpeakerSeconds).ToList();
                if (others.Count == 0)
                    return;

                var target = NearestGroup(members.MaxBy(m => m.Seconds)!, others);
                foreach (var member in members)
                    member.Group = target;
            }
        }

        /// <summary>The turns of all the pieces in order of time: each answer of the model is given to the voice that talks in it, and answers of one voice that follow each other are one turn.</summary>
        private static List<SpeakerTurn> Turns(int[][] masks, List<Voice> voices, int windows, int totalSamples)
        {
            var groupOf = voices.ToDictionary(v => (v.Window, v.Slot), v => v.Group);
            var runs = new List<(double Start, double End, int Speaker)>();
            var previous = -1;
            for (var w = 0; w < windows; w++)
            {
                var length = Math.Min(Window, totalSamples - w * Window);
                for (var f = 0; f < masks[w].Length; f++)
                {
                    var mask = masks[w][f];
                    var speaker = -1;
                    if (mask != 0)
                    {
                        // A voice that talks at the same time as another keeps the one that was talking before when it can; a voice with no group (too little of it) is "someone", -2
                        var candidates = Enumerable.Range(0, Slots).Where(s => (mask & (1 << s)) != 0).Select(s => groupOf.TryGetValue((w, s), out var g) ? g : -2).ToList();
                        speaker = candidates.Contains(previous) ? previous : candidates.FirstOrDefault(g => g >= 0, -2);
                    }

                    var (from, to) = FrameRange(f, masks[w].Length, length);
                    var start = (double)(w * Window + from) / Fbank.SampleRate;
                    var end = (double)(w * Window + to) / Fbank.SampleRate;
                    if (speaker != -1 && runs.Count > 0 && runs[^1].Speaker == speaker && start - runs[^1].End < 0.03)
                        runs[^1] = (runs[^1].Start, end, speaker);
                    else if (speaker != -1)
                        runs.Add((start, end, speaker));
                    previous = speaker;
                }
            }

            // Someone (-2) is taken for the voice next to it when it is close, else dropped
            var turns = new List<SpeakerTurn>();
            for (var i = 0; i < runs.Count; i++)
            {
                var (start, end, speaker) = runs[i];
                if (speaker == -2)
                {
                    if (turns.Count > 0 && start - turns[^1].End < MergeGapSeconds)
                        turns[^1] = turns[^1] with { End = end };
                    else if (i + 1 < runs.Count && runs[i + 1].Speaker >= 0 && runs[i + 1].Start - end < MergeGapSeconds)
                        runs[i + 1] = (start, runs[i + 1].End, runs[i + 1].Speaker);
                    continue;
                }

                if (turns.Count > 0 && turns[^1].Speaker == speaker && start - turns[^1].End < MergeGapSeconds)
                    turns[^1] = turns[^1] with { End = end };
                else
                    turns.Add(new SpeakerTurn(start, end, speaker));
            }

            return turns.Where(t => t.End - t.Start >= MinTurnSeconds).ToList();
        }

        // The voices numbered in the order they are heard (the groups were numbered by the order of their pieces, but small ones were merged and short turns dropped)
        private static IReadOnlyList<SpeakerTurn> Renumbered(List<SpeakerTurn> turns)
        {
            var order = new Dictionary<int, int>();
            var result = new List<SpeakerTurn>(turns.Count);
            foreach (var turn in turns)
            {
                if (!order.ContainsKey(turn.Speaker))
                    order[turn.Speaker] = order.Count;
                result.Add(turn with { Speaker = order[turn.Speaker] });
            }

            return result;
        }

        public void Dispose()
        {
            _segmentation.Dispose();
            _embedding.Dispose();
        }
    }
}
