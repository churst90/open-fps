using System.Collections;
using System.Diagnostics.CodeAnalysis;
using System.Numerics;
using OpenFPS.Common.Components;
using OpenFPS.Physics;

namespace OpenFPS.Common;

/// <summary>
/// The entities of a <see cref="WorldSnapshot"/>, read as a dictionary: a base shared by every snapshot built since
/// the definitions last changed, this snapshot's own entries over it (what the server moved, what slides) and,
/// for what the server moved, only where it is and how it moves: the rest of each one is an <see cref="EntityFrame"/>
/// the snapshots share until it changes, so a moving thing's entry costs its motion alone. A city's ten thousand
/// things copied whole into each snapshot put a megabyte on the large-object heap a hundred and fifty times a
/// second, and the client paid for it with a gen2 collection every second (docs/RESOURCES.md; docs/EFFICIENCY.md,
/// stage 14: the whole entry array again, most of it the same transform scale, wheels and switches frame a
/// second). It reads in the base's order, each entry with this snapshot's value, then the entries the base does
/// not hold in the order they were added: with no base, the order of a dictionary written the same way.
/// </summary>
public sealed class EntityTable : IReadOnlyDictionary<int, EntitySnapshot>
{
    private static readonly Dictionary<int, EntitySnapshot> NoBase = new();

    // Never written here: other snapshots read it at the same time.
    private readonly Dictionary<int, EntitySnapshot> _base;
    // This snapshot's whole entries: over the base's, or not in it. Only when something needs one (a slide, a
    // hand-built test world): a moving thing's motion is in _moves instead.
    private Dictionary<int, EntitySnapshot>? _own;
    // The base's entries taken out of this snapshot.
    private HashSet<int>? _gone;
    // How many of _own the base does not hold.
    private int _added;

    // What the server moved, in id order once sealed: where and how fast, and the frame of the rest.
    private Moved[] _moves;
    private int _moveCount;
    private bool _movesSorted = true;

    /// <summary>One thing the server moved: its motion, and the frame of everything else about it.</summary>
    private struct Moved : IComparable<Moved>
    {
        public int Id;
        public Vector3 Position;
        public Quaternion Rotation;
        public Vector3 Velocity;
        public EntityFrame Frame;
        public int CompareTo(Moved other) => Id.CompareTo(other.Id);
    }

    public EntityTable() : this(NoBase) { }

    /// <summary>A table over <paramref name="shared"/>, which must not change while any table reads it.</summary>
    public EntityTable(Dictionary<int, EntitySnapshot> shared, int capacity = 0)
    {
        _base = shared;
        // A little room past the last build's count, so a street whose count moves a little does not grow every
        // snapshot; grown by a quarter when it does, and the next build starts from the new count.
        _moves = capacity > 0 ? new Moved[capacity + Math.Max(8, capacity / 32)] : Array.Empty<Moved>();
    }

    public int Count => _base.Count - (_gone?.Count ?? 0) + _added;

    public bool TryGetValue(int id, [MaybeNullWhen(false)] out EntitySnapshot value)
    {
        if (_own != null && _own.TryGetValue(id, out value)) return true;
        if (_base.TryGetValue(id, out value))
        {
            if (_gone != null && _gone.Contains(id)) { value = default; return false; }
            if (_moveCount > 0 && (_movesSorted ? Find(id) : FindUnsorted(id)) is var at && at >= 0) Compose(ref value, in _moves[at]);
            return true;
        }
        value = default;
        return false;
    }

    public bool ContainsKey(int id) => TryGetValue(id, out _);

    public EntitySnapshot this[int id]
    {
        get => TryGetValue(id, out var value) ? value : throw new KeyNotFoundException($"No entity {id} in the snapshot.");
        set
        {
            var own = _own ??= new Dictionary<int, EntitySnapshot>();
            if (_base.ContainsKey(id)) _gone?.Remove(id);
            else if (!own.ContainsKey(id)) _added++;
            own[id] = value;
        }
    }

    public void Add(int id, EntitySnapshot value)
    {
        if (ContainsKey(id)) throw new ArgumentException($"Entity {id} is already in the snapshot.", nameof(id));
        this[id] = value;
    }

    /// <summary>
    /// This snapshot's version of a thing the server moved: where it is, its rotation and velocity, over the frame
    /// of everything else (<see cref="EntityFrame"/>). <paramref name="id"/> must be one the base holds; the frame
    /// must not change after. The builder calls <see cref="Seal"/> once it has added them all, and the reader
    /// then finds one by its id alone.
    /// </summary>
    public void Move(int id, in Vector3 position, in Quaternion rotation, in Vector3 velocity, EntityFrame frame)
    {
        ArgumentNullException.ThrowIfNull(frame);
        System.Diagnostics.Debug.Assert(_base.ContainsKey(id), "a motion entry stands over the base's entity");
        int at = _movesSorted ? Find(id) : FindUnsorted(id);
        if (at >= 0)
        {
            _moves[at].Position = position;
            _moves[at].Rotation = rotation;
            _moves[at].Velocity = velocity;
            _moves[at].Frame = frame;
            return;
        }
        if (_moveCount == _moves.Length)
        {
            var grown = new Moved[_moves.Length + Math.Max(8, _moves.Length / 4)];
            Array.Copy(_moves, grown, _moveCount);
            _moves = grown;
        }
        ref var made = ref _moves[_moveCount++];
        made.Id = id;
        made.Position = position;
        made.Rotation = rotation;
        made.Velocity = velocity;
        made.Frame = frame;
        _movesSorted = _movesSorted && (_moveCount == 1 || _moves[_moveCount - 2].Id < id);
    }

    /// <summary>Puts the motion entries in id order for their one search; the builder calls it once it has added
    /// them all. Adding more after is allowed but costs a sort again.</summary>
    public void Seal()
    {
        if (_movesSorted) return;
        _moves.AsSpan(0, _moveCount).Sort();
        _movesSorted = true;
    }

    public bool Remove(int id)
    {
        if (!ContainsKey(id)) return false;
        if (_own != null && _own.Remove(id) && !_base.ContainsKey(id)) { _added--; return true; }
        int at = _moveCount > 0 ? (_movesSorted ? Find(id) : FindUnsorted(id)) : -1;
        if (at >= 0)
        {
            // Rare (a map or a tile letting go): keep the array compact.
            _moveCount--;
            Array.Copy(_moves, at + 1, _moves, at, _moveCount - at);
        }
        (_gone ??= new HashSet<int>()).Add(id);
        return true;
    }

    public void Clear()
    {
        _own?.Clear();
        _added = 0;
        _moveCount = 0;
        _movesSorted = true;
        if (_base.Count > 0) _gone = new HashSet<int>(_base.Keys);
    }

    public KeyCollection Keys => new(this);
    public ValueCollection Values => new(this);
    IEnumerable<int> IReadOnlyDictionary<int, EntitySnapshot>.Keys => Keys;
    IEnumerable<EntitySnapshot> IReadOnlyDictionary<int, EntitySnapshot>.Values => Values;

    public Enumerator GetEnumerator() => new(this);
    IEnumerator<KeyValuePair<int, EntitySnapshot>> IEnumerable<KeyValuePair<int, EntitySnapshot>>.GetEnumerator() => GetEnumerator();
    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

    /// <summary>Where the id's motion is in <see cref="_moves"/>, or the bitwise complement of where it would go.</summary>
    private int Find(int id)
    {
        int lo = 0, hi = _moveCount - 1;
        var moves = _moves;
        while (lo <= hi)
        {
            int mid = (lo + hi) >> 1;
            int at = moves[mid].Id;
            if (at == id) return mid;
            if (at < id) lo = mid + 1;
            else hi = mid - 1;
        }
        return ~lo;
    }

    private int FindUnsorted(int id)
    {
        for (int i = 0; i < _moveCount; i++) if (_moves[i].Id == id) return i;
        return -1;
    }

    /// <summary>The base's copy of a thing with this snapshot's motion and frame over it: the fields the server
    /// sends are the frame's, the definition, slide and what else only a whole entry changes are the base's.</summary>
    private static void Compose(ref EntitySnapshot value, in Moved move)
    {
        var frame = move.Frame;
        value.Transform.Position = move.Position;
        value.Transform.Rotation = move.Rotation;
        value.Transform.Scale = frame.Scale;
        value.Transform.IsDirty = frame.Dirty;
        value.Velocity = move.Velocity;
        value.Unplaced = frame.Unplaced;
        value.TyreDemand = frame.TyreDemand;
        value.Signals = frame.Signals;
        value.Lever = frame.Lever;
        value.Grounding = frame.Grounding;
        value.Wheels = frame.Wheels;
        // As the world builds it: a move carries no slide of its own.
        value.Slide = null;
        value.SlideOffset = default;
    }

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
            _own = table._own != null ? table._own.GetEnumerator() : default;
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
                    if (t._own != null && t._own.TryGetValue(id, out var mine)) value = mine;
                    else if (t._moveCount > 0 && (t._movesSorted ? t.Find(id) : t.FindUnsorted(id)) is var at && at >= 0)
                        Compose(ref value, in t._moves[at]);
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

/// <summary>
/// The part of an entity's snapshot that is not where it is and how it moves: the transform's scale, whether the
/// server has placed it, its tyre demand, switches, lever, grounding and wheels. A moving thing's
/// <see cref="EntityTable"/> entry holds a reference to one, and the snapshots share it while the server says the
/// same, so a frame a second's worth of positions does not allocate it again. Immutable once made.
/// </summary>
public sealed class EntityFrame
{
    public EntityFrame(in Transform transform, bool unplaced, float tyreDemand,
                       ushort signals, float lever, Grounding grounding, WheelState[]? wheels)
    {
        Scale = transform.Scale;
        Dirty = transform.IsDirty;
        Unplaced = unplaced;
        TyreDemand = tyreDemand;
        Signals = signals;
        Lever = lever;
        Grounding = grounding;
        Wheels = wheels;
    }

    public Vector3 Scale { get; }
    public bool Dirty { get; }
    public bool Unplaced { get; }
    public float TyreDemand { get; }
    public ushort Signals { get; }
    public float Lever { get; }
    public Grounding Grounding { get; }
    public WheelState[]? Wheels { get; }

    /// <summary>Whether these are this frame's values to the bit, so it can be shared again: -0 and 0 are not the
    /// same value to whatever reads them.</summary>
    public bool Matches(in Transform transform, bool unplaced, float tyreDemand,
                        ushort signals, float lever, Grounding grounding, WheelState[]? wheels)
        => Unplaced == unplaced && Signals == signals && Grounding == grounding
           && SameBits(Scale, transform.Scale) && Dirty == transform.IsDirty
           && SameBits(TyreDemand, tyreDemand) && SameBits(Lever, lever)
           && ReferenceEquals(Wheels, wheels);

    private static bool SameBits(float a, float b) => BitConverter.SingleToInt32Bits(a) == BitConverter.SingleToInt32Bits(b);
    private static bool SameBits(Vector3 a, Vector3 b) => SameBits(a.X, b.X) && SameBits(a.Y, b.Y) && SameBits(a.Z, b.Z);
}
