using System.Diagnostics;
using System.Globalization;
using System.Text.Json.Nodes;
using System.Threading.Channels;

namespace PhotoLiker.VoiceOver.Tests;

/// <summary>An MCP server in memory: every line the client sends is answered by <c>answer</c> (a method and its parameters in, the result out), and the calls are kept.</summary>
internal sealed class FakeServer(Func<string, JsonNode?, JsonNode?> answer) : IMcpChannel
{
    private readonly Channel<string?> _lines = Channel.CreateUnbounded<string?>();

    public List<(string Method, JsonNode? Params)> Calls { get; } = [];

    public List<string> Notifications { get; } = [];

    /// <summary>Lines the server writes before it answers anything (a log line, a progress report).</summary>
    public List<string> Extra { get; } = [];

    public bool Closed { get; private set; }

    public Task SendAsync(string line, CancellationToken cancellationToken)
    {
        var message = JsonNode.Parse(line)!;
        if (message["method"] is null)
            return Task.CompletedTask; // the client's answer to a request of the server (a ping)

        var method = message["method"]!.GetValue<string>();
        if (message["id"] is null)
        {
            Notifications.Add(method);
            return Task.CompletedTask;
        }

        Calls.Add((method, message["params"]));
        foreach (var extra in Extra)
            _lines.Writer.TryWrite(extra);
        JsonNode? result;
        try
        {
            result = answer(method, message["params"]);
        }
        catch (InvalidOperationException ex)
        {
            _lines.Writer.TryWrite(new JsonObject { ["jsonrpc"] = "2.0", ["id"] = message["id"]!.DeepClone(), ["error"] = new JsonObject { ["code"] = -32602, ["message"] = ex.Message } }.ToJsonString());
            return Task.CompletedTask;
        }

        _lines.Writer.TryWrite(new JsonObject { ["jsonrpc"] = "2.0", ["id"] = message["id"]!.DeepClone(), ["result"] = result }.ToJsonString());
        return Task.CompletedTask;
    }

    public async Task<string?> ReceiveAsync(CancellationToken cancellationToken) => await _lines.Reader.ReadAsync(cancellationToken);

    public void Hang() => Extra.Clear();

    public void Dispose() => Closed = true;

    /// <summary>The server ends (the program was stopped).</summary>
    public void End() => _lines.Writer.TryWrite(null);

    public static JsonNode Text(string text, bool error = false) => new JsonObject { ["content"] = new JsonArray(new JsonObject { ["type"] = "text", ["text"] = text }), ["isError"] = error };
}

public class McpClientTests
{
    private static JsonNode? Handshake(string method, JsonNode? p) => method == "initialize"
        ? new JsonObject { ["protocolVersion"] = "2025-06-18", ["serverInfo"] = new JsonObject { ["name"] = "filmcraft", ["version"] = "0.21.0" } }
        : FakeServer.Text("{\"answer\":42}");

    [Fact]
    public async Task The_handshake_names_the_protocol_and_the_client_and_ends_with_a_notification()
    {
        var server = new FakeServer(Handshake);
        using var client = new McpClient(server);

        await client.InitializeAsync(CancellationToken.None);

        Assert.Equal("filmcraft", client.ServerName);
        var (method, parameters) = Assert.Single(server.Calls);
        Assert.Equal("initialize", method);
        Assert.Equal("2025-06-18", parameters!["protocolVersion"]!.GetValue<string>());
        Assert.Equal("PhotoLiker", parameters["clientInfo"]!["name"]!.GetValue<string>());
        Assert.Equal(["notifications/initialized"], server.Notifications);
    }

    [Fact]
    public async Task A_tool_is_called_by_name_with_its_arguments_and_its_text_comes_back()
    {
        var server = new FakeServer(Handshake);
        using var client = new McpClient(server);

        var result = await client.CallToolAsync("project_inspect", new JsonObject { ["a"] = 1 }, null, CancellationToken.None);

        Assert.False(result.IsError);
        Assert.Equal("{\"answer\":42}", result.Text);
        Assert.Equal(42, result.Json!["answer"]!.GetValue<int>());
        var (method, parameters) = Assert.Single(server.Calls);
        Assert.Equal("tools/call", method);
        Assert.Equal("project_inspect", parameters!["name"]!.GetValue<string>());
        Assert.Equal(1, parameters["arguments"]!["a"]!.GetValue<int>());
        Assert.Null(parameters["_meta"]); // no progress asked for, no token sent
    }

    [Fact]
    public async Task Lines_that_are_not_the_answer_are_passed_by_and_progress_is_heard()
    {
        var server = new FakeServer(Handshake);
        server.Extra.Add("a line of the server's own log, not JSON");
        server.Extra.Add("{\"jsonrpc\":\"2.0\",\"method\":\"notifications/progress\",\"params\":{\"progressToken\":\"p1\",\"progress\":30,\"total\":120}}");
        server.Extra.Add("{\"jsonrpc\":\"2.0\",\"id\":99,\"method\":\"ping\"}");
        var seen = new List<double>();
        using var client = new McpClient(server);

        var result = await client.CallToolAsync("command_run", new JsonObject(), new Progress<double>(seen.Add), CancellationToken.None);
        await Task.Delay(50);

        Assert.Equal("{\"answer\":42}", result.Text);
        Assert.Equal([0.25], seen);
        Assert.Equal("p1", server.Calls[0].Params!["_meta"]!["progressToken"]!.GetValue<string>());
    }

    [Fact]
    public async Task A_tool_that_says_it_failed_is_an_error_result_and_a_command_that_fails_is_an_exception_with_its_words()
    {
        var server = new FakeServer((m, p) => FakeServer.Text("no such track A9", error: true));
        using var client = new McpClient(server);

        Assert.True((await client.CallToolAsync("command_run", new JsonObject(), null, CancellationToken.None)).IsError);
        var failure = await Assert.ThrowsAsync<VoiceOverException>(() => client.CommandAsync("timeline.setTrack", new JsonObject { ["track"] = "A9" }, null, CancellationToken.None));

        Assert.Equal(VoiceOverFailure.FilmCraftFailed, failure.Reason);
        Assert.Contains("timeline.setTrack", failure.Message);
        Assert.Contains("no such track A9", failure.Message);
    }

    [Fact]
    public async Task An_error_of_the_protocol_is_an_exception_and_a_server_that_goes_is_one_too()
    {
        var server = new FakeServer((m, p) => throw new InvalidOperationException("unknown argument \"filtr\""));
        using var client = new McpClient(server);

        var refused = await Assert.ThrowsAsync<VoiceOverException>(() => client.CallToolAsync("command_list", new JsonObject(), null, CancellationToken.None));
        Assert.Contains("unknown argument", refused.Message);

        var gone = new FakeServer((m, p) => null);
        gone.End();
        using var other = new McpClient(gone);
        var ended = await Assert.ThrowsAsync<VoiceOverException>(() => other.CallToolAsync("x", new JsonObject(), null, CancellationToken.None));
        Assert.Equal(VoiceOverFailure.FilmCraftFailed, ended.Reason);
    }

    [Fact]
    public async Task A_stop_while_waiting_tells_the_server_to_cancel_the_call()
    {
        var server = new FakeServer(Handshake);
        using var client = new McpClient(server);
        using var stop = new CancellationTokenSource();
        // The server never answers: the answer is taken out of the queue by a first call that is never read
        var hanging = new FakeServer((m, p) => null);
        using var waiting = new McpClient(new SilentServer(hanging));
        var call = waiting.CallToolAsync("file.exportMedia", new JsonObject(), null, stop.Token);
        await stop.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => call);
        Assert.Contains("notifications/cancelled", hanging.Notifications);
        await Task.CompletedTask;
    }

    /// <summary>A server that takes in what is sent and never answers.</summary>
    private sealed class SilentServer(FakeServer inner) : IMcpChannel
    {
        public Task SendAsync(string line, CancellationToken cancellationToken)
        {
            var message = JsonNode.Parse(line)!;
            if (message["id"] is null)
                inner.Notifications.Add(message["method"]!.GetValue<string>());
            return Task.CompletedTask;
        }

        public async Task<string?> ReceiveAsync(CancellationToken cancellationToken)
        {
            await Task.Delay(Timeout.Infinite, cancellationToken);
            return null;
        }

        public void Dispose()
        {
        }
    }
}

public class FilmCraftMakerTests
{
    private static JsonNode? FilmCraft(string method, JsonNode? p)
    {
        if (method == "initialize")
            return new JsonObject { ["protocolVersion"] = "2025-06-18", ["serverInfo"] = new JsonObject { ["name"] = "filmcraft" } };

        var name = p!["name"]!.GetValue<string>();
        if (name == "media_import")
            return FakeServer.Text("{\"errors\":[],\"items\":[1,2]}");

        var command = p["arguments"]!["id"]!.GetValue<string>();
        if (command == "file.exportMedia")
        {
            var path = p["arguments"]!["params"]!["path"]!.GetValue<string>();
            File.WriteAllText(path, "pretend video");
            return FakeServer.Text("{\"result\":{\"bytes\":13},\"offlineMedia\":[],\"warnings\":[]}");
        }

        if (command == "file.saveAs")
        {
            File.WriteAllText(p["arguments"]!["params"]!["path"]!.GetValue<string>(), "{\"format\":\"filmcraft.project\"}");
            return FakeServer.Text("{\"bytes\":30}");
        }

        return FakeServer.Text("{}");
    }

    private static List<(string Id, JsonNode Params)> Commands(FakeServer server) =>
        [.. server.Calls.Where(c => c.Method == "tools/call" && c.Params!["name"]!.GetValue<string>() == "command_run")
            .Select(c => (c.Params!["arguments"]!["id"]!.GetValue<string>(), c.Params["arguments"]!["params"]!))];

    private static FinalVideoOptions Options(TempFolder folder, Action<FinalVideoOptionsBuilder>? change = null)
    {
        var b = new FinalVideoOptionsBuilder { Video = folder.File("v.mp4"), Voice = folder.File("voice.wav"), Subtitles = folder.File("s.srt"), Output = folder.File("out.mp4") };
        change?.Invoke(b);
        return new FinalVideoOptions
        {
            Video = b.Video,
            Voice = b.Voice,
            Subtitles = b.Subtitles,
            Output = b.Output,
            Language = "uk",
            OriginalGainDb = b.Gain,
            MuteOriginal = b.Mute,
            LoudnessLufs = b.Lufs,
            BurnSubtitles = b.Burn,
        };
    }

    private sealed class FinalVideoOptionsBuilder
    {
        public string Video = "", Voice = "", Output = "";
        public string? Subtitles;
        public double? Gain = -18;
        public bool Mute;
        public double? Lufs = -14;
        public bool Burn = true;
    }

    [Fact]
    public async Task The_video_is_made_by_importing_placing_lowering_the_sound_adding_captions_and_exporting_with_loudness()
    {
        using var folder = new TempFolder();
        var server = new FakeServer(FilmCraft);

        await new FilmCraftMaker(() => server).MakeAsync(Options(folder), null, CancellationToken.None);

        var import = server.Calls.First(c => c.Params?["name"]?.GetValue<string>() == "media_import");
        Assert.Equal([Path.GetFullPath(folder.File("v.mp4")), Path.GetFullPath(folder.File("voice.wav"))], import.Params!["arguments"]!["paths"]!.AsArray().Select(x => x!.GetValue<string>()));

        var commands = Commands(server);
        Assert.Equal(["file.newSequenceFromClip", "timeline.place", "timeline.setTrack", "captions.import", "file.exportMedia"], commands.Select(c => c.Id));
        Assert.Equal(1, commands[0].Params["items"]![0]!.GetValue<int>());
        Assert.Equal(2, commands[1].Params["item"]!.GetValue<int>()); // the voice
        Assert.Equal("new", commands[1].Params["audioTrack"]!.GetValue<string>());
        Assert.False(commands[1].Params["video"]!.GetValue<bool>());
        Assert.Equal("A1", commands[2].Params["track"]!.GetValue<string>());
        Assert.Equal(-18, commands[2].Params["volumeDb"]!.GetValue<double>());
        Assert.Equal("uk", commands[3].Params["language"]!.GetValue<string>());
        var export = commands[4].Params;
        Assert.Equal("h264", export["format"]!.GetValue<string>());
        Assert.True(export["burnCaptions"]!.GetValue<bool>());
        Assert.Equal("srt", export["captionSidecar"]!.GetValue<string>());
        Assert.Equal(-14, export["loudnessLufs"]!.GetValue<double>());
        Assert.Equal("crf", export["bitrateMode"]!.GetValue<string>());
        Assert.Equal(20, export["crf"]!.GetValue<int>());
        Assert.True(export["wait"]!.GetValue<bool>());
        Assert.True(File.Exists(folder.File("out.mp4")));
        Assert.True(server.Closed);
        Assert.Contains("notifications/initialized", server.Notifications);
    }

    private static JsonNode? FilmCraftWithAlternative(string method, JsonNode? p)
    {
        if (method != "initialize" && p!["name"]!.GetValue<string>() == "media_import")
            return FakeServer.Text("{\"errors\":[],\"items\":[1,2,3]}");
        return FilmCraft(method, p);
    }

    [Fact]
    public async Task A_sound_recorded_separately_replaces_the_sound_of_the_video_and_is_the_one_that_is_lowered()
    {
        using var folder = new TempFolder();
        var server = new FakeServer(FilmCraftWithAlternative);
        var options = new FinalVideoOptions
        {
            Video = folder.File("v.mp4"), Voice = folder.File("voice.wav"), AlternativeAudio = folder.File("mic.wav"), Output = folder.File("out.mp4"), OriginalGainDb = -18, Subtitles = folder.File("s.srt"),
        };

        await new FilmCraftMaker(() => server).MakeAsync(options, null, CancellationToken.None);

        var import = server.Calls.First(c => c.Params?["name"]?.GetValue<string>() == "media_import");
        Assert.Equal([Path.GetFullPath(folder.File("v.mp4")), Path.GetFullPath(folder.File("voice.wav")), Path.GetFullPath(folder.File("mic.wav"))], import.Params!["arguments"]!["paths"]!.AsArray().Select(x => x!.GetValue<string>()));
        var commands = Commands(server);
        Assert.Equal(["file.newSequenceFromClip", "timeline.place", "timeline.place", "timeline.setTrack", "timeline.setTrack", "captions.import", "file.exportMedia"], commands.Select(c => c.Id));
        Assert.Equal(3, commands[1].Params["item"]!.GetValue<int>()); // the recorded sound first: the track after the sound of the video
        Assert.Equal(2, commands[2].Params["item"]!.GetValue<int>()); // then the voice, on the next
        Assert.Equal("new", commands[1].Params["audioTrack"]!.GetValue<string>());
        Assert.Equal("new", commands[2].Params["audioTrack"]!.GetValue<string>());
        Assert.Equal("A1", commands[3].Params["track"]!.GetValue<string>()); // the sound of the video is replaced: muted
        Assert.True(commands[3].Params["muted"]!.GetValue<bool>());
        Assert.Equal("A2", commands[4].Params["track"]!.GetValue<string>()); // and the recorded sound is the one that is lowered
        Assert.Equal(-18, commands[4].Params["volumeDb"]!.GetValue<double>());
    }

    [Fact]
    public async Task A_sound_that_is_recorded_separately_can_be_muted_too_and_the_sound_of_the_video_is_not_touched_without_it()
    {
        using var folder = new TempFolder();
        var muted = new FakeServer(FilmCraftWithAlternative);
        var plain = new FakeServer(FilmCraft);

        await new FilmCraftMaker(() => muted).MakeAsync(
            new FinalVideoOptions { Video = folder.File("v.mp4"), Voice = folder.File("voice.wav"), AlternativeAudio = folder.File("mic.wav"), Output = folder.File("out.mp4"), MuteOriginal = true }, null, CancellationToken.None);
        await new FilmCraftMaker(() => plain).MakeAsync(
            new FinalVideoOptions { Video = folder.File("v.mp4"), Voice = folder.File("voice.wav"), AlternativeAudio = "  ", Output = folder.File("out.mp4"), OriginalGainDb = -18 }, null, CancellationToken.None);

        var mutedTracks = Commands(muted).Where(c => c.Id == "timeline.setTrack").Select(c => (c.Params["track"]!.GetValue<string>(), c.Params["muted"]?.GetValue<bool>())).ToList();
        Assert.Equal([("A1", (bool?)true), ("A2", (bool?)true)], mutedTracks); // both are muted: the video's own and the recorded one
        var plainCommands = Commands(plain);
        Assert.Equal(2, plainCommands.Count(c => c.Id == "timeline.place") + 1); // no recorded sound (a blank name is none): only the voice is put on a track
        Assert.Equal("A1", plainCommands.Single(c => c.Id == "timeline.setTrack").Params["track"]!.GetValue<string>());
    }

    [Fact]
    public void The_program_with_the_window_is_the_one_beside_the_command_line_program()
    {
        using var folder = new TempFolder();
        var cli = folder.File("filmcraft-cli.exe");
        File.WriteAllText(cli, "x");

        Assert.Null(FilmCraftLocator.FindApp(cli)); // not beside it
        File.WriteAllText(folder.File("filmcraft.exe"), "x");
        Assert.Equal(folder.File("filmcraft.exe"), FilmCraftLocator.FindApp(cli));
        Assert.Null(FilmCraftLocator.FindApp(null));
        Assert.Null(FilmCraftLocator.FindApp("  "));
        Assert.Null(FilmCraftLocator.FindApp("filmcraft-cli.exe")); // no folder: it was found on the PATH, which says nothing about the other
        Assert.Equal("filmcraft.exe", FilmCraftLocator.AppFileName);
    }

    [Fact]
    public async Task The_sound_can_be_muted_left_alone_and_the_subtitles_and_loudness_left_out()
    {
        using var folder = new TempFolder();
        var muted = new FakeServer(FilmCraft);
        var plain = new FakeServer(FilmCraft);

        await new FilmCraftMaker(() => muted).MakeAsync(Options(folder, b => { b.Mute = true; b.Subtitles = null; b.Lufs = null; b.Gain = null; }), null, CancellationToken.None);
        await new FilmCraftMaker(() => plain).MakeAsync(Options(folder, b => { b.Gain = null; b.Burn = false; }), null, CancellationToken.None);

        var mutedCommands = Commands(muted);
        Assert.Equal(["file.newSequenceFromClip", "timeline.place", "timeline.setTrack", "file.exportMedia"], mutedCommands.Select(c => c.Id));
        Assert.True(mutedCommands[2].Params["muted"]!.GetValue<bool>());
        Assert.Null(mutedCommands[3].Params["burnCaptions"]);
        Assert.Null(mutedCommands[3].Params["captionSidecar"]);
        Assert.Null(mutedCommands[3].Params["loudnessLufs"]);

        var plainCommands = Commands(plain);
        Assert.DoesNotContain(plainCommands, c => c.Id == "timeline.setTrack");
        Assert.False(plainCommands[^1].Params["burnCaptions"]!.GetValue<bool>());
        Assert.Equal("srt", plainCommands[^1].Params["captionSidecar"]!.GetValue<string>()); // the file of subtitles is written beside the video even when they are not drawn in
    }

    [Fact]
    public async Task The_project_can_be_saved_as_a_filmcraft_file_instead_of_making_the_video()
    {
        using var folder = new TempFolder();
        var server = new FakeServer(FilmCraft);
        var project = folder.File("sub\\talk (voice).fcproj");

        await new FilmCraftMaker(() => server).SaveProjectAsync(Options(folder, b => b.Mute = true), project, CancellationToken.None);

        var commands = Commands(server);
        Assert.Equal(["file.newSequenceFromClip", "timeline.place", "timeline.setTrack", "captions.import", "file.saveAs"], commands.Select(c => c.Id)); // the same project as the video is made from, and no export
        Assert.True(commands[2].Params["muted"]!.GetValue<bool>());
        Assert.Equal(Path.GetFullPath(project), commands[4].Params["path"]!.GetValue<string>());
        Assert.True(File.Exists(project));
        Assert.False(File.Exists(folder.File("out.mp4"))); // the video is not made
        Assert.True(server.Closed);
    }

    [Fact]
    public async Task A_project_that_filmcraft_says_it_saved_but_did_not_is_a_failure()
    {
        using var folder = new TempFolder();
        var server = new FakeServer((m, p) => m == "initialize" ? new JsonObject() : p!["name"]!.GetValue<string>() == "media_import" ? FakeServer.Text("{\"errors\":[],\"items\":[1,2]}") : FakeServer.Text("{}"));

        var failure = await Assert.ThrowsAsync<VoiceOverException>(() => new FilmCraftMaker(() => server).SaveProjectAsync(Options(folder), folder.File("p.fcproj"), CancellationToken.None));

        Assert.Equal(VoiceOverFailure.FilmCraftFailed, failure.Reason);
        Assert.Contains("not there", failure.Message);
    }

    [Fact]
    public async Task A_voice_or_video_that_filmcraft_cannot_read_stops_the_saving_of_the_project_too()
    {
        using var folder = new TempFolder();
        var server = new FakeServer((m, p) => m == "initialize" ? new JsonObject() : FakeServer.Text("{\"errors\":[\"no decoder for v.mp4\"],\"items\":[]}"));

        var failure = await Assert.ThrowsAsync<VoiceOverException>(() => new FilmCraftMaker(() => server).SaveProjectAsync(Options(folder), folder.File("p.fcproj"), CancellationToken.None));

        Assert.Contains("no decoder", failure.Message);
        Assert.DoesNotContain(Commands(server), c => c.Id == "file.saveAs");
    }

    [Fact]
    public void The_subtitles_are_not_drawn_into_the_picture_unless_asked_and_the_page_of_filmcraft_is_known()
    {
        Assert.False(new FinalVideoOptions { Video = "v.mp4", Voice = "v.wav", Output = "o.mp4" }.BurnSubtitles);
        Assert.False(new VoiceOverSettings().BurnSubtitles);
        Assert.Equal("https://github.com/storytold/filmcraft", FilmCraftLocator.RepositoryPage);
        Assert.Equal(".fcproj", FilmCraftLocator.ProjectExtension);
    }

    [Fact]
    public async Task A_video_or_voice_that_filmcraft_cannot_read_is_a_failure_with_its_words()
    {
        using var folder = new TempFolder();
        var server = new FakeServer((m, p) => m == "initialize" ? new JsonObject() : FakeServer.Text("{\"errors\":[\"no decoder for v.mp4\"],\"items\":[]}"));

        var failure = await Assert.ThrowsAsync<VoiceOverException>(() => new FilmCraftMaker(() => server).MakeAsync(Options(folder), null, CancellationToken.None));

        Assert.Equal(VoiceOverFailure.FilmCraftFailed, failure.Reason);
        Assert.Contains("no decoder", failure.Message);
        Assert.True(server.Closed);
    }

    [Fact]
    public async Task An_export_that_leaves_no_file_or_draws_offline_media_is_a_failure()
    {
        using var folder = new TempFolder();
        var noFile = new FakeServer((m, p) => m == "initialize" ? new JsonObject() : p!["name"]!.GetValue<string>() == "media_import" ? FakeServer.Text("{\"errors\":[],\"items\":[1,2]}") : FakeServer.Text("{\"offlineMedia\":[],\"warnings\":[]}"));
        var offline = new FakeServer((m, p) => m == "initialize" ? new JsonObject() : p!["name"]!.GetValue<string>() == "media_import" ? FakeServer.Text("{\"errors\":[],\"items\":[1,2]}") : FakeServer.Text("{\"offlineMedia\":[{\"item\":7,\"status\":\"missing\"}]}"));

        var first = await Assert.ThrowsAsync<VoiceOverException>(() => new FilmCraftMaker(() => noFile).MakeAsync(Options(folder), null, CancellationToken.None));
        var second = await Assert.ThrowsAsync<VoiceOverException>(() => new FilmCraftMaker(() => offline).MakeAsync(Options(folder), null, CancellationToken.None));

        Assert.Contains("not there", first.Message);
        Assert.Contains("could not read a file", second.Message);
        Assert.Equal(VoiceOverFailure.FilmCraftFailed, second.Reason); // offline media that is not the video is not a reason to convert the video
    }

    [Fact]
    public async Task A_video_that_filmcraft_has_no_decoder_for_is_told_apart_so_that_it_can_be_converted()
    {
        using var folder = new TempFolder();
        var server = new FakeServer((m, p) => m == "initialize" ? new JsonObject() : p!["name"]!.GetValue<string>() == "media_import"
            ? FakeServer.Text("{\"errors\":[],\"items\":[1,2]}")
            : p["arguments"]!["id"]!.GetValue<string>() == "file.exportMedia" ? FakeServer.Text("{\"offlineMedia\":[{\"item\":1,\"status\":\"unreadable\",\"error\":\"no decoder for unknown video\"}]}") : FakeServer.Text("{}"));

        var failure = await Assert.ThrowsAsync<VoiceOverException>(() => new FilmCraftMaker(() => server).MakeAsync(Options(folder), null, CancellationToken.None));

        Assert.Equal(VoiceOverFailure.VideoNotSupported, failure.Reason);
        Assert.Contains("no decoder", failure.Message);
    }

    [Fact]
    public async Task A_command_that_filmcraft_refuses_stops_the_work_with_the_name_of_the_command()
    {
        using var folder = new TempFolder();
        var server = new FakeServer((m, p) => m == "initialize" ? new JsonObject() : p!["name"]!.GetValue<string>() == "media_import"
            ? FakeServer.Text("{\"errors\":[],\"items\":[1,2]}")
            : p["arguments"]!["id"]!.GetValue<string>() == "captions.import" ? FakeServer.Text("could not read the captions", error: true) : FakeServer.Text("{}"));

        var failure = await Assert.ThrowsAsync<VoiceOverException>(() => new FilmCraftMaker(() => server).MakeAsync(Options(folder), null, CancellationToken.None));

        Assert.Contains("captions.import", failure.Message);
        Assert.DoesNotContain(Commands(server), c => c.Id == "file.exportMedia");
    }

    [Fact]
    public void The_places_where_filmcraft_may_be_come_in_order_and_what_the_person_picked_is_first()
    {
        var candidates = FilmCraftLocator.Candidates(@"D:\Tools\fc\filmcraft-cli.exe").ToList();

        Assert.Equal(@"D:\Tools\fc\filmcraft-cli.exe", candidates[0]);
        Assert.Contains(candidates, c => c.EndsWith(Path.Combine("Programs", "ArtCraft", "FilmCraft", "filmcraft-cli.exe")));
        Assert.Contains(candidates, c => c.StartsWith(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles)) && c.EndsWith("filmcraft-cli.exe"));
        Assert.Null(FilmCraftLocator.Find(@"Z:\nowhere\filmcraft-cli.exe") is { } found && !File.Exists(found) ? found : null);
    }

    [Fact]
    public void A_program_that_is_not_there_is_a_filmcraft_that_is_missing()
    {
        using var folder = new TempFolder();

        var failure = Assert.Throws<VoiceOverException>(() => McpProcess.Start(folder.File("nothing.exe"), ["mcp"]));

        Assert.Equal(VoiceOverFailure.FilmCraftMissing, failure.Reason);
    }
}

/// <summary>The real FilmCraft (installed from its releases, the program <c>filmcraft-cli</c>): the tests that need it do nothing where it is not installed.</summary>
public class RealFilmCraftTests
{
    private static readonly string? Program = FilmCraftLocator.Find(null);

    private static double LoudnessOf(string video)
    {
        var start = new ProcessStartInfo(RealFfmpeg.Path!) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardError = true, RedirectStandardInput = true };
        foreach (var a in new[] { "-hide_banner", "-nostats", "-i", video, "-af", "ebur128=peak=true", "-f", "null", "-" })
            start.ArgumentList.Add(a);
        using var process = Process.Start(start)!;
        process.StandardInput.Close();
        var messages = process.StandardError.ReadToEnd();
        process.WaitForExit();
        var summary = messages[messages.LastIndexOf("Integrated loudness", StringComparison.Ordinal)..];
        var line = summary.Split('\n').First(l => l.TrimStart().StartsWith("I:"));
        return double.Parse(line.Split(':')[1].Replace("LUFS", "").Trim(), CultureInfo.InvariantCulture);
    }

    [Fact]
    public async Task The_real_program_makes_the_video_with_the_voice_the_subtitles_and_the_loudness()
    {
        if (Program is null || RealFfmpeg.Path is null)
            return;

        using var folder = new TempFolder();
        var sound = folder.File("old.wav");
        WavFile.Write(sound, [.. Enumerable.Range(0, 44100 * 6).Select(i => (float)(0.3 * Math.Sin(2 * Math.PI * 330 * i / 44100.0)))], 44100);
        var video = RealFfmpeg.MakeVideo(folder.Path, "v.mp4", 6, sound, "libx264")!;
        // A voice: a tone with gaps, quiet, so that the loudness step has something to do
        var voice = folder.File("voice.wav");
        WavFile.Write(voice, [.. Enumerable.Range(0, 24000 * 6).Select(i => (i / 24000) % 2 == 0 ? 0.05f * (float)Math.Sin(2 * Math.PI * 200 * i / 24000.0) : 0f)], 24000);
        File.WriteAllText(folder.File("s.srt"), "1\r\n00:00:00,500 --> 00:00:02,500\r\nHello there.\r\n\r\n2\r\n00:00:03,000 --> 00:00:05,000\r\nSecond subtitle.\r\n\r\n");
        var output = folder.File("out.mp4");
        var progress = new List<double>();

        await FilmCraftMaker.For(Program).MakeAsync(
            new FinalVideoOptions { Video = video, Voice = voice, Subtitles = folder.File("s.srt"), Output = output, Language = "en", OriginalGainDb = -30, LoudnessLufs = -14 },
            new Progress<double>(progress.Add),
            CancellationToken.None);

        Assert.True(new FileInfo(output).Length > 10_000);
        Assert.True(File.Exists(folder.File("out.srt"))); // the subtitles are written beside the video
        Assert.InRange(LoudnessOf(output), -16, -12); // the loudness was made -14
        Assert.InRange(LoudnessOf(video), -40, -8); // and the video that was given is not touched
        Assert.Equal(6.0, WavFile.Read(sound).Seconds, 1);
    }

    [Fact]
    public async Task The_real_program_makes_the_video_and_the_subtitles_beside_it_have_the_language_in_their_name()
    {
        if (Program is null || RealFfmpeg.Path is null)
            return;

        using var folder = new TempFolder();
        var sound = folder.File("old.wav");
        WavFile.Write(sound, [.. Enumerable.Range(0, 44100 * 3).Select(i => (float)(0.3 * Math.Sin(2 * Math.PI * 330 * i / 44100.0)))], 44100);
        var video = RealFfmpeg.MakeVideo(folder.Path, "Birthday.mp4", 3, sound, "libx264")!;
        var work = new VoiceOverWork(folder.File("work"), video, RealFfmpeg.Path) { Language = "uk" };
        Directory.CreateDirectory(work.Folder);
        WavFile.Write(work.VoicePath, [.. Enumerable.Range(0, 24000 * 3).Select(i => 0.05f * (float)Math.Sin(2 * Math.PI * 200 * i / 24000.0))], 24000);
        File.WriteAllText(work.SubtitlesPath, "1\r\n00:00:00,500 --> 00:00:02,000\r\nHello there.\r\n\r\n");

        await work.MakeVideoAsync(FilmCraftMaker.For(Program), new VoiceOverSettings(), "uk", true, null, null, CancellationToken.None);

        Assert.True(new FileInfo(work.OutputPath).Length > 5_000);
        Assert.Contains("Hello there.", File.ReadAllText(work.OutputSubtitlesPath("uk"))); // Birthday (voice).uk.srt: the name of the video, which has the language in it
        Assert.EndsWith("Birthday (voice).uk.mp4", work.OutputPath);
        Assert.False(File.Exists(Path.Combine(work.Folder, "Birthday (voice).srt"))); // not the name without the language
    }

    [Fact]
    public async Task The_real_program_lets_go_of_the_voice_and_the_video_when_it_is_done_so_that_they_can_be_written_again()
    {
        if (Program is null || RealFfmpeg.Path is null)
            return;

        using var folder = new TempFolder();
        var sound = folder.File("old.wav");
        WavFile.Write(sound, [.. Enumerable.Range(0, 44100 * 3).Select(i => (float)(0.3 * Math.Sin(2 * Math.PI * 330 * i / 44100.0)))], 44100);
        var video = RealFfmpeg.MakeVideo(folder.Path, "v.mp4", 3, sound, "libx264")!;
        var voice = folder.File("voice.wav");
        WavFile.Write(voice, [.. Enumerable.Range(0, 24000 * 3).Select(i => 0.05f * (float)Math.Sin(2 * Math.PI * 200 * i / 24000.0))], 24000);
        File.WriteAllText(folder.File("s.srt"), "1\r\n00:00:00,500 --> 00:00:02,000\r\nHello there.\r\n\r\n");
        var options = new FinalVideoOptions { Video = video, Voice = voice, Subtitles = folder.File("s.srt"), Output = folder.File("out.mp4"), Language = "en", MuteOriginal = true };

        // The window writes the voice track again when the voice is changed: that must be possible right after the project was saved, or the video made
        await FilmCraftMaker.For(Program).SaveProjectAsync(options, folder.File("p.fcproj"), CancellationToken.None);
        WavFile.Write(voice, new float[24000], 24000);
        await FilmCraftMaker.For(Program).MakeAsync(options, null, CancellationToken.None);
        WavFile.Write(voice, new float[24000], 24000);
        File.Delete(video); // and the video can be replaced or deleted
    }

    [Fact]
    public async Task The_real_program_puts_a_sound_recorded_separately_in_place_of_the_sound_of_the_video()
    {
        if (Program is null || RealFfmpeg.Path is null)
            return;

        using var folder = new TempFolder();
        var sound = folder.File("old.wav");
        WavFile.Write(sound, [.. Enumerable.Range(0, 44100 * 3).Select(i => (float)(0.3 * Math.Sin(2 * Math.PI * 330 * i / 44100.0)))], 44100);
        var video = RealFfmpeg.MakeVideo(folder.Path, "v.mp4", 3, sound, "libx264")!;
        WavFile.Write(folder.File("voice.wav"), [.. Enumerable.Range(0, 24000 * 3).Select(i => 0.05f * (float)Math.Sin(2 * Math.PI * 200 * i / 24000.0))], 24000);
        WavFile.Write(folder.File("mic.wav"), [.. Enumerable.Range(0, 44100 * 3).Select(i => (float)(0.3 * Math.Sin(2 * Math.PI * 550 * i / 44100.0)))], 44100);
        var project = folder.File("p.fcproj");

        await FilmCraftMaker.For(Program).SaveProjectAsync(
            new FinalVideoOptions { Video = video, Voice = folder.File("voice.wav"), AlternativeAudio = folder.File("mic.wav"), Output = folder.File("out.mp4"), OriginalGainDb = -12 }, project, CancellationToken.None);

        // A new FilmCraft reads it: the sound of the video muted, the recorded sound on the next track, the voice on the one after
        using var client = new McpClient(McpProcess.Start(Program, ["mcp"]));
        await client.InitializeAsync(CancellationToken.None);
        var opened = await client.CommandAsync("file.open", new JsonObject { ["path"] = project }, null, CancellationToken.None);
        Assert.Equal(0, opened!["missingMedia"]!.GetValue<int>());
        var audio = (await client.CallToolAsync("sequence_inspect", new JsonObject(), null, CancellationToken.None)).Json!["audio"]!.AsArray();
        Assert.Equal(3, audio.Count);
        Assert.Equal(["v.mp4", "mic.wav", "voice.wav"], audio.Select(track => track!["items"]![0]!["name"]!.GetValue<string>()));
        Assert.True(audio[0]!["muted"]!.GetValue<bool>());
        Assert.False(audio[1]!["muted"]!.GetValue<bool>());
        Assert.False(audio[2]!["muted"]!.GetValue<bool>());
    }

    [Fact]
    public async Task The_real_program_lays_the_recordings_each_at_its_time_on_one_track_and_a_piece_recorded_again_covers_what_it_reaches_of_the_earlier_one()
    {
        if (Program is null || RealFfmpeg.Path is null)
            return;

        using var folder = new TempFolder();
        var sound = folder.File("old.wav");
        WavFile.Write(sound, [.. Enumerable.Range(0, 44100 * 8).Select(i => (float)(0.3 * Math.Sin(2 * Math.PI * 330 * i / 44100.0)))], 44100);
        var video = RealFfmpeg.MakeVideo(folder.Path, "v.mp4", 8, sound, "libx264")!;
        WavFile.Write(folder.File("voice.wav"), [.. Enumerable.Range(0, 24000 * 8).Select(i => 0.05f * (float)Math.Sin(2 * Math.PI * 200 * i / 24000.0))], 24000);
        // Three pieces of voice: 1 s to 4 s, then one recorded again over the end of it (2 s to 3 s), and one at 6 s. The first is a WAV, the others are MP3 (what Stop makes)
        var pieces = new[] { (Name: "00-00-01.000 - 00-00-04.000.wav", Start: 1.0, Seconds: 3.0, Hertz: 500), (Name: "00-00-02.000 - 00-00-03.000.mp3", Start: 2.0, Seconds: 1.0, Hertz: 700), (Name: "00-00-06.000 - 00-00-07.500.mp3", Start: 6.0, Seconds: 1.5, Hertz: 900) };
        var parts = new List<RecordedPart>();
        foreach (var piece in pieces)
        {
            var wav = piece.Name.EndsWith(".wav") ? folder.File(piece.Name) : folder.File(piece.Name + ".source.wav");
            WavFile.Write(wav, [.. Enumerable.Range(0, (int)(24000 * piece.Seconds)).Select(i => 0.3f * (float)Math.Sin(2 * Math.PI * piece.Hertz * i / 24000.0))], 24000);
            if (!piece.Name.EndsWith(".wav"))
                await Mp3Files.EncodeAsync(wav, folder.File(piece.Name), RealFfmpeg.Path, CancellationToken.None);
            parts.Add(new RecordedPart(folder.File(piece.Name), piece.Start, piece.Start + piece.Seconds));
        }

        var project = folder.File("p.fcproj");
        await FilmCraftMaker.For(Program).SaveProjectAsync(
            new FinalVideoOptions { Video = video, Voice = folder.File("voice.wav"), Output = folder.File("out.mp4"), MuteOriginal = true, Recordings = parts }, project, CancellationToken.None);

        using var client = new McpClient(McpProcess.Start(Program, ["mcp"]));
        await client.InitializeAsync(CancellationToken.None);
        var opened = await client.CommandAsync("file.open", new JsonObject { ["path"] = project }, null, CancellationToken.None);
        Assert.Equal(0, opened!["missingMedia"]!.GetValue<int>());
        var audio = (await client.CallToolAsync("sequence_inspect", new JsonObject(), null, CancellationToken.None)).Json!["audio"]!.AsArray();

        Assert.Equal(3, audio.Count); // the sound of the video, the voice, and ONE track for the three recordings
        Assert.Equal(["voice.wav"], audio[1]!["items"]!.AsArray().Select(c => c!["name"]!.GetValue<string>()));
        const double TicksPerSecond = 254016000000.0;
        var laid = audio[2]!["items"]!.AsArray().Select(c => (Name: c!["name"]!.GetValue<string>(), Start: c["start"]!.GetValue<long>() / TicksPerSecond, Seconds: c["duration"]!.GetValue<long>() / TicksPerSecond)).ToList();
        // Each where its name says. The piece that was recorded again (2 s to 3 s) covers that part of the first (1 s to 4 s): FilmCraft cuts the first in two around it, as an editor does with a clip that is laid over another
        Assert.Equal(["00-00-01.000 - 00-00-04.000.wav", "00-00-02.000 - 00-00-03.000.mp3", "00-00-01.000 - 00-00-04.000.wav", "00-00-06.000 - 00-00-07.500.mp3"], laid.Select(c => c.Name));
        Assert.Equal([1.0, 2.0, 3.0, 6.0], laid.Select(c => Math.Round(c.Start, 2)));
        Assert.Equal([1.0, 1.0, 1.0, 1.5], laid.Select(c => Math.Round(c.Seconds, 1)));
    }

    [Fact]
    public async Task The_real_program_saves_a_project_that_it_opens_again_with_the_video_the_voice_and_the_sound_taken_away()
    {
        if (Program is null || RealFfmpeg.Path is null)
            return;

        using var folder = new TempFolder();
        var sound = folder.File("old.wav");
        WavFile.Write(sound, [.. Enumerable.Range(0, 44100 * 3).Select(i => (float)(0.3 * Math.Sin(2 * Math.PI * 330 * i / 44100.0)))], 44100);
        var video = RealFfmpeg.MakeVideo(folder.Path, "v.mp4", 3, sound, "libx264")!;
        WavFile.Write(folder.File("voice.wav"), [.. Enumerable.Range(0, 24000 * 3).Select(i => 0.05f * (float)Math.Sin(2 * Math.PI * 200 * i / 24000.0))], 24000);
        File.WriteAllText(folder.File("s.srt"), "1\r\n00:00:00,500 --> 00:00:02,000\r\nHello there.\r\n\r\n");
        var project = folder.File("talk (voice).fcproj");

        await FilmCraftMaker.For(Program).SaveProjectAsync(
            new FinalVideoOptions { Video = video, Voice = folder.File("voice.wav"), Subtitles = folder.File("s.srt"), Output = folder.File("out.mp4"), Language = "en", MuteOriginal = true },
            project,
            CancellationToken.None);

        Assert.StartsWith("{\"format\":\"filmcraft.project\"", File.ReadAllText(project));
        Assert.False(File.Exists(folder.File("out.mp4"))); // the project is saved, the video is not made

        // A new FilmCraft reads the file: the sound of the video is on the first audio track (muted), the voice on a track of its own, and no file of the project is missing
        using var client = new McpClient(McpProcess.Start(Program, ["mcp"]));
        await client.InitializeAsync(CancellationToken.None);
        var opened = await client.CommandAsync("file.open", new JsonObject { ["path"] = project }, null, CancellationToken.None);
        Assert.Equal(0, opened!["missingMedia"]!.GetValue<int>());
        var sequence = (await client.CallToolAsync("sequence_inspect", new JsonObject(), null, CancellationToken.None)).Json!;
        var audio = sequence["audio"]!.AsArray();
        Assert.Equal(2, audio.Count);
        Assert.True(audio[0]!["muted"]!.GetValue<bool>());
        Assert.False(audio[1]!["muted"]!.GetValue<bool>());
        Assert.Equal("voice.wav", audio[1]!["items"]![0]!["name"]!.GetValue<string>());
        Assert.Equal("v.mp4", audio[0]!["items"]![0]!["name"]!.GetValue<string>());
    }

    [Fact]
    public async Task The_real_program_keeps_the_voice_of_a_video_with_no_sound_even_when_the_sound_of_the_video_is_taken_away()
    {
        if (Program is null || RealFfmpeg.Path is null)
            return;

        using var folder = new TempFolder();
        var video = RealFfmpeg.MakeVideo(folder.Path, "silent.mp4", 3, null, "libx264")!;
        WavFile.Write(folder.File("voice.wav"), [.. Enumerable.Range(0, 24000 * 3).Select(i => 0.05f * (float)Math.Sin(2 * Math.PI * 200 * i / 24000.0))], 24000);
        var project = folder.File("silent (voice).fcproj");
        var options = new FinalVideoOptions { Video = video, Voice = folder.File("voice.wav"), Output = folder.File("out.mp4"), MuteOriginal = true };

        // The usual settings take the sound of the video away. FilmCraft makes the first audio track (empty) even for a video with no sound, so what is muted is that track, and the voice is on the one after it
        await FilmCraftMaker.For(Program).SaveProjectAsync(options, project, CancellationToken.None);
        using (var client = new McpClient(McpProcess.Start(Program, ["mcp"])))
        {
            await client.InitializeAsync(CancellationToken.None);
            await client.CommandAsync("file.open", new JsonObject { ["path"] = project }, null, CancellationToken.None);
            var audio = (await client.CallToolAsync("sequence_inspect", new JsonObject(), null, CancellationToken.None)).Json!["audio"]!.AsArray();
            Assert.Equal(2, audio.Count);
            Assert.Empty(audio[0]!["items"]!.AsArray());
            Assert.True(audio[0]!["muted"]!.GetValue<bool>());
            Assert.Equal("voice.wav", audio[1]!["items"]![0]!["name"]!.GetValue<string>());
            Assert.False(audio[1]!["muted"]!.GetValue<bool>());
        }

        // And the video that is made is heard: the voice is in it, at the loudness that was asked
        await FilmCraftMaker.For(Program).MakeAsync(options, null, CancellationToken.None);
        Assert.InRange(LoudnessOf(options.Output), -16, -12);
    }

    [Fact]
    public async Task The_real_program_can_be_stopped_and_leaves_no_half_video()
    {
        if (Program is null || RealFfmpeg.Path is null)
            return;

        using var folder = new TempFolder();
        var sound = folder.File("old.wav");
        WavFile.Write(sound, new float[44100 * 2], 44100);
        var video = RealFfmpeg.MakeVideo(folder.Path, "v.mp4", 2, sound, "libx264")!;
        WavFile.Write(folder.File("voice.wav"), new float[24000 * 2], 24000);
        using var stop = new CancellationTokenSource();
        await stop.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => FilmCraftMaker.For(Program).MakeAsync(
            new FinalVideoOptions { Video = video, Voice = folder.File("voice.wav"), Output = folder.File("out.mp4") }, null, stop.Token));

        Assert.False(File.Exists(folder.File("out.mp4")));
    }
}
