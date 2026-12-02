using System.Diagnostics;
using System.Globalization;

namespace PhotoLiker.VoiceOver.Tests;

/// <summary>A folder in the temporary folder that is removed when the test is over.</summary>
internal sealed class TempFolder : IDisposable
{
    public string Path { get; } = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "PhotoLikerVoiceTests_" + Guid.NewGuid().ToString("N"));

    public TempFolder() => Directory.CreateDirectory(Path);

    public string File(string name) => System.IO.Path.Combine(Path, name);

    public void Dispose()
    {
        try
        {
            Directory.Delete(Path, recursive: true);
        }
        catch (IOException)
        {
            // Something still holds a file; the temporary folder is cleaned up some day
        }
    }
}

/// <summary>The ffmpeg that comes with the program (PhotoLikerUI\ffmpeg\ffmpeg.exe, in the repository) and short test videos made with it. The tests that need it do nothing where it is not there.</summary>
internal static class RealFfmpeg
{
    internal static string? Path { get; } = Find();

    private static string? Find()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !System.IO.File.Exists(System.IO.Path.Combine(directory.FullName, "PhotoLiker.sln")))
            directory = directory.Parent;

        var path = directory is null ? null : System.IO.Path.Combine(directory.FullName, "PhotoLikerUI", "ffmpeg", "ffmpeg.exe");
        return path is not null && System.IO.File.Exists(path) ? path : null;
    }

    /// <summary>A video of <paramref name="seconds"/> seconds (in MPEG-4 part 2 unless <paramref name="codec"/> says otherwise; FilmCraft has no decoder for that one): a test pattern, with the sound of <paramref name="audio"/> (a WAV file) when there is one, else with no sound track at all.</summary>
    internal static string? MakeVideo(string folder, string name, double seconds, string? audio = null, string codec = "mpeg4")
    {
        if (Path is null)
            return null;

        var file = System.IO.Path.Combine(folder, name);
        var arguments = new List<string> { "-y", "-hide_banner", "-loglevel", "error", "-f", "lavfi", "-i", "testsrc2=size=320x240:rate=25" };
        if (audio is not null)
        {
            arguments.AddRange(["-i", audio, "-c:a", "aac", "-shortest"]);
        }

        arguments.AddRange(["-t", seconds.ToString(CultureInfo.InvariantCulture), "-c:v", codec, "-pix_fmt", "yuv420p", file]);
        Run(arguments);
        return file;
    }

    /// <summary>What ffmpeg says about a file (its streams, with their languages and names, and its length): the messages of <c>ffmpeg -i file</c>.</summary>
    internal static string Describe(string file)
    {
        var start = new ProcessStartInfo(Path!) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardError = true, RedirectStandardInput = true };
        foreach (var argument in new[] { "-hide_banner", "-i", file })
            start.ArgumentList.Add(argument);

        using var process = Process.Start(start)!;
        process.StandardInput.Close();
        var messages = process.StandardError.ReadToEnd();
        process.WaitForExit();
        return messages;
    }

    /// <summary>Runs ffmpeg with these arguments (to take a track out of a video, for instance).</summary>
    internal static void Execute(params string[] arguments) => Run(["-y", "-hide_banner", "-loglevel", "error", .. arguments]);

    private static void Run(IEnumerable<string> arguments)
    {
        var start = new ProcessStartInfo(Path!) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardError = true, RedirectStandardInput = true };
        foreach (var argument in arguments)
            start.ArgumentList.Add(argument);

        using var process = Process.Start(start)!;
        process.StandardInput.Close();
        var messages = process.StandardError.ReadToEnd();
        process.WaitForExit();
        if (process.ExitCode != 0)
            throw new InvalidOperationException("ffmpeg could not make the test video: " + messages);
    }
}

/// <summary>Where the real models are, when this computer has them (the program downloads them to its models folder); the tests that need one do nothing where it is not there.</summary>
internal static class RealModels
{
    internal static string Folder { get; } = Environment.GetEnvironmentVariable("PHOTOLIKER_TEST_MODELS") is { Length: > 0 } custom
        ? custom
        : System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "PhotoLiker", "models");

    private static string? Find(string folder, string file)
    {
        var path = System.IO.Path.Combine(Folder, folder, file);
        return System.IO.File.Exists(path) ? path : null;
    }

    internal static string? Segmentation { get; } = Find("pyannote-segmentation-3.0", "pyannote-segmentation-3.0.onnx");

    internal static string? Embedding { get; } = Find("wespeaker-resnet34-lm", "wespeaker_en_voxceleb_resnet34_LM.onnx");

    internal static string? Whisper { get; } = Find("whisper", "ggml-small.bin") ?? Find("whisper", "ggml-base.bin");
}

/// <summary>Speech made with the voices that Windows has (English ones come with every Windows), to try the steps with real voices.</summary>
internal static class Speech
{
    /// <summary>The names of the voices to use, the first that is installed for each wish (a man, a woman, another man, another woman).</summary>
    internal static readonly string[] Voices = ["Microsoft David", "Microsoft Zira", "Microsoft Mark", "Microsoft Hazel"];

    internal static bool Has(string name) => WindowsVoiceEngine.Voices("en").Any(v => v.Id.Equals(name, StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// Says the lines one after the other, each by its voice, with a pause between them, and writes one 16 kHz mono WAV. Returns the file and when each line begins and ends (the truth to check a
    /// diarizer against).
    /// </summary>
    internal static async Task<(string Wav, List<(double Start, double End, int Voice)> Truth)> ConversationAsync(string folder, IReadOnlyList<(int Voice, string Text)> lines, double pause = 0.6)
    {
        var engine = new WindowsVoiceEngine();
        var all = new List<float>();
        var truth = new List<(double, double, int)>();
        var index = 0;
        foreach (var (voice, text) in lines)
        {
            var info = new VoiceInfo("windows", Voices[voice], Voices[voice], "en");
            var part = System.IO.Path.Combine(folder, $"line{index++}.wav");
            await engine.SynthesizeAsync(text, info, 1.0, part, CancellationToken.None);
            var pcm = WavFile.Read(part);
            var samples = WavFile.Resample(pcm.Samples, pcm.SampleRate, 16000);
            all.AddRange(new float[(int)(pause * 16000)]);
            var start = all.Count / 16000.0;
            all.AddRange(samples);
            truth.Add((start, all.Count / 16000.0, voice));
        }

        all.AddRange(new float[(int)(pause * 16000)]);
        var wav = System.IO.Path.Combine(folder, "conversation.wav");
        WavFile.Write(wav, [.. all], 16000);
        return (wav, truth);
    }
}
