using OpenFPS.Client.Core;
using OpenFPS.Common;
using OpenFPS.Geometry;
using OpenFPS.Server.Core;
using OpenFPS.Server.Repositories;

namespace OpenFPS.Tests;

/// <summary>A client's first flood of a map does the rooms round where the player arrived first, then all of them
/// with the groups that first flood made (ClientWorldState.ArrivedAt): what it ends with is what one flood of all of
/// them gives, cell for cell and opening for opening.</summary>
public class NearRoomsFirstTests
{
    [Fact]
    public void The_rooms_round_the_arrival_then_the_rest_are_the_rooms_of_one_flood()
    {
        string dir = Path.Combine(Path.GetTempPath(), "openfps-near-" + Guid.NewGuid().ToString("N"));
        string maps = Path.Combine(dir, "maps");
        Directory.CreateDirectory(maps);
        try
        {
            File.Copy(Path.Combine(AppContext.BaseDirectory, "maps", "city.json"), Path.Combine(maps, "city.json"));
            var m = new MapManager(new MapRepository(maps), new PrefabRepository(Path.Combine(AppContext.BaseDirectory, "prefabs")));
            m.Initialize();
            Assert.True(m.TryGetMap("city", out var ecs, out _, out _, out _));
            Assert.True(m.TryGetGeometry("city", out var geometry));
            Assert.True(m.TryGetMapData("city", out var data));
            var defs = EntityDefinitionFactory.StaticDefinitions(ecs).OrderBy(d => d.EntityId).ToList();
            var rooms = defs.Where(d => d.Region.IsIndoor && d.Region.RoomSize.X > 0f).ToList();
            var at = rooms[rooms.Count / 2].Transform.Position;

            var one = EntityAcoustics.RoomsByFlood(geometry.World, defs, data.MinBound, new RoomFlood.Cache(), 4, measure: true);

            var first = new RoomFlood.Cache();
            var near = EntityAcoustics.RoomsByFlood(geometry.World, ClientWorldState.NearArrival(defs, at), data.MinBound, first, 4, measure: true);
            var cache = new RoomFlood.Cache();
            cache.Take(first);
            var then = EntityAcoustics.RoomsByFlood(geometry.World, defs, data.MinBound, cache, 4, measure: true);

            Assert.InRange(near.Flooded.Count, 1, one.Flooded.Count - 1);
            Assert.True(cache.Hits > 0, "the flood of all of them kept groups the first flood made");
            Assert.Equal(Spans(one), Spans(then));
            Assert.Equal(one.Openings.Select(f => (f.Opening, f.Room, f.Centre, f.Area)), then.Openings.Select(f => (f.Opening, f.Room, f.Centre, f.Area)));
            Assert.Equal(one.Flooded.Order(), then.Flooded.Order());
        }
        finally { try { Directory.Delete(dir, recursive: true); } catch (IOException) { } }
    }

    private static List<(int, int, int, int, int)> Spans(RoomCells cells)
    {
        var spans = new List<(int, int, int, int, int)>();
        cells.ForEachSpan((room, y, z, x0, x1) => spans.Add((room, y, z, x0, x1)));
        return spans;
    }
}
