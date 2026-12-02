using System.Text;

namespace PhotoLiker.VoiceOver
{
    /// <summary>The sound of a file as numbers between -1 and 1 (one channel), and how many of them there are in a second.</summary>
    public sealed record Pcm(int SampleRate, float[] Samples)
    {
        public double Seconds => SampleRate <= 0 ? 0 : (double)Samples.Length / SampleRate;
    }

    /// <summary>
    /// Reading and writing WAV files (what the voices write and what the speech models are given). It reads 8, 16, 24 and 32 bit whole numbers and 32 bit floats, any number of channels (mixed
    /// into one), and writes 16 bit mono. It is not a general sound library: a file in another format (a compressed one) is a <see cref="InvalidDataException"/>.
    /// </summary>
    public static class WavFile
    {
        public static Pcm Read(string path)
        {
            using var stream = File.OpenRead(path);
            return Read(stream);
        }

        public static Pcm Read(Stream stream)
        {
            var header = ReadHeader(stream);
            stream.Position = header.DataStart;
            var data = new byte[header.DataLength];
            stream.ReadExactly(data);
            return Decode(data, header);
        }

        /// <summary>
        /// Only a stretch of the sound of a file (in seconds from its start; the part of the stretch that is outside the file is left out), read without reading the rest: a line of a talk of an hour is a few
        /// seconds of a file of tens of megabytes.
        /// </summary>
        public static Pcm ReadRange(string path, double startSeconds, double endSeconds)
        {
            using var stream = File.OpenRead(path);
            var header = ReadHeader(stream);
            var bytesPerFrame = header.Channels * header.Bits / 8;
            var frames = header.DataLength / bytesPerFrame;
            var first = Math.Clamp((long)Math.Floor(Math.Max(0, startSeconds) * header.Rate), 0, frames);
            var last = Math.Clamp((long)Math.Ceiling(Math.Max(0, endSeconds) * header.Rate), first, frames);
            stream.Position = header.DataStart + first * bytesPerFrame;
            var data = new byte[(last - first) * bytesPerFrame];
            stream.ReadExactly(data);
            return Decode(data, header);
        }

        private readonly record struct Header(int Format, int Channels, int Rate, int Bits, long DataStart, long DataLength);

        /// <summary>The format of the sound and where its data is (the stream is left somewhere after the header).</summary>
        private static Header ReadHeader(Stream stream)
        {
            using var reader = new BinaryReader(stream, Encoding.ASCII, leaveOpen: true);
            if (ReadTag(reader) != "RIFF")
                throw new InvalidDataException("Not a WAV file (no RIFF).");
            reader.ReadUInt32();
            if (ReadTag(reader) != "WAVE")
                throw new InvalidDataException("Not a WAV file (no WAVE).");

            int format = 0, channels = 0, rate = 0, bits = 0;
            long dataStart = -1, dataLength = 0;
            while (stream.Position + 8 <= stream.Length)
            {
                var tag = ReadTag(reader);
                var size = reader.ReadUInt32();
                var remaining = stream.Length - stream.Position;
                // A file that was written while it was being made (a stream) says 0 or 0xFFFFFFFF for the size of the data: the data is then what is left
                var length = (long)size > remaining || (tag == "data" && (size == 0 || size == uint.MaxValue)) ? remaining : size;

                if (tag == "fmt ")
                {
                    format = reader.ReadUInt16();
                    channels = reader.ReadUInt16();
                    rate = reader.ReadInt32();
                    reader.ReadInt32(); // bytes a second
                    reader.ReadUInt16(); // block align
                    bits = reader.ReadUInt16();
                    if (format == 0xFFFE && length >= 26)
                    {
                        reader.ReadUInt16(); // size of the extension
                        reader.ReadUInt16(); // valid bits
                        reader.ReadUInt32(); // channel mask
                        format = reader.ReadUInt16(); // the first two bytes of the sub-format GUID are the real format
                        stream.Seek(length - 26, SeekOrigin.Current);
                    }
                    else
                    {
                        stream.Seek(length - 16, SeekOrigin.Current);
                    }
                }
                else if (tag == "data")
                {
                    dataStart = stream.Position;
                    dataLength = length;
                    break; // what follows the data (a list of notes) is not needed
                }
                else
                {
                    stream.Seek(length, SeekOrigin.Current);
                }

                if ((length & 1) == 1 && stream.Position < stream.Length)
                    stream.Seek(1, SeekOrigin.Current); // chunks begin on an even byte
            }

            if (dataStart < 0 || channels <= 0 || rate <= 0)
                throw new InvalidDataException("The WAV file has no sound or no format.");
            if (!(format == 1 && bits is 8 or 16 or 24 or 32) && !(format == 3 && bits == 32))
                throw new InvalidDataException($"The WAV format {format} with {bits} bits is not supported.");

            return new Header(format, channels, rate, bits, dataStart, dataLength);
        }

        private static Pcm Decode(byte[] data, Header header)
        {
            var bytes = header.Bits / 8;
            var frames = data.Length / (bytes * header.Channels);
            var samples = new float[frames];
            for (var frame = 0; frame < frames; frame++)
            {
                float sum = 0;
                for (var channel = 0; channel < header.Channels; channel++)
                    sum += Sample(data, (frame * header.Channels + channel) * bytes, header.Format, header.Bits);
                samples[frame] = sum / header.Channels;
            }

            return new Pcm(header.Rate, samples);
        }

        private static string ReadTag(BinaryReader reader) => Encoding.ASCII.GetString(reader.ReadBytes(4));

        private static float Sample(byte[] data, int at, int format, int bits) => (format, bits) switch
        {
            (3, 32) => BitConverter.ToSingle(data, at),
            (_, 8) => (data[at] - 128) / 128f,
            (_, 16) => BitConverter.ToInt16(data, at) / 32768f,
            (_, 24) => (((data[at + 2] << 24) | (data[at + 1] << 16) | (data[at] << 8)) >> 8) / 8388608f,
            _ => BitConverter.ToInt32(data, at) / 2147483648f,
        };

        /// <summary>Writes the sound as a 16 bit mono WAV file (a value outside -1 to 1 is cut to it).</summary>
        public static void Write(string path, float[] samples, int sampleRate)
        {
            using var stream = File.Create(path);
            Write(stream, samples, sampleRate);
        }

        public static void Write(Stream stream, float[] samples, int sampleRate)
        {
            using var writer = new BinaryWriter(stream, Encoding.ASCII, leaveOpen: true);
            var dataBytes = samples.Length * 2;
            writer.Write(Encoding.ASCII.GetBytes("RIFF"));
            writer.Write(36 + dataBytes);
            writer.Write(Encoding.ASCII.GetBytes("WAVEfmt "));
            writer.Write(16);
            writer.Write((short)1);
            writer.Write((short)1);
            writer.Write(sampleRate);
            writer.Write(sampleRate * 2);
            writer.Write((short)2);
            writer.Write((short)16);
            writer.Write(Encoding.ASCII.GetBytes("data"));
            writer.Write(dataBytes);
            foreach (var sample in samples)
                writer.Write((short)Math.Round(Math.Clamp(sample, -1f, 1f) * 32767f));
        }

        /// <summary>The sound at another number of samples a second (straight lines between the samples: a voice does not need more).</summary>
        public static float[] Resample(float[] samples, int from, int to)
        {
            if (from == to || samples.Length == 0)
                return samples;

            var length = (int)Math.Round((double)samples.Length * to / from);
            var result = new float[length];
            var step = (double)from / to;
            for (var i = 0; i < length; i++)
            {
                var position = i * step;
                var index = (int)position;
                var fraction = (float)(position - index);
                var a = samples[Math.Min(index, samples.Length - 1)];
                var b = samples[Math.Min(index + 1, samples.Length - 1)];
                result[i] = a + (b - a) * fraction;
            }

            return result;
        }
    }
}
