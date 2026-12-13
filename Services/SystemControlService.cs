using System.Diagnostics;
using System.Net.NetworkInformation;
using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace Win11Md3.Services;

public sealed record PowerStatusSnapshot(
    bool HasBattery,
    int BatteryPercent,
    bool IsCharging,
    bool IsBatterySaverOn,
    string DisplayText,
    string Glyph
);

public sealed record NetworkStatusSnapshot(
    bool IsConnected,
    bool IsWifi,
    string Label,
    string Glyph
);

public sealed record BrightnessSnapshot(
    bool IsSupported,
    int Percent,
    string StatusText
);

/// <summary>
/// Provides real Windows system controls using documented Win32/COM APIs:
/// Core Audio (IMMDeviceEnumerator / IAudioEndpointVolume), GetSystemPowerStatus,
/// DDC/CI monitor brightness (dxva2.dll), NetworkInterface + WLAN SSID,
/// and clean ms-settings / Win+Tab / Win+N handoffs for controls Windows restricts.
/// Never fabricates toggle states.
/// </summary>
public sealed class SystemControlService
{
    private DateTime _lastSsidCheck = DateTime.MinValue;
    private string? _cachedWifiSsid;

    // --- Real Master Volume (Windows Core Audio COM) ---

    public (bool Supported, int VolumePercent, bool IsMuted) GetMasterAudio()
    {
        try
        {
            var endpoint = GetAudioEndpointVolume();
            if (endpoint is null) return (false, 0, false);

            try
            {
                endpoint.GetMasterVolumeLevelScalar(out float level);
                endpoint.GetMute(out bool muted);
                return (true, (int)Math.Round(level * 100f), muted);
            }
            finally
            {
                Marshal.ReleaseComObject(endpoint);
            }
        }
        catch
        {
            return (false, 0, false);
        }
    }

    public bool SetMasterVolume(int percent)
    {
        try
        {
            var endpoint = GetAudioEndpointVolume();
            if (endpoint is null) return false;

            try
            {
                float scalar = Math.Clamp(percent, 0, 100) / 100f;
                int hr = endpoint.SetMasterVolumeLevelScalar(scalar, Guid.Empty);
                return hr == 0;
            }
            finally
            {
                Marshal.ReleaseComObject(endpoint);
            }
        }
        catch
        {
            return false;
        }
    }

    public bool ToggleMute()
    {
        try
        {
            var endpoint = GetAudioEndpointVolume();
            if (endpoint is null) return false;

            try
            {
                endpoint.GetMute(out bool muted);
                return endpoint.SetMute(!muted, Guid.Empty) == 0;
            }
            finally
            {
                Marshal.ReleaseComObject(endpoint);
            }
        }
        catch
        {
            return false;
        }
    }

    public string GetVolumeGlyph(int percent, bool isMuted)
    {
        if (isMuted || percent <= 0) return "\uE74F";
        if (percent < 33) return "\uE993";
        if (percent < 66) return "\uE994";
        return "\uE995";
    }

    // --- Real Battery & Power Status ---

    public PowerStatusSnapshot GetPowerStatus()
    {
        if (!GetSystemPowerStatus(out var status))
        {
            return new PowerStatusSnapshot(false, 100, true, false, "AC Power", "\uE83E");
        }

        bool noBattery = (status.BatteryFlag & 128) != 0 || status.BatteryLifePercent == 255;
        bool isCharging = status.ACLineStatus == 1;
        bool saver = (status.SystemStatusFlag & 1) != 0;

        if (noBattery)
        {
            return new PowerStatusSnapshot(false, 100, true, saver, "AC Power", "\uE83E");
        }

        int pct = Math.Clamp((int)status.BatteryLifePercent, 0, 100);
        string glyph = GetBatteryGlyph(pct, isCharging);
        string text = isCharging ? $"{pct}% (AC)" : $"{pct}%";
        return new PowerStatusSnapshot(true, pct, isCharging, saver, text, glyph);
    }

    private static string GetBatteryGlyph(int pct, bool charging)
    {
        int step = Math.Clamp((int)Math.Round(pct / 10.0), 0, 10);
        // Segoe Fluent Icons: EBA0..EBAA = discharging 0..100%, EBAB..EBB5 = charging 0..100%
        int code = (charging ? 0xEBAB : 0xEBA0) + step;
        return char.ConvertFromUtf32(code);
    }

    // --- Real Network & Wi-Fi Status ---

    public NetworkStatusSnapshot GetNetworkStatus()
    {
        try
        {
            var active = NetworkInterface.GetAllNetworkInterfaces()
                .Where(n => n.OperationalStatus == OperationalStatus.Up &&
                            n.NetworkInterfaceType != NetworkInterfaceType.Loopback &&
                            n.NetworkInterfaceType != NetworkInterfaceType.Tunnel)
                .ToList();

            var wifi = active.FirstOrDefault(n => n.NetworkInterfaceType == NetworkInterfaceType.Wireless80211);
            if (wifi is not null)
            {
                string ssid = GetCachedWifiSsid() ?? "Wi-Fi";
                return new NetworkStatusSnapshot(true, true, ssid, "\uE701");
            }

            var ethernet = active.FirstOrDefault(n => n.NetworkInterfaceType is NetworkInterfaceType.Ethernet or NetworkInterfaceType.GigabitEthernet);
            if (ethernet is not null)
            {
                return new NetworkStatusSnapshot(true, false, "Ethernet", "\uE839");
            }

            if (active.Count > 0)
            {
                return new NetworkStatusSnapshot(true, false, "Connected", "\uE774");
            }

            return new NetworkStatusSnapshot(false, false, "Offline", "\uF384");
        }
        catch
        {
            return new NetworkStatusSnapshot(false, false, "Network", "\uE701");
        }
    }

    private string? GetCachedWifiSsid()
    {
        if ((DateTime.UtcNow - _lastSsidCheck).TotalSeconds < 20)
        {
            return _cachedWifiSsid;
        }

        _lastSsidCheck = DateTime.UtcNow;
        try
        {
            var psi = new ProcessStartInfo
            {
                FileName = "netsh.exe",
                Arguments = "wlan show interfaces",
                RedirectStandardOutput = true,
                UseShellExecute = false,
                CreateNoWindow = true
            };
            using var proc = Process.Start(psi);
            if (proc is null) return _cachedWifiSsid;
            string output = proc.StandardOutput.ReadToEnd();
            proc.WaitForExit(1000);

            foreach (var line in output.Split('\n'))
            {
                var trimmed = line.Trim();
                if (trimmed.StartsWith("SSID", StringComparison.OrdinalIgnoreCase) &&
                    !trimmed.StartsWith("BSSID", StringComparison.OrdinalIgnoreCase))
                {
                    int colon = trimmed.IndexOf(':');
                    if (colon >= 0)
                    {
                        var ssid = trimmed[(colon + 1)..].Trim();
                        if (!string.IsNullOrWhiteSpace(ssid))
                        {
                            _cachedWifiSsid = ssid;
                            return ssid;
                        }
                    }
                }
            }
        }
        catch
        {
            // Keep prior cached value.
        }

        return _cachedWifiSsid;
    }

    // --- Real Wi-Fi & Bluetooth Radios (Direct WinRT Windows.Devices.Radios.Radio) ---

    public RadioSnapshot GetWifiRadio() => WindowsRadioService.GetRadioState(WindowsRadioKind.WiFi);
    public RadioSnapshot GetBluetoothRadio() => WindowsRadioService.GetRadioState(WindowsRadioKind.Bluetooth);
    public bool SetWifiRadio(bool on)
    {
        _lastSsidCheck = DateTime.MinValue;
        return WindowsRadioService.SetRadioState(WindowsRadioKind.WiFi, on);
    }
    public bool SetBluetoothRadio(bool on) => WindowsRadioService.SetRadioState(WindowsRadioKind.Bluetooth, on);

    // --- Real Windows Airplane Mode Read ---

    public bool IsAirplaneModeOn()
    {
        try
        {
            using var key = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\RadioManagement\SystemRadioState");
            if (key?.GetValue("") is int state)
            {
                return state == 1;
            }
        }
        catch { /* ignore */ }
        return false;
    }

    // --- Real Windows 11 System Dark / Light Mode Sync (HKCU user-mode) ---

    public static bool SetWindowsDarkMode(bool darkMode)
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(
                @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize",
                writable: true);
            if (key is null) return false;

            int lightVal = darkMode ? 0 : 1;
            key.SetValue("AppsUseLightTheme", lightVal, RegistryValueKind.DWord);
            key.SetValue("SystemUsesLightTheme", lightVal, RegistryValueKind.DWord);

            // Notify Windows Explorer, Settings, and all UWP/Win32 apps immediately
            _ = SendMessageTimeoutW(
                new nint(0xFFFF) /* HWND_BROADCAST */,
                0x001A /* WM_SETTINGCHANGE */,
                nint.Zero,
                "ImmersiveColorSet",
                0x0002 /* SMTO_ABORTIFHUNG */,
                400,
                out _);
            return true;
        }
        catch
        {
            return false;
        }
    }

    // --- Real Battery Saver / Energy Saver Toggle (powercfg user-mode) ---

    public bool ToggleBatterySaver()
    {
        try
        {
            var status = GetPowerStatus();
            // When plugged in on AC, Windows blocks DC-only Battery Saver; open Power Settings if on AC without battery saver
            if (status.IsCharging && !status.IsBatterySaverOn)
            {
                OpenWindowsSettings("ms-settings:powersleep");
                return false;
            }

            int targetThreshold = status.IsBatterySaverOn ? 20 : 100;
            RunQuiet("powercfg.exe", $"/setdcvalueindex SCHEME_CURRENT SUB_ENERGYSAVER ESBATTTHRESHOLD {targetThreshold}");
            RunQuiet("powercfg.exe", "/setactive SCHEME_CURRENT");
            return true;
        }
        catch
        {
            OpenWindowsSettings("ms-settings:powersleep");
            return false;
        }
    }

    public static void LaunchAccessibilityTool(string exeName)
    {
        try
        {
            Process.Start(new ProcessStartInfo { FileName = exeName, UseShellExecute = true });
        }
        catch { /* ignore */ }
    }

    private static void RunQuiet(string exe, string args)
    {
        using var p = Process.Start(new ProcessStartInfo
        {
            FileName = exe,
            Arguments = args,
            UseShellExecute = false,
            CreateNoWindow = true
        });
        p?.WaitForExit(1500);
    }

    // --- Real Display Brightness: WMI Laptop Panel (primary) + DDC/CI External Monitor (fallback) ---

    public BrightnessSnapshot GetDisplayBrightness(nint hwnd)
    {
        // 1. Primary: WMI WmiMonitorBrightness (built-in laptop/tablet displays via WbemScripting COM — zero NuGet packages)
        var wmi = TryGetWmiBrightness();
        if (wmi.HasValue)
        {
            return new BrightnessSnapshot(true, wmi.Value, $"{wmi.Value}%");
        }

        // 2. Fallback: External desktop monitor DDC/CI via dxva2.dll
        try
        {
            nint hMonitor = MonitorFromWindow(hwnd, 2 /* MONITOR_DEFAULTTONEAREST */);
            if (hMonitor == nint.Zero)
            {
                return new BrightnessSnapshot(false, 100, "Display brightness via Windows Settings");
            }

            if (!GetNumberOfPhysicalMonitorsFromHMONITOR(hMonitor, out uint count) || count == 0)
            {
                return new BrightnessSnapshot(false, 100, "Display brightness via Windows Settings");
            }

            var monitors = new PHYSICAL_MONITOR[count];
            if (!GetPhysicalMonitorsFromHMONITOR(hMonitor, count, monitors))
            {
                return new BrightnessSnapshot(false, 100, "Display brightness via Windows Settings");
            }

            try
            {
                if (GetMonitorBrightness(monitors[0].hPhysicalMonitor, out uint min, out uint cur, out uint max) && max > min)
                {
                    int pct = (int)Math.Round((cur - min) * 100.0 / (max - min));
                    return new BrightnessSnapshot(true, Math.Clamp(pct, 0, 100), $"{pct}%");
                }
            }
            finally
            {
                DestroyPhysicalMonitors(count, monitors);
            }
        }
        catch
        {
            // Monitor does not expose DDC/CI brightness.
        }

        return new BrightnessSnapshot(false, 100, "Display brightness via Windows Settings");
    }

    public bool SetDisplayBrightness(nint hwnd, int percent)
    {
        int clamped = Math.Clamp(percent, 0, 100);

        // 1. Primary: WMI WmiMonitorBrightnessMethods.WmiSetBrightness
        if (TrySetWmiBrightness(clamped))
        {
            return true;
        }

        // 2. Fallback: External monitor DDC/CI
        try
        {
            nint hMonitor = MonitorFromWindow(hwnd, 2);
            if (hMonitor == nint.Zero) return false;
            if (!GetNumberOfPhysicalMonitorsFromHMONITOR(hMonitor, out uint count) || count == 0) return false;

            var monitors = new PHYSICAL_MONITOR[count];
            if (!GetPhysicalMonitorsFromHMONITOR(hMonitor, count, monitors)) return false;

            try
            {
                if (GetMonitorBrightness(monitors[0].hPhysicalMonitor, out uint min, out _, out uint max) && max > min)
                {
                    uint target = (uint)Math.Round(min + (clamped / 100.0) * (max - min));
                    return SetMonitorBrightness(monitors[0].hPhysicalMonitor, target);
                }
            }
            finally
            {
                DestroyPhysicalMonitors(count, monitors);
            }
        }
        catch
        {
            // Ignore unsupported monitor.
        }

        return false;
    }

    public string? LastBrightnessError { get; private set; }
    private object? _wmiService;

    private dynamic? GetOrConnectWmiService()
    {
        if (_wmiService is not null)
        {
            return _wmiService;
        }

        var locatorType = Type.GetTypeFromProgID("WbemScripting.SWbemLocator");
        if (locatorType is null)
        {
            LastBrightnessError = "No SWbemLocator ProgID";
            return null;
        }

        object? locatorObj = Activator.CreateInstance(locatorType);
        if (locatorObj is null) return null;
        try
        {
            dynamic locator = locatorObj;
            _wmiService = locator.ConnectServer(".", @"root\wmi");
            return _wmiService;
        }
        finally
        {
            if (Marshal.IsComObject(locatorObj)) Marshal.ReleaseComObject(locatorObj);
        }
    }

    private int? TryGetWmiBrightness()
    {
        try
        {
            dynamic? service = GetOrConnectWmiService();
            if (service is null) return null;

            dynamic items = service.InstancesOf("WmiMonitorBrightness");
            foreach (dynamic item in items)
            {
                object raw = item.Properties_.Item("CurrentBrightness").Value;
                int val = Convert.ToInt32(raw);
                LastBrightnessError = null;
                return Math.Clamp(val, 0, 100);
            }
            LastBrightnessError = "Empty WmiMonitorBrightness result";
        }
        catch (Exception ex)
        {
            _wmiService = null;
            LastBrightnessError = ex.ToString();
        }
        return null;
    }

    private bool TrySetWmiBrightness(int percent)
    {
        try
        {
            dynamic? service = GetOrConnectWmiService();
            if (service is null) return false;

            int level = Math.Clamp(percent, 0, 100);
            dynamic items = service.InstancesOf("WmiMonitorBrightnessMethods");
            foreach (dynamic item in items)
            {
                item.WmiSetBrightness(1, level);
                LastBrightnessError = null;
                return true;
            }
        }
        catch (Exception ex)
        {
            _wmiService = null;
            LastBrightnessError = ex.ToString();
        }
        return false;
    }

    // --- Documented Windows Settings & Native Shell Handoffs ---

    public static void OpenWindowsSettings(string uri = "ms-settings:")
    {
        try
        {
            Process.Start(new ProcessStartInfo { FileName = uri, UseShellExecute = true });
        }
        catch { /* ignore */ }
    }

    public static void OpenNativeExplorer(string? path = null)
    {
        try
        {
            Process.Start(new ProcessStartInfo
            {
                FileName = "explorer.exe",
                Arguments = string.IsNullOrWhiteSpace(path) ? string.Empty : $"\"{path}\"",
                UseShellExecute = true
            });
        }
        catch { /* ignore */ }
    }

    public static void TriggerWinShortcut(ushort virtualKey)
    {
        var inputs = new INPUT[]
        {
            new() { type = 1, U = new InputUnion { ki = new KEYBDINPUT { wVk = 0x5B /* VK_LWIN */ } } },
            new() { type = 1, U = new InputUnion { ki = new KEYBDINPUT { wVk = virtualKey } } },
            new() { type = 1, U = new InputUnion { ki = new KEYBDINPUT { wVk = virtualKey, dwFlags = 2 /* KEYEVENTF_KEYUP */ } } },
            new() { type = 1, U = new InputUnion { ki = new KEYBDINPUT { wVk = 0x5B, dwFlags = 2 } } }
        };
        _ = SendInput((uint)inputs.Length, inputs, Marshal.SizeOf<INPUT>());
    }

    public static void OpenWindowsTaskView() => TriggerWinShortcut(0x09 /* VK_TAB */);
    public static void OpenWindowsNotifications() => TriggerWinShortcut(0x4E /* VK_N */);
    public static void LockSession() => LockWorkStation();

    // --- COM & Win32 Definitions ---

    private static IAudioEndpointVolume? GetAudioEndpointVolume()
    {
        var enumeratorType = Type.GetTypeFromCLSID(new Guid("BCDE0395-E52F-467C-8E3D-C4579291692E"));
        if (enumeratorType is null) return null;
        if (Activator.CreateInstance(enumeratorType) is not IMMDeviceEnumerator enumerator) return null;

        try
        {
            int hr = enumerator.GetDefaultAudioEndpoint(0 /* eRender */, 1 /* eMultimedia */, out var device);
            if (hr != 0 || device is null) return null;

            try
            {
                var iid = typeof(IAudioEndpointVolume).GUID;
                hr = device.Activate(ref iid, 23 /* CLSCTX_ALL */, nint.Zero, out var obj);
                return hr == 0 ? obj as IAudioEndpointVolume : null;
            }
            finally
            {
                Marshal.ReleaseComObject(device);
            }
        }
        finally
        {
            Marshal.ReleaseComObject(enumerator);
        }
    }

    [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IMMDeviceEnumerator
    {
        int EnumAudioEndpoints(int dataFlow, int stateMask, out nint devices);
        [PreserveSig] int GetDefaultAudioEndpoint(int dataFlow, int role, out IMMDevice endpoint);
    }

    [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IMMDevice
    {
        [PreserveSig] int Activate(ref Guid iid, int clsCtx, nint activationParams, [MarshalAs(UnmanagedType.IUnknown)] out object interfacePointer);
    }

    [ComImport, Guid("5CDF2C82-841E-4546-9722-0CF74078229A"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IAudioEndpointVolume
    {
        int RegisterControlChangeNotify(nint pNotify);
        int UnregisterControlChangeNotify(nint pNotify);
        int GetChannelCount(out uint channelCount);
        int SetMasterVolumeLevel(float levelDB, Guid eventContext);
        [PreserveSig] int SetMasterVolumeLevelScalar(float level, Guid eventContext);
        int GetMasterVolumeLevel(out float levelDB);
        [PreserveSig] int GetMasterVolumeLevelScalar(out float level);
        int SetChannelVolumeLevel(uint channelNumber, float levelDB, Guid eventContext);
        int SetChannelVolumeLevelScalar(uint channelNumber, float level, Guid eventContext);
        int GetChannelVolumeLevel(uint channelNumber, out float levelDB);
        int GetChannelVolumeLevelScalar(uint channelNumber, out float level);
        [PreserveSig] int SetMute([MarshalAs(UnmanagedType.Bool)] bool isMuted, Guid eventContext);
        [PreserveSig] int GetMute([MarshalAs(UnmanagedType.Bool)] out bool isMuted);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct SYSTEM_POWER_STATUS
    {
        public byte ACLineStatus;
        public byte BatteryFlag;
        public byte BatteryLifePercent;
        public byte SystemStatusFlag;
        public int BatteryLifeTime;
        public int BatteryFullLifeTime;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct PHYSICAL_MONITOR
    {
        public nint hPhysicalMonitor;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)]
        public string szPhysicalMonitorDescription;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct INPUT { public uint type; public InputUnion U; }

    [StructLayout(LayoutKind.Explicit)]
    private struct InputUnion { [FieldOffset(0)] public KEYBDINPUT ki; }

    [StructLayout(LayoutKind.Sequential)]
    private struct KEYBDINPUT
    {
        public ushort wVk;
        public ushort wScan;
        public uint dwFlags;
        public uint time;
        public nint dwExtraInfo;
    }

    [DllImport("kernel32.dll")] private static extern bool GetSystemPowerStatus(out SYSTEM_POWER_STATUS lpSystemPowerStatus);
    [DllImport("user32.dll")] private static extern nint MonitorFromWindow(nint hwnd, uint dwFlags);
    [DllImport("user32.dll")] private static extern uint SendInput(uint nInputs, INPUT[] pInputs, int cbSize);
    [DllImport("user32.dll")] private static extern bool LockWorkStation();
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern nint SendMessageTimeoutW(nint hWnd, uint Msg, nint wParam, string lParam, uint fuFlags, uint uTimeout, out nint lpdwResult);
    [DllImport("dxva2.dll")] private static extern bool GetNumberOfPhysicalMonitorsFromHMONITOR(nint hMonitor, out uint pdwNumberOfPhysicalMonitors);
    [DllImport("dxva2.dll")] private static extern bool GetPhysicalMonitorsFromHMONITOR(nint hMonitor, uint dwPhysicalMonitorArraySize, [Out] PHYSICAL_MONITOR[] pPhysicalMonitorArray);
    [DllImport("dxva2.dll")] private static extern bool DestroyPhysicalMonitors(uint dwPhysicalMonitorArraySize, PHYSICAL_MONITOR[] pPhysicalMonitorArray);
    [DllImport("dxva2.dll")] private static extern bool GetMonitorBrightness(nint hMonitor, out uint pdwMinimumBrightness, out uint pdwCurrentBrightness, out uint pdwMaximumBrightness);
    [DllImport("dxva2.dll")] private static extern bool SetMonitorBrightness(nint hMonitor, uint dwNewBrightness);
}
