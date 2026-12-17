using System.Runtime.CompilerServices;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Xunit.Abstractions;

namespace OpenFPS.Tests;

/// <summary>
/// Every maker of a one-off sound has to say whether it is a body's sound or a thing's: a body's is marked
/// <see cref="OpenFPS.Sound.TransientSound.OnBody"/> with its point, and a thing's is named here with one
/// line saying why it stays where the thing is. A new maker therefore chooses; it cannot inherit a
/// neighbour's answer. Reads the sources as syntax, as LibraryBoundaryTests does.
/// </summary>
public class BodySoundMakerGuardTests
{
    private readonly ITestOutputHelper _o;
    public BodySoundMakerGuardTests(ITestOutputHelper o) => _o = o;

    private static string RepoRoot([CallerFilePath] string here = "")
        => Path.GetFullPath(Path.Combine(Path.GetDirectoryName(here)!, ".."));

    /// <summary>The projects a one-off maker is written in (rule 4 of the handoff).</summary>
    private static readonly string[] Projects =
    {
        "OpenFPS.Server", "OpenFPS.Sound", "OpenFPS.Agents", "OpenFPS.Client.Core", "OpenFPS.Accessibility",
    };

    /// <summary>
    /// Makers that place a sound at a thing, not on a body, with one line each saying why. The key is the
    /// file and its method, as "OpenFPS.Server/Core/X.cs:Method". A body's maker is marked OnBody instead and
    /// needs no row here.
    /// </summary>
    private static readonly Dictionary<string, string> AtAThing = new(StringComparer.Ordinal)
    {
        ["OpenFPS.Server/Server/GameServer.Loop.cs:StepMaps"] =
            "the crowd's applause at the crowd's own place, spread by how far across the people are",
        ["OpenFPS.Server/Core/CommandHandler.Doors.cs:HandleKnock"] =
            "the knock is on the door's face where the knuckles met it",
        ["OpenFPS.Server/Core/CommandHandler.Doors.cs:StrikeThingInFront"] =
            "the blow is where the hand met the thing, on the thing's own face",
        ["OpenFPS.Server/Systems/DoorSystem.cs:PushBarSound"] =
            "the leaf's own push-bar and panel, at the leaf",
        ["OpenFPS.Server/Systems/DoorSystem.cs:SlidingSound"] =
            "the sliding leaf's run, at its handle crossing the doorway",
        ["OpenFPS.Server/Systems/DoorSystem.cs:GlassDoorSound"] =
            "the glass leaf's own sound, at the leaf",
        ["OpenFPS.Server/Systems/DoorSystem.cs:KeySound"] =
            "the key in its lock, at the lock",
        ["OpenFPS.Server/Systems/DoorSystem.cs:ElevatorSound"] =
            "the lift landing door's run, at its leaf",
        ["OpenFPS.Server/Systems/DoorSystem.cs:KnobDoorSound"] =
            "the knob door's own latch and panel, at the leaf",
        ["OpenFPS.Server/Systems/DroppedThings.cs:Landing"] =
            "the dropped thing striking the floor as built, where it landed",
        ["OpenFPS.Server/Systems/LightningSystem.cs:SoundFor"] =
            "the strike's thunder at the flash's own place; the client places the parts from the listener",
        ["OpenFPS.Sound/AdminGun.cs:HitSound"] =
            "the round's effect where it lands; a body's own stun is marked OnBody by its caller",
        ["OpenFPS.Sound/BulletFlyby.cs:Sounds"] =
            "the crack and the whizz along the bullet's flight, where each piece is heard from",
        ["OpenFPS.Sound/BulletFlyby.cs:CrackSounds"] =
            "the shock's crack where the bullet's shock left the path",
        ["OpenFPS.Sound/BulletImpact.cs:Sounds"] =
            "the strike on the face it met, and the debris where it fell",
        ["OpenFPS.Sound/ImpactAcoustics.cs:Between"] =
            "where the two things met",
        ["OpenFPS.Sound/ImpactAcoustics.cs:Dropped"] =
            "where the dropped thing landed",
        ["OpenFPS.Sound/ImpactAcoustics.cs:From"] =
            "the pane's break and hole, and the pieces where they land",
        ["OpenFPS.Sound/Ricochet.cs:WhineSounds"] =
            "the slug's whine along its flight, where each piece is heard from",
        ["OpenFPS.Sound/Doors.cs:ToTransient"] =
            "a door's own sound, at its leaf or latch, as the door model placed it",
        ["OpenFPS.Accessibility/WallBumps.cs:Sound"] =
            "the knock where the body met the wall or the other body, not on the body that walked into it",
    };

    /// <summary>One maker found in the sources: where it is, and whether its own initializer marks it OnBody.</summary>
    private readonly record struct Maker(string Where, bool OnBody);

    [Fact]
    public void EveryMakerChoosesOnBodyOrSaysWhyItStaysAtAThing()
    {
        string root = RepoRoot();
        var makers = new List<Maker>();
        foreach (string project in Projects)
        {
            string dir = Path.Combine(root, project);
            if (!Directory.Exists(dir)) continue;
            foreach (string file in Directory.EnumerateFiles(dir, "*.cs", SearchOption.AllDirectories))
            {
                if (file.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}") ||
                    file.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}")) continue;
                var tree = CSharpSyntaxTree.ParseText(File.ReadAllText(file), path: file);
                foreach (var node in tree.GetRoot().DescendantNodes())
                {
                    bool transient = node switch
                    {
                        ObjectCreationExpressionSyntax o => o.Type.ToString().EndsWith("TransientSound", StringComparison.Ordinal),
                        ImplicitObjectCreationExpressionSyntax => ReturnsTransient(node),
                        _ => false,
                    };
                    if (!transient) continue;
                    var initializer = (node as ObjectCreationExpressionSyntax)?.Initializer
                                      ?? (node as ImplicitObjectCreationExpressionSyntax)?.Initializer;
                    bool onBody = initializer?.DescendantNodes().OfType<AssignmentExpressionSyntax>()
                                               .Any(a => a.Left.ToString() == "OnBody") == true;
                    string relative = Path.GetRelativePath(root, file).Replace('\\', '/');
                    makers.Add(new Maker($"{relative}:{MethodOf(node)}", onBody));
                }
            }
        }

        Assert.NotEmpty(makers);
        var missing = makers.Where(m => !m.OnBody && !AtAThing.ContainsKey(m.Where))
                            .Select(m => m.Where).Distinct().OrderBy(w => w, StringComparer.Ordinal).ToList();
        _o.WriteLine($"{makers.Count} makers in {Projects.Length} projects: "
                   + $"{makers.Count(m => m.OnBody)} OnBody, "
                   + $"{makers.Count(m => !m.OnBody && AtAThing.ContainsKey(m.Where))} at a thing, {missing.Count} undecided");
        Assert.True(missing.Count == 0,
            "These makers do not mark OnBody and are not in the at-a-thing table, each with why:\n  "
            + string.Join("\n  ", missing));

        // A row that names no maker is a reason left behind: a method renamed or moved must say again.
        var used = makers.Where(m => !m.OnBody).Select(m => m.Where).ToHashSet(StringComparer.Ordinal);
        var stale = AtAThing.Keys.Where(k => !used.Contains(k)).OrderBy(k => k, StringComparer.Ordinal).ToList();
        Assert.True(stale.Count == 0, "The at-a-thing table names makers that no longer exist:\n  " + string.Join("\n  ", stale));
        Assert.All(AtAThing, row => Assert.False(string.IsNullOrWhiteSpace(row.Value), $"no reason for {row.Key}"));
    }

    /// <summary>Whether an implicit <c>new()</c> is a <see cref="OpenFPS.Sound.TransientSound"/>: its method or
    /// property says so.</summary>
    private static bool ReturnsTransient(SyntaxNode node)
    {
        foreach (var ancestor in node.Ancestors())
        {
            string? type = ancestor switch
            {
                MethodDeclarationSyntax m => m.ReturnType.ToString(),
                LocalFunctionStatementSyntax l => l.ReturnType.ToString(),
                PropertyDeclarationSyntax p => p.Type.ToString(),
                _ => null,
            };
            if (type != null) return type.EndsWith("TransientSound", StringComparison.Ordinal);
        }
        return false;
    }

    /// <summary>The method (or local function, property or constructor) a maker is written in.</summary>
    private static string MethodOf(SyntaxNode node)
    {
        foreach (var ancestor in node.Ancestors())
        {
            switch (ancestor)
            {
                case MethodDeclarationSyntax m: return m.Identifier.Text;
                case LocalFunctionStatementSyntax l: return l.Identifier.Text;
                case PropertyDeclarationSyntax p: return p.Identifier.Text;
                case ConstructorDeclarationSyntax c: return c.Identifier.Text;
            }
        }
        return "?";
    }
}
