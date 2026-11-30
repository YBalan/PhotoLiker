using System.Diagnostics;

namespace PhotoLiker.Search
{
    /// <summary>Passes the progress of a model download on as the progress of an indexing, a few times per second (the library of videos and the speech job download models too, and say it the same way).</summary>
    internal sealed class DownloadReporter(IProgress<IndexProgress>? progress) : IProgress<DownloadProgress>
    {
        private readonly Stopwatch _since = Stopwatch.StartNew();

        public void Report(DownloadProgress value)
        {
            if (progress is null || (_since.ElapsedMilliseconds < 250 && value.Done < value.Total))
                return;

            _since.Restart();
            var message = value.Total > 0
                ? string.Format(SearchLibStrings.DownloadingFormat, value.Name, value.Done >> 20, value.Total >> 20)
                : string.Format(SearchLibStrings.DownloadingNoTotalFormat, value.Name, value.Done >> 20);
            progress.Report(new IndexProgress(IndexPhase.DownloadingModels, message, (int)(value.Done >> 20), (int)(value.Total >> 20), 0, 0, 0, null));
        }
    }
}
