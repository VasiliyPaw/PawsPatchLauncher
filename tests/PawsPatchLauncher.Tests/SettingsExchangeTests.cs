using System.Text.Json;
using PawsPatchLauncher;

internal static class SettingsExchangeTests
{
    internal static void Run()
    {
        var count=0;
        void Check(bool ok,string reason){count++;if(!ok)throw new Exception("Settings exchange: "+reason);}
        UserSettings Clone(UserSettings s)=>JsonSerializer.Deserialize(JsonSerializer.Serialize(s,LauncherJsonContext.Default.UserSettings),LauncherJsonContext.Default.UserSettings)!;
        foreach(var mod in new[]{GameMod.ArcaneWars,GameMod.Vanilla,GameMod.Immortals})
        foreach(var channel in new[]{"stable","beta"})
        foreach(var dataOnly in new[]{false,true})
        foreach(var enabled in new[]{false,true})
        {
            var source=new UserSettings{Mod=mod,Channel=channel,DataOnly=dataOnly,PureBetaFeatures=!dataOnly,
                IndependentHostility=false,AdditionalRoamingCompanies=true,RoamingSpawnMode="x4"};
            GameMod.SetPawPatch(source,enabled);
            var pure=GameMod.PureComponents(source);pure.IndependentHostility=false;pure.AdditionalRoamingCompanies=true;pure.RoamingSpawnMode="x4";
            source=EffectiveSettings.ForChannel(source);
            var original=JsonSerializer.Serialize(source,LauncherJsonContext.Default.UserSettings);
            var shared=FriendConfiguration.Create(source);
            Check(FriendConfiguration.TryParse(shared,channel,out var parsed),"shared code rejected "+shared);
            var local=new UserSettings{GamePath="G:/fixture/preserved",Language="fr",DataOnly=!dataOnly,GameVoiceLanguage="custom"};
            foreach(var group in CustomVoices.Groups)local.FactionVoiceLanguages[group]="de";
            var import=FriendConfiguration.WithLocalLanguages(parsed,local);
            ConfigurationCode.Apply(import,local);
            Check(FriendConfiguration.Matches(local,source),"import/code mismatch "+mod);
            Check(EffectiveSettings.ForChannel(local).DataOnly==source.DataOnly,"file-only mode not imported "+mod);
            Check(local.GamePath=="G:/fixture/preserved"&&local.Language=="fr"&&CustomVoices.Signature(local)=="custom:de,de,de,de,de,de","local settings overwritten");
            Check(JsonSerializer.Serialize(source,LauncherJsonContext.Default.UserSettings)==original,"source mutated");
            foreach(var language in UiLanguages.Choices.Select(l=>l.Code))
            {
                var rows=GameplayOptions.Rows(source,language);
                Check(rows.All(r=>r.Id is not ("colors" or "desync")),"fixed features shown as settings");
                Check(dataOnly||rows.All(r=>r.Id!="additional_roaming"),"separate rework flag shown");
                Check(!dataOnly||rows.All(r=>r.Id!="hostility"),"native option shown in DataOnly");
                Check(enabled||rows.Count==1,"disabled patch leaks options");
                Check(rows.All(r=>!r.Name.StartsWith("modules.")),"unresolved option label");
                Check(ConfigurationChanges.Compare(source,parsed,language).All(r=>r.Name!=new Localization(language)["modules.independent"]),"same rework differs");
                var target=Clone(source);PawComponentPolicy.SetIndependentRework(target,false);
                if(enabled&&!dataOnly&&(mod==GameMod.ArcaneWars||source.PureBetaFeatures))
                {
                    var changes=ConfigurationChanges.Compare(source,target,language);
                    Check(changes.Count==1&&changes[0].Name==new Localization(language)["modules.independent"],"rework not one localized difference");
                }
            }
        }
        foreach(var language in UiLanguages.Choices.Select(l=>l.Code))
        {
            Check(ConfigurationChanges.LocalizeName(new Localization("en")["modules.independent"],language)==new Localization(language)["modules.independent"],"report title localization");
            Check(ConfigurationChanges.LocalizeValue("On",language)==UiLanguages.Text(language,"Вкл.","On"),"report value localization");
            Check(ConfigurationChanges.LocalizeValue("Beta",language)==ChannelPresentation.Name("beta",language),"report channel localization");
            var rows=GameplayOptions.Rows(new Dictionary<string,bool>{{"core",true},{"colors",true},{"desync",true},{"hostility",false},{"additional_roaming",true}},language);
            Check(rows.Count==2&&rows[1].Id=="hostility"&&rows[1].Enabled,"legacy partial profile migration");
        }
        var custom=new UserSettings{GameVoiceLanguage="custom"};foreach(var group in CustomVoices.Groups)custom.FactionVoiceLanguages[group]="fr";
        var code=ConfigurationCode.Create(custom);
        Check(FriendConfiguration.TryParse(code,custom.Channel,out _),"legacy custom speech code rejected");
        foreach(var invalid in new[]{code+"-VOEN",code[..^1]+"4",code+"\n"})
            Check(!FriendConfiguration.TryParse(invalid,custom.Channel,out _),"invalid custom speech accepted");
        var changed=Clone(custom);changed.FactionVoiceLanguages["royalist"]="de";
        Check(FriendConfiguration.Matches(custom,changed),"personal speech affects friend equality");
        var voiceChanges=ConfigurationChanges.Compare(custom,changed,"ru");
        Check(voiceChanges.Count==1&&voiceChanges[0].Name.Contains("Роялисты"),"faction speech preview loses difference");
        ConfigurationCode.Apply(new UserSettings{GameVoiceLanguage="en"},custom);
        Check(CustomVoices.Language(custom,"royalist")=="fr","remembered custom voice erased");

        MultiplayerManifest Report(string config)
        {
            var report=new MultiplayerManifest{Configuration=config,GameBuild="1372",Executable="k2.exe",
                Files=[new(){Path="k2.exe",Sha256=new('A',64)}]};
            report.Fingerprint=MultiplayerDetails.Fingerprint(report);return report;
        }
        var before=Report("PAW-BETA-IW0-SP2-RM1-SG1-LM1-RU0-CL0-OOS0");
        var after=Report("PAW-BETA-IW1-SP2-RM1-SG1-LM1-RU0-CL1-OOS1");
        Check(MultiplayerDetails.Compare(before,after).Matches,"equivalent old report flags differ");
        after.Files[0].Sha256=new('B',64);after.Fingerprint=MultiplayerDetails.Fingerprint(after);
        Check(!MultiplayerDetails.Compare(before,after).Matches,"actual file difference ignored");
        var pureBefore=Report("PAW-BETA-VANILLA-PP1-CL1-OOS1-PB1-AI0-LR0-IW0-SP2-RM0");
        var pureAfter=Report("PAW-BETA-VANILLA-PP1-CL1-OOS1-PB1-AI1-LR0-IW0-SP2-RM0");
        var diff=MultiplayerDetails.Compare(pureBefore,pureAfter);
        Check(!diff.Matches&&diff.Differences.Count==1&&diff.Differences[0].Name==new Localization("en")["modules.ai"],"pure report positional comparison");
        Console.WriteLine($"SETTINGS EXCHANGE PASS {count}: all mods/channels, six languages, old codes, partial profiles, file-only imports, custom voices and report integrity.");
    }
}
