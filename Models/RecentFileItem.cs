using System.Windows.Media;

namespace Win11Md3.Models;

public sealed class RecentFileItem
{
    public required string Name { get; init; }
    public required string TargetPath { get; init; }
    public required string Subtitle { get; init; }
    public required string LocationName { get; init; }
    public DateTime LastModified { get; init; }
    public ImageSource? Icon { get; init; }
}

public sealed class ExplorerItem
{
    public required string Name { get; init; }
    public required string FullPath { get; init; }
    public bool IsDirectory { get; init; }
    public DateTime LastModified { get; init; }
    public string DateModifiedText => LastModified.Date == DateTime.Today
        ? $"Today, {LastModified:h:mm tt}"
        : LastModified.Date == DateTime.Today.AddDays(-1)
            ? $"Yesterday, {LastModified:h:mm tt}"
            : LastModified.ToString("MMM d, yyyy");
    public string TypeOrLocation { get; init; } = string.Empty;
    public long SizeBytes { get; init; }
    public string SizeText => IsDirectory ? "" : FormatSize(SizeBytes);
    public ImageSource? Icon { get; init; }

    private static string FormatSize(long bytes)
    {
        if (bytes < 1024) return $"{bytes} B";
        if (bytes < 1024 * 1024) return $"{bytes / 1024.0:0.#} KB";
        if (bytes < 1024L * 1024 * 1024) return $"{bytes / (1024.0 * 1024.0):0.#} MB";
        return $"{bytes / (1024.0 * 1024.0 * 1024.0):0.##} GB";
    }
}
