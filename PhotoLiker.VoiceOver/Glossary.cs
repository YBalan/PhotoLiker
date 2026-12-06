using System.Text;

namespace PhotoLiker.VoiceOver
{
    /// <summary>A name or a term the way it is to be written, and the other ways it is said or heard (nicknames, a short form, what the model usually writes wrong).</summary>
    public sealed record GlossaryEntry(string Term, IReadOnlyList<string> Aliases);

    /// <summary>
    /// The names and terms of a video. One per line: <c>Olena Kovalchuk = Lena, Olenka</c> is a name with two aliases, <c>Kyiv</c> a term with none; a line that begins with # is a note. The same list is
    /// the contacts (names of people), the glossary (terms) and the aliases (what is after the =); it is also given to the speech model as a hint of what it will hear.
    /// </summary>
    public static class Glossary
    {
        public static IReadOnlyList<GlossaryEntry> Parse(string? text)
        {
            var entries = new List<GlossaryEntry>();
            foreach (var raw in (text ?? "").Split('\n'))
            {
                var line = raw.Trim();
                if (line.Length == 0 || line[0] == '#')
                    continue;

                var equals = line.IndexOf('=');
                var term = (equals < 0 ? line : line[..equals]).Trim();
                if (term.Length == 0)
                    continue;

                var aliases = equals < 0
                    ? []
                    : line[(equals + 1)..].Split([',', ';'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Where(a => a.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
                entries.Add(new GlossaryEntry(term, aliases));
            }

            return entries;
        }

        /// <summary>The entries as the text that <see cref="Parse"/> reads (a table of names is kept this way): one per line, <c>Term = alias, alias</c>, or the term alone when it has no alias.</summary>
        public static string Format(IEnumerable<GlossaryEntry> entries) =>
            string.Join("\n", entries.Select(entry => entry.Aliases.Count == 0 ? entry.Term : $"{entry.Term} = {string.Join(", ", entry.Aliases)}"));

        /// <summary>One entry from the two cells of a table: the term, and its aliases in the other cell (separated by commas or semicolons). Null when there is no term. A = in the term is not kept (it would be read as the start of the aliases).</summary>
        public static GlossaryEntry? Entry(string? term, string? aliases)
        {
            term = Clean(term);
            if (term.Length == 0 || term[0] == '#')
                return null;

            var list = (aliases ?? "").Split([',', ';', '\n', '\r'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Select(Clean).Where(a => a.Length > 0 && !string.Equals(a, term, StringComparison.OrdinalIgnoreCase)).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            return new GlossaryEntry(term, list);
        }

        // One line of words: no =, and one space between the words
        private static string Clean(string? text) => string.Join(' ', (text ?? "").Replace('=', ' ').Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

        /// <summary>The hint for the speech model: the terms, which is what it is most likely to get wrong. Null for none.</summary>
        public static string? Prompt(IReadOnlyList<GlossaryEntry> entries)
        {
            if (entries.Count == 0)
                return null;

            var builder = new StringBuilder();
            foreach (var entry in entries)
            {
                if (builder.Length + entry.Term.Length > 400) // the model reads about 220 tokens of a prompt
                    break;
                builder.Append(entry.Term).Append(". ");
            }

            return builder.ToString().Trim();
        }
    }

    /// <summary>A correction that the glossary proposes: the words at <see cref="Index"/> (<see cref="Length"/> characters) of the text of a line, and what to write instead.</summary>
    public sealed record Correction(int Line, int Index, int Length, string Original, string Proposed, CorrectionReason Reason);

    /// <summary>Why a correction is proposed.</summary>
    public enum CorrectionReason
    {
        /// <summary>The words are one of the aliases of the term.</summary>
        Alias,

        /// <summary>The words are the term, written another way (the case, a letter in the other alphabet).</summary>
        Spelling,

        /// <summary>The words sound like the term (a letter or two differ).</summary>
        Similar,
    }

    /// <summary>Step 4, second half: names and terms of the glossary that the text has written wrong, found and proposed (not changed: the person decides).</summary>
    public static class CorrectionProposer
    {
        private readonly record struct Token(int Index, int Length, string Text);

        private static List<Token> Tokens(string text)
        {
            var tokens = new List<Token>();
            var start = -1;
            for (var i = 0; i <= text.Length; i++)
            {
                var inside = i < text.Length && (char.IsLetterOrDigit(text[i]) || (start >= 0 && text[i] is '\'' or '’' or 'ʼ' or '-'));
                if (inside && start < 0)
                {
                    start = i;
                }
                else if (!inside && start >= 0)
                {
                    var end = i;
                    while (end > start && text[end - 1] is '\'' or '’' or 'ʼ' or '-')
                        end--;
                    if (end > start)
                        tokens.Add(new Token(start, end - start, text[start..end]));
                    start = -1;
                }
            }

            return tokens;
        }

        /// <summary>A word made comparable: lower case, ё as е, apostrophes and hyphens taken out.</summary>
        internal static string Normal(string word) => new([.. word.ToLowerInvariant().Replace('ё', 'е').Where(char.IsLetterOrDigit)]);

        /// <summary>
        /// How a word sounds, roughly, in Latin letters, so that a name in Cyrillic and the same name in Latin letters are the same text: Cyrillic letters are written in Latin, then letters that are heard alike are one
        /// (i and y, v and w, g and h, k and c) and a doubled letter is one sound (Anna, Ana).
        /// </summary>
        internal static string Sound(string word)
        {
            var latin = new StringBuilder();
            foreach (var c in Normal(word))
            {
                latin.Append(c switch
                {
                    'а' => "a", 'б' => "b", 'в' => "v", 'г' => "g", 'ґ' => "g", 'д' => "d", 'е' => "e", 'є' => "ye", 'ж' => "zh", 'з' => "z",
                    'и' => "i", 'і' => "i", 'ї' => "yi", 'й' => "y", 'к' => "k", 'л' => "l", 'м' => "m", 'н' => "n", 'о' => "o", 'п' => "p",
                    'р' => "r", 'с' => "s", 'т' => "t", 'у' => "u", 'ф' => "f", 'х' => "kh", 'ц' => "ts", 'ч' => "ch", 'ш' => "sh", 'щ' => "shch",
                    'ы' => "i", 'э' => "e", 'ю' => "yu", 'я' => "ya", 'ь' => "", 'ъ' => "",
                    _ => c.ToString(),
                });
            }

            var sound = new StringBuilder();
            foreach (var c in latin.ToString())
            {
                var heard = c switch { 'y' => "i", 'w' => "v", 'h' => "g", 'c' => "k", 'q' => "k", 'x' => "ks", _ => c.ToString() };
                foreach (var h in heard)
                {
                    if (sound.Length == 0 || sound[^1] != h)
                        sound.Append(h);
                }
            }

            return sound.ToString();
        }

        /// <summary>The number of changes (a letter put in, left out, changed, or two next to each other swapped) that make one text the other.</summary>
        internal static int Distance(string a, string b)
        {
            var d = new int[a.Length + 1, b.Length + 1];
            for (var i = 0; i <= a.Length; i++)
                d[i, 0] = i;
            for (var j = 0; j <= b.Length; j++)
                d[0, j] = j;

            for (var i = 1; i <= a.Length; i++)
            {
                for (var j = 1; j <= b.Length; j++)
                {
                    var cost = a[i - 1] == b[j - 1] ? 0 : 1;
                    d[i, j] = Math.Min(Math.Min(d[i - 1, j] + 1, d[i, j - 1] + 1), d[i - 1, j - 1] + cost);
                    if (i > 1 && j > 1 && a[i - 1] == b[j - 2] && a[i - 2] == b[j - 1])
                        d[i, j] = Math.Min(d[i, j], d[i - 2, j - 2] + 1);
                }
            }

            return d[a.Length, b.Length];
        }

        /// <summary>
        /// The corrections the glossary proposes for the lines of a script, in order. A word that is an alias is proposed as the term; a term written in another case or another alphabet is proposed as the term; a word that sounds
        /// like a term (the sounds differ by one letter, two for a long word, and begin the same) is proposed as the term, which is what the model does to a name it has not met.
        /// </summary>
        public static IReadOnlyList<Correction> Propose(IReadOnlyList<ScriptLine> lines, IReadOnlyList<GlossaryEntry> glossary)
        {
            var result = new List<Correction>();
            if (glossary.Count == 0)
                return result;

            var forms = new List<(GlossaryEntry Entry, string[] Words, bool IsTerm)>();
            foreach (var entry in glossary)
            {
                forms.Add((entry, Tokens(entry.Term).Select(t => Normal(t.Text)).ToArray(), true));
                foreach (var alias in entry.Aliases)
                    forms.Add((entry, Tokens(alias).Select(t => Normal(t.Text)).ToArray(), false));
            }

            // The longest forms first: "Olena Kovalchuk" before "Olena"
            forms = [.. forms.Where(f => f.Words.Length > 0).OrderByDescending(f => f.Words.Length)];

            for (var l = 0; l < lines.Count; l++)
            {
                var text = lines[l].Text;
                var tokens = Tokens(text);
                var taken = new bool[tokens.Count];
                for (var i = 0; i < tokens.Count; i++)
                {
                    foreach (var (entry, words, isTerm) in forms)
                    {
                        if (i + words.Length > tokens.Count || Enumerable.Range(i, words.Length).Any(k => taken[k]))
                            continue;

                        var original = text[tokens[i].Index..(tokens[i + words.Length - 1].Index + tokens[i + words.Length - 1].Length)];
                        CorrectionReason? reason = null;
                        if (Enumerable.Range(0, words.Length).All(k => Normal(tokens[i + k].Text) == words[k]))
                            reason = isTerm ? CorrectionReason.Spelling : CorrectionReason.Alias;
                        else if (isTerm && Sounds(tokens, i, words))
                            reason = CorrectionReason.Similar;

                        if (reason is null || original == entry.Term)
                            continue;

                        result.Add(new Correction(l, tokens[i].Index, original.Length, original, entry.Term, reason.Value));
                        for (var k = 0; k < words.Length; k++)
                            taken[i + k] = true;
                        break;
                    }
                }
            }

            return result;
        }

        /// <summary>
        /// Of the corrections that are proposed, the ones that are sure for one name of the table: the words are one of the aliases that the person wrote for it, so the person has already said that they are wrong,
        /// and the name is what is to stand there. What only sounds alike (<see cref="CorrectionReason.Similar"/>), and a name written in another case or letters (<see cref="CorrectionReason.Spelling"/>), are guesses
        /// and are left for the person to look at one by one. Used by the button of a row of the names, which makes them at once. It goes by the words themselves, not by the reason that was given: an alias that also sounds
        /// like the name (Miron for Myron) is listed as <see cref="CorrectionReason.Similar"/> because the name is looked at before its aliases, but it is still what the person wrote as an alias.
        /// </summary>
        public static IReadOnlyList<Correction> ExactFor(IEnumerable<Correction> proposals, GlossaryEntry entry)
        {
            var aliases = entry.Aliases.Select(Normal).Where(alias => alias.Length > 0).ToHashSet(StringComparer.Ordinal);
            return [.. proposals.Where(c => c.Proposed == entry.Term && aliases.Contains(Normal(c.Original)))];
        }

        private static bool IsVowel(char c) => "aeiou".Contains(c);

        // Whether the words of the text from i sound like the words of a term: each pair begins with the same sound (or two vowels: Alena, Olena) and the sounds differ by at most one letter (two for a long word); a short word has to be the same
        private static bool Sounds(List<Token> tokens, int from, string[] term)
        {
            if (from + term.Length > tokens.Count)
                return false;

            for (var k = 0; k < term.Length; k++)
            {
                var heard = Sound(tokens[from + k].Text);
                var wanted = Sound(term[k]);
                if (wanted.Length < 4 || heard.Length < 3 || (heard[0] != wanted[0] && !(IsVowel(heard[0]) && IsVowel(wanted[0]))))
                    return false;
                if (Distance(heard, wanted) > (wanted.Length > 6 ? 2 : 1))
                    return false;
            }

            return true;
        }

        /// <summary>The text of the lines with the corrections made (the ones that are given; the person leaves out the ones they do not want). Corrections of one line are made from the end, so their places stay right.</summary>
        public static void Apply(IList<ScriptLine> lines, IEnumerable<Correction> accepted)
        {
            foreach (var group in accepted.GroupBy(c => c.Line))
            {
                var line = lines[group.Key];
                var text = line.Text;
                foreach (var correction in group.OrderByDescending(c => c.Index))
                {
                    if (correction.Index + correction.Length <= text.Length && text.Substring(correction.Index, correction.Length) == correction.Original)
                        text = text[..correction.Index] + correction.Proposed + text[(correction.Index + correction.Length)..];
                }

                line.Text = text;
            }
        }
    }
}
