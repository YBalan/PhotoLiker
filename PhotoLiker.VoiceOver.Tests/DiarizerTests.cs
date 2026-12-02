namespace PhotoLiker.VoiceOver.Tests;

public class DiarizerTests(Xunit.Abstractions.ITestOutputHelper output)
{
    private static readonly (int Voice, string Text)[] ThreeVoices =
    [
        (0, "Good morning everyone. Today we are going to talk about how the new system works, and why it matters."),
        (1, "Thank you for having me. I would like to start with the history of the project, which began a few years ago."),
        (2, "That is a very good point. Before we go on, let me ask a question about the budget for next year."),
        (0, "The budget is already approved, so we can move on to the schedule and the people who will be involved."),
        (1, "I agree with that. The schedule is tight, but we have done similar work before and it went well."),
        (2, "Then it is settled. I will send the notes to everybody after the meeting, and we will meet again on Monday."),
    ];

    /// <summary>Who each part of the truth is, by the speaker of the turns that cover most of it (-1 for none).</summary>
    private static int[] Heard(IReadOnlyList<SpeakerTurn> turns, List<(double Start, double End, int Voice)> truth) =>
        [.. truth.Select(t =>
        {
            var overlap = turns.GroupBy(x => x.Speaker).Select(g => (Speaker: g.Key, Seconds: g.Sum(x => Math.Max(0, Math.Min(x.End, t.End) - Math.Max(x.Start, t.Start))))).OrderByDescending(x => x.Seconds).First();
            return overlap.Seconds > 0.3 * (t.End - t.Start) ? overlap.Speaker : -1;
        })];

    [Fact]
    public async Task The_features_have_the_shape_the_speaker_model_expects()
    {
        var fbank = new Fbank();
        var rows = fbank.Compute(new float[16000]);

        Assert.Equal(1 + (16000 - 400) / 160, rows.Length); // 98
        Assert.All(rows, row => Assert.Equal(80, row.Length));
        Assert.Empty(fbank.Compute(new float[399]));
        await Task.CompletedTask;
    }

    [Fact]
    public void A_pure_tone_makes_its_band_the_loudest()
    {
        // A tone at 4 kHz must light bands further up than a tone at 500 Hz. The mean of every band over the sound is taken off, so the sound is half tone and half silence: the rows of the tone
        // are then far above the mean in the band of the tone and only there
        float[] Tone(double hertz) => [.. Enumerable.Range(0, 16000).Select(i => i < 8000 ? (float)(0.5 * Math.Sin(2 * Math.PI * hertz * i / 16000)) : 0f)];
        var fbank = new Fbank();
        int Peak(double hertz)
        {
            var rows = fbank.Compute(Tone(hertz));
            var row = rows[rows.Length / 4];
            return Array.IndexOf(row, row.Max());
        }

        Assert.True(Peak(4000) > Peak(500));
    }

    [Fact]
    public async Task Three_voices_in_a_talk_are_found_and_kept_apart()
    {
        if (RealModels.Segmentation is null || RealModels.Embedding is null || !Speech.Has("Microsoft David") || !Speech.Has("Microsoft Zira") || !Speech.Has("Microsoft Mark"))
            return;

        using var folder = new TempFolder();
        var (wav, truth) = await Speech.ConversationAsync(folder.Path, ThreeVoices);
        using var diarizer = new OnnxDiarizer(RealModels.Segmentation, RealModels.Embedding);

        var turns = await diarizer.DiarizeAsync(wav, new DiarizerOptions(), null, CancellationToken.None);

        var heard = Heard(turns, truth);
        output.WriteLine("truth: " + string.Join(" | ", truth.Select(t => $"{t.Start:0.0}-{t.End:0.0} v{t.Voice}")));
        output.WriteLine("turns: " + string.Join(" | ", turns.Select(t => $"{t.Start:0.0}-{t.End:0.0} s{t.Speaker}")));
        output.WriteLine("heard: " + string.Join(",", heard));
        Assert.DoesNotContain(-1, heard);
        Assert.Equal(3, turns.Select(t => t.Speaker).Distinct().Count());
        // The same voice is the same speaker every time, and two voices are never one speaker
        for (var i = 0; i < truth.Count; i++)
            for (var j = 0; j < truth.Count; j++)
                Assert.Equal(truth[i].Voice == truth[j].Voice, heard[i] == heard[j]);
    }

    [Fact]
    public async Task One_voice_alone_is_one_speaker()
    {
        if (RealModels.Segmentation is null || RealModels.Embedding is null || !Speech.Has("Microsoft David"))
            return;

        using var folder = new TempFolder();
        var (wav, _) = await Speech.ConversationAsync(folder.Path, [(0, ThreeVoices[0].Text), (0, ThreeVoices[3].Text), (0, ThreeVoices[4].Text)]);
        using var diarizer = new OnnxDiarizer(RealModels.Segmentation, RealModels.Embedding);

        var turns = await diarizer.DiarizeAsync(wav, new DiarizerOptions(), null, CancellationToken.None);

        Assert.NotEmpty(turns);
        Assert.Single(turns.Select(t => t.Speaker).Distinct());
    }
}
