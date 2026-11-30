using System.IO.Compression;
using System.Text.Json;
using PawsPatchLauncher;

internal static class RebornMaintenanceTests
{
    internal static async Task<int> RunAsync(string root)
    {
        var checks = 0;
        void Check(bool value, string why) { if (!value) throw new Exception("Reborn maintenance: " + why); checks++; }
        var fixture = Path.Combine(root, "reborn-maintenance"); Directory.CreateDirectory(fixture);
        var local = Path.Combine(fixture, "local"); var install = Path.Combine(fixture, "installed");
        var maintenance = new RebornMaintenance(local);
        async Task<(RebornBuild Build, string Zip)> Package(string channel)
        {
            var zip = Path.Combine(fixture, Guid.NewGuid() + ".zip");
            using (var z = ZipFile.Open(zip, ZipArchiveMode.Create))
                foreach (var (name, text) in new[] { ("KohanReborn.exe", "fixture; never execute"), ("data.pck", "stock data"), ("settings.json", "default settings") })
                { using var writer = new StreamWriter(z.CreateEntry(name).Open()); writer.Write(text); }
            return (new(Guid.NewGuid(), channel, "0.94.5", new FileInfo(zip).Length, await CryptoAndIO.Sha256Async(zip), "KohanReborn.exe", DateTimeOffset.UtcNow, new()), zip);
        }
        Task Install((RebornBuild Build, string Zip) item, RebornMaintenance? mode = null, Func<Task>? authorize = null, CancellationToken ct = default)
            => RebornInstall.InstallAsync(install, item.Build, item.Zip, authorize ?? (() => Task.CompletedTask), ct, mode ?? maintenance);
        string BuildDir(RebornBuild build) => Path.GetDirectoryName(RebornInstall.Executable(install, build))!;
        void Put(string path, string value) { Directory.CreateDirectory(Path.GetDirectoryName(path)!); File.WriteAllText(path, value); }
        string RecoveryFile(RebornBuild build, string path) => Directory.GetFiles(Path.Combine(RebornUserPaths.Recovery(build.Channel, local), build.Id.ToString("N")), Path.GetFileName(path), SearchOption.AllDirectories)
            .Single(p => p.EndsWith(path, StringComparison.OrdinalIgnoreCase));

        Check(RebornUserPaths.Diagnostics("beta", local) == Path.Combine(local, "KohanReborn", "Beta", "diagnostics"), "Beta known-folder path");
        Check(RebornUserPaths.Diagnostics("stable", local) == Path.Combine(local, "KohanReborn", "Stable", "diagnostics"), "Stable known-folder path must not use installation Release name");
        foreach (var channel in new[] { "beta", "stable" })
        {
            var start = RebornUserPaths.Launch(Path.Combine(fixture, "never-run.exe"), channel);
            Check(start.Environment["KOHAN_REBORN_CHANNEL"] == RebornUserPaths.ChannelName(channel) && !start.UseShellExecute, "channel launch environment");
        }
        var first = await Package("beta"); var stable = await Package("stable");
        await Install(first); await Install(stable);
        var old = BuildDir(first.Build); var profile = RebornUserPaths.Profile("beta", local);
        Put(Path.Combine(old, "user", "saves", "match.sav"), "save");
        Put(Path.Combine(old, "user", "replays", "match.rep"), "replay");
        Directory.CreateDirectory(Path.Combine(old, "user", "empty-profile-folder"));
        Put(Path.Combine(old, "data.pck"), "modified game data");
        Put(Path.Combine(old, "unknown.dat"), "unknown user bytes");
        File.WriteAllText(Path.Combine(old, "unknown.dat") + ":owner-note", "unknown named stream");
        Put(Path.Combine(profile, "settings", "player.json"), "channel settings");
        File.WriteAllText(Path.Combine(profile, "settings", "player.json") + ":owner-note", "profile named stream");
        Put(Path.Combine(profile, "recovered", "unrecognized-save.sav"), "unknown profile recovery");
        Directory.CreateDirectory(Path.Combine(profile, "empty-settings-folder"));
        var log = Path.Combine(old, "diagnostics", "0.94.5-run-0001.log"); Put(log, "old log");
        var date = new DateTime(2026, 11, 12, 12, 34, 56, DateTimeKind.Utc); File.SetLastWriteTimeUtc(log, date);
        var next = await Package("beta"); await Install(next);
        Check(!Directory.Exists(old) && Directory.Exists(BuildDir(next.Build)), "successful update retires the old build only after activation");
        Check(Directory.Exists(BuildDir(stable.Build)) && RebornInstall.Installed(install, "stable")?.Id == stable.Build.Id, "other channel changed");
        foreach (var (path, value) in new[] { ("user/saves/match.sav", "save"), ("user/replays/match.rep", "replay"), ("data.pck", "modified game data"), ("unknown.dat", "unknown user bytes"), ("settings.json", "default settings") })
            Check(File.ReadAllText(RecoveryFile(first.Build, Path.Combine("installation", path.Replace('/', Path.DirectorySeparatorChar)))) == value, "lost preserved installation data: " + path);
        Check(File.ReadAllText(RecoveryFile(first.Build, Path.Combine("profile", "settings", "player.json"))) == "channel settings", "channel profile not preserved in full");
        Check(File.ReadAllText(RecoveryFile(first.Build, Path.Combine("profile", "settings", "player.json")) + ":owner-note") == "profile named stream"
            && File.ReadAllText(RecoveryFile(first.Build, Path.Combine("installation", "unknown.dat")) + ":owner-note") == "unknown named stream", "Windows named streams lost from user data");
        Check(File.ReadAllText(RecoveryFile(first.Build, Path.Combine("profile", "recovered", "unrecognized-save.sav"))) == "unknown profile recovery", "unknown profile folder excluded from backup");
        var recoveryRoot = RebornUserPaths.Recovery("beta", local);
        Check(Directory.GetDirectories(recoveryRoot, "empty-profile-folder", SearchOption.AllDirectories).Length == 1
            && Directory.GetDirectories(recoveryRoot, "empty-settings-folder", SearchOption.AllDirectories).Length == 1, "empty profile folders lost");
        Check(!Directory.GetFiles(recoveryRoot, "KohanReborn.exe", SearchOption.AllDirectories).Any(), "unchanged owned payload retained unnecessarily");
        var legacy = Path.Combine(RebornUserPaths.Diagnostics("beta", local), "legacy", first.Build.Id.ToString("N"));
        var savedLog = Path.Combine(legacy, "installation", "diagnostics", Path.GetFileName(log));
        Check(File.ReadAllText(savedLog) == "old log" && File.GetLastWriteTimeUtc(savedLog) == date, "diagnostics name/date/content lost");
        using (var origin = JsonDocument.Parse(File.ReadAllText(Path.Combine(legacy, "origin.json"))))
            Check(origin.RootElement.GetProperty("Source").GetString() == Path.GetFullPath(old), "diagnostic provenance missing");

        var running = await Package("beta"); await Install(running, new(local, _ => true));
        Check(Directory.Exists(BuildDir(next.Build)) && RebornInstall.Installed(install, "beta")?.Id == running.Build.Id, "running build removed or update not activated");
        // A locked user profile must block removal, while keeping the successful new activation.
        var locked = await Package("beta");
        using (var lockedProfile = new FileStream(Path.Combine(profile, "settings", "player.json"), FileMode.Open, FileAccess.Read, FileShare.None))
            await Install(locked);
        Check(Directory.Exists(BuildDir(running.Build)) && RebornInstall.Installed(install, "beta")?.Id == locked.Build.Id, "profile-copy failure permitted deletion or failed the new install");
        var unknown = Path.Combine(RebornInstall.ChannelPath(install, "beta"), "builds", Guid.NewGuid().ToString("N"));
        Put(Path.Combine(unknown, "user.txt"), "unrelated directory");
        var final = await Package("beta"); await Install(final);
        Check(Directory.Exists(unknown), "unidentified GUID folder deleted");
        Check(!Directory.Exists(BuildDir(running.Build)) && !Directory.Exists(BuildDir(locked.Build)), "closed identified builds not retired on next update");
        Check(Directory.GetFiles(legacy, "*.log", SearchOption.AllDirectories).Length == 1 && File.ReadAllText(savedLog) == "old log", "legacy log duplicated/overwritten");

        // Pre-feature installation has no per-file ownership receipt: preserve all bytes, never guess which are user data.
        File.Delete(RebornMaintenance.ReceiptPath(RebornInstall.ChannelPath(install, "beta"), final.Build.Id));
        var migrated = await Package("beta"); await Install(migrated);
        Check(!Directory.Exists(BuildDir(final.Build)) && File.ReadAllText(RecoveryFile(final.Build, Path.Combine("installation", "KohanReborn.exe"))) == "fixture; never execute", "legacy unclassified payload lost");

        var rejected = await Package("beta");
        try { await Install(rejected, authorize: () => throw new AccountException("reborn_access_denied")); throw new Exception("Expected auth failure"); }
        catch (AccountException) { checks++; }
        Check(Directory.Exists(BuildDir(migrated.Build)) && RebornInstall.Installed(install, "beta")?.Id == migrated.Build.Id, "failed install cleaned the old build");
        try { await Install(rejected, ct: new CancellationToken(true)); throw new Exception("Expected cancellation"); }
        catch (OperationCanceledException) { checks++; }
        Check(Directory.Exists(BuildDir(migrated.Build)), "cancelled install cleaned the old build");

        // A nested reparse point is a hard stop, even if an old receipt identifies the build.
        var link = Path.Combine(BuildDir(migrated.Build), "outside-link"); var outside = Path.Combine(fixture, "outside"); Put(Path.Combine(outside, "keep.txt"), "external");
        using (RwdRelocatedPathsTests.Junction(link, outside))
        {
            var afterLink = await Package("beta"); await Install(afterLink);
            Check(Directory.Exists(BuildDir(migrated.Build)) && File.ReadAllText(Path.Combine(outside, "keep.txt")) == "external", "reparse path was traversed/deleted");
        }
        // Simulate an old build starting at the final retirement boundary, then retry cleanup.
        var retryRoot = Path.Combine(fixture, "retry-install"); var retryOld = await Package("beta"); var retryNew = await Package("beta");
        await RebornInstall.InstallAsync(retryRoot, retryOld.Build, retryOld.Zip, () => Task.CompletedTask, default, maintenance);
        var retryDir = Path.GetDirectoryName(RebornInstall.Executable(retryRoot, retryOld.Build))!;
        Put(Path.Combine(retryDir, "logs", "old-session.log"), "retry log");
        var probes = 0;
        await RebornInstall.InstallAsync(retryRoot, retryNew.Build, retryNew.Zip, () => Task.CompletedTask, default, new(local, _ => ++probes == 3));
        var retryLegacy = Path.Combine(RebornUserPaths.Diagnostics("beta", local), "legacy", retryOld.Build.Id.ToString("N"));
        Check(Directory.Exists(retryDir) && Directory.Exists(retryLegacy), "late running build not restored after verified preservation");
        var originBefore = File.ReadAllBytes(Path.Combine(retryLegacy, "origin.json"));
        var cleanupRetry = await maintenance.CleanupAsync(retryRoot, retryNew.Build, retryOld.Build, default);
        Check(!Directory.Exists(retryDir) && cleanupRetry.Removed.Contains(retryOld.Build.Id.ToString("N")), "retry of preserved retirement did not complete");
        Check(File.ReadAllBytes(Path.Combine(retryLegacy, "origin.json")).SequenceEqual(originBefore)
            && Directory.GetFiles(retryLegacy, "old-session.log", SearchOption.AllDirectories).Length == 1, "retry rewrote/duplicated legacy diagnostics");

        var blockedLocal = Path.Combine(fixture, "blocked-local");
        Put(Path.Combine(blockedLocal, "KohanReborn", "LauncherRecovery"), "not a backup directory");
        var blockedRoot = Path.Combine(fixture, "backup-failure-install"); var beforeFailure = await Package("beta"); var afterFailure = await Package("beta");
        var blockedMaintenance = new RebornMaintenance(blockedLocal);
        await RebornInstall.InstallAsync(blockedRoot, beforeFailure.Build, beforeFailure.Zip, () => Task.CompletedTask, default, blockedMaintenance);
        await RebornInstall.InstallAsync(blockedRoot, afterFailure.Build, afterFailure.Zip, () => Task.CompletedTask, default, blockedMaintenance);
        Check(Directory.Exists(Path.GetDirectoryName(RebornInstall.Executable(blockedRoot, beforeFailure.Build)))
            && RebornInstall.Installed(blockedRoot, "beta")?.Id == afterFailure.Build.Id, "failed backup creation allowed deletion or invalidated successful update");
        Console.WriteLine($"REBORN MAINTENANCE PASS {checks}: channel paths/env, verified preservation, logs/provenance, failure, running/unknown/link guards; G-only fixtures, no EXE launched");
        return checks;
    }
}
