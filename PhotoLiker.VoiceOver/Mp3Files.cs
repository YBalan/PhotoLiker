using PhotoLiker.Shared;

namespace PhotoLiker.VoiceOver
{
    /// <summary>
    /// The sound of the voice kept as MP3 (a fourth of the size of the WAV that the voices write), by ffmpeg: there is no MP3 code in the program itself. ffmpeg is a program that takes about a fifth of a second to start, so
    /// nothing here starts it for one file when it can be told many: files are decoded many to a run, and the caller encodes the files of a phrase while the voice is saying the next one.
    /// </summary>
    public static class Mp3Files
    {
        /// <summary>The ending of the files.</summary>
        public const string Extension = ".mp3";

        /// <summary>The bit rate of speech on one channel: nothing that is heard is lost at this rate, and it is a fourth of the 48 KB a second of a 24 kHz WAV.</summary>
        public const int Kbps = 96;

        /// <summary>How many files one run of ffmpeg decodes (the line that starts it has to stay short: Windows allows 32 K characters of it).</summary>
        public const int Chunk = 24;

        public static bool Is(string? path) => path is not null && path.EndsWith(Extension, StringComparison.OrdinalIgnoreCase);

        /// <summary>
        /// Writes <paramref name="wav"/> as <paramref name="mp3"/> (one channel, <see cref="Kbps"/> unless <paramref name="kbps"/> says another; made under another name and moved when whole). The WAV is not deleted.
        /// </summary>
        /// <exception cref="VoiceOverException">ffmpeg could not do it (<see cref="VoiceOverFailure.SoundFailed"/>).</exception>
        public static async Task EncodeAsync(string wav, string mp3, string? ffmpeg, CancellationToken cancellationToken, int kbps = Kbps)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(mp3))!);
            var partial = mp3 + ".part.mp3";
            try
            {
                var result = await FfmpegRun.RunAsync(
                    ffmpeg,
                    ["-y", "-hide_banner", "-nostdin", "-loglevel", "error", "-i", wav, "-vn", "-ac", "1", "-c:a", "libmp3lame", "-b:a", kbps + "k", "-f", "mp3", partial],
                    cancellationToken).ConfigureAwait(false);
                if (result.ExitCode != 0)
                    throw new VoiceOverException($"ffmpeg could not keep {Path.GetFileName(wav)} as MP3: " + FfmpegProcess.LastMessage(result.Messages, result.ExitCode), VoiceOverFailure.SoundFailed);

                AtomicFile.Replace(partial, mp3);
            }
            finally
            {
                AtomicFile.TryDelete(partial);
            }
        }

        /// <summary>
        /// Reads MP3 files as sound (with the sample rate they have), <see cref="Chunk"/> files to a run of ffmpeg. The key of each is the path it was given.
        /// </summary>
        /// <exception cref="VoiceOverException">A file is not there or ffmpeg could not read it (<see cref="VoiceOverFailure.SoundFailed"/>).</exception>
        public static async Task<Dictionary<string, Pcm>> DecodeAsync(IReadOnlyList<string> files, string? ffmpeg, CancellationToken cancellationToken)
        {
            var sound = new Dictionary<string, Pcm>(StringComparer.OrdinalIgnoreCase);
            for (var from = 0; from < files.Count; from += Chunk)
            {
                var part = files.Skip(from).Take(Chunk).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
                var folder = Path.Combine(Path.GetTempPath(), "PhotoLikerMp3_" + Guid.NewGuid().ToString("N"));
                Directory.CreateDirectory(folder);
                try
                {
                    var arguments = new List<string> { "-y", "-hide_banner", "-nostdin", "-loglevel", "error" };
                    foreach (var file in part)
                    {
                        arguments.Add("-i");
                        arguments.Add(file);
                    }

                    for (var i = 0; i < part.Count; i++)
                        arguments.AddRange(["-map", $"{i}:a:0", "-ac", "1", "-c:a", "pcm_s16le", Path.Combine(folder, i + ".wav")]);

                    var result = await FfmpegRun.RunAsync(ffmpeg, arguments, cancellationToken).ConfigureAwait(false);
                    if (result.ExitCode != 0)
                        throw new VoiceOverException("ffmpeg could not read the MP3 files: " + FfmpegProcess.LastMessage(result.Messages, result.ExitCode), VoiceOverFailure.SoundFailed);

                    for (var i = 0; i < part.Count; i++)
                        sound[part[i]] = WavFile.Read(Path.Combine(folder, i + ".wav"));
                }
                finally
                {
                    try
                    {
                        Directory.Delete(folder, recursive: true);
                    }
                    catch (IOException)
                    {
                        // left in the temporary folder
                    }
                }
            }

            return sound;
        }

        /// <summary>One file read as sound: a WAV is read, an MP3 is decoded by ffmpeg (a fifth of a second).</summary>
        public static Pcm Read(string path, string? ffmpeg) =>
            Is(path) ? DecodeAsync([path], ffmpeg, CancellationToken.None).GetAwaiter().GetResult()[path] : WavFile.Read(path);
    }
}
