using OpenFPS.Audio.Acoustics;
using OpenFPS.Audio.Data;
using OpenFPS.Acoustics;
using OpenFPS.Sound;
using System.Numerics;
using OpenFPS.Sound.Core;
using Serilog;

namespace OpenFPS.Audio.Core;

public partial class AudioWorld
{
    /// <summary>The stored takes of the shopping cart, crossed into loops (CartVoices).</summary>
    private readonly CartVoices _carts;

    /// <summary>Below this a cart is standing, m/s: a person's hand shifting it is not rolling.</summary>
    internal const float CartStandingSpeed = 0.15f;

    /// <summary>Over this a cart is at its walk's loop only, and under it the loop is brought up from silence, m/s.
    /// Between the two paces the loops cross by speed at equal power.</summary>
    private static float CartWalkSpeed => CartTakes.SpeedOf("walk");
    private static float CartRunSpeed => CartTakes.SpeedOf("run");

    private sealed class CartState
    {
        public int Frame;
        public float DistanceSquared;
        public string Floor = "carpark";
        public Vector3 FloorAt = new(float.NaN);
        public double FloorAtTime = double.NegativeInfinity;
        /// <summary>Each pace's voice is sounding: told to fade when its weight is gone.</summary>
        public readonly bool[] Sounding = new bool[2];
        public readonly float[] Weight = new float[2];
    }
    private readonly Dictionary<int, CartState> _cartStates = new();

    /// <summary>The carts' voices: a pushed cart rolling, played from the stored takes of its floor, load and pace.
    /// Two loops (walk, run) crossed by speed at equal power; a standing cart's voices fade out over the budget's
    /// fade, so a stop has no invented tail.</summary>
    private void ProcessCart(IAcousticWorld world, AudioSource src, string build, Vector3 eyePos)
    {
        if (!_cartStates.TryGetValue(src.Id, out var state)) _cartStates[src.Id] = state = new CartState();
        var velocity = src.State.Velocity;
        float speed = MathF.Sqrt(velocity.X * velocity.X + velocity.Z * velocity.Z);
        float dsq = Vector3.DistanceSquared(src.State.Position, eyePos);
        bool near = IsAmongNearestCarts(src.Id, state, dsq);
        state.Frame = _frameCount; state.DistanceSquared = dsq;

        // Standing, or too far down the list: both voices fade (a person's hand on a still cart is no rolling).
        float walk = 0f, run = 0f;
        if (near && speed > CartStandingSpeed)
        {
            if (speed >= CartRunSpeed) run = 1f;
            else if (speed <= CartWalkSpeed) walk = MathF.Min(1f, (speed - CartStandingSpeed) / (CartWalkSpeed - CartStandingSpeed));
            else
            {
                float t = (speed - CartWalkSpeed) / (CartRunSpeed - CartWalkSpeed);
                walk = MathF.Cos(t * MathF.PI * 0.5f);
                run = MathF.Sin(t * MathF.PI * 0.5f);
            }
        }
        state.Weight[0] = walk; state.Weight[1] = run;

        string floor = FloorUnder(world, src, eyePos, state);
        // The load chooses the take family: a cart with a real load is heard as the loaded cart.
        string load = CartLoad.NameFor(build, src.Spec.LoadKg);
        // A near cart that stands has its loops made ahead, so the first push is heard from its first frame.
        if (near && state.Weight[0] <= 0f && state.Weight[1] <= 0f)
            foreach (string pace in CartTakes.Paces) _carts.TryGet(build, floor, load, pace, out _);
        for (int pace = 0; pace < 2; pace++)
        {
            int voice = _voices.IdFor(VoiceKind.Cart, src.Id, pace);
            if (state.Weight[pace] <= 0f)
            {
                if (state.Sounding[pace]) { _voices.Retire(voice, VoiceFade.Voice); state.Sounding[pace] = false; }
                continue;
            }
            if (!_carts.TryGet(build, floor, load, CartTakes.Paces[pace], out var loop)) continue;
            if (!SubmitCart(world, src, loop, voice, state.Weight[pace], eyePos, state.Sounding[pace])) continue;
            state.Sounding[pace] = true;
        }
    }

    /// <summary>Fades the voices of carts this frame did not place (out of hearing, silenced): a loop plays on its own
    /// once started, so a cart nothing asks about any more would roll for the session.</summary>
    private void RetireUnseenCarts()
    {
        List<int>? gone = null;
        foreach (var (id, state) in _cartStates)
        {
            if (state.Frame == _frameCount) continue;
            for (int pace = 0; pace < 2; pace++)
                if (state.Sounding[pace]) _voices.Retire(_voices.IdFor(VoiceKind.Cart, id, pace), VoiceFade.Voice);
            (gone ??= new()).Add(id);
        }
        if (gone != null) foreach (int id in gone) _cartStates.Remove(id);
    }

    /// <summary>Stops a removed cart's voices at once (ForgetEntity).</summary>
    private void ForgetCart(int entityId)
    {
        if (!_cartStates.Remove(entityId)) return;
        for (int pace = 0; pace < 2; pace++)
            if (_voices.TryIdOf(VoiceKind.Cart, entityId, pace, out int voice)) _voices.Stop(voice);
    }

    /// <summary>Whether a cart is one of the nearest <see cref="CartVoices.MostCarts"/>, by what the carts' last frame saw
    /// (order of processing cannot matter: a cart is judged against distances already kept).</summary>
    private bool IsAmongNearestCarts(int id, CartState me, float dsq)
    {
        int nearer = 0;
        foreach (var (otherId, other) in _cartStates)
        {
            if (otherId == id || _frameCount - other.Frame > 2) continue;
            if (other.DistanceSquared < dsq || (other.DistanceSquared == dsq && otherId < id)) nearer++;
        }
        return nearer < CartVoices.MostCarts;
    }

    /// <summary>The solver's floor build under a cart, from the material a ray finds (a rule, never per map), looked for
    /// again once it has rolled a metre or a second has gone by.</summary>
    private string FloorUnder(IAcousticWorld world, AudioSource src, Vector3 eyePos, CartState state)
    {
        double now = _audio.Clock.Now;
        var at = src.State.Position;
        if (float.IsNaN(state.FloorAt.X) || Vector3.DistanceSquared(state.FloorAt, at) > 1f || now - state.FloorAtTime > 1.0)
        {
            state.FloorAt = at; state.FloorAtTime = now;
            string? material = LookForGround(world, at, eyePos, _groundRay, _groundDist, _groundAbs, _groundMat, out _, out var m, out _) ? m : null;
            state.Floor = CartTakes.FloorFor(material);
        }
        return state.Floor;
    }

    /// <summary>Places one pace's loop on the cart: its level from the loop's loudest second, held to the voice's weight.</summary>
    private bool SubmitCart(IAcousticWorld world, AudioSource src, CartLoop loop, int voice, float weight, Vector3 eyePos, bool sounding)
    {
        var (gain, reference) = _audio.Hearing.Place(loop.DeclaredDb, CartExtent);
        var at = src.Emission;
        var emitter = new SpatialEmitter
        {
            EntityId = voice,
            Seed = VoiceRegistry.SeedOf(VoiceKind.Cart, src.Id),
            SoundId = loop.SoundId,
            Mode = PlaybackMode.LoopOne,
            Position = at,
            ApparentPosition = at,
            Velocity = src.State.Velocity,
            PositionSampledAt = _sources.SampledAt,
            Direction = Vector3.UnitZ,
            Volume = gain * weight,
            EarLevelDb = loop.DeclaredDb,
            Range = Math.Max(1f, _audio.Hearing.AudibleRange(loop.DeclaredDb)),
            Pitch = 1f,
            Type = EmitterType.EntityAttached,
            IsReflection = false,
            ConeInside = 360f, ConeOutside = 360f, ConeOutsideVolume = 1f,
            MinDistance = reference,
            ExtentMetres = CartExtent,
            // Each cart is at its own place in the loop, a hash of the cart: a row of them is not one cart in step.
            ProgramStart = SharedPrograms.Phase(loop.SoundId + "|" + src.Id, loop.Seconds),
            EngineRunning = true,
        };
        if (!HandPath(ref emitter, VoiceKind.Cart, world, src, at, loop.DeclaredDb, eyePos)) return false;
        _placed[src.Id] = (emitter.Volume, emitter.MinDistance, emitter.Range);
        if (sounding) _voices.Refresh(emitter); else _voices.Submit(emitter);
        return true;
    }

    /// <summary>A cart's acoustic size, m: its basket and wheels radiate over about a metre.</summary>
    private const float CartExtent = 1f;
}
