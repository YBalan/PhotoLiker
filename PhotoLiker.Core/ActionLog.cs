namespace PhotoLiker.Core
{
    /// <summary>
    /// The log that an action on many files writes into the photo folder before it changes them, so that it can be undone (moving duplicates, aligning dates): one JSON lines file for a run,
    /// <c>&lt;prefix&gt;&lt;date and time&gt;.jsonl</c>, renamed to end in <c>.undone.jsonl</c> when the run has been undone completely. What is in a log is the business of the action; where
    /// the logs are, which one is the latest and which are done with is the same for all of them.
    /// </summary>
    public static class ActionLog
    {
        private const string Extension = ".jsonl";

        /// <summary>How the name of a log that has been undone ends.</summary>
        public const string UndoneSuffix = ".undone.jsonl";

        /// <summary>The log of a run that starts at this moment.</summary>
        public static string NewFile(string folder, string prefix, DateTime now) => Path.Combine(folder, $"{prefix}{now:yyyyMMdd-HHmmss}{Extension}");

        /// <summary>The newest log of the actions with this prefix in the folder that has not been undone, or null.</summary>
        public static string? Latest(string folder, string prefix)
        {
            if (string.IsNullOrWhiteSpace(folder) || !Directory.Exists(folder))
                return null;

            try
            {
                return Directory.EnumerateFiles(folder, prefix + "*" + Extension, SearchOption.TopDirectoryOnly)
                    .Where(f => !f.EndsWith(UndoneSuffix, StringComparison.OrdinalIgnoreCase))
                    .OrderByDescending(f => f, StringComparer.OrdinalIgnoreCase)
                    .FirstOrDefault();
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                return null;
            }
        }

        /// <summary>Renames a log whose run has been undone completely, so that <see cref="Latest"/> finds the run before it next time.</summary>
        public static void MarkUndone(string logFile) =>
            File.Move(logFile, logFile[..^Extension.Length] + UndoneSuffix, overwrite: true);
    }
}
