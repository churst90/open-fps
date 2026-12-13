using System.Collections;

namespace OpenFPS.Common;

/// <summary>
/// The moving things of a <see cref="WorldSnapshot"/>. A snapshot built from the client's definitions holds only
/// their ids, shared with every other snapshot, and reads each thing from its own entity table: a copy of every
/// moving thing in every snapshot was 11 MB a second of garbage at a city login (docs/EFFICIENCY.md, stage 3). One
/// written to, as a test's world is built, takes its own list and reads that.
/// </summary>
public sealed class MovingEntities : IReadOnlyList<EntitySnapshot>
{
    private List<EntitySnapshot>? _own;
    private EntityTable? _table;
    private List<int>? _ids;

    /// <summary>The things <paramref name="ids"/> names, as <paramref name="table"/> holds them: neither may change
    /// while this is read.</summary>
    public void Over(EntityTable table, List<int> ids)
    {
        _table = table;
        _ids = ids;
        _own = null;
    }

    /// <summary>Keeps what the table holds now as this list's own, so a change to the table no longer shows in it.</summary>
    public void Freeze()
    {
        if (_own != null) return;
        var copy = new List<EntitySnapshot>(Count);
        for (int i = 0; i < Count; i++) copy.Add(this[i]);
        _own = copy;
        _table = null;
        _ids = null;
    }

    public int Count => _own?.Count ?? _ids?.Count ?? 0;

    public EntitySnapshot this[int index]
    {
        get
        {
            if (_own != null) return _own[index];
            if (_ids == null || (uint)index >= (uint)_ids.Count) throw new ArgumentOutOfRangeException(nameof(index));
            return _table![_ids[index]];
        }
        set
        {
            Freeze();
            _own![index] = value;
        }
    }

    public void Add(EntitySnapshot item)
    {
        Freeze();
        _own!.Add(item);
    }

    public void AddRange(IEnumerable<EntitySnapshot> items)
    {
        Freeze();
        _own!.AddRange(items);
    }

    public void Clear()
    {
        _own = new List<EntitySnapshot>();
        _table = null;
        _ids = null;
    }

    public int FindIndex(Predicate<EntitySnapshot> match)
    {
        for (int i = 0; i < Count; i++)
            if (match(this[i])) return i;
        return -1;
    }

    public Enumerator GetEnumerator() => new(this);
    IEnumerator<EntitySnapshot> IEnumerable<EntitySnapshot>.GetEnumerator() => GetEnumerator();
    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

    public struct Enumerator : IEnumerator<EntitySnapshot>
    {
        private readonly MovingEntities _list;
        private int _next;

        internal Enumerator(MovingEntities list)
        {
            _list = list;
            _next = 0;
            Current = default;
        }

        public EntitySnapshot Current { get; private set; }
        object IEnumerator.Current => Current;

        public bool MoveNext()
        {
            if (_next >= _list.Count) return false;
            Current = _list[_next++];
            return true;
        }

        public void Reset() => _next = 0;
        public void Dispose() { }
    }
}
