using Microsoft.Extensions.Logging;
using PDFReader.Models;
using UglyToad.PdfPig;
using UglyToad.PdfPig.Outline;

namespace PDFReader.Services;

/// <summary>
/// Reads the outline with PdfPig (Apache-2.0, plain .NET; see THIRD-PARTY-NOTICES.md). It is used
/// for this alone: pages are still drawn by Android's own renderer.
/// The file is read from a stream, so only the parts the outline needs are loaded, and on a
/// background thread, so a large document does not hold up the page.
/// </summary>
public sealed class PdfPigOutlineReader(ILogger<PdfPigOutlineReader> logger) : IPdfOutlineReader
{
    public Task<IReadOnlyList<PdfOutlineNode>> ReadAsync(string filePath, string? password, CancellationToken cancellationToken = default) =>
        Task.Run(() => Read(filePath, password, cancellationToken), cancellationToken)
            .ContinueWith(
                task => task.IsCompletedSuccessfully ? task.Result : (IReadOnlyList<PdfOutlineNode>)[],
                CancellationToken.None,
                TaskContinuationOptions.ExecuteSynchronously,
                TaskScheduler.Default);

    private IReadOnlyList<PdfOutlineNode> Read(string filePath, string? password, CancellationToken cancellationToken)
    {
        try
        {
            using var stream = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            using var document = PdfDocument.Open(stream, new ParsingOptions
            {
                UseLenientParsing = true,
                SkipMissingFonts = true,
                Password = password ?? string.Empty
            });

            cancellationToken.ThrowIfCancellationRequested();
            // Headings that only group others are asked for too: OutlineRules decides what to do with them.
            return document.TryGetBookmarks(out var bookmarks, allowContainerNode: true) ? Convert(bookmarks.Roots) : [];
        }
        catch (Exception ex)
        {
            // Without an outline the reader works as before; telling the user would only worry them.
            // A read cancelled because the reader was closed ends here too.
            logger.LogInformation(ex, "No outline could be read from the document.");
            return [];
        }
    }

    /// <summary>
    /// PdfPig numbers pages from 1; the app from 0. Only an entry within this document has a page:
    /// one that points into another file or an attached one carries that file's page number, which
    /// here would lead to the wrong page, so it gets none (as a web address).
    /// </summary>
    public static IReadOnlyList<PdfOutlineNode> Convert(IEnumerable<BookmarkNode>? nodes) =>
        (nodes ?? []).Select(node => new PdfOutlineNode(
            node.Title,
            PageIndexOf(node),
            Convert(node.Children))).ToList();

    private static int? PageIndexOf(BookmarkNode node) => node switch
    {
        ExternalBookmarkNode or EmbeddedBookmarkNode => null,
        DocumentBookmarkNode { PageNumber: > 0 } inDocument => inDocument.PageNumber - 1,
        _ => null
    };
}
