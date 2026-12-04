using System.Reflection;
using PhotoLiker.Core;
using PhotoLiker.VoiceOver;

namespace PhotoLikerUI.Tests;

/// <summary>
/// The main window's part of the Kokoro voices: before the model, the voice file and the phonemizer (about 260 MB) are downloaded the person is asked, with the names of the voices and the size, and a "no" downloads
/// nothing. (The answer is given by the test: a test must not download 260 MB, nor wait for a person.)
/// </summary>
[Collection(WindowsCollection.Name)]
public sealed class VoiceOverKokoroDownloadTests : IDisposable
{
    private readonly TempFolder _folder = new();

    public VoiceOverKokoroDownloadTests() => new GlobalConfig { ColorizeBar = false }.Save();

    public void Dispose() => _folder.Dispose();

    private sealed class AskingMainForm(string folder) : MainForm(folder)
    {
        public List<(string Names, int Megabytes, string Engine)> Asked { get; } = [];

        protected override bool ConfirmVoiceDownload(string voices, int megabytes, string engineId)
        {
            Asked.Add((voices, megabytes, engineId));
            return false;
        }
    }

    private static T Field<T>(object owner, string name)
    {
        for (var type = owner.GetType(); type is not null; type = type.BaseType)
        {
            if (type.GetField(name, BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.DeclaredOnly) is { } field)
                return (T)field.GetValue(owner)!;
        }
        throw new MissingFieldException(owner.GetType().Name, name);
    }

    private static Task<bool> Ensure(MainForm form, IReadOnlyList<VoiceInfo> voices) =>
        (Task<bool>)typeof(MainForm).GetMethod("EnsureVoiceOverVoicesAsync", BindingFlags.NonPublic | BindingFlags.Instance)!.Invoke(form, [voices])!;

    [Fact]
    public void TheKokoroVoices_AreAskedForBeforeTheyAreDownloaded_WithTheirNamesAndSize_AndANoDownloadsNothing()
    {
        VoiceInfo[] voices = [.. KokoroCatalog.VoicesOf("en").Take(2)];
        var everything = KokoroCatalog.Model.Bytes + KokoroCatalog.VoiceFile.Bytes + KokoroCatalog.Phonemizer.Bytes;

        Ui.Run(() => new AskingMainForm(_folder.Path), async form =>
        {
            var main = (AskingMainForm)form;
            var models = Field<PhotoLiker.Search.ModelHub>(form, "_models").ModelsFolder;
            if (KokoroCatalog.BytesToDownload(models, voices) != everything)
                return; // the voices are already on this computer (or a part of them): there is nothing to ask about

            var existed = Directory.Exists(KokoroCatalog.Folder(models));

            Assert.False(await Ensure(main, voices));

            var asked = Assert.Single(main.Asked);
            Assert.Equal(KokoroEngine.EngineId, asked.Engine);
            Assert.Equal("Heart, Michael", asked.Names);
            Assert.Equal((int)Math.Ceiling(everything / 1_000_000.0), asked.Megabytes);
            Assert.Equal(existed, Directory.Exists(KokoroCatalog.Folder(models)));

            // What the question says: the voices, the model that makes them, and the size
            var text = string.Format(VoiceOverStrings.DownloadKokoroFormat, asked.Names, asked.Megabytes);
            Assert.Contains("Kokoro", text, StringComparison.Ordinal);
            Assert.Contains("Heart, Michael", text, StringComparison.Ordinal);
            Assert.Contains(asked.Megabytes.ToString(System.Globalization.CultureInfo.InvariantCulture), text, StringComparison.Ordinal);
        }, seconds: 60);
    }

    [Fact]
    public void WithNoVoicesOfKokoro_NothingIsAskedAbout()
    {
        Ui.Run(() => new AskingMainForm(_folder.Path), async form =>
        {
            var main = (AskingMainForm)form;

            Assert.True(await Ensure(main, []));
            Assert.True(await Ensure(main, [new VoiceInfo("tone", "low", "Low", "en")])); // the voices of another source are not Kokoro's to download

            Assert.Empty(main.Asked);
        }, seconds: 60);
    }
}
