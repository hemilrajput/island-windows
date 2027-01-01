using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Island.Core.Presentation;

namespace Island.Desktop;

/// <summary>The picture of an app, made for exactly the pixels it covers on its display, so nothing is scaled while drawing.</summary>
internal sealed class AppPicture : Image
{
    private readonly double _side;
    private ImageSource? _whole;
    private double _scale;

    public AppPicture(double side)
    {
        (_side, Width, Height) = (side, side, side);
        RenderOptions.SetBitmapScalingMode(this, BitmapScalingMode.HighQuality);
        Loaded += (_, _) => Fit(VisualTreeHelper.GetDpi(this).DpiScaleX); // Its display is only known now.
    }

    public void Show(ImageSource? whole)
    {
        if (!ReferenceEquals(_whole, whole))
        {
            (_whole, _scale) = (whole, 0);
            Fit(VisualTreeHelper.GetDpi(this).DpiScaleX);
        }
    }

    protected override void OnDpiChanged(DpiScale oldDpi, DpiScale newDpi)
    {
        base.OnDpiChanged(oldDpi, newDpi);
        Fit(newDpi.DpiScaleX);
    }

    internal void Fit(double scale)
    {
        if (_scale == scale)
        {
            return;
        }

        _scale = scale;
        int pixels = Math.Max(1, (int)Math.Round(_side * scale));
        Width = Height = pixels / scale;
        Source = _whole is BitmapSource { PixelWidth: var w, PixelHeight: var h } picture && Math.Max(w, h) > pixels ? Reduce(picture, pixels) : _whole;
    }

    /// <summary>Expects colours multiplied by how solid they are, as all pictures of apps are here.</summary>
    internal static BitmapSource Reduce(BitmapSource picture, int side)
    {
        BitmapSource source = picture.Format == PixelFormats.Pbgra32 ? picture : new FormatConvertedBitmap(picture, PixelFormats.Pbgra32, null, 0);
        var pixels = new byte[source.PixelWidth * source.PixelHeight * 4];
        source.CopyPixels(pixels, source.PixelWidth * 4, 0);
        (pixels, int width, int height) = PictureScale.Reduce(pixels, source.PixelWidth, source.PixelHeight, side);
        var small = BitmapSource.Create(width, height, 96, 96, PixelFormats.Pbgra32, null, pixels, width * 4);
        small.Freeze();
        return small;
    }
}
