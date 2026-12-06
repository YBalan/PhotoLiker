using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.Reflection;
using System.Runtime.InteropServices;
using PhotoLiker.Manuscripts.Cloud;
using PhotoLiker.Video;
using PhotoLiker.VoiceOver;

namespace PhotoLikerUI.Tests;

/// <summary>
/// Makes the pictures 56 to 66 of the Computer voice chapter of the manuals and the README (docs\images): opens the real window in the dark theme with made-up content (a family birthday talk, a seaside trip) and
/// photographs it. It does NOTHING unless the environment variable PHOTOLIKER_DOC_SHOTS names a folder, so it is a pass in CI; with it, it needs a screen of its own for a few minutes (the real video player is a window
/// of its own, so the pictures are taken from the screen, with the mouse moved away) and the VLC engine of the program. See "Before preparing a release" in CLAUDE.md: the pictures are retaken before every release.
/// <code>PHOTOLIKER_DOC_SHOTS=&lt;folder&gt; dotnet test PhotoLikerUI.Tests.dll --filter "FullyQualifiedName~VoiceOverDocShots.TheTalk"</code> (then ByHand, TheVoiceAndTheTime, TheSmallWindows), one test per command.
/// </summary>
[Collection(WindowsCollection.Name)]
public sealed class VoiceOverDocShots
{
    [DllImport("dwmapi.dll")]
    private static extern int DwmGetWindowAttribute(IntPtr hwnd, int attribute, out Rect rect, int size);

    [DllImport("user32.dll")]
    private static extern bool PrintWindow(IntPtr hwnd, IntPtr hdc, uint flags);

    [StructLayout(LayoutKind.Sequential)]
    private struct Rect
    {
        public int Left, Top, Right, Bottom;
    }

    private static string? Out => System.Environment.GetEnvironmentVariable("PHOTOLIKER_DOC_SHOTS");

    // A voice that says a text as a tone as long as a person would take for it (about 16 letters a second)
    private sealed class DocVoices : IVoiceEngine
    {
        public string Id => "piper";

        public int JoinCharacters => 0;

        public Task<IReadOnlyList<VoiceInfo>> VoicesAsync(string language, CancellationToken cancellationToken) => Task.FromResult<IReadOnlyList<VoiceInfo>>(
        [
            new VoiceInfo("piper", "en_US-amy-medium", "Amy", "en", "Female"),
            new VoiceInfo("piper", "en_US-ryan-medium", "Ryan", "en", "Male"),
            new VoiceInfo("piper", "en_US-lessac-medium", "Lessac", "en", "Male"),
        ]);

        public Task SynthesizeAsync(string text, VoiceInfo voice, double speed, string wavPath, CancellationToken cancellationToken)
        {
            WavFile.Write(wavPath, [.. Enumerable.Range(0, (int)(24000 * 0.0625 * text.Length / speed)).Select(i => 0.4f * (float)Math.Sin(2 * Math.PI * 200 * i / 24000.0))], 24000);
            return Task.CompletedTask;
        }
    }

    private static string MakeVideo(string folder, string name, string title, bool sound, string colors, int seconds = 30)
    {
        var path = Path.Combine(folder, name);
        var start = new ProcessStartInfo(TestFfmpeg.Path!) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardError = true };
        var arguments = new List<string> { "-y", "-hide_banner", "-loglevel", "error", "-f", "lavfi", "-i", $"gradients=s=640x360:{colors}:d={seconds}:r=25" };
        if (sound)
        {
            arguments.AddRange(["-f", "lavfi", "-i", $"sine=frequency=220:duration={seconds}"]);
        }

        arguments.AddRange(["-vf", $"drawtext=fontfile='C\\:/Windows/Fonts/segoeui.ttf':text='{title}':fontcolor=white:fontsize=34:x=(w-tw)/2:y=110,drawtext=fontfile='C\\:/Windows/Fonts/segoeui.ttf':text='%{{pts\\:hms}}':fontcolor=0xffd36b:fontsize=34:x=(w-tw)/2:y=170",
            "-c:v", "libx264", "-pix_fmt", "yuv420p"]);
        if (sound)
            arguments.AddRange(["-c:a", "aac", "-shortest"]);
        arguments.Add(path);
        foreach (var a in arguments)
            start.ArgumentList.Add(a);
        using var process = Process.Start(start)!;
        var errors = process.StandardError.ReadToEnd();
        process.WaitForExit();
        Assert.True(File.Exists(path), errors);
        return path;
    }

    private static VoiceOverEnvironment Env(string folder, bool stands, IVoiceEngine? engine = null) => new()
    {
        ModelsFolder = Path.Combine(folder, "models"),
        Ai = AiServiceSettings.Load(Path.Combine(folder, "ai.json"), new MaskingProtector()),
        Ffmpeg = TestFfmpeg.Path,
        EnsureSpeechModel = stands ? () => Task.FromResult<string?>("whisper.bin") : null,
        EnsureSpeakerModels = stands ? () => Task.FromResult<(string, string)?>(("segmentation.onnx", "embedding.onnx")) : null,
        NewRecognizer = stands ? _ => new StandInRecognizer() : _ => throw new InvalidOperationException("this picture is made from a script that is there already: nothing is heard"),
        NewDiarizer = stands ? (_, _) => new StandInDiarizer() : (_, _) => throw new InvalidOperationException("this picture is made from a script that is there already: nothing is heard"),
        NewEngine = engine is null ? null : _ => engine,
    };

    private static string TempFolder()
    {
        var folder = Path.Combine(Path.GetTempPath(), "plshot-" + Guid.NewGuid().ToString("N")[..6]);
        Directory.CreateDirectory(folder);
        return folder;
    }

    private static void Clean(string folder)
    {
        try
        {
            Directory.Delete(folder, true);
        }
        catch (IOException)
        {
            // a file still in use: it is a temporary folder
        }
    }

    // The window as it is on the screen (the real player is a window of its own: only the screen has it), with the mouse away so that no tip is over it
    private static async Task<(Bitmap Picture, Rect Where)> OnScreen(Form window)
    {
        window.TopMost = true;
        window.Activate();
        var screen = Screen.FromControl(window).Bounds;
        Cursor.Position = new Point(screen.Right - 3, screen.Top + 3);
        await Task.Delay(1500);
        DwmGetWindowAttribute(window.Handle, 9, out var rect, Marshal.SizeOf<Rect>());
        var bitmap = new Bitmap(rect.Right - rect.Left, rect.Bottom - rect.Top);
        using var g = Graphics.FromImage(bitmap);
        g.CopyFromScreen(rect.Left, rect.Top, 0, 0, bitmap.Size);
        return (bitmap, rect);
    }

    private static void Save(Bitmap picture, string name)
    {
        Directory.CreateDirectory(Out!);
        picture.Save(Path.Combine(Out!, name), ImageFormat.Png);
    }

    // A part of the window, cut out by the place the control has on the screen
    private static void Cut(Bitmap picture, Rect window, Control control, string name, int extraBottom = 0, int? height = null)
    {
        var area = control.RectangleToScreen(control.ClientRectangle);
        var part = new Rectangle(area.Left - window.Left, area.Top - window.Top, area.Width, height ?? area.Height + extraBottom);
        part.Intersect(new Rectangle(0, 0, picture.Width, picture.Height));
        using var piece = picture.Clone(part, picture.PixelFormat);
        Save(piece, name);
    }

    // What a window of a dialog looks like, without the screen: the window paints itself
    private static void Shoot(Form window, string name)
    {
        using var bitmap = new Bitmap(window.Width, window.Height);
        using (var graphics = Graphics.FromImage(bitmap))
        {
            var context = graphics.GetHdc();
            PrintWindow(window.Handle, context, 2);
            graphics.ReleaseHdc(context);
        }

        Save(bitmap, name);
    }

    // The files of work that is done, so that the buttons that need them are on (the window looks them up by the names its settings make)
    private static void Finished(VoiceOverDialog dialog)
    {
        var work = dialog.Work!;
        WavFile.Write(work.VoicePath, new float[24000], 24000);
        File.WriteAllText(work.SubtitlesPath, "1\n00:00:00,500 --> 00:00:02,000\nHello.\n\n");
        File.WriteAllText(work.ProjectPath, "{}");
        File.WriteAllBytes(work.OutputPath, [0]);
        typeof(VoiceOverDialog).GetMethod("UpdateEnabled", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(dialog, null);
    }

    private static void SetStatus(VoiceOverDialog dialog, string text, bool failure = false) =>
        typeof(VoiceOverDialog).GetMethod("SetStatus", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(dialog, [text, failure]);

    private static void InvokeCellEnd(VoiceOverDialog dialog, int row, string column)
    {
        var index = dialog.ScriptGrid.Columns[column]!.Index;
        var method = typeof(DataGridView).GetMethod("OnCellEndEdit", BindingFlags.Instance | BindingFlags.NonPublic)!;
        method.Invoke(dialog.ScriptGrid, [new DataGridViewCellEventArgs(index, row)]);
    }

    private static void Type(VoiceOverDialog dialog, int row, string column, string text)
    {
        dialog.ScriptGrid.Rows[row].Cells[column].Value = text;
        InvokeCellEnd(dialog, row, column);
    }

    private static void NameSpeaker(VoiceOverDialog dialog, int number, string name)
    {
        var box = dialog.SpeakersPanel.Controls.OfType<TextBox>().First(t => t.Name == $"SpeakerName{number}");
        box.Text = name;
    }

    private static readonly (double Start, int Speaker, string Text, string Spoken)[] Talk =
    [
        (0.5, 0, "Привіт усім! Сьогодні день народження в Лена, і ми всі прийшли її привітати.", "Hello everyone! It is Olena's birthday today, and we have all come to congratulate her."),
        (5.9, 1, "Дякую вам, що прийшли. Торт уже на столі, а чай зараз буде готовий.", "Thank you for coming. The cake is already on the table, and the tea will be ready in a moment."),
        (11.3, 0, "Оленка, ось твій подарунок. Ми довго вибирали, сподіваємося, він сподобається.", "Olenka, here is your present. We chose it for a long time, and I hope you will like it."),
        (15.7, 1, "Він чудовий, дякую! Давайте всі сядемо за стіл і будемо святкувати.", "It is wonderful, thank you! Let us all sit down at the table and celebrate."),
        (20.5, 2, "А можна мені першому шматок торта? Я так довго на нього чекав!", "May I have the first piece of the cake? I have been waiting for it for so long!"),
        (25.6, 0, "Звичайно, Мироне. Але спочатку давайте разом заспіваємо.", "Of course, Myron. But first let us sing together."),
    ];

    private static readonly string[] Said = ["Вітаємо, Лено, з днем народження!", "", "Це від усіх нас, відкривай!", "", "", ""];

    private static Script TalkScript(double[]? starts = null, bool recorded = false)
    {
        var lines = Talk.Select((l, i) => (Start: starts?[i] ?? l.Start, l.Speaker, l.Text, l.Spoken)).ToArray();
        return new Script
        {
            Language = "uk",
            SpokenLanguage = "en",
            Speakers = [new ScriptSpeaker { Number = 0, Name = "Olena", Voice = "piper:en_US-amy-medium" }, new ScriptSpeaker { Number = 1, Name = "Mykola", Voice = "piper:en_US-ryan-medium" }, new ScriptSpeaker { Number = 2, Name = "Myron", Voice = "piper:en_US-lessac-medium" }],
            RecordedLanguage = recorded ? "uk" : "",
            Lines = [.. lines.Select((l, i) => new ScriptLine { Start = l.Start, End = (i + 1 < lines.Length ? lines[i + 1].Start : 29) - 0.4, Speaker = l.Speaker, Text = l.Text, Spoken = l.Spoken, Recorded = recorded ? Said[i] : "" })],
        };
    }

    private const string Notes = "A family birthday party in Kyiv. Olena (Lena, Olenka) is the birthday girl, Mykola is her husband and Myron their son. A cheerful talk, no strong words.";

    // ── 56: the window with a talk, and the column of the steps ─────────────

    [Fact]
    public void TheTalk()
    {
        if (Out is null)
            return;

        var folder = TempFolder();
        try
        {
            var video = MakeVideo(folder, "Birthday party.mp4", "Birthday party", sound: true, colors: "c0=0x30406a:c1=0x9050a8");
            var work = new VoiceOverWork(VoiceOverWork.DefaultFolder(video), video, TestFfmpeg.Path);
            TalkScript(recorded: true).Save(work.ScriptPath);
            WavFile.Write(work.VoicePath, new float[24000], 24000);
            File.WriteAllText(work.SubtitlesPath, "1\n00:00:00,500 --> 00:00:02,000\nHello.\n\n");
            File.WriteAllText(work.ProjectPath, "{}");
            var settingsFile = Path.Combine(folder, "settings.json");
            new VoiceOverSettings { Engine = "piper", SourceLanguage = "uk", TargetLanguage = "en", Glossary = "Олена Ковальчук = Лена, Оленка\nМирон" }.Save(settingsFile);

            Ui.Run(() => new VoiceOverDialog(video, true, settingsFile, Env(folder, false)), async form =>
            {
                var dialog = (VoiceOverDialog)form;
                Assert.True(await Ui.Until(() => dialog.Script is { Lines.Count: 6 } && !dialog.IsRunning && !dialog.IsLoading && dialog.Voices.Count > 0, 60000));
                dialog.VideoBox.Text = @"D:\Videos\Birthday party.mp4";
                dialog.FolderBox.Text = @"D:\Videos\Birthday party voice-over";
                dialog.AiNotesBox.Text = Notes;
                SetStatus(dialog, string.Format(VoiceOverStrings.StatusHeardFormat, 6, 3, "Ukrainian (uk)"));
                Finished(dialog);
                dialog.PickRow(2);
                await Task.Delay(25000); // the real player opens at the line
                var (picture, where) = await OnScreen(dialog);
                Save(picture, "56-computer-voice.png");
                Cut(picture, where, dialog.StepsSplit.Panel1, "57-voice-steps.png");
                Cut(picture, where, dialog.ScriptSplit.Panel1, "58-voice-script.png");
                Cut(picture, where, dialog.ScriptSplit.Panel2, "66-voice-preview.png");
                dialog.TopMost = false;
                dialog.CloseButton.PerformClick();
            }, seconds: 150);
        }
        finally
        {
            Clean(folder);
        }
    }

    // ── 57-60: lines by hand over a silent video ────────────────────────────

    [Fact]
    public void ByHand()
    {
        if (Out is null)
            return;

        var folder = TempFolder();
        try
        {
            var video = MakeVideo(folder, "Seaside trip.mp4", "Seaside trip", sound: false, colors: "c0=0x1f5f7a:c1=0xd08a4a");
            var settingsFile = Path.Combine(folder, "settings.json");
            new VoiceOverSettings { Engine = "piper", SourceLanguage = "en", TargetLanguage = "en" }.Save(settingsFile);

            Ui.Run(() => new VoiceOverDialog(video, true, settingsFile, Env(folder, true)), async form =>
            {
                var dialog = (VoiceOverDialog)form;
                Assert.True(await Ui.Until(() => dialog.VideoPath is not null && dialog.InfoText.Length > 0 && !dialog.IsRunning && !dialog.IsLoading && dialog.StatusText != VoiceOverStrings.StatusReading, 60000));
                dialog.VideoBox.Text = @"D:\Videos\Seaside trip.mp4";
                dialog.FolderBox.Text = @"D:\Videos\Seaside trip voice-over";
                dialog.AskYesNo = _ => true;
                await dialog.ListenAsync(); // a video with no sound: an empty script is started
                dialog.VideoBox.Text = @"D:\Videos\Seaside trip.mp4";
                dialog.FolderBox.Text = @"D:\Videos\Seaside trip voice-over";

                dialog.AskPasteText = offer => new PasteTextRequest(
                [
                    "We left at dawn, when the whole town was still asleep.",
                    "The road ran along the coast, and the sea was calm.",
                    "Anna: Look, there is the lighthouse!",
                    "We stopped for coffee in a tiny village.",
                    "Anna: This is the best view of the trip.",
                    "By the evening we were at the beach, tired and happy.",
                ], offer.Speaker, 1, 29, 0.4, true, false);
                dialog.PasteText();
                dialog.AddSpeaker();
                NameSpeaker(dialog, 0, "Narrator");
                NameSpeaker(dialog, 1, "Anna");
                dialog.SetSpeakerOf([2, 4], 1);
                Type(dialog, 2, "Text", "Look, there is the lighthouse!");
                Type(dialog, 4, "Text", "This is the best view of the trip.");
                Type(dialog, 3, "Start", "0:13.2"); // a line that begins before the one before it is over: orange
                dialog.PickRow(4);
                await Task.Delay(3000);
                dialog.PickRow(1);
                SetStatus(dialog, string.Format(VoiceOverStrings.StatusPastedFormat, 6, "0:01.000", "0:29.000"));
                await Task.Delay(30000);
                var (picture, where) = await OnScreen(dialog);
                Save(picture, "59-voice-by-hand.png");
                // From the buttons of the lines, over the strip, to the first rows of the grid (both places taken on the screen, not in the coordinates of their own parents)
                var buttons = ((TableLayoutPanel)dialog.Timeline.Parent!).GetControlFromPosition(0, 2)!;
                Cut(picture, where, buttons, "63-voice-strip.png", height: dialog.ScriptGrid.PointToScreen(Point.Empty).Y - buttons.PointToScreen(Point.Empty).Y + 125);

                // Some lines picked together, and the menu of the right button
                dialog.ScriptGrid.ClearSelection();
                foreach (var row in new[] { 2, 3, 4 })
                    dialog.ScriptGrid.Rows[row].Selected = true;
                dialog.ScriptGrid.CurrentCell = dialog.ScriptGrid.Rows[2].Cells["Text"];
                foreach (var row in new[] { 2, 3, 4 })
                    dialog.ScriptGrid.Rows[row].Selected = true;
                var menu = dialog.ScriptGrid.ContextMenuStrip!;
                var cell = dialog.ScriptGrid.GetCellDisplayRectangle(dialog.ScriptGrid.Columns["Text"]!.Index, 3, false);
                menu.Show(dialog.ScriptGrid, new Point(cell.Left + 60, cell.Top + 8));
                await Task.Delay(500);
                var speaker = menu.Items.OfType<ToolStripMenuItem>().FirstOrDefault(i => (i.Text ?? string.Empty).StartsWith(VoiceOverStrings.MenuSpeaker.TrimEnd('.'), StringComparison.Ordinal));
                speaker?.ShowDropDown();
                await Task.Delay(500);
                var (menuPicture, menuWhere) = await OnScreen(dialog);
                Save(menuPicture, "61-voice-many-lines.png");
                menu.Close();
                dialog.TopMost = false;
                dialog.CloseButton.PerformClick();
            }, seconds: 150);
        }
        finally
        {
            Clean(folder);
        }
    }

    // ── 61: the voice does not fit in the time of some lines ────────────────

    [Fact]
    public void TheVoiceAndTheTime()
    {
        if (Out is null)
            return;

        var folder = TempFolder();
        try
        {
            var video = MakeVideo(folder, "Birthday party.mp4", "Birthday party", sound: true, colors: "c0=0x30406a:c1=0x9050a8");
            var work = new VoiceOverWork(VoiceOverWork.DefaultFolder(video), video, TestFfmpeg.Path);
            TalkScript([0.5, 5.5, 9.4, 16.0, 21.0, 26.0]).Save(work.ScriptPath);
            var settingsFile = Path.Combine(folder, "settings.json");
            new VoiceOverSettings { Engine = "piper", SourceLanguage = "uk", TargetLanguage = "en", AudioFormat = AudioFileFormat.Wav, Glossary = "Олена Ковальчук = Лена, Оленка\nМирон" }.Save(settingsFile);

            Ui.Run(() => new VoiceOverDialog(video, true, settingsFile, Env(folder, false, new DocVoices())), async form =>
            {
                var dialog = (VoiceOverDialog)form;
                Assert.True(await Ui.Until(() => dialog.Script is { Lines.Count: 6 } && !dialog.IsRunning && !dialog.IsLoading && dialog.Voices.Count > 0, 60000));
                Assert.True(await dialog.VoiceAsync(), dialog.StatusText);
                // The lengths are measured from the files of the work folder, so they are taken while it is the real one: the made-up paths come after (a folder that is not there has no voices to measure)
                var lengths = await dialog.MeasureVoiceAsync();
                Assert.NotNull(lengths);
                File.WriteAllText(Path.Combine(Out!, "fits.txt"), string.Join(" ; ", VoiceFit.Check(dialog.Script!, lengths).Select(f => f.Fit + " voice " + f.Voice.ToString("0.00") + " room " + f.Room.ToString("0.00") + " speed " + f.Speed.ToString("0.00"))));
                dialog.VideoBox.Text = @"D:\Videos\Birthday party.mp4";
                dialog.FolderBox.Text = @"D:\Videos\Birthday party voice-over";
                dialog.PickRow(3);
                await Task.Delay(30000);
                var (picture, where) = await OnScreen(dialog);
                Save(picture, "65-voice-and-time.png");
                dialog.TopMost = false;
                dialog.CloseButton.PerformClick();
            }, seconds: 180);
        }
        finally
        {
            Clean(folder);
        }
    }

    // ── 58, 59, 62: the small windows ───────────────────────────────────────

    [Fact]
    public void TheSmallWindows()
    {
        if (Out is null)
            return;

        var speakers = new[] { new VoiceOverDialog.SpeakerChoice(0, "Narrator"), new VoiceOverDialog.SpeakerChoice(1, "Anna") };
        Ui.Run(() => new PasteTextDialog(new PasteTextOffer(30, speakers, 0, false, true)), async form =>
        {
            var dialog = (PasteTextDialog)form;
            dialog.TextBox.Text = "We left at dawn, when the whole town was still asleep. The road ran along the coast, and the sea was calm.\r\n\r\nAnna: Look, there is the lighthouse! We stopped for coffee in a tiny village.\r\nBy the evening we were at the beach, tired and happy.";
            dialog.FromBox.Text = "0:01";
            dialog.ToBox.Text = "0:29";
            await Task.Delay(600);
            Shoot(dialog, "60-voice-paste-text.png");
        });

        Ui.Run(() => new LineTimesDialog(new LineTimesOffer(3, false, 13.2, 24.2, true)), async form =>
        {
            var dialog = (LineTimesDialog)form;
            dialog.ShiftRadio.Checked = true;
            dialog.SecondsBox.Text = "-1.5";
            dialog.ToTheEndCheck.Checked = true;
            await Task.Delay(600);
            Shoot(dialog, "62-voice-times.png");
        });

        var tracks = new[]
        {
            new SubtitleStream(2, "subrip", "eng", "Full").Describe(code => SpeechLanguages.Describe(code)),
            new SubtitleStream(3, "mov_text", "ukr", "Dubbing").Describe(code => SpeechLanguages.Describe(code)),
            new SubtitleStream(4, "subrip", "fra", "Forced").Describe(code => SpeechLanguages.Describe(code)),
        };
        Ui.Run(() => new SubtitleTrackDialog(tracks, 0, true), async form =>
        {
            await Task.Delay(600);
            Shoot(form, "64-voice-subtitle-track.png");
        });
    }
}
