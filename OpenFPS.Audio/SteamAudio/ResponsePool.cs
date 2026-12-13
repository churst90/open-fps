using System.Threading;

namespace OpenFPS.Audio.SteamAudio;

/// <summary>
/// The traced reverb's responses, kept and given out again: a trace builds a whole set after another,
/// and the last one's arrays are written only once no mixer block or tail-worker job can still read
/// them. A convolver adds a hold when it takes a response and drops it when it has moved on
/// (<see cref="LateTailConvolver"/>, <see cref="SharedInputConvolver"/>, <see cref="DiffuseLateConvolver"/>);
/// a retired response is pooled when its holds are back to none and a mixer block has finished since it
/// was replaced, so a block that read it just before the swap has had its say.
///
/// The tracer thread alone owns the free lists and the retired lists; the mixer and the tail workers
/// only write the holds (Interlocked), and the tracer reads them. Nothing here runs on the mixer.
/// </summary>
internal sealed class ResponsePool
{
    /// <summary>Free responses kept; a trace builds about twenty per-direction parts and two others.</summary>
    private const int FreeLate = 64, FreeSdm = 8, FreeDiffuse = 8;

    private readonly Stack<LateTailIr> _late = new();
    private readonly Stack<SdmTailIr> _sdm = new();
    private readonly Stack<DiffuseLateIr> _diffuse = new();
    private readonly List<(LateTailIr Ir, int After)> _lateOut = new();
    private readonly List<(SdmTailIr Ir, int After)> _sdmOut = new();
    private readonly List<(DiffuseLateIr Ir, int After)> _diffuseOut = new();

    /// <summary>A response to build into, from the pool or new. Its arrays are the caller's until published.
    /// Tracer thread.</summary>
    public LateTailIr TakeLate(int block)
    {
        while (_late.Count > 0)
        {
            var ir = _late.Pop();
            if (ir.Block == block) { ir.Pooled = true; return ir; }
        }
        var made = LateTailIr.New(block); made.Pooled = true; return made;
    }

    /// <summary>As above for the directional tail's responses; a set of another size is not reused.</summary>
    public SdmTailIr TakeSdm(int block, int directions, int maxPartitions)
    {
        while (_sdm.Count > 0)
        {
            var ir = _sdm.Pop();
            if (ir.Block == block && ir.PerDirection.Length == directions && ir.MaxPartitions >= maxPartitions) { ir.Pooled = true; return ir; }
        }
        var made = SdmTailIr.New(directions, block, maxPartitions); made.Pooled = true; return made;
    }

    /// <summary>As above for the late field; its noise is the fixed one it was made against.</summary>
    public DiffuseLateIr TakeDiffuse(DiffuseLateNoise noise)
    {
        while (_diffuse.Count > 0)
        {
            var ir = _diffuse.Pop();
            if (ReferenceEquals(ir.Noise, noise)) { ir.Pooled = true; return ir; }
        }
        var made = DiffuseLateIr.New(noise); made.Pooled = true; return made;
    }

    internal int FreeLateCount => _late.Count;
    internal int FreeSdmCount => _sdm.Count;
    internal int FreeDiffuseCount => _diffuse.Count;

    /// <summary>A per-direction part of a free set, back to the late list (its set is not held, so no
    /// convolver reads it). Tracer thread.</summary>
    public void GivePart(LateTailIr part) { if (_late.Count < FreeLate) _late.Push(part); }

    /// <summary>A response no field points at any more, to be pooled once no reader can still hold it.
    /// <paramref name="after"/> is the mixer blocks counter when its replacement was published. Tracer thread.</summary>
    public void Retire(LateTailIr ir, int after) { if (ir.Pooled) _lateOut.Add((ir, after)); }
    public void Retire(SdmTailIr ir, int after) { if (ir.Pooled) _sdmOut.Add((ir, after)); }
    public void Retire(DiffuseLateIr ir, int after) { if (ir.Pooled) _diffuseOut.Add((ir, after)); }

    /// <summary>Moves retired responses whose readers have all let go into the free lists. Tracer thread.</summary>
    public void Reclaim()
    {
        int finished = TracedReverbDsp.Finished;
        for (int i = _lateOut.Count - 1; i >= 0; i--)
            if (TracedReverbDsp.BlocksPassed(_lateOut[i].After, finished) && Volatile.Read(ref _lateOut[i].Ir.Holds) == 0)
            {
                var ir = _lateOut[i].Ir;
                _lateOut.RemoveAt(i);
                if (_late.Count < FreeLate) _late.Push(ir);
            }
        for (int i = _sdmOut.Count - 1; i >= 0; i--)
            if (TracedReverbDsp.BlocksPassed(_sdmOut[i].After, finished) && Volatile.Read(ref _sdmOut[i].Ir.Holds) == 0)
            {
                var ir = _sdmOut[i].Ir;
                _sdmOut.RemoveAt(i);
                GiveSdm(ir);
            }
        for (int i = _diffuseOut.Count - 1; i >= 0; i--)
            if (TracedReverbDsp.BlocksPassed(_diffuseOut[i].After, finished) && Volatile.Read(ref _diffuseOut[i].Ir.Holds) == 0)
            {
                var ir = _diffuseOut[i].Ir;
                _diffuseOut.RemoveAt(i);
                if (_diffuse.Count < FreeDiffuse) _diffuse.Push(ir);
            }
    }

    /// <summary>The parts of a free directional set go back to the late list; no field or convolver holds
    /// them once the set itself is free. Tracer thread.</summary>
    private void GiveSdm(SdmTailIr ir)
    {
        for (int d = 0; d < ir.PerDirection.Length; d++)
        {
            var part = ir.PerDirection[d];
            if (part != null && _late.Count < FreeLate) _late.Push(part);
            ir.PerDirection[d] = null;
        }
        if (_sdm.Count < FreeSdm) _sdm.Push(ir);
    }
}
