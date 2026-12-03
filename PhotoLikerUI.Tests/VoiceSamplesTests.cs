using PhotoLiker.VoiceOver;

namespace PhotoLikerUI.Tests;

/// <summary>What a voice says as an example of itself: the words of the speaker when the voice speaks their language, else a greeting in the language of the voice.</summary>
public class VoiceSamplesTests
{
    private static Script Talk(string language, params (int Speaker, string Text, string Spoken)[] lines) => new()
    {
        Language = language,
        Lines = [.. lines.Select(l => new ScriptLine { Speaker = l.Speaker, Text = l.Text, Spoken = l.Spoken })],
    };

    [Fact]
    public void The_example_is_the_first_words_the_speaker_says_when_the_voice_speaks_the_language_of_the_video()
    {
        var script = Talk("uk", (0, "Добрий день.", ""), (1, "Привіт, це Лена.", ""), (1, "Ще одне.", ""));

        Assert.Equal("Привіт, це Лена.", VoiceSamples.TextFor(script, 1, "uk"));
        Assert.Equal("Добрий день.", VoiceSamples.TextFor(script, 0, "")); // no language picked: the one of the video
    }

    [Fact]
    public void The_example_is_the_translation_when_there_is_one_and_never_the_words_of_another_language()
    {
        var script = Talk("uk", (0, "Привіт, це Лена.", "Hello, this is Lena."), (1, "Добрий день.", ""));

        Assert.Equal("Hello, this is Lena.", VoiceSamples.TextFor(script, 0, "en"));
        // An English voice would read the Ukrainian words with an accent nobody asked for: it greets in English instead
        Assert.Equal("Hello! This is how my voice sounds.", VoiceSamples.TextFor(script, 1, "en"));
    }

    [Fact]
    public void A_speaker_with_no_words_and_a_language_with_no_greeting_get_an_english_greeting()
    {
        var script = Talk("uk", (0, "  ", ""), (0, "Привіт.", ""));

        Assert.Equal("Привіт.", VoiceSamples.TextFor(script, 0, "uk")); // the first line with something in it
        Assert.Equal("Привіт! Ось так звучить мій голос.", VoiceSamples.TextFor(script, 5, "uk")); // a speaker who says nothing
        Assert.Equal("Hello! This is how my voice sounds.", VoiceSamples.Greeting("sw"));
        Assert.All(new[] { "en", "uk", "ru", "de", "fr", "es", "it", "pt", "pl", "cs", "nl", "tr" }, code => Assert.False(string.IsNullOrWhiteSpace(VoiceSamples.Greeting(code))));
    }

    [Fact]
    public void A_long_line_is_cut_at_the_end_of_a_sentence_or_else_at_a_word()
    {
        var sentence = "This is a sentence of a medium length that goes on a little. ";
        var script = Talk("en", (0, string.Concat(Enumerable.Repeat(sentence, 6)), ""), (1, string.Join(' ', Enumerable.Repeat("word", 80)), ""));

        var cut = VoiceSamples.TextFor(script, 0, "en");
        Assert.InRange(cut.Length, 20, VoiceSamples.MaxCharacters);
        Assert.EndsWith(".", cut); // where a sentence ends

        var cutAtWord = VoiceSamples.TextFor(script, 1, "en");
        Assert.InRange(cutAtWord.Length, 20, VoiceSamples.MaxCharacters);
        Assert.EndsWith("word", cutAtWord); // not in the middle of one
        Assert.DoesNotContain("  ", cutAtWord);
    }
}
