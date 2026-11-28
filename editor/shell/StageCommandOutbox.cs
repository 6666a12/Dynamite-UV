namespace DynamiteUniverse.Editor.Shell;

/// <summary>Single non-UI writer. Only adjacent, not-yet-encoded display updates for the very same
/// loaded target are replaceable. All transport, selection, modal and load commands are ordering barriers.</summary>
internal sealed class StageCommandOutbox
{
    private sealed record Entry(StageDocumentTarget? Replaceable, Func<string> Encode, bool Graph);
    private readonly object _gate = new();
    private readonly LinkedList<Entry> _queue = [];
    private readonly Action<string> _write;
    private readonly Action<Exception> _failed;
    private bool _stopped;
    private int _graphs;
    internal StageCommandOutbox(Action<string> write, Action<Exception> failed)
    {
        _write = write; _failed = failed;
        new Thread(Drain) { IsBackground = true, Name = "DynaMaker stage writer" }.Start();
    }
    internal bool Post(Func<string> encode, StageDocumentTarget? replaceable = null, bool graph = false)
    {
        lock (_gate)
        {
            if (_stopped) return false;
            var entry = new Entry(replaceable, encode, graph);
            if (replaceable is not null && _queue.Last is { } tail && tail.Value.Replaceable == replaceable)
            { tail.Value = entry; return true; }
            // A permanently stalled stage must not pin the author's entire edit history. A failed connection
            // is reported and may be restarted; never quietly drop a transport or another chart's load.
            if (_queue.Count >= 256 || graph && _graphs >= 8) throw new IOException("Stage did not consume its input; reconnect the preview.");
            _queue.AddLast(entry); if (graph) ++_graphs;
            Monitor.Pulse(_gate); return true;
        }
    }
    internal void Stop(bool sendQuit)
    {
        lock (_gate)
        {
            if (_stopped) return;
            _stopped = true; _queue.Clear(); _graphs = 0;
            if (sendQuit) _queue.AddLast(new Entry(null, () => "{\"command\":\"quit\"}", false));
            Monitor.Pulse(_gate);
        }
    }
    private void Drain()
    {
        try
        {
            while (true)
            {
                Entry entry;
                lock (_gate)
                {
                    while (!_stopped && _queue.First is null) Monitor.Wait(_gate);
                    if (_queue.First is not { } next) return;
                    entry = next.Value; _queue.RemoveFirst(); if (entry.Graph) --_graphs;
                }
                _write(entry.Encode()); // Never hold either the dispatcher lock or the queue monitor across I/O.
            }
        }
        catch (Exception ex) when (ex is not OutOfMemoryException) { Stop(false); _failed(ex); }
    }
}
