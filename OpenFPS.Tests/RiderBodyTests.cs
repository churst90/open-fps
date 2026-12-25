using System.Numerics;
using OpenFPS.Client.Core;
using OpenFPS.Common;
using OpenFPS.Common.Components;
using OpenFPS.Common.Networking;
using OpenFPS.Geometry;
using OpenFPS.Models;
using OpenFPS.Sound;
using Xunit;

namespace OpenFPS.Tests;

/// <summary>Somebody in a seat is drawn only on an open machine this client has; a walker always is.</summary>
public class RiderBodyTests
{
    private static EntitySnapshot Thing(int id, string sound, int riding, Vector3 at, Vector3 size)
    {
        var def = new EntityDefinition
        {
            EntityId = id, Type = EntityType.NPC, RidingEntityId = riding,
            Collider = new ColliderComponent { Shape = ColliderShape.Box, Size = size, IsSolid = false },
            Material = new MaterialComponent { Material = "Metal" },
            SoundEmitter = new SoundEmitterComponent { SoundId = sound },
        };
        return new EntitySnapshot { Id = id, Definition = def, Transform = new Transform { Position = at, Rotation = Quaternion.Identity } };
    }

    private static int Drawn(string carrierSound, int riding, bool carrierThere = true)
    {
        var graphics = new ClientGraphicsSystem(new LocalPlayerState());
        var snap = new WorldSnapshot();
        var person = Thing(2, "", riding, new Vector3(0f, 1.2f, 0f), new Vector3(0.5f, 1.7f, 0.5f));
        var carrier = Thing(1, carrierSound, -1, Vector3.Zero, new Vector3(2f, 1.55f, 5.1f));
        snap.DynamicEntities.Add(person);
        if (carrierThere) { snap.DynamicEntities.Add(carrier); snap.Entities.Add(1, carrier); }
        snap.Entities.Add(2, person);
        var bodies = graphics.BodiesOf(snap, -1, new Vector3(0f, 1.5f, 10f), 100.0);
        return bodies.Count(b => b.Id == 2);
    }

    [Fact]
    public void A_walker_is_drawn_as_ever()
        => Assert.Equal(1, Drawn("engine:i4_midsize", -1));

    [Fact]
    public void Somebody_in_a_car_is_not_drawn_standing_at_the_seat()
        => Assert.Equal(0, Drawn("engine:i4_midsize", 1));

    [Fact]
    public void Somebody_in_a_bus_or_a_truck_cab_is_not_drawn_either()
    {
        Assert.Equal(0, Drawn("engine:transit_bus", 1));
        Assert.Equal(0, Drawn("engine:diesel_truck", 1));
    }

    // Drawn, it stood at the seat with nothing under it: two drivers crossed Cody's 12-24 capture in the air.
    [Fact]
    public void A_rider_whose_carrier_is_not_known_is_not_drawn()
        => Assert.Equal(0, Drawn("engine:i4_midsize", 1, carrierThere: false));

    // Drawn, a light rail set was twelve people up to 6 m tall standing in the air along the street (Cody, 12-25).
    [Fact]
    public void A_train_or_aeroplane_source_is_not_drawn_as_a_person()
    {
        var graphics = new ClientGraphicsSystem(new LocalPlayerState());
        var snap = new WorldSnapshot();
        string rail = ModelKindTable.RailSource("light_rail", "warm", 0);
        var tram = Thing(1, rail, -1, new Vector3(0f, 5.8f, 0f), new Vector3(2.6f, 3.4f, 4f));
        var plane = Thing(2, "aircraft:turboprop", -1, new Vector3(0f, 40f, 0f), new Vector3(2.6f, 3.4f, 4f));
        foreach (var t in new[] { tram, plane }) { snap.DynamicEntities.Add(t); snap.Entities.Add(t.Id, t); }
        Assert.Equal(ModelBody.Rails, ModelKindTable.BodyOf(rail));
        Assert.Equal(ModelBody.Flies, ModelKindTable.BodyOf(plane.Definition!.SoundEmitter.SoundId));
        Assert.Empty(graphics.BodiesOf(snap, -1, new Vector3(0f, 1.5f, 10f), 100.0));
    }

    [Fact]
    public void A_rider_of_a_carrier_with_no_cabin_stays_in_view()
    {
        string? open = MachineRegistry.Ids.FirstOrDefault(id =>
            ModelKindTable.BodyOf("engine:" + id) == ModelBody.Rolls
            && ModelKindTable.Vehicle("engine:" + id) is { } v && VehicleCabin.Measure(v) == null);
        Assert.NotNull(open);
        Assert.Equal(1, Drawn("engine:" + open, 1));
    }
}
