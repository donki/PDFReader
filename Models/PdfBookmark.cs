namespace PDFReader.Models;

/// <summary>
/// A page the user marked in a document. It lives inside its <see cref="PdfDocumentEntry"/> in the
/// library index, so removing the document from the library removes its bookmarks with it.
/// </summary>
public class PdfBookmark
{
    /// <summary>Zero based index of the marked page. A document has at most one bookmark per page.</summary>
    public int PageIndex { get; set; }

    /// <summary>Name shown in the list; "Page N" unless the user wrote another.</summary>
    public string Name { get; set; } = string.Empty;
}
