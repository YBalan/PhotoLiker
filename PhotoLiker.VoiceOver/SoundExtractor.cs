using System.ComponentModel;
using PhotoLiker.Shared;

namespace PhotoLiker.VoiceOver
{
    /// <summary>Running ffmpeg for the steps: the one that comes with the program unless another is given (the tests give the one of the repository).</summary>
    internal static class FfmpegRun
    {
        /// <summary>What a run came to: the exit code and what ffmpeg wrote to its messages.</summary>
        internal sealed record Result(int ExitCode, string Messages);

        /// <summary>Runs ffmpeg. <paramref name="onOutputLine"/> hears each line ffmpeg writes to its output (the progress report that <c>-progress pipe:1</c> asks for).</summary>
        /// <exception cref="VoiceOverException">There is no ffmpeg to run (<see cref="VoiceOverFailure.NoFfmpeg"/>).</exception>
        internal static async Task<Result> RunAsync(string? ffmpeg, IEnumerable<string> arguments, CancellationToken cancellationToken, Action<string>? onOutputLine = null)
        {
            var executable = string.IsNullOrWhiteSpace(ffmpeg) ? FfmpegProcess.Resolve() : ffmpeg;
            System.Diagnostics.Process process;
            try
            {
                process = FfmpegProcess.Start(executable, arguments);
            }
            catch (Win32Exception ex)
            {
                throw new VoiceOverException($"There is no ffmpeg to run ({executable}).", VoiceOverFailure.NoFfmpeg, ex);
            }

            using (process)
            {
                var output = Task.Run(async () =>
                {
                    string? line;
                    while ((line = await process.StandardOutput.ReadLineAsync(CancellationToken.None).ConfigureAwait(false)) is not null)
                        onOutputLine?.Invoke(line);
                }, CancellationToken.None);
                var messages = process.StandardError.ReadToEndAsync(CancellationToken.None);
                try
                {
                    await process.WaitForExitAsync(cancellationToken).ConfigureAwait(false);
                }
                catch (OperationCanceledException)
                {
                    FfmpegProcess.Kill(process);
                    throw;
                }

                await output.ConfigureAwait(false);
                return new Result(process.ExitCode, await messages.ConfigureAwait(false));
            }
        }
    }

    /// <summary>Step 1: the sound of a video as 16 kHz mono (what the speech models are given), made louder where it is too quiet to be heard well.</summary>
    public sealed class SoundExtractor(string? ffmpeg = null)
    {
        /// <summary>The sample rate of the sound the models are given.</summary>
        public const int SampleRate = 16000;

        /// <summary>
        /// Writes the first sound track of <paramref name="video"/> to <paramref name="wavPath"/> (a 16 bit WAV, one channel, 16 kHz). <paramref name="normalize"/> evens the loudness out (EBU R128, -16 LUFS):
        /// a family video taken at the other end of a room is too quiet for the models otherwise. The file is made under another name and moved when it is whole.
        /// </summary>
        /// <exception cref="VoiceOverException">The video has no sound (<see cref="VoiceOverFailure.NoSound"/>), or ffmpeg could not read it.</exception>
        public async Task ExtractAsync(string video, string wavPath, bool normalize, CancellationToken cancellationToken)
        {
            if (!File.Exists(video))
                throw new VoiceOverException($"The video {video} is not there.", VoiceOverFailure.SoundFailed);

            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(wavPath))!);
            var partial = wavPath + ".part";
            var arguments = new List<string> { "-y", "-hide_banner", "-nostdin", "-loglevel", "error", "-i", video, "-map", "0:a:0", "-vn", "-ac", "1", "-ar", SampleRate.ToString() };
            if (normalize)
            {
                arguments.Add("-af");
                arguments.Add("loudnorm=I=-16:TP=-1.5:LRA=11");
            }

            arguments.AddRange(["-c:a", "pcm_s16le", "-f", "wav", partial]);

            try
            {
                var result = await FfmpegRun.RunAsync(ffmpeg, arguments, cancellationToken).ConfigureAwait(false);
                if (result.ExitCode != 0)
                {
                    // "Stream map '0:a:0' matches no streams" is how ffmpeg says that a video has no sound
                    var noSound = result.Messages.Contains("matches no streams", StringComparison.OrdinalIgnoreCase);
                    throw new VoiceOverException(
                        noSound ? "The video has no sound." : "ffmpeg could not make the sound: " + FfmpegProcess.LastMessage(result.Messages, result.ExitCode),
                        noSound ? VoiceOverFailure.NoSound : VoiceOverFailure.SoundFailed);
                }

                AtomicFile.Replace(partial, wavPath);
            }
            finally
            {
                AtomicFile.TryDelete(partial);
            }
        }
    }
}
