using System.Security.Cryptography;

namespace PhotoLiker.Shared
{
    /// <summary>What was saved: how many bytes, and their SHA-256 in upper case hexadecimal (null when it was not asked for).</summary>
    public sealed record SavedFile(long Bytes, string? Sha256)
    {
        /// <summary>Whether the SHA-256 is the one that is expected (hexadecimal, in either case).</summary>
        public bool Matches(string expectedSha256) => string.Equals(Sha256, expectedSha256, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Saving what a server sends (a model, an update, a component) to a file. Where it goes, how it is asked for, what is done when the size or the hash is wrong and how the
    /// person is told are the business of whoever downloads; the saving itself, with the count and the hash on the way, is here once.
    /// </summary>
    public static class FileDownload
    {
        /// <summary>
        /// Copies <paramref name="source"/> to the file (made new, or emptied), saying how many bytes it has so far after every piece. It is not made whole or nothing here: the caller
        /// downloads to a ".part" file, checks what came and moves it into place. It does not hold on to the thread it was started on (it is meant to be used by a window), so
        /// <paramref name="progress"/> may be called on another thread.
        /// </summary>
        /// <param name="hash">Work out the SHA-256 of what is saved while it is saved, which is cheaper than reading the file again.</param>
        public static async Task<SavedFile> SaveAsync(Stream source, string path, Action<long>? progress, CancellationToken cancellationToken, bool hash = false, int bufferSize = 1 << 20)
        {
            using var sha = hash ? IncrementalHash.CreateHash(HashAlgorithmName.SHA256) : null;
            long done = 0;
            await using (var target = File.Create(path))
            {
                var buffer = new byte[bufferSize];
                int read;
                while ((read = await source.ReadAsync(buffer, cancellationToken).ConfigureAwait(false)) > 0)
                {
                    sha?.AppendData(buffer, 0, read);
                    await target.WriteAsync(buffer.AsMemory(0, read), cancellationToken).ConfigureAwait(false);
                    done += read;
                    progress?.Invoke(done);
                }
            }

            return new SavedFile(done, sha is null ? null : Convert.ToHexString(sha.GetHashAndReset()));
        }
    }
}
