using System.Globalization;
using System.Text.RegularExpressions;

namespace PhotoLiker.VoiceOver
{
    /// <summary>
    /// How loud the sound of a video is, for the one question the Computer voice window asks: is there anything to hear? A screen recording made with a microphone that is off has a sound track, but it holds only silence
    /// (a few clicks at the most); the speech models write words for silence, so it is not given to them. The level is measured by ffmpeg's <c>volumedetect</c>, which reads the whole sound track (fast: ten minutes of
    /// sound take about a second from a local disk), so it is asked only for a track that is so thin that it can hardly hold sound (<see cref="ThinTrackBitsPerSecond"/>).
    /// </summary>
    public static partial class SoundLevel
    {
        /// <summary>
        /// A sound with a mean level under this (dB below the loudest there can be) is silence. The same limit the video search uses to leave a video out of the speech it reads, so that a video is silent in both
        /// or in neither.
        /// </summary>
        public const double SilenceDb = -50;

        /// <summary>A sound track of this many bits a second or less is looked at: AAC holds digital silence in about 2 000, and a track with sound in it needs several times that.</summary>
        public const long ThinTrackBitsPerSecond = 16_000;

        /// <summary>Whether a sound track of this rate (bits a second; 0 when the file does not say) is thin enough to be measured.</summary>
        public static bool IsThin(long bitsPerSecond) => bitsPerSecond is > 0 and <= ThinTrackBitsPerSecond;

        /// <summary>
        /// The mean level of the first sound track of a video (dB; -100 for a track that is exactly silent). Null when it could not be measured: the video has no sound track, or ffmpeg could not read it.
        /// </summary>
        /// <exception cref="VoiceOverException">There is no ffmpeg to run (<see cref="VoiceOverFailure.NoFfmpeg"/>).</exception>
        public static async Task<double?> MeanDbAsync(string video, string? ffmpeg, CancellationToken cancellationToken)
        {
            var result = await FfmpegRun.RunAsync(ffmpeg, ["-hide_banner", "-nostdin", "-i", video, "-map", "0:a:0", "-vn", "-af", "volumedetect", "-f", "null", "-"], cancellationToken).ConfigureAwait(false);
            return result.ExitCode == 0 ? ParseMean(result.Messages) : null;
        }

        /// <summary>The mean level that <c>volumedetect</c> wrote ("mean_volume: -52.7 dB", or "-inf dB" for exact silence); null when it wrote none.</summary>
        internal static double? ParseMean(string messages)
        {
            if (MeanLine().Match(messages) is not { Success: true } match)
                return null;

            var text = match.Groups["db"].Value;
            if (text.Contains("inf", StringComparison.OrdinalIgnoreCase))
                return -100;

            return double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var db) ? Math.Max(db, -100) : null;
        }

        [GeneratedRegex(@"mean_volume:\s*(?<db>-?inf|-?\d+(?:\.\d+)?)\s*dB", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase)]
        private static partial Regex MeanLine();
    }
}
