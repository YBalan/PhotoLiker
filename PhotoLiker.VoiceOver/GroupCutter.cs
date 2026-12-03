namespace PhotoLiker.VoiceOver
{
    /// <summary>
    /// Cuts the sound of a text that was said in one go back into the lines it was made of (see <see cref="LineGroups"/>). Nothing in the sound says where a line ended, so the places are found from two things:
    /// where the voice paused (a full stop, a comma, a breath) and how far into the text each line ends (the share of its letters, since a voice goes through letters at about the same pace). The cuts are the
    /// pauses that fit these best, taken together, one after the other; where there is no pause at the place (a line that stops in the middle of a sentence), the quietest moment near it is the cut. When the pieces
    /// it makes do not have the lengths that their texts ask for, the cut is not trusted and the answer is null: the lines are then said one by one.
    /// </summary>
    public static class GroupCutter
    {
        private const double FrameSeconds = 0.01;
        private const double MinGapSeconds = 0.05;
        private const double MinPieceSeconds = 0.2;
        private const double FadeSeconds = 0.006;
        private const double ReachSeconds = 0.3;
        private const double MinLettersPerSecond = 2.5;
        private const double MaxLettersPerSecond = 40;

        /// <summary>
        /// The pieces of <paramref name="samples"/>, one for each of <paramref name="texts"/> in order, which together are the whole sound (no sample is lost); null when the pieces cannot be told
        /// with enough trust.
        /// </summary>
        public static IReadOnlyList<float[]>? Cut(float[] samples, int sampleRate, IReadOnlyList<string> texts)
        {
            if (texts.Count == 0)
                return null;
            if (texts.Count == 1)
                return [samples];

            var hop = Math.Max(1, (int)(sampleRate * FrameSeconds));
            var frames = samples.Length / hop;
            if (frames < 5 * texts.Count)
                return null;

            // How loud each moment is, and how loud the voice is when it speaks
            var loud = new float[frames];
            for (var f = 0; f < frames; f++)
            {
                double sum = 0;
                for (var s = f * hop; s < (f + 1) * hop; s++)
                    sum += (double)samples[s] * samples[s];
                loud[f] = (float)Math.Sqrt(sum / hop);
            }

            var ordered = loud.Order().ToArray();
            var level = ordered[(int)(0.9 * (frames - 1))];
            if (level < 0.005f)
                return null;

            var quiet = Math.Max(0.002f, level * 0.06f);
            var spanStart = Array.FindIndex(loud, v => v >= quiet);
            var spanEnd = Array.FindLastIndex(loud, v => v >= quiet) + 1;
            if (spanStart < 0 || spanEnd - spanStart < 5 * texts.Count)
                return null;

            var span = spanEnd - spanStart;
            var weights = texts.Select(Weight).ToArray();
            var tails = texts.Select(TrailingPause).ToArray();
            var total = weights.Sum() + tails.Take(texts.Count - 1).Sum();

            // A voice goes through some 10 to 20 letters a second; a sound that is far from that is not these words (a service that answered with something else, or left half of them out)
            var rate = total / (span * FrameSeconds);
            if (rate < MinLettersPerSecond || rate > MaxLettersPerSecond)
                return null;

            // Where each cut should be if the voice went through the letters at one pace
            var boundaries = texts.Count - 1;
            var expected = new double[boundaries];
            var before = 0.0;
            for (var k = 0; k < boundaries; k++)
            {
                expected[k] = spanStart + span * (before + weights[k] + tails[k] / 2) / total; // in the middle of the pause that ends the line, where there is one
                before += weights[k] + tails[k];
            }

            // The places a cut may be: the middle of every pause, and the quietest moment near each place a cut should be
            var candidates = new SortedDictionary<int, double>();
            for (var f = spanStart; f < spanEnd;)
            {
                if (loud[f] >= quiet)
                {
                    f++;
                    continue;
                }

                var end = f;
                while (end < spanEnd && loud[end] < quiet)
                    end++;
                var length = (end - f) * FrameSeconds;
                if (length >= MinGapSeconds)
                    candidates[(f + end) / 2] = length;
                f = end;
            }

            var reach = (int)(ReachSeconds / FrameSeconds);
            foreach (var place in expected)
            {
                int lo = Math.Max(spanStart + 1, (int)place - reach), hi = Math.Min(spanEnd - 1, (int)place + reach);
                var best = -1;
                var bestScore = float.MaxValue;
                for (var f = lo; f <= hi; f++)
                {
                    // The quietest moment; of equally quiet ones (a sound that is the same all through) the nearest to the place
                    var score = Smooth(loud, f) + 1e-6f * (float)Math.Abs(f - place);
                    if (score < bestScore)
                    {
                        best = f;
                        bestScore = score;
                    }
                }

                if (best >= 0 && !candidates.ContainsKey(best))
                    candidates[best] = 0;
            }

            var places = candidates.Keys.ToArray();
            var gaps = candidates.Values.ToArray();
            var apart = (int)(MinPieceSeconds / FrameSeconds);
            var tolerance = Math.Max(50.0, 0.12 * span);

            // The cuts, one for each place: the best way through the candidates taken in order (a place that is far from where the cut should be costs, a long pause is worth something)
            var cost = new double[boundaries][];
            var came = new int[boundaries][];
            for (var k = 0; k < boundaries; k++)
            {
                cost[k] = new double[places.Length];
                came[k] = new int[places.Length];
                for (var j = 0; j < places.Length; j++)
                {
                    cost[k][j] = double.PositiveInfinity;
                    came[k][j] = -1;
                    if (places[j] < spanStart + apart || places[j] > spanEnd - apart)
                        continue;

                    var deviation = (places[j] - expected[k]) / tolerance;
                    var own = deviation * deviation - (gaps[j] > 0 ? 0.5 + Math.Min(gaps[j], 0.6) * 2 : 0);
                    if (k == 0)
                    {
                        cost[k][j] = own;
                        continue;
                    }

                    for (var p = 0; p < j; p++)
                    {
                        if (places[p] + apart <= places[j] && cost[k - 1][p] + own < cost[k][j])
                        {
                            cost[k][j] = cost[k - 1][p] + own;
                            came[k][j] = p;
                        }
                    }
                }
            }

            var last = -1;
            for (var j = 0; j < places.Length; j++)
            {
                if (cost[boundaries - 1][j] < (last < 0 ? double.PositiveInfinity : cost[boundaries - 1][last]))
                    last = j;
            }

            if (last < 0)
                return null;

            var cuts = new int[boundaries];
            for (var k = boundaries - 1; k >= 0; k--)
            {
                cuts[k] = places[last];
                last = came[k][last];
            }

            // Does each piece last about as long as its text asks for? If not, the cuts are guesses, and the lines are better said one by one
            var seconds = span * FrameSeconds;
            var from2 = spanStart;
            for (var k = 0; k <= boundaries; k++)
            {
                var to2 = k < boundaries ? cuts[k] : spanEnd;
                var piece = (to2 - from2) * FrameSeconds;
                var wanted = seconds * (weights[k] + (k < boundaries ? tails[k] : 0)) / total;
                if (piece < 0.4 * wanted - 0.2 || piece > 2.5 * wanted + 0.4)
                    return null;
                from2 = to2;
            }

            // The pieces, with a short fade where a cut was made, so that a cut in the middle of a sound does not click
            var result = new List<float[]>();
            var fade = Math.Max(1, (int)(FadeSeconds * sampleRate));
            var begin = 0;
            for (var k = 0; k <= boundaries; k++)
            {
                var finish = k < boundaries ? Math.Min(samples.Length, cuts[k] * hop) : samples.Length;
                var piece = samples[begin..finish];
                if (k > 0)
                    Fade(piece, fade, atStart: true);
                if (k < boundaries)
                    Fade(piece, fade, atStart: false);
                result.Add(piece);
                begin = finish;
            }

            return result;
        }

        // What a text asks of the voice, in letters: its letters, and a pause (a comma, a full stop) inside it counts as a few letters; the pause that ends it is the tail
        private static double Weight(string text)
        {
            var trimmed = text.TrimEnd();
            var end = trimmed.Length > 0 && IsPause(trimmed[^1]) ? trimmed.Length - 1 : trimmed.Length;
            var weight = (double)trimmed.Count(char.IsLetterOrDigit);
            for (var i = 0; i < end; i++)
            {
                if (IsPause(trimmed[i]) && i + 1 < trimmed.Length && char.IsWhiteSpace(trimmed[i + 1]))
                    weight += PauseLetters(trimmed[i]);
            }

            return Math.Max(1, weight);
        }

        private static double TrailingPause(string text)
        {
            var trimmed = text.TrimEnd();
            return trimmed.Length > 0 && IsPause(trimmed[^1]) ? PauseLetters(trimmed[^1]) : 0;
        }

        private static bool IsPause(char c) => c is '.' or '!' or '?' or '…' or ',' or ';' or ':';

        // A full stop is a longer pause than a comma
        private static double PauseLetters(char c) => c is '.' or '!' or '?' or '…' ? 6 : 3;

        private static float Smooth(float[] loud, int frame) =>
            (loud[Math.Max(0, frame - 1)] + loud[frame] + loud[Math.Min(loud.Length - 1, frame + 1)]) / 3;

        private static void Fade(float[] piece, int length, bool atStart)
        {
            length = Math.Min(length, piece.Length);
            for (var i = 0; i < length; i++)
            {
                var gain = (float)i / length;
                if (atStart)
                    piece[i] *= gain;
                else
                    piece[piece.Length - 1 - i] *= gain;
            }
        }
    }
}
