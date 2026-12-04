using System.Text.RegularExpressions;
using PhotoLiker.Shared;

namespace PhotoLiker.VoiceOver
{
    /// <summary>A track of subtitles that is inside a video file.</summary>
    /// <param name="Stream">The number of the stream in the file (<c>0:3</c> is 3).</param>
    /// <param name="Codec">How the subtitles are kept ("subrip", "mov_text", "hdmv_pgs_subtitle").</param>
    /// <param name="Language">What the file says the language is, as it is written there (a code of three letters, "eng"); empty when it says none.</param>
    /// <param name="Title">The name that was given to the track ("English SDH"); empty when it has none.</param>
    public sealed record SubtitleStream(int Stream, string Codec, string Language, string Title)
    {
        // The codecs whose subtitles are text (the others are pictures of the words, which cannot be read as text without a program that reads letters in pictures)
        private static readonly HashSet<string> TextCodecs = new(StringComparer.OrdinalIgnoreCase)
        {
            "subrip", "srt", "ass", "ssa", "mov_text", "webvtt", "text", "subviewer", "subviewer1", "microdvd", "sami", "realtext", "jacosub", "mpl2", "pjs", "stl", "vplayer", "ttml",
        };

        /// <summary>Whether the track is text, which can be taken as lines.</summary>
        public bool IsText => TextCodecs.Contains(Codec);

        /// <summary>The two letter code of the language ("en"), or empty when the file says none or it is not one that is known here.</summary>
        public string LanguageCode => Languages.TryGetValue(Language.Trim(), out var code) ? code : Language.Trim().Length == 2 ? Language.Trim().ToLowerInvariant() : string.Empty;

        // The three letter codes of the languages that the program offers (and the other form some of them are written in)
        private static readonly Dictionary<string, string> Languages = new(StringComparer.OrdinalIgnoreCase)
        {
            ["eng"] = "en", ["ukr"] = "uk", ["rus"] = "ru", ["bel"] = "be", ["bul"] = "bg", ["pol"] = "pl", ["ces"] = "cs", ["cze"] = "cs", ["slk"] = "sk", ["slo"] = "sk", ["deu"] = "de", ["ger"] = "de",
            ["fra"] = "fr", ["fre"] = "fr", ["spa"] = "es", ["ita"] = "it", ["por"] = "pt", ["nld"] = "nl", ["dut"] = "nl", ["swe"] = "sv", ["nor"] = "no", ["dan"] = "da", ["fin"] = "fi", ["ell"] = "el",
            ["gre"] = "el", ["tur"] = "tr", ["heb"] = "he", ["ara"] = "ar", ["hin"] = "hi", ["zho"] = "zh", ["chi"] = "zh", ["jpn"] = "ja", ["kor"] = "ko", ["vie"] = "vi", ["tha"] = "th", ["ind"] = "id",
            ["ron"] = "ro", ["rum"] = "ro", ["hun"] = "hu", ["hrv"] = "hr", ["srp"] = "sr", ["lit"] = "lt", ["lav"] = "lv", ["est"] = "et", ["cat"] = "ca", ["fas"] = "fa", ["per"] = "fa",
        };

        /// <summary>The track for a person to choose by ("2: English SDH (en), subrip").</summary>
        public string Describe(Func<string, string>? languageName = null)
        {
            var language = LanguageCode.Length > 0 ? (languageName?.Invoke(LanguageCode) ?? LanguageCode) : Language;
            var parts = new[] { Title, language }.Where(p => p.Length > 0);
            var name = string.Join(", ", parts);
            return name.Length > 0 ? $"{name} ({Codec})" : Codec;
        }
    }

    /// <summary>
    /// The subtitles that are inside a video file (a film in an .mkv or .mp4 often carries some): which tracks there are, and one of them as text of an .srt. ffmpeg tells the tracks when it opens the file, and
    /// writes one of them as an .srt file, which the same reader takes lines from as from a file that was saved.
    /// </summary>
    public static partial class SubtitleStreams
    {
        /// <summary>The tracks of subtitles that ffmpeg says a file has, from the text it prints when it opens the file (<c>ffmpeg -i file</c>).</summary>
        public static IReadOnlyList<SubtitleStream> Parse(string messages)
        {
            var found = new List<SubtitleStream>();
            string? codec = null, language = null, title = null;
            var stream = -1;

            void Close()
            {
                if (codec is not null)
                    found.Add(new SubtitleStream(stream, codec, language ?? string.Empty, title ?? string.Empty));
                codec = language = title = null;
            }

            foreach (var raw in messages.Split('\n'))
            {
                var line = raw.Trim();
                if (StreamLine().Match(line) is { Success: true } match)
                {
                    Close();
                    if (match.Groups["kind"].Value == "Subtitle")
                    {
                        stream = int.Parse(match.Groups["n"].Value, System.Globalization.CultureInfo.InvariantCulture);
                        codec = match.Groups["codec"].Value;
                        language = match.Groups["lang"].Success ? match.Groups["lang"].Value : null;
                    }

                    continue;
                }

                if (codec is not null && Field().Match(line) is { Success: true } field)
                {
                    var value = field.Groups["value"].Value.Trim();
                    if (field.Groups["name"].Value.Equals("title", StringComparison.OrdinalIgnoreCase))
                        title = value;
                    else if (field.Groups["name"].Value.Equals("language", StringComparison.OrdinalIgnoreCase) && string.IsNullOrEmpty(language))
                        language = value;
                }
            }

            Close();
            return found;
        }

        /// <summary>The tracks of subtitles that the video has (none when it has none, or ffmpeg could not open it).</summary>
        public static async Task<IReadOnlyList<SubtitleStream>> ListAsync(string video, string? ffmpeg, CancellationToken cancellationToken)
        {
            var result = await FfmpegRun.RunAsync(ffmpeg, ["-hide_banner", "-nostdin", "-i", video], cancellationToken).ConfigureAwait(false);
            return Parse(result.Messages);
        }

        /// <summary>The text of a track as an .srt file (what <see cref="SubtitleReader.Parse"/> reads).</summary>
        /// <exception cref="VoiceOverException">ffmpeg could not write it, as it is not text, or the file could not be read (<see cref="VoiceOverFailure.SoundFailed"/>).</exception>
        public static async Task<string> ExtractAsync(string video, SubtitleStream stream, string? ffmpeg, CancellationToken cancellationToken)
        {
            if (!stream.IsText)
                throw new VoiceOverException($"The subtitles of this track ({stream.Codec}) are pictures, not text.", VoiceOverFailure.SoundFailed);

            var folder = Path.Combine(Path.GetTempPath(), "PhotoLikerSubs_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);
            try
            {
                var output = Path.Combine(folder, "subtitles.srt");
                var result = await FfmpegRun.RunAsync(
                    ffmpeg,
                    ["-y", "-hide_banner", "-nostdin", "-loglevel", "error", "-i", video, "-map", "0:" + stream.Stream, "-f", "srt", output],
                    cancellationToken).ConfigureAwait(false);
                if (result.ExitCode != 0 || !File.Exists(output))
                    throw new VoiceOverException("ffmpeg could not take the subtitles out of the video: " + FfmpegProcess.LastMessage(result.Messages, result.ExitCode), VoiceOverFailure.SoundFailed);

                return SubtitleReader.ReadText(output, null);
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

        // "Stream #0:2(eng): Subtitle: subrip (default)", "Stream #0:3[0x4](und): Subtitle: mov_text (tx3g / 0x67337874), 0 kb/s"
        [GeneratedRegex(@"^Stream #\d+:(?<n>\d+)(?:\[[^\]]*\])?(?:\((?<lang>[^)]*)\))?:\s*(?<kind>Video|Audio|Subtitle|Data|Attachment)(?::\s*(?<codec>[^\s,(]+))?", RegexOptions.CultureInvariant)]
        private static partial Regex StreamLine();

        [GeneratedRegex(@"^(?<name>[A-Za-z_][\w\-]*)\s*:\s*(?<value>.*)$", RegexOptions.CultureInvariant)]
        private static partial Regex Field();
    }
}
