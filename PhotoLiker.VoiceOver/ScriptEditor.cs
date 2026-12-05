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
        /// A script of subtitles that tell who speaks: a line for each cue by its speaker, the speakers named as the file names them. The voices of the speakers of <paramref name="speakers"/> are kept for the
        /// same numbers (and the names, where the file names none), so that replacing the lines does not lose what the person chose.
        /// </summary>
        public static Script FromSpokenCues(SubtitleSpeakers cues, string? language, IEnumerable<ScriptSpeaker>? speakers = null)
        {
            var kept = (speakers ?? []).ToDictionary(s => s.Number);
            var script = NewByHand(language);
            script.Speakers = [.. cues.Names.Select((name, number) => new ScriptSpeaker
            {
                Number = number,
                Name = name ?? (kept.TryGetValue(number, out var old) ? old.Name : string.Empty),
                Voice = kept.TryGetValue(number, out var before) ? before.Voice : string.Empty,
            })];
            script.Lines.AddRange(cues.Cues.Select(c => new ScriptLine { Start = c.Start, End = c.End, Speaker = c.Speaker, Text = c.Text }));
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
            var (firstRecorded, secondRecorded) = CutAtShare(line.Recorded, share);
            var second = new ScriptLine
            {
                Speaker = line.Speaker,
                Start = line.Start + (line.End - line.Start) * share,
                End = line.End,
                Text = spoken ? secondOther : secondOwn,
                Spoken = spoken ? secondOwn : secondOther,
                Recorded = secondRecorded,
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
            line.Recorded = firstRecorded;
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
            first.Recorded = Join(first.Recorded, next.Recorded);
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

        // ── Several lines at once ───────────────────────────────────────────

        /// <summary>The longest silence between two lines that are laid over a time (<see cref="Spread"/>), in seconds.</summary>
        public const double MaximumGapSeconds = 10.0;

        /// <summary>
        /// When each of the texts is said if they are laid one after the other from <paramref name="from"/> to <paramref name="to"/> with <paramref name="gap"/> between them: the time that is left after the gaps is shared
        /// by the length of the texts (their letters), or equally. None is shorter than <see cref="MinimumSeconds"/>; when the room is too small for that the gaps are made smaller, and then the lines.
        /// </summary>
        public static IReadOnlyList<(double Start, double End)> Times(IReadOnlyList<string> texts, double from, double to, double gap, bool byLetters = true)
        {
            var count = texts.Count;
            if (count == 0)
                return [];

            var total = Math.Max(0, to - from);
            gap = Math.Clamp(gap, 0, MaximumGapSeconds);
            if (count > 1 && gap * (count - 1) > total - count * MinimumSeconds)
                gap = Math.Max(0, (total - count * MinimumSeconds) / (count - 1)); // the room is small: the silences give way first

            var room = Math.Max(0, total - gap * (count - 1));
            var weights = texts.Select(t => byLetters ? Math.Max(1, Letters(t)) : 1.0).ToArray();
            var lengths = SharedByWeight(room, weights);

            var result = new List<(double, double)>(count);
            var at = from;
            for (var i = 0; i < count; i++)
            {
                result.Add((at, at + lengths[i]));
                at += lengths[i] + gap;
            }

            return result;
        }

        // The room shared by the weights, none less than the least a line can be (the ones below it are given that, and the rest is shared by the others)
        private static double[] SharedByWeight(double room, double[] weights)
        {
            var lengths = new double[weights.Length];
            var fixedOnes = new bool[weights.Length];
            var left = room;
            for (var round = 0; round < weights.Length; round++)
            {
                var open = Enumerable.Range(0, weights.Length).Where(i => !fixedOnes[i]).ToList();
                if (open.Count == 0)
                    break;

                var sum = open.Sum(i => weights[i]);
                var again = false;
                foreach (var i in open)
                {
                    lengths[i] = left * weights[i] / sum;
                    if (lengths[i] < MinimumSeconds && room >= weights.Length * MinimumSeconds)
                    {
                        lengths[i] = MinimumSeconds;
                        fixedOnes[i] = true;
                        left -= MinimumSeconds;
                        again = true;
                    }
                }

                if (!again)
                    break;
            }

            return lengths;
        }

        /// <summary>
        /// Lays the texts as lines of the speaker one after the other from <paramref name="from"/> to <paramref name="to"/> (see <see cref="Times"/>). The lines that were there are taken away first when
        /// <paramref name="replace"/> is set. Returns the place of the first new line.
        /// </summary>
        public static int Spread(Script script, IReadOnlyList<string> texts, int speaker, double from, double to, double gap, bool byLetters, bool replace)
        {
            if (replace)
                script.Lines.Clear();

            script.SpeakerOf(speaker);
            var times = Times(texts, from, to, gap, byLetters);
            var made = new List<ScriptLine>();
            for (var i = 0; i < texts.Count; i++)
                made.Add(new ScriptLine { Start = times[i].Start, End = times[i].End, Speaker = speaker, Text = texts[i] });

            script.Lines.AddRange(made);
            SortByStart(script);
            return made.Count == 0 ? -1 : script.Lines.IndexOf(made[0]);
        }

        /// <summary>
        /// Lays the lines at these places one after the other over a time again (see <see cref="Times"/>), by the length of what they say or equally; the lines keep their order. False when there are none, or fewer
        /// than the room allows.
        /// </summary>
        public static bool Respread(Script script, IReadOnlyList<int> indices, double from, double to, double gap, bool byLetters)
        {
            var picked = Valid(script, indices);
            if (picked.Count == 0 || to <= from)
                return false;

            var times = Times([.. picked.Select(i => script.Lines[i].ToSay)], from, to, gap, byLetters);
            for (var k = 0; k < picked.Count; k++)
            {
                script.Lines[picked[k]].Start = times[k].Start;
                script.Lines[picked[k]].End = times[k].End;
            }

            return true;
        }

        /// <summary>Moves the lines at these places by <paramref name="seconds"/> (earlier when it is less than nothing), not before the start of the video: the lines stop where the first of them would. Returns how much they were moved.</summary>
        public static double Shift(Script script, IReadOnlyList<int> indices, double seconds)
        {
            var picked = Valid(script, indices);
            if (picked.Count == 0)
                return 0;

            var moved = Math.Max(seconds, -picked.Min(i => script.Lines[i].Start));
            foreach (var i in picked)
            {
                script.Lines[i].Start += moved;
                script.Lines[i].End += moved;
            }

            return moved;
        }

        /// <summary>
        /// Fits the lines at these places to a new time, keeping the spaces between them in proportion: the first of them starts at <paramref name="start"/> and the last of them ends at <paramref name="end"/>. It is what mends
        /// subtitles that drift out of step with the video. False when they have no length to stretch, or the new end is not after the new start.
        /// </summary>
        public static bool Stretch(Script script, IReadOnlyList<int> indices, double start, double end)
        {
            var picked = Valid(script, indices);
            if (picked.Count == 0 || end <= start || start < 0)
                return false;

            var from = picked.Min(i => script.Lines[i].Start);
            var to = picked.Max(i => script.Lines[i].End);
            if (to - from < 0.001)
                return false;

            var scale = (end - start) / (to - from);
            foreach (var i in picked)
            {
                var line = script.Lines[i];
                var (s, e) = (start + (line.Start - from) * scale, start + (line.End - from) * scale);
                line.Start = s;
                line.End = Math.Max(e, s + MinimumSeconds);
            }

            return true;
        }

        /// <summary>The places that are lines of the script, each once, in order.</summary>
        private static List<int> Valid(Script script, IReadOnlyList<int> indices) => [.. indices.Where(i => i >= 0 && i < script.Lines.Count).Distinct().Order()];

        /// <summary>Takes the lines at these places away. Returns the place of the line that is next to the first of them now (the one after it, or the last), -1 when none is left.</summary>
        public static int DeleteMany(Script script, IReadOnlyList<int> indices)
        {
            var picked = Valid(script, indices);
            if (picked.Count == 0)
                return -1;

            foreach (var i in Enumerable.Reverse(picked))
                script.Lines.RemoveAt(i);

            return script.Lines.Count == 0 ? -1 : Math.Min(picked[0], script.Lines.Count - 1);
        }

        /// <summary>Joins the lines from <paramref name="first"/> to <paramref name="last"/> into the first (see <see cref="Merge"/>). False when there is nothing to join.</summary>
        public static bool MergeRange(Script script, int first, int last)
        {
            if (first < 0 || last >= script.Lines.Count || last <= first)
                return false;

            for (var i = first; i < last; i++)
                Merge(script, first);
            return true;
        }

        /// <summary>
        /// Adds an empty line that starts at a time (the place of the video that the person is at), <see cref="NewLineSeconds"/> long or as long as the video leaves, said by the speaker of the line that is said at that
        /// time (the first one else). Returns the place of the new line.
        /// </summary>
        public static int AddAt(Script script, double start, double videoSeconds)
        {
            start = Math.Max(0, start);
            var end = start + NewLineSeconds;
            if (videoSeconds > start + MinimumSeconds && end > videoSeconds)
                end = videoSeconds;

            var before = script.Lines.LastOrDefault(l => l.Start <= start);
            var line = new ScriptLine { Start = start, End = end, Speaker = before?.Speaker ?? script.Speakers.FirstOrDefault()?.Number ?? 0 };
            script.SpeakerOf(line.Speaker);
            var at = script.Lines.FindLastIndex(l => l.Start <= start) + 1;
            script.Lines.Insert(at, line);
            return at;
        }

        // ── Speakers ────────────────────────────────────────────────────────

        /// <summary>Adds a speaker (the next number, with no name and the voice the program chooses). Returns it.</summary>
        public static ScriptSpeaker AddSpeaker(Script script)
        {
            var speaker = new ScriptSpeaker { Number = script.Speakers.Count == 0 ? 0 : script.Speakers.Max(s => s.Number) + 1 };
            script.Speakers.Add(speaker);
            return speaker;
        }

        /// <summary>Takes a speaker away. False (and nothing is changed) when a line is said by them, or they are the only one.</summary>
        public static bool RemoveSpeaker(Script script, int number)
        {
            if (script.Speakers.Count <= 1 || script.Lines.Any(l => l.Speaker == number))
                return false;

            return script.Speakers.RemoveAll(s => s.Number == number) > 0;
        }

        /// <summary>Makes the lines at these places the speaker's (the speaker is made when the script has none by that number). Returns how many were changed.</summary>
        public static int SetSpeaker(Script script, IReadOnlyList<int> indices, int speaker)
        {
            script.SpeakerOf(speaker);
            var changed = 0;
            foreach (var i in Valid(script, indices))
            {
                if (script.Lines[i].Speaker != speaker)
                {
                    script.Lines[i].Speaker = speaker;
                    changed++;
                }
            }

            return changed;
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
