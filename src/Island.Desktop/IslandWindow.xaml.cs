using System.Windows;
using System.Windows.Automation;
using System.Windows.Media;
using Island.Core.Presentation;

namespace Island.Desktop;

/// <summary>View only. Size, position and lifetime belong to <see cref="IslandHost"/>.</summary>
internal partial class IslandWindow : Window
{
    private static readonly Brush Idle = Frozen(0xC2, 0xCD, 0xD6);
    private static readonly Brush Active = Frozen(0x76, 0xDC, 0xC4);
    private static readonly Brush Waiting = Frozen(0xFF, 0xD1, 0x85);

    public IslandWindow() => InitializeComponent();

    public void SetStatus(IslandStatus status)
    {
        string text = status.GenericText;
        Summary.Text = text;
        Unread.Text = status.Unread > 0 ? status.Unread.ToString() : string.Empty;
        Dot.Fill = status.Waiting > 0 ? Waiting : status.Active > 0 ? Active : Idle;
        CardActive.Text = $"Active: {status.Active}";
        CardWaiting.Text = $"Waiting for you: {status.Waiting}";
        CardUnread.Text = $"Unread: {status.Unread}";
        AutomationProperties.SetName(this, $"Island. {text}. {status.Unread} unread.");
    }

    public void SetExpanded(bool expanded)
    {
        Compact.Visibility = expanded ? Visibility.Collapsed : Visibility.Visible;
        Card.Visibility = expanded ? Visibility.Visible : Visibility.Collapsed;
    }

    private static SolidColorBrush Frozen(byte r, byte g, byte b)
    {
        var brush = new SolidColorBrush(Color.FromRgb(r, g, b));
        brush.Freeze();
        return brush;
    }
}
