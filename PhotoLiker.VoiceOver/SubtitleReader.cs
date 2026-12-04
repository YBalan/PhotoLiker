using System.Net;
using System.Text;
using System.Text.RegularExpressions;

namespace PhotoLiker.VoiceOver
{
    /// <summary>One subtitle with who says it: the number of the speaker is a place in <see cref="SubtitleSpeakers.Names"/>.</summary>
    public sealed record SpokenCue(double Start, double End, string Text, int Speaker);

    /// <summary>The subtitles of a file that tells who speaks, and the names of the speakers (null for one that has no name: the file only says the speaker is another).</summary>
    public sealed record SubtitleSpeakers(IReadOnlyList<SpokenCue> Cues, IReadOnlyList<string?> Names);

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
            foreach (var (start, end, lines) in Blocks(content))
            {
                var words = string.Join(' ', lines.Select(Clean).Where(l => l.Length > 0));
                if (words.Length > 0)
                    cues.Add(new Cue(start, end, words));
            }

            return [.. cues.OrderBy(c => c.Start)];
        }

        // The blocks of the file that are cues: their times, and their lines as they are written (the WEBVTT line, a NOTE or a STYLE block, a number with nothing after it are not cues)
        private static IEnumerable<(double Start, double End, string[] Lines)> Blocks(string content)
        {
            var blocks = BlankLines().Split(content.Replace("\r\n", "\n").Replace('\r', '\n').TrimStart(ByteOrderMark));
            foreach (var block in blocks)
            {
                var lines = block.Split('\n');
                var at = Array.FindIndex(lines, l => l.Contains("-->", StringComparison.Ordinal));
                if (at < 0 || TimesLine().Match(lines[at]) is not { Success: true } times)
                    continue;

                if (!Transcript.TryParseTime(times.Groups["from"].Value, out var start) || !Transcript.TryParseTime(times.Groups["to"].Value, out var end) || end < start)
                    continue;

                yield return (start, end, lines[(at + 1)..]);
            }
        }

        // One line of a cue without the tags of the format (<i>, <c.yellow>, <00:01.000>), the ASS codes ({\an8}) and the entities (&amp;)
        private static string Strip(string line) => WebUtility.HtmlDecode(Codes().Replace(Tags().Replace(line, string.Empty), string.Empty)).Trim();

        // One line of a cue without its marks: the tags are taken off, and the dash that says another person speaks
        private static string Clean(string line)
        {
            var text = TalkDash().Replace(Strip(line), string.Empty);
            return string.Join(' ', text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        }

        /// <summary>
        /// The cues of the file with who says each, for a file that tells that: a name before the words in brackets with a colon or in capitals (<c>[Anna]: Hello</c>, <c>[ANNA] Hello</c>), or in capitals with a colon (<c>ANNA: Hello</c>) is a speaker, and the dash
        /// that begins a line of a talk says the speaker is another (two people are taken, as there is no way to tell more). A cue that tells of two speakers is cut in two, the time shared by the letters of the parts.
        /// Null when the file tells nothing of who speaks.
        /// </summary>
        public static SubtitleSpeakers? ParseSpeakers(string content)
        {
            var names = new List<string?>();
            var anonymous = new int[] { -1, -1 };
            var current = -1;
            var marked = false;

            int Named(string name)
            {
                var found = names.FindIndex(n => n is not null && string.Equals(n, name, StringComparison.OrdinalIgnoreCase));
                if (found >= 0)
                    return found;
                names.Add(name);
                return names.Count - 1;
            }

            int Anonymous(int which)
            {
                if (anonymous[which] < 0)
                {
                    names.Add(null);
                    anonymous[which] = names.Count - 1;
                }

                return anonymous[which];
            }

            var result = new List<SpokenCue>();
            foreach (var (start, end, lines) in Blocks(content).OrderBy(b => b.Start))
            {
                var parts = new List<(int Speaker, string Text)>();
                foreach (var raw in lines.Select(Strip).Where(l => l.Length > 0))
                {
                    var text = raw;
                    int speaker;
                    if (SpeakerName().Match(text) is { Success: true } named && IsName(named))
                    {
                        speaker = Named(Readable(named.Groups["name"].Value.Trim()));
                        text = named.Groups["text"].Value;
                        marked = true;
                    }
                    else if (TalkDash().IsMatch(text))
                    {
                        speaker = current >= 0 && current == anonymous[0] ? Anonymous(1) : Anonymous(0);
                        text = TalkDash().Replace(text, string.Empty);
                        marked = true;
                    }
                    else
                    {
                        speaker = current >= 0 ? current : Anonymous(0); // no mark: the one who spoke goes on
                    }

                    current = speaker;
                    text = string.Join(' ', text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
                    if (text.Length == 0)
                        continue;

                    if (parts.Count > 0 && parts[^1].Speaker == speaker)
                        parts[^1] = (speaker, parts[^1].Text + " " + text);
                    else
                        parts.Add((speaker, text));
                }

                if (parts.Count == 0)
                    continue;

                // The time is shared by the letters of the parts, one after the other
                var total = Math.Max(1.0, parts.Sum(p => (double)p.Text.Count(char.IsLetterOrDigit)));
                var at = start;
                foreach (var (speaker, text) in parts)
                {
                    var to = parts.Count == 1 ? end : Math.Min(end, at + (end - start) * Math.Max(1, text.Count(char.IsLetterOrDigit)) / total);
                    result.Add(new SpokenCue(at, to, text, speaker));
                    at = to;
                }
            }

            return marked && result.Count > 0 ? new SubtitleSpeakers([.. result], names) : null;
        }

        // A name that is written in capitals is written as a name ("ANNA" is "Anna")
        private static string Readable(string name) => name.Any(char.IsLower) ? name : System.Globalization.CultureInfo.InvariantCulture.TextInfo.ToTitleCase(name.ToLowerInvariant());

        // A name of a person is a few words that start with a capital letter and are not a long sentence; in brackets it is a name when a colon follows or it is all capitals ("[ANNA]"), as a sound or a gesture is in
        // brackets too ("[laughs] What?")
        private static bool IsName(Match match)
        {
            var name = match.Groups["name"].Value.Trim();
            if (name.Length is 0 or > 30 || !char.IsLetter(name[0]) || name.Split(' ', StringSplitOptions.RemoveEmptyEntries).Length > 3)
                return false;

            return match.Groups["colon"].Success || (match.Groups["open"].Success && !name.Any(char.IsLower));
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

        // The dash that begins a line of a talk: "- Hello", and "-Hello" (a dash right before a word; "-5 degrees" is a number, not a dash of a talk)
        [GeneratedRegex(@"^[-–—]+(?:\s+|(?=[\p{L}""'«¿¡(\[]))")]
        private static partial Regex TalkDash();

        // "[Anna] Hello", "(Anna): Hello", "[Anna]: Hello", "ANNA: Hello"
        [GeneratedRegex(@"^(?:(?<open>[\[(])(?<name>[^\]\)]{1,30})[\])]\s*(?<colon>:)?|(?<name>[\p{Lu}][\p{Lu}\p{M}.'\- ]{1,28})(?<colon>:))\s*(?<text>\S.*)$")]
        private static partial Regex SpeakerName();
    }
}
