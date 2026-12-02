using System.Text.Json;

namespace PhotoLiker.Shared
{
    /// <summary>
    /// A JSON file that lives in a folder of photos and describes that folder (the video, the book, the manuscript). The paths in it are made relative to the folder when it is written and
    /// full again when it is read (the caller does that in the two callbacks), so a folder that is moved keeps working. A file that cannot be read is no file: what the folder describes can
    /// always be made without it.
    /// </summary>
    public static class FolderJsonFile
    {
        /// <summary>
        /// What the folder's file says, or null when the folder has none or the file cannot be read (no file, no access, not JSON, a value of the wrong kind).
        /// </summary>
        /// <param name="resolve">Makes the paths in what was read full ones; given the object and the full path of the folder.</param>
        public static T? TryLoad<T>(string folder, string fileName, Action<T, string> resolve) where T : class
        {
            if (string.IsNullOrWhiteSpace(folder))
                return null;

            try
            {
                var path = Path.Combine(folder, fileName);
                if (!File.Exists(path))
                    return null;

                var settings = JsonSerializer.Deserialize<T>(File.ReadAllText(path));
                if (settings is null)
                    return null;

                resolve(settings, Path.GetFullPath(folder));
                return settings;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or NotSupportedException or ArgumentException)
            {
                return null;
            }
        }

        /// <summary>
        /// Writes what the folder is described by to the file of the folder (not making the folder: one that is gone is not brought back), a temporary file first and then moved over
        /// the old one, so a failure half way never leaves a broken file. What is written is a copy of <paramref name="settings"/> that <paramref name="store"/> has been given to change
        /// (the paths made relative, the version and the time put in), so the caller's own object stays as it is.
        /// </summary>
        /// <param name="options">How the copy is written.</param>
        /// <param name="store">Given the copy and the full path of the folder.</param>
        /// <param name="error">Why it could not be written; null when it was.</param>
        public static bool TrySave<T>(string folder, string fileName, T settings, JsonSerializerOptions options, Action<T, string> store, out string? error) where T : class
        {
            error = null;
            if (string.IsNullOrWhiteSpace(folder) || !Directory.Exists(folder))
            {
                error = $"The folder is not there: {folder}";
                return false;
            }

            try
            {
                var stored = JsonSerializer.Deserialize<T>(JsonSerializer.Serialize(settings, options))!;
                store(stored, Path.GetFullPath(folder));
                AtomicFile.Write(Path.Combine(folder, fileName), JsonSerializer.Serialize(stored, options));
                return true;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException or ArgumentException)
            {
                error = ex.Message;
                return false;
            }
        }
    }
}
