using System.Text.Json;

namespace GhaziBoostX.Desktop.Infrastructure;

public static class AppPaths
{
    public static string Root { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "GhaziBoostX");

    public static string Journal => Path.Combine(Root, "change-journal.json");
    public static string Settings => Path.Combine(Root, "settings.json");
    public static string LogFile => Path.Combine(Root, "logs", $"app-{DateTime.Now:yyyyMMdd}.log");
    public static string Reports => Path.Combine(Root, "reports");

    public static void EnsureCreated()
    {
        Directory.CreateDirectory(Root);
        Directory.CreateDirectory(Path.GetDirectoryName(LogFile)!);
        Directory.CreateDirectory(Reports);
    }
}

public static class Log
{
    private static readonly object Gate = new();

    public static void Info(string message) => Write("INFO", message);
    public static void Error(string message, Exception? ex = null) => Write("ERROR", ex is null ? message : $"{message} :: {ex}");

    private static void Write(string level, string message)
    {
        try
        {
            lock (Gate)
                File.AppendAllText(AppPaths.LogFile, $"{DateTime.Now:HH:mm:ss.fff} [{level}] {message}{Environment.NewLine}");
        }
        catch { /* logging must never crash the app */ }
    }
}

public sealed class AppSettings
{
    public string? GameLoopPath { get; set; }
    public string SelectedGameId { get; set; } = "pubg-mobile";
    public DateTimeOffset? LastOptimization { get; set; }

    public static AppSettings Load()
    {
        try
        {
            if (File.Exists(AppPaths.Settings))
                return JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(AppPaths.Settings)) ?? new AppSettings();
        }
        catch (Exception ex) { Log.Error("Settings load failed, using defaults", ex); }
        return new AppSettings();
    }

    public void Save()
    {
        try { File.WriteAllText(AppPaths.Settings, JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true })); }
        catch (Exception ex) { Log.Error("Settings save failed", ex); }
    }
}
