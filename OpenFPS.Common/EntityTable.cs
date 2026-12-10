using System.Collections;
using System.Diagnostics.CodeAnalysis;

namespace OpenFPS.Common;

/// <summary>
/// The entities of a <see cref="WorldSnapshot"/>, read as a dictionary: a base shared by every snapshot built since
/// the definitions last changed, and this snapshot's own entries over it (what the server moved, what slides). A
/// city's ten thousand things copied whole into each snapshot put a megabyte on the large-object heap a hundred and
/// fifty times a second, and the client paid for it with a gen2 collection every second (docs/RESOURCES.md).
/// It reads in the base's order, each entry with this snapshot's value, then the entries the base does not hold in
/// the order they were added: with no base, the order of a dictionary written the same way.
/// </summary>
public sealed class EntityTable : IReadOnlyDictionary<int, EntitySnapshot>
{
    private static readonly Dictionary<int, EntitySnapshot> NoBase = new();

    // Never written here: other snapshots read it at the same time.
    private readonly Dictionary<int, EntitySnapshot> _base;
    // This snapshot's entries: over the base's, or not in it.
    private readonly Dictionary<int, EntitySnapshot> _own;
    // The base's entries taken out of this snapshot.
    private HashSet<int>? _gone;
    // How many of _own the base does not hold.
    private int _added;

    public EntityTable() : this(NoBase) { }

    /// <summary>A table over <paramref name="shared"/>, which must not change while any table reads it.</summary>
    public EntityTable(Dictionary<int, EntitySnapshot> shared, int capacity = 0)
    {
        _base = shared;
        _own = new Dictionary<int, EntitySnapshot>(capacity);
    }

    public int Count => _base.Count - (_gone?.Count ?? 0) + _added;

    public bool TryGetValue(int id, [MaybeNullWhen(false)] out EntitySnapshot value)
    {
        if (_own.Count > 0 && _own.TryGetValue(id, out value)) return true;
        if (_base.TryGetValue(id, out value) && (_gone == null || !_gone.Contains(id))) return true;
        value = default;
        return false;
    }

    public bool ContainsKey(int id) => TryGetValue(id, out _);

    public EntitySnapshot this[int id]
    {
        get => TryGetValue(id, out var value) ? value : throw new KeyNotFoundException($"No entity {id} in the snapshot.");
        set
        {
            if (_base.ContainsKey(id)) _gone?.Remove(id);
            else if (!_own.ContainsKey(id)) _added++;
            _own[id] = value;
        }
    }

    public void Add(int id, EntitySnapshot value)
    {
        if (ContainsKey(id)) throw new ArgumentException($"Entity {id} is already in the snapshot.", nameof(id));
        this[id] = value;
    }

    public bool Remove(int id)
    {
        if (!ContainsKey(id)) return false;
        if (_own.Remove(id) && !_base.ContainsKey(id)) { _added--; return true; }
        (_gone ??= new HashSet<int>()).Add(id);
        return true;
    }

    public void Clear()
    {
        _own.Clear();
        _added = 0;
        if (_base.Count > 0) _gone = new HashSet<int>(_base.Keys);
    }

    public KeyCollection Keys => new(this);
    public ValueCollection Values => new(this);
    IEnumerable<int> IReadOnlyDictionary<int, EntitySnapshot>.Keys => Keys;
    IEnumerable<EntitySnapshot> IReadOnlyDictionary<int, EntitySnapshot>.Values => Values;

    public Enumerator GetEnumerator() => new(this);
    IEnumerator<KeyValuePair<int, EntitySnapshot>> IEnumerable<KeyValuePair<int, EntitySnapshot>>.GetEnumerator() => GetEnumerator();
    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

    /// <summary>The base's entries with this table's values, then the table's own that the base does not hold.</summary>
    public struct Enumerator : IEnumerator<KeyValuePair<int, EntitySnapshot>>
    {
        private readonly EntityTable _table;
        private Dictionary<int, EntitySnapshot>.Enumerator _base, _own;
        private bool _pastBase;

        internal Enumerator(EntityTable table)
        {
            _table = table;
            _base = table._base.GetEnumerator();
            _own = table._own.GetEnumerator();
            _pastBase = false;
            Current = default;
        }

        public KeyValuePair<int, EntitySnapshot> Current { get; private set; }
        object IEnumerator.Current => Current;

        public bool MoveNext()
        {
            var t = _table;
            if (!_pastBase)
            {
                while (_base.MoveNext())
                {
                    var (id, value) = _base.Current;
                    if (t._gone != null && t._gone.Contains(id)) continue;
                    if (t._own.Count > 0 && t._own.TryGetValue(id, out var mine)) value = mine;
                    Current = new KeyValuePair<int, EntitySnapshot>(id, value);
                    return true;
                }
                _pastBase = true;
            }
            if (t._added == 0) return false;
            while (_own.MoveNext())
            {
                if (t._base.ContainsKey(_own.Current.Key)) continue;
                Current = _own.Current;
                return true;
            }
            return false;
        }

        public void Reset() => this = new Enumerator(_table);
        public void Dispose() { }
    }

    public readonly struct KeyCollection : IReadOnlyCollection<int>
    {
        private readonly EntityTable _table;
        internal KeyCollection(EntityTable table) => _table = table;
        public int Count => _table.Count;
        public KeyEnumerator GetEnumerator() => new(_table.GetEnumerator());
        IEnumerator<int> IEnumerable<int>.GetEnumerator() => GetEnumerator();
        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
    }

    public readonly struct ValueCollection : IReadOnlyCollection<EntitySnapshot>
    {
        private readonly EntityTable _table;
        internal ValueCollection(EntityTable table) => _table = table;
        public int Count => _table.Count;
        public ValueEnumerator GetEnumerator() => new(_table.GetEnumerator());
        IEnumerator<EntitySnapshot> IEnumerable<EntitySnapshot>.GetEnumerator() => GetEnumerator();
        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
    }

    public struct KeyEnumerator : IEnumerator<int>
    {
        private Enumerator _all;
        internal KeyEnumerator(Enumerator all) => _all = all;
        public int Current => _all.Current.Key;
        object IEnumerator.Current => Current;
        public bool MoveNext() => _all.MoveNext();
        public void Reset() => _all.Reset();
        public void Dispose() { }
    }

    public struct ValueEnumerator : IEnumerator<EntitySnapshot>
    {
        private Enumerator _all;
        internal ValueEnumerator(Enumerator all) => _all = all;
        public EntitySnapshot Current => _all.Current.Value;
        object IEnumerator.Current => Current;
        public bool MoveNext() => _all.MoveNext();
        public void Reset() => _all.Reset();
        public void Dispose() { }
    }
}
