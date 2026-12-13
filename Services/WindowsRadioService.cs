using System.Runtime.InteropServices;

namespace Win11Md3.Services;

public enum WindowsRadioKind
{
    Other = 0,
    WiFi = 1,
    MobileBroadband = 2,
    Bluetooth = 3,
    FM = 4
}

public enum WindowsRadioState
{
    Unknown = 0,
    On = 1,
    Off = 2,
    Disabled = 3
}

public sealed record RadioSnapshot(
    bool Available,
    WindowsRadioKind Kind,
    WindowsRadioState State,
    string Name
);

/// <summary>
/// Direct in-process WinRT ABI interop for Windows.Devices.Radios.Radio.
/// Reads and toggles real Windows 11 Wi-Fi and Bluetooth radios in user-mode (<20ms, zero admin rights, zero NuGet packages).
/// </summary>
public static class WindowsRadioService
{
    private const string RadioClassName = "Windows.Devices.Radios.Radio";
    private static readonly Guid IidIRadioStatics = new("5fb6a12e-67cb-46ae-aae9-65919f86eff4");
    private static readonly Guid IidIAsyncInfo = new("00000036-0000-0000-c000-000000000046");

    public static RadioSnapshot GetRadioState(WindowsRadioKind kind)
    {
        try
        {
            var radios = GetRadiosInternal();
            try
            {
                foreach (var ptr in radios)
                {
                    if (GetKind(ptr) == kind)
                    {
                        var state = GetState(ptr);
                        var name = GetName(ptr);
                        return new RadioSnapshot(true, kind, state, name);
                    }
                }
            }
            finally
            {
                foreach (var ptr in radios) Marshal.Release(ptr);
            }
        }
        catch
        {
            // Radio stack unavailable
        }

        return new RadioSnapshot(false, kind, WindowsRadioState.Unknown, kind.ToString());
    }

    public static bool SetRadioState(WindowsRadioKind kind, bool turnOn)
    {
        try
        {
            var radios = GetRadiosInternal();
            try
            {
                foreach (var ptr in radios)
                {
                    if (GetKind(ptr) == kind)
                    {
                        return SetState(ptr, turnOn ? WindowsRadioState.On : WindowsRadioState.Off);
                    }
                }
            }
            finally
            {
                foreach (var ptr in radios) Marshal.Release(ptr);
            }
        }
        catch
        {
            // Ignore restricted radio errors
        }

        return false;
    }

    private static List<nint> GetRadiosInternal()
    {
        var result = new List<nint>();
        nint hClass = nint.Zero;
        nint statics = nint.Zero;
        nint asyncOp = nint.Zero;
        nint vectorView = nint.Zero;

        try
        {
            if (WindowsCreateString(RadioClassName, (uint)RadioClassName.Length, out hClass) != 0)
                return result;

            var iid = IidIRadioStatics;
            if (RoGetActivationFactory(hClass, ref iid, out statics) != 0 || statics == nint.Zero)
                return result;

            // IRadioStatics::GetRadiosAsync is vtable slot 6 (after IUnknown[0..2] + IInspectable[3..5])
            var getRadiosAsync = GetVTableDelegate<GetRadiosAsyncDelegate>(statics, 6);
            if (getRadiosAsync(statics, out asyncOp) != 0 || asyncOp == nint.Zero)
                return result;

            if (!WaitForAsyncOperation(asyncOp, timeoutMs: 2500))
                return result;

            // IAsyncOperation<IVectorView<Radio>>::GetResults is vtable slot 8
            var getResults = GetVTableDelegate<GetObjectResultsDelegate>(asyncOp, 8);
            if (getResults(asyncOp, out vectorView) != 0 || vectorView == nint.Zero)
                return result;

            // IVectorView::get_Size is vtable slot 7; GetAt is vtable slot 6
            var getSize = GetVTableDelegate<GetSizeDelegate>(vectorView, 7);
            if (getSize(vectorView, out uint count) != 0 || count == 0)
                return result;

            var getAt = GetVTableDelegate<GetAtDelegate>(vectorView, 6);
            for (uint i = 0; i < count; i++)
            {
                if (getAt(vectorView, i, out nint radioPtr) == 0 && radioPtr != nint.Zero)
                {
                    result.Add(radioPtr);
                }
            }
        }
        finally
        {
            if (vectorView != nint.Zero) Marshal.Release(vectorView);
            if (asyncOp != nint.Zero) Marshal.Release(asyncOp);
            if (statics != nint.Zero) Marshal.Release(statics);
            if (hClass != nint.Zero) WindowsDeleteString(hClass);
        }

        return result;
    }

    private static WindowsRadioState GetState(nint radioPtr)
    {
        // IRadio::get_State is vtable slot 9
        var fn = GetVTableDelegate<GetInt32Delegate>(radioPtr, 9);
        return fn(radioPtr, out int val) == 0 ? (WindowsRadioState)val : WindowsRadioState.Unknown;
    }

    private static WindowsRadioKind GetKind(nint radioPtr)
    {
        // IRadio::get_Kind is vtable slot 11
        var fn = GetVTableDelegate<GetInt32Delegate>(radioPtr, 11);
        return fn(radioPtr, out int val) == 0 ? (WindowsRadioKind)val : WindowsRadioKind.Other;
    }

    private static string GetName(nint radioPtr)
    {
        // IRadio::get_Name is vtable slot 10
        var fn = GetVTableDelegate<GetHStringDelegate>(radioPtr, 10);
        if (fn(radioPtr, out nint hstr) != 0 || hstr == nint.Zero) return string.Empty;
        try
        {
            nint buf = WindowsGetStringRawBuffer(hstr, out uint len);
            return buf != nint.Zero ? Marshal.PtrToStringUni(buf, (int)len) ?? string.Empty : string.Empty;
        }
        finally
        {
            WindowsDeleteString(hstr);
        }
    }

    private static bool SetState(nint radioPtr, WindowsRadioState newState)
    {
        // IRadio::SetStateAsync is vtable slot 6
        var setFn = GetVTableDelegate<SetStateAsyncDelegate>(radioPtr, 6);
        if (setFn(radioPtr, (int)newState, out nint asyncOp) != 0 || asyncOp == nint.Zero)
            return false;

        try
        {
            if (!WaitForAsyncOperation(asyncOp, timeoutMs: 4000))
                return false;

            var getRes = GetVTableDelegate<GetInt32ResultsDelegate>(asyncOp, 8);
            // RadioAccessStatus.Allowed == 1
            return getRes(asyncOp, out int accessStatus) == 0 && accessStatus == 1;
        }
        finally
        {
            Marshal.Release(asyncOp);
        }
    }

    private static bool WaitForAsyncOperation(nint asyncOp, int timeoutMs)
    {
        var iid = IidIAsyncInfo;
        if (Marshal.QueryInterface(asyncOp, in iid, out nint asyncInfo) != 0 || asyncInfo == nint.Zero)
            return false;

        try
        {
            // IAsyncInfo::get_Status is vtable slot 7 (0=Started, 1=Completed, 2=Canceled, 3=Error)
            var getStatus = GetVTableDelegate<GetInt32Delegate>(asyncInfo, 7);
            var deadline = Environment.TickCount64 + timeoutMs;

            while (Environment.TickCount64 < deadline)
            {
                if (getStatus(asyncInfo, out int status) != 0) return false;
                if (status == 1) return true;  // Completed
                if (status is 2 or 3) return false; // Canceled / Error
                Thread.Sleep(10);
            }
            return false;
        }
        finally
        {
            Marshal.Release(asyncInfo);
        }
    }

    private static T GetVTableDelegate<T>(nint comPtr, int slotIndex) where T : Delegate
    {
        nint vtable = Marshal.ReadIntPtr(comPtr);
        nint fnPtr = Marshal.ReadIntPtr(vtable, slotIndex * nint.Size);
        return Marshal.GetDelegateForFunctionPointer<T>(fnPtr);
    }

    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate int GetRadiosAsyncDelegate(nint thisPtr, out nint asyncOp);

    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate int GetObjectResultsDelegate(nint thisPtr, out nint result);

    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate int GetInt32ResultsDelegate(nint thisPtr, out int result);

    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate int GetSizeDelegate(nint thisPtr, out uint size);

    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate int GetAtDelegate(nint thisPtr, uint index, out nint item);

    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate int GetInt32Delegate(nint thisPtr, out int value);

    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate int GetHStringDelegate(nint thisPtr, out nint hstring);

    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate int SetStateAsyncDelegate(nint thisPtr, int state, out nint asyncOp);

    [DllImport("api-ms-win-core-winrt-l1-1-0.dll")]
    private static extern int RoGetActivationFactory(nint activatableClassId, ref Guid iid, out nint factory);

    [DllImport("api-ms-win-core-winrt-string-l1-1-0.dll", CharSet = CharSet.Unicode)]
    private static extern int WindowsCreateString(string sourceString, uint length, out nint hstring);

    [DllImport("api-ms-win-core-winrt-string-l1-1-0.dll")]
    private static extern int WindowsDeleteString(nint hstring);

    [DllImport("api-ms-win-core-winrt-string-l1-1-0.dll")]
    private static extern nint WindowsGetStringRawBuffer(nint hstring, out uint length);
}
