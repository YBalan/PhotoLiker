namespace PhotoLiker.Manuscripts.Fixing
{
    /// <summary>
    /// What a corrector (the language model on this computer, or an AI service) is told: the instructions, and a few short examples of a text with its faults and the same text put right. The scan of a page
    /// has its own (<see cref="ForScan"/>: a letter taken for a letter that looks like it); another use of the corrector (the words of a recording of speech) brings its own, and the rest, from the pieces
    /// the text is cut into to the guard that takes the answer word by word, is the same.
    /// </summary>
    /// <param name="Instructions">The instructions (the first turn of the chat).</param>
    /// <param name="Examples">Pairs of a text as it is read and as it should be; each is a turn of the user and a turn of the answer.</param>
    public sealed record CorrectionPrompt(string Instructions, IReadOnlyList<(string Wrong, string Right)> Examples)
    {
        /// <summary>What a corrector is told about the text a scanner read, in the language of the page.</summary>
        public static CorrectionPrompt ForScan(ScanLanguage language) => new(LlmCorrector.SystemText(language), LlmCorrector.Examples(language));
    }
}
