using System.Text.Json;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using PawsPatchLauncher;

internal static class PawComponentPolicyTests
{
    internal static async Task RunAsync()
    {
        SettingsExchangeTests.Run();
        await VulkanRendererTests.RunAsync();
        var count = 0;
        void Check(bool value, string reason) { if (!value) throw new Exception("Component contract: " + reason); count++; }
        Check(PawComponentPolicy.Enabled && !PawComponentsTestPolicy.Enabled, "production policy/environment gates");
        Check(!typeof(UserSettings).Assembly.GetManifestResourceNames().Contains("PawsPatchLauncher.TestPalette.zip"), "private palette embedded");
        var repo = Directory.GetCurrentDirectory();
        if (!File.Exists(Path.Combine(repo, "src/PawsPatchLauncher/launcher.config.json")))
            throw new Exception("Run production contract tests from the checkout.");
        var configuration = JsonSerializer.Deserialize(File.ReadAllText(Path.Combine(repo, "src/PawsPatchLauncher/launcher.config.json")), LauncherJsonContext.Default.LauncherConfiguration)!;
        ChannelManifest Read(string file)
        {
            var envelope = JsonSerializer.Deserialize(File.ReadAllText(Path.Combine(repo,file)), LauncherJsonContext.Default.SignedFeedEnvelope)!;
            var payload = Convert.FromBase64String(envelope.Payload);
            Check(CryptoAndIO.VerifySignature(payload,envelope.Signature,configuration.PublicKeyPem), "fixture signature");
            return JsonSerializer.Deserialize(payload,LauncherJsonContext.Default.ChannelManifest)!;
        }
        var feeds = new[] { Read("feed/v3/stable.json"), Read("feed/v3/beta.json") };
        foreach (var feed in feeds)
        foreach (var mod in new[] { GameMod.ArcaneWars, GameMod.Vanilla, GameMod.Immortals })
        foreach (var flags in new[] { (false,false),(true,false),(false,true),(true,true) })
        foreach (var spawn in new[] { "standard","x2","x4" })
        {
            var prefs = new UserSettings { Mod=mod,Channel=feed.Channel,RussianLocalization=false,GameVoiceLanguage="en",
                IndependentHostility=flags.Item1,AdditionalRoamingCompanies=flags.Item2,RoamingSpawnMode=spawn };
            GameMod.SetPawPatch(prefs,true);
            var pure = GameMod.PureComponents(prefs); pure.IndependentHostility=flags.Item1; pure.AdditionalRoamingCompanies=flags.Item2; pure.RoamingSpawnMode=spawn;
            var active=EffectiveSettings.ForFeed(prefs,feed); var merged=flags.Item1||flags.Item2;
            Check(active.IndependentHostility==merged && active.AdditionalRoamingCompanies==merged,"OR migration "+mod);
            Check(active.RoamingSpawnMode==spawn,"independent frequency");
            Check(active.CustomPlayerColors && active.DesyncMode=="continue" && !active.LegacyComponentRuntime,"current runtime defaults");
            var selected=GamePackageSelector.Select(feed,prefs,false,false);
            Check(selected.All(p=>p.Id!=PawTestPalette.Id),"private overlay selected in production");
            Check(selected.Any(p=>p.Id==(mod==GameMod.ArcaneWars?"player-colors":"pure-player-colors")),"stock palette package absent");
            Check(mod!=GameMod.ArcaneWars||selected.Any(p=>p.Id=="desync-continue"),"sync module absent");
            var executable=GameExecutableSelector.Select(configuration,prefs,feed);
            Check(executable==(mod!=GameMod.ArcaneWars?"k2_paws_pure_colors_sync_1372.exe":merged?"k2_paws_lobby_colors_mp_sync_1372.exe":"k2_paws_lobby_colors_mp_nohostility_sync_1372.exe"),"runtime mismatch");
            var before=JsonSerializer.Serialize(prefs,LauncherJsonContext.Default.UserSettings);
            PawComponentPolicy.Normalize(prefs);
            var serialized=JsonSerializer.Serialize(prefs,LauncherJsonContext.Default.UserSettings);
            var roundtrip=JsonSerializer.Deserialize(serialized,LauncherJsonContext.Default.UserSettings)!;
            Check(GameMod.IsArcaneWars(prefs)?roundtrip.IndependentHostility==merged&&roundtrip.AdditionalRoamingCompanies==merged
                :GameMod.PureComponents(roundtrip).IndependentHostility==merged&&GameMod.PureComponents(roundtrip).AdditionalRoamingCompanies==merged,"persisted flags");
            PawComponentPolicy.SetIndependentRework(roundtrip,false); PawComponentPolicy.Normalize(roundtrip);
            Check(!EffectiveSettings.ForFeed(roundtrip,feed).IndependentHostility&&!EffectiveSettings.ForFeed(roundtrip,feed).AdditionalRoamingCompanies,"off resurrected");
            var code=ConfigurationCode.Create(active); var parsed=ConfigurationCode.Parse(code);
            Check(ConfigurationCode.Create(parsed)==code,"code roundtrip");
            var target=new UserSettings(); ConfigurationCode.Apply(active,target);
            Check(ConfigurationCode.Create(target)==code&&FriendConfiguration.Matches(active,target),"import/friend copy");
            GameMod.SetPawPatch(prefs,false); var off=EffectiveSettings.ForFeed(prefs,feed);
            Check(!off.CustomPlayerColors&&off.DesyncMode=="official","patch disabled runtime");
            Check(!GamePackageSelector.Select(feed,off,false,false).Any(p=>p.Id is "player-colors" or "pure-player-colors" or "desync-continue"),"patch disabled package selection");
            GameMod.SetPawPatch(prefs,true);prefs.DataOnly=true;var data=EffectiveSettings.ForFeed(prefs,feed);
            Check(!data.CustomPlayerColors&&data.DesyncMode=="official"&&!data.IndependentHostility,"DataOnly runtime");
            Check(GameExecutableSelector.Select(configuration,data,feed)=="k2.exe","DataOnly exe");
            Check(GamePackageSelector.Select(feed,data,false,false).All(p=>p.ExecutableIndependent),"DataOnly native package selected");
            Check(!UpdateDetector.HasSettingsChanges(new InstallState{AppliedSettings=active,Modules=selected.ToDictionary(p=>p.Id,p=>new InstalledModule{Enabled=true,Version=p.Version,ArchiveSha256=p.Sha256,Priority=p.Priority})},selected,active),"fresh installation reported pending");
            var old=JsonSerializer.Deserialize(JsonSerializer.Serialize(active,LauncherJsonContext.Default.UserSettings),LauncherJsonContext.Default.UserSettings)!;
            old.CustomPlayerColors=false;old.DesyncMode="official";
            Check(UpdateDetector.HasSettingsChanges(new InstallState{AppliedSettings=old,Modules=selected.ToDictionary(p=>p.Id,p=>new InstalledModule{Enabled=true,Version=p.Version,ArchiveSha256=p.Sha256,Priority=p.Priority})},selected,active),"old runtime did not request apply before launch");
        }
        foreach(var code in new[]{"PAW-BETA-IW0-SP2-RM1-SG1-LM1-RU0-CL0-OOS0","PAW-BETA-IW1-SP2-RM0-SG1-LM1-RU0-CL0-OOS0","PAW-BETA-VANILLA-PP1-PB1-AI1-LR1-IW0-SP2-RM1","PAW-BETA-IMMORTALS-PP1-PB1-AI1-LR1-IW1-SP2-RM0"})
        {
            var parsed=ConfigurationCode.Parse(code);
            Check(parsed.IndependentHostility&&parsed.AdditionalRoamingCompanies&&parsed.CustomPlayerColors&&parsed.DesyncMode=="continue","old profile/code upgrade");
        }
        // Old supported EXEs still work while the launcher and game releases arrive independently.
        foreach(var mod in new[]{GameMod.ArcaneWars,GameMod.Vanilla,GameMod.Immortals})
        foreach(var missingColors in new[]{false,true})
        {
            var legacy=JsonSerializer.Deserialize(JsonSerializer.Serialize(feeds[1],LauncherJsonContext.Default.ChannelManifest),LauncherJsonContext.Default.ChannelManifest)!;
            legacy.ColorDesyncContinue=false;legacy.IndependentColorHostility=false;legacy.PureRuntimeOptions=false;
            // Synthetic pre-beta pure contract: its fixes runtime did not depend on beta common.
            foreach(var package in legacy.Packages.Where(p=>p.Id=="pure-fixes-runtime")) package.DependsOn.Remove("pure-beta-common");
            if(missingColors)legacy.Packages.RemoveAll(p=>p.Id is "player-colors" or "desync-continue" or "pure-player-colors");
            var prefs=new UserSettings{Mod=mod,Channel="beta",RussianLocalization=false,GameVoiceLanguage="en",IndependentHostility=false,AdditionalRoamingCompanies=false};GameMod.SetPawPatch(prefs,true);
            var active=EffectiveSettings.ForFeed(prefs,legacy);
            var exe=GameExecutableSelector.Select(configuration,prefs,legacy);
            Check(!active.CustomPlayerColors,"legacy selected unsupported colors");
            Check(mod==GameMod.ArcaneWars||active.DesyncMode=="official","legacy pure unsupported sync");
            Check(exe=="k2_paws_pure_fixes_1372.exe"||exe=="k2_paws_sync_continue_1372.exe"||exe=="k2_paws_ui_1372.exe","legacy selected unshipped exe "+exe);
            var selection=GamePackageSelector.Select(legacy,prefs,false,false);
            Check(selection.All(p=>p.Id is not ("player-colors" or "pure-player-colors")),"legacy unsupported palette package");
            Check(active.LegacyComponentRuntime,"legacy snapshot marker missing");
            var snapshot=EffectiveSettings.ForChannel(active);
            Check(snapshot.CustomPlayerColors==active.CustomPlayerColors&&snapshot.DesyncMode==active.DesyncMode,"legacy snapshot misreported");
            var upgraded=EffectiveSettings.ForFeed(active,feeds[1]);
            Check(upgraded.CustomPlayerColors&&upgraded.DesyncMode=="continue"&&!upgraded.LegacyComponentRuntime,"new feed did not clear legacy bounds");
        }
        if(ActivityStore.LocalTestProfile is not null)
        {
            var store=new SettingsStore();
            foreach(var mod in new[]{GameMod.ArcaneWars,GameMod.Vanilla,GameMod.Immortals})
            {
                var prefs=new UserSettings{Mod=mod,Channel="beta",IndependentHostility=false,AdditionalRoamingCompanies=true};GameMod.SetPawPatch(prefs,true);
                GameMod.PureComponents(prefs).IndependentHostility=false;GameMod.PureComponents(prefs).AdditionalRoamingCompanies=true;
                store.Save(prefs);var loaded=store.Load();PawComponentPolicy.SetIndependentRework(loaded,false);store.Save(loaded);loaded=store.Load();
                var active=EffectiveSettings.ForFeed(loaded,feeds[1]);Check(!active.IndependentHostility&&!active.AdditionalRoamingCompanies,"actual settings reload resurrected old flag");
            }
        }
        foreach(var language in UiLanguages.Choices.Select(l=>l.Code))
        {
            var text=new Localization(language);Check(text["modules.independent"]==text["modules.rework"],"localized title");
            Check(language=="en"||text["modules.independent"]!=new Localization("en")["modules.independent"],"translation fallback");
        }
        // The public installer must work without the private test-game marker and retain user data.
        var fixture=Path.Combine(Path.GetTempPath(),"PawProductionComponentInstall-"+Guid.NewGuid().ToString("N"));
        var game=Path.Combine(fixture,"game");Directory.CreateDirectory(game);
        var original=Path.Combine(game,"component.txt");await File.WriteAllTextAsync(original,"original");
        var save=Path.Combine(game,"user-save.rsg");await File.WriteAllTextAsync(save,"user fixture: preserve");
        var bytes=Encoding.UTF8.GetBytes("production component fixture");
        var module=new ModuleArchiveManifest{Id="production-component-fixture",Version="1.0.0",Files=[new(){Path="component.txt",Size=bytes.Length,Sha256=Convert.ToHexString(SHA256.HashData(bytes))}]};
        var archive=Path.Combine(fixture,"component.zip");
        using(var zip=ZipFile.Open(archive,ZipArchiveMode.Create))
        {
            using(var stream=zip.CreateEntry("payload/component.txt").Open())stream.Write(bytes);
            using var writer=new StreamWriter(zip.CreateEntry("module.json").Open());writer.Write(JsonSerializer.Serialize(module,LauncherJsonContext.Default.ModuleArchiveManifest));
        }
        var fixturePackage=new PackageRelease{Id=module.Id,Version=module.Version,Priority=100,Size=new FileInfo(archive).Length,Sha256=await CryptoAndIO.Sha256Async(archive),Urls=[archive]};
        var installer=new ModuleInstaller(game);var prepared=await installer.PrepareAsync(fixturePackage,archive);
        var activeSettings=EffectiveSettings.ForFeed(new UserSettings{RussianLocalization=false,GameVoiceLanguage="en"},feeds[0]);
        await installer.ReconcileAsync(new Dictionary<string,InstalledModule>{{fixturePackage.Id,prepared}},settings:activeSettings);
        Check(await File.ReadAllTextAsync(original)=="production component fixture","normal installer rejected unmarked folder");
        Check(await File.ReadAllTextAsync(save)=="user fixture: preserve","normal install changed save");
        Check(installer.LoadState().AppliedSettings is {CustomPlayerColors:true,DesyncMode:"continue"},"installed settings differ from requested runtime");
        await installer.ReconcileAsync(new Dictionary<string,InstalledModule>());
        Check(await File.ReadAllTextAsync(original)=="original"&&await File.ReadAllTextAsync(save)=="user fixture: preserve","normal rollback lost user data");
        Console.WriteLine($"PRODUCTION COMPONENT POLICY PASS {count}: current catalogs, 72 combinations, legacy runtime compatibility, imports, pending launch and private-resource exclusion.");
        await Task.CompletedTask;
    }
}
