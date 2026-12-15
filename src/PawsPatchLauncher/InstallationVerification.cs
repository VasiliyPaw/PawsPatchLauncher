using System.Collections.Concurrent;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace PawsPatchLauncher;

// Exists for ONE reconciliation only. A matching file stays open without write
// or delete sharing until commit/rollback. This proves it cannot change between
// planning and final verification; no timestamp-based or persistent hash trust.
internal sealed class InstallationVerification : IDisposable
{
    private sealed record HeldFile(FileStream Stream, string Hash, Identity Identity);
    private readonly ConcurrentDictionary<string, HeldFile> _files = new(StringComparer.OrdinalIgnoreCase);
    private int _reused;
    private readonly record struct Identity(uint Volume, uint High, uint Low);

    internal async Task<bool> VerifyAndHoldAsync(string path, string expected, CancellationToken ct)
    {
        FileStream? stream = InstallationFiles.OpenRead(path);
        try
        {
            var actual = await InstallationFiles.HashAsync(stream, ct).ConfigureAwait(false);
            if (!actual.Equals(expected, StringComparison.OrdinalIgnoreCase)) return false;
            if (TryIdentity(stream.SafeFileHandle, out var identity)
                && _files.TryAdd(path, new(stream, actual, identity))) stream = null;
            return true;
        }
        finally { if (stream is not null) await stream.DisposeAsync().ConfigureAwait(false); }
    }

    internal bool CanReuse(string path, string expected)
    {
        // Executables and launch configuration retain the final byte check too.
        if (Path.GetExtension(path).ToLowerInvariant() is ".exe" or ".dll" or ".ini"
            || !_files.TryGetValue(path, out var held) || !held.Hash.Equals(expected, StringComparison.OrdinalIgnoreCase)) return false;
        // Bind to the actual live file, including ancestor renames/replacements.
        // Unsupported file identities simply fall back to another full hash.
        using var current = File.OpenHandle(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        if (!TryIdentity(current, out var identity) || held.Identity != identity) return false;
        Interlocked.Increment(ref _reused);
        return true;
    }

    public void Dispose()
    {
        foreach (var file in _files.Values) file.Stream.Dispose();
        ActionJournal.Record("installation.reuse", $"files={_files.Count};reused={_reused}");
        _files.Clear();
    }

    private static bool TryIdentity(SafeFileHandle handle, out Identity identity)
    {
        var ok = GetFileInformationByHandle(handle, out var info);
        identity = new(info.Volume, info.IndexHigh, info.IndexLow);
        return ok && (info.IndexHigh != 0 || info.IndexLow != 0);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct FileInformation
    {
        public uint Attributes;
        public System.Runtime.InteropServices.ComTypes.FILETIME Creation, Access, Write;
        public uint Volume, SizeHigh, SizeLow, Links, IndexHigh, IndexLow;
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetFileInformationByHandle(SafeFileHandle file, out FileInformation information);
}
