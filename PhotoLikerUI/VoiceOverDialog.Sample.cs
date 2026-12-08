using PhotoLiker.Shared;
using PhotoLiker.Video;
using PhotoLiker.VoiceOver;

namespace PhotoLikerUI
{
    /// <summary>
    /// The button beside the voice of each speaker: it makes a short example of that voice (the first words the speaker says, or a greeting) and plays it, so that a voice can be heard before the whole script is said with it.
    /// It is a step like the others (the window is locked while the example is made, Stop ends it), because a voice of a service on the Internet makes a request for it and may be asked to wait; an example that
    /// was made is kept while the window is open, and pressing the button again plays it at once. Pressed while the example plays, the button stops it.
    /// </summary>
    internal sealed partial class VoiceOverDialog
    {
        private readonly Dictionary<string, Pcm> _samples = [];
        private Button? _sampleButton;

        /// <summary>The button of the example of a speaker's voice (null when the speaker has none).</summary>
        internal Button? SampleButtonOf(int speaker) => SpeakersPanel.Controls.OfType<Button>().FirstOrDefault(b => b.Name == $"SpeakerSample{speaker}");

        /// <summary>The speaker whose example is playing; -1 when none is.</summary>
        internal int SamplePlaying => _sampleButton is { } button && int.TryParse(button.Name.AsSpan("SpeakerSample".Length), out var speaker) ? speaker : -1;

        /// <summary>Makes (or takes from those that were made) and plays the example of the voice of a speaker; pressed while it plays, stops it. Returns whether an example is playing now.</summary>
        internal async Task<bool> SampleAsync(int speaker)
        {
            if (IsRunning || IsDisposed || _script is not { } script)
                return false;

            var button = SampleButtonOf(speaker);
            if (button is not null && _sampleButton == button)
            {
                StopSound();
                return false;
            }

            StopSound();
            _preview?.Pause(); // the video would be heard over the example

            Pcm? sound = null;
            var title = string.Empty;
            var done = await RunAsync(async token =>
            {
                var settings = ReadSettings();
                var engine = GetEngine(settings.Engine) ?? throw new StepStop(string.Format(VoiceOverStrings.StatusNoKeyFormat, settings.Engine == "openai" ? "OpenAI" : "Gemini"));
                var code = VoiceCode();
                if (_voices.Count == 0)
                    throw new StepStop(string.Format(VoiceOverStrings.StatusNoVoicesFormat, SpeechLanguages.Describe(code)));

                var chosen = VoiceOverWork.ChooseVoices(script, _voices);
                if (!chosen.TryGetValue(speaker, out var voice))
                    throw new StepStop(string.Format(VoiceOverStrings.StatusNoVoicesFormat, SpeechLanguages.Describe(code)));

                title = voice.Title;
                var text = VoiceSamples.TextFor(script, speaker, code);
                var key = string.Join('|', engine.CacheKey, voice.Key, settings.Speed.ToString(System.Globalization.CultureInfo.InvariantCulture), text);
                if (_samples.TryGetValue(key, out var kept))
                {
                    sound = kept;
                    return;
                }

                if (DownloadsItsVoices(engine.Id) && _env.EnsureVoices is { } ensure && !await ensure([voice]))
                    throw new StepStop(VoiceOverStrings.StatusModelDeclined);

                SetStatus(string.Format(VoiceOverStrings.StatusSamplingFormat, title));
                if (engine is CloudSpeechEngine cloud)
                    cloud.Waiting = BusyProgress();

                var wav = Path.Combine(Path.GetTempPath(), "PhotoLikerSample_" + Guid.NewGuid().ToString("N") + ".wav");
                try
                {
                    await engine.SynthesizeAsync(text, voice, settings.Speed, wav, token);
                    sound = Read(() => Mp3Files.Read(wav, _env.Ffmpeg)) ?? throw new StepStop(VoiceOverStrings.StatusPlayNoSound);
                }
                finally
                {
                    AtomicFile.TryDelete(wav);
                }

                _samples[key] = sound;
            });

            if (!done || sound is null || IsDisposed)
                return false;

            SetStatus(string.Format(VoiceOverStrings.StatusSamplePlayingFormat, title));
            _sampleButton = button;
            if (button is not null)
                button.Text = StopGlyph;
            PlaySound(sound);
            return true;
        }

        /// <summary>
        /// Tells the window, each time a service says "too many requests", how long the program waits before it asks again. It may be told from any thread (a voice, the translation, the correction that
        /// runs on a thread of its own), and says it on the thread of the window, always through the queue of the window (like <see cref="Progress{T}"/>): a report of how far a step is that was sent a moment
        /// before reaches the window first, and does not wipe the message out when it arrives.
        /// </summary>
        private IProgress<TimeSpan> BusyProgress() => new BusyReport(this);

        private sealed class BusyReport(VoiceOverDialog window) : IProgress<TimeSpan>
        {
            public void Report(TimeSpan wait)
            {
                if (window.IsDisposed)
                    return;

                try
                {
                    window.BeginInvoke(() =>
                    {
                        if (!window.IsDisposed)
                            window.SetStatus(string.Format(VoiceOverStrings.StatusServiceBusyFormat, (int)Math.Ceiling(wait.TotalSeconds)));
                    });
                }
                catch (InvalidOperationException)
                {
                    // the window is gone
                }
            }
        }
    }
}
