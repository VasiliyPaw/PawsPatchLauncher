using System.Text.Json;
using PawsPatchLauncher;

internal static class RebornFailureTests
{
    internal static int Run(string root)
    {
        var count=0;void Check(bool ok,string why){if(!ok)throw new Exception("Reborn failure diagnostics: "+why);count++;}
        var denied=RebornOperationFailure.Create(new UnauthorizedAccessException("secret-token; https://example.invalid/?sig=secret-signature"),RebornInstallStage.PrepareFolder,@"C:\Program Files","beta");
        Check(denied.FolderAccessDenied&&denied.Win32Code==5&&denied.HResult=="0x80070005","access-denied mapping");
        Check(denied.TargetPath==@"C:\Program Files\Beta","precise Beta target");
        Check(RebornOperationFailure.Create(new System.ComponentModel.Win32Exception(5),RebornInstallStage.PrepareFolder,@"C:\Program Files","stable").TargetPath==@"C:\Program Files\Release","stable target mapping");
        Check(!RebornOperationFailure.Create(new UnauthorizedAccessException(),RebornInstallStage.Download,@"C:\Program Files","beta").FolderAccessDenied,"cache download access misreported as install-folder access");
        Check(!RebornOperationFailure.Create(new IOException("sharing",unchecked((int)0x80070020)),RebornInstallStage.PrepareFolder,@"C:\Program Files","beta").FolderAccessDenied,"sharing violation misreported as permission denial");
        var malformed=RebornOperationFailure.Create(new HttpRequestException("Bearer secret-token; https://example.invalid/?sig=secret-signature"),RebornInstallStage.Download,"https://example.invalid/?sig=secret-root","beta");
        Check(malformed.InstallRoot is null&&malformed.TargetPath is null,"URL entered diagnostics as a path");
        var directory=Path.Combine(root,"reborn-error-diagnostics");denied.Log(directory);malformed.Log(directory);
        var text=File.ReadAllText(Path.Combine(directory,"launcher-errors.log"));
        Check(text.Contains("PrepareFolder")&&text.Contains("0x80070005")&&text.Contains("Win32Code"),"stage/code missing from diagnostic log");
        Check(!text.Contains("secret-")&&!text.Contains("sig=")&&!text.Contains("Bearer")&&!text.Contains("https:"),"secret/URL leaked via exception or path");
        Check(!JsonSerializer.Serialize(malformed).Contains("example.invalid"),"structured diagnostic retained request URL");
        foreach(var lang in new[]{"ru","en","uk","cs","de","fr"})
            Check(denied.Message(lang).Length>12&&(lang is "ru" or "en"||denied.Message(lang)!=denied.Message("en")),"missing localized permission guidance: "+lang);
        Console.WriteLine($"REBORN FAILURE DIAGNOSTICS PASS {count}: path, stage, Windows error code and secret allowlist");return count;
    }
}
