using System.Security.Cryptography;

namespace PhotoLiker.Shared.Tests;

public class FileDownloadTests : IDisposable
{
    private readonly TempFolder _folder = new();

    public void Dispose() => _folder.Dispose();

    private static byte[] Bytes(int length)
    {
        var bytes = new byte[length];
        new Random(5).NextBytes(bytes);
        return bytes;
    }

    [Fact]
    public async Task EverythingTheStreamHas_IsSaved()
    {
        var content = Bytes(100_000);
        var path = _folder.File("model.part");

        var saved = await FileDownload.SaveAsync(new MemoryStream(content), path, null, CancellationToken.None);

        Assert.Equal(content.Length, saved.Bytes);
        Assert.Equal(content, File.ReadAllBytes(path));
        Assert.Null(saved.Sha256);
    }

    [Fact]
    public async Task AFileThatIsThere_IsMadeNew()
    {
        var path = _folder.File("model.part");
        File.WriteAllBytes(path, Bytes(5000));

        await FileDownload.SaveAsync(new MemoryStream([1, 2, 3]), path, null, CancellationToken.None);

        Assert.Equal([1, 2, 3], File.ReadAllBytes(path));
    }

    [Fact]
    public async Task TheHash_IsOfWhatWasSaved_InCapitalHexadecimal()
    {
        var content = Bytes(300_000);

        var saved = await FileDownload.SaveAsync(new MemoryStream(content), _folder.File("a"), null, CancellationToken.None, hash: true, bufferSize: 4096);

        Assert.Equal(Convert.ToHexString(SHA256.HashData(content)), saved.Sha256);
        Assert.True(saved.Matches(Convert.ToHexString(SHA256.HashData(content)).ToLowerInvariant()));
        Assert.False(saved.Matches(new string('0', 64)));
    }

    [Fact]
    public async Task TheProgress_CountsUpToTheEnd_PieceByPiece()
    {
        var content = Bytes(10_000);
        var counts = new List<long>();

        await FileDownload.SaveAsync(new MemoryStream(content), _folder.File("a"), counts.Add, CancellationToken.None, bufferSize: 4096);

        Assert.Equal([4096L, 8192L, 10_000L], counts);
    }

    [Fact]
    public async Task AnEmptyStream_IsAnEmptyFile_WithoutProgress()
    {
        var counts = new List<long>();

        var saved = await FileDownload.SaveAsync(new MemoryStream(), _folder.File("a"), counts.Add, CancellationToken.None, hash: true);

        Assert.Equal(0, saved.Bytes);
        Assert.Empty(counts);
        Assert.Equal(Convert.ToHexString(SHA256.HashData([])), saved.Sha256);
        Assert.Equal(0, new FileInfo(_folder.File("a")).Length);
    }

    [Fact]
    public async Task AStop_Throws_AndTheFileIsNotLeftOpen()
    {
        using var stop = new CancellationTokenSource();
        var path = _folder.File("a.part");

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            FileDownload.SaveAsync(new MemoryStream(Bytes(50_000)), path, done => stop.Cancel(), stop.Token, bufferSize: 4096));

        File.Delete(path); // would throw if the file were still open
        Assert.False(File.Exists(path));
    }

    [Fact]
    public async Task TheSaving_DoesNotGoBackToTheThreadThatStartedItForEveryPiece()
    {
        // a window starts a download and must not be called back on its thread for every piece (the loop reads, hashes and writes a megabyte at a time): a caller that wants its
        // own thread for the progress (a Progress<T>) gets it by itself. The source here really waits for every piece, so a loop that went back to the window would post to it each time.
        var context = new CountingContext();
        var previous = SynchronizationContext.Current;
        SynchronizationContext.SetSynchronizationContext(context);
        try
        {
            await FileDownload.SaveAsync(new SlowStream(Bytes(20_000)), _folder.File("a"), null, CancellationToken.None, hash: true, bufferSize: 1024);
        }
        finally
        {
            SynchronizationContext.SetSynchronizationContext(previous);
        }

        // twenty pieces were read; the one post that is left is this test's own await coming back
        Assert.True(context.Posts <= 1, $"{context.Posts} posts to the thread that started it");
    }

    private sealed class CountingContext : SynchronizationContext
    {
        public int Posts;

        public override void Post(SendOrPostCallback d, object? state)
        {
            Interlocked.Increment(ref Posts);
            base.Post(d, state);
        }
    }

    /// <summary>A source that is never ready at once: every read takes a moment, as the network does.</summary>
    private sealed class SlowStream(byte[] content) : Stream
    {
        private readonly MemoryStream _inner = new(content);

        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            await Task.Delay(1, cancellationToken).ConfigureAwait(false);
            return await _inner.ReadAsync(buffer, cancellationToken).ConfigureAwait(false);
        }

        public override int Read(byte[] buffer, int offset, int count) => _inner.Read(buffer, offset, count);

        public override bool CanRead => true;

        public override bool CanSeek => false;

        public override bool CanWrite => false;

        public override long Length => throw new NotSupportedException();

        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }

        public override void Flush() { }

        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

        public override void SetLength(long value) => throw new NotSupportedException();

        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }
}
