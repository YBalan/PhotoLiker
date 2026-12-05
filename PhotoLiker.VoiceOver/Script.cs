using System.Text.Json;
using System.Text.Json.Serialization;
using PhotoLiker.Shared;

namespace PhotoLiker.VoiceOver
{
    /// <summary>One thing said by one speaker: when it starts and ends in the video, who says it, what was said (as corrected) and what the new voice will say (the same, or its translation).</summary>
    public sealed class ScriptLine
    {
        public double Start { get; set; }

        public double End { get; set; }

        /// <summary>The number of the speaker, from 0 (see <see cref="Script.Speakers"/>).</summary>
        public int Speaker { get; set; }

        /// <summary>What was said, in the language of the video.</summary>
        public string Text { get; set; } = "";

        /// <summary>What the new voice says: the translation of <see cref="Text"/> into <see cref="Script.SpokenLanguage"/>, or empty while there is none (then <see cref="Text"/> is said).</summary>
        public string Spoken { get; set; } = "";

        /// <summary>
        /// What the person said into the microphone over this line while the video played: the words of the recordings (see <see cref="RecordingFiles"/>) that fall in the time of the line, as the speech recognition
        /// wrote them. A column of its own, beside <see cref="Text"/> and <see cref="Spoken"/>: nothing says it, and it is empty until the recordings are read.
        /// </summary>
        public string Recorded { get; set; } = "";

        /// <summary>
        /// The translations of this line into the other languages that were made before, by the two letter code of the language ("en"): they are put aside when another language is picked for the voice and come back
        /// when that language is picked again (see <see cref="Script.UseSpokenLanguage"/>). Null while there are none.
        /// </summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public Dictionary<string, string>? OtherSpoken { get; set; }

        /// <summary>What the new voice says: <see cref="Spoken"/>, or <see cref="Text"/> for a line that was not translated.</summary>
        [JsonIgnore]
        public string ToSay => string.IsNullOrWhiteSpace(Spoken) ? Text : Spoken;
    }

    /// <summary>A speaker of the video: a number from 0 in the order the voices were first heard, a name the person gives, and the voice that will speak for them.</summary>
    public sealed class ScriptSpeaker
    {
        public int Number { get; set; }

        /// <summary>The name of the person ("" until they are named); the number is the name then.</summary>
        public string Name { get; set; } = "";

        /// <summary>The key of the voice that speaks for this speaker (<see cref="VoiceInfo.Key"/>), "" for the one that is chosen by the program.</summary>
        public string Voice { get; set; } = "";

        [JsonIgnore]
        public string Label => string.IsNullOrWhiteSpace(Name) ? $"Speaker {Number + 1}" : Name.Trim();
    }

    /// <summary>
    /// What the steps after the hearing work on, kept as <c>script.json</c>: the language of the video, the speakers, and the lines (the words that were said put together by the speaker
    /// and the pauses). The person may correct it by hand in the window, and the file can be corrected by hand too.
    /// </summary>
    public sealed class Script
    {
        /// <summary>The language of <see cref="ScriptLine.Text"/> ("uk").</summary>
        public string Language { get; set; } = "";

        /// <summary>The language <see cref="ScriptLine.Spoken"/> is in ("" while that is not known, as in a script written by hand): the translations into other languages are in <see cref="ScriptLine.OtherSpoken"/>.</summary>
        public string SpokenLanguage { get; set; } = "";

        public List<ScriptSpeaker> Speakers { get; set; } = [];

        public List<ScriptLine> Lines { get; set; } = [];

        /// <summary>The column Said (<see cref="ScriptLine.Text"/>) is turned off by the person: it is greyed in the window and the lines are not translated from it.</summary>
        public bool SaidOff { get; set; }

        /// <summary>The column Recorded (<see cref="ScriptLine.Recorded"/>) is turned off by the person: it is greyed in the window and the lines are not translated from it.</summary>
        public bool RecordedOff { get; set; }

        /// <summary>The language of <see cref="ScriptLine.Recorded"/> as the speech recognition heard it ("en"); "" while that is not known.</summary>
        public string RecordedLanguage { get; set; } = "";

        /// <summary>
        /// The words of a line that are translated: <see cref="ScriptLine.Text"/> (Said), and when there is nothing there (or its column is off) <see cref="ScriptLine.Recorded"/>; "" when neither is to be used, so that
        /// the line has nothing to translate.
        /// </summary>
        public string SourceOf(ScriptLine line)
        {
            if (!SaidOff && !string.IsNullOrWhiteSpace(line.Text))
                return line.Text;

            return !RecordedOff && !string.IsNullOrWhiteSpace(line.Recorded) ? line.Recorded : "";
        }

        /// <summary>The words of the line that are translated are the ones that the person recorded (Said has none to give).</summary>
        public bool FromRecorded(ScriptLine line) => (SaidOff || string.IsNullOrWhiteSpace(line.Text)) && !RecordedOff && !string.IsNullOrWhiteSpace(line.Recorded);

        // The letters of the text are written as they are (not as \u0416 codes): a person reads and corrects the file by hand, and these files are not put into web pages
        private static readonly JsonSerializerOptions Options = new() { WriteIndented = true, PropertyNamingPolicy = JsonNamingPolicy.CamelCase, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

        public void Save(string path) => AtomicFile.Write(path, JsonSerializer.Serialize(this, Options), createFolder: true);

        /// <summary>The script as text (the same as the file holds), to keep how it was and bring it back.</summary>
        public string ToJson() => JsonSerializer.Serialize(this, Options);

        /// <summary>A script from the text <see cref="ToJson"/> made; null when it is not one.</summary>
        public static Script? FromJson(string json)
        {
            try
            {
                return JsonSerializer.Deserialize<Script>(json, Options);
            }
            catch (JsonException)
            {
                return null;
            }
        }

        /// <summary>Reads the file; null when it is not there or is not a script.</summary>
        public static Script? Load(string path)
        {
            try
            {
                return File.Exists(path) ? JsonSerializer.Deserialize<Script>(File.ReadAllText(path), Options) : null;
            }
            catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException)
            {
                return null;
            }
        }

        /// <summary>
        /// Makes <see cref="ScriptLine.Spoken"/> the translation into the language <paramref name="code"/>: what is there now is put aside (in <see cref="ScriptLine.OtherSpoken"/>) under the language it is in, and
        /// the translation into <paramref name="code"/> that was put aside before comes back, or the line has none yet (empty) while there was none. Text whose language is not known (<see cref="SpokenLanguage"/>
        /// is empty) is taken for a translation into <paramref name="code"/>, as it is. Returns whether anything changed.
        /// </summary>
        public bool UseSpokenLanguage(string? code)
        {
            var target = Normalize(code);
            var current = Normalize(SpokenLanguage);
            if (target.Length == 0 || target == current)
                return false;

            SpokenLanguage = target;
            if (current.Length == 0)
                return true;

            foreach (var line in Lines)
            {
                if (!string.IsNullOrWhiteSpace(line.Spoken))
                    (line.OtherSpoken ??= [])[current] = line.Spoken;

                line.Spoken = "";
                if (line.OtherSpoken is { } aside && aside.Remove(target, out var back))
                    line.Spoken = back;
                if (line.OtherSpoken is { Count: 0 })
                    line.OtherSpoken = null;
            }

            return true;
        }

        private static string Normalize(string? code) => (code ?? "").Trim().ToLowerInvariant();

        /// <summary>The speaker with this number, made when the script has none (a line of a speaker the list forgot).</summary>
        public ScriptSpeaker SpeakerOf(int number)
        {
            var found = Speakers.FirstOrDefault(s => s.Number == number);
            if (found is not null)
                return found;

            found = new ScriptSpeaker { Number = number };
            Speakers.Add(found);
            return found;
        }

        /// <summary>The label of a speaker, with a name or without ("Speaker 2").</summary>
        public string LabelOf(int number) => Speakers.FirstOrDefault(s => s.Number == number)?.Label ?? $"Speaker {number + 1}";
    }

    /// <summary>Step 4, first half: the words and the speaker turns put together into lines.</summary>
    public static class ScriptBuilder
    {
        /// <summary>A pause this long between two words starts another line.</summary>
        public const double LineGapSeconds = 0.9;

        /// <summary>A sentence that ends with a pause of this much (or more) starts another line.</summary>
        public const double SentenceGapSeconds = 0.35;

        /// <summary>A line is not made longer than this (in characters) once a sentence has ended.</summary>
        public const int LineCharacters = 140;

        /// <summary>The turn a word belongs to: the one that covers most of it; else the nearest one within 0.6 s; else null.</summary>
        internal static int? SpeakerOfWord(Word word, IReadOnlyList<SpeakerTurn> turns)
        {
            SpeakerTurn? best = null;
            var bestOverlap = 0.0;
            foreach (var turn in turns)
            {
                var overlap = Math.Min(word.End, turn.End) - Math.Max(word.Start, turn.Start);
                if (overlap > bestOverlap)
                {
                    bestOverlap = overlap;
                    best = turn;
                }
            }

            if (best is not null)
                return best.Speaker;

            var middle = (word.Start + word.End) / 2;
            var nearest = turns.Select(t => (Turn: t, Distance: middle < t.Start ? t.Start - middle : middle > t.End ? middle - t.End : 0)).OrderBy(x => x.Distance).FirstOrDefault();
            return nearest.Turn is not null && nearest.Distance <= 0.6 ? nearest.Turn.Speaker : null;
        }

        private static bool EndsSentence(string text) => text.TrimEnd('"', '\'', '»', '”', ')').EndsWith('.') || text.EndsWith('?') || text.EndsWith('!') || text.EndsWith('…');

        public static Script Fuse(Transcript transcript, IReadOnlyList<SpeakerTurn> turns)
        {
            var script = new Script { Language = transcript.Language };
            var previous = 0;
            var speakers = new List<int>();
            foreach (var word in transcript.Words)
            {
                // A word that no turn covers is said by the speaker before it
                previous = SpeakerOfWord(word, turns) ?? previous;
                speakers.Add(previous);
            }

            ScriptLine? line = null;
            for (var i = 0; i < transcript.Words.Count; i++)
            {
                var word = transcript.Words[i];
                var speaker = speakers[i];
                var start = line is null
                    || speaker != line.Speaker
                    || word.Start - line.End >= LineGapSeconds
                    || (EndsSentence(line.Text) && (word.Start - line.End >= SentenceGapSeconds || line.Text.Length >= LineCharacters));
                if (start)
                {
                    line = new ScriptLine { Start = word.Start, End = word.End, Speaker = speaker, Text = word.Text };
                    script.Lines.Add(line);
                }
                else
                {
                    line!.Text += " " + word.Text;
                    line.End = Math.Max(line.End, word.End);
                }
            }

            var count = Math.Max(turns.Count == 0 ? 0 : turns.Max(t => t.Speaker) + 1, script.Lines.Count == 0 ? 0 : script.Lines.Max(l => l.Speaker) + 1);
            for (var n = 0; n < Math.Max(1, count); n++)
                script.Speakers.Add(new ScriptSpeaker { Number = n });

            return script;
        }
    }
}
