using PDFReader.Models;

namespace PDFReader.Services;

/// <summary>
/// Reads the outline (table of contents) a PDF may carry. Android's renderer does not expose it,
/// so it is read apart from the rendering, from the same file.
/// </summary>
public interface IPdfOutlineReader
{
    /// <summary>
    /// The top entries of the outline, with their children; empty when the document has none or
    /// it cannot be read for any reason (an encryption the reader does not support, a damaged file).
    /// Never throws: a missing outline is not an error worth telling the user about.
    /// </summary>
    Task<IReadOnlyList<PdfOutlineNode>> ReadAsync(string filePath, string? password, CancellationToken cancellationToken = default);
}
