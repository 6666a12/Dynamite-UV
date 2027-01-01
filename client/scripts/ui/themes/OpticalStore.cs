namespace DynamiteUniverse.Ui;

// Requests are polled on the main thread. A completed read cannot select a theme by itself.
// Keep only one previous mesh to make switching between two candidates inexpensive.
internal sealed class OpticalStore
{
    private readonly Dictionary<string, Task<OpticalMesh>> _jobs = new();
    private readonly Queue<string> _order = new();
    public Task<OpticalMesh> Request(Finish theme)
    {
        if (_jobs.TryGetValue(theme.Id, out var existing)) return existing;
        while (_order.Count >= 2) _jobs.Remove(_order.Dequeue());
        var job = Task.Run(() => OpticalMesh.Load(theme));
        _jobs.Add(theme.Id, job);
        _order.Enqueue(theme.Id);
        MenuRuntime.Current.Watch(job);
        return job;
    }
    public void Clear() { _jobs.Clear(); _order.Clear(); }
}
