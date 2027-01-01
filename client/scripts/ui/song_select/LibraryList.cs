using DynamiteUniverse.Game;
using DynamiteUniverse.Shared.Score;
using Godot;
namespace DynamiteUniverse.Ui;

internal readonly record struct SongFilter(int Min, int Max, bool Unplayed)
{
    public static SongFilter Any => new(1, 99, false);
    public bool Applied => this != Any;
    public bool Allows(ChartDiff d) => d.Level.HasValue ? d.Level.Value >= Min && d.Level.Value <= Max : Min == 1 && Max == 99;
    public string Label => Applied ? (Min == 1 && Max == 99 ? "未游玩" : $"{Min}–{Max}" + (Unplayed ? " · 未玩" : "")) : "筛选";
}
internal sealed class LibraryVisit
{
    public string LibraryId = "", ChartId = "", Query = "";
    public SongFilter Filter = SongFilter.Any;
    public bool Drawer, MutedByUser;
    public float Top, Difficulty;
    public int Row;
    public bool RevealSelection;

    // A deliberate jump takes priority over stale filters. Normal back navigation never calls this.
    public void Focus(ChartPack pack, ChartDiff chart)
    {
        LibraryId = pack.LibraryId;
        ChartId = chart.ChartId;
        Query = "";
        Filter = SongFilter.Any;
        Drawer = false;
        Top = Difficulty = Row = 0;
        RevealSelection = true;
    }
}
internal sealed record TrackRow(ChartPack Pack, ChartDiff[] Entries);
internal sealed class LibraryList : IDisposable
{
    private readonly IReadOnlyList<ChartPack> _packs;
    private readonly ScoreStore _scores;
    private readonly Action<Task> _watch;
    private readonly TempoList _tempo;
    private readonly LibraryVisit _visit;
    private readonly MenuPreferences _pref;
    private readonly SongDetailRequest<Info> _analysis = new();
    private readonly Dictionary<ChartDiff, Info> _records = new();
    private readonly Queue<(ChartPack, ChartDiff)> _pending = new();
    private bool _scanning;
    private sealed record Info(ChartDiff Chart, ScoreIdentity? Identity, string Tempo, bool Broken);
    public List<TrackRow> Rows { get; } = new();
    public int Selected { get; private set; } = -1;
    public int Difficulty { get; private set; }
    public TrackRow? Current => Selected >= 0 && Selected < Rows.Count ? Rows[Selected] : null;
    public ChartDiff? Chart => Current?.Entries[Difficulty];
    public bool Busy => _scanning || _pending.Count > 0;
    public LibraryList(LibraryVisit visit, MenuPreferences pref, IReadOnlyList<ChartPack> packs,
        ScoreStore scores, Action<Task> watch)
    {
        _visit = visit;
        _pref = pref;
        _packs = packs;
        _scores = scores;
        _watch = watch;
        _tempo = new(watch);
    }

    private static Info Metadata(ChartDiff d, LoadedChart loaded)
    {
        var tempo = TempoList.Format(loaded.RuntimeChart.Sections.Select(s => s.Bpm));
        return new(d, loaded.TryGetScoreIdentity(out var id) ? id : null, tempo, false);
    }
    public void Note(ChartDiff d, LoadedChart data) => _records[d] = Metadata(d, data);
    public string Tempo(int i)
    {
        var row = Rows[i];
        var diff = row.Entries[i == Selected ? Difficulty : Preferred(row)];
        return _records.TryGetValue(diff, out var m) ? m.Tempo : _tempo.For(diff);
    }
    public ScoreRecord? Best(ChartPack p, ChartDiff d)
    {
        if (!_records.TryGetValue(d, out var m) || m.Broken) return null;
        return m.Identity is { } id ? _scores.Get(id) : _scores.Get(p.Id, d.LegacyScoreKey(p.PackageFormat));
    }
    // Metadata is resolved through the real parser. Only the owner reads the score store.
    // Unknown identities cannot be counted as unplayed.
    public void Rebuild(bool refill = true)
    {
        if (refill)
        {
            _analysis.Invalidate(); _pending.Clear(); _scanning = false;
        }
        Rows.Clear(); Selected = -1; Difficulty = 0;
        var query = _visit.Query.Trim();
        var f = _visit.Filter;
        foreach (var pack in _packs)
        {
            bool title = query == "" || pack.Title.Contains(query, StringComparison.OrdinalIgnoreCase) ||
                       pack.Artist.Contains(query, StringComparison.OrdinalIgnoreCase);
            var entries = new List<ChartDiff>();
            foreach (var d in pack.Charts)
            {
                if (!f.Allows(d) || (!title && !d.CharterDisplay.Contains(query, StringComparison.OrdinalIgnoreCase))) continue;
                if (f.Unplayed)
                {
                    if (!_records.TryGetValue(d, out var info))
                    {
                        if (refill) _pending.Enqueue((pack, d));
                        continue;
                    }
                    if (info.Broken || Best(pack, d) != null) continue;
                }
                entries.Add(d);
            }
            if (entries.Count == 0) continue;
            if (pack.LibraryId == _visit.LibraryId) Selected = Rows.Count;
            Rows.Add(new(pack, entries.ToArray()));
        }
        // Do not replace the bookmark with a partial match while identities are pending.
        if (f.Unplayed && Busy)
        {
            Rows.Clear();
            Selected = -1;
            return;
        }
        if (Rows.Count > 0)
        {
            int i = Selected >= 0 ? Selected : f.Unplayed ? Math.Clamp(_visit.Row, 0, Rows.Count - 1) : 0;
            var row = Rows[i];
            int d = row.Pack.LibraryId == _visit.LibraryId ? Array.FindIndex(row.Entries, c => c.ChartId == _visit.ChartId) : -1;
            Select(i, d);
        }
    }
    public void QueueVisible(int first, int last)
    {
        _tempo.Poll();
        if (_visit.Filter.Unplayed || Busy || _tempo.Busy) return;
        for (int i = Math.Max(0, first); i < Math.Min(last, Rows.Count); i++)
        {
            var row = Rows[i]; var d = row.Entries[i == Selected ? Difficulty : Preferred(row)];
            if (i != Selected && !_records.ContainsKey(d) && _tempo.Queue(row.Pack, d)) break;
        }
    }
    private ChartDiff? _loading;
    public bool Poll()
    {
        bool changed = false;
        if (_scanning && _analysis.TryTakeCompleted(out var result))
        {
            _scanning = false;
            if (result.Value is { } info) _records[info.Chart] = info;
            else if (_loading != null) _records.TryAdd(_loading, new(_loading, null, "", true));
            changed = _visit.Filter.Unplayed && _pending.Count == 0;
        }
        if (!_scanning && _pending.TryDequeue(out var item))
        {
            var (p, d) = item;
            _loading = d; _scanning = true;
            _watch(_analysis.Start(new(_analysis.Begin(), p.LibraryId, d.ChartId), () => Metadata(d, p.LoadChart(d))));
        }
        return changed;
    }
    private int Preferred(TrackRow row)
    {
        if (_pref.Played.TryGetValue(row.Pack.LibraryId, out var id))
        {
            int j = Array.FindIndex(row.Entries, d => d.ChartId == id);
            if (j >= 0) return j;
        }
        int found = Array.FindIndex(row.Entries, d => d.Display == _pref.LastDifficulty);
        if (found >= 0) return found;
        int goal = Array.IndexOf(ChartPack.DiffOrder, _pref.LastDifficulty.ToLowerInvariant());
        if (goal < 0) return 0;
        int distance = int.MaxValue, best = 0;
        for (int i = 0; i < row.Entries.Length; i++)
        {
            int value = Math.Abs(Array.IndexOf(ChartPack.DiffOrder, row.Entries[i].Difficulty) - goal);
            if (value < distance) { distance = value; best = i; }
        }
        return best;
    }
    public void Select(int i, int d = -1)
    {
        var row = Rows[i];
        Selected = i; Difficulty = d < 0 ? Preferred(row) : d;
        _visit.Row = i;
        _visit.LibraryId = row.Pack.LibraryId; _visit.ChartId = row.Entries[Difficulty].ChartId;
    }
    public void Dispose() { _tempo.Dispose(); _analysis.Dispose(); }
}
