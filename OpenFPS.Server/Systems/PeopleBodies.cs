using System.Numerics;
using Arch.Core;
using OpenFPS.Acoustics;
using OpenFPS.Common.Components;
using OpenFPS.Physics;
using OpenFPS.Sound;

namespace OpenFPS.Server.Systems;

/// <summary>
/// The people who are parts in one map's body world (docs/PHYSICS_BOUNDARY.md 18.16): a person gets eleven parts when
/// something happens to their body, not before. Struck, the parts hold the walk's pose for a moment and the joints take
/// the blow; killed or knocked down, the body falls as one and the sound is every part's real contact with what it
/// meets, through the drop law every item uses. When the body is still, or has lain long enough, the parts leave the
/// world and the person is where the Transform says, as before.
/// </summary>
internal sealed class PeopleBodies : IDisposable
{
    /// <summary>The longest a fallen body is kept as parts, seconds: one that never settles (on a moving thing) is let go.</summary>
    public const float LongestSeconds = 20f;

    private const float TickSeconds = BodyWorld.StepSeconds * BodyWorld.StepsPerTick;

    private sealed class Person
    {
        public Entity Who;
        public Ragdoll Ragdoll = null!;
        public float Age;
    }

    private readonly BodyWorld _world;
    private readonly Dictionary<Entity, Person> _people = new();
    private readonly Dictionary<int, (Person Person, PartId Part)> _parts = new();
    private RagdollKit? _kit;

    public PeopleBodies(BodyWorld world) { _world = world; }

    /// <summary>How many people are parts now.</summary>
    public int Count => _people.Count;

    /// <summary>Whether this person is parts now.</summary>
    public bool Has(Entity who) => _people.ContainsKey(who);

    private Person Make(Entity who, Vector3 feet, float yaw)
    {
        if (_people.TryGetValue(who, out var existing)) return existing;
        _kit ??= new RagdollKit(_world);
        var person = new Person { Who = who, Ragdoll = new Ragdoll(_kit, feet, yaw, _world.NewGroup()) };
        _people[who] = person;
        for (int i = 0; i < person.Ragdoll.Bodies.Count; i++) _parts[person.Ragdoll.Bodies[i]] = (person, (PartId)i);
        return person;
    }

    /// <summary>The person goes down with this velocity: limp, every part a body, the sound to come from their contacts.</summary>
    public void Fell(Entity who, Vector3 feet, float yaw, Vector3 velocity)
    {
        var person = Make(who, feet, yaw);
        person.Ragdoll.Fall(velocity);
    }

    /// <summary>
    /// A blow of <paramref name="impulse"/> (N s) at <paramref name="point"/> on a person who is walking at
    /// <paramref name="walking"/>. They jolt, or, if it sends them past recovery, they fall. Returns the part that took it.
    /// </summary>
    public PartId Struck(Entity who, Vector3 feet, float yaw, Vector3 walking, Vector3 impulse, Vector3 point, out bool fell)
    {
        var person = Make(who, feet, yaw);
        person.Age = 0f;
        person.Ragdoll.Follow(feet, yaw, BodyPose.Standing(), TickSeconds);
        person.Ragdoll.Strike(impulse, point, walking, out var part);
        fell = person.Ragdoll.Mode == RagdollMode.Down;
        return part;
    }

    /// <summary>The muscles' torque for the next step: called before each of the tick's steps.</summary>
    public void Drive()
    {
        foreach (var person in _people.Values) person.Ragdoll.Drive(BodyWorld.StepSeconds);
    }

    /// <summary>Holds each struck person's hips to where they stand, and lets go of those who have recovered, are still, or
    /// have lain their time.</summary>
    public void Follow(World world)
    {
        if (_people.Count == 0) return;
        List<Person>? gone = null;
        foreach (var person in _people.Values)
        {
            person.Age += TickSeconds;
            var ragdoll = person.Ragdoll;
            if (ragdoll.Mode == RagdollMode.Held && world.IsAlive(person.Who) && world.Has<Transform>(person.Who))
            {
                var t = world.Get<Transform>(person.Who);
                ragdoll.Follow(t.Position, YawOf(t), BodyPose.Standing(), TickSeconds);
            }
            if (ragdoll.Mode == RagdollMode.Following || ragdoll.AtRest || person.Age > LongestSeconds
                || !world.IsAlive(person.Who))
                (gone ??= new List<Person>()).Add(person);
        }
        if (gone != null) foreach (var person in gone) Let(person);
    }

    /// <summary>The parts' impacts this tick: every part's first touch of what it meets, through the drop law. Touches between
    /// two parts (a hand on a thigh) are soft tissue on soft tissue and are not an event.</summary>
    public void Sounded(ContactStream contacts, Action<int, string, IReadOnlyList<TransientSound>> heard)
    {
        if (_people.Count == 0) return;
        foreach (var contact in contacts.Events)
        {
            if (contact.Phase != ContactPhase.Began || !BodyWorld.IsContactId(contact.Body)) continue;
            if (!_parts.TryGetValue(BodyWorld.BodyOfContactId(contact.Body), out var hit)) continue;
            if (BodyWorld.IsContactId(contact.Other) && _parts.ContainsKey(BodyWorld.BodyOfContactId(contact.Other))) continue;
            if (_world.MotionOf(BodyWorld.BodyOfContactId(contact.Body)) != BodyMotion.Dynamic) continue;
            var part = hit.Person.Ragdoll.Plan[(int)hit.Part];
            var shape = part.IsBox
                ? new ItemShape(ItemShapeKind.Block, part.BoxHalf * 2f)
                : new ItemShape(ItemShapeKind.Block, new Vector3(2f * part.Radius, 2f * (part.HalfCylinder + part.Radius), 2f * part.Radius));
            var floor = new ItemShape(ItemShapeKind.Block,
                new Vector3(DroppedThings.FloorPanelWidthMetres, DroppedThings.FloorPanelHeightMetres, DroppedThings.FloorPanelThicknessMetres));
            var sounds = DroppedThings.Impact(contact, part.MassKg, DroppedThings.FixedMassKg, shape, floor, struckFixed: true);
            if (sounds.Count > 0) heard(hit.Person.Who.Id, "a body falling", sounds);
        }
    }

    private static float YawOf(Transform t)
    {
        if (t.Rotation.LengthSquared() < 1e-6f) return 0f;
        var forward = Vector3.Transform(Vector3.UnitZ, t.Rotation);
        return MathF.Atan2(forward.X, forward.Z);
    }

    /// <summary>The yaw of a person's Transform, clockwise from north.</summary>
    public static float Yaw(Transform t) => YawOf(t);

    private void Let(Person person)
    {
        foreach (var body in person.Ragdoll.Bodies) _parts.Remove(body);
        _people.Remove(person.Who);
        person.Ragdoll.Dispose();
    }

    public void Dispose()
    {
        foreach (var person in _people.Values.ToList()) Let(person);
    }
}
