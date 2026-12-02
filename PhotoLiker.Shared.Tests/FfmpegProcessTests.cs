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
}
