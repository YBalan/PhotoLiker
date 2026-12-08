using System.Net;
using System.Reflection;
using System.Text.Json.Nodes;
using PhotoLiker.Manuscripts.Cloud;
using PhotoLiker.VoiceOver;

namespace PhotoLikerUI.Tests;

/// <summary>The live voice service of OpenAI, pretended: each connection says the script it is given, with a third of a second of tone. Nothing leaves the computer.</summary>
internal sealed class StandInLiveVoice
{
    private readonly object _lock = new();

    /// <summary>The model each connection was made for, in order, and the key it was made with.</summary>
    public List<(string Model, string Key)> Opened { get; } = [];

    /// <summary>The scripts that were asked to be said, in order.</summary>
    public List<string> Scripts { get; } = [];

    public Task<ILiveConnection> Open(Uri address, string apiKey, CancellationToken cancellationToken)
    {
        lock (_lock)
            Opened.Add((address.Query["?model=".Length..], apiKey));
        return Task.FromResult<ILiveConnection>(new Connection(this));
    }

    private sealed class Connection(StandInLiveVoice service) : ILiveConnection
    {
        private readonly Queue<string> _answers = new();

        public Task SendAsync(string message, CancellationToken cancellationToken)
        {
            var sent = JsonNode.Parse(message)!;
            if ((string?)sent["type"] != "conversation.item.create")
                return Task.CompletedTask;

            var script = (string)JsonNode.Parse((string)sent["item"]!["content"]![0]!["text"]!)!["script"]!;
            lock (service._lock)
                service.Scripts.Add(script);

            var tone = new byte[16000];
            for (var i = 0; i < tone.Length / 2; i++)
                BitConverter.TryWriteBytes(tone.AsSpan(i * 2), (short)(12000 * Math.Sin(2 * Math.PI * 220 * i / 24000.0)));
            _answers.Enqueue(new JsonObject { ["type"] = "response.output_audio.delta", ["delta"] = Convert.ToBase64String(tone) }.ToJsonString());
            _answers.Enqueue(new JsonObject { ["type"] = "response.output_audio_transcript.done", ["transcript"] = script }.ToJsonString());
            _answers.Enqueue("""{"type":"response.done","response":{"status":"completed"}}""");
            return Task.CompletedTask;
        }

        public Task<string?> ReceiveAsync(CancellationToken cancellationToken) => Task.FromResult(_answers.Count > 0 ? _answers.Dequeue() : null);

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}

// ── The models of OpenAI and Gemini: the boxes where one is picked or typed ──
public sealed partial class VoiceOverDialogTests
{
    private const int PiperChoice = 0, OpenAiChoice = 3, GeminiChoice = 4;

    // What the keyboard does in a box, without a window that has the keyboard (a build machine may not give it): Enter, or leaving the box
    private static void Raise(Control control, string method, EventArgs e) =>
        typeof(Control).GetMethod(method, BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(control, [e]);

    private static void TypeAndEnter(ComboBox box, string text)
    {
        box.Text = text;
        Raise(box, "OnKeyDown", new KeyEventArgs(Keys.Enter));
    }

    private static string[] Names(ComboBox box) => [.. box.Items.Cast<object>().Select(item => item.ToString()!)];

    [Fact]
    public void TheModelBoxes_AreThereOnlyForAService_StartWithTheProgramsOwnModel_AndWhatIsTypedIsKeptBetweenTwoUses()
    {
        var (environment, _) = Env();
        using var _ = TestFfmpeg.Use();
        Ui.Run(() => Create(null, environment), async form =>
        {
            var dialog = (VoiceOverDialog)form;
            Assert.False(dialog.VoiceModelCombo.Visible);
            Assert.False(dialog.HearModelCombo.Visible);

            dialog.EngineCombo.SelectedIndex = OpenAiChoice;
            Assert.True(dialog.VoiceModelCombo.Visible);
            Assert.Equal("gpt-realtime-2.1-mini", dialog.VoiceModelCombo.Text);
            Assert.Equal(["gpt-realtime-2.1-mini", "gpt-realtime-2.1"], Names(dialog.VoiceModelCombo));
            Assert.False(dialog.HearModelCombo.Visible); // the words are heard on this computer

            // Under the choice it belongs to, and the rows after it keep their order
            int Top(Control control) => control.PointToScreen(Point.Empty).Y;
            Assert.True(Top(dialog.EngineCombo) < Top(dialog.VoiceModelCombo), "the model is under the voice choice");
            Assert.True(Top(dialog.VoiceModelCombo) < Top(dialog.JoinLinesCheck), "then the lines said in one go");
            Assert.True(Top(dialog.JoinLinesCheck) < Top(dialog.VoiceButton), "then the button that makes the voice");

            dialog.EngineCombo.SelectedIndex = GeminiChoice;
            Assert.Equal("gemini-3.8-flash-tts", dialog.VoiceModelCombo.Text);
            dialog.HearWithCombo.SelectedIndex = 1;
            Assert.True(dialog.HearModelCombo.Visible);
            Assert.Equal("whisper-1", dialog.HearModelCombo.Text);
            dialog.HearWithCombo.SelectedIndex = 2;
            Assert.Equal("gemini-3.5-transcribe", dialog.HearModelCombo.Text);
            dialog.HearWithCombo.SelectedIndex = 0;
            Assert.False(dialog.HearModelCombo.Visible);

            // A name that is typed is kept when the box is left, and is there again when its service is picked again
            dialog.EngineCombo.SelectedIndex = OpenAiChoice;
            dialog.VoiceModelCombo.Text = " gpt-realtime-9 ";
            Raise(dialog.VoiceModelCombo, "OnLeave", EventArgs.Empty);
            Assert.Equal("gpt-realtime-9", dialog.VoiceModelCombo.Text);
            dialog.EngineCombo.SelectedIndex = PiperChoice;
            Assert.False(dialog.VoiceModelCombo.Visible);
            dialog.EngineCombo.SelectedIndex = OpenAiChoice;
            Assert.Equal("gpt-realtime-9", dialog.VoiceModelCombo.Text);

            // What cannot be the name of a model changes nothing
            TypeAndEnter(dialog.VoiceModelCombo, "not a name?");
            Assert.Equal("gpt-realtime-9", dialog.VoiceModelCombo.Text);

            // What is still being typed when the window is closed counts too
            dialog.HearWithCombo.SelectedIndex = 1;
            dialog.HearModelCombo.Text = "whisper-9";
            dialog.CloseButton.PerformClick();
            await Task.CompletedTask;
        });

        var kept = VoiceOverSettings.Load(SettingsFile);
        Assert.Equal("gpt-realtime-9", kept.OpenAiVoiceModel);
        Assert.Equal("whisper-9", kept.OpenAiHearingModel);
        Assert.Equal("", kept.GeminiVoiceModel); // only what the person chose is kept: the program's own choice can change with a new version
        Assert.Equal("", kept.GeminiHearingModel);

        Ui.Run(() => new VoiceOverDialog(null, false, SettingsFile, environment) { AskVideoPath = (_, _, _) => null }, async form =>
        {
            var dialog = (VoiceOverDialog)form;
            Assert.Equal("gpt-realtime-9", dialog.VoiceModelCombo.Text);
            Assert.Equal("whisper-9", dialog.HearModelCombo.Text);
            TypeAndEnter(dialog.VoiceModelCombo, "");
            Assert.Equal("gpt-realtime-2.1-mini", dialog.VoiceModelCombo.Text); // an empty box is the program's own choice again
            dialog.CloseButton.PerformClick();
            await Task.CompletedTask;
        });

        Assert.Equal("", VoiceOverSettings.Load(SettingsFile).OpenAiVoiceModel);
    }

    [Fact]
    public void OpeningTheListOfModels_AsksTheServiceOnce_AndAddsTheModelsThatCanDoIt()
    {
        var internet = new StandInInternet().Answer(HttpStatusCode.OK,
            """{"data":[{"id":"gpt-5"},{"id":"gpt-realtime"},{"id":"gpt-realtime-3"},{"id":"gpt-realtime-2.1-mini"},{"id":"whisper-1"},{"id":"gpt-4o-mini-tts"}]}""");
        var (environment, _) = Env(cloud: internet);
        environment.Ai.Set(AiVendor.OpenAI, "sk-test-openai", "gpt-test");
        using var _ = TestFfmpeg.Use();
        Ui.Run(() => Create(null, environment, settings: new VoiceOverSettings { Engine = "openai" }), async form =>
        {
            var dialog = (VoiceOverDialog)form;
            Assert.Empty(internet.Requests); // nothing is asked until the list is opened

            dialog.VoiceModelCombo.DroppedDown = true;
            Assert.True(await Ui.Until(() => dialog.VoiceModelCombo.Items.Count > 2, 20000), string.Join(", ", Names(dialog.VoiceModelCombo)));
            dialog.VoiceModelCombo.DroppedDown = false;

            // The ones that were there first, then what the service has for saying a text: not the one that answers a line instead of reading it, nor the ones for other work
            Assert.Equal(["gpt-realtime-2.1-mini", "gpt-realtime-2.1", "gpt-4o-mini-tts", "gpt-realtime-3"], Names(dialog.VoiceModelCombo));
            Assert.Equal("gpt-realtime-2.1-mini", dialog.VoiceModelCombo.Text);
            Assert.Equal("https://api.openai.com/v1/models", Assert.Single(internet.Requests).Uri.ToString());

            await dialog.AskModelsAsync(CloudUse.Voice);
            Assert.Single(internet.Requests); // not asked again
        }, seconds: 120);
    }

    [Fact]
    public void ALiveVoiceOfOpenAi_SaysTheLines_AndAnotherModelSaysThemAgain_WithItsOwnVoices()
    {
        var video = Video();
        if (video is null)
            return;

        var live = new StandInLiveVoice();
        var (environment, _) = Env(live: live.Open);
        environment.Ai.Set(AiVendor.OpenAI, "sk-test-openai", "gpt-test");
        using var _ = TestFfmpeg.Use();
        Ui.Run(() => Create(video, environment, settings: new VoiceOverSettings { Engine = "openai", FilmCraftPath = FakeProgram() }), async form =>
        {
            var dialog = await HeardDialog((VoiceOverDialog)form);
            string[] Offered() => Names(Ui.Controls<ComboBox>(dialog.SpeakersPanel).First(c => c.Name == "SpeakerVoice0"));

            Assert.Contains(Offered(), name => name.Contains("Marin"));
            Assert.DoesNotContain(Offered(), name => name.Contains("Fable"));

            Assert.True(await dialog.VoiceAsync(), dialog.StatusText);
            Assert.Equal([("gpt-realtime-2.1-mini", "sk-test-openai"), ("gpt-realtime-2.1-mini", "sk-test-openai")], live.Opened);
            Assert.Equal(["Привіт, це Лена.", "Добрий день."], live.Scripts);
            Assert.True(File.Exists(dialog.Work!.VoicePath));

            Assert.True(await dialog.VoiceAsync(), dialog.StatusText);
            Assert.Equal(2, live.Opened.Count); // the lines that were said are not asked for again

            TypeAndEnter(dialog.VoiceModelCombo, "gpt-realtime-2.1");
            Assert.True(await Ui.Until(() => !dialog.IsRunning, 30000), dialog.StatusText);
            Assert.True(await dialog.VoiceAsync(), dialog.StatusText);
            Assert.Equal(4, live.Opened.Count); // another model says them differently
            Assert.All(live.Opened.Skip(2), opened => Assert.Equal("gpt-realtime-2.1", opened.Model));

            // A model that is asked for a file has the voices the live ones have not
            TypeAndEnter(dialog.VoiceModelCombo, "gpt-4o-mini-tts");
            Assert.Contains(Offered(), name => name.Contains("Fable"));
            Assert.DoesNotContain(Offered(), name => name.Contains("Marin"));
        }, seconds: 180);
    }

    [Fact]
    public void Hear_AsksTheModelThatIsInTheModelBox()
    {
        var video = Video();
        if (video is null)
            return;

        var internet = new StandInInternet().Answer(HttpStatusCode.OK, OpenAiHeard);
        var (environment, _) = Env(cloud: internet);
        environment.Ai.Set(AiVendor.OpenAI, "sk-test-openai", "gpt-test");
        using var _ = TestFfmpeg.Use();
        Ui.Run(() => Create(video, environment, settings: new VoiceOverSettings { Engine = "tone", FilmCraftPath = FakeProgram(), HearWith = HearingService.OpenAi }), async form =>
        {
            var dialog = (VoiceOverDialog)form;
            await Opened(dialog);
            TypeAndEnter(dialog.HearModelCombo, "whisper-9");

            Assert.True(await dialog.ListenAsync(), dialog.StatusText);

            var body = Assert.Single(internet.Requests).Body;
            Assert.Contains("whisper-9", body);
            Assert.DoesNotContain("whisper-1", body);
        }, seconds: 180);
    }
}
