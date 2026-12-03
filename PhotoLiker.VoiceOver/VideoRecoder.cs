using System.Globalization;
using PhotoLiker.Shared;

namespace PhotoLiker.VoiceOver
{
    /// <summary>
    /// A finished video made H.265 (HEVC), by ffmpeg. FilmCraft (0.21) has no H.265 encoder ("no encoder registered", and H.265 has no CRF mode there either), so the video is written H.264 at a high quality
    /// and this makes the picture H.265 from it: the sound is copied as it is, the file is made under another name and moved over the video when whole.
    /// </summary>
    public sealed class VideoRecoder(string? ffmpeg = null)
    {
        /// <summary>How much higher the CRF of x265 is than the one of x264 for a picture that looks the same (x265's own default is 28 where x264's is 23).</summary>
        public const int CrfOffset = 5;

        /// <summary>The quality FilmCraft writes the H.264 picture with when it is to be made H.265: close to lossless, so that the second encoding has the picture and not the first one's mistakes. A better quality (a lower CRF) is kept.</summary>
        public const int IntermediateCrf = 14;

        /// <summary>The CRF of x265 for a picture that looks like <paramref name="h264Crf"/> in x264.</summary>
        public static int H265Crf(int h264Crf) => Math.Clamp(h264Crf + CrfOffset, 0, 51);

        /// <summary>The CRF that FilmCraft writes the H.264 picture with: the one that was asked for, or <see cref="IntermediateCrf"/> when the picture is to be made H.265 and that is better.</summary>
        public static int FilmCraftCrf(int h264Crf, FinalVideoCodec codec) => codec == FinalVideoCodec.H265 ? Math.Min(h264Crf, IntermediateCrf) : h264Crf;

        /// <summary>
        /// Makes the picture of <paramref name="video"/> H.265 (8 bit, 4:2:0, tagged <c>hvc1</c> so that Windows, Apple and phones play it), with the quality that looks like <paramref name="h264Crf"/> in H.264,
        /// and puts it in the place of the video. <paramref name="progress"/> hears how far it is (0 to 1).
        /// </summary>
        /// <exception cref="VoiceOverException">The video is not there, or ffmpeg could not do it (<see cref="VoiceOverFailure.VideoFailed"/>: the video is as it was), or the video is open in another program (<see cref="VoiceOverFailure.FileInUse"/>).</exception>
        public async Task ToH265Async(string video, int h264Crf, IProgress<double>? progress, CancellationToken cancellationToken)
        {
            if (!File.Exists(video))
                throw new VoiceOverException($"The video {video} is not there.", VoiceOverFailure.VideoFailed);

            var length = progress is null ? null : await SecondAudioTrack.DurationAsync(ffmpeg, video, cancellationToken).ConfigureAwait(false);
            var partial = video + ".h265.part.mp4";
            try
            {
                var result = await FfmpegRun.RunAsync(
                    ffmpeg,
                    [
                        "-y", "-hide_banner", "-nostdin", "-loglevel", "error", "-nostats", "-progress", "pipe:1", "-i", video,
                        "-map", "0:v:0", "-map", "0:a?",
                        "-c:v", "libx265", "-preset", "medium", "-crf", H265Crf(h264Crf).ToString(CultureInfo.InvariantCulture), "-pix_fmt", "yuv420p", "-tag:v", "hvc1", "-x265-params", "log-level=error",
                        "-c:a", "copy", "-movflags", "+faststart", "-f", "mp4", partial,
                    ],
                    cancellationToken,
                    line =>
                    {
                        if (progress is not null && length is { } seconds && TryParseProgress(line, seconds, out var fraction))
                            progress.Report(fraction);
                    }).ConfigureAwait(false);
                if (result.ExitCode != 0)
                    throw new VoiceOverException("ffmpeg could not make the video H.265: " + FfmpegProcess.LastMessage(result.Messages, result.ExitCode), VoiceOverFailure.VideoFailed);

                try
                {
                    AtomicFile.Replace(partial, video);
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    throw new VoiceOverException($"The video could not be made H.265: {Path.GetFileName(video)} is open in another program (a player?). Close it and try again.", VoiceOverFailure.FileInUse, ex);
                }
            }
            finally
            {
                AtomicFile.TryDelete(partial);
            }
        }

        /// <summary>
        /// How far a line of ffmpeg's progress report says the work is: <c>out_time_us=2500000</c> is the time of the video written so far, out of <paramref name="totalSeconds"/>; <c>progress=end</c> is all of it.
        /// Any other line (and the <c>N/A</c> before the first frame) is not a position.
        /// </summary>
        internal static bool TryParseProgress(string line, double totalSeconds, out double fraction)
        {
            fraction = 0;
            line = line.Trim();
            if (line.Equals("progress=end", StringComparison.Ordinal))
            {
                fraction = 1;
                return true;
            }

            const string key = "out_time_us=";
            if (!line.StartsWith(key, StringComparison.Ordinal) || totalSeconds <= 0 || !long.TryParse(line[key.Length..], NumberStyles.Integer, CultureInfo.InvariantCulture, out var microseconds))
                return false;

            fraction = Math.Clamp(microseconds / 1_000_000.0 / totalSeconds, 0, 1);
            return true;
        }
    }
}
