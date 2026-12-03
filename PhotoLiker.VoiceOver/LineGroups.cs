namespace PhotoLiker.VoiceOver
{
    /// <summary>Lines of one speaker that follow each other and are said by the voice in one go: the lines <see cref="First"/> to <see cref="Last"/> of the script (a line that is said alone is a group of one).</summary>
    public sealed record LineGroup(int First, int Last)
    {
        public int Count => Last - First + 1;
    }

    /// <summary>
    /// Which lines of a script are said in one go. A voice that says each line by itself says each as a finished sentence (its tone falls and starts afresh at every line), and a story told in short lines
    /// sounds chopped; a speech service of the Internet reads a longer text as one story, with the tone going on from a line to the next. So a run of lines of the same speaker that follow each other
    /// closely is sent as one text, and the sound that comes back is cut into the lines again (see <see cref="GroupCutter"/>), each of which is put where its own line begins.
    /// </summary>
    public static class LineGroups
    {
        /// <summary>The most silence, in seconds, between two lines of the same speaker that are still one story (a longer one is a new paragraph).</summary>
        public const double MaxGapSeconds = 2.0;

        /// <summary>The most lines in a group: a long text is a long time for a service to keep its tone, and a long sound is harder to cut right.</summary>
        public const int MaxLines = 8;

        /// <summary>
        /// The groups of a script, in order, which together hold every line once. A line with nothing to say is a group of its own (it breaks the story). With <paramref name="maxCharacters"/> of 0 (an engine that
        /// says a line alone anyway) every line is a group of one; a line longer than the limit is a group of one too.
        /// </summary>
        public static IReadOnlyList<LineGroup> Of(Script script, int maxCharacters)
        {
            var groups = new List<LineGroup>();
            var start = -1;
            var length = 0;
            for (var i = 0; i < script.Lines.Count; i++)
            {
                var text = Clean(script.Lines[i].ToSay);
                if (text.Length == 0)
                {
                    Close(i - 1);
                    groups.Add(new LineGroup(i, i));
                    continue;
                }

                if (start >= 0 && maxCharacters > 0 && i - start < MaxLines && length + 1 + text.Length <= maxCharacters && Follows(script.Lines[i - 1], script.Lines[i]))
                {
                    length += 1 + text.Length;
                    continue;
                }

                Close(i - 1);
                start = i;
                length = text.Length;
            }

            Close(script.Lines.Count - 1);
            return groups;

            void Close(int last)
            {
                if (start >= 0)
                    groups.Add(new LineGroup(start, last));
                start = -1;
                length = 0;
            }
        }

        /// <summary>The group the line is in.</summary>
        public static LineGroup Containing(Script script, int line, int maxCharacters) =>
            Of(script, maxCharacters).FirstOrDefault(g => line >= g.First && line <= g.Last) ?? new LineGroup(line, line);

        /// <summary>The text the voice is given for a group: its lines, each as it is said, with a space between.</summary>
        public static string TextOf(Script script, LineGroup group) =>
            string.Join(' ', Enumerable.Range(group.First, group.Count).Select(i => Clean(script.Lines[i].ToSay)));

        /// <summary>The text of one line of a group as the voice is given it (the same for every line of a script that is not read in groups).</summary>
        public static string Clean(string text) => string.Join(' ', text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

        // The next line is a part of the story of the line before it: the same speaker, with no long silence between
        private static bool Follows(ScriptLine before, ScriptLine next) => before.Speaker == next.Speaker && next.Start - before.End <= MaxGapSeconds;
    }
}
