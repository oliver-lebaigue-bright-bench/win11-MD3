using System.IO;
using System.Text.Json;
using Microsoft.Win32;
using Win11Md3.Models;

namespace Win11Md3.Services;

public sealed class SettingsService
{
    private const string RunRegistryPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string RunValueName = "Windows11MD3";

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true
    };

    public string SettingsDirectory { get; }
    public string SettingsFilePath { get; }
    public string BackupFilePath { get; }
    public DateTime? LastSavedUtc { get; private set; }
    public string? PreviousAppVersion { get; private set; }
    public AppSettings Current { get; private set; }

    public event EventHandler? SettingsChanged;

    public SettingsService()
    {
        SettingsDirectory = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "Windows11MD3");
        SettingsFilePath = Path.Combine(SettingsDirectory, "settings.json");
        BackupFilePath = Path.Combine(SettingsDirectory, "settings.json.bak");
        Current = Load();
    }

    private AppSettings Load()
    {
        AppSettings? parsed = TryLoadFrom(SettingsFilePath) ?? TryLoadFrom(BackupFilePath);
        if (parsed is not null)
        {
            int loadedVersion = parsed.SchemaVersion;
            string? loadedAppVersion = parsed.LastAppVersion;
            if (!string.IsNullOrWhiteSpace(loadedAppVersion) &&
                !string.Equals(loadedAppVersion, AppVersionInfo.SemanticVersion, StringComparison.OrdinalIgnoreCase))
            {
                PreviousAppVersion = loadedAppVersion;
            }

            parsed.Normalize();
            parsed.LastAppVersion = AppVersionInfo.SemanticVersion;
            parsed.LaunchAtSignIn = IsStartupRegistered();
            if (File.Exists(SettingsFilePath))
            {
                try { LastSavedUtc = File.GetLastWriteTimeUtc(SettingsFilePath); } catch { /* ignore */ }
            }

            // Seamlessly migrate older settings files forward while preserving all user choices
            if (loadedVersion < AppSettings.CurrentSchemaVersion ||
                !string.Equals(loadedAppVersion, AppVersionInfo.SemanticVersion, StringComparison.OrdinalIgnoreCase))
            {
                Current = parsed;
                Save(notify: false);
            }

            return parsed;
        }

        var defaults = new AppSettings
        {
            LastAppVersion = AppVersionInfo.SemanticVersion,
            LaunchAtSignIn = IsStartupRegistered()
        };
        defaults.Normalize();
        return defaults;
    }

    private static AppSettings? TryLoadFrom(string path)
    {
        try
        {
            if (!File.Exists(path)) return null;
            var json = File.ReadAllText(path);
            if (string.IsNullOrWhiteSpace(json)) return null;
            return JsonSerializer.Deserialize<AppSettings>(json, JsonOptions);
        }
        catch
        {
            return null;
        }
    }

    public void Save() => Save(notify: true);

    private void Save(bool notify)
    {
        Current.LastAppVersion = AppVersionInfo.SemanticVersion;
        Current.Normalize();

        try
        {
            Directory.CreateDirectory(SettingsDirectory);
            string serialized = JsonSerializer.Serialize(Current, JsonOptions);
            string tempPath = SettingsFilePath + ".tmp";

            File.WriteAllText(tempPath, serialized);
            if (File.Exists(SettingsFilePath))
            {
                try { File.Copy(SettingsFilePath, BackupFilePath, overwrite: true); } catch { /* ignore backup error */ }
            }
            File.Move(tempPath, SettingsFilePath, overwrite: true);
            LastSavedUtc = DateTime.UtcNow;
        }
        catch
        {
            // Ignore write errors in restricted paths.
        }

        if (notify)
        {
            SettingsChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    public bool IsStartupRegistered()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunRegistryPath, writable: false);
            return key?.GetValue(RunValueName) is string val && !string.IsNullOrWhiteSpace(val);
        }
        catch
        {
            return false;
        }
    }

    public void SetLaunchAtSignIn(bool enabled)
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunRegistryPath, writable: true);
            if (key is null) return;

            if (enabled)
            {
                string? exePath = Environment.ProcessPath;
                if (!string.IsNullOrWhiteSpace(exePath))
                {
                    key.SetValue(RunValueName, $"\"{exePath}\"");
                }
            }
            else
            {
                key.DeleteValue(RunValueName, throwOnMissingValue: false);
            }
        }
        catch
        {
            // Never elevate or throw on restricted HKCU run policies.
        }

        Current.LaunchAtSignIn = IsStartupRegistered();
        Save();
    }

    /// <summary>
    /// Cleanly removes opt-in startup registration and resets all companion settings.
    /// Does not modify any Windows OS settings or system binaries.
    /// </summary>
    public void RestoreWindowsDefaults()
    {
        SetLaunchAtSignIn(false);
        Current = new AppSettings();
        try
        {
            if (File.Exists(SettingsFilePath))
            {
                File.Delete(SettingsFilePath);
            }
            if (File.Exists(BackupFilePath))
            {
                File.Delete(BackupFilePath);
            }
        }
        catch
        {
            // Ignore file lock issues.
        }

        SettingsChanged?.Invoke(this, EventArgs.Empty);
    }
}
