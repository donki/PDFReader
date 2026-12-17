namespace PDFReader.Services;

/// <summary>
/// Draws the thumbnails of the pages in view, one at a time, in the background, and keeps the
/// latest ones in a bounded cache. Kept out of the reader so it can be tested.
/// <list type="bullet">
/// <item>Only the pages in view and a few around them (<see cref="Margin"/>) are drawn; a page that
/// scrolls out before its turn is skipped, so a fast scroll through 200 pages does not leave 200
/// renders queued.</item>
/// <item>Before each one it waits for its turn (the page being read goes first) and stops for good
/// once disposed: closing the column or leaving the reader cancels what was left.</item>
/// <item>The cache holds at most <see cref="Capacity"/> pictures; whatever it drops is reported
/// with a null picture so the list lets go of it too.</item>
/// <item>A page that cannot be drawn is not tried again in this session.</item>
/// </list>
/// </summary>
public sealed class ThumbnailLoader : IDisposable
{
    /// <summary>Width the thumbnails are drawn at, in pixels: enough for a column about 90 dp wide.</summary>
    public const int RenderWidthPixels = 160;

    /// <summary>About 30 KB per picture: a cache this size stays near a megabyte or two.</summary>
    public const int DefaultCapacity = 60;

    /// <summary>Pages drawn beyond each end of those in view, so a short scroll finds them ready.</summary>
    public const int Margin = 4;

    private readonly Func<int, Task<byte[]>> _render;
    private readonly Func<CancellationToken, Task> _waitForTurn;
    private readonly Action<int, byte[]?> _changed;
    private readonly int _pageCount;
    private readonly LruCache<int, byte[]> _cache;
    private readonly HashSet<int> _failed = [];
    private readonly object _lock = new();
    private readonly CancellationTokenSource _cancellation = new();

    private int _first;
    private int _last = -1;
    private int _visibleFirst;
    private int _visibleLast = -1;
    private bool _running;
    private Task _worker = Task.CompletedTask;

    /// <param name="pageCount">Pages in the document.</param>
    /// <param name="render">Draws a page small and returns it as an image file.</param>
    /// <param name="waitForTurn">Completes when a thumbnail may be drawn without holding up the page being read.</param>
    /// <param name="changed">A page got its picture, or lost it (null) to the cache. Called from a background thread.</param>
    /// <param name="capacity">Pictures kept at most.</param>
    public ThumbnailLoader(
        int pageCount,
        Func<int, Task<byte[]>> render,
        Func<CancellationToken, Task> waitForTurn,
        Action<int, byte[]?> changed,
        int capacity = DefaultCapacity)
    {
        _pageCount = pageCount;
        _render = render;
        _waitForTurn = waitForTurn;
        _changed = changed;
        _cache = new LruCache<int, byte[]>(capacity);
    }

    public int Capacity => _cache.Capacity;

    /// <summary>The work under way, so whoever needs to can wait for it to finish (the tests).</summary>
    public Task Worker
    {
        get
        {
            lock (_lock)
                return _worker;
        }
    }

    public bool IsDisposed => _cancellation.IsCancellationRequested;

    /// <summary>
    /// The pages now in view (as the list reports them). Pages around them are added, the window
    /// is kept within the cache, and drawing starts if it was idle.
    /// </summary>
    public void Show(int firstVisible, int lastVisible)
    {
        lock (_lock)
        {
            if (IsDisposed || _pageCount <= 0)
                return;

            (_visibleFirst, _visibleLast) = Window(firstVisible, lastVisible, 0, _pageCount, _cache.Capacity);
            (_first, _last) = Window(firstVisible, lastVisible, Margin, _pageCount, _cache.Capacity);

            if (_running || NextPage() is null)
                return;

            _running = true;
            _worker = Task.Run(RunAsync);
        }
    }

    /// <summary>The picture of a page, if it has been drawn and is still kept.</summary>
    public bool TryGet(int pageIndex, out byte[] png)
    {
        lock (_lock)
            return _cache.TryGet(pageIndex, out png);
    }

    /// <summary>
    /// The pages wanted for a view of <paramref name="first"/>..<paramref name="last"/>, with
    /// <paramref name="margin"/> more on each end, within the document and never more than the
    /// cache can hold (the pages in view come first).
    /// </summary>
    public static (int First, int Last) Window(int first, int last, int margin, int pageCount, int capacity)
    {
        if (pageCount <= 0)
            return (0, -1);

        if (last < first)
            (first, last) = (last, first);

        first = Math.Clamp(first, 0, pageCount - 1);
        last = Math.Clamp(last, 0, pageCount - 1);

        var from = Math.Max(0, first - margin);
        var to = Math.Min(pageCount - 1, last + margin);
        if (to - from + 1 > capacity)
        {
            from = first;
            to = Math.Min(to, from + capacity - 1);
        }
        return (from, to);
    }

    private async Task RunAsync()
    {
        var token = _cancellation.Token;
        while (true)
        {
            int page;
            lock (_lock)
            {
                if (token.IsCancellationRequested || NextPage() is not { } next)
                {
                    _running = false;
                    return;
                }
                page = next;
            }

            try
            {
                await _waitForTurn(token).ConfigureAwait(false);
                token.ThrowIfCancellationRequested(); // closed while it waited: not even one more
                var png = await _render(page).ConfigureAwait(false);

                List<int> dropped;
                lock (_lock)
                {
                    if (token.IsCancellationRequested)
                    {
                        _running = false;
                        return;
                    }
                    dropped = _cache.Put(page, png);
                }

                foreach (var gone in dropped)
                    _changed(gone, null);
                _changed(page, png);
            }
            catch (Exception) when (token.IsCancellationRequested)
            {
                lock (_lock)
                    _running = false;
                return;
            }
            catch (ObjectDisposedException)
            {
                // The document was closed under it: there is nothing left to draw.
                lock (_lock)
                    _running = false;
                return;
            }
            catch (Exception)
            {
                lock (_lock)
                    _failed.Add(page);
            }
        }
    }

    /// <summary>
    /// Next page to draw: those in view from the top, then those around them; already drawn ones
    /// are marked as just used so the cache keeps what is on screen. Called under the lock.
    /// </summary>
    private int? NextPage()
    {
        int? next = null;
        for (var page = _visibleFirst; page <= _visibleLast; page++)
            next ??= Pending(page);

        for (var page = _first; page <= _last; page++)
        {
            if (page < _visibleFirst || page > _visibleLast)
                next ??= Pending(page);
        }
        return next;
    }

    private int? Pending(int page)
    {
        if (_cache.Contains(page))
        {
            _cache.Touch(page);
            return null;
        }
        return _failed.Contains(page) ? null : page;
    }

    /// <summary>Stops drawing and forgets every picture. Whatever was being drawn is thrown away.</summary>
    public void Dispose()
    {
        lock (_lock)
        {
            if (IsDisposed)
                return;

            _cancellation.Cancel();
            _cache.Clear();
        }
    }
}
