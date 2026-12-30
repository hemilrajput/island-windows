using System.Collections.ObjectModel;
using System.Windows.Media;

namespace Island.Desktop;

internal static class Rows
{
    private const double Row = 48, Gap = 6, Heading = 27;

    /// <summary>
    /// The height of some rows with the gaps between them, and of the headings among them. At 125% or 150% Windows
    /// draws a gap a little wider, and without that the last row would be cut.
    /// </summary>
    public static double Height(Visual owner, int rows, int headings = 0)
    {
        double scale = VisualTreeHelper.GetDpi(owner).DpiScaleY;
        double Round(double length) => Math.Round(length * scale) / scale;
        return rows * Round(Row) + (rows - 1) * Round(Gap) + headings * Math.Ceiling(Heading * scale) / scale;
    }

    /// <summary>Edits a list in place, so scrolling and the rows that did not change stay put.</summary>
    public static void Synchronise<TRow, TItem>(
        ObservableCollection<TRow> rows, IReadOnlyList<TItem> items, Func<TRow, Guid> rowId, Func<TItem, Guid> itemId,
        Func<TItem, TRow> create, Action<TRow, TItem, int> update)
    {
        HashSet<Guid> wanted = [.. items.Select(itemId)];
        for (int i = rows.Count - 1; i >= 0; i--)
        {
            if (!wanted.Contains(rowId(rows[i])))
            {
                rows.RemoveAt(i);
            }
        }

        for (int i = 0; i < items.Count; i++)
        {
            Guid id = itemId(items[i]);
            int existing = -1;
            for (int j = i; j < rows.Count && existing < 0; j++)
            {
                existing = rowId(rows[j]) == id ? j : -1;
            }

            if (existing < 0)
            {
                rows.Insert(i, create(items[i]));
            }
            else if (existing != i)
            {
                rows.Move(existing, i);
            }

            update(rows[i], items[i], i);
        }
    }
}
