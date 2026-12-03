using System.Text.Json.Nodes;

namespace PhotoLiker.VoiceOver.Tests;

/// <summary>What the finished video and the saved audio are made as: H.265 (the usual) or H.264 for the picture, MP3 (the usual) or WAV for the audio file.</summary>
public class FinalFormatTests
{
    private static string Tone(TempFolder folder, string name, double hertz, double seconds)
    {
        var path = folder.File(name);
        WavFile.Write(path, [.. Enumerable.Range(0, (int)(16000 * seconds)).Select(i => 0.3f * (float)Math.Sin(2 * Math.PI * hertz * i / 16000.0))], 16000);
        return path;
    }

    // ffmpeg's line about the picture of a file ("Stream #0:0: Video: hevc (Main) (hvc1 / 0x31637668), yuv420p ...")
    private static string PictureOf(string file) => RealFfmpeg.Describe(file).Split('\n').First(line => line.Contains("Stream #0:") && line.Contains("Video:"));

    private static int AudioTracks(string file) => RealFfmpeg.Describe(file).Split('\n').Count(line => line.Contains("Stream #0:") && line.Contains("Audio:"));

    // A program that stands in for ffmpeg: it says what a script says and ends as it says (a .cmd file, which Windows starts like a program)
    private static string StandIn(TempFolder folder, string script)
    {
        var path = folder.File("ffmpeg-stand-in.cmd");
        File.WriteAllText(path, "@echo off\r\n" + script + "\r\n");
        return path;
    }

    // FilmCraft in memory: writes the finished video (a copy of a real one) where the export says, and keeps what it was asked to export with
    private static FilmCraftMaker Maker(string finishedVideo, List<JsonNode> exports) => new(() => new FakeServer((method, p) =>
    {
        if (method == "initialize")
            return new JsonObject();
        if (p!["name"]!.GetValue<string>() == "media_import")
        {
            var count = p["arguments"]!["paths"]!.AsArray().Count;
            return FakeServer.Text("{\"errors\":[],\"items\":[" + string.Join(',', Enumerable.Range(1, count)) + "]}");
        }

        if (p["arguments"]!["id"]!.GetValue<string>() == "file.exportMedia")
        {
            exports.Add(p["arguments"]!["params"]!.DeepClone());
            File.Copy(finishedVideo, p["arguments"]!["params"]!["path"]!.GetValue<string>(), overwrite: true);
        }

        return FakeServer.Text("{\"offlineMedia\":[]}");
    }));

    private static VoiceOverWork WorkOf(TempFolder folder, string ffmpeg)
    {
        var video = folder.File("Birthday.mp4");
        File.WriteAllText(video, "video");
        var work = new VoiceOverWork(folder.File("work"), video, ffmpeg) { Language = "en" };
        Directory.CreateDirectory(work.Folder);
        File.WriteAllText(work.VoicePath, "voice");
        return work;
    }

    // ── The settings ────────────────────────────────────────────────────────

    [Fact]
    public void The_video_is_H265_and_the_audio_file_is_MP3_until_the_person_says_otherwise()
    {
        var settings = new VoiceOverSettings();

        Assert.Equal(FinalVideoCodec.H265, settings.VideoCodec);
        Assert.Equal(AudioFileFormat.Mp3, settings.AudioFormat);
    }

    [Fact]
    public void The_two_choices_are_kept_with_the_other_values_by_their_names_and_read_back()
    {
        using var folder = new TempFolder();

        Assert.True(new VoiceOverSettings { VideoCodec = FinalVideoCodec.H264, AudioFormat = AudioFileFormat.Wav, VideoCrf = 18 }.Save(folder.File("s.json")));
        var read = VoiceOverSettings.Load(folder.File("s.json"));

        Assert.Equal(FinalVideoCodec.H264, read.VideoCodec);
        Assert.Equal(AudioFileFormat.Wav, read.AudioFormat);
        Assert.Equal(18, read.VideoCrf);
        var text = File.ReadAllText(folder.File("s.json"));
        Assert.Contains("\"H264\"", text); // the names are written, so a person can edit the file
        Assert.Contains("\"Wav\"", text);
    }

    [Fact]
    public void A_file_from_before_the_choices_gives_the_usual_ones_and_a_value_that_means_nothing_is_put_right()
    {
        using var folder = new TempFolder();
        File.WriteAllText(folder.File("old.json"), "{ \"Speed\": 1.1, \"Engine\": \"piper\" }");

        var old = VoiceOverSettings.Load(folder.File("old.json"));
        var wild = new VoiceOverSettings { VideoCodec = (FinalVideoCodec)42, AudioFormat = (AudioFileFormat)(-3) }.Normalized();

        Assert.Equal((FinalVideoCodec.H265, AudioFileFormat.Mp3), (old.VideoCodec, old.AudioFormat));
        Assert.Equal((FinalVideoCodec.H265, AudioFileFormat.Mp3), (wild.VideoCodec, wild.AudioFormat));
        Assert.Equal(1.1, old.Speed);
    }

    // ── The quality ─────────────────────────────────────────────────────────

    [Theory]
    [InlineData(20, 25)]
    [InlineData(23, 28)] // x264's usual and x265's usual: the same look
    [InlineData(35, 40)]
    [InlineData(48, 51)] // the scale ends at 51
    public void H265_has_the_CRF_that_looks_like_the_one_of_H264(int h264, int expected) => Assert.Equal(expected, VideoRecoder.H265Crf(h264));

    [Theory]
    [InlineData(20, FinalVideoCodec.H264, 20)] // as it was asked
    [InlineData(20, FinalVideoCodec.H265, 14)] // written close to lossless, for the second encoding to start from
    [InlineData(30, FinalVideoCodec.H265, 14)]
    [InlineData(10, FinalVideoCodec.H265, 10)] // a better quality than that is kept
    public void FilmCraft_writes_the_picture_at_the_quality_that_the_codec_needs(int asked, FinalVideoCodec codec, int expected) =>
        Assert.Equal(expected, VideoRecoder.FilmCraftCrf(asked, codec));

    [Theory]
    [InlineData("out_time_us=2500000", 10.0, true, 0.25)]
    [InlineData("  out_time_us=5000000  ", 10.0, true, 0.5)]
    [InlineData("out_time_us=99000000", 10.0, true, 1.0)] // never more than all of it
    [InlineData("progress=end", 10.0, true, 1.0)]
    [InlineData("out_time_us=N/A", 10.0, false, 0.0)] // before the first frame
    [InlineData("frame=40", 10.0, false, 0.0)]
    [InlineData("out_time_us=2500000", 0.0, false, 0.0)] // a length that is not known says nothing
    public void The_progress_report_of_ffmpeg_says_how_far_the_video_is(string line, double seconds, bool isPosition, double expected)
    {
        Assert.Equal(isPosition, VideoRecoder.TryParseProgress(line, seconds, out var fraction));
        Assert.Equal(expected, fraction, 3);
    }

    // ── The picture made H.265 (real ffmpeg) ────────────────────────────────

    [Fact]
    public async Task A_video_is_made_H265_in_its_place_with_its_sound_copied_and_its_length_kept()
    {
        if (RealFfmpeg.Path is null)
            return;

        using var folder = new TempFolder();
        var video = RealFfmpeg.MakeVideo(folder.Path, "finished.mp4", 3, Tone(folder, "voice.wav", 300, 3), "libx264")!;
        Assert.Contains("Video: h264", PictureOf(video));
        var progress = new List<double>();

        await new VideoRecoder(RealFfmpeg.Path).ToH265Async(video, 20, new Progress<double>(progress.Add), CancellationToken.None);

        var picture = PictureOf(video);
        Assert.Contains("Video: hevc", picture);
        Assert.Contains("hvc1", picture); // the tag that Windows, Apple and phones play
        Assert.Contains("yuv420p", picture);
        var all = RealFfmpeg.Describe(video);
        Assert.Contains("Audio: aac", all); // the sound is the one it was
        Assert.Equal(1, AudioTracks(video));
        Assert.Matches(@"Duration: 00:00:0[23]\.", all);
        Assert.Empty(Directory.EnumerateFiles(folder.Path, "*.part.mp4")); // nothing is left over
        await Task.Delay(100); // the reports come on another thread
        Assert.NotEmpty(progress);
        Assert.Equal(1.0, progress.Max(), 3);
        Assert.All(progress, fraction => Assert.InRange(fraction, 0, 1));
    }

    [Fact]
    public async Task A_video_that_is_not_there_or_is_not_a_video_is_said_and_what_is_there_is_left_as_it_was()
    {
        if (RealFfmpeg.Path is null)
            return;

        using var folder = new TempFolder();
        var recoder = new VideoRecoder(RealFfmpeg.Path);
        var gone = await Assert.ThrowsAsync<VoiceOverException>(() => recoder.ToH265Async(folder.File("nothing.mp4"), 20, null, CancellationToken.None));
        Assert.Equal(VoiceOverFailure.VideoFailed, gone.Reason);

        var notAVideo = folder.File("pretend.mp4");
        File.WriteAllText(notAVideo, "a pretend video");
        var failure = await Assert.ThrowsAsync<VoiceOverException>(() => recoder.ToH265Async(notAVideo, 20, null, CancellationToken.None));

        Assert.Equal(VoiceOverFailure.VideoFailed, failure.Reason);
        Assert.Contains("H.265", failure.Message);
        Assert.Equal("a pretend video", File.ReadAllText(notAVideo));
        Assert.Empty(Directory.EnumerateFiles(folder.Path, "*.part*"));
    }

    [Fact]
    public async Task A_video_that_is_stopped_before_it_is_made_H265_is_left_as_it_was()
    {
        if (RealFfmpeg.Path is null)
            return;

        using var folder = new TempFolder();
        var video = RealFfmpeg.MakeVideo(folder.Path, "finished.mp4", 2, Tone(folder, "voice.wav", 300, 2), "libx264")!;
        var before = File.ReadAllBytes(video);
        using var stop = new CancellationTokenSource();
        await stop.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => new VideoRecoder(RealFfmpeg.Path).ToH265Async(video, 20, null, stop.Token));

        Assert.Equal(before, File.ReadAllBytes(video));
        Assert.Empty(Directory.EnumerateFiles(folder.Path, "*.part*"));
    }

    // ── What the work does with it ──────────────────────────────────────────

    [Fact]
    public async Task With_H265_FilmCraft_writes_the_picture_close_to_lossless_and_the_finished_video_is_H265_and_with_H264_it_is_as_FilmCraft_wrote_it()
    {
        if (RealFfmpeg.Path is null)
            return;

        using var folder = new TempFolder();
        var finished = RealFfmpeg.MakeVideo(folder.Path, "finished.mp4", 2, Tone(folder, "voice.wav", 300, 2), "libx264")!;
        var work = WorkOf(folder, RealFfmpeg.Path);
        var exports = new List<JsonNode>();
        var recoding = new List<double>();

        await work.MakeVideoAsync(Maker(finished, exports), new VoiceOverSettings { VideoCodec = FinalVideoCodec.H265, VideoCrf = 20 }, "en", false, null, null, CancellationToken.None, null, new Progress<double>(recoding.Add));

        Assert.Equal("h264", exports[0]["format"]!.GetValue<string>()); // FilmCraft has no H.265 encoder: it writes H.264 ...
        Assert.Equal(14, exports[0]["crf"]!.GetValue<int>()); // ... at a quality the second encoding can start from
        Assert.Contains("Video: hevc", PictureOf(work.OutputPath)); // ... and the video that is there is H.265
        await Task.Delay(100);
        Assert.NotEmpty(recoding);

        exports.Clear();
        await work.MakeVideoAsync(Maker(finished, exports), new VoiceOverSettings { VideoCodec = FinalVideoCodec.H264, VideoCrf = 20 }, "en", false, null, null, CancellationToken.None);

        Assert.Equal(20, exports[0]["crf"]!.GetValue<int>()); // as it was asked
        Assert.Contains("Video: h264", PictureOf(work.OutputPath)); // nothing more is done to it
    }

    [Fact]
    public async Task A_video_made_H265_can_have_the_original_sound_as_a_second_track_too()
    {
        if (RealFfmpeg.Path is null)
            return;

        using var folder = new TempFolder();
        var finished = RealFfmpeg.MakeVideo(folder.Path, "finished.mp4", 2, Tone(folder, "voice.wav", 300, 2), "libx264")!;
        var original = RealFfmpeg.MakeVideo(folder.Path, "orig.mp4", 2, Tone(folder, "orig.wav", 440, 2))!;
        var work = new VoiceOverWork(folder.File("work"), original, RealFfmpeg.Path) { Language = "en" };
        Directory.CreateDirectory(work.Folder);
        File.Copy(Tone(folder, "voice-of-work.wav", 300, 2), work.VoicePath);

        await work.MakeVideoAsync(Maker(finished, []), new VoiceOverSettings { VideoCodec = FinalVideoCodec.H265, KeepOriginalTrack = true }, "en", false, null, null, CancellationToken.None, "uk");

        Assert.Contains("Video: hevc", PictureOf(work.OutputPath)); // the picture is still the H.265 one (it was copied, not encoded a third time)
        Assert.Equal(2, AudioTracks(work.OutputPath));
    }

    [Fact]
    public async Task When_ffmpeg_cannot_make_the_video_H265_it_is_said_and_the_video_FilmCraft_wrote_stays()
    {
        using var folder = new TempFolder();
        var work = WorkOf(folder, StandIn(folder, "echo Unknown encoder 'libx265' 1>&2\r\nexit /b 1"));
        var written = folder.File("written.mp4");
        File.WriteAllText(written, "what FilmCraft wrote");

        var failure = await Assert.ThrowsAsync<VoiceOverException>(() => work.MakeVideoAsync(Maker(written, []), new VoiceOverSettings { VideoCodec = FinalVideoCodec.H265 }, "en", false, null, null, CancellationToken.None));

        Assert.Equal(VoiceOverFailure.VideoFailed, failure.Reason);
        Assert.Contains("libx265", failure.Message);
        Assert.Equal("what FilmCraft wrote", File.ReadAllText(work.OutputPath)); // the person can still use it
    }

    [Fact]
    public async Task A_video_that_is_stopped_while_it_is_made_H265_is_not_left_behind_as_if_it_were_finished()
    {
        using var folder = new TempFolder();
        var work = WorkOf(folder, StandIn(folder, "ping -n 30 127.0.0.1 >nul")); // an ffmpeg that takes its time
        var written = folder.File("written.mp4");
        File.WriteAllText(written, "what FilmCraft wrote");
        using var stop = new CancellationTokenSource();
        stop.CancelAfter(700);

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => work.MakeVideoAsync(Maker(written, []), new VoiceOverSettings { VideoCodec = FinalVideoCodec.H265 }, "en", false, null, null, stop.Token));

        Assert.False(File.Exists(work.OutputPath));
        Assert.Empty(Directory.EnumerateFiles(work.Folder, "*.part*"));
    }

    // ── The audio file ──────────────────────────────────────────────────────

    [Theory]
    [InlineData(AudioFileFormat.Mp3, ".mp3", "Birthday.uk.mp3")]
    [InlineData(AudioFileFormat.Wav, ".wav", "Birthday.uk.wav")]
    public void The_audio_is_offered_under_the_name_of_the_video_and_the_language_with_the_ending_of_the_kind(AudioFileFormat format, string ending, string name)
    {
        using var folder = new TempFolder();
        var work = new VoiceOverWork(folder.File("work"), folder.File("Birthday.mp4"));

        Assert.Equal(ending, AudioExporter.Extension(format));
        Assert.Equal(name, work.AudioFileName("uk", format));
        Assert.Contains(AudioExporter.Extension(format), AudioExporter.Extensions); // and it is a kind that can be saved
    }
}
