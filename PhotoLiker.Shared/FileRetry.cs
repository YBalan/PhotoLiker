namespace PhotoLiker.Shared
{
    /// <summary>
    /// Doing something to a file that has just been written, again a moment later when it failed. A file that has just been written is looked at by the virus scanner and the search indexer
    /// of Windows, and a network share now and then refuses to replace a file something has just had open: moving it, or setting its dates, then fails for a moment and works a moment later.
    /// </summary>
    public static class FileRetry
    {
        /// <summary>The error Windows gives for a file that is there already (ERROR_FILE_EXISTS).</summary>
        private const int FileExistsHResult = unchecked((int)0x80070050);

        /// <summary>
        /// Runs <paramref name="action"/>; an <see cref="IOException"/> or <see cref="UnauthorizedAccessException"/> makes it wait (a little longer each time) and run again, up to
        /// <paramref name="attempts"/> runs in all, and the last failure is thrown. A failure that waiting does not change is thrown at once: a file that is there already (see
        /// <see cref="IsPermanent"/>) and whatever <paramref name="giveUp"/> says.
        /// </summary>
        /// <param name="delayMilliseconds">The wait after the first failure; the second waits twice as long, and so on.</param>
        /// <param name="giveUp">Another reason for not trying again (the file is read-only, it is not there); null for none.</param>
        public static void Run(Action action, int attempts = 5, int delayMilliseconds = 120, Func<Exception, bool>? giveUp = null)
        {
            for (var attempt = 1; ; attempt++)
            {
                try
                {
                    action();
                    return;
                }
                catch (Exception ex) when (attempt < attempts && (ex is IOException or UnauthorizedAccessException) && !IsPermanent(ex) && giveUp?.Invoke(ex) != true)
                {
                    Thread.Sleep(delayMilliseconds * attempt);
                }
            }
        }

        /// <summary>A file that is already there is no sharing violation: it will not be there less a moment later.</summary>
        public static bool IsPermanent(Exception ex) => ex is IOException && ex.HResult == FileExistsHResult;
    }
}
