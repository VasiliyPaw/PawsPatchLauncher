using System.IO.Compression;

namespace PawsPatchLauncher;

public sealed partial class ModuleInstaller
{
    public Task<InstalledModule> PrepareReusedAsync(PackageRelease target, string patchArchive,
        string? sourceArchive, CancellationToken cancellationToken = default)
        => Task.Run(() => PrepareReusedCoreAsync(target, patchArchive, sourceArchive, cancellationToken), cancellationToken);

    private async Task<InstalledModule> PrepareReusedCoreAsync(PackageRelease target, string patchArchive,
        string? sourceArchive, CancellationToken ct)
    {
        if (PawComponentsTestPolicy.Enabled) PawTestPalette.RequireTestGame(_gameRoot);
        var (source, patch) = target.ReuseRecipe?.Resolve(target)
            ?? throw new InvalidDataException("Invalid package reuse recipe.");
        if (IsPrepared(target)) return await ReadPreparedAsync(target, ct);
        await CheckReuseArchiveAsync(patchArchive, patch, ct);
        var sourcePayload = CryptoAndIO.SafeChildPath(_packageRoot, $"{source.Id}/{source.Version}/payload");
        if (sourceArchive is not null) await CheckReuseArchiveAsync(sourceArchive, source, ct);
        else if (!IsPrepared(source)) throw new FileNotFoundException("Missing local source for " + target.Id);

        var directory = CryptoAndIO.SafeChildPath(_packageRoot, $"{target.Id}/{target.Version}");
        var staging = CryptoAndIO.SafeChildPath(_packageRoot, $"{target.Id}/.reuse-{Guid.NewGuid():N}");
        RemovalSafety.CheckNoLinks(directory);
        RemovalSafety.CheckNoLinks(staging);
        Directory.CreateDirectory(staging);
        try
        {
            CryptoAndIO.ExtractZipSafely(patchArchive, staging);
            var manifest = await ReadPackageManifestAsync(target, staging, ct);
            var payload = Path.Combine(staging, "payload");
            using var archive = sourceArchive is null ? null : ZipFile.OpenRead(sourceArchive);
            var entries = archive?.Entries.Where(entry => entry.Name.Length != 0)
                .ToDictionary(entry => entry.FullName, StringComparer.OrdinalIgnoreCase);
            foreach (var file in manifest.Files)
            {
                ct.ThrowIfCancellationRequested();
                var name = CryptoAndIO.NormalizeRelativePath(file.Path);
                var output = CryptoAndIO.SafeChildPath(payload, name);
                if (File.Exists(output)) continue;
                Directory.CreateDirectory(Path.GetDirectoryName(output)!);
                if (entries is not null)
                {
                    if (!entries.TryGetValue("payload/" + name.Replace('\\', '/'), out var entry) || entry.Length != file.Size)
                        throw new InvalidDataException("Missing reusable file: " + name);
                    await using var input = entry.Open();
                    await using var destination = new FileStream(output, FileMode.CreateNew, FileAccess.Write, FileShare.None);
                    await input.CopyToAsync(destination, ct);
                }
                else
                {
                    var input = CryptoAndIO.SafeChildPath(sourcePayload, name);
                    RemovalSafety.CheckNoLinks(input);
                    if (!File.Exists(input) || new FileInfo(input).Length != file.Size)
                        throw new InvalidDataException("Missing reusable file: " + name);
                    File.Copy(input, output);
                }
            }
            var verified = await VerifyPreparedAsync(target, staging, patchArchive, ct);
            ct.ThrowIfCancellationRequested();
            try { Directory.Move(staging, directory); }
            catch (IOException) when (IsPrepared(target))
            {
                return await ReadPreparedAsync(target, ct);
            }
            return verified;
        }
        finally
        {
            RemovalSafety.CheckNoLinks(staging);
            if (Directory.Exists(staging)) Directory.Delete(staging, recursive: true);
        }
    }

    private static async Task CheckReuseArchiveAsync(string path, PackageRelease package, CancellationToken ct)
    {
        RemovalSafety.CheckNoLinks(path);
        if (!File.Exists(path) || new FileInfo(path).Length != package.Size
            || !string.Equals(await InstallationFiles.HashAsync(path, ct), package.Sha256, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Invalid cached archive for " + package.Id);
    }
}
