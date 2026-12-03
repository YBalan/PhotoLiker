namespace PhotoLiker.VoiceOver.Tests;

/// <summary>The phrases, the voice track and the FilmCraft project are named after the voice that says the lines: its name and whether it is a man's or a woman's.</summary>
public class VoiceNamingTests
{
    private static readonly VoiceInfo Ryan = new("piper", "en_US-ryan-high", "Ryan (63 MB)", "en", "Male");
    private static readonly VoiceInfo Lada = new("piper", "uk_UA-ukrainian_tts-medium/0", "Lada - Ukrainian TTS (60 MB)", "uk", "Female");
    private static readonly VoiceInfo Zira = new("windows", "Microsoft Zira Desktop", "Microsoft Zira Desktop", "en", "Female");
    private static readonly VoiceInfo Alloy = new("openai", "alloy", "Alloy", "en");

    private static Script Talk(params int[] speakers) => new()
    {
        Language = "uk",
        Speakers = [.. Enumerable.Range(0, Math.Max(1, speakers.Max() + 1)).Select(n => new ScriptSpeaker { Number = n })],
        Lines = [.. speakers.Select((s, i) => new ScriptLine { Start = i * 2, End = i * 2 + 1.5, Speaker = s, Text = "рядок " + i })],
    };

    private static IReadOnlyDictionary<int, VoiceInfo> Voices(params VoiceInfo[] voices) => voices.Select((v, i) => (v, i)).ToDictionary(x => x.i, x => x.v);

    [Theory]
    [InlineData("Ryan (63 MB)", "Male", "Ryan-male")]
    [InlineData("Lada - Ukrainian TTS (60 MB)", "Female", "Lada-female")]
    [InlineData("Microsoft Zira Desktop", "Female", "Zira Desktop-female")]
    [InlineData("Alloy", null, "Alloy")]
    [InlineData("Kore", "Neutral", "Kore")]
    [InlineData("Kore", "NotSet", "Kore")]
    [InlineData("Dmitri (63 MB)", "male", "Dmitri-male")]
    [InlineData("A/B: \"C\"", "Female", "AB C-female")]
    public void A_voice_is_written_as_its_name_and_its_sex_in_a_name_of_a_file(string title, string? gender, string expected) =>
        Assert.Equal(expected, new VoiceInfo("e", "id", title, "en", gender).FileLabel);

    [Fact]
    public void A_voice_without_a_title_is_written_by_its_id_and_the_characters_that_join_or_number_names_are_left_out()
    {
        Assert.Equal("en_US-ryan-high-male", new VoiceInfo("piper", "en_US-ryan-high", "", "en", "Male").FileLabel);
        Assert.Equal("voice", new VoiceInfo("piper", "///", "(x)", "en").FileLabel);
        Assert.DoesNotContain("+", new VoiceInfo("e", "id", "A+B (C)", "en", "Male").FileLabel);
        Assert.Equal("female", new VoiceInfo("e", "id", "x", "en", "Female").Sex);
        Assert.Equal("male", new VoiceInfo("e", "id", "x", "en", "Male").Sex);
        Assert.Equal("", new VoiceInfo("e", "id", "x", "en").Sex);
    }

    [Fact]
    public void The_voices_of_a_script_are_written_in_the_order_they_first_speak_each_once()
    {
        Assert.Equal("Ryan-male", VoiceOverWork.LabelOf(Talk(0, 0, 0), Voices(Ryan)));
        Assert.Equal("Lada-female+Ryan-male", VoiceOverWork.LabelOf(Talk(1, 0, 1), Voices(Ryan, Lada))); // speaker 1 speaks first
        Assert.Equal("Ryan-male", VoiceOverWork.LabelOf(Talk(0, 1), Voices(Ryan, Ryan))); // the same voice for two speakers
        Assert.Equal("", VoiceOverWork.LabelOf(Talk(0), new Dictionary<int, VoiceInfo>())); // no voice: no label
    }

    [Fact]
    public void A_speaker_who_says_nothing_is_not_in_the_label_and_a_long_list_is_cut()
    {
        var script = Talk(0, 1, 2, 3, 4);
        script.Lines[1].Text = "  "; // speaker 1 (Lada) has nothing to say
        var irina = new VoiceInfo("piper", "x", "Irina", "en", "Female");

        Assert.Equal("Ryan-male+Zira Desktop-female+Alloy+1", VoiceOverWork.LabelOf(script, Voices(Ryan, Lada, Zira, Alloy, irina))); // the first three, and one more
        Assert.Equal("Ryan-male+Zira Desktop-female+Alloy", VoiceOverWork.LabelOf(Talk(0, 1, 2), Voices(Ryan, Zira, Alloy)));
    }

    [Fact]
    public void The_voice_track_and_the_project_have_the_language_and_then_the_voice_in_their_names()
    {
        var work = new VoiceOverWork(@"D:\w", @"D:\Birthday.mp4") { Language = "en", VoiceLabel = "Ryan-male" };

        Assert.Equal(@"D:\w\voice.en.Ryan-male.wav", work.CanonicalVoicePath);
        Assert.Equal(@"D:\w\voice.en.Ryan-male.wav", work.VoicePath);
        Assert.Equal(@"D:\w\Birthday (voice).en.Ryan-male.fcproj", work.ProjectPath);
        Assert.Equal(@"D:\w\phrases\en", work.PhrasesFolder); // the replicas of a language are together; each file has its voice

        work.VoiceLabel = "";
        Assert.Equal(@"D:\w\voice.en.wav", work.VoicePath); // the voice is not known: the language alone, as before
        Assert.Equal(@"D:\w\Birthday (voice).en.fcproj", work.ProjectPath);
    }

    [Fact]
    public async Task A_voice_track_of_another_voice_is_not_written_over_and_is_not_taken_for_the_track_of_this_one()
    {
        using var folder = new TempFolder();
        var work = new VoiceOverWork(folder.File("work"), folder.File("v.mp4")) { Language = "en" };
        var engine = new ToneEngine();
        var script = Talk(0, 0);

        async Task Make(VoiceInfo voice, double seconds)
        {
            var voices = new Dictionary<int, VoiceInfo> { [0] = voice };
            work.VoiceLabel = VoiceOverWork.LabelOf(script, voices);
            var phrases = await work.SpeakAsync(script, engine, voices, 1, null, CancellationToken.None);
            await work.BuildTrackAsync(script, phrases, seconds, new VoiceTrackOptions(), null, CancellationToken.None);
        }

        await Make(Ryan, 6);
        var ryan = work.VoicePath;
        await Make(Zira, 8);

        Assert.Equal("voice.en.Ryan-male.wav", Path.GetFileName(ryan));
        Assert.Equal("voice.en.Zira Desktop-female.wav", Path.GetFileName(work.VoicePath));
        Assert.Equal(6.0, WavFile.Read(ryan).Seconds, 2); // the first voice's track is as it was
        Assert.Equal(8.0, WavFile.Read(work.VoicePath).Seconds, 2);

        work.VoiceLabel = "Ryan-male";
        Assert.Equal(ryan, work.VoicePath); // going back to the voice: its track is the track
        work.VoiceLabel = "Alloy";
        Assert.False(File.Exists(work.VoicePath)); // nothing is made with this voice yet
    }

    [Fact]
    public async Task A_track_that_a_program_has_open_is_numbered_after_the_voice_and_only_this_voices_tracks_are_cleared()
    {
        using var folder = new TempFolder();
        var work = new VoiceOverWork(folder.File("work"), folder.File("v.mp4")) { Language = "en", VoiceLabel = "Ryan-male" };
        var engine = new ToneEngine();
        var script = Talk(0);
        var voices = new Dictionary<int, VoiceInfo> { [0] = Ryan };
        var phrases = await work.SpeakAsync(script, engine, voices, 1, null, CancellationToken.None);
        await work.BuildTrackAsync(script, phrases, 6, new VoiceTrackOptions(), null, CancellationToken.None);
        File.WriteAllText(Path.Combine(work.Folder, "voice.en.Zira Desktop-female.wav"), "another voice");

        using (new FileStream(work.CanonicalVoicePath, FileMode.Open, FileAccess.Read, FileShare.Read))
            await work.BuildTrackAsync(script, phrases, 8, new VoiceTrackOptions(), null, CancellationToken.None);

        Assert.Equal("voice.en.Ryan-male (2).wav", Path.GetFileName(work.VoicePath));
        Assert.Equal(8.0, WavFile.Read(work.VoicePath).Seconds, 2);
        Assert.Equal("another voice", File.ReadAllText(Path.Combine(work.Folder, "voice.en.Zira Desktop-female.wav"))); // not the track of this voice
    }

    [Fact]
    public async Task A_phrase_is_named_after_its_line_and_the_voice_that_said_it()
    {
        using var folder = new TempFolder();
        var work = new VoiceOverWork(folder.File("work"), folder.File("v.mp4")) { Language = "en" };
        var script = Talk(0, 1, 0);
        var voices = Voices(Ryan, Zira);

        var phrases = await work.SpeakAsync(script, new ToneEngine("piper"), voices, 1, null, CancellationToken.None);

        Assert.Matches(@"^0001-Ryan-male-[0-9a-f]{10}\.wav$", Path.GetFileName(phrases[0]!));
        Assert.Matches(@"^0002-Zira Desktop-female-[0-9a-f]{10}\.wav$", Path.GetFileName(phrases[1]!));
        Assert.Matches(@"^0003-Ryan-male-[0-9a-f]{10}\.wav$", Path.GetFileName(phrases[2]!));
        Assert.Equal(phrases[1], work.PhraseOf(1, script.Lines[1], "piper", Zira, 1)); // found by the voice
        Assert.Null(work.PhraseOf(1, script.Lines[1], "piper", Ryan, 1));
    }

    [Fact]
    public async Task What_another_voice_said_stays_so_that_going_back_to_it_says_nothing_again_and_what_this_voice_said_before_is_cleared()
    {
        using var folder = new TempFolder();
        var work = new VoiceOverWork(folder.File("work"), folder.File("v.mp4")) { Language = "en" };
        var engine = new ToneEngine("piper");
        var script = Talk(0, 0);
        var ryan = new Dictionary<int, VoiceInfo> { [0] = Ryan };
        var zira = new Dictionary<int, VoiceInfo> { [0] = Zira };

        var first = await work.SpeakAsync(script, engine, ryan, 1, null, CancellationToken.None);
        var other = await work.SpeakAsync(script, engine, zira, 1, null, CancellationToken.None);

        Assert.All(first.Concat(other), f => Assert.True(File.Exists(f))); // both voices' phrases are there
        Assert.Equal(4, engine.Said.Count);

        engine.Said.Clear();
        var back = await work.SpeakAsync(script, engine, ryan, 1, null, CancellationToken.None);
        Assert.Equal(first, back);
        Assert.Empty(engine.Said); // nothing is said again for the voice that said it before

        // A line is changed: the old phrase of that line by this voice is gone, the other voice's is not touched
        script.Lines[1].Spoken = "A new line.";
        var changed = await work.SpeakAsync(script, engine, ryan, 1, null, CancellationToken.None);
        Assert.False(File.Exists(first[1]));
        Assert.True(File.Exists(changed[1]));
        Assert.True(File.Exists(other[1]));
        Assert.Single(engine.Said);
    }

    [Fact]
    public async Task A_phrase_file_of_the_earlier_naming_is_cleared_away_with_what_is_not_wanted()
    {
        using var folder = new TempFolder();
        var work = new VoiceOverWork(folder.File("work"), folder.File("v.mp4")) { Language = "en" };
        Directory.CreateDirectory(work.PhrasesFolder);
        var old = Path.Combine(work.PhrasesFolder, "0001-0123456789.wav"); // the hash alone
        var partial = Path.Combine(work.PhrasesFolder, "0002-Ryan-male-0123456789.wav.part.wav");
        File.WriteAllText(old, "old");
        File.WriteAllText(partial, "left over");

        await work.SpeakAsync(Talk(0), new ToneEngine("piper"), new Dictionary<int, VoiceInfo> { [0] = Ryan }, 1, null, CancellationToken.None);

        Assert.False(File.Exists(old));
        Assert.False(File.Exists(partial));
    }
}
