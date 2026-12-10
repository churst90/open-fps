using System.Diagnostics;
using OpenFPS.Server.Core;
using OpenFPS.Server.Repositories;

namespace OpenFPS.Tests;

/// <summary>The game's server floods the rooms only of maps somebody is on (MapManager.Occupied): a map nobody is on
/// keeps its boxes until somebody arrives, so how many maps are loaded is not what it pays to start.</summary>
public class OccupiedMapRoomsTests
{
    [Fact]
    public void A_map_nobody_is_on_keeps_its_boxes_until_somebody_arrives()
    {
        string dir = Path.Combine(Path.GetTempPath(), "openfps-occupied-" + Guid.NewGuid().ToString("N"));
        string maps = Path.Combine(dir, "maps");
        Directory.CreateDirectory(maps);
        try
        {
            File.Copy(Path.Combine(AppContext.BaseDirectory, "maps", "city.json"), Path.Combine(maps, "city.json"));
            bool somebody = false;
            var m = new MapManager(new MapRepository(maps), new PrefabRepository(Path.Combine(AppContext.BaseDirectory, "prefabs")))
            {
                PrefetchRooms = true,
                Occupied = _ => somebody,
            };
            m.Initialize();

            Assert.Null(m.RoomsOf("city"));
            Assert.Equal(-1, m.RoomsVersion("city"));

            somebody = true;
            m.Arrived("city");
            var clock = Stopwatch.StartNew();
            while (m.RoomsVersion("city") < 0 && clock.Elapsed < TimeSpan.FromMinutes(2)) Thread.Sleep(50);
            Assert.True(m.RoomsVersion("city") >= 0, "the rooms flooded once somebody arrived");
            Assert.NotEmpty(m.RoomsOf("city")!.Flooded);
        }
        finally { try { Directory.Delete(dir, recursive: true); } catch (IOException) { } }
    }
}
