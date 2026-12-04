using System.Net;
using System.Text;
using System.Text.RegularExpressions;

namespace PhotoLiker.VoiceOver
{
    /// <summary>
    /// Subtitles read from a file (.srt or .vtt) into cues: when each is shown and what it says. What a voice should say is the words, so the marks of the format are taken off (<c>&lt;i&gt;</c>, <c>{\an8}</c>,
    /// the dash that begins a line of a talk), and the lines of a cue are made one.
    /// </summary>
    public static partial class SubtitleReader
    {
        // The mark that some programs write at the start of a UTF-8 file
        private const char ByteOrderMark = (char)0xFEFF;

        /// <summary>The cues of the text of an .srt or .vtt file, in the order of their times (cues that begin together stay in the order of the file). A cue with no words, or one that ends before it begins, is left out.</summary>
        public static IReadOnlyList<Cue> Parse(string content)
        {
            var cues = new List<Cue>();
            var blocks = BlankLines().Split(content.Replace("\r\n", "\n").Replace('\r', '\n').TrimStart(ByteOrderMark));
            foreach (var block in blocks)
            {
                var lines = block.Split('\n');
                var at = Array.FindIndex(lines, l => l.Contains("-->", StringComparison.Ordinal));
                if (at < 0 || TimesLine().Match(lines[at]) is not { Success: true } times)
                    continue; // the WEBVTT line, a NOTE or a STYLE block, a number with nothing after it

                if (!Transcript.TryParseTime(times.Groups["from"].Value, out var start) || !Transcript.TryParseTime(times.Groups["to"].Value, out var end) || end < start)
                    continue;

                var words = string.Join(' ', lines.Skip(at + 1).Select(Clean).Where(l => l.Length > 0));
                if (words.Length > 0)
                    cues.Add(new Cue(start, end, words));
            }

            return [.. cues.OrderBy(c => c.Start)];
        }

        // One line of a cue without its marks: the tags of the format (<i>, <c.yellow>, <00:01.000>), the ASS codes ({\an8}), the entities (&amp;), the dash that says another person speaks
        private static string Clean(string line)
        {
            var text = WebUtility.HtmlDecode(Codes().Replace(Tags().Replace(line, string.Empty), string.Empty));
            text = LeadingDash().Replace(text.Trim(), string.Empty);
            return string.Join(' ', text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        }

        /// <summary>
        /// Reads a subtitle file as text. A file is UTF-8 (with or without the mark at its start) or UTF-16, or an old file in the code page of its language: Windows-1251 for the languages written in Cyrillic,
        /// Windows-1252 for the others (<paramref name="languageCode"/> is what the person says the subtitles are in, null when they do not).
        /// </summary>
        public static string ReadText(string path, string? languageCode)
        {
            var bytes = File.ReadAllBytes(path);
            if (bytes.Length >= 2 && bytes[0] == 0xFF && bytes[1] == 0xFE)
                return Encoding.Unicode.GetString(bytes, 2, bytes.Length - 2);
            if (bytes.Length >= 2 && bytes[0] == 0xFE && bytes[1] == 0xFF)
                return Encoding.BigEndianUnicode.GetString(bytes, 2, bytes.Length - 2);

            try
            {
                return new UTF8Encoding(false, true).GetString(bytes).TrimStart(ByteOrderMark);
            }
            catch (DecoderFallbackException)
            {
                Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
                return Encoding.GetEncoding(IsCyrillic(languageCode) ? 1251 : 1252).GetString(bytes);
            }
        }

        private static bool IsCyrillic(string? languageCode) => (languageCode ?? string.Empty).Trim().ToLowerInvariant() is "uk" or "ua" or "ru" or "be" or "bg" or "sr" or "mk";

        /// <summary>The code of the language of a text ("uk"), told from its letters; null when that is not sure (a language that is written in Latin letters like many others is English only when its little words are the English ones).</summary>
        public static string? GuessLanguage(string text) => GeminiWordRecognizer.GuessLanguage(text);

        [GeneratedRegex(@"\n[ \t]*\n+")]
        private static partial Regex BlankLines();

        // "00:00:01,500 --> 00:00:03,000" in an .srt, "01.500 --> 03.000 align:start" in a .vtt
        [GeneratedRegex(@"^\s*(?<from>[\d:.,]+)\s*-->\s*(?<to>[\d:.,]+)")]
        private static partial Regex TimesLine();

        [GeneratedRegex(@"<[^>]*>")]
        private static partial Regex Tags();

        [GeneratedRegex(@"\{[^}]*\}")]
        private static partial Regex Codes();

        [GeneratedRegex(@"^[-–—]+\s+")]
        private static partial Regex LeadingDash();
    }
}
