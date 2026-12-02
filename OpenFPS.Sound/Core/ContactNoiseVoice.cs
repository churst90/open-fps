namespace OpenFPS.Sound.Core;

/// <summary>
/// Plays a lasting contact (<see cref="ContactNoise"/>): noise through each of the item's modes, at the mode's own
/// width while it is driven, and through an octave filter for each band of the floor and the whole item. The force is
/// what is set each tick, so a mode keeps ringing for its own time after the rubbing stops, as a struck drum does.
/// Output is pressure at a metre, Pa, added into the caller's buffer.
/// </summary>
public sealed class ContactNoiseVoice
{
    private readonly int _rate;
    private readonly float[] _modeHz, _ownLoss, _tunedLoss;
    private readonly Resonator[] _modes;
    private readonly Resonator[] _bands;
    private readonly float[] _modeGain, _modeTarget, _bandGain, _bandTarget;
    private readonly Random _rng;

    public ContactNoiseVoice(ContactNoise.Pair pair, int seed, int sampleRate = TransientSynth.SampleRate)
    {
        _rate = sampleRate;
        _rng = new Random(seed);
        int count = pair.Modes.Length;
        _modeHz = new float[count];
        _ownLoss = new float[count];
        _tunedLoss = new float[count];
        _modes = new Resonator[count];
        for (int i = 0; i < count; i++)
        {
            _modeHz[i] = pair.Modes[i].Hz;
            _ownLoss[i] = _tunedLoss[i] = pair.Modes[i].Loss;
            _modes[i].Tune(pair.Modes[i].Hz, pair.Modes[i].Loss * pair.Modes[i].Hz, sampleRate);
        }
        _bands = new Resonator[ContactNoise.Bands];
        for (int b = 0; b < ContactNoise.Bands; b++)
            _bands[b].Tune(ContactNoise.BandHz[b], ContactNoise.BandWidth(b), sampleRate);
        _modeGain = new float[count];
        _modeTarget = new float[count];
        _bandGain = new float[ContactNoise.Bands];
        _bandTarget = new float[ContactNoise.Bands];
    }

    /// <summary>Whether anything is still sounding: driven, or a mode still ringing from before.</summary>
    public bool Sounding
    {
        get
        {
            foreach (float g in _modeTarget) if (g > 0f) return true;
            foreach (float g in _bandTarget) if (g > 0f) return true;
            foreach (var m in _modes) if (m.Energy > 1e-12) return true;
            foreach (var b in _bands) if (b.Energy > 1e-12) return true;
            return false;
        }
    }

    /// <summary>The next tick's pressures. Each one is reached by the end of the next <see cref="Render"/>, along a
    /// straight line, so a tick's step is not a click.</summary>
    public void Set(ContactNoise.Spectrum spectrum)
    {
        for (int i = 0; i < _modes.Length; i++)
        {
            _modeTarget[i] = spectrum.ModePascals[i];
            // The sliding contact widens a mode while it rubs; it rings at its own width once it lets go.
            float loss = spectrum.ModeLoss[i] > 0f ? spectrum.ModeLoss[i] : _ownLoss[i];
            if (loss == _tunedLoss[i]) continue;
            _tunedLoss[i] = loss;
            _modes[i].Tune(_modeHz[i], loss * _modeHz[i], _rate);
        }
        for (int b = 0; b < ContactNoise.Bands; b++) _bandTarget[b] = spectrum.BandPascals[b];
    }

    /// <summary>Adds the next samples, Pa at a metre.</summary>
    public void Render(Span<float> pascals)
    {
        int n = pascals.Length;
        if (n == 0) return;
        float step = 1f / n;
        for (int i = 0; i < _modes.Length; i++)
            Run(ref _modes[i], ref _modeGain[i], _modeTarget[i], pascals, step);
        for (int b = 0; b < _bands.Length; b++)
            Run(ref _bands[b], ref _bandGain[b], _bandTarget[b], pascals, step);
    }

    private void Run(ref Resonator filter, ref float gain, float target, Span<float> into, float step)
    {
        float from = gain;
        if (from <= 0f && target <= 0f && filter.Energy <= 1e-12) return;
        float scale = filter.UnitScale;
        for (int s = 0; s < into.Length; s++)
        {
            float g = from + (target - from) * (s + 1) * step;
            float noise = (float)(_rng.NextDouble() * 2.0 - 1.0) * g * scale;
            into[s] += (float)filter.Process(noise);
        }
        gain = target;
    }

    /// <summary>
    /// A two-pole band-pass of unit peak gain; <see cref="UnitScale"/> makes uniform noise through it come out at unit
    /// RMS: white noise of variance 1/3 through a resonance of half-power width B holds pi B / (3 fs).
    /// </summary>
    private struct Resonator
    {
        private double _a1, _a2, _gain, _z1, _z2;
        public float UnitScale;

        public readonly double Energy => _z1 * _z1 + _z2 * _z2;

        public void Tune(float hz, float widthHz, int rate)
        {
            float width = Math.Clamp(widthHz, 0.2f, rate * 0.25f);
            double r = Math.Exp(-Math.PI * width / rate);
            double theta = Math.Tau * Math.Clamp(hz, 20f, rate * 0.45f) / rate;
            _a1 = 2.0 * r * Math.Cos(theta);
            _a2 = -r * r;
            _gain = (1.0 - r) * Math.Sqrt(1.0 - 2.0 * r * Math.Cos(2.0 * theta) + r * r);
            UnitScale = (float)(1.0 / Math.Sqrt(Math.PI * width / (3.0 * rate)));
        }

        public double Process(double x)
        {
            double y = _gain * x + _a1 * _z1 + _a2 * _z2;
            _z2 = _z1;
            _z1 = y;
            return y;
        }
    }
}
