using System.Runtime.InteropServices;
using System.Text;

namespace PhotoLiker.VoiceOver
{
    /// <summary>What <see cref="VoiceRecording.Begin"/> found at the place of the video where a new piece begins.</summary>
    /// <param name="CoveredSeconds">How much of what was recorded before lies after that place: the new piece goes over it (the earlier pieces stay in their files; a timeline that lays them puts the new one on top).</param>
    public readonly record struct TakeStart(double CoveredSeconds)
    {
        public bool Continued => CoveredSeconds == 0;
    }

    /// <summary>
    /// A voice that is recorded while a video plays (the person tells what is in the picture): every piece between <see cref="Begin"/> and <see cref="EndPart"/> (Record to Pause, or to Stop) is a file of its own in
    /// the parts folder, named by the places of the <b>video</b> it begins and ends at (see <see cref="RecordingFiles"/>), so a piece of voice belongs to a place of the video wherever the video was moved to before it.
    /// A piece is a WAV while it grows and an MP3 once the recording is finished (<see cref="FinishAsync"/>). The places are kept exactly, however small the difference.
    /// No microphone here: the sound is given to <see cref="Add"/> (one channel, 16 bit), so that this is the same for any device and for a test.
    /// </summary>
    public sealed class VoiceRecording : IDisposable
    {
        private const int HeaderBytes = 44;

        /// <summary>
        /// The size of a change of place (seconds) that is worth telling the person about: a piece that begins a tenth of a second before the end of an earlier one is the same place to them, one that goes over
        /// a second of it is not.
        /// </summary>
        public const double NoticeSeconds = 1.0;

        /// <summary>The bit rate of the MP3 that is made: a voice needs little.</summary>
        public const int Kbps = 128;

        private readonly object _gate = new();
        private readonly string _partsFolder;
        private readonly List<RecordedPart> _parts = [];
        private long _samples; // all the sound of all the pieces
        private int _peak;
        private int _recentPeak;
        private bool _finished;
        private string? _problem;

        // The piece that is being recorded: a file that has no name yet (its name is its places, and its end is not known)
        private FileStream? _partFile;
        private string? _partTemporary;
        private long _partFrom; // the sample of the video's time that the open piece begins at
        private long _partSamples;
        private int _partNumber;

        /// <param name="partsFolder">The folder the pieces are kept in, each by the places of the video (see <see cref="RecordingFiles"/>); made when the first piece begins.</param>
        /// <param name="sampleRate">How many samples a second the sound that is added has.</param>
        public VoiceRecording(string partsFolder, int sampleRate)
        {
            if (sampleRate is < 8000 or > 384000)
                throw new ArgumentOutOfRangeException(nameof(sampleRate));

            SampleRate = sampleRate;
            _partsFolder = partsFolder;
        }

        public int SampleRate { get; }

        /// <summary>How much sound was recorded in all the pieces, in seconds.</summary>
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

        /// <summary>What went wrong with the files (the disk is full, the folder cannot be written), told once; null while all is well. A piece that could not be written is lost, the recording goes on.</summary>
        public string? Problem
        {
            get
            {
                lock (_gate)
                    return _problem;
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

        /// <summary>The parts that are done, in the order they were recorded (the one that is being recorded is not one of them yet). After <see cref="FinishAsync"/> they are the MP3 files.</summary>
        public IReadOnlyList<RecordedPart> Parts
        {
            get
            {
                lock (_gate)
                    return [.. _parts];
            }
        }

        /// <summary>
        /// A piece begins, with the video at <paramref name="videoSeconds"/>: the sound that is added next is laid there. A piece that is still open is ended first (the device stopped without a Pause). Tells how
        /// much of what was recorded before the new piece goes over.
        /// </summary>
        public TakeStart Begin(double videoSeconds)
        {
            lock (_gate)
            {
                ObjectDisposedException.ThrowIf(_finished, this);
                EndPartLocked();
                var place = (long)Math.Round(Math.Max(0, videoSeconds) * SampleRate);
                var at = (double)place / SampleRate;
                var covered = _parts.Sum(p => Math.Max(0, p.End - Math.Max(p.Start, at)));

                BeginPartLocked(place);
                return new TakeStart(covered);
            }
        }

        /// <summary>
        /// Ends the piece that is being recorded (the person paused, or the device stopped): it becomes a file named by the places of the video it begins and ends at, as a WAV (<see cref="FinishAsync"/> makes the
        /// MP3s). A piece shorter than <see cref="RecordingFiles.MinSeconds"/> is not kept. Nothing when no piece is open. Returns the piece, or null.
        /// </summary>
        public RecordedPart? EndPart()
        {
            lock (_gate)
            {
                var before = _parts.Count;
                EndPartLocked();
                return _parts.Count > before ? _parts[^1] : null;
            }
        }

        private void BeginPartLocked(long place)
        {
            try
            {
                Directory.CreateDirectory(_partsFolder);
                _partTemporary = Path.Combine(_partsFolder, $"recording-{++_partNumber}.part.wav");
                _partFile = new FileStream(_partTemporary, FileMode.Create, FileAccess.Write, FileShare.Read, 1 << 16);
                _partFile.Write(new byte[HeaderBytes]); // the header is written when the piece is over and its length is known
                _partFrom = place;
                _partSamples = 0;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                DropPartLocked(ex);
            }
        }

        // The piece that is open cannot be written any more: it is let go of and its file deleted
        private void DropPartLocked(Exception ex)
        {
            _problem ??= ex.Message;
            var file = _partFile;
            var temporary = _partTemporary;
            _partFile = null;
            _partTemporary = null;
            _samples -= _partSamples; // what was lost is not counted as recorded
            _partSamples = 0;
            file?.Dispose();
            if (temporary is not null)
                TryDelete(temporary);
        }

        private void EndPartLocked()
        {
            if (_partFile is not { } file || _partTemporary is not { } temporary)
                return;

            var samples = _partSamples;
            var from = _partFrom;
            _partFile = null;
            _partTemporary = null;
            _partSamples = 0;
            try
            {
                var keep = (double)samples / SampleRate >= RecordingFiles.MinSeconds;
                if (keep)
                {
                    file.Seek(0, SeekOrigin.Begin);
                    file.Write(HeaderOf(samples));
                }

                file.Dispose();
                if (!keep)
                {
                    _samples -= samples; // a click of the button is not a recording
                    TryDelete(temporary);
                    return;
                }

                var start = (double)from / SampleRate;
                var end = (double)(from + samples) / SampleRate;
                var path = RecordingFiles.UniquePath(_partsFolder, start, end) + ".wav";
                File.Move(temporary, path);
                _parts.Add(new RecordedPart(path, start, end));
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                _problem ??= ex.Message;
                _samples -= samples;
                file.Dispose();
                TryDelete(temporary);
            }
        }

        /// <summary>Adds sound (one channel, 16 bit) at the end of the piece that is open. May be called from the thread of the device. Sound that comes while no piece is open is not wanted.</summary>
        public void Add(ReadOnlySpan<short> samples)
        {
            if (samples.IsEmpty)
                return;

            var peak = 0;
            foreach (var sample in samples)
                peak = Math.Max(peak, Math.Abs((int)sample));

            lock (_gate)
            {
                if (_finished || _partFile is not { } part)
                    return; // a device that is slow to stop: what comes after the end is not wanted

                try
                {
                    part.Write(MemoryMarshal.AsBytes(samples));
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    DropPartLocked(ex);
                    return;
                }

                _partSamples += samples.Length;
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
                if (_finished)
                    return;

                try
                {
                    _partFile?.Flush();
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    DropPartLocked(ex);
                }
            }
        }

        /// <summary>
        /// Ends the recording: the piece that is open is ended, and every piece is made an MP3 of its own (<see cref="Kbps"/>, one channel; a piece that ffmpeg cannot make an MP3 of stays the WAV it is, so that
        /// the sound is not lost). Returns the pieces, as the files they are now, in the order they were recorded.
        /// </summary>
        /// <exception cref="VoiceOverException">Nothing was recorded (<see cref="VoiceOverFailure.SoundFailed"/>).</exception>
        public async Task<IReadOnlyList<RecordedPart>> FinishAsync(string? ffmpeg, CancellationToken cancellationToken)
        {
            lock (_gate)
            {
                if (!_finished)
                {
                    _finished = true;
                    EndPartLocked();
                }
            }

            if (Parts.Count == 0)
                throw new VoiceOverException("Nothing was recorded.", VoiceOverFailure.SoundFailed);

            return await KeepPartsAsMp3Async(ffmpeg, cancellationToken).ConfigureAwait(false);
        }

        // Every piece is a WAV until now (they are written as the sound comes); an MP3 is a fourth of that, and what FilmCraft reads as well
        private async Task<IReadOnlyList<RecordedPart>> KeepPartsAsMp3Async(string? ffmpeg, CancellationToken cancellationToken)
        {
            var parts = Parts;
            var kept = new RecordedPart[parts.Count];
            using var gate = new SemaphoreSlim(3);
            await Task.WhenAll(parts.Select(async (part, index) =>
            {
                await gate.WaitAsync(cancellationToken).ConfigureAwait(false);
                try
                {
                    var mp3 = Path.ChangeExtension(part.Path, Mp3Files.Extension);
                    kept[index] = part;
                    try
                    {
                        await Mp3Files.EncodeAsync(part.Path, mp3, ffmpeg, cancellationToken, Kbps).ConfigureAwait(false);
                        TryDelete(part.Path);
                        kept[index] = part with { Path = mp3 };
                    }
                    catch (VoiceOverException)
                    {
                        // it stays the WAV it is: nothing is lost, and a WAV is read as well
                    }
                }
                finally
                {
                    gate.Release();
                }
            })).ConfigureAwait(false);

            lock (_gate)
            {
                _parts.Clear();
                _parts.AddRange(kept);
            }

            return kept;
        }

        /// <summary>Lets go of the files, as when the window is closed in the middle of a recording. The pieces that were recorded stay: they are files of the work.</summary>
        public void Dispose()
        {
            lock (_gate)
            {
                if (!_finished)
                {
                    _finished = true;
                    EndPartLocked();
                }
            }
        }

        // The 44 bytes at the start of a WAV of this many samples (one channel, 16 bit)
        private byte[] HeaderOf(long samples)
        {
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
            return ((MemoryStream)writer.BaseStream).ToArray();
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
