namespace PDFReader.Services;

/// <summary>
/// Lets background drawing (thumbnails) give way to the page the user is reading. The document
/// draws one page at a time, so the reader marks each render of its page with <see cref="Begin"/>
/// and the background work waits with <see cref="WaitIdleAsync"/> before each of its own: the page
/// is held up by at most one small thumbnail, never by a queue of them.
/// </summary>
public sealed class RenderPriority
{
    private readonly object _lock = new();
    private int _busy;
    private TaskCompletionSource _idle = Completed();

    public bool IsBusy
    {
        get
        {
            lock (_lock)
                return _busy > 0;
        }
    }

    /// <summary>The page is being drawn until the returned scope is disposed.</summary>
    public IDisposable Begin()
    {
        lock (_lock)
        {
            if (_busy++ == 0)
                _idle = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        }
        return new Scope(this);
    }

    /// <summary>Completes when no page is being drawn.</summary>
    public Task WaitIdleAsync(CancellationToken cancellationToken = default)
    {
        Task idle;
        lock (_lock)
            idle = _idle.Task;
        return idle.WaitAsync(cancellationToken);
    }

    private void End()
    {
        lock (_lock)
        {
            if (--_busy == 0)
                _idle.TrySetResult();
        }
    }

    private static TaskCompletionSource Completed()
    {
        var done = new TaskCompletionSource();
        done.SetResult();
        return done;
    }

    private sealed class Scope(RenderPriority owner) : IDisposable
    {
        private int _disposed;

        public void Dispose()
        {
            if (Interlocked.Exchange(ref _disposed, 1) == 0)
                owner.End();
        }
    }
}
