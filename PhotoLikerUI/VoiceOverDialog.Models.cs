using PhotoLiker.Manuscripts.Cloud;
using PhotoLiker.VoiceOver;

namespace PhotoLikerUI
{
    /// <summary>
    /// The boxes of the models of OpenAI and Gemini: one for the voice and one for the hearing, each there only while a service is picked for it. A service retires its models, so the person can pick another from
    /// the list the service gives (asked when the list is first opened) or type its name, without waiting for a new version of the program.
    /// </summary>
    internal sealed partial class VoiceOverDialog
    {
        // What the person picked or typed for a service and a use; nothing (or empty) is the program's own choice
        private readonly Dictionary<(SpeechService Service, CloudUse Use), string> _models = [];

        // The lists the services gave when they were asked (once in a window), and the ones that are being asked for
        private readonly Dictionary<(SpeechService, CloudUse), IReadOnlyList<string>> _offered = [];
        private readonly HashSet<(SpeechService, CloudUse)> _askingModels = [];

        // Whose models the two boxes show; null while a box is hidden
        private SpeechService? _voiceModelService, _hearModelService;
        private Control? _voiceModelRow, _hearModelRow;

        internal ComboBox VoiceModelCombo { get; } = new();

        internal ComboBox HearModelCombo { get; } = new();

        private static SpeechService? ServiceOf(string engine) => engine switch
        {
            "openai" => SpeechService.OpenAi,
            "gemini" => SpeechService.Gemini,
            _ => null,
        };

        private static SpeechService? ServiceOf(HearingService hearing) => hearing switch
        {
            HearingService.OpenAi => SpeechService.OpenAi,
            HearingService.Gemini => SpeechService.Gemini,
            _ => null,
        };

        private SpeechService? ShownService(CloudUse use) => use == CloudUse.Voice ? _voiceModelService : _hearModelService;

        private ComboBox ModelBox(CloudUse use) => use == CloudUse.Voice ? VoiceModelCombo : HearModelCombo;

        /// <summary>The model that is asked: the one that was picked, else the program's own.</summary>
        private string ModelFor(SpeechService service, CloudUse use) => CloudModels.ToAsk(service, use, _models.GetValueOrDefault((service, use)));

        private Control BuildModelRow(CloudUse use)
        {
            var box = ModelBox(use);
            box.Name = use == CloudUse.Voice ? "voiceModelCombo" : "hearModelCombo";
            box.DropDownStyle = ComboBoxStyle.DropDown; // any name can be typed: the lists of the services change faster than this program
            box.Width = 240;
            box.DropDownWidth = 270;
            box.MaxLength = AiServiceSettings.MaximumModelLength;
            box.SelectionChangeCommitted += async (_, _) => await OnModelPickedAsync(use, box.SelectedItem as string);
            box.Leave += async (_, _) => await OnModelPickedAsync(use, box.Text);
            box.KeyDown += async (_, e) =>
            {
                if (e.KeyCode != Keys.Enter)
                    return;

                e.SuppressKeyPress = true;
                await OnModelPickedAsync(use, box.Text);
            };
            box.DropDown += async (_, _) => await AskModelsAsync(use);

            var row = SideField(VoiceOverStrings.LabelModel, box, use == CloudUse.Voice ? VoiceOverStrings.HintVoiceModel : VoiceOverStrings.HintHearModel, 0);
            row.Visible = false;
            if (use == CloudUse.Voice)
                _voiceModelRow = row;
            else
                _hearModelRow = row;
            return row;
        }

        /// <summary>Shows the boxes of the models for what is picked, each with the model of its service.</summary>
        private void ShowModelBoxes()
        {
            _voiceModelService = ServiceOf(Pick(EngineCombo, PiperEngine.EngineId));
            _hearModelService = ServiceOf(Pick(HearWithCombo, HearingService.Local));
            FillModelBox(_voiceModelRow, CloudUse.Voice);
            FillModelBox(_hearModelRow, CloudUse.Hearing);
        }

        private void FillModelBox(Control? row, CloudUse use)
        {
            if (row is null)
                return;

            row.Visible = ShownService(use) is not null;
            if (ShownService(use) is not { } service)
                return;

            var box = ModelBox(use);
            var model = ModelFor(service, use);
            box.BeginUpdate();
            box.Items.Clear();
            foreach (var name in _offered.GetValueOrDefault((service, use)) ?? CloudModels.Known(service, use))
                box.Items.Add(name);
            if (!box.Items.Contains(model))
                box.Items.Add(model); // one the person typed
            box.EndUpdate();
            box.Text = model;
        }

        // What is in a box is kept: nothing is the program's own choice again, and what cannot be a name changes nothing
        private void KeepModel(SpeechService service, CloudUse use, string? typed)
        {
            var name = (typed ?? string.Empty).Trim();
            if (name.Length == 0 || CloudModels.IsName(name))
                _models[(service, use)] = CloudModels.Chosen(service, use, name);
        }

        // What is typed in a box and not yet left counts too (a step that is started, the window that is closed)
        private void KeepModelBoxes()
        {
            if (_voiceModelService is { } voice)
                KeepModel(voice, CloudUse.Voice, VoiceModelCombo.Text);
            if (_hearModelService is { } hearing)
                KeepModel(hearing, CloudUse.Hearing, HearModelCombo.Text);
        }

        // A model was picked or typed. Each voice model has its own voices, and says a line its own way, so the voices are listed anew
        private async Task OnModelPickedAsync(CloudUse use, string? typed)
        {
            if (_loading || IsDisposed || ShownService(use) is not { } service)
                return;

            var before = ModelFor(service, use);
            KeepModel(service, use, typed);
            var after = ModelFor(service, use);
            var box = ModelBox(use);
            if (box.Text != after)
                box.Text = after; // an empty box, or what is no name, goes back to what is used

            if (before != after && use == CloudUse.Voice)
                await OnVoiceSourceChangedAsync();
        }

        /// <summary>The list of a box is opened: the service is asked which models it has now (it costs nothing), once, when there is a key for it. The names that are added keep the ones that are there.</summary>
        internal async Task AskModelsAsync(CloudUse use)
        {
            if (ShownService(use) is not { } service || _offered.ContainsKey((service, use)) || _env.Ai.Get(service == SpeechService.OpenAi ? AiVendor.OpenAI : AiVendor.Gemini) is not { } account
                || !_askingModels.Add((service, use)))
                return;

            try
            {
                var models = await CloudModels.ListAsync(service, use, account.ApiKey, CloudClient, _lifetime.Token);
                if (IsDisposed || models.Count == 0)
                    return;

                _offered[(service, use)] = models;
                if (ShownService(use) != service)
                    return;

                var box = ModelBox(use);
                var added = models.Where(name => !box.Items.Contains(name)).ToArray();
                box.Items.AddRange(added); // added, not filled anew: what is in the box stays

                // Windows measures a list when it opens: an open one is opened again, so that the names that came are not out of sight
                if (added.Length > 0 && box.DroppedDown)
                {
                    var text = box.Text;
                    box.DroppedDown = false;
                    box.DroppedDown = true;
                    box.Text = text;
                    Cursor.Current = Cursors.Default; // a list opened by the program hides the pointer until the mouse is moved
                }
            }
            catch (VoiceOverException)
            {
                // the names that are known stay; a step says what is wrong with the key or the service
            }
            catch (OperationCanceledException)
            {
                // the window was closed
            }
            finally
            {
                _askingModels.Remove((service, use));
            }
        }
    }
}
