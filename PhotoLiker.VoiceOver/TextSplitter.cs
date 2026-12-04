using System.Text.RegularExpressions;

namespace PhotoLiker.VoiceOver
{
    /// <summary>How a text that was pasted is cut into lines of the script.</summary>
    public enum SplitBy
    {
        /// <summary>Each sentence is a line (a paragraph also ends a sentence; the breaks of a text that was wrapped by hand do not).</summary>
        Sentence,

        /// <summary>Each paragraph (the text between empty lines) is a line.</summary>
        Paragraph,

        /// <summary>Each line of the text is a line.</summary>
        Line,
    }

    /// <summary>A text cut into the pieces that are said one after the other: the lines of a script that is written by pasting.</summary>
    public static partial class TextSplitter
    {
        // What stands after the end of a sentence and still belongs to it: a closing quote or bracket
        private const string Closers = "\"'»”’)]}›";

        // The little words that end in a full stop and do not end a sentence ("Dr. Smith", "St. Mary"); a single letter ("J. Smith", "р." for a year) does not either
        private static readonly HashSet<string> Abbreviations = new(StringComparer.OrdinalIgnoreCase)
        {
            "mr", "mrs", "ms", "dr", "prof", "sr", "jr", "st", "vs", "mt", "gen", "col", "lt", "capt", "sgt", "rev", "hon", "fig", "no", "approx",
            "вул", "просп", "див", "напр", "тис", "грн", "рр", "ім", "проф", "акад", "доц", "гр", "тов", "пан", "пані",
            "ул", "пр", "рис", "тыс", "руб", "им", "акад", "доц", "тов", "гр",
        };

        /// <summary>The pieces of the text, in the order they are in it, with no empty ones and no space around them.</summary>
        public static IReadOnlyList<string> Pieces(string? text, SplitBy by)
        {
            if (string.IsNullOrWhiteSpace(text))
                return [];

            var clean = text.Replace("\r\n", "\n").Replace('\r', '\n').Replace((char)0x2028, '\n').Replace((char)0x2029, '\n'); // the line and paragraph separators of a text pasted from the web
            if (by == SplitBy.Line)
                return [.. clean.Split('\n').Select(Tidy).Where(s => s.Length > 0)];

            var paragraphs = EmptyLines().Split(clean).Select(Tidy).Where(s => s.Length > 0).ToList();
            return by == SplitBy.Paragraph ? paragraphs : [.. paragraphs.SelectMany(Sentences)];
        }

        // The breaks of a line and the runs of spaces are one space
        private static string Tidy(string text) => string.Join(' ', text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

        private static bool IsMark(char c) => c is '.' or '!' or '?' or '…';

        private static IEnumerable<string> Sentences(string paragraph)
        {
            var start = 0;
            for (var i = 0; i < paragraph.Length; i++)
            {
                if (!IsMark(paragraph[i]))
                    continue;

                // The whole run of marks ("?!", "...") and what closes the sentence after it (a quote, a bracket)
                var last = i;
                while (last + 1 < paragraph.Length && IsMark(paragraph[last + 1]))
                    last++;
                var close = last;
                while (close + 1 < paragraph.Length && Closers.Contains(paragraph[close + 1]))
                    close++;

                var atEnd = close + 1 >= paragraph.Length;
                if (!atEnd && !char.IsWhiteSpace(paragraph[close + 1]))
                {
                    i = close; // "3.5", "a.b", "www.site.com": not an end
                    continue;
                }

                if (!atEnd && !EndsHere(paragraph, i, last, close))
                {
                    i = close;
                    continue;
                }

                var piece = paragraph[start..(close + 1)].Trim();
                if (piece.Length > 0)
                    yield return piece;
                start = close + 1;
                i = close;
            }

            var rest = paragraph[start..].Trim();
            if (rest.Length > 0)
                yield return rest;
        }

        // A mark ends a sentence unless what follows begins with a small letter ("etc. and so on", "well... maybe", "\"Really?\" she asked"); a single full stop does not either when it stands after an abbreviation
        // or an initial ("Dr. Smith", "J. Smith")
        private static bool EndsHere(string paragraph, int first, int last, int close)
        {
            if (first == last && paragraph[first] == '.')
            {
                var from = first;
                while (from > 0 && (char.IsLetter(paragraph[from - 1]) || paragraph[from - 1] == '.'))
                    from--;
                var word = paragraph[from..first].TrimEnd('.');
                if (word.Length == 1 && char.IsLetter(word[0]))
                    return false;
                if (word.Length > 0 && Abbreviations.Contains(word))
                    return false;
            }

            var next = close + 1;
            while (next < paragraph.Length && char.IsWhiteSpace(paragraph[next]))
                next++;
            return next >= paragraph.Length || !char.IsLower(paragraph[next]);
        }

        [GeneratedRegex(@"\n[ \t]*\n\s*")]
        private static partial Regex EmptyLines();
    }
}
