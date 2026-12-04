namespace PhotoLiker.VoiceOver
{
    /// <summary>How the voice of a line goes with the time the line has.</summary>
    public enum LineFit
    {
        /// <summary>The line has no voice (nothing to say, or it was not said yet).</summary>
        NoVoice,

        /// <summary>The voice is over before the next line begins.</summary>
        Fits,

        /// <summary>The voice is longer than the time, and is said a little faster to fit (see <see cref="VoiceTrackOptions.MaxSpeedUp"/>).</summary>
        SpedUp,

        /// <summary>The voice is too long even a little faster: it runs on into the time of the next line, which begins later.</summary>
        RunsOn,
    }

    /// <summary>What the voice track does with a line.</summary>
    /// <param name="Fit">How the voice goes with the time.</param>
    /// <param name="Voice">How long the voice is, in seconds, as it is said (0 for no voice).</param>
    /// <param name="Room">How long it has before the next line that has a voice begins, in seconds; 0 for the last one (it has all the rest of the video).</param>
    /// <param name="Speed">How much faster it is said (1 when it is not).</param>
    /// <param name="Start">When it begins on the track (the start of the line, or when the voice before it is over).</param>
    public sealed record VoiceFitInfo(LineFit Fit, double Voice, double Room, double Speed, double Start)
    {
        /// <summary>When the next line that has a voice begins (null for the last one: it has the rest of the video).</summary>
        public double? NextStart { get; init; }

        /// <summary>When its voice is over on the track: as long as the voice is, at the pace it is said (the start when it has none).</summary>
        public double End => Start + (Speed > 0 ? Voice / Speed : Voice);
    }

    /// <summary>
    /// How the voice of the whole script goes with the lines and with the video: how many lines fit, are said faster, or run on; how much longer or shorter the voice is than the time of the lines it says (a translation is
    /// often longer than what was said: Spanish than Ukrainian); and where the voice ends against the end of the video.
    /// </summary>
    /// <param name="Voiced">Lines that have a voice.</param>
    /// <param name="NotVoiced">Lines that have words to say and no voice yet (or a voice of other words).</param>
    /// <param name="SpedUp">Lines said a little faster to fit.</param>
    /// <param name="RunsOn">Lines that are too long even a little faster.</param>
    /// <param name="VoiceSeconds">How long the voices of the lines are together, at their own pace.</param>
    /// <param name="LineSeconds">How long the lines that have a voice are together (from their start to their end).</param>
    /// <param name="VoiceEnd">When the last voice is over on the track.</param>
    /// <param name="VideoSeconds">How long the video is (0 when that is not known).</param>
    /// <param name="MostLate">How much later than its line the voice that is the furthest behind begins, in seconds (the voices that run on push the ones after them).</param>
    public sealed record VoiceFitSummary(int Voiced, int NotVoiced, int SpedUp, int RunsOn, double VoiceSeconds, double LineSeconds, double VoiceEnd, double VideoSeconds, double MostLate)
    {
        /// <summary>How much of a second the voice may end before or after the end of the video without it being worth telling.</summary>
        public const double EndToleranceSeconds = 1.0;

        /// <summary>How much longer or shorter than the lines the voice may be (a share) for it to be "about the same".</summary>
        public const double PaceTolerance = 0.03;

        /// <summary>Whether any line has a voice: when none has, there is nothing to say about.</summary>
        public bool Any => Voiced > 0;

        /// <summary>How much longer the voice is than the time of the lines it says, as a share (0.27 is a little over a quarter longer; under 0 is shorter).</summary>
        public double Pace => LineSeconds > 0 ? VoiceSeconds / LineSeconds - 1 : 0;

        /// <summary>How many seconds the voice ends after the video does (under 0: before it); 0 when the length of the video is not known.</summary>
        public double PastEnd => Any && VideoSeconds > 0 ? VoiceEnd - VideoSeconds : 0;

        /// <summary>Whether the voice goes on after the video is over.</summary>
        public bool EndsAfterVideo => PastEnd > EndToleranceSeconds;

        /// <summary>Whether the voice is over well before the video is.</summary>
        public bool EndsBeforeVideo => PastEnd < -EndToleranceSeconds;

        /// <summary>Whether every line that has a voice is said in its time, and the voice ends with the video.</summary>
        public bool AllFit => Any && SpedUp == 0 && RunsOn == 0 && !EndsAfterVideo;
    }

    /// <summary>
    /// The voice and the time of the lines: which lines the voice does not fit in, and writing the real times of the voice back to the lines. It follows what <see cref="VoiceTrack"/> does when it lays the phrases on the
    /// track (a phrase begins when its line does or when the one before it is over; one that is too long is said faster, by not more than the limit, and runs on when that is not enough).
    /// </summary>
    public static class VoiceFit
    {
        /// <summary>How long each phrase is without the silence at its ends (null for a line with no file, or nothing in it): MP3 files are decoded, a run of ffmpeg for some of them.</summary>
        public static async Task<IReadOnlyList<double?>> MeasureAsync(IReadOnlyList<string?> phrases, string? ffmpeg, CancellationToken cancellationToken)
        {
            var seconds = new double?[phrases.Count];
            var mp3 = phrases.Where(f => Mp3Files.Is(f) && File.Exists(f)).Select(f => f!).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            var decoded = mp3.Count > 0 ? await Mp3Files.DecodeAsync(mp3, ffmpeg, cancellationToken).ConfigureAwait(false) : [];
            for (var i = 0; i < phrases.Count; i++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var file = phrases[i];
                if (file is null || !File.Exists(file))
                    continue;

                var pcm = Mp3Files.Is(file) ? decoded[file] : WavFile.Read(file);
                var length = VoiceTrack.Trimmed(pcm.Samples, pcm.SampleRate).Length;
                if (length > 0)
                    seconds[i] = (double)length / pcm.SampleRate;
            }

            return seconds;
        }

        /// <summary>For each line, how its voice goes with its time (<paramref name="voice"/> is how long the voice of each line is, null for a line with none).</summary>
        public static IReadOnlyList<VoiceFitInfo> Check(Script script, IReadOnlyList<double?> voice, VoiceTrackOptions? options = null)
        {
            options ??= new VoiceTrackOptions();
            var result = new List<VoiceFitInfo>(script.Lines.Count);
            var cursor = 0.0;
            for (var i = 0; i < script.Lines.Count; i++)
            {
                if (i >= voice.Count || voice[i] is not { } length)
                {
                    result.Add(new VoiceFitInfo(LineFit.NoVoice, 0, 0, 1, script.Lines[i].Start));
                    continue;
                }

                var start = Math.Max(script.Lines[i].Start, cursor > 0 ? cursor + options.GapSeconds : 0);
                double? next = null;
                for (var j = i + 1; j < script.Lines.Count && j < voice.Count; j++)
                {
                    if (voice[j] is not null)
                    {
                        next = script.Lines[j].Start;
                        break;
                    }
                }

                var (fit, room, speed, said) = (LineFit.Fits, 0.0, 1.0, length);
                if (next is { } at)
                {
                    room = Math.Max(0, at - start);
                    if (length > room + 0.001)
                    {
                        if (room > 0.2)
                        {
                            speed = Math.Min(options.MaxSpeedUp, length / room);
                            if (speed > 1.02)
                            {
                                fit = length / room <= options.MaxSpeedUp ? LineFit.SpedUp : LineFit.RunsOn;
                                said = length / speed;
                            }
                            else
                            {
                                speed = 1;
                            }
                        }
                        else
                        {
                            fit = LineFit.RunsOn; // no room to speed it up in
                        }
                    }
                }

                result.Add(new VoiceFitInfo(fit, length, room, speed, start) { NextStart = next });
                cursor = start + said;
            }

            return result;
        }

        /// <summary>
        /// How the voice of the lines goes with the lines and the video, from what <see cref="Check"/> found for them (<paramref name="videoSeconds"/> is 0 when the length of the video is not known).
        /// </summary>
        public static VoiceFitSummary Summarize(Script script, IReadOnlyList<VoiceFitInfo> check, double videoSeconds)
        {
            int voiced = 0, notVoiced = 0, spedUp = 0, runsOn = 0;
            double voiceSeconds = 0, lineSeconds = 0, voiceEnd = 0, mostLate = 0;
            for (var i = 0; i < script.Lines.Count && i < check.Count; i++)
            {
                var line = script.Lines[i];
                var info = check[i];
                if (info.Fit == LineFit.NoVoice)
                {
                    if (!string.IsNullOrWhiteSpace(line.ToSay))
                        notVoiced++;
                    continue;
                }

                voiced++;
                if (info.Fit == LineFit.SpedUp)
                    spedUp++;
                else if (info.Fit == LineFit.RunsOn)
                    runsOn++;
                voiceSeconds += info.Voice;
                lineSeconds += Math.Max(0, line.End - line.Start);
                voiceEnd = Math.Max(voiceEnd, info.End);
                mostLate = Math.Max(mostLate, info.Start - line.Start);
            }

            return new VoiceFitSummary(voiced, notVoiced, spedUp, runsOn, voiceSeconds, lineSeconds, voiceEnd, Math.Max(0, videoSeconds), mostLate);
        }

        /// <summary>
        /// Writes what the voice does to the lines: each line that has a voice begins when it does on the track (its start, or later when the voice before it runs on) and ends when its voice does, at its own pace. The lines that have no
        /// voice are not touched. Returns how many lines were changed (their order may have changed: see <see cref="ScriptEditor.SortByStart"/>).
        /// </summary>
        public static int Apply(Script script, IReadOnlyList<double?> voice, VoiceTrackOptions? options = null)
        {
            options ??= new VoiceTrackOptions();
            var changed = 0;
            var cursor = 0.0;
            for (var i = 0; i < script.Lines.Count && i < voice.Count; i++)
            {
                if (voice[i] is not { } length)
                    continue;

                var line = script.Lines[i];
                var start = Math.Max(line.Start, cursor > 0 ? cursor + options.GapSeconds : 0);
                var end = start + length;
                if (Math.Abs(line.Start - start) > 0.0005 || Math.Abs(line.End - end) > 0.0005)
                    changed++;

                line.Start = start;
                line.End = end;
                cursor = end;
            }

            return changed;
        }
    }
}
