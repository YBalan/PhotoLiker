namespace PhotoLiker.Shared
{
    /// <summary>Names for files.</summary>
    public static class FileNames
    {
        /// <summary>
        /// The path itself when no file has it; otherwise the first of "name (2).ext", "name (3).ext" and so on that no file has, in the same folder. Nothing is created, so a name that is
        /// free now can be taken by something else a moment later.
        /// </summary>
        public static string FirstFree(string path)
        {
            if (!File.Exists(path))
                return path;

            var folder = Path.GetDirectoryName(path)!;
            var name = Path.GetFileNameWithoutExtension(path);
            var extension = Path.GetExtension(path);
            for (var number = 2; ; number++)
            {
                var candidate = Path.Combine(folder, $"{name} ({number}){extension}");
                if (!File.Exists(candidate))
                    return candidate;
            }
        }
    }
}
