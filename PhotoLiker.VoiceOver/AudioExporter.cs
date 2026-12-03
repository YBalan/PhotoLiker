using PhotoLiker.Shared;

namespace PhotoLiker.VoiceOver
{
    /// <summary>
    /// The sound of a finished video as a file of its own (WAV, MP3 or FLAC), by ffmpeg: what YouTube Studio is given as the audio of another language of a video (it has to be sound only, and as long as the video, which it is
    /// because it is taken from the video). The first sound track of the video is the one that is taken: the new voice with the original sound under it as it was set, the loudness made even.
    /// </summary>
    public sealed class AudioExporter(string? ffmpeg = null)
    {
        /// <summary>The endings of the files that can be made, the usual one first.</summary>
        public static IReadOnlyList<string> Extensions { get; } = [".wav", ".mp3", ".flac"];

        /// <summary>The ending of the file of a kind that the settings offer (<c>.mp3</c>, <c>.wav</c>).</summary>
        public static string Extension(AudioFileFormat format) => format == AudioFileFormat.Wav ? ".wav" : ".mp3";

        /// <summary>
        /// Writes the first sound track of <paramref name="video"/> to <paramref name="target"/>; its ending says the kind of file (<c>.wav</c> keeps everything, <c>.mp3</c> is much smaller, <c>.flac</c> keeps everything in half the size).
        /// The file is made under another name and moved when whole. The sound has the sample rate and the channels the video has.
        /// </summary>
        /// <exception cref="VoiceOverException">The video is not there (<see cref="VoiceOverFailure.NotReady"/>) or has no sound (<see cref="VoiceOverFailure.NoSound"/>), the ending is not one that can be made, ffmpeg could not do it,
        /// or the file is open in another program (<see cref="VoiceOverFailure.FileInUse"/>).</exception>
        public async Task ExportAsync(string video, string target, CancellationToken cancellationToken)
        {
            if (!File.Exists(video))
                throw new VoiceOverException($"{Path.GetFileName(video)} is not made yet: the step before has to be done first.", VoiceOverFailure.NotReady);

            var extension = Path.GetExtension(target).ToLowerInvariant();
            string[] kind = extension switch
            {
                ".wav" => ["wav", "-c:a", "pcm_s16le"],
                ".mp3" => ["mp3", "-c:a", "libmp3lame", "-b:a", "192k"],
                ".flac" => ["flac", "-c:a", "flac"],
                _ => throw new VoiceOverException($"The audio can be saved as {string.Join(", ", Extensions)}, not as '{extension}'.", VoiceOverFailure.SoundFailed),
            };

            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(target))!);
            var partial = target + ".part";
            try
            {
                var result = await FfmpegRun.RunAsync(
                    ffmpeg,
                    ["-y", "-hide_banner", "-nostdin", "-loglevel", "error", "-i", video, "-map", "0:a:0", "-vn", .. kind[1..], "-f", kind[0], partial],
                    cancellationToken).ConfigureAwait(false);
                if (result.ExitCode != 0)
                {
                    // "Stream map '0:a:0' matches no streams" is how ffmpeg says that a video has no sound
                    var noSound = result.Messages.Contains("matches no streams", StringComparison.OrdinalIgnoreCase);
                    throw new VoiceOverException(
                        noSound ? $"{Path.GetFileName(video)} has no sound." : "ffmpeg could not save the audio: " + FfmpegProcess.LastMessage(result.Messages, result.ExitCode),
                        noSound ? VoiceOverFailure.NoSound : VoiceOverFailure.SoundFailed);
                }

                try
                {
                    AtomicFile.Replace(partial, target);
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    throw new VoiceOverException($"The audio could not be saved: {Path.GetFileName(target)} is open in another program (a player?). Close it and try again.", VoiceOverFailure.FileInUse, ex);
                }
            }
            finally
            {
                AtomicFile.TryDelete(partial);
            }
        }
    }
}
