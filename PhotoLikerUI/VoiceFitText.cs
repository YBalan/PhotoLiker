using System.Globalization;
using PhotoLiker.VoiceOver;

namespace PhotoLikerUI
{
    /// <summary>How bad it is that the voice does not fit: the colour of the words that say so.</summary>
    internal enum VoiceFitMood
    {
        /// <summary>Nothing is wrong (every line fits, and the voice ends with the video).</summary>
        Good,

        /// <summary>Some lines are said faster to fit: they do fit, a little hurried.</summary>
        Warning,

        /// <summary>Lines run on into the next, or the voice goes on after the video is over.</summary>
        Bad,

        /// <summary>Only a thing to know (the voice is shorter, or some lines have no voice yet).</summary>
        Neutral,
    }

    /// <summary>The words that tell how the voice of the lines goes with the lines and with the video, and how bad that is.</summary>
    internal static class VoiceFitText
    {
        /// <summary>The words (one or two sentences' worth, in the language of the window) and how bad it is. Null when no line has a voice yet.</summary>
        public static (string Text, VoiceFitMood Mood)? Of(VoiceFitSummary summary)
        {
            if (!summary.Any)
                return null;

            var parts = new List<string>();

            // The voice against the time of the lines it says: a translation is longer or shorter than what was said
            var voice = Clock(summary.VoiceSeconds);
            var lines = Clock(summary.LineSeconds);
            if (summary.LineSeconds > 0)
            {
                var percent = (int)Math.Round(Math.Abs(summary.Pace) * 100, MidpointRounding.AwayFromZero);
                if (Math.Abs(summary.Pace) < VoiceFitSummary.PaceTolerance || percent == 0)
                    parts.Add(string.Format(CultureInfo.CurrentCulture, VoiceOverStrings.VoiceFitPaceSameFormat, voice, lines));
                else if (summary.Pace > 0)
                    parts.Add(string.Format(CultureInfo.CurrentCulture, VoiceOverStrings.VoiceFitPaceLongerFormat, voice, lines, percent));
                else
                    parts.Add(string.Format(CultureInfo.CurrentCulture, VoiceOverStrings.VoiceFitPaceShorterFormat, voice, lines, percent));
            }

            // Where the voice ends against the end of the video
            if (summary.EndsAfterVideo)
                parts.Add(string.Format(CultureInfo.CurrentCulture, VoiceOverStrings.VoiceFitAfterEndFormat, Clock(summary.PastEnd)));
            else if (summary.EndsBeforeVideo)
                parts.Add(string.Format(CultureInfo.CurrentCulture, VoiceOverStrings.VoiceFitBeforeEndFormat, Clock(-summary.PastEnd)));

            // The lines
            if (summary.RunsOn > 0)
                parts.Add(string.Format(CultureInfo.CurrentCulture, VoiceOverStrings.VoiceFitRunOnFormat, summary.RunsOn));
            if (summary.SpedUp > 0)
                parts.Add(string.Format(CultureInfo.CurrentCulture, VoiceOverStrings.VoiceFitSpedUpFormat, summary.SpedUp));
            if (summary.RunsOn == 0 && summary.SpedUp == 0)
                parts.Add(VoiceOverStrings.VoiceFitAllFit);

            // The voices that run on push the ones after them later than their lines (the picture and the voice drift apart)
            if (summary.MostLate >= 1)
                parts.Add(string.Format(CultureInfo.CurrentCulture, VoiceOverStrings.VoiceFitLateFormat, Clock(summary.MostLate)));
            if (summary.NotVoiced > 0)
                parts.Add(string.Format(CultureInfo.CurrentCulture, VoiceOverStrings.VoiceFitNotVoicedFormat, summary.NotVoiced));

            var mood = summary.RunsOn > 0 || summary.EndsAfterVideo ? VoiceFitMood.Bad
                : summary.SpedUp > 0 ? VoiceFitMood.Warning
                : summary.AllFit && summary.NotVoiced == 0 ? VoiceFitMood.Good
                : VoiceFitMood.Neutral;
            return (string.Join(' ', parts), mood);
        }

        /// <summary>A length of time as minutes and seconds (1:05), with the hours when there are some.</summary>
        internal static string Clock(double seconds)
        {
            var whole = (long)Math.Round(Math.Max(0, seconds), MidpointRounding.AwayFromZero);
            var span = TimeSpan.FromSeconds(whole);
            return span.TotalHours >= 1
                ? string.Create(CultureInfo.InvariantCulture, $"{(int)span.TotalHours}:{span.Minutes:00}:{span.Seconds:00}")
                : string.Create(CultureInfo.InvariantCulture, $"{span.Minutes}:{span.Seconds:00}");
        }
    }
}
