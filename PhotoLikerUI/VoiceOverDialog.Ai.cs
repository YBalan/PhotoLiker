using System.ComponentModel;
using System.Text;
using PhotoLiker.Effects.Models;
using PhotoLiker.Manuscripts;
using PhotoLiker.Manuscripts.Cloud;
using PhotoLiker.Manuscripts.Fixing;
using PhotoLiker.Video;
using PhotoLiker.VoiceOver;

namespace PhotoLikerUI
{
    /// <summary>
    /// The AI buttons of the script: one corrects the line that is picked, the other all the lines. It is the AI of the Scan manuscripts window: a language model on this computer (<see cref="LlmCorrector"/>), or an
    /// AI service the person gave a key for (<see cref="CloudCorrector"/>), told what a recording that is written down gets wrong (<see cref="SpeechCorrection"/>), the names and terms of the video, and what the person wrote about it in the notes box (more context, or the problem). What it
    /// answers is not taken as it is but word by word (<see cref="TextFixer"/>), so that it changes the words that are heard wrong and nothing else. Ctrl+Z (in the script) takes the changes of the last
    /// correction back, whichever made it: the AI or the names and terms.
    /// </summary>
    internal sealed partial class VoiceOverDialog
    {
        private bool _fillingAi;
        private ITextCorrector? _corrector;

        // What each step back does, newest on top
        private readonly Stack<UndoStep> _undo = new();

        /// <summary>
        /// One step back: the texts that a correction changed (the line and its text before), or the whole script as it was before the lines were added, cut, joined, taken away, moved in time or replaced (as text,
        /// <see cref="Script.ToJson"/>).
        /// </summary>
        private sealed record UndoStep(IReadOnlyList<(int Row, string Text)>? Texts = null, string? Script = null);

        /// <summary>Whether the corrector (the language model, more than a gigabyte of memory) is held: only while it works (for the tests).</summary>
        internal bool HasCorrector => _corrector is not null;

        /// <summary>Stands in for the language model (a test, which has no model and must not call a service): a piece of the text and its language go in, the corrected piece comes out.</summary>
        [Browsable(false), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        internal Func<string, string, CancellationToken, string>? FixerOverride { get; set; }

        /// <summary>The service that is picked in the box, null for the model on this computer.</summary>
        internal AiVendor? PickedAi => AiCombo.SelectedItem is Choice<AiVendor?> choice ? choice.Value : null;

        /// <summary>Fills the box: the model on this computer, and each service that has a key, with the model it will be asked; the one that is picked stays picked.</summary>
        internal void FillAiCombo()
        {
            _fillingAi = true;
            try
            {
                AiCombo.Items.Clear();
                AiCombo.Items.Add(new Choice<AiVendor?>(null, VoiceOverStrings.AiLocal));
                foreach (var vendor in AiVendors.All)
                {
                    if (_env.Ai.Get(vendor) is { } account)
                        AiCombo.Items.Add(new Choice<AiVendor?>(vendor, $"{AiVendors.Name(vendor)} - {account.Model}"));
                }

                var picked = _env.Ai.Active?.Vendor;
                var index = picked is null ? 0 : AiCombo.Items.Cast<Choice<AiVendor?>>().ToList().FindIndex(choice => choice.Value == picked);
                AiCombo.SelectedIndex = Math.Max(0, index);
            }
            finally
            {
                _fillingAi = false;
            }
        }

        private void OnAiPicked()
        {
            if (_fillingAi || AiCombo.SelectedItem is not Choice<AiVendor?> choice)
                return;

            _env.Ai.Engine = choice.Value;
            SaveAiSettings();
        }

        private void SaveAiSettings()
        {
            try
            {
                _env.Ai.Save();
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                SetStatus(string.Format(AiServicesStrings.SaveFailedFormat, ex.Message), failure: true);
            }
        }

        // ── What the AI is told about the video ─────────────────────────────

        private bool _fillingNotes;

        /// <summary>Puts the notes of the video's work folder into the box (nothing for no video).</summary>
        private void ShowAiNotes(VoiceOverWork? work)
        {
            _fillingNotes = true;
            try
            {
                // The notes are kept with plain "\n" for their line ends, which a text box shows as no break at all: it wants "\r\n"
                AiNotesBox.Text = (work?.AiNotes ?? string.Empty).Replace("\n", "\r\n");
            }
            finally
            {
                _fillingNotes = false;
            }
        }

        /// <summary>Keeps the notes of the box with the video they are for (they are read from the box, so what is typed and not yet left is kept too). Called when the box is left, before the AI is asked, and when the video changes or the window closes.</summary>
        internal void KeepAiNotes()
        {
            if (_fillingNotes || _work is null)
                return;

            try
            {
                _work.SetAiNotes(AiNotesBox.Text);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                SetStatus(string.Format(VoiceOverStrings.FailOtherFormat, ex.Message), failure: true);
            }
        }

        // ── Correcting ──────────────────────────────────────────────────────

        /// <summary>The AI button: corrects the line that is picked.</summary>
        internal Task<bool> FixPickedAsync() => RunAsync(token => FixCoreAsync(pickedOnly: true, token));

        /// <summary>The AI all button: corrects every line, a few at a time.</summary>
        internal Task<bool> FixAllAsync() => RunAsync(token => FixCoreAsync(pickedOnly: false, token));

        private async Task FixCoreAsync(bool pickedOnly, CancellationToken token)
        {
            var script = RequireScript();
            List<int> rows;
            if (pickedOnly)
            {
                var picked = PickedLine;
                if (picked < 0 || picked >= script.Lines.Count)
                    throw new StepStop(VoiceOverStrings.StatusFixPickLine);
                rows = [picked];
            }
            else
            {
                rows = [.. Enumerable.Range(0, script.Lines.Count)];
            }

            rows = [.. rows.Where(row => script.Lines[row].Text.Any(char.IsLetter))];
            if (rows.Count == 0)
                throw new StepStop(VoiceOverStrings.StatusFixNoText);

            // What the AI is told: the language of the words, the names and terms of the video, and what the person wrote about it (more context, or the problem). The notes are kept as they are asked with
            KeepAiNotes();
            var code = script.Language;
            var language = SpeechLanguages.Find(code)?.Name ?? (code.Length > 0 ? code : "the language of the recording");
            var prompt = new CorrectionPrompt(SpeechCorrection.SystemText(language, NameEntries(), AiNotesBox.Text), SpeechCorrection.Examples(code));

            // Who corrects: the AI service that is picked (its key is looked at now, so a change made later does not change this run), or the language model on this computer (which a test's stand-in replaces)
            var account = FixerOverride is null ? _env.Ai.Active : null;
            try
            {
                if (account is not null)
                {
                    SetStatus(string.Format(VoiceOverStrings.StatusFixAskingFormat, AiVendors.Name(account.Vendor)));
                }
                else
                {
                    // Said first: looking at a file of 1.8 GB (its SHA-256) takes some seconds, and the download of it minutes
                    SetStatus(VoiceOverStrings.StatusFixPreparing);
                    if (FixerOverride is null && _env.EnsureTextFixModel is { } ensure && !await ensure())
                        throw new StepStop(VoiceOverStrings.StatusFixDeclined);
                    token.ThrowIfCancellationRequested();
                }

                // The lines one under the other: the corrector reads them in pieces of a paragraph's size, so that a line is corrected with the lines round it, and what it changes is found by its place
                var offsets = new List<int>();
                var joined = new StringBuilder();
                foreach (var row in rows)
                {
                    if (joined.Length > 0)
                        joined.Append('\n');
                    offsets.Add(joined.Length);
                    joined.Append(script.Lines[row].Text);
                }

                var text = joined.ToString();
                var progress = new Progress<(int Done, int Total)>(step =>
                {
                    if (IsDisposed)
                        return;

                    SetStatus(string.Format(VoiceOverStrings.StatusFixingFormat, Math.Min(step.Done + 1, step.Total), step.Total));
                    SetFraction(step.Total == 0 ? 0 : (double)step.Done / step.Total);
                });

                // On a thread of its own. A stop keeps what was corrected until then (a talk of an hour is minutes of the language model on this computer): only a stop before anything was done is a plain stop
                // A piece that the service declines (its safety rules decline harmless words now and then) is left as it is, and told, and the others go on
                SkipDeclined? skipping = null;
                var (edits, completed) = await Task.Run(() => TextFixer.FixAsFarAsItGoes(text, skipping = new SkipDeclined(CorrectorFor(prompt, code, account)), progress, token));
                if (IsDisposed)
                    return;

                var declinedParts = skipping?.Declined ?? 0;
                if (!completed && edits.Count == 0)
                    token.ThrowIfCancellationRequested();
                if (edits.Count == 0)
                {
                    if (declinedParts > 0)
                        SetStatus(string.Format(VoiceOverStrings.StatusFixDeclinedPartsFormat, declinedParts), failure: true);
                    else
                        SetStatus(VoiceOverStrings.StatusFixNothing);
                    return;
                }

                var before = script.Lines.Select(line => line.Text).ToArray();
                var words = 0;
                foreach (var group in edits.GroupBy(edit => OffsetIndex(offsets, edit.Index)))
                {
                    var line = script.Lines[rows[group.Key]];
                    var changed = line.Text;
                    foreach (var edit in group.OrderByDescending(edit => edit.Index))
                    {
                        var at = edit.Index - offsets[group.Key];
                        if (at < 0 || at + edit.Length > changed.Length)
                            continue; // not a place of this line: the lines were not changed by the corrector, so this does not happen

                        changed = changed[..at] + edit.Replacement + changed[(at + edit.Length)..];
                        words++;
                    }

                    line.Text = changed;
                }

                var linesChanged = PushUndo(before);
                SaveScript();
                RefreshTextColumns();
                RecomputeProposals();
                var done = string.Format(VoiceOverStrings.StatusFixedFormat, words, linesChanged);
                var translated = rows.Any(row => before[row] != script.Lines[row].Text && !string.IsNullOrWhiteSpace(script.Lines[row].Spoken));
                SetStatus((translated ? done + " " + VoiceOverStrings.StatusFixedTranslated : done)
                    + (declinedParts > 0 ? " " + string.Format(VoiceOverStrings.StatusFixDeclinedPartsFormat, declinedParts) : string.Empty)
                    + (completed ? string.Empty : " " + VoiceOverStrings.StatusStopped));
            }
            catch (Exception ex) when (ex is IOException or InvalidDataException or NotSupportedException or FileNotFoundException or UnauthorizedAccessException or InvalidOperationException
                or Microsoft.ML.OnnxRuntime.OnnxRuntimeException or DllNotFoundException or BadImageFormatException or OutOfMemoryException
                or AiServiceException or ArgumentException)
            {
                throw new StepStop(string.Format(VoiceOverStrings.StatusFixFailedFormat, ex.Message));
            }
            finally
            {
                ReleaseCorrector();
            }
        }

        // The line (of the lines that are corrected) that a place of the joined text is in: the last that begins at or before it
        private static int OffsetIndex(List<int> offsets, int index)
        {
            var found = 0;
            for (var i = 0; i < offsets.Count; i++)
            {
                if (offsets[i] <= index)
                    found = i;
            }

            return found;
        }

        /// <summary>The corrector: the stand-in of a test, the AI service that is picked, or the language model (made when it is first needed). Runs on a thread of its own.</summary>
        private ITextCorrector CorrectorFor(CorrectionPrompt prompt, string code, AiAccount? account)
        {
            if (_corrector is not null)
                return _corrector;

            if (FixerOverride is { } standIn)
                return _corrector = new StandInCorrector(standIn, code);

            if (account is not null)
                return _corrector = new CloudCorrector(new CloudChat(account.Vendor, account.ApiKey, account.Model, CloudClient) { Waiting = BusyProgress() }, prompt);

            var folder = _env.ModelsFolder;
            return _corrector = new LlmCorrector(ToolModels.TextFixer.PathIn(folder), ToolModels.TextFixerTokenizer.PathIn(folder), prompt);
        }

        /// <summary>Lets go of the corrector (and the memory of the model).</summary>
        private void ReleaseCorrector()
        {
            (_corrector as IDisposable)?.Dispose();
            _corrector = null;
        }

        /// <summary>A corrector that leaves a piece as it is when the service declines to answer for it, and counts them.</summary>
        private sealed class SkipDeclined(ITextCorrector inner) : ITextCorrector
        {
            public int Declined { get; private set; }

            public string Correct(string text, CancellationToken cancel)
            {
                try
                {
                    return inner.Correct(text, cancel);
                }
                catch (AiServiceException ex) when (ex.Declined)
                {
                    Declined++;
                    return text;
                }
            }
        }

        private sealed class StandInCorrector(Func<string, string, CancellationToken, string> correct, string language) : ITextCorrector
        {
            public string Correct(string text, CancellationToken cancel) => correct(text, language, cancel);
        }

        // ── Taking it back ──────────────────────────────────────────────────

        /// <summary>Keeps what the lines were before a correction (only those it changed); returns how many it changed. A correction that changed nothing is not kept.</summary>
        private int PushUndo(string[] before)
        {
            if (_script is null)
                return 0;

            var changed = new List<(int Row, string Text)>();
            for (var row = 0; row < _script.Lines.Count && row < before.Length; row++)
            {
                if (before[row] != _script.Lines[row].Text)
                    changed.Add((row, before[row]));
            }

            if (changed.Count > 0)
                _undo.Push(new UndoStep(changed));
            return changed.Count;
        }

        /// <summary>Takes the last change back: a correction (the AI's, or the names and terms'), or what was done to the lines (see <see cref="UndoStep"/>). Does nothing while a step works.</summary>
        internal bool UndoCorrection()
        {
            if (_script is null || IsRunning || !_undo.TryPop(out var step))
                return false;

            if (step.Script is { } before)
            {
                RestoreScript(before);
                return true;
            }

            foreach (var (row, text) in step.Texts ?? [])
            {
                if (row < _script.Lines.Count)
                    _script.Lines[row].Text = text;
            }

            SaveScript();
            RefreshTextColumns();
            RecomputeProposals();
            SetStatus(VoiceOverStrings.StatusUndone);
            return true;
        }

        // The control that has the keyboard: the window's active control may be a container (the splitters are), whose own active control is the one
        private Control? FocusedControl()
        {
            var control = ActiveControl;
            while (control is ContainerControl container && container.ActiveControl is { } inner)
                control = inner;
            return control;
        }

        // The keys of the script are in VoiceOverDialog.Lines.cs (ProcessCmdKey)
    }
}
