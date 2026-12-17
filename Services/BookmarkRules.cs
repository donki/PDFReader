using PDFReader.Models;

namespace PDFReader.Services;

/// <summary>
/// Rules of the user's bookmarks, kept out of the reader so they can be tested: one bookmark per
/// page, always in page order, and a name that is never empty. Every change returns a new list
/// and leaves the one it was given untouched, so a save that fails does not leave the screen
/// showing something that was never stored.
/// </summary>
public static class BookmarkRules
{
    /// <summary>A name longer than this would not fit in the list anyway.</summary>
    public const int MaxNameLength = 120;

    /// <summary>Name a new bookmark gets unless the user writes another: "Página 12".</summary>
    public static string DefaultName(int pageIndex, ILocalizationService localization) =>
        localization.Format("bookmark_default_name", pageIndex + 1);

    /// <summary>Bookmarks in page order. Null (an index written before bookmarks existed) counts as none.</summary>
    public static List<PdfBookmark> Sorted(IEnumerable<PdfBookmark>? bookmarks) =>
        (bookmarks ?? []).OrderBy(b => b.PageIndex).ToList();

    /// <summary>The bookmark on <paramref name="pageIndex"/>, or null if that page is not marked.</summary>
    public static PdfBookmark? Find(IEnumerable<PdfBookmark>? bookmarks, int pageIndex) =>
        (bookmarks ?? []).FirstOrDefault(b => b.PageIndex == pageIndex);

    public static bool Has(IEnumerable<PdfBookmark>? bookmarks, int pageIndex) => Find(bookmarks, pageIndex) is not null;

    /// <summary>
    /// Marks <paramref name="pageIndex"/>. A page holds one bookmark: marking it again replaces the
    /// name of the one it had.
    /// </summary>
    public static List<PdfBookmark> Add(IEnumerable<PdfBookmark>? bookmarks, int pageIndex, string? name, string defaultName)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(pageIndex);

        var result = (bookmarks ?? []).Where(b => b.PageIndex != pageIndex).ToList();
        result.Add(new PdfBookmark { PageIndex = pageIndex, Name = CleanName(name, defaultName) });
        return Sorted(result);
    }

    /// <summary>Unmarks <paramref name="pageIndex"/>; a page that was not marked leaves the list as it was.</summary>
    public static List<PdfBookmark> Remove(IEnumerable<PdfBookmark>? bookmarks, int pageIndex) =>
        Sorted((bookmarks ?? []).Where(b => b.PageIndex != pageIndex));

    /// <summary>Gives the bookmark on <paramref name="pageIndex"/> another name; an empty one brings back the default.</summary>
    public static List<PdfBookmark> Rename(IEnumerable<PdfBookmark>? bookmarks, int pageIndex, string? name, string defaultName) =>
        Sorted((bookmarks ?? []).Select(b => b.PageIndex == pageIndex
            ? new PdfBookmark { PageIndex = b.PageIndex, Name = CleanName(name, defaultName) }
            : b));

    /// <summary>
    /// What the user typed, on one line and without the spaces around it. Nothing at all means the
    /// default name, so no bookmark ends up as an empty row.
    /// </summary>
    public static string CleanName(string? name, string defaultName)
    {
        var oneLine = string.Join(' ', (name ?? string.Empty).Split(['\r', '\n', '\t'], StringSplitOptions.RemoveEmptyEntries)).Trim();
        if (oneLine.Length == 0)
            return defaultName;

        return oneLine.Length > MaxNameLength ? oneLine[..MaxNameLength].TrimEnd() : oneLine;
    }

    /// <summary>Rows of the bookmark list, in page order and with their texts in the current language.</summary>
    public static List<BookmarkListItem> ToListItems(IEnumerable<PdfBookmark>? bookmarks, ILocalizationService localization) =>
        Sorted(bookmarks)
            .Select(b => new BookmarkListItem(b, b.Name, localization.Format("bookmark_page", b.PageIndex + 1)))
            .ToList();
}
