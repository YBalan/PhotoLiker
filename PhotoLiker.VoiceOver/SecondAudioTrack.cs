using System.Globalization;
using System.Text.RegularExpressions;
using PhotoLiker.Shared;

namespace PhotoLiker.VoiceOver
{
    /// <summary>
    /// A finished video with a second audio track, by ffmpeg: the track it has (the new voice, which plays) stays first and the original sound is put after it, so that a player (VLC, Media Player, MPC-HC, a phone)
    /// can switch to it. FilmCraft writes one sound track only, so this is done on the video it wrote: the picture and the first track are copied as they are (nothing is encoded again), the original is encoded as AAC.
    /// Each track has the language it is in and a name, which is what a player lists. The new voice is the first track, so a player that is not told otherwise plays it.
    /// </summary>
    public sealed partial class SecondAudioTrack(string? ffmpeg = null)
    {
        /// <summary>
        /// Adds the sound of <paramref name="original"/> (a video or a sound file) to <paramref name="video"/> as its second audio track. <paramref name="voiceLanguage"/> is the language of the track that is there
        /// (the new voice), <paramref name="originalLanguage"/> the language the original is in (null when it is not known). The video is made again under another name and moved over the old one when whole;
        /// the original is cut where the video ends when it is longer.
        /// </summary>
        /// <exception cref="VoiceOverException">The original has no sound (<see cref="VoiceOverFailure.NoSound"/>), or ffmpeg could not do it, or the video is open in another program (<see cref="VoiceOverFailure.FileInUse"/>).</exception>
        public async Task AddAsync(string video, string original, string voiceLanguage, string? originalLanguage, CancellationToken cancellationToken)
        {
            if (!File.Exists(video))
                throw new VoiceOverException($"The video {video} is not there.", VoiceOverFailure.SoundFailed);
            if (!File.Exists(original))
                throw new VoiceOverException($"The sound {original} is not there.", VoiceOverFailure.SoundFailed);

            var length = await DurationAsync(ffmpeg, video, cancellationToken).ConfigureAwait(false);
            var partial = video + ".tracks.part.mp4";
            var known = !string.IsNullOrWhiteSpace(originalLanguage);
            var arguments = new List<string>
            {
                "-y", "-hide_banner", "-nostdin", "-loglevel", "error", "-i", video, "-i", original,
                "-map", "0:v:0", "-map", "0:a:0", "-map", "1:a:0",
                "-c:v", "copy", "-c:a:0", "copy", "-c:a:1", "aac", "-b:a:1", "192k",
                // The language and the name of each track (an MP4 keeps the name of a track as the name of its handler); both tracks are enabled: a player plays the first and lists the other
                "-metadata:s:a:0", "language=" + ThreeLetterCode(voiceLanguage), "-metadata:s:a:0", "handler_name=" + LanguageName(voiceLanguage),
                "-metadata:s:a:1", "language=" + ThreeLetterCode(originalLanguage), "-metadata:s:a:1", "handler_name=" + (known ? $"Original ({LanguageName(originalLanguage)})" : "Original"),
                "-movflags", "+faststart",
            };
            if (length is { } seconds)
            {
                arguments.Add("-t");
                arguments.Add(seconds.ToString("0.###", CultureInfo.InvariantCulture));
            }

            arguments.AddRange(["-f", "mp4", partial]);

            try
            {
                var result = await FfmpegRun.RunAsync(ffmpeg, arguments, cancellationToken).ConfigureAwait(false);
                if (result.ExitCode != 0)
                {
                    // "Stream map '1:a:0' matches no streams" is how ffmpeg says that the original has no sound
                    var noSound = result.Messages.Contains("matches no streams", StringComparison.OrdinalIgnoreCase);
                    throw new VoiceOverException(
                        noSound ? $"{Path.GetFileName(original)} has no sound to keep as a second audio track." : "ffmpeg could not add the second audio track: " + FfmpegProcess.LastMessage(result.Messages, result.ExitCode),
                        noSound ? VoiceOverFailure.NoSound : VoiceOverFailure.SoundFailed);
                }

                try
                {
                    AtomicFile.Replace(partial, video);
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    throw new VoiceOverException($"The second audio track could not be added: {Path.GetFileName(video)} is open in another program (a player?). Close it and try again.", VoiceOverFailure.FileInUse, ex);
                }
            }
            finally
            {
                AtomicFile.TryDelete(partial);
            }
        }

        /// <summary>How long the video is, in seconds (ffmpeg says it when it is given a file and nothing to make); null when it does not.</summary>
        internal static async Task<double?> DurationAsync(string? ffmpeg, string video, CancellationToken cancellationToken)
        {
            var result = await FfmpegRun.RunAsync(ffmpeg, ["-hide_banner", "-nostdin", "-i", video], cancellationToken).ConfigureAwait(false);
            if (DurationLine().Match(result.Messages) is not { Success: true } match)
                return null;

            var seconds = int.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture) * 3600 + int.Parse(match.Groups[2].Value, CultureInfo.InvariantCulture) * 60
                + double.Parse(match.Groups[3].Value, CultureInfo.InvariantCulture);
            return seconds > 0 ? seconds : null;
        }

        [GeneratedRegex(@"Duration:\s*(\d+):(\d+):(\d+(?:\.\d+)?)")]
        private static partial Regex DurationLine();

        /// <summary>Whether a video (or a sound file) has a sound track: ffmpeg lists its streams when it is given a file and nothing to make.</summary>
        internal static async Task<bool> HasSoundAsync(string? ffmpeg, string file, CancellationToken cancellationToken)
        {
            var result = await FfmpegRun.RunAsync(ffmpeg, ["-hide_banner", "-nostdin", "-i", file], cancellationToken).ConfigureAwait(false);
            return AudioStream().IsMatch(result.Messages);
        }

        [GeneratedRegex(@"Stream #\d+:\d+.*: Audio:")]
        private static partial Regex AudioStream();

        /// <summary>
        /// The three letter code of a language (<c>ukr</c> for <c>uk</c>), which is what the container of an MP4 holds. A language that is not known is <c>und</c> (undetermined), which players list without a language.
        /// </summary>
        public static string ThreeLetterCode(string? code)
        {
            if (string.IsNullOrWhiteSpace(code))
                return "und";

            try
            {
                var three = CultureInfo.GetCultureInfo(code.Trim().ToLowerInvariant()).ThreeLetterISOLanguageName;
                return three.Length == 3 && three.All(char.IsAsciiLetterLower) ? three : "und";
            }
            catch (CultureNotFoundException)
            {
                return "und";
            }
        }

        /// <summary>The name of a language in English (<c>Ukrainian</c> for <c>uk</c>), the way a player lists the track; the code itself when it is not known.</summary>
        public static string LanguageName(string? code)
        {
            if (string.IsNullOrWhiteSpace(code))
                return "Unknown";

            try
            {
                return CultureInfo.GetCultureInfo(code.Trim().ToLowerInvariant()).EnglishName;
            }
            catch (CultureNotFoundException)
            {
                return code.Trim();
            }
        }
    }
}
