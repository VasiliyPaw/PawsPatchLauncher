using System.IO;
using System.Reflection;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using PawsPatchLauncher;

namespace PreviewRenderer;
internal static class VulkanUiChecks
{
    internal static void Run(string language,string output,string repo)
    {
        if(!ActivityStore.IsSmokeTest||ActivityStore.LocalTestProfile is null)throw new InvalidOperationException("Isolated profile required");
        var envelope=JsonSerializer.Deserialize(File.ReadAllText(Path.Combine(repo,"feed/v3/beta.json")),LauncherJsonContext.Default.SignedFeedEnvelope)!;
        var feed=JsonSerializer.Deserialize(Convert.FromBase64String(envelope.Payload),LauncherJsonContext.Default.ChannelManifest)!;
        feed.Packages.RemoveAll(p=>p.Id==VulkanRenderer.PackageId);
        var package=new PackageRelease{Id=VulkanRenderer.PackageId,Version="0.6.1-beta.1",Priority=1900,Mods=[GameMod.ArcaneWars],ExecutableIndependent=false};feed.Packages.Add(package);
        var w=new MainWindow(new LauncherConfiguration{FeedUrls=[],BetaFeedUrls=[]},null);
        const BindingFlags flags=BindingFlags.Instance|BindingFlags.NonPublic;
        void Set(string n,object v)=>typeof(MainWindow).GetField(n,flags)!.SetValue(w,v);
        object? Call(string n,params object?[] a)=>typeof(MainWindow).GetMethod(n,flags)!.Invoke(w,a);
        T C<T>(string n)=>(T)w.FindName(n);
        int checks=0;void Check(bool v,string m){checks++;if(!v)throw new Exception("Vulkan UI: "+m);}
        var prefs=new UserSettings{Mod=GameMod.ArcaneWars,Channel="beta",Language=language,ModNoticeSeen=true};
        try
        {
            FixtureAccess.AllowArcaneWars(w);Set("_settings",prefs);Set("_channel",feed);Set("_latestChannel",feed);Set("_offeredModChannel",feed);Set("_compatibilityState",GameCompatibilityState.Supported);
            Call("ApplyLanguage");Call("SetActivePage","modules");Call("RefreshVulkanControls");
            Check(C<Border>("VulkanCard").Visibility==Visibility.Visible,"eligible toggle hidden");
            Check(C<CheckBox>("VulkanToggle").IsChecked==false,"old profile not off");
            C<CheckBox>("VulkanToggle").IsChecked=true;Call("VulkanChanged",C<CheckBox>("VulkanToggle"),new RoutedEventArgs());
            Check(prefs.ArcaneVulkan&&new SettingsStore().Load().ArcaneVulkan,"click not persisted");
            foreach(var mod in new[]{GameMod.Vanilla,GameMod.Immortals})
            {prefs.Mod=mod;Call("RefreshVulkanControls");Check(C<Border>("VulkanCard").Visibility==Visibility.Collapsed&&prefs.ArcaneVulkan,"mod scope/preference");}
            prefs.Mod=GameMod.ArcaneWars;prefs.Channel="stable";Call("RefreshVulkanControls");Check(C<Border>("VulkanCard").Visibility==Visibility.Collapsed,"stable visible");prefs.Channel="beta";
            prefs.DataOnly=true;Call("RefreshVulkanControls");Check(C<Border>("VulkanCard").Visibility==Visibility.Collapsed,"DataOnly visible");prefs.DataOnly=false;
            prefs.PawPatchEnabled=false;Call("RefreshVulkanControls");Check(C<Border>("VulkanCard").Visibility==Visibility.Collapsed,"patch off visible");prefs.PawPatchEnabled=true;
            feed.Packages.Remove(package);Call("RefreshVulkanControls");Check(C<Border>("VulkanCard").Visibility==Visibility.Collapsed,"old release visible");feed.Packages.Add(package);
            Set("_busy",true);Call("RefreshVulkanControls");Check(!C<CheckBox>("VulkanToggle").IsEnabled,"busy toggle enabled");Set("_busy",false);Call("RefreshVulkanControls");
            Check(language=="en"||language=="ru"||C<TextBlock>("VulkanDescription").Text!=new PawsPatchLauncher.Localization("en")["modules.vulkan.desc"],"missing translation");
            var content=(FrameworkElement)w.Content;content.Measure(new Size(1440,1080));content.Arrange(new Rect(0,0,1440,1080));content.UpdateLayout();
            var card=C<Border>("VulkanCard");Check(card.ActualHeight>50,"empty card");
            var draw=new DrawingVisual();using(var dc=draw.RenderOpen())dc.DrawRectangle(new VisualBrush(card),null,new Rect(0,0,card.ActualWidth,card.ActualHeight));
            var bitmap=new RenderTargetBitmap((int)Math.Ceiling(card.ActualWidth),(int)Math.Ceiling(card.ActualHeight),96,96,PixelFormats.Pbgra32);bitmap.Render(draw);
            Directory.CreateDirectory(output);using(var stream=File.Create(Path.Combine(output,"vulkan-"+language+".png"))){var png=new PngBitmapEncoder();png.Frames.Add(BitmapFrame.Create(bitmap));png.Save(stream);}
            C<CheckBox>("VulkanToggle").IsChecked=false;Call("VulkanChanged",C<CheckBox>("VulkanToggle"),new RoutedEventArgs());Check(!prefs.ArcaneVulkan,"off click ignored");
            Console.WriteLine($"VULKAN UI PASS {checks} {language}: real toggle, persistence, release/mode/master/data scope and busy state.");
        }
        finally{w.Close();}
    }
}
