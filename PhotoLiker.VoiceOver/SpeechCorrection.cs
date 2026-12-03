using System.Text;

namespace PhotoLiker.VoiceOver
{
    /// <summary>
    /// What an AI is told when it is asked to correct the words a speech model wrote down (the AI button of the script): what such a text gets wrong, the names and terms of the video, and a few short examples.
    /// It is the same for a language model on this computer and for an AI service, and the answer of either is taken word by word (see the guard in PhotoLiker.Manuscripts), so that an AI that rewrites
    /// a sentence changes nothing it should not.
    /// </summary>
    public static class SpeechCorrection
    {
        /// <summary>No more than this many names and terms are put into the instructions (the language model on this computer reads them every time, and loses itself in a long list).</summary>
        public const int MaximumNames = 60;

        /// <summary>The notes of the person (see <see cref="CleanNotes"/>) are cut to this many characters: the language model on this computer reads them every time it is started, and a long text loses it.</summary>
        public const int MaximumNotes = 1500;

        /// <summary>
        /// What the AI is told. The words of a recording that is written down are not misspelled the way a person misspells them: a word is taken for another that sounds like it, a name is spelled as
        /// it is heard, an ending is lost. The AI is told so, to find the words that do not fit the words round them, and to put in the word that was said; and the names and terms of the video, to
        /// spell a name as it is spelled there; and, when the person wrote notes (what the talk is about, who speaks, what is wrong with the words), those, to go by.
        /// </summary>
        /// <param name="notes">What the person tells the AI about this recording (null or empty for nothing): more context, or the problem to look for.</param>
        public static string SystemText(string languageName, IReadOnlyList<GlossaryEntry> glossary, string? notes = null)
        {
            var text = new StringBuilder(
                "You correct text that a computer wrote down from a recording of speech. Some of its words are wrong: a word was taken for another that sounds like it, a name or a term is spelled the way it was heard, "
                + "a word has a wrong ending or a letter missing. Find every word that does not fit the words round it and put in the word that was said. Words that are right stay as they are. "
                + $"The text is in {languageName}. Keep the words in their order and the lines as they are. Do not add words, do not leave words out, do not translate, do not explain. Answer with the corrected text only.");

            var names = glossary.Where(entry => !string.IsNullOrWhiteSpace(entry.Term)).Take(MaximumNames).Select(Describe).ToList();
            if (names.Count > 0)
            {
                text.Append("\n\nThese names and terms are spoken in the recording. When a word sounds like one of them, it is that one, spelled as it is here"
                    + " (what is after \"also heard as\" are the ways it was written wrong): ")
                    .Append(string.Join("; ", names)).Append('.');
            }

            // What the person knows and the AI cannot hear: it is for deciding which words are wrong and what was said, and it does not change what the answer is (the rules are said again, after it: a note
            // that asks for a translation or a summary is not a reason to give one, and the guard that takes the answer word by word would not take it either)
            if (CleanNotes(notes) is { Length: > 0 } told)
            {
                text.Append("\n\nThe person who made this recording tells you more about it (what it is about, who speaks, what is wrong with the words). "
                    + "Go by it when you decide which words are wrong and what was said. It does not change the rules above: keep the words in their order and the lines as they are, "
                    + "add nothing, leave nothing out, and answer with the corrected text only. What they wrote:\n")
                    .Append(told);
            }

            return text.ToString();
        }

        /// <summary>The notes as they are put in the instructions: the lines ended with a line feed, no blank space at either end, no more than <see cref="MaximumNotes"/> characters; empty when there is nothing.</summary>
        public static string CleanNotes(string? notes)
        {
            if (string.IsNullOrWhiteSpace(notes))
                return string.Empty;

            var text = notes.Replace("\r\n", "\n").Replace('\r', '\n').Trim();
            if (text.Length <= MaximumNotes)
                return text;

            // Not through the middle of a pair of surrogates (a letter that is two characters long)
            var length = MaximumNotes;
            if (char.IsHighSurrogate(text[length - 1]))
                length--;
            return text[..length].TrimEnd();
        }

        private static string Describe(GlossaryEntry entry)
        {
            var aliases = entry.Aliases.Where(alias => !string.IsNullOrWhiteSpace(alias)).ToList();
            return aliases.Count == 0 ? entry.Term.Trim() : $"{entry.Term.Trim()} (also heard as {string.Join(", ", aliases.Select(alias => alias.Trim()))})";
        }

        /// <summary>
        /// Two short examples of what is wrong and how it is put right, in the language (English, Ukrainian or Russian; any other language is shown the English ones): the model reads them once and goes by
        /// them. In every one the words that are changed are of the kind the guard takes: a letter or two of the word, not another word.
        /// </summary>
        public static IReadOnlyList<(string Wrong, string Right)> Examples(string languageCode) => languageCode.Trim().ToLowerInvariant() switch
        {
            "uk" or "ua" =>
            [
                ("Вчора ми ходили в ліс по гриби,\nі тато знашов дуже великого білого", "Вчора ми ходили в ліс по гриби,\nі тато знайшов дуже великого білого"),
                ("Сонце світило яскраво, і діти купалися в ріци,\nпоки бабуся готувала обід", "Сонце світило яскраво, і діти купалися в річці,\nпоки бабуся готувала обід"),
            ],
            "ru" =>
            [
                ("Вчера мы ходили в лес за грибами,\nи папа нашол очень большой белый гриб", "Вчера мы ходили в лес за грибами,\nи папа нашел очень большой белый гриб"),
                ("Дети купались в речке,\nпока бабушка готовила абед", "Дети купались в речке,\nпока бабушка готовила обед"),
            ],
            _ =>
            [
                ("Mum said we should bring the cake to grandma Kate on Sundae,\nbecause she has not seen the childern for a weak", "Mum said we should bring the cake to grandma Kate on Sunday,\nbecause she has not seen the children for a week"),
                ("The wether was lovely and we swam in the see\nuntil the sun went down", "The weather was lovely and we swam in the sea\nuntil the sun went down"),
            ],
        };
    }
}
