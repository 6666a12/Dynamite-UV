namespace DynamiteUniverse.Editor.Shell;

internal enum StageSeekResult { Unavailable, Queued, Duplicate }

/// <summary>Single non-UI writer. Only adjacent, not-yet-dequeued display updates for the same
/// loaded target or seek continuations of the same drag may replace one another.</summary>
internal sealed class StageCommandOutbox
{
    private sealed record Entry(StageDocumentTarget? Replaceable, Func<string> Encode, bool Graph, long? Drag = null);
    private readonly object _gate = new();
    private readonly LinkedList<Entry> _queue = [];
    private readonly Action<string> _write;
    private readonly Action<Exception> _failed;
    private (long Gesture, TimelineSeekTarget Target)? _lastTimelineSeek;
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
            _lastTimelineSeek = null; // Every non-drag command is a barrier, even after dequeue.
            var entry = new Entry(replaceable, encode, graph);
            if (replaceable is not null && _queue.Last is { } tail && tail.Value.Replaceable == replaceable)
            { tail.Value = entry; return true; }
            Append(entry);
            return true;
        }
    }

    // A delta consumes its immediate predecessor. Neither entry may be coalesced across it.
    internal bool PostDocument(Func<string> encode, StageDocumentTarget target, bool incremental, bool delta) =>
        Post(encode, incremental && !delta ? target : null, graph: !delta);

    internal StageSeekResult PostTimelineSeek(TimelineSeekSample sample, TimelineSeekTarget target, Func<string> encode)
    {
        lock (_gate)
        {
            if (_stopped) return StageSeekResult.Unavailable;
            var intent = (sample.Gesture, target);
            if (!sample.Initial && _lastTimelineSeek == intent) return StageSeekResult.Duplicate;

            // Pointer-down is an ordinary seek even if no motion follows. Never replace it,
            // nor cross a command barrier, another drag, or a write already in progress.
            var entry = new Entry(null, encode, false, sample.Initial ? null : sample.Gesture);
            if (entry.Drag is { } drag && _queue.Last is { } tail && tail.Value.Drag == drag)
                tail.Value = entry;
            else
                Append(entry);
            _lastTimelineSeek = intent;
            return StageSeekResult.Queued;
        }
    }

    private void Append(Entry entry)
    {
        // A permanently stalled stage must not pin the author's entire edit history. A failed connection
        // is reported and may be restarted; never quietly drop a transport or another chart's load.
        if (_queue.Count >= 256 || entry.Graph && _graphs >= 8) throw new IOException("Stage did not consume its input; reconnect the preview.");
        _queue.AddLast(entry); if (entry.Graph) ++_graphs;
        Monitor.Pulse(_gate);
    }

    internal void Stop(bool sendQuit)
    {
        lock (_gate)
        {
            if (_stopped) return;
            _stopped = true; _queue.Clear(); _graphs = 0; _lastTimelineSeek = null;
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
