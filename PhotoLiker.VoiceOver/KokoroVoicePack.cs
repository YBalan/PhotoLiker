using System.IO.Compression;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;

namespace PhotoLiker.VoiceOver
{
    /// <summary>
    /// The voice file of the Kokoro model (<c>voices-v1.0.bin</c>): a NumPy archive (a zip of <c>.npy</c> files), one array for each voice, of 510 rows of 256 numbers. A voice is not a recording but this table: the
    /// row that is used says how the voice sounds when the text has as many sounds as the row's number, so a short text and a long one are given different rows of the same voice. A voice is read from the file when
    /// it is first asked for (the file has fifty-four and a text uses one or two).
    /// </summary>
    internal sealed partial class KokoroVoicePack(string path)
    {
        internal const int Rows = 510;
        internal const int Width = 256;

        private readonly Dictionary<string, float[]> _loaded = new(StringComparer.Ordinal);

        /// <summary>The names of the voices in the file.</summary>
        internal IReadOnlyList<string> Names()
        {
            using var archive = ZipFile.OpenRead(path);
            return [.. archive.Entries.Where(e => e.Name.EndsWith(".npy", StringComparison.Ordinal)).Select(e => e.Name[..^4]).Order(StringComparer.Ordinal)];
        }

        /// <summary>The style for a text of this many sounds: row <paramref name="tokens"/> - 1 of the voice (the last row for a text that has more sounds than the voice has rows).</summary>
        /// <exception cref="VoiceOverException">The file has no such voice, or is not a voice file (<see cref="VoiceOverFailure.ModelMissing"/>).</exception>
        internal float[] StyleFor(string voice, int tokens)
        {
            var all = Load(voice);
            var row = Math.Clamp(tokens, 1, Rows) - 1;
            return all.AsSpan(row * Width, Width).ToArray();
        }

        private float[] Load(string voice)
        {
            lock (_loaded)
            {
                if (_loaded.TryGetValue(voice, out var known))
                    return known;

                try
                {
                    using var archive = ZipFile.OpenRead(path);
                    var entry = archive.GetEntry(voice + ".npy")
                        ?? throw new VoiceOverException($"The voice file has no voice {voice}.", VoiceOverFailure.ModelMissing);
                    using var stream = entry.Open();
                    var array = ReadNpy(stream);
                    _loaded[voice] = array;
                    return array;
                }
                catch (Exception ex) when (ex is InvalidDataException or IOException or FormatException)
                {
                    throw new VoiceOverException($"The voice file could not be read: {ex.Message}", VoiceOverFailure.ModelMissing, ex);
                }
            }
        }

        /// <summary>Reads a <c>.npy</c> file of 32 bit floats, 510 by 1 by 256 (the way NumPy saves them: a header of text, then the numbers, little endian).</summary>
        /// <exception cref="FormatException">It is another kind of array.</exception>
        internal static float[] ReadNpy(Stream stream)
        {
            var start = new byte[10];
            stream.ReadExactly(start);
            if (start[0] != 0x93 || Encoding.ASCII.GetString(start, 1, 5) != "NUMPY")
                throw new FormatException("It is not a NumPy file.");

            // Version 1 writes the length of the header in two bytes, the later versions in four
            var major = start[6];
            int headerLength;
            if (major == 1)
            {
                headerLength = start[8] | (start[9] << 8);
            }
            else
            {
                var more = new byte[2];
                stream.ReadExactly(more);
                headerLength = start[8] | (start[9] << 8) | (more[0] << 16) | (more[1] << 24);
            }

            var header = new byte[headerLength];
            stream.ReadExactly(header);
            var text = Encoding.Latin1.GetString(header);
            if (!text.Contains("'<f4'", StringComparison.Ordinal) || !text.Contains("'fortran_order': False", StringComparison.Ordinal))
                throw new FormatException("The numbers are not 32 bit floats in the usual order: " + text.Trim());

            var shape = ShapeOf().Match(text);
            if (!shape.Success)
                throw new FormatException("The array has no shape: " + text.Trim());
            var count = 1;
            foreach (var part in shape.Groups[1].Value.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
                count *= int.Parse(part, System.Globalization.CultureInfo.InvariantCulture);
            if (count != Rows * Width)
                throw new FormatException($"The array has {count} numbers, a voice has {Rows * Width}.");

            var numbers = new float[count];
            stream.ReadExactly(MemoryMarshal.AsBytes(numbers.AsSpan()));
            if (!BitConverter.IsLittleEndian)
                throw new FormatException("This computer reads the numbers the other way round.");
            return numbers;
        }

        [GeneratedRegex(@"'shape':\s*\(([^)]*)\)")]
        private static partial Regex ShapeOf();
    }
}
