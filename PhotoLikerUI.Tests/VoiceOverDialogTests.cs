using System.Net;
using System.Reflection;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using System.Threading.Channels;
using PhotoLiker.Core;
using PhotoLiker.Manuscripts.Cloud;
using PhotoLiker.VoiceOver;

namespace PhotoLikerUI.Tests;

/// <summary>A speech model of the tests: "hears" a fixed talk of two speakers at once and remembers what it was asked.</summary>
internal sealed class StandInRecognizer : IWordRecognizer
{
    public string? Language;
    public string? Prompt;
    public int Calls;

    /// <summary>When set, the model waits for this before it answers (and gives up when it is stopped).</summary>
    public TaskCompletionSource? Gate;

    /// <summary>When set, the model "hears" these words instead of the talk of two speakers (the person's own voice that was recorded).</summary>
    public Word[]? Words;

    public async Task<Transcript> TranscribeAsync(string wavPath, string language, string? prompt, int threads, IProgress<double>? progress, CancellationToken cancellationToken)
    {
        Calls++;
        Language = language;
        Prompt = prompt;
        progress?.Report(0.5);
        if (Gate is { } gate)
            await gate.Task.WaitAsync(cancellationToken);

        return new Transcript
        {
            Language = "uk",
            Duration = 2,
            Words = Words is { } said ? [.. said] : [new Word("Привіт,", 0.1, 0.4), new Word("це", 0.45, 0.6), new Word("Лена.", 0.65, 1.0), new Word("Добрий", 1.2, 1.5), new Word("день.", 1.55, 1.9)],
        };
    }

    public void Dispose()
    {
    }
}

internal sealed class StandInDiarizer : IDiarizer
{
    public Task<IReadOnlyList<SpeakerTurn>> DiarizeAsync(string wavPath, DiarizerOptions options, IProgress<double>? progress, CancellationToken cancellationToken)
    {
        progress?.Report(1);
        return Task.FromResult<IReadOnlyList<SpeakerTurn>>([new SpeakerTurn(0, 1.1, 0), new SpeakerTurn(1.1, 2, 1)]);
    }

    public void Dispose()
    {
    }
}

/// <summary>A voice engine of the tests: a tone as long as the text, which voices there are, and what it was asked to say.</summary>
internal sealed class StandInVoices(string id = "tone", bool noVoices = false, int joinCharacters = 0) : IVoiceEngine
{
    public string Id => id;

    public int JoinCharacters => joinCharacters;

    public List<string> Said { get; } = [];

    public Task<IReadOnlyList<VoiceInfo>> VoicesAsync(string language, CancellationToken cancellationToken) => Task.FromResult<IReadOnlyList<VoiceInfo>>(
        noVoices ? [] : [new VoiceInfo(id, "low", "Low", language, "Male"), new VoiceInfo(id, "high", "High", language, "Female")]);

    public Task SynthesizeAsync(string text, VoiceInfo voice, double speed, string wavPath, CancellationToken cancellationToken)
    {
        Said.Add(voice.Id + ": " + text);
        var hertz = voice.Id == "low" ? 150 : 300;
        WavFile.Write(wavPath, [.. Enumerable.Range(0, (int)(24000 * 0.04 * text.Length)).Select(i => 0.4f * (float)Math.Sin(2 * Math.PI * hertz * i / 24000.0))], 24000);
        return Task.CompletedTask;
    }
}

/// <summary>FilmCraft in memory: answers the way the real one does (import, commands, export) and writes the video file the export names.</summary>
internal sealed class StandInFilmCraft : IMcpChannel
{
    private readonly Channel<string?> _lines = Channel.CreateUnbounded<string?>();

    public List<string> Commands { get; } = [];

    /// <summary>How many files each import was given.</summary>
    public List<int> Imported { get; } = [];

    /// <summary>The files that were imported, in the order they were given (the video, the voice, ...).</summary>
    public List<string> ImportedFiles { get; } = [];

    /// <summary>A real video to write as the finished one (a copy of it) instead of the pretend one: for what is done to the finished video afterwards.</summary>
    public string? FinishedVideo { get; set; }

    public Task SendAsync(string line, CancellationToken cancellationToken)
    {
        var message = JsonNode.Parse(line)!;
        if (message["id"] is null || message["method"] is null)
            return Task.CompletedTask;

        JsonNode result = new JsonObject();
        if (message["method"]!.GetValue<string>() == "tools/call")
        {
            var name = message["params"]!["name"]!.GetValue<string>();
            string text;
            if (name == "media_import")
            {
                var count = message["params"]!["arguments"]!["paths"]!.AsArray().Count; // the video and the voice, and the sound recorded separately when there is one
                Imported.Add(count);
                ImportedFiles.AddRange(message["params"]!["arguments"]!["paths"]!.AsArray().Select(path => path!.GetValue<string>()));
                text = "{\"errors\":[],\"items\":[" + string.Join(',', Enumerable.Range(1, count)) + "]}";
            }
            else
            {
                var id = message["params"]!["arguments"]!["id"]!.GetValue<string>();
                Commands.Add(id);
                if (id is "file.exportMedia" or "file.saveAs")
                {
                    var arguments = message["params"]!["arguments"]!["params"]!;
                    var path = arguments["path"]!.GetValue<string>();
                    if (id == "file.exportMedia" && FinishedVideo is not null)
                    {
                        File.Copy(FinishedVideo, path, overwrite: true);
                    }
                    else
                    {
                        File.WriteAllText(path, id == "file.saveAs" ? "a pretend project" : "a pretend video");
                    }

                    if (id == "file.exportMedia" && arguments["captionSidecar"] is not null)
                        File.WriteAllText(Path.ChangeExtension(path, ".srt"), "pretend subtitles"); // beside the video, as FilmCraft does
                }
                text = "{\"offlineMedia\":[]}";
            }

            result = new JsonObject { ["content"] = new JsonArray(new JsonObject { ["type"] = "text", ["text"] = text }), ["isError"] = false };
        }

        _lines.Writer.TryWrite(new JsonObject { ["jsonrpc"] = "2.0", ["id"] = message["id"]!.DeepClone(), ["result"] = result }.ToJsonString());
        return Task.CompletedTask;
    }

    public async Task<string?> ReceiveAsync(CancellationToken cancellationToken) => await _lines.Reader.ReadAsync(cancellationToken);

    public void Dispose()
    {
    }
}

/// <summary>The small player of the window, in memory: remembers where it was asked to show the video, and what was set on it. (The real one needs the engine of VLC and would start a player on the desktop.)</summary>
internal sealed class StandInPreview : Panel, IVideoPreview
{
    public Control View => this;

    public string? CurrentFile { get; private set; }

    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    public bool IsPlaying { get; set; }

    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    public int Volume { get; set; } = -1; // -1: the window has not said

    /// <summary>Where the video is now (milliseconds): a test moves it.</summary>
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    public long TimeMs { get; set; }

    /// <summary>How long the video is (milliseconds); a test says (0: not known).</summary>
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    public long LengthMs { get; set; }

    /// <summary>Every place the video was asked to be shown at (milliseconds).</summary>
    public List<long> Shown { get; } = [];

    public int Pauses { get; private set; }

    public int Stops { get; private set; }

    public IReadOnlyList<long>? Marks { get; private set; }

    public string? Caption { get; private set; }

    public event Action<long>? TimeChanged;

    public event Action<string, bool>? Failed;

    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    public Func<long, string?>? SaidAt { get; set; }

    public Task ShowAtAsync(string path, long startMs)
    {
        CurrentFile = path;
        Shown.Add(startMs);
        return Task.CompletedTask;
    }

    public void Pause()
    {
        Pauses++;
        IsPlaying = false;
    }

    /// <summary>Every place the video was asked to play from (milliseconds).</summary>
    public List<long> PlayedFrom { get; } = [];

    /// <summary>Plays from a place: the video is at it and moving (unless <see cref="PlaysAtOnce"/> is off: a player that was told to play and does not). A test moves it on with <see cref="TimeMs"/>.</summary>
    public Task PlayFromAsync(string path, long startMs)
    {
        CurrentFile = path;
        PlayedFrom.Add(startMs);
        TimeMs = startMs;
        IsPlaying = PlaysAtOnce && PlayFailsWith is null;
        if (PlayFailsWith is { } message)
            Failed?.Invoke(message, false); // a player that cannot play the video says so by itself
        return Task.CompletedTask;
    }

    /// <summary>When set, playing fails: the player raises <see cref="Failed"/> with this.</summary>
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    public string? PlayFailsWith { get; set; }

    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    public bool PlaysAtOnce { get; set; } = true;

    public event Action? Ended;

    /// <summary>The video plays to its end (by itself): it is not playing any more.</summary>
    public void RaiseEnded()
    {
        IsPlaying = false;
        Ended?.Invoke();
    }

    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    public bool Locked { get; set; }

    public Task StopAsync()
    {
        Stops++;
        CurrentFile = null;
        return Task.CompletedTask;
    }

    public void SetMarks(IReadOnlyList<long>? places, IReadOnlyList<long>? spoken = null) => Marks = places;

    public void SetCaption(string? text) => Caption = text;

    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    public bool KeepCaptionRoom { get; set; }

    public void RaiseTime(long at) => TimeChanged?.Invoke(at);

    public void RaiseFailure(string message, bool engineProblem) => Failed?.Invoke(message, engineProblem);
}

/// <summary>A microphone that gives the sound a test pushes into it while it is started (the real one needs a sound card, and records the room).</summary>
internal sealed class StandInMicrophone(int sampleRate = 16000) : IMicrophone
{
    public int SampleRate { get; } = sampleRate;

    public bool Started { get; private set; }

    public bool Disposed { get; private set; }

    public int Starts { get; private set; }

    public int Stops { get; private set; }

    public event Action<short[], int>? Samples;

    public event Action<Exception>? Failed;

    public void Start()
    {
        Started = true;
        Starts++;
    }

    public void Stop()
    {
        Started = false;
        Stops++;
    }

    /// <summary>Sound comes from the microphone (nothing does while it is not started).</summary>
    public void Push(short[] samples)
    {
        if (Started)
            Samples?.Invoke(samples, samples.Length);
    }

    /// <summary>The device is taken away by itself (unplugged).</summary>
    public void Fail(string reason)
    {
        Started = false;
        Failed?.Invoke(new IOException(reason));
    }

    public void Dispose() => Disposed = true;
}

/// <summary>The speakers of the pretend computer: a sound that is "played" makes no noise; the test says when it is over.</summary>
internal sealed class StandInPlayback(string file, TimeSpan length) : IAudioPlayback
{
    public string File { get; } = file;

    public TimeSpan Length { get; } = length;

    public TimeSpan Position { get; set; }

    /// <summary>How loud what is "played" is (0 to 1), for as long as it plays: a constant, so that a test looks at the bar when it likes.</summary>
    public double Loudness { get; set; }

    public double TakeLevel() => Playing ? Loudness : 0;

    public bool Playing { get; private set; }

    public bool Disposed { get; private set; }

    public int Plays { get; private set; }

    public int Stops { get; private set; }

    public event Action<Exception?>? Finished;

    public void Play()
    {
        Playing = true;
        Plays++;
    }

    public void Stop()
    {
        Playing = false;
        Stops++;
    }

    /// <summary>The sound is over by itself (or the device took it away: the reason).</summary>
    public void End(Exception? reason = null)
    {
        Playing = false;
        Finished?.Invoke(reason);
    }

    public void Dispose() => Disposed = true;
}

/// <summary>The Computer voice window opened for real, with stand-ins for everything that is big or outside (the models, the voices, the AI services, FilmCraft).</summary>
[Collection(WindowsCollection.Name)]
public sealed partial class VoiceOverDialogTests : IDisposable
{
    private readonly TempFolder _folder = new();
    private string SettingsFile => _folder.File("voice-over-settings.json");

    public VoiceOverDialogTests() => new GlobalConfig { ColorizeBar = false }.Save();

    public void Dispose() => _folder.Dispose();

    private string? Video(string name = "talk.mp4") => TestFfmpeg.Path is null ? null : TestFfmpeg.MakeMp4(_folder.Path, name, "2020-01-01T00:00:00Z", seconds: 2, sound: true);

    private string FakeProgram()
    {
        var path = _folder.File("filmcraft-cli.exe");
        File.WriteAllText(path, "not really");
        return path;
    }

    private sealed record Doubles(StandInRecognizer Recognizer, StandInDiarizer Diarizer, StandInVoices Voices, StandInFilmCraft Film)
    {
        /// <summary>The player of the window; made on the window's own thread when the window first needs it (null until then).</summary>
        public StandInPreview? Preview { get; set; }

        /// <summary>The microphones of the pretend computer, the default first (a test changes the list).</summary>
        public List<MicrophoneInfo> Microphones { get; set; } = [new("mic-a", "Microphone A (pretend)", true), new("mic-b", "Microphone B (pretend)", false)];

        /// <summary>The microphones that were opened, in order, and the ids they were asked for (null: the default).</summary>
        public List<StandInMicrophone> Opened { get; } = [];

        public List<string?> OpenedIds { get; } = [];

        /// <summary>When set, opening a microphone fails with this.</summary>
        public VoiceOverException? OpenFails { get; set; }

        /// <summary>Whether the player of the window plays as soon as it is told to (a test turns it off).</summary>
        public bool PreviewPlaysAtOnce { get; set; } = true;

        /// <summary>When set, the player of the window cannot play the video and says this.</summary>
        public string? PreviewFailsWith { get; set; }

        /// <summary>The sounds that were opened for listening, in order.</summary>
        public List<StandInPlayback> Listened { get; } = [];

        /// <summary>When set, a sound cannot be opened for listening, with this.</summary>
        public VoiceOverException? ListenFails { get; set; }
    }

    private (VoiceOverEnvironment Environment, Doubles Doubles) Env(Func<string, string, CancellationToken, Task<string>>? chat = null, IReadOnlyList<string>? people = null, bool declineModels = false, StandInVoices? voices = null, Func<IReadOnlyList<VoiceInfo>, Task<bool>>? piper = null,
        Func<Task<bool>>? fixModel = null, Func<Task<bool>>? videoEngine = null, HttpMessageHandler? cloud = null, Func<Task<string?>>? speechModel = null,
        Func<Uri, string, CancellationToken, Task<ILiveConnection>>? live = null)
    {
        var doubles = new Doubles(new StandInRecognizer(), new StandInDiarizer(), voices ?? new StandInVoices(), new StandInFilmCraft());
        var environment = new VoiceOverEnvironment
        {
            EnsureTextFixModel = fixModel,
            EnsureVideoEngine = videoEngine,
            NewPreview = () => doubles.Preview = new StandInPreview { PlaysAtOnce = doubles.PreviewPlaysAtOnce, PlayFailsWith = doubles.PreviewFailsWith },
            ListMicrophones = () => doubles.Microphones, // no test touches a real sound card: a build machine has none, and the room is not to be recorded
            OpenMicrophone = id =>
            {
                doubles.OpenedIds.Add(id);
                if (doubles.OpenFails is { } failure)
                    throw failure;

                var microphone = new StandInMicrophone();
                doubles.Opened.Add(microphone);
                return microphone;
            },
            OpenPlayback = file => // no test makes a noise, and a build machine has no speakers
            {
                if (doubles.ListenFails is { } failure)
                    throw failure;

                var playback = new StandInPlayback(file, TimeSpan.FromSeconds(2.4));
                doubles.Listened.Add(playback);
                return playback;
            },
            CloudHandler = cloud,
            OpenLive = live ?? ((_, _, _) => throw new InvalidOperationException("no test reaches the real Internet")),
            ModelsFolder = _folder.File("models"),
            Ai = AiServiceSettings.Load(_folder.File("ai.json"), new MaskingProtector()),
            Ffmpeg = TestFfmpeg.Path,
            EnsureSpeechModel = speechModel ?? (() => Task.FromResult<string?>(declineModels ? null : "whisper.bin")),
            EnsureSpeakerModels = () => Task.FromResult<(string, string)?>(declineModels ? null : ("segmentation.onnx", "embedding.onnx")),
            EnsureVoices = piper,
            NewRecognizer = _ => doubles.Recognizer,
            NewDiarizer = (_, _) => doubles.Diarizer,
            NewEngine = id => id is "openai" or "gemini" ? null : doubles.Voices, // the stand-in is the voice of Piper and of Windows; the services of the Internet need keys
            FindFilmCraft = configured => !string.IsNullOrWhiteSpace(configured) && File.Exists(configured) ? configured : null,
            Chat = chat,
            NewFilmCraft = _ => new FilmCraftMaker(() => doubles.Film),
            PeopleNames = () => people ?? [],
        };
        return (environment, doubles);
    }

    // The finished video of these tests is a pretend one (FilmCraft is in memory and writes a few words, or a copy of a tiny video), which is H.264 at best: the codec of the windows made here is H.264, as the
    // finished video they make is, unless a test says another (the ones that are about the codec do). The replicas and the voice track are WAV (the tests read them as WAV), unless a test says MP3 (the ones that are about it do)
    private VoiceOverDialog Create(string? video, VoiceOverEnvironment environment, bool dark = false, VoiceOverSettings? settings = null, FinalVideoCodec codec = FinalVideoCodec.H264, AudioFileFormat audio = AudioFileFormat.Wav, Rectangle? screen = null)
    {
        settings ??= new VoiceOverSettings { Engine = "tone", FilmCraftPath = FakeProgram() };
        settings.VideoCodec = codec;
        settings.AudioFormat = audio;
        settings.Save(SettingsFile);
        var before = VoiceOverDialog.WorkingAreaOfScreen;
        if (screen is { } given)
            VoiceOverDialog.WorkingAreaOfScreen = () => given; // a screen of the test's own
        else if (OnTheScreenOfTheRunner)
            VoiceOverDialog.WorkingAreaOfScreen = () => new Rectangle(0, 0, 1024, int.TryParse(Environment.GetEnvironmentVariable("PHOTOLIKER_UI_TESTS_CI_SCREEN_HEIGHT"), out var height) ? height : 728); // the screen of the runner (1024 x 768 with the taskbar): the window is made from it, as it is there

        try
        {
            return new VoiceOverDialog(video, dark, SettingsFile, environment)
            {
                AskVideoPath = video is null ? (_, _, _) => null : null, // a window without a video asks for one when it opens: nobody answers
            };
        }
        finally
        {
            VoiceOverDialog.WorkingAreaOfScreen = before;
        }
    }

    /// <summary>
    /// Set <c>PHOTOLIKER_UI_TESTS_CI_SCREEN=1</c> to run the windows of these tests as the 1024 x 768 screen of the GitHub runner makes them (the window opens no bigger than its screen: 968 x 629 inside,
    /// what the constructor makes of that screen), so that what only fails on the runner can be seen here. A test that needs the room of the real window makes it with <see cref="Roomy"/> and does not mind.
    /// </summary>
    private static bool OnTheScreenOfTheRunner { get; } = Environment.GetEnvironmentVariable("PHOTOLIKER_UI_TESTS_CI_SCREEN") == "1";

    /// <summary>
    /// The window at the size it is meant to have (1500 x 960), whatever the screen. A window opens no bigger than the screen it is on (the release CI has 1024 x 768, which leaves the splitters
    /// 421 px for the steps instead of 430 and the script column too low to drag the speakers' bar), and a test about where the splitters go needs the room of the real window. Windows keeps a window
    /// within the screen unless its MaximumSize says it may be bigger. Used in the function that makes the window, before it is shown (the splitters are placed when it is).
    /// </summary>
    private static VoiceOverDialog Roomy(VoiceOverDialog dialog, int height = 960)
    {
        dialog.MaximumSize = new Size(4000, 3000);
        dialog.ClientSize = new Size(1500, height);
        return dialog;
    }

    private static async Task Opened(VoiceOverDialog dialog) =>
        Assert.True(await Ui.Until(() => dialog.VideoPath is not null && dialog.InfoText.Length > 0 && !dialog.IsRunning && dialog.StatusText != VoiceOverStrings.StatusReading, 30000), $"the video was read ({dialog.StatusText})");

    private static async Task Heard(VoiceOverDialog dialog) => Assert.True(await dialog.ListenAsync(), $"the video was heard ({dialog.StatusText})");

    // ── Opening ─────────────────────────────────────────────────────────────

    [Fact]
    public void TheWindow_WithoutAVideo_AsksForOne_AndWhenNobodyAnswers_SaysSo()
    {
        var (environment, _) = Env();
        using var _ = TestFfmpeg.Use();
        Ui.Run(() => Create(null, environment), async form =>
        {
            var dialog = (VoiceOverDialog)form;
            Assert.True(await Ui.Until(() => dialog.StatusText == VoiceOverStrings.StatusPickVideo, 10000), dialog.StatusText);

            Assert.Null(dialog.VideoPath);
            Assert.Equal(VoiceOverStrings.NoVideo, dialog.InfoText);
            Assert.False(dialog.ListenButton.Enabled);
            Assert.False(dialog.DoAllButton.Enabled);
            Assert.False(dialog.TranslateAllButton.Enabled);
            Assert.False(dialog.VoiceButton.Enabled);
            Assert.False(dialog.MakeVideoButton.Enabled);
            Assert.False(dialog.StopButton.Enabled);
            Assert.True(dialog.CloseButton.Enabled);
            Assert.Same(dialog.CloseButton, dialog.CancelButton); // Escape closes it
        });
    }

    [Fact]
    public void TheWindow_ReadsTheVideo_AndProposesTheFolderOfTheWork()
    {
        var video = Video();
        if (video is null)
            return;

        var (environment, _) = Env();
        using var _ = TestFfmpeg.Use();
        Ui.Run(() => Create(video, environment), async form =>
        {
            var dialog = (VoiceOverDialog)form;
            await Opened(dialog);

            Assert.Equal(video, dialog.VideoPath);
            Assert.Equal(video, dialog.VideoBox.Text);
            Assert.Equal(VoiceOverWork.DefaultFolder(video), dialog.FolderBox.Text);
            Assert.Contains("long", dialog.InfoText);
            Assert.True(dialog.ListenButton.Enabled);
            Assert.True(dialog.DoAllButton.Enabled);
            Assert.False(dialog.TranslateAllButton.Enabled); // nothing to translate yet
            Assert.False(dialog.VoiceButton.Enabled);
            Assert.False(dialog.MakeVideoButton.Enabled);
            Assert.Equal(0, dialog.ScriptGrid.Rows.Count);
            Assert.Contains(VoiceOverStrings.NoSpeakersYet, Labels(dialog.SpeakersPanel));
        });
    }

    private static IEnumerable<string> Labels(Control root) => Ui.Controls<Label>(root).Select(l => l.Text);

    // ── 1. Hearing ──────────────────────────────────────────────────────────

    [Fact]
    public void Hear_MakesTheScript_WithItsSpeakers_AndLeavesTheFilesOfTheSteps()
    {
        var video = Video();
        if (video is null)
            return;

        var (environment, doubles) = Env();
        using var _ = TestFfmpeg.Use();
        Ui.Run(() => Create(video, environment, settings: new VoiceOverSettings { Engine = "tone", SourceLanguage = "uk", Glossary = "Olena = Lena" }), async form =>
        {
            var dialog = (VoiceOverDialog)form;
            await Opened(dialog);

            await Heard(dialog);

            var script = dialog.Script!;
            Assert.Equal(2, script.Lines.Count);
            Assert.Equal(["Привіт, це Лена.", "Добрий день."], script.Lines.Select(l => l.Text));
            Assert.Equal([0, 1], script.Lines.Select(l => l.Speaker));
            Assert.Equal(2, dialog.ScriptGrid.Rows.Count);
            Assert.Equal("Привіт, це Лена.", dialog.ScriptGrid.Rows[0].Cells["Text"].Value);
            Assert.Equal("Speaker 1", dialog.ScriptGrid.Rows[0].Cells["Speaker"].FormattedValue);
            Assert.Equal("Speaker 2", dialog.ScriptGrid.Rows[1].Cells["Speaker"].FormattedValue);
            Assert.Equal(2, Ui.Controls<TextBox>(dialog.SpeakersPanel).Count());
            Assert.Equal(2, Ui.Controls<ComboBox>(dialog.SpeakersPanel).Count());

            // What the speech model was told: the language that was picked and the names of the glossary
            Assert.Equal("uk", doubles.Recognizer.Language);
            Assert.Equal("Olena.", doubles.Recognizer.Prompt);

            var work = dialog.Work!;
            Assert.True(File.Exists(work.AudioPath));
            Assert.True(File.Exists(work.TranscriptPath));
            Assert.True(File.Exists(work.SpeakersPath));
            Assert.True(File.Exists(work.ScriptPath));
            Assert.Equal(16000, WavFile.Read(work.AudioPath).SampleRate);
            Assert.StartsWith("Heard 2 lines from 2 speakers", dialog.StatusText);
            Assert.True(dialog.TranslateAllButton.Enabled);
            Assert.True(dialog.VoiceButton.Enabled);
            Assert.False(dialog.MakeVideoButton.Enabled); // no voice yet
            Assert.False(dialog.IsRunning);
            Assert.True(dialog.ListenButton.Enabled);
            Assert.False(dialog.StopButton.Enabled);
            Assert.False(dialog.ProgressVisible);
        }, seconds: 180);
    }

    [Fact]
    public void Hear_WhenTheModelsAreDeclined_DoesNothingAndSaysSo()
    {
        var video = Video();
        if (video is null)
            return;

        var (environment, doubles) = Env(declineModels: true);
        using var _ = TestFfmpeg.Use();
        Ui.Run(() => Create(video, environment), async form =>
        {
            var dialog = (VoiceOverDialog)form;
            await Opened(dialog);

            Assert.False(await dialog.ListenAsync());

            Assert.Equal(VoiceOverStrings.StatusModelDeclined, dialog.StatusText);
            Assert.Equal(0, doubles.Recognizer.Calls);
            Assert.Null(dialog.Script);
            Assert.False(File.Exists(Path.Combine(VoiceOverWork.DefaultFolder(video), "original-audio.wav")));
            Assert.True(dialog.ListenButton.Enabled);
        });
    }

    [Fact]
    public void Hear_AVideoWithNoSound_SaysItHasNone()
    {
        if (TestFfmpeg.Path is null)
            return;

        var silent = _folder.File("silent.mp4");
        var start = new System.Diagnostics.ProcessStartInfo(TestFfmpeg.Path) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardError = true, RedirectStandardInput = true };
        foreach (var a in new[] { "-hide_banner", "-loglevel", "error", "-y", "-f", "lavfi", "-i", "testsrc=size=160x120:rate=10:duration=1", "-c:v", "libx264", "-pix_fmt", "yuv420p", silent })
            start.ArgumentList.Add(a);
        using (var process = System.Diagnostics.Process.Start(start)!)
        {
            process.StandardInput.Close();
            process.StandardError.ReadToEnd();
            process.WaitForExit();
        }

        var (environment, _) = Env();
        using var _ = TestFfmpeg.Use();
        Ui.Run(() => Create(silent, environment), async form =>
        {
            var dialog = (VoiceOverDialog)form;
            await Opened(dialog);

            Assert.False(await dialog.ListenAsync());

            // There is nothing to hear: the window says what to do instead, and has a script ready to write the lines in
            Assert.Equal(VoiceOverStrings.StatusNoSoundWrite, dialog.StatusText);
            Assert.False(dialog.ListenButton.Enabled); // and the button that hears is off: there is nothing for it to hear
            Assert.Empty(dialog.Script!.Lines);
        });
    }

    [Fact]
    public void Hear_CanBeStopped_AndTheWindowIsUsableAgain()
    {
        var video = Video();
        if (video is null)
            return;

        var (environment, doubles) = Env();
        doubles.Recognizer.Gate = new TaskCompletionSource();
        using var _ = TestFfmpeg.Use();
        Ui.Run(() => Create(video, environment), async form =>
        {
            var dialog = (VoiceOverDialog)form;
            await Opened(dialog);

            var hearing = dialog.ListenAsync();
            Assert.True(await Ui.Until(() => doubles.Recognizer.Calls == 1 && dialog.IsRunning, 60000), dialog.StatusText);
            Assert.True(dialog.StopButton.Enabled);
            Assert.False(dialog.ListenButton.Enabled);
            Assert.False(dialog.BrowseButton.Enabled);
            Assert.True(dialog.ProgressVisible);

            dialog.StopButton.PerformClick();

            Assert.False(await hearing);
            Assert.Equal(VoiceOverStrings.StatusStopped, dialog.StatusText);
            Assert.False(dialog.IsRunning);
            Assert.True(dialog.ListenButton.Enabled);
            Assert.False(dialog.StopButton.Enabled);
            Assert.Null(dialog.Script);
        }, seconds: 180);
    }

    // ── The script: corrections, edits, names ───────────────────────────────

    private async Task<VoiceOverDialog> HeardDialog(VoiceOverDialog dialog)
    {
        await Opened(dialog);
        await Heard(dialog);
        return dialog;
    }

    [Fact]
    public void TheNamesOfTheGlossary_ProposeCorrections_AndTheTickedOnesAreMade()
    {
        var video = Video();
        if (video is null)
            return;

        var (environment, _) = Env();
        using var _ = TestFfmpeg.Use();
        Ui.Run(() => Create(video, environment, settings: new VoiceOverSettings { Engine = "tone", FilmCraftPath = FakeProgram() }), async form =>
        {
            var dialog = await HeardDialog((VoiceOverDialog)form);
            Assert.Empty(dialog.Proposals);
            Assert.True(dialog.CorrectionsNote.Visible); // "nothing to correct"
            Assert.False(dialog.ApplyCorrectionsButton.Enabled);

            dialog.NamesText = "Олена = Лена";
            dialog.RecomputeProposals(); // what the table does when a name has been typed

            Assert.Equal("Лена", dialog.Proposals.Single().Original);
            Assert.Equal("Олена", dialog.Proposals[0].Proposed);
            Assert.Single(dialog.CorrectionsList.Items);
            Assert.True(dialog.CorrectionsList.GetItemChecked(0));
            Assert.True(((string)dialog.CorrectionsList.Items[0]!).Contains("Лена → Олена"), (string)dialog.CorrectionsList.Items[0]!);
            Assert.False(dialog.CorrectionsNote.Visible);
            Assert.True(dialog.ApplyCorrectionsButton.Enabled);

            dialog.ApplyCorrectionsButton.PerformClick();

            Assert.Equal("Привіт, це Олена.", dialog.Script!.Lines[0].Text);
            Assert.Equal("Привіт, це Олена.", dialog.ScriptGrid.Rows[0].Cells["Text"].Value);
            Assert.Contains("Привіт, це Олена.", File.ReadAllText(dialog.Work!.ScriptPath));
            Assert.Empty(dialog.Proposals);
            Assert.Equal(string.Format(VoiceOverStrings.StatusCorrectionsMadeFormat, 1), dialog.StatusText);
        }, seconds: 180);
    }

    [Fact]
    public void ACorrectionThatIsNotTicked_IsNotMade()
    {
        var video = Video();
        if (video is null)
            return;

        var (environment, _) = Env();
        using var _ = TestFfmpeg.Use();
        Ui.Run(() => Create(video, environment, settings: new VoiceOverSettings { Engine = "tone", Glossary = "Олена = Лена" }), async form =>
        {
            var dialog = await HeardDialog((VoiceOverDialog)form);
            Assert.Single(dialog.Proposals);

            dialog.CorrectionsList.SetItemChecked(0, false);
            dialog.ApplyCorrectionsButton.PerformClick();

            Assert.Equal("Привіт, це Лена.", dialog.Script!.Lines[0].Text);
            await Task.CompletedTask;
        }, seconds: 180);
    }

    [Fact]
    public void AnEditInTheGrid_IsKeptInTheScriptAndItsFile_AndTheEditedTextIsWhatIsSaid()
    {
        var video = Video();
        if (video is null)
            return;

        var (environment, doubles) = Env();
        using var _ = TestFfmpeg.Use();
        Ui.Run(() => Create(video, environment), async form =>
        {
            var dialog = await HeardDialog((VoiceOverDialog)form);

            dialog.ScriptGrid.Rows[1].Cells["Text"].Value = "Добрий вечір.";
            dialog.ScriptGrid.Rows[0].Cells["Spoken"].Value = "Hello, this is Lena.";
            dialog.ScriptGrid.NotifyCurrentCellDirty(true);
            InvokeCellEnd(dialog, 1, "Text");
            InvokeCellEnd(dialog, 0, "Spoken");

            Assert.Equal("Добрий вечір.", dialog.Script!.Lines[1].Text);
            Assert.Equal("Hello, this is Lena.", dialog.Script.Lines[0].Spoken);
            var saved = Script.Load(dialog.Work!.ScriptPath)!;
            Assert.Equal("Добрий вечір.", saved.Lines[1].Text);
            Assert.Equal("Hello, this is Lena.", saved.Lines[0].Spoken);

            Assert.True(await dialog.VoiceAsync(), dialog.StatusText);
            Assert.Contains(doubles.Voices.Said, s => s.EndsWith("Hello, this is Lena."));
            Assert.Contains(doubles.Voices.Said, s => s.EndsWith("Добрий вечір."));
        }, seconds: 180);
    }

    private static void InvokeCellEnd(VoiceOverDialog dialog, int row, string column)
    {
        var index = dialog.ScriptGrid.Columns[column]!.Index;
        var method = typeof(DataGridView).GetMethod("OnCellEndEdit", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!;
        method.Invoke(dialog.ScriptGrid, [new DataGridViewCellEventArgs(index, row)]);
    }

    [Fact]
    public void TheNameOfASpeaker_IsShownInTheScript_AndKept()
    {
        var video = Video();
        if (video is null)
            return;

        var (environment, _) = Env();
        using var _ = TestFfmpeg.Use();
        Ui.Run(() => Create(video, environment), async form =>
        {
            var dialog = await HeardDialog((VoiceOverDialog)form);

            var name = Ui.Controls<TextBox>(dialog.SpeakersPanel).First(t => t.Name == "SpeakerName0");
            name.Text = "Olena";

            Assert.Equal("Olena", dialog.ScriptGrid.Rows[0].Cells["Speaker"].FormattedValue);
            Assert.Equal("Speaker 2", dialog.ScriptGrid.Rows[1].Cells["Speaker"].FormattedValue);
            Assert.Equal("Olena", Script.Load(dialog.Work!.ScriptPath)!.Speakers[0].Name);
            await Task.CompletedTask;
        }, seconds: 180);
    }

    [Fact]
    public void TheVoiceOfASpeaker_IsPickedInTheSpeakersList_AndIsTheOneThatSpeaks()
    {
        var video = Video();
        if (video is null)
            return;

        var (environment, doubles) = Env();
        using var _ = TestFfmpeg.Use();
        Ui.Run(() => Create(video, environment), async form =>
        {
            var dialog = await HeardDialog((VoiceOverDialog)form);
            Assert.Equal(2, dialog.Voices.Count);

            var second = Ui.Controls<ComboBox>(dialog.SpeakersPanel).First(c => c.Name == "SpeakerVoice1");
            Assert.Equal(3, second.Items.Count); // the program's choice, and the two voices
            second.SelectedIndex = 2; // "High"
            var first = Ui.Controls<ComboBox>(dialog.SpeakersPanel).First(c => c.Name == "SpeakerVoice0");
            first.SelectedIndex = 2; // the same one for both

            Assert.Equal("tone:high", dialog.Script!.Speakers[1].Voice);
            Assert.True(await dialog.VoiceAsync(), dialog.StatusText);

            Assert.All(doubles.Voices.Said, s => Assert.StartsWith("high:", s));
        }, seconds: 180);
    }

    [Fact]
    public void ThePeopleOfThePhotos_AreAddedToTheNamesOnce()
    {
        var (environment, _) = Env(people: ["Олена", "Мирон", "  ", "олена"]);
        using var _ = TestFfmpeg.Use();
        Ui.Run(() => Create(null, environment), async form =>
        {
            var dialog = (VoiceOverDialog)form;
            dialog.NamesText = "Мирон";

            dialog.AddPeopleButton.PerformClick();

            Assert.Equal(["Мирон", "Олена"], dialog.NamesText.Split('\n'));
            Assert.Equal(["Мирон", "Олена"], dialog.NamesGrid.Rows.Cast<DataGridViewRow>().Where(r => !r.IsNewRow).Select(r => (string)r.Cells["Term"].Value!)); // rows of the table, the empty row for a new name stays at the end
            Assert.True(dialog.NamesGrid.Rows[^1].IsNewRow);
            Assert.Equal(string.Format(VoiceOverStrings.StatusPeopleAddedFormat, 1), dialog.StatusText);

            dialog.AddPeopleButton.PerformClick(); // nobody new
            Assert.Equal(VoiceOverStrings.StatusNoPeople, dialog.StatusText);
            await Task.CompletedTask;
        });
    }

    // ── 2. The voice ────────────────────────────────────────────────────────

    [Fact]
    public void Translate_FillsTheColumnOfWhatIsSaid_WithTheAiService_AndNothingIsAskedWhenTheLanguageIsTheSame()
    {
        var video = Video();
        if (video is null)
            return;

        var asked = new List<string>();
        var (environment, _) = Env(chat: (system, user, token) =>
        {
            asked.Add(system);
            var items = JsonSerializer.Deserialize<List<Dictionary<string, JsonElement>>>(user)!;
            return Task.FromResult(JsonSerializer.Serialize(items.Select(i => new { id = i["id"].GetInt32(), text = "EN: " + i["text"].GetString() })));
        });
        using var _ = TestFfmpeg.Use();
        Ui.Run(() => Create(video, environment, settings: new VoiceOverSettings { Engine = "tone", TargetLanguage = "en", Glossary = "Olena = Lena" }), async form =>
        {
            var dialog = await HeardDialog((VoiceOverDialog)form);

            Assert.True(await dialog.TranslateAsync(), dialog.StatusText);

            Assert.Equal(["EN: Привіт, це Лена.", "EN: Добрий день."], dialog.Script!.Lines.Select(l => l.Spoken));
            Assert.Equal("EN: Привіт, це Лена.", dialog.ScriptGrid.Rows[0].Cells["Spoken"].Value);
            Assert.Equal("en", dialog.Script.SpokenLanguage);
            Assert.Contains("Ukrainian into English", asked.Single());
            Assert.Contains("Olena", asked.Single());
            Assert.Equal("EN: Привіт, це Лена.", Script.Load(dialog.Work!.ScriptPath)!.Lines[0].Spoken);
            Assert.Equal(string.Format(VoiceOverStrings.StatusTranslatedFormat, 2, "English (en)"), dialog.StatusText);
        }, seconds: 180);
    }

    // The language of the voice is picked by the text of its place in the box ("German (de)")
    private static void PickVoiceLanguage(VoiceOverDialog dialog, string code) =>
        dialog.VoiceLanguageCombo.SelectedItem = dialog.VoiceLanguageCombo.Items.Cast<object>().First(item => item.ToString()!.EndsWith($"({code})", StringComparison.Ordinal));

    private static Task<string> InLanguageOf(string system, string user)
    {
        var prefix = system.Contains("into German") ? "DE: " : "EN: ";
        var items = JsonSerializer.Deserialize<List<Dictionary<string, JsonElement>>>(user)!;
        return Task.FromResult(JsonSerializer.Serialize(items.Select(i => new { id = i["id"].GetInt32(), text = prefix + i["text"].GetString() })));
    }

    [Fact]
    public void PickingALanguageThatWasTranslatedBefore_ShowsItInToSay_AndNothingIsAskedOrLost()
    {
        var video = Video();
        if (video is null)
            return;

        var asked = 0;
        var (environment, _) = Env(chat: (system, user, token) =>
        {
            asked++;
            return InLanguageOf(system, user);
        });
        using var _ = TestFfmpeg.Use();
        Ui.Run(() => Create(video, environment, settings: new VoiceOverSettings { Engine = "tone", TargetLanguage = "en" }), async form =>
        {
            var dialog = await HeardDialog((VoiceOverDialog)form);
            Assert.True(await dialog.TranslateAsync(), dialog.StatusText);
            Assert.Equal(["EN: Привіт, це Лена.", "EN: Добрий день."], dialog.ScriptGrid.Rows.Cast<DataGridViewRow>().Select(r => (string)r.Cells["Spoken"].Value!));

            // Another language that has not been translated: To say is empty (the lines are said as they were heard), and the English is not lost
            PickVoiceLanguage(dialog, "de");
            Assert.Equal(["", ""], dialog.ScriptGrid.Rows.Cast<DataGridViewRow>().Select(r => (string)r.Cells["Spoken"].Value!));
            Assert.Equal(string.Format(VoiceOverStrings.StatusSpokenNoneFormat, "German (de)"), dialog.StatusText);
            Assert.Equal("de", dialog.Script!.SpokenLanguage);
            Assert.Equal("EN: Привіт, це Лена.", Script.Load(dialog.Work!.ScriptPath)!.Lines[0].OtherSpoken!["en"]); // kept in the file too

            Assert.True(await dialog.TranslateAsync(), dialog.StatusText);
            Assert.Equal(["DE: Привіт, це Лена.", "DE: Добрий день."], dialog.ScriptGrid.Rows.Cast<DataGridViewRow>().Select(r => (string)r.Cells["Spoken"].Value!));
            Assert.Equal(2, asked);

            // The English comes back in To say, and the service is not asked again
            PickVoiceLanguage(dialog, "en");
            Assert.Equal(["EN: Привіт, це Лена.", "EN: Добрий день."], dialog.ScriptGrid.Rows.Cast<DataGridViewRow>().Select(r => (string)r.Cells["Spoken"].Value!));
            Assert.Equal(string.Format(VoiceOverStrings.StatusSpokenBackFormat, "English (en)", 2), dialog.StatusText);
            Assert.Equal("EN: Привіт, це Лена.", Script.Load(dialog.Work!.ScriptPath)!.Lines[0].Spoken);

            PickVoiceLanguage(dialog, "de");
            Assert.Equal(["DE: Привіт, це Лена.", "DE: Добрий день."], dialog.Script.Lines.Select(l => l.Spoken));

            // The language of the video itself: nothing to translate, the lines are said as they were heard; and both translations are still there
            dialog.VoiceLanguageCombo.SelectedIndex = 0;
            Assert.Equal(["", ""], dialog.Script.Lines.Select(l => l.Spoken));
            Assert.Equal(["Привіт, це Лена.", "Добрий день."], dialog.Script.Lines.Select(l => l.ToSay));
            Assert.Equal(VoiceOverStrings.StatusSameLanguage, dialog.StatusText);
            Assert.Equal(["DE: Привіт, це Лена.", "EN: Привіт, це Лена."], [dialog.Script.Lines[0].OtherSpoken!["de"], dialog.Script.Lines[0].OtherSpoken!["en"]]);

            PickVoiceLanguage(dialog, "en");
            Assert.Equal(["EN: Привіт, це Лена.", "EN: Добрий день."], dialog.Script.Lines.Select(l => l.Spoken));
            Assert.Equal(2, asked); // nothing was asked after the two translations
        }, seconds: 180);
    }

    [Fact]
    public void OpeningAVideoAgain_ShowsTheTranslationInTheLanguageThatIsPicked_NotTheOneItWasGivenLast()
    {
        var video = Video();
        if (video is null)
            return;

        using var _ = TestFfmpeg.Use();
        var (first, _) = Env(chat: (system, user, token) => InLanguageOf(system, user));
        Ui.Run(() => Create(video, first, settings: new VoiceOverSettings { Engine = "tone", TargetLanguage = "en" }), async form =>
        {
            var dialog = await HeardDialog((VoiceOverDialog)form);
            Assert.True(await dialog.TranslateAsync(), dialog.StatusText);
        }, seconds: 180);

        // Another time the window is set to German: the English of the file is not what the voice would say, and it is not lost
        var (second, _) = Env();
        Ui.Run(() => Create(video, second, settings: new VoiceOverSettings { Engine = "tone", TargetLanguage = "de" }), async form =>
        {
            var dialog = (VoiceOverDialog)form;
            await Opened(dialog);

            Assert.Equal("de", dialog.Script!.SpokenLanguage);
            Assert.Equal(["", ""], dialog.ScriptGrid.Rows.Cast<DataGridViewRow>().Select(r => (string)r.Cells["Spoken"].Value!));
            Assert.Equal("EN: Привіт, це Лена.", dialog.Script.Lines[0].OtherSpoken!["en"]);

            PickVoiceLanguage(dialog, "en");
            Assert.Equal(["EN: Привіт, це Лена.", "EN: Добрий день."], dialog.ScriptGrid.Rows.Cast<DataGridViewRow>().Select(r => (string)r.Cells["Spoken"].Value!));
        }, seconds: 180);
    }

    private static Task<string> English(string user)
    {
        var items = JsonSerializer.Deserialize<List<Dictionary<string, JsonElement>>>(user)!;
        return Task.FromResult(JsonSerializer.Serialize(items.Select(i => new { id = i["id"].GetInt32(), text = "EN: " + i["text"].GetString() })));
    }

    [Fact]
    public void Translate_WhenTheServiceDeclinesALine_TranslatesTheOthers_AndTellsWhichWereNot()
    {
        var video = Video();
        if (video is null)
            return;

        var asked = new List<string>();
        var (environment, _) = Env(chat: (system, user, token) =>
        {
            asked.Add(user);
            return user.Contains("Добрий") ? throw new ServiceDeclinedException("Anthropic Claude declined to answer (bio).") : English(user);
        });
        using var _ = TestFfmpeg.Use();
        Ui.Run(() => Create(video, environment, settings: new VoiceOverSettings { Engine = "tone", TargetLanguage = "en" }), async form =>
        {
            var dialog = await HeardDialog((VoiceOverDialog)form);

            Assert.True(await dialog.TranslateAsync(), dialog.StatusText); // not a failure of the step: what could be translated was

            Assert.Equal(["EN: Привіт, це Лена.", ""], dialog.Script!.Lines.Select(l => l.Spoken)); // the line that was declined has no translation
            Assert.Equal(3, asked.Count); // both lines, declined; then each of the two by itself
            Assert.Equal(string.Format(VoiceOverStrings.StatusTranslatedDeclinedFormat, 1, "English (en)", 1, "2"), dialog.StatusText);
            Assert.Equal("", dialog.ScriptGrid.Rows[1].Cells["Spoken"].Value);
            Assert.Equal("", Script.Load(dialog.Work!.ScriptPath)!.Lines[1].Spoken);
            Assert.False(dialog.IsRunning);
            Assert.True(dialog.TranslateAllButton.Enabled); // the person can pick another service and go again
        }, seconds: 180);
    }

    [Fact]
    public void Translate_WithClaudeThatDeclinesTheWholeGroup_AsItDidWith_Bio_IsAskedForSmallerPieces_ThroughTheRealRequests()
    {
        var video = Video();
        if (video is null)
            return;

        // What the service of the Internet says: the first request (both lines) is declined as "bio"; the line before the other is translated; the other is declined by itself
        var internet = new StandInInternet()
            .Answer(HttpStatusCode.OK, """{"content":[],"stop_reason":"refusal","stop_details":{"type":"refusal","category":"bio"}}""")
            .Answer(HttpStatusCode.OK, """{"content":[{"type":"text","text":"[{\"id\":0,\"text\":\"Hello, this is Lena.\"}]"}],"stop_reason":"end_turn"}""")
            .Answer(HttpStatusCode.OK, """{"content":[],"stop_reason":"refusal","stop_details":{"type":"refusal","category":"bio"}}""");
        var (environment, _) = Env(cloud: internet);
        environment.Ai.Set(AiVendor.Claude, "sk-test-claude", "claude-test");
        environment.Ai.Engine = AiVendor.Claude;
        using var _ = TestFfmpeg.Use();
        Ui.Run(() => Create(video, environment, settings: new VoiceOverSettings { Engine = "tone", TargetLanguage = "en" }), async form =>
        {
            var dialog = await HeardDialog((VoiceOverDialog)form);

            Assert.True(await dialog.TranslateAsync(), dialog.StatusText);

            Assert.Equal(3, internet.Requests.Count);
            Assert.Equal("Hello, this is Lena.", dialog.Script!.Lines[0].Spoken);
            Assert.Equal("", dialog.Script.Lines[1].Spoken);
            Assert.StartsWith("Translated 1 line(s) into English (en). The service declined 1 line(s)", dialog.StatusText);
            Assert.DoesNotContain("The translation did not work", dialog.StatusText); // what the person saw before
        }, seconds: 180);
    }

    [Fact]
    public void DoEverything_StopsWhenTheServiceDeclinedLines_BeforeTheVoiceSaysThemInTheOldLanguage()
    {
        var video = Video();
        if (video is null)
            return;

        var (environment, doubles) = Env(chat: (system, user, token) => user.Contains("Добрий") ? throw new ServiceDeclinedException("declined") : English(user));
        using var _ = TestFfmpeg.Use();
        Ui.Run(() => Create(video, environment, settings: new VoiceOverSettings { Engine = "tone", TargetLanguage = "en", SourceLanguage = "uk" }), async form =>
        {
            var dialog = (VoiceOverDialog)form;
            await Opened(dialog);

            Assert.False(await dialog.DoAllAsync());

            Assert.StartsWith("Translated 1 line(s) into English (en). The service declined 1 line(s)", dialog.StatusText);
            Assert.Empty(doubles.Voices.Said); // nothing was said: the person decides first
            Assert.False(File.Exists(dialog.Work!.VoicePath));
        }, seconds: 180);
    }

    [Fact]
    public void TheAiButton_WithAServiceThatDeclinesAPiece_LeavesItAsItIs_AndCorrectsTheOthers()
    {
        var video = Video();
        if (video is null)
            return;

        // Two pieces (each line nearly the size of one): the first is declined, the second is corrected
        var filler = string.Concat(Enumerable.Repeat("слово ", 80));
        var second = "Добрий день, Олена. " + filler;
        var internet = new StandInInternet()
            .Answer(HttpStatusCode.OK, """{"content":[],"stop_reason":"refusal","stop_details":{"type":"refusal","category":"bio"}}""")
            .Answer(HttpStatusCode.OK, "{\"content\":[{\"type\":\"text\",\"text\":" + JsonSerializer.Serialize(second) + "}],\"stop_reason\":\"end_turn\"}");
        var (environment, _) = Env(cloud: internet);
        environment.Ai.Set(AiVendor.Claude, "sk-test-claude", "claude-test");
        environment.Ai.Engine = AiVendor.Claude;
        using var _ = TestFfmpeg.Use();
        Ui.Run(() => Create(video, environment), async form =>
        {
            var dialog = await HeardDialog((VoiceOverDialog)form);
            dialog.Script!.Lines[0].Text = "Привіт, це Лена. " + filler;
            dialog.Script.Lines[1].Text = "Добрий день, Лена. " + filler;

            Assert.True(await dialog.FixAllAsync(), dialog.StatusText);

            Assert.StartsWith("Привіт, це Лена. слово", dialog.Script.Lines[0].Text); // declined: as it was
            Assert.StartsWith("Добрий день, Олена. слово", dialog.Script.Lines[1].Text); // corrected
            Assert.Equal(string.Format(VoiceOverStrings.StatusFixedFormat, 1, 1) + " " + string.Format(VoiceOverStrings.StatusFixDeclinedPartsFormat, 1), dialog.StatusText);
            Assert.Equal(2, internet.Requests.Count);
        }, seconds: 180);
    }

    [Fact]
    public void TheAiButton_WhenTheServiceDeclinesEverything_SaysSoInsteadOfNothingToCorrect()
    {
        var video = Video();
        if (video is null)
            return;

        var internet = new StandInInternet().Answer(HttpStatusCode.OK, """{"content":[],"stop_reason":"refusal","stop_details":{"type":"refusal","category":"bio"}}""");
        var (environment, _) = Env(cloud: internet);
        environment.Ai.Set(AiVendor.Claude, "sk-test-claude", "claude-test");
        environment.Ai.Engine = AiVendor.Claude;
        using var _ = TestFfmpeg.Use();
        Ui.Run(() => Create(video, environment), async form =>
        {
            var dialog = await HeardDialog((VoiceOverDialog)form);

            Assert.True(await dialog.FixAllAsync(), dialog.StatusText);

            Assert.Equal(string.Format(VoiceOverStrings.StatusFixDeclinedPartsFormat, 1), dialog.StatusText);
            Assert.Equal(["Привіт, це Лена.", "Добрий день."], dialog.Script!.Lines.Select(l => l.Text));
        }, seconds: 180);
    }

    [Fact]
    public void Translate_WithNoAiService_SaysWhatToDo_AndTheSameLanguageNeedsNoTranslation()
    {
        var video = Video();
        if (video is null)
            return;

        var (environment, _) = Env();
        using var _ = TestFfmpeg.Use();
        Ui.Run(() => Create(video, environment, settings: new VoiceOverSettings { Engine = "tone", TargetLanguage = "en" }), async form =>
        {
            var dialog = await HeardDialog((VoiceOverDialog)form);

            Assert.False(await dialog.TranslateAsync());
            Assert.Equal(VoiceOverStrings.StatusNoService, dialog.StatusText);
            Assert.All(dialog.Script!.Lines, l => Assert.Equal("", l.Spoken));

            dialog.VoiceLanguageCombo.SelectedIndex = 0; // the language of the video
            Assert.False(await dialog.TranslateAsync());
            Assert.Equal(VoiceOverStrings.StatusSameLanguage, dialog.StatusText);
        }, seconds: 180);
    }

    [Fact]
    public void TheAiServicesButton_OpensTheKeysWindow_AndTheVoicesAreListedAgain()
    {
        var (environment, _) = Env();
        using var _ = TestFfmpeg.Use();
        var opened = 0;
        Ui.Run(() => Create(null, environment), async form =>
        {
            var dialog = (VoiceOverDialog)form;
            dialog.ShowAiServices = settings =>
            {
                opened++;
                return DialogResult.OK;
            };

            dialog.AiServicesButton.PerformClick();

            Assert.Equal(1, opened);
            await Task.CompletedTask;
        });
    }

    [Fact]
    public void Say_MakesThePhrases_TheVoiceTrackAndTheSubtitles_AndCanBeRepeatedCheaply()
    {
        var video = Video();
        if (video is null)
            return;

        var (environment, doubles) = Env();
        using var _ = TestFfmpeg.Use();
        Ui.Run(() => Create(video, environment), async form =>
        {
            var dialog = await HeardDialog((VoiceOverDialog)form);

            Assert.True(await dialog.VoiceAsync(), dialog.StatusText);

            var work = dialog.Work!;
            Assert.Equal(2, doubles.Voices.Said.Count);
            Assert.Equal(2, Directory.GetFiles(work.PhrasesFolder, "*.wav").Length);
            Assert.True(WavFile.Read(work.VoicePath).Seconds >= 1.9);
            var srt = File.ReadAllText(work.SubtitlesPath);
            Assert.Contains("Привіт, це Лена.", srt);
            Assert.Contains("Добрий день.", srt);
            Assert.Equal(string.Format(VoiceOverStrings.StatusVoicedFormat, 2), dialog.StatusText);
            Assert.True(dialog.MakeVideoButton.Enabled);
            Assert.Equal(["low: Привіт, це Лена.", "high: Добрий день."], doubles.Voices.Said); // two speakers, two voices, in order

            Assert.True(await dialog.VoiceAsync());
            Assert.Equal(2, doubles.Voices.Said.Count); // nothing changed: nothing is said again
        }, seconds: 180);
    }

    [Fact]
    public void LinesOfOneSpeaker_AreSaidInOneGoByAVoiceThatReadsATextAsAWhole_AndTheOptionTurnsItOff()
    {
        var video = Video();
        if (video is null)
            return;

        var (environment, doubles) = Env(voices: new StandInVoices(joinCharacters: 600));
        using var _ = TestFfmpeg.Use();
        Ui.Run(() => Create(video, environment), async form =>
        {
            var dialog = await HeardDialog((VoiceOverDialog)form);
            Assert.True(dialog.JoinLinesCheck.Checked); // on, unless the person turns it off
            Assert.True(dialog.JoinLinesCheck.Enabled);
            dialog.Script!.Lines[1].Speaker = 0; // the two lines are of one speaker now, and follow each other

            Assert.True(await dialog.VoiceAsync(), dialog.StatusText);

            var work = dialog.Work!;
            Assert.Equal(["low: Привіт, це Лена. Добрий день."], doubles.Voices.Said); // one request for the run
            Assert.Equal(2, Directory.GetFiles(work.PhrasesFolder, "*.wav").Length); // a file for each line, cut from the sound
            var srt = File.ReadAllText(work.SubtitlesPath);
            Assert.Contains("Привіт, це Лена.", srt);
            Assert.Contains("Добрий день.", srt);
            Assert.Equal(string.Format(VoiceOverStrings.StatusVoicedFormat, 2), dialog.StatusText);

            // Each line is heard on its own, from its piece
            var played = new List<Pcm>();
            dialog.PlayOverride = played.Add;
            dialog.PlayLine(1);
            var piece = Assert.Single(played);
            Assert.Equal(string.Format(VoiceOverStrings.StatusPlayingVoiceFormat, 2), dialog.StatusText);
            Assert.InRange(piece.Seconds, 0.3, 0.7); // a bit less than half of the sound, the share of its letters

            // Turned off, every line is its own request again (and the choice is kept with the other values)
            dialog.StopSound();
            dialog.JoinLinesCheck.Checked = false;
            Assert.False(dialog.ReadSettings().JoinLines);
            Assert.True(await dialog.VoiceAsync(), dialog.StatusText);
            Assert.Equal(["low: Привіт, це Лена. Добрий день.", "low: Привіт, це Лена.", "low: Добрий день."], doubles.Voices.Said);
        }, seconds: 180);
    }

    [Fact]
    public void TheOptionToSayLinesInOneGo_IsOnlyForAVoiceThatReadsATextAsAWhole()
    {
        var video = Video();
        if (video is null)
            return;

        var (environment, doubles) = Env(); // a voice that says every line alone, like Piper
        using var _ = TestFfmpeg.Use();
        Ui.Run(() => Create(video, environment), async form =>
        {
            var dialog = await HeardDialog((VoiceOverDialog)form);

            Assert.True(dialog.JoinLinesCheck.Checked);
            Assert.False(dialog.JoinLinesCheck.Enabled);
            dialog.Script!.Lines[1].Speaker = 0;
            Assert.True(await dialog.VoiceAsync(), dialog.StatusText);
            Assert.Equal(["low: Привіт, це Лена.", "low: Добрий день."], doubles.Voices.Said); // two requests, as it always was
        }, seconds: 180);
    }

    [Fact]
    public void Say_WithNoVoicesForTheLanguage_SaysSo_AndPiperThatIsNotDownloadedIsAsked()
    {
        var video = Video();
        if (video is null)
            return;

        var (environment, _) = Env(voices: new StandInVoices(noVoices: true));
        var asked = new List<string>();
        var (piperEnvironment, _) = Env(piper: voices =>
        {
            asked.AddRange(voices.Select(v => v.Key));
            return Task.FromResult(false);
        });
        using var _ = TestFfmpeg.Use();
        Ui.Run(() => Create(video, environment), async form =>
        {
            var dialog = await HeardDialog((VoiceOverDialog)form);

            Assert.False(await dialog.VoiceAsync());

            Assert.Equal(string.Format(VoiceOverStrings.StatusNoVoicesFormat, "Ukrainian (uk)"), dialog.StatusText);
            Assert.False(File.Exists(dialog.Work!.VoicePath));
        }, seconds: 180);

        // Piper's own voices are listed whether they are on the computer or not; saying them asks first, and a no leaves things as they were
        var piperOnly = new VoiceOverEnvironment
        {
            ModelsFolder = piperEnvironment.ModelsFolder, Ai = piperEnvironment.Ai, Ffmpeg = TestFfmpeg.Path, EnsureSpeechModel = piperEnvironment.EnsureSpeechModel, EnsureSpeakerModels = piperEnvironment.EnsureSpeakerModels,
            NewRecognizer = piperEnvironment.NewRecognizer, NewDiarizer = piperEnvironment.NewDiarizer, EnsureVoices = piperEnvironment.EnsureVoices, NewPreview = piperEnvironment.NewPreview,
        };
        Ui.Run(() => Create(video, piperOnly, settings: new VoiceOverSettings { Engine = "piper" }), async form =>
        {
            var dialog = await HeardDialog((VoiceOverDialog)form);
            Assert.Equal(3, dialog.Voices.Count); // the three voices of the Ukrainian model

            Assert.False(await dialog.VoiceAsync());

            Assert.Equal(VoiceOverStrings.StatusModelDeclined, dialog.StatusText);
            Assert.Equal(["piper:uk_UA-ukrainian_tts-medium/0", "piper:uk_UA-ukrainian_tts-medium/1"], asked.Distinct().Order().ToList().Take(2));
        }, seconds: 180);
    }

    [Fact]
    public void TheVoiceSourceBox_OffersKokoroBesidePiper_AndKeepsTheChoice()
    {
        var (environment, _) = Env();
        Ui.Run(() => Create(null, environment, settings: new VoiceOverSettings { Engine = "kokoro" }), async form =>
        {
            var dialog = (VoiceOverDialog)form;

            Assert.Equal([VoiceOverStrings.EnginePiper, VoiceOverStrings.EngineKokoro, VoiceOverStrings.EngineWindows, VoiceOverStrings.EngineOpenAi, VoiceOverStrings.EngineGemini],
                dialog.EngineCombo.Items.Cast<object>().Select(item => item.ToString()));
            Assert.Equal(VoiceOverStrings.EngineKokoro, dialog.EngineCombo.SelectedItem!.ToString());

            dialog.CloseButton.PerformClick();
            await Task.CompletedTask;
        });

        Assert.Equal("kokoro", VoiceOverSettings.Load(SettingsFile).Engine);
    }

    [Fact]
    public void Kokoro_ListsItsVoicesOfFourLanguages_NoneForUkrainian_AndIsAskedForBeforeItSays()
    {
        var video = Video();
        if (video is null)
            return;

        var asked = new List<string>();
        var (seed, _) = Env(piper: voices =>
        {
            asked.AddRange(voices.Select(v => v.Key));
            return Task.FromResult(false);
        });

        // The real Kokoro engine (it lists its voices without having its files); saying with it asks first, and a no leaves things as they were
        var kokoroOnly = new VoiceOverEnvironment
        {
            ModelsFolder = seed.ModelsFolder, Ai = seed.Ai, Ffmpeg = TestFfmpeg.Path, EnsureSpeechModel = seed.EnsureSpeechModel, EnsureSpeakerModels = seed.EnsureSpeakerModels,
            NewRecognizer = seed.NewRecognizer, NewDiarizer = seed.NewDiarizer, EnsureVoices = seed.EnsureVoices, NewPreview = seed.NewPreview,
        };
        using var _ = TestFfmpeg.Use();
        Ui.Run(() => Create(video, kokoroOnly, settings: new VoiceOverSettings { Engine = "kokoro" }), async form =>
        {
            var dialog = await HeardDialog((VoiceOverDialog)form);

            // The language of the video is Ukrainian, which Kokoro does not speak
            await dialog.RefreshVoicesAsync();
            Assert.Empty(dialog.Voices);
            Assert.Equal(string.Format(VoiceOverStrings.StatusNoVoicesFormat, "Ukrainian (uk)"), dialog.StatusText);

            PickVoiceLanguage(dialog, "fr");
            await dialog.RefreshVoicesAsync();
            Assert.Equal(["kokoro:ff_siwis"], dialog.Voices.Select(v => v.Key));

            PickVoiceLanguage(dialog, "ru");
            await dialog.RefreshVoicesAsync();
            Assert.Empty(dialog.Voices);

            PickVoiceLanguage(dialog, "en");
            await dialog.RefreshVoicesAsync();
            Assert.Equal(13, dialog.Voices.Count); // American and British
            Assert.All(dialog.Voices, v => Assert.Equal("kokoro", v.Engine));

            Assert.False(await dialog.VoiceAsync());

            Assert.Equal(VoiceOverStrings.StatusModelDeclined, dialog.StatusText);
            Assert.NotEmpty(asked);
            Assert.All(asked, key => Assert.StartsWith("kokoro:", key, StringComparison.Ordinal));
        }, seconds: 180);
    }

    // ── The tools of the lines: pictures and tips, no words ────────────────

    private static IReadOnlyList<(Button Button, string Name, string Hint)> LineTools(VoiceOverDialog dialog) =>
    [
        (dialog.AddLineButton, VoiceOverStrings.AddLine, VoiceOverStrings.HintAddLine),
        (dialog.SplitLineButton, VoiceOverStrings.SplitLine, VoiceOverStrings.HintSplitLine),
        (dialog.MergeLinesButton, VoiceOverStrings.MergeLines, VoiceOverStrings.HintMergeLines),
        (dialog.DeleteLineButton, VoiceOverStrings.DeleteLine, VoiceOverStrings.HintDeleteLine),
        (dialog.UndoLinesButton, VoiceOverStrings.UndoLines, VoiceOverStrings.HintUndoLines),
        (dialog.ImportSubtitlesButton, VoiceOverStrings.ImportSubtitles, VoiceOverStrings.HintImportSubtitles),
        (dialog.FromVideoButton, VoiceOverStrings.FromVideo, VoiceOverStrings.HintFromVideo),
        (dialog.PasteTextButton, VoiceOverStrings.PasteText, VoiceOverStrings.HintPasteText),
        (dialog.LineTimesButton, VoiceOverStrings.LineTimes, VoiceOverStrings.HintLineTimes),
        (dialog.FitToVoiceButton, VoiceOverStrings.FitToVoice, VoiceOverStrings.HintFitToVoice),
        (dialog.AddHereButton, VoiceOverStrings.AddHere, VoiceOverStrings.HintAddHere),
        (dialog.StartHereButton, VoiceOverStrings.StartHere, VoiceOverStrings.HintStartHere),
        (dialog.EndHereButton, VoiceOverStrings.EndHere, VoiceOverStrings.HintEndHere),
    ];

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public void TheToolsOfTheLines_AreOnlyPictures_WithTheNameAndTheHintInTheirTip_AndAreOneRow(bool dark, bool lowScreen)
    {
        var (environment, _) = Env();
        Ui.Run(() => lowScreen ? Create(null, environment, dark: dark, screen: new Rectangle(0, 0, 1024, 728)) : Roomy(Create(null, environment, dark: dark)), async form =>
        {
            var dialog = (VoiceOverDialog)form;
            var tools = LineTools(dialog);

            Assert.Equal(13, tools.Count);
            foreach (var (button, name, hint) in tools)
            {
                Assert.Equal(string.Empty, button.Text); // no words on it
                Assert.NotNull(button.Image);
                Assert.Equal(name, button.AccessibleName); // a screen reader still says what it is
                Assert.Equal(name + Environment.NewLine + hint, ToolTipOf(dialog, button));
                Assert.False(string.IsNullOrWhiteSpace(name) || string.IsNullOrWhiteSpace(hint));
                Assert.InRange(button.Width, 28, 48);
            }

            // Each tool has a picture of its own (a copied line would show two buttons alike)
            var pictures = tools.Select(t =>
            {
                using var stream = new MemoryStream();
                t.Button.Image!.Save(stream, System.Drawing.Imaging.ImageFormat.Png);
                return Convert.ToBase64String(stream.ToArray());
            }).ToList();
            Assert.Equal(pictures.Count, pictures.Distinct().Count());

            // All of them are on one line of the window (they were three or four lines of words); on the screen of the runner the script column is only 300 px wide, so two
            var rows = tools.Select(t => t.Button.Parent!.PointToScreen(t.Button.Location).Y).Distinct().Count();
            Assert.True(lowScreen ? rows <= 2 : rows == 1, $"{rows} rows of tools");
            Assert.True(tools.Max(t => t.Button.Bottom) <= tools[0].Button.Parent!.ClientSize.Height + 1);
            await Task.CompletedTask;
        }, seconds: 60);
    }

    [Fact]
    public void TheToolsOfTheLines_AreDisabledAndEnabledLikeTheButtonsWithWordsWere_AndTheirPicturesAreGreyedWhenDisabled()
    {
        var (environment, _) = Env();
        Ui.Run(() => Create(null, environment, dark: true), async form =>
        {
            var dialog = (VoiceOverDialog)form;

            Assert.True(await Ui.Until(() => dialog.StatusText == VoiceOverStrings.StatusPickVideo, 10000), dialog.StatusText);
            Assert.All(LineTools(dialog).Select(t => t.Button), button =>
            {
                Assert.False(button.Enabled, button.AccessibleName); // no video: nothing to do to its lines
                Assert.NotNull(button.Image); // the picture is still there, and the button draws it greyed
            });
        }, seconds: 60);
    }

    // ── A low screen ────────────────────────────────────────────────────────

    [Theory]
    [InlineData(728)] // the screen of the runner: 1024 x 768 with the taskbar
    [InlineData(640)]
    [InlineData(500)] // lower than any laptop: the window must still open
    public void OnALowScreen_TheWindowStillOpens_TheSplittersKeepTheirSmallestSizes_AndTheScriptColumnScrolls(int height)
    {
        var video = Video();
        if (video is null)
            return;

        var (environment, _) = Env();
        using var _ = TestFfmpeg.Use();
        Ui.Run(() => Create(video, environment, screen: new Rectangle(0, 0, 1024, height)), async form =>
        {
            var dialog = (VoiceOverDialog)form;

            // The splitters are arranged when the window is shown; if that failed (a splitter cannot be given a place that its container has no room for) the video was never opened
            await Opened(dialog);
            Assert.Equal(video, dialog.VideoPath);

            var column = dialog.ScriptSplit.Panel1.Controls.OfType<Panel>().Single();
            Assert.True(column.AutoScroll);
            Assert.Equal(dialog.LogicalToDeviceUnits(VoiceOverDialog.MinimumScriptColumnHeight), column.AutoScrollMinSize.Height);
            if (height >= 640)
            {
                // The window is low, so the column scrolls and its two parts keep room: the script is not squeezed to nothing
                Assert.True(column.VerticalScroll.Visible, "a low window scrolls the column");
                Assert.True(dialog.SpeakersSplit.Panel1.Height >= 120, $"the script has {dialog.SpeakersSplit.Panel1.Height} px");
                Assert.True(dialog.SpeakersSplit.Panel2.Height >= 70, $"the speakers have {dialog.SpeakersSplit.Panel2.Height} px");
            }

            Assert.True(await dialog.ListenAsync(), dialog.StatusText); // and the window works
        }, seconds: 180);
    }

    [Fact]
    public void WithRoomEnough_TheScriptColumnDoesNotScroll()
    {
        var (environment, _) = Env();
        Ui.Run(() => Roomy(Create(null, environment)), async form =>
        {
            var dialog = (VoiceOverDialog)form;
            Assert.True(await Ui.Until(() => dialog.StatusText == VoiceOverStrings.StatusPickVideo, 10000), dialog.StatusText);

            var column = dialog.ScriptSplit.Panel1.Controls.OfType<Panel>().Single();
            Assert.False(column.VerticalScroll.Visible);
            Assert.Same(column, dialog.SpeakersSplit.Parent!.Parent); // the column holds the script and its speakers
        }, seconds: 60);
    }

    [Fact]
    public void ACloudVoiceWithNoKey_AsksForOne()
    {
        var video = Video();
        if (video is null)
            return;

        var (environment, _) = Env();
        using var _ = TestFfmpeg.Use();
        Ui.Run(() => Create(video, environment, settings: new VoiceOverSettings { Engine = "openai" }), async form =>
        {
            var dialog = await HeardDialog((VoiceOverDialog)form);

            Assert.False(await dialog.VoiceAsync());

            Assert.Equal(string.Format(VoiceOverStrings.StatusNoKeyFormat, "OpenAI"), dialog.StatusText);
        }, seconds: 180);
    }

    // ── 3. The video ────────────────────────────────────────────────────────

    [Fact]
    public void MakeVideo_GivesTheVoiceToFilmCraft_AndTheVideoIsWhereTheWorkIs()
    {
        var video = Video();
        if (video is null)
            return;

        var (environment, doubles) = Env();
        using var _ = TestFfmpeg.Use();
        Ui.Run(() => Create(video, environment, settings: new VoiceOverSettings { Engine = "tone", FilmCraftPath = FakeProgram(), Original = OriginalSound.Mute }), async form =>
        {
            var dialog = await HeardDialog((VoiceOverDialog)form);
            Assert.False(await dialog.MakeVideoAsync()); // no voice yet
            Assert.Equal(VoiceOverStrings.StatusNoVoiceTrack, dialog.StatusText);
            Assert.True(await dialog.VoiceAsync());

            Assert.True(await dialog.MakeVideoAsync(), dialog.StatusText);

            Assert.Equal(dialog.Work!.OutputPath, dialog.SavedPath);
            Assert.True(File.Exists(dialog.SavedPath));
            Assert.Equal(["file.newSequenceFromClip", "timeline.place", "timeline.setTrack", "captions.import", "file.exportMedia"], doubles.Film.Commands);
            Assert.Equal(string.Format(VoiceOverStrings.StatusDoneFormat, dialog.Work.OutputPath), dialog.StatusText);
            Assert.Equal("pretend subtitles", File.ReadAllText(dialog.Work.OutputSubtitlesPath("uk"))); // "talk (voice).uk.srt": the language of the voice is in the name
            Assert.False(File.Exists(Path.Combine(dialog.Work.Folder, "talk (voice).srt"))); // not the name without the language
            Assert.EndsWith("talk (voice).uk.mp4", dialog.Work.OutputPath);
        }, seconds: 180);
    }

    [Fact]
    public void MakeVideo_WithNoFilmCraft_SaysWhereToGetIt()
    {
        var video = Video();
        if (video is null)
            return;

        var (environment, _) = Env();
        var opened = new List<string>();
        using var _ = TestFfmpeg.Use();
        Ui.Run(() => Create(video, environment, settings: new VoiceOverSettings { Engine = "tone", FilmCraftPath = _folder.File("not-here\\filmcraft-cli.exe") }), async form =>
        {
            var dialog = await HeardDialog((VoiceOverDialog)form);
            dialog.OpenAction = opened.Add;
            Assert.True(await dialog.VoiceAsync());

            Assert.False(await dialog.MakeVideoAsync());

            Assert.Equal(VoiceOverStrings.StatusFilmCraftMissing, dialog.StatusText);
            Assert.Equal(VoiceOverStrings.FilmCraftMissing, dialog.FilmCraftLabel.Text);
            Assert.Contains("FilmCraft:", dialog.StatusText); // told where to get it: the link
            typeof(LinkLabel).GetMethod("OnLinkClicked", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(dialog.FilmCraftLink, [new LinkLabelLinkClickedEventArgs(dialog.FilmCraftLink.Links[0])]);
            Assert.Equal([FilmCraftLocator.RepositoryPage], opened);
        }, seconds: 180);
    }

    [Fact]
    public void SaveProject_SavesWhatTheVideoIsMadeFromAsAFilmCraftFile_AndMakesNoVideo()
    {
        var video = Video();
        if (video is null)
            return;

        var (environment, doubles) = Env();
        using var _ = TestFfmpeg.Use();
        Ui.Run(() => Create(video, environment, settings: new VoiceOverSettings { Engine = "tone", FilmCraftPath = FakeProgram() }), async form =>
        {
            var dialog = await HeardDialog((VoiceOverDialog)form);
            Assert.False(dialog.SaveProjectButton.Enabled); // no voice yet, as with the video
            Assert.False(await dialog.SaveProjectAsync());
            Assert.Equal(VoiceOverStrings.StatusNoVoiceTrack, dialog.StatusText);
            Assert.True(await dialog.VoiceAsync());
            Assert.True(dialog.SaveProjectButton.Enabled);

            Assert.True(await dialog.SaveProjectAsync(), dialog.StatusText);

            Assert.Equal(["file.newSequenceFromClip", "timeline.place", "timeline.setTrack", "captions.import", "file.saveAs"], doubles.Film.Commands); // the sound of the video is taken away by default
            Assert.True(File.Exists(dialog.Work!.ProjectPath));
            Assert.Equal(".fcproj", Path.GetExtension(dialog.Work.ProjectPath));
            Assert.False(File.Exists(dialog.Work.OutputPath));
            Assert.Null(dialog.SavedPath);
            Assert.Equal(string.Format(VoiceOverStrings.StatusProjectSavedFormat, dialog.Work.ProjectPath), dialog.StatusText);
        }, seconds: 180);
    }

    [Fact]
    public void SaveProject_WithNoFilmCraft_SaysWhereToGetIt()
    {
        var video = Video();
        if (video is null)
            return;

        var (environment, _) = Env();
        using var _ = TestFfmpeg.Use();
        Ui.Run(() => Create(video, environment, settings: new VoiceOverSettings { Engine = "tone", FilmCraftPath = _folder.File("not-here\\filmcraft-cli.exe") }), async form =>
        {
            var dialog = await HeardDialog((VoiceOverDialog)form);
            Assert.True(await dialog.VoiceAsync());

            Assert.False(await dialog.SaveProjectAsync());

            Assert.Equal(VoiceOverStrings.StatusFilmCraftMissing, dialog.StatusText);
            Assert.False(File.Exists(dialog.Work!.ProjectPath));
        }, seconds: 180);
    }

    [Fact]
    public void TheFilmCraftSection_HasALinkToItsPage_AndTheTwoButtonsThatMakeSomething()
    {
        var (environment, _) = Env();
        var opened = new List<string>();
        Ui.Run(() => Create(null, environment), async form =>
        {
            var dialog = (VoiceOverDialog)form;
            dialog.OpenAction = opened.Add;

            Assert.Equal(VoiceOverStrings.FilmCraftLink, dialog.FilmCraftLink.Text);
            Assert.Equal("FilmCraft:", dialog.FilmCraftLink.Text);
            Assert.Single(dialog.FilmCraftLink.Links);
            typeof(LinkLabel).GetMethod("OnLinkClicked", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(dialog.FilmCraftLink, [new LinkLabelLinkClickedEventArgs(dialog.FilmCraftLink.Links[0])]);
            Assert.Equal(["https://github.com/storytold/filmcraft"], opened);

            // The link (it is where FilmCraft is got), where FilmCraft is, the button that finds it, and the two buttons that make the video and save the project: all of one section (not of the video's sound)
            var section = dialog.FilmCraftLink.Parent!.Parent;
            foreach (Control control in new Control[] { dialog.FilmCraftLabel, dialog.FilmCraftFindButton, dialog.MakeVideoButton, dialog.SaveProjectButton })
                Assert.Same(section, control.Parent!.Parent);
            Assert.DoesNotContain(Ui.Controls<Button>(dialog), button => button.Text == "Get FilmCraft"); // the link does what that button did
            Assert.NotSame(section, dialog.OriginalCombo.Parent!.Parent);
            Assert.NotSame(section, dialog.BurnCheck.Parent!.Parent);
            Assert.Equal("Save the FilmCraft project file", dialog.SaveProjectButton.Text);
            Assert.Equal("Make the video", dialog.MakeVideoButton.Text);
            await Task.CompletedTask;
        });
    }

    [Fact]
    public void TheAiServicesAndTranslateButtons_AreInTheRowOfTheAiButtons_AndTheVoiceButtonIsCalledGenerateVoice()
    {
        var (environment, _) = Env();
        Ui.Run(() => Create(null, environment), async form =>
        {
            var dialog = (VoiceOverDialog)form;

            // One row above the script: the AI to use, the two AI buttons, the keys of the services, and the translation
            Assert.Same(dialog.AiLineButton.Parent, dialog.AiAllButton.Parent);
            Assert.Same(dialog.AiLineButton.Parent, dialog.AiServicesButton.Parent);
            Assert.Same(dialog.AiLineButton.Parent, dialog.TranslateLineButton.Parent);
            Assert.Same(dialog.AiLineButton.Parent, dialog.TranslateAllButton.Parent);
            Assert.Same(dialog.AiLineButton.Parent, dialog.AiCombo.Parent);
            Assert.NotSame(dialog.AiLineButton.Parent, dialog.VoiceButton.Parent);
            var controls = dialog.AiLineButton.Parent!.Controls.Cast<Control>().ToList();
            Assert.True(controls.IndexOf(dialog.AiAllButton) < controls.IndexOf(dialog.AiServicesButton));
            Assert.True(controls.IndexOf(dialog.AiServicesButton) < controls.IndexOf(dialog.TranslateLineButton));
            Assert.True(controls.IndexOf(dialog.TranslateLineButton) < controls.IndexOf(dialog.TranslateAllButton)); // the line that is picked, then all of them, as with the AI buttons

            // Each has a picture like the AI buttons (16 by 16, before the text), and says what it does
            foreach (var button in new[] { dialog.AiLineButton, dialog.AiAllButton, dialog.TranslateLineButton, dialog.TranslateAllButton })
            {
                Assert.Equal(new Size(16, 16), button.Image!.Size);
                Assert.Equal(TextImageRelation.ImageBeforeText, button.TextImageRelation);
            }

            Assert.Equal("Translate", dialog.TranslateLineButton.Text);
            Assert.Equal("Translate all", dialog.TranslateAllButton.Text);
            Assert.NotSame(dialog.TranslateLineButton.Image, dialog.AiLineButton.Image);
            Assert.NotEqual(VoiceOverStrings.HintTranslate, VoiceOverStrings.HintTranslateAll);
            Assert.True(dialog.TranslateLineButton.Image!.Width * dialog.TranslateLineButton.Image.Height > 0);

            Assert.Equal("Generate Voice", dialog.VoiceButton.Text);
            Assert.Equal(VoiceOverStrings.Voice, dialog.VoiceButton.Text);

            // Right after the button that prepares the replicas: the button that opens their folder
            Assert.Same(dialog.VoiceButton.Parent, dialog.OpenReplicasButton.Parent);
            var voiceRow = dialog.VoiceButton.Parent!.Controls.Cast<Control>().ToList();
            Assert.Equal(voiceRow.IndexOf(dialog.VoiceButton) + 1, voiceRow.IndexOf(dialog.OpenReplicasButton));
            Assert.Equal(VoiceOverStrings.OpenFolder, dialog.OpenReplicasButton.Text);
            await Task.CompletedTask;
        });
    }

    [Fact]
    public void ThePicturesOfTheTranslateButtons_AreDrawnInBothThemes_AndAreNotBlank()
    {
        foreach (var dark in new[] { true, false })
        {
            using var picture = VoiceOverDialog.TranslatePicture(dark);

            Assert.Equal(new Size(16, 16), picture.Size);
            var painted = Enumerable.Range(0, 16).SelectMany(x => Enumerable.Range(0, 16).Select(y => picture.GetPixel(x, y))).Count(c => c.A > 200);
            Assert.InRange(painted, 60, 230); // two bubbles: not nothing, and not a filled square
            var tones = Enumerable.Range(0, 16).SelectMany(x => Enumerable.Range(0, 16).Select(y => picture.GetPixel(x, y))).Where(c => c.A > 200).Select(c => c.ToArgb()).Distinct().Count();
            Assert.True(tones >= 3, "two colours and the letters");
        }
    }

    [Fact]
    public void TheNamesAndTerms_AreATableThatCanBeEdited_AndTheCorrectionsFollow()
    {
        var video = Video();
        if (video is null)
            return;

        var (environment, _) = Env();
        using var _ = TestFfmpeg.Use();
        Ui.Run(() => Create(video, environment, settings: new VoiceOverSettings { Engine = "tone", FilmCraftPath = FakeProgram(), Glossary = "Мирон = Мирончик, Мірон\n# a note\nКиїв" }), async form =>
        {
            var dialog = await HeardDialog((VoiceOverDialog)form);

            // The text of the settings is a table: a name, what else it is called, and a button that takes it away; the empty row at the end is where a new name is typed
            Assert.Equal(["Term", "Aliases", "Apply", "Remove"], dialog.NamesGrid.Columns.Cast<DataGridViewColumn>().Select(c => c.Name));
            Assert.Equal(3, dialog.NamesGrid.Rows.Count);
            Assert.Equal("Мирон", dialog.NamesGrid.Rows[0].Cells["Term"].Value);
            Assert.Equal("Мирончик, Мірон", dialog.NamesGrid.Rows[0].Cells["Aliases"].Value);
            Assert.Equal("Київ", dialog.NamesGrid.Rows[1].Cells["Term"].Value);
            Assert.Equal("", dialog.NamesGrid.Rows[1].Cells["Aliases"].Value);
            Assert.True(dialog.NamesGrid.Rows[2].IsNewRow);
            Assert.False(dialog.NamesGrid.Columns["Term"]!.ReadOnly);
            Assert.False(dialog.NamesGrid.Columns["Aliases"]!.ReadOnly);

            // A row is written in the table, and the corrections it proposes are worked out when the cell is left
            var row = dialog.NamesGrid.Rows.Add("Олена", "Лена");
            EndEdit(dialog.NamesGrid, row, 1);
            Assert.Equal("Лена", dialog.Proposals.Single().Original);
            Assert.Equal("Олена", dialog.Proposals[0].Proposed);
            Assert.Equal("Мирон = Мирончик, Мірон\nКиїв\nОлена = Лена", dialog.NamesText); // what is kept in the settings

            // The button at the end of the row takes the row away, and the correction with it; the empty row has none to take
            var remove = dialog.NamesGrid.Columns["Remove"]!.Index;
            Assert.Equal(3, remove); // after the button that makes the sure corrections of the row
            ClickCell(dialog.NamesGrid, 3, remove);
            Assert.Equal(4, dialog.NamesGrid.Rows.Count);
            ClickCell(dialog.NamesGrid, row, remove);
            Assert.Equal(["Мирон", "Київ"], dialog.NamesGrid.Rows.Cast<DataGridViewRow>().Where(r => !r.IsNewRow).Select(r => (string)r.Cells["Term"].Value!));
            Assert.Empty(dialog.Proposals);

            // A row with no name keeps nothing, and the table is kept with the other values when the window is closed
            dialog.NamesGrid.Rows.Add("  ", "nobody");
            dialog.NamesGrid.Rows.Add("Зоряна", "Зоря; Зірка, зоря");
            dialog.CloseButton.PerformClick();
        }, seconds: 180);

        Assert.Equal("Мирон = Мирончик, Мірон\nКиїв\nЗоряна = Зоря, Зірка", VoiceOverSettings.Load(SettingsFile).Glossary);
    }

    [Fact]
    public void ANameThatIsStillBeingTyped_CountsWhenTheValuesAreKept()
    {
        var (environment, _) = Env();
        Ui.Run(() => Create(null, environment, settings: new VoiceOverSettings { Glossary = "Мирон" }), async form =>
        {
            var dialog = (VoiceOverDialog)form;
            var empty = dialog.NamesGrid.Rows.Count - 1; // the row at the end, where a new name is typed
            dialog.NamesGrid.CurrentCell = dialog.NamesGrid.Rows[empty].Cells["Term"];
            Assert.True(dialog.NamesGrid.BeginEdit(true));
            ((TextBox)dialog.NamesGrid.EditingControl!).Text = "Зоряна";

            var settings = dialog.ReadSettings(); // what is kept when the window is closed, or when a step starts

            Assert.Equal("Мирон\nЗоряна", settings.Glossary);
            await Task.CompletedTask;
        });
    }

    [Fact]
    public void TheNamesTable_FollowsTheTheme_LikeTheScript()
    {
        var (environment, _) = Env();
        Ui.Run(() => Create(null, environment, dark: true, settings: new VoiceOverSettings { Glossary = "A = B" }), async form =>
        {
            var dialog = (VoiceOverDialog)form;
            Assert.True(dialog.NamesGrid.Enabled);
            Assert.Equal(ThemeManager.DarkBackAlt, dialog.NamesGrid.DefaultCellStyle.BackColor);
            Assert.Equal(ThemeManager.DarkFore, dialog.NamesGrid.DefaultCellStyle.ForeColor);
            Assert.Equal(ThemeManager.DarkBackAlt, dialog.ScriptGrid.DefaultCellStyle.BackColor);
            await Task.CompletedTask;
        });
    }

    // What a person does in a table, done by the table's own events (they are protected: a test asks the grid to raise them)
    private static void EndEdit(DataGridView grid, int row, int column) =>
        typeof(DataGridView).GetMethod("OnCellEndEdit", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(grid, [new DataGridViewCellEventArgs(column, row)]);

    private static void ClickCell(DataGridView grid, int row, int column) =>
        typeof(DataGridView).GetMethod("OnCellContentClick", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(grid, [new DataGridViewCellEventArgs(column, row)]);

    [Fact]
    public void FindingTheProgram_IsKept_AndShownBesideTheButton()
    {
        var program = FakeProgram();
        var (environment, _) = Env();
        using var _ = TestFfmpeg.Use();
        Ui.Run(() => Create(null, environment, settings: new VoiceOverSettings { Engine = "tone", FilmCraftPath = _folder.File("nothing\\filmcraft-cli.exe") }), async form =>
        {
            var dialog = (VoiceOverDialog)form;
            dialog.AskProgramPath = (_, _, _) => program;

            dialog.FilmCraftFindButton.PerformClick();

            Assert.Equal(VoiceOverStrings.FilmCraftFound, dialog.FilmCraftLabel.Text); // after the link that says FilmCraft:
            Assert.Equal(program, VoiceOverSettings.Load(SettingsFile).FilmCraftPath);
            await Task.CompletedTask;
        });
    }

    // ── Everything at once ──────────────────────────────────────────────────

    [Fact]
    public void DoEverything_HearsTranslatesSaysAndMakesTheVideo_InOrder()
    {
        var video = Video();
        if (video is null)
            return;

        var (environment, doubles) = Env(chat: (system, user, token) =>
        {
            var items = JsonSerializer.Deserialize<List<Dictionary<string, JsonElement>>>(user)!;
            return Task.FromResult(JsonSerializer.Serialize(items.Select(i => new { id = i["id"].GetInt32(), text = "EN: " + i["text"].GetString() })));
        });
        using var _ = TestFfmpeg.Use();
        Ui.Run(() => Create(video, environment, settings: new VoiceOverSettings { Engine = "tone", TargetLanguage = "en", FilmCraftPath = FakeProgram() }), async form =>
        {
            var dialog = (VoiceOverDialog)form;
            await Opened(dialog);

            Assert.True(await dialog.DoAllAsync(), dialog.StatusText);

            Assert.True(File.Exists(dialog.SavedPath));
            Assert.Equal(["low: EN: Привіт, це Лена.", "high: EN: Добрий день."], doubles.Voices.Said);
            Assert.Equal(1, doubles.Recognizer.Calls);

            // Again: what is done is not done again (the lines stay heard, translated and said)
            Assert.True(await dialog.DoAllAsync(), dialog.StatusText);
            Assert.Equal(1, doubles.Recognizer.Calls);
            Assert.Equal(2, doubles.Voices.Said.Count);
        }, seconds: 240);
    }

    [Fact]
    public void DoEverything_StopsAtTheFirstStepThatDoesNotGo()
    {
        var video = Video();
        if (video is null)
            return;

        var (environment, doubles) = Env();
        using var _ = TestFfmpeg.Use();
        Ui.Run(() => Create(video, environment, settings: new VoiceOverSettings { Engine = "tone", TargetLanguage = "en", FilmCraftPath = FakeProgram() }), async form =>
        {
            var dialog = (VoiceOverDialog)form;
            await Opened(dialog);

            Assert.False(await dialog.DoAllAsync()); // no AI service to translate with

            Assert.Equal(VoiceOverStrings.StatusNoService, dialog.StatusText);
            Assert.Empty(doubles.Voices.Said);
            Assert.Null(dialog.SavedPath);
            Assert.NotNull(dialog.Script); // what was heard stays
        }, seconds: 180);
    }

    // ── Coming back to a video, and the settings ────────────────────────────

    [Fact]
    public void AVideoThatWasWorkedOnBefore_ComesBackWithItsScript()
    {
        var video = Video();
        if (video is null)
            return;

        var (environment, _) = Env();
        using var _ = TestFfmpeg.Use();
        Ui.Run(() => Create(video, environment), async form =>
        {
            var dialog = await HeardDialog((VoiceOverDialog)form);
            dialog.ScriptGrid.Rows[0].Cells["Spoken"].Value = "kept";
            InvokeCellEnd(dialog, 0, "Spoken");
        }, seconds: 180);

        Ui.Run(() => Create(video, environment), async form =>
        {
            var dialog = (VoiceOverDialog)form;
            await Opened(dialog);

            Assert.Equal(2, dialog.ScriptGrid.Rows.Count);
            Assert.Equal("kept", dialog.ScriptGrid.Rows[0].Cells["Spoken"].Value);
            Assert.True(dialog.VoiceButton.Enabled);
        }, seconds: 120);
    }

    [Fact]
    public void TheValuesOfTheWindow_AreKeptBetweenTwoUses()
    {
        var (environment, _) = Env();
        Ui.Run(() => Create(null, environment), async form =>
        {
            var dialog = (VoiceOverDialog)form;
            dialog.SpeakersNumeric.Value = 3;
            dialog.SpeedNumeric.Value = 1.25m;
            dialog.LoudnessNumeric.Value = -16;
            dialog.OriginalCombo.SelectedIndex = 1; // lowered, not taken away
            dialog.BurnCheck.Checked = true;
            dialog.NamesText = "Olena = Lena";
            dialog.CloseButton.PerformClick();
            await Task.CompletedTask;
        });

        var saved = VoiceOverSettings.Load(SettingsFile);
        Assert.Equal(3, saved.Speakers);
        Assert.Equal(1.25, saved.Speed);
        Assert.Equal(-16, saved.LoudnessLufs);
        Assert.Equal(OriginalSound.Lower, saved.Original);
        Assert.True(saved.BurnSubtitles);
        Assert.Equal("Olena = Lena", saved.Glossary);
    }

    [Fact]
    public void ByDefault_TheSoundOfTheVideoIsTakenAway_AndTheSubtitlesAreNotDrawnIntoThePicture()
    {
        var (environment, _) = Env();
        Ui.Run(() => Create(null, environment, settings: new VoiceOverSettings()), async form =>
        {
            var dialog = (VoiceOverDialog)form;

            Assert.Equal(VoiceOverStrings.OriginalMute, dialog.OriginalCombo.SelectedItem!.ToString());
            Assert.False(dialog.OriginalDbNumeric.Enabled); // there is nothing to lower: the sound is not there
            Assert.False(dialog.BurnCheck.Checked);

            dialog.CloseButton.PerformClick();
            var saved = VoiceOverSettings.Load(SettingsFile);
            Assert.Equal(OriginalSound.Mute, saved.Original);
            Assert.False(saved.BurnSubtitles);
            await Task.CompletedTask;
        });
    }

    [Fact]
    public void TheWindow_OpensInBothThemes_AndInUkrainian_WithEveryTextOfItsOwn()
    {
        var (environment, _) = Env();
        foreach (var dark in new[] { false, true })
        {
            Ui.Run(() => Create(null, environment, dark), async form =>
            {
                var dialog = (VoiceOverDialog)form;
                Assert.Equal(VoiceOverStrings.DialogTitle, dialog.Text);
                Assert.Equal(VoiceOverStrings.Listen, dialog.ListenButton.Text);
                Assert.Equal(VoiceOverStrings.MakeVideo, dialog.MakeVideoButton.Text);
                Assert.Equal(dark ? ThemeManager.DarkBackAlt : ThemeManager.LightBackAlt, dialog.ScriptGrid.BackgroundColor);
                await Task.CompletedTask;
            });
        }

        using var ukrainian = Loc.Use(AppLanguage.Find("ua"));
        Ui.Run(() => Create(null, environment), async form =>
        {
            var dialog = (VoiceOverDialog)form;
            Assert.Equal("Комп'ютерний голос для відео", dialog.Text);
            Assert.Equal("Розпізнати звук", dialog.ListenButton.Text);
            Assert.Equal("Зробити відео", dialog.MakeVideoButton.Text);
            Assert.Equal("Записати", dialog.RecordButton.Text);
            Assert.Equal("Стоп", dialog.RecordStopButton.Text);
            foreach (Control control in dialog.RecordButton.Parent!.Controls) // the row of the recording is as wide as the window and its words fit it
                Assert.True(control.Right <= dialog.RecordButton.Parent.ClientSize.Width, $"'{control.Text}' ends at {control.Right}, the row is {dialog.RecordButton.Parent.ClientSize.Width} wide");

            // The longer words still fit the column of the steps: what is at the end of a row is not cut off
            foreach (var control in new Control[] { dialog.OpenProjectButton, dialog.SaveAudioButton, dialog.OriginalTrackCheck, dialog.BurnCheck, dialog.ExportSubtitlesButton })
            {
                var row = control.Parent!;
                Assert.True(control.Right <= row.Parent!.ClientSize.Width, $"'{control.Text}' ends at {control.Right}, the column is {row.Parent.ClientSize.Width} wide");
            }

            // And the two boxes of what the results are made as (each is in a field of its own, in a row of the group), with the boxes of the models that a service of the Internet brings
            dialog.EngineCombo.SelectedIndex = OpenAiChoice;
            dialog.HearWithCombo.SelectedIndex = 1;
            foreach (var box in new[] { dialog.VideoCodecCombo, dialog.AudioFormatCombo, dialog.HearWithCombo, dialog.VoiceModelCombo, dialog.HearModelCombo })
            {
                var field = box.Parent!;
                Assert.True(field.Right <= field.Parent!.Parent!.ClientSize.Width, $"the field of '{box.SelectedItem}' ends at {field.Right}, the column is {field.Parent.Parent.ClientSize.Width} wide");
            }

            await Task.CompletedTask;
        });
    }

    // ── The lines: the play button, the AI, the preview of the video ────────

    private static string Triangle => ((char)0x25B6).ToString();

    private static string Square => ((char)0x25A0).ToString();

    // A line is picked the way a click does: the cell of a column that is not edited becomes the current one
    private static void Pick(VoiceOverDialog dialog, int row) => dialog.ScriptGrid.CurrentCell = dialog.ScriptGrid.Rows[row].Cells["Start"];

    private static void ClickPlay(VoiceOverDialog dialog, int row)
    {
        var method = typeof(DataGridView).GetMethod("OnCellContentClick", BindingFlags.Instance | BindingFlags.NonPublic)!;
        method.Invoke(dialog.ScriptGrid, [new DataGridViewCellEventArgs(dialog.ScriptGrid.Columns["Play"]!.Index, row)]);
    }

    private static string GlyphOf(VoiceOverDialog dialog, int row) => (string)dialog.ScriptGrid.Rows[row].Cells["Play"].Value!;

    [Fact]
    public void ThePlayButtons_AreTheFirstColumnOfTheScript_OneForEachLine()
    {
        var video = Video();
        if (video is null)
            return;

        var (environment, _) = Env();
        using var _ = TestFfmpeg.Use();
        Ui.Run(() => Create(video, environment), async form =>
        {
            var dialog = await HeardDialog((VoiceOverDialog)form);

            var column = Assert.IsType<DataGridViewButtonColumn>(dialog.ScriptGrid.Columns[0]);
            Assert.Equal("Play", column.Name);
            Assert.Equal(VoiceOverStrings.HintPlayLine, column.ToolTipText);
            Assert.Equal("Start", dialog.ScriptGrid.Columns[1].Name);
            Assert.Equal("End", dialog.ScriptGrid.Columns[2].Name);
            Assert.Equal(2, dialog.ScriptGrid.Rows.Count);
            Assert.All(Enumerable.Range(0, 2), row => Assert.Equal(Triangle, GlyphOf(dialog, row)));
            Assert.True(column.ReadOnly); // the button is not edited as a text
        }, seconds: 180);
    }

    [Fact]
    public void ALineThatTheVoiceHasNotSaid_IsPlayedAsItSoundsInTheVideo_AndPlayedAgainItStops()
    {
        var video = Video();
        if (video is null)
            return;

        var (environment, doubles) = Env();
        using var _ = TestFfmpeg.Use();
        Ui.Run(() => Create(video, environment), async form =>
        {
            var dialog = await HeardDialog((VoiceOverDialog)form);
            var played = new List<Pcm>();
            dialog.PlayOverride = played.Add;
            var line = dialog.Script!.Lines[1];

            dialog.PlayLine(1);

            var sound = Assert.Single(played);
            Assert.Equal(16000, sound.SampleRate); // the sound of the video, not a voice
            var expected = Math.Min(WavFile.Read(dialog.Work!.AudioPath).Seconds, line.End + 0.15) - Math.Max(0, line.Start - 0.15);
            Assert.InRange(sound.Seconds, expected - 0.002, expected + 0.002); // the line with a little round it
            Assert.Equal(string.Format(VoiceOverStrings.StatusPlayingOriginalFormat, 2), dialog.StatusText);
            Assert.Equal(1, dialog.PlayingRow);
            Assert.Equal(Square, GlyphOf(dialog, 1));
            Assert.Equal(Triangle, GlyphOf(dialog, 0));
            Assert.Empty(doubles.Voices.Said);

            // The same button again: it stops
            dialog.PlayLine(1);
            Assert.Equal(-1, dialog.PlayingRow);
            Assert.Equal(Triangle, GlyphOf(dialog, 1));
            Assert.Single(played);
        }, seconds: 180);
    }

    [Fact]
    public void ALineThatTheVoiceHasSaid_IsPlayedWithItsNewVoice_UntilItsTextChanges()
    {
        var video = Video();
        if (video is null)
            return;

        var (environment, _) = Env();
        using var _ = TestFfmpeg.Use();
        Ui.Run(() => Create(video, environment), async form =>
        {
            var dialog = await HeardDialog((VoiceOverDialog)form);
            Assert.True(await dialog.VoiceAsync(), dialog.StatusText);
            var played = new List<Pcm>();
            dialog.PlayOverride = played.Add;
            var line = dialog.Script!.Lines[0];

            dialog.PlayLine(0);

            var voice = Assert.Single(played);
            Assert.Equal(24000, voice.SampleRate); // the rate of the voice of the stand-in
            Assert.Equal(0.04 * line.ToSay.Trim().Length, voice.Seconds, 2); // a tone as long as the text
            Assert.Equal(string.Format(VoiceOverStrings.StatusPlayingVoiceFormat, 1), dialog.StatusText);

            // The line is corrected: its voice is not the voice of this text any more, so the video is what is heard
            dialog.StopSound();
            line.Text = "Привіт.";
            dialog.PlayLine(0);

            Assert.Equal(2, played.Count);
            Assert.Equal(16000, played[1].SampleRate);
            Assert.Equal(string.Format(VoiceOverStrings.StatusPlayingOriginalFormat, 1), dialog.StatusText);
        }, seconds: 180);
    }

    [Fact]
    public void ThePlayButton_OfALine_PlaysItWhenItIsClicked_AndAnotherLineTakesOverFromIt_AndTheSoundEndsByItself()
    {
        var video = Video();
        if (video is null)
            return;

        var (environment, _) = Env();
        using var _ = TestFfmpeg.Use();
        Ui.Run(() => Create(video, environment), async form =>
        {
            var dialog = await HeardDialog((VoiceOverDialog)form);
            var played = new List<Pcm>();
            dialog.PlayOverride = played.Add;

            ClickPlay(dialog, 0);
            Assert.Equal(0, dialog.PlayingRow);
            ClickPlay(dialog, 1);

            Assert.Equal(2, played.Count);
            Assert.Equal(1, dialog.PlayingRow);
            Assert.Equal(Triangle, GlyphOf(dialog, 0)); // the first stopped
            Assert.Equal(Square, GlyphOf(dialog, 1));

            // A click on a cell that is not a button plays nothing, and neither does the header
            var method = typeof(DataGridView).GetMethod("OnCellContentClick", BindingFlags.Instance | BindingFlags.NonPublic)!;
            method.Invoke(dialog.ScriptGrid, [new DataGridViewCellEventArgs(dialog.ScriptGrid.Columns["Text"]!.Index, 0)]);
            method.Invoke(dialog.ScriptGrid, [new DataGridViewCellEventArgs(dialog.ScriptGrid.Columns["Play"]!.Index, -1)]);
            Assert.Equal(2, played.Count);

            // The sound is over after its length: the button is a triangle again
            Assert.True(await Ui.Until(() => dialog.PlayingRow == -1, 10000), "the sound ended");
            Assert.Equal(Triangle, GlyphOf(dialog, 1));
        }, seconds: 180);
    }

    [Fact]
    public void ALineWithNoSoundToPlay_SaysSo_AndAScriptThatIsReplacedStopsTheSound()
    {
        var video = Video();
        if (video is null)
            return;

        var (environment, _) = Env();
        using var _ = TestFfmpeg.Use();
        Ui.Run(() => Create(video, environment), async form =>
        {
            var dialog = await HeardDialog((VoiceOverDialog)form);
            var played = new List<Pcm>();
            dialog.PlayOverride = played.Add;

            File.Delete(dialog.Work!.AudioPath); // the sound of the video is not there (and no voice has said anything)
            dialog.PlayLine(0);

            Assert.Empty(played);
            Assert.Equal(VoiceOverStrings.StatusPlayNoSound, dialog.StatusText);
            Assert.Equal(-1, dialog.PlayingRow);

            // A line that is not in the script is nothing to play
            dialog.PlayLine(7);
            dialog.PlayLine(-1);
            Assert.Empty(played);

            // Hearing the video again replaces the script: what was playing stops
            await dialog.Work.ExtractSoundAsync(false, CancellationToken.None);
            dialog.PlayLine(0);
            Assert.Equal(0, dialog.PlayingRow);
            Assert.True(await dialog.ListenAsync(), dialog.StatusText);
            Assert.Equal(-1, dialog.PlayingRow);
            Assert.Equal(Triangle, GlyphOf(dialog, 0));
        }, seconds: 180);
    }

    // ── The preview of the video ────────────────────────────────────────────

    [Fact]
    public void ThePreview_IsMadeWhenALineIsFirstPicked_AndTheVideoGoesToThePlaceWhereItStarts()
    {
        var video = Video();
        if (video is null)
            return;

        var (environment, doubles) = Env();
        using var _ = TestFfmpeg.Use();
        Ui.Run(() => Create(video, environment), async form =>
        {
            var dialog = await HeardDialog((VoiceOverDialog)form);
            Assert.Null(dialog.Preview); // nothing is picked yet: no player was made
            Assert.Null(doubles.Preview);
            var lines = dialog.Script!.Lines;

            Pick(dialog, 1);
            Assert.True(await Ui.Until(() => doubles.Preview?.Shown.Count == 1, 10000), "the video went to the line");
            var preview = doubles.Preview!;

            Assert.Same(preview, dialog.Preview);
            Assert.Equal(video, preview.CurrentFile);
            Assert.Equal((long)Math.Round(lines[1].Start * 1000), preview.Shown[0]);
            Assert.Equal(lines[1].Text, preview.Caption); // what is said there is under the picture
            Assert.Equal(lines.Select(l => (long)Math.Round(l.Start * 1000)), preview.Marks); // the ticks of the slider are the starts of the lines
            Assert.Contains(preview, Ui.Controls<Control>(dialog)); // it is in the window, not beside it
            Assert.False(dialog.PreviewNote.Visible); // the note that stood in its place is gone

            // Another line: the same player goes to it
            Pick(dialog, 0);
            Assert.True(await Ui.Until(() => preview.Shown.Count == 2, 10000), "the video went to the other line");
            Assert.Equal((long)Math.Round(lines[0].Start * 1000), preview.Shown[1]);
            Assert.Same(preview, doubles.Preview);
        }, seconds: 180);
    }

    [Fact]
    public void ThePreview_ShowsWhatIsSaidWhereTheVideoIs_AndTheFailureOfThePlayerIsInTheStatus()
    {
        var video = Video();
        if (video is null)
            return;

        var (environment, doubles) = Env();
        using var _ = TestFfmpeg.Use();
        Ui.Run(() => Create(video, environment), async form =>
        {
            var dialog = await HeardDialog((VoiceOverDialog)form);
            var lines = dialog.Script!.Lines;
            Pick(dialog, 0);
            Assert.True(await Ui.Until(() => doubles.Preview?.Shown.Count == 1, 10000));
            var preview = doubles.Preview!;

            // While it plays: the line that is said at the place, with the little after it that a caption stays; nothing in the pause between two
            preview.RaiseTime((long)((lines[1].Start + lines[1].End) / 2 * 1000));
            Assert.Equal(lines[1].Text, preview.Caption);
            Assert.Equal(lines[1].Text, preview.SaidAt!((long)(lines[1].Start * 1000) + 10)); // the words over the slider
            preview.RaiseTime((long)((lines[0].Start + lines[0].End) / 2 * 1000));
            Assert.Equal(lines[0].Text, preview.Caption);
            preview.RaiseTime(((long)(lines[1].End * 1000)) + 5000);
            Assert.Equal(string.Empty, preview.Caption ?? string.Empty);
            Assert.Null(preview.SaidAt!(((long)(lines[1].End * 1000)) + 5000));

            preview.RaiseFailure("The video could not be played: boom", false);
            Assert.Equal("The video could not be played: boom", dialog.StatusText);
        }, seconds: 180);
    }

    [Fact]
    public void ThePreview_WhenTheEnginePlayingVideosIsRefused_IsNotMade_AndTheQuestionIsNotAskedAgain()
    {
        var video = Video();
        if (video is null)
            return;

        var asked = 0;
        var (environment, doubles) = Env(videoEngine: () =>
        {
            asked++;
            return Task.FromResult(false);
        });
        using var _ = TestFfmpeg.Use();
        Ui.Run(() => Create(video, environment), async form =>
        {
            var dialog = await HeardDialog((VoiceOverDialog)form);

            Pick(dialog, 0);
            Assert.True(await Ui.Until(() => dialog.PreviewNote.Text == VoiceOverStrings.PreviewNoPlayer, 10000), "the note says there is no player");
            Pick(dialog, 1);
            await Task.Delay(200);

            Assert.Equal(1, asked);
            Assert.Null(doubles.Preview);
            Assert.Null(dialog.Preview);
            Assert.True(dialog.PreviewNote.Visible);
        }, seconds: 180);
    }

    [Fact]
    public void ThePreview_WhenTheEngineIsThere_IsMadeAfterTheQuestion_AskedOnce()
    {
        var video = Video();
        if (video is null)
            return;

        var asked = 0;
        var (environment, doubles) = Env(videoEngine: () =>
        {
            asked++;
            return Task.FromResult(true);
        });
        using var _ = TestFfmpeg.Use();
        Ui.Run(() => Create(video, environment), async form =>
        {
            var dialog = await HeardDialog((VoiceOverDialog)form);

            Pick(dialog, 0);
            Pick(dialog, 1);

            Assert.True(await Ui.Until(() => doubles.Preview?.Shown.Count == 2, 10000), "the video went to both lines");
            Assert.Equal(1, asked);
        }, seconds: 180);
    }

    [Fact]
    public void ThePreview_IsLetGoOfTheOldVideo_WhenAnotherVideoIsOpened_AndPlayingALinePausesIt()
    {
        var first = Video("one.mp4");
        var second = Video("two.mp4");
        if (first is null || second is null)
            return;

        var (environment, doubles) = Env();
        using var _ = TestFfmpeg.Use();
        Ui.Run(() => Create(first, environment), async form =>
        {
            var dialog = await HeardDialog((VoiceOverDialog)form);
            dialog.PlayOverride = _ => { };
            Pick(dialog, 0);
            Assert.True(await Ui.Until(() => doubles.Preview?.Shown.Count == 1, 10000));
            var preview = doubles.Preview!;

            dialog.PlayLine(1); // the video would be heard over the line

            Assert.Equal(1, preview.Pauses);

            await dialog.OpenVideoAsync(second);

            Assert.Equal(1, preview.Stops);
            Assert.Equal(second, preview.CurrentFile); // the old one is let go of, and the new one is in the player at once, on its first picture
            Assert.Equal(0L, preview.Shown[^1]);
            Assert.Equal(second, dialog.VideoPath);
            Assert.Empty(preview.Marks!); // the other video has no script yet
            Assert.Equal(string.Empty, preview.Caption ?? string.Empty);
        }, seconds: 180);
    }

    // ── The AI that corrects the lines ──────────────────────────────────────

    [Fact]
    public void TheAiBox_ListsTheModelOnThisComputer_AndTheServicesThatHaveAKey_AndTheOnePickedIsKept()
    {
        var (environment, _) = Env();
        using var _ = TestFfmpeg.Use();
        environment.Ai.Set(AiVendor.OpenAI, "sk-test-openai", "gpt-test");
        environment.Ai.Set(AiVendor.Claude, "sk-test-claude", "claude-test");
        Ui.Run(() => Create(null, environment), async form =>
        {
            var dialog = (VoiceOverDialog)form;

            Assert.Equal(["This computer", "OpenAI (ChatGPT) - gpt-test", "Anthropic Claude - claude-test"], dialog.AiCombo.Items.Cast<object>().Select(i => i.ToString()));
            Assert.Equal(0, dialog.AiCombo.SelectedIndex); // none was picked before: the model on this computer
            Assert.Null(dialog.PickedAi);
            Assert.Equal(VoiceOverStrings.LabelAi, dialog.AiLabel.Text);

            dialog.AiCombo.SelectedIndex = 2;

            Assert.Equal(AiVendor.Claude, dialog.PickedAi);
            Assert.Equal(AiVendor.Claude, environment.Ai.Engine);
            Assert.Equal(AiVendor.Claude, AiServiceSettings.Load(_folder.File("ai.json"), new MaskingProtector()).Engine); // kept for the next time, in the file the other windows read
            await Task.CompletedTask;
        }, seconds: 60);
    }

    [Fact]
    public void TheAiBox_ShowsTheServiceThatWasPickedBefore_AndTheServicesButtonPicksTheFirstKeyGiven()
    {
        var (environment, _) = Env();
        using var _ = TestFfmpeg.Use();
        environment.Ai.Set(AiVendor.Gemini, "key-gemini", "gemini-test");
        environment.Ai.Engine = AiVendor.Gemini;
        Ui.Run(() => Create(null, environment), async form =>
        {
            var dialog = (VoiceOverDialog)form;
            Assert.Equal(AiVendor.Gemini, dialog.PickedAi);

            // A key for another service is given in the window of the keys: the first service is still the one that is used
            dialog.ShowAiServices = ai =>
            {
                ai.Set(AiVendor.Claude, "key-claude", "claude-test");
                return DialogResult.OK;
            };
            dialog.AiServicesButton.PerformClick();
            Assert.True(await Ui.Until(() => dialog.AiCombo.Items.Count == 3, 10000), "the box has the new service");

            Assert.Equal(AiVendor.Gemini, dialog.PickedAi);
        }, seconds: 60);

        // A person who had no service and gives one has come to use it
        var (empty, _) = Env();
        Ui.Run(() => Create(null, empty), async form =>
        {
            var dialog = (VoiceOverDialog)form;
            Assert.Null(dialog.PickedAi);
            dialog.ShowAiServices = ai =>
            {
                ai.Set(AiVendor.OpenAI, "key-openai", "gpt-test");
                return DialogResult.OK;
            };

            dialog.AiServicesButton.PerformClick();

            Assert.True(await Ui.Until(() => dialog.PickedAi == AiVendor.OpenAI, 10000), "the new service is picked");
            Assert.Equal(AiVendor.OpenAI, empty.Ai.Engine);
        }, seconds: 60);
    }

    [Fact]
    public void TheAiButtons_NeedALine_AndTheOneForALineNeedsALinePicked_AndNoneIsUsedWhileAStepWorks()
    {
        var video = Video();
        if (video is null)
            return;

        var (environment, _) = Env();
        using var _ = TestFfmpeg.Use();
        Ui.Run(() => Create(video, environment), async form =>
        {
            var dialog = (VoiceOverDialog)form;
            await Opened(dialog);
            Assert.Equal(VoiceOverStrings.AiLine, dialog.AiLineButton.Text);
            Assert.Equal(VoiceOverStrings.AiAll, dialog.AiAllButton.Text);
            Assert.NotNull(dialog.AiLineButton.Image); // the sparkle of the AI
            Assert.False(dialog.AiLineButton.Enabled); // no script yet
            Assert.False(dialog.AiAllButton.Enabled);

            await Heard(dialog);
            Assert.True(dialog.AiAllButton.Enabled);
            Assert.False(dialog.AiLineButton.Enabled); // no line is picked

            Pick(dialog, 0);
            Assert.True(await Ui.Until(() => dialog.AiLineButton.Enabled, 5000), "a line is picked");

            // While a step works neither is used (nor the box)
            var gate = new TaskCompletionSource();
            var entered = new ManualResetEventSlim();
            dialog.FixerOverride = (text, _, ct) =>
            {
                entered.Set();
                gate.Task.Wait(ct);
                return text;
            };
            var fixing = dialog.FixAllAsync();
            Assert.True(await Ui.Until(() => entered.IsSet, 10000), "the AI is working");
            Assert.False(dialog.AiAllButton.Enabled);
            Assert.False(dialog.AiLineButton.Enabled);
            Assert.False(dialog.AiCombo.Enabled);
            Assert.True(dialog.StopButton.Enabled);

            gate.SetResult();
            Assert.True(await fixing, dialog.StatusText);
            Assert.True(dialog.AiAllButton.Enabled);
            Assert.True(dialog.AiLineButton.Enabled);
            Assert.True(dialog.AiCombo.Enabled);
        }, seconds: 180);
    }

    [Fact]
    public void TheAiButtonOfALine_CorrectsOnlyThePickedLine_AndKeepsItInTheGridAndTheFile()
    {
        var video = Video();
        if (video is null)
            return;

        var (environment, _) = Env();
        using var _ = TestFfmpeg.Use();
        Ui.Run(() => Create(video, environment), async form =>
        {
            var dialog = await HeardDialog((VoiceOverDialog)form);
            var asked = new List<(string Text, string Language)>();
            dialog.FixerOverride = (text, language, _) =>
            {
                asked.Add((text, language));
                return text.Replace("Лена", "Олена");
            };
            Pick(dialog, 0);

            Assert.True(await dialog.FixPickedAsync(), dialog.StatusText);

            Assert.Equal([("Привіт, це Лена.", "uk")], asked); // only the line that is picked, told in what language
            Assert.Equal("Привіт, це Олена.", dialog.Script!.Lines[0].Text);
            Assert.Equal("Добрий день.", dialog.Script.Lines[1].Text);
            Assert.Equal("Привіт, це Олена.", dialog.ScriptGrid.Rows[0].Cells["Text"].Value);
            Assert.Equal("Привіт, це Олена.", Script.Load(dialog.Work!.ScriptPath)!.Lines[0].Text);
            Assert.Equal(string.Format(VoiceOverStrings.StatusFixedFormat, 1, 1), dialog.StatusText);
            Assert.False(dialog.HasCorrector); // the model is let go of when the work is done
            Assert.False(dialog.IsRunning);
        }, seconds: 180);
    }

    [Fact]
    public void TheAiAllButton_CorrectsEveryLine_ReadingThemTogether_AndTheWordsOfTheNamesTableAreToldToTheAi()
    {
        var video = Video();
        if (video is null)
            return;

        var (environment, _) = Env();
        using var _ = TestFfmpeg.Use();
        Ui.Run(() => Create(video, environment), async form =>
        {
            var dialog = await HeardDialog((VoiceOverDialog)form);
            var asked = new List<(string Text, string Language)>();
            dialog.FixerOverride = (text, language, _) =>
            {
                asked.Add((text, language));
                return text.Replace("Лена", "Олена").Replace("Добрий", "Добрим");
            };

            Assert.True(await dialog.FixAllAsync(), dialog.StatusText);

            Assert.Equal([("Привіт, це Лена.\nДобрий день.", "uk")], asked); // one piece, a line under the other, so that each is corrected with the line round it
            Assert.Equal(["Привіт, це Олена.", "Добрим день."], dialog.Script!.Lines.Select(l => l.Text));
            Assert.Equal(["Привіт, це Олена.", "Добрим день."], dialog.ScriptGrid.Rows.Cast<DataGridViewRow>().Select(r => (string)r.Cells["Text"].Value!));
            Assert.Equal(string.Format(VoiceOverStrings.StatusFixedFormat, 2, 2), dialog.StatusText);
            Assert.Equal(["Привіт, це Олена.", "Добрим день."], Script.Load(dialog.Work!.ScriptPath)!.Lines.Select(l => l.Text));
        }, seconds: 180);
    }

    [Fact]
    public void WhatTheAiAnswers_IsTakenWordByWord_SoAnAnswerThatRewritesChangesNothing()
    {
        var video = Video();
        if (video is null)
            return;

        var (environment, _) = Env();
        using var _ = TestFfmpeg.Use();
        Ui.Run(() => Create(video, environment), async form =>
        {
            var dialog = await HeardDialog((VoiceOverDialog)form);
            dialog.FixerOverride = (_, _, _) => "Here is the corrected text: something else entirely, with more words than there were.";

            Assert.True(await dialog.FixAllAsync(), dialog.StatusText);

            Assert.Equal(VoiceOverStrings.StatusFixNothing, dialog.StatusText);
            Assert.Equal(["Привіт, це Лена.", "Добрий день."], dialog.Script!.Lines.Select(l => l.Text));
            Assert.False(dialog.UndoCorrection()); // nothing was changed: nothing to take back
        }, seconds: 180);
    }

    [Fact]
    public void TheAiButtonOfALine_WithNoLinePicked_SaysSo_AndAScriptWithNoLettersHasNothingToCorrect()
    {
        var video = Video();
        if (video is null)
            return;

        var (environment, _) = Env();
        using var _ = TestFfmpeg.Use();
        Ui.Run(() => Create(video, environment), async form =>
        {
            var dialog = await HeardDialog((VoiceOverDialog)form);
            var called = 0;
            dialog.FixerOverride = (text, _, _) =>
            {
                called++;
                return text;
            };

            Assert.False(await dialog.FixPickedAsync());
            Assert.Equal(VoiceOverStrings.StatusFixPickLine, dialog.StatusText);

            dialog.Script!.Lines[0].Text = "123 ...";
            dialog.Script.Lines[1].Text = "  ";
            Pick(dialog, 0);
            Assert.False(await dialog.FixPickedAsync());
            Assert.Equal(VoiceOverStrings.StatusFixNoText, dialog.StatusText);
            Assert.False(await dialog.FixAllAsync());
            Assert.Equal(VoiceOverStrings.StatusFixNoText, dialog.StatusText);
            Assert.Equal(0, called); // nothing was asked of the AI
        }, seconds: 180);
    }

    [Fact]
    public void ACorrectionOfTheAi_IsTakenBack_ByCtrlZInTheScript_OneCorrectionAtATime()
    {
        var video = Video();
        if (video is null)
            return;

        var (environment, _) = Env();
        using var _ = TestFfmpeg.Use();
        Ui.Run(() => Create(video, environment), async form =>
        {
            var dialog = await HeardDialog((VoiceOverDialog)form);
            dialog.FixerOverride = (text, _, _) => text.Replace("Лена", "Олена").Replace("Добрий", "Добрим");
            Pick(dialog, 0);
            Assert.True(await dialog.FixPickedAsync()); // Лена -> Олена
            dialog.ScriptGrid.CurrentCell = dialog.ScriptGrid.Rows[1].Cells["Play"]; // a cell that is not typed in (the times are, and the speaker is picked from a list)
            Assert.True(await dialog.FixPickedAsync()); // Добрий -> Добрим
            Assert.Equal(["Привіт, це Олена.", "Добрим день."], dialog.Script!.Lines.Select(l => l.Text));

            // Ctrl+Z with the script in focus takes the last one back
            dialog.ActiveControl = dialog.ScriptGrid;
            Assert.True(PressCtrlZ(dialog));
            Assert.Equal(["Привіт, це Олена.", "Добрий день."], dialog.Script.Lines.Select(l => l.Text));
            Assert.Equal("Добрий день.", dialog.ScriptGrid.Rows[1].Cells["Text"].Value);
            Assert.Equal(VoiceOverStrings.StatusUndone, dialog.StatusText);
            Assert.Equal("Добрий день.", Script.Load(dialog.Work!.ScriptPath)!.Lines[1].Text);

            Assert.True(PressCtrlZ(dialog));
            Assert.Equal(["Привіт, це Лена.", "Добрий день."], dialog.Script.Lines.Select(l => l.Text));
            Assert.False(PressCtrlZ(dialog)); // nothing more to take back: the key is left to whoever wants it

            // Not when something else has the keyboard (the table of names is not the script)
            dialog.FixerOverride = (text, _, _) => text.Replace("Лена", "Олена");
            Assert.True(await dialog.FixAllAsync());
            dialog.ActiveControl = dialog.NamesGrid;
            Assert.False(PressCtrlZ(dialog));
            Assert.Equal("Привіт, це Олена.", dialog.Script.Lines[0].Text);
        }, seconds: 180);
    }

    private static bool PressCtrlZ(VoiceOverDialog dialog)
    {
        var method = typeof(Form).GetMethod("ProcessCmdKey", BindingFlags.Instance | BindingFlags.NonPublic)!;
        object?[] arguments = [new Message(), Keys.Control | Keys.Z];
        return (bool)method.Invoke(dialog, arguments)!;
    }

    [Fact]
    public void TheCorrectionsOfTheNamesAndTerms_CanBeTakenBackToo()
    {
        var video = Video();
        if (video is null)
            return;

        var (environment, _) = Env();
        using var _ = TestFfmpeg.Use();
        Ui.Run(() => Create(video, environment, settings: new VoiceOverSettings { Engine = "tone", Glossary = "Олена = Лена", FilmCraftPath = FakeProgram() }), async form =>
        {
            var dialog = await HeardDialog((VoiceOverDialog)form);
            Assert.Single(dialog.Proposals);

            dialog.ApplyCorrections();
            Assert.Equal("Привіт, це Олена.", dialog.Script!.Lines[0].Text);

            Assert.True(dialog.UndoCorrection());

            Assert.Equal("Привіт, це Лена.", dialog.Script.Lines[0].Text);
            Assert.Equal("Привіт, це Лена.", dialog.ScriptGrid.Rows[0].Cells["Text"].Value);
            Assert.Single(dialog.Proposals); // the name is proposed again
            Assert.False(dialog.UndoCorrection());
        }, seconds: 180);
    }

    [Fact]
    public void WhenTheLinesAreTranslated_ACorrectionOfTheirTextSaysTheTranslationIsNotUpToDate()
    {
        var video = Video();
        if (video is null)
            return;

        var (environment, _) = Env();
        using var _ = TestFfmpeg.Use();
        Ui.Run(() => Create(video, environment), async form =>
        {
            var dialog = await HeardDialog((VoiceOverDialog)form);
            dialog.Script!.Lines[0].Spoken = "Hello, this is Lena.";
            dialog.FixerOverride = (text, _, _) => text.Replace("Лена", "Олена");
            Pick(dialog, 0);

            Assert.True(await dialog.FixPickedAsync());

            Assert.Equal(string.Format(VoiceOverStrings.StatusFixedFormat, 1, 1) + " " + VoiceOverStrings.StatusFixedTranslated, dialog.StatusText);
            Assert.Equal("Hello, this is Lena.", dialog.Script.Lines[0].Spoken); // the translation is not touched

            // A line that was not translated has nothing to say about it
            dialog.Script.Lines[1].Text = "Добрий день";
            dialog.FixerOverride = (text, _, _) => text.Replace("Добрий", "Добрим");
            Pick(dialog, 1);
            Assert.True(await dialog.FixPickedAsync());
            Assert.DoesNotContain(VoiceOverStrings.StatusFixedTranslated, dialog.StatusText);
        }, seconds: 180);
    }

    [Fact]
    public void TheAiButton_WithAServicePicked_AsksTheService_WithTheLanguageAndTheNames_AndNeverTheModelOnThisComputer()
    {
        var video = Video();
        if (video is null)
            return;

        var internet = new StandInInternet().Answer(HttpStatusCode.OK, "{\"choices\":[{\"message\":{\"content\":\"Привіт, це Олена.\\nДобрий день.\"},\"finish_reason\":\"stop\"}]}");
        var modelAsked = 0;
        var (environment, _) = Env(cloud: internet, fixModel: () =>
        {
            modelAsked++;
            return Task.FromResult(true);
        });
        environment.Ai.Set(AiVendor.OpenAI, "sk-test-openai", "gpt-test");
        environment.Ai.Engine = AiVendor.OpenAI;
        using var _ = TestFfmpeg.Use();
        Ui.Run(() => Create(video, environment, settings: new VoiceOverSettings { Engine = "tone", SourceLanguage = "uk", Glossary = "Olena = Lena", FilmCraftPath = FakeProgram() }), async form =>
        {
            var dialog = await HeardDialog((VoiceOverDialog)form);

            Assert.True(await dialog.FixAllAsync(), dialog.StatusText);

            Assert.Equal(["Привіт, це Олена.", "Добрий день."], dialog.Script!.Lines.Select(l => l.Text));
            Assert.Equal(0, modelAsked);
            var request = Assert.Single(internet.Requests);
            Assert.Equal("api.openai.com", request.Uri.Host);
            var messages = JsonNode.Parse(request.Body)!["messages"]!.AsArray();
            var system = (string)messages[0]!["content"]!;
            Assert.Contains("wrote down from a recording of speech", system);
            Assert.Contains("The text is in Ukrainian", system);
            Assert.Contains("Olena (also heard as Lena)", system); // the names and terms of the video
            Assert.Equal("Привіт, це Лена.\nДобрий день.", (string)messages[^1]!["content"]!); // what is asked is the lines
            Assert.Equal(SpeechCorrection.Examples("uk").Count * 2 + 2, messages.Count); // the system text, the examples, the text
            Assert.Equal(SpeechCorrection.Examples("uk")[0].Wrong, (string)messages[1]!["content"]!);
            Assert.DoesNotContain("sk-test-openai", request.Body); // the key is in a header, never in the text
            Assert.Equal(string.Format(VoiceOverStrings.StatusFixedFormat, 1, 1), dialog.StatusText);
        }, seconds: 180);
    }

    // What the person typed is what the AI is told (the text of the box, on screen, not what was kept earlier): the end of what the service reads as its instructions
    private static string SystemTextOf(StandInInternet internet, int request) =>
        (string)JsonNode.Parse(internet.Requests[request].Body)!["messages"]!.AsArray()[0]!["content"]!;

    private const string NotesAnswer = "{\"choices\":[{\"message\":{\"content\":\"Привіт, це Лена.\"},\"finish_reason\":\"stop\"}]}";

    [Fact]
    public void TheNotesForTheAi_AreToldToTheService_KeptWithTheVideo_AndShownAgainTheNextTime()
    {
        var video = Video();
        if (video is null)
            return;

        var internet = new StandInInternet().Answer(HttpStatusCode.OK, "{\"choices\":[{\"message\":{\"content\":\"Привіт, це Олена.\\nДобрий день.\"},\"finish_reason\":\"stop\"}]}");
        var (environment, _) = Env(cloud: internet);
        environment.Ai.Set(AiVendor.OpenAI, "sk-test-openai", "gpt-test");
        environment.Ai.Engine = AiVendor.OpenAI;
        const string notes = "Two languages mixed.\nThe woman is Olena, not Lena.";
        string workFolder = string.Empty;
        using var _ = TestFfmpeg.Use();
        // Roomy: the box is as wide as the column of the script, which on the 1024 x 768 screen of the CI runner (a window of 968 px) is not over 300 px
        Ui.Run(() => Roomy(Create(video, environment, settings: new VoiceOverSettings { Engine = "tone", SourceLanguage = "uk", FilmCraftPath = FakeProgram() })), async form =>
        {
            var dialog = await HeardDialog((VoiceOverDialog)form);
            workFolder = dialog.Work!.Folder;

            // A box of its own under the AI buttons, in the column of the script, with words on it that say what it is for
            Assert.True(dialog.AiNotesBox.Enabled);
            Assert.True(dialog.AiNotesBox.Multiline);
            Assert.Equal("", dialog.AiNotesBox.Text);
            Assert.Equal(VoiceOverStrings.PlaceholderAiNotes, dialog.AiNotesBox.Hint);
            Assert.Equal(SpeechCorrection.MaximumNotes, dialog.AiNotesBox.MaxLength);
            var boxTop = dialog.AiNotesBox.PointToScreen(Point.Empty).Y;
            Assert.True(boxTop > dialog.AiLineButton.PointToScreen(Point.Empty).Y + dialog.AiLineButton.Height - 1); // under the buttons
            Assert.True(boxTop + dialog.AiNotesBox.Height <= dialog.ScriptGrid.PointToScreen(Point.Empty).Y); // over the lines
            Assert.True(dialog.AiNotesBox.Width > 300, $"the box is {dialog.AiNotesBox.Width} px wide");
            Assert.False(File.Exists(dialog.Work.AiNotesFile)); // nothing written, nothing kept

            dialog.AiNotesBox.Text = notes; // typed, and the box is not left
            Assert.True(await dialog.FixAllAsync(), dialog.StatusText);

            var request = Assert.Single(internet.Requests);
            var system = SystemTextOf(internet, 0);
            Assert.Contains("The text is in Ukrainian", system);
            Assert.EndsWith("What they wrote:\n" + notes, system.Replace("\r\n", "\n")); // the last thing the service reads, as it was written
            var messages = JsonNode.Parse(request.Body)!["messages"]!.AsArray();
            Assert.Equal("Привіт, це Лена.\nДобрий день.", (string)messages[^1]!["content"]!); // and only there: what is asked about is the lines
            Assert.Equal(notes, File.ReadAllText(dialog.Work.AiNotesFile)); // kept with the video as it was asked with
        }, seconds: 180);

        // The next time the window is opened for the video, the notes are in the box again (and still for the video: another folder has none)
        Ui.Run(() => Create(video, environment), async form =>
        {
            var dialog = (VoiceOverDialog)form;
            await Opened(dialog);

            Assert.Equal(notes.Replace("\n", "\r\n"), dialog.AiNotesBox.Text); // with the line ends a text box shows as lines: a bare \n would run the lines together
            Assert.Equal(workFolder, dialog.Work!.Folder);
        }, seconds: 90);
    }

    [Fact]
    public void TheAiButtonOfALine_AlsoTellsTheNotes_AndNoNotesSayNothingExtra()
    {
        var video = Video();
        if (video is null)
            return;

        var internet = new StandInInternet().Answer(HttpStatusCode.OK, NotesAnswer).Answer(HttpStatusCode.OK, NotesAnswer).Answer(HttpStatusCode.OK, NotesAnswer);
        var (environment, _) = Env(cloud: internet);
        environment.Ai.Set(AiVendor.OpenAI, "sk-test-openai", "gpt-test");
        environment.Ai.Engine = AiVendor.OpenAI;
        using var _ = TestFfmpeg.Use();
        Ui.Run(() => Create(video, environment, settings: new VoiceOverSettings { Engine = "tone", SourceLanguage = "uk", FilmCraftPath = FakeProgram() }), async form =>
        {
            var dialog = await HeardDialog((VoiceOverDialog)form);
            Pick(dialog, 0);

            Assert.True(await dialog.FixPickedAsync(), dialog.StatusText); // nothing was written
            Assert.DoesNotContain("tells you more about it", SystemTextOf(internet, 0));
            Assert.False(File.Exists(dialog.Work!.AiNotesFile));

            dialog.AiNotesBox.Text = "The talk is a birthday.";
            Assert.True(await dialog.FixPickedAsync(), dialog.StatusText);
            Assert.EndsWith("What they wrote:\nThe talk is a birthday.", SystemTextOf(internet, 1));

            dialog.AiNotesBox.Text = "  \r\n ";  // blank: taken away again, and not told
            Assert.True(await dialog.FixPickedAsync(), dialog.StatusText);
            Assert.DoesNotContain("tells you more about it", SystemTextOf(internet, 2));
            Assert.False(File.Exists(dialog.Work.AiNotesFile));
        }, seconds: 180);
    }

    [Fact]
    public void TheNotesForTheAi_AreOfTheVideoThatIsOpen_NotOfTheNextOne_AndTheBoxNeedsAVideo()
    {
        var video = Video();
        var other = Video("other.mp4");
        if (video is null || other is null)
            return;

        var (environment, _) = Env();
        using var _ = TestFfmpeg.Use();
        Ui.Run(() => Create(video, environment), async form =>
        {
            var dialog = (VoiceOverDialog)form;
            await Opened(dialog);
            var first = dialog.Work!;

            dialog.AiNotesBox.Text = "About the first talk."; // typed, not left

            await dialog.OpenVideoAsync(other); // the notes are kept with the video that is left
            Assert.Equal("", dialog.AiNotesBox.Text); // another video, another story
            Assert.Equal("About the first talk.", File.ReadAllText(first.AiNotesFile));
            Assert.False(File.Exists(dialog.Work!.AiNotesFile));

            dialog.AiNotesBox.Text = "About the other one.";
            await dialog.OpenVideoAsync(video);
            Assert.Equal("About the first talk.", dialog.AiNotesBox.Text);
            Assert.Equal("About the other one.", File.ReadAllText(Path.Combine(VoiceOverWork.DefaultFolder(other), "ai-notes.txt")));

            // The notes are kept when the window is closed, too
            dialog.AiNotesBox.Text = "Changed before closing.";
        }, seconds: 120);

        Assert.Equal("Changed before closing.", File.ReadAllText(Path.Combine(VoiceOverWork.DefaultFolder(video), "ai-notes.txt")));
    }

    [Fact]
    public void TheNotesBox_WithoutAVideo_IsOffUntilOneIsOpened()
    {
        var video = Video();
        if (video is null)
            return;

        var (environment, _) = Env();
        using var _ = TestFfmpeg.Use();
        Ui.Run(() => Create(null, environment), async form =>
        {
            var dialog = (VoiceOverDialog)form;
            Assert.True(await Ui.Until(() => dialog.StatusText == VoiceOverStrings.StatusPickVideo, 10000), dialog.StatusText);

            Assert.False(dialog.AiNotesBox.Enabled); // there is no video to keep them with
            Assert.Equal("", dialog.AiNotesBox.Text);

            await dialog.OpenVideoAsync(video);

            Assert.True(dialog.AiNotesBox.Enabled);
        }, seconds: 90);
    }

    [Fact]
    public void TheAiButton_WhenTheServiceRefuses_SaysWhy_AndChangesNothing()
    {
        var video = Video();
        if (video is null)
            return;

        var internet = new StandInInternet().Answer(HttpStatusCode.Unauthorized, "{\"error\":{\"message\":\"bad key\"}}");
        var (environment, _) = Env(cloud: internet);
        environment.Ai.Set(AiVendor.OpenAI, "sk-test-openai", "gpt-test");
        environment.Ai.Engine = AiVendor.OpenAI;
        using var _ = TestFfmpeg.Use();
        Ui.Run(() => Create(video, environment), async form =>
        {
            var dialog = await HeardDialog((VoiceOverDialog)form);

            Assert.False(await dialog.FixAllAsync());

            Assert.StartsWith(string.Format(VoiceOverStrings.StatusFixFailedFormat, string.Empty).TrimEnd(), dialog.StatusText);
            Assert.Contains("bad key", dialog.StatusText);
            Assert.Equal(["Привіт, це Лена.", "Добрий день."], dialog.Script!.Lines.Select(l => l.Text));
            Assert.False(dialog.IsRunning);
            Assert.False(dialog.HasCorrector);
        }, seconds: 180);
    }

    [Fact]
    public void TheAiButton_WithTheModelOnThisComputer_AsksForTheModelFirst_AndANoLeavesTheTextAlone()
    {
        var video = Video();
        if (video is null)
            return;

        var asked = 0;
        var (environment, _) = Env(fixModel: () =>
        {
            asked++;
            return Task.FromResult(false);
        });
        using var _ = TestFfmpeg.Use();
        Ui.Run(() => Create(video, environment), async form =>
        {
            var dialog = await HeardDialog((VoiceOverDialog)form);

            Assert.False(await dialog.FixAllAsync());

            Assert.Equal(1, asked);
            Assert.Equal(VoiceOverStrings.StatusFixDeclined, dialog.StatusText);
            Assert.Equal(["Привіт, це Лена.", "Добрий день."], dialog.Script!.Lines.Select(l => l.Text));
            Assert.False(dialog.HasCorrector);
        }, seconds: 180);
    }

    [Fact]
    public void TheAiButton_WithAModelThatIsSaidToBeThereButIsNot_SaysTheTextCouldNotBeCorrected()
    {
        var video = Video();
        if (video is null)
            return;

        var (environment, _) = Env(fixModel: () => Task.FromResult(true)); // the models folder of the test has no model in it
        using var _ = TestFfmpeg.Use();
        Ui.Run(() => Create(video, environment), async form =>
        {
            var dialog = await HeardDialog((VoiceOverDialog)form);

            Assert.False(await dialog.FixAllAsync());

            Assert.StartsWith(string.Format(VoiceOverStrings.StatusFixFailedFormat, string.Empty).TrimEnd(), dialog.StatusText);
            Assert.Equal(["Привіт, це Лена.", "Добрий день."], dialog.Script!.Lines.Select(l => l.Text));
            Assert.False(dialog.HasCorrector);
            Assert.False(dialog.IsRunning);
            Assert.True(dialog.AiAllButton.Enabled); // the window is usable again
        }, seconds: 180);
    }

    [Fact]
    public void TheStopButton_StopsTheAi_AndNothingIsChanged()
    {
        var video = Video();
        if (video is null)
            return;

        var (environment, _) = Env();
        using var _ = TestFfmpeg.Use();
        Ui.Run(() => Create(video, environment), async form =>
        {
            var dialog = await HeardDialog((VoiceOverDialog)form);
            var entered = new ManualResetEventSlim();
            dialog.FixerOverride = (text, _, ct) =>
            {
                entered.Set();
                ct.WaitHandle.WaitOne(); // works until it is stopped
                ct.ThrowIfCancellationRequested();
                return text.Replace("Лена", "Олена");
            };

            var fixing = dialog.FixAllAsync();
            Assert.True(await Ui.Until(() => entered.IsSet, 10000), "the AI is working");
            dialog.Stop();

            Assert.False(await fixing);
            Assert.Equal(VoiceOverStrings.StatusStopped, dialog.StatusText);
            Assert.Equal(["Привіт, це Лена.", "Добрий день."], dialog.Script!.Lines.Select(l => l.Text));
            Assert.False(dialog.HasCorrector);
            Assert.False(dialog.IsRunning);
        }, seconds: 180);
    }

    [Fact]
    public void TheStopButton_OfALongCorrection_KeepsWhatTheAiCorrectedUntilThen_AndThatCanBeTakenBack()
    {
        var video = Video();
        if (video is null)
            return;

        var (environment, _) = Env();
        using var _ = TestFfmpeg.Use();
        Ui.Run(() => Create(video, environment), async form =>
        {
            var dialog = await HeardDialog((VoiceOverDialog)form);
            // Two lines that are each nearly the size of a piece, so that they are corrected in two pieces, one after the other
            var filler = string.Concat(Enumerable.Repeat("слово ", 80));
            dialog.Script!.Lines[0].Text = "Привіт, це Лена. " + filler;
            dialog.Script.Lines[1].Text = "Добрий день, Лена. " + filler;
            var calls = 0;
            var entered = new ManualResetEventSlim();
            dialog.FixerOverride = (text, _, ct) =>
            {
                if (++calls == 1)
                    return text.Replace("Лена", "Олена");

                entered.Set();
                ct.WaitHandle.WaitOne(); // the second piece takes as long as it takes: the person stops it
                ct.ThrowIfCancellationRequested();
                return text;
            };

            var fixing = dialog.FixAllAsync();
            Assert.True(await Ui.Until(() => entered.IsSet, 10000), "the AI is on the second piece");
            dialog.Stop();

            Assert.True(await fixing, dialog.StatusText); // a stop that has kept something is not a failure
            Assert.StartsWith("Привіт, це Олена. слово", dialog.Script.Lines[0].Text); // the first piece is corrected
            Assert.StartsWith("Добрий день, Лена. слово", dialog.Script.Lines[1].Text); // the second was cut off
            Assert.Equal(string.Format(VoiceOverStrings.StatusFixedFormat, 1, 1) + " " + VoiceOverStrings.StatusStopped, dialog.StatusText);
            Assert.False(dialog.IsRunning);
            Assert.False(dialog.HasCorrector);
            Assert.StartsWith("Привіт, це Олена. слово", Script.Load(dialog.Work!.ScriptPath)!.Lines[0].Text);

            Assert.True(dialog.UndoCorrection());
            Assert.StartsWith("Привіт, це Лена. слово", dialog.Script.Lines[0].Text);
        }, seconds: 180);
    }

    [Fact]
    public void WhatTheMainWindowSaysOfADownload_IsShownInTheStatusLine_BecauseItsStatusBarIsBehindTheWindow()
    {
        var (environment, _) = Env();
        using var _ = TestFfmpeg.Use();
        Ui.Run(() => Create(null, environment), async form =>
        {
            var dialog = (VoiceOverDialog)form;

            dialog.ShowModelStatus("Downloading the AI model (120 of 1788 MB)...");

            Assert.Equal("Downloading the AI model (120 of 1788 MB)...", dialog.StatusText);
            await Task.CompletedTask;
        }, seconds: 60);
    }

    // ── The splitters ───────────────────────────────────────────────────────

    private static bool Inside(Control child, Control parent)
    {
        for (var control = child; control is not null; control = control.Parent)
        {
            if (control == parent)
                return true;
        }

        return false;
    }

    [Fact]
    public void TheColumns_AreDividedBySplitters_ThatAreAtTheirUsualPlacesWhenNothingWasKept()
    {
        var (environment, _) = Env();
        using var _ = TestFfmpeg.Use();
        Ui.Run(() => Create(null, environment), async form =>
        {
            var dialog = (VoiceOverDialog)form;

            // Steps | script | (preview over corrections), each pair divided by a splitter
            Assert.Equal(Orientation.Vertical, dialog.StepsSplit.Orientation);
            Assert.Equal(Orientation.Vertical, dialog.ScriptSplit.Orientation);
            Assert.Equal(Orientation.Horizontal, dialog.PreviewSplit.Orientation);
            Assert.Equal(Orientation.Horizontal, dialog.SpeakersSplit.Orientation);
            Assert.True(Inside(dialog.ScriptGrid, dialog.SpeakersSplit.Panel1)); // the script over its speakers, with a splitter between them
            Assert.True(Inside(dialog.SpeakersPanel, dialog.SpeakersSplit.Panel2));
            Assert.True(Inside(dialog.SpeakersSplit, dialog.ScriptSplit.Panel1));
            Assert.True(Inside(dialog.ListenButton, dialog.StepsSplit.Panel1));
            Assert.True(Inside(dialog.ScriptGrid, dialog.ScriptSplit.Panel1));
            Assert.True(Inside(dialog.SpeakersPanel, dialog.ScriptSplit.Panel1));
            Assert.True(Inside(dialog.AiLineButton, dialog.ScriptSplit.Panel1));
            Assert.True(Inside(dialog.PreviewNote, dialog.PreviewSplit.Panel1));
            Assert.True(Inside(dialog.CorrectionsList, dialog.PreviewSplit.Panel2));
            Assert.True(Inside(dialog.ScriptSplit, dialog.StepsSplit.Panel2));
            Assert.True(Inside(dialog.PreviewSplit, dialog.ScriptSplit.Panel2));
            Assert.All(new[] { dialog.StepsSplit, dialog.ScriptSplit, dialog.PreviewSplit, dialog.SpeakersSplit }, split => Assert.True(split.SplitterWidth >= 5, "a bar that can be taken hold of"));

            // The usual places (a small screen gives the panels no less than their smallest sizes, and the others what is left)
            Assert.Equal(VoiceOverDialog.DefaultStepsWidth, dialog.StepsSplit.SplitterDistance);
            Assert.InRange(dialog.ScriptSplit.Panel2.Width, 200, VoiceOverDialog.DefaultSideWidth);
            Assert.InRange(dialog.PreviewSplit.Panel1.Height, 140, VoiceOverDialog.DefaultPreviewHeight);
            Assert.InRange(dialog.SpeakersSplit.Panel2.Height, 70, VoiceOverDialog.DefaultSpeakersHeight);
            Assert.True(dialog.SpeakersSplit.Panel1.Height >= 120, "the script has height");
            Assert.True(dialog.ScriptSplit.Panel1.Width >= 300);
            Assert.True(dialog.PreviewSplit.Panel2.Height >= 90);
            Assert.True(dialog.ScriptGrid.Width > 200, "the script has room");
            await Task.CompletedTask;
        }, seconds: 60);
    }

    [Fact]
    public void ASplitterThatWasMoved_IsKeptInTheSettings_WhenTheWindowIsClosed()
    {
        var (environment, _) = Env();
        using var _ = TestFfmpeg.Use();
        Ui.Run(() => Roomy(Create(null, environment)), async form =>
        {
            var dialog = (VoiceOverDialog)form;
            Assert.True(dialog.ScriptSplit.Width > 900, "a window that is big enough to move the splitters in");

            dialog.StepsSplit.SplitterDistance = 450;
            dialog.PerformLayout();
            dialog.ScriptSplit.SplitterDistance = dialog.ScriptSplit.Width - dialog.ScriptSplit.SplitterWidth - 420;
            dialog.PreviewSplit.SplitterDistance = 200;
            dialog.SpeakersSplit.SplitterDistance = dialog.SpeakersSplit.Height - dialog.SpeakersSplit.SplitterWidth - 190;

            var kept = dialog.ReadSettings();
            Assert.Equal(450, kept.StepsWidth);
            Assert.Equal(420, kept.SideWidth);
            Assert.Equal(200, kept.PreviewHeight);
            Assert.Equal(190, kept.SpeakersHeight);
            Assert.Equal(190, dialog.SpeakersSplit.Panel2.Height);
            Assert.Equal(420, dialog.ScriptSplit.Panel2.Width);
            dialog.Close();
            await Task.CompletedTask;
        }, seconds: 60);

        var saved = VoiceOverSettings.Load(SettingsFile);
        Assert.Equal((450, 420, 200, 190), (saved.StepsWidth, saved.SideWidth, saved.PreviewHeight, saved.SpeakersHeight));
    }

    [Fact]
    public void TheSplittersKept_AreWhereTheWindowOpensAgain_AndTheOthersStayWhereTheyAre()
    {
        var (environment, _) = Env();
        using var _ = TestFfmpeg.Use();
        Ui.Run(() => Roomy(Create(null, environment, settings: new VoiceOverSettings { Engine = "tone", StepsWidth = 430, SideWidth = 410, PreviewHeight = 210, SpeakersHeight = 200 })), async form =>
        {
            var dialog = (VoiceOverDialog)form;

            Assert.Equal(430, dialog.StepsSplit.SplitterDistance);
            Assert.Equal(410, dialog.ScriptSplit.Panel2.Width);
            Assert.Equal(210, dialog.PreviewSplit.SplitterDistance);
            Assert.Equal(200, dialog.SpeakersSplit.Panel2.Height);
            Assert.Equal(430, dialog.ReadSettings().StepsWidth); // left alone: it is not changed by being opened and closed
            await Task.CompletedTask;
        }, seconds: 60);
    }

    [Fact]
    public void ASplitterPlaceThatDoesNotFitThisWindow_IsPutWhereItFits_AndTheWindowStillOpens()
    {
        var (environment, _) = Env();
        using var _ = TestFfmpeg.Use();
        Ui.Run(() => Create(null, environment, settings: new VoiceOverSettings { Engine = "tone", StepsWidth = 5000, SideWidth = 5000, PreviewHeight = 5000, SpeakersHeight = 5000 }), async form =>
        {
            var dialog = (VoiceOverDialog)form;

            // Every panel keeps its smallest size, whatever was kept (a window that was big, opened on a small screen)
            Assert.True(dialog.StepsSplit.Panel2.Width >= 520);
            Assert.True(dialog.ScriptSplit.Panel1.Width >= 300);
            Assert.True(dialog.PreviewSplit.Panel2.Height >= 90);
            Assert.True(dialog.SpeakersSplit.Panel1.Height >= 120);
            Assert.True(dialog.ScriptGrid.Width > 100);
            await Task.CompletedTask;
        }, seconds: 60);

        // and a zero (nothing kept) or a place that is too small is the smallest, not an error
        var (smaller, _) = Env();
        Ui.Run(() => Create(null, smaller, settings: new VoiceOverSettings { Engine = "tone", StepsWidth = 1, SideWidth = 1, PreviewHeight = 1, SpeakersHeight = 1 }), async form =>
        {
            var dialog = (VoiceOverDialog)form;

            Assert.True(dialog.StepsSplit.Panel1.Width >= 280);
            Assert.True(dialog.ScriptSplit.Panel2.Width >= 200);
            Assert.True(dialog.PreviewSplit.Panel1.Height >= 140);
            Assert.True(dialog.SpeakersSplit.Panel2.Height >= 70);
            await Task.CompletedTask;
        }, seconds: 60);
    }

    [Fact]
    public void TheSplitterBars_AreSeenAgainstThePanels_InBothThemes()
    {
        foreach (var dark in new[] { true, false })
        {
            var (environment, _) = Env();
            using var _ = TestFfmpeg.Use();
            Ui.Run(() => Create(null, environment, dark: dark), async form =>
            {
                var dialog = (VoiceOverDialog)form;
                var bar = dark ? ThemeManager.DarkBorder : SystemColors.ControlDark;

                Assert.All(new[] { dialog.StepsSplit, dialog.ScriptSplit, dialog.PreviewSplit, dialog.SpeakersSplit }, split => Assert.Equal(bar, split.BackColor));
                Assert.NotEqual(bar, dialog.StepsSplit.Panel1.BackColor); // the bar is not the colour of what it divides
                await Task.CompletedTask;
            }, seconds: 60);
        }
    }

    [Fact]
    public void TheSpeakers_ScrollWhenThereAreMoreThanTheirPartOfTheWindowHasRoomFor()
    {
        var video = Video();
        if (video is null)
            return;

        // A script that was made before, with eight speakers
        var work = new VoiceOverWork(VoiceOverWork.DefaultFolder(video), video);
        new Script
        {
            Language = "uk",
            Speakers = [.. Enumerable.Range(0, 8).Select(i => new ScriptSpeaker { Number = i, Name = "Speaker " + (i + 1) })],
            Lines = [.. Enumerable.Range(0, 8).Select(i => new ScriptLine { Start = i * 0.2, End = i * 0.2 + 0.15, Speaker = i, Text = "Line " + i })],
        }.Save(work.ScriptPath);
        var (environment, _) = Env();
        using var _ = TestFfmpeg.Use();
        Ui.Run(() => Roomy(Create(video, environment)), async form =>
        {
            var dialog = (VoiceOverDialog)form;
            Assert.True(await Ui.Until(() => dialog.Script is { Speakers.Count: 8 } && !dialog.IsRunning, 20000));
            var scroll = Assert.IsType<Panel>(dialog.SpeakersPanel.Parent);

            // The speakers' part of the window is small: all eight are there, a scroll bar is, and the last one can be got to
            Assert.Equal(8, dialog.SpeakersPanel.RowCount);
            Assert.True(scroll.VerticalScroll.Visible, "a scroll bar for the speakers that do not fit");
            Assert.False(scroll.HorizontalScroll.Visible);
            Assert.True(scroll.DisplayRectangle.Height > scroll.ClientSize.Height);
            scroll.ScrollControlIntoView(dialog.SpeakersPanel.GetControlFromPosition(0, 7)!);
            Assert.True(scroll.VerticalScroll.Value > 0);

            // Dragged bigger, the part shows more of them (and the script shows less)
            var before = dialog.SpeakersSplit.Panel2.Height;
            dialog.SpeakersSplit.SplitterDistance -= 100;
            Assert.True(dialog.SpeakersSplit.Panel2.Height > before + 90);
        }, seconds: 90);
    }

    [Fact]
    public void TheControlsOfTheSteps_AreAllAtTheLeft_EachWithItsCaptionOverIt()
    {
        var (environment, _) = Env();
        Ui.Run(() => Create(null, environment), async form =>
        {
            var dialog = (VoiceOverDialog)form;
            dialog.PerformLayout();

            // A caption over each box, and the two of one left edge
            foreach (var box in new Control[] { dialog.LanguageCombo, dialog.SpeakersNumeric, dialog.VoiceLanguageCombo, dialog.SpeedNumeric, dialog.EngineCombo, dialog.OriginalCombo, dialog.OriginalDbNumeric, dialog.LoudnessNumeric })
            {
                var field = Assert.IsType<TableLayoutPanel>(box.Parent);
                var caption = Assert.IsType<Label>(field.GetControlFromPosition(0, 0));
                Assert.Same(box, field.GetControlFromPosition(0, 1));
                Assert.False(string.IsNullOrWhiteSpace(caption.Text));
                Assert.True(caption.Bottom <= box.Top, $"the caption '{caption.Text}' is over its box");
                Assert.Equal(caption.Left, box.Left);
            }

            // What begins a row of a step begins at the same place: the left of the column
            static int Left(Control control) => control.PointToScreen(Point.Empty).X;
            var firsts = new Control[]
            {
                dialog.LanguageCombo, dialog.ListenButton, dialog.NamesGrid, dialog.AddPeopleButton, dialog.VoiceLanguageCombo, dialog.EngineCombo, dialog.VoiceButton,
                dialog.OriginalCombo, dialog.BurnCheck, dialog.ExportSubtitlesButton, dialog.FilmCraftLink, dialog.MakeVideoButton, dialog.SaveProjectButton,
            };
            Assert.Single(firsts.Select(Left).Distinct());
            Assert.Equal(Left(firsts[0]), Left(dialog.LanguageCombo.Parent!)); // the caption and the box both start there
            await Task.CompletedTask;
        });
    }

    [Fact]
    public void TheColumnOfSteps_NeedsNoScrollBar_WhenTheWindowIsAsBigAsItIsMeantToBe()
    {
        var (environment, _) = Env();
        // 1500 x 1020 is what the window is meant to have (VoiceOverDialog's constructor) on a screen that has the room: made so on any screen, so that this runs on the runner of the CI too
        Ui.Run(() => Roomy(Create(null, environment, settings: new VoiceOverSettings()), height: 1020), async form =>
        {
            var dialog = (VoiceOverDialog)form;
            Control? column = dialog.LanguageCombo;
            while (column is not null && column is not ScrollableControl { AutoScroll: true })
                column = column.Parent;

            var steps = Assert.IsAssignableFrom<ScrollableControl>(column);
            Assert.False(steps.VerticalScroll.Visible, $"the steps need {steps.DisplayRectangle.Height} px and the column has {steps.ClientSize.Height}");
            Assert.True(dialog.OpenProjectButton.Parent!.Parent!.Bottom < steps.ClientSize.Height, "the last group ends inside the column"); // with a little room to spare
            await Task.CompletedTask;
        });
    }

    [Fact]
    public void TheColumnOfSteps_ScrollsWhenTheWindowIsTooLowForIt_SoThatNoButtonIsOutOfReach()
    {
        var (environment, _) = Env();
        Ui.Run(() => Create(null, environment, settings: new VoiceOverSettings()), async form =>
        {
            var dialog = (VoiceOverDialog)form;
            dialog.ClientSize = new Size(dialog.ClientSize.Width, 700);
            await Task.Delay(300);

            Control? column = dialog.LanguageCombo;
            while (column is not null && column is not ScrollableControl { AutoScroll: true })
                column = column.Parent;

            var steps = Assert.IsAssignableFrom<ScrollableControl>(column);
            var last = dialog.OpenProjectButton.Parent!.Parent!;
            Assert.True(last.Bottom > steps.ClientSize.Height, $"the window is too low for the steps (last group ends at {last.Bottom}, the column is {steps.ClientSize.Height})");
            Assert.True(steps.VerticalScroll.Visible, "a scroll bar to reach the rest");
            Assert.True(steps.VerticalScroll.Maximum > steps.ClientSize.Height / 2, $"the scroll range covers what is hidden ({steps.VerticalScroll.Maximum})");
        });
    }

    // ── Translate: the line that is picked, and all of them ─────────────────────

    [Fact]
    public void Translate_TranslatesOnlyTheLineThatIsPicked_ByItself_AndTranslateAllEveryLine()
    {
        var video = Video();
        if (video is null)
            return;

        var asked = new List<string>();
        var (environment, _) = Env(chat: (system, user, token) =>
        {
            asked.Add(user);
            var items = JsonSerializer.Deserialize<List<Dictionary<string, JsonElement>>>(user)!;
            return Task.FromResult(JsonSerializer.Serialize(items.Select(i => new { id = i["id"].GetInt32(), text = "EN: " + i["text"].GetString() })));
        });
        using var _ = TestFfmpeg.Use();
        Ui.Run(() => Create(video, environment, settings: new VoiceOverSettings { Engine = "tone", TargetLanguage = "en", FilmCraftPath = FakeProgram() }), async form =>
        {
            var dialog = await HeardDialog((VoiceOverDialog)form);

            // No line picked: the button for a line is off, the one for all is on; asked anyway, it says what to do
            Assert.False(dialog.TranslateLineButton.Enabled);
            Assert.True(dialog.TranslateAllButton.Enabled);
            Assert.False(await dialog.TranslatePickedAsync());
            Assert.Equal(VoiceOverStrings.StatusTranslatePickLine, dialog.StatusText);
            Assert.Empty(asked);

            // A line picked: it is translated by itself, the other is left as it was
            dialog.Script!.Lines[1].Spoken = "kept as it was";
            Pick(dialog, 0);
            Assert.True(dialog.TranslateLineButton.Enabled);
            Assert.True(await dialog.TranslatePickedAsync(), dialog.StatusText);

            Assert.Equal(["EN: Привіт, це Лена.", "kept as it was"], dialog.Script.Lines.Select(l => l.Spoken));
            Assert.Equal("EN: Привіт, це Лена.", dialog.ScriptGrid.Rows[0].Cells["Spoken"].Value);
            Assert.Equal("kept as it was", dialog.ScriptGrid.Rows[1].Cells["Spoken"].Value);
            var sent = Assert.Single(asked);
            Assert.Contains("Лена", sent);
            Assert.DoesNotContain("Добрий", sent); // only that line goes to the service
            Assert.Equal(string.Format(VoiceOverStrings.StatusTranslatedLineFormat, 1, PhotoLiker.Video.SpeechLanguages.Describe("en")), dialog.StatusText);
            Assert.Equal("en", dialog.Script.SpokenLanguage);
            Assert.Equal("EN: Привіт, це Лена.", Script.Load(dialog.Work!.ScriptPath)!.Lines[0].Spoken); // and it is kept

            // The other line, picked now, is translated the same way; then all of them again
            Pick(dialog, 1);
            Assert.True(await dialog.TranslatePickedAsync());
            Assert.Equal("EN: Добрий день.", dialog.Script.Lines[1].Spoken);
            asked.Clear();
            Assert.True(await dialog.TranslateAsync());
            Assert.Single(asked);
            Assert.Contains("Лена", asked[0]);
            Assert.Contains("Добрий", asked[0]); // all the lines in one list
        }, seconds: 180);
    }

    [Fact]
    public void Translate_OfALineWithNoText_OrOfTheSameLanguage_SaysSo_AndALineTheServiceDeclinesIsToldByItsNumber()
    {
        var video = Video();
        if (video is null)
            return;

        var (environment, _) = Env(chat: (system, user, token) => user.Contains("Добрий") ? throw new ServiceDeclinedException("declined") : English(user));
        using var _ = TestFfmpeg.Use();
        Ui.Run(() => Create(video, environment, settings: new VoiceOverSettings { Engine = "tone", TargetLanguage = "en", FilmCraftPath = FakeProgram() }), async form =>
        {
            var dialog = await HeardDialog((VoiceOverDialog)form);

            dialog.Script!.Lines[0].Text = "  ";
            Pick(dialog, 0);
            Assert.False(await dialog.TranslatePickedAsync());
            Assert.Equal(VoiceOverStrings.StatusTranslateNoText, dialog.StatusText);

            Pick(dialog, 1);
            Assert.True(await dialog.TranslatePickedAsync()); // declined: the step is done (as with Translate all), and the person is told which line and what to do
            Assert.Equal(string.Format(VoiceOverStrings.StatusTranslateLineDeclinedFormat, 2), dialog.StatusText);
            Assert.Equal("", dialog.Script.Lines[1].Spoken);
        }, seconds: 180);

        var (same, _) = Env(chat: (system, user, token) => English(user));
        Ui.Run(() => Create(video, same, settings: new VoiceOverSettings { Engine = "tone", TargetLanguage = "", FilmCraftPath = FakeProgram() }), async form =>
        {
            var dialog = await HeardDialog((VoiceOverDialog)form);
            Pick(dialog, 0);

            Assert.False(await dialog.TranslatePickedAsync());

            Assert.Equal(VoiceOverStrings.StatusSameLanguage, dialog.StatusText);
        }, seconds: 180);
    }

    // ── The folder of the replicas, and a track that is open in a player ────────

    [Fact]
    public void OpenFolderAfterGenerateVoice_OpensTheFolderOfTheReplicas_EvenBeforeAnythingIsInIt()
    {
        var video = Video();
        if (video is null)
            return;

        var (environment, _) = Env();
        var opened = new List<string>();
        using var _ = TestFfmpeg.Use();
        Ui.Run(() => Create(video, environment, settings: new VoiceOverSettings { Engine = "tone", FilmCraftPath = FakeProgram() }), async form =>
        {
            var dialog = (VoiceOverDialog)form;
            dialog.OpenAction = opened.Add;
            await Opened(dialog);
            Assert.True(dialog.OpenReplicasButton.Enabled);
            Assert.False(Directory.Exists(dialog.Work!.PhrasesFolder));

            dialog.OpenReplicasButton.PerformClick();

            Assert.Equal([dialog.Work.PhrasesFolder], opened);
            Assert.True(Directory.Exists(dialog.Work.PhrasesFolder));
            Assert.EndsWith(Path.Combine("phrases", VoiceOverWork.LanguageTag(dialog.SubtitleLanguage())), dialog.Work.PhrasesFolder); // the replicas of the language of the voice

            // After the replicas are made it is the folder with their files
            Assert.True(await dialog.ListenAsync());
            Assert.True(await dialog.VoiceAsync());
            opened.Clear();
            dialog.OpenReplicasButton.PerformClick();
            Assert.Equal([dialog.Work.PhrasesFolder], opened);
            Assert.NotEmpty(Directory.EnumerateFiles(dialog.Work.PhrasesFolder, "*.wav"));
        }, seconds: 180);
    }

    [Fact]
    public void ASecondLanguage_GetsItsOwnVoiceSubtitlesAndVideo_AndTheFirstOnesAreLeftAlone()
    {
        var video = Video();
        if (video is null)
            return;

        string folder = string.Empty;
        var label = string.Empty;
        var (first, _) = Env();
        var (second, _) = Env();
        using var _ = TestFfmpeg.Use();

        // Made in Ukrainian
        Ui.Run(() => Create(video, first, settings: new VoiceOverSettings { Engine = "tone", FilmCraftPath = FakeProgram(), Original = OriginalSound.Mute, TargetLanguage = "uk" }), async form =>
        {
            var dialog = await HeardDialog((VoiceOverDialog)form);
            Assert.True(await dialog.VoiceAsync(), dialog.StatusText);
            Assert.True(await dialog.MakeVideoAsync(), dialog.StatusText);

            folder = dialog.Work!.Folder;
            label = dialog.Work.VoiceLabel;
            Assert.StartsWith("Low-male", label); // the voice that says the lines: its name and sex
            Assert.Equal($"voice.uk.{label}.wav", Path.GetFileName(dialog.Work.VoicePath));
            Assert.Equal("subtitles.uk.srt", Path.GetFileName(dialog.Work.SubtitlesPath));
            Assert.Equal("talk (voice).uk.mp4", Path.GetFileName(dialog.Work.OutputPath));
            Assert.True(dialog.ExportSubtitlesButton.Enabled && dialog.SaveAudioButton.Enabled && dialog.OpenProjectButton.Enabled == File.Exists(dialog.Work.ProjectPath));
        }, seconds: 180);

        // The same video, voiced in English: nothing of Ukrainian is taken for it, and the Ukrainian files are still there afterwards
        Ui.Run(() => Create(video, second, settings: new VoiceOverSettings { Engine = "tone", FilmCraftPath = FakeProgram(), Original = OriginalSound.Mute, TargetLanguage = "en" }), async form =>
        {
            var dialog = (VoiceOverDialog)form;
            await Opened(dialog);

            Assert.Equal($"voice.en.{label}.wav", Path.GetFileName(dialog.Work!.VoicePath));
            Assert.False(dialog.MakeVideoButton.Enabled, "there is no English voice yet");
            Assert.False(dialog.ExportSubtitlesButton.Enabled);
            Assert.False(dialog.SaveAudioButton.Enabled);

            Assert.True(await dialog.VoiceAsync(), dialog.StatusText);
            Assert.True(await dialog.MakeVideoAsync(), dialog.StatusText);
            Assert.True(dialog.MakeVideoButton.Enabled && dialog.ExportSubtitlesButton.Enabled && dialog.SaveAudioButton.Enabled);
        }, seconds: 180);

        var names = Directory.EnumerateFiles(folder).Select(Path.GetFileName).Order().ToList();
        foreach (var expected in new[] { $"voice.uk.{label}.wav", $"voice.en.{label}.wav", "subtitles.uk.srt", "subtitles.en.srt", "talk (voice).uk.mp4", "talk (voice).en.mp4", "talk (voice).uk.srt", "talk (voice).en.srt", "original-audio.wav" })
            Assert.Contains(expected, names);
        Assert.DoesNotContain(names, n => n is "voice.wav" or "subtitles.srt" or "audio.wav");
        Assert.True(Directory.Exists(Path.Combine(folder, "phrases", "uk")) && Directory.Exists(Path.Combine(folder, "phrases", "en")));
    }

    [Fact]
    public void TheReplicas_TheVoiceTrackAndTheProject_AreNamedAfterTheVoice_AndAnotherVoiceMakesAnotherOfEach()
    {
        var video = Video();
        if (video is null)
            return;

        var (environment, _) = Env();
        using var _ = TestFfmpeg.Use();
        Ui.Run(() => Create(video, environment, settings: new VoiceOverSettings { Engine = "tone", FilmCraftPath = FakeProgram(), TargetLanguage = "uk" }), async form =>
        {
            var dialog = await HeardDialog((VoiceOverDialog)form);

            // The first speaker is given the voice "Low" (a man's), the second "High" (a woman's)
            Assert.Equal("Low-male+High-female", dialog.Work!.VoiceLabel);
            Assert.True(await dialog.VoiceAsync(), dialog.StatusText);
            var work = dialog.Work;
            Assert.Equal("voice.uk.Low-male+High-female.wav", Path.GetFileName(work.VoicePath));
            Assert.Matches(@"^0001-Low-male-[0-9a-f]{10}\.wav$", Path.GetFileName(Directory.GetFiles(work.PhrasesFolder, "0001-*.wav").Single()));
            Assert.Matches(@"^0002-High-female-[0-9a-f]{10}\.wav$", Path.GetFileName(Directory.GetFiles(work.PhrasesFolder, "0002-*.wav").Single()));
            Assert.True(await dialog.SaveProjectAsync(), dialog.StatusText);
            Assert.Equal("talk (voice).uk.Low-male+High-female.fcproj", Path.GetFileName(work.ProjectPath));
            Assert.True(File.Exists(work.ProjectPath));
            var firstTrack = work.VoicePath;
            var firstProject = work.ProjectPath;

            // Both speakers get "High": it is another voice, which has no track and no project yet (the buttons say so), and what the first said is not lost
            foreach (var number in new[] { 0, 1 })
                Ui.Controls<ComboBox>(dialog.SpeakersPanel).First(c => c.Name == $"SpeakerVoice{number}").SelectedIndex = 2;
            Assert.Equal("High-female", dialog.Work!.VoiceLabel);
            Assert.False(dialog.MakeVideoButton.Enabled, "no voice track for this voice yet");
            Assert.False(dialog.OpenProjectButton.Enabled, "no project for this voice yet");
            Assert.True(await dialog.VoiceAsync(), dialog.StatusText);
            Assert.True(await dialog.SaveProjectAsync(), dialog.StatusText);

            Assert.Equal("voice.uk.High-female.wav", Path.GetFileName(work.VoicePath));
            Assert.Equal("talk (voice).uk.High-female.fcproj", Path.GetFileName(work.ProjectPath));
            Assert.True(File.Exists(firstTrack) && File.Exists(firstProject)); // the first voice's are as they were
            Assert.True(dialog.MakeVideoButton.Enabled && dialog.OpenProjectButton.Enabled);
            var names = Directory.GetFiles(work.PhrasesFolder).Select(Path.GetFileName).ToList();
            Assert.Contains(names, n => n!.StartsWith("0001-Low-male-")); // what the first voice said is kept for going back to it
            Assert.Contains(names, n => n!.StartsWith("0001-High-female-"));

            // Back to the first voice: its track and its project are the ones that the buttons use again, and nothing has to be said again
            Ui.Controls<ComboBox>(dialog.SpeakersPanel).First(c => c.Name == "SpeakerVoice0").SelectedIndex = 1;
            Assert.Equal("Low-male+High-female", dialog.Work.VoiceLabel);
            Assert.Equal(firstTrack, dialog.Work.VoicePath);
            Assert.True(dialog.MakeVideoButton.Enabled && dialog.OpenProjectButton.Enabled);
        }, seconds: 180);
    }

    [Fact]
    public void GenerateVoice_WorksWhenAPlayerHasTheVoiceTrackOpen_TheNewTrackHasAnotherName()
    {
        var video = Video();
        if (video is null)
            return;

        var (environment, _) = Env();
        using var _ = TestFfmpeg.Use();
        Ui.Run(() => Create(video, environment, settings: new VoiceOverSettings { Engine = "tone", FilmCraftPath = FakeProgram() }), async form =>
        {
            var dialog = await HeardDialog((VoiceOverDialog)form);
            Assert.True(await dialog.VoiceAsync());
            Assert.Equal(string.Format(VoiceOverStrings.StatusVoicedFormat, 2), dialog.StatusText);
            var track = dialog.Work!.CanonicalVoicePath;
            Assert.True(File.Exists(track));

            // A player that was used to hear the track keeps it open; the voice is changed and the replicas are prepared again
            using (new FileStream(track, FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                Assert.True(await dialog.VoiceAsync(), dialog.StatusText);

                var other = $"voice.{VoiceOverWork.LanguageTag(dialog.SubtitleLanguage())}.{dialog.Work.VoiceLabel} (2).wav";
                Assert.Equal(string.Format(VoiceOverStrings.StatusVoicedOtherNameFormat, 2, other), dialog.StatusText);
                Assert.Equal(other, Path.GetFileName(dialog.Work.VoicePath));
                Assert.True(dialog.MakeVideoButton.Enabled); // the video is made from the new track
                Assert.True(await dialog.MakeVideoAsync(), dialog.StatusText);
            }

            // Once it is let go, the usual name is used again
            Assert.True(await dialog.VoiceAsync());
            Assert.Equal(string.Format(VoiceOverStrings.StatusVoicedFormat, 2), dialog.StatusText);
            Assert.Equal(track, dialog.Work.VoicePath);
            Assert.False(File.Exists(Path.Combine(dialog.Work.Folder, $"voice.{VoiceOverWork.LanguageTag(dialog.SubtitleLanguage())}.{dialog.Work.VoiceLabel} (2).wav")));
        }, seconds: 180);
    }

    // ── The sound recorded for the video by itself ──────────────────────────────

    private string Recording(string name = "mic.wav", double seconds = 4)
    {
        var path = _folder.File(name);
        WavFile.Write(path, [.. Enumerable.Range(0, (int)(44100 * seconds)).Select(i => 0.3f * (float)Math.Sin(i / 25.0))], 44100);
        return path;
    }

    [Fact]
    public void TheAudioRow_IsUnderTheVideo_AndTakesASoundRecordedForTheVideoByItself_ThatIsKeptWithTheWork()
    {
        var video = Video();
        if (video is null)
            return;

        var recording = Recording();
        var (environment, _) = Env();
        var asked = new List<(string Title, string Filter, string Folder)>();
        using var _ = TestFfmpeg.Use();
        Ui.Run(() => Create(video, environment), async form =>
        {
            var dialog = (VoiceOverDialog)form;
            await Opened(dialog);

            // Between the video and the work folder; empty it says the sound of the video is used
            Assert.True(dialog.VideoBox.Top < dialog.AudioBox.Top && dialog.AudioBox.Top < dialog.FolderBox.Top);
            Assert.Equal("", dialog.AudioBox.Text);
            Assert.Equal(VoiceOverStrings.AudioOfTheVideo, dialog.AudioBox.PlaceholderText);
            Assert.True(dialog.AudioBox.ReadOnly);
            Assert.True(dialog.AudioBrowseButton.Enabled);
            Assert.False(dialog.AudioClearButton.Enabled); // nothing to clear

            dialog.AskAudioPath = (title, filter, folder) =>
            {
                asked.Add((title, filter, folder));
                return recording;
            };
            dialog.BrowseAudio();

            Assert.Equal(recording, dialog.AudioBox.Text);
            Assert.Equal(recording, dialog.Work!.AlternativeAudio);
            Assert.True(dialog.AudioClearButton.Enabled);
            Assert.Equal(string.Format(VoiceOverStrings.StatusAudioPickedFormat, recording), dialog.StatusText);
            Assert.True(File.Exists(dialog.Work.AlternativeAudioFile)); // kept in the folder of the work

            // Nothing picked: nothing changes
            dialog.AskAudioPath = (_, _, _) => null;
            dialog.BrowseAudio();
            Assert.Equal(recording, dialog.AudioBox.Text);
        }, seconds: 90);

        var offer = Assert.Single(asked);
        Assert.Equal(VoiceOverStrings.PickAudioTitle, offer.Title);
        Assert.Contains("*.wav", offer.Filter);
        Assert.Contains("*.mp3", offer.Filter);
        Assert.Equal(Path.GetDirectoryName(video), offer.Folder);

        // The next time the window is opened for this video it is still the sound, until it is cleared
        Ui.Run(() => Create(video, environment), async form =>
        {
            var dialog = (VoiceOverDialog)form;
            await Opened(dialog);
            Assert.Equal(recording, dialog.AudioBox.Text);

            dialog.ClearAudio();

            Assert.Equal("", dialog.AudioBox.Text);
            Assert.Null(dialog.Work!.AlternativeAudio);
            Assert.False(dialog.AudioClearButton.Enabled);
            Assert.Equal(VoiceOverStrings.StatusAudioCleared, dialog.StatusText);
        }, seconds: 90);
    }

    [Fact]
    public void HearIt_ListensToTheSoundRecordedByItself_InsteadOfTheSoundOfTheVideo()
    {
        var video = Video();
        if (video is null)
            return;

        var recording = Recording(seconds: 4);
        var (environment, doubles) = Env();
        using var _ = TestFfmpeg.Use();
        Ui.Run(() => Create(video, environment), async form =>
        {
            var dialog = (VoiceOverDialog)form;
            await Opened(dialog);
            await Heard(dialog);
            Assert.Equal(2.0, WavFile.Read(dialog.Work!.AudioPath).Seconds, 1); // the sound of the video (it is 2 seconds)

            dialog.AskAudioPath = (_, _, _) => recording;
            dialog.BrowseAudio();
            await Heard(dialog);

            Assert.Equal(4.0, WavFile.Read(dialog.Work.AudioPath).Seconds, 1); // the words were heard in the recording

            // A recording that is gone is said, not replaced by the sound of the video behind the person's back
            File.Delete(recording);
            Assert.False(await dialog.ListenAsync());
            Assert.Contains("mic.wav", dialog.StatusText);
        }, seconds: 120);
    }

    [Fact]
    public void TheFinishedVideo_HasTheRecordedSoundInPlaceOfTheSoundOfTheVideo_WhenItIsKeptOrLowered_AndNotWhenItIsTakenAway()
    {
        var video = Video();
        if (video is null)
            return;

        var recording = Recording();
        var (environment, doubles) = Env();
        using var _ = TestFfmpeg.Use();
        Ui.Run(() => Create(video, environment, settings: new VoiceOverSettings { Engine = "tone", FilmCraftPath = FakeProgram(), Original = OriginalSound.Mute }), async form =>
        {
            var dialog = await HeardDialog((VoiceOverDialog)form);
            dialog.AskAudioPath = (_, _, _) => recording;
            dialog.BrowseAudio();
            Assert.True(await dialog.VoiceAsync());

            // Taken away (the usual): only the voice and the video are given to FilmCraft
            Assert.True(await dialog.MakeVideoAsync(), dialog.StatusText);
            Assert.Equal([2], doubles.Film.Imported);

            // Lowered: the recording is given too, on a track of its own, and the sound of the video is muted
            dialog.OriginalCombo.SelectedIndex = 1;
            doubles.Film.Commands.Clear();
            Assert.True(await dialog.MakeVideoAsync(), dialog.StatusText);
            Assert.Equal([2, 3], doubles.Film.Imported);
            Assert.Equal(["file.newSequenceFromClip", "timeline.place", "timeline.place", "timeline.setTrack", "timeline.setTrack", "captions.import", "file.exportMedia"], doubles.Film.Commands);
        }, seconds: 180);
    }

    // ── The original sound as a second audio track of the finished video ─────────

    [Fact]
    public void TheOriginalTrackCheck_IsInTheVideoGroup_OffByDefault_AndKeptBetweenTwoUses()
    {
        var (environment, _) = Env();
        Ui.Run(() => Create(null, environment, settings: new VoiceOverSettings()), async form =>
        {
            var dialog = (VoiceOverDialog)form;

            Assert.False(dialog.OriginalTrackCheck.Checked);
            Assert.Equal(VoiceOverStrings.CheckOriginalTrack, dialog.OriginalTrackCheck.Text);
            Assert.Same(dialog.BurnCheck.Parent!.Parent, dialog.OriginalTrackCheck.Parent!.Parent); // with the other things about the finished video
            Assert.True(dialog.OriginalTrackCheck.Enabled);
            Assert.True(dialog.BurnCheck.Parent!.Top < dialog.OriginalTrackCheck.Parent!.Top && dialog.OriginalTrackCheck.Parent!.Top < dialog.ExportSubtitlesButton.Parent!.Top);

            dialog.OriginalTrackCheck.Checked = true;
            dialog.CloseButton.PerformClick();
            await Task.CompletedTask;
        });

        Assert.True(VoiceOverSettings.Load(SettingsFile).KeepOriginalTrack);

        Ui.Run(() => Create(null, environment, settings: VoiceOverSettings.Load(SettingsFile)), async form =>
        {
            Assert.True(((VoiceOverDialog)form).OriginalTrackCheck.Checked);
            await Task.CompletedTask;
        });
    }

    [Fact]
    public void MakeVideo_WithTheOriginalTrack_PutsTheOriginalSoundAfterTheVoice_AndWithoutItTheVideoHasOneTrack()
    {
        var video = Video();
        if (video is null)
            return;

        var finished = TestFfmpeg.MakeMp4(_folder.Path, "finished.mp4", "2020-01-01T00:00:00Z", seconds: 2, sound: true); // what FilmCraft would write
        var (environment, doubles) = Env();
        doubles.Film.FinishedVideo = finished;
        using var _ = TestFfmpeg.Use();
        Ui.Run(() => Create(video, environment, settings: new VoiceOverSettings { Engine = "tone", FilmCraftPath = FakeProgram(), Original = OriginalSound.Mute }), async form =>
        {
            var dialog = await HeardDialog((VoiceOverDialog)form);
            Assert.True(await dialog.VoiceAsync());

            // As it is by default: the voice is all there is
            Assert.True(await dialog.MakeVideoAsync(), dialog.StatusText);
            Assert.Single(Regex.Matches(TestFfmpeg.Describe(dialog.Work!.OutputPath), "Audio:"));

            dialog.OriginalTrackCheck.Checked = true;
            Assert.True(await dialog.MakeVideoAsync(), dialog.StatusText);

            var streams = TestFfmpeg.Describe(dialog.Work.OutputPath);
            Assert.Equal(2, Regex.Matches(streams, "Audio:").Count);
            Assert.Matches(@"Stream #0:2\[0x\w+\]\((?<tag>\w+)\): Audio", streams); // the second track has a language
            Assert.Contains("(" + SecondAudioTrack.ThreeLetterCode(dialog.SubtitleLanguage()) + ")", streams);
            Assert.Contains("Original", streams); // the name of the second track
            Assert.Equal(string.Format(VoiceOverStrings.StatusDoneFormat, dialog.Work.OutputPath), dialog.StatusText);
            Assert.False(File.Exists(dialog.Work.OutputPath + ".tracks.part.mp4"));
        }, seconds: 240);
    }

    // ── The audio for YouTube ───────────────────────────────────────────────────

    [Fact]
    public void SaveAudio_SavesTheSoundOfTheFinishedVideo_UnderTheNameOfTheVideoAndTheLanguage_AndNeedsTheVideoFirst()
    {
        var video = Video();
        if (video is null)
            return;

        var finished = TestFfmpeg.MakeMp4(_folder.Path, "finished.mp4", "2020-01-01T00:00:00Z", seconds: 2, sound: true); // what FilmCraft would write
        var (environment, doubles) = Env();
        doubles.Film.FinishedVideo = finished;
        var asked = new List<(string Title, string Filter, string Folder, string Name)>();
        var saved = _folder.File("for youtube.wav");
        using var _ = TestFfmpeg.Use();
        Ui.Run(() => Create(video, environment, settings: new VoiceOverSettings { Engine = "tone", FilmCraftPath = FakeProgram(), Original = OriginalSound.Mute }, audio: AudioFileFormat.Mp3), async form =>
        {
            var dialog = await HeardDialog((VoiceOverDialog)form);
            dialog.AskAudioSavePath = (title, filter, folder, name) =>
            {
                asked.Add((title, filter, folder, name));
                return saved;
            };

            // Next to the button that makes the video; there is no video to take the sound from yet
            Assert.Same(dialog.MakeVideoButton.Parent, dialog.SaveAudioButton.Parent);
            Assert.True(dialog.SaveAudioButton.Left > dialog.MakeVideoButton.Right);
            Assert.False(dialog.SaveAudioButton.Enabled);
            Assert.False(await dialog.SaveAudioAsync());
            Assert.Equal(VoiceOverStrings.StatusNoVideoYet, dialog.StatusText);
            Assert.Empty(asked);

            Assert.True(await dialog.VoiceAsync());
            Assert.True(await dialog.MakeVideoAsync(), dialog.StatusText);
            Assert.True(dialog.SaveAudioButton.Enabled);

            Assert.True(await dialog.SaveAudioAsync(), dialog.StatusText);

            Assert.InRange(WavFile.Read(saved).Seconds, 1.8, 2.3); // the sound of the video, as long as it
            Assert.Equal(string.Format(VoiceOverStrings.StatusAudioSavedFormat, saved), dialog.StatusText);

            // Nothing picked: nothing is saved, nothing is said
            File.Delete(saved);
            dialog.AskAudioSavePath = (_, _, _, _) => null;
            Assert.False(await dialog.SaveAudioAsync());
            Assert.False(File.Exists(saved));

            // An ending that can not be made is said
            dialog.AskAudioSavePath = (_, _, _, _) => _folder.File("x.ogg");
            Assert.False(await dialog.SaveAudioAsync());
            Assert.Contains(".wav", dialog.StatusText);
        }, seconds: 240);

        var offer = Assert.Single(asked);
        Assert.Equal(VoiceOverStrings.SaveAudioTitle, offer.Title);
        Assert.Contains("*.wav", offer.Filter);
        Assert.Contains("*.mp3", offer.Filter);
        Assert.Contains("*.flac", offer.Filter);
        Assert.Equal(Path.GetDirectoryName(video), offer.Folder);
        Assert.Equal("talk.uk.mp3", offer.Name); // the name of the video and the language of the voice, and the kind of file that is the usual
        Assert.StartsWith("MP3", offer.Filter); // which is offered first
    }

    // ── What the results are made as: H.265 or H.264, MP3 or WAV ─────────────────────

    [Fact]
    public void TheVideoCodecAndTheAudioFile_AreChosenInTheVideoGroup_StartAsH265AndMp3_AndAreKeptBetweenTwoUses()
    {
        var (environment, _) = Env();
        Assert.False(File.Exists(SettingsFile)); // a first use: nothing was chosen yet

        // Nothing kept: the usual ones, in the group of the finished video, between its sound and the subtitles
        Ui.Run(() => new VoiceOverDialog(null, false, SettingsFile, environment) { AskVideoPath = (_, _, _) => null }, async form =>
        {
            var dialog = (VoiceOverDialog)form;

            Assert.Equal("H.265", dialog.VideoCodecCombo.SelectedItem!.ToString());
            Assert.Equal("MP3", dialog.AudioFormatCombo.SelectedItem!.ToString());
            Assert.Equal(["H.265", "H.264"], dialog.VideoCodecCombo.Items.Cast<object>().Select(item => item.ToString()));
            Assert.Equal(["MP3", "WAV"], dialog.AudioFormatCombo.Items.Cast<object>().Select(item => item.ToString()));
            Assert.True(dialog.VideoCodecCombo.Enabled && dialog.AudioFormatCombo.Enabled);

            var group = dialog.BurnCheck.Parent!.Parent;
            var formats = dialog.VideoCodecCombo.Parent!.Parent!;
            Assert.Same(group, formats.Parent);
            Assert.Same(formats, dialog.AudioFormatCombo.Parent!.Parent); // side by side
            Assert.True(dialog.OriginalCombo.Parent!.Parent!.Top < formats.Top && formats.Top < dialog.BurnCheck.Parent!.Top);
            Assert.Equal(VoiceOverStrings.LabelVideoCodec, ((Label)dialog.VideoCodecCombo.Parent!.Controls[0]).Text); // the words are beside the box
            Assert.Equal(VoiceOverStrings.LabelAudioFormat, ((Label)dialog.AudioFormatCombo.Parent!.Controls[0]).Text);
            Assert.True(dialog.VideoCodecCombo.Parent!.Controls[0].Right <= dialog.VideoCodecCombo.Left && dialog.AudioFormatCombo.Parent!.Controls[0].Right <= dialog.AudioFormatCombo.Left);

            dialog.VideoCodecCombo.SelectedIndex = 1;
            dialog.AudioFormatCombo.SelectedIndex = 1;
            dialog.CloseButton.PerformClick();
            await Task.CompletedTask;
        });

        var kept = VoiceOverSettings.Load(SettingsFile);
        Assert.Equal((FinalVideoCodec.H264, AudioFileFormat.Wav), (kept.VideoCodec, kept.AudioFormat));
        kept.VideoCrf = 18; // a quality that was written in the file by hand
        kept.Save(SettingsFile);

        // The next use shows them as they were left, and a quality that is not in the window is not lost by closing it
        Ui.Run(() => new VoiceOverDialog(null, false, SettingsFile, environment) { AskVideoPath = (_, _, _) => null }, async form =>
        {
            var dialog = (VoiceOverDialog)form;
            Assert.Equal("H.264", dialog.VideoCodecCombo.SelectedItem!.ToString());
            Assert.Equal("WAV", dialog.AudioFormatCombo.SelectedItem!.ToString());

            dialog.VideoCodecCombo.SelectedIndex = 0;
            dialog.CloseButton.PerformClick();
            await Task.CompletedTask;
        });

        var again = VoiceOverSettings.Load(SettingsFile);
        Assert.Equal((FinalVideoCodec.H265, AudioFileFormat.Wav, 18), (again.VideoCodec, again.AudioFormat, again.VideoCrf));
    }

    [Fact]
    public void MakeVideo_WithH265_MakesTheVideoH265_AndWithH264_LeavesItAsFilmCraftWroteIt()
    {
        var video = Video();
        if (video is null)
            return;

        var finished = TestFfmpeg.MakeMp4(_folder.Path, "finished.mp4", "2020-01-01T00:00:00Z", seconds: 2, sound: true); // what FilmCraft would write: H.264
        Assert.Contains("Video: h264", TestFfmpeg.Describe(finished));
        var (environment, doubles) = Env();
        doubles.Film.FinishedVideo = finished;
        using var _ = TestFfmpeg.Use();
        Ui.Run(() => Create(video, environment, settings: new VoiceOverSettings { Engine = "tone", FilmCraftPath = FakeProgram(), Original = OriginalSound.Mute }, codec: FinalVideoCodec.H265), async form =>
        {
            var dialog = await HeardDialog((VoiceOverDialog)form);
            Assert.True(await dialog.VoiceAsync());
            Assert.Equal("H.265", dialog.VideoCodecCombo.SelectedItem!.ToString());

            Assert.True(await dialog.MakeVideoAsync(), dialog.StatusText);

            var streams = TestFfmpeg.Describe(dialog.Work!.OutputPath);
            Assert.Contains("Video: hevc", streams); // the picture was made H.265 ...
            Assert.Single(Regex.Matches(streams, "Audio:")); // ... and the sound is there
            Assert.Equal(string.Format(VoiceOverStrings.StatusDoneFormat, dialog.Work.OutputPath), dialog.StatusText);
            Assert.False(File.Exists(dialog.Work.OutputPath + ".h265.part.mp4"));

            // Chosen again in the window, for the next video
            dialog.VideoCodecCombo.SelectedIndex = 1;
            Assert.True(await dialog.MakeVideoAsync(), dialog.StatusText);
            Assert.Contains("Video: h264", TestFfmpeg.Describe(dialog.Work.OutputPath));
        }, seconds: 240);
    }

    [Fact]
    public void MakeVideo_WhenFfmpegCannotMakeItH265_SaysSo_AndTheVideoFilmCraftWroteStays()
    {
        var video = Video();
        if (video is null)
            return;

        var (environment, _) = Env(); // FilmCraft writes a pretend video: not one that ffmpeg can read
        using var _ = TestFfmpeg.Use();
        Ui.Run(() => Create(video, environment, settings: new VoiceOverSettings { Engine = "tone", FilmCraftPath = FakeProgram(), Original = OriginalSound.Mute }, codec: FinalVideoCodec.H265), async form =>
        {
            var dialog = await HeardDialog((VoiceOverDialog)form);
            Assert.True(await dialog.VoiceAsync());

            Assert.False(await dialog.MakeVideoAsync());

            Assert.Contains("H.265", dialog.StatusText);
            Assert.Equal("a pretend video", File.ReadAllText(dialog.Work!.OutputPath)); // what FilmCraft wrote is still there
            Assert.True(dialog.MakeVideoButton.Enabled); // and the window is ready for another go
        }, seconds: 180);
    }

    [Fact]
    public void SaveAudio_OffersTheKindOfFileTheSettingSays_FirstAndUnderItsName_AndTheOneThatIsPickedIsMade()
    {
        var video = Video();
        if (video is null)
            return;

        var finished = TestFfmpeg.MakeMp4(_folder.Path, "finished.mp4", "2020-01-01T00:00:00Z", seconds: 2, sound: true);
        var (environment, doubles) = Env();
        doubles.Film.FinishedVideo = finished;
        var asked = new List<(string Filter, string Name)>();
        var saved = _folder.File("picked.mp3"); // MP3 is picked in the window of saving though the setting is WAV: what is picked is made
        using var _ = TestFfmpeg.Use();
        Ui.Run(() => Create(video, environment, settings: new VoiceOverSettings { Engine = "tone", FilmCraftPath = FakeProgram(), Original = OriginalSound.Mute, AudioFormat = AudioFileFormat.Wav }), async form =>
        {
            var dialog = await HeardDialog((VoiceOverDialog)form);
            dialog.AskAudioSavePath = (_, filter, _, name) =>
            {
                asked.Add((filter, name));
                return saved;
            };
            Assert.True(await dialog.VoiceAsync());
            Assert.True(await dialog.MakeVideoAsync(), dialog.StatusText);

            Assert.Equal("WAV", dialog.AudioFormatCombo.SelectedItem!.ToString());
            Assert.True(await dialog.SaveAudioAsync(), dialog.StatusText);
            Assert.Contains("Audio: mp3", TestFfmpeg.Describe(saved));

            dialog.AudioFormatCombo.SelectedIndex = 0; // MP3: chosen in the window, no need to close it
            Assert.True(await dialog.SaveAudioAsync(), dialog.StatusText);
        }, seconds: 240);

        Assert.Equal(2, asked.Count);
        Assert.Equal("talk.uk.wav", asked[0].Name);
        Assert.StartsWith("WAV", asked[0].Filter);
        Assert.Contains("*.mp3", asked[0].Filter);
        Assert.Equal("talk.uk.mp3", asked[1].Name);
        Assert.StartsWith("MP3", asked[1].Filter);
        Assert.Contains("*.wav", asked[1].Filter);
    }

    // ── The replicas and the voice track kept as MP3 ────────────────────────────

    [Fact]
    public void WithMp3_TheVoiceKeepsTheReplicasAndTheTrackAsMp3_TheVideoIsMadeWithTheTrack_AndTheLineIsPlayedFromItsMp3()
    {
        var video = Video();
        if (video is null)
            return;

        var (environment, doubles) = Env();
        var label = string.Empty;
        using var _ = TestFfmpeg.Use();
        Ui.Run(() => Create(video, environment, settings: new VoiceOverSettings { Engine = "tone", FilmCraftPath = FakeProgram(), Original = OriginalSound.Mute }, audio: AudioFileFormat.Mp3), async form =>
        {
            var dialog = await HeardDialog((VoiceOverDialog)form);
            Assert.True(await dialog.VoiceAsync(), dialog.StatusText);

            var work = dialog.Work!;
            label = work.VoiceLabel;
            Assert.Equal(2, Directory.GetFiles(work.PhrasesFolder, "*.mp3").Length); // a replica for each line, as MP3
            Assert.Equal(2, Directory.GetFiles(work.PhrasesFolder).Length); // and no WAV, no half made file
            Assert.Equal($"voice.uk.{label}.mp3", Path.GetFileName(work.VoicePath));
            Assert.Equal(work.CanonicalVoicePath, work.VoicePath);
            Assert.Equal(string.Format(VoiceOverStrings.StatusVoicedFormat, 2), dialog.StatusText); // the track has the name that is the usual one: nothing is said about another name
            Assert.True(dialog.MakeVideoButton.Enabled);

            Assert.True(await dialog.MakeVideoAsync(), dialog.StatusText);
            Assert.Contains(work.VoicePath, doubles.Film.ImportedFiles); // FilmCraft was given the MP3 track

            // The line is played from its MP3: decoded, with the rate and the length of what the voice said
            var played = new List<Pcm>();
            dialog.PlayOverride = played.Add;
            var line = dialog.Script!.Lines[0];
            dialog.PlayLine(0);
            var voice = Assert.Single(played);
            Assert.Equal(24000, voice.SampleRate);
            Assert.InRange(voice.Seconds, 0.04 * line.ToSay.Trim().Length - 0.06, 0.04 * line.ToSay.Trim().Length + 0.06);
            Assert.Equal(string.Format(VoiceOverStrings.StatusPlayingVoiceFormat, 1), dialog.StatusText);
        }, seconds: 240);

        // The next use finds the MP3 track and can make the video with it, with no voice said again
        var (second, again) = Env();
        Ui.Run(() => Create(video, second, settings: new VoiceOverSettings { Engine = "tone", FilmCraftPath = FakeProgram(), Original = OriginalSound.Mute }, audio: AudioFileFormat.Mp3), async form =>
        {
            var dialog = (VoiceOverDialog)form;
            await Opened(dialog);

            Assert.Equal($"voice.uk.{label}.mp3", Path.GetFileName(dialog.Work!.VoicePath));
            Assert.True(dialog.MakeVideoButton.Enabled);
            Assert.Empty(again.Voices.Said);
        }, seconds: 180);
    }

    [Fact]
    public void ChangingTheAudioFileToWav_KeepsWhatTheVoiceSaid_AndMakesTheTrackWav_AndBackAgain()
    {
        var video = Video();
        if (video is null)
            return;

        var (environment, doubles) = Env();
        using var _ = TestFfmpeg.Use();
        Ui.Run(() => Create(video, environment, settings: new VoiceOverSettings { Engine = "tone", FilmCraftPath = FakeProgram(), Original = OriginalSound.Mute }, audio: AudioFileFormat.Mp3), async form =>
        {
            var dialog = await HeardDialog((VoiceOverDialog)form);
            Assert.True(await dialog.VoiceAsync(), dialog.StatusText);
            var work = dialog.Work!;
            Assert.EndsWith(".mp3", work.VoicePath);
            Assert.Equal(2, doubles.Voices.Said.Count);
            var replicas = Directory.GetFiles(work.PhrasesFolder).Order().ToList();

            // Chosen in the window: the replicas that are there are right as they are (nothing is said again), the track is made again as WAV, and the MP3 track is gone
            dialog.AudioFormatCombo.SelectedIndex = 1;
            Assert.True(await dialog.VoiceAsync(), dialog.StatusText);
            Assert.Equal(2, doubles.Voices.Said.Count);
            Assert.Equal(replicas, Directory.GetFiles(work.PhrasesFolder).Order().ToList());
            Assert.EndsWith(".wav", work.VoicePath);
            Assert.Single(Directory.GetFiles(work.Folder, "voice.*"));
            Assert.Equal(string.Format(VoiceOverStrings.StatusVoicedFormat, 2), dialog.StatusText);

            // A line that is corrected is said again, and kept as the setting says now (WAV)
            dialog.Script!.Lines[1].Text = "Інший текст.";
            Assert.True(await dialog.VoiceAsync(), dialog.StatusText);
            Assert.Equal(3, doubles.Voices.Said.Count);
            Assert.Single(Directory.GetFiles(work.PhrasesFolder, "*.wav"));
            Assert.Single(Directory.GetFiles(work.PhrasesFolder, "*.mp3"));

            // And back to MP3
            dialog.AudioFormatCombo.SelectedIndex = 0;
            Assert.True(await dialog.VoiceAsync(), dialog.StatusText);
            Assert.EndsWith(".mp3", work.VoicePath);
            Assert.Equal(3, doubles.Voices.Said.Count);
        }, seconds: 300);
    }

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern bool PrintWindow(IntPtr hwnd, IntPtr hdc, uint flags);

    // How many lines of words are drawn in the text area of a box (as the window paints them): the rows that have something other than the background in them, counted by the groups they come in
    private static int LinesOfInk(Form window, Control box)
    {
        using var bitmap = new Bitmap(window.Width, window.Height);
        using (var graphics = Graphics.FromImage(bitmap))
        {
            var context = graphics.GetHdc();
            PrintWindow(window.Handle, context, 2);
            graphics.ReleaseHdc(context);
        }

        var corner = box.PointToScreen(Point.Empty);
        var left = corner.X - window.Left;
        var top = corner.Y - window.Top;
        var lines = 0;
        var inside = false;
        for (var y = 3; y < box.ClientSize.Height - 3; y++)
        {
            var ink = false;
            for (var x = 3; x < box.ClientSize.Width - 25 && !ink; x++) // not the scroll bar at the right
            {
                var pixel = bitmap.GetPixel(left + x, top + y);
                ink = Math.Abs(pixel.R - box.BackColor.R) + Math.Abs(pixel.G - box.BackColor.G) + Math.Abs(pixel.B - box.BackColor.B) > 90;
            }

            if (ink && !inside)
                lines++;
            inside = ink;
        }

        return lines;
    }

    [Fact]
    public void TheHintOfTheAiNotesBox_IsWrappedAtTheWords_InsteadOfBeingCutOffOnOneLine_AndGoesWhenSomethingIsTyped()
    {
        var video = Video();
        if (video is null)
            return;

        var (environment, _) = Env();
        using var _ = TestFfmpeg.Use();
        Ui.Run(() => Roomy(Create(video, environment)), async form =>
        {
            var dialog = await HeardDialog((VoiceOverDialog)form);
            var box = dialog.AiNotesBox;
            Assert.Equal(VoiceOverStrings.PlaceholderAiNotes, box.Hint);
            Assert.Equal("", box.PlaceholderText); // the placeholder of a text box is one line cut with "...": it is not used
            Assert.True(VoiceOverStrings.PlaceholderAiNotes.Length > 100); // a sentence that says what to write, not a few words

            // As narrow as the column of the script can be made: the hint goes on to the next lines instead of ending in "..."
            box.Dock = DockStyle.None;
            box.Width = 330;
            dialog.Refresh();
            Application.DoEvents();
            Assert.InRange(LinesOfInk(dialog, box), 2, 3); // all of it is there: it fits the three lines of the box

            // Typed words take its place (and are one line: nothing of the hint is left under them)
            box.Text = "More context";
            dialog.Refresh();
            Application.DoEvents();
            Assert.Equal(1, LinesOfInk(dialog, box));

            // Cleared: it is back
            box.Text = "";
            dialog.Refresh();
            Application.DoEvents();
            Assert.InRange(LinesOfInk(dialog, box), 2, 3);
        }, seconds: 180);
    }

    // ── Hearing the words with the key of OpenAI or of Gemini ───────────────────

    // What OpenAI's transcription answers for the talk of the stand-in model (the same words, with the time of each, and their punctuation only in the text)
    private const string OpenAiHeard = """{"task":"transcribe","language":"ukrainian","duration":2.0,"text":"Привіт, це Лена. Добрий день.","words":[{"word":"Привіт","start":0.1,"end":0.4},{"word":"це","start":0.45,"end":0.6},{"word":"Лена","start":0.65,"end":1.0},{"word":"Добрий","start":1.2,"end":1.5},{"word":"день","start":1.55,"end":1.9}]}""";

    // What Gemini's transcription answers for the same talk: the words with the time of each as notes of the text, and the language it heard
    private const string GeminiHeard = """{"id":"v1_x","status":"completed","steps":[{"id":"step_001","type":"model_output","content":[{"type":"text","text":"Привіт, це Лена. Добрий день.","language_code":"uk-UA","annotations":[{"type":"word_info","text":"Привіт","start_offset":"0.100s","end_offset":"0.400s"},{"type":"word_info","text":"це","start_offset":"0.450s","end_offset":"0.600s"},{"type":"word_info","text":"Лена","start_offset":"0.650s","end_offset":"1.000s"},{"type":"word_info","text":"Добрий","start_offset":"1.200s","end_offset":"1.500s"},{"type":"word_info","text":"день","start_offset":"1.550s","end_offset":"1.900s"}]}]}]}""";

    [Fact]
    public void TheHearWithChoice_IsOnTheHeadingOfStepOne_StartsOnThisComputer_AndIsKeptBetweenTwoUses()
    {
        var (environment, _) = Env();
        Assert.False(File.Exists(SettingsFile));

        Ui.Run(() => new VoiceOverDialog(null, false, SettingsFile, environment) { AskVideoPath = (_, _, _) => null }, async form =>
        {
            var dialog = (VoiceOverDialog)form;

            Assert.Equal(["This computer", "OpenAI (needs a key)", "Gemini (needs a key)"], dialog.HearWithCombo.Items.Cast<object>().Select(item => item.ToString()));
            Assert.Equal("This computer", dialog.HearWithCombo.SelectedItem!.ToString()); // nothing leaves the computer unless the person says so
            Assert.True(dialog.HearWithCombo.Enabled);

            // On the row of the heading "1. Hear the video", with its word before it, over the language box
            var heading = dialog.HearWithCombo.Parent!.Parent!;
            Assert.Equal(VoiceOverStrings.GroupHear, heading.Controls.OfType<Label>().Single().Text);
            Assert.Equal(VoiceOverStrings.LabelHearWith, ((Label)dialog.HearWithCombo.Parent!.Controls[0]).Text);
            Assert.True(heading.Controls.OfType<Label>().Single().Right <= dialog.HearWithCombo.Parent.Left);
            Assert.True(dialog.HearWithCombo.PointToScreen(Point.Empty).Y + dialog.HearWithCombo.Height <= dialog.LanguageCombo.PointToScreen(Point.Empty).Y);
            var group = heading.Parent!; // inside the group (the column of the steps does not grow to hold it)
            Assert.True(dialog.HearWithCombo.PointToScreen(new Point(dialog.HearWithCombo.Width, 0)).X <= group.PointToScreen(new Point(group.Width, 0)).X);

            dialog.HearWithCombo.SelectedIndex = 2;
            dialog.CloseButton.PerformClick();
            await Task.CompletedTask;
        });

        Assert.Equal(HearingService.Gemini, VoiceOverSettings.Load(SettingsFile).HearWith);
        Ui.Run(() => new VoiceOverDialog(null, false, SettingsFile, environment) { AskVideoPath = (_, _, _) => null }, async form =>
        {
            var dialog = (VoiceOverDialog)form;
            Assert.Equal("Gemini (needs a key)", dialog.HearWithCombo.SelectedItem!.ToString());
            dialog.CloseButton.PerformClick();
            await Task.CompletedTask;
        });
    }

    [Fact]
    public void Hear_WithOpenAi_SendsTheSoundToTheService_WithTheKeyInTheHeader_AndMakesTheSameScript_WithNoWhisperModelAskedFor()
    {
        var video = Video();
        if (video is null)
            return;

        var internet = new StandInInternet().Answer(HttpStatusCode.OK, OpenAiHeard);
        var modelAsked = 0;
        var (environment, doubles) = Env(cloud: internet, speechModel: () =>
        {
            modelAsked++;
            return Task.FromResult<string?>("whisper.bin");
        });
        environment.Ai.Set(AiVendor.OpenAI, "sk-test-openai", "gpt-test");
        using var _ = TestFfmpeg.Use();
        Ui.Run(() => Create(video, environment, settings: new VoiceOverSettings { Engine = "tone", FilmCraftPath = FakeProgram(), HearWith = HearingService.OpenAi, SourceLanguage = "auto" }), async form =>
        {
            var dialog = (VoiceOverDialog)form;
            await Opened(dialog);

            Assert.True(await dialog.ListenAsync(), dialog.StatusText);

            var (address, body) = Assert.Single(internet.Requests);
            Assert.Equal(OpenAiWordRecognizer.Address, address.ToString());
            Assert.Contains("whisper-1", body);
            Assert.DoesNotContain("sk-test-openai", body); // the key is in the header
            Assert.Equal(0, doubles.Recognizer.Calls); // the model on this computer was not used
            Assert.Equal(0, modelAsked); // and was not asked for (or downloaded)

            // The words with their punctuation and the language as the program writes it: the script is the one the local model makes
            Assert.Equal(["Привіт, це Лена.", "Добрий день."], dialog.Script!.Lines.Select(l => l.Text));
            Assert.Equal("uk", dialog.Script.Language);
            Assert.Equal(2, dialog.Script.Speakers.Count); // who speaks when is told on this computer
            Assert.Equal(string.Format(VoiceOverStrings.StatusHeardFormat, 2, 2, PhotoLiker.Video.SpeechLanguages.Describe("uk")), dialog.StatusText);
        }, seconds: 180);
    }

    [Fact]
    public void Hear_WithOpenAiAndNoKey_SaysSoAndSendsNothing()
    {
        var video = Video();
        if (video is null)
            return;

        var internet = new StandInInternet();
        var (environment, doubles) = Env(cloud: internet);
        using var _ = TestFfmpeg.Use();
        Ui.Run(() => Create(video, environment, settings: new VoiceOverSettings { Engine = "tone", FilmCraftPath = FakeProgram(), HearWith = HearingService.OpenAi }), async form =>
        {
            var dialog = (VoiceOverDialog)form;
            await Opened(dialog);

            Assert.False(await dialog.ListenAsync());

            Assert.Equal(string.Format(VoiceOverStrings.StatusNoKeyFormat, "OpenAI"), dialog.StatusText);
            Assert.Empty(internet.Requests);
            Assert.Equal(0, doubles.Recognizer.Calls);
            Assert.True(dialog.ListenButton.Enabled); // the person can give a key and press it again
        }, seconds: 120);
    }

    [Fact]
    public void Hear_WithOpenAiThatRefusesTheKey_TellsWhatTheServiceSaid_WithoutTheKey_AndNothingIsHeard()
    {
        var video = Video();
        if (video is null)
            return;

        var internet = new StandInInternet().Answer(HttpStatusCode.Unauthorized, """{"error":{"message":"Incorrect API key provided: sk-test-openai."}}""");
        var (environment, _) = Env(cloud: internet);
        environment.Ai.Set(AiVendor.OpenAI, "sk-test-openai", "gpt-test");
        using var _ = TestFfmpeg.Use();
        Ui.Run(() => Create(video, environment, settings: new VoiceOverSettings { Engine = "tone", FilmCraftPath = FakeProgram(), HearWith = HearingService.OpenAi }), async form =>
        {
            var dialog = (VoiceOverDialog)form;
            await Opened(dialog);

            Assert.False(await dialog.ListenAsync());

            Assert.Contains("401", dialog.StatusText);
            Assert.Contains("Incorrect API key", dialog.StatusText);
            Assert.DoesNotContain("sk-test-openai", dialog.StatusText);
            Assert.Null(dialog.Script);
            Assert.Single(internet.Requests);
        }, seconds: 120);
    }

    [Fact]
    public void Hear_WithGemini_SendsTheSoundInTheRequest_WithTheGeminiKeyInTheHeader_AndMakesTheSameScript_WithNoWhisperModelAskedFor()
    {
        var video = Video();
        if (video is null)
            return;

        var internet = new StandInInternet().Answer(HttpStatusCode.OK, GeminiHeard);
        var modelAsked = 0;
        var (environment, doubles) = Env(cloud: internet, speechModel: () =>
        {
            modelAsked++;
            return Task.FromResult<string?>("whisper.bin");
        });
        environment.Ai.Set(AiVendor.Gemini, "AIza-test-gemini", "gemini-test");
        environment.Ai.Set(AiVendor.OpenAI, "sk-test-openai", "gpt-test"); // the key of the other service is not the one that is used
        using var _ = TestFfmpeg.Use();
        Ui.Run(() => Create(video, environment, settings: new VoiceOverSettings { Engine = "tone", FilmCraftPath = FakeProgram(), HearWith = HearingService.Gemini, SourceLanguage = "auto" }), async form =>
        {
            var dialog = (VoiceOverDialog)form;
            await Opened(dialog);

            Assert.True(await dialog.ListenAsync(), dialog.StatusText);

            var (address, body) = Assert.Single(internet.Requests);
            Assert.Equal(GeminiWordRecognizer.Address, address.ToString());
            Assert.Contains("gemini-3.5-transcribe", body);
            Assert.DoesNotContain("AIza-test-gemini", body); // the key is in the header
            Assert.DoesNotContain("sk-test-openai", body);
            Assert.Equal(0, doubles.Recognizer.Calls); // the model on this computer was not used
            Assert.Equal(0, modelAsked); // and was not asked for (or downloaded)

            Assert.Equal(["Привіт, це Лена.", "Добрий день."], dialog.Script!.Lines.Select(l => l.Text));
            Assert.Equal("uk", dialog.Script.Language);
            Assert.Equal(2, dialog.Script.Speakers.Count); // who speaks when is told on this computer
            Assert.Equal(string.Format(VoiceOverStrings.StatusHeardFormat, 2, 2, PhotoLiker.Video.SpeechLanguages.Describe("uk")), dialog.StatusText);
        }, seconds: 180);
    }

    [Fact]
    public void Hear_WithGeminiAndOnlyTheKeyOfOpenAI_SaysGeminiNeedsAKey_AndSendsNothing()
    {
        var video = Video();
        if (video is null)
            return;

        var internet = new StandInInternet();
        var (environment, doubles) = Env(cloud: internet);
        environment.Ai.Set(AiVendor.OpenAI, "sk-test-openai", "gpt-test");
        using var _ = TestFfmpeg.Use();
        Ui.Run(() => Create(video, environment, settings: new VoiceOverSettings { Engine = "tone", FilmCraftPath = FakeProgram(), HearWith = HearingService.Gemini }), async form =>
        {
            var dialog = (VoiceOverDialog)form;
            await Opened(dialog);

            Assert.False(await dialog.ListenAsync());

            Assert.Equal(string.Format(VoiceOverStrings.StatusNoKeyFormat, "Gemini"), dialog.StatusText);
            Assert.Empty(internet.Requests);
            Assert.Equal(0, doubles.Recognizer.Calls);
            Assert.True(dialog.ListenButton.Enabled);
        }, seconds: 120);
    }

    [Fact]
    public void Hear_WithGeminiThatRefusesTheKey_TellsWhatTheServiceSaid_WithoutTheKey_AndNothingIsHeard()
    {
        var video = Video();
        if (video is null)
            return;

        var internet = new StandInInternet().Answer(HttpStatusCode.Forbidden, """{"error":{"code":403,"message":"API key not valid: AIza-test-gemini.","status":"PERMISSION_DENIED"}}""");
        var (environment, _) = Env(cloud: internet);
        environment.Ai.Set(AiVendor.Gemini, "AIza-test-gemini", "gemini-test");
        using var _ = TestFfmpeg.Use();
        Ui.Run(() => Create(video, environment, settings: new VoiceOverSettings { Engine = "tone", FilmCraftPath = FakeProgram(), HearWith = HearingService.Gemini, SourceLanguage = "uk" }), async form =>
        {
            var dialog = (VoiceOverDialog)form;
            await Opened(dialog);

            Assert.False(await dialog.ListenAsync());

            Assert.Contains("403", dialog.StatusText);
            Assert.Contains("API key not valid", dialog.StatusText);
            Assert.DoesNotContain("AIza-test-gemini", dialog.StatusText);
            Assert.Null(dialog.Script);
            Assert.Single(internet.Requests);
        }, seconds: 120);
    }

    // ── An example of a voice, and a service that says "too many requests" ───────

    [Fact]
    public void BesideTheVoiceOfEachSpeaker_APlayButtonSaysTheFirstWordsOfTheSpeaker_AndPressedAgainItStops()
    {
        var video = Video();
        if (video is null)
            return;

        var (environment, doubles) = Env();
        using var _ = TestFfmpeg.Use();
        Ui.Run(() => Create(video, environment), async form =>
        {
            var dialog = await HeardDialog((VoiceOverDialog)form);
            var played = new List<Pcm>();
            dialog.PlayOverride = played.Add;

            // One button for each speaker, in the column after the voice, with a tip
            var buttons = new[] { dialog.SampleButtonOf(0)!, dialog.SampleButtonOf(1)! };
            Assert.All(buttons, b => Assert.True(b.Enabled));
            var voice0 = Ui.Controls<ComboBox>(dialog.SpeakersPanel).First(c => c.Name == "SpeakerVoice0");
            Assert.Equal(3, dialog.SpeakersPanel.GetColumn(buttons[0]));
            Assert.Equal(dialog.SpeakersPanel.GetRow(voice0), dialog.SpeakersPanel.GetRow(buttons[0]));
            Assert.True(buttons[0].Left >= voice0.Right);
            Assert.Equal(PlayGlyphOf(buttons[0]), buttons[0].Text);

            Assert.True(await dialog.SampleAsync(0), dialog.StatusText);

            // The voice of the first speaker said what that speaker says first, and it is what is played
            Assert.Equal(["low: Привіт, це Лена."], doubles.Voices.Said);
            var sound = Assert.Single(played);
            Assert.Equal(24000, sound.SampleRate);
            Assert.Equal(string.Format(VoiceOverStrings.StatusSamplePlayingFormat, "Low"), dialog.StatusText);
            Assert.Equal(0, dialog.SamplePlaying);
            Assert.NotEqual(PlayGlyphOf(buttons[0]), buttons[0].Text); // a square while it plays

            // The same button again: it stops
            Assert.False(await dialog.SampleAsync(0));
            Assert.Equal(-1, dialog.SamplePlaying);
            Assert.Equal(PlayGlyphOf(buttons[0]), buttons[0].Text);
            Assert.Single(played);

            // And again, later: the example that was made is played at once, not made again (a service on the Internet charges for it)
            Assert.True(await dialog.SampleAsync(0));
            Assert.Equal(2, played.Count);
            Assert.Single(doubles.Voices.Said);
            dialog.StopSound();

            // The other speaker has the other voice and says what it says
            Assert.True(await dialog.SampleAsync(1));
            Assert.Equal("high: Добрий день.", doubles.Voices.Said[1]);
        }, seconds: 180);
    }

    private static string PlayGlyphOf(Button _) => ((char)0x25B6).ToString();

    [Fact]
    public void TheExample_IsSaidByTheVoiceThatWasPicked_InTheTranslation_AndNothingIsLeftBehind()
    {
        var video = Video();
        if (video is null)
            return;

        var (environment, doubles) = Env();
        using var _ = TestFfmpeg.Use();
        Ui.Run(() => Create(video, environment), async form =>
        {
            var dialog = await HeardDialog((VoiceOverDialog)form);
            dialog.PlayOverride = _ => { };
            Ui.Controls<ComboBox>(dialog.SpeakersPanel).First(c => c.Name == "SpeakerVoice0").SelectedIndex = 2; // the second voice of the engine: "high"
            dialog.Script!.Lines[0].Spoken = "Hello, this is Lena.";

            Assert.True(await dialog.SampleAsync(0), dialog.StatusText);

            Assert.Equal(["high: Hello, this is Lena."], doubles.Voices.Said);
            Assert.Empty(Directory.EnumerateFiles(Path.GetTempPath(), "PhotoLikerSample_*")); // the file of the example is not kept
        }, seconds: 180);
    }

    [Fact]
    public void ThePlayButtonsOfTheVoices_AreLockedWhenThereIsNoVoice()
    {
        var video = Video();
        if (video is null)
            return;

        var (environment, _) = Env(voices: new StandInVoices(noVoices: true));
        using var _ = TestFfmpeg.Use();
        Ui.Run(() => Create(video, environment), async form =>
        {
            var dialog = await HeardDialog((VoiceOverDialog)form);

            Assert.Equal(2, SampleButtons(dialog).Count());
            Assert.All(SampleButtons(dialog), b => Assert.False(b.Enabled)); // no voice: nothing to hear
            Assert.False(await dialog.SampleAsync(0)); // pressed all the same: it says so, and nothing happens
            Assert.Equal(string.Format(VoiceOverStrings.StatusNoVoicesFormat, PhotoLiker.Video.SpeechLanguages.Describe("uk")), dialog.StatusText);
        }, seconds: 180);
    }

    // A WAV of a third of a second (a tone), as the voice of a service answers
    private static byte[] ServiceWav()
    {
        var wav = new MemoryStream();
        WavFile.Write(wav, [.. Enumerable.Range(0, 8000).Select(i => 0.4f * (float)Math.Sin(2 * Math.PI * 220 * i / 24000.0))], 24000);
        return wav.ToArray();
    }

    private static HttpResponseMessage TooManyRequests(int seconds) => new(HttpStatusCode.TooManyRequests)
    {
        Content = new StringContent("""{"error":{"message":"Rate limit reached"}}""", System.Text.Encoding.UTF8, "application/json"),
        Headers = { RetryAfter = new System.Net.Http.Headers.RetryConditionHeaderValue(TimeSpan.FromSeconds(seconds)) },
    };

    [Fact]
    public void AVoiceOfAService_ThatSaysTooManyRequests_IsWaitedFor_TheWindowSaysSo_AndTheLinesAreSaidInTheEnd()
    {
        var video = Video();
        if (video is null)
            return;

        VoiceOverDialog? window = null;
        var told = new List<string>();
        var buttonsEnabled = new List<bool>();
        var internet = new StandInInternet()
            .Answer((_, _) => Task.FromResult(TooManyRequests(1))) // the first line: asked to come back in a second
            .Answer((_, _) =>
            {
                told.Add(window!.StatusText); // what the window says while the program waits
                buttonsEnabled.AddRange(SampleButtons(window).Select(b => b.Enabled)); // the examples of the voices wait for the step to end
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(ServiceWav()) });
            })
            .Answer((_, _) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(ServiceWav()) }));
        var (environment, _) = Env(cloud: internet);
        environment.Ai.Set(AiVendor.OpenAI, "sk-test-openai", "gpt-test");
        using var _ = TestFfmpeg.Use();
        Ui.Run(() => window = Create(video, environment, settings: new VoiceOverSettings { Engine = "openai", OpenAiVoiceModel = "gpt-4o-mini-tts", FilmCraftPath = FakeProgram() }), async form =>
        {
            var dialog = await HeardDialog((VoiceOverDialog)form);

            Assert.True(await dialog.VoiceAsync(), dialog.StatusText);

            Assert.Equal(3, internet.Requests.Count); // the first line twice, the second once
            Assert.Equal(string.Format(VoiceOverStrings.StatusServiceBusyFormat, 2), Assert.Single(told)); // the second it asked for, and one more
            Assert.Equal(2, buttonsEnabled.Count);
            Assert.All(buttonsEnabled, enabled => Assert.False(enabled));
            Assert.All(SampleButtons(dialog), b => Assert.True(b.Enabled)); // and are there again when it has ended
            Assert.True(File.Exists(dialog.Work!.VoicePath)); // the voice track is there
            Assert.Equal(string.Format(VoiceOverStrings.StatusVoicedFormat, 2), dialog.StatusText);
        }, seconds: 180);
    }

    [Fact]
    public void TheExampleOfAVoiceOfAService_IsMadeWithItsKey_AndStopAtTheWaitEndsIt()
    {
        var video = Video();
        if (video is null)
            return;

        VoiceOverDialog? window = null;
        var internet = new StandInInternet()
            .Answer((_, _) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(ServiceWav()) }))
            .Answer((_, _) => Task.FromResult(TooManyRequests(60)));
        var (environment, _) = Env(cloud: internet);
        environment.Ai.Set(AiVendor.OpenAI, "sk-test-openai", "gpt-test");
        using var _ = TestFfmpeg.Use();
        Ui.Run(() => window = Create(video, environment, settings: new VoiceOverSettings { Engine = "openai", OpenAiVoiceModel = "gpt-4o-mini-tts", FilmCraftPath = FakeProgram() }), async form =>
        {
            var dialog = await HeardDialog((VoiceOverDialog)form);
            dialog.PlayOverride = _ => { };

            Assert.True(await dialog.SampleAsync(0), dialog.StatusText); // a short request, with the key of the service
            var (address, body) = Assert.Single(internet.Requests);
            Assert.Equal(CloudSpeechEngine.OpenAiSpeech, address.ToString());
            Assert.Equal("Привіт, це Лена.", System.Text.Json.JsonDocument.Parse(body).RootElement.GetProperty("input").GetString());
            Assert.DoesNotContain("sk-test-openai", body);
            dialog.StopSound();

            // The second speaker's voice is asked to wait a minute: the person presses Stop and the window is free again
            var sampling = dialog.SampleAsync(1);
            Assert.True(await Ui.Until(() => dialog.StatusText == string.Format(VoiceOverStrings.StatusServiceBusyFormat, 61), 20000), dialog.StatusText);
            Assert.True(dialog.IsRunning);
            dialog.StopButton.PerformClick();
            Assert.False(await sampling);

            Assert.False(dialog.IsRunning);
            Assert.Equal(VoiceOverStrings.StatusStopped, dialog.StatusText);
            Assert.All(SampleButtons(dialog), b => Assert.True(b.Enabled));
        }, seconds: 180);
    }

    [Fact]
    public void Translate_WithAServiceThatSaysTooManyRequests_WaitsAsLongAsItAsks_SaysSo_AndTranslatesInTheEnd()
    {
        var video = Video();
        if (video is null)
            return;

        VoiceOverDialog? window = null;
        var told = new List<string>();
        var internet = new StandInInternet()
            .Answer((_, _) => Task.FromResult(TooManyRequests(1))) // asked to come back in a second
            .Answer((_, _) =>
            {
                told.Add(window!.StatusText); // what the window says while the program waited
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("""{"content":[{"type":"text","text":"[{\"id\":0,\"text\":\"Hello, this is Lena.\"},{\"id\":1,\"text\":\"Good day.\"}]"}],"stop_reason":"end_turn"}""", System.Text.Encoding.UTF8, "application/json") });
            });
        var (environment, _) = Env(cloud: internet);
        environment.Ai.Set(AiVendor.Claude, "sk-test-claude", "claude-test");
        environment.Ai.Engine = AiVendor.Claude;
        using var _ = TestFfmpeg.Use();
        Ui.Run(() => window = Create(video, environment, settings: new VoiceOverSettings { Engine = "tone", TargetLanguage = "en" }), async form =>
        {
            var dialog = await HeardDialog((VoiceOverDialog)form);

            Assert.True(await dialog.TranslateAsync(), dialog.StatusText);

            Assert.Equal(2, internet.Requests.Count); // the same group of lines, asked again
            Assert.Equal(string.Format(VoiceOverStrings.StatusServiceBusyFormat, 2), Assert.Single(told));
            Assert.Equal(["Hello, this is Lena.", "Good day."], dialog.Script!.Lines.Select(l => l.Spoken));
        }, seconds: 180);
    }

    [Fact]
    public void TheAiButton_WithAServiceThatSaysTooManyRequests_WaitsAsLongAsItAsks_AlsoFromTheThreadOfTheCorrector()
    {
        var video = Video();
        if (video is null)
            return;

        VoiceOverDialog? window = null;
        var told = new List<string>();
        var internet = new StandInInternet()
            .Answer((_, _) => Task.FromResult(TooManyRequests(1)))
            .Answer((_, _) =>
            {
                told.Add(window!.StatusText);
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("{\"choices\":[{\"message\":{\"content\":\"Привіт, це Олена.\\nДобрий день.\"},\"finish_reason\":\"stop\"}]}", System.Text.Encoding.UTF8, "application/json") });
            });
        var (environment, _) = Env(cloud: internet);
        environment.Ai.Set(AiVendor.OpenAI, "sk-test-openai", "gpt-test");
        environment.Ai.Engine = AiVendor.OpenAI;
        using var _ = TestFfmpeg.Use();
        Ui.Run(() => window = Create(video, environment, settings: new VoiceOverSettings { Engine = "tone", SourceLanguage = "uk", Glossary = "Olena = Lena", FilmCraftPath = FakeProgram() }), async form =>
        {
            var dialog = await HeardDialog((VoiceOverDialog)form);

            Assert.True(await dialog.FixAllAsync(), dialog.StatusText);

            Assert.Equal(2, internet.Requests.Count);
            Assert.Equal(string.Format(VoiceOverStrings.StatusServiceBusyFormat, 2), Assert.Single(told));
            Assert.Equal(["Привіт, це Олена.", "Добрий день."], dialog.Script!.Lines.Select(l => l.Text));
        }, seconds: 180);
    }

    // ── Opening the project in FilmCraft ────────────────────────────────────────

    [Fact]
    public void OpenProject_StartsFilmCraftWithTheProjectFile_BecauseWindowsDoesNotKnowTheFilesOfFilmCraft()
    {
        var video = Video();
        if (video is null)
            return;

        var (environment, _) = Env();
        var app = _folder.File("filmcraft.exe"); // beside the command line program (FakeProgram is filmcraft-cli.exe in the same folder)
        File.WriteAllText(app, "not really");
        var started = new List<(string Program, string[] Arguments)>();
        using var _ = TestFfmpeg.Use();
        Ui.Run(() => Create(video, environment, settings: new VoiceOverSettings { Engine = "tone", FilmCraftPath = FakeProgram() }), async form =>
        {
            var dialog = await HeardDialog((VoiceOverDialog)form);
            dialog.StartProgram = (program, arguments) => started.Add((program, [.. arguments]));

            // Right beside the button that saves the project; it can not open what is not saved
            Assert.Same(dialog.SaveProjectButton.Parent, dialog.OpenProjectButton.Parent);
            Assert.True(dialog.OpenProjectButton.Left >= dialog.SaveProjectButton.Right);
            Assert.False(dialog.OpenProjectButton.Enabled);
            Assert.False(dialog.OpenProject());
            Assert.Equal(VoiceOverStrings.StatusNoProject, dialog.StatusText);
            Assert.Empty(started);

            Assert.True(await dialog.VoiceAsync());
            Assert.True(await dialog.SaveProjectAsync(), dialog.StatusText);
            Assert.True(dialog.OpenProjectButton.Enabled);

            dialog.OpenProjectButton.PerformClick();

            var (program, arguments) = Assert.Single(started);
            Assert.Equal(app, program); // FilmCraft with the window, not the command line program
            Assert.Equal([dialog.Work!.ProjectPath], arguments);
            Assert.EndsWith(".fcproj", arguments[0]);
            Assert.Equal(string.Format(VoiceOverStrings.StatusProjectOpeningFormat, dialog.Work.ProjectPath), dialog.StatusText);
        }, seconds: 180);
    }

    [Fact]
    public void OpenProject_SaysWhenTheWindowOfFilmCraftIsNotThere_OrFilmCraftCouldNotBeStarted()
    {
        var video = Video();
        if (video is null)
            return;

        var (environment, _) = Env();
        using var _ = TestFfmpeg.Use();
        Ui.Run(() => Create(video, environment, settings: new VoiceOverSettings { Engine = "tone", FilmCraftPath = FakeProgram() }), async form =>
        {
            var dialog = await HeardDialog((VoiceOverDialog)form);
            Assert.True(await dialog.VoiceAsync());
            Assert.True(await dialog.SaveProjectAsync(), dialog.StatusText);

            // Only the command line program is there
            Assert.False(dialog.OpenProject());
            Assert.Equal(string.Format(VoiceOverStrings.StatusNoFilmCraftAppFormat, "filmcraft.exe", "filmcraft-cli.exe"), dialog.StatusText);

            // The window is there but does not start
            File.WriteAllText(_folder.File("filmcraft.exe"), "not really");
            dialog.StartProgram = (_, _) => throw new System.ComponentModel.Win32Exception("not a program");
            Assert.False(dialog.OpenProject());
            Assert.Contains("not a program", dialog.StatusText);
        }, seconds: 180);
    }

    // ── The subtitles ───────────────────────────────────────────────────────

    [Fact]
    public void ExportSubtitles_SavesACopyNamedAfterTheVideoWithTheLanguage_WhereThePersonSays()
    {
        var video = Video();
        if (video is null)
            return;

        var (environment, _) = Env();
        using var _ = TestFfmpeg.Use();
        var asked = new List<(string Title, string Filter, string Folder, string Name)>();
        Ui.Run(() => Create(video, environment, settings: new VoiceOverSettings { Engine = "tone", FilmCraftPath = FakeProgram() }), async form =>
        {
            var dialog = await HeardDialog((VoiceOverDialog)form);
            Assert.False(dialog.ExportSubtitlesButton.Enabled); // no subtitles are made yet
            Assert.False(dialog.ExportSubtitles());
            Assert.Equal(VoiceOverStrings.StatusNoSubtitles, dialog.StatusText);
            Assert.True(await dialog.VoiceAsync());
            Assert.True(dialog.ExportSubtitlesButton.Enabled);
            var target = _folder.File("out/subtitles for you.srt");
            dialog.AskSubtitlesPath = (title, filter, folder, name) =>
            {
                asked.Add((title, filter, folder, name));
                return target;
            };

            Assert.True(dialog.ExportSubtitles(), dialog.StatusText);

            Assert.Equal(File.ReadAllText(dialog.Work!.SubtitlesPath), File.ReadAllText(target));
            Assert.Contains("-->", File.ReadAllText(target)); // the cues of the voice
            Assert.Equal(string.Format(VoiceOverStrings.StatusSubtitlesExportedFormat, target), dialog.StatusText);

            // Nothing picked: nothing is written, and nothing is said to have been
            dialog.AskSubtitlesPath = (_, _, _, _) => null;
            File.Delete(target);
            Assert.False(dialog.ExportSubtitles());
            Assert.False(File.Exists(target));
        }, seconds: 180);

        // The window offers the name of the video, the language of the voice (Ukrainian is uk) and the folder of the video
        var offer = Assert.Single(asked);
        Assert.Equal(VoiceOverStrings.ExportSubtitlesTitle, offer.Title);
        Assert.Equal("talk.uk.srt", offer.Name);
        Assert.Equal(Path.GetDirectoryName(video), offer.Folder);
        Assert.Contains("*.srt", offer.Filter);
    }

    [Fact]
    public void TheSubtitlesAreNamedAfterTheLanguageOfTheVoice_WhenItIsAnotherThanTheVideo()
    {
        var video = Video();
        if (video is null)
            return;

        var (environment, _) = Env(chat: (system, user, token) => English(user));
        using var _ = TestFfmpeg.Use();
        string? offered = null;
        Ui.Run(() => Create(video, environment, settings: new VoiceOverSettings { Engine = "tone", TargetLanguage = "en", FilmCraftPath = FakeProgram() }), async form =>
        {
            var dialog = await HeardDialog((VoiceOverDialog)form);
            Assert.Equal("en", dialog.SubtitleLanguage());
            Assert.True(await dialog.TranslateAsync(), dialog.StatusText);
            Assert.True(await dialog.VoiceAsync());
            dialog.AskSubtitlesPath = (_, _, _, name) =>
            {
                offered = name;
                return _folder.File("exported.srt");
            };

            Assert.True(dialog.ExportSubtitles());
            Assert.True(await dialog.MakeVideoAsync(), dialog.StatusText);

            Assert.Equal("talk.en.srt", offered);
            Assert.True(File.Exists(dialog.Work!.OutputSubtitlesPath("en"))); // and the subtitles beside the video, "talk (voice).en.srt"
            Assert.False(File.Exists(dialog.Work.OutputSubtitlesPath("uk")));
        }, seconds: 180);
    }

    // ── The main window ─────────────────────────────────────────────────────

    [Fact]
    public void TheMainWindow_HasTheComputerVoiceButton_AsTheVeryLastOneOfTheToolbar_AfterScanManuscripts()
    {
        Ui.Run(() => new MainForm(), async form =>
        {
            var toolbar = Ui.Controls<ToolStrip>(form).Single(strip => strip is not StatusStrip && strip.Items["voiceOverToolStripButton"] is not null);
            var names = toolbar.Items.Cast<ToolStripItem>().Select(item => item.Name).ToList();

            Assert.Equal("voiceOverToolStripButton", names[^1]);
            Assert.Equal("manuscriptToolStripButton", names[^2]);
            var button = toolbar.Items["voiceOverToolStripButton"]!;
            Assert.Equal(VoiceOverStrings.ButtonText, button.Text);
            Assert.Equal(VoiceOverStrings.ButtonTooltip, button.ToolTipText);
            Assert.NotNull(button.Image);
            Assert.Equal(ToolStripItemDisplayStyle.Image, button.DisplayStyle);
            Assert.True(button.Enabled);
            await Task.CompletedTask;
        }, seconds: 60);
    }

    [Fact]
    public void TheMainWindow_MakesTheWindow_ForTheVideoThatIsShown_WithItsOwnSettingsFileAndEnvironment()
    {
        var video = Video();
        if (video is null)
            return;

        var (environment, _) = Env();
        using var _ = TestFfmpeg.Use();
        Ui.Run(() => new MainForm(), async form =>
        {
            var main = (MainForm)form;

            using var dialog = main.CreateVoiceOverDialog(video, environment);

            Assert.Equal(VoiceOverStrings.DialogTitle, dialog.Text);
            Assert.EndsWith("voice-over.json", MainForm.VoiceOverSettingsFile);
            Assert.StartsWith(PhotoLiker.Core.AppPaths.DataFolder, MainForm.VoiceOverSettingsFile);
            await Task.CompletedTask;
        }, seconds: 60);
    }
    // ── The lines by hand: a video with no sound, subtitles, add / split / join / take away, the times ──

    private string? SilentVideo(string name = "silent.mp4", int seconds = 3) => TestFfmpeg.Path is null ? null : TestFfmpeg.MakeMp4(_folder.Path, name, "2020-01-01T00:00:00Z", seconds: seconds, sound: false);

    // Writes in a cell of the script the way a person does: the text, then the cell is let go of
    private static void Type(VoiceOverDialog dialog, int row, string column, string text)
    {
        dialog.ScriptGrid.Rows[row].Cells[column].Value = text;
        InvokeCellEnd(dialog, row, column);
    }

    private static bool PressKey(VoiceOverDialog dialog, Keys keys)
    {
        var method = typeof(Form).GetMethod("ProcessCmdKey", BindingFlags.Instance | BindingFlags.NonPublic)!;
        object?[] arguments = [new Message(), keys];
        return (bool)method.Invoke(dialog, arguments)!;
    }

    private static string[] TextsOfGrid(VoiceOverDialog dialog) => [.. dialog.ScriptGrid.Rows.Cast<DataGridViewRow>().Select(r => (string)r.Cells["Text"].Value!)];

    private static void AssertGridShowsScript(VoiceOverDialog dialog)
    {
        var lines = dialog.Script!.Lines;
        Assert.Equal(lines.Count, dialog.ScriptGrid.Rows.Count);
        for (var i = 0; i < lines.Count; i++)
        {
            var cells = dialog.ScriptGrid.Rows[i].Cells;
            Assert.Equal(Transcript.Format(lines[i].Start), cells["Start"].Value);
            Assert.Equal(Transcript.Format(lines[i].End), cells["End"].Value);
            Assert.Equal(lines[i].Text, cells["Text"].Value);
            Assert.Equal(lines[i].Spoken, cells["Spoken"].Value);
            Assert.Equal(lines[i].Speaker, cells["Speaker"].Value); // the cell holds the number of the speaker
            Assert.Equal(dialog.Script.LabelOf(lines[i].Speaker), cells["Speaker"].FormattedValue); // and shows the name
        }
    }

    [Fact]
    public void TheScriptHasAStartAndAnEnd_ThatAreWrittenByThePerson_AndNotTheOldTimeColumn()
    {
        var video = Video();
        if (video is null)
            return;

        var (environment, _) = Env();
        using var _ = TestFfmpeg.Use();
        Ui.Run(() => Create(video, environment), async form =>
        {
            var dialog = await HeardDialog((VoiceOverDialog)form);

            Assert.Equal(["Play", "Start", "End", "Speaker", "Text", "Spoken"], dialog.ScriptGrid.Columns.Cast<DataGridViewColumn>().Where(c => c.Visible).Select(c => c.Name));
            Assert.False(dialog.ScriptGrid.Columns["Recorded"]!.Visible, "My voice is only there once the recordings have been heard");
            Assert.False(dialog.ScriptGrid.Columns["Start"]!.ReadOnly);
            Assert.False(dialog.ScriptGrid.Columns["End"]!.ReadOnly);
            Assert.False(dialog.ScriptGrid.Columns["Speaker"]!.ReadOnly); // the speaker is picked from a list
            Assert.IsType<DataGridViewComboBoxColumn>(dialog.ScriptGrid.Columns["Speaker"]);
            Assert.Equal(VoiceOverStrings.HintTimes, dialog.ScriptGrid.Columns["Start"]!.ToolTipText);
            Assert.Equal("0:00.100", dialog.ScriptGrid.Rows[0].Cells["Start"].Value);
            Assert.Equal("0:01.000", dialog.ScriptGrid.Rows[0].Cells["End"].Value);
            AssertGridShowsScript(dialog);
        }, seconds: 180);
    }

    [Fact]
    public void AVideoWithNoSound_IsGivenItsLinesByHand_AndTheyAreSavedSaidAndLaidOnATrack()
    {
        var video = SilentVideo();
        if (video is null)
            return;

        var (environment, doubles) = Env();
        using var _ = TestFfmpeg.Use();
        Ui.Run(() => Create(video, environment), async form =>
        {
            var dialog = (VoiceOverDialog)form;
            await Opened(dialog);
            Assert.Contains(Ui.Controls<Label>(dialog), l => l.Visible && l.Text == VoiceOverStrings.ScriptEmptyNoSound); // the empty script says there is no sound to hear

            // Hearing finds nothing to hear: it says what to do, starts a script to write in, and does not call the speech model
            Assert.False(await dialog.ListenAsync());
            Assert.Equal(VoiceOverStrings.StatusNoSoundWrite, dialog.StatusText);
            Assert.Equal(0, doubles.Recognizer.Calls);
            Assert.NotNull(dialog.Script);
            Assert.Empty(dialog.Script.Lines);
            Assert.Single(dialog.Script.Speakers);
            Assert.True(dialog.AddLineButton.Enabled);
            Assert.True(dialog.ImportSubtitlesButton.Enabled);
            Assert.False(dialog.VoiceButton.Enabled); // nothing to say yet

            // A line is added: it starts at the start of the video, two seconds long
            dialog.AddLine();
            Assert.Single(dialog.ScriptGrid.Rows);
            Assert.Equal(0, dialog.PickedLine);
            Assert.Equal("0:00.000", dialog.ScriptGrid.Rows[0].Cells["Start"].Value);
            Assert.Equal("0:02.000", dialog.ScriptGrid.Rows[0].Cells["End"].Value);
            Type(dialog, 0, "Text", "Hello there.");

            // The next one would run past the end of the 3 second video: it is laid back over the first, which is allowed and shown
            dialog.AddLine();
            Assert.Equal(1, dialog.PickedLine);
            Assert.Equal("0:01.000", dialog.ScriptGrid.Rows[1].Cells["Start"].Value);
            Assert.Equal("0:03.000", dialog.ScriptGrid.Rows[1].Cells["End"].Value);
            Assert.NotEqual(Color.Empty, dialog.ScriptGrid.Rows[1].Cells["Start"].Style.ForeColor);
            Assert.Equal(VoiceOverStrings.HintOverlap, dialog.ScriptGrid.Rows[1].Cells["Start"].ToolTipText);
            Assert.Equal(Color.Empty, dialog.ScriptGrid.Rows[0].Cells["Start"].Style.ForeColor);
            Type(dialog, 1, "Text", "Second one.");

            var saved = Script.Load(dialog.Work!.ScriptPath)!;
            Assert.Equal(["Hello there.", "Second one."], saved.Lines.Select(l => l.Text));
            Assert.True(dialog.VoiceButton.Enabled);

            // The words are said, one after the other (they overlap), on a track as long as the video; the language is found out from the words
            Assert.True(await dialog.VoiceAsync(), dialog.StatusText);
            Assert.Equal("en", dialog.Script.Language);
            Assert.Contains(doubles.Voices.Said, s => s.EndsWith("Hello there."));
            Assert.Contains(doubles.Voices.Said, s => s.EndsWith("Second one."));
            Assert.True(File.Exists(dialog.Work.VoicePath));
            Assert.Equal(3, WavFile.Read(dialog.Work.VoicePath).Seconds, 1);
            Assert.Contains("Second one.", File.ReadAllText(dialog.Work.SubtitlesPath));
        }, seconds: 180);
    }

    [Fact]
    public void ALineThatWasWrittenByHand_IsThereWhenTheVideoIsOpenedAgain()
    {
        var video = SilentVideo();
        if (video is null)
            return;

        var (environment, _) = Env();
        using var _ = TestFfmpeg.Use();
        Ui.Run(() => Create(video, environment), async form =>
        {
            var dialog = (VoiceOverDialog)form;
            await Opened(dialog);
            dialog.AddLine();
            Type(dialog, 0, "Text", "Written by hand.");
        }, seconds: 120);

        var (second, _) = Env();
        Ui.Run(() => Create(video, second), async form =>
        {
            var dialog = (VoiceOverDialog)form;
            await Opened(dialog);

            Assert.Equal(["Written by hand."], dialog.Script!.Lines.Select(l => l.Text));
            Assert.Equal(["Written by hand."], TextsOfGrid(dialog));
        }, seconds: 120);
    }

    [Fact]
    public void ANoSoundVideo_StopsDoEverything_WithTheSameWords_AndKeepsTheLinesThatWereWritten()
    {
        var video = SilentVideo();
        if (video is null)
            return;

        var (environment, doubles) = Env();
        using var _ = TestFfmpeg.Use();
        Ui.Run(() => Create(video, environment), async form =>
        {
            var dialog = (VoiceOverDialog)form;
            await Opened(dialog);

            Assert.False(await dialog.DoAllAsync());
            Assert.Equal(VoiceOverStrings.StatusNoSoundWrite, dialog.StatusText);

            // With a line written, Do everything goes on from there: it does not try to hear a video that has no sound
            dialog.AddLine();
            Type(dialog, 0, "Text", "Only line.");
            Assert.True(await dialog.VoiceAsync());
            Assert.False(await dialog.ListenAsync());
            Assert.Equal(["Only line."], dialog.Script!.Lines.Select(l => l.Text)); // the lines are still there
            Assert.Equal(0, doubles.Recognizer.Calls);
        }, seconds: 180);
    }

    [Fact]
    public void TheTimes_AreWrittenInTheCells_AndWhatIsNotATimeOrEndsBeforeItStartsIsRefused()
    {
        var video = Video();
        if (video is null)
            return;

        var (environment, _) = Env();
        using var _ = TestFfmpeg.Use();
        Ui.Run(() => Create(video, environment), async form =>
        {
            var dialog = await HeardDialog((VoiceOverDialog)form);
            var script = dialog.Script!;

            Type(dialog, 0, "Start", "0:00.5");
            Assert.Equal(0.5, script.Lines[0].Start, 6);
            Assert.Equal("0:00.500", dialog.ScriptGrid.Rows[0].Cells["Start"].Value); // shown the way the window shows times
            Assert.Equal(0.5, Script.Load(dialog.Work!.ScriptPath)!.Lines[0].Start, 6);

            Type(dialog, 0, "End", "1:5");
            Assert.Equal(65, script.Lines[0].End, 6);
            Assert.Equal("1:05.000", dialog.ScriptGrid.Rows[0].Cells["End"].Value);

            // Something that is no time is put back as it was, and the person is told
            Type(dialog, 0, "End", "tomorrow");
            Assert.Equal(65, script.Lines[0].End, 6);
            Assert.Equal("1:05.000", dialog.ScriptGrid.Rows[0].Cells["End"].Value);
            Assert.Equal(string.Format(VoiceOverStrings.StatusNotATimeFormat, "tomorrow"), dialog.StatusText);

            // An end at or before the start is refused too
            Type(dialog, 0, "End", "0:00.2");
            Assert.Equal(65, script.Lines[0].End, 6);
            Assert.Equal(VoiceOverStrings.StatusEndBeforeStart, dialog.StatusText);

            // A start past the end takes the end with it (the line keeps its length: 0.7 s)
            Type(dialog, 1, "Start", "0:05");
            Assert.Equal(5, script.Lines[1].Start, 6);
            Assert.Equal(5.7, script.Lines[1].End, 6);

            // The refused ones changed nothing, so they are not there to be taken back: Undo goes straight to the changes that were made
            Assert.True(dialog.UndoCorrection()); // the start of the second line (the script that comes back is another object)
            Assert.Equal(1.2, dialog.Script!.Lines[1].Start, 6);
            Assert.Equal(1.9, dialog.Script.Lines[1].End, 6);
            Assert.Equal("0:01.200", dialog.ScriptGrid.Rows[1].Cells["Start"].Value);
            Assert.True(dialog.UndoCorrection()); // the end of the first
            Assert.True(dialog.UndoCorrection()); // its start
            Assert.False(dialog.UndoCorrection());
            Assert.Equal([0.1, 1.0], dialog.Script.Lines.Take(1).SelectMany(l => new[] { l.Start, l.End }).Select(x => Math.Round(x, 3)));
            AssertGridShowsScript(dialog);
        }, seconds: 180);
    }

    [Fact]
    public void ALineMovedBeforeAnotherOne_TakesItsPlaceInTheOrder_AndStaysPicked()
    {
        var video = Video();
        if (video is null)
            return;

        var (environment, _) = Env();
        using var _ = TestFfmpeg.Use();
        Ui.Run(() => Create(video, environment), async form =>
        {
            var dialog = await HeardDialog((VoiceOverDialog)form);

            Type(dialog, 1, "Start", "0:00.0"); // before the first line, which starts at 0.1

            Assert.True(await Ui.Until(() => (string)dialog.ScriptGrid.Rows[0].Cells["Text"].Value! == "Добрий день.", 10000));
            Assert.Equal(["Добрий день.", "Привіт, це Лена."], dialog.Script!.Lines.Select(l => l.Text));
            Assert.Equal(0, dialog.PickedLine); // the line that was moved is the one that is picked
            AssertGridShowsScript(dialog);
            Assert.Equal(["Добрий день.", "Привіт, це Лена."], Script.Load(dialog.Work!.ScriptPath)!.Lines.Select(l => l.Text));
            // The first now starts at 0 and ends at 1.9, the other starts inside it: shown
            Assert.NotEqual(Color.Empty, dialog.ScriptGrid.Rows[1].Cells["Start"].Style.ForeColor);

            Assert.True(dialog.UndoCorrection());
            Assert.Equal(["Привіт, це Лена.", "Добрий день."], dialog.Script.Lines.Select(l => l.Text));
            AssertGridShowsScript(dialog);
        }, seconds: 180);
    }

    [Fact]
    public void ALineIsCutInTheMiddle_JoinedAgain_AndTakenAway_EachOneCanBeTakenBack()
    {
        var video = Video();
        if (video is null)
            return;

        var (environment, _) = Env();
        using var _ = TestFfmpeg.Use();
        Ui.Run(() => Create(video, environment), async form =>
        {
            var dialog = await HeardDialog((VoiceOverDialog)form);
            var script = dialog.Script!;
            Pick(dialog, 0);

            // Split with no cursor in a cell: at the word nearest the middle, the time shared by the letters
            Assert.True(dialog.SplitLineButton.Enabled);
            dialog.SplitLineButton.PerformClick();
            Assert.Equal(["Привіт,", "це Лена.", "Добрий день."], script.Lines.Select(l => l.Text));
            Assert.Equal(1, dialog.PickedLine); // the second part is picked
            Assert.Equal(0.1 + 0.9 * 0.5, script.Lines[0].End, 6);
            Assert.Equal(script.Lines[0].End, script.Lines[1].Start, 6);
            Assert.Equal(1.0, script.Lines[1].End, 6);
            Assert.Equal(script.Lines[0].Speaker, script.Lines[1].Speaker);
            AssertGridShowsScript(dialog);
            Assert.Equal(["Привіт,", "це Лена.", "Добрий день."], Script.Load(dialog.Work!.ScriptPath)!.Lines.Select(l => l.Text));

            // Joined (the picked line with the one after it): the texts, the start of the first and the end of the later one
            Pick(dialog, 0);
            dialog.MergeLinesButton.PerformClick();
            Assert.Equal(["Привіт, це Лена.", "Добрий день."], script.Lines.Select(l => l.Text));
            Assert.Equal((0.1, 1.0), (script.Lines[0].Start, script.Lines[0].End));
            Assert.Equal(0, dialog.PickedLine);
            AssertGridShowsScript(dialog);

            // Taken away: the line after it is picked
            dialog.DeleteLineButton.PerformClick();
            Assert.Equal(["Добрий день."], script.Lines.Select(l => l.Text));
            Assert.Equal(0, dialog.PickedLine);
            Assert.False(dialog.MergeLinesButton.Enabled); // the last line has none after it
            AssertGridShowsScript(dialog);

            // And back, every step, the last change first
            Assert.True(dialog.UndoLinesButton.Enabled);
            dialog.UndoLinesButton.PerformClick();
            Assert.Equal(["Привіт, це Лена.", "Добрий день."], dialog.Script!.Lines.Select(l => l.Text)); // the line that was taken away is back
            AssertGridShowsScript(dialog);
            dialog.UndoLinesButton.PerformClick();
            Assert.Equal(["Привіт,", "це Лена.", "Добрий день."], dialog.Script.Lines.Select(l => l.Text)); // the join is taken back
            AssertGridShowsScript(dialog);
            dialog.UndoLinesButton.PerformClick();
            AssertGridShowsScript(dialog); // and the cut

            Assert.Equal(["Привіт, це Лена.", "Добрий день."], dialog.Script.Lines.Select(l => l.Text));
            Assert.Equal(dialog.Script.Lines.Select(l => (l.Start, l.End)), [(0.1, 1.0), (1.2, 1.9)]);
            Assert.False(dialog.UndoLinesButton.Enabled); // nothing more to take back
            Assert.Equal(["Привіт, це Лена.", "Добрий день."], Script.Load(dialog.Work.ScriptPath)!.Lines.Select(l => l.Text));
        }, seconds: 180);
    }

    [Fact]
    public void ALineIsCutWhereTheCursorIs_InTheTextThatIsBeingTypedIn()
    {
        var video = Video();
        if (video is null)
            return;

        var (environment, _) = Env();
        using var _ = TestFfmpeg.Use();
        Ui.Run(() => Create(video, environment), async form =>
        {
            var dialog = await HeardDialog((VoiceOverDialog)form);
            Pick(dialog, 0);
            dialog.ScriptGrid.CurrentCell = dialog.ScriptGrid.Rows[0].Cells["Text"];
            Assert.True(dialog.ScriptGrid.BeginEdit(false));
            var editor = Assert.IsAssignableFrom<TextBox>(dialog.ScriptGrid.EditingControl);

            // What was typed is the text of the line (it has not been let go of yet), and it is cut at the cursor
            editor.Text = "один два три чотири";
            editor.SelectionStart = 8; // after "один два"

            dialog.SplitLine();

            Assert.Equal(["один два", "три чотири", "Добрий день."], dialog.Script!.Lines.Select(l => l.Text));
            Assert.Equal(0.1 + 0.9 * 7.0 / 16, dialog.Script.Lines[0].End, 6); // 7 of the 16 letters are before the cursor
            AssertGridShowsScript(dialog);
            Assert.Equal(1, dialog.PickedLine);
        }, seconds: 180);
    }

    [Fact]
    public void ALineWithATranslation_IsCutInTheBoxTheCursorIsIn_AndTheOtherIsCutAtTheSameShare()
    {
        var video = Video();
        if (video is null)
            return;

        var (environment, _) = Env();
        using var _ = TestFfmpeg.Use();
        Ui.Run(() => Create(video, environment), async form =>
        {
            var dialog = await HeardDialog((VoiceOverDialog)form);
            Type(dialog, 0, "Text", "Так. Ні.");
            Type(dialog, 0, "Spoken", "Yes. No.");
            Pick(dialog, 0);
            dialog.ScriptGrid.CurrentCell = dialog.ScriptGrid.Rows[0].Cells["Spoken"];
            Assert.True(dialog.ScriptGrid.BeginEdit(false));
            ((TextBox)dialog.ScriptGrid.EditingControl!).SelectionStart = 4; // after "Yes."

            dialog.SplitLine();

            Assert.Equal(["Yes.", "No.", ""], dialog.Script!.Lines.Select(l => l.Spoken));
            Assert.Equal(["Так.", "Ні.", "Добрий день."], dialog.Script.Lines.Select(l => l.Text));
            AssertGridShowsScript(dialog);
        }, seconds: 180);
    }

    [Fact]
    public void ALineAddedAfterThePickedOne_IsPickedWithTheCursorInIt_AndInsertAndDeleteAreKeysOfTheScript()
    {
        var video = Video();
        if (video is null)
            return;

        var (environment, _) = Env();
        using var _ = TestFfmpeg.Use();
        Ui.Run(() => Create(video, environment), async form =>
        {
            var dialog = await HeardDialog((VoiceOverDialog)form);
            var script = dialog.Script!;
            Pick(dialog, 0);

            dialog.AddLineButton.PerformClick();

            Assert.Equal(3, script.Lines.Count);
            Assert.Equal(["Привіт, це Лена.", "", "Добрий день."], script.Lines.Select(l => l.Text)); // after the picked line, where its time says
            Assert.Equal((0.1, 2.0), (script.Lines[1].Start, script.Lines[1].End)); // no room in the 2 second video after the first line: laid back over it, not before it
            Assert.Equal(1, dialog.PickedLine);
            Assert.Equal("Text", dialog.ScriptGrid.CurrentCell!.OwningColumn!.Name); // the cursor is where the words are typed
            Assert.Equal(0, script.Lines[1].Speaker); // the speaker of the line it follows
            AssertGridShowsScript(dialog);

            // The keys: not while a cell is typed in (there they are the keys of the text), then they are the keys of the script
            dialog.ActiveControl = dialog.ScriptGrid;
            Assert.True(dialog.ScriptGrid.BeginEdit(false));
            Assert.True(dialog.ScriptGrid.IsCurrentCellInEditMode);
            Assert.False(PressKey(dialog, Keys.Delete));
            Assert.False(PressKey(dialog, Keys.Insert));
            Assert.Equal(3, script.Lines.Count);

            dialog.ScriptGrid.CurrentCell = dialog.ScriptGrid.Rows[1].Cells["Play"]; // a cell that is not typed in
            Assert.False(dialog.ScriptGrid.IsCurrentCellInEditMode);
            Assert.True(PressKey(dialog, Keys.Insert));
            Assert.Equal(4, script.Lines.Count);
            dialog.ScriptGrid.CurrentCell = dialog.ScriptGrid.Rows[dialog.PickedLine].Cells["Play"];
            Assert.True(PressKey(dialog, Keys.Delete));
            Assert.Equal(3, script.Lines.Count);
            dialog.ScriptGrid.CurrentCell = dialog.ScriptGrid.Rows[0].Cells["Play"];
            Assert.True(PressKey(dialog, Keys.Control | Keys.Enter)); // cut in the middle
            Assert.Equal(4, script.Lines.Count);
            Assert.True(PressCtrlZ(dialog) || dialog.UndoCorrection());
            AssertGridShowsScript(dialog);

            // Another control has the keyboard: the keys are not taken
            dialog.ActiveControl = dialog.NamesGrid;
            Assert.False(PressKey(dialog, Keys.Insert));
        }, seconds: 180);
    }

    [Fact]
    public void TheButtonsOfTheLines_AreOnlyEnabledWhereTheyCanWork()
    {
        var video = Video();
        if (video is null)
            return;

        var (environment, _) = Env();
        using var _ = TestFfmpeg.Use();
        Ui.Run(() => Create(null, environment), async form =>
        {
            var dialog = (VoiceOverDialog)form;
            Assert.True(await Ui.Until(() => dialog.StatusText == VoiceOverStrings.StatusPickVideo, 10000), dialog.StatusText);
            // No video: nothing to write lines for
            Assert.All(new[] { dialog.AddLineButton, dialog.SplitLineButton, dialog.MergeLinesButton, dialog.DeleteLineButton, dialog.ImportSubtitlesButton, dialog.UndoLinesButton }, b => Assert.False(b.Enabled));

            await dialog.OpenVideoAsync(video);

            // A video and no script: lines can be added, or taken from subtitles; nothing is picked to cut
            Assert.True(dialog.AddLineButton.Enabled);
            Assert.True(dialog.ImportSubtitlesButton.Enabled);
            Assert.All(new[] { dialog.SplitLineButton, dialog.MergeLinesButton, dialog.DeleteLineButton, dialog.UndoLinesButton }, b => Assert.False(b.Enabled));

            Assert.True(await dialog.ListenAsync());
            Pick(dialog, 0);
            Assert.All(new[] { dialog.AddLineButton, dialog.SplitLineButton, dialog.MergeLinesButton, dialog.DeleteLineButton, dialog.ImportSubtitlesButton }, b => Assert.True(b.Enabled));
            Pick(dialog, 1);
            Assert.False(dialog.MergeLinesButton.Enabled); // the last line has none after it
            Assert.True(dialog.DeleteLineButton.Enabled);
        }, seconds: 180);
    }

    [Fact]
    public void TheRightButtonMenu_HasTheSameThingsAsTheButtons_AndThemeDoesNotMatter()
    {
        var video = Video();
        if (video is null)
            return;

        var (environment, _) = Env();
        using var _ = TestFfmpeg.Use();
        Ui.Run(() => Create(video, environment, dark: true), async form =>
        {
            var dialog = await HeardDialog((VoiceOverDialog)form);
            var menu = Assert.IsType<ContextMenuStrip>(dialog.ScriptGrid.ContextMenuStrip);

            Assert.Equal([VoiceOverStrings.AddLine, VoiceOverStrings.SplitLine, VoiceOverStrings.MergeLines, VoiceOverStrings.DeleteLine, VoiceOverStrings.ClearLines, VoiceOverStrings.MenuSpeaker, VoiceOverStrings.LineTimes, VoiceOverStrings.PasteText, VoiceOverStrings.ImportSubtitles, VoiceOverStrings.FromVideo],
                menu.Items.OfType<ToolStripMenuItem>().Select(i => i.Text));
            Assert.Equal(VoiceOverStrings.AddLine + Environment.NewLine + VoiceOverStrings.HintAddLine, ToolTipOf(dialog, dialog.AddLineButton)); // a button that is only a picture says what it is first

            // Its items work on the picked line
            Pick(dialog, 0);
            menu.Items.OfType<ToolStripMenuItem>().First(i => i.Text == VoiceOverStrings.DeleteLine).PerformClick();
            Assert.Equal(["Добрий день."], dialog.Script!.Lines.Select(l => l.Text));
            menu.Items.OfType<ToolStripMenuItem>().First(i => i.Text == VoiceOverStrings.AddLine).PerformClick();
            Assert.Equal(2, dialog.Script.Lines.Count);
            AssertGridShowsScript(dialog);
        }, seconds: 180);
    }

    private static string? ToolTipOf(VoiceOverDialog dialog, Control control)
    {
        var field = typeof(VoiceOverDialog).GetField("_toolTip", BindingFlags.Instance | BindingFlags.NonPublic)!;
        return ((ToolTip)field.GetValue(dialog)!).GetToolTip(control);
    }

    // ── Subtitles ───────────────────────────────────────────────────────────

    private string WriteSubtitles(string name, string content, Encoding? encoding = null)
    {
        var path = _folder.File(name);
        File.WriteAllText(path, content, encoding ?? new UTF8Encoding(false));
        return path;
    }

    [Fact]
    public void Subtitles_BecomeTheLinesOfAVideoWithNoSound_WithTheirTimesAndTheLanguageTheyAreIn()
    {
        var video = SilentVideo(seconds: 12);
        if (video is null)
            return;

        var file = WriteSubtitles("talk.srt", "1\r\n00:00:01,000 --> 00:00:03,500\r\nДобрий день.\r\n\r\n2\r\n00:00:05,000 --> 00:00:08,000\r\n<i>Як ваші справи?</i>\r\n- Дякую, добре.\r\n");
        var (environment, doubles) = Env();
        using var _ = TestFfmpeg.Use();
        Ui.Run(() => Create(video, environment), async form =>
        {
            var dialog = (VoiceOverDialog)form;
            await Opened(dialog);
            string? asked = null;
            dialog.AskSubtitlesToImport = (title, filter, folder) =>
            {
                asked = filter;
                return file;
            };

            // The dash of the second cue says that another person speaks: the window asks whether to make them the speakers (here: no, the lines stay as the file has them)
            var questions = new List<string>();
            dialog.AskYesNo = question =>
            {
                questions.Add(question);
                return false;
            };

            Assert.True(dialog.ImportSubtitles());

            Assert.Equal([string.Format(VoiceOverStrings.ConfirmSpeakersFormat, 2, string.Join(", ", string.Format(VoiceOverStrings.SpeakerLabelFormat, 1), string.Format(VoiceOverStrings.SpeakerLabelFormat, 2)))], questions);
            Assert.Contains("*.srt;*.vtt", asked);
            Assert.Equal(["Добрий день.", "Як ваші справи? Дякую, добре."], dialog.Script!.Lines.Select(l => l.Text));
            Assert.Equal([(1.0, 3.5), (5.0, 8.0)], dialog.Script.Lines.Select(l => (l.Start, l.End)));
            Assert.Equal("uk", dialog.Script.Language); // told from the letters: the language of the video was left to be found out
            AssertGridShowsScript(dialog);
            Assert.Equal(string.Format(VoiceOverStrings.StatusImportedFormat, 2, PhotoLiker.Video.SpeechLanguages.Describe("uk")), dialog.StatusText);
            Assert.Equal(["Добрий день.", "Як ваші справи? Дякую, добре."], Script.Load(dialog.Work!.ScriptPath)!.Lines.Select(l => l.Text));

            // The voice says them where their times are
            Assert.True(await dialog.VoiceAsync(), dialog.StatusText);
            Assert.Equal(2, doubles.Voices.Said.Count);
            Assert.Contains("Добрий день.", File.ReadAllText(dialog.Work.SubtitlesPath));

            dialog.UndoLinesButton.PerformClick();
            Assert.Empty(dialog.Script.Lines); // the script there was (none) is back
            Assert.Empty(dialog.ScriptGrid.Rows);
        }, seconds: 180);
    }

    [Fact]
    public void Subtitles_TakenWhenThereAreLines_AreAskedAbout_AndTheOldLinesAndTheirSpeakersComeBackWithUndo()
    {
        var video = Video();
        if (video is null)
            return;

        var file = WriteSubtitles("new.vtt", "WEBVTT\n\n00:00.500 --> 00:02.000\nOne.\n\n00:03.000 --> 00:04.000\nTwo.\n");
        var (environment, _) = Env();
        using var _ = TestFfmpeg.Use();
        Ui.Run(() => Create(video, environment), async form =>
        {
            var dialog = await HeardDialog((VoiceOverDialog)form);
            var name = Ui.Controls<TextBox>(dialog.SpeakersPanel).First(t => t.Name == "SpeakerName0");
            name.Text = "Olena";
            dialog.AskSubtitlesToImport = (_, _, _) => file;
            var questions = new List<string>();
            var answer = false;
            dialog.AskYesNo = question =>
            {
                questions.Add(question);
                return answer;
            };

            Assert.False(dialog.ImportSubtitles()); // "no"
            Assert.Equal([string.Format(VoiceOverStrings.ConfirmImportFormat, 2, 2)], questions);
            Assert.Equal(["Привіт, це Лена.", "Добрий день."], dialog.Script!.Lines.Select(l => l.Text)); // nothing changed

            answer = true;
            Assert.True(dialog.ImportSubtitles());
            Assert.Equal(["One.", "Two."], dialog.Script.Lines.Select(l => l.Text));
            Assert.Equal("en", dialog.Script.Language);
            Assert.Equal("Olena", dialog.Script.Speakers[0].Name); // the speakers are kept
            AssertGridShowsScript(dialog);

            Assert.True(dialog.UndoCorrection());
            Assert.Equal(["Привіт, це Лена.", "Добрий день."], dialog.Script.Lines.Select(l => l.Text));
            Assert.Equal("uk", dialog.Script.Language);
            AssertGridShowsScript(dialog);
        }, seconds: 180);
    }

    [Fact]
    public void AFileOfSubtitles_InAnOldCodePage_IsReadByTheLanguageThePersonSaid()
    {
        var video = SilentVideo();
        if (video is null)
            return;

        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        var file = WriteSubtitles("old.srt", "1\r\n00:00:00,500 --> 00:00:01,500\r\nПривіт, світе\r\n", Encoding.GetEncoding(1251));
        var (environment, _) = Env();
        using var _ = TestFfmpeg.Use();
        Ui.Run(() => Create(video, environment, settings: new VoiceOverSettings { Engine = "tone", FilmCraftPath = FakeProgram(), SourceLanguage = "uk" }), async form =>
        {
            var dialog = (VoiceOverDialog)form;
            await Opened(dialog);
            dialog.AskSubtitlesToImport = (_, _, _) => file;

            Assert.True(dialog.ImportSubtitles());

            Assert.Equal(["Привіт, світе"], dialog.Script!.Lines.Select(l => l.Text));
            Assert.Equal("uk", dialog.Script.Language); // the language of the video, as the person said it
        }, seconds: 120);
    }

    [Fact]
    public void AFileThatHasNoSubtitles_SaysSo_AndChangesNothing_AndNoFilePickedIsNoChange()
    {
        var video = Video();
        if (video is null)
            return;

        var file = WriteSubtitles("none.srt", "this is not a file of subtitles\r\n");
        var (environment, _) = Env();
        using var _ = TestFfmpeg.Use();
        Ui.Run(() => Create(video, environment), async form =>
        {
            var dialog = await HeardDialog((VoiceOverDialog)form);
            dialog.AskYesNo = _ => throw new InvalidOperationException("nothing is asked about a file that has no subtitles");

            dialog.AskSubtitlesToImport = (_, _, _) => file;
            Assert.False(dialog.ImportSubtitles());
            Assert.Equal(VoiceOverStrings.StatusImportNone, dialog.StatusText);
            Assert.Equal(["Привіт, це Лена.", "Добрий день."], dialog.Script!.Lines.Select(l => l.Text));

            dialog.AskSubtitlesToImport = (_, _, _) => null; // the window was closed
            Assert.False(dialog.ImportSubtitles());
            dialog.AskSubtitlesToImport = (_, _, _) => _folder.File("gone.srt");
            Assert.False(dialog.ImportSubtitles()); // a file that is not there
            Assert.Equal(["Привіт, це Лена.", "Добрий день."], dialog.Script.Lines.Select(l => l.Text));
            Assert.False(dialog.UndoLinesButton.Enabled); // nothing was changed, so nothing is kept to be taken back
        }, seconds: 180);
    }

    // ── Hearing again does not throw the script away without asking ─────────

    [Fact]
    public void HearAgain_AsksBeforeItReplacesALineThatIsThere_AndNoMeansNoHearing()
    {
        var video = Video();
        if (video is null)
            return;

        var (environment, doubles) = Env();
        using var _ = TestFfmpeg.Use();
        Ui.Run(() => Create(video, environment), async form =>
        {
            var dialog = await HeardDialog((VoiceOverDialog)form);
            Type(dialog, 0, "Text", "My own words.");
            var questions = new List<string>();
            var answer = false;
            dialog.AskYesNo = question =>
            {
                questions.Add(question);
                return answer;
            };

            dialog.ListenButton.PerformClick();
            Assert.Equal([string.Format(VoiceOverStrings.ConfirmHearAgainFormat, 2)], questions);
            await Task.Delay(300);
            Assert.Equal(1, doubles.Recognizer.Calls);
            Assert.Equal("My own words.", dialog.Script!.Lines[0].Text);

            answer = true;
            dialog.ListenButton.PerformClick();
            Assert.True(await Ui.Until(() => doubles.Recognizer.Calls == 2 && !dialog.IsRunning, 60000), dialog.StatusText);
            Assert.Equal("Привіт, це Лена.", dialog.Script.Lines[0].Text);
        }, seconds: 180);
    }

    [Fact]
    public void HearingTheFirstTime_AsksNothing()
    {
        var video = Video();
        if (video is null)
            return;

        var (environment, doubles) = Env();
        using var _ = TestFfmpeg.Use();
        Ui.Run(() => Create(video, environment), async form =>
        {
            var dialog = (VoiceOverDialog)form;
            await Opened(dialog);
            dialog.AskYesNo = _ => throw new InvalidOperationException("there is nothing to lose");

            dialog.ListenButton.PerformClick();

            Assert.True(await Ui.Until(() => doubles.Recognizer.Calls == 1 && !dialog.IsRunning, 60000), dialog.StatusText);
            Assert.Equal(2, dialog.Script!.Lines.Count);
        }, seconds: 180);
    }

}

/// <summary>The words of the Computer voice window: each one is in the English file and in the Ukrainian one, with the same {0} places, so a text that is asked for is never shown as a name in brackets.</summary>
public sealed class VoiceOverStringsTests
{
    private static IEnumerable<string> Names() =>
        typeof(VoiceOverStrings).GetProperties(BindingFlags.Public | BindingFlags.Static).Select(property => $"{nameof(VoiceOverStrings)}.{property.Name}")
            .Concat([$"{nameof(ToolModelStrings)}.{nameof(ToolModelStrings.VoiceOverFeature)}", $"{nameof(ToolModelStrings)}.{nameof(ToolModelStrings.VoiceOverSpeechFeature)}"]);

    [Fact]
    public void EveryText_IsInEnglish_AndInUkrainian_WithTheSamePlaceholders()
    {
        var ukrainian = AppLanguage.Find("ua");
        Assert.Equal("Розпізнати звук", ukrainian.Resolve("VoiceOverStrings.Listen")); // the file of the repository was found
        var report = ukrainian.Check();
        var names = Names().ToList();
        Assert.True(names.Count > 100);

        foreach (var name in names)
        {
            Assert.True(AppLanguage.EnglishTexts.ContainsKey(name), $"{name} is not in the English file");
            Assert.DoesNotContain(name, report.Missing);
            Assert.DoesNotContain(name, report.WrongPlaceholders);
            Assert.False(string.IsNullOrWhiteSpace(AppLanguage.EnglishTexts[name]), name);
        }
    }

    [Fact]
    public void ANameInTheFiles_ThatNoClassAsksFor_IsNotLeftBehind()
    {
        var asked = typeof(VoiceOverStrings).GetProperties(BindingFlags.Public | BindingFlags.Static).Select(property => property.Name).ToHashSet();
        var inFile = AppLanguage.EnglishTexts.Keys.Where(name => name.StartsWith("VoiceOverStrings.", StringComparison.Ordinal)).Select(name => name["VoiceOverStrings.".Length..]);
        var unused = inFile.Where(name => !asked.Contains(name)).ToList();

        Assert.True(unused.Count == 0, "Not asked for by VoiceOverStrings: " + string.Join(", ", unused));
    }

    [Fact]
    public void TheTextsOfTheClass_AreTheWordsOfTheFile_NotNamesInBrackets()
    {
        foreach (var property in typeof(VoiceOverStrings).GetProperties(BindingFlags.Public | BindingFlags.Static))
            Assert.DoesNotContain("[", (string)property.GetValue(null)!, StringComparison.Ordinal);
    }

    [Fact]
    public void ThePlainTexts_AreNotLostInTheirFormats()
    {
        // A text that is a format string is told apart by its name: the ones that take no number do not have {0}
        foreach (var property in typeof(VoiceOverStrings).GetProperties(BindingFlags.Public | BindingFlags.Static))
        {
            var text = (string)property.GetValue(null)!;
            if (!property.Name.EndsWith("Format", StringComparison.Ordinal) && property.Name != "StatusError")
                Assert.DoesNotContain("{0}", text, StringComparison.Ordinal);
        }
    }
}
