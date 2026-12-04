using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace PhotoLiker.VoiceOver.Tests;

public class SecondAudioTrackTests
{
    private static string Tone(TempFolder folder, string name, double hertz, double seconds, float amplitude = 0.3f)
    {
        var path = folder.File(name);
        WavFile.Write(path, [.. Enumerable.Range(0, (int)(16000 * seconds)).Select(i => amplitude * (float)Math.Sin(2 * Math.PI * hertz * i / 16000.0))], 16000);
        return path;
    }

    // The lines of the audio tracks in what ffmpeg says about a file: "Stream #0:1[0x2](eng): Audio: aac ..."
    private static List<string> AudioLines(string file) => [.. RealFfmpeg.Describe(file).Split('\n').Where(line => line.Contains("Stream #0:") && line.Contains("Audio:"))];

    [Theory]
    [InlineData("uk", "ukr", "Ukrainian")]
    [InlineData("en", "eng", "English")]
    [InlineData("ru", "rus", "Russian")]
    [InlineData("DE", "deu", "German")]
    [InlineData(" fr ", "fra", "French")]
    public void A_language_is_told_to_the_player_by_its_three_letter_code_and_its_name_in_english(string code, string three, string name)
    {
        Assert.Equal(three, SecondAudioTrack.ThreeLetterCode(code));
        Assert.Equal(name, SecondAudioTrack.LanguageName(code));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("  ")]
    [InlineData("zz-not-a-language")]
    public void A_language_that_is_not_known_is_undetermined_not_a_wrong_one(string? code)
    {
        Assert.Equal("und", SecondAudioTrack.ThreeLetterCode(code));
    }

    [Fact]
    public async Task The_original_sound_becomes_the_second_audio_track_after_the_voice_each_with_its_language_and_name()
    {
        if (RealFfmpeg.Path is null)
            return;

        using var folder = new TempFolder();
        var finished = RealFfmpeg.MakeVideo(folder.Path, "finished.mp4", 3, Tone(folder, "voice.wav", 300, 3), "libx264")!;
        var original = RealFfmpeg.MakeVideo(folder.Path, "orig.mp4", 3, Tone(folder, "orig.wav", 440, 3))!;

        await new SecondAudioTrack(RealFfmpeg.Path).AddAsync(finished, original, "en", "uk", CancellationToken.None);

        var streams = RealFfmpeg.Describe(finished);
        var audio = AudioLines(finished);
        Assert.Equal(2, audio.Count);
        Assert.Contains("(eng)", audio[0]); // the voice is first: it is the one that plays
        Assert.Contains("(ukr)", audio[1]);
        Assert.Matches(@"handler_name\s*:\s*English", streams);
        Assert.Matches(@"handler_name\s*:\s*Original \(Ukrainian\)", streams);
        Assert.Single(Regex.Matches(streams, "Video: h264")); // the picture is still the one FilmCraft wrote (it was copied, not encoded again)
        Assert.Matches(@"Duration: 00:00:0[23]", streams);
        Assert.Empty(Directory.EnumerateFiles(folder.Path, "*.part.mp4")); // nothing is left over
    }

    [Fact]
    public async Task The_second_track_is_the_original_and_the_first_is_left_as_it_was()
    {
        if (RealFfmpeg.Path is null)
            return;

        using var folder = new TempFolder();
        // The voice is quiet and the original loud: told apart by how loud each track is
        var finished = RealFfmpeg.MakeVideo(folder.Path, "finished.mp4", 3, Tone(folder, "voice.wav", 300, 3, amplitude: 0.05f), "libx264")!;
        var original = Tone(folder, "orig.wav", 440, 3, amplitude: 0.6f);

        await new SecondAudioTrack(RealFfmpeg.Path).AddAsync(finished, original, "en", null, CancellationToken.None);

        RealFfmpeg.Execute("-i", finished, "-map", "0:a:0", "-ac", "1", "-ar", "16000", folder.File("first.wav"));
        RealFfmpeg.Execute("-i", finished, "-map", "0:a:1", "-ac", "1", "-ar", "16000", folder.File("second.wav"));
        var first = WavFile.Read(folder.File("first.wav")).Samples.Max(Math.Abs);
        var second = WavFile.Read(folder.File("second.wav")).Samples.Max(Math.Abs);
        Assert.InRange(first, 0.03, 0.09);
        Assert.InRange(second, 0.45, 0.75);

        // The language of the original is not known: it is not told wrongly
        Assert.Contains("(und)", AudioLines(finished)[1]);
        Assert.Matches(@"handler_name\s*:\s*Original\s*\n", RealFfmpeg.Describe(finished));
    }

    [Fact]
    public async Task A_sound_that_is_longer_than_the_video_is_cut_where_the_video_ends()
    {
        if (RealFfmpeg.Path is null)
            return;

        using var folder = new TempFolder();
        var finished = RealFfmpeg.MakeVideo(folder.Path, "finished.mp4", 3, Tone(folder, "voice.wav", 300, 3), "libx264")!;

        await new SecondAudioTrack(RealFfmpeg.Path).AddAsync(finished, Tone(folder, "long.wav", 440, 8), "en", "uk", CancellationToken.None);

        Assert.Matches(@"Duration: 00:00:0[23]\.", RealFfmpeg.Describe(finished)); // not 8 seconds
        Assert.Equal(2, AudioLines(finished).Count);
    }

    [Fact]
    public async Task An_original_with_no_sound_is_said_and_the_video_is_left_as_it_was()
    {
        if (RealFfmpeg.Path is null)
            return;

        using var folder = new TempFolder();
        var finished = RealFfmpeg.MakeVideo(folder.Path, "finished.mp4", 2, Tone(folder, "voice.wav", 300, 2), "libx264")!;
        var silent = RealFfmpeg.MakeVideo(folder.Path, "silent.mp4", 2)!; // no sound track at all
        var before = File.ReadAllBytes(finished);

        var failure = await Assert.ThrowsAsync<VoiceOverException>(() => new SecondAudioTrack(RealFfmpeg.Path).AddAsync(finished, silent, "en", "uk", CancellationToken.None));

        Assert.Equal(VoiceOverFailure.NoSound, failure.Reason);
        Assert.Contains("silent.mp4", failure.Message);
        Assert.Equal(before, File.ReadAllBytes(finished));
        Assert.Empty(Directory.EnumerateFiles(folder.Path, "*.part.mp4"));

        // Files that are not there are said too
        var gone = await Assert.ThrowsAsync<VoiceOverException>(() => new SecondAudioTrack(RealFfmpeg.Path).AddAsync(finished, folder.File("nothing.wav"), "en", "uk", CancellationToken.None));
        Assert.Equal(VoiceOverFailure.SoundFailed, gone.Reason);
        await Assert.ThrowsAsync<VoiceOverException>(() => new SecondAudioTrack(RealFfmpeg.Path).AddAsync(folder.File("nothing.mp4"), silent, "en", "uk", CancellationToken.None));
    }

    // ── What the work does with it ──────────────────────────────────────────

    // FilmCraft in memory: it imports what it is given and writes the finished video (a copy of the video that is given) where it is told
    private static FilmCraftMaker Maker(string finishedVideo, List<int>? imported = null) => new(() => new FakeServer((method, p) =>
    {
        if (method == "initialize")
            return new JsonObject();
        if (p!["name"]!.GetValue<string>() == "media_import")
        {
            var count = p["arguments"]!["paths"]!.AsArray().Count;
            imported?.Add(count);
            return FakeServer.Text("{\"errors\":[],\"items\":[" + string.Join(',', Enumerable.Range(1, count)) + "]}");
        }

        if (p["arguments"]!["id"]!.GetValue<string>() == "file.exportMedia")
            File.Copy(finishedVideo, p["arguments"]!["params"]!["path"]!.GetValue<string>(), overwrite: true);
        return FakeServer.Text("{\"offlineMedia\":[]}");
    }));

    [Fact]
    public async Task With_the_setting_on_the_finished_video_has_the_sound_of_the_video_as_its_second_track_and_with_it_off_it_has_one()
    {
        if (RealFfmpeg.Path is null)
            return;

        using var folder = new TempFolder();
        var video = RealFfmpeg.MakeVideo(folder.Path, "Birthday.mp4", 3, Tone(folder, "sound.wav", 440, 3, amplitude: 0.6f), "libx264")!;
        var finished = RealFfmpeg.MakeVideo(folder.Path, "finished.mp4", 3, Tone(folder, "voice.wav", 300, 3, amplitude: 0.05f), "libx264")!;
        var work = new VoiceOverWork(folder.File("work"), video, RealFfmpeg.Path) { Language = "en" };
        Directory.CreateDirectory(work.Folder);
        File.Copy(Tone(folder, "voice-of-work.wav", 300, 3), work.VoicePath);

        await work.MakeVideoAsync(Maker(finished), new VoiceOverSettings { VideoCodec = FinalVideoCodec.H264, Original = OriginalSound.Mute }, "en", false, null, null, CancellationToken.None, "uk");
        Assert.Single(AudioLines(work.OutputPath));

        await work.MakeVideoAsync(Maker(finished), new VoiceOverSettings { VideoCodec = FinalVideoCodec.H264, Original = OriginalSound.Mute, KeepOriginalTrack = true }, "en", false, null, null, CancellationToken.None, "uk");

        var audio = AudioLines(work.OutputPath);
        Assert.Equal(2, audio.Count);
        Assert.Contains("(eng)", audio[0]);
        Assert.Contains("(ukr)", audio[1]);
        RealFfmpeg.Execute("-i", work.OutputPath, "-map", "0:a:1", "-ac", "1", "-ar", "16000", folder.File("second.wav"));
        Assert.InRange(WavFile.Read(folder.File("second.wav")).Samples.Max(Math.Abs), 0.4, 0.8); // the sound of the video (the loud one)
    }

    [Fact]
    public async Task A_video_with_no_sound_has_no_original_to_keep_and_that_is_not_a_failure()
    {
        if (RealFfmpeg.Path is null)
            return;

        using var folder = new TempFolder();
        var video = RealFfmpeg.MakeVideo(folder.Path, "silent.mp4", 3, null, "libx264")!;
        var finished = RealFfmpeg.MakeVideo(folder.Path, "finished.mp4", 3, Tone(folder, "voice.wav", 300, 3), "libx264")!;
        var work = new VoiceOverWork(folder.File("work"), video, RealFfmpeg.Path) { Language = "en" };
        Directory.CreateDirectory(work.Folder);
        File.Copy(Tone(folder, "voice-of-work.wav", 300, 3), work.VoicePath);

        // The second track is asked for, and there is nothing to put in it: the video is made with the voice alone
        await work.MakeVideoAsync(Maker(finished), new VoiceOverSettings { VideoCodec = FinalVideoCodec.H264, Original = OriginalSound.Mute, KeepOriginalTrack = true }, "en", false, null, null, CancellationToken.None, "uk");

        Assert.Single(AudioLines(work.OutputPath));
    }

    [Fact]
    public async Task The_sound_recorded_separately_is_the_original_when_there_is_one()
    {
        if (RealFfmpeg.Path is null)
            return;

        using var folder = new TempFolder();
        var video = RealFfmpeg.MakeVideo(folder.Path, "Birthday.mp4", 3, Tone(folder, "sound.wav", 440, 3, amplitude: 0.05f), "libx264")!; // a quiet sound
        var finished = RealFfmpeg.MakeVideo(folder.Path, "finished.mp4", 3, Tone(folder, "voice.wav", 300, 3), "libx264")!;
        var work = new VoiceOverWork(folder.File("work"), video, RealFfmpeg.Path) { Language = "en" };
        Directory.CreateDirectory(work.Folder);
        File.Copy(Tone(folder, "voice-of-work.wav", 300, 3), work.VoicePath);
        work.SetAlternativeAudio(Tone(folder, "mic.wav", 220, 3, amplitude: 0.6f)); // the loud recording

        // The sound of the video is taken away from the mix, and the recording is the original that is kept
        await work.MakeVideoAsync(Maker(finished), new VoiceOverSettings { VideoCodec = FinalVideoCodec.H264, Original = OriginalSound.Mute, KeepOriginalTrack = true }, "en", false, null, null, CancellationToken.None, "uk");

        Assert.Equal(2, AudioLines(work.OutputPath).Count);
        RealFfmpeg.Execute("-i", work.OutputPath, "-map", "0:a:1", "-ac", "1", "-ar", "16000", folder.File("second.wav"));
        Assert.InRange(WavFile.Read(folder.File("second.wav")).Samples.Max(Math.Abs), 0.4, 0.8);
    }

    [Fact]
    public async Task A_sound_that_is_gone_is_found_out_before_the_video_is_made_not_after_it()
    {
        using var folder = new TempFolder();
        var video = folder.File("v.mp4");
        File.WriteAllText(video, "video");
        var work = new VoiceOverWork(folder.File("work"), video);
        Directory.CreateDirectory(work.Folder);
        File.WriteAllText(work.VoicePath, "voice");
        work.SetAlternativeAudio(folder.File("mic.wav")); // not there
        var imported = new List<int>();

        var failure = await Assert.ThrowsAsync<VoiceOverException>(() => work.MakeVideoAsync(Maker(video, imported), new VoiceOverSettings { VideoCodec = FinalVideoCodec.H264, Original = OriginalSound.Mute, KeepOriginalTrack = true }, "en", false, null, null, CancellationToken.None));

        Assert.Equal(VoiceOverFailure.NotReady, failure.Reason);
        Assert.Empty(imported); // FilmCraft was not asked for anything
    }

    [Fact]
    public void The_second_track_is_off_by_default_and_is_kept_with_the_other_values()
    {
        using var folder = new TempFolder();
        Assert.False(new VoiceOverSettings().KeepOriginalTrack);

        new VoiceOverSettings { KeepOriginalTrack = true }.Save(folder.File("s.json"));

        Assert.True(VoiceOverSettings.Load(folder.File("s.json")).KeepOriginalTrack);
    }
}
