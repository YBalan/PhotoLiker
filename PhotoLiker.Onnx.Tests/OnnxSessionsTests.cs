using System.Text;
using Microsoft.ML.OnnxRuntime;
using Microsoft.ML.OnnxRuntime.Tensors;

namespace PhotoLiker.Onnx.Tests;

public sealed class OnnxSessionsTests : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "photo-liker-onnx-tests-" + Guid.NewGuid().ToString("N"));

    public OnnxSessionsTests() => Directory.CreateDirectory(_folder);

    public void Dispose()
    {
        try
        {
            Directory.Delete(_folder, recursive: true);
        }
        catch (IOException)
        {
            // a temporary folder that stays is not worth failing a test for
        }
    }

    // A model of one operation, Identity, written as the protocol buffer ONNX files are: the smallest file that is a model, so the tests need no download.
    // (Every length here is under 128, so a length is one byte.)
    private static byte[] Length(int field, byte[] payload) => [(byte)(field << 3 | 2), (byte)payload.Length, .. payload];

    private static byte[] Varint(int field, int value) => [(byte)(field << 3), (byte)value];

    private static byte[] Text(int field, string text) => Length(field, Encoding.ASCII.GetBytes(text));

    private static byte[] Concat(params byte[][] parts) => [.. parts.SelectMany(p => p)];

    private static byte[] ValueInfo(string name) =>
        Concat(Text(1, name), Length(2, Length(1, Concat(Varint(1, 1), Length(2, Length(1, Varint(1, 3)))))));

    private string IdentityModel()
    {
        var node = Concat(Text(1, "x"), Text(2, "y"), Text(4, "Identity"));
        var graph = Concat(Length(1, node), Text(2, "identity"), Length(11, ValueInfo("x")), Length(12, ValueInfo("y")));
        var model = Concat(Varint(1, 8), Length(7, graph), Length(8, Varint(2, 13)));

        var path = Path.Combine(_folder, "identity.onnx");
        File.WriteAllBytes(path, model);
        return path;
    }

    private static float[] Run(InferenceSession session)
    {
        var input = new DenseTensor<float>(new float[] { 1, 2, 3 }, [3]);
        using var results = session.Run([NamedOnnxValue.CreateFromTensor("x", input)]);
        return results.First().AsEnumerable<float>().ToArray();
    }

    [Theory]
    [InlineData(0, false)]
    [InlineData(2, false)]
    [InlineData(0, true)]
    [InlineData(1, true)]
    public void TheModelIsOpened_AndRuns_WhateverTheThreadsAndTheArena(int threads, bool keepMemoryArena)
    {
        using var session = OnnxSessions.Open(IdentityModel(), threads, keepMemoryArena);

        Assert.Equal([1f, 2f, 3f], Run(session));
    }

    [Fact]
    public void AFileThatIsNotAModel_IsAnException_NotACrash()
    {
        var path = Path.Combine(_folder, "garbage.onnx");
        File.WriteAllText(path, "this is not a model");

        Assert.ThrowsAny<OnnxRuntimeException>(() => OnnxSessions.Open(path, 0));
    }

    [Fact]
    public void AFileThatIsNotThere_IsAnException()
    {
        Assert.ThrowsAny<Exception>(() => OnnxSessions.Open(Path.Combine(_folder, "none.onnx"), 0));
    }
}
