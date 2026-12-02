using System.Text.RegularExpressions;
using Whisper.net;

namespace PhotoLiker.VoiceOver
{
    /// <summary>Something that turns the sound of a file into words with their times. Whisper is the one there is; a test gives its own.</summary>
    public interface IWordRecognizer : IDisposable
    {
        /// <param name="wavPath">A 16 kHz mono WAV file.</param>
        /// <param name="language">"auto" to let the model hear which language it is, else its code ("ru", "uk", "en").</param>
        /// <param name="prompt">Names and terms that are likely to be said (they make the model write them as they are written here), or null.</param>
        /// <param name="threads">How many threads the model may use.</param>
        /// <param name="progress">How far it is, 0 to 1.</param>
        Task<Transcript> TranscribeAsync(string wavPath, string language, string? prompt, int threads, IProgress<double>? progress, CancellationToken cancellationToken);
    }

    /// <summary>
    /// Step 2: Whisper (whisper.cpp through Whisper.net, on the processor) with a time for every word. The model writes the text in pieces; each piece that begins with a space begins a word,
    /// the others (a comma, the end of a long word) belong to the word before. A piece that has several words in it (it happens) gets the time shared by the length of the words.
    /// </summary>
    public sealed partial class WhisperWordRecognizer : IWordRecognizer
    {
        /// <summary>A piece the model itself thinks is likely no speech (music, noise, silence) is dropped above this.</summary>
        public const float NoSpeechCutoff = 0.6f;

        private readonly WhisperFactory _factory;

        public WhisperWordRecognizer(string modelPath) => _factory = WhisperFactory.FromPath(modelPath);

        public async Task<Transcript> TranscribeAsync(string wavPath, string language, string? prompt, int threads, IProgress<double>? progress, CancellationToken cancellationToken)
        {
            var builder = _factory.CreateBuilder()
                .WithThreads(Math.Max(1, threads))
                .WithNoSpeechThreshold(NoSpeechCutoff)
                .WithTokenTimestamps()
                .SplitOnWord()
                .WithMaxSegmentLength(1);
            builder = string.Equals(language, "auto", StringComparison.OrdinalIgnoreCase) ? builder.WithLanguageDetection() : builder.WithLanguage(language);
            if (!string.IsNullOrWhiteSpace(prompt))
                builder = builder.WithPrompt(prompt);
            if (progress is not null)
                builder = builder.WithProgressHandler(percent => progress.Report(Math.Clamp(percent / 100.0, 0, 1)));

            // Not "using": a stop cancels while the model is still working, and the processor refuses to be disposed then; DisposeAsync waits until the model has let go
            await using var processor = builder.Build();

            var pieces = new List<(string Text, double Start, double End)>();
            var heard = "";
            await using var stream = File.OpenRead(wavPath);
            await foreach (var segment in processor.ProcessAsync(stream, cancellationToken).ConfigureAwait(false))
            {
                heard = segment.Language;
                if (segment.NoSpeechProbability >= NoSpeechCutoff || string.IsNullOrWhiteSpace(segment.Text))
                    continue;

                pieces.Add((segment.Text, segment.Start.TotalSeconds, segment.End.TotalSeconds));
            }

            var duration = WavFile.Read(wavPath).Seconds;
            return new Transcript { Language = heard, Duration = duration, Words = WordsOf(pieces) };
        }

        /// <summary>The words of the pieces the model wrote, in order (see the class for how the pieces are put together).</summary>
        internal static List<Word> WordsOf(IReadOnlyList<(string Text, double Start, double End)> pieces)
        {
            var words = new List<Word>();
            foreach (var (text, pieceStart, end) in pieces)
            {
                var cleaned = Clean(text);
                if (cleaned.Length == 0)
                    continue;

                var start = pieceStart;
                var begins = text.Length > 0 && char.IsWhiteSpace(text[0]);
                var parts = cleaned.Split(' ', StringSplitOptions.RemoveEmptyEntries);
                if (!begins && words.Count > 0 && parts.Length > 0)
                {
                    // The first part continues the word before
                    var last = words[^1];
                    words[^1] = last with { Text = last.Text + parts[0], End = Math.Max(last.End, parts.Length == 1 ? end : Share(start, end, parts, 0)) };
                    parts = parts[1..];
                    start = words[^1].End;
                }

                if (parts.Length == 0)
                    continue;

                var total = parts.Sum(p => p.Length);
                var from = start;
                foreach (var part in parts)
                {
                    var to = from + (end - start) * part.Length / Math.Max(1, total);
                    words.Add(new Word(part, from, Math.Max(to, from)));
                    from = to;
                }
            }

            return words;
        }

        // Where the part of a piece that is one of several words ends
        private static double Share(double start, double end, string[] parts, int index) => start + (end - start) * parts[index].Length / Math.Max(1, parts.Sum(p => p.Length));

        // What the model writes for music or noise (in brackets, music notes), and the credits it learned from subtitles and writes for silence: no speech
        [GeneratedRegex(@"^[\[\(\{].*[\]\)\}]$", RegexOptions.CultureInvariant)]
        private static partial Regex Bracketed();

        private static readonly Regex Credits = new(
            @"субтитры\s+(сделал|создавал|делал|подогнал|добавил)|продолжение следует|спасибо за (просмотр|внимание)|thanks for watching|thank you for watching|subtitles by|подписывайтесь на канал|редактор субтитров|корректор",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        /// <summary>The text of a piece with the music notes taken off and the spaces inside made one; empty for what is no speech.</summary>
        internal static string Clean(string? text)
        {
            if (string.IsNullOrWhiteSpace(text))
                return string.Empty;

            var cleaned = text.Replace('♪', ' ').Replace('♫', ' ').Trim();
            while (cleaned.Contains("  ", StringComparison.Ordinal))
                cleaned = cleaned.Replace("  ", " ", StringComparison.Ordinal);

            return cleaned.Length == 0 || Bracketed().IsMatch(cleaned) || Credits.IsMatch(cleaned) ? string.Empty : cleaned;
        }

        public void Dispose() => _factory.Dispose();
    }
}
