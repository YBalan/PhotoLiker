using NAudio.CoreAudioApi;
using NAudio.Wave;

namespace PhotoLiker.VoiceOver
{
    /// <summary>A device that can record a voice.</summary>
    /// <param name="Id">What Windows calls the device (kept in the settings: the name may be the same for two).</param>
    /// <param name="Name">The name the person knows it by ("Microphone (Realtek High Definition Audio)").</param>
    /// <param name="IsDefault">Windows uses it when none is picked.</param>
    public sealed record MicrophoneInfo(string Id, string Name, bool IsDefault);

    /// <summary>A device that is open for recording: sound comes from it, as one channel of 16 bit samples, while it is started.</summary>
    public interface IMicrophone : IDisposable
    {
        /// <summary>How many samples a second the sound has (the device's own rate).</summary>
        int SampleRate { get; }

        /// <summary>Sound has come (the array and how many samples of it are new; the array is used again, so it is to be copied or used at once). Raised on a thread of the device.</summary>
        event Action<short[], int>? Samples;

        /// <summary>The device stopped without being told to (it was unplugged, or Windows took it away); the reason. Raised on a thread of the device.</summary>
        event Action<Exception>? Failed;

        /// <summary>Starts the sound coming.</summary>
        void Start();

        /// <summary>Stops it; when this returns no more sound is given.</summary>
        void Stop();
    }

    /// <summary>The microphones of this computer.</summary>
    public static class Microphones
    {
        /// <summary>The devices that can record now, the one Windows uses first. Empty when there are none, or when Windows cannot tell (its sound service is off).</summary>
        public static IReadOnlyList<MicrophoneInfo> List()
        {
            try
            {
                using var enumerator = new MMDeviceEnumerator();
                string? defaultId = null;
                try
                {
                    using var device = enumerator.GetDefaultAudioEndpoint(DataFlow.Capture, Role.Console);
                    defaultId = device.ID;
                }
                catch (Exception ex) when (ex is not OutOfMemoryException)
                {
                    // no default device: there is none that records
                }

                var list = new List<MicrophoneInfo>();
                foreach (var device in enumerator.EnumerateAudioEndPoints(DataFlow.Capture, DeviceState.Active))
                {
                    using (device)
                        list.Add(new MicrophoneInfo(device.ID, device.FriendlyName, device.ID == defaultId));
                }

                return [.. list.OrderByDescending(m => m.IsDefault).ThenBy(m => m.Name, StringComparer.CurrentCultureIgnoreCase)];
            }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                // Windows cannot tell (no sound service, as on a build server, or a driver that fails): there are none that can be used
                return [];
            }
        }

        /// <summary>Opens a device (null: the one Windows uses) for recording. Nothing comes until it is started.</summary>
        /// <exception cref="VoiceOverException">The device is not there or cannot be opened (<see cref="VoiceOverFailure.SoundFailed"/>).</exception>
        public static IMicrophone Open(string? deviceId) => new WasapiMicrophone(deviceId);
    }

    /// <summary>
    /// A microphone through WASAPI in its shared mode: the sound comes in the format the device is set to in Windows (usually 48000 or 44100 a second, 32 bit floating point, one or two channels), and is made one
    /// channel of 16 bit here. The names of the devices are the full ones that the Windows sound settings show.
    /// </summary>
    internal sealed class WasapiMicrophone : IMicrophone
    {
        private readonly MMDevice _device;
        private readonly WasapiCapture _capture;
        private readonly object _gate = new();
        private readonly int _channels;
        private readonly int _bytesPerSample;
        private readonly bool _float;
        private short[] _mono = new short[4096];
        private bool _running;
        private bool _disposed;

        public WasapiMicrophone(string? deviceId)
        {
            try
            {
                using var enumerator = new MMDeviceEnumerator();
                _device = string.IsNullOrEmpty(deviceId) ? enumerator.GetDefaultAudioEndpoint(DataFlow.Capture, Role.Console) : enumerator.GetDevice(deviceId);
                _capture = new WasapiCapture(_device);
                var format = _capture.WaveFormat;
                _channels = Math.Max(1, format.Channels);
                _bytesPerSample = format.BitsPerSample / 8;
                _float = format.Encoding == WaveFormatEncoding.IeeeFloat
                    || (format is WaveFormatExtensible extensible && extensible.SubFormat == new Guid("00000003-0000-0010-8000-00aa00389b71"));
                SampleRate = format.SampleRate;
                if (!_float && _bytesPerSample is not (1 or 2 or 3 or 4))
                    throw new VoiceOverException($"The microphone gives sound in a form that is not read here ({format}).", VoiceOverFailure.SoundFailed);

                _capture.DataAvailable += OnData;
                _capture.RecordingStopped += (_, e) =>
                {
                    bool expected;
                    lock (_gate)
                    {
                        expected = !_running;
                        _running = false;
                    }

                    if (!expected && e.Exception is not null)
                        Failed?.Invoke(e.Exception);
                };
            }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                _capture?.Dispose();
                _device?.Dispose();
                if (ex is VoiceOverException)
                    throw;

                throw new VoiceOverException("The microphone cannot be opened: " + ex.Message, VoiceOverFailure.SoundFailed);
            }
        }

        public int SampleRate { get; }

        public event Action<short[], int>? Samples;

        public event Action<Exception>? Failed;

        public void Start()
        {
            lock (_gate)
            {
                if (_running || _disposed)
                    return;
                _running = true;
            }

            try
            {
                _capture.StartRecording();
            }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                lock (_gate)
                    _running = false;
                throw new VoiceOverException("The microphone cannot be started: " + ex.Message, VoiceOverFailure.SoundFailed);
            }
        }

        public void Stop()
        {
            // The lock is also taken for each piece of sound: when this has set the flag, a piece that was on its way has been given and no other will be
            lock (_gate)
            {
                if (!_running)
                    return;
                _running = false;
            }

            try
            {
                _capture.StopRecording();
            }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                // the device is gone: it has stopped
            }
        }

        private void OnData(object? sender, WaveInEventArgs e)
        {
            var frameBytes = _channels * _bytesPerSample;
            var frames = e.BytesRecorded / frameBytes;
            if (frames == 0)
                return;

            lock (_gate)
            {
                if (!_running)
                    return;

                if (_mono.Length < frames)
                    _mono = new short[frames];

                var buffer = e.Buffer;
                for (var frame = 0; frame < frames; frame++)
                {
                    var sum = 0.0;
                    for (var channel = 0; channel < _channels; channel++)
                        sum += Read(buffer, frame * frameBytes + channel * _bytesPerSample);
                    _mono[frame] = (short)Math.Clamp(Math.Round(sum / _channels * 32767.0), short.MinValue, short.MaxValue);
                }

                Samples?.Invoke(_mono, frames);
            }
        }

        /// <summary>One sample as a number between -1 and 1.</summary>
        private double Read(byte[] buffer, int at)
        {
            if (_float)
                return Math.Clamp(BitConverter.ToSingle(buffer, at), -1f, 1f);

            return _bytesPerSample switch
            {
                1 => (buffer[at] - 128) / 128.0,
                2 => BitConverter.ToInt16(buffer, at) / 32768.0,
                3 => ((buffer[at] << 8 | buffer[at + 1] << 16 | buffer[at + 2] << 24) >> 8) / 8388608.0,
                _ => BitConverter.ToInt32(buffer, at) / 2147483648.0,
            };
        }

        public void Dispose()
        {
            lock (_gate)
            {
                if (_disposed)
                    return;
                _disposed = true;
                _running = false;
            }

            try
            {
                _capture.Dispose();
            }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                // the device is gone
            }

            _device.Dispose();
        }
    }
}
