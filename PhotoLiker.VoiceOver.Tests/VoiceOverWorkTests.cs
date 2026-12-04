using System.Text.Json.Nodes;
using Xunit.Abstractions;

namespace PhotoLiker.VoiceOver.Tests;

/// <summary>A voice engine of the tests: says nothing of sense (a tone as long as the text), and counts what it was asked to say.</summary>
internal sealed class ToneEngine(string id = "tone") : IVoiceEngine
{
    public string Id => id;

    public List<(string Text, string Voice, double Speed)> Said { get; } = [];

    public Task<IReadOnlyList<VoiceInfo>> VoicesAsync(string language, CancellationToken cancellationToken) => Task.FromResult<IReadOnlyList<VoiceInfo>>(
        [new VoiceInfo(id, "low", "Low", language), new VoiceInfo(id, "high", "High", language)]);

    public Task SynthesizeAsync(string text, VoiceInfo voice, double speed, string wavPath, CancellationToken cancellationToken)
    {
        Said.Add((text, voice.Id, speed));
        var hertz = voice.Id == "low" ? 150 : 300;
        WavFile.Write(wavPath, [.. Enumerable.Range(0, (int)(24000 * 0.05 * text.Length)).Select(i => 0.4f * (float)Math.Sin(2 * Math.PI * hertz * i / 24000.0))], 24000);
        return Task.CompletedTask;
    }
}

public class VoiceOverSettingsTests
{
    [Fact]
    public void The_settings_are_kept_in_a_file_and_read_back()
    {
        using var folder = new TempFolder();
        var settings = new VoiceOverSettings { SourceLanguage = "uk", TargetLanguage = "en", Speakers = 3, Engine = "windows", Speed = 1.2, Original = OriginalSound.Mute, Glossary = "Olena = Lena" };

        Assert.True(settings.Save(folder.File("s.json")));
        var read = VoiceOverSettings.Load(folder.File("s.json"));

        Assert.Equal("uk", read.SourceLanguage);
        Assert.Equal("en", read.TargetLanguage);
        Assert.Equal(3, read.Speakers);
        Assert.Equal("windows", read.Engine);
        Assert.Equal(1.2, read.Speed);
        Assert.Equal(OriginalSound.Mute, read.Original);
        Assert.Equal("Olena = Lena", read.Glossary);
        Assert.Contains("\"Mute\"", File.ReadAllText(folder.File("s.json"))); // the names are written, so a person can edit the file
    }

    [Fact]
    public void The_places_of_the_splitters_are_kept_with_the_other_values_and_are_nothing_by_default()
    {
        using var folder = new TempFolder();
        Assert.Equal((0, 0, 0, 0), (new VoiceOverSettings().StepsWidth, new VoiceOverSettings().SideWidth, new VoiceOverSettings().PreviewHeight, new VoiceOverSettings().SpeakersHeight));

        new VoiceOverSettings { StepsWidth = 420, SideWidth = 380, PreviewHeight = 250, SpeakersHeight = 180 }.Save(folder.File("s.json"));
        var read = VoiceOverSettings.Load(folder.File("s.json"));

        Assert.Equal((420, 380, 250, 180), (read.StepsWidth, read.SideWidth, read.PreviewHeight, read.SpeakersHeight));
        var wild = new VoiceOverSettings { StepsWidth = -5, SideWidth = 999999, PreviewHeight = -1, SpeakersHeight = 70000 }.Normalized();
        Assert.Equal((0, 5000, 0, 5000), (wild.StepsWidth, wild.SideWidth, wild.PreviewHeight, wild.SpeakersHeight));
    }

    [Fact]
    public void A_file_that_is_missing_or_broken_gives_the_defaults()
    {
        using var folder = new TempFolder();
        File.WriteAllText(folder.File("bad.json"), "{{{");

        foreach (var settings in new[] { VoiceOverSettings.Load(folder.File("none.json")), VoiceOverSettings.Load(folder.File("bad.json")) })
        {
            Assert.Equal("auto", settings.SourceLanguage);
            Assert.Equal("", settings.TargetLanguage);
            Assert.Equal("piper", settings.Engine);
            Assert.Equal(OriginalSound.Mute, settings.Original); // the sound of the video is taken away: the new voice is all there is
            Assert.False(settings.BurnSubtitles); // and the subtitles are not drawn into the picture
            Assert.Equal(-14, settings.LoudnessLufs);
            Assert.True(settings.NormalizeSound);
        }
    }

    [Theory]
    [InlineData("piper")]
    [InlineData("kokoro")]
    [InlineData("windows")]
    [InlineData("openai")]
    [InlineData("gemini")]
    public void Every_voice_source_is_kept_as_it_is_and_a_name_nobody_knows_gives_the_default(string engine)
    {
        Assert.Equal(engine, new VoiceOverSettings { Engine = engine }.Normalized().Engine);
        Assert.Equal("piper", new VoiceOverSettings { Engine = engine + "-2" }.Normalized().Engine);
    }

    [Fact]
    public void Every_value_is_put_inside_its_range()
    {
        var settings = new VoiceOverSettings
        {
            SourceLanguage = "  UK ", TargetLanguage = " EN ", Speakers = 99, Engine = "nonsense", Speed = 9, OpenAiModel = "  ", OriginalDb = 5, LoudnessLufs = -100, Glossary = null!, FilmCraftPath = null!,
        }.Normalized();

        Assert.Equal("uk", settings.SourceLanguage);
        Assert.Equal("en", settings.TargetLanguage);
        Assert.Equal(8, settings.Speakers);
        Assert.Equal("piper", settings.Engine);
        Assert.Equal(VoiceOverSettings.MaxSpeed, settings.Speed);
        Assert.Equal(35, new VoiceOverSettings { VideoCrf = 99 }.Normalized().VideoCrf);
        Assert.Equal(10, new VoiceOverSettings { VideoCrf = -5 }.Normalized().VideoCrf);
        Assert.Equal(20, new VoiceOverSettings().VideoCrf);
        Assert.Equal(CloudSpeechEngine.DefaultModel(SpeechService.OpenAi), settings.OpenAiModel);
        Assert.Equal(0, settings.OriginalDb);
        Assert.Equal(-40, settings.LoudnessLufs);
        Assert.Equal("", settings.Glossary);
        Assert.Equal("", settings.FilmCraftPath);
        Assert.Equal(VoiceOverSettings.MinSpeed, new VoiceOverSettings { Speed = double.NaN, OriginalDb = double.NaN }.Normalized().Speed > 0 ? VoiceOverSettings.MinSpeed : 0);
    }
}

public class VoiceOverWorkTests(ITestOutputHelper output)
{
    private static Script TwoSpeakers() => new()
    {
        Language = "uk",
        Speakers = [new ScriptSpeaker { Number = 0 }, new ScriptSpeaker { Number = 1 }],
        Lines =
        [
            new ScriptLine { Start = 0.5, End = 2, Speaker = 0, Text = "Привіт, як справи?" },
            new ScriptLine { Start = 2.5, End = 4, Speaker = 1, Text = "Усе добре, дякую." },
            new ScriptLine { Start = 5, End = 6, Speaker = 0, Text = "Чудово." },
        ],
    };

    [Fact]
    public void The_files_of_the_work_are_in_one_folder_named_after_the_video()
    {
        var work = new VoiceOverWork(VoiceOverWork.DefaultFolder(@"D:\Videos\Birthday.mp4"), @"D:\Videos\Birthday.mp4") { Language = "uk" };

        Assert.Equal(@"D:\Videos\Birthday voice-over", work.Folder);

        // What belongs to the video as it is (its sound, the words, who speaks, the script) does not depend on the language of the voice
        Assert.Equal(@"D:\Videos\Birthday voice-over\original-audio.wav", work.AudioPath);
        Assert.Equal(@"D:\Videos\Birthday voice-over\transcript.json", work.TranscriptPath);
        Assert.Equal(@"D:\Videos\Birthday voice-over\speakers.json", work.SpeakersPath);
        Assert.Equal(@"D:\Videos\Birthday voice-over\script.json", work.ScriptPath);

        // What the voice makes has the language it speaks in its name
        Assert.Equal(@"D:\Videos\Birthday voice-over\phrases\uk", work.PhrasesFolder);
        Assert.Equal(@"D:\Videos\Birthday voice-over\voice.uk.wav", work.VoicePath);
        Assert.Equal(@"D:\Videos\Birthday voice-over\subtitles.uk.srt", work.SubtitlesPath);
        Assert.Equal(@"D:\Videos\Birthday voice-over\Birthday (voice).uk.mp4", work.OutputPath);
        Assert.Equal(@"D:\Videos\Birthday voice-over\Birthday (voice).uk.fcproj", work.ProjectPath);
        Assert.Equal(Path.ChangeExtension(work.OutputPath, ".srt"), work.OutputSubtitlesPath("uk")); // where FilmCraft puts the subtitles beside the video: they have the same name
        Assert.Contains(".und.", new VoiceOverWork(@"D:\w", @"D:\Birthday.mp4").VoicePath); // a language that is not known is und

        // The subtitles have the language in their names (the code of the language: Ukrainian is uk)
        Assert.Equal("Birthday.uk.srt", work.SubtitlesFileName("uk"));
        Assert.Equal("Birthday.en.srt", work.SubtitlesFileName(" EN "));
        Assert.Equal("Birthday.und.srt", work.SubtitlesFileName(""));
        Assert.Equal(@"D:\Videos\Birthday voice-over\Birthday (voice).uk.srt", work.OutputSubtitlesPath("uk"));
        Assert.Equal(["uk", "ru", "en", "und"], new string?[] { "uk", "RU", "en", null }.Select(VoiceOverWork.LanguageTag));
    }

    [Fact]
    public void The_subtitles_that_were_made_are_copied_where_the_person_says_and_not_before_they_are_made()
    {
        using var folder = new TempFolder();
        var work = new VoiceOverWork(folder.File("work"), folder.File("Birthday.mp4"));

        var target = folder.File("out/deeper/Birthday.en.srt");
        var early = Assert.Throws<VoiceOverException>(() => work.ExportSubtitles(target));
        Assert.Equal(VoiceOverFailure.NotReady, early.Reason);
        Assert.False(File.Exists(target));

        Directory.CreateDirectory(work.Folder);
        File.WriteAllText(work.SubtitlesPath, "the cues");
        work.ExportSubtitles(target); // the folder is made

        Assert.Equal("the cues", File.ReadAllText(target));
        Assert.Equal("the cues", File.ReadAllText(work.SubtitlesPath)); // a copy: the file of the work stays
        File.WriteAllText(work.SubtitlesPath, "newer cues");
        work.ExportSubtitles(target); // the person was asked about replacing it
        Assert.Equal("newer cues", File.ReadAllText(target));
    }

    [Fact]
    public void A_sound_recorded_separately_is_kept_in_the_folder_and_found_again()
    {
        using var folder = new TempFolder();
        var work = new VoiceOverWork(folder.File("work"), folder.File("v.mp4"));
        Assert.Null(work.AlternativeAudio);
        Assert.Equal(folder.File("v.mp4"), work.SoundSource); // the sound of the video

        work.SetAlternativeAudio(folder.File("mic recording.wav"));

        Assert.Equal(folder.File("mic recording.wav"), work.AlternativeAudio);
        Assert.Equal(folder.File("mic recording.wav"), work.SoundSource);
        Assert.Equal(folder.File("mic recording.wav"), new VoiceOverWork(folder.File("work"), folder.File("v.mp4")).AlternativeAudio); // the next time

        work.SetAlternativeAudio("  ");
        Assert.Null(work.AlternativeAudio);
        Assert.False(File.Exists(work.AlternativeAudioFile));
        Assert.Null(new VoiceOverWork(folder.File("work"), folder.File("v.mp4")).AlternativeAudio);
        work.SetAlternativeAudio(null); // nothing to clear: no failure
    }

    [Fact]
    public void What_the_person_told_the_AI_about_the_video_is_kept_in_the_folder_of_the_video_and_found_again()
    {
        using var folder = new TempFolder();
        var work = new VoiceOverWork(folder.File("work"), folder.File("v.mp4"));
        Assert.Equal(string.Empty, work.AiNotes);
        Assert.False(Directory.Exists(work.Folder)); // asking for nothing makes nothing

        work.SetAiNotes("  Zlata is a girl of five.\r\nTwo languages mixed.  ");

        Assert.Equal("Zlata is a girl of five.\nTwo languages mixed.", work.AiNotes);
        Assert.Equal(work.AiNotes, new VoiceOverWork(folder.File("work"), folder.File("v.mp4")).AiNotes); // the next time
    }

    [Fact]
    public void The_notes_of_one_work_folder_are_not_the_notes_of_another_and_blank_notes_take_the_file_away()
    {
        using var folder = new TempFolder();
        var one = new VoiceOverWork(folder.File("one"), folder.File("v.mp4"));
        var two = new VoiceOverWork(folder.File("two"), folder.File("v.mp4"));

        one.SetAiNotes("about the first video");

        Assert.Equal(string.Empty, two.AiNotes);
        Assert.Equal(string.Empty, new VoiceOverWork(folder.File("two"), folder.File("v.mp4")).AiNotes);

        one.SetAiNotes(" \r\n ");
        Assert.Equal(string.Empty, one.AiNotes);
        Assert.False(File.Exists(one.AiNotesFile));
        Assert.Equal(string.Empty, new VoiceOverWork(folder.File("one"), folder.File("v.mp4")).AiNotes);
        one.SetAiNotes(null); // nothing to take away: no failure
        two.SetAiNotes(string.Empty); // and no folder is made for nothing
        Assert.False(Directory.Exists(two.Folder));
    }

    [Fact]
    public void Notes_that_are_too_long_are_cut_when_they_are_kept()
    {
        using var folder = new TempFolder();
        var work = new VoiceOverWork(folder.File("work"), folder.File("v.mp4"));

        work.SetAiNotes(new string('n', SpeechCorrection.MaximumNotes + 10));

        Assert.Equal(SpeechCorrection.MaximumNotes, work.AiNotes.Length);
        Assert.Equal(SpeechCorrection.MaximumNotes, File.ReadAllText(work.AiNotesFile).Length);
    }

    [Fact]
    public async Task The_words_are_heard_in_the_sound_that_was_recorded_separately_and_a_sound_that_is_gone_is_said()
    {
        if (RealFfmpeg.Path is null)
            return;

        using var folder = new TempFolder();
        var sound = folder.File("old.wav");
        WavFile.Write(sound, [.. Enumerable.Range(0, 44100 * 2).Select(i => 0.3f * (float)Math.Sin(i / 30.0))], 44100);
        var video = RealFfmpeg.MakeVideo(folder.Path, "v.mp4", 2, sound)!;
        var work = new VoiceOverWork(folder.File("work"), video, RealFfmpeg.Path);

        await work.ExtractSoundAsync(false, CancellationToken.None);
        Assert.Equal(2.0, WavFile.Read(work.AudioPath).Seconds, 1); // the sound of the video

        // A recording that is longer (it went on after the video): the sound is the recording
        WavFile.Write(folder.File("mic.wav"), [.. Enumerable.Range(0, 44100 * 4).Select(i => 0.3f * (float)Math.Sin(i / 20.0))], 44100);
        work.SetAlternativeAudio(folder.File("mic.wav"));
        await work.ExtractSoundAsync(false, CancellationToken.None);
        Assert.Equal(4.0, WavFile.Read(work.AudioPath).Seconds, 1);

        File.Delete(folder.File("mic.wav"));
        var gone = await Assert.ThrowsAsync<VoiceOverException>(() => work.ExtractSoundAsync(false, CancellationToken.None));
        Assert.Equal(VoiceOverFailure.SoundFailed, gone.Reason);
        Assert.Contains("mic.wav", gone.Message);
    }

    [Fact]
    public async Task The_sound_recorded_separately_goes_to_filmcraft_only_when_the_sound_is_kept_or_lowered()
    {
        using var folder = new TempFolder();
        var video = folder.File("v.mp4");
        File.WriteAllText(video, "video");
        var work = new VoiceOverWork(folder.File("work"), video) { Language = "en" };
        Directory.CreateDirectory(work.Folder);
        File.WriteAllText(work.VoicePath, "voice");
        var imported = new List<int>();
        FilmCraftMaker Maker() => new(() => new FakeServer((method, p) =>
        {
            if (method == "initialize")
                return new JsonObject();
            if (p!["name"]!.GetValue<string>() == "media_import")
            {
                var count = p["arguments"]!["paths"]!.AsArray().Count;
                imported.Add(count);
                return FakeServer.Text("{\"errors\":[],\"items\":[" + string.Join(',', Enumerable.Range(1, count)) + "]}");
            }

            if (p["arguments"]!["id"]!.GetValue<string>() is "file.exportMedia" or "file.saveAs")
                File.WriteAllText(p["arguments"]!["params"]!["path"]!.GetValue<string>(), "written");
            return FakeServer.Text("{\"offlineMedia\":[]}");
        }));
        work.SetAlternativeAudio(folder.File("mic.wav"));

        // Taken away (the usual): there is nothing of it to put in the video, and a missing file does not matter
        await work.MakeVideoAsync(Maker(), new VoiceOverSettings { VideoCodec = FinalVideoCodec.H264, Original = OriginalSound.Mute }, "en", false, null, null, CancellationToken.None);
        Assert.Equal([2], imported);

        // Lowered or kept: it is imported (and a file that is gone is said)
        var gone = await Assert.ThrowsAsync<VoiceOverException>(() => work.MakeVideoAsync(Maker(), new VoiceOverSettings { VideoCodec = FinalVideoCodec.H264, Original = OriginalSound.Lower }, "en", false, null, null, CancellationToken.None));
        Assert.Equal(VoiceOverFailure.NotReady, gone.Reason);
        File.WriteAllText(folder.File("mic.wav"), "sound");
        await work.MakeVideoAsync(Maker(), new VoiceOverSettings { VideoCodec = FinalVideoCodec.H264, Original = OriginalSound.Lower }, "en", false, null, null, CancellationToken.None);
        await work.SaveProjectAsync(Maker(), new VoiceOverSettings { Original = OriginalSound.Keep }, "en", false, CancellationToken.None);
        Assert.Equal([2, 3, 3], imported);
    }

    [Fact]
    public async Task The_subtitles_written_beside_the_video_have_the_language_in_their_name()
    {
        using var folder = new TempFolder();
        var video = folder.File("Birthday.mp4");
        File.WriteAllText(video, "video");
        var work = new VoiceOverWork(folder.File("work"), video);
        Directory.CreateDirectory(work.Folder);
        foreach (var language in new[] { "uk", "en" }) // a voice and its subtitles in two languages
        {
            work.Language = language;
            File.WriteAllText(work.VoicePath, "voice " + language);
            File.WriteAllText(work.SubtitlesPath, "cues");
        }

        FilmCraftMaker Maker() => new(() => new FakeServer((method, p) =>
        {
            if (method == "initialize")
                return new JsonObject();
            if (p!["name"]!.GetValue<string>() == "media_import")
                return FakeServer.Text("{\"errors\":[],\"items\":[1,2]}");
            if (p["arguments"]!["id"]!.GetValue<string>() != "file.exportMedia")
                return FakeServer.Text("{}");

            // FilmCraft writes the video, and the subtitles beside it as name.srt when it is asked to
            var export = p["arguments"]!["params"]!;
            var path = export["path"]!.GetValue<string>();
            File.WriteAllText(path, "video");
            if (export["captionSidecar"] is not null)
                File.WriteAllText(Path.ChangeExtension(path, ".srt"), "the subtitles");
            return FakeServer.Text("{\"offlineMedia\":[]}");
        }));

        await work.MakeVideoAsync(Maker(), new VoiceOverSettings { VideoCodec = FinalVideoCodec.H264 }, "uk", true, null, null, CancellationToken.None);

        // The video has the language in its name, and so have the subtitles that FilmCraft writes beside it (the name of the video with .srt)
        Assert.Equal(Path.Combine(work.Folder, "Birthday (voice).uk.mp4"), work.OutputPath);
        Assert.Equal(Path.Combine(work.Folder, "Birthday (voice).uk.srt"), work.OutputSubtitlesPath("uk"));
        Assert.Equal("the subtitles", File.ReadAllText(work.OutputSubtitlesPath("uk")));
        Assert.False(File.Exists(Path.Combine(work.Folder, "Birthday (voice).srt"))); // not the name without the language

        // Made again in another language: the files of that language, and the ones from before are left alone
        await work.MakeVideoAsync(Maker(), new VoiceOverSettings { VideoCodec = FinalVideoCodec.H264 }, "en", true, null, null, CancellationToken.None);
        Assert.Equal(Path.Combine(work.Folder, "Birthday (voice).en.mp4"), work.OutputPath);
        Assert.True(File.Exists(work.OutputSubtitlesPath("en")));
        Assert.True(File.Exists(work.OutputSubtitlesPath("uk")));
        Assert.True(File.Exists(Path.Combine(work.Folder, "Birthday (voice).uk.mp4")));

        // No subtitles asked for: none are written
        File.Delete(work.OutputSubtitlesPath("en"));
        await work.MakeVideoAsync(Maker(), new VoiceOverSettings { VideoCodec = FinalVideoCodec.H264 }, "en", false, null, null, CancellationToken.None);
        Assert.False(File.Exists(work.OutputSubtitlesPath("en")));
        Assert.False(File.Exists(Path.ChangeExtension(work.OutputPath, ".srt")));
    }

    [Fact]
    public async Task A_second_language_does_not_write_over_the_first_the_voice_the_replicas_and_the_subtitles_are_kept_apart()
    {
        using var folder = new TempFolder();
        var work = new VoiceOverWork(folder.File("work"), folder.File("v.mp4"));
        var engine = new ToneEngine();
        var script = TwoSpeakers();
        var voices = VoiceOverWork.ChooseVoices(script, await engine.VoicesAsync("en", CancellationToken.None));

        work.Language = "uk";
        var first = await work.SpeakAsync(script, engine, voices, 1, null, CancellationToken.None);
        await work.BuildTrackAsync(script, first, 6, new VoiceTrackOptions(), null, CancellationToken.None);
        var ukrainian = (work.VoicePath, work.SubtitlesPath, work.PhrasesFolder);

        work.Language = "en";
        Assert.False(File.Exists(work.VoicePath)); // nothing is made in English yet: the Ukrainian files are not taken for it
        var second = await work.SpeakAsync(script, engine, voices, 1, null, CancellationToken.None);
        await work.BuildTrackAsync(script, second, 8, new VoiceTrackOptions(), null, CancellationToken.None);

        Assert.Equal(["subtitles.en.srt", "subtitles.uk.srt", "voice.en.wav", "voice.uk.wav"], Directory.EnumerateFiles(work.Folder).Select(Path.GetFileName).Where(n => n!.StartsWith("voice.") || n.StartsWith("subtitles.")).Order().ToList());
        Assert.Equal(6.0, WavFile.Read(ukrainian.VoicePath).Seconds, 2); // the Ukrainian track is as it was
        Assert.Equal(8.0, WavFile.Read(work.VoicePath).Seconds, 2);
        Assert.NotEqual(ukrainian.PhrasesFolder, work.PhrasesFolder);
        Assert.All(first.Where(f => f is not null), f => Assert.True(File.Exists(f))); // the replicas of Ukrainian were not cleared away by saying English
        Assert.Equal("voice.uk.wav", Path.GetFileName(ukrainian.VoicePath));
    }

    [Fact]
    public async Task A_folder_of_an_earlier_version_keeps_its_sound_and_its_replicas_under_the_new_names()
    {
        using var folder = new TempFolder();
        var video = folder.File("v.mp4");
        var engine = new ToneEngine();
        var script = TwoSpeakers();
        var voices = VoiceOverWork.ChooseVoices(script, await engine.VoicesAsync("en", CancellationToken.None));

        // A folder of the earlier version: the sound is audio.wav and the replicas stand in phrases\ itself (made here in another folder, whose names are the same, then put there)
        var old = folder.File("work");
        Directory.CreateDirectory(Path.Combine(old, "phrases"));
        File.WriteAllText(Path.Combine(old, "audio.wav"), "the sound");
        var made = (await new VoiceOverWork(folder.File("made"), video) { Language = "uk" }.SpeakAsync(script, engine, voices, 1, null, CancellationToken.None)).Select(f => f!).ToList();
        foreach (var file in made)
            File.Copy(file, Path.Combine(old, "phrases", Path.GetFileName(file)));
        File.WriteAllText(Path.Combine(old, "phrases", "0099-notwanted.wav"), "a line that is not in the script any more");

        // This version opens it: the sound has the name that says what it is, with what it held
        var work = new VoiceOverWork(old, video) { Language = "uk" };
        Assert.False(File.Exists(Path.Combine(old, "audio.wav")));
        Assert.Equal("the sound", File.ReadAllText(work.AudioPath));
        Assert.EndsWith("original-audio.wav", work.AudioPath);

        // The replicas are taken into the folder of the language and are not said again; the one that is not wanted is cleared away
        engine.Said.Clear();
        var phrases = await work.SpeakAsync(script, engine, voices, 1, null, CancellationToken.None);
        Assert.Empty(engine.Said);
        Assert.Equal(made.Select(Path.GetFileName), phrases.Select(f => Path.GetFileName(f!)));
        Assert.All(phrases, f => Assert.Equal(work.PhrasesFolder, Path.GetDirectoryName(f)));
        Assert.Empty(Directory.EnumerateFiles(Path.Combine(old, "phrases"), "*.wav")); // none are left in the old place
        Assert.False(File.Exists(Path.Combine(work.PhrasesFolder, "0099-notwanted.wav")));
    }

    [Fact]
    public async Task The_project_is_saved_in_the_folder_with_the_sound_the_subtitles_and_the_video_that_was_converted_when_there_is_one()
    {
        using var folder = new TempFolder();
        var video = folder.File("talk.mp4");
        File.WriteAllText(video, "video");
        var work = new VoiceOverWork(folder.File("work"), video);
        var imported = new List<string>();
        var commands = new List<(string Id, JsonNode Params)>();
        FilmCraftMaker Maker() => new(() => new FakeServer((method, p) =>
        {
            if (method == "initialize")
                return new JsonObject();
            if (p!["name"]!.GetValue<string>() == "media_import")
            {
                imported.AddRange(p["arguments"]!["paths"]!.AsArray().Select(x => x!.GetValue<string>()));
                return FakeServer.Text("{\"errors\":[],\"items\":[1,2]}");
            }

            var id = p["arguments"]!["id"]!.GetValue<string>();
            commands.Add((id, p["arguments"]!["params"]!));
            if (id == "file.saveAs")
                File.WriteAllText(p["arguments"]!["params"]!["path"]!.GetValue<string>(), "{}");
            return FakeServer.Text("{}");
        }));

        // The voice track is not made yet: the step before is asked for
        var early = await Assert.ThrowsAsync<VoiceOverException>(() => work.SaveProjectAsync(Maker(), new VoiceOverSettings(), "uk", true, CancellationToken.None));
        Assert.Equal(VoiceOverFailure.NotReady, early.Reason);

        Directory.CreateDirectory(work.Folder);
        File.WriteAllText(work.VoicePath, "voice");
        File.WriteAllText(work.SubtitlesPath, "srt");
        await work.SaveProjectAsync(Maker(), new VoiceOverSettings { Original = OriginalSound.Lower, OriginalDb = -12 }, "uk", true, CancellationToken.None);

        Assert.True(File.Exists(work.ProjectPath));
        Assert.Equal(".fcproj", Path.GetExtension(work.ProjectPath));
        Assert.Equal(Path.GetFullPath(work.ProjectPath), commands[^1].Params["path"]!.GetValue<string>());
        Assert.Equal([Path.GetFullPath(video), Path.GetFullPath(work.VoicePath)], imported);
        Assert.DoesNotContain(commands, c => c.Id == "file.exportMedia");
        Assert.Equal(-12, commands.Single(c => c.Id == "timeline.setTrack").Params["volumeDb"]!.GetValue<double>()); // the sound of the video as the settings say
        Assert.Equal("uk", commands.Single(c => c.Id == "captions.import").Params["language"]!.GetValue<string>());

        // Once the video was converted for FilmCraft, the project points at the converted one
        imported.Clear();
        File.WriteAllText(work.ConvertedVideoPath, "converted");
        File.SetLastWriteTimeUtc(work.ConvertedVideoPath, DateTime.UtcNow.AddMinutes(1));
        await work.SaveProjectAsync(Maker(), new VoiceOverSettings(), "uk", false, CancellationToken.None);
        Assert.Equal(Path.GetFullPath(work.ConvertedVideoPath), imported[0]);
        Assert.Equal(1, commands.Count(c => c.Id == "captions.import")); // no subtitles asked for, none laid
    }

    [Fact]
    public async Task A_step_that_needs_the_one_before_says_so()
    {
        using var folder = new TempFolder();
        var work = new VoiceOverWork(folder.File("work"), folder.File("v.mp4"));

        var transcribe = await Assert.ThrowsAsync<VoiceOverException>(() => work.TranscribeAsync(new FakeRecognizer(), "auto", [], 1, null, CancellationToken.None));
        var video = await Assert.ThrowsAsync<VoiceOverException>(() => work.MakeVideoAsync(new FilmCraftMaker(() => new FakeServer((m, p) => null)), new VoiceOverSettings { VideoCodec = FinalVideoCodec.H264 }, "en", true, null, null, CancellationToken.None));

        Assert.Equal(VoiceOverFailure.NotReady, transcribe.Reason);
        Assert.Equal(VoiceOverFailure.NotReady, video.Reason);
    }

    private sealed class FakeRecognizer : IWordRecognizer
    {
        public string? Prompt;
        public string? Language;

        public Task<Transcript> TranscribeAsync(string wavPath, string language, string? prompt, int threads, IProgress<double>? progress, CancellationToken cancellationToken)
        {
            Prompt = prompt;
            Language = language;
            return Task.FromResult(new Transcript { Language = "uk", Duration = 3, Words = [new Word("Привіт", 0.1, 0.5), new Word("світе.", 0.6, 1.0), new Word("Добре.", 2.0, 2.5)] });
        }

        public void Dispose()
        {
        }
    }

    private sealed class FakeDiarizer : IDiarizer
    {
        public Task<IReadOnlyList<SpeakerTurn>> DiarizeAsync(string wavPath, DiarizerOptions options, IProgress<double>? progress, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<SpeakerTurn>>([new SpeakerTurn(0, 1.5, 0), new SpeakerTurn(1.8, 3, 1)]);

        public void Dispose()
        {
        }
    }

    [Fact]
    public async Task The_hearing_steps_leave_their_files_and_the_script_is_made_of_them()
    {
        using var folder = new TempFolder();
        Directory.CreateDirectory(folder.File("work"));
        WavFile.Write(folder.File("work\\original-audio.wav"), new float[16000], 16000);
        var work = new VoiceOverWork(folder.File("work"), folder.File("v.mp4"));
        var recognizer = new FakeRecognizer();

        var transcript = await work.TranscribeAsync(recognizer, "uk", Glossary.Parse("Olena\nKyiv"), 2, null, CancellationToken.None);
        var turns = await work.FindSpeakersAsync(new FakeDiarizer(), new DiarizerOptions(), null, CancellationToken.None);
        var script = work.BuildScript(transcript, turns);

        Assert.Equal("uk", recognizer.Language);
        Assert.Equal("Olena. Kyiv.", recognizer.Prompt);
        Assert.True(File.Exists(work.TranscriptPath));
        Assert.True(File.Exists(work.SpeakersPath));
        Assert.True(File.Exists(work.ScriptPath));
        Assert.Equal(2, work.LoadTurns().Count);
        Assert.Equal(1, work.LoadTurns()[1].Speaker);
        Assert.Equal(["Привіт світе.", "Добре."], script.Lines.Select(l => l.Text));
        Assert.Equal([0, 1], script.Lines.Select(l => l.Speaker));
    }

    [Fact]
    public async Task A_new_script_keeps_the_names_and_voices_the_person_gave_to_the_speakers()
    {
        using var folder = new TempFolder();
        var work = new VoiceOverWork(folder.File("work"), folder.File("v.mp4"));
        var before = TwoSpeakers();
        before.Speakers[1].Name = "Mykola";
        before.Speakers[1].Voice = "tone:high";
        before.Save(work.ScriptPath);

        var script = work.BuildScript(new Transcript { Language = "uk", Words = [new Word("a", 0, 1), new Word("b", 2, 3)] }, [new SpeakerTurn(0, 1.5, 0), new SpeakerTurn(1.5, 3, 1)]);

        Assert.Equal("", script.Speakers[0].Name);
        Assert.Equal("Mykola", script.Speakers[1].Name);
        Assert.Equal("tone:high", Script.Load(work.ScriptPath)!.Speakers[1].Voice);
        await Task.CompletedTask;
    }

    [Fact]
    public async Task A_recognizer_that_breaks_is_an_analysis_failure_and_a_stop_stays_a_stop()
    {
        using var folder = new TempFolder();
        Directory.CreateDirectory(folder.File("work"));
        WavFile.Write(folder.File("work\\original-audio.wav"), new float[16000], 16000);
        var work = new VoiceOverWork(folder.File("work"), folder.File("v.mp4"));

        var failure = await Assert.ThrowsAsync<VoiceOverException>(() => work.TranscribeAsync(new Throwing(new InvalidOperationException("model is broken")), "auto", [], 1, null, CancellationToken.None));
        await Assert.ThrowsAsync<OperationCanceledException>(() => work.TranscribeAsync(new Throwing(new OperationCanceledException()), "auto", [], 1, null, CancellationToken.None));

        Assert.Equal(VoiceOverFailure.AnalysisFailed, failure.Reason);
        Assert.Contains("model is broken", failure.Message);
    }

    private sealed class Throwing(Exception error) : IWordRecognizer
    {
        public Task<Transcript> TranscribeAsync(string wavPath, string language, string? prompt, int threads, IProgress<double>? progress, CancellationToken cancellationToken) => throw error;

        public void Dispose()
        {
        }
    }

    [Fact]
    public void Every_speaker_gets_a_voice_the_one_chosen_or_the_next_that_is_not_used()
    {
        var script = TwoSpeakers();
        script.Speakers.Add(new ScriptSpeaker { Number = 2 });
        script.Speakers[1].Voice = "tone:high";
        var voices = new[] { new VoiceInfo("tone", "low", "Low", "uk"), new VoiceInfo("tone", "high", "High", "uk"), new VoiceInfo("tone", "mid", "Mid", "uk") };

        var chosen = VoiceOverWork.ChooseVoices(script, voices);

        Assert.Equal("high", chosen[1].Id); // given
        Assert.Equal("low", chosen[0].Id); // the first that is not used
        Assert.Equal("mid", chosen[2].Id);
        Assert.Empty(VoiceOverWork.ChooseVoices(script, []));
    }

    [Fact]
    public void With_fewer_voices_than_speakers_the_voices_are_used_again()
    {
        var script = TwoSpeakers();
        script.Speakers.Add(new ScriptSpeaker { Number = 2 });

        var chosen = VoiceOverWork.ChooseVoices(script, [new VoiceInfo("tone", "only", "Only", "uk")]);

        Assert.Equal(3, chosen.Count);
        Assert.All(chosen.Values, v => Assert.Equal("only", v.Id));
    }

    [Fact]
    public async Task A_voice_that_was_chosen_but_is_not_there_any_more_is_replaced_by_one_that_is()
    {
        var script = TwoSpeakers();
        script.Speakers[0].Voice = "piper:gone";

        var chosen = VoiceOverWork.ChooseVoices(script, await new ToneEngine().VoicesAsync("uk", CancellationToken.None));

        Assert.Equal("low", chosen[0].Id);
    }

    [Fact]
    public async Task The_voice_says_every_line_and_a_line_that_has_not_changed_is_not_said_again()
    {
        using var folder = new TempFolder();
        var work = new VoiceOverWork(folder.File("work"), folder.File("v.mp4"));
        var engine = new ToneEngine();
        var script = TwoSpeakers();
        var voices = VoiceOverWork.ChooseVoices(script, await engine.VoicesAsync("uk", CancellationToken.None));

        var first = await work.SpeakAsync(script, engine, voices, 1.0, null, CancellationToken.None);
        Assert.Equal(3, engine.Said.Count);
        Assert.All(first, f => Assert.True(File.Exists(f)));

        // The second line is changed: only it is said again
        script.Lines[1].Spoken = "Fine, thanks.";
        var second = await work.SpeakAsync(script, engine, voices, 1.0, null, CancellationToken.None);

        Assert.Equal(4, engine.Said.Count);
        Assert.Equal("Fine, thanks.", engine.Said[^1].Text);
        Assert.Equal(first[0], second[0]);
        Assert.NotEqual(first[1], second[1]);
        Assert.Single(Directory.EnumerateFiles(work.PhrasesFolder, "0002-*.wav")); // what the line said before is gone
        Assert.Equal(3, Directory.EnumerateFiles(work.PhrasesFolder).Count());

        // A change of pace or of voice says everything again
        await work.SpeakAsync(script, engine, voices, 1.2, null, CancellationToken.None);
        Assert.Equal(7, engine.Said.Count);
    }

    [Fact]
    public async Task The_file_of_a_line_is_found_for_hearing_it_only_while_it_is_the_line_as_it_was_said()
    {
        using var folder = new TempFolder();
        var work = new VoiceOverWork(folder.File("work"), folder.File("v.mp4"));
        var engine = new ToneEngine();
        var script = TwoSpeakers();
        var voices = VoiceOverWork.ChooseVoices(script, await engine.VoicesAsync("uk", CancellationToken.None));
        var said = await work.SpeakAsync(script, engine, voices, 1.0, null, CancellationToken.None);

        for (var i = 0; i < 3; i++)
            Assert.Equal(said[i], work.PhraseOf(i, script.Lines[i], "tone", voices[script.Lines[i].Speaker], 1.0));

        // The text, the voice, the pace and the engine are what the file was made of: another of them is another phrase, which has not been said
        var line = script.Lines[1];
        Assert.Null(work.PhraseOf(1, line, "tone", voices[0], 1.0)); // the voice of the other speaker
        Assert.Null(work.PhraseOf(1, line, "tone", voices[1], 1.2));
        Assert.Null(work.PhraseOf(1, line, "piper", voices[1], 1.0));
        Assert.Null(work.PhraseOf(0, line, "tone", voices[1], 1.0)); // the place of the line is in the name too
        line.Spoken = "Fine, thanks.";
        Assert.Null(work.PhraseOf(1, line, "tone", voices[1], 1.0));
        line.Spoken = "";
        Assert.NotNull(work.PhraseOf(1, line, "tone", voices[1], 1.0)); // the text is as it was

        // A line with nothing to say has no phrase; neither has one whose file is gone or is only the start of a file
        script.Lines[2].Text = "  ";
        Assert.Null(work.PhraseOf(2, script.Lines[2], "tone", voices[0], 1.0));
        File.Delete(said[0]!);
        Assert.Null(work.PhraseOf(0, script.Lines[0], "tone", voices[0], 1.0));
        File.WriteAllBytes(said[0]!, new byte[10]);
        Assert.Null(work.PhraseOf(0, script.Lines[0], "tone", voices[0], 1.0));
    }

    [Fact]
    public void The_sound_of_a_line_is_cut_from_the_sound_of_the_video_with_a_little_round_it()
    {
        using var folder = new TempFolder();
        var work = new VoiceOverWork(folder.File("work"), folder.File("v.mp4"));
        Directory.CreateDirectory(work.Folder);
        var samples = Enumerable.Range(0, 16000 * 8).Select(i => (float)(i % 2000) / 4000f).ToArray(); // 8 seconds
        WavFile.Write(work.AudioPath, samples, 16000);
        var whole = WavFile.Read(work.AudioPath);

        var sound = work.OriginalSoundOf(new ScriptLine { Start = 2.5, End = 4 }, 0.25); // a quarter of a second is a whole number of samples: no rounding to argue about

        Assert.NotNull(sound);
        Assert.Equal(16000, sound.SampleRate);
        Assert.Equal(whole.Samples[36000..68000], sound.Samples); // 2.25 s to 4.25 s
        Assert.Equal(2.0, sound.Seconds, 3);

        // At the start of the video the padding stops at its start, and at the end at its end (0.15 s is the usual padding)
        Assert.InRange(work.OriginalSoundOf(new ScriptLine { Start = 0.1, End = 1 })!.Seconds, 1.149, 1.151);
        Assert.InRange(work.OriginalSoundOf(new ScriptLine { Start = 7.5, End = 9 })!.Seconds, 0.649, 0.651);

        // A line that is not inside the video, or a video whose sound was not taken, has no sound
        Assert.Null(work.OriginalSoundOf(new ScriptLine { Start = 20, End = 21 }));
        File.Delete(work.AudioPath);
        Assert.Null(work.OriginalSoundOf(new ScriptLine { Start = 2.5, End = 4 }));
    }

    [Fact]
    public async Task A_line_with_nothing_to_say_has_no_file_and_a_speaker_with_no_voice_is_a_failure()
    {
        using var folder = new TempFolder();
        var work = new VoiceOverWork(folder.File("work"), folder.File("v.mp4"));
        var engine = new ToneEngine();
        var script = TwoSpeakers();
        script.Lines[2].Text = "  ";
        var voices = VoiceOverWork.ChooseVoices(script, await engine.VoicesAsync("uk", CancellationToken.None));

        var files = await work.SpeakAsync(script, engine, voices, 1, null, CancellationToken.None);
        Assert.Null(files[2]);

        var failure = await Assert.ThrowsAsync<VoiceOverException>(() => work.SpeakAsync(script, engine, new Dictionary<int, VoiceInfo>(), 1, null, CancellationToken.None));
        Assert.Equal(VoiceOverFailure.VoiceFailed, failure.Reason);
        Assert.Contains("Speaker 1", failure.Message);
    }

    [Fact]
    public async Task A_voice_that_breaks_on_a_line_says_which_line()
    {
        using var folder = new TempFolder();
        var work = new VoiceOverWork(folder.File("work"), folder.File("v.mp4"));
        var script = TwoSpeakers();

        var failure = await Assert.ThrowsAsync<VoiceOverException>(() => work.SpeakAsync(
            script, new BrokenEngine(), VoiceOverWork.ChooseVoices(script, [new VoiceInfo("broken", "x", "X", "uk")]), 1, null, CancellationToken.None));

        Assert.Equal(VoiceOverFailure.VoiceFailed, failure.Reason);
        Assert.Contains("Line 1", failure.Message);
    }

    private sealed class BrokenEngine : IVoiceEngine
    {
        public string Id => "broken";

        public Task<IReadOnlyList<VoiceInfo>> VoicesAsync(string language, CancellationToken cancellationToken) => Task.FromResult<IReadOnlyList<VoiceInfo>>([]);

        public Task SynthesizeAsync(string text, VoiceInfo voice, double speed, string wavPath, CancellationToken cancellationToken) => throw new IOException("disk full");
    }

    [Fact]
    public async Task The_track_and_the_subtitles_are_made_of_what_the_voice_said()
    {
        using var folder = new TempFolder();
        var work = new VoiceOverWork(folder.File("work"), folder.File("v.mp4"));
        var engine = new ToneEngine();
        var script = TwoSpeakers();
        script.Lines[0].Spoken = "Hello, how are you?";
        var phrases = await work.SpeakAsync(script, engine, VoiceOverWork.ChooseVoices(script, await engine.VoicesAsync("en", CancellationToken.None)), 1, null, CancellationToken.None);

        var placed = await work.BuildTrackAsync(script, phrases, 8, new VoiceTrackOptions(), null, CancellationToken.None);

        Assert.Equal(3, placed.Count);
        Assert.Equal(8.0, WavFile.Read(work.VoicePath).Seconds, 2);
        var srt = File.ReadAllText(work.SubtitlesPath);
        Assert.Contains("Hello, how are you?", srt); // the translation, not the text that was said
        Assert.Contains("Усе добре, дякую.", srt); // a line that was not translated says its own text
        Assert.StartsWith("1\r\n00:00:00,500 --> ", srt);
    }

    [Fact]
    public async Task A_voice_track_that_another_program_has_open_is_not_a_failure_the_new_track_has_another_name()
    {
        using var folder = new TempFolder();
        var work = new VoiceOverWork(folder.File("work"), folder.File("v.mp4")) { Language = "en" };
        var engine = new ToneEngine();
        var script = TwoSpeakers();
        var phrases = await work.SpeakAsync(script, engine, VoiceOverWork.ChooseVoices(script, await engine.VoicesAsync("en", CancellationToken.None)), 1, null, CancellationToken.None);
        Assert.Equal(work.CanonicalVoicePath, work.VoicePath); // nothing made yet: the usual name

        await work.BuildTrackAsync(script, phrases, 6, new VoiceTrackOptions(), null, CancellationToken.None);
        Assert.Equal(work.CanonicalVoicePath, work.VoicePath);

        // A player that was used to hear the track has it open (it can not be written over)
        FileStream? player = new(work.CanonicalVoicePath, FileMode.Open, FileAccess.Read, FileShare.Read);
        try
        {
            await work.BuildTrackAsync(script, phrases, 8, new VoiceTrackOptions(), null, CancellationToken.None);

            Assert.Equal(Path.Combine(work.Folder, "voice.en (2).wav"), work.VoicePath); // the new track, which is the track now
            Assert.Equal(8.0, WavFile.Read(work.VoicePath).Seconds, 2);
            Assert.Equal(6.0, WavFile.Read(work.CanonicalVoicePath).Seconds, 2); // the old one was not touched
            Assert.False(File.Exists(Path.Combine(work.Folder, "voice.part.wav"))); // nothing is left half done

            // Made again with the old one still open: the next name that is free, and the one before it is deleted
            await work.BuildTrackAsync(script, phrases, 7, new VoiceTrackOptions(), null, CancellationToken.None);
            Assert.Equal(7.0, WavFile.Read(work.VoicePath).Seconds, 2);
            Assert.Equal(["voice.en (2).wav", "voice.en.wav"], Directory.EnumerateFiles(work.Folder, "voice*.wav").Select(Path.GetFileName).Order().ToList());
        }
        finally
        {
            player.Dispose();
            player = null;
        }

        // The program let go: the usual name is the track again and the others are deleted
        await work.BuildTrackAsync(script, phrases, 9, new VoiceTrackOptions(), null, CancellationToken.None);
        Assert.Equal(work.CanonicalVoicePath, work.VoicePath);
        Assert.Equal(9.0, WavFile.Read(work.VoicePath).Seconds, 2);
        Assert.Equal(["voice.en.wav"], Directory.EnumerateFiles(work.Folder, "voice*.wav").Select(Path.GetFileName).ToList());
    }

    [Fact]
    public async Task A_track_that_fails_leaves_the_old_track_alone_and_no_half_made_file()
    {
        using var folder = new TempFolder();
        var work = new VoiceOverWork(folder.File("work"), folder.File("v.mp4")) { Language = "en" };
        var engine = new ToneEngine();
        var script = TwoSpeakers();
        var phrases = await work.SpeakAsync(script, engine, VoiceOverWork.ChooseVoices(script, await engine.VoicesAsync("en", CancellationToken.None)), 1, null, CancellationToken.None);
        await work.BuildTrackAsync(script, phrases, 6, new VoiceTrackOptions(), null, CancellationToken.None);
        using var stop = new CancellationTokenSource();
        await stop.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => work.BuildTrackAsync(script, phrases, 9, new VoiceTrackOptions(), null, stop.Token));

        Assert.Equal(6.0, WavFile.Read(work.VoicePath).Seconds, 2);
        Assert.Equal(["voice.en.wav"], Directory.EnumerateFiles(work.Folder, "voice*.wav").Select(Path.GetFileName).ToList());
    }

    // ── The video: converted when FilmCraft cannot read it ──────────────

    [Fact]
    public async Task A_video_filmcraft_cannot_read_is_converted_once_and_the_work_goes_on_with_the_converted_one()
    {
        if (RealFfmpeg.Path is null)
            return;

        using var folder = new TempFolder();
        var video = RealFfmpeg.MakeVideo(folder.Path, "old.mp4", 2, null)!; // MPEG-4 part 2
        var work = new VoiceOverWork(folder.File("work"), video, RealFfmpeg.Path) { Language = "en" };
        Directory.CreateDirectory(work.Folder);
        WavFile.Write(work.VoicePath, new float[24000], 24000);
        var seen = new List<string>();
        var notes = new List<string>();
        var current = "";
        var maker = new FilmCraftMaker(() => new FakeServer((method, p) =>
        {
            if (method == "initialize")
                return new JsonObject();
            var name = p!["name"]!.GetValue<string>();
            if (name == "media_import")
            {
                current = Path.GetFullPath(p["arguments"]!["paths"]![0]!.GetValue<string>());
                seen.Add(current);
                return FakeServer.Text("{\"errors\":[],\"items\":[1,2]}");
            }

            if (p["arguments"]!["id"]!.GetValue<string>() != "file.exportMedia")
                return FakeServer.Text("{}");

            // FilmCraft has no decoder for the original video; with the converted file it writes the video
            if (current != Path.GetFullPath(work.ConvertedVideoPath))
                return FakeServer.Text("{\"offlineMedia\":[{\"item\":1,\"status\":\"unreadable\"}]}");
            File.WriteAllText(p["arguments"]!["params"]!["path"]!.GetValue<string>(), "video");
            return FakeServer.Text("{\"offlineMedia\":[]}");
        }));

        await work.MakeVideoAsync(maker, new VoiceOverSettings { VideoCodec = FinalVideoCodec.H264 }, "en", false, null, new Progress<string>(notes.Add), CancellationToken.None);
        await Task.Delay(50);

        Assert.Equal([Path.GetFullPath(video), Path.GetFullPath(work.ConvertedVideoPath)], seen);
        Assert.True(File.Exists(work.OutputPath));
        Assert.Equal(work.ConvertedVideoPath, Assert.Single(notes));
        Assert.Empty(Directory.EnumerateFiles(work.Folder, "*.part*"));
        var converted = new FileInfo(work.ConvertedVideoPath);
        Assert.True(converted.Length > 1000);

        // The next time the converted file is used at once
        seen.Clear();
        File.Delete(work.OutputPath);
        await work.MakeVideoAsync(maker, new VoiceOverSettings { VideoCodec = FinalVideoCodec.H264 }, "en", false, null, null, CancellationToken.None);
        Assert.Equal([Path.GetFullPath(work.ConvertedVideoPath)], seen);
    }

    [Fact]
    public async Task The_converter_makes_h264_with_aac_that_ffmpeg_can_read_back()
    {
        if (RealFfmpeg.Path is null)
            return;

        using var folder = new TempFolder();
        var tone = folder.File("t.wav");
        WavFile.Write(tone, [.. Enumerable.Range(0, 44100 * 2).Select(i => 0.3f * (float)Math.Sin(i / 30.0))], 44100);
        var video = RealFfmpeg.MakeVideo(folder.Path, "old.mp4", 2, tone)!;

        await new VideoConverter(RealFfmpeg.Path).ConvertAsync(video, folder.File("new.mp4"), CancellationToken.None);

        Assert.True(new FileInfo(folder.File("new.mp4")).Length > 1000);
        await new SoundExtractor(RealFfmpeg.Path).ExtractAsync(folder.File("new.mp4"), folder.File("a.wav"), false, CancellationToken.None);
        Assert.InRange(WavFile.Read(folder.File("a.wav")).Seconds, 1.8, 2.2);
        await Assert.ThrowsAsync<VoiceOverException>(() => new VideoConverter(RealFfmpeg.Path).ConvertAsync(folder.File("nothing.mp4"), folder.File("x.mp4"), CancellationToken.None));
        Assert.False(File.Exists(folder.File("x.mp4")));
    }

    // ── Everything, with the real things ────────────────────────────────

    private static readonly (int Voice, string Text)[] Talk =
    [
        (0, "Good morning. Today we are going to talk about the new system and why it matters to everybody."),
        (1, "Thank you for having me. I would like to start with the history of the project, which began years ago."),
        (0, "That is a good point. Let us look at the schedule and the people who will be involved."),
        (1, "I agree. The schedule is tight, but we have done similar work before and it went well."),
    ];

    [Fact]
    public async Task The_whole_work_with_the_real_models_voices_and_filmcraft()
    {
        if (RealFfmpeg.Path is null || RealModels.Segmentation is null || RealModels.Embedding is null || RealModels.Whisper is null || !Speech.Has("Microsoft David") || !Speech.Has("Microsoft Zira"))
            return;

        using var folder = new TempFolder();
        var (conversation, truth) = await Speech.ConversationAsync(folder.Path, Talk);
        var video = RealFfmpeg.MakeVideo(folder.Path, "talk.mp4", truth[^1].End + 1, conversation)!; // an MPEG-4 part 2 video: FilmCraft will not read it
        var work = new VoiceOverWork(folder.File("work"), video, RealFfmpeg.Path) { Language = "en" };

        // 1-4: hear
        await work.ExtractSoundAsync(normalize: true, CancellationToken.None);
        using var recognizer = new WhisperWordRecognizer(RealModels.Whisper);
        var transcript = await work.TranscribeAsync(recognizer, "en", Glossary.Parse("Good morning"), Math.Min(8, Environment.ProcessorCount), null, CancellationToken.None);
        using var diarizer = new OnnxDiarizer(RealModels.Segmentation, RealModels.Embedding);
        var turns = await work.FindSpeakersAsync(diarizer, new DiarizerOptions(), null, CancellationToken.None);
        var script = work.BuildScript(transcript, turns);
        output.WriteLine("transcript: " + transcript.Text);
        output.WriteLine("turns: " + string.Join(" | ", turns.Select(t => $"{t.Start:0.0}-{t.End:0.0} s{t.Speaker}")));
        output.WriteLine("lines: " + string.Join(" | ", script.Lines.Select(l => $"s{l.Speaker} {l.Start:0.0}-{l.End:0.0} {l.Text}")));

        Assert.Equal("en", transcript.Language);
        Assert.Contains("schedule", transcript.Text, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("history", transcript.Text, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(2, script.Speakers.Count);
        Assert.True(script.Lines.Count >= 4);
        // The lines of one voice are one speaker, the lines of the other are the other, and the times of a line are where its voice talks
        var speakerOf = truth.Select(t => script.Lines.Where(l => (l.Start + l.End) / 2 >= t.Start - 0.3 && (l.Start + l.End) / 2 <= t.End + 0.3).GroupBy(l => l.Speaker).OrderByDescending(g => g.Count()).First().Key).ToList();
        Assert.Equal(speakerOf[0], speakerOf[2]);
        Assert.Equal(speakerOf[1], speakerOf[3]);
        Assert.NotEqual(speakerOf[0], speakerOf[1]);
        foreach (var (t, i) in truth.Select((t, i) => (t, i)))
        {
            var first = script.Lines.First(l => l.Speaker == speakerOf[i] && (l.Start + l.End) / 2 >= t.Start - 0.3);
            Assert.InRange(first.Start, t.Start - 0.4, t.Start + 1.2); // a line begins where its voice does, not where the pause before it does
        }

        Assert.Equal(transcript.Words.Count, script.Lines.Sum(l => l.Text.Split(' ').Length));

        // 5: translate (a stand-in service that makes it shouting) and voice it with the voices of Windows
        await work.TranslateAsync(script, new Translator((s, u, c) => Task.FromResult(System.Text.Json.JsonSerializer.Serialize(System.Text.Json.JsonDocument.Parse(u).RootElement.EnumerateArray().Select(i => new { id = i.GetProperty("id").GetInt32(), text = i.GetProperty("text").GetString() })))), "English", "English", "en", [], null, CancellationToken.None);
        var engine = new WindowsVoiceEngine();
        var voices = VoiceOverWork.ChooseVoices(script, await engine.VoicesAsync("en", CancellationToken.None));
        Assert.Equal(2, voices.Values.Select(v => v.Key).Distinct().Count());
        var phrases = await work.SpeakAsync(script, engine, voices, 1.0, null, CancellationToken.None);
        var placed = await work.BuildTrackAsync(script, phrases, WavFile.Read(work.AudioPath).Seconds, new VoiceTrackOptions(), RealFfmpeg.Path is null ? null : null, CancellationToken.None);
        Assert.Equal(script.Lines.Count, placed.Count);
        Assert.True(File.Exists(work.SubtitlesPath));

        // 6: the video, by the real FilmCraft when it is installed
        if (FilmCraftLocator.Find(null) is not { } filmCraft)
            return;
        var notes = new List<string>();
        await work.MakeVideoAsync(FilmCraftMaker.For(filmCraft), new VoiceOverSettings { VideoCodec = FinalVideoCodec.H264 }, "en", true, null, new Progress<string>(notes.Add), CancellationToken.None);
        await Task.Delay(100);

        output.WriteLine("converted: " + string.Join(",", notes));
        Assert.True(File.Exists(work.OutputPath));
        Assert.True(File.Exists(work.OutputSubtitlesPath("en"))); // beside the video, with the language in the name
        Assert.Single(notes); // the MPEG-4 video was converted
        Assert.True(new FileInfo(work.OutputPath).Length > 20_000);
    }
}
