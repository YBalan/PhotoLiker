using System.Runtime.InteropServices;
using System.Text;

namespace PhotoLiker.VoiceOver
{
    /// <summary>What <see cref="VoiceRecording.Begin"/> did to put the new part of the recording at the place of the video.</summary>
    /// <param name="PaddedSeconds">Silence that was added, because the part begins later than the recording has gone.</param>
    /// <param name="ReplacedSeconds">What was recorded after the place and is thrown away, because the part begins earlier than the recording has gone (it is recorded again from there).</param>
    public readonly record struct TakeStart(double PaddedSeconds, double ReplacedSeconds)
    {
        public bool Continued => PaddedSeconds == 0 && ReplacedSeconds == 0;
    }

    /// <summary>
    /// A voice that is recorded while a video plays (the person tells what is in the picture): one sound for the whole video, kept as a WAV file while it grows and made an MP3 when it is done. The sound is
    /// laid on the <b>time of the video</b>, not on the clock: each part is begun with the place of the video where it starts (<see cref="Begin"/>), so a recording that was paused and went on after the video
    /// was moved still has every word under the picture it was said for. A place later than the recording has reached is filled with silence; a place earlier than its end records over it from there on (a
    /// bad sentence is recorded again by going back to it). The place is kept exactly, however small the difference: a part that was laid a tenth of a second late or early (the video needs a moment to stop and to
    /// start) would be a tenth of a second off for the rest of the recording, and ten pauses make it a second.
    /// No microphone here: the sound is given to <see cref="Add"/> (one channel, 16 bit), so that this is the same for any device and for a test.
    /// </summary>
    public sealed class VoiceRecording : IDisposable
    {
        private const int HeaderBytes = 44;

        /// <summary>
        /// The size of a change of place (seconds) that is worth telling the person about: a video that is a tenth of a second from where the sound stopped is the same place to them, a gap or a recording over
        /// of a second is not.
        /// </summary>
        public const double NoticeSeconds = 1.0;

        /// <summary>The bit rate of the MP3 that is made: a voice needs little, and this is the sound that the finished video may carry.</summary>
        public const int Kbps = 128;

        private readonly object _gate = new();
        private readonly FileStream _file;
        private long _samples;
        private int _peak;
        private int _recentPeak;
        private bool _finished;

        /// <param name="wavPath">The file the sound is kept in while the recording grows (made now; deleted when the MP3 is made).</param>
        /// <param name="sampleRate">How many samples a second the sound that is added has.</param>
        public VoiceRecording(string wavPath, int sampleRate)
        {
            if (sampleRate is < 8000 or > 384000)
                throw new ArgumentOutOfRangeException(nameof(sampleRate));

            SampleRate = sampleRate;
            WavPath = wavPath;
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(wavPath))!);
            _file = new FileStream(wavPath, FileMode.Create, FileAccess.ReadWrite, FileShare.Read, 1 << 16);
            WriteHeader(0);
        }

        public int SampleRate { get; }

        /// <summary>The file the sound is kept in until it is made an MP3.</summary>
        public string WavPath { get; }

        /// <summary>How long the recording is (the place of the video that its end is on), in seconds.</summary>
        public double Seconds
        {
            get
            {
                lock (_gate)
                    return (double)_samples / SampleRate;
            }
        }

        /// <summary>The loudest sample of everything that was recorded, from 0 (silence) to 1.</summary>
        public double Peak
        {
            get
            {
                lock (_gate)
                    return _peak / 32768.0;
            }
        }

        /// <summary>The loudest sample since this was last asked (for a level meter), from 0 to 1.</summary>
        public double TakeLevel()
        {
            lock (_gate)
            {
                var level = _recentPeak / 32768.0;
                _recentPeak = 0;
                return level;
            }
        }

        /// <summary>
        /// A part of the recording begins, with the video at <paramref name="videoSeconds"/>: the sound that is added next is laid there. See the class for what happens to a place that is not the end of the recording.
        /// </summary>
        public TakeStart Begin(double videoSeconds)
        {
            lock (_gate)
            {
                ObjectDisposedException.ThrowIf(_finished, this);
                var place = (long)Math.Round(Math.Max(0, videoSeconds) * SampleRate);

                if (place > _samples)
                {
                    var padded = place - _samples;
                    WriteSilence(padded);
                    return new TakeStart((double)padded / SampleRate, 0);
                }

                if (place < _samples)
                {
                    var replaced = _samples - place;
                    _file.SetLength(HeaderBytes + place * 2);
                    _file.Seek(0, SeekOrigin.End);
                    _samples = place;
                    return new TakeStart(0, (double)replaced / SampleRate);
                }

                return default;
            }
        }

        /// <summary>Adds sound (one channel, 16 bit) at the end of the recording. May be called from the thread of the device.</summary>
        public void Add(ReadOnlySpan<short> samples)
        {
            if (samples.IsEmpty)
                return;

            var peak = 0;
            foreach (var sample in samples)
                peak = Math.Max(peak, Math.Abs((int)sample));

            lock (_gate)
            {
                if (_finished)
                    return; // a device that is slow to stop: what comes after the end is not wanted

                _file.Write(MemoryMarshal.AsBytes(samples));
                _samples += samples.Length;
                _peak = Math.Max(_peak, peak);
                _recentPeak = Math.Max(_recentPeak, peak);
            }
        }

        /// <summary>Writes what is held in memory to the file (done when the recording is paused, so that a sound that was recorded is on the disk while the person thinks what to say next).</summary>
        public void Flush()
        {
            lock (_gate)
            {
                if (!_finished)
                    _file.Flush();
            }
        }

        /// <summary>
        /// Ends the recording: the sound becomes <paramref name="mp3"/> (made by ffmpeg, <see cref="Kbps"/>, one channel) and the WAV is deleted. When the MP3 cannot be made the WAV stays, so that the sound is not lost.
        /// </summary>
        /// <exception cref="VoiceOverException">Nothing was recorded, or ffmpeg could not make the MP3 (<see cref="VoiceOverFailure.SoundFailed"/>).</exception>
        public async Task FinishAsync(string mp3, string? ffmpeg, CancellationToken cancellationToken)
        {
            lock (_gate)
            {
                if (!_finished)
                {
                    _finished = true;
                    if (_samples > 0)
                        WriteHeader(_samples);
                    _file.Dispose();
                }
            }

            if (_samples == 0)
            {
                TryDelete(WavPath);
                throw new VoiceOverException("Nothing was recorded.", VoiceOverFailure.SoundFailed);
            }

            await Mp3Files.EncodeAsync(WavPath, mp3, ffmpeg, cancellationToken, Kbps).ConfigureAwait(false);
            TryDelete(WavPath);
        }

        /// <summary>Lets go of the file and throws the recording away (the WAV is deleted), as when the window is closed in the middle of it.</summary>
        public void Dispose()
        {
            lock (_gate)
            {
                if (!_finished)
                {
                    _finished = true;
                    _file.Dispose();
                    TryDelete(WavPath);
                }
            }
        }

        private void WriteSilence(long samples)
        {
            _file.Seek(0, SeekOrigin.End);
            var zeros = new byte[1 << 16];
            for (var left = samples * 2; left > 0;)
            {
                var part = (int)Math.Min(left, zeros.Length);
                _file.Write(zeros, 0, part);
                left -= part;
            }

            _samples += samples;
        }

        private void WriteHeader(long samples)
        {
            var position = _file.Position;
            var data = (uint)Math.Min(samples * 2, uint.MaxValue - 36);
            using var writer = new BinaryWriter(new MemoryStream(HeaderBytes), Encoding.ASCII);
            writer.Write("RIFF"u8);
            writer.Write(36 + data);
            writer.Write("WAVEfmt "u8);
            writer.Write(16u);
            writer.Write((ushort)1); // PCM
            writer.Write((ushort)1); // one channel
            writer.Write((uint)SampleRate);
            writer.Write((uint)SampleRate * 2); // bytes a second
            writer.Write((ushort)2); // bytes a sample
            writer.Write((ushort)16);
            writer.Write("data"u8);
            writer.Write(data);
            writer.Flush();

            _file.Seek(0, SeekOrigin.Begin);
            _file.Write(((MemoryStream)writer.BaseStream).ToArray());
            _file.Seek(Math.Max(position, HeaderBytes), SeekOrigin.Begin);
        }

        private static void TryDelete(string path)
        {
            try
            {
                File.Delete(path);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // left in its folder
            }
        }
    }
}
