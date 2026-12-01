using System.ComponentModel;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace PawsPatchLauncher;

[JsonConverter(typeof(JsonStringEnumConverter<RebornInstallStage>))]
public enum RebornInstallStage { PrepareFolder, RequestTicket, Download, VerifyArchive, Extract, VerifyInstallation, Activate, Cleanup, Launch, SaveSettings, Catalog }

// Diagnostic allowlist: never serialize exception messages, stack traces, inner exceptions or download tickets.
public sealed record RebornOperationFailure(RebornInstallStage Stage, string Channel, string? InstallRoot, string? TargetPath,
    string ExceptionType, string HResult, int? Win32Code, bool FolderAccessDenied)
{
    public static RebornOperationFailure Create(Exception error, RebornInstallStage stage, string? root, string channel)
    {
        var code = error is Win32Exception native ? native.NativeErrorCode
            : ((uint)error.HResult & 0xFFFF0000) == 0x80070000 ? error.HResult & 0xFFFF : (int?)null;
        var safeRoot = LocalPath(root);
        var target = safeRoot is null || !RebornBuild.IsChannel(channel) ? null : Path.Combine(safeRoot, channel == "beta" ? "Beta" : "Release");
        return new(stage, RebornBuild.IsChannel(channel) ? channel : "unknown", safeRoot, target, error.GetType().Name,
            "0x" + error.HResult.ToString("X8", System.Globalization.CultureInfo.InvariantCulture), code,
            (error is UnauthorizedAccessException || code == 5) && stage is RebornInstallStage.PrepareFolder or RebornInstallStage.Extract or RebornInstallStage.VerifyInstallation or RebornInstallStage.Activate);
    }

    private static string? LocalPath(string? path)
    {
        // A selected local path is useful evidence. URLs, query strings and control characters are not paths to log.
        if (string.IsNullOrWhiteSpace(path) || path.Length > 32760 || path.Any(c => char.IsControl(c) || c is '?' or '*' or '"' or '<' or '>' or '|')
            || path.Length < 3 || !char.IsAsciiLetter(path[0]) || path[1] != ':' || path[2] is not ('\\' or '/')) return null;
        try { return Path.GetFullPath(path); }
        catch (Exception e) when (e is IOException or ArgumentException or NotSupportedException) { return null; }
    }

    public void Log(string? diagnosticRoot = null)
    {
        // Existing launcher-errors.log is included in diagnostic ZIPs, even when no original game is selected.
        var sanitized = new IOException("Reborn operation failure: " + JsonSerializer.Serialize(this));
        if (diagnosticRoot is null)
        {
            ActivityStore.Log(sanitized);
            ActionJournal.Record("reborn.failure", Stage + ";" + HResult);
        }
        else
        {
            try { RemovalSafety.CheckNoLinks(diagnosticRoot); Directory.CreateDirectory(diagnosticRoot); File.AppendAllText(Path.Combine(diagnosticRoot,"launcher-errors.log"),$"{DateTimeOffset.UtcNow:O} {sanitized}\n"); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        }
    }

    public string Message(string language)
    {
        if (FolderAccessDenied) return UiLanguages.Text(language, "Нет доступа к папке установки Reborn.", "Access to the Reborn installation folder is denied.");
        return Stage switch
        {
            RebornInstallStage.RequestTicket => UiLanguages.Text(language, "Не удалось получить разрешение на скачивание сборки.", "Could not obtain permission to download the build."),
            RebornInstallStage.Download => UiLanguages.Text(language, "Не удалось скачать сборку. Проверьте подключение и повторите попытку.", "Could not download the build. Check your connection and try again."),
            RebornInstallStage.VerifyArchive => UiLanguages.Text(language, "Архив сборки не прошёл проверку.", "The build archive failed verification."),
            RebornInstallStage.Launch => UiLanguages.Text(language, "Не удалось запустить установленную сборку.", "Could not start the installed build."),
            RebornInstallStage.SaveSettings => UiLanguages.Text(language, "Не удалось сохранить выбранную папку в настройках лаунчера.", "Could not save the selected folder in launcher settings."),
            _ => UiLanguages.Text(language, "Не удалось завершить установку. Существующие сборки и пользовательские данные сохранены.", "Could not complete the installation. Existing builds and user data were kept.")
        };
    }
}
