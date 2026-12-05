using System.Text.Json;

namespace PhotoLiker.VoiceOver.Tests;

/// <summary>
/// What a line is translated from: the column Said, and where that has nothing, the column Recorded (what the person said into the microphone); either column can be turned off, and a column that is off is not read.
/// </summary>
public class TranslateSourceTests
{
    private static Script Talk(params (string Said, string Recorded)[] lines) => new()
    {
        Language = "uk",
        Speakers = [new ScriptSpeaker { Number = 0 }],
        Lines = [.. lines.Select((l, i) => new ScriptLine { Start = i, End = i + 0.9, Text = l.Said, Recorded = l.Recorded })],
    };

    // A service that answers as asked: every item of the user's list comes back with the text in capitals; what it was asked is kept
    private sealed class Shouting
    {
        public List<(string System, string[] Texts)> Asked { get; } = [];

        public Task<string> Answer(string system, string user, CancellationToken cancellationToken)
        {
            var items = JsonSerializer.Deserialize<List<Dictionary<string, JsonElement>>>(user)!;
            Asked.Add((system, [.. items.Select(i => i["text"].GetString()!)]));
            return Task.FromResult(JsonSerializer.Serialize(items.Select(i => new { id = i["id"].GetInt32(), text = i["text"].GetString()!.ToUpperInvariant() })));
        }
    }

    // Progress that reports where it is told (the framework's one posts to the pool, and the order is not kept)
    private sealed class Reports : IProgress<double>
    {
        public List<double> Steps { get; } = [];

        public void Report(double value) => Steps.Add(value);
    }

    [Fact]
    public void A_line_is_taken_from_Said_and_where_Said_has_nothing_from_Recorded()
    {
        var script = Talk(("said", "recorded"), ("", "only recorded"), ("  ", "  "), ("only said", ""));

        Assert.Equal(["said", "only recorded", "", "only said"], script.Lines.Select(script.SourceOf));
        Assert.Equal([false, true, false, false], script.Lines.Select(script.FromRecorded));
    }

    [Fact]
    public void A_column_that_is_turned_off_is_not_read()
    {
        var script = Talk(("said", "recorded"), ("", "only recorded"), ("only said", ""));

        script.SaidOff = true;
        Assert.Equal(["recorded", "only recorded", ""], script.Lines.Select(script.SourceOf));
        Assert.Equal([true, true, false], script.Lines.Select(script.FromRecorded));

        script.SaidOff = false;
        script.RecordedOff = true;
        Assert.Equal(["said", "", "only said"], script.Lines.Select(script.SourceOf));

        script.SaidOff = true;
        Assert.All(script.Lines, l => Assert.Equal("", script.SourceOf(l))); // both off: nothing to translate from
    }

    [Fact]
    public async Task A_line_with_nothing_in_Said_is_translated_from_Recorded_and_told_in_the_language_it_was_recorded_in()
    {
        var script = Talk(("said one", "recorded one"), ("", "recorded two"), ("said three", ""));
        var service = new Shouting();

        var declined = await new Translator(service.Answer).TranslateAsync(script, "Ukrainian", "English", "en", [], null, CancellationToken.None, fromRecorded: "French");

        Assert.Empty(declined);
        Assert.Equal(["SAID ONE", "RECORDED TWO", "SAID THREE"], script.Lines.Select(l => l.Spoken));
        Assert.Equal(2, service.Asked.Count); // the two languages are asked for on their own
        Assert.Equal(["said one", "said three"], service.Asked[0].Texts);
        Assert.Contains("from Ukrainian into English", service.Asked[0].System);
        Assert.Equal(["recorded two"], service.Asked[1].Texts);
        Assert.Contains("from French into English", service.Asked[1].System);
        Assert.Equal("recorded two", script.Lines[1].Recorded); // what was recorded is kept as it is
        Assert.Equal("", script.Lines[1].Text);
    }

    [Fact]
    public async Task Without_a_language_for_Recorded_the_language_of_the_video_is_told()
    {
        var script = Talk(("", "recorded"));
        var service = new Shouting();

        await new Translator(service.Answer).TranslateAsync(script, "Ukrainian", "English", "en", [], null, CancellationToken.None);

        Assert.Equal("RECORDED", script.Lines[0].Spoken);
        Assert.Contains("from Ukrainian into English", service.Asked[0].System);
    }

    [Fact]
    public async Task A_video_with_no_language_is_still_translated_from_what_was_recorded()
    {
        var script = Talk(("", "recorded"));
        script.Language = "";
        var service = new Shouting();

        await new Translator(service.Answer).TranslateAsync(script, "", "English", "en", [], null, CancellationToken.None);

        Assert.Equal("RECORDED", script.Lines[0].Spoken);
        Assert.Contains("from the language they are written in into English", service.Asked[0].System);
    }

    [Fact]
    public async Task Said_that_is_turned_off_is_not_sent_and_Recorded_is_translated_in_its_place()
    {
        var script = Talk(("said", "recorded"), ("said two", ""));
        script.Lines[1].Spoken = "old translation";
        script.SaidOff = true;
        var service = new Shouting();

        await new Translator(service.Answer).TranslateAsync(script, "Ukrainian", "English", "en", [], null, CancellationToken.None);

        Assert.Equal(["recorded"], service.Asked.SelectMany(a => a.Texts));
        Assert.Equal(["RECORDED", ""], script.Lines.Select(l => l.Spoken)); // the line that has nothing to translate from has nothing to say
    }

    [Fact]
    public async Task Recorded_that_is_turned_off_is_not_sent_and_a_line_with_nothing_else_is_left_with_no_translation()
    {
        var script = Talk(("said", "recorded"), ("", "only recorded"));
        script.RecordedOff = true;
        var service = new Shouting();

        await new Translator(service.Answer).TranslateAsync(script, "Ukrainian", "English", "en", [], null, CancellationToken.None);

        Assert.Equal(["said"], service.Asked.SelectMany(a => a.Texts));
        Assert.Equal(["SAID", ""], script.Lines.Select(l => l.Spoken));
    }

    [Fact]
    public async Task One_line_picked_from_Recorded_is_translated_by_itself_and_progress_runs_to_the_end()
    {
        var script = Talk(("said", ""), ("", "recorded"), ("", "recorded two"));
        var service = new Shouting();
        var steps = new Reports();

        await new Translator(service.Answer).TranslateAsync(script, "Ukrainian", "English", "en", [], steps, CancellationToken.None, only: [1], fromRecorded: "German");

        Assert.Equal(["", "RECORDED", ""], script.Lines.Select(l => l.Spoken));
        Assert.Equal(["recorded"], service.Asked.Single().Texts);
        Assert.Contains("from German", service.Asked.Single().System);
        Assert.Equal(1.0, steps.Steps.Last());
    }

    [Fact]
    public async Task The_progress_counts_the_lines_of_both_columns()
    {
        var script = Talk(("one", ""), ("", "two"), ("three", ""), ("", "four"));
        var steps = new Reports();

        await new Translator(new Shouting().Answer).TranslateAsync(script, "Ukrainian", "English", "en", [], steps, CancellationToken.None);

        Assert.Equal([0.5, 1.0], steps.Steps); // two lines of each
    }

    [Fact]
    public void The_switches_and_the_language_of_Recorded_are_kept_with_the_script()
    {
        var script = Talk(("said", "recorded"));
        script.SaidOff = true;
        script.RecordedOff = true;
        script.RecordedLanguage = "fr";

        var back = Script.FromJson(script.ToJson())!;

        Assert.True(back.SaidOff);
        Assert.True(back.RecordedOff);
        Assert.Equal("fr", back.RecordedLanguage);
        Assert.Equal("recorded", back.Lines[0].Recorded);
    }

    [Fact]
    public void A_script_that_was_written_before_the_switches_has_both_columns_on()
    {
        var old = Script.FromJson("""{ "language": "uk", "lines": [ { "start": 0, "end": 1, "text": "said" } ] }""")!;

        Assert.False(old.SaidOff);
        Assert.False(old.RecordedOff);
        Assert.Equal("", old.RecordedLanguage);
        Assert.Equal("said", old.SourceOf(old.Lines[0]));
    }
}
