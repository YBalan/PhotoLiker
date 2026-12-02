using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using PhotoLiker.Shared;

namespace PhotoLiker.VoiceOver
{
    /// <summary>
    /// The work on one video: a folder (next to the video, or where the person says) in which every step leaves its file, so that a step that was done is not done again and the person can see and use what each made:
    /// <c>audio.wav</c> (the sound), <c>transcript.json</c> (the words and their times), <c>speakers.json</c> (who speaks when), <c>script.json</c> (the lines, speakers, corrections, translation), <c>phrases\</c> (what the voice said, a file for
    /// each line), <c>voice.wav</c> (the voice track), <c>subtitles.srt</c> and the video. This class knows those files and the order of the steps; the services that do the hearing, the voice and the video are given to it.
    /// </summary>
    public sealed class VoiceOverWork(string folder, string video, string? ffmpeg = null)
    {
        public string Folder { get; } = folder;

        public string Video { get; } = video;

        /// <summary>The file that remembers the alternative audio of the video (its path), in the work folder.</summary>
        public string AlternativeAudioFile => Path.Combine(Folder, "alternative-audio.txt");

        /// <summary>
        /// A sound that was recorded separately (a voice recorder, a microphone) and is used instead of the sound of the video: the words are heard in it, and the finished video has it in place of the sound of
        /// the video when that is kept or lowered. It is expected to begin together with the video. Kept in the work folder, so that it is still there the next time; null for the sound of the video.
        /// </summary>
        public string? AlternativeAudio { get; private set; } = ReadAlternativeAudio(Path.Combine(folder, "alternative-audio.txt"));

        /// <summary>Says which sound to use instead of the sound of the video (null: the sound of the video again).</summary>
        public void SetAlternativeAudio(string? path)
        {
            path = string.IsNullOrWhiteSpace(path) ? null : path.Trim();
            if (path is null)
            {
                AtomicFile.TryDelete(AlternativeAudioFile);
            }
            else
            {
                AtomicFile.Write(AlternativeAudioFile, path, createFolder: true);
            }

            AlternativeAudio = path;
        }

        private static string? ReadAlternativeAudio(string file)
        {
            try
            {
                return File.Exists(file) && File.ReadAllText(file).Trim() is { Length: > 0 } path ? path : null;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                return null;
            }
        }

        /// <summary>Where the sound is taken from: the alternative audio when there is one, else the video.</summary>
        public string SoundSource => AlternativeAudio ?? Video;

        public string AudioPath => Path.Combine(Folder, "audio.wav");

        public string TranscriptPath => Path.Combine(Folder, "transcript.json");

        public string SpeakersPath => Path.Combine(Folder, "speakers.json");

        public string ScriptPath => Path.Combine(Folder, "script.json");

        public string PhrasesFolder => Path.Combine(Folder, "phrases");

        public string VoicePath
        {
            get
            {
                // Normally voice.wav. When another program had it open the last time the track was made, the track has a name of its own (voice (2).wav, ...) and the newest of them is the track
                if (Directory.Exists(Folder))
                {
                    var newest = Directory.EnumerateFiles(Folder, "voice*.wav").Where(f => VoiceFile.IsMatch(Path.GetFileName(f))).OrderByDescending(File.GetLastWriteTimeUtc).FirstOrDefault();
                    if (newest is not null)
                        return newest;
                }

                return CanonicalVoicePath;
            }
        }

        /// <summary>The usual name of the voice track.</summary>
        public string CanonicalVoicePath => Path.Combine(Folder, "voice.wav");

        private static readonly System.Text.RegularExpressions.Regex VoiceFile = new(@"^voice( \(\d+\))?\.wav$", System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant);

        public string SubtitlesPath => Path.Combine(Folder, "subtitles.srt");

        public string OutputPath => Path.Combine(Folder, Path.GetFileNameWithoutExtension(Video) + " (voice).mp4");

        /// <summary>The folder the work of a video is kept in when the person does not say: next to the video, named after it.</summary>
        public static string DefaultFolder(string video) =>
            Path.Combine(Path.GetDirectoryName(Path.GetFullPath(video))!, Path.GetFileNameWithoutExtension(video) + " voice-over");

        // ── The hearing ─────────────────────────────────────────────────────

        /// <summary>Step 1: the sound of the video (or the alternative audio, when there is one) as 16 kHz mono.</summary>
        public Task ExtractSoundAsync(bool normalize, CancellationToken cancellationToken)
        {
            if (AlternativeAudio is { } alternative && !File.Exists(alternative))
                throw new VoiceOverException($"The alternative audio {alternative} is not there. Pick it again, or clear it to use the sound of the video.", VoiceOverFailure.SoundFailed);

            Directory.CreateDirectory(Folder);
            return new SoundExtractor(ffmpeg).ExtractAsync(SoundSource, AudioPath, normalize, cancellationToken);
        }

        /// <summary>Step 2: the words, with their times; written to <c>transcript.json</c>.</summary>
        public async Task<Transcript> TranscribeAsync(IWordRecognizer recognizer, string language, IReadOnlyList<GlossaryEntry> glossary, int threads, IProgress<double>? progress, CancellationToken cancellationToken)
        {
            RequireFile(AudioPath);
            Transcript transcript;
            try
            {
                transcript = await recognizer.TranscribeAsync(AudioPath, language, Glossary.Prompt(glossary), threads, progress, cancellationToken).ConfigureAwait(false);
            }
            catch (Exception ex) when (ex is not (OperationCanceledException or VoiceOverException))
            {
                throw new VoiceOverException("The speech could not be recognized: " + ex.Message, VoiceOverFailure.AnalysisFailed, ex);
            }

            // The words follow each other with no gap in the model's times; make them true to the sound before anything is timed by them
            WordTimes.Tighten(transcript, WavFile.Read(AudioPath));
            transcript.Save(TranscriptPath);
            return transcript;
        }

        /// <summary>Step 3: who speaks when; written to <c>speakers.json</c>.</summary>
        public async Task<IReadOnlyList<SpeakerTurn>> FindSpeakersAsync(IDiarizer diarizer, DiarizerOptions options, IProgress<double>? progress, CancellationToken cancellationToken)
        {
            RequireFile(AudioPath);
            IReadOnlyList<SpeakerTurn> turns;
            try
            {
                turns = await diarizer.DiarizeAsync(AudioPath, options, progress, cancellationToken).ConfigureAwait(false);
            }
            catch (Exception ex) when (ex is not (OperationCanceledException or VoiceOverException))
            {
                throw new VoiceOverException("The speakers could not be told apart: " + ex.Message, VoiceOverFailure.AnalysisFailed, ex);
            }

            SaveTurns(turns);
            return turns;
        }

        private void SaveTurns(IReadOnlyList<SpeakerTurn> turns)
        {
            var file = new
            {
                speakers = turns.Count == 0 ? 0 : turns.Max(t => t.Speaker) + 1,
                turns = turns.Select(t => new { start = Math.Round(t.Start, 3), end = Math.Round(t.End, 3), speaker = t.Speaker }),
            };
            AtomicFile.Write(SpeakersPath, JsonSerializer.Serialize(file, new JsonSerializerOptions { WriteIndented = true }), createFolder: true);
        }

        /// <summary>The turns of <c>speakers.json</c>; empty when there is no file.</summary>
        public IReadOnlyList<SpeakerTurn> LoadTurns()
        {
            try
            {
                if (!File.Exists(SpeakersPath))
                    return [];

                using var document = JsonDocument.Parse(File.ReadAllText(SpeakersPath));
                return [.. document.RootElement.GetProperty("turns").EnumerateArray().Select(t => new SpeakerTurn(t.GetProperty("start").GetDouble(), t.GetProperty("end").GetDouble(), t.GetProperty("speaker").GetInt32()))];
            }
            catch (Exception ex) when (ex is JsonException or KeyNotFoundException or InvalidOperationException or IOException)
            {
                return [];
            }
        }

        /// <summary>Step 4: the words and the turns put into lines; written to <c>script.json</c> (the voices the person chose before are kept).</summary>
        public Script BuildScript(Transcript transcript, IReadOnlyList<SpeakerTurn> turns)
        {
            var script = ScriptBuilder.Fuse(transcript, turns);
            // A line begins where its voice does, even when the model put its first words in the quiet before it
            if (File.Exists(AudioPath))
                WordTimes.TightenLines(script, WavFile.Read(AudioPath));
            if (Script.Load(ScriptPath) is { } before)
            {
                // The names and voices the person gave stay, whatever the lines are now
                foreach (var speaker in script.Speakers)
                {
                    if (before.Speakers.FirstOrDefault(s => s.Number == speaker.Number) is { } old)
                    {
                        speaker.Name = old.Name;
                        speaker.Voice = old.Voice;
                    }
                }
            }

            script.Save(ScriptPath);
            return script;
        }

        // ── The voice ───────────────────────────────────────────────────────

        /// <summary>
        /// Step 5: the text in another language by any chat service; the script is saved with the translations. Returns the places of the lines the service declined to translate (see
        /// <see cref="Translator.TranslateAsync"/>), which are saved without a translation.
        /// </summary>
        public async Task<IReadOnlyList<int>> TranslateAsync(Script script, Translator translator, string from, string to, string toCode, IReadOnlyList<GlossaryEntry> glossary, IProgress<double>? progress, CancellationToken cancellationToken, IReadOnlyCollection<int>? only = null)
        {
            var declined = await translator.TranslateAsync(script, from, to, toCode, glossary, progress, cancellationToken, only).ConfigureAwait(false);
            script.Save(ScriptPath);
            return declined;
        }

        /// <summary>The voices to use for the speakers of a script: the voice a speaker was given, else the next of the list (so that two speakers do not get the same voice while there are voices left).</summary>
        public static IReadOnlyDictionary<int, VoiceInfo> ChooseVoices(Script script, IReadOnlyList<VoiceInfo> available)
        {
            var chosen = new Dictionary<int, VoiceInfo>();
            if (available.Count == 0)
                return chosen;

            var used = new HashSet<string>();
            foreach (var speaker in script.Speakers)
            {
                if (available.FirstOrDefault(v => v.Key == speaker.Voice) is { } given)
                {
                    chosen[speaker.Number] = given;
                    used.Add(given.Key);
                }
            }

            foreach (var number in script.Lines.Select(l => l.Speaker).Concat(script.Speakers.Select(s => s.Number)).Distinct().Order().Where(n => !chosen.ContainsKey(n)))
            {
                var next = available.FirstOrDefault(v => !used.Contains(v.Key)) ?? available[number % available.Count];
                chosen[number] = next;
                used.Add(next.Key);
            }

            return chosen;
        }

        /// <summary>
        /// Step 6: the voice says every line. A line that has the same text, voice and pace as when it was last said is not said again (its file is kept), so that a change of one line costs one line.
        /// Returns the file of each line (null for a line that has nothing to say).
        /// </summary>
        public async Task<IReadOnlyList<string?>> SpeakAsync(Script script, IVoiceEngine engine, IReadOnlyDictionary<int, VoiceInfo> voices, double speed, IProgress<double>? progress, CancellationToken cancellationToken)
        {
            Directory.CreateDirectory(PhrasesFolder);
            var files = new List<string?>();
            var keep = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (var i = 0; i < script.Lines.Count; i++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                progress?.Report((double)i / Math.Max(1, script.Lines.Count));
                var line = script.Lines[i];
                var text = line.ToSay.Trim();
                if (text.Length == 0)
                {
                    files.Add(null);
                    continue;
                }

                if (!voices.TryGetValue(line.Speaker, out var voice))
                    throw new VoiceOverException($"There is no voice for {script.LabelOf(line.Speaker)}.", VoiceOverFailure.VoiceFailed);

                var path = PhrasePath(i, engine.Id, voice.Key, speed, text);
                keep.Add(path);
                if (!File.Exists(path) || new FileInfo(path).Length < 100)
                {
                    var partial = path + ".part.wav";
                    try
                    {
                        await engine.SynthesizeAsync(text, voice, speed, partial, cancellationToken).ConfigureAwait(false);
                        AtomicFile.Replace(partial, path);
                    }
                    catch (Exception ex) when (ex is not (OperationCanceledException or VoiceOverException))
                    {
                        throw new VoiceOverException($"Line {i + 1} could not be said: {ex.Message}", VoiceOverFailure.VoiceFailed, ex);
                    }
                    finally
                    {
                        AtomicFile.TryDelete(partial);
                    }
                }

                files.Add(path);
            }

            // What was said before for lines that have changed (or are gone) is not needed now
            foreach (var old in Directory.EnumerateFiles(PhrasesFolder, "*.wav").Where(f => !keep.Contains(f)))
                AtomicFile.TryDelete(old);

            progress?.Report(1);
            return files;
        }

        // A file of a phrase is named by the place of its line and by what it was made of (the engine, the voice, the pace and the text), so that a line that is not changed is not said again
        private string PhrasePath(int lineIndex, string engineId, string voiceKey, double speed, string text) =>
            Path.Combine(PhrasesFolder, $"{lineIndex + 1:0000}-{Hash(engineId, voiceKey, speed, text)}.wav");

        /// <summary>
        /// The file the voice made for a line, for hearing it; null when there is none for the line as it is now: it was not said yet, or its text, its voice or the pace has changed since (the next
        /// <see cref="SpeakAsync"/> says it again).
        /// </summary>
        public string? PhraseOf(int lineIndex, ScriptLine line, string engineId, string voiceKey, double speed)
        {
            var text = line.ToSay.Trim();
            if (text.Length == 0)
                return null;

            var path = PhrasePath(lineIndex, engineId, voiceKey, speed, text);
            return File.Exists(path) && new FileInfo(path).Length >= 100 ? path : null;
        }

        /// <summary>
        /// The sound of the video where a line is said, with a little round it (so that its first and last words are not cut off), for checking the words against it; null when the sound has not been taken
        /// from the video yet, or the line is not inside it.
        /// </summary>
        public Pcm? OriginalSoundOf(ScriptLine line, double paddingSeconds = 0.15)
        {
            if (!File.Exists(AudioPath))
                return null;

            var sound = WavFile.ReadRange(AudioPath, Math.Max(0, line.Start - paddingSeconds), Math.Max(line.End, line.Start) + paddingSeconds);
            return sound.Samples.Length == 0 ? null : sound;
        }

        private static string Hash(string engine, string voice, double speed, string text)
        {
            var bytes = SHA256.HashData(Encoding.UTF8.GetBytes(string.Create(CultureInfo.InvariantCulture, $"{engine}|{voice}|{speed:0.###}|{text}")));
            return Convert.ToHexString(bytes)[..10].ToLowerInvariant();
        }

        /// <summary>Step 7: the voice track (<c>voice.wav</c>, the length of the video) and the subtitles (<c>subtitles.srt</c>, timed by where the phrases are).</summary>
        public async Task<IReadOnlyList<PlacedPhrase>> BuildTrackAsync(Script script, IReadOnlyList<string?> phrases, double videoSeconds, VoiceTrackOptions options, IProgress<double>? progress, CancellationToken cancellationToken)
        {
            // The track is made in a file of its own and then put in place: a program that has the old track open (a player that was used to hear it) must not make the step fail
            Directory.CreateDirectory(Folder);
            var temporary = Path.Combine(Folder, "voice.part.wav");
            IReadOnlyList<PlacedPhrase> placed;
            try
            {
                placed = await VoiceTrack.BuildAsync(script, phrases, temporary, options, videoSeconds, ffmpeg, progress, cancellationToken).ConfigureAwait(false);
                PutVoiceTrackInPlace(temporary);
            }
            catch
            {
                AtomicFile.TryDelete(temporary);
                throw;
            }

            var cues = placed.SelectMany(p => Subtitles.CuesOf(p.Start, p.End, script.Lines[p.Line].ToSay)).ToList();
            AtomicFile.Write(SubtitlesPath, Subtitles.ToSrt(cues), createFolder: true);
            return placed;
        }

        /// <summary>
        /// Puts the new voice track where the track is: over <c>voice.wav</c> (tried a few times: a virus scanner may hold a new file for a moment). When another program keeps the old one open (it cannot be written over
        /// then) the new track is <c>voice (2).wav</c>, or the next number that can be had, and is the track from then on; the old files are deleted when they can be.
        /// </summary>
        private void PutVoiceTrackInPlace(string temporary)
        {
            var placed = CanonicalVoicePath;
            try
            {
                AtomicFile.Replace(temporary, placed);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                placed = string.Empty;
                for (var number = 2; number < 100 && placed.Length == 0; number++)
                {
                    var other = Path.Combine(Folder, $"voice ({number}).wav");
                    try
                    {
                        AtomicFile.Replace(temporary, other);
                        placed = other;
                    }
                    catch (Exception again) when (again is IOException or UnauthorizedAccessException)
                    {
                        // that one is open too: the next number
                    }
                }

                if (placed.Length == 0)
                    throw new VoiceOverException($"The voice track could not be written: {Path.GetFileName(CanonicalVoicePath)} is open in another program (a player? FilmCraft?). Close it and try again.", VoiceOverFailure.FileInUse, ex);
            }

            // Only the new track is left (a file that another program has open stays: it is not the track any more, because this one is newer)
            foreach (var old in Directory.EnumerateFiles(Folder, "voice*.wav").Where(f => VoiceFile.IsMatch(Path.GetFileName(f)) && !string.Equals(f, placed, StringComparison.OrdinalIgnoreCase)))
                AtomicFile.TryDelete(old);
        }

        // ── The video ───────────────────────────────────────────────────────

        /// <summary>The video converted to what FilmCraft can read, when it could not read the original.</summary>
        public string ConvertedVideoPath => Path.Combine(Folder, "video-h264.mp4");

        /// <summary>
        /// Step 8: the finished video, by FilmCraft. A video that FilmCraft has no decoder for is converted to H.264 first (once; the converted file is kept in the folder) and the work is done with that;
        /// <paramref name="note"/> hears when that happens. When <see cref="VoiceOverSettings.KeepOriginalTrack"/> is set the original sound is put into the finished video as a second audio track
        /// (<paramref name="originalLanguage"/> is the language it is in, null when that is not known).
        /// </summary>
        public async Task MakeVideoAsync(FilmCraftMaker maker, VoiceOverSettings settings, string languageCode, bool withSubtitles, IProgress<double>? progress, IProgress<string>? note, CancellationToken cancellationToken, string? originalLanguage = null)
        {
            RequireFile(VoicePath);

            // The sound that becomes the second track is looked for before the video is made: a sound that is gone is not found out after a long wait
            var original = settings.KeepOriginalTrack ? AlternativeAudioThere() ?? Video : null;
            var source = VideoForFilmCraft;
            try
            {
                await maker.MakeAsync(OptionsOf(source, settings, languageCode, withSubtitles), progress, cancellationToken).ConfigureAwait(false);
            }
            catch (VoiceOverException ex) when (ex.Reason == VoiceOverFailure.VideoNotSupported && source != ConvertedVideoPath)
            {
                note?.Report(ConvertedVideoPath);
                await new VideoConverter(ffmpeg).ConvertAsync(Video, ConvertedVideoPath, cancellationToken).ConfigureAwait(false);
                await maker.MakeAsync(OptionsOf(ConvertedVideoPath, settings, languageCode, withSubtitles), progress, cancellationToken).ConfigureAwait(false);
            }

            // FilmCraft writes the subtitles beside the video as "name (voice).srt": the language is put into the name, the way players and YouTube are given a file of subtitles ("name (voice).en.srt")
            var sidecar = Path.ChangeExtension(OutputPath, ".srt");
            if (withSubtitles && File.Exists(sidecar))
                File.Move(sidecar, OutputSubtitlesPath(languageCode), overwrite: true);

            // FilmCraft writes one sound track (the new voice): the original goes after it as the second, to switch to in a player
            if (original is not null)
                await new SecondAudioTrack(ffmpeg).AddAsync(OutputPath, original, languageCode, originalLanguage, cancellationToken).ConfigureAwait(false);
        }

        /// <summary>The tag of a language in the name of a file of subtitles: its code, in lower case (<c>uk</c> for Ukrainian, the code players know). Nothing known is <c>und</c> (undetermined).</summary>
        public static string LanguageTag(string? languageCode)
        {
            var code = (languageCode ?? string.Empty).Trim().ToLowerInvariant();
            return code.Length == 0 ? "und" : code;
        }

        /// <summary>The name that the subtitles are given when they are exported: the name of the video and the language, <c>Birthday.ua.srt</c>.</summary>
        public string SubtitlesFileName(string languageCode) => Path.GetFileNameWithoutExtension(Video) + "." + LanguageTag(languageCode) + ".srt";

        /// <summary>Where the subtitles of the finished video are written (beside it, with the language in the name): <c>Birthday (voice).ua.srt</c>.</summary>
        public string OutputSubtitlesPath(string languageCode) => Path.Combine(Folder, Path.GetFileNameWithoutExtension(Video) + " (voice)." + LanguageTag(languageCode) + ".srt");

        /// <summary>Copies the subtitles that were made (<c>subtitles.srt</c>, timed by the voice) to <paramref name="target"/>.</summary>
        /// <exception cref="VoiceOverException">The subtitles are not made yet (<see cref="VoiceOverFailure.NotReady"/>).</exception>
        public void ExportSubtitles(string target)
        {
            RequireFile(SubtitlesPath);
            if (Path.GetDirectoryName(Path.GetFullPath(target)) is { Length: > 0 } folder)
                Directory.CreateDirectory(folder);
            File.Copy(SubtitlesPath, target, overwrite: true);
        }

        /// <summary>The name that the audio is offered under when it is saved: the name of the video and the language of the voice, <c>Birthday.en.wav</c>.</summary>
        public string AudioFileName(string languageCode, string extension = ".wav") => Path.GetFileNameWithoutExtension(Video) + "." + LanguageTag(languageCode) + extension;

        /// <summary>
        /// Saves the sound of the finished video (the new voice with the original under it as it was set) as an audio file, for the audio of another language of the video in YouTube Studio
        /// (see <see cref="AudioExporter"/>). The video has to be made first.
        /// </summary>
        /// <exception cref="VoiceOverException">The video is not made yet (<see cref="VoiceOverFailure.NotReady"/>).</exception>
        public Task ExportAudioAsync(string target, CancellationToken cancellationToken)
        {
            RequireFile(OutputPath);
            return new AudioExporter(ffmpeg).ExportAsync(OutputPath, target, cancellationToken);
        }

        /// <summary>Where the FilmCraft project of this video is saved (see <see cref="SaveProjectAsync"/>).</summary>
        public string ProjectPath => Path.Combine(Folder, Path.GetFileNameWithoutExtension(Video) + " (voice)" + FilmCraftLocator.ProjectExtension);

        /// <summary>
        /// The FilmCraft project of the finished video (the video, the voice, the sound of the video as the settings say, the subtitles) saved as a file in the folder, so that it can be opened in FilmCraft and
        /// worked on there. It points at the files of the folder, which are to stay where they are. The video that was converted for FilmCraft (once it was needed) is the one it points at.
        /// </summary>
        public async Task SaveProjectAsync(FilmCraftMaker maker, VoiceOverSettings settings, string languageCode, bool withSubtitles, CancellationToken cancellationToken)
        {
            RequireFile(VoicePath);
            await maker.SaveProjectAsync(OptionsOf(VideoForFilmCraft, settings, languageCode, withSubtitles), ProjectPath, cancellationToken).ConfigureAwait(false);
        }

        private string? AlternativeAudioThere()
        {
            if (AlternativeAudio is { } alternative)
                RequireFile(alternative);
            return AlternativeAudio;
        }

        // The video that FilmCraft is given: the one converted for it when that was done (and is not older than the video), else the video itself
        private string VideoForFilmCraft => File.Exists(ConvertedVideoPath) && File.GetLastWriteTimeUtc(ConvertedVideoPath) >= File.GetLastWriteTimeUtc(Video) ? ConvertedVideoPath : Video;

        private FinalVideoOptions OptionsOf(string video, VoiceOverSettings settings, string languageCode, bool withSubtitles) => new()
        {
            Video = video,
            Voice = VoicePath,
            // The alternative audio takes the place of the sound of the video; when that sound is taken away there is nothing of it to put in the video
            AlternativeAudio = settings.Original == OriginalSound.Mute ? null : AlternativeAudioThere(),
            Subtitles = withSubtitles && File.Exists(SubtitlesPath) ? SubtitlesPath : null,
            Output = OutputPath,
            Language = languageCode,
            MuteOriginal = settings.Original == OriginalSound.Mute,
            OriginalGainDb = settings.Original == OriginalSound.Lower ? settings.OriginalDb : null,
            LoudnessLufs = settings.LoudnessLufs < 0 ? settings.LoudnessLufs : null,
            BurnSubtitles = settings.BurnSubtitles,
            Crf = settings.VideoCrf,
        };

        private static void RequireFile(string path)
        {
            if (!File.Exists(path))
                throw new VoiceOverException($"{Path.GetFileName(path)} is not made yet: the step before has to be done first.", VoiceOverFailure.NotReady);
        }
    }
}
