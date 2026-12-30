using System.Windows;
using System.Windows.Controls;
using Island.Core.Presentation;

namespace Island.Desktop;

/// <summary>How many tasks wait, run and are unread. Contains nothing that identifies a project.</summary>
internal partial class StatusChips : UserControl
{
    public StatusChips() => InitializeComponent();

    /// <summary>There is always at least one chip, so the row never collapses.</summary>
    public void Update(IslandStatus status, int recent)
    {
        WaitingText.Text = $"{status.Waiting} waiting";
        WaitingChip.Visibility = Show(status.Waiting > 0);
        RunningText.Text = $"{status.Active} running";
        RunningChip.Visibility = Show(status.Active > 0);
        bool quiet = status is { Active: 0, Waiting: 0, Unread: 0 };
        OtherGlyph.Content = status.Unread > 0 ? "\uE715" : "\uE73E";
        OtherText.Text = status.Unread > 0 ? $"{status.Unread} unread" : recent > 0 ? $"{recent} recent" : status.GenericText;
        OtherChip.Visibility = Show(status.Unread > 0 || quiet);
    }

    private static Visibility Show(bool visible) => visible ? Visibility.Visible : Visibility.Collapsed;
}
