using System.Security.Cryptography;

namespace PawsPatchLauncher;

public static class PawTestPalette
{
    public const string Id = "paws-reborn-palette-test";
    public const string Sha256 = "6CD4B4E08884AE62CAD78B05324B9A5B273D321E0496B485B879F58AAB9C4BEA";
    public const int ColorCount = 23;
    public const string GameMarker = ".paw-components-test";

    public static PackageRelease Package()
    {
        if (!PawComponentsTestPolicy.Enabled) throw new InvalidOperationException("Test palette is not enabled.");
        var directory = Path.Combine(ActivityStore.Root, "test-assets");
        RemovalSafety.CheckNoLinks(directory);
        Directory.CreateDirectory(directory);
        var path = Path.Combine(directory, Id + "-1.0.0-test.1.zip");
        using var resource = typeof(PawTestPalette).Assembly.GetManifestResourceStream("PawsPatchLauncher.TestPalette.zip")
            ?? throw new InvalidDataException("The test palette is missing.");
        using var memory = new MemoryStream(); resource.CopyTo(memory);
        var bytes = memory.ToArray();
        if (bytes.Length != 1136 || Convert.ToHexString(SHA256.HashData(bytes)) != Sha256)
            throw new InvalidDataException("The test palette hash does not match.");
        if (!File.Exists(path) || !File.ReadAllBytes(path).AsSpan().SequenceEqual(bytes))
            File.WriteAllBytes(path, bytes);
        return new PackageRelease { Id = Id, Version = "1.0.0-test.1", Size = 1136, Sha256 = Sha256,
            Priority = 1200, Experimental = true, Mods = [GameMod.ArcaneWars, GameMod.Vanilla, GameMod.Immortals],
            Name = new() { Ru = "Тестовая палитра Reborn", En = "Reborn test palette" }, Urls = [path] };
    }

    public static void RequireTestGame(string gameRoot)
    {
        if (!PawComponentsTestPolicy.Enabled) return;
        var full = Path.GetFullPath(gameRoot);
        RemovalSafety.CheckNoLinks(full);
        if (!full.StartsWith("G:\\", StringComparison.OrdinalIgnoreCase)
            || !File.Exists(Path.Combine(full, GameMarker))
            || File.ReadAllText(Path.Combine(full, GameMarker)).Trim() != "paw-components-20261206")
            throw new InvalidOperationException("Use the separate G: test game supplied with this launcher. The public installation is protected.");
    }
}
