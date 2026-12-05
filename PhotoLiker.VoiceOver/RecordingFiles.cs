using System.Globalization;
using System.Text.RegularExpressions;

namespace PhotoLiker.VoiceOver
{
    /// <summary>One piece of voice that was recorded while the video played: its file, and the places of the video (in seconds) where it begins and where it ends.</summary>
    public sealed record RecordedPart(string Path, double Start, double End)
    {
        /// <summary>How long the piece is.</summary>
        public double Duration => Math.Max(0, End - Start);
    }

    /// <summary>
    /// The recordings of a video: every piece of voice that was recorded between pressing Record and pressing Pause or Stop is a file of its own in the folder <see cref="FolderName"/> of the work, named by the
    /// places of the <b>video</b> it was recorded at, <c>00-01-05.800 - 00-02-10.000.mp3</c> (hours-minutes-seconds.milliseconds; a file name cannot hold a colon). So the name says where in the video the piece
    /// belongs, the files sort in the order of the video, and a program that lays them on a timeline (FilmCraft) needs nothing but the names.
    /// </summary>
    public static class RecordingFiles
    {
        /// <summary>The folder of the work that holds the recordings.</summary>
        public const string FolderName = "recordings";

        /// <summary>A piece shorter than this is a click of the button, not a voice: it is not kept.</summary>
        public const double MinSeconds = 0.05;

        private static readonly Regex StemPattern = new(
            @"^(?<ah>\d{2,})-(?<am>\d{2})-(?<as>\d{2})\.(?<af>\d{3}) - (?<bh>\d{2,})-(?<bm>\d{2})-(?<bs>\d{2})\.(?<bf>\d{3})(?: \(\d+\))?$",
            RegexOptions.CultureInvariant);

        /// <summary>A place of the video written for a file name: <c>00-01-05.800</c> (rounded to the millisecond).</summary>
        public static string Stamp(double seconds)
        {
            var milliseconds = (long)Math.Round(Math.Max(0, double.IsFinite(seconds) ? seconds : 0) * 1000);
            return string.Create(CultureInfo.InvariantCulture, $"{milliseconds / 3_600_000:00}-{milliseconds / 60_000 % 60:00}-{milliseconds / 1000 % 60:00}.{milliseconds % 1000:000}");
        }

        /// <summary>The name of a piece without its ending: <c>00-01-05.800 - 00-02-10.000</c>.</summary>
        public static string Stem(double start, double end) => Stamp(start) + " - " + Stamp(end);

        /// <summary>
        /// The path (without the ending) that a piece from <paramref name="start"/> to <paramref name="end"/> is kept at in <paramref name="folder"/>: its stem, with <c> (2)</c> and so on when a piece of the very same
        /// places is there already (a take that is recorded again between the same two milliseconds).
        /// </summary>
        public static string UniquePath(string folder, double start, double end)
        {
            var stem = Path.Combine(folder, Stem(start, end));
            var candidate = stem;
            for (var number = 2; File.Exists(candidate + ".wav") || File.Exists(candidate + Mp3Files.Extension); number++)
                candidate = $"{stem} ({number})";
            return candidate;
        }

        /// <summary>Reads the places out of the name of a file (<c>00-01-05.800 - 00-02-10.000.mp3</c>); false for a file that is not a recording (any other name, or a file that is still being made).</summary>
        public static bool TryParse(string path, out RecordedPart part)
        {
            part = new RecordedPart(path, 0, 0);
            var extension = Path.GetExtension(path);
            if (!extension.Equals(".wav", StringComparison.OrdinalIgnoreCase) && !extension.Equals(Mp3Files.Extension, StringComparison.OrdinalIgnoreCase))
                return false;

            var match = StemPattern.Match(Path.GetFileNameWithoutExtension(path));
            if (!match.Success)
                return false;

            var start = Seconds(match, "a");
            var end = Seconds(match, "b");
            if (end <= start)
                return false;

            part = new RecordedPart(path, start, end);
            return true;
        }

        private static double Seconds(Match match, string which) =>
            long.Parse(match.Groups[which + "h"].Value, CultureInfo.InvariantCulture) * 3600
            + long.Parse(match.Groups[which + "m"].Value, CultureInfo.InvariantCulture) * 60
            + long.Parse(match.Groups[which + "s"].Value, CultureInfo.InvariantCulture)
            + long.Parse(match.Groups[which + "f"].Value, CultureInfo.InvariantCulture) / 1000.0;

        /// <summary>The recordings in a folder, in the order of the video (where they begin, then where they end). Nothing when there is no folder. Of a WAV and an MP3 with one name only the MP3 is listed.</summary>
        public static IReadOnlyList<RecordedPart> List(string folder)
        {
            try
            {
                if (!Directory.Exists(folder))
                    return [];

                var parts = new List<RecordedPart>();
                foreach (var file in Directory.EnumerateFiles(folder))
                {
                    if (TryParse(file, out var part))
                        parts.Add(part);
                }

                // An MP3 that is made from a WAV is there beside it for a moment (or for good, when the WAV could not be deleted): it is one recording
                var mp3Stems = parts.Where(p => Mp3Files.Is(p.Path)).Select(p => Path.ChangeExtension(p.Path, null)).ToHashSet(StringComparer.OrdinalIgnoreCase);
                return [.. parts
                    .Where(p => Mp3Files.Is(p.Path) || !mp3Stems.Contains(Path.ChangeExtension(p.Path, null)))
                    .OrderBy(p => p.Start).ThenBy(p => p.End).ThenBy(p => p.Path, StringComparer.OrdinalIgnoreCase)];
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                return [];
            }
        }

        /// <summary>
        /// The recordings in the order they were made (the one that was written first is first): laid one after the other on one track of a timeline, a later one covers what it overlaps, so that a part that was
        /// recorded again by going back to it replaces the earlier take.
        /// </summary>
        public static IReadOnlyList<RecordedPart> InOrderMade(IEnumerable<RecordedPart> parts) =>
            [.. parts.Select(p => (Part: p, Written: WrittenAt(p.Path))).OrderBy(x => x.Written).ThenBy(x => x.Part.Start).Select(x => x.Part)];

        private static DateTime WrittenAt(string path)
        {
            try
            {
                return File.GetLastWriteTimeUtc(path);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                return DateTime.MinValue;
            }
        }
    }
}
