using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using PhotoLiker.Shared;

namespace PhotoLiker.VoiceOver
{
    /// <summary>
    /// The work on one video: a folder (next to the video, or where the person says) in which every step leaves its file, so that a step that was done is not done again and the person can see and use what each made:
    /// <c>original-audio.wav</c> (the sound of the video), <c>transcript.json</c> (the words and their times), <c>speakers.json</c> (who speaks when), <c>script.json</c> (the lines, speakers, corrections, translation).
    /// What belongs to the language that the voice speaks has that language in its name, so that a video can be given a voice in a second language without the first being written over: <c>phrases\en\</c> (what the voice
    /// said, a file for each line), <c>voice.en.wav</c> (the voice track), <c>subtitles.en.srt</c>, <c>name (voice).en.mp4</c> (and <c>.srt</c>, <c>.fcproj</c> of it). This class knows those files and the order of the steps; the
    /// services that do the hearing, the voice and the video are given to it.
    /// </summary>
    public sealed class VoiceOverWork(string folder, string video, string? ffmpeg = null)
    {
        public string Folder { get; } = folder;

        public string Video { get; } = video;

        // A folder of an earlier version has the sound as audio.wav: it is the same file, with the name that says what it is
        private readonly bool _oldNamesTaken = TakeOldNames(folder);

        private static bool TakeOldNames(string folder)
        {
            try
            {
                var old = Path.Combine(folder, "audio.wav");
                var now = Path.Combine(folder, "original-audio.wav");
                if (File.Exists(old) && !File.Exists(now))
                    File.Move(old, now);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // it stays where it is: the sound is taken again the next time the words are heard
            }

            return true;
        }

        /// <summary>
        /// The language that the voice speaks (its code, <c>en</c>, <c>uk</c>): the files of the voice, the subtitles, the replicas and the finished video have it in their names. Empty, when it is not known, is <c>und</c>
        /// there (see <see cref="LanguageTag"/>).
        /// </summary>
        public string Language { get; set; } = string.Empty;

        /// <summary>The language in the names of the files (<see cref="LanguageTag(string?)"/> of <see cref="Language"/>).</summary>
        private string Tag => LanguageTag(Language);

        /// <summary>
        /// The voice (or voices) that say the lines, as they are written in the names of the files: <c>Ryan-male</c>, <c>Low-male+High-female</c> (see <see cref="LabelOf"/>). The person of the window sets it, like
        /// <see cref="Language"/>, whenever the voices are known; empty while they are not, and then the names have the language alone.
        /// </summary>
        public string VoiceLabel { get; set; } = string.Empty;

        /// <summary>
        /// What the voice's files are kept as: the phrases it says (the replicas) and the voice track. MP3 is a fourth of the size of WAV; it costs a little time to make and to read back (see <see cref="Mp3Files"/>).
        /// A file of the other kind that is already there is used as it is, so that a change of this does not say everything again; the next phrases and the next track are kept as this says.
        /// </summary>
        public AudioFileFormat StoreAs { get; set; } = AudioFileFormat.Wav;

        private string StoredExtension => StoreAs == AudioFileFormat.Mp3 ? Mp3Files.Extension : ".wav";

        // What the voice track and the project of a language and a voice are called after: "en.Ryan-male" (the language, then the voice)
        private string TagAndVoice => VoiceLabel.Length > 0 ? Tag + "." + VoiceLabel : Tag;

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

        /// <summary>The file that keeps what the person told the AI about this video (<see cref="AiNotes"/>), in the work folder.</summary>
        public string AiNotesFile => Path.Combine(Folder, "ai-notes.txt");

        /// <summary>
        /// What the person tells the AI that corrects the lines about this video: what it is about, who speaks, what is wrong with the words that were heard (see <see cref="SpeechCorrection.SystemText"/>). It is of the
        /// video, not of the window (the next video is about something else), so it is kept in the work folder. Empty for nothing.
        /// </summary>
        public string AiNotes { get; private set; } = ReadAiNotes(Path.Combine(folder, "ai-notes.txt"));

        /// <summary>Keeps the notes for the AI (see <see cref="SpeechCorrection.CleanNotes"/>); nothing, or only blank space, takes the file away. The work folder is made when there is something to keep.</summary>
        public void SetAiNotes(string? notes)
        {
            var text = SpeechCorrection.CleanNotes(notes);
            if (text.Length == 0)
                AtomicFile.TryDelete(AiNotesFile);
            else if (text != AiNotes)
                AtomicFile.Write(AiNotesFile, text, createFolder: true);

            AiNotes = text;
        }

        private static string ReadAiNotes(string file)
        {
            try
            {
                return File.Exists(file) ? SpeechCorrection.CleanNotes(File.ReadAllText(file)) : string.Empty;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                return string.Empty;
            }
        }

        /// <summary>Where the sound is taken from: the alternative audio when there is one, else the video.</summary>
        public string SoundSource => AlternativeAudio ?? Video;

        /// <summary>
        /// The folder of the recordings: every piece of voice that was recorded while the video played is a file in it, named by the places of the video it begins and ends at (see <see cref="RecordingFiles"/>).
        /// </summary>
        public string RecordingsFolder => Path.Combine(Folder, RecordingFiles.FolderName);

        /// <summary>The recordings of this video, in the order of the video; none when nothing was recorded.</summary>
        public IReadOnlyList<RecordedPart> Recordings() => RecordingFiles.List(RecordingsFolder);

        /// <summary>The sound of the video (or of the alternative audio), the original that the words are heard in: it does not depend on the language of the voice.</summary>
        public string AudioPath => Path.Combine(Folder, "original-audio.wav");

        public string TranscriptPath => Path.Combine(Folder, "transcript.json");

        public string SpeakersPath => Path.Combine(Folder, "speakers.json");

        public string ScriptPath => Path.Combine(Folder, "script.json");

        /// <summary>What the voice said, a file for each line, for the language of the voice (<c>phrases\en</c>).</summary>
        public string PhrasesFolder => Path.Combine(Folder, "phrases", Tag);

        public string VoicePath
        {
            get
            {
                // Normally voice.en.wav. When another program had it open the last time the track was made, the track has a name of its own (voice.en (2).wav, ...) and the newest of them is the track
                if (Directory.Exists(Folder))
                {
                    var newest = VoiceFiles().OrderByDescending(File.GetLastWriteTimeUtc).FirstOrDefault();
                    if (newest is not null)
                        return newest;
                }

                return CanonicalVoicePath;
            }
        }

        /// <summary>The usual name of the voice track: <c>voice.en.Ryan-male.wav</c>, or <c>.mp3</c> as <see cref="StoreAs"/> says (the language, then the voice that says the lines; <c>voice.en.wav</c> while the voice is not known).</summary>
        public string CanonicalVoicePath => Path.Combine(Folder, $"voice.{TagAndVoice}{StoredExtension}");

        // The voice tracks of this language and voice that are in the folder (the usual name, and the ones with a number): the tracks of another voice are another voice's
        private IEnumerable<string> VoiceFiles() =>
            Directory.EnumerateFiles(Folder, $"voice.{TagAndVoice}*").Where(f => System.Text.RegularExpressions.Regex.IsMatch(Path.GetFileName(f),
                $@"^voice\.{System.Text.RegularExpressions.Regex.Escape(TagAndVoice)}( \(\d+\))?\.(wav|mp3)$", System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant));

        /// <summary>The subtitles that the voice made (timed by where its phrases are), for the language of the voice: <c>subtitles.en.srt</c>.</summary>
        public string SubtitlesPath => Path.Combine(Folder, $"subtitles.{Tag}.srt");

        /// <summary>The finished video, for the language of the voice: <c>Birthday (voice).en.mp4</c>.</summary>
        public string OutputPath => Path.Combine(Folder, Path.GetFileNameWithoutExtension(Video) + " (voice)." + Tag + ".mp4");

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

        /// <summary>The 16 kHz sound of the piece of the recordings that is being read (made for the recognizer, and deleted after it).</summary>
        private string RecordingReadPath => Path.Combine(Folder, "recording-read.wav");

        /// <summary>
        /// Hears the person's own voice: every recording (see <see cref="Recordings"/>) is made a 16 kHz sound, the recognizer writes its words, and the words are put at the places of the video that the
        /// name of the recording says. Nothing is written to the work but the words that are returned (the recordings are not touched). A piece that was recorded again over an earlier one covers it.
        /// </summary>
        /// <exception cref="VoiceOverException">There is no recording, or the sound or the speech could not be made.</exception>
        public async Task<RecordedSpeech> HearRecordingsAsync(IWordRecognizer recognizer, string language, IReadOnlyList<GlossaryEntry> glossary, bool normalize, int threads, IProgress<double>? progress, CancellationToken cancellationToken)
        {
            var parts = RecordingFiles.InOrderMade(Recordings());
            if (parts.Count == 0)
                throw new VoiceOverException("There are no recordings to hear.", VoiceOverFailure.NotReady);

            var heard = new List<(RecordedPart Part, IReadOnlyList<Word> Words)>();
            var languages = new List<string>();
            var prompt = Glossary.Prompt(glossary);
            try
            {
                for (var i = 0; i < parts.Count; i++)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    var part = parts[i];
                    var first = i;
                    await new SoundExtractor(ffmpeg).ExtractAsync(part.Path, RecordingReadPath, normalize, cancellationToken).ConfigureAwait(false);

                    Transcript transcript;
                    try
                    {
                        transcript = await recognizer.TranscribeAsync(RecordingReadPath, language, prompt, threads, progress is null ? null : new Progress<double>(f => progress.Report((first + f) / parts.Count)), cancellationToken).ConfigureAwait(false);
                    }
                    catch (Exception ex) when (ex is not (OperationCanceledException or VoiceOverException))
                    {
                        throw new VoiceOverException($"The speech in {Path.GetFileName(part.Path)} could not be recognized: " + ex.Message, VoiceOverFailure.AnalysisFailed, ex);
                    }

                    WordTimes.Tighten(transcript, WavFile.Read(RecordingReadPath));
                    if (transcript.Words.Count > 0 && !string.IsNullOrWhiteSpace(transcript.Language))
                        languages.Add(transcript.Language.Trim().ToLowerInvariant());
                    // The words are in the time of the piece; they are laid on the time of the video, and none is let go past the end of its piece
                    heard.Add((part, [.. transcript.Words.Select(w => new Word(w.Text, Math.Min(part.Start + w.Start, part.End), Math.Min(part.Start + w.End, part.End)))]));
                    progress?.Report((double)(i + 1) / parts.Count);
                }
            }
            finally
            {
                try
                {
                    File.Delete(RecordingReadPath);
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    // the next piece (or the next time) writes over it
                }
            }

            // The language the person spoke in: the one most of the pieces were heard in
            var spoken = languages.GroupBy(l => l).OrderByDescending(g => g.Count()).Select(g => g.Key).FirstOrDefault() ?? string.Empty;
            return new RecordedSpeech(RecordedText.Combine(heard), parts.Count, spoken);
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
        public async Task<IReadOnlyList<int>> TranslateAsync(Script script, Translator translator, string from, string to, string toCode, IReadOnlyList<GlossaryEntry> glossary, IProgress<double>? progress, CancellationToken cancellationToken, IReadOnlyCollection<int>? only = null, string? fromRecorded = null)
        {
            var declined = await translator.TranslateAsync(script, from, to, toCode, glossary, progress, cancellationToken, only, fromRecorded).ConfigureAwait(false);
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
        /// Step 6: the voice says every line. A line that has the same text, voice and pace as when it was last said is not said again (its file is kept, whether it is a WAV or an MP3), so that a change of one line
        /// costs one line. Returns the file of each line (null for a line that has nothing to say). With <see cref="StoreAs"/> MP3 the phrase is made into an MP3 while the voice says the next one.
        /// With <paramref name="joinLines"/> (and an engine that reads a text as a whole, see <see cref="IVoiceEngine.JoinCharacters"/>) a run of lines of one speaker that follow each other is said in one go, so that it
        /// sounds like one story and not like separate sentences, and the sound is cut back into the lines (see <see cref="LineGroups"/>); a change of one line of such a run says the run again. A run that cannot be
        /// cut with trust is said line by line.
        /// </summary>
        /// <exception cref="VoiceOverException">A phrase could not be said (<see cref="VoiceOverFailure.VoiceFailed"/>), or could not be kept as MP3 (the same: the files that were made are kept).</exception>
        public async Task<IReadOnlyList<string?>> SpeakAsync(Script script, IVoiceEngine engine, IReadOnlyDictionary<int, VoiceInfo> voices, double speed, IProgress<double>? progress, CancellationToken cancellationToken, bool joinLines = true)
        {
            Directory.CreateDirectory(PhrasesFolder);
            TakeOldPhrases();
            var files = new string?[script.Lines.Count];
            var keep = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var storing = new List<Task>();
            using var gate = new SemaphoreSlim(Math.Max(1, Math.Min(4, Environment.ProcessorCount / 2)));
            try
            {
                foreach (var group in LineGroups.Of(script, JoinCharactersOf(engine, joinLines)))
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    progress?.Report((double)group.First / Math.Max(1, script.Lines.Count));
                    var first = script.Lines[group.First];
                    if (group.Count == 1 && first.ToSay.Trim().Length == 0)
                        continue; // nothing to say

                    if (!voices.TryGetValue(first.Speaker, out var voice))
                        throw new VoiceOverException($"There is no voice for {script.LabelOf(first.Speaker)}.", VoiceOverFailure.VoiceFailed);

                    // A line of a run is named by the text of the whole run too: when one of them changes, none of the others is the same story any more
                    var stems = Enumerable.Range(group.First, group.Count).Select(i => PhraseStem(i, engine.CacheKey, voice, speed, KeyTextOf(script, group, i))).ToList();
                    var present = stems.Select(PhraseFileOf).ToList();
                    if (present.All(file => file is not null))
                    {
                        for (var n = 0; n < group.Count; n++)
                        {
                            keep.Add(present[n]!);
                            files[group.First + n] = present[n];
                        }

                        continue;
                    }

                    IReadOnlyList<string> made = group.Count == 1
                        ? new[] { await SayLineAsync(group.First, stems[0], first.ToSay.Trim(), voice, engine, speed, storing, gate, cancellationToken).ConfigureAwait(false) }
                        : await SayGroupAsync(script, group, stems, voice, engine, speed, storing, gate, cancellationToken).ConfigureAwait(false);
                    for (var n = 0; n < group.Count; n++)
                    {
                        keep.Add(made[n]);
                        files[group.First + n] = made[n];
                    }
                }
            }
            finally
            {
                // What is being made into MP3 is finished (or stopped) before this ends: nothing is left running, and no half made file is left. The first thing that went wrong in it is told after the loop
                await Task.WhenAll(storing.Select(async task =>
                {
                    try
                    {
                        await task.ConfigureAwait(false);
                    }
                    catch
                    {
                        // told below
                    }
                })).ConfigureAwait(false);
            }

            foreach (var failed in storing.Where(t => t.IsFaulted))
                throw failed.Exception!.InnerException ?? failed.Exception;
            cancellationToken.ThrowIfCancellationRequested();

            // What these voices said before for lines that have changed (or are gone) is not needed now; what another voice said stays (the person may go back to that voice: nothing is said again),
            // and so does a file of a name that is not a phrase's of this version (it is not wanted: the earlier version named them by the hash alone)
            var said = voices.Values.Select(v => v.FileLabel).ToHashSet(StringComparer.OrdinalIgnoreCase);
            foreach (var old in Directory.EnumerateFiles(PhrasesFolder).Where(f => IsSoundFile(f) && !keep.Contains(f) && !OfAnotherVoice(f, said)))
                AtomicFile.TryDelete(old);

            progress?.Report(1);
            return files;
        }

        /// <summary>How much text the engine is given in one go: what it can keep one tone through, or nothing (every line alone) when the person turned joining off, or there is no engine.</summary>
        public static int JoinCharactersOf(IVoiceEngine? engine, bool joinLines) => joinLines && engine is not null ? Math.Max(0, engine.JoinCharacters) : 0;

        // What a line of a run is named by: its own text for a line said alone (so that what was said before runs were made is still right), else the text of the whole run and its own
        private static string KeyTextOf(Script script, LineGroup group, int line) =>
            group.Count == 1 ? script.Lines[line].ToSay.Trim() : LineGroups.TextOf(script, group) + "\n--\n" + LineGroups.Clean(script.Lines[line].ToSay);

        // One line said by itself: the engine writes its WAV, which is kept as the file of the phrase (made into an MP3 meanwhile when the files are MP3)
        private async Task<string> SayLineAsync(int line, string stem, string text, VoiceInfo voice, IVoiceEngine engine, double speed, List<Task> storing, SemaphoreSlim gate, CancellationToken cancellationToken)
        {
            var path = stem + StoredExtension;
            var partial = stem + ".part.wav";
            try
            {
                await engine.SynthesizeAsync(text, voice, speed, partial, cancellationToken).ConfigureAwait(false);
                KeepPhrase(partial, path, storing, gate, cancellationToken);
            }
            catch (Exception ex) when (ex is not (OperationCanceledException or VoiceOverException))
            {
                throw new VoiceOverException($"Line {line + 1} could not be said: {ex.Message}", VoiceOverFailure.VoiceFailed, ex);
            }
            finally
            {
                if (StoreAs != AudioFileFormat.Mp3)
                    AtomicFile.TryDelete(partial);
            }

            return path;
        }

        // A run of lines said in one go and cut into the lines; when it cannot be cut with trust, the lines are said one by one (the files are the same either way: the run is not asked for again next time)
        private async Task<IReadOnlyList<string>> SayGroupAsync(Script script, LineGroup group, IReadOnlyList<string> stems, VoiceInfo voice, IVoiceEngine engine, double speed, List<Task> storing, SemaphoreSlim gate, CancellationToken cancellationToken)
        {
            var whole = Path.Combine(PhrasesFolder, $"{group.First + 1:0000}-in-one-go.part.wav");
            var texts = Enumerable.Range(group.First, group.Count).Select(i => LineGroups.Clean(script.Lines[i].ToSay)).ToList();
            IReadOnlyList<float[]>? pieces;
            int sampleRate;
            try
            {
                try
                {
                    await engine.SynthesizeAsync(LineGroups.TextOf(script, group), voice, speed, whole, cancellationToken).ConfigureAwait(false);
                    var sound = WavFile.Read(whole);
                    sampleRate = sound.SampleRate;
                    pieces = GroupCutter.Cut(sound.Samples, sound.SampleRate, texts);
                }
                catch (Exception ex) when (ex is not (OperationCanceledException or VoiceOverException))
                {
                    throw new VoiceOverException($"Lines {group.First + 1} to {group.Last + 1} could not be said: {ex.Message}", VoiceOverFailure.VoiceFailed, ex);
                }
            }
            finally
            {
                AtomicFile.TryDelete(whole);
            }

            var made = new List<string>();
            for (var n = 0; n < group.Count; n++)
            {
                if (pieces is null)
                {
                    made.Add(await SayLineAsync(group.First + n, stems[n], script.Lines[group.First + n].ToSay.Trim(), voice, engine, speed, storing, gate, cancellationToken).ConfigureAwait(false));
                    continue;
                }

                var path = stems[n] + StoredExtension;
                var partial = stems[n] + ".part.wav";
                try
                {
                    WavFile.Write(partial, pieces[n], sampleRate);
                    KeepPhrase(partial, path, storing, gate, cancellationToken);
                }
                catch (Exception ex) when (ex is not (OperationCanceledException or VoiceOverException))
                {
                    throw new VoiceOverException($"Line {group.First + n + 1} could not be kept: {ex.Message}", VoiceOverFailure.VoiceFailed, ex);
                }
                finally
                {
                    if (StoreAs != AudioFileFormat.Mp3)
                        AtomicFile.TryDelete(partial);
                }

                made.Add(path);
            }

            return made;
        }

        // The WAV a voice wrote becomes the file of the phrase: renamed when the files are WAV, made into an MP3 (the next phrase is said meanwhile) when they are MP3
        private void KeepPhrase(string partial, string path, List<Task> storing, SemaphoreSlim gate, CancellationToken cancellationToken)
        {
            if (StoreAs == AudioFileFormat.Mp3)
                storing.Add(StoreAsMp3Async(partial, path, gate, cancellationToken));
            else
                AtomicFile.Replace(partial, path);
        }

        // A phrase that the voice has said, kept as MP3: the WAV it wrote is made into the MP3 (at most a few at a time), and the WAV is deleted. Two phrases or more may be at it at once; ffmpeg takes its time to start
        private async Task StoreAsMp3Async(string partial, string mp3, SemaphoreSlim gate, CancellationToken cancellationToken)
        {
            try
            {
                // The WAV is deleted whatever happens, also when the stop comes while the phrase waits for its turn
                await gate.WaitAsync(cancellationToken).ConfigureAwait(false);
                try
                {
                    await Mp3Files.EncodeAsync(partial, mp3, ffmpeg, cancellationToken).ConfigureAwait(false);
                }
                finally
                {
                    gate.Release();
                }
            }
            catch (VoiceOverException ex)
            {
                throw new VoiceOverException($"{Path.GetFileName(mp3)} could not be kept as MP3 (choose WAV for the audio files to skip this): {ex.Message}", VoiceOverFailure.VoiceFailed, ex);
            }
            finally
            {
                AtomicFile.TryDelete(partial);
            }
        }

        private static bool IsSoundFile(string file) =>
            file.EndsWith(".wav", StringComparison.OrdinalIgnoreCase) || file.EndsWith(Mp3Files.Extension, StringComparison.OrdinalIgnoreCase);

        // A folder of an earlier version has the phrases in phrases\ itself, whatever the language was. A phrase is named by what it was made of (its text, voice and pace), so one that is still wanted is still right:
        // they are moved into the folder of this language, and the ones that are not wanted are deleted with the rest below
        private void TakeOldPhrases()
        {
            var old = Path.Combine(Folder, "phrases");
            if (!Directory.Exists(old))
                return;

            foreach (var file in Directory.EnumerateFiles(old, "*.wav").ToList())
            {
                try
                {
                    var target = Path.Combine(PhrasesFolder, Path.GetFileName(file));
                    if (File.Exists(target))
                        AtomicFile.TryDelete(file);
                    else
                        File.Move(file, target);
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    // it stays where it is: it is made again
                }
            }
        }

        // A file of a phrase is named by the place of its line, the voice that said it (its name and sex: 0003-Ryan-male-ab12cd34ef.wav, or .mp3) and by what it was made of (the engine, the voice, the pace and the text,
        // as a hash), so that a line that is not changed is not said again. The name without the ending is the stem
        private string PhraseStem(int lineIndex, string engineKey, VoiceInfo voice, double speed, string text) =>
            Path.Combine(PhrasesFolder, $"{lineIndex + 1:0000}-{voice.FileLabel}-{Hash(engineKey, voice.Key, speed, text)}");

        // The file that is there for a stem: of the kind that is asked for (StoreAs), else of the other kind (a phrase that was said before the choice was changed is still right)
        private string? PhraseFileOf(string stem)
        {
            foreach (var extension in StoreAs == AudioFileFormat.Mp3 ? new[] { Mp3Files.Extension, ".wav" } : new[] { ".wav", Mp3Files.Extension })
            {
                var file = stem + extension;
                if (File.Exists(file) && new FileInfo(file).Length >= 100)
                    return file;
            }

            return null;
        }

        private static readonly System.Text.RegularExpressions.Regex PhraseName = new(@"^\d{4}-(?<voice>.+)-[0-9a-f]{10}\.(wav|mp3)$", System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant);

        // A phrase that a voice other than these said (by its name): kept, it is that voice's
        private static bool OfAnotherVoice(string file, HashSet<string> voices) =>
            PhraseName.Match(Path.GetFileName(file)) is { Success: true } match && !voices.Contains(match.Groups["voice"].Value);

        /// <summary>
        /// The voices of a script written for the name of a file: the voice of each speaker that says something, in the order they first speak, joined by a plus (<c>Low-male+High-female</c>); the first three, and a plus
        /// and the number of the others when there are more. Empty when no line has a voice.
        /// </summary>
        public static string LabelOf(Script script, IReadOnlyDictionary<int, VoiceInfo> voices)
        {
            const int Listed = 3;
            var labels = script.Lines.Where(l => !string.IsNullOrWhiteSpace(l.ToSay)).Select(l => l.Speaker).Distinct()
                .Select(speaker => voices.TryGetValue(speaker, out var voice) ? voice.FileLabel : null).OfType<string>().Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            return string.Join('+', labels.Take(Listed)) + (labels.Count > Listed ? "+" + (labels.Count - Listed) : string.Empty);
        }

        /// <summary>
        /// The file the voice made for a line, for hearing it; null when there is none for the line as it is now: it was not said yet, or its text, its voice or the pace has changed since (the next
        /// <see cref="SpeakAsync"/> says it again).
        /// </summary>
        public string? PhraseOf(int lineIndex, ScriptLine line, string engineKey, VoiceInfo voice, double speed)
        {
            var text = line.ToSay.Trim();
            if (text.Length == 0)
                return null;

            return PhraseFileOf(PhraseStem(lineIndex, engineKey, voice, speed, text));
        }

        /// <summary>
        /// The file of a line when lines are said in runs (see <see cref="SpeakAsync"/>): a line of a run is named by the text of the whole run, so the script is needed to know the run.
        /// <paramref name="joinCharacters"/> is what the engine is given in one go (see <see cref="JoinCharactersOf"/>; 0 says every line alone).
        /// </summary>
        public string? PhraseOf(Script script, int lineIndex, string engineKey, VoiceInfo voice, double speed, int joinCharacters)
        {
            if (lineIndex < 0 || lineIndex >= script.Lines.Count || script.Lines[lineIndex].ToSay.Trim().Length == 0)
                return null;

            var group = LineGroups.Containing(script, lineIndex, joinCharacters);
            return PhraseFileOf(PhraseStem(lineIndex, engineKey, voice, speed, KeyTextOf(script, group, lineIndex)));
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

        /// <summary>Step 7: the voice track (<c>voice.en.wav</c>, the length of the video) and the subtitles (<c>subtitles.en.srt</c>, timed by where the phrases are).</summary>
        public async Task<IReadOnlyList<PlacedPhrase>> BuildTrackAsync(Script script, IReadOnlyList<string?> phrases, double videoSeconds, VoiceTrackOptions options, IProgress<double>? progress, CancellationToken cancellationToken)
        {
            // The track is made in a file of its own and then put in place: a program that has the old track open (a player that was used to hear it) must not make the step fail
            Directory.CreateDirectory(Folder);
            var temporary = Path.Combine(Folder, "voice.part.wav");
            var temporaryMp3 = Path.Combine(Folder, "voice.part.mp3");
            IReadOnlyList<PlacedPhrase> placed;
            try
            {
                placed = await VoiceTrack.BuildAsync(script, phrases, temporary, options, videoSeconds, ffmpeg, progress, cancellationToken).ConfigureAwait(false);
                if (StoreAs == AudioFileFormat.Mp3)
                {
                    // The track is written as a WAV (the sound as it is mixed) and kept as an MP3: FilmCraft reads it with the voice where it is in time, as it does the WAV
                    try
                    {
                        await Mp3Files.EncodeAsync(temporary, temporaryMp3, ffmpeg, cancellationToken).ConfigureAwait(false);
                    }
                    catch (VoiceOverException ex)
                    {
                        throw new VoiceOverException($"The voice track could not be kept as MP3 (choose WAV for the audio files to skip this): {ex.Message}", VoiceOverFailure.VoiceFailed, ex);
                    }

                    AtomicFile.TryDelete(temporary);
                    PutVoiceTrackInPlace(temporaryMp3);
                }
                else
                {
                    PutVoiceTrackInPlace(temporary);
                }
            }
            catch
            {
                AtomicFile.TryDelete(temporary);
                AtomicFile.TryDelete(temporaryMp3);
                throw;
            }

            var cues = placed.SelectMany(p => Subtitles.CuesOf(p.Start, p.End, script.Lines[p.Line].ToSay)).ToList();
            AtomicFile.Write(SubtitlesPath, Subtitles.ToSrt(cues), createFolder: true);
            return placed;
        }

        /// <summary>
        /// Puts the new voice track where the track is: over <c>voice.en.wav</c> (or <c>.mp3</c>; tried a few times: a virus scanner may hold a new file for a moment). When another program keeps the old one open (it cannot be written over
        /// then) the new track is <c>voice.en (2).wav</c>, or the next number that can be had, and is the track from then on; the old files are deleted when they can be. The tracks of other languages are not touched.
        /// </summary>
        private void PutVoiceTrackInPlace(string temporary)
        {
            var extension = Path.GetExtension(temporary); // the kind of the track that was made
            var named = Path.Combine(Folder, $"voice.{TagAndVoice}{extension}");
            var placed = named;
            try
            {
                AtomicFile.Replace(temporary, placed);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                placed = string.Empty;
                for (var number = 2; number < 100 && placed.Length == 0; number++)
                {
                    var other = Path.Combine(Folder, $"voice.{TagAndVoice} ({number}){extension}");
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
                    throw new VoiceOverException($"The voice track could not be written: {Path.GetFileName(named)} is open in another program (a player? FilmCraft?). Close it and try again.", VoiceOverFailure.FileInUse, ex);
            }

            // Only the new track is left (a file that another program has open stays: it is not the track any more, because this one is newer)
            foreach (var old in VoiceFiles().Where(f => !string.Equals(f, placed, StringComparison.OrdinalIgnoreCase)).ToList())
                AtomicFile.TryDelete(old);
        }

        // ── The video ───────────────────────────────────────────────────────

        /// <summary>The video converted to what FilmCraft can read, when it could not read the original.</summary>
        public string ConvertedVideoPath => Path.Combine(Folder, "video-h264.mp4");

        /// <summary>
        /// Step 8: the finished video, by FilmCraft. A video that FilmCraft has no decoder for is converted to H.264 first (once; the converted file is kept in the folder) and the work is done with that;
        /// <paramref name="note"/> hears when that happens. FilmCraft writes H.264; when <see cref="VoiceOverSettings.VideoCodec"/> is H.265 the picture is made H.265 after it (see <see cref="VideoRecoder"/>; <paramref name="recoding"/>
        /// hears how far that is, 0 to 1). When <see cref="VoiceOverSettings.KeepOriginalTrack"/> is set the original sound is put into the finished video as a second audio track
        /// (<paramref name="originalLanguage"/> is the language it is in, null when that is not known).
        /// </summary>
        public async Task MakeVideoAsync(FilmCraftMaker maker, VoiceOverSettings settings, string languageCode, bool withSubtitles, IProgress<double>? progress, IProgress<string>? note, CancellationToken cancellationToken, string? originalLanguage = null, IProgress<double>? recoding = null)
        {
            Language = languageCode; // the voice, the subtitles and the video of this language
            RequireFile(VoicePath);

            // The sound that becomes the second track is looked for before the video is made: a sound that is gone is not found out after a long wait
            var original = settings.KeepOriginalTrack ? AlternativeAudioThere() ?? Video : null;

            // A video that has no sound (the voice is all it will have) has no original to keep: that is no reason to fail after the video is made
            if (original is not null && !await SecondAudioTrack.HasSoundAsync(ffmpeg, original, cancellationToken).ConfigureAwait(false))
                original = null;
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

            // FilmCraft writes the subtitles beside the video, with the name of the video ("name (voice).en.srt"): the language is in the name of the video, which is the way players and YouTube are given
            // a file of subtitles

            // FilmCraft wrote the picture H.264 (at a high quality when it is to be H.265); H.265 is made from it. A video that was stopped half way is not a video; one that ffmpeg could not make H.265 stays what FilmCraft wrote
            if (settings.VideoCodec == FinalVideoCodec.H265)
            {
                try
                {
                    await new VideoRecoder(ffmpeg).ToH265Async(OutputPath, settings.VideoCrf, recoding, cancellationToken).ConfigureAwait(false);
                }
                catch (OperationCanceledException)
                {
                    AtomicFile.TryDelete(OutputPath);
                    throw;
                }
            }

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

        /// <summary>Where the subtitles of the finished video are written (beside it, with the name of the video, which has the language in it): <c>Birthday (voice).uk.srt</c>.</summary>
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

        /// <summary>The name the audio is offered under, with the ending of the kind of file that is asked for (<c>Birthday.en.mp3</c>).</summary>
        public string AudioFileName(string languageCode, AudioFileFormat format) => AudioFileName(languageCode, AudioExporter.Extension(format));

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
        public string ProjectPath => Path.Combine(Folder, Path.GetFileNameWithoutExtension(Video) + " (voice)." + TagAndVoice + FilmCraftLocator.ProjectExtension);

        /// <summary>
        /// The FilmCraft project of the finished video (the video, the voice, the sound of the video as the settings say, the subtitles) saved as a file in the folder, so that it can be opened in FilmCraft and
        /// worked on there. It points at the files of the folder, which are to stay where they are. The video that was converted for FilmCraft (once it was needed) is the one it points at.
        /// </summary>
        public async Task SaveProjectAsync(FilmCraftMaker maker, VoiceOverSettings settings, string languageCode, bool withSubtitles, CancellationToken cancellationToken)
        {
            Language = languageCode;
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

        /// <summary>The recordings that go on the timeline of the finished video: all of them, in the order they were made, when <see cref="VoiceOverSettings.RecordingsAtTheirTimes"/> is set; else none.</summary>
        public IReadOnlyList<RecordedPart> RecordingsToLay(VoiceOverSettings settings) => settings.RecordingsAtTheirTimes ? RecordingFiles.InOrderMade(Recordings()) : [];

        private FinalVideoOptions OptionsOf(string video, VoiceOverSettings settings, string languageCode, bool withSubtitles) => new()
        {
            Video = video,
            Voice = VoicePath,
            // The alternative audio takes the place of the sound of the video; when that sound is taken away there is nothing of it to put in the video
            AlternativeAudio = settings.Original == OriginalSound.Mute ? null : AlternativeAudioThere(),
            // The recordings are the voice that was said to this video, each at its own place of it (only when the person asked for them to be laid)
            Recordings = RecordingsToLay(settings),
            Subtitles = withSubtitles && File.Exists(SubtitlesPath) ? SubtitlesPath : null,
            Output = OutputPath,
            Language = languageCode,
            MuteOriginal = settings.Original == OriginalSound.Mute,
            OriginalGainDb = settings.Original == OriginalSound.Lower ? settings.OriginalDb : null,
            LoudnessLufs = settings.LoudnessLufs < 0 ? settings.LoudnessLufs : null,
            BurnSubtitles = settings.BurnSubtitles,
            Crf = VideoRecoder.FilmCraftCrf(settings.VideoCrf, settings.VideoCodec),
        };

        private static void RequireFile(string path)
        {
            if (!File.Exists(path))
                throw new VoiceOverException($"{Path.GetFileName(path)} is not made yet: the step before has to be done first.", VoiceOverFailure.NotReady);
        }
    }
}
