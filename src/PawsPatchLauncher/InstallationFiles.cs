using System.Diagnostics;
using System.Security.Cryptography;

namespace PawsPatchLauncher;

// Installation already runs on a worker. Avoid creating a worker and a large
// asynchronous stream buffer for every tiny asset. Bound disk concurrency and
// finish every check before allowing the caller to change files or commit.
internal static class InstallationFiles
{
    internal static IDisposable Measure(string phase) => new Phase(phase);

    private sealed class Phase(string name) : IDisposable
    {
        private readonly Stopwatch _watch = Stopwatch.StartNew();
        public void Dispose() => ActionJournal.Record("installation.phase", $"{name};ms={_watch.ElapsedMilliseconds};result=finished");
    }

    internal static async Task ForEachAsync<T>(string phase, IEnumerable<T> files,
        Func<T, CancellationToken, ValueTask> visit, CancellationToken ct)
    {
        var items = files.ToArray();
        var watch = Stopwatch.StartNew();
        var result = "failed";
        try
        {
            await Parallel.ForEachAsync(items, new ParallelOptions
            {
                MaxDegreeOfParallelism = 4, CancellationToken = ct
            }, visit).ConfigureAwait(false);
            result = "ok";
        }
        finally
        {
            // Static phase identifiers and numeric timings only; never paths,
            // URLs, account data or exception messages.
            ActionJournal.Record("installation.phase", $"{phase};files={items.Length};ms={watch.ElapsedMilliseconds};result={result}");
        }
    }

    internal static async Task<string> HashAsync(string path, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var stream = OpenRead(path);
        return await HashAsync(stream, ct).ConfigureAwait(false);
    }

    internal static FileStream OpenRead(string path)
    {
        var small = new FileInfo(path).Length <= 64 * 1024;
        return new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read,
            1, FileOptions.SequentialScan | (small ? FileOptions.None : FileOptions.Asynchronous));
    }

    internal static async Task<string> HashAsync(FileStream stream, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var small = stream.Length <= 64 * 1024;
        var hash = small ? SHA256.HashData(stream) : await SHA256.HashDataAsync(stream, ct).ConfigureAwait(false);
        ct.ThrowIfCancellationRequested();
        return Convert.ToHexString(hash);
    }
}
