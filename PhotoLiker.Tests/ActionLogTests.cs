using PhotoLiker.Core;

namespace PhotoLiker.Tests;

public class ActionLogTests : IDisposable
{
    private const string Prefix = "photo-liker-sample-";

    private readonly string _folder = Path.Combine(Path.GetTempPath(), "PLActionLogTests_" + Guid.NewGuid());

    public ActionLogTests() => Directory.CreateDirectory(_folder);

    public void Dispose()
    {
        try { Directory.Delete(_folder, recursive: true); } catch { /* best effort */ }
    }

    private string Touch(string name)
    {
        var path = Path.Combine(_folder, name);
        File.WriteAllText(path, "{}");
        return path;
    }

    [Fact]
    public void TheLogOfARun_IsNamedByThePrefixAndTheTime()
    {
        var file = ActionLog.NewFile(_folder, Prefix, new DateTime(2026, 10, 2, 9, 5, 7));

        Assert.Equal(Path.Combine(_folder, "photo-liker-sample-20261002-090507.jsonl"), file);
    }

    [Fact]
    public void WithoutLogs_ThereIsNoLatest()
    {
        Assert.Null(ActionLog.Latest(_folder, Prefix));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void ABlankFolder_HasNoLatest(string? folder)
    {
        Assert.Null(ActionLog.Latest(folder!, Prefix));
    }

    [Fact]
    public void AFolderThatIsNotThere_HasNoLatest()
    {
        Assert.Null(ActionLog.Latest(Path.Combine(_folder, "nothing here"), Prefix));
    }

    [Fact]
    public void TheLatest_IsTheNewestByName()
    {
        Touch(Prefix + "20260101-100000.jsonl");
        var newest = Touch(Prefix + "20261002-100000.jsonl");
        Touch(Prefix + "20260601-100000.jsonl");

        Assert.Equal(newest, ActionLog.Latest(_folder, Prefix));
    }

    [Fact]
    public void ALogThatWasUndone_IsNotTheLatest()
    {
        var earlier = Touch(Prefix + "20260101-100000.jsonl");
        Touch(Prefix + "20261002-100000.undone.jsonl");

        Assert.Equal(earlier, ActionLog.Latest(_folder, Prefix));
    }

    [Fact]
    public void TheLogsOfAnotherAction_AreNotMine()
    {
        Touch("photo-liker-other-20261002-100000.jsonl");
        Touch(Prefix + "20260101-100000.txt");

        Assert.Null(ActionLog.Latest(_folder, Prefix));
    }

    [Fact]
    public void ALogInASubfolder_IsNotLookedAt()
    {
        Directory.CreateDirectory(Path.Combine(_folder, "sub"));
        File.WriteAllText(Path.Combine(_folder, "sub", Prefix + "20261002-100000.jsonl"), "{}");

        Assert.Null(ActionLog.Latest(_folder, Prefix));
    }

    [Fact]
    public void MarkingALogUndone_MakesTheRunBeforeItTheLatest()
    {
        var earlier = Touch(Prefix + "20260101-100000.jsonl");
        var later = Touch(Prefix + "20261002-100000.jsonl");

        ActionLog.MarkUndone(later);

        Assert.False(File.Exists(later));
        Assert.True(File.Exists(Path.Combine(_folder, Prefix + "20261002-100000" + ActionLog.UndoneSuffix)));
        Assert.Equal(earlier, ActionLog.Latest(_folder, Prefix));
    }

    [Fact]
    public void MarkingALogUndone_ReplacesAnOlderMarkOfTheSameName()
    {
        var log = Touch(Prefix + "20261002-100000.jsonl");
        File.WriteAllText(Path.Combine(_folder, Prefix + "20261002-100000" + ActionLog.UndoneSuffix), "old");

        ActionLog.MarkUndone(log);

        Assert.Equal("{}", File.ReadAllText(Path.Combine(_folder, Prefix + "20261002-100000" + ActionLog.UndoneSuffix)));
    }
}
