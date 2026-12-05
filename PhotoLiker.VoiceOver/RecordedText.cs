using System.Text;

namespace PhotoLiker.VoiceOver
{
    /// <summary>What was said in the recordings: the words of all the pieces in the time of the video, and where they go in the script.</summary>
    /// <param name="Words">The words with their places in the video (seconds), in the order of the video.</param>
    /// <param name="Pieces">How many recordings were read.</param>
    /// <param name="Language">The language the speech recognition says the person spoke in ("en"); "" when it did not say.</param>
    public sealed record RecordedSpeech(IReadOnlyList<Word> Words, int Pieces, string Language = "");

    /// <summary>
    /// Puts the words that the person said into the microphone (the recordings, see <see cref="RecordingFiles"/>) on the lines of the script, into <see cref="ScriptLine.Recorded"/>: every word is on the line
    /// whose time it is said in. Nothing of the other columns is touched.
    /// </summary>
    public static class RecordedText
    {
        /// <summary>
        /// The words of the pieces as one speech in the order of the video. A piece that was recorded later covers what it reaches of the pieces before it (the same as when FilmCraft lays them on the timeline): a
        /// sentence that was said again by going back to it is there once, as it was said the second time.
        /// </summary>
        /// <param name="inOrderMade">The pieces in the order they were made, each with the words that were heard in it (their times are the video's already).</param>
        public static IReadOnlyList<Word> Combine(IEnumerable<(RecordedPart Part, IReadOnlyList<Word> Words)> inOrderMade)
        {
            var kept = new List<Word>();
            foreach (var (part, words) in inOrderMade)
            {
                kept.RemoveAll(w => Middle(w) >= part.Start && Middle(w) < part.End);
                kept.AddRange(words);
            }

            return [.. kept.OrderBy(w => w.Start).ThenBy(w => w.End)];
        }

        /// <summary>
        /// The words are put on the lines: each on the line it is said in (the first of them, when lines overlap), or, when it is said where no line is (between two lines, before the first, after the last),
        /// on the nearest one, so that nothing that was said is lost. What the lines held in <see cref="ScriptLine.Recorded"/> before is replaced. Returns how many lines have words now.
        /// </summary>
        public static int Lay(Script script, IReadOnlyList<Word> words)
        {
            var texts = new StringBuilder?[script.Lines.Count];
            foreach (var word in words.OrderBy(w => w.Start).ThenBy(w => w.End))
            {
                if (string.IsNullOrWhiteSpace(word.Text))
                    continue;

                var line = LineOf(script.Lines, Middle(word));
                if (line < 0)
                    continue;

                var text = texts[line] ??= new StringBuilder();
                if (text.Length > 0)
                    text.Append(' ');
                text.Append(word.Text.Trim());
            }

            var count = 0;
            for (var i = 0; i < script.Lines.Count; i++)
            {
                script.Lines[i].Recorded = texts[i]?.ToString() ?? string.Empty;
                if (texts[i] is not null)
                    count++;
            }

            return count;
        }

        /// <summary>The line a moment of the video belongs to: the first line that it is in, else the nearest one; -1 when there are no lines.</summary>
        internal static int LineOf(IReadOnlyList<ScriptLine> lines, double at)
        {
            for (var i = 0; i < lines.Count; i++)
            {
                if (at >= lines[i].Start && at < lines[i].End)
                    return i;
            }

            var best = -1;
            var distance = double.MaxValue;
            for (var i = 0; i < lines.Count; i++)
            {
                var away = at < lines[i].Start ? lines[i].Start - at : at - lines[i].End;
                if (away < distance)
                {
                    best = i;
                    distance = away;
                }
            }

            return best;
        }

        private static double Middle(Word word) => (word.Start + word.End) / 2;
    }
}
