using System.Globalization;
using PDFReader.Models;

namespace PDFReader.Services;

/// <summary>
/// Turns the outline read from a PDF into the rows of the "Contents" tab, kept out of the reader so
/// it can be tested. The outline is a file anyone can write, so nothing in it is trusted:
/// <list type="bullet">
/// <item>An entry that leads to a page of this document becomes a row that goes there.</item>
/// <item>An entry that leads nowhere in it (a web address, another file, a page past the end, a
/// heading that only groups others) is kept as a row without a page, which cannot be tapped,
/// <b>only if something under it leads to a page</b>: it gives its children their context. With
/// nothing reachable under it, it is left out, because a row that does nothing is only noise.</item>
/// <item>Titles go on one line, and an empty one gets a placeholder.</item>
/// <item>Depth and number of rows are capped (<see cref="MaxDepth"/>, <see cref="MaxEntries"/>), so a
/// broken or hostile outline cannot hang the reader.</item>
/// </list>
/// </summary>
public static class OutlineRules
{
    /// <summary>Deeper levels are not read: no real document nests its contents this far.</summary>
    public const int MaxDepth = 32;

    /// <summary>Rows beyond this are dropped; a list this long is not read entry by entry anyway.</summary>
    public const int MaxEntries = 5000;

    /// <summary>A title longer than this would not fit in the list.</summary>
    public const int MaxTitleLength = 200;

    /// <summary>Room per level on the left, in device-independent pixels.</summary>
    public const double IndentPerLevel = 16;

    /// <summary>Levels deeper than this are drawn at this one: on a phone the title would have no room left.</summary>
    public const int MaxIndentLevel = 6;

    /// <summary>The rows of the outline in reading order, each with its level.</summary>
    public static List<OutlineListItem> Flatten(IEnumerable<PdfOutlineNode>? roots, int pageCount, ILocalizationService localization)
    {
        var rows = new List<OutlineListItem>();
        foreach (var root in roots ?? [])
        {
            if (rows.Count >= MaxEntries)
                break;
            Add(root, 0, pageCount, localization, rows);
        }
        return rows;
    }

    /// <summary>Adds the node and what is under it; returns whether any of them leads to a page.</summary>
    private static bool Add(PdfOutlineNode node, int level, int pageCount, ILocalizationService localization, List<OutlineListItem> rows)
    {
        if (level > MaxDepth || rows.Count >= MaxEntries)
            return false;

        var page = node.PageIndex is { } index && index >= 0 && index < pageCount ? index : (int?)null;
        var at = rows.Count;
        rows.Add(new OutlineListItem(
            CleanTitle(node.Title, localization),
            level,
            page,
            PageText(page),
            Indent(level)));

        var reachable = page is not null;
        foreach (var child in node.Children ?? [])
            reachable |= Add(child, level + 1, pageCount, localization, rows);

        // Nothing under a dead entry leads anywhere either: it goes, and so would its children
        // (they would have gone on their own, being unreachable too).
        if (!reachable)
            rows.RemoveRange(at, rows.Count - at);

        return reachable;
    }

    /// <summary>The title on one line and trimmed; nothing at all gets a placeholder so no row is empty.</summary>
    public static string CleanTitle(string? title, ILocalizationService localization)
    {
        var oneLine = string.Join(' ', (title ?? string.Empty)
            .Split(['\r', '\n', '\t', '\0'], StringSplitOptions.RemoveEmptyEntries)
            .Select(part => part.Trim())
            .Where(part => part.Length > 0));

        if (oneLine.Length == 0)
            return localization["outline_untitled"];

        return oneLine.Length > MaxTitleLength ? oneLine[..MaxTitleLength].TrimEnd() + "…" : oneLine;
    }

    /// <summary>The page as shown at the end of the row, counted from 1; empty without a page.</summary>
    public static string PageText(int? pageIndex) =>
        pageIndex is { } index ? (index + 1).ToString(CultureInfo.CurrentCulture) : string.Empty;

    /// <summary>Room on the left for a level, so the depth reads at a glance without eating the title.</summary>
    public static Thickness Indent(int level) =>
        new(Math.Clamp(level, 0, MaxIndentLevel) * IndentPerLevel, 0, 0, 0);
}
