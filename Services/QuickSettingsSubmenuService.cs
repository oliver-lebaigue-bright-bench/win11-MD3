using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace Win11Md3.Services;

public sealed record WifiNetworkItem(
    string Ssid,
    int SignalPercent,
    bool IsSecured,
    bool IsConnected,
    bool HasSavedProfile,
    string SignalGlyph
);

public sealed record BluetoothDeviceItem(
    string Name,
    ulong Address,
    bool IsConnected,
    string StatusText,
    string Glyph
);

public sealed record AudioOutputDeviceItem(
    string Id,
    string Name,
    bool IsDefault
);

public sealed record AccessibilityToolItem(
    string Key,
    string Title,
    string Subtitle,
    string Glyph,
    bool IsActive
);

/// <summary>
/// Provides real, live Windows 11 data and actions for the Quick Settings inline sub-pages:
/// Wi-Fi networks (netsh wlan), Bluetooth paired devices (bthprops.cpl),
/// Audio output endpoints (Core Audio COM + PolicyConfig), and Accessibility tools.
/// </summary>
public sealed class QuickSettingsSubmenuService
{
    // --- 1. Real Wi-Fi Networks (Native Win32 wlanapi.dll: WlanScan + WlanGetAvailableNetworkList) ---

    private const uint WlanAvailableNetworkConnected = 0x00000001;
    private const uint WlanAvailableNetworkHasProfile = 0x00000002;
    private const uint WlanAvailableNetworkIncludeAllAdhocProfiles = 0x00000001;
    private const uint WlanAvailableNetworkIncludeAllManualHiddenProfiles = 0x00000002;

    /// <summary>
    /// Triggers a real hardware Wi-Fi scan on all active wireless interfaces via wlanapi.dll.
    /// </summary>
    public bool TriggerWifiScan()
    {
        if (WlanOpenHandle(2, nint.Zero, out _, out nint handle) != 0 || handle == nint.Zero)
            return false;

        try
        {
            if (WlanEnumInterfaces(handle, nint.Zero, out nint ifList) != 0 || ifList == nint.Zero)
                return false;

            try
            {
                int count = Marshal.ReadInt32(ifList, 0);
                int stride = Marshal.SizeOf<WLAN_INTERFACE_INFO>();
                bool scannedAny = false;

                for (int i = 0; i < count; i++)
                {
                    nint pIf = new(ifList.ToInt64() + 8 + i * stride);
                    var info = Marshal.PtrToStructure<WLAN_INTERFACE_INFO>(pIf);
                    if (WlanScan(handle, ref info.InterfaceGuid, nint.Zero, nint.Zero, nint.Zero) == 0)
                    {
                        scannedAny = true;
                    }
                }
                return scannedAny;
            }
            finally
            {
                WlanFreeMemory(ifList);
            }
        }
        catch
        {
            return false;
        }
        finally
        {
            WlanCloseHandle(handle, nint.Zero);
        }
    }

    public List<WifiNetworkItem> GetWifiNetworks()
    {
        var native = GetWifiNetworksViaWlanApi();
        if (native.Count > 0)
        {
            return native;
        }

        // Fallback to netsh only if wlanapi returns nothing
        return GetWifiNetworksViaNetshFallback();
    }

    private static List<WifiNetworkItem> GetWifiNetworksViaWlanApi()
    {
        var merged = new Dictionary<string, WifiNetworkItem>(StringComparer.OrdinalIgnoreCase);

        if (WlanOpenHandle(2, nint.Zero, out _, out nint handle) != 0 || handle == nint.Zero)
            return [];

        try
        {
            if (WlanEnumInterfaces(handle, nint.Zero, out nint ifList) != 0 || ifList == nint.Zero)
                return [];

            try
            {
                int ifCount = Marshal.ReadInt32(ifList, 0);
                int ifStride = Marshal.SizeOf<WLAN_INTERFACE_INFO>();
                int netStride = Marshal.SizeOf<WLAN_AVAILABLE_NETWORK>();

                for (int i = 0; i < ifCount; i++)
                {
                    nint pIf = new(ifList.ToInt64() + 8 + i * ifStride);
                    var info = Marshal.PtrToStructure<WLAN_INTERFACE_INFO>(pIf);

                    uint flags = WlanAvailableNetworkIncludeAllAdhocProfiles | WlanAvailableNetworkIncludeAllManualHiddenProfiles;
                    if (WlanGetAvailableNetworkList(handle, ref info.InterfaceGuid, flags, nint.Zero, out nint netList) != 0 ||
                        netList == nint.Zero)
                    {
                        continue;
                    }

                    try
                    {
                        int nCount = Marshal.ReadInt32(netList, 0);
                        for (int n = 0; n < nCount; n++)
                        {
                            nint pNet = new(netList.ToInt64() + 8 + n * netStride);
                            var net = Marshal.PtrToStructure<WLAN_AVAILABLE_NETWORK>(pNet);

                            int len = (int)Math.Min(net.dot11Ssid.uSSIDLength, 32);
                            string ssid = len > 0
                                ? Encoding.UTF8.GetString(net.dot11Ssid.ucSSID, 0, len).Trim('\0').Trim()
                                : string.Empty;

                            if (string.IsNullOrWhiteSpace(ssid)) continue;

                            bool isConnected = (net.dwFlags & WlanAvailableNetworkConnected) != 0;
                            bool hasProfile = (net.dwFlags & WlanAvailableNetworkHasProfile) != 0 ||
                                              !string.IsNullOrWhiteSpace(net.strProfileName);
                            int signal = Math.Clamp((int)net.wlanSignalQuality, 0, 100);
                            bool secured = net.bSecurityEnabled;

                            if (merged.TryGetValue(ssid, out var existing))
                            {
                                int bestSig = Math.Max(existing.SignalPercent, signal);
                                merged[ssid] = new WifiNetworkItem(
                                    Ssid: ssid,
                                    SignalPercent: bestSig,
                                    IsSecured: existing.IsSecured || secured,
                                    IsConnected: existing.IsConnected || isConnected,
                                    HasSavedProfile: existing.HasSavedProfile || hasProfile,
                                    SignalGlyph: GetWifiSignalGlyph(bestSig)
                                );
                            }
                            else
                            {
                                merged[ssid] = new WifiNetworkItem(
                                    Ssid: ssid,
                                    SignalPercent: signal,
                                    IsSecured: secured,
                                    IsConnected: isConnected,
                                    HasSavedProfile: hasProfile,
                                    SignalGlyph: GetWifiSignalGlyph(signal)
                                );
                            }
                        }
                    }
                    finally
                    {
                        WlanFreeMemory(netList);
                    }
                }
            }
            finally
            {
                WlanFreeMemory(ifList);
            }
        }
        catch
        {
            return [];
        }
        finally
        {
            WlanCloseHandle(handle, nint.Zero);
        }

        return merged.Values
            .OrderByDescending(n => n.IsConnected)
            .ThenByDescending(n => n.HasSavedProfile)
            .ThenByDescending(n => n.SignalPercent)
            .ThenBy(n => n.Ssid, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    private List<WifiNetworkItem> GetWifiNetworksViaNetshFallback()
    {
        var savedProfiles = GetSavedWifiProfiles();
        string? connectedSsid = GetConnectedWifiSsid();
        var networks = new Dictionary<string, (int Signal, bool Secured)>(StringComparer.OrdinalIgnoreCase);

        string output = RunCommandOutput("netsh.exe", "wlan show networks mode=bssid");
        string? currentSsid = null;
        bool currentSecured = true;

        foreach (var rawLine in output.Split('\n'))
        {
            string line = rawLine.Trim();
            var ssidMatch = Regex.Match(line, @"^SSID\s+\d+\s*:\s*(.*)$");
            if (ssidMatch.Success)
            {
                currentSsid = ssidMatch.Groups[1].Value.Trim();
                currentSecured = true;
                if (!string.IsNullOrWhiteSpace(currentSsid) && !networks.ContainsKey(currentSsid))
                {
                    networks[currentSsid] = (0, true);
                }
                continue;
            }

            if (string.IsNullOrWhiteSpace(currentSsid)) continue;

            if (line.StartsWith("Authentication", StringComparison.OrdinalIgnoreCase))
            {
                currentSecured = !line.Contains("Open", StringComparison.OrdinalIgnoreCase);
                if (networks.TryGetValue(currentSsid, out var cur))
                {
                    networks[currentSsid] = (cur.Signal, currentSecured);
                }
            }
            else if (line.StartsWith("Signal", StringComparison.OrdinalIgnoreCase))
            {
                var sigMatch = Regex.Match(line, @"(\d+)\s*%");
                if (sigMatch.Success && int.TryParse(sigMatch.Groups[1].Value, out int sig))
                {
                    if (networks.TryGetValue(currentSsid, out var cur))
                    {
                        networks[currentSsid] = (Math.Max(cur.Signal, sig), cur.Secured);
                    }
                }
            }
        }

        if (!string.IsNullOrWhiteSpace(connectedSsid) && !networks.ContainsKey(connectedSsid))
        {
            networks[connectedSsid] = (100, true);
        }

        return networks
            .Select(kvp =>
            {
                bool isConn = !string.IsNullOrWhiteSpace(connectedSsid) &&
                              string.Equals(kvp.Key, connectedSsid, StringComparison.OrdinalIgnoreCase);
                return new WifiNetworkItem(
                    Ssid: kvp.Key,
                    SignalPercent: kvp.Value.Signal,
                    IsSecured: kvp.Value.Secured,
                    IsConnected: isConn,
                    HasSavedProfile: savedProfiles.Contains(kvp.Key),
                    SignalGlyph: GetWifiSignalGlyph(kvp.Value.Signal)
                );
            })
            .OrderByDescending(n => n.IsConnected)
            .ThenByDescending(n => n.HasSavedProfile)
            .ThenByDescending(n => n.SignalPercent)
            .ToList();
    }

    public bool ConnectWifiProfile(string ssid)
    {
        if (string.IsNullOrWhiteSpace(ssid)) return false;
        string safe = ssid.Replace("\"", "");
        string res = RunCommandOutput("netsh.exe", $"wlan connect name=\"{safe}\" ssid=\"{safe}\"");
        return res.Contains("completed successfully", StringComparison.OrdinalIgnoreCase);
    }

    public bool DisconnectWifi()
    {
        string res = RunCommandOutput("netsh.exe", "wlan disconnect");
        return res.Contains("completed successfully", StringComparison.OrdinalIgnoreCase);
    }

    private static HashSet<string> GetSavedWifiProfiles()
    {
        var set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        string output = RunCommandOutput("netsh.exe", "wlan show profiles");
        foreach (var rawLine in output.Split('\n'))
        {
            var m = Regex.Match(rawLine, @"All User Profile\s*:\s*(.+)$");
            if (m.Success)
            {
                string name = m.Groups[1].Value.Trim();
                if (!string.IsNullOrWhiteSpace(name)) set.Add(name);
            }
        }
        return set;
    }

    private static string? GetConnectedWifiSsid()
    {
        string output = RunCommandOutput("netsh.exe", "wlan show interfaces");
        foreach (var rawLine in output.Split('\n'))
        {
            string line = rawLine.Trim();
            if (line.StartsWith("SSID", StringComparison.OrdinalIgnoreCase) &&
                !line.StartsWith("BSSID", StringComparison.OrdinalIgnoreCase))
            {
                int colon = line.IndexOf(':');
                if (colon >= 0)
                {
                    string ssid = line[(colon + 1)..].Trim();
                    if (!string.IsNullOrWhiteSpace(ssid)) return ssid;
                }
            }
        }
        return null;
    }

    private static string GetWifiSignalGlyph(int pct) => pct switch
    {
        >= 75 => "\uE701",
        >= 50 => "\uE874",
        >= 25 => "\uE873",
        _ => "\uE872"
    };

    // --- 2. Real Paired & Connected Bluetooth Devices (bthprops.cpl Win32 API) ---

    public List<BluetoothDeviceItem> GetBluetoothDevices()
    {
        var list = new List<BluetoothDeviceItem>();
        try
        {
            var search = new BLUETOOTH_DEVICE_SEARCH_PARAMS
            {
                dwSize = (uint)Marshal.SizeOf<BLUETOOTH_DEVICE_SEARCH_PARAMS>(),
                fReturnAuthenticated = true,
                fReturnRemembered = true,
                fReturnConnected = true,
                fReturnUnknown = false,
                fIssueInquiry = false,
                cTimeoutMultiplier = 0,
                hRadio = nint.Zero
            };

            var info = new BLUETOOTH_DEVICE_INFO
            {
                dwSize = (uint)Marshal.SizeOf<BLUETOOTH_DEVICE_INFO>()
            };

            nint handle = BluetoothFindFirstDevice(ref search, ref info);
            if (handle == nint.Zero) return list;

            try
            {
                do
                {
                    string name = string.IsNullOrWhiteSpace(info.szName)
                        ? $"Bluetooth Device ({info.Address:X})"
                        : info.szName.Trim();

                    list.Add(new BluetoothDeviceItem(
                        Name: name,
                        Address: info.Address,
                        IsConnected: info.fConnected,
                        StatusText: info.fConnected ? "Connected" : "Paired",
                        Glyph: GetBluetoothClassGlyph(info.ulClassofDevice)
                    ));
                }
                while (BluetoothFindNextDevice(handle, ref info));
            }
            finally
            {
                BluetoothFindDeviceClose(handle);
            }
        }
        catch
        {
            // Bluetooth stack unavailable
        }

        return list
            .OrderByDescending(d => d.IsConnected)
            .ThenBy(d => d.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    private static string GetBluetoothClassGlyph(uint cod)
    {
        uint majorClass = (cod >> 8) & 0x1F;
        return majorClass switch
        {
            1 => "\uE7F8", // Computer
            2 => "\uE8EA", // Phone
            4 => "\uE7F6", // Audio / Video (Headphones / Speaker)
            5 => "\uE962", // Peripheral (Mouse / Keyboard / Gamepad)
            _ => "\uE702"  // Generic Bluetooth
        };
    }

    // --- 3. Real Windows Audio Output Devices (Core Audio COM + PolicyConfig) ---

    public List<AudioOutputDeviceItem> GetAudioOutputDevices()
    {
        var devices = new List<AudioOutputDeviceItem>();
        try
        {
            var enumeratorType = Type.GetTypeFromCLSID(new Guid("BCDE0395-E52F-467C-8E3D-C4579291692E"));
            if (enumeratorType is null) return devices;
            if (Activator.CreateInstance(enumeratorType) is not IMMDeviceEnumerator enumerator) return devices;

            try
            {
                string? defaultId = null;
                if (enumerator.GetDefaultAudioEndpoint(0 /* eRender */, 1 /* eMultimedia */, out var defaultDev) == 0 && defaultDev is not null)
                {
                    try
                    {
                        defaultDev.GetId(out defaultId);
                    }
                    finally
                    {
                        Marshal.ReleaseComObject(defaultDev);
                    }
                }

                if (enumerator.EnumAudioEndpoints(0 /* eRender */, 1 /* DEVICE_STATE_ACTIVE */, out var collection) != 0 || collection is null)
                {
                    return devices;
                }

                try
                {
                    collection.GetCount(out uint count);
                    var friendlyNameKey = new PROPERTYKEY
                    {
                        fmtid = new Guid("A45C254E-DF1C-4EFD-8020-67D146A850E0"),
                        pid = 14 // PKEY_Device_FriendlyName
                    };

                    for (uint i = 0; i < count; i++)
                    {
                        if (collection.Item(i, out var dev) != 0 || dev is null) continue;
                        try
                        {
                            dev.GetId(out string id);
                            string name = "Audio Output";

                            if (dev.OpenPropertyStore(0 /* STGM_READ */, out var store) == 0 && store is not null)
                            {
                                try
                                {
                                    if (store.GetValue(ref friendlyNameKey, out var pv) == 0)
                                    {
                                        try
                                        {
                                            if (pv.vt == 31 /* VT_LPWSTR */ && pv.ptr != nint.Zero)
                                            {
                                                name = Marshal.PtrToStringUni(pv.ptr) ?? name;
                                            }
                                        }
                                        finally
                                        {
                                            PropVariantClear(ref pv);
                                        }
                                    }
                                }
                                finally
                                {
                                    Marshal.ReleaseComObject(store);
                                }
                            }

                            devices.Add(new AudioOutputDeviceItem(
                                Id: id,
                                Name: name,
                                IsDefault: string.Equals(id, defaultId, StringComparison.OrdinalIgnoreCase)
                            ));
                        }
                        finally
                        {
                            Marshal.ReleaseComObject(dev);
                        }
                    }
                }
                finally
                {
                    Marshal.ReleaseComObject(collection);
                }
            }
            finally
            {
                Marshal.ReleaseComObject(enumerator);
            }
        }
        catch
        {
            // Ignore audio enumeration failures
        }

        return devices.OrderByDescending(d => d.IsDefault).ThenBy(d => d.Name, StringComparer.OrdinalIgnoreCase).ToList();
    }

    public bool SetDefaultAudioOutputDevice(string deviceId)
    {
        if (string.IsNullOrWhiteSpace(deviceId)) return false;
        try
        {
            var policyType = Type.GetTypeFromCLSID(new Guid("870AF99C-171D-4F9E-AF0D-E63DF40C2BC9"));
            if (policyType is null) return false;
            object? obj = Activator.CreateInstance(policyType);
            if (obj is null) return false;

            try
            {
                if (obj is IPolicyConfig policy)
                {
                    int hr0 = policy.SetDefaultEndpoint(deviceId, 0 /* eConsole */);
                    _ = policy.SetDefaultEndpoint(deviceId, 1 /* eMultimedia */);
                    _ = policy.SetDefaultEndpoint(deviceId, 2 /* eCommunications */);
                    return hr0 == 0;
                }
            }
            finally
            {
                if (Marshal.IsComObject(obj)) Marshal.ReleaseComObject(obj);
            }
        }
        catch
        {
            // PolicyConfig unavailable on this build
        }
        return false;
    }

    // --- 4. Real Windows Accessibility Tools & Live States ---

    public List<AccessibilityToolItem> GetAccessibilityTools()
    {
        return
        [
            new("magnifier", "Magnifier", IsProcessRunning("Magnify") ? "Running — click to close" : "Zoom in on your screen", "\uE71E", IsProcessRunning("Magnify")),
            new("narrator", "Narrator", IsProcessRunning("Narrator") ? "Running — click to stop" : "Screen reader for Windows", "\uE7F5", IsProcessRunning("Narrator")),
            new("livecaptions", "Live captions", IsProcessRunning("LiveCaptions") ? "Running — click to close" : "Automatic spoken audio captions", "\uE8C1", IsProcessRunning("LiveCaptions")),
            new("voiceaccess", "Voice access", IsProcessRunning("VoiceAccess") ? "Running — click to close" : "Control Windows with your voice", "\uE720", IsProcessRunning("VoiceAccess")),
            new("osk", "On-Screen Keyboard", IsProcessRunning("osk") ? "Open" : "Visual touch/click keyboard", "\uE765", IsProcessRunning("osk")),
            new("colorfilters", "Color filters", IsColorFilterEnabled() ? "On — opens filter settings" : "Grayscale & color blindness filters", "\uE790", IsColorFilterEnabled()),
            new("highcontrast", "Contrast themes", "Open Windows contrast themes", "\uE793", false)
        ];
    }

    public void InvokeAccessibilityTool(string key)
    {
        switch (key)
        {
            case "magnifier": ToggleProcess("Magnify", "magnify.exe"); break;
            case "narrator": ToggleProcess("Narrator", "narrator.exe"); break;
            case "livecaptions": ToggleProcess("LiveCaptions", "LiveCaptions.exe"); break;
            case "voiceaccess": ToggleProcess("VoiceAccess", "VoiceAccess.exe"); break;
            case "osk": SystemControlService.LaunchAccessibilityTool("osk.exe"); break;
            case "colorfilters": SystemControlService.OpenWindowsSettings("ms-settings:easeofaccess-colorfilter"); break;
            case "highcontrast": SystemControlService.OpenWindowsSettings("ms-settings:easeofaccess-highcontrast"); break;
        }
    }

    private static bool IsProcessRunning(string processName)
    {
        try { return Process.GetProcessesByName(processName).Length > 0; }
        catch { return false; }
    }

    private static void ToggleProcess(string processName, string exeName)
    {
        try
        {
            var running = Process.GetProcessesByName(processName);
            if (running.Length > 0)
            {
                foreach (var p in running)
                {
                    try
                    {
                        if (!p.CloseMainWindow()) p.Kill();
                    }
                    catch { /* ignore */ }
                    finally { p.Dispose(); }
                }
                return;
            }
        }
        catch { /* ignore */ }

        SystemControlService.LaunchAccessibilityTool(exeName);
    }

    private static bool IsColorFilterEnabled()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\ColorFiltering");
            return key?.GetValue("Active") is int active && active == 1;
        }
        catch { return false; }
    }

    private static string RunCommandOutput(string exe, string args)
    {
        try
        {
            using var proc = Process.Start(new ProcessStartInfo
            {
                FileName = exe,
                Arguments = args,
                RedirectStandardOutput = true,
                UseShellExecute = false,
                CreateNoWindow = true
            });
            if (proc is null) return string.Empty;
            string output = proc.StandardOutput.ReadToEnd();
            proc.WaitForExit(2000);
            return output;
        }
        catch
        {
            return string.Empty;
        }
    }

    // --- Native Interop Structs & COM Interfaces ---

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct WLAN_INTERFACE_INFO
    {
        public Guid InterfaceGuid;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)] public string strInterfaceDescription;
        public int isState;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct DOT11_SSID
    {
        public uint uSSIDLength;
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 32)] public byte[] ucSSID;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct WLAN_AVAILABLE_NETWORK
    {
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)] public string strProfileName;
        public DOT11_SSID dot11Ssid;
        public int dot11BssType;
        public uint uNumberOfBssids;
        public bool bNetworkConnectable;
        public uint wlanNotConnectableReason;
        public uint uNumberOfPhyTypes;
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 8)] public int[] dot11PhyTypes;
        public bool bMorePhyTypes;
        public uint wlanSignalQuality;
        public bool bSecurityEnabled;
        public int dot11DefaultAuthAlgorithm;
        public int dot11DefaultCipherAlgorithm;
        public uint dwFlags;
        public uint dwReserved;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct SYSTEMTIME { public ushort wYear, wMonth, wDayOfWeek, wDay, wHour, wMinute, wSecond, wMilliseconds; }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct BLUETOOTH_DEVICE_INFO
    {
        public uint dwSize;
        public ulong Address;
        public uint ulClassofDevice;
        [MarshalAs(UnmanagedType.Bool)] public bool fConnected;
        [MarshalAs(UnmanagedType.Bool)] public bool fRemembered;
        [MarshalAs(UnmanagedType.Bool)] public bool fAuthenticated;
        public SYSTEMTIME stLastSeen;
        public SYSTEMTIME stLastUsed;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 248)] public string szName;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct BLUETOOTH_DEVICE_SEARCH_PARAMS
    {
        public uint dwSize;
        [MarshalAs(UnmanagedType.Bool)] public bool fReturnAuthenticated;
        [MarshalAs(UnmanagedType.Bool)] public bool fReturnRemembered;
        [MarshalAs(UnmanagedType.Bool)] public bool fReturnUnknown;
        [MarshalAs(UnmanagedType.Bool)] public bool fReturnConnected;
        [MarshalAs(UnmanagedType.Bool)] public bool fIssueInquiry;
        public byte cTimeoutMultiplier;
        public nint hRadio;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct PROPERTYKEY
    {
        public Guid fmtid;
        public uint pid;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct PROPVARIANT
    {
        public ushort vt;
        public ushort wReserved1;
        public ushort wReserved2;
        public ushort wReserved3;
        public nint ptr;
        public nint ptr2;
    }

    [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IMMDeviceEnumerator
    {
        [PreserveSig] int EnumAudioEndpoints(int dataFlow, uint dwStateMask, out IMMDeviceCollection ppDevices);
        [PreserveSig] int GetDefaultAudioEndpoint(int dataFlow, int role, out IMMDevice ppEndpoint);
    }

    [ComImport, Guid("0BD7A1BE-7A1A-44DB-8397-CC5392387B5E"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IMMDeviceCollection
    {
        [PreserveSig] int GetCount(out uint pcDevices);
        [PreserveSig] int Item(uint nDevice, out IMMDevice ppDevice);
    }

    [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IMMDevice
    {
        [PreserveSig] int Activate(ref Guid iid, int clsCtx, nint activationParams, [MarshalAs(UnmanagedType.IUnknown)] out object interfacePointer);
        [PreserveSig] int OpenPropertyStore(uint stgmAccess, out IPropertyStore ppProperties);
        [PreserveSig] int GetId([MarshalAs(UnmanagedType.LPWStr)] out string ppstrId);
    }

    [ComImport, Guid("886D8EEB-8CF2-4446-8D02-CDBA1DBDCF99"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IPropertyStore
    {
        [PreserveSig] int GetCount(out uint cProps);
        [PreserveSig] int GetAt(uint iProp, out PROPERTYKEY pkey);
        [PreserveSig] int GetValue(ref PROPERTYKEY key, out PROPVARIANT pv);
    }

    [ComImport, Guid("F8679F50-850A-41CF-9C72-430F290290C8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IPolicyConfig
    {
        [PreserveSig] int GetMixFormat(string pszDeviceName, out nint ppFormat);
        [PreserveSig] int GetDeviceFormat(string pszDeviceName, int bDefault, out nint ppFormat);
        [PreserveSig] int ResetDeviceFormat(string pszDeviceName);
        [PreserveSig] int SetDeviceFormat(string pszDeviceName, nint pEndpointFormat, nint mixFormat);
        [PreserveSig] int GetProcessingPeriod(string pszDeviceName, int bDefault, out long pmftDefaultPeriod, out long pmftMinimumPeriod);
        [PreserveSig] int SetProcessingPeriod(string pszDeviceName, long pmftPeriod);
        [PreserveSig] int GetShareMode(string pszDeviceName, out nint pMode);
        [PreserveSig] int SetShareMode(string pszDeviceName, nint mode);
        [PreserveSig] int GetPropertyValue(string pszDeviceName, ref PROPERTYKEY key, out PROPVARIANT pv);
        [PreserveSig] int SetPropertyValue(string pszDeviceName, ref PROPERTYKEY key, ref PROPVARIANT pv);
        [PreserveSig] int SetDefaultEndpoint([MarshalAs(UnmanagedType.LPWStr)] string pszDeviceName, int role);
    }

    [DllImport("wlanapi.dll")]
    private static extern uint WlanOpenHandle(uint dwClientVersion, nint pReserved, out uint pdwNegotiatedVersion, out nint phClientHandle);

    [DllImport("wlanapi.dll")]
    private static extern uint WlanCloseHandle(nint hClientHandle, nint pReserved);

    [DllImport("wlanapi.dll")]
    private static extern uint WlanEnumInterfaces(nint hClientHandle, nint pReserved, out nint ppInterfaceList);

    [DllImport("wlanapi.dll")]
    private static extern uint WlanScan(nint hClientHandle, ref Guid pInterfaceGuid, nint pDot11Ssid, nint pIeData, nint pReserved);

    [DllImport("wlanapi.dll")]
    private static extern uint WlanGetAvailableNetworkList(nint hClientHandle, ref Guid pInterfaceGuid, uint dwFlags, nint pReserved, out nint ppAvailableNetworkList);

    [DllImport("wlanapi.dll")]
    private static extern void WlanFreeMemory(nint pMemory);

    [DllImport("bthprops.cpl", SetLastError = true)]
    private static extern nint BluetoothFindFirstDevice(ref BLUETOOTH_DEVICE_SEARCH_PARAMS pbtsp, ref BLUETOOTH_DEVICE_INFO pbtdi);

    [DllImport("bthprops.cpl", SetLastError = true)]
    private static extern bool BluetoothFindNextDevice(nint hFind, ref BLUETOOTH_DEVICE_INFO pbtdi);

    [DllImport("bthprops.cpl", SetLastError = true)]
    private static extern bool BluetoothFindDeviceClose(nint hFind);

    [DllImport("ole32.dll")]
    private static extern int PropVariantClear(ref PROPVARIANT pvar);
}
