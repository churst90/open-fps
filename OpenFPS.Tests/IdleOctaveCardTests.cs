using OpenFPS.AudioLab.Spikes;
using OpenFPS.Sound;
using OpenFPS.Sound.Core;

namespace OpenFPS.Tests;

/// <summary>The idle by octave against the Volpe fleet (docs/EXHAUST_CARDS.md, "The idle's body"): the model's deficit per band at the
/// J2889-1 microphones may not grow. The file is SoundCards/idle_octave_ratchet.tsv; AudioLab --idle-card prints the same figures.</summary>
public class IdleOctaveCardTests
{
    private static string RatchetPath([System.Runtime.CompilerServices.CallerFilePath] string here = "")
        => Path.Combine(Path.GetDirectoryName(here)!, "SoundCards", "idle_octave_ratchet.tsv");

    [Fact]
    public void TheFleetCardLoads()
    {
        var card = IdleCardMeasure.LoadCard();
        Assert.Equal(IdleCardMeasure.Bands.Length, card.Cars.Length);
        Assert.All(card.Cars, c => Assert.Equal(19, c.Length));
        Assert.Equal(19, card.Overall.Length);
        Assert.InRange(card.OverallMedian(), 55.0, 56.0);
        Assert.InRange(card.Median(1), 40.5, 41.0);
    }

    [Fact]
    public void NoBandGetsFurtherFromTheFleet()
    {
        var card = IdleCardMeasure.LoadCard();
        var failures = new List<string>();
        foreach (var line in File.ReadAllLines(RatchetPath()).Where(l => l.Length > 0 && l[0] != '#'))
        {
            var f = line.Split('\t');
            var v = VehicleProfile.ByName(f[0]);
            var r = IdleCardMeasure.Measure(v);
            for (int b = 0; b <= IdleCardMeasure.Bands.Length; b++)
            {
                double now = b < IdleCardMeasure.Bands.Length ? r.Ground[b] - card.Median(b) : r.OverallGround - card.OverallMedian();
                double was = double.Parse(f[1 + b], System.Globalization.CultureInfo.InvariantCulture);
                string name = b < IdleCardMeasure.Bands.Length ? $"{IdleCardMeasure.Bands[b]} Hz" : "overall";
                if (Math.Abs(now) > Math.Abs(was) + 0.5) failures.Add($"{f[0]} {name}: {now:+0.0;-0.0} against {was:+0.0;-0.0} in the file (worse)");
                else if (Math.Abs(now) < Math.Abs(was) - 1.5) failures.Add($"{f[0]} {name}: {now:+0.0;-0.0} against {was:+0.0;-0.0} in the file (better: lower the file)");
            }
        }
        Assert.True(failures.Count == 0, string.Join("\n", failures));
    }

    [Fact]
    public void TheLabLeversAreOffByDefault()
    {
        var l = new LabLevers();
        Assert.False(l.BlockAcceleration);
        Assert.False(l.Inertia);
        Assert.True(l.Accessories);   // on in the game since 2026-12-01
    }
}
