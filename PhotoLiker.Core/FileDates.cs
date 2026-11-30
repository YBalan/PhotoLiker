using PhotoLiker.Shared;

namespace PhotoLiker.Core
{
    /// <summary>Setting the dates of a file that the app has just written, and letting a file written next to it take its place.</summary>
    public static class FileDates
    {
        private const int MaxMoveAttempts = 5;

        /// <summary>
        /// Sets the dates of the file through the handle it is written with, before it is closed. A network share (a Samba one, such as a router
        /// shows) moves the date of change to now when a handle that wrote is closed, a moment after a date that was set by name through another
        /// handle: it did, now and then, with the date set by name right after the write. A date set through the handle that wrote is kept.
        /// A drive that refuses this leaves the dates to be set by name afterwards (and read back, see <see cref="JpegExif.Save"/>).
        /// </summary>
        public static void SetOnHandle(FileStream stream, DateTime createdUtc, DateTime writtenUtc)
        {
            try
            {
                File.SetCreationTimeUtc(stream.SafeFileHandle, createdUtc);
                File.SetLastWriteTimeUtc(stream.SafeFileHandle, writtenUtc);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException)
            {
                // by name, afterwards
            }
        }

        /// <summary>
        /// Replaces the file with <paramref name="bytes"/>, whole or not at all: they are written to a file of the same name with ".saving" added, flushed to the disk, given the dates through
        /// the handle they were written with (see <see cref="SetOnHandle"/>) and moved over the file (see <see cref="MoveOver"/>). Nothing is left beside the file when it fails.
        /// </summary>
        public static void WriteOver(string path, byte[] bytes, DateTime createdUtc, DateTime writtenUtc)
        {
            var temp = path + ".saving";
            try
            {
                using (var stream = new FileStream(temp, FileMode.Create, FileAccess.Write, FileShare.None))
                {
                    stream.Write(bytes);
                    stream.Flush(flushToDisk: true);
                    SetOnHandle(stream, createdUtc, writtenUtc);
                }
                MoveOver(temp, path);
            }
            catch
            {
                AtomicFile.TryDelete(temp); // the temporary file is all that is left; nothing else to do
                throw;
            }
        }

        /// <summary>
        /// Moves <paramref name="written"/> over <paramref name="path"/>. A network share now and then refuses ("access denied") to replace a file
        /// that something has just had open, such as the app itself a moment ago when it read the photo, and takes it a little later: the
        /// move is tried again a few times. A file that is read-only is not tried again, since waiting does not change that.
        /// </summary>
        public static void MoveOver(string written, string path) =>
            FileRetry.Run(
                () => File.Move(written, path, overwrite: true),
                MaxMoveAttempts,
                delayMilliseconds: 150,
                giveUp: ex => ex is FileNotFoundException or DirectoryNotFoundException
                    || (File.Exists(path) && File.GetAttributes(path).HasFlag(FileAttributes.ReadOnly)));
    }
}
