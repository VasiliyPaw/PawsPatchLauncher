using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using PawsPatchLauncher;

internal static class PackageReuseTests
{
    private static void Check(bool success, string description)
    {
        if (!success) throw new InvalidOperationException(description);
    }

    private static string Hash(byte[] bytes) => Convert.ToHexString(SHA256.HashData(bytes));

    private static async Task<PackageRelease> PackageAsync(string path, string version) => new()
    {
        Id = "reuse-fixture", Version = version, Priority = 100, Size = new FileInfo(path).Length,
        Sha256 = await CryptoAndIO.Sha256Async(path, CancellationToken.None)
    };

    private static void MakeArchive(string path, ModuleArchiveManifest manifest, Dictionary<string, byte[]> files)
    {
        using var archive = ZipFile.Open(path, ZipArchiveMode.Create);
        using (var stream = archive.CreateEntry("module.json").Open())
            JsonSerializer.Serialize(stream, manifest, LauncherJsonContext.Default.ModuleArchiveManifest);
        foreach (var (name, bytes) in files)
        {
            using var stream = archive.CreateEntry("payload/" + name, CompressionLevel.NoCompression).Open();
            stream.Write(bytes);
        }
    }

    public static async Task<int> RunAsync(string root)
    {
        var fixture = Path.Combine(root, "package-reuse-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(fixture);
        var retained = Enumerable.Range(0, 32768).Select(i => (byte)(i % 251)).ToArray();
        var old = new Dictionary<string, byte[]> { ["same.bin"] = retained, ["changed.txt"] = Encoding.UTF8.GetBytes("before"),
            ["removed.txt"] = Encoding.UTF8.GetBytes("remove") };
        var next = new Dictionary<string, byte[]> { ["same.bin"] = retained, ["changed.txt"] = Encoding.UTF8.GetBytes("after") };
        ModuleArchiveManifest Manifest(string version, Dictionary<string, byte[]> files, List<string> removed)
            => new() { Id = "reuse-fixture", Version = version, Remove = removed,
                Files = files.Select(pair => new ModuleFile { Path = pair.Key, Size = pair.Value.Length, Sha256 = Hash(pair.Value) }).ToList() };
        var from = Path.Combine(fixture, "from.zip");
        var to = Path.Combine(fixture, "to.zip");
        var patch = Path.Combine(fixture, "patch.zip");
        var recipePath = Path.Combine(fixture, "recipe.json");
        MakeArchive(from, Manifest("1.0", old, []), old);
        var target = Manifest("1.1", next, ["removed.txt"]);
        MakeArchive(to, target, next);
        MakeArchive(patch, target, new() { ["changed.txt"] = next["changed.txt"] });
        var sourcePackage = await PackageAsync(from, "1.0");
        var targetPackage = await PackageAsync(to, "1.1");
        targetPackage.ReuseRecipe = new()
        {
            SourceVersion = sourcePackage.Version, SourceSize = sourcePackage.Size, SourceSha256 = sourcePackage.Sha256,
            Size = new FileInfo(patch).Length, Sha256 = await CryptoAndIO.Sha256Async(patch, CancellationToken.None),
            Urls = [patch]
        };
        await File.WriteAllTextAsync(recipePath, JsonSerializer.Serialize(targetPackage));
        await RunPublishedAsync(fixture, recipePath, from, patch);
        var game = Path.Combine(fixture, "installed");
        Directory.CreateDirectory(game);
        var installer = new ModuleInstaller(game);
        var previous = await installer.PrepareAsync(sourcePackage, from);
        await installer.ReconcileAsync(new Dictionary<string, InstalledModule> { [sourcePackage.Id] = previous });
        var updated = await installer.PrepareReusedAsync(targetPackage, patch, null);
        await installer.ReconcileAsync(new Dictionary<string, InstalledModule> { [targetPackage.Id] = updated });
        Check(File.ReadAllText(Path.Combine(game, "changed.txt")) == "after", "Changed file was not applied");
        Check(!File.Exists(Path.Combine(game, "removed.txt")), "Obsolete file was not removed");
        Check(installer.IsPrepared(sourcePackage), "Source cache was modified");

        var corruptGame = Path.Combine(fixture, "corrupt");
        Directory.CreateDirectory(corruptGame);
        var corrupt = new ModuleInstaller(corruptGame);
        await corrupt.PrepareAsync(sourcePackage, from);
        File.WriteAllBytes(Path.Combine(corruptGame, ".pawpatch", "packages", sourcePackage.Id, "1.0", "payload", "same.bin"), new byte[retained.Length]);
        try
        {
            await corrupt.PrepareReusedAsync(targetPackage, patch, null);
            throw new InvalidOperationException("Bad source bytes were accepted");
        }
        catch (InvalidDataException) { }
        Check(!corrupt.IsPrepared(targetPackage), "An invalid target cache was committed");
        await corrupt.PrepareReusedAsync(targetPackage, patch, from);
        Check(corrupt.IsPrepared(targetPackage), "Retry with the verified source archive failed");
        Console.WriteLine("PACKAGE REUSE PASS cached ZIP, extracted files, install/removal, corruption and retry");
        return 6;
    }

    public static async Task RunPublishedAsync(string root, string recipePath, string from, string patchFile)
    {
        var target = JsonSerializer.Deserialize<PackageRelease>(await File.ReadAllTextAsync(recipePath),
            new JsonSerializerOptions(JsonSerializerDefaults.Web))
            ?? throw new InvalidDataException("Missing package descriptor");
        var (source, _) = target.ReuseRecipe?.Resolve(target) ?? throw new InvalidDataException("Missing reuse recipe");
        var zipGame = Path.Combine(root, "archive");
        var preparedGame = Path.Combine(root, "prepared");
        Directory.CreateDirectory(zipGame);
        Directory.CreateDirectory(preparedGame);
        var zipInstaller = new ModuleInstaller(zipGame);
        var preparedInstaller = new ModuleInstaller(preparedGame);
        var fromZip = await zipInstaller.PrepareReusedAsync(target, patchFile, from);
        await preparedInstaller.PrepareAsync(source, from);
        var fromPrepared = await preparedInstaller.PrepareReusedAsync(target, patchFile, null);
        const StringComparison comparison = StringComparison.OrdinalIgnoreCase;
        Check(fromZip.ArchiveSha256.Equals(target.Sha256, comparison) && fromPrepared.ArchiveSha256.Equals(target.Sha256, comparison),
            "The prepared caches must use the same release identity");
        Check(fromPrepared.Files.Count == fromZip.Files.Count && fromPrepared.Remove.SequenceEqual(fromZip.Remove), "Different package manifests");
        Check(zipInstaller.IsPrepared(target) && preparedInstaller.IsPrepared(target), "Target is not ready for offline apply");
        Console.WriteLine($"PACKAGE REUSE VERIFIED {target.Id} files={fromZip.Files.Count} removed={fromZip.Remove.Count} transfer={new FileInfo(patchFile).Length} full={target.Size}");
    }
}
