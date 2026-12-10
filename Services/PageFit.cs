namespace PDFReader.Services;

/// <summary>How the reader sizes a page until the user zooms by hand.</summary>
public enum PageFit
{
    /// <summary>The whole page is visible.</summary>
    WholePage,

    /// <summary>The page takes the full width; its height is scrolled.</summary>
    Width,

    /// <summary>The page at the size it has on paper: 100 %.</summary>
    ActualSize
}
