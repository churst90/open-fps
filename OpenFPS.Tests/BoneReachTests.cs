using System.Numerics;
using OpenFPS.Client.Core;
using Xunit;

namespace OpenFPS.Tests;

/// <summary>Which people have their bones set: those seen, or whose shadow can fall where something is seen (stage 9, people).</summary>
public class BoneReachTests
{
    private static BoneReach Looking(Vector3 forward, float aspect = 1.6f)
    {
        var reach = new BoneReach();
        reach.Begin(new Vector3(0f, 1.6f, 0f), forward, aspect);
        return reach;
    }

    [Fact]
    public void A_person_ahead_in_the_view_is_kept_and_one_far_behind_is_not()
    {
        var reach = Looking(Vector3.UnitZ);
        Assert.True(reach.Needs(new Vector3(0f, 0f, 30f)));
        Assert.False(reach.Needs(new Vector3(0f, 0f, -30f)));
    }

    [Fact]
    public void A_person_just_past_the_edge_is_kept_for_a_turn_but_one_to_the_side_is_not()
    {
        var reach = Looking(Vector3.UnitZ);
        // 60 degrees off the axis: past the 43 degree half width, inside the 30 degree pad.
        Assert.True(reach.Needs(new Vector3(30f * MathF.Sin(1.05f), 0f, 30f * MathF.Cos(1.05f))));
        Assert.False(reach.Needs(new Vector3(30f, 0f, 0f)));
    }

    [Fact]
    public void Anyone_within_a_few_metres_is_kept_whichever_way_the_eye_faces()
    {
        var reach = Looking(Vector3.UnitZ);
        Assert.True(reach.Needs(new Vector3(0f, 0f, -3f)));
    }

    [Fact]
    public void A_person_behind_the_eye_is_kept_under_a_shadowed_lamp_that_lights_the_view()
    {
        var person = new Vector3(0f, 0f, -10f);
        Assert.False(Looking(Vector3.UnitZ).Needs(person));
        // A lamp over them whose light reaches past the eye into the view: their shadow can fall where it is seen.
        var near = Looking(Vector3.UnitZ);
        near.AddSpot(new Vector3(0f, 6f, -10f), -Vector3.UnitY, 1.0f, 14f);
        Assert.True(near.Needs(person));
        // The same lamp 40 m back lights nothing in the view, and a person under it is not kept.
        var far = Looking(Vector3.UnitZ);
        far.AddSpot(new Vector3(0f, 6f, -40f), -Vector3.UnitY, 1.0f, 14f);
        Assert.False(far.Needs(new Vector3(0f, 0f, -40f)));
        // Nor is a person beside a near lamp but outside its cone.
        var aside = Looking(Vector3.UnitZ);
        aside.AddSpot(new Vector3(0f, 6f, -10f), -Vector3.UnitY, 0.5f, 14f);
        Assert.False(aside.Needs(new Vector3(0f, 0f, -22f)));
    }

    [Fact]
    public void A_person_outside_the_view_is_kept_when_the_suns_shadow_of_them_crosses_it()
    {
        // Light from the left behind them and low: their shadow runs across the view.
        var reach = Looking(Vector3.UnitZ);
        reach.AddSun(Vector3.Normalize(new Vector3(-1f, 0.3f, 0f)), 80f);
        Assert.False(Looking(Vector3.UnitZ).Needs(new Vector3(-30f, 0f, 5f)));
        Assert.True(reach.Needs(new Vector3(-30f, 0f, 5f)));
        // From straight overhead a shadow is short, so a person far behind casts none into it.
        var noon = Looking(Vector3.UnitZ);
        noon.AddSun(Vector3.UnitY, 80f);
        Assert.False(noon.Needs(new Vector3(0f, 0f, -30f)));
    }

    [Fact]
    public void Looking_straight_down_keeps_everyone()
    {
        var reach = Looking(-Vector3.UnitY);
        Assert.True(reach.Needs(new Vector3(0f, 0f, -30f)));
    }
}
