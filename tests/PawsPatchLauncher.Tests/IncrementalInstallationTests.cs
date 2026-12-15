using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using PawsPatchLauncher;

internal static class IncrementalInstallationTests
{
    internal static async Task<int> RunAsync(string root)
    {
        var game = Path.Combine(root, "incremental-game"); Directory.CreateDirectory(game);
        await File.WriteAllTextAsync(Path.Combine(game, "original.txt"), "user original");
        var count = 0;
        void Check(bool ok, string why) { if (!ok) throw new Exception("Incremental install: " + why); count++; }
        async Task Fails(Func<Task> action, string why)
        {
            try { await action(); }
            catch (Exception e) when (e is IOException or InvalidDataException or OperationCanceledException) { count++; return; }
            throw new Exception("Incremental install: " + why);
        }
        async Task<(PackageRelease Package, string Zip)> Package(string version)
        {
            var manifest = new ModuleArchiveManifest { Id = "incremental", Version = version };
            var path = Path.Combine(root, "incremental-" + version + ".zip");
            using (var zip = ZipFile.Open(path, ZipArchiveMode.Create))
            {
                foreach (var (name, body) in new Dictionary<string, string> {
                    ["data/a.bin"] = version == "1" ? "AAA" : "BBB", ["data/b.bin"] = "unchanged",
                    ["original.txt"] = "managed", ["helper.exe"] = "nonexecuted fixture" })
                {
                    var bytes = Encoding.UTF8.GetBytes(body);
                    manifest.Files.Add(new() { Path = name, Size = bytes.Length, Sha256 = Convert.ToHexString(SHA256.HashData(bytes)) });
                    using var entry = zip.CreateEntry("payload/" + name).Open(); entry.Write(bytes);
                }
                using var writer = new StreamWriter(zip.CreateEntry("module.json").Open());
                writer.Write(JsonSerializer.Serialize(manifest, LauncherJsonContext.Default.ModuleArchiveManifest));
            }
            return (new() { Id = manifest.Id, Version = version, Priority = 10, Sha256 = await CryptoAndIO.Sha256Async(path) }, path);
        }
        var first = await Package("1"); var second = await Package("2");
        var installer = new ModuleInstaller(game);
        var one = await installer.PrepareAsync(first.Package, first.Zip);
        var initial = new Dictionary<string, InstalledModule> { [first.Package.Id] = one };
        await installer.ReconcileAsync(initial);
        var live = Path.Combine(game, "data/a.bin");
        var unchanged = Path.Combine(game, "data/b.bin");
        var cache = Path.Combine(game, ".pawpatch/packages/incremental/1/payload/data/b.bin");
        await File.WriteAllTextAsync(cache, "damaged!!");
        var metadata = await installer.ReadPreparedForApplyAsync(first.Package);
        await installer.ReconcileAsync(new Dictionary<string, InstalledModule> { [first.Package.Id] = metadata });
        Check((await installer.VerifyAsync()).Count == 0, "unused damaged cache affected an intact installation");
        await Fails(async () => { await installer.ReadPreparedAsync(first.Package); }, "explicit full check trusted damaged cache");
        await installer.PrepareAsync(first.Package, first.Zip, force: true);
        var protectedWrite = false;
        await installer.ReconcileAsync(initial, ensureGameClosed: () =>
        {
            try { using var write = File.Open(unchanged, FileMode.Open, FileAccess.Write, FileShare.ReadWrite); }
            catch (IOException) { protectedWrite = true; }
        });
        Check(protectedWrite, "verified unchanged file was writable during application");
        using (var write = File.Open(unchanged, FileMode.Open, FileAccess.Write, FileShare.ReadWrite))
            Check(write.CanWrite, "verification left a file locked after commit");
        var before = JsonSerializer.Serialize(installer.LoadState(), LauncherJsonContext.Default.InstallState);
        var two = await installer.PrepareAsync(second.Package, second.Zip);
        var desired = new Dictionary<string, InstalledModule> { [second.Package.Id] = await installer.ReadPreparedForApplyAsync(second.Package) };
        var bad = Path.Combine(game, ".pawpatch/packages/incremental/2/payload/data/a.bin");
        await File.WriteAllTextAsync(bad, "XXX");
        await Fails(() => installer.ReconcileAsync(desired), "used damaged cache was accepted");
        Check(!installer.IsPrepared(second.Package), "failed payload remained ready and could trap repeated installs");
        Check(await File.ReadAllTextAsync(live) == "AAA" && JsonSerializer.Serialize(installer.LoadState(), LauncherJsonContext.Default.InstallState) == before, "failed update lost old installation");
        using (var write = File.Open(unchanged, FileMode.Open, FileAccess.Write, FileShare.ReadWrite))
            Check(write.CanWrite, "verification left a file locked after rollback");
        // No force flag: the invalidated marker must make ordinary Apply repair it.
        await installer.PrepareAsync(second.Package, second.Zip);
        await installer.ReconcileAsync(desired);
        Check(await File.ReadAllTextAsync(live) == "BBB" && (await installer.VerifyAsync()).Count == 0, "ordinary retry did not repair the cache");
        File.Delete(bad);
        await installer.ReconcileAsync(initial);
        await Fails(() => installer.ReconcileAsync(desired), "missing used payload was accepted");
        Check(!installer.IsPrepared(second.Package) && await File.ReadAllTextAsync(live) == "AAA", "missing payload did not invalidate cache and roll back");
        await installer.PrepareAsync(second.Package, second.Zip);
        // Changing a directory must never reuse the identity of the old held file.
        var data = Path.Combine(game, "data"); var moved = Path.Combine(game, "moved-data"); var movedOk = false;
        try
        {
            await Fails(() => installer.ReconcileAsync(initial, ensureGameClosed: () =>
            {
                if (movedOk) return;
                Directory.Move(data, moved); movedOk = true; Directory.CreateDirectory(data);
                File.WriteAllText(Path.Combine(data, "a.bin"), "XXX");
                File.WriteAllText(Path.Combine(data, "b.bin"), "unchanged");
            }), "replaced directory escaped final identity/content verification");
        }
        finally
        {
            if (movedOk)
            {
                File.Delete(Path.Combine(data, "a.bin")); File.Delete(Path.Combine(data, "b.bin"));
                Directory.Delete(data); Directory.Move(moved, data);
            }
        }
        Check((await installer.VerifyAsync()).Count == 0, "directory-race fixture failed to recover");
        var original = installer.LoadState().Originals["original.txt"];
        var backup = Path.Combine(game, ".pawpatch/originals", original.BackupRelativePath!);
        await File.WriteAllTextAsync(backup, "bad backup");
        await Fails(() => installer.ReconcileAsync(new Dictionary<string, InstalledModule>()), "restoring corrupt original escaped final verification");
        Check(await File.ReadAllTextAsync(Path.Combine(game, "original.txt")) == "managed" && (await installer.VerifyAsync()).Count == 0, "failed original restoration did not roll back");
        await File.WriteAllTextAsync(backup, "user original");
        await installer.UninstallAsync();
        Check(await File.ReadAllTextAsync(Path.Combine(game, "original.txt")) == "user original", "uninstall lost the original");
        Console.WriteLine($"INCREMENTAL INSTALLATION PASS {count}: scoped locks, identities, deferred cache integrity, automatic retry, original restoration");
        return count;
    }
}
