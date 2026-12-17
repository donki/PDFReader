namespace PDFReader.Models;

/// <summary>A bookmark with its texts already localized, so the list binds straight to it.</summary>
/// <param name="Bookmark">The bookmark this row represents.</param>
/// <param name="Name">Name given by the user.</param>
/// <param name="PageText">The page it points to, for example "Página 12".</param>
public record BookmarkListItem(PdfBookmark Bookmark, string Name, string PageText);
