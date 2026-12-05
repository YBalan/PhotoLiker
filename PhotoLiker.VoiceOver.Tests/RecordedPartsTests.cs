using System.Text.Json.Nodes;

namespace PhotoLiker.VoiceOver.Tests;

/// <summary>
/// The recordings of a video: every piece of voice between Record and Pause (or Stop) is a file of its own in the recordings folder, named by the places of the VIDEO it begins and ends at; FilmCraft lays them on its
/// timeline by those places. Nothing here needs a microphone or FilmCraft (the sound and the program are given by the test); the MP3 tests need ffmpeg and do nothing where it is not there.
/// </summary>
public class RecordedPartsTests
{
    private const int Rate = 16000;

    private static short[] Tone(double hertz, double seconds, double amplitude = 0.4) =>
        [.. Enumerable.Range(0, (int)(Rate * seconds)).Select(i => (short)(amplitude * short.MaxValue * Math.Sin(2 * Math.PI * hertz * i / Rate)))];

    private static int Crossings(float[] samples) => Enumerable.Range(1, samples.Length - 1).Count(i => samples[i - 1] < 0 != samples[i] < 0);

    private static string StandIn(TempFolder folder, string script)
    {
        var path = folder.File("ffmpeg-stand-in.cmd");
        File.WriteAllText(path, "@echo off\r\n" + script + "\r\n");
        return path;
    }

    // ── The names ───────────────────────────────────────────────────────────

    [Theory]
    [InlineData(0, "00-00-00.000")]
    [InlineData(12.3, "00-00-12.300")]
    [InlineData(65.8, "00-01-05.800")]
    [InlineData(3725.0414, "01-02-05.041")]
    [InlineData(-4, "00-00-00.000")]
    public void A_place_of_the_video_is_written_as_hours_minutes_seconds_and_milliseconds_with_no_colon(double seconds, string expected)
    {
        Assert.Equal(expected, RecordingFiles.Stamp(seconds));
        Assert.DoesNotContain(':', RecordingFiles.Stamp(seconds)); // a file name cannot hold one
    }

    [Fact]
    public void The_name_of_a_piece_is_where_it_begins_then_where_it_ends()
    {
        Assert.Equal("00-01-05.800 - 00-02-10.000", RecordingFiles.Stem(65.8, 130));
    }

    [Theory]
    [InlineData("00-01-05.800 - 00-02-10.000.mp3", 65.8, 130)]
    [InlineData("00-00-00.000 - 00-00-02.500.wav", 0, 2.5)]
    [InlineData("01-00-00.000 - 01-00-30.250 (2).mp3", 3600, 3630.25)]
    [InlineData("100-00-00.000 - 100-00-01.000.mp3", 360000, 360001)]
    public void The_places_are_read_back_out_of_the_name(string name, double start, double end)
    {
        Assert.True(RecordingFiles.TryParse(Path.Combine("x", name), out var part));

        Assert.Equal(start, part.Start, 3);
        Assert.Equal(end, part.End, 3);
        Assert.Equal(end - start, part.Duration, 3);
    }

    [Theory]
    [InlineData("recording-20261205-143012.mp3")] // the whole recording (the Audio), not a piece
    [InlineData("00-01-05.800 - 00-02-10.000.txt")]
    [InlineData("00-01-05.800 - 00-02-10.000.part.wav")] // a file that is still being made
    [InlineData("00-02-10.000 - 00-01-05.800.mp3")] // ends before it begins
    [InlineData("00-02-10.000 - 00-02-10.000.mp3")]
    [InlineData("00-01-05.8 - 00-02-10.0.mp3")]
    [InlineData("notes.wav")]
    public void A_file_that_is_not_named_like_a_piece_is_not_a_recording(string name)
    {
        Assert.False(RecordingFiles.TryParse(Path.Combine("x", name), out _));
    }

    [Fact]
    public void A_piece_that_has_the_places_of_one_that_is_there_gets_a_number()
    {
        using var folder = new TempFolder();

        var first = RecordingFiles.UniquePath(folder.Path, 1, 2);
        File.WriteAllText(first + ".mp3", "x");
        var second = RecordingFiles.UniquePath(folder.Path, 1, 2);
        File.WriteAllText(second + ".wav", "x");
        var third = RecordingFiles.UniquePath(folder.Path, 1, 2);

        Assert.Equal(Path.Combine(folder.Path, "00-00-01.000 - 00-00-02.000"), first);
        Assert.Equal(first + " (2)", second);
        Assert.Equal(first + " (3)", third);
        Assert.True(RecordingFiles.TryParse(second + ".wav", out _)); // and the number does not hide the places
    }

    [Fact]
    public void The_recordings_of_a_folder_are_listed_in_the_order_of_the_video_and_nothing_else_is()
    {
        using var folder = new TempFolder();
        foreach (var name in new[]
        {
            "00-05-00.000 - 00-05-10.000.mp3", "00-00-10.000 - 00-00-20.000.mp3", "00-00-10.000 - 00-00-15.000.wav", "recording-20261205-143012.mp3", "00-09-00.000 - 00-09-05.000.part.wav", "readme.txt",
        })
            File.WriteAllText(folder.File(name), "x");
        Directory.CreateDirectory(folder.File("00-01-00.000 - 00-01-10.000.mp3.d")); // a folder is not a recording

        var parts = RecordingFiles.List(folder.Path);

        Assert.Equal(["00-00-10.000 - 00-00-15.000.wav", "00-00-10.000 - 00-00-20.000.mp3", "00-05-00.000 - 00-05-10.000.mp3"], parts.Select(p => Path.GetFileName(p.Path)));
    }

    [Fact]
    public void A_wav_and_an_mp3_of_the_same_name_are_one_recording_and_the_mp3_is_the_one_that_is_listed()
    {
        using var folder = new TempFolder();
        File.WriteAllText(folder.File("00-00-10.000 - 00-00-20.000.wav"), "x");
        File.WriteAllText(folder.File("00-00-10.000 - 00-00-20.000.mp3"), "x");

        var part = Assert.Single(RecordingFiles.List(folder.Path));

        Assert.EndsWith(".mp3", part.Path);
    }

    [Fact]
    public void No_folder_is_no_recordings()
    {
        using var folder = new TempFolder();

        Assert.Empty(RecordingFiles.List(folder.File("never made")));
        Assert.Empty(new VoiceOverWork(folder.File("work"), folder.File("v.mp4")).Recordings());
    }

    [Fact]
    public void The_recordings_are_laid_in_the_order_they_were_made_so_that_a_later_take_covers_an_earlier_one()
    {
        using var folder = new TempFolder();
        var late = folder.File("00-00-05.000 - 00-00-10.000.mp3");
        var early = folder.File("00-00-20.000 - 00-00-25.000.mp3");
        File.WriteAllText(late, "x");
        File.WriteAllText(early, "x");
        File.SetLastWriteTimeUtc(late, new DateTime(2026, 12, 5, 12, 0, 0, DateTimeKind.Utc));
        File.SetLastWriteTimeUtc(early, new DateTime(2026, 12, 5, 11, 0, 0, DateTimeKind.Utc));

        var order = RecordingFiles.InOrderMade(RecordingFiles.List(folder.Path));

        Assert.Equal([early, late], order.Select(p => p.Path)); // the video order is the other way round
    }

    // ── The pieces of a recording (the rest of them: VoiceRecordingTests) ───

    [Fact]
    public void Two_pieces_between_the_same_two_milliseconds_are_both_kept()
    {
        using var folder = new TempFolder();
        using var recording = new VoiceRecording(folder.File("recordings"), Rate);
        recording.Begin(1);
        recording.Add(Tone(440, 1.0));
        recording.EndPart();
        recording.Begin(1);
        recording.Add(Tone(880, 1.0));
        recording.EndPart();

        Assert.Equal(["00-00-01.000 - 00-00-02.000.wav", "00-00-01.000 - 00-00-02.000 (2).wav"], recording.Parts.Select(p => Path.GetFileName(p.Path)));
    }

    [Fact]
    public async Task When_the_recording_is_finished_the_pieces_are_the_MP3s_the_folder_lists_in_the_order_of_the_video()
    {
        if (RealFfmpeg.Path is null)
            return;

        using var folder = new TempFolder();
        var recording = new VoiceRecording(folder.File("recordings"), Rate);
        recording.Begin(8);
        recording.Add(Tone(880, 2.0));
        recording.EndPart();
        recording.Begin(3);
        recording.Add(Tone(440, 1.0)); // not ended: Stop does it

        var parts = await recording.FinishAsync(RealFfmpeg.Path, CancellationToken.None);

        Assert.Equal(["00-00-08.000 - 00-00-10.000.mp3", "00-00-03.000 - 00-00-04.000.mp3"], parts.Select(p => Path.GetFileName(p.Path))); // in the order they were made
        Assert.Equal(["00-00-03.000 - 00-00-04.000.mp3", "00-00-08.000 - 00-00-10.000.mp3"], RecordingFiles.List(folder.File("recordings")).Select(p => Path.GetFileName(p.Path))); // listed in the order of the video
        Assert.Empty(Directory.EnumerateFiles(folder.File("recordings"), "*.wav"));
    }

    [Fact]
    public async Task A_piece_whose_MP3_cannot_be_made_stays_a_WAV_while_the_others_are_made()
    {
        using var folder = new TempFolder();
        var recording = new VoiceRecording(folder.File("recordings"), Rate);
        recording.Begin(0);
        recording.Add(Tone(440, 1.0));
        recording.EndPart();
        recording.Begin(5);
        recording.Add(Tone(440, 1.0));
        // the stand-in encodes by copying the input to the output, and refuses the piece that begins at 5 seconds
        var stand = StandIn(folder, "echo %* | findstr /C:\"00-00-05.000\" >nul\r\nif not errorlevel 1 (echo cannot 1>&2 & exit /b 1)\r\nset last=\r\nset first=\r\nfor %%a in (%*) do (if not defined first if /i \"%%~xa\"==\".wav\" set first=%%~a)\r\nfor %%a in (%*) do set last=%%~a\r\ncopy /y \"%first%\" \"%last%\" >nul");

        var parts = await recording.FinishAsync(stand, CancellationToken.None);

        Assert.Equal(".mp3", Path.GetExtension(parts[0].Path));
        Assert.Equal(".wav", Path.GetExtension(parts[1].Path));
        Assert.True(File.Exists(parts[1].Path)); // not lost
    }

    // ── What FilmCraft is asked to do ───────────────────────────────────────

    private static List<(string Id, JsonNode Params)> Commands(FakeServer server) =>
        [.. server.Calls.Where(c => c.Method == "tools/call" && c.Params!["name"]!.GetValue<string>() == "command_run")
            .Select(c => (c.Params!["arguments"]!["id"]!.GetValue<string>(), c.Params["arguments"]!["params"]!))];

    /// <summary>The audio tracks of a sequence as FilmCraft keeps them: the sound of the video (track 6, clip 9) and, as clips are placed, a track of its own for every "new" one (ids 11, 17, ...).</summary>
    private sealed class Timeline
    {
        public List<(long Id, List<long> Clips)> Tracks { get; } = [(6, [9])];

        public long LastClip { get; private set; } = 200;

        public long Place(JsonNode track)
        {
            var clip = ++LastClip;
            if (track is JsonValue value && value.TryGetValue<string>(out var word) && word == "new")
                Tracks.Add((Tracks.Count * 6 + 5, [clip]));
            else
                Tracks.Single(t => t.Id == track.GetValue<long>()).Clips.Add(clip);
            return clip;
        }

        public JsonNode Json() => new JsonObject
        {
            ["audio"] = new JsonArray(Tracks.Select(t => (JsonNode)new JsonObject { ["id"] = t.Id, ["items"] = new JsonArray(t.Clips.Select(c => (JsonNode)new JsonObject { ["clip"] = c }).ToArray()) }).ToArray()),
        };
    }

    /// <summary>A FilmCraft that numbers the clips it places, keeps them on tracks, tells which track holds a clip when asked, and writes the project it is asked to save.</summary>
    private static FakeServer Film(int imported, List<string> importedPaths, Func<Timeline, JsonNode?> inspect)
    {
        var timeline = new Timeline();
        return new FakeServer((method, p) =>
        {
            if (method == "initialize")
                return new JsonObject { ["protocolVersion"] = "2025-06-18", ["serverInfo"] = new JsonObject { ["name"] = "filmcraft" } };

            var name = p!["name"]!.GetValue<string>();
            if (name == "media_import")
            {
                importedPaths.AddRange(p["arguments"]!["paths"]!.AsArray().Select(x => x!.GetValue<string>()));
                return FakeServer.Text("{\"errors\":[],\"items\":[" + string.Join(',', Enumerable.Range(1, imported)) + "]}");
            }

            if (name == "sequence_inspect")
                return inspect(timeline);

            var command = p["arguments"]!["id"]!.GetValue<string>();
            var parameters = p["arguments"]!["params"]!;
            if (command == "timeline.place")
                return FakeServer.Text("{\"clips\":[" + timeline.Place(parameters["audioTrack"]!) + "]}");

            if (command == "file.saveAs")
            {
                File.WriteAllText(parameters["path"]!.GetValue<string>(), "{}");
                return FakeServer.Text("{\"bytes\":2}");
            }

            return FakeServer.Text("{}");
        });
    }

    private static FakeServer Film(int imported, List<string> importedPaths) => Film(imported, importedPaths, timeline => FakeServer.Text(timeline.Json().ToJsonString()));

    private static FinalVideoOptions OptionsWith(TempFolder folder, params RecordedPart[] recordings) => new()
    {
        Video = folder.File("v.mp4"),
        Voice = folder.File("voice.wav"),
        Output = folder.File("out.mp4"),
        Recordings = recordings,
    };

    [Fact]
    public async Task Each_recording_is_laid_at_its_place_of_the_video_on_one_track_of_its_own_after_the_voice()
    {
        using var folder = new TempFolder();
        var importedPaths = new List<string>();
        var server = Film(5, importedPaths);
        var options = OptionsWith(folder, new RecordedPart(folder.File("a.mp3"), 3, 4), new RecordedPart(folder.File("b.mp3"), 65.8, 70), new RecordedPart(folder.File("c.wav"), 0.5, 2));

        await new FilmCraftMaker(() => server).SaveProjectAsync(options, folder.File("p.fcproj"), CancellationToken.None);

        Assert.Equal(new[] { "v.mp4", "voice.wav", "a.mp3", "b.mp3", "c.wav" }.Select(name => Path.GetFullPath(folder.File(name))), importedPaths);
        var places = Commands(server).Where(c => c.Id == "timeline.place").ToList();
        Assert.Equal(4, places.Count); // the voice and the three recordings
        Assert.Equal(2, places[0].Params["item"]!.GetValue<int>()); // the voice first, as it always was
        Assert.Equal([3, 4, 5], places.Skip(1).Select(c => c.Params["item"]!.GetValue<int>()));
        Assert.Equal([3.0, 65.8, 0.5], places.Skip(1).Select(c => c.Params["seconds"]!.GetValue<double>()));
        Assert.All(places.Skip(1), c => Assert.False(c.Params["video"]!.GetValue<bool>())); // sound only: the pictures of the files are not wanted
        Assert.Equal("new", places[1].Params["audioTrack"]!.GetValue<string>());
        Assert.Equal(17, places[2].Params["audioTrack"]!.GetValue<int>()); // the track that holds the first recording: the id FilmCraft gave it
        Assert.Equal(17, places[3].Params["audioTrack"]!.GetValue<int>());
        Assert.Equal(1, server.Calls.Count(c => c.Method == "tools/call" && c.Params!["name"]!.GetValue<string>() == "sequence_inspect")); // asked once
    }

    [Fact]
    public async Task One_recording_needs_no_question_about_the_tracks()
    {
        using var folder = new TempFolder();
        var server = Film(3, [], _ => throw new InvalidOperationException("not asked for"));

        await new FilmCraftMaker(() => server).SaveProjectAsync(OptionsWith(folder, new RecordedPart(folder.File("a.mp3"), 7, 9)), folder.File("p.fcproj"), CancellationToken.None);

        var place = Commands(server).Where(c => c.Id == "timeline.place").Last();
        Assert.Equal(7.0, place.Params["seconds"]!.GetValue<double>());
        Assert.Equal("new", place.Params["audioTrack"]!.GetValue<string>());
        Assert.DoesNotContain(server.Calls, c => c.Method == "tools/call" && c.Params!["name"]!.GetValue<string>() == "sequence_inspect");
    }

    [Fact]
    public async Task When_FilmCraft_cannot_say_which_track_holds_the_first_recording_every_one_still_goes_to_its_place()
    {
        using var folder = new TempFolder();
        var server = Film(4, [], _ => FakeServer.Text("{\"audio\":[]}"));

        await new FilmCraftMaker(() => server).SaveProjectAsync(OptionsWith(folder, new RecordedPart(folder.File("a.mp3"), 1, 2), new RecordedPart(folder.File("b.mp3"), 5, 6)), folder.File("p.fcproj"), CancellationToken.None);

        var places = Commands(server).Where(c => c.Id == "timeline.place").Skip(1).ToList();
        Assert.Equal([1.0, 5.0], places.Select(c => c.Params["seconds"]!.GetValue<double>()));
        Assert.All(places, c => Assert.Equal("new", c.Params["audioTrack"]!.GetValue<string>()));
    }

    [Fact]
    public async Task A_recording_that_FilmCraft_cannot_read_is_told_before_anything_is_made()
    {
        using var folder = new TempFolder();
        var server = new FakeServer((method, p) => method == "initialize"
            ? new JsonObject { ["protocolVersion"] = "2025-06-18", ["serverInfo"] = new JsonObject { ["name"] = "filmcraft" } }
            : FakeServer.Text("{\"errors\":[{\"path\":\"a.mp3\"}],\"items\":[1,2,3]}"));

        var failure = await Assert.ThrowsAsync<VoiceOverException>(() => new FilmCraftMaker(() => server).SaveProjectAsync(OptionsWith(folder, new RecordedPart(folder.File("a.mp3"), 1, 2)), folder.File("p.fcproj"), CancellationToken.None));

        Assert.Equal(VoiceOverFailure.FilmCraftFailed, failure.Reason);
        Assert.Contains("recording", failure.Message);
    }

    // ── What the work gives FilmCraft ───────────────────────────────────────

    private static (VoiceOverWork Work, List<string> Imported, List<(string Id, JsonNode Params)> Commands, FilmCraftMaker Maker) Prepared(TempFolder folder)
    {
        var video = folder.File("talk.mp4");
        File.WriteAllText(video, "video");
        var work = new VoiceOverWork(folder.File("work"), video) { Language = "en" };
        Directory.CreateDirectory(work.Folder);
        File.WriteAllText(work.VoicePath, "voice");
        var imported = new List<string>();
        var commands = new List<(string Id, JsonNode Params)>();
        var maker = new FilmCraftMaker(() => new FakeServer((method, p) =>
        {
            if (method == "initialize")
                return new JsonObject();
            if (p!["name"]!.GetValue<string>() == "media_import")
            {
                imported.AddRange(p["arguments"]!["paths"]!.AsArray().Select(x => x!.GetValue<string>()));
                return FakeServer.Text("{\"errors\":[],\"items\":[" + string.Join(',', Enumerable.Range(1, imported.Count)) + "]}");
            }

            if (p["name"]!.GetValue<string>() == "sequence_inspect")
                return FakeServer.Text("{\"audio\":[]}");
            var id = p["arguments"]!["id"]!.GetValue<string>();
            commands.Add((id, p["arguments"]!["params"]!));
            if (id == "file.saveAs")
                File.WriteAllText(p["arguments"]!["params"]!["path"]!.GetValue<string>(), "{}");
            return FakeServer.Text("{\"clips\":[300]}");
        }));
        return (work, imported, commands, maker);
    }

    private static string MakeRecording(VoiceOverWork work, string name, DateTime written)
    {
        Directory.CreateDirectory(work.RecordingsFolder);
        var path = Path.Combine(work.RecordingsFolder, name);
        File.WriteAllText(path, "sound");
        File.SetLastWriteTimeUtc(path, written);
        return path;
    }

    [Fact]
    public async Task The_project_has_the_recordings_laid_at_their_times_when_it_is_asked_for_and_they_are_there()
    {
        using var folder = new TempFolder();
        var (work, imported, commands, maker) = Prepared(folder);
        var first = MakeRecording(work, "00-00-30.000 - 00-00-40.000.mp3", new DateTime(2026, 12, 5, 10, 0, 0, DateTimeKind.Utc));
        var second = MakeRecording(work, "00-00-05.000 - 00-00-08.000.mp3", new DateTime(2026, 12, 5, 11, 0, 0, DateTimeKind.Utc));

        await work.SaveProjectAsync(maker, new VoiceOverSettings { RecordingsAtTheirTimes = true }, "en", false, CancellationToken.None);

        Assert.Equal([Path.GetFullPath(work.Video), Path.GetFullPath(work.VoicePath), Path.GetFullPath(first), Path.GetFullPath(second)], imported); // in the order they were made
        Assert.Equal([30.0, 5.0], commands.Where(c => c.Id == "timeline.place").Skip(1).Select(c => c.Params["seconds"]!.GetValue<double>()));
    }

    [Fact]
    public async Task The_recordings_are_not_laid_when_the_box_is_off_and_the_project_is_as_it_was()
    {
        using var folder = new TempFolder();
        var (work, imported, commands, maker) = Prepared(folder);
        MakeRecording(work, "00-00-30.000 - 00-00-40.000.mp3", DateTime.UtcNow);

        await work.SaveProjectAsync(maker, new VoiceOverSettings { RecordingsAtTheirTimes = false }, "en", false, CancellationToken.None);

        Assert.Equal([Path.GetFullPath(work.Video), Path.GetFullPath(work.VoicePath)], imported);
        Assert.Single(commands, c => c.Id == "timeline.place");
    }

    [Fact]
    public async Task The_box_with_no_recordings_changes_nothing()
    {
        using var folder = new TempFolder();
        var (work, imported, commands, maker) = Prepared(folder);

        await work.SaveProjectAsync(maker, new VoiceOverSettings { RecordingsAtTheirTimes = true }, "en", false, CancellationToken.None);

        Assert.Equal(2, imported.Count);
        Assert.Single(commands, c => c.Id == "timeline.place");
        Assert.Empty(work.RecordingsToLay(new VoiceOverSettings { RecordingsAtTheirTimes = true }));
    }

    [Fact]
    public async Task The_recordings_are_laid_beside_an_Audio_the_person_picked_and_the_sound_of_the_video_is_still_as_the_settings_say()
    {
        using var folder = new TempFolder();
        var (work, imported, commands, maker) = Prepared(folder);
        var mic = folder.File("mic.wav");
        File.WriteAllText(mic, "sound");
        work.SetAlternativeAudio(mic); // a sound the person picked: it is theirs to put there, whatever else is laid
        var piece = MakeRecording(work, "00-00-05.000 - 00-00-08.000.mp3", DateTime.UtcNow);

        await work.SaveProjectAsync(maker, new VoiceOverSettings { RecordingsAtTheirTimes = true, Original = OriginalSound.Lower, OriginalDb = -12 }, "en", false, CancellationToken.None);

        Assert.Equal([Path.GetFullPath(work.Video), Path.GetFullPath(work.VoicePath), Path.GetFullPath(mic), Path.GetFullPath(piece)], imported);
        // The Audio the person picked replaces the sound of the video (that is muted) and is the one that is lowered as the settings say; the recordings are the person's own voice and are not touched
        var tracks = commands.Where(c => c.Id == "timeline.setTrack").Select(c => (c.Params["track"]!.GetValue<string>(), c.Params["volumeDb"]?.GetValue<double>())).ToList();
        Assert.Equal([("A1", (double?)null), ("A2", -12.0)], tracks);
    }

    [Fact]
    public async Task The_recordings_are_laid_even_when_the_sound_of_the_video_is_taken_away()
    {
        using var folder = new TempFolder();
        var (work, imported, _, maker) = Prepared(folder);
        MakeRecording(work, "00-00-05.000 - 00-00-08.000.mp3", DateTime.UtcNow);

        await work.SaveProjectAsync(maker, new VoiceOverSettings { RecordingsAtTheirTimes = true, Original = OriginalSound.Mute }, "en", false, CancellationToken.None);

        Assert.Equal(3, imported.Count);
    }

    [Fact]
    public void The_box_is_off_by_default_and_is_kept_with_the_settings()
    {
        using var folder = new TempFolder();
        Assert.False(new VoiceOverSettings().RecordingsAtTheirTimes);

        new VoiceOverSettings { RecordingsAtTheirTimes = true }.Save(folder.File("s.json"));

        Assert.True(VoiceOverSettings.Load(folder.File("s.json")).RecordingsAtTheirTimes);
    }
}
