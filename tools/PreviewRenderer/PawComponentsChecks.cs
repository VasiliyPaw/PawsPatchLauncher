using System.IO;
using System.Net.Http;
using System.Reflection;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using PawsPatchLauncher;

namespace PreviewRenderer;

internal static class PawComponentsChecks
{
    internal static void Run(string language, string output, string repo)
    {
        if (!PawComponentPolicy.Enabled || !ActivityStore.IsSmokeTest || ActivityStore.LocalTestProfile is null)
            throw new InvalidOperationException("Production component policy and isolated profile required.");
        Directory.CreateDirectory(output);
        var root = Path.Combine(ActivityStore.Root, "component-fixtures"); Directory.CreateDirectory(root);
        var count = 0;
        void Check(bool value, string reason) { if (!value) throw new Exception("Paw components: " + reason); count++; }
        var config = SettingsStore.LoadConfiguration();
        config.FeedUrls = [File.Exists(Path.Combine(repo, "live-stable.json")) ? Path.Combine(repo, "live-stable.json") : Path.Combine(repo, "feed/v3/stable.json")];
        config.BetaFeedUrls = [File.Exists(Path.Combine(repo, "live-beta.json")) ? Path.Combine(repo, "live-beta.json") : Path.Combine(repo, "feed/v3/beta.json")];
        config.CacheRoot = Path.Combine(root, "cache");
        using var http = new HttpClient(new NoNetwork());
        var client = new FeedClient(config, http);
        var feeds = new[] { client.GetChannelAsync("stable").GetAwaiter().GetResult()!,
            client.GetChannelAsync("beta").GetAwaiter().GetResult()! };
        Check(feeds.All(f => f.PlayerColorCount >= 16), "invalid palette metadata");
        foreach (var feed in feeds)
        foreach (var mod in new[] { GameMod.ArcaneWars, GameMod.Vanilla, GameMod.Immortals })
        foreach (var flags in new[] { (false, false), (true, false), (false, true), (true, true) })
        foreach (var spawn in new[] { "standard", "x2", "x4" })
        {
            var prefs = new UserSettings { Mod = mod, Channel = feed.Channel, RussianLocalization = false,
                GameVoiceLanguage = "en", RoamingSpawnMode = spawn, IndependentHostility = flags.Item1,
                AdditionalRoamingCompanies = flags.Item2, Language = language };
            GameMod.SetPawPatch(prefs, true);
            var pure = GameMod.PureComponents(prefs);
            pure.IndependentHostility = flags.Item1; pure.AdditionalRoamingCompanies = flags.Item2; pure.RoamingSpawnMode = spawn;
            var active = EffectiveSettings.ForFeed(prefs, feed);
            var merged = flags.Item1 || flags.Item2;
            Check(active.CustomPlayerColors && active.DesyncMode == "continue", "runtime defaults missing: " + mod);
            Check(active.IndependentHostility == merged && active.AdditionalRoamingCompanies == merged, "legacy OR mismatch: " + mod);
            Check(active.RoamingSpawnMode == spawn, "frequency changed");
            if (mod != GameMod.ArcaneWars) Check(GameMod.PureComponents(active).Colors && GameMod.PureComponents(active).IgnoreDesync, "pure defaults missing");
            var packages = GamePackageSelector.Select(feed, prefs, false, false);
            Check(packages.Count(p => p.Id == PawTestPalette.Id) == (PawComponentsTestPolicy.Enabled ? 1 : 0), "palette environment scope");
            Check(packages.Any(p => p.Id == (mod == GameMod.ArcaneWars ? "player-colors" : "pure-player-colors")), "stock colors package missing");
            Check(mod != GameMod.ArcaneWars || packages.Any(p => p.Id == "desync-continue"), "sync package missing");
            var exe = GameExecutableSelector.Select(config, prefs, feed);
            Check(exe == (mod != GameMod.ArcaneWars ? "k2_paws_pure_colors_sync_1372.exe"
                : merged ? "k2_paws_lobby_colors_mp_sync_1372.exe" : "k2_paws_lobby_colors_mp_nohostility_sync_1372.exe"), "wrong runtime: " + exe);
            var roaming = packages.Single(p => p.Id.StartsWith(mod == GameMod.ArcaneWars ? "roaming-profile-" : "pure-" + mod + "-roaming-", StringComparison.Ordinal)
                || mod == GameMod.ArcaneWars && spawn == "x4" && merged && p.Id == "pawpatch-core");
            Check(roaming is not null, "roaming choice missing");
            var code = ConfigurationCode.Create(active);
            var parsed = ConfigurationCode.Parse(code);
            Check(ConfigurationCode.Create(parsed) == code, "code roundtrip unstable");
            var target = new UserSettings(); ConfigurationCode.Apply(active, target);
            Check(ConfigurationCode.Create(target) == code, "import differs from active configuration");
            Check(FriendConfiguration.Matches(active, target), "friend import differs");
            var off = EffectiveSettings.ForFeed(prefs, feed); GameMod.SetPawPatch(off, false);
            off = EffectiveSettings.ForFeed(off, feed);
            Check(!off.CustomPlayerColors && off.DesyncMode == "official", "patch-off defaults changed");
            Check(!GamePackageSelector.Select(feed, off, false, false).Any(p => p.Id == PawTestPalette.Id), "palette selected with patch off");
            prefs.DataOnly = true;
            var data = EffectiveSettings.ForFeed(prefs, feed);
            Check(!data.CustomPlayerColors && data.DesyncMode == "official" && !data.IndependentHostility, "DataOnly runtime features enabled");
            Check(GameExecutableSelector.Select(config, data, feed) == "k2.exe", "DataOnly executable changed");
            Check(!GamePackageSelector.Select(feed, data, false, false).Any(p => p.Id == PawTestPalette.Id), "DataOnly palette included");
        }
        foreach (var mod in new[] { GameMod.ArcaneWars, GameMod.Vanilla, GameMod.Immortals })
        {
            var prefs = new UserSettings { Mod = mod, Channel = "beta", RussianLocalization = false, PureBetaFeatures = true };
            GameMod.SetPawPatch(prefs, true);
            prefs.IndependentHostility = false; prefs.AdditionalRoamingCompanies = true;
            var pure = GameMod.PureComponents(prefs); pure.IndependentHostility = false; pure.AdditionalRoamingCompanies = true;
            new SettingsStore().Save(prefs); prefs = new SettingsStore().Load();
            Check(prefs.IndependentHostility && prefs.AdditionalRoamingCompanies, "saved legacy profile not migrated");
            PawComponentPolicy.SetIndependentRework(prefs, false);
            new SettingsStore().Save(prefs); prefs = new SettingsStore().Load();
            var active = EffectiveSettings.ForFeed(prefs, feeds[1]);
            Check(!active.IndependentHostility && !active.AdditionalRoamingCompanies, "off selection resurrected on reload");
        }
        foreach (var legacy in new[] { "PAW-BETA-IW0-SP2-RM1-SG1-LM1-RU0-CL0-OOS0", "PAW-BETA-IW1-SP2-RM0-SG1-LM1-RU0-CL0-OOS0",
            "PAW-BETA-VANILLA-PP1-PB1-AI1-LR1-IW0-SP2-RM1", "PAW-BETA-IMMORTALS-PP1-PB1-AI1-LR1-IW1-SP2-RM0" })
        {
            var imported = ConfigurationCode.Parse(legacy);
            Check(imported.IndependentHostility && imported.AdditionalRoamingCompanies, "old code OR not applied");
            Check(imported.CustomPlayerColors && imported.DesyncMode == "continue", "old code disabled fixed features");
        }
        var store = new SettingsStore();
        store.Save(new UserSettings { Mod = GameMod.Vanilla, Language = language, ModNoticeSeen = true, Channel = "beta" });
        MainWindow? window = null;
        const BindingFlags flagsBinding = BindingFlags.Instance | BindingFlags.NonPublic;
        void Set(string name, object value) => typeof(MainWindow).GetField(name, flagsBinding)!.SetValue(window, value);
        object? Call(string name, params object?[] values) => typeof(MainWindow).GetMethod(name, flagsBinding)!.Invoke(window, values);
        T C<T>(string name) => (T)window!.FindName(name);
        try
        {
            window = new MainWindow(config, client) { Width = 1440, Height = 1080, ShowActivated = false, ShowInTaskbar = false };
            FixtureAccess.AllowArcaneWars(window);
            Set("_channel", feeds[1]); Set("_latestChannel", feeds[1]); Set("_offeredModChannel", feeds[1]);
            Set("_compatibilityState", GameCompatibilityState.Supported);
            foreach (var mod in new[] { GameMod.ArcaneWars, GameMod.Vanilla, GameMod.Immortals })
            {
                var prefs = new UserSettings { Mod = mod, Channel = "beta", Language = language, ModNoticeSeen = true,
                    RussianLocalization = false, GameVoiceLanguage = "en", PureBetaFeatures = mod != GameMod.ArcaneWars };
                GameMod.SetPawPatch(prefs, true); PawComponentPolicy.Normalize(prefs); Set("_settings", prefs);
                Call("ApplyLanguage"); Call("SetActivePage", "modules"); Call("RefreshModuleAvailability"); Call("RefreshPawComponentDependency");
                Check(C<Border>("ColorsModuleCard").Visibility == Visibility.Collapsed && C<Border>("OosModuleCard").Visibility == Visibility.Collapsed, "removed controls reappeared");
                Check(C<Border>("AdditionalRoamingCard").Visibility == Visibility.Collapsed, "separate roaming card reappeared");
                Check(C<Border>("RoamingSpawnCard").Visibility == Visibility.Visible, "frequency card missing");
                Check(C<TextBlock>("IndependentTitleText").Text == new PawsPatchLauncher.Localization(language)["modules.rework"], "label not localized");
                // Hidden stale controls cannot drive the policy or prevent a real off click.
                C<CheckBox>("ColorsToggle").IsChecked = false; C<CheckBox>("IgnoreDesyncToggle").IsChecked = false;
                C<CheckBox>("AdditionalRoamingToggle").IsChecked = true;
                var toggle = C<CheckBox>("IndependentHostilityToggle"); toggle.IsChecked = false;
                Call("GameplayOptionChanged", toggle, new RoutedEventArgs());
                var active = EffectiveSettings.ForFeed(prefs, feeds[1]);
                Check(!active.IndependentHostility && !active.AdditionalRoamingCompanies, "hidden roaming checkbox blocked off click");
                Check(active.CustomPlayerColors && active.DesyncMode == "continue", "hidden fixed controls changed runtime");
                toggle.IsChecked = true; Call("GameplayOptionChanged", toggle, new RoutedEventArgs());
                active = EffectiveSettings.ForFeed(prefs, feeds[1]);
                Check(active.IndependentHostility && active.AdditionalRoamingCompanies, "on click not unified");
                Check(window.FindName("BetaDetailsButton") is null, "Beta question button returned");
                if (Environment.GetCommandLineArgs().Contains("--help-overview"))
                {
                    Call("HelpButton_Click", C<Button>("CoreHelpButton"), new RoutedEventArgs());
                    var body = C<TextBlock>("HelpBodyText").Text;
                    Check(body.Count(c => c == '•') >= 6, "core help only describes recent changes");
                    Check(body.Contains(new PawsPatchLauncher.Localization(language)["modules.overview.network"], StringComparison.Ordinal), "network overview missing");
                    Check(C<ScrollViewer>("HelpBodyScroll").VerticalScrollBarVisibility == ScrollBarVisibility.Auto, "long help cannot scroll");
                }
                var content = (FrameworkElement)window.Content;
                content.Width = 1440; content.Height = 1080;
                content.Measure(new Size(1440, 1080)); content.Arrange(new Rect(0, 0, 1440, 1080)); content.UpdateLayout();
                var frame = new System.Windows.Threading.DispatcherFrame();
                var timer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(350) };
                timer.Tick += (_, _) => frame.Continue = false; timer.Start();
                try { System.Windows.Threading.Dispatcher.PushFrame(frame); } finally { timer.Stop(); }
                content.UpdateLayout();
                if (Environment.GetCommandLineArgs().Contains("--help-overview"))
                {
                    var help = C<Border>("HelpCard");
                    Check(help.ActualHeight <= content.ActualHeight - 20, "help extends beyond launcher");
                    var oldHeight = window.Height; window.Height = 720; Call("SizeHelpBody");
                    Check(C<ScrollViewer>("HelpBodyScroll").MaxHeight <= 420, "help does not adapt to a short launcher");
                    window.Height = oldHeight; Call("SizeHelpBody"); content.UpdateLayout();
                }
                var bitmap = new RenderTargetBitmap(1440, 1080, 96, 96, PixelFormats.Pbgra32); bitmap.Render(content);
                var encoder = new PngBitmapEncoder(); encoder.Frames.Add(BitmapFrame.Create(bitmap));
                using var screenshot = File.Create(Path.Combine(output, $"preview-{mod}-{language}.png")); encoder.Save(screenshot);
            }
        }
        finally { if (window is not null) { Set("_busy", false); window.Close(); } }
        if (!PawComponentsTestPolicy.Enabled)
        {
            Check(!typeof(UserSettings).Assembly.GetManifestResourceNames().Contains("PawsPatchLauncher.TestPalette.zip"), "private resource in production");
            File.WriteAllText(Path.Combine(output,"components-"+language+".json"),JsonSerializer.Serialize(new{passed=true,checks=count,language,production=true,gameExecuted=false}));
            Console.WriteLine($"PRODUCTION COMPONENT UI PASS {count} {language}: real toggles, migration, codes and package/EXE matrix; private overlay absent.");
            return;
        }
        var game = Path.Combine(root, "install-fixture"); Directory.CreateDirectory(game);
        File.WriteAllText(Path.Combine(game, PawTestPalette.GameMarker), "paw-components-20261206");
        var palette = PawTestPalette.Package(); var installer = new ModuleInstaller(game);
        var module = installer.PrepareAsync(palette, palette.Urls[0]).GetAwaiter().GetResult();
        installer.ReconcileAsync(new Dictionary<string, InstalledModule> { [palette.Id] = module }).GetAwaiter().GetResult();
        var ini = Path.Combine(game, "paws_player_colors.ini");
        Check(CryptoAndIO.Sha256Async(ini).GetAwaiter().GetResult() == "401DA21D46082CD632DCAAA9B786B2BC7696697B99C2B172729006DC4FC2219D", "installed palette differs from owner contract");
        installer.ReconcileAsync(new Dictionary<string, InstalledModule>()).GetAwaiter().GetResult();
        Check(!File.Exists(ini), "palette not removed when component deselected");
        using (var proof = JsonDocument.Parse(File.ReadAllText(Path.Combine(repo, "runtime-package-proof.json"))))
        foreach (var mod in new[] { GameMod.ArcaneWars, GameMod.Vanilla, GameMod.Immortals })
        {
            var actualGame = Path.Combine(root, "actual-runtime-" + mod); Directory.CreateDirectory(actualGame);
            File.WriteAllText(Path.Combine(actualGame, PawTestPalette.GameMarker), "paw-components-20261206");
            var actualInstaller = new ModuleInstaller(actualGame);
            var modules = new Dictionary<string, InstalledModule>();
            foreach (var record in proof.RootElement.GetProperty("packages").EnumerateArray())
            {
                var release = JsonSerializer.Deserialize(record.GetProperty("package").GetRawText(), LauncherJsonContext.Default.PackageRelease)!;
                if (!release.Mods.Contains(mod)) continue;
                modules[release.Id] = actualInstaller.PrepareAsync(release, record.GetProperty("archive").GetString()!).GetAwaiter().GetResult();
            }
            modules[palette.Id] = actualInstaller.PrepareAsync(palette, palette.Urls[0]).GetAwaiter().GetResult();
            actualInstaller.ReconcileAsync(modules).GetAwaiter().GetResult();
            Check(CryptoAndIO.Sha256Async(Path.Combine(actualGame, "paws_player_colors.ini")).GetAwaiter().GetResult()
                == "401DA21D46082CD632DCAAA9B786B2BC7696697B99C2B172729006DC4FC2219D", "real package priority lost palette: " + mod);
            foreach (var entry in proof.RootElement.GetProperty("finalExeHashes").EnumerateObject())
            {
                if ((mod == GameMod.ArcaneWars) == entry.Name.Contains("_pure_", StringComparison.Ordinal)) continue;
                Check(CryptoAndIO.Sha256Async(Path.Combine(actualGame, entry.Name)).GetAwaiter().GetResult() == entry.Value.GetString(), "real selected runtime differs: " + entry.Name);
            }
            modules.Remove(palette.Id); actualInstaller.ReconcileAsync(modules).GetAwaiter().GetResult();
            Check(CryptoAndIO.Sha256Async(Path.Combine(actualGame, "paws_player_colors.ini")).GetAwaiter().GetResult()
                != "401DA21D46082CD632DCAAA9B786B2BC7696697B99C2B172729006DC4FC2219D", "stock palette not restored after deselection");
        }
        var forbidden = Path.Combine(root, "ordinary-install"); Directory.CreateDirectory(forbidden);
        File.WriteAllText(Path.Combine(forbidden, "sentinel.txt"), "keep");
        var refused = false;
        try { new ModuleInstaller(forbidden).PrepareAsync(palette, palette.Urls[0]).GetAwaiter().GetResult(); }
        catch (InvalidOperationException) { refused = true; }
        Check(refused && !Directory.Exists(Path.Combine(forbidden, ".pawpatch")), "unmarked ordinary installation was modified");
        File.WriteAllText(Path.Combine(output, "components-" + language + ".json"), JsonSerializer.Serialize(new { passed = true, checks = count, language,
            policyEnabled = PawComponentsTestPolicy.Enabled, isolatedProfile = ActivityStore.Root, gameExecuted = false, externalNetwork = false,
            paletteSha256 = palette.Sha256, paletteCount = PawTestPalette.ColorCount }));
        Console.WriteLine($"PAW COMPONENTS PASS {count} {language}: 72 mode/channel/legacy/frequency combinations, controls, codes, palette install/remove and public-path refusal.");
    }
    private sealed class NoNetwork : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            => throw new InvalidOperationException("No network permitted in component fixtures.");
    }
}
