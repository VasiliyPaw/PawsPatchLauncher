namespace PawsPatchLauncher;

/// <summary>Canonical Paw’s Patch component preferences; legacy feed capabilities still bound active runtimes.</summary>
public static class PawComponentPolicy
{
    public static bool Enabled { get; } =
#if PAW_LEGACY_COMPONENT_CONTRACT_TESTS
        false;
#else
        true;
#endif

    public static void Normalize(UserSettings settings)
    {
        if (!Enabled) return;
        // Data-only Arcane profiles retain their existing file-only options.
        if (!settings.DataOnly)
        {
            settings.IndependentHostility = settings.AdditionalRoamingCompanies =
                settings.IndependentHostility || settings.AdditionalRoamingCompanies;
            if (settings.PawPatchEnabled && !settings.LegacyComponentRuntime)
            {
                settings.CustomPlayerColors = true;
                settings.DesyncMode = "continue";
            }
        }
        if (settings.SuspendedArcaneComponents is { } suspended)
            suspended.IndependentHostility = suspended.AdditionalRoamingCompanies =
                suspended.IndependentHostility || suspended.AdditionalRoamingCompanies;
        foreach (var (pure, enabled) in new[] { (settings.VanillaComponents, settings.VanillaPawPatchEnabled),
            (settings.ImmortalsComponents, settings.ImmortalsPawPatchEnabled) })
        {
            pure.IndependentHostility = pure.AdditionalRoamingCompanies =
                pure.IndependentHostility || pure.AdditionalRoamingCompanies;
            if (enabled && !settings.DataOnly && !settings.LegacyComponentRuntime)
            {
                pure.Colors = pure.IgnoreDesync = true;
                pure.SuspendedColors = pure.SuspendedDesync = null;
            }
        }
    }

    public static void ApplyRuntimeDefaults(UserSettings active)
    {
        if (!Enabled || active.DataOnly || active.LegacyComponentRuntime || !GameMod.PawPatchSelected(active)) return;
        active.CustomPlayerColors = true;
        active.DesyncMode = "continue";
        if (!GameMod.IsArcaneWars(active))
            GameMod.PureComponents(active).Colors = GameMod.PureComponents(active).IgnoreDesync = true;
    }

    public static void SetIndependentRework(UserSettings settings, bool enabled)
    {
        if (GameMod.IsArcaneWars(settings))
            settings.IndependentHostility = settings.AdditionalRoamingCompanies = enabled;
        else
            GameMod.PureComponents(settings).IndependentHostility =
                GameMod.PureComponents(settings).AdditionalRoamingCompanies = enabled;
    }

    public static void ClampToAvailableRuntime(UserSettings active, ChannelManifest? feed)
    {
        if (!Enabled || active.DataOnly || !GameMod.PawPatchSelected(active)) return;
        if (GameMod.IsArcaneWars(active))
        {
            // Old pinned/installed releases must never select an EXE combination they did not ship.
            active.CustomPlayerColors = feed?.Packages.Any(p => p.Id == "player-colors") == true
                && (active.IndependentHostility || GameExecutableSelector.SupportsIndependentColors(feed));
            active.DesyncMode = feed?.Packages.Any(p => p.Id == "desync-continue") == true
                && (!active.CustomPlayerColors || GameExecutableSelector.SupportsColorDesyncContinue(feed))
                ? "continue" : "official";
        }
        else if (!GameMod.HasPureOptions(feed))
        {
            active.CustomPlayerColors = false; active.DesyncMode = "official";
            GameMod.PureComponents(active).Colors = GameMod.PureComponents(active).IgnoreDesync = false;
        }
        active.LegacyComponentRuntime = !active.CustomPlayerColors || active.DesyncMode != "continue";
    }
}
