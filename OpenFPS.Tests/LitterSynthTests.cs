using OpenFPS.Sound.Core.Nature;
using Xunit.Abstractions;

namespace OpenFPS.Tests;

/// <summary>
/// The litter's voice (docs/PHYSICS_BOUNDARY.md 18.26): a dry leaf struck at the heel's speed is the leaf footsteps'
/// median click, no moving leaf or no air is silence, and the level follows the count as an incoherent sum.
/// </summary>
public class LitterSynthTests
{
    private const int Rate = 48000;
    private readonly ITestOutputHelper _o;
    public LitterSynthTests(ITestOutputHelper o) => _o = o;

    [Fact]
    public void ADryLeafStruckAtTheHeelsSpeedIsTheFootstepsClick()
    {
        var peaks = Enumerable.Range(0, 200)
            .Select(k => LitterSynth.RenderStrike(Rate, 1000 + k, LitterSynth.DryStrikeSpeed, Rate / 50).Max(MathF.Abs))
            .OrderBy(p => p).ToList();
        double db = 20 * Math.Log10(peaks[100] / LitterSynth.DryStrikePascals);
        _o.WriteLine($"median peak {peaks[100]:F5} Pa against {LitterSynth.DryStrikePascals:F5}: {db:+0.0;-0.0} dB");
        Assert.InRange(db, -1.5, 1.5);
    }

    [Fact]
    public void NoMovingLeafOrNoAirIsSilent()
    {
        Assert.Equal(0.0, Rms(new LitterSynth(Rate, 3) { MovingLeaves = 0f, AirSpeed = 2f }));
        Assert.Equal(0.0, Rms(new LitterSynth(Rate, 3) { MovingLeaves = 5000f, AirSpeed = 0f }));
    }

    [Fact]
    public void TheLevelFollowsTheCountAsAnIncoherentSum()
    {
        double few = Rms(new LitterSynth(Rate, 5) { MovingLeaves = 100f, AirSpeed = 1.5f });
        double many = Rms(new LitterSynth(Rate, 5) { MovingLeaves = 10000f, AirSpeed = 1.5f });
        double db = 20 * Math.Log10(many / few);
        _o.WriteLine($"100 leaves {20 * Math.Log10(few) + 94:F1} dB, 10,000 {20 * Math.Log10(many) + 94:F1} dB: {db:F1} dB apart (20 expected)");
        Assert.InRange(db, 17.0, 23.0);
    }

    [Fact]
    public void TheSameSeedPlaysTheSame()
    {
        var a = Render(new LitterSynth(Rate, 7) { MovingLeaves = 2000f, AirSpeed = 1.2f });
        var b = Render(new LitterSynth(Rate, 7) { MovingLeaves = 2000f, AirSpeed = 1.2f });
        Assert.Equal(a, b);
    }

    private static float[] Render(LitterSynth synth, float seconds = 3f)
    {
        var pcm = new float[(int)(seconds * Rate)];
        for (int i = 0; i < pcm.Length; i++)
        {
            if (i % 240 == 0) synth.Control(240f / Rate);
            pcm[i] = synth.Next();
        }
        return pcm;
    }

    // The last two seconds, once the moving count has glided in.
    private static double Rms(LitterSynth synth)
    {
        var pcm = Render(synth);
        double sum = 0;
        for (int i = Rate; i < pcm.Length; i++) sum += (double)pcm[i] * pcm[i];
        return Math.Sqrt(sum / (pcm.Length - Rate));
    }
}
