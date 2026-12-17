namespace PDFReader.Models;

/// <summary>A row of the document's outline, flattened and with its texts ready, so the list binds straight to it.</summary>
/// <param name="Title">Title on one line.</param>
/// <param name="Level">Depth in the outline: 0 for the top entries.</param>
/// <param name="PageIndex">Page it leads to, counted from 0; null for a heading that leads nowhere.</param>
/// <param name="PageText">The page as shown, for example "12"; empty when there is none.</param>
/// <param name="Indent">Room on the left that shows the depth.</param>
public record OutlineListItem(string Title, int Level, int? PageIndex, string PageText, Thickness Indent)
{
    public bool HasPage => PageIndex is not null;

    public bool IsTopLevel => Level == 0;
}
