using System.Windows.Media;

namespace Win11Md3.Models;

public sealed class RunningWindowInfo
{
    public nint Hwnd { get; init; }
    public required string Title { get; init; }
    public required string ProcessName { get; init; }
    public string? ExecutablePath { get; init; }
    public int ProcessId { get; init; }
    public bool IsForeground { get; init; }
    public bool IsMinimized { get; init; }
    public ImageSource? Icon { get; init; }
}

public sealed class TaskbarAppSlot
{
    public required string Key { get; init; }
    public required string DisplayName { get; init; }
    public InstalledApp? PinnedApp { get; init; }
    public List<RunningWindowInfo> RunningWindows { get; } = [];
    public ImageSource? Icon { get; set; }
    public bool IsPinned => PinnedApp is not null;
    public bool IsRunning => RunningWindows.Count > 0;
    public bool IsForeground => RunningWindows.Any(w => w.IsForeground);
}
