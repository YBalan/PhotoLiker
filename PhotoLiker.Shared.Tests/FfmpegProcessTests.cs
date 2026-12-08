using System.ComponentModel;
using System.Diagnostics;

namespace PhotoLiker.Shared.Tests;

public class FfmpegProcessTests
{
    [Theory]
    [InlineData("something\nNo such file\n\n", 1, "No such file")]
    [InlineData("  \n", 3, "exit code 3")]
    [InlineData("", 4, "exit code 4")]
    [InlineData("only one line", 1, "only one line")]
    [InlineData("first\r\nlast one \r\n", 1, "last one")]
    [InlineData("first\nsecond\nLast reason  \n\n", 1, "Last reason")]
    [InlineData("\r\n\r\n", 4, "exit code 4")]
    public void TheReasonFfmpegStopped_IsItsLastMessage(string messages, int exitCode, string expected) =>
        Assert.Equal(expected, FfmpegProcess.LastMessage(messages, exitCode));

    [Fact]
    public void AProgramThatIsNotThere_IsAWin32Exception()
    {
        Assert.Throws<Win32Exception>(() => FfmpegProcess.Start(Path.Combine(Path.GetTempPath(), "no-such-ffmpeg-" + Guid.NewGuid().ToString("N") + ".exe"), ["-version"]));
    }

    [Fact]
    public async Task AStartedProgram_RunsToTheEnd_AndWhatItWritesCanBeRead()
    {
        // `dotnet` itself stands in for ffmpeg
        using var process = FfmpegProcess.Start("dotnet", ["--list-runtimes"]);

        var output = await process.StandardOutput.ReadToEndAsync();
        await process.WaitForExitAsync();

        Assert.Equal(0, process.ExitCode);
        Assert.Contains("Microsoft.NETCore.App", output);
    }

    [Fact]
    public async Task AProgramThatAsksForInput_FindsItClosedAtOnce()
    {
        // `more` reads its standard input until it ends: it only finishes because Start closed it
        using var process = FfmpegProcess.Start("cmd", ["/c", "more"]);

        using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(20));
        await process.WaitForExitAsync(limit.Token);

        Assert.True(process.HasExited);
    }

    [Fact]
    public async Task StoppingAProcessThatHasEnded_IsNoError()
    {
        using var process = FfmpegProcess.Start("dotnet", ["--version"]);
        await process.WaitForExitAsync();

        FfmpegProcess.Kill(process);

        Assert.True(process.HasExited);
    }

    [Fact]
    public async Task AProgramThatIsStillRunning_IsStopped()
    {
        var waiting = new ProcessStartInfo("powershell", ["-NoProfile", "-Command", "Start-Sleep -Seconds 60"]) { CreateNoWindow = true, UseShellExecute = false };
        using var process = Process.Start(waiting)!;

        FfmpegProcess.Kill(process);

        using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(20));
        await process.WaitForExitAsync(limit.Token);
        Assert.True(process.HasExited);
    }

    [Fact]
    public void WhenStoppingReturns_TheProcessIsGone_SoTheFilesItHeldCanBeDeleted()
    {
        // Windows only begins to end a process when it is told to, and what is deleted straight after a stop may still be held (the release of 4.8.28 failed on it). A process with a lot of memory takes
        // long enough to end for that to be seen every time
        const string holding = "$held = [byte[]]::new(128MB); for ($i = 0; $i -lt $held.Length; $i += 4096) { $held[$i] = 1 }; 'ready'; Start-Sleep -Seconds 60";
        for (var n = 0; n < 3; n++)
        {
            using var process = FfmpegProcess.Start("powershell", ["-NoProfile", "-Command", holding]);
            Assert.Equal("ready", process.StandardOutput.ReadLine());

            FfmpegProcess.Kill(process);

            Assert.True(process.WaitForExit(0), $"still ending after the stop (try {n + 1})"); // not HasExited: that is true before the process is gone
        }
    }
}
