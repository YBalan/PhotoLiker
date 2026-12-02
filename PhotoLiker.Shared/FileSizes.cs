using System.Globalization;

namespace PhotoLiker.Shared
{
    /// <summary>The size of a file as a person reads it.</summary>
    public static class FileSizes
    {
        /// <summary>The size in the unit that fits, a point for the decimals in any language: "500 KB", "84.7 MB", "3 GB".</summary>
        public static string Text(long bytes) => bytes switch
        {
            >= 1L << 30 => string.Create(CultureInfo.InvariantCulture, $"{bytes / (double)(1L << 30):0.##} GB"),
            >= 1L << 20 => string.Create(CultureInfo.InvariantCulture, $"{bytes / (double)(1L << 20):0.#} MB"),
            _ => string.Create(CultureInfo.InvariantCulture, $"{bytes / 1024d:0} KB"),
        };
    }
}
