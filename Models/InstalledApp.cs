using System.Windows.Media;

namespace Win11Md3.Models;

public sealed class InstalledApp
{
    public required string Id { get; init; }
    public required string Name { get; init; }
    public required string LaunchTarget { get; init; }
    public string? Arguments { get; init; }
    public string? WorkingDirectory { get; init; }
    public bool IsUwp { get; init; }
    public string? ExecutableName { get; init; }
    public ImageSource? Icon { get; set; }

    public string SortLetter
    {
        get
        {
            if (string.IsNullOrWhiteSpace(Name)) return "#";
            char c = char.ToUpperInvariant(Name.Trim()[0]);
            return c is >= 'A' and <= 'Z' ? c.ToString() : "#";
        }
    }
}
