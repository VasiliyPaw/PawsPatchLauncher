using System.Diagnostics;
using System.Security.Cryptography;
using System.Text.Json;

namespace PawsPatchLauncher;

public static class RebornUserPaths
{
    public static string ChannelName(string channel) => channel switch
    { "beta" => "Beta", "stable" => "Stable", _ => throw new InvalidDataException("Invalid Reborn channel.") };

    public static string Profile(string channel, string? localApplicationData = null)
        => Path.Combine(localApplicationData ?? Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "KohanReborn", ChannelName(channel));

    public static string Diagnostics(string channel, string? localApplicationData = null)
        => Path.Combine(Profile(channel, localApplicationData), "diagnostics");

    public static string Recovery(string channel, string? localApplicationData = null)
        => Path.Combine(localApplicationData ?? Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "KohanReborn", "LauncherRecovery", ChannelName(channel));

    public static ProcessStartInfo Launch(string executable, string channel)
    {
        var start = new ProcessStartInfo(executable) { WorkingDirectory = Path.GetDirectoryName(executable)!, UseShellExecute = false };
        start.Environment["KOHAN_REBORN_CHANNEL"] = ChannelName(channel);
        return start;
    }
}

public sealed record RebornInstalledFile(string Path, long Size, string Sha256, DateTime LastWriteUtc, DateTime CreationUtc);
public sealed record RebornInstallReceipt(RebornBuild Build, RebornInstalledFile[] Files);
public sealed record RebornCleanupResult(List<string> Removed, Dictionary<string, string> Kept);

/// <summary>Retires only identified installations, after preserving and verifying user data.</summary>
public sealed class RebornMaintenance(string? localApplicationData = null, Func<string, bool>? isRunning = null)
{
    public static string ReceiptPath(string channelPath, Guid id) => Path.Combine(channelPath, ".receipts", id.ToString("N") + ".json");

    internal static RebornInstalledFile[] Inventory(string root, Func<string, bool>? exclude = null)
    {
        RemovalSafety.CheckNoLinks(root);
        if (!Directory.Exists(root)) return [];
        var files = new List<RebornInstalledFile>(); var pending = new Stack<string>(); pending.Push(root);
        while (pending.TryPop(out var folder))
            foreach (var path in Directory.EnumerateFileSystemEntries(folder))
            {
                RemovalSafety.CheckNoLinks(path);
                var name = Path.GetRelativePath(root, path);
                if (exclude?.Invoke(name) == true) continue;
                if (Directory.Exists(path)) pending.Push(path);
                else
                {
                    using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
                    files.Add(new(name, file.Length, Convert.ToHexString(SHA256.HashData(file)), File.GetLastWriteTimeUtc(path), File.GetCreationTimeUtc(path)));
                }
            }
        return files.OrderBy(f => f.Path, StringComparer.OrdinalIgnoreCase).ToArray();
    }

    internal static bool SameFiles(RebornInstalledFile[] a, RebornInstalledFile[] b)
        => a.Length == b.Length && a.Zip(b).All(pair => pair.First.Path.Equals(pair.Second.Path, StringComparison.OrdinalIgnoreCase)
            && pair.First.Size == pair.Second.Size && pair.First.Sha256 == pair.Second.Sha256 && pair.First.LastWriteUtc == pair.Second.LastWriteUtc && pair.First.CreationUtc == pair.Second.CreationUtc);

    private static bool ProfileFile(string path)
    {
        var parts = path.Replace('\\', '/').Split('/');
        return parts.Any(p => new[] { "user", "userdata", "user_data", "profile", "profiles", "saves", "savegames", "replays", "diagnostics", "logs" }.Contains(p, StringComparer.OrdinalIgnoreCase))
            || (parts.Length == 1 && new[] { ".ini", ".cfg", ".json", ".sav", ".replay", ".log" }.Contains(Path.GetExtension(path), StringComparer.OrdinalIgnoreCase));
    }
    private static bool DiagnosticFile(string path) => path.Replace('\\', '/').Split('/').Any(p => p.Equals("diagnostics", StringComparison.OrdinalIgnoreCase) || p.Equals("logs", StringComparison.OrdinalIgnoreCase))
        || new[] { ".log", ".dmp" }.Contains(Path.GetExtension(path), StringComparer.OrdinalIgnoreCase);
    private static bool ArchiveArea(string path)
    {
        var parts = path.Replace('\\', '/').Split('/');
        return parts.Length > 1 && parts[0].Equals("diagnostics", StringComparison.OrdinalIgnoreCase) && parts[1].Equals("legacy", StringComparison.OrdinalIgnoreCase);
    }

    private static bool Running(string directory, string? original = null)
    {
        var prefix = Path.GetFullPath(directory).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
        var names = Directory.EnumerateFiles(directory, "*.exe", SearchOption.TopDirectoryOnly)
            .Select(Path.GetFileNameWithoutExtension).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var process in Process.GetProcesses())
            using (process)
            {
                try
                {
                    if (!names.Contains(process.ProcessName)) continue;
                    var executable = process.MainModule?.FileName;
                    if (executable is null || Path.GetFullPath(executable).StartsWith(prefix, StringComparison.OrdinalIgnoreCase)
                        || (original is not null && Path.GetFullPath(executable).StartsWith(Path.GetFullPath(original).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))) return true;
                }
                catch (Exception e) when (e is System.ComponentModel.Win32Exception or InvalidOperationException or NotSupportedException)
                { return true; } // An ambiguous matching process must never authorize removal.
            }
        return false;
    }

    private static void DeleteVerifiedTree(string root, RebornInstalledFile[] files)
    {
        // Never recursively delete an unknown file that appeared after preservation.
        foreach (var expected in files)
        {
            var path = CryptoAndIO.SafeChildPath(root, expected.Path); RemovalSafety.CheckNoLinks(path);
            using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete);
            if (file.Length != expected.Size || Convert.ToHexString(SHA256.HashData(file)) != expected.Sha256
                || File.GetLastWriteTimeUtc(path) != expected.LastWriteUtc || File.GetCreationTimeUtc(path) != expected.CreationUtc)
                throw new IOException("Retiring file changed; preserve it.");
            File.Delete(path);
        }
        var directories = new List<string>(); var pending = new Stack<string>(); pending.Push(root);
        while (pending.TryPop(out var folder))
            foreach (var child in Directory.EnumerateDirectories(folder))
            { RemovalSafety.CheckNoLinks(child); directories.Add(child); pending.Push(child); }
        foreach (var directory in directories.OrderByDescending(p => p.Length)) Directory.Delete(directory, false);
        Directory.Delete(root, false);
    }

    private static Task CopyVerified(string source, string destination, RebornInstalledFile[] files, CancellationToken ct, bool copyDirectories = false, Func<string, bool>? exclude = null)
    {
        RemovalSafety.CheckNoLinks(destination); Directory.CreateDirectory(destination);
        foreach (var file in files)
        {
            ct.ThrowIfCancellationRequested();
            var from = CryptoAndIO.SafeChildPath(source, file.Path); var to = CryptoAndIO.SafeChildPath(destination, file.Path);
            RemovalSafety.CheckNoLinks(from); RemovalSafety.CheckNoLinks(to);
            Directory.CreateDirectory(Path.GetDirectoryName(to)!);
            // Windows file copying also retains named streams/attributes; copying only
            // the default data stream would lose unknown user file metadata.
            File.Copy(from, to, overwrite:false);
            File.SetLastWriteTimeUtc(to, file.LastWriteUtc);
            File.SetCreationTimeUtc(to, file.CreationUtc);
        }
        if (copyDirectories && Directory.Exists(source))
        {
            var pending = new Stack<string>(); pending.Push(source);
            while (pending.TryPop(out var folder))
                foreach (var directory in Directory.EnumerateDirectories(folder))
                {
                    RemovalSafety.CheckNoLinks(directory); var relative = Path.GetRelativePath(source, directory);
                    if (exclude?.Invoke(relative) == true) continue;
                    var target = CryptoAndIO.SafeChildPath(destination, relative); RemovalSafety.CheckNoLinks(target);
                    Directory.CreateDirectory(target); pending.Push(directory);
                }
        }
        if (!SameFiles(files, Inventory(destination))) throw new IOException("Reborn preservation verification failed.");
        return Task.CompletedTask;
    }

    public async Task<RebornCleanupResult> CleanupAsync(string root, RebornBuild active, RebornBuild? previous, CancellationToken ct)
    {
        var result = new RebornCleanupResult([], new(StringComparer.OrdinalIgnoreCase));
        try
        {
            var channel = RebornInstall.ChannelPath(root, active.Channel); var builds = Path.Combine(channel, "builds");
            RemovalSafety.CheckNoLinks(builds);
            if (!Directory.Exists(builds)) return result;
            foreach (var candidate in Directory.EnumerateDirectories(builds))
            {
                if (ct.IsCancellationRequested) break;
                var idText = Path.GetFileName(candidate);
                if (!Guid.TryParseExact(idText, "N", out var id) || id == active.Id) continue;
                var handles = new List<FileStream>(); string? retiring = null;
                try
                {
                    RemovalSafety.CheckNoLinks(candidate);
                    var receiptPath = ReceiptPath(channel, id); RemovalSafety.CheckNoLinks(receiptPath);
                    RebornInstallReceipt? receipt = null;
                    if (File.Exists(receiptPath))
                    {
                        if (new FileInfo(receiptPath).Length > 32 * 1024 * 1024) throw new IOException("Oversized installation receipt.");
                        receipt = JsonSerializer.Deserialize<RebornInstallReceipt>(File.ReadAllText(receiptPath));
                    }
                    if (receipt is not null && receipt.Build is null) throw new IOException("Invalid installation receipt.");
                    var old = receipt?.Build ?? (previous?.Id == id ? previous : null);
                    if (old is null) throw new IOException("Unidentified directory; preserved.");
                    RebornBuild.Validate(old);
                    if (old.Id != id || old.Channel != active.Channel) throw new IOException("Wrong installation identity.");
                    if (isRunning?.Invoke(candidate) ?? Running(candidate)) throw new IOException("Build is running or its process is ambiguous.");
                    var files = Inventory(candidate);
                    // Deny writes while copying/verifying. Allow rename/delete of our verified retiring tree.
                    foreach (var file in files)
                        handles.Add(new(CryptoAndIO.SafeChildPath(candidate, file.Path), FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete));
                    var original = (receipt?.Files ?? []).ToDictionary(f => f.Path, StringComparer.OrdinalIgnoreCase);
                    var preserve = files.Where(f => ProfileFile(f.Path) || !original.TryGetValue(f.Path, out var baseline)
                        || baseline.Size != f.Size || baseline.Sha256 != f.Sha256 || baseline.LastWriteUtc != f.LastWriteUtc).ToArray();
                    var profile = RebornUserPaths.Profile(active.Channel, localApplicationData);
                    RemovalSafety.CheckNoLinks(profile);
                    // Never let an install root nested in the user profile create recursive backups.
                    var fullCandidate = Path.GetFullPath(candidate) + Path.DirectorySeparatorChar;
                    var fullProfile = Path.GetFullPath(profile).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
                    if (fullProfile.StartsWith(fullCandidate, StringComparison.OrdinalIgnoreCase) || fullCandidate.StartsWith(fullProfile, StringComparison.OrdinalIgnoreCase))
                        throw new IOException("Overlapping Reborn installation and user profile.");
                    var profileFiles = Inventory(profile, ArchiveArea);
                    foreach (var file in profileFiles)
                        handles.Add(new(CryptoAndIO.SafeChildPath(profile, file.Path), FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete));
                    var recovery = Path.Combine(RebornUserPaths.Recovery(active.Channel, localApplicationData), idText, Guid.NewGuid().ToString("N"));
                    await CopyVerified(candidate, Path.Combine(recovery, "installation"), preserve, ct, copyDirectories:true);
                    await CopyVerified(profile, Path.Combine(recovery, "profile"), profileFiles, ct, copyDirectories:true, exclude:ArchiveArea);
                    var logs = files.Where(f => DiagnosticFile(f.Path)).ToArray();
                    var legacy = Path.Combine(RebornUserPaths.Diagnostics(active.Channel, localApplicationData), "legacy", idText);
                    RemovalSafety.CheckNoLinks(legacy);
                    if (Directory.Exists(legacy))
                    {
                        if (!SameFiles(logs, Inventory(Path.Combine(legacy, "installation")))) throw new IOException("Legacy diagnostics changed; preserve old installation.");
                        var originPath = Path.Combine(legacy, "origin.json"); RemovalSafety.CheckNoLinks(originPath);
                        var origin = JsonSerializer.Deserialize<LegacyOrigin>(File.ReadAllText(originPath));
                        if (origin?.Build is null || origin.Build.Id != id || origin.Source != Path.GetFullPath(candidate) || origin.Build.Channel != active.Channel)
                            throw new IOException("Unrelated legacy diagnostics directory.");
                    }
                    else
                    {
                        var staging = legacy + ".preserving-" + Guid.NewGuid().ToString("N");
                        await CopyVerified(candidate, Path.Combine(staging, "installation"), logs, ct);
                        await CryptoAndIO.AtomicWriteTextAsync(Path.Combine(staging, "origin.json"), JsonSerializer.Serialize(new LegacyOrigin(old, Path.GetFullPath(candidate), logs)), ct);
                        Directory.Move(staging, legacy); // Published once per build; never overwrite existing diagnostics.
                    }
                    await CryptoAndIO.AtomicWriteTextAsync(Path.Combine(recovery, "preservation.json"), JsonSerializer.Serialize(new
                    { build = old, source = Path.GetFullPath(candidate), sourceProfile = profile, files = preserve, profileFiles, profileExclusions = new[] { "diagnostics/legacy (already preserved separately)" }, legacy, complete = true }), ct);
                    if (!SameFiles(files, Inventory(candidate)) || !SameFiles(profileFiles, Inventory(profile, ArchiveArea)))
                        throw new IOException("User data changed during preservation.");
                    // Activation must still point at the verified new build immediately before retirement.
                    if (RebornInstall.Installed(root, active.Channel)?.Id != active.Id || (isRunning?.Invoke(candidate) ?? Running(candidate)))
                        throw new IOException("Active installation changed or old build started.");
                    ct.ThrowIfCancellationRequested();
                    // Windows can deny renaming a parent while descendant handles are held.
                    // Recheck the whole snapshot after rename and every file again before deletion.
                    foreach (var handle in handles) handle.Dispose(); handles.Clear();
                    retiring = Path.Combine(channel, ".retiring-" + idText + "-" + Guid.NewGuid().ToString("N"));
                    RemovalSafety.CheckNoLinks(retiring); Directory.Move(candidate, retiring);
                    if (!SameFiles(files, Inventory(retiring))) throw new IOException("Retiring directory changed.");
                    if (isRunning?.Invoke(retiring) ?? Running(retiring, candidate)) throw new IOException("Old build started during retirement.");
                    DeleteVerifiedTree(retiring, files); retiring = null; result.Removed.Add(idText);
                }
                catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException or InvalidDataException or ArgumentException or OperationCanceledException)
                {
                    result.Kept[idText] = error.ToString();
                    // If retirement failed, keep the old named build accessible whenever possible.
                    if (retiring is not null && Directory.Exists(retiring) && !Directory.Exists(candidate))
                        try { RemovalSafety.CheckNoLinks(retiring); Directory.Move(retiring, candidate); } catch (IOException) { }
                }
                finally { foreach (var handle in handles) handle.Dispose(); }
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidDataException)
        { result.Kept["channel"] = e.Message; }
        return result;
    }

    private sealed record LegacyOrigin(RebornBuild Build, string Source, RebornInstalledFile[] Files);
}
