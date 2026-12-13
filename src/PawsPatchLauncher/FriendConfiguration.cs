using System.Text.RegularExpressions;

namespace PawsPatchLauncher;

public static class FriendConfiguration
{
    // Only finite gameplay options. Never paths, URLs, executable names or credentials from peers.
    public static bool TryParse(string? code, string channel, out UserSettings settings)
    {
        settings = new UserSettings();
        if (code is null || code.Length > 128 || !Regex.IsMatch(code,
            @"\APAW-(STABLE|BETA)-((VANILLA|IMMORTALS)(-RU[01])?(-PP1)?(-CL1)?(-OOS1)?(-PB1-AI[01]-LR[01]-IW[01]-SP[124]-RM[01])?(-DATA)?|IW[01]-SP[124]-RM[01]-SG[01]-LM[01]-RU[01]-CL[01]-OOS[01](-PS[01])?(-AI1)?(-ZM1)?(-PP0)?(-DATA)?)(-TX(DE|FR|CS|UK))?(-VO(EN|RU|DE|FR)|-VF[0-3]{6})?\z")) return false;
        try { settings = ConfigurationCode.Parse(code); return settings.Channel == channel; }
        catch (FormatException) { return false; }
    }

    // Peer configurations contain gameplay only. Keep accepting older language
    // fields on the wire, but never include them in copying or equality checks.
    public static UserSettings WithLocalLanguages(UserSettings incoming, UserSettings local)
    {
        var result = EffectiveSettings.ForChannel(incoming);
        GameLanguages.SetText(result, GameLanguages.Text(local));
        result.GameVoiceLanguage = GameLanguages.Voice(local);
        result.FactionVoiceLanguages = CustomVoices.Copy(local);
        result.ArcaneVulkan = local.ArcaneVulkan && VulkanRenderer.Eligible(result);
        return result;
    }

    public static string Create(UserSettings settings)
        => ConfigurationCode.Create(WithLocalLanguages(settings, new UserSettings { RussianLocalization = false, GameVoiceLanguage = "en" }));

    public static bool Matches(UserSettings first, UserSettings second) => Create(first) == Create(second);

    public static Dictionary<string, bool> Components(UserSettings preferences)
    {
        var settings = EffectiveSettings.ForChannel(preferences);
        var values = new Dictionary<string, bool> { ["core"] = GameMod.PawPatchSelected(settings) };
        if (!GameMod.IsArcaneWars(settings) && !settings.PureBetaFeatures && !settings.CustomPlayerColors && settings.DesyncMode == "official") return values;
        values["colors"] = settings.CustomPlayerColors;
        values["desync"] = settings.DesyncMode != "official";
        if (!GameMod.IsArcaneWars(settings))
        {
            if (settings.PureBetaFeatures)
            {
                values["hostility"] = settings.IndependentHostility;
                values["roaming"] = settings.RoamingSpawnMode != "standard";
                values["additional_roaming"] = settings.AdditionalRoamingCompanies;
                values["improved_ai"] = settings.ImprovedAi;
                values["lair_recovery"] = GameMod.PureComponents(settings).WoundedLairDefenders;
                values["large_maps"] = true;
            }
            return values;
        }
        values["hostility"] = settings.IndependentHostility;
        values["roaming"] = settings.RoamingSpawnMode != "standard";
        values["additional_roaming"] = settings.AdditionalRoamingCompanies;
        values["siege"] = settings.SiegeBalance;
        values["ignore_zero_morale"] = settings.IgnoreZeroMorale;
        values["improved_ai"] = settings.ImprovedAi;
        values["powers_shards"] = settings.DisablePowersAndShards;
        values["large_maps"] = settings.LargeMapSizes;
        return values;
    }

    public static void ValidateFeed(UserSettings settings, ChannelManifest channel)
    {
        settings = EffectiveSettings.ForChannel(settings);
        if (GameMod.IsArcaneWars(settings) && settings.PawPatchEnabled && !channel.Packages.Any(p => p.Id == "pawpatch-core" && p.Required))
            throw new InvalidDataException("The selected patch release does not include the required core.");
        if (settings.Channel != channel.Channel ||
            ConfigurationCode.Create(EffectiveSettings.ForFeed(settings, channel)) != ConfigurationCode.Create(settings))
            throw new InvalidDataException("The selected patch release does not support these settings.");
        _ = GamePackageSelector.Select(channel, settings, settings.RussianLocalization, settings.CustomPlayerColors);
        if (GameMod.IsArcaneWars(settings) && settings.CustomPlayerColors && (settings.DesyncMode == "continue" && !GameExecutableSelector.SupportsColorDesyncContinue(channel)
            || !settings.IndependentHostility && !GameExecutableSelector.SupportsIndependentColors(channel)))
            throw new InvalidDataException("The selected patch release does not support this combination.");
    }
}
