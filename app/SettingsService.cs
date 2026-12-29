using System.IO;
using System.Text.Json;
using Microsoft.Win32;

namespace TinyCalc;

public sealed class AppSettings
{
    public double? Left { get; set; }
    public double? Top { get; set; }
    public double? Width { get; set; } = 440;
    public double? Height { get; set; } = 70;
    public bool StartWithWindows { get; set; }
    public bool AlwaysOnTop { get; set; }
    public string FontName { get; set; } = "Consolas";
    public double FontSize { get; set; } = 16;
    public bool HideAfterRun { get; set; }          // default: do NOT hide after launching a command
    public bool DockToTaskbar { get; set; }         // stick to the bottom edge, just above the taskbar
    public string DockPosition { get; set; } = "Left"; // Left | Center | Right
    public bool UseFloatingBall { get; set; }       // floating ball; main hides only when covered by other windows
    public double BallSize { get; set; } = 36;      // ball diameter in DIPs (28..56)
    public double BallOpacity { get; set; } = 0.7;  // ball opacity (0.2..1.0)
    public double? BallLeft { get; set; }
    public double? BallTop { get; set; }
    public bool ShowTitleBar { get; set; } = true;  // legacy (v0.0.2): kept for migration only
    /// <summary>Always | ActiveOnly | Never. Null until migrated from the legacy bool.</summary>
    public string? TitleBarMode { get; set; }
    public List<string> History { get; set; } = new();
}

public static class SettingsService
{
    private const string RunKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string RunValueName = "TinyCalc";

    public static string Dir =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "TinyCalc");

    private static string FilePath => Path.Combine(Dir, "settings.json");

    public static AppSettings Load()
    {
        AppSettings s;
        try
        {
            s = File.Exists(FilePath)
                ? JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(FilePath)) ?? new AppSettings()
                : new AppSettings();
        }
        catch { s = new AppSettings(); }
        // Migrate the v0.0.2 bool into the mode (only when the mode was never saved).
        if (string.IsNullOrEmpty(s.TitleBarMode))
            s.TitleBarMode = s.ShowTitleBar ? "Always" : "Never";
        return s;
    }

    public static void Save(AppSettings s)
    {
        try
        {
            Directory.CreateDirectory(Dir);
            File.WriteAllText(FilePath, JsonSerializer.Serialize(s, new JsonSerializerOptions { WriteIndented = true }));
        }
        catch { /* settings are best-effort */ }
    }

    /// <summary>
    /// Register/unregister the app in HKCU Run. Returns null on success,
    /// otherwise an error message (never fails silently).
    /// v0.0.8 fixes: create the Run key if missing (OpenSubKey returned null
    /// on profiles without it), clear a Task Manager "disabled" flag in
    /// StartupApproved, and verify the written value by reading it back.
    /// </summary>
    public static string? ApplyStartup(bool enable)
    {
        try
        {
            if (enable)
            {
                string exe = Environment.ProcessPath ?? "";
                if (exe.Length == 0) return "実行ファイルの場所を取得できませんでした";
                string command = $"\"{exe}\"";
                using (var key = Registry.CurrentUser.CreateSubKey(RunKeyPath))
                {
                    key.SetValue(RunValueName, command, RegistryValueKind.String);
                }
                // If the entry was ever disabled in Task Manager, Windows keeps a
                // disabled flag here and the Run value alone will not start the app.
                try
                {
                    using var approved = Registry.CurrentUser.OpenSubKey(
                        @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run", writable: true);
                    approved?.DeleteValue(RunValueName, throwOnMissingValue: false);
                }
                catch { /* no approved key: nothing to clear */ }
                string? written = GetStartupCommand();
                if (!string.Equals(written, command, StringComparison.OrdinalIgnoreCase))
                    return $"登録を確認できませんでした (読み戻し: {written ?? "なし"})";
                return null;
            }
            else
            {
                using var key = Registry.CurrentUser.OpenSubKey(RunKeyPath, writable: true);
                key?.DeleteValue(RunValueName, throwOnMissingValue: false);
                return null;
            }
        }
        catch (Exception ex)
        {
            return ex.Message;
        }
    }

    /// <summary>The command currently registered in HKCU Run, or null.</summary>
    public static string? GetStartupCommand()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunKeyPath, writable: false);
            return key?.GetValue(RunValueName) as string;
        }
        catch { return null; }
    }

    public static bool IsStartupRegistered() => GetStartupCommand() != null;
}
