using System.Windows;
using System.Windows.Automation;
using Island.Core.Presentation;
using Island.Core.Settings;

namespace Island.Desktop;

/// <summary>View only. Size, position and lifetime belong to <see cref="IslandHost"/>.</summary>
internal partial class IslandWindow : Window
{
    public IslandWindow() => InitializeComponent();

    public void SetStatus(IslandStatus status)
    {
        string text = status.GenericText;
        bool waiting = status.Waiting > 0;
        Summary.Text = text;
        Unread.Text = status.Unread > 0 ? status.Unread.ToString() : string.Empty;
        Attention.Visibility = waiting ? Visibility.Visible : Visibility.Collapsed;
        Dot.Visibility = waiting ? Visibility.Collapsed : Visibility.Visible;
        Dot.SetResourceReference(
            System.Windows.Shapes.Shape.FillProperty, status.Active > 0 ? "Island.Active" : "Island.Secondary");
        CardActive.Text = $"Active: {status.Active}";
        CardWaiting.Text = $"Waiting for you: {status.Waiting}";
        CardUnread.Text = $"Unread: {status.Unread}";
        AutomationProperties.SetName(this, $"Island. {text}. {status.Unread} unread.");
    }

    public void SetPrivacy(PrivacyLevel privacy) => CardPrivacy.Text = privacy == PrivacyLevel.Details
        ? "Project details are allowed on this display."
        : "Details are hidden on this display.";

    public void SetExpanded(bool expanded)
    {
        Compact.Visibility = expanded ? Visibility.Collapsed : Visibility.Visible;
        Card.Visibility = expanded ? Visibility.Visible : Visibility.Collapsed;
    }
}
