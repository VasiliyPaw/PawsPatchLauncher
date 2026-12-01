using System.IO;
using System.IO.Compression;
using System.Net.Http;
using System.Reflection;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using PawsPatchLauncher;

namespace PreviewRenderer;

internal static class RebornFolderFailureChecks
{
    internal static void Run(string language,string output)
    {
        if(!ActivityStore.IsSmokeTest||!ActivityStore.Root.StartsWith("G:"))throw new InvalidOperationException("G fixture required");
        Directory.CreateDirectory(output);
        var fixture=Path.Combine(ActivityStore.Root,"folder-failure");Directory.CreateDirectory(fixture);
        var blocked=Path.Combine(fixture,"protected-parent");Directory.CreateDirectory(blocked);
        var available=Path.Combine(fixture,"writable-parent");Directory.CreateDirectory(available);
        new SettingsStore().Save(new UserSettings{Language=language,ModNoticeSeen=true,RebornChannel="beta",RebornPath=blocked});
        var w=new MainWindow(new LauncherConfiguration{FeedUrls=[],BetaFeedUrls=[],CacheRoot=Path.Combine(ActivityStore.Root,"cache")},null);
        const BindingFlags flags=BindingFlags.Instance|BindingFlags.NonPublic;
        object? Call(string name,params object?[] args)=>typeof(MainWindow).GetMethod(name,flags)!.Invoke(w,args);
        T Field<T>(string name)=>(T)typeof(MainWindow).GetField(name,flags)!.GetValue(w)!;
        void Set(string name,object? value)=>typeof(MainWindow).GetField(name,flags)!.SetValue(w,value);
        var count=0;void Check(bool ok,string why){if(!ok)throw new Exception("Reborn folder recovery: "+why);count++;}
        IEnumerable<T> Desc<T>(DependencyObject root) where T:DependencyObject
        {if(root is T value)yield return value;foreach(var child in LogicalTreeHelper.GetChildren(root).OfType<DependencyObject>())foreach(var item in Desc<T>(child))yield return item;}
        StackPanel Body()=>(StackPanel)w.FindName("RebornBody");
        Button Button(string name)=>Desc<Button>(Body()).Single(b=>b.Name==name);
        string Text()=>string.Join("\n",Desc<TextBlock>(Body()).Select(t=>t.Text));
        var directory=new DirectoryInfo(blocked);var original=directory.GetAccessControl();
        async Task Scenario()
        {
            var account=Field<AccountService>("_account");
            typeof(AccountService).GetField("_session",flags)!.SetValue(account,new AccountSession{UserId=Guid.NewGuid().ToString(),Nickname="fixture",PawsTeam=true});
            typeof(AccountService).GetProperty("State")!.SetValue(account,AccountState.SignedIn);
            Call("RenderAccount");Set("_activePage","reborn");
            if(ActivityStore.IsRebornInstallDiagnosticTest)
            {
                var restart=false;
                Set("_pendingLauncherUpdate",new LauncherRelease{Version="99.0.0",Size=1,Sha256=new string('A',64),Urls=["https://fixture.invalid/never.exe"]});
                Set("_restartLauncher",(Func<Task>)(()=>{restart=true;return Task.CompletedTask;}));
                Check(!await (Task<bool>)Call("InstallPendingLauncherUpdateAsync",false)!&&!restart,"private test launcher can replace/restart itself through public auto-update");
                Set("_pendingLauncherUpdate",null);
            }
            var archive=Path.Combine(fixture,"fixture.zip");
            using(var zip=ZipFile.Open(archive,ZipArchiveMode.Create)){using var writer=new StreamWriter(zip.CreateEntry("KohanReborn.exe").Open());writer.Write("synthetic fixture only; never execute");}
            var build=new RebornBuild(Guid.NewGuid(),"beta","0.94.7",new FileInfo(archive).Length,await CryptoAndIO.Sha256Async(archive),"KohanReborn.exe",DateTimeOffset.UtcNow,new());
            var stable=build with{Id=Guid.NewGuid(),Channel="stable"};
            await RebornInstall.InstallAsync(blocked,stable,archive,()=>Task.CompletedTask,default,new RebornMaintenance(Path.Combine(fixture,"user-data")));
            var oldStable=RebornInstall.Executable(blocked,stable);var stableHash=await CryptoAndIO.Sha256Async(oldStable);
            var userFile=Path.Combine(Path.GetDirectoryName(oldStable)!,"user-save.sav");File.WriteAllText(userFile,"keep existing save");
            var ticketCalls=0;var downloads=0;var pickerCalls=0;
            Set("_rebornBuilds",(IReadOnlyList<RebornBuild>)new[]{build});
            Set("_rebornCatalogOverride",(Func<CancellationToken,Task<IReadOnlyList<RebornBuild>>>)(_=>Task.FromResult<IReadOnlyList<RebornBuild>>([build])));
            Set("_rebornTicketOverride",(Func<RebornBuild,CancellationToken,Task<RebornTicket>>)((requested,_)=>{ticketCalls++;return Task.FromResult(new RebornTicket(requested,new Uri("https://fixture.invalid/?sig=secret-signature"),DateTimeOffset.UtcNow.AddMinutes(1)));}));
            Set("_rebornDownloadOverride",(Func<RebornTicket,string,IProgress<(long Received,long Total)>,CancellationToken,Task>)((_,target,progress,_)=>{downloads++;Directory.CreateDirectory(Path.GetDirectoryName(target)!);File.Copy(archive,target,false);return Task.CompletedTask;}));
            Call("RenderReborn");
            Check(Button("RebornChangeFolderButton").IsEnabled&&Text().Contains(blocked),"saved folder or permanent change button missing");
            var denied=directory.GetAccessControl();denied.AddAccessRule(new FileSystemAccessRule(WindowsIdentity.GetCurrent().User!,FileSystemRights.CreateDirectories,AccessControlType.Deny));directory.SetAccessControl(denied);
            await (Task)Call("RebornActionAsync",false)!;
            var failure=Field<RebornOperationFailure>("_rebornFailure");
            Check(failure.FolderAccessDenied&&failure.Stage==RebornInstallStage.PrepareFolder&&failure.Win32Code==5&&failure.HResult=="0x80070005","real Windows ACL denial not surfaced accurately");
            Check(ticketCalls==0&&downloads==0,"download/ticket requested before checking writable destination");
            Check(!Field<bool>("_rebornBusy")&&Button("RebornChangeFolderButton").IsEnabled&&Button("RebornChooseWritableFolderButton").IsEnabled,"failure left folder recovery disabled");
            Check(Text().Contains(failure.Message(language))&&Text().Contains(Path.Combine(blocked,"Beta"))&&Text().Contains(UiLanguages.Text(language,"Выберите другую локальную папку, доступную для записи.","Choose another local folder that you can write to.")),"permission reason, path or actionable guidance missing");
            Check(!Directory.Exists(Path.Combine(blocked,"Beta"))&&RebornInstall.Installed(blocked,"beta") is null,"failed install activated a build");
            await (Task)Call("LoadRebornCatalogAsync")!;
            Check(Equals(Field<RebornOperationFailure>("_rebornFailure"),failure)&&Text().Contains(failure.Message(language)),"background catalog refresh hid actionable failure");
            // Actual controls, rendered without showing the launcher or any native game window.
            var body=Body();var scroll=(ScrollViewer)body.Parent;scroll.Content=null;
            var image=new Border{Width=980,Padding=new Thickness(24),Background=new SolidColorBrush(Color.FromRgb(11,25,44)),Child=body};
            image.Measure(new Size(980,double.PositiveInfinity));image.Arrange(new Rect(new Point(),image.DesiredSize));image.UpdateLayout();
            var bitmap=new RenderTargetBitmap(980,(int)Math.Ceiling(image.ActualHeight),96,96,PixelFormats.Pbgra32);bitmap.Render(image);
            var png=new PngBitmapEncoder();png.Frames.Add(BitmapFrame.Create(bitmap));using(var file=File.Create(Path.Combine(output,"reborn-folder-denied-"+language+".png")))png.Save(file);
            image.Child=null;scroll.Content=body;
            Set("_rebornFolderPickerOverride",(Func<string?>)(()=>{pickerCalls++;return null;}));Button("RebornChangeFolderButton").RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
            Check(Field<UserSettings>("_settings").RebornPath==blocked&&Equals(Field<RebornOperationFailure>("_rebornFailure"),failure),"cancelled folder choice changed settings/error");
            Set("_rebornFolderPickerOverride",(Func<string?>)(()=>{pickerCalls++;return available;}));Button("RebornChooseWritableFolderButton").RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
            Check(new SettingsStore().Load().RebornPath==available&&Field<RebornOperationFailure?>("_rebornFailure") is null&&Text().Contains(available),"new folder not saved/displayed or old failure retained");
            Check(!Directory.EnumerateFileSystemEntries(available).Any()&&ticketCalls==0,"changing folder moved files or began installation");
            Set("_rebornBusy",true);Call("RenderReborn");var previousPickerCalls=pickerCalls;Call("ChangeRebornInstallFolder");
            Check(!Button("RebornChangeFolderButton").IsEnabled&&pickerCalls==previousPickerCalls,"folder can change during active installation");
            Set("_rebornBusy",false);Call("RenderReborn");await (Task)Call("RebornActionAsync",false)!;
            Check(RebornInstall.Installed(available,"beta")?.Id==build.Id&&ticketCalls==2&&downloads==1,"ordinary Install did not succeed in the newly selected writable folder");
            Check(await CryptoAndIO.Sha256Async(oldStable)==stableHash&&File.ReadAllText(userFile)=="keep existing save"&&RebornInstall.Installed(blocked,"stable")?.Id==stable.Id,"folder change moved/deleted old build or user data");
            var updated=build with{Id=Guid.NewGuid(),Version="0.94.8"};Set("_rebornBuilds",(IReadOnlyList<RebornBuild>)new[]{updated});
            Set("_rebornDownloadOverride",(Func<RebornTicket,string,IProgress<(long Received,long Total)>,CancellationToken,Task>)((_,_,_,_)=>throw new HttpRequestException("Bearer secret-token https://fixture.invalid/?sig=secret-signature")));
            await (Task)Call("RebornActionAsync",false)!;
            Check(Field<RebornOperationFailure>("_rebornFailure").Stage==RebornInstallStage.Download&&RebornInstall.Installed(available,"beta")?.Id==build.Id,"failed download changed active build or lost failure stage");
            var log=File.ReadAllText(Path.Combine(ActivityStore.Root,"launcher-errors.log"));
            Check(log.Contains("PrepareFolder")&&log.Contains("0x80070005")&&log.Contains("Download")&&!log.Contains("secret-")&&!log.Contains("sig="),"missing diagnostics or leaked network secret");
            if(language=="ru")
            {
                var zip=await DiagnosticsCollector.CreateLauncherOnlyAsync(Path.Combine(fixture,"diagnostics.zip"));
                using var diagnostic=ZipFile.OpenRead(zip);using var reader=new StreamReader(diagnostic.GetEntry("launcher/launcher-errors.log")!.Open());
                var archived=reader.ReadToEnd();Check(archived.Contains("PrepareFolder")&&archived.Contains("0x80070005")&&!archived.Contains("secret-"),"diagnostic ZIP omitted failure or leaked secrets");
            }
            Check(!w.IsLoaded&&!w.IsVisible,"launcher window shown during fixture");
            File.WriteAllText(Path.Combine(output,"reborn-folder-errors-"+language+".json"),JsonSerializer.Serialize(new{passed=true,language,checks=count,realAclDenial=true,gameLaunched=false,launcherWindowShown=false}));
            Console.WriteLine($"REBORN FOLDER ERRORS PASS {count} {language}: real ACL Win32 5, persistent reason/path, picker/cancel, writable install, retained user files, sanitized archive; no game run");
        }
        try
        {
            var task=w.Dispatcher.InvokeAsync(Scenario).Task.Unwrap();var frame=new DispatcherFrame();var deadline=new DispatcherTimer{Interval=TimeSpan.FromSeconds(60)};
            deadline.Tick+=(_,_)=>frame.Continue=false;_=task.ContinueWith(_=>w.Dispatcher.BeginInvoke(()=>frame.Continue=false));deadline.Start();Dispatcher.PushFrame(frame);deadline.Stop();
            if(!task.IsCompleted)throw new TimeoutException("Reborn folder fixture");task.GetAwaiter().GetResult();
        }
        finally {directory.SetAccessControl(original);w.Close();}
    }
}
