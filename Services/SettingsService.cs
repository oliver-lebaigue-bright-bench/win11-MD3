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
        WriteIndented = true
    };

    public string SettingsDirectory { get; }
    public string SettingsFilePath { get; }
    public AppSettings Current { get; private set; }

    public event EventHandler? SettingsChanged;

    public SettingsService()
    {
        SettingsDirectory = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "Windows11MD3");
        SettingsFilePath = Path.Combine(SettingsDirectory, "settings.json");
        Current = Load();
    }

    private AppSettings Load()
    {
        try
        {
            if (File.Exists(SettingsFilePath))
            {
                var json = File.ReadAllText(SettingsFilePath);
                var parsed = JsonSerializer.Deserialize<AppSettings>(json, JsonOptions);
                if (parsed is not null)
                {
                    parsed.LaunchAtSignIn = IsStartupRegistered();
                    return parsed;
                }
            }
        }
        catch
        {
            // Fall back to defaults on corrupt settings file.
        }

        return new AppSettings
        {
            LaunchAtSignIn = IsStartupRegistered()
        };
    }

    public void Save()
    {
        try
        {
            Directory.CreateDirectory(SettingsDirectory);
            File.WriteAllText(SettingsFilePath, JsonSerializer.Serialize(Current, JsonOptions));
        }
        catch
        {
            // Ignore write errors in restricted paths.
        }

        SettingsChanged?.Invoke(this, EventArgs.Empty);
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
        }
        catch
        {
            // Ignore file lock issues.
        }

        SettingsChanged?.Invoke(this, EventArgs.Empty);
    }
}
