namespace PhotoLiker.VoiceOver
{
    /// <summary>
    /// What a person does to the lines of a script by hand: writes one, takes one away, cuts one in two, joins two, moves it in time. A script that was not heard (a video with no sound, or a text the person wrote or got
    /// as subtitles) is made of these. The lines are kept in the order of their start; lines may overlap (the voice track says one after another what overlaps, see <see cref="VoiceTrack"/>).
    /// </summary>
    public static class ScriptEditor
    {
        /// <summary>The length of a line that is added, in seconds.</summary>
        public const double NewLineSeconds = 2.0;

        /// <summary>The silence between the line that is added and the one it follows, in seconds.</summary>
        public const double NewLineGapSeconds = 0.2;

        /// <summary>The shortest a line is made when it is cut, or when its end is moved, in seconds.</summary>
        public const double MinimumSeconds = 0.1;

        /// <summary>A script with no lines and one speaker, in the language the person says the text will be in.</summary>
        public static Script NewByHand(string? language) => new() { Language = (language ?? string.Empty).Trim().ToLowerInvariant(), Speakers = [new ScriptSpeaker { Number = 0 }] };

        /// <summary>
        /// A script of subtitles: a line for each cue, said by the first speaker. The speakers of <paramref name="speakers"/> (their names and voices) are kept when the person had some, so that replacing the lines
        /// does not lose them.
        /// </summary>
        public static Script FromCues(IEnumerable<Cue> cues, string? language, IEnumerable<ScriptSpeaker>? speakers = null)
        {
            var script = NewByHand(language);
            if (speakers is not null && speakers.Any())
                script.Speakers = [.. speakers.Select(s => new ScriptSpeaker { Number = s.Number, Name = s.Name, Voice = s.Voice })];

            script.Lines.AddRange(cues.Select(c => new ScriptLine { Start = c.Start, End = c.End, Speaker = script.Speakers[0].Number, Text = c.Text }));
            return script;
        }

        /// <summary>
        /// Adds an empty line after the line <paramref name="after"/> (after the last one when it is not a line of the script), by the same speaker, <see cref="NewLineSeconds"/> long, a little after the line it follows and
        /// not past the end of the video (<paramref name="videoSeconds"/>, 0 when it is not known): when there is no room it is laid back over the end of the line before, which is allowed, but not before that
        /// line begins (the line stays after the one it was added after). Returns the place of the new line.
        /// </summary>
        public static int Add(Script script, int after, double videoSeconds)
        {
            var anchorIndex = after >= 0 && after < script.Lines.Count ? after : script.Lines.Count - 1;
            var anchor = anchorIndex >= 0 ? script.Lines[anchorIndex] : null;

            var start = anchor is null ? 0 : anchor.End + NewLineGapSeconds;
            var end = start + NewLineSeconds;
            if (videoSeconds > 0 && end > videoSeconds && videoSeconds > (anchor?.Start ?? 0) + MinimumSeconds)
            {
                end = videoSeconds;
                start = Math.Max(anchor?.Start ?? 0, Math.Min(start, end - NewLineSeconds));
            }

            var line = new ScriptLine { Start = start, End = end, Speaker = anchor?.Speaker ?? script.Speakers.FirstOrDefault()?.Number ?? 0 };
            script.SpeakerOf(line.Speaker);
            script.Lines.Insert(anchorIndex + 1, line);
            SortByStart(script);
            return script.Lines.IndexOf(line);
        }

        /// <summary>Takes the line away. Returns the place of the line that is next to it now (the one after it, or the last), -1 when there is none left.</summary>
        public static int Delete(Script script, int index)
        {
            if (index < 0 || index >= script.Lines.Count)
                return -1;

            script.Lines.RemoveAt(index);
            return script.Lines.Count == 0 ? -1 : Math.Min(index, script.Lines.Count - 1);
        }

        /// <summary>
        /// Cuts a line in two where the person's cursor is: <paramref name="caret"/> is a place in the text of the line (<paramref name="inSpoken"/>: in what the voice says, when that is not the same), -1 for the
        /// word nearest the middle. The time is shared by the letters on each side (neither part is less than a tenth of the line). The other text of the line (the one the cursor is not in), and the translations, are
        /// cut at the word that is as far into them. Both parts have the speaker of the line. Returns the place of the second part.
        /// </summary>
        public static int Split(Script script, int index, bool inSpoken, int caret)
        {
            var line = script.Lines[index];
            var spoken = inSpoken && !string.IsNullOrWhiteSpace(line.Spoken);
            var basis = spoken ? line.Spoken : line.Text;
            var cut = caret >= 0 && caret <= basis.Length ? caret : NearestSpace(basis, basis.Length / 2);
            var share = Math.Clamp(Letters(basis[..cut]) / (double)Math.Max(1, Letters(basis)), 0.1, 0.9);

            var (firstOwn, secondOwn) = (basis[..cut].Trim(), basis[cut..].Trim());
            var (firstOther, secondOther) = CutAtShare(spoken ? line.Text : line.Spoken, share);
            var second = new ScriptLine
            {
                Speaker = line.Speaker,
                Start = line.Start + (line.End - line.Start) * share,
                End = line.End,
                Text = spoken ? secondOther : secondOwn,
                Spoken = spoken ? secondOwn : secondOther,
            };

            if (line.OtherSpoken is { Count: > 0 } aside)
            {
                second.OtherSpoken = [];
                foreach (var key in aside.Keys.ToList())
                {
                    var (first, rest) = CutAtShare(aside[key], share);
                    aside[key] = first;
                    second.OtherSpoken[key] = rest;
                }
            }

            line.End = second.Start;
            line.Text = spoken ? firstOther : firstOwn;
            line.Spoken = spoken ? firstOwn : firstOther;
            script.Lines.Insert(index + 1, second);
            return index + 1;
        }

        /// <summary>
        /// Joins the line with the one after it: the texts one after the other, from the start of the first to the end of the later of the two, said by the speaker of the first. When one of them has a translation
        /// and the other has none, what the voice says of the other (its text) is taken as it is. False when there is no line after it.
        /// </summary>
        public static bool Merge(Script script, int index)
        {
            if (index < 0 || index + 1 >= script.Lines.Count)
                return false;

            var first = script.Lines[index];
            var next = script.Lines[index + 1];
            var anySpoken = !string.IsNullOrWhiteSpace(first.Spoken) || !string.IsNullOrWhiteSpace(next.Spoken);
            var spoken = anySpoken ? Join(first.ToSay, next.ToSay) : string.Empty;

            if (first.OtherSpoken is { } aside)
            {
                foreach (var key in aside.Keys.ToList())
                {
                    if (next.OtherSpoken is not null && next.OtherSpoken.TryGetValue(key, out var more))
                        aside[key] = Join(aside[key], more);
                    else
                        aside.Remove(key); // the other line has none in this language: half a translation is not kept
                }

                if (aside.Count == 0)
                    first.OtherSpoken = null;
            }

            first.Text = Join(first.Text, next.Text);
            first.Spoken = spoken;
            first.End = Math.Max(first.End, next.End);
            script.Lines.RemoveAt(index + 1);
            return true;
        }

        /// <summary>Moves the start of the line. When it goes past the end, the end goes with it (the line keeps its length).</summary>
        public static void SetStart(Script script, int index, double start)
        {
            var line = script.Lines[index];
            var length = Math.Max(MinimumSeconds, line.End - line.Start);
            line.Start = Math.Max(0, start);
            if (line.Start >= line.End)
                line.End = line.Start + length;
        }

        /// <summary>Moves the end of the line; false (and nothing is changed) when it would be at or before the start.</summary>
        public static bool SetEnd(Script script, int index, double end)
        {
            var line = script.Lines[index];
            if (end <= line.Start)
                return false;

            line.End = end;
            return true;
        }

        /// <summary>Puts the lines in the order of their start (lines that start together stay as they are). Returns whether anything moved.</summary>
        public static bool SortByStart(Script script)
        {
            var sorted = script.Lines.OrderBy(l => l.Start).ToList();
            if (sorted.SequenceEqual(script.Lines))
                return false;

            script.Lines.Clear();
            script.Lines.AddRange(sorted);
            return true;
        }

        /// <summary>For each line, whether it starts before an earlier line has ended (the two are laid over each other).</summary>
        public static IReadOnlyList<bool> Overlapping(Script script)
        {
            var result = new List<bool>(script.Lines.Count);
            var latest = double.NegativeInfinity;
            foreach (var line in script.Lines)
            {
                result.Add(line.Start < latest - 0.001);
                latest = Math.Max(latest, line.End);
            }

            return result;
        }

        private static string Join(string first, string second) => string.Join(' ', new[] { first.Trim(), second.Trim() }.Where(s => s.Length > 0));

        private static int Letters(string text) => text.Count(char.IsLetterOrDigit);

        // The place of the space nearest to a position, the end of the text when there is none
        private static int NearestSpace(string text, int position)
        {
            var best = -1;
            for (var i = 0; i < text.Length; i++)
            {
                if (char.IsWhiteSpace(text[i]) && (best < 0 || Math.Abs(i - position) < Math.Abs(best - position)))
                    best = i;
            }

            return best < 0 ? text.Length : best;
        }

        // A text cut at the space where the letters before it are the nearest to this share of all of them
        private static (string First, string Second) CutAtShare(string text, double share)
        {
            if (string.IsNullOrWhiteSpace(text))
                return (string.Empty, string.Empty);

            var total = Math.Max(1, Letters(text));
            var best = text.Length;
            var distance = double.MaxValue;
            for (var i = 0; i < text.Length; i++)
            {
                if (!char.IsWhiteSpace(text[i]))
                    continue;

                var gap = Math.Abs(Letters(text[..i]) / (double)total - share);
                if (gap < distance)
                {
                    distance = gap;
                    best = i;
                }
            }

            return (text[..best].Trim(), text[best..].Trim());
        }
    }
}
