using Arch.Core;
using OpenFPS.Common.Components;
using OpenFPS.Server.Core;

namespace OpenFPS.Tests;

/// <summary>
/// The trailer as an entity on the wire and in the world (docs/TRAILER.md section 3, stage 2): the
/// component, its definition copy, and the server's attach, step, detach and refusal paths.
/// </summary>
public class TrailerEntityTests
{
    /// <summary>The definition a client is sent carries the trailer's preset and tractor.</summary>
    [Fact]
    public void TheFactoryCopiesTheTrailerComponent()
    {
        var world = World.Create();
        try
        {
            var e = world.Create(new TrailerComponent { Preset = "dry_van_48", TowedById = 17 });
            var def = EntityDefinitionFactory.From(world, e);
            Assert.Equal("dry_van_48", def.Trailer.Preset);
            Assert.Equal(17, def.Trailer.TowedById);
        }
        finally { World.Destroy(world); }
    }
}
