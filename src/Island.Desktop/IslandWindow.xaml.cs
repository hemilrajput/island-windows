using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using Island.Core.Presentation;
using Island.Core.Settings;
using Island.Core.Tasks;

namespace Island.Desktop;

internal enum IslandView { Compact, Banner, Expanded }

/// <summary>View only. Size, position and lifetime belong to <see cref="IslandHost"/>.</summary>
internal partial class IslandWindow : Window
{
    private IslandView _view = IslandView.Compact;

    public IslandWindow() => InitializeComponent();

    public void SetTasks(TaskHub hub, TaskSnapshot snapshot, PrivacyLevel privacy)
    {
        IslandStatus status = snapshot.Status;
        string text = status.GenericText; // Too narrow for project names, so always neutral.
        bool waiting = status.Waiting > 0;
        Summary.Text = text;
        Unread.Text = status.Unread > 0 ? status.Unread.ToString() : string.Empty;
        Attention.Visibility = waiting ? Visibility.Visible : Visibility.Collapsed;
        Dot.Visibility = waiting ? Visibility.Collapsed : Visibility.Visible;
        Dot.SetResourceReference(
            System.Windows.Shapes.Shape.FillProperty, status.Active > 0 ? "Island.Active" : "Island.Secondary");
        CardTitle.Text = status.Unread > 0 ? $"Tasks ({status.Unread} unread)" : "Tasks";
        if (_view == IslandView.Expanded)
        {
            Tasks.Update(hub, snapshot, privacy);
        }
        else
        {
            Tasks.Clear(); // Rows cost a process check each, so build them only when they can be seen.
        }

        AutomationProperties.SetName(this, $"Island. {text}. {status.Unread} unread.");
    }

    /// <summary>Call <see cref="SetTasks"/> afterwards, because only the open card has rows.</summary>
    public void SetView(IslandView view)
    {
        _view = view;
        Compact.Visibility = Show(view == IslandView.Compact);
        Banner.Visibility = Show(view == IslandView.Banner);
        Card.Visibility = Show(view == IslandView.Expanded);
    }

    public void SetAlert(TaskItem? task, PrivacyLevel privacy, bool inline)
    {
        string text = task is null ? string.Empty
            : privacy == PrivacyLevel.Details ? TaskText.Detailed(task) : TaskText.Generic(task);
        BannerText.Text = inline ? string.Empty : text;
        BannerSymbol.Text = task is null ? string.Empty : privacy == PrivacyLevel.Details ? TaskText.Symbol(task) : "!";
        Inline.Text = inline ? text : string.Empty;
        Inline.Visibility = Show(inline && task is not null);
        if (task is not null)
        {
            Announce(inline ? Inline : BannerText);
        }
    }

    private static void Announce(TextBlock text) =>
        (UIElementAutomationPeer.FromElement(text) ?? UIElementAutomationPeer.CreatePeerForElement(text))
            ?.RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);

    private static Visibility Show(bool visible) => visible ? Visibility.Visible : Visibility.Collapsed;
}
