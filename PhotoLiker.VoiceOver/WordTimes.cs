namespace PhotoLiker.VoiceOver
{
    /// <summary>
    /// The times of the words made true to the sound. Whisper's words follow each other without a gap (each ends where the next begins), so a pause is added to the word before it, and the first word after a pause
    /// seems to begin at the end of the one before: the new voice would then be put a second too early. Here every word begins where the sound of it begins and ends where the sound of it ends, found from the loudness of
    /// each hundredth of a second: what is much louder than the quiet of the recording is speech.
    /// </summary>
    public static class WordTimes
    {
        private const double FrameSeconds = 0.01;
        private const double BridgeSeconds = 0.08; // a gap this short between two sounds is inside a word
        private const double MinSoundSeconds = 0.04; // a sound this short is a click, not speech
        private const double TailSeconds = 0.05; // what is left after the last loud frame of a word (the end of a sound fades)
        private const double LookAheadSeconds = 1.5; // a word in the quiet is looked for in the sound this far ahead
        private const int ChainFrames = 25; // two sounds this close (a quarter of a second) are one word

        /// <summary>
        /// Moves the start of each word to where its sound begins and its end to where its sound ends, inside the time Whisper gave it. A word with no sound in its time, or a recording that has no clear difference between
        /// speech and quiet (all noise, or all one level), is left as it was.
        /// </summary>
        public static void Tighten(Transcript transcript, Pcm sound)
        {
            var voiced = Voiced(sound);
            if (voiced is null)
                return;

            var found = new bool[transcript.Words.Count];
            for (var i = 0; i < transcript.Words.Count; i++)
            {
                var word = transcript.Words[i];
                var first = (int)Math.Ceiling(word.Start / FrameSeconds - 1e-9);
                var last = (int)Math.Floor(word.End / FrameSeconds - 1e-9);
                first = Math.Clamp(first, 0, voiced.Length - 1);
                last = Math.Clamp(last, 0, voiced.Length - 1);
                var begin = Array.FindIndex(voiced, first, Math.Max(0, last - first + 1), v => v);
                if (begin < 0)
                    continue;

                // The sound of the word is the run of sound that begins where it begins (and the runs that follow within a short pause): the sound at the other end of its time, if there is any, is the next word's
                var end = begin;
                for (var f = begin + 1; f <= last; f++)
                {
                    if (!voiced[f])
                        continue;
                    if (f - end - 1 > ChainFrames)
                        break;
                    end = f;
                }

                var start = Math.Max(word.Start, begin * FrameSeconds);
                var stop = Math.Min(word.End, (end + 1) * FrameSeconds + TailSeconds);
                if (stop - start < MinSoundSeconds)
                    continue;

                transcript.Words[i] = word with { Start = start, End = stop };
                found[i] = true;
            }

            // Words that the model put in the quiet before the sound they belong to (the first words after a pause often are) are moved to where the sound begins; a run of them is shared out, by the length of
            // the words, over the time from there to the next word that is in its sound (or one after the other, as long as each was, when there is none)
            var n = transcript.Words.Count;
            for (var i = 0; i < n;)
            {
                if (found[i])
                {
                    i++;
                    continue;
                }

                var j = i;
                while (j < n && !found[j])
                    j++;

                var from = Math.Clamp((int)Math.Ceiling(transcript.Words[i].Start / FrameSeconds - 1e-9), 0, voiced.Length - 1);
                var onsetFrame = Array.FindIndex(voiced, from, Math.Min(voiced.Length - from, (int)(LookAheadSeconds / FrameSeconds)), v => v);
                var onset = onsetFrame * FrameSeconds;
                var limit = j < n ? transcript.Words[j].Start : double.PositiveInfinity;
                if (onsetFrame >= 0 && limit - onset >= MinSoundSeconds * (j - i))
                {
                    var total = (double)Enumerable.Range(i, j - i).Sum(k => Math.Max(1, transcript.Words[k].Text.Length));
                    var at = onset;
                    for (var k = i; k < j; k++)
                    {
                        var word = transcript.Words[k];
                        var length = double.IsPositiveInfinity(limit) ? Math.Max(word.End - word.Start, MinSoundSeconds) : (limit - onset) * Math.Max(1, word.Text.Length) / total;
                        transcript.Words[k] = word with { Start = at, End = at + length };
                        at += length;
                    }
                }

                i = j;
            }
        }

        /// <summary>
        /// The same for the lines of a script: a line begins where its sound begins and ends where its sound ends (sounds within a pause of a sentence are one line). The words of a line that the model put in the quiet
        /// before the sound do not make a line begin early: the first sound inside the time of the line is where it begins.
        /// </summary>
        public static void TightenLines(Script script, Pcm sound)
        {
            var voiced = Voiced(sound);
            if (voiced is null)
                return;

            foreach (var line in script.Lines)
            {
                var first = Math.Clamp((int)Math.Ceiling(line.Start / FrameSeconds - 1e-9), 0, voiced.Length - 1);
                var last = Math.Clamp((int)Math.Floor(line.End / FrameSeconds - 1e-9), 0, voiced.Length - 1);
                var begin = Array.FindIndex(voiced, first, Math.Max(0, last - first + 1), v => v);
                if (begin < 0)
                    continue;

                var end = begin;
                for (var f = begin + 1; f <= last; f++)
                {
                    if (!voiced[f])
                        continue;
                    if (f - end - 1 > (int)(ScriptBuilder.LineGapSeconds / FrameSeconds))
                        break;
                    end = f;
                }

                var start = Math.Max(line.Start, begin * FrameSeconds);
                var stop = Math.Min(line.End, (end + 1) * FrameSeconds + TailSeconds);
                if (stop - start >= MinSoundSeconds)
                {
                    line.Start = start;
                    line.End = stop;
                }
            }
        }

        /// <summary>For each hundredth of a second: is there speech. Null when the sound has no clear difference between speech and quiet.</summary>
        internal static bool[]? Voiced(Pcm sound)
        {
            var frame = (int)(sound.SampleRate * FrameSeconds);
            var frames = sound.Samples.Length / frame;
            if (frame <= 0 || frames < 20)
                return null;

            var level = new double[frames];
            for (var f = 0; f < frames; f++)
            {
                double sum = 0;
                for (var s = f * frame; s < (f + 1) * frame; s++)
                    sum += sound.Samples[s] * sound.Samples[s];
                level[f] = 20 * Math.Log10(Math.Sqrt(sum / frame) + 1e-6);
            }

            var sorted = (double[])level.Clone();
            Array.Sort(sorted);
            var quiet = sorted[(int)(frames * 0.10)];
            var loud = sorted[(int)(frames * 0.90)];
            if (loud - quiet < 12)
                return null;

            var threshold = quiet + Math.Max(6, 0.3 * (loud - quiet));
            var voiced = level.Select(l => l > threshold).ToArray();

            // A short gap inside a sound is part of it; a short sound by itself is not speech
            var bridge = (int)(BridgeSeconds / FrameSeconds);
            var gap = 0;
            for (var f = 0; f < frames; f++)
            {
                if (voiced[f])
                {
                    if (gap > 0 && gap <= bridge && f - gap > 0 && voiced[f - gap - 1])
                    {
                        for (var g = f - gap; g < f; g++)
                            voiced[g] = true;
                    }

                    gap = 0;
                }
                else
                {
                    gap++;
                }
            }

            var minimum = (int)(MinSoundSeconds / FrameSeconds);
            for (var f = 0; f < frames;)
            {
                if (!voiced[f])
                {
                    f++;
                    continue;
                }

                var end = f;
                while (end < frames && voiced[end])
                    end++;
                if (end - f < minimum)
                {
                    for (var g = f; g < end; g++)
                        voiced[g] = false;
                }

                f = end;
            }

            return voiced;
        }
    }
}
