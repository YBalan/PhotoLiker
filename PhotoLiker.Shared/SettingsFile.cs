using System.Text.Json;
using System.Text.Json.Serialization;

namespace PhotoLiker.Shared
{
    /// <summary>
    /// A settings object kept in a JSON file of its own: read with the defaults for a file that is missing or not readable (having none is not an error), written all at once. The window
    /// that asks for a few values (stickers, trace bitmap, video to GIF) keeps them in one of these.
    /// </summary>
    public static class SettingsFile
    {
        /// <summary>Indented, enums written as their names (so the file can be read and edited by a person).</summary>
        public static JsonSerializerOptions Options { get; } = new()
        {
            WriteIndented = true,
            Converters = { new JsonStringEnumConverter() },
        };

        /// <summary>Reads the file; a file that is missing, empty or not readable gives the defaults. What is read is passed through <paramref name="normalize"/> (every value inside its range).</summary>
        public static T Load<T>(string path, Func<T, T> normalize) where T : class, new()
        {
            try
            {
                if (!File.Exists(path))
                    return new T();

                return normalize(JsonSerializer.Deserialize<T>(File.ReadAllText(path), Options) ?? new T());
            }
            catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException or NotSupportedException)
            {
                return new T();
            }
        }

        /// <summary>Writes the file (and its folder, when there is none); false when it could not be written (the settings are a convenience, never a reason to stop).</summary>
        public static bool Save<T>(string path, T settings)
        {
            try
            {
                AtomicFile.Write(path, JsonSerializer.Serialize(settings, Options), createFolder: true);
                return true;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException)
            {
                return false;
            }
        }
    }
}
