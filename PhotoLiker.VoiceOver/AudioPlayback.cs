using NAudio.CoreAudioApi;
using NAudio.Wave;

namespace PhotoLiker.VoiceOver
{
    /// <summary>A sound file that is open for listening to: it plays through the speakers of the computer (or the headphones that Windows uses) from its beginning, until it is over or it is stopped.</summary>
    public interface IAudioPlayback : IDisposable
    {
        /// <summary>How long the sound is.</summary>
        TimeSpan Length { get; }

        /// <summary>How far the playing has gone.</summary>
        TimeSpan Position { get; }

        /// <summary>
        /// The sound is over (the exception is null), or the device stopped it (unplugged, taken away by Windows: the reason). Not raised after <see cref="Stop"/> or <see cref="IDisposable.Dispose"/>: the one who
        /// stopped it knows. Raised on a thread of the device.
        /// </summary>
        event Action<Exception?>? Finished;

        /// <summary>The loudest sample that was played since this was last asked (for a level meter), from 0 (silence) to 1.</summary>
        double TakeLevel();

        /// <summary>Starts playing from the beginning.</summary>
        void Play();

        /// <summary>Stops it; nothing is heard after this returns, and <see cref="Finished"/> is not raised.</summary>
        void Stop();
    }

    /// <summary>Listening to a sound file (the voice that was recorded, for one).</summary>
    public static class AudioPlayer
    {
        /// <summary>Opens a sound file (an MP3, a WAV and the other kinds that Windows reads) for playing; nothing is heard until <see cref="IAudioPlayback.Play"/>.</summary>
        /// <exception cref="VoiceOverException">The file is not there or is not a sound, or there is no way to play it on this computer (<see cref="VoiceOverFailure.SoundFailed"/>).</exception>
        public static IAudioPlayback Open(string path) => new WasapiPlayback(path);
    }

    /// <summary>
    /// A file played through WASAPI in its shared mode, decoded by the Media Foundation of Windows (so an MP3 needs nothing of ours); the sound is made to fit the format the sound device is set to by Windows itself.
    /// A computer with no sound device, or with no Media Foundation (a Windows Server that does not have the feature), has no way to play: that is a <see cref="VoiceOverException"/>, not a crash.
    /// </summary>
    internal sealed class WasapiPlayback : IAudioPlayback
    {
        private readonly MediaFoundationReader _reader;
        private readonly PeakProvider _peaks;
        private readonly WasapiOut _output;
        private volatile bool _quiet;
        private int _finished;

        public WasapiPlayback(string path)
        {
            try
            {
                _reader = new MediaFoundationReader(path);
                _peaks = new PeakProvider(_reader.ToSampleProvider());
                _output = new WasapiOut(AudioClientShareMode.Shared, 100);
                _output.Init(_peaks.ToWaveProvider());
                _output.PlaybackStopped += (_, e) =>
                {
                    if (!_quiet && Interlocked.Exchange(ref _finished, 1) == 0)
                        Finished?.Invoke(e.Exception);
                };
            }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                // Whatever is wrong (a file that is gone, a device that is not there, a Windows without the pieces): the person is told, nothing is thrown at the window
                _output?.Dispose();
                _reader?.Dispose();
                throw new VoiceOverException("The sound cannot be played: " + ex.Message, VoiceOverFailure.SoundFailed);
            }
        }

        public TimeSpan Length => _reader.TotalTime;

        public TimeSpan Position => _reader.CurrentTime;

        public event Action<Exception?>? Finished;

        public double TakeLevel() => _peaks.Take();

        public void Play()
        {
            try
            {
                _output.Play();
            }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                throw new VoiceOverException("The sound cannot be played: " + ex.Message, VoiceOverFailure.SoundFailed);
            }
        }

        public void Stop()
        {
            _quiet = true;
            try
            {
                _output.Stop();
            }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                // the device is gone: it has stopped
            }
        }

        /// <summary>Hands the sound on as it is and keeps the loudest sample of it, for the meter (the sound is read a little before it is heard: by the size of the buffer of the device).</summary>
        private sealed class PeakProvider(ISampleProvider source) : ISampleProvider
        {
            private readonly object _gate = new();
            private float _peak;

            public WaveFormat WaveFormat => source.WaveFormat;

            public int Read(float[] buffer, int offset, int count)
            {
                var read = source.Read(buffer, offset, count);
                var peak = 0f;
                for (var i = 0; i < read; i++)
                    peak = Math.Max(peak, Math.Abs(buffer[offset + i]));

                lock (_gate)
                    _peak = Math.Max(_peak, peak);
                return read;
            }

            public double Take()
            {
                lock (_gate)
                {
                    var peak = _peak;
                    _peak = 0;
                    return Math.Min(1.0, peak);
                }
            }
        }

        public void Dispose()
        {
            _quiet = true;
            try
            {
                _output.Dispose();
            }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                // the device is gone
            }

            _reader.Dispose();
        }
    }
}
