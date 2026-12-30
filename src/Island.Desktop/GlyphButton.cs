using System.Windows;
using System.Windows.Controls;

namespace Island.Desktop;

/// <summary>
/// A button with an icon, used for tabs and tiles. Its content stays the complete text, so assistive
/// technology reads that and the styles can lay the parts out separately.
/// </summary>
internal sealed class GlyphButton : Button
{
    public static readonly DependencyProperty GlyphProperty = DependencyProperty.Register(
        nameof(Glyph), typeof(string), typeof(GlyphButton), new PropertyMetadata(string.Empty));

    public static readonly DependencyProperty LabelProperty = DependencyProperty.Register(
        nameof(Label), typeof(string), typeof(GlyphButton), new PropertyMetadata(string.Empty));

    public static readonly DependencyProperty StateProperty = DependencyProperty.Register(
        nameof(State), typeof(string), typeof(GlyphButton), new PropertyMetadata(string.Empty));

    public static readonly DependencyProperty IsOnProperty = DependencyProperty.Register(
        nameof(IsOn), typeof(bool), typeof(GlyphButton), new PropertyMetadata(false));

    /// <summary>Whether an open tab has room for its name.</summary>
    public static readonly DependencyProperty ShowsNameProperty = DependencyProperty.Register(
        nameof(ShowsName), typeof(bool), typeof(GlyphButton), new PropertyMetadata(true));

    /// <summary>A tile with room for one line of words instead of two.</summary>
    public static readonly DependencyProperty IsLowProperty = DependencyProperty.Register(
        nameof(IsLow), typeof(bool), typeof(GlyphButton), new PropertyMetadata(false));

    public bool IsLow
    {
        get => (bool)GetValue(IsLowProperty);
        set => SetValue(IsLowProperty, value);
    }

    public string Glyph
    {
        get => (string)GetValue(GlyphProperty);
        set => SetValue(GlyphProperty, value);
    }

    /// <summary>The first line of a tile.</summary>
    public string Label
    {
        get => (string)GetValue(LabelProperty);
        set => SetValue(LabelProperty, value);
    }

    /// <summary>The second line of a tile. Always a word, so colour is never the only sign.</summary>
    public string State
    {
        get => (string)GetValue(StateProperty);
        set => SetValue(StateProperty, value);
    }

    public bool ShowsName
    {
        get => (bool)GetValue(ShowsNameProperty);
        set => SetValue(ShowsNameProperty, value);
    }

    public bool IsOn
    {
        get => (bool)GetValue(IsOnProperty);
        set => SetValue(IsOnProperty, value);
    }
}
