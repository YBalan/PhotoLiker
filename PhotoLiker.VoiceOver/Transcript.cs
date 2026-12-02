using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using PhotoLiker.Shared;

namespace PhotoLiker.VoiceOver
{
    /// <summary>A word that was said: its text (with the punctuation that follows it) and when it starts and ends, in seconds from the start of the video.</summary>
    public sealed record Word(string Text, double Start, double End);

    /// <summary>
    /// What was heard in a video: the language (as the recognizer says it, "uk") and the words with their times. It is kept as <c>transcript.json</c> beside the other files of the work, so that it can
    /// be read, corrected by hand and used again by other tools.
    /// </summary>
    public sealed class Transcript
    {
        public string Language { get; set; } = "";

        /// <summary>The length of the sound, in seconds.</summary>
        public double Duration { get; set; }

        public List<Word> Words { get; set; } = [];

        [JsonIgnore]
        public string Text => string.Join(' ', Words.Select(w => w.Text));

        private static readonly JsonSerializerOptions Options = new()
        {
            WriteIndented = true,
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
            DefaultIgnoreCondition = JsonIgnoreCondition.Never,
            NumberHandling = JsonNumberHandling.AllowReadingFromString,
            Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping, // the letters are written as they are: the file is read by people
        };

        public void Save(string path) => AtomicFile.Write(path, JsonSerializer.Serialize(Rounded(), Options), createFolder: true);

        /// <summary>Reads the file; null when it is not there or is not a transcript.</summary>
        public static Transcript? Load(string path)
        {
            try
            {
                return File.Exists(path) ? JsonSerializer.Deserialize<Transcript>(File.ReadAllText(path), Options) : null;
            }
            catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException)
            {
                return null;
            }
        }

        // Times to the millisecond: more is the noise of the model, and makes the file hard to read
        private Transcript Rounded() => new()
        {
            Language = Language,
            Duration = Math.Round(Duration, 3),
            Words = [.. Words.Select(w => w with { Start = Math.Round(w.Start, 3), End = Math.Round(w.End, 3) })],
        };

        /// <summary>A time as a person reads it: 1:05.250 (hours only when there are some).</summary>
        public static string Format(double seconds)
        {
            var t = TimeSpan.FromSeconds(Math.Max(0, seconds));
            return t.TotalHours >= 1
                ? string.Create(CultureInfo.InvariantCulture, $"{(int)t.TotalHours}:{t.Minutes:00}:{t.Seconds:00}.{t.Milliseconds:000}")
                : string.Create(CultureInfo.InvariantCulture, $"{t.Minutes}:{t.Seconds:00}.{t.Milliseconds:000}");
        }
    }
}
