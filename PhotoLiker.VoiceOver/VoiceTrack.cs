using System.Globalization;
using System.Text;

namespace PhotoLiker.VoiceOver
{
    /// <summary>How the phrases are laid on the voice track.</summary>
    public sealed class VoiceTrackOptions
    {
        /// <summary>The sound is written at this many samples a second.</summary>
        public int SampleRate { get; set; } = 24000;

        /// <summary>The most a phrase is sped up to fit before the next one begins (1.3 is a third faster, still easy to follow); a phrase that is still too long goes on into the time of the next.</summary>
        public double MaxSpeedUp { get; set; } = 1.3;

        /// <summary>The least silence left between two phrases that follow each other without a pause, in seconds.</summary>
        public double GapSeconds { get; set; } = 0.15;
    }

    /// <summary>Where a phrase ended up on the voice track.</summary>
    public sealed record PlacedPhrase(int Line, double Start, double End);

    /// <summary>Step 7: the phrases the voice said, laid in one sound of the length of the video, and where each of them is (the subtitles are timed by this).</summary>
    public static class VoiceTrack
    {
        private const float SilenceLevel = 0.004f;
        private const double MarginSeconds = 0.03;

        /// <summary>The sound without the silence at its ends (a little is left, so that a phrase does not begin or end with a click).</summary>
        internal static float[] Trimmed(float[] samples, int sampleRate)
        {
            var first = 0;
            while (first < samples.Length && Math.Abs(samples[first]) < SilenceLevel)
                first++;
            if (first == samples.Length)
                return [];

            var last = samples.Length - 1;
            while (last > first && Math.Abs(samples[last]) < SilenceLevel)
                last--;

            var margin = (int)(MarginSeconds * sampleRate);
            first = Math.Max(0, first - margin);
            last = Math.Min(samples.Length - 1, last + margin);
            return samples[first..(last + 1)];
        }

        /// <summary>
        /// Lays the phrases in time. A phrase begins when its line does, or when the phrase before it is over (and a little gap): the voice of a translation is often longer than what was said. A phrase that would run into
        /// the next line is sped up (not by more than <see cref="VoiceTrackOptions.MaxSpeedUp"/>); one that is still too long runs on, and what follows it begins later.
        /// </summary>
        /// <param name="phrases">The file of each line, WAV or MP3 (null for a line with nothing to say), in the order of the lines of the script.</param>
        public static async Task<IReadOnlyList<PlacedPhrase>> BuildAsync(Script script, IReadOnlyList<string?> phrases, string outputPath, VoiceTrackOptions options, double videoSeconds, string? ffmpeg, IProgress<double>? progress, CancellationToken cancellationToken)
        {
            var placed = new List<PlacedPhrase>();
            var track = new List<float>((int)(Math.Max(1, videoSeconds) * options.SampleRate));
            var cursor = 0.0;

            // A phrase kept as MP3 is decoded with the ones after it (some to a run of ffmpeg, which takes a fifth of a second to start), and the ones before it are let go of: not all of them are in memory at once
            var decoded = new Dictionary<string, Pcm>(StringComparer.OrdinalIgnoreCase);
            async Task<Pcm> ReadAsync(int index, string file)
            {
                if (!Mp3Files.Is(file))
                    return WavFile.Read(file);

                if (!decoded.TryGetValue(file, out var found))
                {
                    var next = phrases.Skip(index).Where(f => Mp3Files.Is(f) && File.Exists(f)).Select(f => f!).Take(Mp3Files.Chunk).ToList();
                    decoded = await Mp3Files.DecodeAsync(next, ffmpeg, cancellationToken).ConfigureAwait(false);
                    found = decoded[file];
                }

                return found;
            }

            for (var i = 0; i < script.Lines.Count; i++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                progress?.Report((double)i / Math.Max(1, script.Lines.Count));
                var path = i < phrases.Count ? phrases[i] : null;
                if (path is null || !File.Exists(path))
                    continue;

                var pcm = await ReadAsync(i, path).ConfigureAwait(false);
                var samples = Trimmed(WavFile.Resample(pcm.Samples, pcm.SampleRate, options.SampleRate), options.SampleRate);
                if (samples.Length == 0)
                    continue;

                var line = script.Lines[i];
                var start = Math.Max(line.Start, cursor > 0 ? cursor + options.GapSeconds : 0);
                var duration = (double)samples.Length / options.SampleRate;

                // The time the phrase has: until the next line that has something to say begins
                double? nextStart = null;
                for (var j = i + 1; j < script.Lines.Count && j < phrases.Count; j++)
                {
                    if (phrases[j] is not null)
                    {
                        nextStart = script.Lines[j].Start;
                        break;
                    }
                }

                if (nextStart is { } next && duration > next - start && next - start > 0.2)
                {
                    var speed = Math.Min(options.MaxSpeedUp, duration / (next - start));
                    if (speed > 1.02)
                    {
                        samples = await SpedUpAsync(samples, options.SampleRate, speed, ffmpeg, cancellationToken).ConfigureAwait(false);
                        duration = (double)samples.Length / options.SampleRate;
                    }
                }

                var at = (int)Math.Round(start * options.SampleRate);
                while (track.Count < at + samples.Length)
                    track.Add(0f);
                for (var s = 0; s < samples.Length; s++)
                    track[at + s] = Math.Clamp(track[at + s] + samples[s], -1f, 1f);

                cursor = start + duration;
                placed.Add(new PlacedPhrase(i, start, cursor));
            }

            // The track is as long as the video (a voice that is shorter leaves silence at the end; one that is longer is longer)
            var length = Math.Max(track.Count, (int)Math.Ceiling(videoSeconds * options.SampleRate));
            while (track.Count < length)
                track.Add(0f);
            WavFile.Write(outputPath, [.. track], options.SampleRate);
            progress?.Report(1);
            return placed;
        }

        /// <summary>The sound played faster without a change of pitch (the atempo filter of ffmpeg).</summary>
        private static async Task<float[]> SpedUpAsync(float[] samples, int sampleRate, double speed, string? ffmpeg, CancellationToken cancellationToken)
        {
            var folder = Path.Combine(Path.GetTempPath(), "PhotoLikerVoice_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);
            try
            {
                var input = Path.Combine(folder, "in.wav");
                var output = Path.Combine(folder, "out.wav");
                WavFile.Write(input, samples, sampleRate);
                var result = await FfmpegRun.RunAsync(
                    ffmpeg,
                    ["-y", "-hide_banner", "-nostdin", "-loglevel", "error", "-i", input, "-filter:a", "atempo=" + speed.ToString("0.####", CultureInfo.InvariantCulture), "-ar", sampleRate.ToString(CultureInfo.InvariantCulture), "-ac", "1", output],
                    cancellationToken).ConfigureAwait(false);
                // ffmpeg that cannot do it leaves the phrase as it is: a phrase that runs on is better than no phrase
                return result.ExitCode == 0 && File.Exists(output) ? WavFile.Read(output).Samples : samples;
            }
            finally
            {
                try
                {
                    Directory.Delete(folder, recursive: true);
                }
                catch (IOException)
                {
                    // left in the temporary folder
                }
            }
        }
    }

    /// <summary>One subtitle: when it is shown, and its text (one or two lines).</summary>
    public sealed record Cue(double Start, double End, string Text);

    /// <summary>Subtitles as an .srt file, from the lines of the script and where their phrases are.</summary>
    public static class Subtitles
    {
        /// <summary>The longest line of a subtitle, in characters (two lines make one subtitle).</summary>
        public const int LineWidth = 42;

        /// <summary>
        /// The cues of a text shown from <paramref name="start"/> to <paramref name="end"/>: a text that fits two lines is one cue; a longer one is cut at the ends of its sentences (or its words) into several, and the time is
        /// shared by their length, none shorter than a second when the time allows.
        /// </summary>
        public static IReadOnlyList<Cue> CuesOf(double start, double end, string text)
        {
            var clean = string.Join(' ', text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
            if (clean.Length == 0)
                return [];

            var parts = new List<string>();
            var current = new StringBuilder();
            foreach (var word in clean.Split(' '))
            {
                if (current.Length > 0 && current.Length + 1 + word.Length > 2 * LineWidth)
                {
                    parts.Add(current.ToString());
                    current.Clear();
                }

                if (current.Length > 0)
                    current.Append(' ');
                current.Append(word);
                // A sentence that ends is a good place to cut when the cue is already a line long
                if (current.Length >= LineWidth && word.EndsWith(['.', '?', '!', '…']))
                {
                    parts.Add(current.ToString());
                    current.Clear();
                }
            }

            if (current.Length > 0)
                parts.Add(current.ToString());

            var total = (double)parts.Sum(p => p.Length);
            var cues = new List<Cue>();
            var from = start;
            foreach (var part in parts)
            {
                var to = Math.Min(end, from + (end - start) * part.Length / total);
                cues.Add(new Cue(from, Math.Max(to, from + 0.05), Wrapped(part)));
                from = to;
            }

            return cues;
        }

        /// <summary>The text on one line, or on two lines cut at the space nearest the middle when it is longer than a line.</summary>
        internal static string Wrapped(string text)
        {
            if (text.Length <= LineWidth)
                return text;

            var middle = text.Length / 2;
            var cut = -1;
            for (var offset = 0; offset < text.Length && cut < 0; offset++)
            {
                if (middle - offset > 0 && text[middle - offset] == ' ')
                    cut = middle - offset;
                else if (middle + offset < text.Length && text[middle + offset] == ' ')
                    cut = middle + offset;
            }

            return cut < 0 ? text : text[..cut] + "\n" + text[(cut + 1)..];
        }

        private static string Time(double seconds)
        {
            var t = TimeSpan.FromSeconds(Math.Max(0, seconds));
            return string.Create(CultureInfo.InvariantCulture, $"{(int)t.TotalHours:00}:{t.Minutes:00}:{t.Seconds:00},{t.Milliseconds:000}");
        }

        /// <summary>The text of an .srt file for the cues (numbered from 1, with a blank line after each).</summary>
        public static string ToSrt(IEnumerable<Cue> cues)
        {
            var builder = new StringBuilder();
            var number = 1;
            foreach (var cue in cues)
            {
                builder.Append(number++).Append("\r\n").Append(Time(cue.Start)).Append(" --> ").Append(Time(cue.End)).Append("\r\n").Append(cue.Text.Replace("\n", "\r\n")).Append("\r\n\r\n");
            }

            return builder.ToString();
        }
    }
}
