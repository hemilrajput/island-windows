using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using Island.Core.Tasks;

namespace Island.Desktop;

internal enum Tone { Neutral, Active, Waiting, Failure }

/// <summary>
/// A symbol in a small rounded square. Every state has its own shape, so colour is never the only sign.
/// Its accessible name is the plain character the symbol stands for.
/// </summary>
internal sealed class StatusMark : Control
{
    public const string Attention = "\uE7BA", Claude = "\uE99A";

    public static readonly DependencyProperty GlyphProperty = DependencyProperty.Register(
        nameof(Glyph), typeof(string), typeof(StatusMark), new PropertyMetadata(string.Empty));

    public static readonly DependencyProperty ToneProperty = DependencyProperty.Register(
        nameof(Tone), typeof(Tone), typeof(StatusMark), new PropertyMetadata(Tone.Neutral));

    public StatusMark()
    {
        Focusable = false;
        SetResourceReference(StyleProperty, "Island.StatusMark");
    }

    public string Glyph
    {
        get => (string)GetValue(GlyphProperty);
        set => SetValue(GlyphProperty, value);
    }

    public Tone Tone
    {
        get => (Tone)GetValue(ToneProperty);
        set => SetValue(ToneProperty, value);
    }

    public static (string Glyph, Tone Tone) For(TaskItem task) => task switch
    {
        { Stale: true } => ("\uE897", Tone.Neutral),
        { State: TaskState.Waiting } => (Attention, Tone.Waiting),
        { State: TaskState.Failed } => ("\uEA39", Tone.Failure),
        { State: TaskState.Running } => ("\uE895", Tone.Active),
        { State: TaskState.Cancelled } => ("\uE738", Tone.Neutral),
        _ => ("\uE73E", Tone.Active),
    };

    /// <summary>Stands for the tool or the kind of work, in place of a name.</summary>
    public static string ToolOf(TaskItem task) => task switch
    {
        { Key.Source: TaskSource.ClaudeCode } => Claude,
        { Key.Source: TaskSource.Codex } => "\uE943",
        { Activity: TaskActivity.Test } => "\uE9D5",
        _ => "\uEC7A",
    };

    protected override AutomationPeer OnCreateAutomationPeer() => new Peer(this);

    private sealed class Peer(StatusMark owner) : FrameworkElementAutomationPeer(owner)
    {
        protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Image;
    }
}
