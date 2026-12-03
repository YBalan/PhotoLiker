using System.Text.Json;

namespace PhotoLiker.VoiceOver.Tests;

public class TranslatorTests
{
    private static Script Talk(int lines) => new()
    {
        Language = "uk",
        Speakers = [new ScriptSpeaker { Number = 0, Name = "Olena" }, new ScriptSpeaker { Number = 1 }],
        Lines = [.. Enumerable.Range(0, lines).Select(i => new ScriptLine { Start = i, End = i + 0.9, Speaker = i % 2, Text = "line " + i })],
    };

    // A service that answers as asked: every item of the user's list comes back with the text in capitals
    private static Task<string> Shout(string system, string user, CancellationToken cancellationToken)
    {
        var items = JsonSerializer.Deserialize<List<Dictionary<string, JsonElement>>>(user)!;
        return Task.FromResult(JsonSerializer.Serialize(items.Select(i => new { id = i["id"].GetInt32(), text = i["text"].GetString()!.ToUpperInvariant() })));
    }

    [Fact]
    public async Task Every_line_is_translated_and_the_language_is_written_down()
    {
        var script = Talk(3);

        await new Translator(Shout).TranslateAsync(script, "Ukrainian", "English", "en", [], null, CancellationToken.None);

        Assert.Equal(["LINE 0", "LINE 1", "LINE 2"], script.Lines.Select(l => l.Spoken));
        Assert.Equal("en", script.SpokenLanguage);
        Assert.Equal("line 0", script.Lines[0].Text); // what was said is kept
    }

    [Fact]
    public async Task One_line_can_be_translated_by_itself_and_the_others_are_left_as_they_are()
    {
        var script = Talk(4);
        script.Lines[0].Spoken = "kept zero";
        script.Lines[3].Spoken = "kept three";
        var asked = new List<string>();

        var declined = await new Translator((system, user, ct) =>
        {
            asked.Add(user);
            return Shout(system, user, ct);
        }).TranslateAsync(script, "Ukrainian", "English", "en", [], null, CancellationToken.None, only: [1]);

        Assert.Empty(declined);
        Assert.Equal(["kept zero", "LINE 1", "", "kept three"], script.Lines.Select(l => l.Spoken));
        Assert.Single(asked);
        Assert.Contains("line 1", asked[0]);
        Assert.DoesNotContain("line 0", asked[0]); // only that line is sent
        Assert.DoesNotContain("line 2", asked[0]);
        Assert.Equal("en", script.SpokenLanguage);
    }

    [Fact]
    public async Task A_line_with_no_text_is_not_sent_when_it_is_the_one_to_translate_and_a_declined_line_is_told_by_its_place()
    {
        var script = Talk(3);
        script.Lines[1].Text = "  ";
        script.Lines[1].Spoken = "old";
        var asked = 0;
        var translator = new Translator((system, user, ct) =>
        {
            asked++;
            return Shout(system, user, ct);
        });

        await translator.TranslateAsync(script, "Ukrainian", "English", "en", [], null, CancellationToken.None, only: [1]);
        Assert.Equal(0, asked);
        Assert.Equal("", script.Lines[1].Spoken); // nothing to say

        var declined = await new Translator((s, u, ct) => throw new ServiceDeclinedException("no")).TranslateAsync(script, "Ukrainian", "English", "en", [], null, CancellationToken.None, only: [2]);
        Assert.Equal([2], declined);
        Assert.Equal("", script.Lines[2].Spoken);
    }

    [Fact]
    public async Task The_lines_go_in_groups_and_the_service_is_told_who_speaks_and_which_names_to_keep()
    {
        var script = Talk(Translator.GroupSize + 5);
        var asked = new List<(string System, string User)>();
        var progress = new List<double>();

        await new Translator((system, user, ct) =>
        {
            asked.Add((system, user));
            return Shout(system, user, ct);
        }).TranslateAsync(script, "Ukrainian", "English", "en", Glossary.Parse("Olena = Lena\nKyiv"), new Progress<double>(progress.Add), CancellationToken.None);

        Assert.Equal(2, asked.Count);
        Assert.Contains("Ukrainian into English", asked[0].System);
        Assert.Contains("Olena; Kyiv", asked[0].System);
        Assert.Contains("\"speaker\":\"Olena\"", asked[0].User);
        Assert.Contains("\"speaker\":\"Speaker 2\"", asked[0].User);
        Assert.Equal(Translator.GroupSize + 5, script.Lines.Count(l => l.Spoken.StartsWith("LINE")));
    }

    [Fact]
    public async Task The_lines_are_sent_as_they_are_written_and_not_as_codes_for_the_letters()
    {
        var script = new Script { Lines = [new ScriptLine { Text = "Привіт, це \"Лена\"." }] };
        string? sent = null;

        await new Translator((s, u, ct) =>
        {
            sent = u;
            return Shout(s, u, ct);
        }).TranslateAsync(script, "Ukrainian", "English", "en", [], null, CancellationToken.None);

        Assert.Contains("Привіт, це", sent); // the letters themselves: a service reads text, and codes cost several times the words
        Assert.DoesNotContain("\\" + "u04", sent); // a backslash and the u of a code, built from two pieces so that no tool reads it as a letter
        Assert.Equal("ПРИВІТ, ЦЕ \"ЛЕНА\".", script.Lines[0].Spoken);
    }

    [Fact]
    public async Task A_line_with_no_text_is_left_alone()
    {
        var script = Talk(2);
        script.Lines[0].Text = "  ";
        script.Lines[0].Spoken = "old";
        var count = 0;

        await new Translator((s, u, ct) =>
        {
            count = JsonDocument.Parse(u).RootElement.GetArrayLength();
            return Shout(s, u, ct);
        }).TranslateAsync(script, "Ukrainian", "English", "en", [], null, CancellationToken.None);

        Assert.Equal(1, count);
        Assert.Equal("", script.Lines[0].Spoken);
        Assert.Equal("LINE 1", script.Lines[1].Spoken);
    }

    [Fact]
    public async Task A_list_in_a_code_fence_with_words_around_it_is_still_a_list()
    {
        var script = Talk(2);

        await new Translator((s, u, ct) => Task.FromResult("Sure! Here it is:\n```json\n[{\"id\":1,\"text\":\"two\"},{\"id\":0,\"text\":\"one\"}]\n```")).TranslateAsync(script, "Ukrainian", "English", "en", [], null, CancellationToken.None);

        Assert.Equal(["one", "two"], script.Lines.Select(l => l.Spoken)); // by id, not by place
    }

    [Fact]
    public async Task An_answer_that_is_wrong_is_asked_again_once_and_then_it_is_a_failure()
    {
        var calls = 0;
        var script = Talk(2);

        var failure = await Assert.ThrowsAsync<VoiceOverException>(() => new Translator((s, u, ct) =>
        {
            calls++;
            return Task.FromResult("[{\"id\":0,\"text\":\"only one\"}]");
        }).TranslateAsync(script, "Ukrainian", "English", "en", [], null, CancellationToken.None));

        Assert.Equal(2, calls);
        Assert.Equal(VoiceOverFailure.TranslationFailed, failure.Reason);
        Assert.All(script.Lines, l => Assert.Equal("", l.Spoken));
    }

    [Fact]
    public async Task A_second_try_that_is_right_is_enough()
    {
        var calls = 0;
        var script = Talk(1);

        await new Translator((s, u, ct) => ++calls == 1 ? Task.FromResult("I cannot do that.") : Shout(s, u, ct)).TranslateAsync(script, "Ukrainian", "English", "en", [], null, CancellationToken.None);

        Assert.Equal(2, calls);
        Assert.Equal("LINE 0", script.Lines[0].Spoken);
    }

    // A service whose safety rules decline any list that has one of these words in it (as one declined a talk about a fridge: "declined to answer (bio)")
    private static Func<string, string, CancellationToken, Task<string>> Declining(List<string> asked, params string[] words) => (system, user, ct) =>
    {
        asked.Add(user);
        return words.Any(user.Contains) ? throw new ServiceDeclinedException("Anthropic Claude declined to answer (bio).") : Shout(system, user, ct);
    };

    [Fact]
    public async Task A_group_the_service_declines_is_asked_again_in_halves_until_the_line_that_is_declined_is_found()
    {
        var script = Talk(Translator.GroupSize);
        script.Lines[17].Text = "the culture of bacteria"; // the one line the service will not touch
        var asked = new List<string>();

        var declined = await new Translator(Declining(asked, "bacteria")).TranslateAsync(script, "Ukrainian", "English", "en", [], null, CancellationToken.None);

        Assert.Equal([17], declined);
        Assert.Equal("", script.Lines[17].Spoken); // no translation: it is told, not guessed
        Assert.Equal(Translator.GroupSize - 1, script.Lines.Count(l => l.Spoken.StartsWith("LINE")));
        Assert.Equal("LINE 16", script.Lines[16].Spoken);
        Assert.Equal("LINE 18", script.Lines[18].Spoken);
        Assert.Equal("en", script.SpokenLanguage);
        Assert.InRange(asked.Count, 3, 12); // not a request for every line: the halves that are not declined are translated whole
        Assert.Contains(asked, a => !a.Contains("bacteria") && a.Split("\"id\"").Length - 1 >= 8); // a half with no declined line goes in one piece
    }

    [Fact]
    public async Task Lines_that_are_declined_in_different_groups_are_all_told_in_the_order_of_the_script()
    {
        var script = Talk(Translator.GroupSize * 2);
        script.Lines[3].Text = "a bacteria";
        script.Lines[40].Text = "more bacteria";

        var declined = await new Translator(Declining([], "bacteria")).TranslateAsync(script, "Ukrainian", "English", "en", [], null, CancellationToken.None);

        Assert.Equal([3, 40], declined);
        Assert.Equal(Translator.GroupSize * 2 - 2, script.Lines.Count(l => l.Spoken.StartsWith("LINE")));
    }

    [Fact]
    public async Task A_line_that_was_translated_before_and_is_declined_now_has_no_stale_translation()
    {
        var script = Talk(2);
        script.Lines[1].Text = "a bacteria";
        script.Lines[1].Spoken = "an old translation";

        var declined = await new Translator(Declining([], "bacteria")).TranslateAsync(script, "Ukrainian", "English", "en", [], null, CancellationToken.None);

        Assert.Equal([1], declined);
        Assert.Equal("", script.Lines[1].Spoken);
    }

    [Fact]
    public async Task A_service_that_declines_the_whole_talk_is_given_up_after_a_few_lines_and_not_asked_for_every_one()
    {
        var script = Talk(Translator.GroupSize * 4);
        var asked = new List<string>();

        var failure = await Assert.ThrowsAsync<VoiceOverException>(() => new Translator(Declining(asked, "line")).TranslateAsync(script, "Ukrainian", "English", "en", [], null, CancellationToken.None));

        Assert.Equal(VoiceOverFailure.TranslationFailed, failure.Reason);
        Assert.Contains($"declined {Translator.MaximumDeclined + 1} lines", failure.Message);
        Assert.Contains("declined to answer (bio)", failure.Message); // what the service said is shown
        Assert.Contains("another service", failure.Message);
        Assert.InRange(asked.Count, 1, 60); // a request that is declined may be billed: a hundred lines are not asked for one by one
    }

    [Fact]
    public async Task A_decline_that_is_asked_for_again_with_the_same_words_is_not_asked_for_twice()
    {
        var script = Talk(1);
        var asked = new List<string>();

        var declined = await new Translator(Declining(asked, "line")).TranslateAsync(script, "Ukrainian", "English", "en", [], null, CancellationToken.None);

        Assert.Equal([0], declined);
        Assert.Single(asked); // the second try of a list that is not understood is not for a service that said no
    }

    [Fact]
    public async Task Progress_reaches_the_end_even_when_lines_are_declined()
    {
        var script = Talk(Translator.GroupSize + 2);
        script.Lines[2].Text = "bacteria";
        var progress = new System.Collections.Concurrent.ConcurrentQueue<double>(); // Progress<T> reports on the thread pool, from several threads

        await new Translator(Declining([], "bacteria")).TranslateAsync(script, "Ukrainian", "English", "en", [], new Progress<double>(progress.Enqueue), CancellationToken.None);

        // The reports come after the work is done, as late as the machine is busy: wait for the last one, not for a time
        var end = Environment.TickCount64 + 10000;
        while (Environment.TickCount64 < end && (progress.IsEmpty || progress.Max() < 1 - 1e-6))
            await Task.Delay(20);

        Assert.Equal(1, progress.Max(), 6);
    }

    [Fact]
    public async Task A_service_that_fails_is_a_translation_failure_and_a_stop_is_a_stop()
    {
        var script = Talk(1);

        var failure = await Assert.ThrowsAsync<VoiceOverException>(() => new Translator((s, u, ct) => throw new HttpRequestException("no network")).TranslateAsync(script, "Ukrainian", "English", "en", [], null, CancellationToken.None));
        Assert.Equal(VoiceOverFailure.TranslationFailed, failure.Reason);
        Assert.Contains("no network", failure.Message);

        using var stop = new CancellationTokenSource();
        await stop.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => new Translator(Shout).TranslateAsync(script, "Ukrainian", "English", "en", [], null, stop.Token));
    }

    [Theory]
    [InlineData("[{\"id\":0,\"text\":\"a\"},{\"id\":0,\"text\":\"b\"}]", 2)] // the same id twice
    [InlineData("[{\"id\":0,\"text\":\"a\"},{\"id\":5,\"text\":\"b\"}]", 2)] // an id that is not there
    [InlineData("[{\"id\":0},{\"id\":1,\"text\":\"b\"}]", 2)] // no text
    [InlineData("no list here", 1)]
    [InlineData("[1,2,3", 3)]
    public void An_answer_that_is_not_the_list_asked_for_is_refused(string reply, int count) => Assert.Null(Translator.Parse(reply, count));
}

public class VoiceTrackTests
{
    private static string Phrase(TempFolder folder, string name, double seconds, int rate = 24000, float level = 0.5f)
    {
        var path = folder.File(name);
        WavFile.Write(path, [.. Enumerable.Range(0, (int)(seconds * rate)).Select(i => level * (float)Math.Sin(2 * Math.PI * 300 * i / rate))], rate);
        return path;
    }

    private static Script Lines(params (double Start, double End)[] times) =>
        new() { Lines = [.. times.Select((t, i) => new ScriptLine { Start = t.Start, End = t.End, Text = "line " + i })] };

    [Fact]
    public void Silence_at_the_ends_of_a_phrase_is_cut_but_a_little_is_left()
    {
        var samples = new float[24000];
        for (var i = 6000; i < 12000; i++)
            samples[i] = 0.5f;

        var trimmed = VoiceTrack.Trimmed(samples, 24000);

        Assert.Equal(6000 + 2 * (int)(0.03 * 24000), trimmed.Length);
        Assert.Empty(VoiceTrack.Trimmed(new float[1000], 24000));
    }

    [Fact]
    public async Task A_phrase_begins_when_its_line_does_and_the_track_is_as_long_as_the_video()
    {
        using var folder = new TempFolder();
        var script = Lines((1.0, 2.5), (4.0, 5.5));
        var phrases = new[] { Phrase(folder, "a.wav", 1.0), Phrase(folder, "b.wav", 1.0, rate: 22050) };

        var placed = await VoiceTrack.BuildAsync(script, phrases, folder.File("voice.wav"), new VoiceTrackOptions(), 8.0, null, null, CancellationToken.None);

        Assert.Equal(2, placed.Count);
        Assert.Equal(1.0, placed[0].Start, 2);
        Assert.Equal(4.0, placed[1].Start, 2);
        Assert.InRange(placed[0].End - placed[0].Start, 1.0, 1.15); // a second of tone with a little silence kept at the ends
        var pcm = WavFile.Read(folder.File("voice.wav"));
        Assert.Equal(24000, pcm.SampleRate);
        Assert.Equal(8.0, pcm.Seconds, 2);
        Assert.True(pcm.Samples[(int)(1.5 * 24000)..(int)(1.6 * 24000)].Max() > 0.3f);
        Assert.True(pcm.Samples[(int)(3.0 * 24000)..(int)(3.5 * 24000)].Max() < 0.01f); // nothing between the lines
    }

    [Fact]
    public async Task A_phrase_that_is_too_long_pushes_the_next_one_later_and_the_phrases_never_overlap()
    {
        if (RealFfmpeg.Path is null)
            return;

        using var folder = new TempFolder();
        var script = Lines((0.0, 1.0), (1.2, 2.0), (2.2, 3.0));
        // Each phrase is 2 s long but has 1 s or less of room: even at the fastest the first runs into the second
        var phrases = new[] { Phrase(folder, "a.wav", 2.0), Phrase(folder, "b.wav", 2.0), Phrase(folder, "c.wav", 2.0) };

        var placed = await VoiceTrack.BuildAsync(script, phrases, folder.File("voice.wav"), new VoiceTrackOptions { MaxSpeedUp = 1.25 }, 3.0, RealFfmpeg.Path, null, CancellationToken.None);

        Assert.Equal(3, placed.Count);
        for (var i = 1; i < placed.Count; i++)
            Assert.True(placed[i].Start >= placed[i - 1].End, $"phrase {i} begins at {placed[i].Start} before the one before ends at {placed[i - 1].End}");
        Assert.True(placed[0].End - placed[0].Start < 2.0 / 1.2); // it was sped up
        Assert.True(WavFile.Read(folder.File("voice.wav")).Seconds >= placed[^1].End - 0.01); // and the track is as long as the voice needs
    }

    [Fact]
    public async Task A_line_with_nothing_to_say_is_skipped_and_the_one_after_it_is_where_it_should_be()
    {
        using var folder = new TempFolder();
        var script = Lines((0.5, 1), (2.0, 3.0));

        var placed = await VoiceTrack.BuildAsync(script, [null, Phrase(folder, "b.wav", 0.5)], folder.File("voice.wav"), new VoiceTrackOptions(), 4, null, null, CancellationToken.None);

        var one = Assert.Single(placed);
        Assert.Equal(1, one.Line);
        Assert.Equal(2.0, one.Start, 2);
    }

    [Fact]
    public async Task A_missing_file_or_a_silent_one_is_no_phrase()
    {
        using var folder = new TempFolder();
        WavFile.Write(folder.File("silent.wav"), new float[24000], 24000);
        var script = Lines((0, 1), (2, 3));

        var placed = await VoiceTrack.BuildAsync(script, [folder.File("missing.wav"), folder.File("silent.wav")], folder.File("voice.wav"), new VoiceTrackOptions(), 4, null, null, CancellationToken.None);

        Assert.Empty(placed);
        Assert.Equal(4.0, WavFile.Read(folder.File("voice.wav")).Seconds, 2);
    }

    [Fact]
    public async Task A_stop_ends_the_building()
    {
        using var folder = new TempFolder();
        using var stop = new CancellationTokenSource();
        await stop.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => VoiceTrack.BuildAsync(Lines((0, 1)), [Phrase(folder, "a.wav", 0.5)], folder.File("v.wav"), new VoiceTrackOptions(), 2, null, null, stop.Token));
    }
}

public class SubtitleTests
{
    [Fact]
    public void A_short_text_is_one_cue_on_one_line()
    {
        var cues = Subtitles.CuesOf(1, 3, "Hello there.");

        var cue = Assert.Single(cues);
        Assert.Equal(1, cue.Start);
        Assert.Equal(3, cue.End);
        Assert.Equal("Hello there.", cue.Text);
    }

    [Fact]
    public void A_text_of_two_lines_is_cut_at_the_space_nearest_the_middle()
    {
        var wrapped = Subtitles.Wrapped("This is a text that is longer than one line of subtitle");

        var lines = wrapped.Split('\n');
        Assert.Equal(2, lines.Length);
        Assert.All(lines, l => Assert.True(l.Length <= Subtitles.LineWidth));
        Assert.Equal("This is a text that is longer than one line of subtitle", string.Join(' ', lines));
    }

    [Fact]
    public void A_long_text_is_cut_into_cues_whose_times_follow_each_other_and_share_the_whole_time()
    {
        var text = "The first sentence is quite long, to be honest. The second sentence is long as well, and it goes on. And a third one to finish things off nicely.";

        var cues = Subtitles.CuesOf(10, 20, text);

        Assert.True(cues.Count >= 2);
        Assert.Equal(10, cues[0].Start);
        Assert.Equal(20, cues[^1].End, 6);
        for (var i = 1; i < cues.Count; i++)
            Assert.Equal(cues[i - 1].End, cues[i].Start, 6);
        Assert.All(cues, c => Assert.All(c.Text.Split('\n'), l => Assert.True(l.Length <= Subtitles.LineWidth + 12)));
        Assert.Equal(text, string.Join(' ', cues.Select(c => c.Text.Replace('\n', ' '))));
    }

    [Fact]
    public void A_text_that_says_nothing_makes_no_cue()
    {
        Assert.Empty(Subtitles.CuesOf(0, 1, "   "));
    }

    [Fact]
    public void An_srt_file_is_numbered_timed_to_the_millisecond_and_has_windows_line_ends()
    {
        var srt = Subtitles.ToSrt([new Cue(1.5, 3.25, "One"), new Cue(3600 + 61.001, 3600 + 62, "Two\nlines")]);

        Assert.Equal("1\r\n00:00:01,500 --> 00:00:03,250\r\nOne\r\n\r\n2\r\n01:01:01,001 --> 01:01:02,000\r\nTwo\r\nlines\r\n\r\n", srt);
    }
}

public class SpokenLanguageTests
{
    private static Script Talk(string spokenLanguage, params string[] spoken) => new()
    {
        Language = "uk",
        SpokenLanguage = spokenLanguage,
        Lines = [.. spoken.Select((s, i) => new ScriptLine { Start = i, End = i + 0.9, Text = "рядок " + i, Spoken = s })],
    };

    private static Task<string> Answer(string prefix, string user)
    {
        var items = JsonSerializer.Deserialize<List<Dictionary<string, JsonElement>>>(user)!;
        return Task.FromResult(JsonSerializer.Serialize(items.Select(i => new { id = i["id"].GetInt32(), text = prefix + i["text"].GetString() })));
    }

    [Fact]
    public void A_translation_is_put_aside_when_another_language_is_picked_and_comes_back_when_that_one_is_picked_again()
    {
        var script = Talk("en", "Hello", "Bye");

        Assert.True(script.UseSpokenLanguage("de"));
        Assert.Equal("de", script.SpokenLanguage);
        Assert.Equal(["", ""], script.Lines.Select(l => l.Spoken)); // none into German yet: the lines are said as they were heard
        Assert.Equal(["Hello", "Bye"], script.Lines.Select(l => l.OtherSpoken!["en"]));

        script.Lines[0].Spoken = "Hallo";
        script.Lines[1].Spoken = "Tschüss";
        Assert.True(script.UseSpokenLanguage("EN"));

        Assert.Equal(["Hello", "Bye"], script.Lines.Select(l => l.Spoken));
        Assert.Equal(["Hallo", "Tschüss"], script.Lines.Select(l => l.OtherSpoken!["de"]));
        Assert.DoesNotContain("en", script.Lines[0].OtherSpoken!.Keys); // what is shown is not also kept aside

        Assert.True(script.UseSpokenLanguage("de"));
        Assert.Equal(["Hallo", "Tschüss"], script.Lines.Select(l => l.Spoken));
    }

    [Fact]
    public void The_language_that_is_already_shown_changes_nothing()
    {
        var script = Talk("en", "Hello");

        Assert.False(script.UseSpokenLanguage("en"));
        Assert.False(script.UseSpokenLanguage(" EN "));
        Assert.False(script.UseSpokenLanguage(""));
        Assert.False(script.UseSpokenLanguage(null));

        Assert.Equal("Hello", script.Lines[0].Spoken);
        Assert.Null(script.Lines[0].OtherSpoken);
    }

    [Fact]
    public void A_line_without_a_translation_in_a_language_has_none_while_the_others_do()
    {
        var script = Talk("en", "Hello", "");

        script.UseSpokenLanguage("de");
        script.Lines[1].Spoken = "Tschüss";
        script.UseSpokenLanguage("en");

        Assert.Equal(["Hello", ""], script.Lines.Select(l => l.Spoken));
        Assert.Null(script.Lines[1].OtherSpoken?.GetValueOrDefault("en"));
        Assert.Equal("Tschüss", script.Lines[1].OtherSpoken!["de"]);
    }

    [Fact]
    public void A_text_that_was_written_by_hand_without_a_language_is_taken_for_the_one_that_is_picked()
    {
        var script = Talk("", "written by hand");

        Assert.True(script.UseSpokenLanguage("en"));

        Assert.Equal("en", script.SpokenLanguage);
        Assert.Equal("written by hand", script.Lines[0].Spoken);
        Assert.Null(script.Lines[0].OtherSpoken);
    }

    [Fact]
    public void A_correction_made_in_the_language_of_the_video_is_kept_as_well()
    {
        var script = Talk("uk", "виправлено вручну");

        script.UseSpokenLanguage("en");
        Assert.Equal("", script.Lines[0].Spoken);
        script.UseSpokenLanguage("uk");

        Assert.Equal("виправлено вручну", script.Lines[0].Spoken);
    }

    [Fact]
    public void The_translations_that_are_put_aside_are_in_the_file_and_a_file_without_them_is_read()
    {
        using var folder = new TempFolder();
        var script = Talk("en", "Hello");
        script.UseSpokenLanguage("de");
        script.Lines[0].Spoken = "Hallo";
        script.Save(folder.File("s.json"));

        var read = Script.Load(folder.File("s.json"))!;
        read.UseSpokenLanguage("en");

        Assert.Equal("Hello", read.Lines[0].Spoken);
        Assert.Equal("Hallo", read.Lines[0].OtherSpoken!["de"]);

        new Script { Language = "uk", Lines = [new ScriptLine { Text = "Привіт" }] }.Save(folder.File("plain.json"));
        Assert.DoesNotContain("otherSpoken", File.ReadAllText(folder.File("plain.json"))); // a line with no other translation does not carry an empty list
        Assert.Null(Script.Load(folder.File("plain.json"))!.Lines[0].OtherSpoken);
    }

    [Fact]
    public async Task Translating_into_another_language_keeps_the_translation_that_was_there_and_does_not_ask_for_it_again()
    {
        var script = Talk("", "", "", ""); // three lines, no translation, no language
        await new Translator((s, u, ct) => Answer("EN: ", u)).TranslateAsync(script, "Ukrainian", "English", "en", [], null, CancellationToken.None);
        Assert.Equal(["EN: рядок 0", "EN: рядок 1", "EN: рядок 2"], script.Lines.Select(l => l.Spoken));

        await new Translator((s, u, ct) => Answer("DE: ", u)).TranslateAsync(script, "Ukrainian", "German", "de", [], null, CancellationToken.None);

        Assert.Equal("de", script.SpokenLanguage);
        Assert.Equal(["DE: рядок 0", "DE: рядок 1", "DE: рядок 2"], script.Lines.Select(l => l.Spoken));
        Assert.Equal(["EN: рядок 0", "EN: рядок 1", "EN: рядок 2"], script.Lines.Select(l => l.OtherSpoken!["en"]));

        // Back to English: it is shown from what was kept (a service that is never called would do), and the German is aside
        script.UseSpokenLanguage("en");
        Assert.Equal(["EN: рядок 0", "EN: рядок 1", "EN: рядок 2"], script.Lines.Select(l => l.Spoken));
        Assert.Equal(["DE: рядок 0", "DE: рядок 1", "DE: рядок 2"], script.Lines.Select(l => l.OtherSpoken!["de"]));
    }

    [Fact]
    public async Task One_line_translated_into_another_language_leaves_the_lines_of_the_first_language_aside()
    {
        var script = Talk("en", "Hello", "Bye", "Thanks");

        await new Translator((s, u, ct) => Answer("DE: ", u)).TranslateAsync(script, "Ukrainian", "German", "de", [], null, CancellationToken.None, only: [1]);

        Assert.Equal(["", "DE: рядок 1", ""], script.Lines.Select(l => l.Spoken)); // the others are not in German yet: they are not English either
        Assert.Equal(["Hello", "Bye", "Thanks"], script.Lines.Select(l => l.OtherSpoken!["en"]));
    }
}
