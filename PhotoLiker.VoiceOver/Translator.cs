using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;

namespace PhotoLiker.VoiceOver
{
    /// <summary>
    /// Step 5: the lines in another language, by any chat service of the person's (ChatGPT, Gemini, Claude: the window gives a function that sends a system text and a user text and returns the answer). The lines go
    /// in groups so that the service sees the talk around each one; the names of the glossary are kept as they are written there; the answer is a list of the same length or the group is asked again once.
    /// A service that declines a group (see <see cref="ServiceDeclinedException"/>: its safety rules sometimes decline harmless words) is asked for the two halves of it, and so on down to one line, so that one line
    /// that is declined does not cost the translation of the others; the lines that are declined are left without a translation and are told to the caller.
    /// </summary>
    public sealed class Translator(Func<string, string, CancellationToken, Task<string>> complete)
    {
        /// <summary>How many lines go to the service at once.</summary>
        public const int GroupSize = 25;

        /// <summary>
        /// How many lines may be declined before the translation is given up: a service that declines more is declining the talk (and every request it declines may be paid for), so another service should be tried.
        /// </summary>
        public const int MaximumDeclined = 10;

        private static readonly JsonSerializerOptions Options = new() { PropertyNameCaseInsensitive = true };

        // The lines go as they are written (Ukrainian letters, not codes like В): a service reads text, not codes, and a talk of an hour written in codes is several times as many tokens
        private static readonly JsonSerializerOptions Outgoing = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

        private sealed record Item(int Id, string Speaker, string Text);

        private sealed record Answer(int Id, string Text);

        /// <summary>The lines the service declined, and the last thing it said about it.</summary>
        private sealed class Declines
        {
            public List<ScriptLine> Lines { get; } = [];

            public string Why { get; set; } = "";
        }

        /// <summary>
        /// Fills <see cref="ScriptLine.Spoken"/> of every line that has text with its translation; <see cref="Script.SpokenLanguage"/> is the language (the translations into other languages that were made before are kept
        /// aside, see <see cref="Script.UseSpokenLanguage"/>). Returns the places (in <see cref="Script.Lines"/>) of the lines
        /// the service declined to translate, which have no translation (none, usually).
        /// </summary>
        /// <param name="from">The language of the text, as a person says it ("Ukrainian").</param>
        /// <param name="to">The language to translate to.</param>
        /// <param name="toCode">The two letter code of <paramref name="to"/>.</param>
        /// <param name="only">The places (in <see cref="Script.Lines"/>) of the lines to translate when it is not all of them: the others are left as they are (a line by itself is sent without the lines round it).</param>
        /// <param name="fromRecorded">The language of the lines that are translated from the column Recorded (<see cref="Script.SourceOf"/>: a line with nothing in Said); <paramref name="from"/> when it is null.</param>
        /// <exception cref="VoiceOverException">The service did not answer as it should, or declined more than <see cref="MaximumDeclined"/> lines (<see cref="VoiceOverFailure.TranslationFailed"/>).</exception>
        public async Task<IReadOnlyList<int>> TranslateAsync(Script script, string from, string to, string toCode, IReadOnlyList<GlossaryEntry> glossary, IProgress<double>? progress, CancellationToken cancellationToken, IReadOnlyCollection<int>? only = null, string? fromRecorded = null)
        {
            // The translations into other languages that are there are put aside (not written over), and the ones into this language that were made before are back
            script.UseSpokenLanguage(toCode);

            // A line is translated from what was said in the video (Said), or, where that has nothing (or is turned off), from what the person recorded; the two are in different languages, so each is sent on its own
            var lines = script.Lines.Where((l, i) => !string.IsNullOrWhiteSpace(script.SourceOf(l)) && (only is null || only.Contains(i))).ToList();
            var declines = new Declines();
            var done = 0;
            foreach (var (language, kind) in new[] { (from, lines.Where(l => !script.FromRecorded(l)).ToList()), (string.IsNullOrWhiteSpace(fromRecorded) ? from : fromRecorded, lines.Where(script.FromRecorded).ToList()) })
            {
                var system = SystemText(language, to, glossary);
                for (var offset = 0; offset < kind.Count; offset += GroupSize)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    var group = kind.Skip(offset).Take(GroupSize).ToList();
                    await TranslateGroupAsync(system, script, group, declines, cancellationToken).ConfigureAwait(false);
                    done += group.Count;
                    progress?.Report((double)done / Math.Max(1, lines.Count));
                }
            }

            foreach (var line in script.Lines.Where((l, i) => string.IsNullOrWhiteSpace(script.SourceOf(l)) && (only is null || only.Contains(i))))
                line.Spoken = "";
            return [.. declines.Lines.Select(line => script.Lines.IndexOf(line)).Order()];
        }

        private async Task TranslateGroupAsync(string system, Script script, List<ScriptLine> group, Declines declines, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var items = group.Select((l, i) => new Item(i, script.LabelOf(l.Speaker), script.SourceOf(l))).ToList();
            try
            {
                var translated = await AskAsync(system, items, cancellationToken).ConfigureAwait(false);
                for (var i = 0; i < group.Count; i++)
                    group[i].Spoken = translated[i];
            }
            catch (ServiceDeclinedException ex) when (group.Count > 1)
            {
                // The words that are declined are in one half of the group or in both: each half is asked for by itself
                declines.Why = ex.Message;
                var half = group.Count / 2;
                await TranslateGroupAsync(system, script, group[..half], declines, cancellationToken).ConfigureAwait(false);
                await TranslateGroupAsync(system, script, group[half..], declines, cancellationToken).ConfigureAwait(false);
            }
            catch (ServiceDeclinedException ex)
            {
                // One line, and it is declined by itself: it stays as it was said, and is told
                group[0].Spoken = "";
                declines.Lines.Add(group[0]);
                declines.Why = ex.Message;
                if (declines.Lines.Count > MaximumDeclined)
                    throw new VoiceOverException($"The translation service declined {declines.Lines.Count} lines, so the translation was stopped: {declines.Why} Pick another service and translate again.", VoiceOverFailure.TranslationFailed, ex);
            }
        }

        internal static string SystemText(string from, string to, IReadOnlyList<GlossaryEntry> glossary)
        {
            var builder = new StringBuilder();
            builder.Append($"You translate the lines of a talk from {(string.IsNullOrWhiteSpace(from) ? "the language they are written in" : from)} into {to} so that a voice can read them aloud over the video. ");
            builder.Append("Keep the meaning and the way the person talks; write what is natural to say, with numbers and abbreviations in words; keep each translation about as long as the line, because it has to fit the time of the line. ");
            builder.Append("Do not join, split, add or leave out lines. ");
            if (glossary.Count > 0)
            {
                builder.Append("Write these names and terms exactly like this (do not translate them): ");
                builder.Append(string.Join("; ", glossary.Select(g => g.Term)));
                builder.Append(". ");
            }

            builder.Append("The user sends a JSON list of {\"id\", \"speaker\", \"text\"}. Answer with a JSON list of the same length, {\"id\", \"text\"} for each line, and nothing else: no comment, no code fence.");
            return builder.ToString();
        }

        private async Task<IReadOnlyList<string>> AskAsync(string system, List<Item> items, CancellationToken cancellationToken)
        {
            var user = JsonSerializer.Serialize(items.Select(i => new { id = i.Id, speaker = i.Speaker, text = i.Text }), Outgoing);
            string? last = null;
            for (var attempt = 0; attempt < 2; attempt++)
            {
                string reply;
                try
                {
                    reply = await complete(attempt == 0 ? system : system + " Your last answer was not a JSON list with one {\"id\", \"text\"} for each of the " + items.Count + " lines. Answer with that list only.", user, cancellationToken).ConfigureAwait(false);
                }
                catch (OperationCanceledException)
                {
                    throw;
                }
                catch (ServiceDeclinedException)
                {
                    throw; // asking again with the same words is declined again: the caller asks for smaller pieces
                }
                catch (Exception ex) when (ex is not VoiceOverException)
                {
                    throw new VoiceOverException("The translation service did not answer: " + ex.Message, VoiceOverFailure.TranslationFailed, ex);
                }

                last = reply;
                if (Parse(reply, items.Count) is { } parsed)
                    return parsed;
            }

            throw new VoiceOverException("The translation service did not answer with a list of " + items.Count + " lines: " + (last is { Length: > 200 } ? last[..200] + "..." : last), VoiceOverFailure.TranslationFailed);
        }

        /// <summary>The texts of the answer in order of id; null when it is not a list with every id from 0 to count - 1 once.</summary>
        internal static string[]? Parse(string reply, int count)
        {
            var text = reply.Trim();
            // A service that was told not to still puts the list in a code fence now and then
            var open = text.IndexOf('[');
            var close = text.LastIndexOf(']');
            if (open < 0 || close <= open)
                return null;

            try
            {
                var answers = JsonSerializer.Deserialize<List<Answer>>(text[open..(close + 1)], Options);
                if (answers is null || answers.Count != count || answers.Any(a => a.Text is null))
                    return null;

                var result = new string[count];
                foreach (var answer in answers)
                {
                    if (answer.Id < 0 || answer.Id >= count || result[answer.Id] is not null)
                        return null;
                    result[answer.Id] = answer.Text.Trim();
                }

                return result;
            }
            catch (JsonException)
            {
                return null;
            }
        }
    }
}
