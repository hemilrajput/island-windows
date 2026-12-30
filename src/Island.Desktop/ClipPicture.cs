using System.Buffers.Binary;
using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Island.Core.Clips;

namespace Island.Desktop;

/// <summary>Turns a copied picture into a PNG that is safe to keep. Slow for large pictures, so keep it off the dispatcher.</summary>
internal static class ClipPicture
{
    private const int FileHeader = 14;
    private const long MaximumPixels = 64_000_000;

    public static ClipItem? FromBitmap(byte[] bitmap, DateTimeOffset now)
    {
        if (bitmap.Length < 40)
        {
            return null;
        }

        // The clipboard leaves out the file header, which says where the pixels start.
        int header = BinaryPrimitives.ReadInt32LittleEndian(bitmap);
        int bits = BinaryPrimitives.ReadInt16LittleEndian(bitmap.AsSpan(14)), compression = BinaryPrimitives.ReadInt32LittleEndian(bitmap.AsSpan(16));
        long colours = BinaryPrimitives.ReadUInt32LittleEndian(bitmap.AsSpan(32));
        colours = colours == 0 && bits <= 8 ? 1L << Math.Clamp(bits, 0, 8) : colours;
        long pixels = FileHeader + (long)header + colours * 4 + (header == 40 && compression == 3 ? 12 : 0);
        if (header is < 40 or > 1024 || pixels >= FileHeader + bitmap.Length)
        {
            return null;
        }

        byte[] file = new byte[FileHeader + bitmap.Length];
        (file[0], file[1]) = ((byte)'B', (byte)'M');
        BinaryPrimitives.WriteInt32LittleEndian(file.AsSpan(2), file.Length);
        BinaryPrimitives.WriteInt32LittleEndian(file.AsSpan(10), (int)pixels);
        bitmap.CopyTo(file, FileHeader);
        return Encode(file, now);
    }

    public static ClipItem? FromPng(byte[] png, DateTimeOffset now) => Encode(png, now);

    /// <summary>Decoding and encoding again drops anything hidden in the original, such as a location.</summary>
    private static ClipItem? Encode(byte[] file, DateTimeOffset now)
    {
        try
        {
            using var source = new MemoryStream(file);
            BitmapFrame frame = BitmapDecoder.Create(source, BitmapCreateOptions.DelayCreation, BitmapCacheOption.None).Frames[0];
            if ((long)frame.PixelWidth * frame.PixelHeight > MaximumPixels)
            {
                return null;
            }

            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(new FormatConvertedBitmap(frame, PixelFormats.Bgra32, null, 0)));
            using var result = new MemoryStream();
            encoder.Save(result);
            return ClipItem.FromPicture(result.ToArray(), frame.PixelWidth, frame.PixelHeight, now);
        }
        catch (Exception error) when (error is NotSupportedException or FileFormatException or IOException or OverflowException
            or ArgumentException or InvalidOperationException or System.Runtime.InteropServices.COMException)
        {
            return null; // Not a picture WPF can read.
        }
    }
}
