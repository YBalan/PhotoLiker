namespace PhotoLiker.Shared
{
    /// <summary>Writing a file so that a failure half way never leaves a broken one: it is written next to the file first and then moved over it.</summary>
    public static class AtomicFile
    {
        /// <summary>What is added to the name of the file for the one it is written to first.</summary>
        public const string TemporarySuffix = ".tmp";

        /// <summary>
        /// Writes the text next to the file first and then moves it over the file. Windows sometimes refuses the move for a moment (a virus scanner or the
        /// indexer is looking at the new file), so it is tried again a few times before the failure is given up on and thrown (the half-written file is deleted).
        /// </summary>
        /// <param name="createFolder">Make the folder of the file if it is not there (not for a photo folder: a folder that is gone is not brought back).</param>
        public static void Write(string file, string text, bool createFolder = false) =>
            Write(file, temporary => File.WriteAllText(temporary, text), TemporarySuffix, createFolder);

        /// <summary>
        /// The same for a file that is not text: <paramref name="writeTo"/> is given the path of the file to write (the name of <paramref name="file"/> with <paramref name="suffix"/> added) and
        /// writes all of it, closed again when it returns. What it throws is thrown after the half-written file is deleted.
        /// </summary>
        public static void Write(string file, Action<string> writeTo, string suffix = TemporarySuffix, bool createFolder = false)
        {
            var temporary = file + suffix;
            try
            {
                if (createFolder)
                    Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(file))!);

                writeTo(temporary);
                Replace(temporary, file);
            }
            catch
            {
                TryDelete(temporary);
                throw;
            }
        }

        /// <summary>Moves the written file over <paramref name="file"/>, trying again a few times when Windows holds either for a moment (see <see cref="FileRetry"/>).</summary>
        public static void Replace(string written, string file) =>
            FileRetry.Run(() => File.Move(written, file, overwrite: true), attempts: 4, delayMilliseconds: 40);

        /// <summary>Deletes a file that is only left over (a temporary one); one that stays is not worth failing for.</summary>
        public static void TryDelete(string path)
        {
            try
            {
                File.Delete(path);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // a file in a temporary place that stays is not worth failing for
            }
        }
    }
}
