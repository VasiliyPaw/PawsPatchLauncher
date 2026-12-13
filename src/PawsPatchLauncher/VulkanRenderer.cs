using System.Diagnostics;

namespace PawsPatchLauncher;

public static class VulkanRenderer
{
    public const string PackageId = "arcane-vulkan-renderer";
    public static bool Eligible(UserSettings settings) => GameMod.IsArcaneWars(settings)
        && settings.Channel == "beta" && settings.PawPatchEnabled && !settings.DataOnly;
    public static bool Available(UserSettings settings, ChannelManifest? feed) => Eligible(settings)
        && feed?.Channel == "beta" && feed.Packages.Any(p => p.Id == PackageId && !p.Required
            && !p.ExecutableIndependent && p.Mods.Contains(GameMod.ArcaneWars));
    public static ProcessStartInfo StartInfo(string executable, string directory, UserSettings applied)
    {
        var start = new ProcessStartInfo(executable) { WorkingDirectory = directory, UseShellExecute = !applied.ArcaneVulkan };
        // This is a desktop renderer, not a VR session. Scope DXVK to this game process only.
        if (applied.ArcaneVulkan) start.Environment["DXVK_NO_VR"] = "1";
        return start;
    }
}
