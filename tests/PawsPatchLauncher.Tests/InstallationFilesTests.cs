using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;
using PawsPatchLauncher;

internal static class InstallationFilesTests
{
    internal static async Task<int> RunAsync(string root)
    {
        var game = Path.Combine(root, "integrity-game");
        Directory.CreateDirectory(game);
        var original = Path.Combine(game, "original.bin");
        await File.WriteAllTextAsync(original, "user original");
        var count = 0;
        void Check(bool ok, string why) { if (!ok) throw new Exception("Installation files: " + why); count++; }
        async Task Fails(Func<Task> action, string why)
        {
            try { await action(); }
            catch (Exception e) when (e is IOException or InvalidDataException or OperationCanceledException) { count++; return; }
            throw new Exception("Installation files: " + why);
        }
        async Task<(PackageRelease Package, string Zip)> Package(string version)
        {
            var manifest = new ModuleArchiveManifest { Id = "io-integrity", Version = version };
            var zipPath = Path.Combine(root, version + ".zip");
            using (var zip = ZipFile.Open(zipPath, ZipArchiveMode.Create))
            {
                foreach (var path in Enumerable.Range(0, 96).Select(i => $"data/fixture/{i:D3}.bin").Append("original.bin").Append("data/large.bin"))
                {
                    var bytes = new byte[path.EndsWith("large.bin") ? 2 * 1024 * 1024 : 512];
                    Array.Fill(bytes, (byte)version[0]);
                    manifest.Files.Add(new() { Path = path, Size = bytes.Length, Sha256 = Convert.ToHexString(SHA256.HashData(bytes)) });
                    using var entry = zip.CreateEntry("payload/" + path).Open(); entry.Write(bytes);
                }
                using var writer = new StreamWriter(zip.CreateEntry("module.json").Open());
                writer.Write(JsonSerializer.Serialize(manifest, LauncherJsonContext.Default.ModuleArchiveManifest));
            }
            return (new() { Id = manifest.Id, Version = version, Priority = 10, Sha256 = await CryptoAndIO.Sha256Async(zipPath) }, zipPath);
        }
        var installer = new ModuleInstaller(game);
        var first = await Package("1"); var second = await Package("2");
        var one = await installer.PrepareAsync(first.Package, first.Zip);
        var modules = new Dictionary<string, InstalledModule> { [first.Package.Id] = one };
        await installer.ReconcileAsync(modules);
        Check((await installer.VerifyAsync()).Count == 0, "first install failed");
        var live = Path.Combine(game, "data/fixture/002.bin");
        var timestamp = File.GetLastWriteTimeUtc(live);
        var wrong = new byte[512]; Array.Fill(wrong, (byte)'X');
        await File.WriteAllBytesAsync(live, wrong); File.SetLastWriteTimeUtc(live, timestamp);
        Check((await installer.VerifyAsync()).Any(e => e.EndsWith("002.bin")), "same-size/same-time corruption was trusted");
        await installer.ReconcileAsync(modules);
        Check((await installer.VerifyAsync()).Count == 0, "changed file was not repaired");
        File.Delete(live);
        Check((await installer.VerifyAsync()).Any(e => e.StartsWith("Missing:")), "missing live file was trusted");
        await installer.ReconcileAsync(modules);
        var cache = Path.Combine(game, ".pawpatch/packages/io-integrity/1/payload/data/fixture/002.bin");
        timestamp = File.GetLastWriteTimeUtc(cache);
        await File.WriteAllBytesAsync(cache, wrong); File.SetLastWriteTimeUtc(cache, timestamp);
        await Fails(async () => { await installer.ReadPreparedAsync(first.Package); }, "same-size/same-time corrupt cache accepted");
        one = await installer.PrepareAsync(first.Package, first.Zip, force: true);
        Check((await installer.ReadPreparedAsync(first.Package)).Files.Count == one.Files.Count, "repair did not reverify cache");
        File.Delete(cache);
        await Fails(async () => { await installer.ReadPreparedAsync(first.Package); }, "missing cache file accepted");
        await installer.PrepareAsync(first.Package, first.Zip, force: true);
        var two = await installer.PrepareAsync(second.Package, second.Zip);
        var update = new Dictionary<string, InstalledModule> { [second.Package.Id] = two };
        var before = JsonSerializer.Serialize(installer.LoadState(), LauncherJsonContext.Default.InstallState);
        using (var cancellation = new CancellationTokenSource())
        {
            var calls = 0;
            await Fails(() => installer.ReconcileAsync(update, cancellation.Token, ensureGameClosed: () => { if (++calls == 5) cancellation.Cancel(); }), "cancelled transaction succeeded");
        }
        Check(JsonSerializer.Serialize(installer.LoadState(), LauncherJsonContext.Default.InstallState) == before, "cancelled transaction changed state");
        Check((await installer.VerifyAsync()).Count == 0, "cancelled transaction failed to restore bytes");
        var badSource = Path.Combine(game, ".pawpatch/packages/io-integrity/2/payload/data/fixture/002.bin");
        await File.WriteAllBytesAsync(badSource, wrong);
        await Fails(() => installer.ReconcileAsync(update), "damaged copied source passed final verification");
        Check(JsonSerializer.Serialize(installer.LoadState(), LauncherJsonContext.Default.InstallState) == before, "failed verification committed new state");
        Check((await installer.VerifyAsync()).Count == 0, "failed verification did not roll back");
        await installer.PrepareAsync(second.Package, second.Zip, force: true);
        await installer.ReconcileAsync(update);
        Check(installer.LoadState().Modules[first.Package.Id].Version == "2" && (await installer.VerifyAsync()).Count == 0, "update failed");
        await new PatchRecovery(game).RollbackAsync(installer.LoadState());
        Check(installer.LoadState().Modules[first.Package.Id].Version == "1" && (await installer.VerifyAsync()).Count == 0, "rollback failed");
        using (var cancellation = new CancellationTokenSource())
        {
            cancellation.Cancel();
            await Fails(async () => { await installer.ReadPreparedAsync(first.Package, cancellation.Token); }, "pre-cancelled preparation succeeded");
        }
        await installer.UninstallAsync();
        Check(await File.ReadAllTextAsync(original) == "user original", "uninstall lost original bytes");
        Check(!File.Exists(live), "uninstall retained managed asset");
        Console.WriteLine($"INSTALLATION FILES PASS {count}: hashes, missing files, cancelled transaction, verification failure, rollback, originals");
        return count;
    }
}
