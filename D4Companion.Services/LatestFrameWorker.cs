namespace D4Companion.Services;

// One owner for the active frame and at most one pending frame, including during backoff.
internal sealed class LatestFrameWorker<T>(Action<T> consume, Action<Exception> report) where T : class, IDisposable
{
    private readonly object _sync = new();
    private T? _pending;
    private bool _running;

    public void Post(T frame)
    {
        T? old;
        lock (_sync)
        {
            old = _pending;
            _pending = frame;
            if (!_running)
            {
                _running = true;
                _ = Task.Run(Drain);
            }
        }
        old?.Dispose();
    }

    public void Clear()
    {
        T? old;
        lock (_sync) { old = _pending; _pending = null; }
        old?.Dispose();
    }

    private void Drain()
    {
        while (true)
        {
            T? next;
            lock (_sync)
            {
                next = _pending;
                _pending = null;
                if (next == null) { _running = false; return; }
            }
            try { using (next) consume(next); }
            catch (Exception ex) { report(ex); }
        }
    }
}
