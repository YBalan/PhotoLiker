using System.ComponentModel;
using System.Media;
using PhotoLiker.VoiceOver;

namespace PhotoLikerUI
{
    /// <summary>
    /// The play button at the start of each line of the script. It plays the new voice of the line when the voice has said it as it is now (the file of its phrase is in the folder of the work), and the
    /// sound of the video where the line is said when it has not (so that the words can be checked against what was said before the voice exists, or after a word was corrected). Pressed again, it stops.
    /// </summary>
    internal sealed partial class VoiceOverDialog
    {
        // The pictures on the button: a triangle, and a square while the line is played (built from their numbers: a letter that is not on the keyboard must not depend on how a file is saved)
        private static readonly string PlayGlyph = ((char)0x25B6).ToString();
        private static readonly string StopGlyph = ((char)0x25A0).ToString();

        private readonly System.Windows.Forms.Timer _soundTimer = new();
        private SoundPlayer? _sound;
        private int _playingRow = -1;

        /// <summary>Stands in for the sound card (a test, which must not make a noise): gets what would have been played.</summary>
        [Browsable(false), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        internal Action<Pcm>? PlayOverride { get; set; }

        /// <summary>The line that is being played; -1 when none is.</summary>
        internal int PlayingRow => _playingRow;

        private void WirePlay()
        {
            ScriptGrid.CellContentClick += (_, e) =>
            {
                if (e.RowIndex >= 0 && e.ColumnIndex >= 0 && ScriptGrid.Columns[e.ColumnIndex].Name == "Play")
                    PlayLine(e.RowIndex);
            };
            _soundTimer.Tick += (_, _) => StopSound(); // the sound is over: the button is a triangle again
        }

        /// <summary>Plays a line (or stops it, when it is the one that is playing).</summary>
        internal void PlayLine(int row)
        {
            if (_script is not { } script || row < 0 || row >= script.Lines.Count)
                return;

            if (_playingRow == row)
            {
                StopSound();
                return;
            }

            StopSound();
            _preview?.Pause(); // the video would be heard over the line

            var line = script.Lines[row];
            Pcm? sound = null;
            var voice = false;
            if (EnsureWork() is { } work)
            {
                var settings = ReadSettings();
                var engine = GetEngine(settings.Engine);
                var engineKey = engine?.CacheKey ?? settings.Engine;
                if (VoiceOverWork.ChooseVoices(script, _voices).TryGetValue(line.Speaker, out var chosen)
                    && work.PhraseOf(script, row, engineKey, chosen, settings.Speed, VoiceOverWork.JoinCharactersOf(engine, settings.JoinLines)) is { } file)
                {
                    sound = Read(() => Mp3Files.Read(file, _env.Ffmpeg)); // a WAV is read, an MP3 is decoded (a fifth of a second)
                    voice = sound is not null;
                }

                sound ??= Read(() => work.OriginalSoundOf(line));
            }

            if (sound is null)
            {
                SetStatus(VoiceOverStrings.StatusPlayNoSound);
                return;
            }

            SetStatus(string.Format(voice ? VoiceOverStrings.StatusPlayingVoiceFormat : VoiceOverStrings.StatusPlayingOriginalFormat, row + 1));
            StartSound(sound, row);
        }

        // A file that is gone, or being written, or not a sound is no sound: the line says so
        private static Pcm? Read(Func<Pcm?> read)
        {
            try
            {
                return read();
            }
            catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException or VoiceOverException)
            {
                return null;
            }
        }

        private void StartSound(Pcm sound, int row)
        {
            _playingRow = row;
            SetPlayGlyph(row, StopGlyph);
            PlaySound(sound);
        }

        // Plays a sound (a line, or the example of a voice) and starts the timer that says when it is over
        private void PlaySound(Pcm sound)
        {
            StopRecordingPlayback(); // two sounds at once are heard as one noise
            if (PlayOverride is { } standIn)
            {
                standIn(sound);
            }
            else
            {
                // The sound is played from memory (not from the file of the phrase, which the next Say would delete under it)
                var stream = new MemoryStream();
                WavFile.Write(stream, sound.Samples, sound.SampleRate);
                stream.Position = 0;
                _sound = new SoundPlayer(stream);
                _sound.Play(); // on a thread of its own
            }

            _soundTimer.Interval = Math.Max(100, (int)Math.Ceiling(sound.Seconds * 1000) + 150);
            _soundTimer.Start();
        }

        /// <summary>Stops the line that is playing (nothing when none is).</summary>
        internal void StopSound()
        {
            _soundTimer.Stop();
            if (_sound is { } sound)
            {
                _sound = null;
                try
                {
                    sound.Stop();
                }
                finally
                {
                    sound.Dispose();
                }
            }

            if (_playingRow >= 0)
            {
                var row = _playingRow;
                _playingRow = -1;
                SetPlayGlyph(row, PlayGlyph);
            }

            if (_sampleButton is { } button)
            {
                _sampleButton = null;
                if (!button.IsDisposed)
                    button.Text = PlayGlyph;
            }
        }

        private void SetPlayGlyph(int row, string glyph)
        {
            if (ScriptGrid.IsDisposed || row < 0 || row >= ScriptGrid.Rows.Count)
                return;

            var was = _fillingGrid;
            _fillingGrid = true;
            ScriptGrid.Rows[row].Cells["Play"].Value = glyph;
            _fillingGrid = was;
        }
    }
}
