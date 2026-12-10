using Android.Graphics;
using Android.Widget;

namespace PDFReader;

/// <summary>
/// Puts a rendered page on screen with every pixel it was rendered with. MAUI loads image streams
/// through Glide, which scales them down to the size of the view; the reader zooms by scaling that
/// same view, so the extra resolution rendered for the zoom was thrown away before being shown.
/// </summary>
internal static class PageImage
{
    public static async Task SetAsync(Image image, byte[]? png)
    {
        using var bitmap = png is null ? null : await Task.Run(() => BitmapFactory.DecodeByteArray(png, 0, png.Length));
        if (png is not null && bitmap is null)
            throw new InvalidOperationException("The rendered page could not be decoded.");

        // Without a native view the reader was closed while the page was being decoded.
        (image.Handler?.PlatformView as ImageView)?.SetImageBitmap(bitmap);
    }
}
