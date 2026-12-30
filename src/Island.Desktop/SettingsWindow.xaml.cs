using System.Text;
using System.Windows;
using Island.Core.Displays;

namespace Island.Desktop;

/// <summary>Recovery controls and anonymous display diagnostics. Never shows device identifiers.</summary>
internal partial class SettingsWindow : Window
{
    public SettingsWindow() => InitializeComponent();

    public event Action? RefreshRequested;

    public event Action? HideRequested;

    public event Action? ExitRequested;

    public void Update(Topology topology, int hostCount)
    {
        var text = new StringBuilder();
        text.AppendLine($"Scan {topology.Generation}: {topology.Screens.Count} displays, {hostCount} islands");
        int number = 0;
        foreach (Surface s in topology.Screens.OrderBy(s => s.Bounds.Left).ThenBy(s => s.Bounds.Top))
        {
            text.AppendLine();
            text.AppendLine($"Display {++number}{(s.Primary ? " (primary)" : "")}{(s.IsClone ? " (duplicated)" : "")}");
            text.AppendLine($"  {s.Bounds.Width} x {s.Bounds.Height} px at {s.Dpi * 100 / 96}%");
            text.AppendLine($"  Work area: {s.Work.Left}, {s.Work.Top} to {s.Work.Right}, {s.Work.Bottom}");
            text.AppendLine($"  Privacy: {(s.MustBeGeneric ? "counts only" : "details allowed")}");
        }

        Details.Text = text.ToString();
    }

    private void OnRefresh(object sender, RoutedEventArgs e) => RefreshRequested?.Invoke();

    private void OnHide(object sender, RoutedEventArgs e) => HideRequested?.Invoke();

    private void OnExit(object sender, RoutedEventArgs e) => ExitRequested?.Invoke();
}
