namespace PDFReader.Models;

/// <summary>
/// One entry of the outline (the table of contents a PDF may carry), as read from the file and
/// before any rule is applied to it.
/// </summary>
/// <param name="Title">Title as written in the document; it may be empty or span several lines.</param>
/// <param name="PageIndex">Page it points to, counted from 0; null when it points nowhere in this document
/// (a web address, another file, or a heading that only groups its children).</param>
/// <param name="Children">Entries under this one.</param>
public sealed record PdfOutlineNode(string? Title, int? PageIndex, IReadOnlyList<PdfOutlineNode> Children);
