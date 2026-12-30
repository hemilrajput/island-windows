using System.Globalization;
using System.Windows.Data;

namespace Island.Desktop;

/// <summary>A size relative to the text around it, so headings and notes follow a larger text size.</summary>
internal sealed class FontScale : IValueConverter
{
    public static FontScale Instance { get; } = new();

    public object Convert(object value, Type targetType, object parameter, CultureInfo culture) =>
        Math.Round((double)value * double.Parse((string)parameter, CultureInfo.InvariantCulture));

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => throw new NotSupportedException();
}
