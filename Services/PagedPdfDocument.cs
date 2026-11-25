namespace PDFReader.Services;

/// <summary>
/// A document over a native renderer that hands out one page at a time (android.graphics.pdf.PdfRenderer).
/// The order of the native calls lives here, so the platform code is only the calls themselves:
/// every opened page is closed, also when something fails, and before anything else touches the
/// renderer (PdfRenderer refuses to open a second page, or to draw on a bitmap, while one is open);
/// a page or bitmap the platform cannot provide is an error; the bitmap is always released; and a
/// search hit that wraps across lines becomes a single match.
/// Kept apart from the platform code so it can be tested without a device (constitucion, General 8.6).
/// </summary>
public abstract class PagedPdfDocument<TPage, TBitmap>(int pageCount) : PdfDocumentBase(pageCount)
    where TPage : class
    where TBitmap : class
{
    /// <summary>Opens a page; null if the renderer did not give one.</summary>
    protected abstract TPage? OpenNativePage(int pageIndex);

    /// <summary>Closes a page (disposing the managed wrapper is not enough on Android).</summary>
    protected abstract void CloseNativePage(TPage page);

    /// <summary>Size of the page in points.</summary>
    protected abstract (int Width, int Height) PageSize(TPage page);

    /// <summary>A bitmap of that size; null if it could not be allocated.</summary>
    protected abstract TBitmap? CreateBitmap(int width, int height);

    /// <summary>Paints the paper white and the page over it (PDF pages are transparent where there is no ink).</summary>
    protected abstract void RenderPage(TPage page, TBitmap bitmap);

    /// <summary>Paints a translucent marker over each rectangle, given in bitmap pixels.</summary>
    protected abstract void DrawHighlights(TBitmap bitmap, IReadOnlyList<(float Left, float Top, float Right, float Bottom)> rectangles);

    /// <summary>The bitmap as PNG.</summary>
    protected abstract Task<byte[]> EncodePngAsync(TBitmap bitmap);

    /// <summary>Frees the bitmap's native memory.</summary>
    protected abstract void ReleaseBitmap(TBitmap bitmap);

    /// <summary>The hits of <paramref name="query"/> on the page, each as the rectangles it covers, in page points.</summary>
    protected virtual IEnumerable<IEnumerable<(float Left, float Top, float Right, float Bottom)>> FindText(TPage page, string query) => [];

    protected sealed override (double Width, double Height) MeasurePage(int pageIndex)
    {
        var page = OpenPage(pageIndex);
        try
        {
            return PageSize(page);
        }
        finally
        {
            CloseNativePage(page);
        }
    }

    protected sealed override async Task<byte[]> RenderPngAsync(int pageIndex, int targetWidthPixels, IReadOnlyList<PdfTextMatch> highlights)
    {
        TPage? page = OpenPage(pageIndex);
        TBitmap? bitmap = null;
        try
        {
            var (pageWidth, pageHeight) = PageSize(page);
            var (width, height) = PdfPageMath.ScalePage(pageWidth, pageHeight, targetWidthPixels);

            bitmap = CreateBitmap(width, height)
                ?? throw new InvalidOperationException($"Could not allocate a {width}x{height} bitmap.");

            RenderPage(page, bitmap);

            // The page must be closed before anything else touches the renderer.
            CloseNativePage(page);
            page = null;

            if (highlights.Count > 0)
                DrawHighlights(bitmap, highlights.Select(match => ToPixels(match, width, height)).ToList());

            return await EncodePngAsync(bitmap).ConfigureAwait(false);
        }
        finally
        {
            if (page is not null)
                CloseNativePage(page);

            if (bitmap is not null)
                ReleaseBitmap(bitmap);
        }
    }

    protected sealed override IEnumerable<PdfTextMatch> SearchPage(int pageIndex, string query)
    {
        var page = OpenPage(pageIndex);
        try
        {
            var (width, height) = PageSize(page);
            return FindText(page, query)
                .Select(rectangles => PdfPageMath.NormalizeMatch(pageIndex, rectangles, width, height))
                .OfType<PdfTextMatch>()
                .ToList();
        }
        finally
        {
            CloseNativePage(page);
        }
    }

    private TPage OpenPage(int pageIndex) =>
        OpenNativePage(pageIndex) ?? throw new InvalidOperationException($"Page {pageIndex} could not be opened.");
}
