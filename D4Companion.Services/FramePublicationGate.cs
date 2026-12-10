namespace D4Companion.Services;

/// <summary>Orders frame results against capture loss and overlay enable/disable events.</summary>
internal sealed class FramePublicationGate
{
    private readonly object _sync = new();
    private long _generation;
    private bool _enabled;

    public bool IsEnabled
    {
        get { lock (_sync) return _enabled; }
    }

    public bool TryGetGeneration(out long generation)
    {
        lock (_sync)
        {
            generation = _generation;
            return _enabled;
        }
    }

    public void SetEnabled(bool enabled, Action clear)
    {
        lock (_sync)
        {
            if (_enabled == enabled) return;
            _enabled = enabled;
            _generation++;
            if (!enabled) clear();
        }
    }

    public void Invalidate(Action clear)
    {
        lock (_sync)
        {
            _generation++;
            if (_enabled) clear();
        }
    }

    public bool TryPublish(long generation, Action publish)
    {
        lock (_sync)
        {
            if (!_enabled || generation != _generation) return false;
            publish();
            return true;
        }
    }
}
