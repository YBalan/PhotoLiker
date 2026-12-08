using System.ComponentModel;
using System.Diagnostics;
using System.Text;

namespace PhotoLiker.Shared
{
    /// <summary>Starting ffmpeg, stopping it, and telling why it stopped. What a library does with the process (what it reads, what it makes of a failure) is its own.</summary>
    public static class FfmpegProcess
    {
        /// <summary>The ffmpeg that comes with the program (ffmpeg\ffmpeg.exe beside it), else the one on the PATH.</summary>
        public static string Resolve()
        {
            var local = Path.Combine(AppContext.BaseDirectory, "ffmpeg", "ffmpeg.exe");
            return File.Exists(local) ? local : "ffmpeg";
        }

        /// <summary>
        /// Starts ffmpeg with the arguments (each one is passed as it is, no quoting to get wrong), its output and messages redirected so that the caller reads them, and nothing it
        /// could ask for typed in: the input is closed at once, so ffmpeg never waits for a key.
        /// </summary>
        /// <exception cref="Win32Exception">The program could not be started (there is no ffmpeg at <paramref name="executable"/>).</exception>
        public static Process Start(string executable, IEnumerable<string> arguments)
        {
            var start = new ProcessStartInfo(executable)
            {
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                RedirectStandardInput = true,
                UseShellExecute = false,
                CreateNoWindow = true,
                StandardErrorEncoding = Encoding.UTF8,
            };
            foreach (var argument in arguments)
                start.ArgumentList.Add(argument);

            var process = Process.Start(start) ?? throw new Win32Exception($"{executable} did not start.");
            try
            {
                process.StandardInput.Close();
            }
            catch
            {
                process.Dispose();
                throw;
            }

            return process;
        }

        // A stopped process is gone in milliseconds; one that is not is not waited for longer than this, so that a stop never hangs the program
        private const int StopMilliseconds = 10_000;

        /// <summary>
        /// Stops the process and everything it started, and returns when it is gone: Windows only begins to end a process when it is told to, and for a moment its files are still held, so that the half made ones
        /// could not be deleted. One that has ended by itself in the meantime is not an error.
        /// </summary>
        public static void Kill(Process process)
        {
            try
            {
                if (!process.HasExited)
                    process.Kill(entireProcessTree: true);
            }
            catch (Exception ex) when (ex is InvalidOperationException or Win32Exception)
            {
                // it ended by itself in the meantime
            }

            try
            {
                process.WaitForExit(StopMilliseconds); // for one that "has exited" too: it says so as soon as it has its exit code, before its files are let go
            }
            catch (Exception ex) when (ex is InvalidOperationException or Win32Exception)
            {
                // there is no process to wait for
            }
        }

        /// <summary>The last thing ffmpeg wrote, which is the reason it stopped; its exit code when it wrote nothing.</summary>
        public static string LastMessage(string messages, int exitCode) =>
            messages.Split('\n').Select(line => line.Trim()).LastOrDefault(line => line.Length > 0) ?? $"exit code {exitCode}";
    }
}
