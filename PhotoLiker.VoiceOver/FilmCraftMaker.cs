using System.Text.Json.Nodes;

namespace PhotoLiker.VoiceOver
{
    /// <summary>Where FilmCraft (the open source video editor) is on this computer. Its program <c>filmcraft-cli</c> is also an MCP server, which is how the finished video is made.</summary>
    public static class FilmCraftLocator
    {
        public const string FileName = "filmcraft-cli.exe";

        /// <summary>The program with the window (it is beside <see cref="FileName"/>). It is started with the path of a project (<c>filmcraft.exe project.fcproj</c>) to open it: Windows has no file association for the projects.</summary>
        public const string AppFileName = "filmcraft.exe";

        /// <summary>The program with the window that goes with the command line program at <paramref name="commandLineProgram"/>; null when it is not beside it.</summary>
        public static string? FindApp(string? commandLineProgram)
        {
            if (string.IsNullOrWhiteSpace(commandLineProgram) || Path.GetDirectoryName(commandLineProgram) is not { Length: > 0 } folder)
                return null;

            var app = Path.Combine(folder, AppFileName);
            return File.Exists(app) ? app : null;
        }

        /// <summary>Its page (the open source project; where it is downloaded from is linked there).</summary>
        public const string RepositoryPage = "https://github.com/storytold/filmcraft";

        /// <summary>The ending of the files of its projects.</summary>
        public const string ProjectExtension = ".fcproj";

        /// <summary>The places the installer of FilmCraft puts it (this user, all users), then the folders of the PATH. <paramref name="configured"/> (what the person picked) comes first.</summary>
        public static IEnumerable<string> Candidates(string? configured)
        {
            if (!string.IsNullOrWhiteSpace(configured))
                yield return configured.Trim();

            foreach (var root in new[]
            {
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData) is { Length: > 0 } local ? Path.Combine(local, "Programs") : null,
                Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles) is { Length: > 0 } files ? files : null,
                Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86) is { Length: > 0 } filesX86 ? filesX86 : null,
            })
            {
                if (root is not null)
                    yield return Path.Combine(root, "ArtCraft", "FilmCraft", FileName);
            }

            foreach (var folder in (Environment.GetEnvironmentVariable("PATH") ?? "").Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries))
            {
                string? path = null;
                try
                {
                    path = Path.Combine(folder.Trim('"'), FileName);
                }
                catch (ArgumentException)
                {
                    // a folder of the PATH that is not a path
                }

                if (path is not null)
                    yield return path;
            }
        }

        /// <summary>The program, or null when it is not found.</summary>
        public static string? Find(string? configured) => Candidates(configured).FirstOrDefault(File.Exists);
    }

    /// <summary>What the finished video is made of and how.</summary>
    public sealed class FinalVideoOptions
    {
        public required string Video { get; init; }

        /// <summary>The voice track (a WAV file the length of the video).</summary>
        public required string Voice { get; init; }

        /// <summary>The subtitles (an .srt file), or null for a video with none.</summary>
        public string? Subtitles { get; init; }

        public required string Output { get; init; }

        /// <summary>The two letter code of the language of the subtitles.</summary>
        public string Language { get; init; } = "en";

        /// <summary>What happens to the sound of the video: null leaves it as it is, a number lowers it (in dB, so -18 is a lot quieter), <see cref="MuteOriginal"/> takes it away.</summary>
        public double? OriginalGainDb { get; init; }

        public bool MuteOriginal { get; init; }

        /// <summary>
        /// A sound recorded separately, used instead of the sound of the video: it is put on a track of its own, the sound of the video is muted (it is replaced), and <see cref="MuteOriginal"/> and
        /// <see cref="OriginalGainDb"/> are what happens to this sound. It is expected to begin together with the video. Null for the sound of the video.
        /// </summary>
        public string? AlternativeAudio { get; init; }

        /// <summary>
        /// The recordings (pieces of voice that were recorded to the video), in the order they were made: each is laid on the timeline at the place of the video where it begins (<see cref="RecordedPart.Start"/>), all on
        /// one track of their own, so that a piece that was recorded again over an earlier one covers the part of it that it reaches (what it does not reach stays). Empty for none.
        /// </summary>
        public IReadOnlyList<RecordedPart> Recordings { get; init; } = [];

        /// <summary>The loudness the video is made to have (in LUFS; -14 is what YouTube plays at), null to leave the sound as it is.</summary>
        public double? LoudnessLufs { get; init; } = -14;

        /// <summary>The subtitles are drawn into the picture (they cannot be turned off then). Either way they are written as an .srt file next to the video.</summary>
        public bool BurnSubtitles { get; init; }

        /// <summary>How much of the picture the H.264 encoder keeps, as the constant rate factor of x264 (0 to 51, lower is better and bigger; 20 is what is used for uploads, 23 is the default of ffmpeg).</summary>
        public int Crf { get; init; } = 20;
    }

    /// <summary>
    /// Step 8: the finished video, made by FilmCraft over MCP: the video and the voice are imported, a sequence is made of the video, the voice goes on a track of its own beside the sound of the video (which is lowered or
    /// taken away), the subtitles are laid as a caption track, and the sequence is exported as H.264 with the loudness normalized and the subtitles drawn in. Nothing of the person's is changed: it all happens in a
    /// project in the memory of the server, and the video is the only file that is written (and the subtitles beside it).
    /// </summary>
    public sealed class FilmCraftMaker(Func<IMcpChannel> open)
    {
        /// <summary>A maker that starts the program <paramref name="executable"/> as an MCP server (headless: no window).</summary>
        public static FilmCraftMaker For(string executable) => new(() => McpProcess.Start(executable, ["mcp"]));

        /// <summary>
        /// The project that the video is made from, in the memory of the server: the video and the voice are imported, a sequence is made of the video, the voice goes on a track of its own beside the sound
        /// of the video (which is lowered or taken away), and the subtitles are laid as a caption track. Returns the item of the video (to tell which file was unreadable).
        /// </summary>
        private static async Task<long> BuildProjectAsync(McpClient client, FinalVideoOptions options, CancellationToken cancellationToken)
        {
            await client.InitializeAsync(cancellationToken).ConfigureAwait(false);

            var paths = new JsonArray(Path.GetFullPath(options.Video), Path.GetFullPath(options.Voice));
            var alternative = !string.IsNullOrWhiteSpace(options.AlternativeAudio);
            if (alternative)
                paths.Add(Path.GetFullPath(options.AlternativeAudio!));
            var firstRecording = paths.Count;
            foreach (var recording in options.Recordings)
                paths.Add(Path.GetFullPath(recording.Path));
            var imported = await client.CallToolAsync("media_import", new JsonObject { ["paths"] = paths }, null, cancellationToken).ConfigureAwait(false);
            if (imported.IsError || imported.Json?["items"] is not JsonArray items || items.Count != paths.Count || imported.Json?["errors"] is JsonArray { Count: > 0 })
                throw new VoiceOverException("FilmCraft could not read the video, the voice, the alternative sound or a recording: " + imported.Text, VoiceOverFailure.FilmCraftFailed);
            var videoItem = items[0]!.GetValue<long>();
            var voiceItem = items[1]!.GetValue<long>();

            await client.CommandAsync("file.newSequenceFromClip", new JsonObject { ["items"] = new JsonArray(videoItem) }, null, cancellationToken).ConfigureAwait(false);

            // The sound that replaces the one of the video (when there is one) goes first on a track of its own (A2), then the voice on another (A3, or A2 when there is no such sound), from the start
            if (alternative)
                await client.CommandAsync("timeline.place", new JsonObject { ["item"] = items[2]!.GetValue<long>(), ["audioTrack"] = "new", ["video"] = false, ["time"] = 0 }, null, cancellationToken).ConfigureAwait(false);
            await client.CommandAsync("timeline.place", new JsonObject { ["item"] = voiceItem, ["audioTrack"] = "new", ["video"] = false, ["time"] = 0 }, null, cancellationToken).ConfigureAwait(false);
            if (options.Recordings.Count > 0)
                await PlaceRecordingsAsync(client, items, firstRecording, options.Recordings, cancellationToken).ConfigureAwait(false);

            // The sound of the video is on the first audio track; a sound that replaces it is the one that is lowered or taken away, and the video's own is muted
            var original = "A1";
            if (alternative)
            {
                await client.CommandAsync("timeline.setTrack", new JsonObject { ["track"] = "A1", ["muted"] = true }, null, cancellationToken).ConfigureAwait(false);
                original = "A2";
            }

            if (options.MuteOriginal)
                await client.CommandAsync("timeline.setTrack", new JsonObject { ["track"] = original, ["muted"] = true }, null, cancellationToken).ConfigureAwait(false);
            else if (options.OriginalGainDb is { } gain)
                await client.CommandAsync("timeline.setTrack", new JsonObject { ["track"] = original, ["volumeDb"] = gain }, null, cancellationToken).ConfigureAwait(false);

            if (options.Subtitles is not null)
            {
                await client.CommandAsync(
                    "captions.import",
                    new JsonObject { ["path"] = Path.GetFullPath(options.Subtitles), ["name"] = "Subtitles", ["language"] = options.Language },
                    null,
                    cancellationToken).ConfigureAwait(false);
            }

            return videoItem;
        }

        // Each recording goes where its name says (the place of the video it was recorded at), all on ONE audio track of their own: a recording that was made again over a place covers what was recorded there
        // before (the pieces are given in the order they were made, and FilmCraft lets a clip that is put on a track cut what is under it: a clip laid over the middle of another leaves its two ends). The track is
        // made for the first and found again by its id
        private static async Task PlaceRecordingsAsync(McpClient client, JsonArray items, int first, IReadOnlyList<RecordedPart> recordings, CancellationToken cancellationToken)
        {
            JsonNode track = "new";
            for (var i = 0; i < recordings.Count; i++)
            {
                var placed = await client.CommandAsync(
                    "timeline.place",
                    new JsonObject { ["item"] = items[first + i]!.GetValue<long>(), ["audioTrack"] = track.DeepClone(), ["video"] = false, ["seconds"] = Math.Round(recordings[i].Start, 3) },
                    null,
                    cancellationToken).ConfigureAwait(false);

                if (i == 0 && recordings.Count > 1 && await TrackOfClipAsync(client, placed, cancellationToken).ConfigureAwait(false) is { } found)
                    track = found;
            }
        }

        // The track that holds the clip that was just placed (null when it cannot be told: the next pieces then get tracks of their own, which still puts every one at its place)
        private static async Task<JsonNode?> TrackOfClipAsync(McpClient client, JsonNode? placed, CancellationToken cancellationToken)
        {
            if (placed?["clips"] is not JsonArray { Count: > 0 } clips || clips[0] is not JsonValue clip || !clip.TryGetValue<long>(out var clipId))
                return null;

            var sequence = await client.CallToolAsync("sequence_inspect", new JsonObject(), null, cancellationToken).ConfigureAwait(false);
            if (sequence.IsError || sequence.Json?["audio"] is not JsonArray tracks)
                return null;

            foreach (var candidate in tracks)
            {
                if (candidate?["items"] is JsonArray entries
                    && entries.Any(entry => entry?["clip"] is JsonValue value && value.TryGetValue<long>(out var id) && id == clipId)
                    && candidate["id"] is JsonValue trackId && trackId.TryGetValue<long>(out var number))
                    return JsonValue.Create(number);
            }

            return null;
        }

        /// <summary>
        /// Writes the project (the video, the voice on a track of its own, the sound of the video lowered or taken away, the subtitles as captions) as a FilmCraft project file, to be opened in FilmCraft and worked on
        /// there. The project points at the files it was made from (it does not copy them). The loudness and the drawing of the subtitles into the picture are settings of the export, not of the project;
        /// <see cref="FinalVideoOptions.Output"/> is not written.
        /// </summary>
        public async Task SaveProjectAsync(FinalVideoOptions options, string projectPath, CancellationToken cancellationToken)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(projectPath))!);
            using var client = new McpClient(open());
            try
            {
                await BuildProjectAsync(client, options, cancellationToken).ConfigureAwait(false);
                var saved = await client.CommandAsync("file.saveAs", new JsonObject { ["path"] = Path.GetFullPath(projectPath) }, null, cancellationToken).ConfigureAwait(false);
                if (!File.Exists(projectPath))
                    throw new VoiceOverException("FilmCraft said it saved the project, but the file is not there" + (saved is null ? "." : ": " + saved.ToJsonString()), VoiceOverFailure.FilmCraftFailed);
            }
            catch (Exception ex) when (ex is IOException or ObjectDisposedException or InvalidOperationException or System.Text.Json.JsonException or FormatException)
            {
                throw new VoiceOverException("The conversation with FilmCraft broke: " + ex.Message, VoiceOverFailure.FilmCraftFailed, ex);
            }
        }

        public async Task MakeAsync(FinalVideoOptions options, IProgress<double>? progress, CancellationToken cancellationToken)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(options.Output))!);
            using var client = new McpClient(open());
            try
            {
                var videoItem = await BuildProjectAsync(client, options, cancellationToken).ConfigureAwait(false);

                var export = new JsonObject
                {
                    ["path"] = Path.GetFullPath(options.Output),
                    ["format"] = "h264",
                    // The constant quality of x264: the size follows the picture, where the default of FilmCraft is a rate that makes a small video several times bigger than it needs to be (measured: 4.5 MB against 1.3 MB)
                    ["bitrateMode"] = "crf",
                    ["crf"] = Math.Clamp(options.Crf, 0, 51),
                    ["range"] = "entire",
                    ["wait"] = true,
                };
                if (options.Subtitles is not null)
                {
                    export["burnCaptions"] = options.BurnSubtitles;
                    export["captionSidecar"] = "srt";
                }

                if (options.LoudnessLufs is { } lufs)
                    export["loudnessLufs"] = lufs;

                try
                {
                    var result = await client.CommandAsync("file.exportMedia", export, progress, cancellationToken).ConfigureAwait(false);
                    if (result?["offlineMedia"] is JsonArray { Count: > 0 } offline)
                    {
                        // A file it has no decoder for (it only says so when the video is written) is told apart: the video can be converted and made again
                        var unreadable = offline.Any(o => o is JsonObject entry && entry["item"] is JsonValue item && item.TryGetValue<long>(out var number) && number == videoItem);
                        throw new VoiceOverException(
                            "FilmCraft could not read a file of the project when it wrote the video: " + offline.ToJsonString(),
                            unreadable ? VoiceOverFailure.VideoNotSupported : VoiceOverFailure.FilmCraftFailed);
                    }

                    if (!File.Exists(options.Output))
                        throw new VoiceOverException("FilmCraft said it wrote the video, but the file is not there.", VoiceOverFailure.FilmCraftFailed);
                }
                catch (OperationCanceledException)
                {
                    // A video that was stopped half way is not a video
                    try
                    {
                        File.Delete(options.Output);
                    }
                    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                    {
                        // it is in use or was never made
                    }

                    throw;
                }
            }
            catch (Exception ex) when (ex is IOException or ObjectDisposedException or InvalidOperationException or System.Text.Json.JsonException or FormatException)
            {
                throw new VoiceOverException("The conversation with FilmCraft broke: " + ex.Message, VoiceOverFailure.FilmCraftFailed, ex);
            }
        }
    }
}
