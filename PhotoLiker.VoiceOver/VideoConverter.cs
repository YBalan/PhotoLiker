using System.Globalization;
using PhotoLiker.Shared;

namespace PhotoLiker.VoiceOver
{
    /// <summary>
    /// A video as H.264 (8 bit, 4:2:0, not interlaced) with AAC sound in an MP4 file, by ffmpeg: what FilmCraft can read. FilmCraft has no decoder for the codecs of many old cameras (MPEG-4 Part 2 of DivX and
    /// Xvid files, DV, WMV) or for interlaced H.264, so a video that it cannot read is converted once and the converted file is used.
    /// </summary>
    public sealed class VideoConverter(string? ffmpeg = null)
    {
        /// <summary>Converts <paramref name="video"/> to <paramref name="output"/> (made under another name and moved when whole).</summary>
        public async Task ConvertAsync(string video, string output, CancellationToken cancellationToken)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(output))!);
            var partial = output + ".part.mp4";
            try
            {
                var result = await FfmpegRun.RunAsync(
                    ffmpeg,
                    [
                        "-y", "-hide_banner", "-nostdin", "-loglevel", "error", "-i", video,
                        "-map", "0:v:0", "-map", "0:a:0?",
                        "-vf", "yadif=deint=interlaced", "-c:v", "libx264", "-preset", "veryfast", "-crf", "17", "-pix_fmt", "yuv420p",
                        "-c:a", "aac", "-b:a", "192k", "-movflags", "+faststart", partial,
                    ],
                    cancellationToken).ConfigureAwait(false);
                if (result.ExitCode != 0)
                    throw new VoiceOverException("ffmpeg could not convert the video: " + FfmpegProcess.LastMessage(result.Messages, result.ExitCode), VoiceOverFailure.SoundFailed);

                AtomicFile.Replace(partial, output);
            }
            finally
            {
                AtomicFile.TryDelete(partial);
            }
        }
    }
}
