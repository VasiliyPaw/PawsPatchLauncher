namespace PawsPatchLauncher;

public sealed record GameplayOption(string Id, string Name, string Value, bool Enabled);

/// <summary>Player-facing options shared by profiles and configuration previews.
/// The legacy component keys stay on the wire for older launchers.</summary>
public static class GameplayOptions
{
    private static readonly (string Id, string Key)[] Order =
    [ ("core", "modules.core"), ("hostility", "modules.independent"), ("roaming", "modules.spawn"),
      ("additional_roaming", "modules.roaming"), ("siege", "modules.siege"),
      ("improved_ai", "modules.ai"), ("ignore_zero_morale", "modules.exhaustion"),
      ("lair_recovery", ""), ("powers_shards", "modules.powers") ];

    public static string LocalizeName(string english, string language)
    {
        foreach (var (_, key) in Order.Where(o => o.Key.Length > 0))
            if (new Localization("en")[key] == english) return new Localization(language)[key];
        return english == "Lair defenders" ? UiLanguages.Text(language, "Защитники логов", english) : english;
    }

    public static IReadOnlyList<GameplayOption> Rows(UserSettings settings, string language)
    {
        var active = EffectiveSettings.ForChannel(settings);
        return Rows(FriendConfiguration.Components(active), language, active);
    }

    public static IReadOnlyList<GameplayOption> Rows(IReadOnlyDictionary<string, bool> components, string language, UserSettings? exact = null)
    {
        var values = new Dictionary<string, bool>(components);
        if (values.TryGetValue("core", out var core) && !core)
            foreach (var id in values.Keys.Where(id => id != "core").ToArray()) values.Remove(id);
        // A partial/old profile can still contain the two separate legacy keys.
        if (exact?.DataOnly != true)
        {
            if (values.ContainsKey("hostility") || values.ContainsKey("additional_roaming"))
                values["hostility"] = values.GetValueOrDefault("hostility") || values.GetValueOrDefault("additional_roaming");
            values.Remove("additional_roaming");
        }
        else values.Remove("hostility");
        var text = new Localization(language);
        string T(string ru, string en) => UiLanguages.Text(language, ru, en);
        return Order.Where(o => values.ContainsKey(o.Id)).Select(o =>
        {
            var enabled = values[o.Id];
            var name = o.Id == "lair_recovery" ? T("Защитники логов", "Lair defenders") : text[o.Key];
            var value = o.Id == "roaming" && exact is not null
                ? exact.RoamingSpawnMode switch { "x2" => "×2", "x4" => "×4", _ => "×1" }
                : T(enabled ? "Вкл." : "Выкл.", enabled ? "On" : "Off");
            return new GameplayOption(o.Id, name, value, enabled);
        }).ToArray();
    }
}
