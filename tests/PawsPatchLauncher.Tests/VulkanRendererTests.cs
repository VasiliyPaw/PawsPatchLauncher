using System.Text;
using System.Text.Json;
using System.IO.Compression;
using System.Security.Cryptography;
using PawsPatchLauncher;

internal static class VulkanRendererTests
{
    internal static async Task RunAsync()
    {
        var checks=0;
        void Check(bool v,string m){checks++;if(!v)throw new Exception("Vulkan renderer: "+m);}
        var repo=Directory.GetCurrentDirectory();
        var fixture=Environment.GetCommandLineArgs().FirstOrDefault(a=>a.StartsWith("--vulkan-feed="))?["--vulkan-feed=".Length..] ?? Path.Combine(repo,"feed/v3/beta.json");
        var envelope=JsonSerializer.Deserialize(File.ReadAllText(fixture),LauncherJsonContext.Default.SignedFeedEnvelope)!;
        var feed=JsonSerializer.Deserialize(Convert.FromBase64String(envelope.Payload),LauncherJsonContext.Default.ChannelManifest)!;
        feed.Packages.RemoveAll(p=>p.Id==VulkanRenderer.PackageId); // Isolate both pre-release and published catalogs.
        var overlay=new PackageRelease{Id=VulkanRenderer.PackageId,Version="0.6.1-beta.1",Priority=1900,Experimental=true,ExecutableIndependent=false,Mods=[GameMod.ArcaneWars],DependsOn=["pawpatch-core","arcane-runtime"]};
        var original=ModLibrary.ContentId(feed,GameMod.ArcaneWars);feed.Packages.Add(overlay);
        Check(ModLibrary.ContentId(feed,GameMod.ArcaneWars)==original,"local renderer changes gameplay identity");
        foreach(var mod in new[]{GameMod.ArcaneWars,GameMod.Vanilla,GameMod.Immortals})
        foreach(var channel in new[]{"stable","beta"})
        foreach(var patch in new[]{false,true})
        foreach(var data in new[]{false,true})
        {
            var prefs=new UserSettings{Mod=mod,Channel=channel,DataOnly=data,ArcaneVulkan=true};GameMod.SetPawPatch(prefs,patch);
            var active=EffectiveSettings.ForFeed(prefs,feed);
            var expected=mod==GameMod.ArcaneWars&&channel=="beta"&&patch&&!data;
            Check(active.ArcaneVulkan==expected,"effective scope "+mod+channel+patch+data);
            Check(prefs.ArcaneVulkan,"preference erased");
            if(expected)Check(GamePackageSelector.Select(feed,prefs,true,false).Any(p=>p.Id==VulkanRenderer.PackageId),"overlay not selected");
        }
        var on=new UserSettings{Channel="beta",ArcaneVulkan=true};var off=new UserSettings{Channel="beta"};
        Check(!GamePackageSelector.Select(feed,off,true,false).Any(p=>p.Id==VulkanRenderer.PackageId),"old profile selected Vulkan");
        Check(!ModLibrary.Packages(feed,GameMod.ArcaneWars).Any(p=>p.Id==VulkanRenderer.PackageId),"off downloads renderer as whole-library dependency");
        feed.Packages.Remove(overlay);Check(!EffectiveSettings.ForFeed(on,feed).ArcaneVulkan,"missing package selected");feed.Packages.Add(overlay);
        Check(!JsonSerializer.Deserialize("{}",LauncherJsonContext.Default.UserSettings)!.ArcaneVulkan,"old profile not D3D9");
        var local=FriendConfiguration.WithLocalLanguages(off,on);Check(local.ArcaneVulkan,"friend import reset local renderer");
        ConfigurationCode.Apply(off,on);Check(on.ArcaneVulkan,"code import reset local preference");
        Check(FriendConfiguration.Matches(on,off)&&ConfigurationCode.Create(on)==ConfigurationCode.Create(off),"renderer leaked to exchange code");
        Check(VulkanRenderer.StartInfo("game.exe","G:/fixture",on).Environment["DXVK_NO_VR"]=="1","Vulkan startup VR probe not disabled");
        Check(VulkanRenderer.StartInfo("game.exe","G:/fixture",off).UseShellExecute,"D3D9 launch altered");
        if(ActivityStore.LocalTestProfile is not null)
        {
            var store=new SettingsStore();store.Save(on);Check(store.Load().ArcaneVulkan,"persistence");
            ModChannelSelection.SelectMod(on,GameMod.Vanilla);store.Save(on);Check(store.Load().ArcaneVulkan&&!EffectiveSettings.ForChannel(store.Load()).ArcaneVulkan,"inactive preference lost");
        }
        var root=Path.Combine(Path.GetTempPath(),"VulkanReconcile-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(root);
        File.WriteAllText(Path.Combine(root,"d3d9.dll"),"original");File.WriteAllText(Path.Combine(root,"save.rsg"),"user save sentinel");
        var installer=new ModuleInstaller(root);
        async Task<InstalledModule> Prepare(string id,int priority,Dictionary<string,string> files)
        {
            var archive=Path.Combine(root,id+".zip");var manifest=new ModuleArchiveManifest{Id=id,Version="1.0.0"};
            using(var zip=ZipFile.Open(archive,ZipArchiveMode.Create))
            {
                foreach(var (name,value) in files)
                {
                    var bytes=Encoding.UTF8.GetBytes(value);manifest.Files.Add(new(){Path=name,Size=bytes.Length,Sha256=Convert.ToHexString(SHA256.HashData(bytes))});
                    using var stream=zip.CreateEntry("payload/"+name).Open();stream.Write(bytes);
                }
                using var writer=new StreamWriter(zip.CreateEntry("module.json").Open());writer.Write(JsonSerializer.Serialize(manifest,LauncherJsonContext.Default.ModuleArchiveManifest));
            }
            var package=new PackageRelease{Id=id,Version=manifest.Version,Priority=priority,Size=new FileInfo(archive).Length,Sha256=await CryptoAndIO.Sha256Async(archive),Urls=[archive]};
            return await installer.PrepareAsync(package,archive);
        }
        var core=await Prepare("pawpatch-core",100,new(){{"d3d9.dll","D3D9"}});
        var runtime=await Prepare("arcane-runtime",500,new(){{"Mods/helper.dll","D3D9-helper"}});
        var vk=await Prepare(VulkanRenderer.PackageId,1900,new(){{"d3d9.dll","Vulkan"},{"Mods/helper.dll","Vulkan-helper"},{"DXVK-LICENSE.txt","license"}});
        var baseModules=new Dictionary<string,InstalledModule>{{"pawpatch-core",core},{"arcane-runtime",runtime}};
        var withVulkan=new Dictionary<string,InstalledModule>(baseModules){{VulkanRenderer.PackageId,vk}};
        async Task Apply(bool enabled)
        {
            var settings=new UserSettings{Channel="beta",ArcaneVulkan=enabled};
            await installer.ReconcileAsync(enabled?withVulkan:baseModules,settings:settings,releaseId:new('A',64));
            Check(await File.ReadAllTextAsync(Path.Combine(root,"d3d9.dll"))==(enabled?"Vulkan":"D3D9"),"renderer priority/restore");
            Check(await File.ReadAllTextAsync(Path.Combine(root,"Mods/helper.dll"))==(enabled?"Vulkan-helper":"D3D9-helper"),"helper restore");
            Check(File.Exists(Path.Combine(root,"DXVK-LICENSE.txt"))==enabled,"overlay-only file not removed");
            Check(installer.LoadState().AppliedSettings!.ArcaneVulkan==enabled,"applied preference");
            Check((await installer.VerifyAsync()).Count==0,"reconciliation integrity");
        }
        await Apply(false);await Apply(true);await Apply(false);
        var restored=await new PatchRecovery(root).RollbackAsync(installer.LoadState());
        Check(restored.AppliedSettings!.ArcaneVulkan&&await File.ReadAllTextAsync(Path.Combine(root,"d3d9.dll"))=="Vulkan","rollback renderer/state");
        Check((await installer.VerifyAsync()).Count==0,"rollback integrity");
        await Apply(false);
        Check(await File.ReadAllTextAsync(Path.Combine(root,"save.rsg"))=="user save sentinel","user data changed");
        Check(Directory.Exists(Path.Combine(root,".pawpatch/packages",VulkanRenderer.PackageId,"1.0.0")),"renderer cache discarded on off");
        Console.WriteLine($"VULKAN RENDERER PASS {checks}: local defaults/persistence, mode/release scope, package selection, native startup policy, off-on-off, rollback and user data.");
    }
}
