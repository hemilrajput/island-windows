using System.Collections.Specialized;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Media.Imaging;
using Island.Core.Clips;

namespace Island.Desktop;

/// <summary>Turns a history item into what other apps expect to paste.</summary>
internal static class ClipData
{
    public static DataObject Create(ClipItem item)
    {
        ArgumentNullException.ThrowIfNull(item);
        if (item.Kind == ClipKind.Picture)
        {
            return FromPicture(item.Picture.ToArray());
        }

        var data = new DataObject();
        switch (item.Kind)
        {
            case ClipKind.Files:
                var files = new StringCollection();
                files.AddRange(item.Text.Split('\n'));
                data.SetFileDropList(files); // Without a wish to move them, so pasting copies.
                break;
            default:
                data.SetText(item.Text, TextDataFormat.UnicodeText);
                break;
        }

        return data;
    }

    public static DataObject FromPicture(byte[] png)
    {
        var data = new DataObject();
        data.SetData("PNG", new MemoryStream(png), autoConvert: false); // Keeps see-through parts.
        data.SetImage(BitmapFrame.Create(new MemoryStream(png), BitmapCreateOptions.None, BitmapCacheOption.OnLoad));
        return data;
    }

    /// <summary>False when another app keeps the clipboard busy. It then still holds what it had, or nothing.</summary>
    public static bool TryWrite(DataObject data)
    {
        try
        {
            Clipboard.SetDataObject(data, copy: true); // Stays after Island closes.
            return true;
        }
        catch (ExternalException)
        {
            return false;
        }
    }
}
