using System.Windows;
using System.Windows.Controls;

namespace Win11Md3.Views;

public partial class WorkspaceView : UserControl
{
    public WorkspaceView()
    {
        InitializeComponent();
    }

    private void PrimaryAction_Click(object sender, RoutedEventArgs e)
    {
        var text = string.IsNullOrWhiteSpace(SampleInput.Text) ? "(empty)" : SampleInput.Text.Trim();
        StatusText.Text = $"Submitted: {text}";
    }

    private void ClearAction_Click(object sender, RoutedEventArgs e)
    {
        SampleInput.Clear();
        StatusText.Text = "Input cleared.";
    }

    private void ResetAction_Click(object sender, RoutedEventArgs e)
    {
        SampleInput.Text = "Hello Material Design 3";
        StatusText.Text = "Reset to default.";
    }
}
