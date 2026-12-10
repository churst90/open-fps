# The physics boundary

A survey and a plan for separating open-fps's physics into its own project, `OpenFPS.Physics`. No engine
code was changed. Asked by Cody on 2026-10-11 ("all parts of this game engine need to be separated in their
own packages and all work cohesively together"), with three effects to be built on it later: a passing bus
pushing air at your ears and through the leaves, leaf litter on the ground, and impacts that pass on
momentum so a struck person or thing is thrown and lands. This replaces the 2026-10-06 decision that vehicle
physics lives in Sound (docs/SOUND_LIBRARY_BOUNDARY.md, decision 2).

- Surveyed at main `0228374a`, 2026-10-11.
- The counts come from `tools/physics_boundary/run.sh`: the sound boundary's Roslyn reader
  (`tools/sound_boundary/Program.cs`, unchanged) and a classifier of its own
  (`tools/physics_boundary/classify.py`). It writes `physics_tables.md` and `physics_crossings.tsv`; the
  crossings as surveyed are checked in beside the tool. Run it again after any move.
- The model is docs/SOUND_LIBRARY_BOUNDARY.md: survey, guards, then stages that each leave the game
  working.
- The rest of the engine's packages (materials, the model catalogue, the environment, the world, agents,
  accessibility, the editor) are surveyed in docs/ENGINE_PACKAGES.md, which places its materials and catalogue
  stages before stage 2 here.

Where it stands (2026-10-27): stages 0 to 3 built (2026-10-11 to 16, sections 14 to 17). Stage 2's leftovers
are done: `WindModel` went into `WindField` (16.7); one road-load law and one brake law are written once, with
nine decisions on who reads them left for Cody (16.8); `VehicleChassisSpec` went whole with `VehicleSpec` to the
catalogue, `OpenFPS.Models` (engine packages stage 2, ENGINE_PACKAGES.md). The generators' 9.81 goes at the
maps' next regeneration. Left: stages 4 to 6; stage 4 (rigid and soft bodies) goes with geometry stage 6's
second half (docs/GEOMETRY.md section 7). Cody's decisions are in the last section (2026-10-11: all ten as
recommended, soft bodies as well as rigid ones, gravity a property of the world, Jolt Physics through
JoltPhysicsSharp).

## Contents

1. Summary
2. Method
3. Physics today
4. The boundary
5. What it must be able to hold next
6. What the physics is missing
7. The stages
8. How it fits with geometry stage 6 and library stages 5 to 7
9. Enforcement
10. Risks
11. Decisions for Cody
12. What was not measured
13. Appendices: the inventory, the crossings, the presets' members
14. Stage 0 as built (2026-10-11): the guards, the Jolt trial, other machines
15. Stage 1 as built (2026-10-12): the project, the crossings, the moves
16. Stage 2 as it is built: the tyre, the vehicle, the engine, the ground probes and the body (2026-10-12), the
    ricochet, one gravity and one air (2026-10-16), one wind (2026-10-27)
17. Stage 3 as built (2026-10-16): the state, the world view, the vehicle step
18. Stage 4 surveyed (2026-10-27): the steps, what it costs, the risks, five decisions

---

## 1. Summary

- Physics is in five projects today. Player movement and the ground probes are in Common
  (`SharedMovementEngine`, `PhysicsUtils`, `PhysicsConstants`); vehicles, tyres, projectiles and the wind are
  in Sound (`WheelDynamics`, `ChassisSpec`, `RunningGear`, `ExternalBallistics`, `WindField`); contact
  queries are in Geometry (`SolidContact`, `WheelRays`, `TriangleWorld`); the stepping is in the server
  (`MovementSystem`, `DrivingSystem`, `VehicleSystem`, `RailSystem`); prediction is in the client
  (`ClientPhysicsSystem`).
- 69 types were sorted (appendix A). 21 of them, 2,798 lines, move to Physics whole (14 types, 2,553 lines)
  or as values both sides read (7 types, 245 lines). 10 types, 4,685 lines, split: the mechanics go, the
  rest stays (the vehicle and engine presets are most of it). 9 stay in Geometry and Physics calls them;
  15 stay in Sound; 14 stay in the host and step Physics.
- What moves whole is nearly clean already: **62 references from 5 files** cross out of it, all four kinds
  cheap: the editor's `TunableAttribute` (43), `WeaponDefinition` in the ballistics (12), the `ColliderShape`
  enum in `Components.cs` (5), and the wet-road grip law `RoadWaterLaw` (2).
- The presets mix mechanics and sound in one record. Of `VehicleProfile`'s 47 members that anything reads,
  20 are read by both the mechanics and the sound and 22 by the sound only. Of `EngineProfile`'s 87, the
  mechanics read 5 (idle, redline, peak torque and its rpm, the name); the sound reads 84.
- Sound reads the mechanics in 807 places in 29 files of `OpenFPS.Sound`, and the client's audio in 409
  places in 28 files. Most of these are preset reads; the live state it reads is the wheels on the wire
  (`WheelState`), the speed, and its own re-derivation of everything else.
- The car is simulated twice. The server steps `WheelDynamics` with a torque curve that its own comment calls
  "not a dyno sheet" and shifts instantly (`DrivingSystem.cs:453-477`). The client's sound runs a second
  drivetrain at the audio rate, with a clutch, its own driver and its own brakes (`Driveline.cs:14`,
  `VirtualDriver`), following the server's speed. The gear rule is "written twice on purpose"
  (`DrivingSystem.cs:448-452`).
- The laws are duplicated. Gravity is written 40 times as 9.81 in 26 files and 4 times as 9.80665 in 4
  files; the map's own gravity (`ZoneComponent.Gravity`) moves players and nothing else. Air density is
  1.225, 1.21 and 1.2 in at least eleven places. There are two brake laws for one car, two rolling-resistance
  laws, and two wind laws (bullets feel `WindModel`, everything heard feels `WindField`).
- There are no rigid bodies. No type in the repository has an angular velocity or an inertia tensor.
  `PhysicsPropertyComponent` (mass, friction, restitution, drag) is authored by prefabs and sent on the wire,
  and nothing reads it (`Components.cs:406`, `EntityDefinitionFactory.cs:22`). A car that hits something
  stops dead (`DrivingSystem.cs:387-396`); a person who dies falls from two fixed heights on a timer
  (`CombatService.cs:1247`); a dropped thing lands where it is put at sqrt(2gh) (`HandsService.cs:402-424`).
- Proposed: `OpenFPS.Physics` on Geometry only; Sound references Physics for its state types and never
  steps it; the server and the client step it. Seven stages, 20 to 30 sessions, each guarded by a ratchet,
  a movement replay built from `--walk-pair`, a driving replay and the existing tests. The order: the
  audit's voice registry, then physics stages 0 to 3, then stage 4 (rigid bodies) together with geometry
  stage 6, so the body shapes are made once for collision and for the acoustic scene.

---

## 2. Method

The sound boundary's reader parses every `.cs` file of the eleven projects, binds them, and writes every
type, every reference from one repository type to another (file, line, member), every member, and every
static that can change. It is reused unchanged. Built with `tools/build-local.sh` on tmpfs; nothing in the
repository was built.

`tools/physics_boundary/classify.py` holds the sorting in one table (`RULES`): each inventory type, its
group and a note. From the reader's tables it writes:

- the inventory: each type's file, line span, callers by project, and every reference it makes to a host,
  sound or acoustics type;
- the crossings: every reference from a type bound for Physics whole (P, V) to anything but Geometry and
  Physics;
- for the five presets, every member and who reads it, mechanics or sound;
- who references what moves, by project;
- the statics in what moves.

Groups:

| Group | Meaning |
|---|---|
| P | moves to Physics whole |
| PS | splits: the mechanics move, the rest stays |
| V | a value both sides need; lives in Physics, the host sends it, Sound reads it |
| G | stays in Geometry; Physics calls it |
| S | stays in Sound or Acoustics, reads physical state |
| H | stays in the host; steps Physics or adapts the world to it |

What the reader cannot see: references by string (sound-id prefixes, JSON preset names), behaviour passed in
as delegates, and which part of a split type a reference uses (it counts by type; the preset split is by
member, from the member edges). Lines are declaration spans with comments; a partial type counts all its
parts (`VehicleSystem` is 2,679 lines over its ten files). The reader binds Server, Client and Tests with
some errors where a package or WinForms is missing; references to repository types still bind.

Gravity, air density and step height were counted with `grep` over the six engine projects, doc-comment
lines left out.

---

## 3. Physics today

Appendix A has every type with its callers and host reads. This section says what each part does and
where it is a shortcut. Coordinates in the engine are x east, y up, z north (memory: player coordinates
put the height last on `/tp`).

### 3.1 Common: the body on foot

**`SharedMovementEngine`** (`OpenFPS.Common/SharedMovementEngine.cs:12`, 540 lines). One step of a body on
foot, stateless, shared by the server and the client so that prediction agrees. Called by the server
(`MovementSystem.cs:234`, 48 references), the client (`ClientPhysicsSystem.cs:175`, 57), and the lab and tests
(563). It reads one host type, `ColliderShape` (`StandingRotation`, :549-550).

- Ground snap and step-down (:277-292), gravity (:296), a fall that would pass the floor this tick stops on it
  (:304-308).
- Horizontal velocity is set to the input direction times the speed, on the ground and in the air
  (:314-316). There is no acceleration, no momentum and full air control: a body that jumps and lets go of
  the keys stops in mid-air horizontally. The comment at :311 ("a body in the air keeps the speed it has")
  refers to the speed parameter, not the velocity.
- Collide and slide, three passes, deepest contact first, with a box path (cylinder) and a triangle path
  (capsule: the cylinder's foot and trunk under a rounded head, docs/GEOMETRY.md 10.4) (:340-430).
- Step climbing teleports the body up by `StepHeight` (0.4 m) when the step fits (:377-399).
- A step that leaves the body deeper in anything is undone (:436-444); the map's edges and unbuilt tiles
  are walls (:448-460).
- `GradeAlong` and `GradeSpeed` (:181-212): walking speed on stairs and ramps from Fruin, approved by ear.
- `GatherSolids` (:216-254) sorts the solids by owner so the server and a client meet them in the same order.

**`PhysicsUtils`** (`OpenFPS.Common/PhysicsUtils.cs:9`, 325 lines). The ground probes: `GetGroundHeight` for
the server (`World`, `SpatialGrid<Entity>`, :24-128) and for the client (`WorldSnapshot`, :180-230), and
`FootOnFloor` (:239-278), where a foot goes down. Each has a box path and a triangle path
(`TriangleGeometry.Enabled`, three times in this file). Reads 69 host references: `WorldSnapshot` 18,
`ColliderComponent` 15, `EntitySnapshot` 12, `Transform` 11, `EntityDefinition` 8, `MaterialComponent` 5.
Called by the server 44 times from 17 files (spawns, teleports, drops, bodies, the editor, `StandingSpots`).

- The step height is written again as a local 0.4 (:34, :182) beside `PhysicsConstants.StepHeight`.
- The server's probe counts moving things (`CollectDynamicInRadius`, :88); the client's does not
  ("nothing that moves", :186-187). See 3.7.
- `GroundMaterial` returns its input (:106; also in todo.md's housekeeping finds).

**`PhysicsConstants`** (`OpenFPS.Common/PhysicsConstants.cs:5`, 89 lines) mixes three things: the body
(radius 0.3, height, mass 70 kg, walk and run from `BodyConstants`, `JumpPower` 3.13, `StepHeight` 0.4,
`Gravity` from `BodyConstants`), the tick (`TickRate` 30, `FixedDeltaTime`, `MaxCatchUpSeconds`), and the
input integrity limits (`MaxInputDeltaTime`, `MaxInputsPerTick`, budgets, history). Read 1,123 times, 739 of
them by tests.

**`GroundProbeMemo`** (`OpenFPS.Common/GroundProbeMemo.cs:16`): the server's per-session memory of the floor,
handed back while the point has moved under 5 cm (:19) and the answer is under 150 ms old (:22, read from
`Environment.TickCount64`, `PhysicsUtils.cs:115`).

### 3.2 Sound: vehicles, projectiles, air

**`WheelDynamics`** (`OpenFPS.Sound/WheelDynamics.cs:110`, 756 lines) with `MagicCurve` (:10). Planar vehicle
dynamics with per-wheel loads: longitudinal and lateral velocity and yaw rate, load transfer from the centre
of gravity height and roll stiffness share (`Loads`, :394), Ackermann steering, the Magic Formula per tyre
with a friction circle, the kinematic bicycle below 3 m/s blended into the dynamic model by 6 m/s, sub-steps
up to 16 a tick (`Step`, :447). Every number on the presets is sourced. This is a physical model.

- The driver asks for an acceleration (`Step(dt, steer, wantAccel)`): the drive force is that acceleration
  times the mass, shared between the driven wheels. No engine torque reaches a wheel, no wheel has rotational
  inertia; a wheel's speed is worked out from its slip ratio (summary at :100-104).
- No vertical degree of freedom: no suspension, no pitch or roll dynamics, no wheel leaving the ground.
- Reads `RoadWaterLaw.GripFactor` from Sound (:331), the aquaplaning law.
- Instantiated by the server for driven cars and traffic (`DrivingSystem.cs:100`, `VehicleSystem.cs:255,
  406`), by `LineFollower` (`LineFollower.cs:142`), and by the client's sound to lay out its wheels
  (`EngineProcessor.cs:514`, `CabinPaths.cs:116`).

**`ChassisSpec`, `AxleSpec`, `TyreSize`, `RoadSurfaces`** (`OpenFPS.Sound/Chassis.cs`, 252 lines) and
**`RunningGear`** (`OpenFPS.Sound/RunningGear.cs:19`, 448 lines): the running gear as data, every preset one
real vehicle with its sources. Mechanics, read by Sound 263 times (the sound places its tyres and brakes by
them).

**`TyreFriction`** (`OpenFPS.Sound/TyreFriction.cs:11`): `Demand` (the friction circle, :17-22) is mechanics;
`SquealOnset`, `SlideOnset`, `FullSlide` are where the squeal begins, which is sound. `G` is 9.80665 (:13) and
is also `WheelDynamics.G`.

**`VehicleProfile`, `Gearbox`, `TyreProfile`** (`OpenFPS.Sound/Vehicles.cs`, 1,429 lines) and
**`EngineProfile`** (`OpenFPS.Sound/Engines.cs:357`, 1,757 lines): the presets. Section 4.4 splits them by
member.

**`Driveline`, `Driver`, `VirtualDriver`** (`OpenFPS.Sound/Core/Engine/Driveline.cs`, 509 lines). The car
behind the sound's engine, stepped once a sample: gearbox, clutch (one degree of freedom with the clutch up,
two with it down), mass, drag, rolling resistance and brakes (:14-60). `VirtualDriver` (:341) drives it to
follow the server's speed; `Driver` (:158) runs the lab's scripts. Its drag uses 1.225 and its rolling
resistance 9.81 as literals (:57-58); its brakes are a constant 7.5 m/s² (:35) where the server brakes at the
tyres' grip (`DrivingSystem.cs:262`).

**`ExternalBallistics`** (`OpenFPS.Sound/ExternalBallistics.cs:48`, 254 lines): a point mass under gravity and
G7 drag scaled by the round's ballistic coefficient, the air's temperature and pressure, the wind as the air's
velocity, a second-order step of 0.5 ms (:36-55). The server flies the authoritative bullet with it
(`CombatService.cs:284-296`, `Fly` :656-659) and the client's scope zeroes with it. Reads `WeaponDefinition`
12 times (`CoefficientOf` :99, `Fly` :152, `ZeroAngle` :183). Physical and good.

**`Ricochet`** (`OpenFPS.Sound/Ricochet.cs:80`, 516 lines): the bounce (`TryBounce`) and the tumbling flight
(`Advance`) are mechanics; the whine is sound. The faces are a table by material name (:89-103), not the
material table of docs/MATTER.md 2.4.

**`WindField`, `WindAir`, `WindWeather`** (`OpenFPS.Sound/Wind.cs`, 300 lines). The moving air: the log law
with height, Taylor's frozen turbulence as five eddy scales carried by the mean flow, hashed from a lattice so
every client agrees (:5-22). Horizontal only (`VelocityAt` returns a `Vector2`, :103). Nothing in it knows of
buildings or moving bodies. Its clock is `Now()`, UTC seconds since 2026-01-01 (:126).
**`WindModel`** (`OpenFPS.Sound/WindModel.cs:11`) is a second law: three sines for the gusts, used only by the
server's bullets (`CombatService.cs:597`).

**`BodyConstants`** (`OpenFPS.Sound/BodyConstants.cs:9`): person height, walk, run, gravity 9.81.
`PhysicsConstants` refers to it (decided in library stage 3, fix 2).

**`DoorPhysics`** (`OpenFPS.Sound/DoorPhysics.cs:11`, 538 lines) is not world physics. It is the parts every
simulated door's sound is built from, stepped four times per audio sample: exactly-stepped modes, plates
radiating by the Rayleigh integral, contacts, LuGre friction, small parts on mounts (:5-23). The approved door
renders depend on it bit for bit. It stays in Sound. So do the other audio-rate mechanisms: `LockCylinder`,
`KnobDoor`, `PushBarDoor`, `GlassDoor`, `SlidingDoor`, `CarWindow`, the glass shards' bounces in
`GlassFracture` (restitution and friction from the ground, :462-463), the debris in `BulletImpact`.

**`VehicleBody`** (`OpenFPS.Sound/VehicleBody.cs:20`) is the panels and cabin air the engine's sound gets
out through. Sound. **`VehicleCabin`** (`OpenFPS.Sound/VehicleCabin.cs:11`) is the body and cabin as boxes,
which the server builds the shell you sit in from (`VehicleShell`, 33 server references). Geometry stage 6
makes it a mesh; it is where a vehicle's collision shape and its acoustic shape should become one.

### 3.3 Geometry: the queries

Geometry is where Physics will stand, and it is in good shape for it.

- **`TriangleWorld`** (`OpenFPS.Geometry/Triangles/TriangleWorld.cs:77`, 688 lines): the two-level BVH of
  docs/GEOMETRY.md 2.2, our own (not Embree; Embree is Steam Audio's). Ray queries with layers, face choice
  and a filter (`Closest` :338, `Enter` :390, `Any` :423, `All` :452), point and box queries (`Containing`
  :488, `Overlapping` :514/:521), segments (`Along` :565, `Column` :604), the ground (`Ground` :661,
  `FloorAt` :700, `HeightOn` :728), moving instances (`WithMoved` :123, `WithMoverPoses` :145: door leaves).
- **`SolidContact`** (`OpenFPS.Geometry/Triangles/SolidContact.cs:36`, 473 lines): an upright cylinder and the
  stage 2 capsule against a solid or a box, with the way out and the depth. The walkable rule is here:
  `WalkableCos` 0.707, 45 degrees (:50).
- **`WheelRays`** (`OpenFPS.Geometry/Triangles/WheelRays.cs:14`): a ray down at each wheel on walkable faces
  (`Contacts` :19) and the body's rest from them: mean height, pitch from the axles, roll from the sides
  (`Rest` :36). `Rest` is mechanics standing in for suspension.
- **`Heightfield`**, **`BvhBuilder`**, **`GeometryUtils`** (boxes against cylinders, OBB tests),
  **`SpatialGrid`** (the entity grid; moving things are still boxes in it).
- What is missing for bodies: a swept query. Nothing sweeps a sphere, capsule or box along a path; every
  contact is an overlap at the end of a step. Section 6, item 12.

### 3.4 The server: who steps what

The tick is fixed at 30 Hz (`PhysicsConstants.cs:72`) and its order is in `Program.cs:908-987`: players move
(`MovementSystem`), then the road water, ground water and fire, then traffic (`VehicleSystem`), characters,
combat's due events, trains (`RailSystem`), crossings, speech and crowds, then driven cars (`DrivingSystem`),
car windows, doors (`DoorSystem`), parts placed on their roots (`ParentSystem`), and seated bodies carried
(`OccupancySystem`).

**`MovementSystem`** (`OpenFPS.Server/Systems/MovementSystem.cs:16`, 278 lines): drains each player's inputs
within a budget of simulated time, gathers the obstacles, and calls `SharedMovementEngine.Step`. Reads the
map's gravity from its `ZoneComponent` (:59-66). The teleport check `CheckCollision` uses a foot padding of
0.4 m (:254) where movement uses 0.15 (`SharedMovementEngine.cs:329`).

**`DrivingSystem`** (`OpenFPS.Server/Systems/DrivingSystem.cs:18`, 533 lines). A driven car, one tick:

- Engine pull: the gear from speed alone (`SelectGear` :453), rpm from the gear, torque from
  `TorqueFraction`, "a shallow curve about the profile's peak ... Not a dyno sheet" (:460-477). Instant shifts,
  no clutch.
- Resistances: drag with `AirDensity` 1.225 (:71, :260), rolling resistance (:261), brakes as the tyres' whole
  grip times the brake pedal (:262), engine braking as 15 % of peak torque scaled by rpm (:120, :263-266).
- Steering rate-limited and held under the angle that uses all the grip (:280-291).
- `WheelDynamics.Step` (:318); the pose from the ground probe and the four wheel rays (:342-372). The
  velocity it writes is horizontal (:408): a car never falls, flies or leaves its wheels.
- Collision: three cylinders along the car against the grid's boxes (`Blocked` :507-549); on a hit the car
  stops dead and the impact is heard (`Collision` :483-501), the struck thing's mass taken as fifty times the
  car's when it has no `Velocity` ("effectively the planet", :495) or its box volume times its density.
  `:388`: "TODO: the impulse and the damage: a car that hits something should be damaged and push it."
- State: `_running`, a static table of each world's driven cars by entity id (:95), and a thread-static map
  id (:100). Until 2026-10-11 it was one `ConcurrentDictionary` keyed by entity id alone: each map is its own
  Arch `World` with its own ids, so two driven cars with the same id on two maps shared one `WheelDynamics`
  when their presets matched, and the broadcast sent either car the other's wheels. Reproduced
  (`MapScopedStateTests`: a parked car on one world stopped the wheels of a car doing 20 m/s on another) and
  fixed: the table is a `ConditionalWeakTable` per `World`, an entry carries its entity's version, and a car
  no longer driven is dropped at the end of the world's step. The same sweep found the same fault in eight
  more places (changes.md, 2026-10-11).

**`VehicleSystem`** (`OpenFPS.Server/Systems/VehicleSystem*.cs`, ten files, 2,679 lines): traffic,
aircraft, small machines and walkers. Kinematic: a vehicle's place is a sample of its `RaceLine` and its speed
comes from the curvature and the braking pass. The tyres are told the motion afterwards
(`WheelDynamics.Hold`, :625, :863) so their loads and slips are right for the sound; they do not move the
car. Its brakes use 9.81 as a literal (`VehicleSystem.cs:813`, `.Following.cs:85`, `.StreetLife.cs:135`,
`.Crosswalks.cs:298`).

**`RailSystem`** (`OpenFPS.Server/Systems/RailSystem.cs:18`, 380 lines): a train is its sources placed along
the track behind the head. Speed rises at the map's `AccelerationMps2` (default 0.9) and falls at its
`BrakingMps2` (default 1.0) toward the line's speed (:153, :209, :260-261). No mass, tractive effort,
grade, adhesion or coupler slack.

**`OccupancySystem`** and **`OccupancyService`**: a seated body is placed on its seat after the vehicles move
and given the vehicle's velocity.

**`DoorSystem`** (`OpenFPS.Server/Systems/DoorSystem.cs:22`): a leaf's openness runs on a timer
(`SwingSeconds`, 0.9 s by default, :430), with a slower closer and a latch zone. Not a hinge with inertia and a
closer's torque; the door's sound model (3.2) is the physical one.

**`CombatService`** (`OpenFPS.Server/Core/CombatService*.cs`, 2,008 lines): bullets through
`ExternalBallistics` and `Ricochet`, glass that breaks through `GlassBreak` and a pane that fails taken out of
the world (:1154-1156). `BodyFall` (:1247-1266) is a person going down as two impacts, the legs from 0.5 m and
the trunk from 1.0 m 0.45 s later, through `ImpactAcoustics`: a script, not a fall.

**`HandsService`** (`OpenFPS.Server/Core/HandsService.cs:402-424`): a dropped thing is put on the floor 0.6 m
ahead and heard arriving at sqrt(2gh) from where it was held. No throw, bounce or roll.

**`Bodies`** (`OpenFPS.Server/Core/Bodies.cs:41`): what is left when somebody dies; placed on the ground under
them by `GroundUnder` (:157).

### 3.5 The client

**`ClientPhysicsSystem.Predict`** (`OpenFPS.Client.Core/ClientPhysicsSystem.cs:74`): the same step over the
client's snapshot. Gathers its own candidates (:91-115): the triangle world's solids, statics the triangles do
not hold, and moving solids within reach. `PredictionReconciler` replays the unacknowledged inputs from each
server state (`PredictionReconciler.cs:78-104`) and snaps past 5 m (:24). A seated player predicts nothing
(:58): the driver's own steering is heard a round trip late.

**`OtherBodies`** (`OpenFPS.Client.Core/OtherBodies.cs:16`): everybody else's feet from their interpolated
transforms. A body is grounded when its vertical speed is under 0.15 m/s (:106): the server knows
`IsGrounded` and does not send it. A thing with an engine is told from a person by its sound id prefix
(:70-78), a special case for the audit (docs/SPECIAL_CASES_AUDIT.md).

**`DistantMotion`** (`OpenFPS.Common/DistantMotion.cs`): far things carried forward between their states on
their speed's rate and their turn; the server runs the same prediction and resends when it strays. Kinematic
dead reckoning, part of the network, stays there.

### 3.6 The same law written more than once

| Law | Where | Values |
|---|---|---|
| Gravity | `BodyConstants.cs:31` (movement, glass, breath, ear wind), `Waves.cs:525`, `RunningWater.cs:619`, the door models' own `G` (`KnobDoor.cs:243`, `SlidingDoor.cs:200`, `LockCylinder.cs:125`, `CarWindow.cs:210`, `ElevatorDoor.cs:120`, `GlassFracture.cs:87`), literals in `RaceLine.cs` (4), `VehicleSystem*.cs` (4), `Driveline.cs` (2), `BulletImpact.cs` (4), `FireSynth.cs` (5), and 9 more files | 9.81: 40 times in 26 files. One number since 16.6: `Earth.StandardGravity` |
| Gravity | `TyreFriction.cs:13` (= `WheelDynamics.G`), `ExternalBallistics.cs:50`, `StruckThings.cs:178`, `Aircraft.cs:432` | 9.80665: 4 times in 4 files. One number since 16.6: `Earth.StandardGravity` |
| The map's gravity | `ZoneComponent.Gravity`, read by `MovementSystem.cs:64` only | drops, falls, tyres, bullets and water ignore it. Since 16.6 everything on the server that falls, rolls or flies reads it (`PhysicsConstants.GravityOf`) |
| Air density | `DrivingSystem.cs:71` and `Driveline.cs:57` (1.225); `Precipitation.cs:101`, `WallTransmission.cs:83`, `DoorPhysics.cs:13` (1.21); `BulletImpact.cs:275`, `GlassFracture.cs:87`, `ExhaustNetwork.cs:36`, `IntakeNetwork.cs:27`, `Waveguide.cs:511`, `GasHobSynth.cs:40` (1.2) | the ballistics alone work it out from the world's temperature and pressure (`Air`). One law since 16.6: `Air.Density` (the glass's too since 2026-10-16) |
| Step height | `PhysicsConstants.cs:57` and two locals in `PhysicsUtils.cs:34, 182` | 0.4. One number since 16.4: `BodyConstants.StepHeight` |
| Foot padding | `SharedMovementEngine.cs:329`, `WorldEditor.cs:28` (0.15); `MovementSystem.cs:254`, `OccupancyService.cs:376` (0.4) | two values for one body |
| Brakes | `DrivingSystem.cs:262` (all the grip) and `Driveline.cs:35` (7.5 m/s²) | one car, two laws |
| Rolling resistance and drag | `DrivingSystem.cs:260-261` and `Driveline.cs:57-58` | the same law twice |
| Gear choice | `DrivingSystem.SelectGear` and the client's engine processor | "written twice on purpose" |
| Wind | `WindField` (everything heard) and `WindModel` (the server's bullets) | two gust laws |
| Speed of sound | `AudioPhysics.SpeedOfSoundAt` (the mix, linear fit) and `Air.SpeedOfSound` (the bullets, ideal gas); 343 as a literal in the heard laws | made one by special-cases P8 (2026-10-11): `Air`'s law, one 20 °C reference, the world's speed in the heard laws |

The sound models' own gravity inside an audio-rate mechanism (a door's bolt falling, a shard's flight) is
not wrong, only unshared; it should read one constant. The ones that matter for play are the movement, the
tyres, the brakes, the bullets and the map's gravity.

### 3.7 Determinism today

The rule is that the server is the authority and the client's prediction of its own body agrees to the
millimetre (`--walk-pair`, `OpenFPS.AudioLab/Spikes/WalkPairSpike.cs`: the same walk through the server's
`MovementSystem.Update` and the client's `Predict`, every tick where they part by more than a centimetre
printed). What helps: one stateless step, solids sorted by owner, a fixed step, inputs that carry their own
`DeltaTime`. What can still part them, read in the code and not measured here:

1. The server's ground probe counts moving things (`PhysicsUtils.cs:88`); the client's does not
   (`:186-187`). Standing on a parked car or a bus, the two read different floors; the client's capsule may
   then be lifted by the bus's box in the collision step instead.
2. The server hands back a remembered floor for a point up to 5 cm away and 150 ms old
   (`GroundProbeMemo.cs:19, 22`); the client probes every time. On a ramp of 1 in 12 that is 4 mm; at a
   tread's edge it is a step.
3. The candidates are gathered differently: the server from the grid's dynamic cells within 5 m
   (`MovementSystem.cs:176`), the client from every moving snapshot within 5 m plus half its size
   (`ClientPhysicsSystem.cs:99-102`). The boxes are tested in list order and the deepest contact wins, so a
   tie between two boxes can go either way.
4. Yaw: the server turns in double and wraps (`MovementSystem.cs:50-51`), the client in float without
   wrapping (`ClientPhysicsSystem.cs:59`). Sub-millimetre per step; corrected past a threshold.
5. Wall clocks: the ground memo (`Environment.TickCount64`) and the wind (`DateTime.UtcNow`,
   `Wind.cs:126`). The wind is meant to be the same on every client by its UTC second; a physics step must not
   read it.

Bodies other than the player's are not predicted: the server sends their states and the client
interpolates or dead-reckons. So a rigid-body solver does not have to be bit-identical across machines; the
player's own movement does, and it stays the code it is.

---

## 4. The boundary

### 4.1 Layers

```
Geometry  <-  Physics  <-  Sound  <-  Audio (library stage 6)
    ^            ^           ^
    |            |           |
 Acoustics       +--- the host: Common (entities, wire), Server (steps it), Client (predicts, reads it)
```

- Physics references Geometry and nothing else of ours: no Sound, no Acoustics, no Common.
- Sound references Physics, for the state it reads (section 4.5) and for the presets' mechanical halves.
  It never steps the world's physics. Its audio-rate mechanisms (doors, locks, shards, the engine's crank)
  stay in Sound and take their inputs from Physics' state.
- The server steps Physics; the client steps the player's own body (prediction) and reads the rest.
- Acoustics does not need Physics. Geometry stage 6 puts bodies in the acoustic scene from shapes both
  read from Geometry.

### 4.2 What goes where

| Today | Goes to | Note |
|---|---|---|
| `SharedMovementEngine` (Common) | Physics | after `ColliderShape` moves to Geometry |
| `PhysicsUtils` (Common) | split | the triangle-world probes and `FootOnFloor<F>` to Physics; the `World` and `WorldSnapshot` overloads stay in Common as adapters |
| `PhysicsConstants` (Common) | split | the body and gravity to Physics (`BodyConstants`); the tick and input integrity stay with the network in Common |
| `GroundProbeMemo` (Common) | host | a server cache; must stop changing the answer (3.7 item 2) |
| `BodyConstants`, `ChassisSpec`, `AxleSpec`, `TyreSize`, `RunningGear`, `MagicCurve`, `WheelDynamics`, `Gearbox`, `VehicleChassisSpec` (Sound) | Physics | |
| `RoadSurfaces`, `BrakeKind`, `WheelState` (Sound) | Physics, as values | Sound reads them |
| `TyreFriction`, `TyreProfile` (Sound) | split | the friction circle and the Magic Formula's shape to Physics; squeal onsets, tread blocks and cavity to Sound |
| `VehicleProfile`, `EngineProfile`, `VehicleSpec` (Sound) | split | section 4.4 |
| `Driveline` (Sound) | split | the mechanics at the tick to Physics; the audio-rate coupling of crank and road stays (decision 3) |
| `VirtualDriver`, `Driver` (Sound) | Sound | until the server sends gear, clutch and throttle (stage 6) |
| `ExternalBallistics`, `FlightPoint` (Sound) | Physics | `BulletState` and `Air` as values |
| `Ricochet` (Sound) | split | `TryBounce` and the tumbling flight to Physics; the whine stays |
| `WindField`, `WindModel` (Sound) | Physics | made one law (stage 2); `WindAir`, `WindWeather` as values |
| `RoadWaterLaw.GripFactor` (Sound) | Physics | the water film between tyre and road is a contact law; the puddles and their sound stay |
| `WorldWeather`, `EarWind`, `ImpactAcoustics`, `Ballistics`, `VehicleBody`, `VehicleCabin`, `DoorPhysics` and the audio-rate mechanisms (Sound) | Sound | they read physical state |
| `SolidContact`, `WheelRays`, `TriangleWorld`, `Heightfield`, `GeometryUtils`, `SpatialGrid` (Geometry) | Geometry | `WheelRays.Rest` to Physics when suspension replaces it (stage 6) |
| `MovementSystem`, `VehicleSystem`, `RailSystem`, `OccupancySystem`, `DoorSystem`, `CombatService`, `HandsService`, `Bodies` (Server) | host | they step Physics and turn its contacts into game events |
| `DrivingSystem` (Server) | split | engine pull, resistances, the pose and `Blocked` into a Physics vehicle step; the controls, ignition, tile fences and the hearing of a collision stay |
| `ClientPhysicsSystem`, `OtherBodies`, `PredictionReconciler` (Client) | host | |
| `LineFollower`, `RaceLine` (Common) | host | drivers and planning; they read Physics' laws (one gravity) instead of 9.81 |

### 4.3 The crossings to fix

62 references from what moves whole (P, V) to what it may not reference, in 5 files (every line in
`tools/physics_boundary/physics_crossings.tsv`):

| From | To | Refs | Fix |
|---|---|---:|---|
| `VehicleChassisSpec` (`VehicleSpec.cs:11-38`) | `Editing.TunableAttribute` (Sound) | 28 | the editor's attributes go down to a project every part can reference (decision 7) |
| `Gearbox` (`Vehicles.cs:12-26`) | `Editing.TunableAttribute` | 15 | the same |
| `ExternalBallistics` (`ExternalBallistics.cs:99-296`) | `WeaponDefinition` (Sound) | 12 | take a projectile (mass, diameter, G7 coefficient, muzzle speed) instead of the weapon; `WeaponDefinition` makes one |
| `SharedMovementEngine` (`SharedMovementEngine.cs:549-550`) | `ColliderShape` (Common's `Components.cs:13`) | 5 | move the enum to Geometry (library stage 2 left it, 15.2: moving an enum does not change MemoryPack's bytes) |
| `WheelDynamics` (`WheelDynamics.cs:331`) | `RoadWaterLaw` (Sound) | 2 | move the grip law to Physics |

The split types carry their own reads, counted by type in appendix A: `PhysicsUtils` 69 host references (the
adapters, which stay in Common), `DrivingSystem` 85 to `DriveComponent` alone (the controls stay). The
presets' sound halves read Sound's own types (`ExhaustSpec` 500, `CamLobe` 310 and so on); they stay in
Sound, so those references never cross.

### 4.4 The presets: where the mechanics end and the sound begins

Every member of the five preset types that anything reads, by who reads it ("mechanics" is a type bound for
Physics or a server stepper; "sound" is Sound or the client's audio). Full lists in appendix C.

| Preset | Members read | Mechanics only | Both | Sound only |
|---|---:|---:|---:|---:|
| `VehicleProfile` | 47 | 0 | 20 | 22 |
| `EngineProfile` | 87 | 0 | 5 | 79 |
| `TyreProfile` | 24 | 9 | 3 | 12 |
| `Gearbox` | 12 | 0 | 6 | 5 |
| `ChassisSpec` | 17 | 10 | 2 | 4 |

- `VehicleProfile`: mass, drag area, rolling resistance, dimensions, axle places, running gear, tyres,
  gearbox and engine are read by both. The sound reads them because its `Driveline` re-simulates the car.
  The 22 sound-only members are the sound's (exhaust and intake places, bay, fans, siren, air system).
- `EngineProfile`: the mechanics read idle, redline, peak torque and its rpm. Everything else (cams,
  valves, exhaust, mufflers, intake, the `MechanicalSpec` of valvetrain tick and accessory whine) is the
  sound's. The engine's inertia and friction (`InertiaKgM2`, `FrictionNm`) are read by the sound's engine
  only.
- `Gearbox`: the ratios, final drive, top gear, upshift rpm and wheel radius are read by both; the shift
  behaviour (`DownshiftRpm`, `CruiseUpshiftRpm`, `LaunchRpm`, `ShiftSeconds`) by the sound only. The server
  shifts at the upshift rpm instantly; the sound's driver shifts its own way.

The line falls here. A preset becomes two halves joined by its id, as machines are parts (memory: machines as
parts):

- **Mechanics (Physics):** mass and its distribution, inertias, dimensions, the running gear, the tyres'
  grip and shape, the gearbox and the shift rules a driver uses, the clutch's capacity, brakes, drag and
  rolling resistance, and the engine's mean torque against rpm and throttle with its inertia and friction.
- **Sound (Sound):** everything that makes the pressure: the gas path, the cylinders' firing in crank
  angle, valvetrain, bay, panels, fans, tyre tread and cavity, squeal.
- **The bridge:** the server sends the engine's state (rpm, throttle, gear, clutch, load torque) and each
  wheel's; the sound's engine runs its cycle at that mean speed and load. The mean torque map comes from the
  sound's own engine model, rendered once per engine kind as the cycle cache already renders cycles
  (todo.md, "Cars in full detail"), so the server's car pulls with the torque the engine's sound makes and
  `TorqueFraction` goes.

### 4.5 The shared value types

What crosses from Physics to Sound and the host, stated as types (in Physics, plain structs, no MemoryPack
unless one is sent whole):

| Type | Fields | Today |
|---|---|---|
| `BodyState` | id, position, orientation, linear and angular velocity, mass, shape id, grounded, sleeping | `Transform` + `Velocity` components; angular velocity does not exist; `IsGrounded` is not sent |
| `ContactEvent` | the two bodies (or a body and a solid), point, normal, normal impulse, closing speed, tangential slip speed, the two surfaces, began/continued/ended | `SharedMovementEngine.Contact` (the player's wall bump), `DrivingSystem.Collision`'s arguments |
| `WheelState` | load, angular speed, slip ratio and angle, surface, demand, water (exists); then suspension travel and its speed, brake torque, brake temperature | `OpenFPS.Sound/WheelState.cs:6`, namespace `OpenFPS.Common.Networking` |
| `VehicleState` | speed, heading, yaw rate, accelerations, rpm, throttle, brake, gear, clutch, load torque, the wheels | `DriveComponent` (server only), `VehicleComponent.Speed`, `EntityState.SpeedRate`, `TyreDemand` |
| `AirSample` | velocity (3D), turbulence, pressure deviation at a point and moment | `WindField.VelocityAt` (2D, weather only) |
| `LooseLayerState` | per ground cell: cover, depth, how much is aloft and moving | none (section 5.3) |
| `ProjectileState` | position, velocity, spin, mass, diameter, coefficient | `BulletState` (no spin) |

Sound reads these and nothing that steps. The host copies them onto components for the wire. A body's shape
id names a Geometry piece, so the acoustic scene (geometry stage 6) and the contacts use one shape.

### 4.6 Who steps it

- **Server:** one `PhysicsWorld` per map, stepped once a tick in the place of today's systems, in today's
  order (players, then everything that moves, then seats). Each tick it takes the static `TriangleWorld`
  (with door leaves where they are), the moving bodies, the players' inputs and the weather, and gives back
  states and contact events. `CombatService`, `HandsService`, `DrivingSystem` and the rest turn contact
  events into game events (damage, a sound to emit). One world per map ends the static state of 3.4
  (`DrivingSystem._running`).
- **Client:** the player's own body only, through the same `SharedMovementEngine` over a view of its
  snapshot (`IPhysicsWorld`: the triangle world, the statics it does not hold, moving bodies as shapes). Both
  sides fill the same view, which is where 3.7's items 1 and 3 close.
- **Sound:** steps nothing of the world. Its audio-rate models step themselves, driven by state.

### 4.7 Shortcuts rather than physics

Cody's rule for vehicle physics was "as long as it adheres to realism". These do not, today:

| Shortcut | Where | What realism needs |
|---|---|---|
| A body on foot has no momentum and full air control | `SharedMovementEngine.cs:314-316` | at least a ballistic flight once off the ground (decision 6: the walk itself is approved and stays) |
| Step climbing teleports by up to 0.4 m | `SharedMovementEngine.cs:377-399` | acceptable for a person (a stride up is quick); keep, but the sound reads the real rise |
| The engine's torque is "not a dyno sheet" | `DrivingSystem.cs:460-477` | the engine's own mean torque (4.4) |
| Instant gear changes, no clutch on the server | `DrivingSystem.cs:226, 453` | clutch and shift time (stage 6) |
| Brakes as the tyres' whole grip; no brake torque, no lock-up | `DrivingSystem.cs:262` | brake torque per wheel against wheel inertia (stage 6) |
| No wheel inertia; wheel speed derived from slip | `WheelDynamics.cs:100-104` | a spinning wheel with its inertia: wheelspin and lock-up from torque |
| Traffic has no suspension; it rests on one sample under its middle | `VehicleSystem.cs` | the driven car's springs (`Suspension`, docs/VEHICLE_PARTS.md stage 2, 2026-12-03) where the cost allows |
| A driven car leaves the ground only vertically: its flight keeps the road's heading and speed | `VehicleStep.cs` | a body in flight (stage 6) |
| A car that hits something stops dead | `DrivingSystem.cs:387-396` | momentum exchanged, damage from the impulse (stage 4) |
| The struck thing's mass is fifty times the car's or its box times its density | `DrivingSystem.cs:493-496` | a body's mass from its parts and the material table |
| Traffic is kinematic on its line; the tyres are told afterwards | `VehicleSystem.cs:625, 813, 863` | traffic under the same tyres as a driven car (stage 6; the cost is the question) |
| Trains accelerate and brake at map constants | `RailSystem.cs:260-261` | mass, tractive effort, brake force, grade, adhesion, slack |
| A person falls as two impacts on a timer | `CombatService.cs:1247-1266` | a body that falls (stage 4) |
| A dropped thing lands where it is put | `HandsService.cs:402-424` | a body that falls, bounces, rolls and rests |
| A door leaf moves on a timer | `DoorSystem.cs:430` | a hinge with the leaf's inertia, the closer's spring and damper, the latch |
| Bullets and the ear feel different winds | `WindModel.cs:11`, `CombatService.cs:597` | one air field |
| Ricochet faces by material name | `Ricochet.cs:89-103` | from the material table's hardness and yield |
| Wind ignores buildings and bodies | `Wind.cs:23` | shelter behind solids, the wake of moving bodies (stage 5) |
| Gravity: the map's value moves players only | 3.6 | one gravity per world, read by everything |

---

## 5. What it must be able to hold next

None of this is to be built now. The boundary and the value types must not need to change when it is.

### 5.1 Rigid bodies and contacts

- A body: mass, centre of mass, inertia tensor (in its own frame), position, orientation, linear and angular
  velocity, a shape (a Geometry piece, a box, a capsule, a compound of them), a material (from the material
  table: density, friction, restitution, hardness), and whether it sleeps.
- Contacts against the triangle world and between bodies, with a normal impulse from restitution and a
  tangential impulse under Coulomb friction (static and kinetic), solved by sequential impulses with warm
  starting. Resting contact and small stacks without jitter; sleeping bodies woken by a contact or a moved
  support.
- Continuous collision for small fast things (a thrown bottle at 15 m/s moves 0.5 m a tick at 30 Hz): a swept
  shape against the BVH (Geometry needs the sweep, 3.3).
- Events: every contact that begins with an impulse, and every sliding or rolling contact as it continues,
  go to the host and on to `ImpactAcoustics` and the scrape and roll sounds. A sound is then a contact with a
  closing speed, two materials and two masses, which `ImpactAcoustics.Between` already takes.
- People: a capsule body for being struck, pushed and carried, with the walk on top of it when standing.
  Knocked over, the capsule becomes a few linked parts (trunk, legs, head) long enough to fall and land, then
  lies as the body item it is today (`Bodies.cs`). Not a full ragdoll at first. Superseded 2026-10-12: a
  person is eleven parts all the time (section 11, decision 11).
- What this gives: `DrivingSystem.cs:388` done; a car that strikes a person throws them and they land where
  the momentum says, heard as the impact, the flight's silence and the landing on what is there.

### 5.2 Moving air

- One air field per world: the weather's (`WindField` and the broadcast `WindAir`) plus local
  disturbances, sampled as `AirSample` at a point and moment.
- A moving body makes a disturbance from its frontal area, speed and length: a pressure pulse ahead and
  beside it, and a turbulent wake behind that decays with distance and time (a bus at 14 m/s leaves a wake
  of several metres a second at the kerb that dies away over seconds). A list of a few dozen disturbances
  near listeners, each analytic (a moving source of pressure and a decaying wake), not a fluid grid.
- Readers: the ear wind (`EarWind`, which already reads the weather), foliage, fire's lean, flags and loose
  things, and the loose layers. Sound reads `AirSample`; it does not own the field.
- Shelter: the weather's wind falls behind solids. The acoustic map already knows openness; a shelter factor
  per point from the triangle world (rays upwind) belongs with the air.
- Pressure from doors and blasts later reuses the same disturbances (section 6).

### 5.3 Loose layers

- Per ground cell, a layer as data, as the puddles (`RoadWater`), run-off and ground water already are: kind
  (leaf litter, grit, snow, sand), cover and depth, moisture, and how much of it is aloft.
- Lifted above a threshold air speed at the surface (a dry leaf moves at about 2 to 4 m/s, wet ones not at
  all), carried by the air, set down when it drops. Heard as texture events at that rate (skitter, rustle),
  read by footsteps and tyres as the surface's top layer.
- Seeded from the land cover (`LandCover` forest floor, park trees by season) and moved by wind and by the
  disturbances of 5.2.

### 5.4 Where determinism matters

| What | Who decides | Must agree |
|---|---|---|
| The player's own body | server; the client predicts | to the millimetre, every tick (`--walk-pair`) |
| Vehicles, bodies, loose things | server | not predicted; the client interpolates and dead-reckons (`DistantMotion`) |
| The driven car | server | if prediction is added (section 6, item 10), the vehicle step must be as deterministic as the walk |
| The air's weather part | every client from the broadcast and the UTC second | the same gusts at the same place on every client (as now) |
| The air's disturbances | each client from the bodies' states | close enough to be heard alike; never fed back into the server |
| Loose layers | server (what lies where), clients (what flutters) | the layer is the server's; the flutter is the client's |

A rigid-body solver therefore needs to be deterministic on the server from run to run (replays, tests), not
across machines.

---

## 6. What the physics is missing

Cody, 2026-10-11: "try and think of things my physics library is missing when it comes to physics related
functions". A gap list against what a realistic world needs, by the rule that sound falls out of physics,
materials and geometry. Ranked by what each adds for a player who hears rather than sees. Each was checked
against the code (grep and reading); "none" means nothing was found.

| # | Missing | Today | What it makes possible, and heard | Size | Where |
|---:|---|---|---|---|---|
| 1 | **Momentum exchange on contact** between moving bodies and things | none: a car stops dead (`DrivingSystem.cs:387-396`); `PhysicsPropertyComponent` unread (`Components.cs:406`) | a crash with a push and a spin; a struck bin rolling away; the impact level from the real impulse, then the slide and the settling | large | stage 4 |
| 2 | **Thrown and dropped things as bodies**: fall, bounce, roll, slide, rest | `HandsService.cs:402-424` puts a dropped thing on the floor | throwing a bottle to distract, hearing it bounce and roll down a ramp and stop against a wall; a dropped rifle clattering on stairs tread by tread | medium | stage 4 |
| 3 | **People knocked down, falling and landing** | `BodyFall` script (`CombatService.cs:1247`) | a person hit by a car thrown and landing where the momentum says; falling down stairs; a body landing on a car's bonnet and not the road | medium to large | stage 4 (capsule, few parts), articulated later |
| 4 | **The air moved by moving bodies** (pressure pulse, wake) | none; `VehicleShadow` blocks sound only | the bus felt at the ears and heard in the kerb's leaves as it passes; a train's wake on a platform; a lorry buffeting you at a crossing | medium | stage 5 |
| 5 | **Vehicle suspension per wheel** | none; rest on four rays (`WheelRays.cs:36`) | strut knock, bottoming out, top-mount clunk, the car pitching under braking heard in the cabin, kerbs and potholes struck per wheel with their real impulse (todo.md "Cars in full detail") | medium | stage 6 |
| 6 | **The drivetrain on the server**: engine torque, clutch, shift time, wheel inertia, brake torque, lock-up, ABS | `DrivingSystem.cs:224-266`; the clutch only in the sound (`Driveline.cs:14`) | gear changes heard when the car really changes gear; wheelspin and burnout from torque; a locked wheel's skid; ABS chatter; one car, not two | medium to large | stage 6 |
| 7 | **Loose layers**: leaf litter, grit, snow lying, dust | leaves as a ground material only; snow falls (`Precipitation.cs:13`) and never lies | leaves skittering in a gust and under a passing bus; walking through drifts; snow muffling footsteps and tyres; grit under a tyre | medium | stage 5 |
| 8 | **Wind loading on things** | none (docs/MATTER.md 5.3 wants it) | a gate on its latch, a door swinging in a draught, a flag, a tarp, a bin blown over: the wind heard only where something is moved | medium | stage 5 and after |
| 9 | **Collisions between people and vehicles, and people and people**, as pushes | players are solid cylinders (`Program.cs:1533`); a moving box pushes a body out by depenetration, not by momentum | being pushed aside in a crowd, shouldering a door, a car nudging a pedestrian; the apology from contact (docs/NEXT_BODIES_WHEELS_ROADS.md stage 2) | medium | stage 4 |
| 10 | **Prediction of the driven car** | none: a seated player predicts nothing (`PredictionReconciler.cs:58`) | steering and the engine answering at once instead of a round trip late; needs the vehicle step deterministic like the walk | medium | after stage 6 |
| 11 | **Hinges, springs and other joints** in the world | door leaves on a timer (`DoorSystem.cs:430`); joints exist only at the audio rate in the door models | a door that swings as far as it was pushed and is caught by its closer; a gate in the wind; trailers; a swinging sign | medium | stage 4 (hinge, spring), later the rest |
| 12 | **Swept queries** (sphere, capsule, box along a path) | none in Geometry (3.3) | no tunnelling of small fast things; bodies that meet the first thing on their path | small | stage 4 (Geometry) |
| 13 | **Contact events as a stream**, and triggers | the player's wall bump (`SharedMovementEngine.cs:59`); `EntityType.Trigger` marks derived rooms (`CompositeService.cs:580`), not a physics trigger | every scrape, roll and knock heard from one place; pressure plates, doorways that know who is in them | small | stage 3 |
| 14 | **A car leaving the ground**: vertical motion, rollover, jumps | none: horizontal velocity only (`DrivingSystem.cs:408`) | a car off a ledge falling and landing, a rollover's sequence, a speed bump taken fast | medium | stage 6 (needs 5) |
| 15 | **Buoyancy, wading and swimming** | none (grep: no buoyancy, swim or wade); water depth exists (`GroundWater`, `RoadWater`), waves are sound only (`Waves.cs`) | wading heard from the real depth; swimming; things that float and knock against a hull or a bank; a splash from what falls in | medium to large | later, after stage 4 |
| 16 | **Pressure waves**: blasts, a door slam pushing air | none; a door model feels air on its leaf (`KnobDoor.cs:898`) but pushes none into the room | a slammed door rattling another in its frame; a blast that breaks windows by overpressure | medium | later, on 5.2's disturbances |
| 17 | **Draughts and the stack effect** | none | a draught whistling under a door when a window is open across the house; doors drawn shut | medium | later, with the rooms' openings (by pressure, section 11, decision 15) |
| 18 | **Rail dynamics**: mass, tractive effort, grade, adhesion, coupler slack | map constants (`RailSystem.cs:260-261`) | the clank running down a freight train as it starts and stops (slack run-in), wheelslip and sanding on a grade, braking distances | medium | later |
| 19 | **Damage and deformation from impulse**; fracture of other materials | glass breaks well (`Glass.cs`, `GlassFracture.cs`, panes removed `CombatService.cs:1154-1156`); nothing else breaks | crumpled panels and their changed ring, wood splintering, plaster and tile chips; debris as bodies | large | later, after stage 4 |
| 20 | **Projectiles, the rest**: penetration by energy, spin drift, momentum to what is hit | G7 point mass with wind drift (good, `ExternalBallistics.cs:36-48`); ricochet (`Ricochet.cs`); glass puncture | a round heard through a door or a car's body with its impact on the far side; consistent drift with the one air field | small to medium | stage 2 (one wind), later (penetration) |
| 21 | **Footing**: slipping on ice, wet or steep ground; climbing | walkable to 45 degrees (`SolidContact.cs:50`); wet grip is for tyres only | slipping on ice and the fall; a steep bank you slide down; climbing a fence or a ladder | medium | later |
| 22 | **Heat in solids**: conduction, expansion and contraction | fire spread with radiation is good (`FireSpread.cs:28`); an exhaust's cooling ticks are a sound, not the metal cooling (docs/MATTER.md 6) | ticks from cooling metal that follow the heat; brake heat and fade; a hot hob creaking | medium | later |
| 23 | **Aerodynamics beyond drag**: crosswind force, downforce | drag only (`DrivingSystem.cs:260`); vehicles read no wind | a high-sided van pushed by a gust, heard in its tyres and steering | small | stage 6 |
| 24 | **Granular piles and debris fields** | none | gravel shifting underfoot, a rubble heap, a sand pile | large | later |

Also checked and good, so not gaps: the tyre model (Magic Formula, combined slip on a friction circle,
load sensitivity, wet grip, `WheelDynamics.cs`); the bullets' flight; the fixed tick with an input budget;
the walk on stairs and slopes (approved); fire spread; glass breaking by type.

How this changes the stages: items 12 and 13 move into stages 3 and 4 because 1 to 3 need them; item 23 joins
stage 6; item 20's one wind joins stage 2. Items 1 to 4 are why stage 4 goes before stage 6.

---

## 7. The stages

Rules for every stage, as for the sound library: one stage per merge; `git mv` for moves; namespaces
unchanged while moving (the physics types are in `OpenFPS.Common` across projects already, and the geometry's
in `OpenFPS.Geometry` since the sound library's rename, SOUND_LIBRARY_BOUNDARY.md 21); before and after each stage the guards (section 9) give the same result, and a stage that
changes one is finished only when the change is the one intended and its commit says so.

| Stage | What | Sessions | Main risk |
|---|---|---:|---|
| 0 | Guards: the ratchet, the movement replay, the driving and traffic replays, the ballistics table, the parity harness; the Jolt trial. **Built 2026-10-11, section 14** | 1.5 to 2 | the driving replay depends on statics (the thread-static map id) |
| 1 | `OpenFPS.Physics`; move what moves whole; the four crossing fixes; the wire hash covers it. **Built 2026-10-12, section 15** | 1.5 to 2 | the engine render fingerprint moves with `Gearbox` |
| 2 | Split the presets and the mixed types; one law per law. **Built 2026-10-12 to 16, section 16; what it left in 16.6** | 2 to 3 | approved sound depends on the sound's half reading the same numbers |
| 3 | The state types; one world view both sides fill; the parity divergences; contact events; `DrivingSystem`'s mechanics into a vehicle step. **Built 2026-10-16, section 17** | 3 to 4 | movement parity |
| 4 | Rigid bodies and contacts, with geometry stage 6 | 5 to 8 | solver cost and stability on the server tick |
| 5 | Moving air and loose layers | 3 to 5 | the ear wind and foliage were approved on the weather alone |
| 6 | Vehicles in full: suspension, the server's drivetrain from the engine's own torque, brakes, traffic under the same model | 4 to 6 | the engine sound's tuning against its own driver |
| | **Total** | **20 to 30** | |

A session is one working session of an agent, as in docs/GEOMETRY.md.

### Stage 0: guards (1.5 to 2 sessions; built 2026-10-11, section 14)

- **Ratchet** (`PhysicsBoundaryTests`, beside `LibraryBoundaryTests` and on its machinery): a checked-in
  list of physics files and the allowance of `physics_crossings.tsv` (62 now). Fails on a new reference from
  a physics file to anything but Geometry; the allowance only goes down. After stage 1, the assembly test:
  `OpenFPS.Physics` references the runtime and `OpenFPS.Geometry` only.
- **Movement replay** (`MovementReplayTests`): `--walk-pair`'s machinery as a test. Scripted walks on the
  test maps and a cut of the city and Magnolia (held keys, taps, sprint, stairs, a ramp, a kerb, a doorway,
  a roof edge, standing on a parked car), each run through the server's `MovementSystem.Update` and the
  client's `Predict`; stored per tick, the server's position and velocity and the largest server-client gap.
  Fails if either side's path changes or a gap passes 1 mm.
- **Driving replay** (`DrivingReplayTests`): scripted inputs through `DrivingSystem.Update` on a test map
  (pull away, shift through the gears, a bend at the grip, a brake to a stop, a kerb under one side, a wet
  patch, a wall); stored per tick, the pose, speed and the wheels' bytes. A fresh `World` per run starts
  with no `_running` state.
- **Traffic replay**: `VehicleSystem` for a minute of the city's buses and cars, stored poses and wheel
  bytes; and `RailSystem` for a train through a station.
- **Ballistics table**: the flight tables `ExternalBallistics.Fly` makes for every weapon at 100 m steps,
  stored.
- **Parity harness** (`--physics-parity`, after `--geometry-parity`): the old and the new path side by side
  on real maps over thousands of probes (ground, steps, overlaps; later bodies against analytical answers),
  every difference over float rounding listed. Stage 1 and 2 moves must show none.
- Existing tests that guard it: `SharedMovementEngineTests`, `SharedMovementPhysicsTests`,
  `MovementSystemTests`, `StairsTests` (23), `TickRateAndPredictionTests`, `ClientGroundProbeTests`,
  `RoofEdgeFallTests`, `CeilingJumpTests`, `WheelDynamicsTests`, `VehicleMotionTests` (26),
  `DrivingControlsTests`, `TrafficTyreDemandTests`, `TrafficWheelsTests`, `OccupancyTests` (35),
  `RailRunTests`, `RailAndSignalTests`, `ExternalBallisticsTests`, `BulletRicochetTests`, `BodiesTests`,
  `WeatherWindTests`, and the sound library's `RenderFingerprintTests` (the engine render reads `Gearbox`,
  `VehicleProfile` and `Driveline`) and `EmitterStreamReplayTests` (its `drive` and `traffic_rain` scenarios
  read the wheels). All run on GitHub Actions (memory: tests on GitHub); locally only through
  `tools/test-local.sh`, which takes one of two slots on the machine.

### Stage 1: the project and the moves (1.5 to 2 sessions)

- Create `OpenFPS.Physics` referencing Geometry. Sound, Common, Server, Client.Core, the lab and the tests
  reference it.
- The four crossing fixes first, each its own commit with the guards unchanged: `ColliderShape` to Geometry;
  the editor's attributes down (decision 7); `ExternalBallistics` takes a projectile; `RoadWaterLaw` to
  Physics.
- Move whole: `BodyConstants`, `Chassis.cs`, `RunningGear.cs`, `WheelDynamics.cs`, `WheelState.cs`,
  `ExternalBallistics.cs`, `Wind.cs`, `WindModel.cs`, `SharedMovementEngine.cs`, and `Gearbox` out of
  `Vehicles.cs`.
- The wire hash (`OpenFPS.Common.csproj`, `WireLibrarySource`) covers `OpenFPS.Physics`: `WheelState`,
  `WindAir` and `BulletState` are on the wire. `DoorModelFingerprint` lists no file that moves.
- `files.tsv` and `allowed.tsv` of the library ratchet follow the moved files; `LibraryReferencesOnlyLibrary`
  allows Sound to reference Physics.
- Check: every project builds; the guards unregenerated; the render fingerprint bit for bit.

### Stage 2: the splits and one law per law (2 to 3 sessions)

- `VehicleProfile`, `EngineProfile`, `TyreProfile`, `VehicleSpec`: each preset's mechanical half to Physics
  (section 4.4), joined by id; the sound half keeps its name so the sound's readers change only where they
  read a mechanical member. The catalogue (`MachineRegistry`, sound library stage 5's `ModelCatalog`) hands
  out both halves.
- `TyreFriction`, `Ricochet`, `PhysicsUtils`, `PhysicsConstants`: split as in 4.2.
- One constant for each law: gravity (decision 5) with the map's gravity read by everything that falls,
  rolls or flies; air density from the world's temperature and pressure (`Air`, which the ballistics already
  use); one rolling resistance and drag law; one brake law. `WindModel` folded into `WindField`, so bullets
  feel the air the ears do.
- The sound's own audio-rate constants read the shared gravity; their renders must not change by more than
  the fingerprint's maths tolerance (decision 5).
- The split with the special-cases audit's P8 (docs/SPECIAL_CASES_AUDIT.md, 2026-10-11): P8 made the
  acoustic laws one, and this stage keeps the rest. Done in P8: one law for the speed of sound
  (`Air.SpeedOfSound`, which `AudioPhysics.SpeedOfSoundAt` reads, so the bullets and the mix hear one air),
  one reference for it (`AcousticConstants.SpeedOfSound`, 343 m/s at 20 °C), the world's current speed in
  the heard laws that wrote 343, the FMOD fallback voice's distance law and Doppler, one occlusion-floor
  default. Here: gravity, air density, brakes, rolling resistance and drag, `WindModel` and `WindField`.
  Air density includes the acoustic 1.2 and 1.21 (walls, doors, glass, pipes, hob) and the 343 written
  beside each in the sources' own mechanisms (pipe and horn resonances, Helmholtz cavities, radiation
  impedance): they take one air, density and speed together, from the world's temperature and pressure.
- Check: render fingerprint, emitter-stream replay, movement and driving replays unchanged, except where a
  constant was made one on purpose, regenerated in that commit with the reason.

### Stage 3: the state, the world view, the vehicle step (3 to 4 sessions; built 2026-10-16, section 17)

- The value types of 4.5 (`BodyState`, `ContactEvent`, `VehicleState`, `AirSample`), copied onto the
  components the wire carries; `IsGrounded` sent so `OtherBodies` stops guessing it from the vertical speed.
- `IPhysicsWorld`: the triangle world, the statics it does not hold and the moving bodies as shapes, one view
  that the server fills from its `World` and grid and the client from its snapshot. The ground probe and the
  gather read the view, so both sides ask the same question. The three divergences of 3.7 closed: the moving
  things in the ground probe on both sides or neither; the memo hands back only an answer for the same point;
  one gather.
- A Physics `VehicleStep` from `DrivingSystem`'s mechanics (engine pull, resistances, steering limit, the
  wheels, the pose, the collision test), stepped per map instance; `DrivingSystem` keeps the controls,
  ignition, the tile fences and the hearing.
- Contact events from the movement and the vehicle step, a stream the host reads.
- Check: the movement replay with zero gaps over 1 mm on every scripted walk; the driving replay unchanged
  apart from the named fixes.

### Stage 4: rigid bodies and contacts, with geometry stage 6 (5 to 8 sessions)

- In Geometry: the swept queries; each vehicle's body as a closed mesh from its parts list (the same piece
  the acoustic scene instances, geometry stage 6); people as capsules.
- In Physics: bodies, contacts against the BVH and between bodies, restitution and friction from the material
  table, sleeping, continuous collision for small fast bodies, a hinge and a spring joint.
- First uses: a car that hits something exchanges momentum and is damaged by the impulse
  (`DrivingSystem.cs:388`); a struck person is thrown and lands (a capsule, then a few parts), heard by
  `BodyFall`'s impacts from the real speeds; dropped and thrown things fall, bounce and roll; door leaves as
  hinged bodies with their closers (the door's sound model takes the leaf's angle and speed).
- Contact events into `ImpactAcoustics` and the scrape and roll sounds.
- Check: analytical tests (a ball's bounce heights from its restitution, momentum and energy across a
  collision, a box resting on a slope at its friction angle and sliding past it, a body thrown off a roof
  landing where the flight says); the movement replay unchanged; the server tick's budget with 40 cars and a
  street's walkers measured.

### Stage 5: moving air and loose layers (3 to 5 sessions)

- The air field of 5.2 in Physics: the weather's wind with shelter from the triangle world, and the
  disturbances of moving bodies.
- `EarWind`, foliage and fire read `AirSample`.
- Leaf litter as the first loose layer (5.3), from the land cover, lifted and carried by the air, heard as
  texture events and read by footsteps.
- Check: a bus passing at 3 m measured at the ears against published wake measurements before it is played
  (memory: measure band balance before playing anything); the emitter-stream replay changes only where a
  voice reads the air.

### Stage 6: vehicles in full (4 to 6 sessions)

- Suspension per wheel (springs, dampers, bump stops) replacing `WheelRays.Rest`; a car that can leave the
  ground and land.
- Trailers as bodies on a hitch joint with the coupling's slack (Cody, 2026-11-30): the bang over a bump is the
  slack taken up, a loose trailer bounces and lands (docs/BACKLOG.md, Cars in full detail).
- The drivetrain on the server: the engine's mean torque from its own model (4.4), wheel inertia, the clutch,
  shift time and the gearbox's shift rules, brake torque per wheel with lock-up; crosswind force. The server
  sends gear, clutch, throttle and load; the sound's engine follows them instead of its own driver.
- Traffic under the same model where the cost allows (measured), kinematic beyond it.
- Check: the driving replay regenerated once, on purpose; the engine sound heard by Cody against the approved
  renders before it merges.

---

## 8. How it fits with geometry stage 6 and library stages 5 to 7

The order agreed with Cody on 2026-10-11 (todo.md, Next, in order): regions become places; the
audit's voice registry; this survey alongside it; then the physics stages with geometry stage 6; then
library stages 6 to 8.

- **Geometry stage 6** (docs/GEOMETRY.md section 7: vehicles and bodies in the acoustic scene) makes each
  vehicle's body a mesh from its parts and moves it with the body; bodies stage 2 (docs/NEXT_BODIES_WHEELS_ROADS.md)
  wants people as soft bodies of a size and mass. Physics stage 4 needs the same shapes for contacts. Doing
  them together makes one shape per body that both read, and one transform per body per tick (from
  `BodyState`) that both move. Done apart, the cabin shell, the collision boxes and the acoustic mesh would be
  three shapes of one car.
- **Library stage 5** (statics to instances): the rest of it is the audio clock (`IAudioClock`, whose
  `WorldTime` is `WindField.Now()`). Physics stage 1 moves `WindField` out of Sound; do stage 5's clock slice
  first or name the world time in Physics (or Geometry) so both read one clock. `WorldWeather` stays in
  Sound and holds the air field's weather from Physics.
- **Library stage 6** (the world input, `IAcousticWorld`): `VehicleShadow` (15 host references) and
  `CabinWalls` (20) read vehicles out of snapshots. After physics stage 3 they read `BodyState` with a shape
  id; doing physics stage 3 first means those two are rewritten once.
- **Library stage 7** (splitting `ClientAudioSystem`): `ChooseLiveEngines` and the engine voices read each
  vehicle's speed, wheels and preset from snapshots. Their target should be `VehicleState`, so physics stage
  3's types must exist before stage 7 starts.
- **The voice registry** (the audit's): it decides which voice belongs to which body and where on it; a body
  id from Physics is what it keys on. No conflict, but the registry should key on the entity id, which a
  body keeps.

So: voice registry, then physics 0 to 3, then physics 4 with geometry 6, then library 6 and 7 on the clean
state types, with physics 5 and 6 beside or after them.

---

## 9. Enforcement

- Before the project exists: `PhysicsBoundaryTests.NoNewCrossings`, the ratchet of stage 0, binding the
  sources as `LibraryBoundaryTests` does and counting every reference from a physics file to a type outside
  Geometry and Physics.
- After: `PhysicsReferencesOnlyGeometry`, the assembly's references: the runtime and `OpenFPS.Geometry`.
  The compiler refuses a type that is not referenced; the test refuses the reference.
- Sound's side: Sound may name Physics' value types and presets, never a stepper (`PhysicsWorld`,
  `VehicleStep`, `SharedMovementEngine.Step`). A test lists the Physics types Sound references and fails on
  a stepper.
- Statics: the physics assembly holds no mutable static outside tables filled once and per-thread scratch
  (today: `PhysicsUtils`' five thread-static scratch lists, the preset caches, `MagicCurve.Cache`,
  `ExternalBallistics._zeroCache`; appendix A's statics table). World state is per `PhysicsWorld`.

---

## 10. Risks

- **Approved sound rides on today's mechanics.** The engines were tuned against the sound's own
  `Driveline` and `VirtualDriver`; the idle limit cycles and the gear changes were approved by ear. Stages 1
  to 3 must not change a sample (the fingerprint and the replay say so); stage 6 changes what drives the
  engine and must be heard before it merges.
- **Movement is sensitive.** docs/GEOMETRY.md 10.4 shows a change of body shape parting 3 to 15 walks in
  400 by metres. Nothing in stages 1 to 3 may change the step's arithmetic or the order of the solids;
  closing 3.7's divergences changes the server or the client on purpose and is measured by the movement
  replay first.
- **The wire.** `WheelState`, `WindAir`, `BulletState` move; the hash must follow (stage 1) or a client and a
  server of different versions misread each other. `PhysicsPropertyComponent` is positional: append only.
- **Statics across maps.** The thread-static map id; `DrivingSystem._running` (3.4) is per world since
  2026-10-11. Per-world state removes the rest.
- **Cost on the server tick.** 30 Hz with 40 cars, a street's walkers and their bodies; a rigid-body solver
  adds contacts per body per sub-step. Sleeping and only waking bodies near players keep it bounded; measure
  before stage 4 merges (`PerfProbe`).
- **Two collision worlds** if a library engine is chosen (decision 1): its own copy of every tile's triangles,
  rebuilt on every door swing and streamed tile.
- **Work in flight.** Another agent is editing acoustics, the editor and the generators; physics moves touch
  `Components.cs` (the enum), the editor's attributes and the presets. Do each move when no branch is open on
  those files, and say so.
- **The audit.** `OtherBodies`' sound-id prefixes and `VehicleSystem`'s kinds by name are special cases the
  audit will rank; physics stage 3's `BodyState` gives them a kind to read instead.

---

## 11. Decisions for Cody

1. **The physics engine for rigid bodies.** Cody decided on 2026-10-06 for our own BVH and our own movement
   rather than Jolt (docs/GEOMETRY.md, decisions). That stays. The open question is the solver for rigid
   bodies (stage 4). The library facts below are recalled, not checked against their sites in this survey.

   | | Our own | BepuPhysics v2 | Jolt (through JoltPhysicsSharp) |
   |---|---|---|---|
   | Licence | ours | Apache 2.0 [recalled] | MIT, and the wrapper MIT [recalled] |
   | Language | C# | C#, no native code | C++ with a P/Invoke wrapper; native libraries per platform, as FMOD and Steam Audio are shipped now |
   | Determinism | by construction: fixed order, one thread, our floats | repeatable on one machine and build [recalled]; not promised across CPUs | cross-platform determinism as a build option, at a cost [recalled] |
   | Geometry | our `TriangleWorld` and its BVH, one copy | its own mesh shapes and broad phase: a second copy of every tile, kept in step with doors and streaming | the same |
   | Features | what we write: bodies, contacts, sleeping, CCD, a hinge and a spring, in stage 4 | bodies, many constraints, CCD, sleeping, fast; vehicles and characters only as demos [recalled] | bodies, constraints, CCD, sleeping, a character, wheeled and tracked vehicles, ragdolls, soft bodies, buoyancy [recalled] |
   | Fit | the contacts read the same materials and shapes the sound reads | good, pure .NET; the movement and vehicles stay ours | most features; the most to keep in sync |

   **Recommended: our own**, small and physical: sequential impulses with warm starting over our BVH, tens to
   a few hundred awake bodies near players. The bodies are not predicted on the client, so cross-machine
   determinism is not needed (5.4), and one copy of the geometry with the material table's friction and
   restitution keeps the sound and the contact the same thing. BepuPhysics is the fallback if stacks and
   piles (gap 24) or long chains of joints prove hard; Jolt if ragdolls and soft bodies become wanted and its
   copy of the world is accepted.

2. **The step rate.** The tick stays 30 Hz for the network, the walk and its prediction (approved, and
   parity-tested). **Recommended:** rigid bodies sub-step at 120 Hz (four a tick) with continuous collision
   for small fast things; vehicles keep their own sub-steps (up to 16, `WheelDynamics.Step`); the sound's
   audio-rate mechanisms keep theirs. 60 Hz halves the cost and doubles a thrown bottle's step.

3. **Where vehicle mechanics end and their sound begins.** **Recommended:** Physics owns everything that sets
   the motion at the tick: the mean engine torque (rendered from the engine's own model, 4.4), the gearbox,
   clutch, wheels, brakes, tyres and suspension. The server sends the engine's and wheels' state. Sound owns
   the pressure: the cycle in crank angle around that mean speed and load, the gas path, panels, tyre tread
   and squeal. The sound's `Driveline` and `VirtualDriver` stay for the lab and for far cars until stage 6
   sends gear, clutch and throttle. The alternative, the server stepping the sound's engine model itself at
   the audio rate, is 1,600 steps a tick per car at the mixer's 48 kHz (`RenderRate.cs:11`).

4. **Sound references Physics.** **Recommended:** Sound references Physics for its value types and presets
   (one-way, enforced by section 9). The alternative is a third small project of state types that both
   reference; it buys nothing while Physics depends on Geometry alone.

5. **One gravity.** 9.81 (40 places, `BodyConstants`, Cody's "the speed of gravity on earth", 2026-10-04) or
   9.80665 (the standard; the tyres and bullets use it). **Recommended:** 9.80665 as `StandardGravity` in
   Physics, the map's gravity read everywhere that falls, rolls or flies, and the sound's constants reading
   it; the render fingerprint and replays regenerated in the one commit that changes it. The 0.03 %
   difference is inaudible; the point is one number.

6. **The walk's momentum.** A body on foot has no acceleration and full air control
   (`SharedMovementEngine.cs:314-316`); Cody taps keys and one tap is 15 cm (memory). **Recommended:** keep
   the walk on the ground as it is (approved), and make the flight ballistic: once off the ground a body
   keeps its horizontal velocity, so a jump or a fall off a ledge carries on as it should. Ask before
   changing the ground walk.

7. **Where the editor's attributes go.** `TunableAttribute` and the field descriptors are in
   `OpenFPS.Sound/Editing`; Physics' presets carry them. **Recommended:** a small `OpenFPS.Schema` project
   with the attributes alone, referenced by every part (the world editor's generic schema editor reads them);
   cheaper alternative, put them in Geometry.

8. **Door leaves as hinged bodies.** **Recommended:** in stage 4, a door leaf becomes a hinged body with its
   closer as a spring and damper and its latch as a contact, and the sound's door model takes the leaf's
   angle and speed from it. The door models were approved as they are; the leaf's motion they are given
   would change, so this is heard before it merges ("Doors as live models", todo.md).

9. **Traffic.** **Recommended:** traffic under the same vehicle step as a driven car near listeners, kinematic
   on its line far away, once stage 6's cost is measured with 40 cars.

10. **When.** Stages 0 and 1 are cheap and can follow the voice registry at once. Stage 4 is the one Cody
    asked for (impacts) and waits for geometry stage 6's shapes; stage 5 is the bus's air and the leaves.

Decided 2026-10-12 (Cody), from questions asked on the Resonance side; both games take these through the
libraries:

11. **A person is their parts all the time.** Eleven parts (hips, trunk, head, two upper arms, two forearms with
    hands, two thighs, two lower legs with feet), present whether standing or down, so each can be hit, reached
    with and stood on. Standing and walking, the parts follow the walk's pose kinematically (Jolt's ragdoll
    driven to a pose); the movement controller still moves the body, since balancing on two legs is not
    simulated. Struck, the part takes the impulse and the joints' motors try to hold the pose: a light hit
    jolts a limb, a heavy one makes the body stumble. Knocked down or out, the motors let go and the body
    falls as one. This replaces "a capsule, then a few parts" in 5.1 and stage 4. Footsteps can then come
    from the foot that lands, at its own mass.
12. **The body plan is data, owned by `OpenFPS.Physics`.** Parts, sizes, masses, centres of mass and joints
    with their limits, scaled from a body's height and mass by published segment tables (Dempster; de Leva's
    adjustments) and measured ranges of motion. One format for both games; Resonance makes none of its own.
    The same format describes animals later.
13. **A vehicle's body and its sound preset are separate.** A map's vehicle carries its own length, width and
    height; the preset is the engine (and the parts the sound reads). Exhaust and intake positions come from
    the body by the vehicle's layout (a stack behind the cab, a tailpipe at the rear), not from the car the
    engine was measured in. `diesel_truck` stays a tractor's engine.
14. **A trailer is a second body joined at its pin.** Its own wheels and no engine, coupled by a constraint at
    the kingpin or hitch, so its tail swings and it can jackknife. Built in stage 6 (vehicles in full), after
    cars are on Jolt; one box until then. With it: the coupling's clunk pulling away and braking, the trailer's
    tyres scrubbing on a tight turn, an empty trailer rattling, its own air brakes.
15. **Draughts by pressure (item 17 of section 6).** Wind sets a pressure on each face of a building from which
    way the face meets it (windward pushes, leeward and side faces pull); flow through an opening follows the
    orifice law from its area and the pressure across it (Q = Cd A sqrt(2 dp / rho)). One opening alone
    passes little, a pulse with the gusts; openings on two faces give a through-draught. The flow is fastest
    in the opening and spreads and slows into the room; the ear's wind reads the air speed at the head. It
    comes through the libraries' rooms and openings, so both games get it, and it drives later doors pushed
    or slammed by the wind and the whistle at a gap.

---

## 12. What was not measured

- No walk was run: `--walk-pair` lives in the lab, and only the survey tool was built. The divergences of 3.7
  are read from the code; whether each moves a body by over a millimetre on the real maps is stage 0's first
  measurement.
- The shared state across maps in `DrivingSystem._running` (3.4) was reproduced and fixed on 2026-10-11.
- How far `TorqueFraction` is from the engine model's own torque: not rendered.
- The cost of rigid bodies, the air's disturbances or traffic under `WheelDynamics.Step` on the server tick.
- The library facts in decision 1 (licences, determinism, features) are from memory.
- References by string (sound-id prefixes that tell a car from a person, preset names in JSON) and through
  delegates are not in the counts.
- The split types' crossings are counted by type, not by the half that moves; the preset split is by member
  (appendix C), which is what the move needs.

---

## 13. Appendices

### A. The inventory

Every type sorted, from `physics_tables.md`. Callers are references by project (tests and the lab
included); the last column is every reference to a host, sound or acoustics type.

| Type | Group | File | Lines | Callers (refs by project) | Reads outside Geometry and the inventory |
|---|---|---|---:|---|---|
| SharedMovementEngine | P | OpenFPS.Common/SharedMovementEngine.cs:12 | 540 | Tests 463, AudioLab 100, Client.Core 57, Server 48, Common 4 | ColliderShape (host) 5 |
| PhysicsUtils | PS | OpenFPS.Common/PhysicsUtils.cs:9 | 325 | Tests 66, Server 44, AudioLab 32, Client.Core 10 | WorldSnapshot 18, ColliderComponent 15, EntitySnapshot 12, Transform 11, EntityDefinition 8, MaterialComponent 5 (host) |
| PhysicsConstants | PS | OpenFPS.Common/PhysicsConstants.cs:5 | 89 | Tests 739, Server 158, AudioLab 128, Client.Core 57, Common 29, Client 6, Client.Gtk 6 | |
| GroundProbeMemo | H | OpenFPS.Common/GroundProbeMemo.cs:16 | 51 | Tests 14, Server 6, Common 3 | |
| BodyConstants | P | OpenFPS.Sound/BodyConstants.cs:9 | 24 | Sound 12, Common 10 | |
| ChassisSpec | P | OpenFPS.Sound/Chassis.cs:104 | 125 | Sound 263, Client.Core 19, Tests 6, Server 4, Common 1, AudioLab 1 | |
| AxleSpec | P | OpenFPS.Sound/Chassis.cs:71 | 29 | Sound 63, Client.Core 4, Tests 3 | |
| TyreSize | P | OpenFPS.Sound/Chassis.cs:18 | 51 | Tests 12, Sound 11, Client.Core 2 | |
| BrakeKind | V | OpenFPS.Sound/Chassis.cs:11 | 1 | Sound 18, Client.Core 2 | |
| RoadSurfaces | V | OpenFPS.Sound/Chassis.cs:237 | 46 | Tests 16, Sound 12, Server 12, Client.Core 8, AudioLab 4, Common 2 | |
| MagicCurve | P | OpenFPS.Sound/WheelDynamics.cs:10 | 65 | Sound 17 | |
| WheelDynamics | P | OpenFPS.Sound/WheelDynamics.cs:110 | 756 | Tests 290, AudioLab 136, Server 112, Client.Core 30, Common 28, Sound 14 | RoadWaterLaw (sound) 2 |
| TyreFriction | PS | OpenFPS.Sound/TyreFriction.cs:11 | 59 | Tests 102, Sound 22, Server 8, Client.Core 2, AudioLab 2 | |
| RunningGear | P | OpenFPS.Sound/RunningGear.cs:19 | 448 | Sound 64 | |
| WheelState | V | OpenFPS.Sound/WheelState.cs:6 | 44 | Tests 51, AudioLab 31, Server 24, Client.Core 19, Common 6 | |
| Gearbox | P | OpenFPS.Sound/Vehicles.cs:8 | 55 | Sound 270, Tests 43, AudioLab 26, Server 11, Client.Core 9 | TunableAttribute (sound) 15 |
| TyreProfile | PS | OpenFPS.Sound/Vehicles.cs:205 | 154 | Sound 188, Tests 54, AudioLab 12, Client.Core 4, Server 1 | TunableAttribute (sound) 53 |
| VehicleProfile | PS | OpenFPS.Sound/Vehicles.cs:361 | 1069 | Tests 648, AudioLab 506, Sound 285, Client.Core 108, Server 58, Common 1 | BladeRowSpec 32, ElectricFanSpec 23, EngineBaySpec 14, FanClutchSpec 5 (sound) |
| EngineProfile | PS | OpenFPS.Sound/Engines.cs:357 | 1757 | Sound 282, AudioLab 164, Tests 140, Server 16, Client.Core 2 | ExhaustSpec 500, CamLobe 310, IntakeSpec 259, ValveSpec 232, MechanicalSpec 144, MufflerSpec 141 and 7 more (sound) |
| VehicleSpec | PS | OpenFPS.Sound/VehicleSpec.cs:71 | 75 | Sound 15, Tests 11 | MachineRegistry 10, TunableAttribute 3 (sound) |
| VehicleChassisSpec | P | OpenFPS.Sound/VehicleSpec.cs:9 | 32 | Sound 23, Tests 2 | TunableAttribute (sound) 28 |
| VehicleExhaustSpec | S | OpenFPS.Sound/VehicleSpec.cs:43 | 11 | Sound 9 | TunableAttribute 9 |
| VehicleIntakeSpec | S | OpenFPS.Sound/VehicleSpec.cs:56 | 8 | Sound 7 | TunableAttribute 6 |
| VehicleBody | S | OpenFPS.Sound/VehicleBody.cs:20 | 364 | Tests 171, Sound 136, AudioLab 56, Client.Core 29, Server 3 | TunableAttribute 33, PanelAcoustics 11, AcousticRegistry 2, MaterialProperties 1 |
| BodyResonator | S | OpenFPS.Sound/VehicleBody.cs:389 | 81 | Sound 10, Tests 8, Client.Core 7 | |
| BodyMode | S | OpenFPS.Sound/VehicleBody.cs:7 | 1 | Sound 12, AudioLab 5, Tests 4 | |
| VehicleCabin | S | OpenFPS.Sound/VehicleCabin.cs:11 | 94 | AudioLab 56, Sound 43, Server 33, Tests 31, Client.Core 15 | |
| DoorPhysics | S | OpenFPS.Sound/DoorPhysics.cs:11 | 538 | Sound 1460 | |
| Driveline | PS | OpenFPS.Sound/Core/Engine/Driveline.cs:14 | 108 | Sound 136, Tests 58, AudioLab 33, Client.Core 29 | EngineSynth (sound) 15 |
| Driver | S | OpenFPS.Sound/Core/Engine/Driveline.cs:158 | 177 | Tests 20, AudioLab 6, Sound 3 | EngineSynth 42 |
| VirtualDriver | S | OpenFPS.Sound/Core/Engine/Driveline.cs:341 | 169 | Tests 19, AudioLab 9, Client.Core 6 | EngineSynth 24 |
| DriveOrder | S | OpenFPS.Sound/Core/Engine/Driveline.cs:151 | 1 | AudioLab 70, Tests 58, Sound 29 | |
| DriverAction | S | OpenFPS.Sound/Core/Engine/Driveline.cs:124 | 24 | AudioLab 102, Tests 89, Sound 43 | |
| ExternalBallistics | P | OpenFPS.Sound/ExternalBallistics.cs:48 | 254 | Tests 78, Server 22, Client.Core 12, AudioLab 8, Sound 4 | WeaponDefinition (sound) 12 |
| BulletState | V | OpenFPS.Sound/ExternalBallistics.cs:21 | 8 | Server 75, Sound 58, AudioLab 48, Tests 41 | |
| FlightPoint | P | OpenFPS.Sound/ExternalBallistics.cs:32 | 1 | Tests 31, Sound 4 | |
| Air | V | OpenFPS.Sound/ExternalBallistics.cs:8 | 11 | Sound 37, Tests 20, AudioLab 9, Server 6 | |
| Ballistics | S | OpenFPS.Sound/Ballistics.cs:19 | 90 | Tests 106, Sound 2 | |
| Ricochet | PS | OpenFPS.Sound/Ricochet.cs:80 | 516 | Tests 50, AudioLab 27, Server 18, Client.Core 5 | Slug 44, BulletFlyby 16, TransientSound 10, ShapedNoise 5, SoundCharacter 2 (sound) |
| WindField | P | OpenFPS.Sound/Wind.cs:23 | 132 | Tests 40, Sound 30, Client.Core 18, AudioLab 10, Server 8 | |
| WindAir | V | OpenFPS.Sound/Wind.cs:160 | 61 | Sound 46, Tests 36, Server 12, AudioLab 9, Client.Core 6 | |
| WindWeather | V | OpenFPS.Sound/Wind.cs:227 | 74 | AudioLab 65, Tests 56, Sound 31, Client.Core 6, Server 2 | |
| WindModel | P | OpenFPS.Sound/WindModel.cs:11 | 41 | Tests 20, Server 2 | |
| WorldWeather | S | OpenFPS.Sound/WorldWeather.cs:16 | 50 | AudioLab 65, Tests 49, Client.Core 30, Sound 3 | Runoff 2, GroundWater 2 |
| EarWind | S | OpenFPS.Sound/EarWind.cs:67 | 173 | Tests 108, AudioLab 36, Sound 30, Client.Core 2 | EarWindListener 13, EarCover 11, Loudness 4, EarWindAtEars 3 |
| ImpactAcoustics | S | OpenFPS.Sound/ImpactAcoustics.cs:11 | 62 | Server 10, Client.Core 6, Tests 6, Sound 2, AudioLab 2 | TransientSound 18, PanelAcoustics 14, MaterialProperties 7, SoundCharacter 4 |
| SolidContact | G | OpenFPS.Geometry/Triangles/SolidContact.cs:36 | 473 | Common 23, Tests 9, AudioLab 8, Geometry 2, Server 2 | |
| BodyShape | G | OpenFPS.Geometry/Triangles/SolidContact.cs:6 | 9 | AudioLab 20, Tests 11, Common 3, Client.Core 2, Server 2 | |
| WheelRays | G | OpenFPS.Geometry/Triangles/WheelRays.cs:14 | 50 | Server 4, Tests 4 | |
| WheelContact | G | OpenFPS.Geometry/Triangles/WheelRays.cs:6 | 1 | Geometry 6, Tests 6, Server 4 | |
| TriangleWorld | G | OpenFPS.Geometry/Triangles/TriangleWorld.cs:77 | 688 | Tests 167, AudioLab 101, Geometry 68, Client.Core 60, Acoustics 31, Common 29, Server 17 | |
| BvhBuilder | G | OpenFPS.Geometry/Triangles/Bvh.cs:26 | 167 | Geometry 98, Common 4, Client.Core 4 | |
| Heightfield | G | OpenFPS.Geometry/Triangles/Heightfield.cs:19 | 388 | Tests 78, Geometry 70, Client.Core 26, Common 8, Server 5 | |
| GeometryUtils | G | OpenFPS.Geometry/GeometryUtils.cs:30 | 519 | Tests 331, Geometry 84, AudioLab 73, Common 58, Client.Core 48, Acoustics 14, Server 14, Sound 6 | |
| SpatialGrid | G | OpenFPS.Geometry/SpatialGrid.cs:10 | 343 | Server 129, Tests 124, AudioLab 27, Client.Core 13, Common 12 | |
| MovementSystem | H | OpenFPS.Server/Systems/MovementSystem.cs:16 | 278 | Tests 46, Server 24, AudioLab 10 | Transform 28, ClientInputUpdate 19, PlayerComponent 17, UserSession 13, ColliderComponent 13, Velocity 7 and 9 more |
| DrivingSystem | PS | OpenFPS.Server/Systems/DrivingSystem.cs:18 | 533 | Tests 12, Server 10, AudioLab 2 | DriveComponent 85, Transform 21, ColliderComponent 12, Velocity 8, CompositeService 8, MaterialComponent 6 and 11 more |
| VehicleSystem | H | OpenFPS.Server/Systems/VehicleSystem*.cs (10 files) | 2679 | Tests 227, Server 19, AudioLab 4 | ParkState 132, RoadNetwork 100, VehicleData 95, Transform 86, ColliderComponent 35, StreetLifeData 35 and 53 more |
| RailSystem | H | OpenFPS.Server/Systems/RailSystem.cs:18 | 380 | Tests 24, Server 19, AudioLab 12 | TrainData 24, TrainSignal 14, Transform 12, TrainLayout 12, MapManager 10, TrainProfile 8 and 14 more |
| OccupancySystem | H | OpenFPS.Server/Systems/OccupancySystem.cs:18 | 98 | Tests 13, Server 3, AudioLab 3 | Transform 24, OccupantComponent 20, Velocity 12, PlayerComponent 8, OccupancyComponent 6, Seat 2, and 1 more |
| OccupancyService | H | OpenFPS.Server/Core/OccupancyService.cs:15 | 383 | Tests 75, Server 38, AudioLab 1 | Transform 40, UserSession 35, Seat 23, TransientSound 21, OccupantComponent 20, OccupancyComponent 16 and 17 more |
| DoorSystem | H | OpenFPS.Server/Systems/DoorSystem.cs:22 | 1024 | Tests 331, Server 65, AudioLab 5 | DoorComponent 253, TransientSound 83, DoorKind 66, DoorEvents 54, GlassDoor 36, Transform 32 and 19 more |
| CombatService | H | OpenFPS.Server/Core/CombatService*.cs | 2008 | Tests 133, Server 45, AudioLab 8 | UserSession 148, WeaponDefinition 73, Transform 70, ColliderComponent 59, AdminGun 56, GameServer 43 and 62 more |
| Bodies | H | OpenFPS.Server/Core/Bodies.cs:41 | 158 | Tests 18, Server 10 | IdentityComponent 19, Transform 17, ItemComponent 11, Corpse 8, NameComponent 7, BelongingsBag 7 and 7 more |
| HandsService | H | OpenFPS.Server/Core/HandsService.cs:23 | 964 | Tests 230, Server 71, AudioLab 1 | UserSession 103, HandsComponent 90, Arms 48, Transform 42, SavedItem 39, MapManager 27 and 25 more |
| LineFollower | H | OpenFPS.Common/LineFollower.cs:82 | 98 | Tests 25, Server 9 | DriverSteering 8 |
| RaceLine | H | OpenFPS.Common/RaceLine.cs:13 | 384 | Tests 113, Server 92, AudioLab 40, Common 19 | |
| ClientPhysicsSystem | H | OpenFPS.Client.Core/ClientPhysicsSystem.cs:13 | 183 | Client.Core 27, Tests 9, AudioLab 6 | LocalPlayerState 21, WorldSnapshot 15, EntitySnapshot 13, ClientInputUpdate 9, EntityDefinition 9, ColliderComponent 7 and 4 more |
| OtherBodies | H | OpenFPS.Client.Core/OtherBodies.cs:16 | 113 | Tests 48, Client.Core 11 | EntitySnapshot 25, StrideAccumulator 9, Transform 6, EntityType 5, EntityDefinition 5, Breathing (sound) 3 and 5 more |

Lines by group:

| Group | Types | Lines |
|---|---:|---:|
| P | 14 | 2,553 |
| PS | 10 | 4,685 |
| V | 7 | 245 |
| G | 9 | 2,638 |
| S | 15 | 1,843 |
| H | 14 | 8,801 |

References into what moves to Physics (P, PS, V), by project:

| Project | Refs | Files |
|---|---:|---:|
| OpenFPS.Tests | 3,088 | 122 |
| OpenFPS.AudioLab | 1,353 | 47 |
| OpenFPS.Sound | 807 | 29 |
| OpenFPS.Server | 535 | 42 |
| OpenFPS.Client.Core | 409 | 28 |
| OpenFPS.Common | 45 | 10 |
| OpenFPS.Client, OpenFPS.Client.Gtk | 6 each | 1 each |

Sound and the client's audio reading the mechanics, by type: `VehicleProfile` 208 + 100, `EngineProfile`
189 + 2, `Driveline` 136 + 29, `TyreProfile` 90 + 1, `Gearbox` 39 + 9, `WindField` 28 + 16, `WheelDynamics`
14 + 28, `WindWeather` 25 + 1, `TyreFriction` 18 + 2, `WindAir` 15 + 3, `VehicleSpec` 15, `WheelState` 0 + 15,
`ChassisSpec` 3 + 11, `BodyConstants` 10, `RoadSurfaces` 4 + 6, `AxleSpec` 5 + 3, `Air` 6, `TyreSize` 2 + 2,
`BrakeKind` 0 + 2, `PhysicsUtils` 0 + 2 (Sound + Client.Core audio).

Statics that can change in what moves: `PhysicsUtils`' five thread-static scratch lists
(`PhysicsUtils.cs:13-17`); tables and caches filled once (`RoadSurfaces.Table` and `ByName`,
`Chassis.cs:249, 260`; `MagicCurve.Cache`, `WheelDynamics.cs:21`; `ExternalBallistics.Mach`, `Cd`,
`_zeroCache`, `ExternalBallistics.cs:65, 75, 175`; `Ricochet._faces`, `Harmonics`, `Ricochet.cs:89, 309`;
`VehicleProfile._cache`, `Vehicles.cs:633`; `WindField.Eddies`, `Wind.cs:45`; `WindWeather.Default`,
`Wind.cs:242`); and in the stepper, `DrivingSystem._running` (per world) and `_mapId`
(`DrivingSystem.cs:95, 100`). None is written from outside its type.

### B. The crossings

All 62, in `tools/physics_boundary/physics_crossings.tsv` (from type, file, line, to type, its class, the
member named, the member it is named in). By file: `OpenFPS.Sound/VehicleSpec.cs` 28, `OpenFPS.Sound/Vehicles.cs`
15, `OpenFPS.Sound/ExternalBallistics.cs` 12, `OpenFPS.Common/SharedMovementEngine.cs` 5,
`OpenFPS.Sound/WheelDynamics.cs` 2.

### C. The presets' members by who reads them

- `VehicleProfile`, read by both: Body, ByName, DoorChime, DragArea, Engine, FrontAxleZ, Gearbox,
  HeightMetres, HornFor, LengthMetres, MassKg, Name, Presets, RearAxleZ, RollingResistance, Running,
  SourceLevelDb, TyreCount, Tyres, WidthMetres. By the sound only: AirSystem, CoolingFan, ElectricFan,
  EngineAtRear, EngineBay, EngineBayLeakage, EngineKey, ExhaustAxis, ExhaustHeight, ExhaustOffset,
  ExhaustOffsetX, ExhaustOffsetZ, ExhaustSlot, FanClutch, FanDriveRatio, FrontTapHeight, FrontTapZ,
  IntakeHeight, IntakeOffsetZ, PascalsAtFullScale, PeakHeadroomDb, Siren. (Some read by both are the sound's
  for the server's own reasons: `HornFor` and `DoorChime` are read by the server to emit signals, which is
  not mechanics; they stay with the sound half.)
- `EngineProfile`, read by both: IdleRpm, Name, PeakTorqueNm, PeakTorqueRpm, RedlineRpm. The other 79 by the
  sound only.
- `TyreProfile`, by the mechanics only: CorneringStiffness, CorneringStiffnessLoad, LateralCurvature,
  LateralShape, LoadSensitivity, LongitudinalCurvature, LongitudinalShape, SlipStiffness, SlipStiffnessLoad.
  By both: InflationKPa, PeakGripG, TreadDepthMm. By the sound only: ByName, Presets, RaceSlick, ReferenceDb,
  SportBikeRoad, SportsOnAsphalt, SquealDb, SquealHz, SquealQ, SurfaceRoughness, TreadBlocks, TruckOnAsphalt.
- `Gearbox`, by both: FinalDrive, Ratios, RpmFor, TopGear, UpshiftRpm, WheelRadiusMetres. By the sound only:
  CruiseUpshiftRpm, DownshiftRpm, LaunchRpm, ShiftSeconds, SixSpeedSports.
- `ChassisSpec`, by the mechanics only: the constructor, Ackermann, CentreOfGravityHeightMetres,
  DefaultTrackOverWidth, FrontRollStiffnessShare, FrontWeightShare, Groups, LockFromTurningCircle,
  MaxSteerAngleRad, YawInertiaIndex. By both: Axles, CentreOfGravityZ. By the sound only: Default, MainBrake,
  PlacedOn, SteeredTyres.

## 14. Stage 0 as built (2026-10-11): the guards and the Jolt trial

Built on main `13ae8b27`. No game code changed: the guards are tests in OpenFPS.Tests with their stored data in
`OpenFPS.Tests/PhysicsBoundary/`, and the instruments are in AudioLab. The walks, drives, traffic, trains and
ballistics are produced by one rig, `OpenFPS.AudioLab/Spikes/PhysicsReplays*.cs`, which the tests compile in as
they do `DistantUpdatesRig`, so the lab and the tests run the same code. All of it runs on GitHub Actions with
the rest of the suite; none of it needs FMOD, Steam Audio or Jolt.

### 14.1 The ratchet: `PhysicsBoundaryTests`

- `types.tsv` is the survey's sorting of every inventory type into P, PS, V and G (from
  `tools/physics_boundary/classify.py`, `RULES`; the server's `DrivingSystem` is left out, nothing in the
  sorted projects can reach it).
- `NoNewCrossings` binds the same compilation as `LibraryBoundaryTests` (Common, Client.Core, Geometry,
  Acoustics, Sound, Native, Audio) and counts, in the declarations of every P and V type, each name that binds
  to a repository type outside P, PS, V, G and OpenFPS.Geometry, keyed by the two types. Each count must equal
  its line in `allowed.tsv`. It finds what the survey found, line for line: 62 in five pairs
  (`VehicleChassisSpec` to `TunableAttribute` 28, `Gearbox` to `TunableAttribute` 15, `ExternalBallistics` to
  `WeaponDefinition` 12, `SharedMovementEngine` to `ColliderShape` 5, `WheelDynamics` to `RoadWaterLaw` 2).
- Keyed by type rather than file, so stage 1's moves need no change to it.
- `EverySortedTypeIsFound`: a renamed or moved type cannot drop out of the count unseen.
  `TheAllowanceIsNoMoreThanTheSurveyFound`: the sum never goes above 62.
- After stage 1 it gains the assembly test of section 9 (`OpenFPS.Physics` references the runtime and
  Geometry only).
- Cost: about 3 s.

### 14.2 The movement replay: `MovementReplayTests`

Nineteen walks (`PhysicsReplays.Walks`), each a script of keys from one spot:

| Walk | Map | What |
|---|---|---|
| `city_street_held`, `city_street_sprint` | city | W held, and a sprint, along the plaza from the spawn |
| `city_street_taps`, `city_strafe_taps` | city | twelve taps of W; taps of A, D and S (one tap is one tick, 15 cm) |
| `city_kerb` | city | off the 7 cm kerb onto Foundry Street and back up it |
| `city_jump` | city | a running jump, then a standing one |
| `city_doorway_lobby` | city | in through Brandt Court's front door, across the lobby, through the stairwell door (both opened at load) |
| `city_stairs_up`, `city_stairs_down` | city | Brandt Court's first flight, nineteen steps, both ways |
| `city_roof_fall` | city | off Brandt Court's west side at roof height, eighteen metres down |
| `city_parked_car` | city | standing on a parked car (a moving box) and walking off its end |
| `city_bus_side`, `city_two_cars` | city | into the side of a standing bus and along it; along two parked cars nose to tail |
| `magnolia_spawn_held`, `magnolia_spawn_taps` | Magnolia | held and tapped over the ground from the spawn |
| `magnolia_slope_up`, `magnolia_slope_down` | Magnolia | the steepest smooth ground near the spawn (7 %, found by `--physics-replay hills`), up held, down tapped then running |
| `magnolia_house`, `magnolia_barn` | Magnolia | about the house at 19617 and the barn at 19415 Turtle Dove Lane |

How a walk is taken:

- The server's side is `MovementSystem.Update` with a real session and queued inputs, the body made as a
  login makes it (a solid cylinder, indexed), the moving things filed again in the grid each tick as
  `Program.cs` does.
- The client's side is `ClientPhysicsSystem.Predict` over the client's world as a streamed client holds it
  standing at the start: the tiles `TileStreamer.Begin` sends there, and the moving things' definitions.
- Each tick the client starts from the server's state, as the reconciler replays from it, so the gap is what
  one step on each side makes of the same body.
- The ground memo ages as it would at 30 ticks a second, whatever the test machine's speed: it is forgotten
  when the game's memo would have aged past 150 ms. A tick that took the machine over 150 ms is detected and
  the walk retried.

What is stored and checked:

- `walks/NAME.tsv`: the server's body each tick (position to 10 µm, velocity, grounded) and the gap. Compared
  to 0.1 mm in position, 1 mm/s in velocity. Plain text, so a change in movement is a readable diff.
- Every walk is taken twice and must take the same track (no wall clock, no order dependence).
- The rig carries its own copy of `MovementSystem`'s ground, gather and context; it must agree with the real
  step on every tick, or the risks below would be measured on some other step. It does, on all 19.
- The gap is held to 1 mm. A walk with a known gap carries `KnownGapMm` and its reason; the test fails if the
  gap grows past it, and asks for it to be taken off once the gap is under 1 mm.
- `walks.tsv`: one line per walk with the three risks, compared too.
- The replay classes run in a collection of their own with parallelism off: `MovementSystem` keeps its
  gather's scratch lists in statics meant for the one tick thread, so two test classes stepping it at once
  share them.
- Cost: the four replay classes together (walks, drives, traffic, trains, ballistics) took 32 to 45 s here, each run twice.

### 14.3 The three parity risks of 3.7, measured

The walks, and `--physics-parity` over 4,000 standing points each on the city and on Magnolia (14.6):

1. **The moving things in the server's ground probe: a gap today.** On the parked car the server's floor is
   the car's roof and the client's is the road 1.5 m below; from the same state the client falls 11 mm a tick
   (39 mm on the first), on all 40 ticks the body is on the car. `city_parked_car` carries
   `KnownGapMm = 40`. Over the sweep, every point on a parked box differed (396 of 396 on the city, 400 of 400
   on Magnolia), and every one of the differences came from the moving things; one step from rest on a box
   parted the two sides on 324 of 400 points on Magnolia, by up to 3.5 m. No point on a floor of the map
   differed. In play the client is pulled back each round trip and falls again: a body standing on a car, a
   bus or anything else that moves jitters by a centimetre a tick (heard as steps and landings).
2. **The ground memo's stale answers: no gap in any walk.** The memo was used on 17 to 163 ticks a walk
   (standing, tapping, pressing into a bus), and its floor never differed from a fresh probe's by over 1 mm,
   because a body that moves under 5 cm in a tick is standing still or pressed against something, and the
   floor under it has not changed. The sweep shows where it could: a point within 5 cm of another has a floor
   over 1 mm different at 32 of 3,991 city points (kerbs, treads, slab edges; worst 1.42 m at a parapet) and
   308 of 2,899 on Magnolia (the terrain's slope; worst 0.27 m), and the step from that remembered floor is
   off by up to 0.34 m. To bite, a body must creep less than 5 cm a tick across such an edge, or the floor
   must move under a still body within 150 ms (a lift, a vehicle).
3. **The two gathers: no gap.** On `city_two_cars` the sets were the same boxes in another order on every
   tick (85 of 85), and in another order at 27 of 3,991 sweep points on the city; the step with either list was
   the same to the bit everywhere (0 of 3,991 and 0 of 2,899 over 1 mm). The deepest-contact tie the survey
   feared did not occur. The orders differ because the server reads the grid's cells and the client its
   snapshot's list.

Item 1 is the one to close in stage 3 (the one world view both sides fill); 2 and 3 are recorded. All three
were closed in stage 3 (17.3).

### 14.4 The driving, traffic and train replays: `DrivingReplayTests`, `RailReplayTests`

- Four drives through `DrivingSystem.Update` with a seated driver whose inputs go through `ApplyControls`, as
  `MovementSystem` hands a driver's packets on: `city_main_street` (crank, eight seconds' throttle, coast,
  brake to a stop, reverse), `city_turn` (away from a standstill and right across the Central Street junction
  at speed), `city_wall` (steered into the tunnel's west wall: the stop and the impact), `magnolia_hill` (up the
  7 % dirt slope, the pose pitching with it). Stored per tick in `drives/NAME.tsv`: position, heading, speed,
  steer, throttle, brake, the pose's quaternion, tyre demand, and each wheel's bytes as the wire carries them.
  A fresh `World` per class, so no `_running` state is carried in.
- Traffic: the city's `VehicleSystem` for 60 s on a freshly loaded map, every moving thing sampled once a
  second (188 movers: cars, buses, walkers, shuttles, aircraft), each with its wheels' bytes:
  `traffic.tsv.gz`, 11,232 rows.
- Trains: the city's `RailSystem` alone for 90 s, every source of every train once a second (24 movers):
  `rail.tsv.gz`, 2,160 rows.
- Each runs twice and must agree with itself before it is compared. Positions to 0.5 mm (drives) and 2 mm
  (movers), angles and speeds to 1e-3, the wheels' bytes to one step of their encoding.
- A mover is named by its ordinal among the movers (the `mover` column, from 1): by the second it was first
  sampled, then by the order the world made it in, which is the movers' spawn order. Until 2026-10-17 it was
  the entity id, which counts every entity made before it: Elm Park's fountain taps moved every id by five and
  rewrote both stores with nothing else changed (8e3bc00e). `ThingsAddedAheadOfTheTrafficLeaveItsTrackAlone` and
  `ThingsAddedAheadOfTheTrainsLeaveTheirTrackAlone` make five unrelated entities before the movers spawn and
  compare with the same stores.
- Traffic and trains load the city twice each, a second a load.

### 14.5 The ballistics table: `BallisticsTableTests`

`ExternalBallistics.Fly` for every weapon in `WeaponRegistry` (seven), six cases each: zeroed at 100 m on a
standard day, level, raised 5 and 30 degrees, zeroed in a 5 m/s crosswind, zeroed on a hot day at altitude
(35 C, 850 mb); at 50 m steps to 300 m for a pistol or shotgun round and 100 m steps to 1,000 m for a rifle's.
Stored in `ballistics.tsv` (326 rows): height and drift to 0.2 mm, time to 20 µs, speed to 2 cm/s. The m700
zeroed at 100 m is 14.78 m low at 1,000 m, 2.10 s out, at 307 m/s.

### 14.6 The parity harness: `--physics-parity`

`--physics-parity [map=city] [n=4000] [movers=30] [seed=1]`: standing points on floors near every kind of
solid (and one in ten on a parked box), and at each, every question a later stage moves asked of the old path
and the new (`Paths`: the server's ground probe, the client's, the server's step), every answer compared to the
bit. At stage 0 the new path is the old one and all three agree on every point, which proves the harness;
stages 1 and 2 put their moved code in the new column and must show none. The same points sweep the three
risks (14.3). Cost: 7 s on the city, about 20 s on Magnolia with its load.

### 14.7 Regenerating the stored data

The same rule as the sound library's (docs/SOUND_LIBRARY_BOUNDARY.md 13.4): the stored tracks, tables and
allowance change only in the commit that changes the physics or the boundary on purpose, and that commit says
why. A move, a split, a constant made one: none may change any of them, except stage 2's one gravity, which
regenerates them in its own commit.

| Guard | When it changes | How |
|---|---|---|
| `allowed.tsv` | a crossing fixed: lower it | `OPENFPS_BOUNDARY_WRITE=1` with the filter `PhysicsBoundaryTests` (only lowers) |
| `types.tsv` | a type renamed, or sorted into another group | by hand, with `classify.py` |
| `walks/`, `walks.tsv`, `drives/`, `traffic.tsv.gz`, `rail.tsv.gz`, `ballistics.tsv`, `ricochet.tsv` | movement, driving, traffic, trains, ballistics or ricochets changed on purpose | `OPENFPS_PHYSICS_WRITE=1` with the filters `MovementReplayTests`, `DrivingReplayTests`, `RailReplayTests`, `BallisticsTableTests`, `RicochetTableTests` (16.5) |
| a walk's `KnownGapMm` | a parity risk fixed | lower it, or take it off below 1 mm |

`--physics-replay [walks|drives|traffic|rail|ballistics|ricochet|all] [name=] [track]` prints what each guard stores
without writing it; `hills map=` finds the steepest smooth ground on a map.

The tracks were written on this machine (glibc 2.43). Each store says which maths it was made on, and another
machine compares by the rule for other maths (14.9).

### 14.8 The Jolt trial: `--jolt-trial`

JoltPhysicsSharp 2.22.0 (2026-07-13; 2.23.0 of 2026-10-05 was under two weeks old), in AudioLab only.
Licence MIT, confirmed in the package (`<license type="expression">MIT</license>`); its native package,
JoltPhysics.Native 1.1.0, carries `LICENSE.MIT.txt` (Jolt Physics, Jorrit Rouwe). Both packages set
`requireLicenseAcceptance`; restore accepted it without a prompt.

**It runs on this machine's Linux x64.** The native library is `libjoltc.so` (2.0 MB,
`runtimes/linux-x64/native/`, needing only libstdc++, libm, libgcc_s and libc); `joltc.dll` for Windows x64 and
ARM64, and builds for Linux ARM64, macOS and Android, in the same package. It would ship through
`OpenFPS.Native` as libfmod and libphonon do. Initialising Jolt costs 2 MB.

Our geometry reaches it unchanged:

- One city tile (the 250 m square about the spawn cut from the city's 13 static pieces, every triangle that
  reaches into it): 29,490 triangles as one mesh shape in 11 to 19 ms, 5.8 MB.
- The whole city as one mesh: 71,100 triangles in 25 ms, 11 MB.
- Every building and box on Magnolia as one mesh: 393,382 triangles in 0.17 to 0.25 s, 77 MB (vertices
  unshared, three a triangle; sharing them would cut it). No mesh was too big for one shape.
- 64 balls dropped on the city tile's mesh all came to rest on our own floor there (`FloorAt`), 0.0 mm off.
- Magnolia's ground at the spawn, 126 by 126 posts 2 m apart, as a height field in 1 to 2 ms: its posts are
  within 3.6 mm of ours (Jolt stores samples in 8 bits a block), and 62 of 64 balls came to rest on our terrain
  to 2 cm, the other two 2 cm and 15 cm off at a cell carved under a building's slab or the tile's edge (Jolt is
  given no holes).
- Units and axes: metres, y up, and the same right-handed maths and anticlockwise front faces as our
  triangles (`Normal = E1 x E2`), so +X east, +Y up, +Z north go in as they are, with no mirror (Steam Audio
  needed one, `Phonon.World`). Gravity is set per `PhysicsSystem`, which fits gravity as a property of the
  world (9.80665 here).

Measured, single-threaded (no worker threads, as the server's tick thread would run it), pinned to the
lab's cores:

| Scene, at 120 Hz | Step |
|---|---|
| the city tile, no bodies | 0.002 ms |
| 50 bodies (boxes and balls dropped from 2 to 12 m) | 0.08 ms while falling, 0.02 to 0.09 ms after; all asleep by 8 s |
| 500 bodies | 0.21 to 0.22 ms mean while falling (p95 0.31 ms, worst 0.7 to 1.3 ms), 0.16 ms after (worst 2.8 to 3.4 ms); 129 still awake at 8 s; 5.6 to 6.1 MB |
| the same with three worker threads | 500 bodies 0.24 ms falling, 0.13 ms after: no faster at this size |

Four steps a server tick for 500 bodies is under 1 ms of the 33 ms tick.

- **Ten 0.5 m boxes stacked** settle and all sleep: after 10 s the top box's centre is at 4.7473 m (4.75 exactly
  touching; 2.7 mm of penetration over ten contacts), the most any drifted sideways 11 mm.
- **A bullet-sized sphere at a 10 cm wall** (7.8 mm across, from 0.3 m, gravity off): at 800 m/s, 6.7 m a step,
  discrete goes through and linear cast stops it; at 100 m/s, 0.83 m a step, the same; a 6 cm stone at 15 m/s
  is stopped either way. Jolt clamps a body to 500 m/s unless `MaxLinearVelocity` is raised. Our bullets stay
  `ExternalBallistics` (the decision), so this is for thrown and knocked things.
- **Soft bodies:** a soft ball 1 m across (266 vertices, 2 kPa) dropped from 1 m rests on the ground standing
  1.055 m tall and 1.047 m wide; a 2 m cloth (441 vertices) dropped on a 1 m table 0.8 m high drapes over it
  to 3.7 cm off the floor. The two together step in 0.15 to 0.47 ms mean (worst 1.8 to 9.9 ms, the first
  contacts).

Against Jolt, or to watch:

- **The binding has bugs.** In 2.22.0 `BodyCreationSettings.MotionQuality`'s setter passes the enum by
  reference to a C function that takes it by value: every body made with it got quality 244, read back, and
  continuous collision silently did nothing. The body interface's `SetMotionQuality` works. Our own types over
  it (the decision) are where such things are worked round; each binding call wants a test that reads back
  what it set.
- **A second copy of the world.** Every tile's triangles are handed over again (and the place's 393,000
  triangles took 77 MB as built here); door leaves and streamed tiles must be kept in step, as for Steam Audio.
- **Cross-machine determinism is not checked.** Jolt has a cross-platform deterministic build option; whether
  the NuGet's native build has it was not looked at. Bodies are not predicted on the client (5.4), so only
  run-to-run repeatability on the server matters, and that was not measured either.
- **The worst steps** (3.4 ms with 500 bodies, 9.9 ms for the first soft contacts) are single steps, not
  sustained, but four a tick would take a 33 ms tick past a frame's worth now and then.
- Nothing found conflicts with our geometry: no mesh too big, no axis or winding change, metres throughout.

### 14.9 Other machines: the maths line, the drift and the slip

GitHub's runner parted the traffic from its stored copy twice on 2026-10-11, with no physics changed: a heading
of pi against -pi (now compared round the circle), then a Twin-turbo Cummins 6 at second 57, z 138.089 against
138.087 stored, just past the 2 mm allowed. Its libm and CPU are not this machine's, and a minute of
integration carries the difference. The physics stores now do what the emitter-stream replay does
(docs/SOUND_LIBRARY_BOUNDARY.md 13.3):

- **The maths line.** Every store's first line is `# maths <fingerprint>` (`CrossMachine.MathsFingerprint`):
  the sound guards' libm probe (`RenderFingerprintTests.MathsProbe`: the bits of every libm function the models
  call, and the vector width), the instruction sets the JIT may use for the vector types (AVX-512, AVX2, FMA),
  and the bits of the `System.Numerics` operations the steps call (normalise, transform by a quaternion,
  slerp, cross, dot, length). Here it is `8;e39fea91ef91332c21b478ff;avx512+fma+v512;7ae9ca4cf97a9f93`.
  Adding the line changed no row of any store. On GitHub the libm probe already differs (the emitter streams
  say so in shard 5).
- **The same maths: as before.** Positions to 0.1 mm (walks), 0.5 mm (drives) and 2 mm (movers), the rest as
  in 14.2 to 14.5. A refactor that changes nothing changes no row past float rounding.
- **Other maths: the drift and the slip** (`CrossMachine`, one rule per store in `PhysicsReplayTests.cs`).
  `OPENFPS_PHYSICS_FOREIGN=1` compares as other maths would, to see the rule here.

How the two machines part, measured. A minute of traffic and a minute and a half of trains were run with every
tick's step rounded a float unit longer or shorter at random (`PhysicsCrossMachineTests`), rounding everywhere
on every tick, a harder push than a different libm:

| Store | Seconds | Worst drift, rounded every tick | GitHub |
|---|---:|---|---|
| traffic, 188 movers | 60 | 1 mm (one printed step) in position, 1e-4 rad, 1 mm/s, one wheel step | 1 to 3 mm at 57 s, 1e-4 rad |
| trains, 24 sources | 90 | 1 mm, 1e-4 rad | within 2 mm |
| four drives | 8 to 17 | 0.1 mm (one printed step), 1e-4 rad | within 0.5 mm |

The steps are contractive: drivers hold their lines, so rounding does not grow; it stays at the printed
resolution. The one thing that did grow was a decision. One walker on Foundry Street started a tick later and
stood 46 mm behind (one tick at 1.4 m/s) for three seconds, then caught up. A threshold (a start, a stop, a
gear, a give way) crossed a tick early or late moves a body along its own path by its speed times the ticks.

So the rule for other maths has two parts:

- **Drift**, on every row: the same-maths tolerance plus, per simulated second, 1 mm of position, 1 mm/s of
  speed, 1e-4 rad of heading, and a wheel step a minute. That is twenty times GitHub's worst position drift
  (about 0.05 mm/s) and fifty times its heading drift. At the end of the minute a car may be 62 mm off; a lane
  is 3.5 m.
- **Slip**, for a row past its drift: it passes only if it is where the body would be two ticks along or back
  its own path (twice the slip seen). Along its stored heading: drift plus speed times 2/30 s (1.1 m for the
  fastest car, 16 m/s). Across it: drift plus what a slip on the tightest turn (5 m) puts off the tangent,
  under 0.12 m. Height: drift plus the vertical speed (walks) or the speed (vehicles) times the slip. Speed:
  plus 10 m/s² times the slip (0.67 m/s). Heading: plus 1.5 rad/s times the slip. On a slipped row the
  wheels, controls, pose, grounded flag and gap are not compared: a tick turns a slip ratio from nothing to a
  skid. A row whose wheels or controls are past their drift while the body is where it was stored fails.
- A flight has no decisions, so the ballistics table has drift only, growing with the time of flight (1 mm of
  height and drift, 10 µs and 1 cm/s a second). `walks.tsv`, the risk counts, allows a count to move by two
  and a worst case by half a millimetre.

What it still catches, each a test in `PhysicsCrossMachineTests` on the stored traffic: a car in the next lane
(3.5 m across), half a lane over (1 m across, against a bound of 0.1 m), a car that stops (10.5 m/s off in the
next second), its wheels changed where the car is the same, and a walk a stair tread lower; and it passes a car
a tick along its way with a skid begun early, and a minute of drift at half the bound. The rounded-every-tick
traffic must pass it on every run (4 rows passed as slips here). Two deliberate changes to `VehicleSystem`,
tried with `OPENFPS_PHYSICS_FOREIGN=1` and reverted: one car's lane offset by 1 m failed at second 1 ("0.996 m
across its path, past 0.0314"); every routed car's top speed 3 % lower failed at second 2 ("0.829 m along its
path, past 0.541").

The movement walks' 1 mm gap between the server and the client is unaffected: both sides run in one process
on one machine, and the gap is checked on every run whatever the store's maths.

Regenerating on another machine writes that machine's maths line, and then this machine compares by the rule
for other maths until it is regenerated here.

Cost: `PhysicsCrossMachineTests` about 6 s, nearly all of it the rounded minute of traffic.

## 15. Stage 1 as built (2026-10-12): the project, the crossings, the moves

Made on Windows and sent back as patches, on main `91aee50e`. Nothing a player sees or hears changes: every
number is where it was, and the guards pass unregenerated.

### 15.1 Two projects

- **`OpenFPS.Physics`** references `OpenFPS.Geometry` and `OpenFPS.Schema`, and nothing else of ours.
  `OpenFPS.Sound` and `OpenFPS.Common` reference it; the server, the client, the lab and the tests reach it
  through them. Namespaces are the ones the files had.
- **`OpenFPS.Schema`** (decision 7) is the editor's attribute alone, `TunableAttribute`, in the namespace it
  had (`OpenFPS.Common.Editing`). It references nothing. The field descriptors and the model kinds that read
  the attribute stay in `OpenFPS.Sound/Editing`.

### 15.2 The four crossings

| Crossing | Refs | What was done |
|---|---:|---|
| `SharedMovementEngine` to `ColliderShape` | 5 | the enum and its `IsRound` are `OpenFPS.Geometry/ColliderShape.cs`, namespace unchanged |
| `Gearbox` and `VehicleChassisSpec` to `TunableAttribute` | 43 | the attribute is `OpenFPS.Schema/Tunable.cs` |
| `ExternalBallistics` to `WeaponDefinition` | 12 | the flight takes a `Projectile` (muzzle speed, G7 coefficient, mass, diameter), which `WeaponDefinition.Projectile` makes; the torso's width is `BodyConstants.TorsoWidth` |
| `WheelDynamics` to `RoadWaterLaw` | 2 | the wet road's grip (`RoadTexture`, the surfaces' table, `HoldsMm`, `AquaplaningKmh`, `GripFactor`) is `RoadGripLaw` in `OpenFPS.Physics/RoadGrip.cs`; the water's own laws and the squeal stay in the sound's `RoadWaterLaw` |

Each is its own commit, and the physics ratchet's allowance went 62, 57, 14, 2, 0.

### 15.3 What moved

Whole, with `git mv`: `BodyConstants.cs`, `Chassis.cs`, `RunningGear.cs`, `WheelState.cs`,
`ExternalBallistics.cs`, `Wind.cs`, `WindModel.cs` (from `OpenFPS.Sound`) and `SharedMovementEngine.cs` (from
`OpenFPS.Common`). `Gearbox` out of `Vehicles.cs` into `OpenFPS.Physics/Gearbox.cs`.

Two small seams let two of them move whole, with no number changed:

- **`Chassis.cs`** named the sound's preset in two methods. `ChassisSpec.PlacedOn` takes the two axle
  positions and `ChassisSpec.Default` the tyre count, width and mass; `VehicleProfile.Running`, their one
  caller, hands them over.
- **`SharedMovementEngine.cs`** read four of the game's constants. `PlayerRadius`, `StepHeight`,
  `CollisionSearchRadius` and `DefaultGroundCheckLimit` are `BodyConstants`' now, and `PhysicsConstants` reads
  them from there, as it already read the walk, the run and gravity.

### 15.4 Not moved: `WheelDynamics.cs`

(Moved since, with the tyre's split: 16.1.)

Section 7 lists it to move whole. It cannot yet: it holds a `TyreProfile`, reads `TyreFriction.G` and
`TyreFriction.SquealOnset`, and is made from a `VehicleProfile`, three types that stage 2 splits between the
physics and the sound (4.2). It stays in `OpenFPS.Sound` until that split, `MagicCurve` with it, and reads the
running gear and the grip law from the physics. Its crossing (the road water) is fixed.

### 15.5 The guards

- `PhysicsBoundaryTests.NoNewCrossings`: the allowance is empty. A type in `OpenFPS.Physics` or
  `OpenFPS.Schema` counts as the physics' own, as one in `OpenFPS.Geometry` did. `Projectile`, `RoadGripLaw`
  and `RoadTexture` are on the list of sorted types (`types.tsv`, `tools/physics_boundary/classify.py`).
- `PhysicsBoundaryTests.PhysicsReferencesOnlyGeometry` (section 9): the assembly references the runtime,
  `OpenFPS.Geometry` and `OpenFPS.Schema`.
- `PhysicsBoundaryTests.TheSoundNeverStepsThePhysics` (section 9): nothing in `OpenFPS.Sound` names a stepper.
  One stepper today, `SharedMovementEngine`; a physics world and a vehicle step join the list when they exist.
- The library's ratchet sorts both new projects (`LibraryBoundaryTests.SortedProjects`, `files.tsv`,
  `tools/sound_boundary/classify.py`), lets the sound reference them, and holds that `OpenFPS.Schema`
  references nothing. `Components.cs` is a host file now: its one library type left it.

### 15.6 The wire hash and the door fingerprint

- `WireContract.Hash` covers `OpenFPS.Physics` and `OpenFPS.Schema` (`OpenFPS.Common.csproj`,
  `WireLibrarySource`): `WheelState`, `WindAir` and `BulletState` are on the wire. It changes, as files it
  covers moved (812896a959fb at `91aee50e`, 23112534dcd8 after). Nothing sent changed. A client and a server from either
  side of this refuse each other at login.
- `DoorModelFingerprint` is unchanged (ab2b953cc671): it lists no file that moved.

## 16. Stage 2 as it is built

Stage 2 comes in pieces, each sent as it is finished. Each says what it changed and what is left.

### 16.1 The tyre (2026-10-12)

Made on Windows and sent back as a patch, on main `1df7f8d8`. Nothing a player sees or hears changes: every
number is where it was, and the guards pass unregenerated.

- **Two halves joined by the preset's id.** A tyre's mechanics are `TyreMechanics` in
  `OpenFPS.Physics/TyreGrip.cs`: its peak grip, the nine Magic Formula numbers, its inflation pressure and its
  tread depth, with a preset under each id the sound's `TyreProfile.Presets` has (`sports_asphalt`,
  `race_slick`, `truck_asphalt`). The sound's half keeps its name. `TyreProfile.Mechanics` is its physics
  half, and a preset of the sound's names the mechanics of the same id.
- **One place for each number, one shape for whoever stores it.** The twelve mechanical members are still
  members of `TyreProfile`, where they were, with what the editor says of each; each reads and writes
  `Mechanics`. `Mechanics` itself is not stored or listed (`[JsonIgnore]`, which the editor's reader also
  skips). So a vehicle saved before this reads back the same, the editor's list of a tyre's fields is the
  same eighteen in the same order, and a parts list's tyre settings assemble as before. When the Models
  catalogue takes the two halves over (docs/ENGINE_PACKAGES.md, stage 2), it finds them under one id and
  renames nothing.
- **The friction circle is the physics'.** `TyreGrip` holds `G`, `Demand` and `PatchSlidesFrom` (0.78 of
  capacity, where the contact patch begins to slide). The sound's `TyreFriction` keeps the squeal: its onset
  is `TyreGrip.PatchSlidesFrom`, one number, and the amounts, the pitch and the shift chirp are as they were.
- **A vehicle's physics half begins:** `VehicleMechanics` (`OpenFPS.Physics/VehicleMechanics.cs`) is its
  running gear with every axle placed, its tyres' mechanics and its mass, and `VehicleProfile.Mechanics`
  makes one. The rest of the vehicle's mechanical members (drag area, rolling resistance, the gearbox, the
  engine's torque) join it as the vehicle preset is split.
- **`WheelDynamics.cs` moved** to `OpenFPS.Physics`, `MagicCurve` with it (stage 1 could not move it:
  15.4). It is made from a `VehicleMechanics` and holds a `TyreMechanics`. The 32 places that made one from a
  `VehicleProfile` make it from the vehicle's `Mechanics`.
- **The ratchet.** `TyreFriction` and `TyreProfile` are the sound's alone now, so they are off the list of
  types the physics may name; `TyreGrip`, `TyreMechanics` and `VehicleMechanics` are on it. The allowance
  stays empty.
- **Tests** (`PresetHalvesTests`): the two halves under one id; each mechanical member of the sound's half
  is its mechanics' and keeps its editor's attribute; the presets' numbers are what they were; a tyre is
  stored and edited in the shape it had; a vehicle's wheels are made from its mechanics.
- **The wire hash** changes, as files it covers changed and one moved (6670f1e3b2c1 at `1df7f8d8`,
  8244346e803c after). Nothing sent changed. `DoorModelFingerprint` is unchanged (ab2b953cc671).
- **Left of stage 2** when the tyre was sent: `VehicleProfile`, `EngineProfile` and `VehicleSpec` as two
  halves, the same way; `Ricochet`, `PhysicsUtils` and the rest of `PhysicsConstants` split as in 4.2; one
  constant for each law (gravity, air density, rolling resistance and drag, brakes); `WindModel` folded into
  `WindField`.

### 16.2 The vehicle (2026-10-12)

Made on Windows and sent back as a patch, on the tyre's patches (16.1) on main `936576a4`. Nothing a player
sees or hears changes: all 45 vehicles' numbers, written out before and after, are the same byte for byte,
and the guards pass unregenerated.

- **The vehicle's mechanical numbers are its physics half's.** `VehicleMechanics`
  (`OpenFPS.Physics/VehicleMechanics.cs`) holds the mass, the drag area, the rolling resistance, where the two
  axles are, the body's length, width and height, the tyre count, the running gear (or none, for the one the
  numbers imply), the gearbox and the tyres' mechanics; `Running`, the running gear with every axle placed, is
  worked out there. They were members of `VehicleProfile`.
- **The sound's half keeps its name and its members.** `VehicleProfile.Mechanics` is the physics half, held,
  not made each time it is asked for. The eleven mechanical members of `VehicleProfile` read and write it,
  so the 45 presets, the parts lists' assembly and every reader are as they were. Its tyres are both halves'
  at once: giving a vehicle tyres gives its mechanics those tyres' mechanics, the same object.
- **Not stored, so no shape to keep.** A `VehicleProfile` is never written to disk: an edited vehicle is
  stored as a `VehicleSpec`, which builds one. `VehicleSpec` and its `VehicleChassisSpec` are as they were
  (see "left", below).
- **Tests** (`PresetHalvesTests`): each mechanical member of the sound's half is its mechanics' and moves
  nothing else; a vehicle's tyres and gearbox are its mechanics' too, for every vehicle the catalogue knows
  and for one given other tyres; a wheel model made from the half has that grip.
- **The wire hash** changes (8244346e803c after the tyre, ce76d41bd048 after this). Nothing sent changed.
  `DoorModelFingerprint` is unchanged (ab2b953cc671).
- **Left of stage 2** when the vehicle was sent:
  - `EngineProfile` as two halves: the mechanics read its idle, its redline and its peak torque with its
    rpm. `VehicleMechanics` gets the engine's half then. (Built: 16.3.)
  - `VehicleSpec`: its `VehicleChassisSpec` is listed to move whole (4.2), but it is the shape an edited
    vehicle is stored in and it carries one number of the sound's (`SourceLevelDb`). It goes with the editor's
    model to the catalogue (docs/ENGINE_PACKAGES.md, stage 2) unless that number leaves it first.
  - `Ricochet`, `PhysicsUtils` and the rest of `PhysicsConstants` split as in 4.2.
  - One constant for each law (gravity, air density, rolling resistance and drag, brakes); `WindModel` folded
    into `WindField`. These change numbers.

### 16.3 The engine (2026-10-12)

Made on Windows and sent back as a patch, on main `9a595473` (which has the tyre and the vehicle, 16.1 and
16.2). Nothing a player sees or hears changes: all 48 engines and all 45 vehicles, written out before
and after, are the same byte for byte, and the guards pass unregenerated.

- **The four numbers that move a car are the engine's physics half.** `EngineMechanics`
  (`OpenFPS.Physics/EngineMechanics.cs`) holds where the engine idles, how far it revs, the most torque it
  makes and the speed it makes it at: the four of its 87 members that anything stepping a car reads (4.4;
  the server's `DrivingSystem`). Everything else of an engine is its sound.
- **The sound's half keeps its name, its members and its stored shape.** `EngineProfile.Mechanics` is the
  physics half, held in the record. `IdleRpm`, `RedlineRpm`, `PeakTorqueNm` and `PeakTorqueRpm` are still
  members of `EngineProfile` where they were, the first two still required, each with what the editor says
  of it; each reads and writes `Mechanics`, which is not stored or listed (`[JsonIgnore]`). An engine is
  stored as an `EngineProfile`, so this matters: an engine saved before reads back the same, with its keys
  in the order they had.
- **A vehicle's mechanics have their engine's.** `VehicleMechanics.Engine` is the engine's physics half, the
  same object the vehicle's engine holds; a vehicle given another engine has that engine's. With the tyres'
  mechanics, the gearbox and the vehicle's own numbers, a car's physics half is now whole for what steps it
  today.
- **Not moved: the engine's inertia and friction** (`InertiaKgM2`, `FrictionNm`, `FrictionNmPerKrpm`).
  Only the sound's own engine reads them (4.4). They join the mechanics when a car's drivetrain is stepped
  from the engine's own torque (stage 6).
- **The ratchet:** `EngineMechanics` is on the list of the physics' types; `EngineProfile` stays "to be
  split" on it while those three numbers are the sound's. The allowance stays empty.
- **Tests** (`PresetHalvesTests`): each of the four is its mechanics' for every engine and keeps its
  editor's attribute; an engine is stored and edited in the shape it had; a vehicle's engine is its
  mechanics' too.
- **The wire hash** changes (3c2387e63af0 at `9a595473`, 7ada58fcb510 after). Nothing sent changed.
  `DoorModelFingerprint` is unchanged (ab2b953cc671).
- **Left of stage 2:** `VehicleSpec`'s `VehicleChassisSpec` (it goes with the editor's model, 16.2);
  `Ricochet`, `PhysicsUtils` and the rest of `PhysicsConstants` split as in 4.2; one constant for each law
  (gravity, air density, rolling resistance and drag, brakes) and `WindModel` folded into `WindField`, which
  change numbers. The presets' members that forward to their halves go when the Models catalogue hands out
  the halves by id (docs/ENGINE_PACKAGES.md, stage 2).

### 16.4 The ground probes and the body's constants (2026-10-12)

Made on Windows and sent back as a patch, on main `e47be9ac`. Nothing a player sees or hears changes: every
number is what it was, and the guards pass unregenerated.

- **The question is the physics'.** `Footing` (`OpenFPS.Physics/Footing.cs`) asks a triangle world where the
  floor is under a body (`Ground`: five points across its footprint, the highest top within a step of its
  feet) and where its foot goes down (`FootOnFloor`, moved whole with its tolerance). It reads the body's
  radius and step from `BodyConstants` and nothing of the game.
- **The game keeps the adapters.** `PhysicsUtils` (Common) still has the server's probe (`World`,
  `SpatialGrid<Entity>`) and a client's (`WorldSnapshot`), each with its own filter and the solids its
  triangle world does not hold: what moves on the server, the unindexed statics on a client, and the box
  path where there is no triangle world. Where they asked the triangle world themselves they ask `Footing`.
  The two things in which they still differ (3.7: the server counts what moves; the server remembers) are as
  they were.
- **The step is one number.** The two local 0.4s in `PhysicsUtils` are `BodyConstants.StepHeight`.
- **The body's numbers are `BodyConstants`'.** Its box, what it is made of, its mass, its pace with a load,
  `FootSpeed`, its jump and how fast it turns joined its radius, height, walk, run, step and gravity there.
  `PhysicsConstants` (Common) keeps every name, each reading `BodyConstants`, for the 1,100 places that ask
  the game; what is its own is the game's reach and bounds (`InteractionRange`, `PickUpReach`,
  `MapMinimumY`), the tick and the input limits.
- **The ratchet:** `Footing` is on the list of the physics' types. `PhysicsUtils` and `PhysicsConstants`
  are the game's now and off it, as `TyreFriction` went off it when the sound kept it. The allowance stays
  empty.
- **Tests** (`GeometryStage2Tests`): the floor under a body is within a step of its feet, by the body's own
  step and radius; the body's numbers are the physics' and the game reads them there, each what it was.
- **The wire hash** changes (46bf531b6e44 at `e47be9ac`, 7cd68fbff151 after). Nothing sent changed.
  `DoorModelFingerprint` is unchanged (cfb37eeb081b).
- **Left of stage 2:** `Ricochet` (its bounce reads a face from the material table, which is in Acoustics
  until package stage 1 makes Materials: it follows that stage; built: 16.5); `VehicleSpec`'s `VehicleChassisSpec` (16.2);
  one constant for each law (gravity, air density, rolling resistance and drag, brakes) and `WindModel`
  folded into `WindField`, which change numbers.

### 16.5 The ricochet (2026-10-16)

Made on Linux, on main `d0116bb5` (which has package stage 1's Materials). Nothing a player sees or hears
changes: every round's bounce and flight, stored before the move, is the same to the last digit, and the
guards pass unregenerated.

- **The bounce and the tumbling flight are the physics'.** `RicochetLaw` (`OpenFPS.Physics/RicochetLaw.cs`)
  says whether a round skips off a face (`TryFace`, `CriticalRadians`, `TryBounce`), how it leaves and what it
  is afterwards (`Outcome`), and how the tumbling slug flies (`TumblingDrag`, `Acceleration`, `Advance`).
  `Slug`, what a round is in flight, is beside it. They were cut whole, line for line, out of the sound's
  `Ricochet.cs`, with the parts of its comment that describe them. The faces are the material table's
  (`AcousticRegistry`, `RicochetFace`), in `OpenFPS.Materials` since package stage 1, which the physics may
  reference.
- **The sound's half keeps its name.** `Ricochet` is the whine: its key, its render, the sounds the server
  sends, and its own line of the slug's flight (in still air and without gravity, all the whine needs), with
  the tumble's relaxation and autorotation (`TipSpeedRatio`, `AutorotationRadPerSec`), which only the whine
  reads. The line reads `RicochetLaw.TumblingDrag`.
- **The weapon makes the slug.** `Slug.Of(WeaponDefinition)` is `WeaponDefinition.Slug`, as `Projectile` is
  (15.2): the physics does not know the weapon. Its lines are as they were, the 9 mm 124-grain round's sizes
  where a weapon gives none.
- **Callers follow:** the server's `CombatService` (the bounce, and `Fly` for a tumbling slug),
  `BulletRicochetTests`, `MaterialStrikeTests` and the lab's `--bullet-round2`.
- **Where it reads gravity and the air,** unchanged for the piece that makes one gravity and one air
  everywhere: `RicochetLaw.Acceleration` falls at `ExternalBallistics.Gravity` (9.80665 m/s²) and drags with
  `Air.Density` (from the air's temperature and pressure, `ExternalBallistics.cs`); `CriticalRadians` takes
  water as 1,000 kg/m³ for Birkhoff's angle (`slug.Density / 1000f`). The whine's line drags with
  `Air.Density` and has no gravity.
- **A new guard: the ricochet table** (`RicochetTableTests`, `ricochet.tsv`, `--physics-replay ricochet`).
  Every weapon's round at its muzzle speed onto one material of each face the table holds (nine: Aluminium for
  the metals, Asphalt, Brick, Clay, Concrete, Granite, Gravel, Tile, Water), at 0.3, 0.9 and 1.0 of the
  critical angle with three dice, on a tilted face from an oblique heading: whether it skips, its velocity
  out, the slug it leaves as, the energy dumped, the graze and the share kept, then half a second of
  tumbling flight through a standard day in a 2 m/s wind. 567 strikes, 441 ricochets. Stored on the code
  before the move, in a commit of its own. On the same maths no digit may differ; on other maths a few
  units in the last place stored of the bounce, and 0.1 mm of where the slug is. Proven by breaking each
  part: the share of speed lost drawn from 0.8 to 1.21 instead of 1.2 (the bounce), gravity 9.81 for
  9.80665 in the flight (0.25 mm; failed on the same maths and with `OPENFPS_PHYSICS_FOREIGN=1`), and a
  weapon's slug 0.1 % longer (the seam; failed as other maths).
- **The ratchet:** `RicochetLaw` (P) and `Slug` (V) are on the list of the physics' types; `Ricochet` is
  the sound's (S) and off it, as `TyreFriction` went. The allowance stays empty. The library's and the
  packages' `files.tsv` have the new file, as the surveys write them; no crossing came or went (the library's
  allowance 358, the packages' 1,289, before and after).
- **The wire hash** changes (ab1cd0862ca3 at `d0116bb5`, 8ecbf9e9f48c after). Nothing sent changed.
  `DoorModelFingerprint` is unchanged (cfb37eeb081b).
- **Left of stage 2:** `VehicleSpec`'s `VehicleChassisSpec` (16.2); one constant for each law (gravity, air
  density, rolling resistance and drag, brakes) and `WindModel` folded into `WindField`, which change
  numbers.

### 16.6 One gravity and one air (2026-10-16)

Made on Linux, on main `bdb1ac53`, in five commits: the one gravity, the map's gravity, the one air, then
the stored data for each. These change numbers, as the plan said they would (decision 5): the tracks and
fingerprints are regenerated in commits of their own, and nothing heard moves by more than 0.16 dB in an
octave band, most of it by a few hundredths, but where landings re-roll.

- **One gravity: `Earth.StandardGravity`** (`OpenFPS.Physics/Earth.cs`), 9.80665 m/s². It was written 44
  times in the game's code, 40 as 9.81 (the walk, traffic's brakes and race lines, the sound's car, the
  doors' bolts and latches, glass, water, fire, rain, debris, an aircraft's landing gear) and 4 as 9.80665
  (the tyres, the bullets, a struck thing's weight, an aircraft's taxi turn), and 6 more times in the lab.
  Every one reads it. `PhysicsConstants.Gravity`, `WindWaves.Gravity`, `Hydraulics.Gravity` and the door
  models' `G` are names for it; `BodyConstants.Gravity` went (how fast things fall is not the body's number),
  and `TyreGrip.G`, `WheelDynamics.G` and `ExternalBallistics.Gravity` with the map's gravity (below).
- **The map's gravity** (Cody, 2026-10-11: "adjusting the gravity as a property of the world will effect
  everything on the world"). A map's `Gravity` (its file's, carried in its `ZoneComponent`, standard unless the
  file says otherwise) was read by the walk alone. `PhysicsConstants.GravityOf(world)` says it, and on the
  server everything that falls, rolls or flies reads it: a dropped thing and a shot body land at sqrt(2 g h)
  in it (`HandsService`, `CombatService.BodyFall`); bullets and tumbling slugs fall at it
  (`ExternalBallistics` and `RicochetLaw` take it, standard by default; `ExternalBallistics.Gravity` went),
  and so does the aim assist's flight; a driven car's tyres, rolling resistance and wheels stand in it
  (`WheelDynamics.Gravity` replaced the constant `G`; `TyreGrip.G` went and `TyreGrip.Demand` takes it);
  traffic carries its map's on every vehicle (hard-brake limits, banked corners, wheels, the cornering its
  tyres allow), and `RaceLine` works a bend's sqrt(mu g R) at the gravity it is given, for traffic and the
  trains. Not the map's: the client's driving aids and cue planner, and the sounds' own mechanisms (a bolt
  falling in a door, a shard's flight, a jet of water), which read the standard as the plan says (stage 2:
  "the sound's own audio-rate constants read the shared gravity"). Every map is standard, so this moved
  nothing; `MapGravityTests` tries the Moon's 1.62 m/s².
- **One air: `Air`, from its temperature and pressure.** Air's density was written 1.225 (the server's car,
  the sound's car, two key fallbacks), 1.21 (walls, rain, doors), 1.2 (bullet strikes, glass, exhaust,
  intake, jet noise, the hob, the bell, surf, fire's plume, a cabin's wind) and as rho c, 413 and 415
  (falling water, surf, a car's panels and windows); the bullets alone worked it out. `Air` moved from
  `ExternalBallistics.cs` to `OpenFPS.Materials/Air.cs`, unchanged and in the same namespace: the acoustics'
  `WallTransmission` needs the one law and sits beside the physics, not above it, and air is a material. It
  has two airs now: `Air.Standard`, the ICAO day (15 °C, 1.225 kg/m³), and `Air.Reference`, 20 °C at sea
  level (1.204 kg/m³), the air whose speed of sound is the heard laws' 343 m/s
  (`AcousticConstants.SpeedOfSound`).
  - The heard laws read `Air.Reference.Density`: wall transmission (and so rain on plates and through
    walls), hail, every door (`DoorPhysics`, with struck things and their modes), bullet strikes and their
    debris, the exhaust's and intake's radiation (the intake's own gas law gave 1.2008), jet noise, the gas
    hob, the struck bell, falling water and surf, the car window and the cabin's panels and wind
    (`EngineProcessor`), fire's plume. Their speed of sound stays the 343 written beside each. They do not
    follow the weather: their renders are stored and cached (`DoorRenderCache`).
  - Thunder reads the density of the air it rolls through, whose speed and absorption it already took.
  - The server's driven car pushes through its map's air, the weather's temperature and the map's pressure,
    as the bullets fly through it; `Air.Standard` where none is given (the replays, the lab). The sound's car
    (`Driveline`) and the keys sent without a density read `Air.Standard`.
  - **The glass, held back for Cody, then moved (2026-10-16).** `GlassFracture` kept its own 1.2 until Cody
    approved the one air for it too. With 1.204 every shard's terminal speed, sqrt(2 m g / (rho Cd A)),
    moves 0.17 % and the pieces of an annealed pane's landing fall together differently: a re-roll, not a
    change of level. Measured on renders before and after (a 1.2 by 1.6 m, 6 mm house window shot with a
    9 mm, falling 0.9 m; octave bands 31.5 Hz to 16 kHz, in pascals, as the game places them): the game's
    four variants on concrete move up to 4.6 dB in a band and on grass up to 5.6; the four on concrete
    averaged move up to 2.2 dB (at 2 kHz) and the four on grass up to 1.1, the re-roll of so few. Over 32
    variants on each ground the mean moves within 0.5 dB on concrete and up to 1.3 dB at 2 kHz on grass,
    where one variant of the 32 gains 15 to 20 dB at 2 to 4 kHz (a piece lands differently); over all 64,
    within 0.46 dB. The break, a hole in laminated glass and the tempered pane's landing move 0.03 to
    0.13 dB. No stored render holds a glass landing, so nothing stored changed; the guard's waiting line
    went.
- **What moves, heard.** Measured on renders before and after, by octave band from 31.5 Hz to 16 kHz:

  | Model | Gravity | Air |
  |---|---|---|
  | Doors (knob, push bar, sliding, glass, elevator, lock) | within 0.003 dB | -0.04 dB; the sliding door's 250 Hz band +0.13, the push bar's 4 kHz -0.10 |
  | Car window | within 0.015 | -0.04 |
  | Engine (exhaust, intake, block) | none | within 0.02 |
  | Rain on steel | none | -0.04 to -0.01 |
  | Thunder at 1.5 km | none | within 0.05 |
  | Glass breaking | within 0.10 | +0.03 |
  | Glass landing, annealed | within 0.12 | a re-roll, moved 2026-10-16 (above) |
  | Glass landing, tempered | within 0.09 | within 0.05 |
  | Bullet strikes | none | full scale +0.03; their shape within 0.13 |
  | Bullet debris | within 0.16, but dirt: 0.69 at 31.5 Hz (47 dB under its loudest band), -0.4 at 63 to 125 Hz | within 0.16 |
  | Gas hob, struck bells, wall transmission | none | within 0.015, 0.003, 0.003 |

  The debris's landings are stepped in 2 ms, so a few land a step earlier or later, which moves the sparse
  low bands of a spray of sand. Jet noise moves +0.03 dB, hail falls 0.25 % faster, and fire's plume rises
  0.1 % slower. Falling water's and surf's rho c were already 1.204 times 343.
- **What moves, stored.** The gravity: five walks (a fall off the Brandt Court roof lands 6.2 mm later in
  height), the trains (42 mm in 90 s), the traffic (1,641 of 11,235 rows; a car at most 2.5 m along its own
  path, where a give-way or a start was decided a few ticks later) and five door renders (0.01 dB in a
  block). The air: eleven renders (the seven doors, the window, the engine, rain on steel, thunder; every
  4096-sample block within 0.05 dB but one of the push bar's, 0.29, and one of the sliding door's, 0.37) and
  eight emitter streams (a car cabin's wall loss -0.037 dB at low frequencies; a wall's transmission 4e-5 of
  its value). The four drives, the ballistics and ricochet tables, `walks.tsv` and the spoken lines are
  unchanged. Each data commit says file by file what moved and why. Same maths line as before.
- **Guards** (`OneConstantPerLawTests`): gravity written once (9.8, 9.81, 9.807 or 9.80665 anywhere in the
  code but `Earth.cs`, a 9.8 given to a member in mm or per krpm excepted), and air's density one law (a
  density named and given 1.15 to 1.29, that times 343, half of it times a speed squared, rho c as 410 to
  419, 1.225 or 1.204 anywhere, 1.2 times a law with 343 or 293 in it; tables of measured statistics
  excepted). Each proven by writing a copy back (`Precipitation`'s 9.81 and its 1.21). `MapGravityTests`:
  the zone says the gravity, a body falls softer, a bullet and a slug drop less, a bend is taken at
  sqrt(1.62 / 9.807) of the speed and the wheels press with the map's weight; proven by breaking each (the
  zone ignored, the bullet's gravity a constant, the bend's a constant, the loads at standard gravity).
- **The ratchet:** `Earth` is on the list of the physics' types (P), and on the survey's rules; `Air` stays
  a shared value (V), as `RoadSurfaces` is from the materials. The library's and the packages' `files.tsv`
  have `Earth.cs` and `Air.cs`, as the surveys write them; no crossing came or went (the packages' lists
  match the survey's exactly).
- **The wire hash** changes (8ecbf9e9f48c at `bdb1ac53`, 7db225974947 after): the server and the Windows
  client go out together. A map's gravity is sent in its manifest, 9.80665 now where it was 9.81.
  `DoorModelFingerprint` changes (cfb37eeb081b, d8da086ecd2c after): the door renders cached on disk are made
  again.
- **Left of stage 2:** `VehicleSpec`'s `VehicleChassisSpec` (16.2); one rolling resistance and drag law and
  one brake law (`WindModel` went into `WindField` in 16.7). Of the constants:
  `tools/gen_city.py` and `tools/gen_osm.py` still write g as 9.81 into the maps' braking and pulling numbers
  (with 9.80665 two would round differently, 2.58 to 2.57 and 1.79 to 1.78 m/s², so the maps regenerate with
  it); the heard laws' 343 beside the density, which the plan has them take from the same air; the
  engine's own gas law for its charge (`Gas`, R = 288 for burnt gas and air together); the client's aids
  reading the map's gravity from the manifest.

### 16.7 One wind (2026-10-27)

Made on Linux, on main `f55dd320`, in one code commit. The server's bullets read the wind the ears hear, and
`WindModel` is gone. Nothing stored moved.

- **Before.** A round felt `WindModel.Felt`: the broadcast 10 m wind, the same at every height and place,
  swung by three sines of the server's monotonic clock (0.11, 0.29 and 0.73 Hz, weighted 0.5, 0.3 and 0.2,
  times 1.2 times the gustiness). The comment called the rates incommensurate; they repeat exactly every
  100 s. Everything heard reads `WindField`: a log law by height (0.15 m roughness, 10 m reference) and a
  carried eddy pattern of 180, 72, 29, 12 and 5 m eddies.
- **Now.** A round reads `WindField` through `AirSample.Of`, the physics' one air sample, once a 0.01 s
  segment (about 8 m of a rifle's flight), at its own place, at its height over the ground its shooter stands
  on, and at the world time it is there. The height is measured from the shooter's feet as the ears measure
  theirs from the listener's feet; the ground under the round's path is not looked up. The world time is the
  server's `WorldTime` (`WindField.Now`), the clock every client reads the field at, through
  `CombatService.WorldClock` so a test can set it. The weather is built at the shot as `FireSystem.WindFor`
  builds it: the broadcast wind and gustiness, with the eddy pattern carried as far as
  `WorldEnvironmentSystem.WindTravel` says, which is what the clients are sent. It is held for the flight
  (4 s at most). The flight flown ahead for the flyby sounds and the real flight read the same weather, so
  the two still agree.
- **Along the flight, not at the muzzle.** Reading once a segment costs 0.8 µs a read in a Debug build, 0.33
  ms for a 4 s flight's 400 reads against 1.5 ms of integrating it, once a shot for the flight flown ahead;
  each tick's real flight adds about two reads a round. The eddies are 5 to 180 m, and a 300 m shot crosses
  several, so a reading at the muzzle would hand the whole flight one eddy's gust.
- **What moves.** A Remington 700 at 300 m through the 4-12 scope, zeroed at 100 m and come up for 300 m,
  standing on open ground, 8 m/s straight across, gustiness 0.6, a shot every half second for a minute:

  | Wind | Drift, mean | Spread (sd) | Range |
  |---|---|---|---|
  | `WindModel` (any minute: it repeats every 100 s) | 0.436 m | 0.133 m | 0.18 to 0.70 m |
  | `WindField`, minute from world time 25,000,000 | 0.253 m | 0.037 m | 0.20 to 0.35 m |
  | `WindField`, the same an hour later | 0.291 m | 0.036 m | |
  | 8 m/s held steady | 0.429 m | | |
  | `WindField`'s mean alone, no eddies | 0.255 m | | |

  Over an hour the field's mean drift is 0.251 m (sd 0.042 m); read only at the muzzle it would be 0.236 m
  (sd 0.065 m). The round flies at about 1.7 m, where the log law gives 0.58 of the 10 m wind: the height is
  most of the difference, and the spread from shot to shot is about a quarter of the sines'. No shelter is
  added; a shot from behind a building feels the open wind as before (the field's shelter is stage 5's).
- **Gustiness 0 is not steady air now.** The field's turbulence is 0.18 + 0.12 × gustiness, so a wind the
  server calls steady still gusts, as it already did for the ears. Still air is exactly zero.
- **Tests.** `WeatherAndConvergenceTests` kept one of `WindModel`'s five tests, moved onto the field: two
  hours at 10 m at gustiness 1, the wind never reverses, swells past 1.6 times and lulls below half. The
  bounds and determinism tests tested only the sines (`WeatherWindTests` covers the field's determinism and
  its still air), and the shelter test tested a factor nothing passed. `ScopedFireTests` has a 500 m
  crosswind shot: unaided it misses right, held off by the field's drift it hits, and the 10 m wind held
  steady would have drifted it more than half the target's width further.
- **Guard** (`OneConstantPerLawTests.Wind_is_one_gust_law`): outside `Wind.cs`, no method that takes a
  gust-named number and a time (a double or float called seconds, time, t, clock or now, or ending in
  Seconds, Time or Clock), no gust-named method of a time, and no line that weighs a sine or cosine by a
  gust. Proven by writing `WindModel.cs` back (it listed `GustFactor`, `Felt` and `FeltSpeed`) and a scratch
  sine weighed by a gustiness (listed). It reads names: a law whose parameters are called g and at passes it.
- **The ratchet:** `WindModel` left the physics' types, the survey's rules and both `files.tsv`; the surveys
  rerun write the lists exactly, and no crossing came or went.
- **The wire hash** changes (053dd7700918 at `f55dd320`, dbce021dfe02 after): it hashes `OpenFPS.Physics`'
  source text and `WindModel.cs` left it. Nothing sent changed shape, but the server and the Windows client go
  out together. `DoorModelFingerprint` stays 3a8a8e7b91ab.

### 16.8 Rolling, drag and brakes: the survey (2026-10-27)

Stage 2 left one rolling resistance and drag law and one brake law (16.6, "Left of stage 2"). This is the
survey and the plan for them, on main `f55dd320`, modelled on 16.6. Nothing is changed yet: driving and
traffic are taken slowly (Cody, 2026-10-21), the sound's car is approved by ear, and the roads carry player
drivers as well as traffic, so nothing here may work for traffic's cars alone. Every line reference below was
read on `f55dd320`; every number of what would move is worked out from the code, not measured.

The rows in 3.6 for brakes and for rolling and drag name `DrivingSystem.cs:260-262` and `Driveline.cs:35, 57-58`.
Stage 3 moved the server's car into `VehicleStep`, so they are `VehicleStep.cs:157-159` and `Driveline.cs:41,
63-65` now.

**Three kinds of number.** What was written as "a brake" is three different things, and the plan keeps them
apart:

- **What the car can do** is physics: how hard its tyres and brakes can slow it, and what the road and the
  air take from it. It belongs to the car and the world, in `OpenFPS.Physics`.
- **What a driver chooses** is behaviour: how hard a driver means to brake for a light, a queue, a bend or a
  stop. Traffic's IDM "comfortable deceleration" (`CarFollowing`'s b, the map's `BrakingMps2`) is this, and
  so are the race line's braking passes and a train driver's service rate. It belongs to the drivers, in
  `OpenFPS.Agents` and the maps. A driver's choice may be worked out from the car's capability (gen_city
  takes 35 % of the grip), but it is not the capability, and the two must not be merged: a car whose driver
  brakes at the tyres' limit for every light is a car that squeals at every light.
- **What the sound listens for** is a threshold: how hard the car must be slowing before a hiss or a squeal
  starts. It belongs to the sound's mechanism and is not a law of motion.

#### Rolling resistance and drag

The vehicle's own figures are `VehicleMechanics.DragArea` (Cd·A, default 0.62 m²) and `RollingResistance`
(Crr, default 0.013) (`OpenFPS.Physics/VehicleMechanics.cs:15, 18`; the presets' own values in
`OpenFPS.Sound/Vehicles.cs`, 0.008 for the heaviest to 0.015, forwarded at `:327-328`; the editor's
`VehicleSpec.cs:17-20`, `:103`, `:128-129` and `Machines.cs:428-429`, `:546-547`). Only three places use
them, and all three write the same law:

| Where | What it works out | Air | Gravity | Below what speed rolling stops | Read by | Heard or stored |
|---|---|---|---|---|---|---|
| `VehicleStep.cs:157-158` | drag ½ρ·CdA·v², rolling Crr·m·g, against motion | the map's (`input.AirDensity`: the weather's temperature, the map's pressure; `Air.Standard` without one) | the map's (`PhysicsConstants.GravityOf`) | 0.15 m/s (`StandstillSpeed`, `:29`), which cuts every resistance | the server's driven car (players' and the lab's) | stored: `drives/*.tsv` (`DrivingReplayTests`); heard through the speed the sound follows |
| `Driveline.cs:63-64` | the same, at the audio rate | `Air.Standard` (`:20`) | `Earth.StandardGravity` | 0.05 m/s, rolling only | the sound's car for every heard car: the player's, traffic's, the lab's renders | heard: the engine load, tyres, wind, cooling and wet noise follow its speed (`EngineProcessor.cs:1307-1345`, `FmodAudioProvider.cs:5429-5431`) |
| `Driveline.cs:437-438` (`VirtualDriver`) | the same again, as the throttle's feed-forward | `Air.Standard` | `Earth.StandardGravity` | none | the sound's car following the server's speed | heard: how far the throttle opens at a cruise |

Traffic (`VehicleSystem`) and the trains (`RailSystem`) have no rolling resistance or drag. Both are kinematic:
the speed goes up at the map's `AccelerationMps2` and down at the driver's brake, and holds where nothing asks
it to change. Their heard engine load comes from the sound's car, which does pay drag and rolling, so what is
heard is consistent; what moves on the map does not need them while it is kinematic.

At city speed the road load is small beside braking. A car (1,620 kg, Crr 0.013, Cd·A 0.62) rolls against
0.013 × 9.80665 = 0.13 m/s² at any speed; drag adds 0.05 m/s² at 50 km/h and 0.21 m/s² at 108 km/h. The
two airs differ by 1.7 % (1.204 at 20 °C against 1.225), 6 N of drag at 108 km/h.

Other drag laws, which are not this one and stay where they are: the bullets' G7 drag
(`ExternalBallistics`, sourced), a tumbling slug's (`RicochetLaw`, `Ricochet.cs`), a shard's terminal speed
(`GlassFracture`), hail (`Precipitation`, Cd 0.6), the sea's wind stress (`WindWaves.DragCoefficient`), a
bullet in water (`BulletImpact`, Cd 0.3), and a sliding or lift door's rollers (`SlidingDoor.cs:75, 1056`,
`ElevatorDoor.cs:368`), which are the door's mechanism at the audio rate. Each is a different body with its
own coefficient; they already read the one gravity and the one air. `PrefabRepository.cs:176` writes a
prefab's `Drag` as 0.1 by default, and nothing reads it.

#### Brakes: what the car can do

| Where | What it works out | Number and source | Read by | Heard or stored |
|---|---|---|---|---|
| `VehicleStep.cs:90` `Capacity` | the hardest the tyres can slow the car | `PeakGripG` × the map's gravity (0.95 g for a car's tyre, 0.75 a truck's, 1.1 a sports bike's, 3.1 a race slick's; `TyreGrip.cs:43, 83, 91, 95`) | the server's car, at `:159` (brake 0 to 1 times it) | stored: drives |
| `WheelDynamics.cs:517-540` | that braking force shared among the wheels by load, held under each tyre's limit (`Modulated`, `BrakingUse = 1`) | the tyres' own | the server's car; traffic's wheels for their sound and corner speed (`VehicleSystem.cs:424-432`) | stored: drives, traffic |
| `VehicleStep.cs:36, 160-163, 316` | engine braking: 15 % of peak torque at the redline, in proportion to the revs, written twice (the force and the reported torque) | `EngineBrakingFraction` 0.15, a shortcut until stage 6 gives the server the engine's own friction | the server's car | stored: drives |
| `DrivingSystem.cs:210-222` | the edge of the world not yet built: braked to a stop at 80 % of `Capacity` | 0.8, a margin | the server's car near unbuilt tiles | stored where a drive meets the edge |
| `Driveline.cs:41, 65` `MaxBrake` | the sound's car's hardest stop | 7.5 m/s² for every vehicle, unsourced | the sound's car; its drivers ask for a share (`VirtualDriver` −wantAccel/6 at `:447`, the lab `Driver`'s 0.7 at `:277`) | heard |
| `StreetEvents.cs:19, 41` `HardestBrake` | traffic's emergency stop | 0.92 × the map's grip (`GripG`, gen_city's 0.85 car, 0.75 van, 0.70 bus and truck, 0.90 bike) × the map's gravity | traffic's following, crossings and hard stops (`VehicleSystem.Following.cs:60`, `Crosswalks.cs:222`, `StreetLife.cs`) | stored: traffic |
| `DrivingAids.cs:664` `AvailableDecel` | what the tyres can give on this road now, for the cue planner | `PeakGripG` (0.95 if no profile) × standard gravity × the least wet-grip factor under the wheels | the client's driving aids (`DrivingCuePlanner.cs:222, 484-508`) | heard as cues; the emitter streams' driving-aids scenario |
| `EngineProcessor.cs:1078` `FullServiceDecel` | what full air-brake pressure stops a vehicle at, so a release vents in proportion | 6.0 m/s² | the air brakes' vent | heard |
| `Aircraft.cs:429` `LandingDecel` | the landing roll's mean deceleration | from each aircraft's sourced touchdown speed, taxi speed and landing roll (Cessna 175 m, Dash 8 600 m, A320 type 1,100 m with autobrake low and reverse, about 0.2 g) | `AircraftGroundRun.cs:60, 120` | heard |

The server's car and the sound's car are one car with two brakes. A player's car on dry road stops at up to
0.95 × 9.80665 = 9.32 m/s²; the sound's car following it stops at 7.5 m/s² plus its road load and engine
friction, so in an emergency stop the heard car runs behind the real one and the speed filter catches it up.
For a bike the gap is 10.8 against 7.5. A race slick's 30.4 against 7.5 is the largest. A truck's tyres give
7.36, nearly the 7.5. Traffic's own emergency stop for a car is 0.92 × 0.85 × 9.80665 = 7.67 m/s², about the
sound's limit.

Traffic's grip is a second grip for the same car: the map writes `GripG` per vehicle (0.85 for a car), while
the same car's preset has tyres of 0.95. Traffic's hardest stop, bends and wheels read the map's; the sound's
tyres and the player's car read the preset's.

#### Brakes: what a driver chooses (Agents and maps), not merged

| Where | What it is | Number and source |
|---|---|---|
| `VehicleSystem.cs:240-241` | a vehicle's service brake and pull-away from its map | `BrakingMps2`, 5.5 if the map gives none; acceleration 3.2 |
| `tools/gen_city.py:1853-1885` | the city's brakes, from the grip | `BRAKE_SHARE` 0.35 of `GripG` × 9.81 (2.92 m/s² for a car), `ACCEL_SHARE` 0.30; trains 1.0, people movers 0.8 to 1.2 (`:2028-2203`); `gen_osm.py:3959-3960` the same shares; `gen_speedway.py:402, 447, 531` per car |
| `CarFollowing.cs` | the IDM's comfortable deceleration b, floored at the hardest stop | b = the vehicle's `Brake` |
| `RaceLine.cs:68-71, 124-131, 205-243` | the braking pass before a bend, and how much of the friction circle the bend leaves | the vehicle's `Brake` |
| `VehicleSystem.cs:563-578, 738-834` | the shuttle's and the racer's slowing for the line, stops, parking, junctions and crossings | the vehicle's `Brake`, `max(Brake, HardBrakeDecel)` for a hard stop, `FlareDecel` 0.6 |
| `CrossingRules.cs:91, 129-133`, `JunctionRules.cs:49-50` | whether a car can still stop before a line, and how hard it brakes for it | `Brake`, up to `HardestBrake` |
| `StreetEvents.cs` `HardStop` | a driver's sudden stop, a street event | above 8 m/s, at `HardestBrake`, plus 0.6 s |
| `RailSystem.cs:183, 239`, `MapRepository.cs:379-380` | a train driver's service brake and pull-away | 1.0 and 0.9 m/s², written as defaults twice |
| `LineFollower.cs:59, 143` | a walker's or follower's comfortable turn | standard gravity |
| `DrivingCuePlanner.cs:17, 108` | the aids' cue bands and the share of the grip a cue plans on | `TrackGripShare` 0.85 |

These stay where they are. A driver's choice may later be stated as a share of the car's capability (as
gen_city already does), which would make the map's numbers follow the car; that is a choice of how drivers
behave, not part of the brake law.

#### What the sound listens for, not merged

`EngineProcessor.cs:1075` `BrakingDecel` 0.7 m/s² (air brakes hiss above it); `BrakeSqueal.cs:65` (squeal
between 0.15 and 4.5 m/s, 0.4 to 3.5 m/s²); `Signals.cs:728` `SirenController.BrakingMps2` 2.3 (a siren car
counts as braking); `Chassis.cs:209` disc or drum brakes (above 5,000 kg), which says how a brake sings, not
how hard it stops.

#### The plan

**Two laws, in `OpenFPS.Physics`.**

- **`RoadLoad`**: drag ½ρ·CdA·v² and rolling Crr·m·g, newtons against motion. Inputs: the vehicle's own Cd·A,
  Crr and mass (`VehicleMechanics`), the air's density and the gravity it is given. Read by `VehicleStep`
  (the map's air and gravity), the sound's `Driveline` and its `VirtualDriver` (the standard air and gravity,
  as today). The cut at standstill stays with each integrator, because it is sized to its step: the server's
  0.15 m/s to its 1/30 s tick (a full brake takes 0.31 m/s off a car in one), the sound's 0.05 to the
  audio rate. A road's grade, when stage 4 or 6 gives one, is added here.
- **`Brakes`**: the car's capability, `PeakGripG` × the gravity it is given, the law `VehicleStep.Capacity`
  is today, with an optional factor for the road's water (`RoadGripLaw.GripFactor`, which the aids already
  take). Read by `VehicleStep`, the world's edge, the driving aids, and (on Cody's word) the sound's
  `Driveline`. The engine-braking expression is written once, as a torque, and read twice by `VehicleStep`;
  stage 6 replaces it with the engine's own friction (section 7, stage 6: "brake torque per wheel with lock-up").

**First, the renames: nothing moves.** One commit, and one guard:

- `VehicleStep`, `Driveline` and `VirtualDriver` read `RoadLoad` with the arguments each uses now. The
  arithmetic is kept in the order written today (½ × ρ × CdA × v × v; Crr × m × g), so every float is the same.
- `VehicleStep.Capacity` becomes `Brakes.Capacity`; the edge reads it there. Engine braking becomes one
  function.
- `DrivingAids.AvailableDecel` reads `Brakes.Capacity` at standard gravity, with its water factor; its 0.95
  fallback reads the tyre's default (`TyreMechanics.PeakGripG`) instead of writing it again.
- The trains' default brake and pull-away are written once (`TrainData`'s), not again in `RailSystem`.
- `OneConstantPerLawTests` gains "road load written once": a `DragArea` times a speed squared, or a
  `RollingResistance` times a mass, anywhere but `RoadLoad`, fails; proven by writing one copy back.
- Stored: nothing. The drives, traffic, rail, the emitter streams and the renders must stay byte for byte;
  the wire hash stays 053dd7700918 and the door fingerprint stays, since no wire type or door model is
  touched. If any stored line moves, the move was not a rename and stops there.

**Then the changes in behaviour, each its own commit and only on Cody's word.**

| Change | What moves | Stored files that would regenerate | Estimate |
|---|---|---|---|
| A. The sound's `MaxBrake` from the tyres (`Brakes.Capacity` at standard gravity) | the heard car keeps up with an emergency stop instead of running behind | emitter streams if a scenario slows the sound's car harder than its drivers ask now; renders with a lab `Braking` order (the lab `Driver`'s 0.7 of it); not the render fingerprint, whose engine (`engine.v8_muscle`) cranks, idles and holds the dyno at rest | car 7.5 → 9.32 m/s² (+24 %), sports bike 10.8 (+44 %), truck 7.36 (−2 %), race slick 30.4. To keep everything below today's limit as it is, the `VirtualDriver` asks for its deceleration as a share of the new capability (−wantAccel × 7.5 / 6 over it): then only stops past 7.5 m/s² sound different, and a truck's limit falls 2 % |
| B. The sound's car pushes through the weather's air | the throttle at a cruise, a little | none known; emitter streams if a scenario cruises in non-standard air | −1.7 % drag at 20 °C, +5.5 % at 0 °C; at 108 km/h a few newtons. The client already has the outdoor air (`Components.cs:431-444`, `OutdoorAir`), so no wire change as far as reading shows |
| C. The aids read the map's gravity (from the manifest, sent since 16.6) | nothing on any map today | none | every map is standard |
| D. Traffic's hardest stop from the car's tyres, not the map's `GripG` | traffic's emergency stops and the crossings' "can it still stop" | `traffic.tsv.gz` | a car 7.67 → 8.57 m/s² (0.92 × 0.95 × 9.80665) |
| E. Drag and rolling for traffic and the trains | a coasting car slows; a train's pull-away pays its resistance | `traffic.tsv.gz`, `rail.tsv.gz` | a car would lose 0.18 m/s² at 50 km/h when not driven; in the kinematic model it never coasts, so most of it would be a change in what the controllers ask for |
| F. The generators' 9.81 → 9.80665 | the maps' brake and pull-away figures | `city.json` and the places' maps from their generators, then `traffic.tsv.gz` | two figures round differently (2.58 → 2.57, 1.79 → 1.78 m/s², 16.6) |
| G. `FullServiceDecel` from the capability | how much an air brake vents | emitter streams if a scenario releases an air brake | 6.0 → 7.36 for a truck's tyres: a release vents 18 % less for the same stop |

The wire hash changes for none of A to G as far as reading shows; F changes the maps' contents, not a message's
shape. The door fingerprint changes for none.

**Cody's decisions.**

1. **The sound's brake (A).** Recommended: yes, from the tyres, with the driver's request kept as it is below
   7.5 m/s², and a listen to a hard stop in a car and on a bike before it merges. The server's car already
   stops at the tyres' limit; the heard one should be the same car.
2. **The sound's air (B).** Recommended: not now. The difference is a percent or two of a small force; at
   stage 6 the server sends the engine's load and the sound's car stops working out its own.
3. **The standstill cut.** Recommended: each integrator keeps its own (0.15 at the tick, 0.05 at the audio
   rate); the law has none. Making them one value would move the drives or the sound for no reason heard.
4. **The IDM's b and the maps' brakes stay the drivers'.** Recommended: keep them in Agents and the maps,
   never merged with `Brakes`. If wanted later, a map gives a share of the car's capability instead of a
   figure (gen_city's 0.35 already is one), which is still the driver's.
5. **Traffic's grip (D).** Recommended: not now. One car should have one grip, and that is the preset's
   tyres; but it changes every traffic track and the maps' "the brake is a third of the circle" sums, and
   traffic is taken slowly. With stage 6, "traffic under the same model where the cost allows".
6. **Drag and rolling for traffic and the trains (E).** Recommended: not now. Kinematic traffic does not
   coast, and its heard load already pays them; they come when traffic runs `VehicleStep` (stage 6). A
   train's Davis resistance (a + bv + cv²) would be its own law then, not the road's.
7. **The generators' gravity (F).** Recommended: yes, with the next regeneration that has another reason,
   so the maps and the traffic tracks are regenerated once.
8. **The air brakes' full service (G).** Recommended: keep 6.0. A laden truck is limited by its brakes, not
   its tyres, and 6 m/s² is about a heavy vehicle's full service stop. If Cody wants that in the law, the
   capability becomes the lesser of the tyres' and a brake system's figure (`VehicleMechanics` would carry
   it), and `FullServiceDecel` reads it.
9. **The aircraft's landing roll.** Recommended: unchanged. It is a procedure's outcome worked out from
   sourced rolls, the pilot's choice, not a wheel brake's capability.

Cody, 2026-11-17, on decision 1: yes. The sound's `MaxBrake` comes from the tyres (`Brakes.Capacity` at standard
gravity), the `VirtualDriver` keeps every request below 7.5 m/s² as it is, and a hard stop in a car and on a sports
bike is rendered for him before it merges.

Cody, 2026-11-17, on decisions 2 to 9: not now; each is done with the stage that touches it anyway (stage 6 for
most), aiming at realism. What each becomes then:

- 2, the sound's air: the real air (density from the weather's temperature, pressure and humidity). At stage 6
  the server works out the load and the sound follows it, so this needs no change of its own.
- 3, the standstill cut: the two cuts are numerical guards, not physics. Stage 6 models a car at rest held by
  static friction (brakes and tyres) until a force beats it, against sliding and rolling friction once it moves,
  and the cuts go.
- 4, the drivers' braking: kept apart from the car's capability, and stated as each driver's own habit, a share
  of their car's grip around the published comfortable range (about 2 to 3.5 m/s² for ordinary braking), beside
  the pace each driver keeps.
- 5, traffic's grip: one car, one grip: the preset's tyres, then the road surface and its water. Traffic reads it
  in place of the map's `GripG`.
- 6, drag and rolling for traffic and the trains: yes once traffic runs `VehicleStep`. Trains get the Davis
  resistance (a + bv + cv²) with published coefficients per kind of train, and the grade.
- 7, gravity: 9.80665 at the next regeneration with another reason. Beyond it, a real place's gravity from its
  latitude (normal gravity, the Somigliana formula: about 9.793 at Magnolia, 9.806 at Albany), since gravity is
  the world's property.
- 8, air brakes: the capability is the lesser of the tyres' and the brake system's, the brake system's figure
  carried by `VehicleMechanics` from the US air-brake stopping standard (FMVSS 121) and the load; 6.0 looks
  generous for a laden truck (the standard's stops from 60 mph average roughly 3.8 to 4.7 m/s², brake lag
  included; check its figures before building). `FullServiceDecel` reads it.
- 9, the landing roll: stays the pilot's procedure. If more detail is wanted, the autobrake's real settings
  (roughly 1.7 m/s² on low and 3 on medium for the A320 type), easing to taxi speed.

**What may run beside this.** The renames touch `OpenFPS.Physics/VehicleStep.cs`, a new law file beside
it, `OpenFPS.Sound/Core/Engine/Driveline.cs`, `OpenFPS.Accessibility/DrivingAids.cs`,
`OpenFPS.Server/Systems/DrivingSystem.cs` and `RailSystem.cs`, and `OneConstantPerLawTests`; they must not
run beside other work on the vehicle step, the sound's car or the guard. The physics' type list (P) and the
surveys' `files.tsv` gain the new law file. About half a session for the renames and the guard; A with its
listen about another half.

**Built: the renames (2026-10-27).** On main `632639cf`. `OpenFPS.Physics/RoadLoad.cs` has `RoadLoad.Drag` and
`RoadLoad.Rolling`, and `OpenFPS.Physics/Brakes.cs` has `Brakes.Capacity(tyres, gravity, gripFactor = 1)`, the
tyres' peak grip (floored at 0.1 g, as `VehicleStep.Capacity` was) times the gravity and the water's factor. The
server's car, the sound's `Driveline` and its `VirtualDriver` read `RoadLoad`, each keeping its own standstill cut
(decision 3); `VehicleStep.Capacity` went, and the step, the world's edge and the driving aids read
`Brakes.Capacity`, the aids' 0.95 fallback now a default `TyreMechanics`. Engine braking is one torque,
`VehicleStep.EngineBrakingTorque`, read for the force and the reported torque. The trains' default pull-away and
service brake are `TrainData.DefaultAccelerationMps2` and `DefaultBrakingMps2`, which `RailSystem` reads. Every
float is computed in the order it was: the drives, traffic, rail, walks, the emitter streams, the spoken lines and
the render fingerprint are unchanged, and the replays pass with 4 processors too. None of A to G was made.
`OneConstantPerLawTests` gains two guards: a drag area or a rolling resistance in a product outside `RoadLoad.cs`,
and a tyre's peak grip times a gravity outside `Brakes.cs`, each proven by writing copies back (drag in
`Driveline`, rolling in `VehicleStep`, the capability in `DrivingAids`). `Brakes` and `RoadLoad` are on the
physics' type list (P) and in both surveys' `files.tsv`; no crossing came or went. The plan above said the wire
hash would stay: it cannot, because the hash is of the source text of every hashed project (Common, and Geometry,
Materials, Acoustics, Sound but its `Core/`, Schema, Physics, Environment, Models and World), so any edit to one of
their files moves it. It went from 053dd7700918 to f9e12325a5f2 with no change to the wire, and the server and the
Windows client go out together. The door fingerprint stays 3a8a8e7b91ab.

**Built: change A, the sound's brake from its tyres (2026-11-17).** `Driveline.MaxBrake` is
`Brakes.Capacity(VehicleProfile.Tyres.Mechanics, Earth.StandardGravity)`, set in the constructor, not a settable
number: one Driveline is one car, so every caller gets its own tyres' brake and none can give it another. The old
7.5 is named once as `Driveline.TunedBrakeMps2`, and is what the drivers' requests were tuned against, not a
brake: the `VirtualDriver` asks `-wantAccel × 7.5 / 6 / MaxBrake` (clamped 0 to 1) and the lab `Driver` asks
`0.7 × 7.5 / MaxBrake`, so every request below 7.5 m/s² is the deceleration it was. A full brake is 9.32 m/s² for
a car's 0.95 g tyre, 10.79 for a sports bike's or the turbo hatch's 1.1 g, 8.34 for the Charger's 0.85 g, 7.35 for
a truck's, bus's or step van's 0.75 g (2 % below 7.5), 30.40 for a race slick and 41.19 for the formula car's
4.2 g. The lab's `--hard-stop` renders a 100 km/h stop standing on the pedal: the car stops in 3.502 s over 48.69 m
before and 2.863 s over 39.87 m after, the sports bike in 3.822 s over 50.56 m before and 2.897 s over 39.88 m
after, and no render clips (largest sample 0.95). The stored emitter streams (their cars cruise; none brakes) and
the render fingerprint (its engine cranks, idles and holds the dyno) are unchanged. The wire hash stays
33911a144326, since `Driveline` is in `Sound/Core/` and no hashed project was edited. The door fingerprint is
unchanged by this change: it is d163818bf3ff on the branch base, having already moved from 3a8a8e7b91ab at
69311fb8's edit to `OpenFPS.Materials/AcousticRegistry.cs`, which the door model list hashes (that commit's message
and changes.md say it stayed; the hash says otherwise). No door model's sound moved, so no door render is made
again. Each `Brake = 1f` site is a hold at rest: `Driver`'s Off, Cranking, Idling, ShuttingDown,
Holding and Revving, and `VirtualDriver`'s not-running and stopped branches (the last under 0.5 m/s); the lab's
`--vehicle` script reaches Idling while still rolling after its braking order, so that render now stops harder, as
the plan allowed for a lab Braking order. `BrakeCapacityTests` holds the per-preset limit, the two drivers'
requests at 3 and 5.25 m/s², and the bike's closed-form stop.

## 17. Stage 3 as built (2026-10-16): the state, the world view, the vehicle step

Made on Linux, on main `450b0244`, in four commits: the state types and a body's grounding on the wire; one
view of the world and the three divergences of 3.7 closed; the vehicle step; then the stored data the fixes
changed. Every walk's server track and every drive, the traffic and the trains are what they were to the
digit; what changed is the client's side, a player's grounding on the wire, and the memo's count of hits.

### 17.1 The state types

`OpenFPS.Physics/PhysicsState.cs` holds the value types of 4.5, plain structs in the physics:

- **`BodyState`**: id, position, orientation, linear and angular velocity, mass, shape id, grounding,
  sleeping. A body on foot fills it from its step (`BodyState.OnFoot`); the angular velocity and the shape
  are stage 4's (the shape id is `NoShape` until geometry stage 6 gives each body a piece).
- **`Grounding`**: unknown, standing or in the air. **Sent:** `EntityState.Grounding`, appended (the wire is
  positional), packed in two spare bits of the state's flags, so it costs no byte. The server fills it from a
  player's `PlayerComponent.IsGrounded`, the resting states resend on a change, the client keeps it
  (`EntitySnapshot.Grounding`) and `OtherBodies` reads it. Until now every other body was standing while its
  vertical speed was under 0.15 m/s, so the top of somebody's jump, where that speed passes zero, stepped in
  mid-air. Nothing else on foot is stepped (walkers are placed on their paths), so their grounding goes as
  unknown and is read from their motion as before.
- **`ContactEvent`** with its **`ContactPhase`** (17.4).
- **`VehicleState`**: speed, heading, yaw rate, the accelerations along and across, the wheel's turn, the
  pedals, gear, rpm, clutch, the engine's torque, the tyres' demand and the wheels. `VehicleStep` leaves one
  and `DrivingSystem` copies it onto the components the wire carries (`DriveComponent`, `VehicleComponent.Speed`,
  the transform, the velocity, the wheels). The gear, rpm, clutch and torque are not sent yet: the sound's
  engine finds its own gear from the speed until stage 6 sends them.
- **`AirSample`**: the air at a point and moment, the weather's wind from `WindField` (horizontal; its
  turbulence; no pressure deviation yet). Nothing reads it yet: the ear's wind, foliage and fire take it in
  stage 5, with the disturbances of moving bodies.

### 17.2 One view of the world

**`IPhysicsWorld`** (`OpenFPS.Physics/PhysicsWorld.cs`) is the world as the physics sees it: the triangle world
(door leaves where they stand), the owners it is rebuilding, and every solid it does not answer for (the
statics it does not hold and everything that moves) as a **`PhysicsBody`**: a box standing as a body meets it
(a person's cylinder upright whatever way they look), with its material. Near is one rule both sides answer
exactly, a footprint within reach across the ground (`PhysicsBody.Near`), and every list is by id.
**`BodyFilter`** says which triangles a body counts (not its own, not those it is told to leave out, not those
being rebuilt).

The server fills one from its world and grid (**`ServerPhysicsView`**), a client from its snapshot
(**`SnapshotPhysicsView`**), both in `OpenFPS.Common/PhysicsViews.cs`, one per thread, pointed at a map before
each use, so a probe allocates nothing. The grid's cells round a point hold every box the rule says is near,
so the server's list is the client's.

What reads the view:

- **The ground probe** is `Footing`'s (`GroundOn`): the triangle world's floor, the boxes near, the higher of
  the two, and every box in the world when nothing near is under the body. `PhysicsUtils` keeps its
  signatures as adapters over the two views, so its 44 callers did not change.
- **The step of a body on foot** is **`OnFoot.Step`**: the one gather (`OnFoot.Gather`), the capsule on
  triangles, the grade, the solids gathered and `SharedMovementEngine.Step`, whose arithmetic did not change.
  `MovementSystem` and `ClientPhysicsSystem.Predict` both call it, each over its own view.
- **The vehicle step** (17.5): its ground probe, its wheel rays and its collision test.

### 17.3 The three divergences of 3.7, closed

| | Before (stage 0, 14.3) | Now |
|---|---|---|
| 1. What moves in the ground probe | the server counted it, the client did not: on the parked car the client fell 39 mm on the first tick on the roof and 11 mm on each of the other 39 | both count it: 0 mm on every tick; the server's track the same to the digit |
| 2. The ground memo | a whole answer for a point up to 5 cm away and 150 ms old, by the wall clock | the triangle world's floor for the same point while the static geometry is unchanged; what moves asked every time; no wall clock |
| 3. The gather | the server's grid cells in the order filed, the client's snapshot in the order heard of, by two rules of near: `city_two_cars` met the same boxes in another order on all 85 ticks | one gather, one rule, by id: the same order on both sides |

Both counting what moves, rather than neither, is the choice that keeps the server's answer: a body on a
parked car stands on its roof, as the server always had it; counting neither would have stood it inside the
car's box, pushed out of the top each tick and falling again on both sides.

The memo's hits moved, which is what `walks.tsv` stores of them: where a body stands still for longer than
150 ms they rose (`city_strafe_taps` 163 to 185, `city_roof_fall` 51 to 59), where it creeps less than 5 cm a
tick they fell (`magnolia_barn` 76 to 33, pressed against a wall). Its stale answers were none over 1 mm before
and are none now.

`walks.tsv` and the movement replay's 20 walks (`MovementReplayTests`):

- every walk's gap is 0.00 mm on every tick; `city_parked_car`'s `KnownGapMm` (40) is gone;
- the floors the two sides read differ on no tick of any walk (`city_parked_car` 40 before);
- the gathers differ on no tick (`city_two_cars` 85 before, all of them order);
- a new walk, **`city_bus_roof`**: standing on a 12 m bus's roof (3.25 m up) at a stop, four taps along it,
  then walking off its east end and three metres down to the street; 170 ticks, 0.00 mm.

`--physics-parity` over the city's 4,000 standing points: the two sides' floors differ at none of the 3,991 points (at stage 0 every point on a parked box
differed, 396 of 396), one step on each side from rest parts at none of the 400 points on parked boxes nor the
3,591 on the map's floors, and the two gathers hold the same boxes in the same order everywhere (27 points in
another order before). On Magnolia the same: none of 2,887, none of the 400 on parked boxes (324 of 400 parted
by up to 3.5 m at stage 0). The harness's second risk still sweeps what a 5 cm memo would have handed back, for
the record: the memo no longer does.

Where to feel it, on the city (checked on the server's and the client's views of a car parked by the
command, standing clear with `CheckCollision`): from the spawn, `/tp 60 122 0.12`, face north and
`/spawn vehicle i4_economy`; the hatchback parks to your right, its middle at 62.4 east, 121.8 north. Then
`/tp 62.4 121.8 1.6` stands you on its roof (the floor 1.57 m, both sides). Stand still: before this stage the
client stepped and landed every round trip; now nothing should be heard. Walk north or south off its end (its roof
runs from 120.6 to 123.0 north) and the fall and landing should be heard once. The roof is the shell's
headliner slab, which is carpet, so the feet on it sound carpet: the shell's material, not this stage's.

### 17.4 Contact events

- **`ContactStream`**: one map's contacts for a tick. The server's tick begins each map's stream before
  anybody moves and closes it after the last thing that moves (`ContactStreams`, by world). A pair met last tick
  and again is continued; one not met again ends when the tick closes. A tick nobody closes keeps at most 4,096.
- **From the movement:** a body that pressed into something (`OnFoot.ContactOf`): the body, what it met (an
  entity, or the owner of a solid), where its feet ended, the way out, how fast the attempted move went into it
  and how fast the body slid along it, both surfaces. No impulse: a body on foot exchanges no momentum (stage 4).
- **A second contact.** The step reports the hardest other thing it pressed into, too
  (`SharedMovementEngine.Contact.Second*`, reported and not acted on). In a square corner taken on a diagonal the
  two walls are pressed equally, and the first was whichever came first in the list: with one gather by id, a
  corner was two walls one way round and one wall the other. The wall bump asks of both (`BodyContacts.Bump`),
  so a corner is two walls either way (`ACornerIsTwoThings`, both orders). Keyboard diagonals are exactly 45
  degrees, so this was a real tie in play.
- **From the vehicle step:** a car stopped dead against something (17.5): the car, what it struck, the way back
  out, the momentum it lost (its mass times the closing speed: it stops dead), the closing speed and both
  surfaces. `DrivingSystem` hears it from the stream through `ImpactAcoustics`, as it did.
- Read today by `DrivingSystem`'s hearing; the client's wall bump reads its own step's two contacts. Stage 4
  turns the rest into `ImpactAcoustics` and the scrape and roll sounds.

### 17.5 The vehicle step

**`VehicleStep`** (`OpenFPS.Physics/VehicleStep.cs`), one per map, is what a driven car does with what its driver
asks for, moved out of `DrivingSystem` line for line: the engine's pull through the gear its speed puts it in
(`SelectGear`, `TorqueFraction`), the air, the road, the brakes and the engine holding it back, the steering held
under the angle that uses all the grip, `WheelDynamics`, the pose from the ground probe and the four wheel rays,
and the test that stops it dead against what it would drive into. It reads the vehicle's physics half
(`VehicleMechanics`), the map's gravity and air, and the view of the world, and leaves a `VehicleState`.

`DrivingSystem` keeps the controls (keys to throttle, brake and the wheel's turn; a silent driver's controls
held and faded), the ignition and the starter's second, the tile fences (braked short of a tile not built yet
before the step, held at its edge by the step's `MayGo`), and the hearing. Each world's cars are one
`VehicleStep`, by world, as the running cars were (3.4).

The driving replay (the four drives, the city's traffic, the trains) passes unregenerated. One named change,
in no stored drive: the collision test meets a person upright, as the walk does, where it met their box turned
with their look.

### 17.6 Guards, lists and the wire

- Tests: `PhysicsStateTests` (the grounding on the wire for nothing, a body steps only where its step says it
  stands, a landing when it stands again, a contact's phases, the stream's bound, the air sampled),
  `PhysicsWorldViewTests` (the three divergences on a world built both ways, and a step into a car the same
  contact on both sides), `PhysicsVehicleStepTests` (a car's strike is a contact the host hears; the state onto
  the components), `HotPathTests`' memo, `ACornerIsTwoThings` both ways round. Each proven by breaking what it
  holds: the grounding not packed (fails for standing), `OtherBodies` guessing from the vertical speed again
  (fails in the air), every contact beginning (fails), the client's view leaving out what moves (fails the roof
  test and four of the walks with a car or a bus in them), the server's gather in the
  grid's order (fails), the memo handing back what moves as it was (fails), no second contact (the corner fails
  with the side wall's id above the others'), a car's strike left out of the stream (fails), the speed not
  copied onto the vehicle's component (fails).
- The physics ratchet: the new types sorted (`types.tsv`, `tools/physics_boundary/classify.py`): the views and
  `ContactStreams` are the host's, `DrivingSystem` the host's now, the rest the physics' own. The allowance
  stays empty. `OnFoot` and `VehicleStep` join the steppers the sound may not name.
- The library's and the packages' `files.tsv` have the new files, as the surveys write them; no crossing came
  or went (the library's allowance 358, the packages' 1,178).
- **The wire hash** changes (8c80f58fe077 at `450b0244`, a6dd22fb65d0 after): `EntityState.Grounding` and the
  physics' files. The server and the Windows client go out together. `DoorModelFingerprint` is unchanged.

### 17.7 Left

- The gear, rpm, clutch and torque of `VehicleState` on the wire, and the sound's engine following them: stage 6.
- `AirSample`'s readers and the air's disturbances: stage 5.
- The contacts into `ImpactAcoustics` and the scrape and roll sounds, a body's mass and impulse: stage 4.
- The vehicle's collision test still meets every solid as a box; stage 4 meets the triangles with the car as a
  mesh. `VehicleShadow` and `CabinWalls` still read vehicles from snapshots (library stage 6 reads `BodyState`).
- Walkers' grounding (placed on their paths, not stepped) is unknown on the wire and read from their motion.

## 18. Stage 4 surveyed (2026-10-27): the steps

Survey and plan only. Nothing in the game changed. The one code change is the lab spike's `fleet` option
(`OpenFPS.AudioLab/Spikes/JoltTrialSpike.cs`), which took the measurements of 18.3.

### 18.1 What exists today

- Bodies as boxes. `PhysicsBody` and `IPhysicsWorld.Boxes` (`OpenFPS.Physics/PhysicsWorld.cs`) are the only
  solids physics knows; `BodyState` (`PhysicsState.cs`) already carries angular velocity, mass, `ShapeId`
  (`NoShape` = -1) and `Sleeping`, so the state has room for bodies that nothing fills yet.
- Vehicle collision. `VehicleStep.Blocked` (`VehicleStep.cs` about :359-389) samples three cylinders against the
  boxes (`AABBIntersectsCylinder`). A hit stops the vehicle dead (comment at about :269: stage 4 exchanges the
  momentum and damages it) and reports `output.Struck` as a `ContactEvent` (:271-276). This is the old
  "stage 4" TODO at :388.
- Contacts. `ContactStream` has Began, Continued and Ended. `DrivingSystem` reads it at :152 and turns a hit
  into sound at :276-281 when the closing speed passes `ImpactAcoustics.MinimumSpeed` (0.4 m/s);
  `DrivingSystem.Collision` is :306-321. `ImpactAcoustics.Between` takes two materials, masses and a closing
  speed. Nothing produces Continued today, so there are no scrape or roll sounds.
- Falls are scripted. `CombatService.BodyFall` (`CombatService.cs:1292`) plays legs from 0.5 m and trunk from
  1.0 m after 0.45 s, whatever the person fell from. `HandsService.Drop` (`HandsService.cs:364`) puts the item
  on the ground at once and takes the impact speed as sqrt(2 g h) (BodyFall again at :420). A thrown item has no
  flight. A corpse is an item (`Bodies.cs`, `MaxPerMap` 30).
- Doors. A leaf is a kinematic collider: `DoorComponent.Openness` (`OpenFPS.Common/Components.cs:653`) moves
  towards `Target` at a set rate, `DoorSystem.LeafAt` (:708) gives the pose, `EdgeSpeed` (:267) feeds the
  sounds. `TriangleWorld.WithMoverPoses` refits the tree for the leaves' poses (client `ClientGeometry.cs:167`,
  `EntityAcoustics.cs:127`).
- Geometry queries. `TriangleWorld` has Closest, Any, All, Overlapping, Along, Column, Ground and FloorAt and no
  swept shape. Capsule overlap is in `SolidContact.cs:218/228`.
- Vehicle meshes. `BodyShell.cs` and `OpenFPS.Sound/VehicleBodyShell.cs` (with `VehicleBodyShellTests`) are the
  first half of geometry stage 6: a shell made once from the body. It is not in any scene. `TileSceneSet`
  (`Update` about :129, `Assemble` about :155 with the commits at :187-188, `MakeInstances` :305, `Matrix` :356) keeps
  two alternating top-scene pairs (Full and Listener); `SteamAudioScene.Build` (:301) and `AddPieceMesh` (:398)
  make the sub-scenes. `VehicleShadow` and `CabinWalls` still stand in for a car's body, read from snapshots.
- Jolt. Only the lab spike (`--jolt-trial`, section 14). No game project references JoltPhysicsSharp, no Jolt
  native library is shipped, and `OpenFPS.Native` carries libfmod and libphonon only.

### 18.2 The steps

Each is one agent session. "Heard" says whether a stored stream, replay or render moves. The wire hash moves for
any edit to a hashed project (Common, Geometry, Materials, Acoustics, Sound outside Core, Schema, Physics,
Environment, Models, World). The door fingerprint (`DoorModelFingerprint`, OpenFPS.Sound) moves only in step 11.

1. Ship Jolt. Add the Jolt native for Linux x64 and Windows x64 to `OpenFPS.Native` the way libfmod and libphonon
   are shipped, with a loader test. Touches `OpenFPS.Native`, the client and server project files, the publish
   scripts, `tools/engine_packages/classify.py` and the surveys' lists if a project is added. Heard: nothing.
   Wire hash: no (Native is not hashed). Door fingerprint: no. Decision: which JoltPhysicsSharp (18.5).
2. The body API. A Physics-owned world and body type (`IBodyWorld` or similar: add, remove, set pose and
   velocity, step, read back, shapes by our own handle) with Jolt behind it; nothing outside Physics names Jolt,
   and the PhysicsBoundary guard gains that rule. Every binding call that sets something has a read-back test
   (the 2.22.0 `MotionQuality` setter did nothing; use the body interface's `SetMotionQuality`). Gravity is the
   world's. Steps at 120 Hz, four per tick. Heard: nothing. Wire hash: yes. Door fingerprint: no. After step 1.
3. Tile shapes. Hand each tile's triangles (and the height field where the ground is a field) to Jolt as a mesh
   shape, made once per tile off the placement thread, added and dropped with streaming (`TileSceneSet`'s
   moment) and with doors, so Jolt's ground is the BVH's. Tests: floor under a dropped sphere agrees with
   `FloorAt` across the city and Magnolia tiles. Heard: nothing. Wire hash: yes. Door fingerprint: no. After 2.
4. Analytic tests. Bounce heights from restitution, momentum and energy across a collision, a box on a slope held
   at its friction angle and sliding past it, a throw off a roof landing where the flight says, a stack at rest
   going to sleep, and the same scene twice giving the same positions. Tests only. Can run beside step 1;
   needs step 2 (and 3 for the roof and the slope on a tile).
5. Swept queries and the vehicle's one shape. Shape casts in Geometry (a sphere, a capsule and a box swept
   against the BVH, for sweeps Jolt does not need to do) and the vehicle body mesh as the shape used for both
   collision and, later, the acoustic scene (Decision 13 keeps the sound preset separate). `VehicleStep.Blocked`
   still stops the car; nothing is changed in what it does. Heard: nothing. Wire hash: yes. After 2; beside 3.
6. Contacts from Jolt into `ContactStream`: impulse, closing and slip speeds, both materials, Continued while
   touching. No system uses a body yet, so nothing is heard. Wire hash: yes (Physics). After 3.
7. Dropped and thrown things. `HandsService.Drop` and a throw create a body; the impact speed is the flight's, and
   its sound comes from `ImpactAcoustics.Between` at the contact. Heard: yes (item drops get their real fall
   speeds); moves the stored item-drop renders and any stream that holds a drop. Needs Cody's ear.
8. Scrape and roll. Continued contacts drive scrape and roll sounds (a box dragged, a barrel rolling). Heard:
   new sounds only. Needs Cody's ear. After 7.
9. People as eleven parts and the body plan as data (decisions 11 and 12), driven kinematically to the walk's
   pose and left to fall when hit or shot, replacing the scripted `BodyFall`. Heard: yes (falls no longer
   scripted). Needs Cody's ear. After 6; can follow 7.
10. Geometry stage 6's second half. The vehicle meshes go into `TileSceneSet` as Steam Audio instances,
    `iplInstancedMeshUpdateTransform` with each body, sources at the shell's points; `VehicleShadow` and
    `CabinWalls` retired, or kept for far cars. Heard: yes (engine voices were tuned with no body around them).
    Needs Cody's ear. Moves vehicle renders. After 5 and 6; can run beside 7 to 9.
11. Door leaves as hinged bodies, with the closer as a spring and damper and the latch as a contact. This changes
    the input motion of every approved door sound (the swing is no longer a lerp), so it needs Cody's ear
    before it merges. It may move `DoorModelFingerprint` and then the door renders are made again. Wire hash: yes.
    After 6. Last of the stage by choice.
12. Soft bodies, when Cody names a first use (cloth, a hanging sign, a rope). Heard: new only.
13. Separate, and Cody's pick, not part of this stage's run: a car striking a person, a vehicle exchanging
    momentum and being damaged, and anything of driving, traffic or walkers. Cody (2026-10): "an object/item needs
    to exist to cause an effect on something else... let's slow down with the intricate traffic/road/driving/npc
    type stuff... we can go one by one." Nothing above depends on it.

Parallel: 1 with 4's test writing; 3 with 5; 7 to 9 with 10 once 5 and 6 are in. Sequential: 2 after 1; 3 and 5
after 2; 6 after 3; 7, 8, 9, 10 and 11 after 6. Steps 1 to 6 change nothing heard.

### 18.3 What it costs, measured

Release build, Linux x64, pinned to four cores, one thread, `DOTNET_PROCESSOR_COUNT=4`, in
`--jolt-trial fleet` on the city tile's mesh. Each tick is four 120 Hz steps.

Jolt:

- 40 car boxes and 200 walker capsules, all kinematic: tick mean 0.379 ms, p95 0.479 ms; the 299 ticks beside the
  worst average 0.320 ms; one spike of 17.9 ms (tick 19). Reading 240 poses back costs 0.068 ms.
- The same with 100 dynamic boxes: mean 0.893 ms, p95 1.85 ms; the first step costs 71.7 ms; the other 299 ticks
  average 0.657 ms.
- The cars driven into 200 standing 75 kg dynamic people: mean 0.664 ms, p95 0.775 ms, worst 1.0 ms; 132 of the
  200 moving or thrown by the end, fastest 7.9 m/s.
- The tick is 33.3 ms. A street's movers cost about 1 to 3 percent of it.
- The same scene run twice in one process gave the same final positions (hash 05d5541d).

Steam Audio (Embree, one top scene, a commit including the transform updates, 13 city tile instances in it):

- 1 car 0.011 ms, 10 cars 0.015 ms, 40 cars all moved 0.026 ms (p95 0.030), 20 moved 0.025 ms, 100 cars all
  moved 0.050 ms. The first commit with 40 cars: 0.06 ms. The engine commits two top scenes (Full and
  Listener), so about double.
- The car sub-scene was 36 triangles. The earlier 1,000-triangle body measured 0.25 to 1.2 ms a commit (section
  8), so a real shell should be priced in step 10 with the shell's own triangle count.

Not measured:

- Eleven-part ragdolls (about 2,200 joined bodies for 200 people); the spike used one capsule per person.
- Jolt on Windows and the packaged native; multithreaded and cross-machine repeatability (only in-process,
  single-threaded was).
- A real server tick with 40 cars; collision of the cars as meshes (boxes in the spike) and against the city
  triangles in motion.
- Streaming churn into Jolt (tiles added and dropped while bodies stand on them).
- Whether the moved Steam Audio transforms take effect by a traced ray, and the cost of tracing after a move.

### 18.4 Risks

- Determinism. Bodies are server-only and not predicted on the client (5.4), so only run-to-run repeatability on
  the server matters. In-process and single-threaded it held. Jolt's cross-platform deterministic build is an
  option if the Windows server or CI differs (memory "ci-differs-from-local" is the warning); step 4 includes
  the replay and CI runs it. Stored streams stay unmoved until step 7.
- JoltPhysicsSharp version. 2.22.0 was trialled. 2.23.0 was published 2026-10-05, now 22 days old, and needs
  JoltPhysics.Native 1.1.0 (the latest, 2026-07-13). Package references were not changed here. The 2.22.0
  `MotionQuality` setter bug may or may not be fixed, so read every set value back.
- Windows packaging. The package carries `joltc.dll` for win-x64 and arm64; it must be copied next to the client
  and server like libfmod, and the Windows publish script and its 0-warning build
  (`-p:EnableWindowsTargeting=true`) checked. Not tried here.
- Tile streaming churn. Jolt holds a second copy of every tile (77 MB on Magnolia). Tiles and door leaves must be
  added, dropped and moved in step with `TileSceneSet`, or a body falls through a gap or stands on a ghost.
- Single-step spikes. First contacts and adds cost 18 to 72 ms in one step; shapes must be made ahead and bodies
  added a few at a time off the tick that carries sound placement.
- Doors and the approved sounds (step 11): the swing's input changes. Do it last, and with Cody listening.

### 18.5 Decisions for Cody

1. What to build first once step 6 is in. Recommended: dropped and thrown things (step 7), because they need no
   vehicles, no people and no doors, and replace two scripted guesses with a real flight.
2. Car strikes person, damage and all driving, traffic and walkers stay one later step each, picked by Cody
   (step 13). Recommended: yes, as he said.
3. Door leaves as hinged bodies (step 11). Recommended: last, after his ear check; the approved door sounds stand
   until then.
4. JoltPhysicsSharp 2.23.0 at step 1 in place of 2.22.0. Recommended: yes, with the read-back tests; its native is
   the same.
5. People as eleven parts (step 9) after dropped things (step 7). Recommended: after.

The step rate (120 Hz, four to a tick) was settled in section 11 and is not asked again.

**Cody's answers (2026-11-17).** Dropped and thrown things first (step 7), "then proceed with the rest as you
see fit unless another piece should come after", so the other four stand as recommended: car strikes person,
damage, driving, traffic and walkers stay separate steps of his picking (step 13); door leaves as hinged bodies
come last, after his ear check (step 11); JoltPhysicsSharp goes to 2.23.0, done as the first commit of step 7's
branch so the drops are not heard on one binding and then another, with every setter read back; people as eleven
parts (step 9) come after dropped things. The order from here is 7, 8, 9 and 10 (10 may run beside 7 to 9), then
11 with Cody listening.

### 18.6 Steps 1 and 2 as built (2026-10-27)

Jolt is in and the body API stands; no game system uses it, so nothing heard moves.

- Step 1: `OpenFPS.Physics` references JoltPhysicsSharp 2.22.0 (one line in its csproj). Jolt lives in Physics and
  not in `OpenFPS.Native` because Physics is the only project that names it, and the package already carries its
  own native for every platform. The native lands through the package's `runtimes/` folder: `libjoltc.so` for
  linux-x64 and `joltc.dll` for win-x64 sit under `runtimes/<rid>/native/` beside the server, the GTK client,
  AudioLab and the tests; a win-x64 self-contained build puts `joltc.dll` at the root, and `publish-windows.sh`
  now refuses a zip without it. AudioLab's own reference went; it gets the package through Physics.
- Step 2: `BodyWorld` (sphere, box, capsule and `MeshAsset` shapes by our own handle, static, kinematic and
  dynamic bodies, pose, velocities, mass, friction and restitution from `AcousticRegistry`, `BodyState`
  read-back, 120 Hz step, four to a 30 Hz tick, gravity the world's value defaulting to
  `Earth.StandardGravity`). Dispose frees everything natively. Every setter has a read-back test; the same scene
  stepped twice gives the same bytes.
- Measured: Jolt damps linear motion by 0.05 per second by default, which gave -9.563 m/s^2 instead of -9.807 in
  a fall; it is set to 0. `BodyCreationSettings.MotionQuality` has a broken setter in 2.22.0 and is not used.
  A mesh shape cannot be dynamic (Jolt has none). Unmeasured materials take friction 0.5 and restitution 0.1;
  Jolt's pair rule (geometric mean of friction, larger restitution) was the table's until step 7, which made
  restitution the smaller (18.11) and sets it in the contact listener.
- The PhysicsBoundary guard now fails on any file outside `OpenFPS.Physics` (and the trial spike) that names
  Jolt; a test breaks the rule on purpose and sees it fail.
- The wire hash moves from 54ce2252ff38 to 59dd0b1e4b31 (the new package reference), so the server and the
  Windows client deploy together. The door fingerprint does not move.

### 18.7 Step 3 as built (2026-10-27)

Jolt holds the tiles and the door leaves as meshes; nothing steps them in the game yet, so nothing heard moves. The
server is untouched: the feeder is a Physics type, `PieceBodies`, and the tests drive it.

- Meshes, not height fields. Our ground is two triangles a cell with the diagonal from post (i, j) to (i+1, j+1) and a
  material a cell; Jolt's height field has its own diagonal rule and one material per block, and posts differ by up to
  3.6 mm (14.8). Meshes made from the very triangles the BVH holds keep Jolt's ground the BVH's, and cost the same
  mesh path as buildings and leaves.
- `PieceBodies.Prepare(GeometryPiece)` runs on any thread and touches no world: it keeps the triangles on the
  Movement and Ground layers, groups them by material (friction and restitution are per body, so a piece is one body a
  material), welds corners within 2 mm, and has Jolt build each shape (`BuiltMesh`). Welding matters: Jolt finds the
  active edges by shared vertex indices, and our corners come from different edges to a float's rounding.
  `Pump(n)` on the world's thread registers shapes and adds n bodies, and calls `Optimize` once when a tile's last body
  is in. `Follow(TriangleWorld, ...)` diffs tiles by key and signature and leaves by owner, asks for pieces it lacks
  (`missing`) and takes them on the next call. A prepared piece goes into a world once (`Taken`). Leaves of one build
  share a shape; a leaf is kinematic, moved with `MoveKinematic` over the tick so it carries what stands on it, and
  told once to stop when it stops (a kinematic body keeps its last velocity).
- Added to `BodyWorld`: `AddMesh(BuiltMesh)`, `MoveKinematic`, and `EnhancedInternalEdgeRemoval` on dynamic bodies.
  Measured: a ball rolling at 3.3 m/s over a flat welded mesh hopped 55 mm at the seams and lost a tenth of its speed
  without it, whatever the grid (126 posts at 2 m, 51 at 5 m); with it 0.32 mm, the same as on a box.
- Measured, city (loaded as the server loads it, 279 ms): 20 pieces, 71,180 triangles, 41,382 welded vertices,
  made on workers in 34 to 61 ms (slowest piece 33 to 57 ms), 605 bodies added four a call in 2 ms (worst call
  0.1 ms), 514 leaves; the first tick after the tiles are in 1.4 ms, the second 0.5 ms. Magnolia (5.6 to 7.4 s to load):
  206 pieces, 6,537,928 triangles, 3,361,791 welded vertices, made on workers in 1.3 to 1.6 s (slowest piece 220 to
  320 ms), 2,605 bodies added four a call in 21 to 29 ms (worst call 0.6 to 3.1 ms, `Optimize` included), 1,324
  leaves; first tick after 3.5 ms, second 1.1 ms. So the 18 to 72 ms first-add spikes of 18.4 are gone from the tick:
  the tree is built on a worker, a tile arrives a few bodies a tick, and the broad phase is rebuilt once per tile.
- Tests (`PieceBodiesTests`): 600 balls dropped 0.6 m on level places of the city and of Magnolia (the floor within
  1 cm of its plane at 0.6 m on four sides) come to rest where `FloorAt` says: worst miss 0.0 mm on the city, 0.2 mm
  on Magnolia, bound 5 mm. One ball in 600 on the city and three on Magnolia rolled off a ledge or bank and are left
  out (each still moving). A tile dropped takes its ground with it and its shape; a tile changed under its key is
  replaced; pieces made on workers go in on the world's thread; a leaf moved moves its body and carries a ball up;
  all 514 city leaves stand at their instances' poses and every door's at `DoorSystem.LeafAt`. The two map tests take
  about 7 s together, almost all of it Magnolia's load.
- The wire hash moves (Physics is hashed); with step 5 merged beside it, it is 4bd285bc1e17, so the server and the Windows
  client deploy together. The door fingerprint does not move.

### 18.8 Step 5 as built (2026-10-27)

Swept queries stand in Geometry and a vehicle has one shape; no system uses either, so nothing heard moves.

- Sweeps: `TriangleWorld.Sweep` moves a sphere, an upright capsule or an oriented box (`SweptShape`) along a
  displacement through the same BVH `Closest` and `Overlapping` use, and returns a `SweepHit` (fraction,
  distance, point, normal, triangle, owner, material, and whether the shape started embedded). It advances
  conservatively by the exact gap to the nearest triangle feature (segment to triangle for the ball and
  capsule, SAT over thirteen axes then feature pairs for the box), so it cannot step over a thin triangle.
  Terrain triangles and skirts are swept as they are queried. Pieces are swept in their own frame and the hit
  is turned back to the world.
- Rules measured by tests: slop is 1e-4 m; overlap deeper than that is embedded and gives fraction 0; touching
  and moving in hits at the current fraction; touching and moving away or along is no hit. A shape sliding
  along the seam between two coplanar triangles used to stop on the seam (a ghost edge); the gap under linear
  motion is convex in time, so a ternary search asks whether the shape ever goes deeper than the slop, and a
  seam that is only touched is not a hit. At equal distance the deepest hit wins, then the smaller footprint,
  then the lower owner.
- The shell: `Catalogue.Shell` caches the BodyShell mesh per vehicle kind and size, checked against the
  memoised profile, so it is made once; `Catalogue.AddVehicleBody` adds it to a `BodyWorld` as a kinematic body
  (Jolt has no dynamic mesh), and `BodyWorld.AddMeshOnce` shares one Jolt shape among every body of a kind by
  mesh hash. Changes to `BodyWorld` are additions only. `VehicleStep.Blocked` is untouched, so DrivingReplay
  is byte-identical.
- Tests: GeometrySweepTests (20: faces, edges, vertices, grazing, contact start, embedded, capsule wall and
  overhead, box face, edge and corner, a sweep across 40 tiles, zero-thickness triangles, a random
  no-penetration property, agreement with rays and `Overlapping`, a moved piece, terrain, an empty world) and
  VehicleBodyShapeTests (2).

### 18.9 Step 4 as built (2026-10-27)

Tests only (`BodyWorldAnalyticTests`, 31 cases): `BodyWorld` against closed-form physics. Nothing in the game or in
`OpenFPS.Physics` changed, so the wire hash and the door fingerprint stand. Jolt agreed with every law; what it did
not agree with was the step.

- Restitution is exact in speed: a ball leaves at e times the speed it arrived at, 0.50000, 0.80000, 0.93000 and
  0.20000 to five places over twelve drop heights each, and the pair rule held at build time as the larger of the two (ball 0.8 on floor 0.3, and the
  reverse, both bounced at 0.8; step 7 changed it to the smaller and the test now expects 0.3 both ways); glass on
  glass through `ContactMaterial.Of` is 0.93.
- Heights are not exact, by the step. Jolt makes contacts ahead of touching within 2 cm (its default speculative
  distance) and a ball at 6 m/s moves 5 cm a step. A ball that ends a step within 2 cm of the floor is turned back
  there, early; one that was farther goes into the floor (31 mm at 6.3 m/s) and is turned back from there. The
  first apex of a drop from 2 m therefore runs above and below h0 e^2 along a sawtooth of the impact's phase,
  zero mean (mean -1.2, +2.3 and +2.2 mm for e 0.2, 0.5, 0.8; worst 25.4, 19.9 and 10.6 mm). The bound in the test is
  2 cm plus half of (1 - e) v dt. An unlucky e 0.5 ball bounces 0.512 m for 0.500, and its third bounce 0.041 m for
  0.031. Continuous collision (`MotionQuality.LinearCast`) was tried on dynamic bodies and changed nothing: it
  stops tunnelling, not this. Not adopted; `BodyWorld` is unchanged. A bounce under 1 m/s does not happen at all
  (Jolt's restitution speed threshold): a ball dropped 2 cm at e 0.9 stays down.
- Two bodies: momentum is conserved to 1e-5 relative and both speeds after match the restitution law to float
  rounding for e 0, 0.5, 0.7 and 1 (frictionless spheres, no gravity, masses 0.5 to 10 kg); the kinetic energy lost
  is (1 - e^2) of the relative energy, 6.25 J for 6.25 J, 8.33333 J for 8.33333 J.
- Slope: a Metal box (measured kinetic 0.57) on a Metal slab stays within 0.5 mm in two seconds at 10, 25 and 28
  degrees (tan 28 = 0.53, 7 percent under the friction angle). Past it, at 20 to 40 degrees and mu 0.1 to 0.57, the
  acceleration over one second is g (sin t - mu cos t) within half a percent, and the box slides straight. The
  pair rule is the geometric mean: Metal on Ice, sqrt(0.57 x 0.035) = 0.141, an angle of 8.04 degrees, held at 6.54
  and sliding at 0.259 m/s^2 as the law says at 9.54.
- A throw: a ball thrown off an 8 m roof at 5 to 6 m/s lands within two steps of the ballistic flight, the vertical
  landing speed within 0.15 m/s and the range within 31 mm of 6.5 to 9.1 m, on a box roof (vx, vy of 6/0, 5/4,
  6/-3) and on a roof and street made as city tile meshes through `PieceBodies` (23 mm of 8.3 m). Jolt integrates
  velocity and then position, so after n steps a body is below the true parabola by g dt t / 2 (5 cm after a
  second): the ball lands 3 to 5 ms early by that, and the landing step is read up to one step late.
- A stack of four 5 kg wood boxes (friction 0.38 on a floor of 0.6) set 2 mm apart sleeps together at 61 steps
  (0.508 s, the half second under 0.03 m/s that Jolt waits), within 0.14 mm of stacked height, and stays put.
- The same busy scene (62 bodies: boxes, balls and capsules on a floor and a slab, spinning, 6 s) run three
  times, the third on another thread, gives the same hash of every pose and velocity (949e781cb21a8cfe on this
  machine, at 12 cores and at `DOTNET_PROCESSOR_COUNT=4`). The hash is not stored in the test: it is the
  machine's libm that CI might differ in (memory "ci-differs-from-local"), so only the runs are compared.

### 18.10 Step 6 as built (2026-10-27)

Jolt's contacts arrive in a `ContactStream`; no system uses a body yet, so nothing heard moves. The server is
untouched and no system's stream content changed (DrivingReplay and MovementReplay are byte-identical).

- Switch and call. `BodyWorld.ReportContacts` (off by default, so a world that does not ask steps as before) hooks
  Jolt's added and persisted callbacks. `Tick(stream)` runs the four steps and then `Deliver`s the tick's contacts
  into the stream; the host still begins and closes the stream, so Ended comes from the stream's own rule.
- Ids. A body's id in an event is `BodyWorld.ContactIdBase` (2^30) plus its handle (`ContactId`). Entity ids are small
  counts and `NoOther` is -1, so the two never meet. One event a pair of bodies: Body is the more moving of the two
  (dynamic over kinematic over static, the lower handle between equals), Other the rest. Pairs with no dynamic body
  are not reported.
- Meaning, as in 17.4. Normal is the way out of Other, towards Body. Surface and OtherSurface are the materials the
  bodies were added with. Point is the mean of the manifold's points on both bodies.
- Closing speed is the relative velocity of the two bodies at the contact point, along the normal, read inside
  `OnContactAdded` and `OnContactPersisted`: after gravity, before the contact is solved. Slip speed is the part of
  it across the normal. Over a tick's four steps each is the greatest. A tile mesh meets a ball in several
  triangles; the hardest closing one speaks for the pair. Jolt reports a pair while it is within its speculative
  margin, so Began comes in the step before the touch: a drop from 2 m gave 6.2926 m/s against sqrt(2gh) 6.2631
  (the extra 0.03 is part of one step of gravity, g * 1/120 = 0.082 m/s at most). A body at rest reports 0.0817 m/s
  closing (one step of gravity), well under `ImpactAcoustics.MinimumSpeed`.
- Impulse. Jolt's listener gives none and the binding does not expose the constraint's. It is derived: after each
  step, m * (velocity after - velocity the callback saw) for the dynamic body (the lighter of two), along the push of
  the other, summed over the tick's steps. Exact for one contact; where a body touches several things its change of
  momentum is shared by how far each pushes along it, and scaled down so the shares do not add up to more than it.
  Measured on a 0.5 kg ball dropped 2 m: 3.4568 N s reported against m * dv + m * g * t = 3.4568 over the tick
  (restitution form m * (1 + e) * v 3.4447, which counts the step differently). Resting, 0.16344 N s a tick against
  m * g * t 0.16344.
- Continued. A pair reported in a tick continues the next if Jolt reports it, or if Jolt was in contact with it last
  step, or if both bodies are asleep (Jolt neither looks at nor reports a sleeping pair, and `WereBodiesInContact`
  says no): those continue with zero impulse and speeds. A body removed ends its pairs at the stream's next close.
- Order. Events are sorted by (Body, Other) before they are added, and the raw contacts of a step by pair and place,
  because Jolt's callback order is the job order. Collection is under a lock. The world has no worker threads
  (`numThreads` 0), so the callbacks run on the caller's thread. The same scene twice gives the same events to the
  bit, and again with `DOTNET_PROCESSOR_COUNT=4`.
- Lifetime. The two handlers are fields of the world, held for its life; a test forces `GC.Collect` before and after
  every tick with the listener on.
- Tests (`BodyContactsTests`, 9): a ball dropped begins once with the fall's speed and the momentum's impulse; resting
  continues with m * g * t; asleep it still continues; lifted away it ends; a box slid at 3 m/s slips at 3.0000 and
  both materials are right; ids stay in the band; two runs agree bit for bit; the collector between steps; off, the
  step is the same.
- Wire hash 4bd285bc1e17 to 262885684b9c (Physics is hashed), so the server and the Windows client deploy together.
  The door fingerprint does not move.

### 18.11 Step 7 as built (2026-11-17)

Dropped and thrown things are real bodies, and every impact they make is heard from the contact. This is the first
system that uses the Jolt world, so `BodyWorld`, `PieceBodies` and the contacts are no longer only tested: they run
on the server, once a tick, on every map. JoltPhysicsSharp went to 2.23.0 first, as Cody decided (18.5): its native
is still JoltPhysics.Native 1.1.0, the 2.22.0 `BodyCreationSettings.MotionQuality` setter bug is fixed (the value
reads back as set; the body interface's `SetMotionQuality` remains the one to use), and `BodyWorldTests`,
`BodyWorldAnalyticTests`, `PieceBodiesTests` and `BodyContactsTests` pass unchanged (72, and 79 with the
PhysicsBoundary guard). The analytic same-scene result is the same: those tests compare runs, not a stored hash. The
wire hash moved from 262885684b9c to 888f6b8368f9 with the package reference, and this fix edits Materials (the
floor restitutions), so it moved again to 33911a144326; the server and the Windows client deploy together. The door
fingerprint moved from 3a8a8e7b91ab to d163818bf3ff for the same edit, since the door model list hashes the whole of
`AcousticRegistry.cs`; no door model reads a restitution from it and the render fingerprints pass unchanged, so the
doors sound the same, and the shipped door renders are made again once under the new name.

**The server's worlds.** `BodyWorldSystem` (`OpenFPS.Server/Systems/BodyWorldSystem.cs`) gives each loaded map one
`BodyWorld` at the map's own gravity (`PhysicsConstants.GravityOf`), one `PieceBodies`, and one below-normal-priority
worker. The tick calls `PieceBodies.Follow` on the map's triangle world after `MapManager.SyncGeometry`, so the tiles
are the BVH's tiles and the door leaves are where `DoorSystem` and `ParentSystem` left them; the worker welds and
builds a tile's or a leaf's shapes (`PieceBodies.Prepare`), and the tick only registers shapes and adds four bodies a
call (`PieceBodies.Pump`), rebuilding the broad phase once when a tile's last body is in. Measured on the city's own
geometry (13 tile pieces, 7 leaf builds, 13 tiles, 514 door leaves, 605 static and kinematic bodies), debug build,
twelve pinned cores: the pieces were made in 108 ms on the worker; the warm-up took 152 ticks, four bodies each, its
worst tick 1.63 ms and its mean 0.39 ms; the steady tick with no moving bodies was mean 0.107 ms, p95 0.407 ms, worst
0.444 ms. The 18 to 72 ms first-add spikes of 18.4 never land in one tick because the tree is built off the tick and
the adds are four a call. A map is not ready for an item until every tile it has is in and the queue is empty, so a
drop in a map's first seconds is the old scripted drop, never a fall through a floor still being made.

**The tick with moving things.** On the same city scene the four-step tick cost with 1, 10 and 50 item bodies moving
was mean 0.363, 0.397 and 0.490 ms (p95 0.436, 0.472 and 0.548; worst 0.446, 0.502 and 3.083 ms; the 3.083 is the
one tick that added the 50 bodies). On four floor boxes alone, 1, 10 and 50 falling items cost 0.20 to 0.24 ms a tick
in `DroppedThingsTests` (debug, twelve cores), and 0.26 to 0.29 ms in the lab. A 0.5 kg ball dropped from 1.3 m on
the city's ground first touched 14 ticks after release, and the tick carrying that first contact was 0.33 to 0.38 ms.
The tick is 33.3 ms.

**Drop.** `HandsService.Drop` no longer puts the item on the floor and guesses: it clears the hand or back, and the
item leaves as a dynamic box at its own pose with the holder's `Velocity` (a walk carries into the throw of a drop).
The box is the item's own declared dimensions when it has a collider, else a cube of its declared mass at its
material's density: one rule for every item and no table of sizes by name. A 5 kg crowbar is then an 86 mm cube of
steel, a 3.3 kg rifle a 172 mm cube of wood, a 0.9 kg pistol a 94 mm cube of plastic, and a 0.4 kg torch a 71 mm cube:
lumps of their stuff, not their shapes, and the honest consequence of every shipped item declaring a mass, a material
and no size. Friction and restitution come from `ContactMaterial.Of` (kinetic friction and measured restitution; a pair
takes the smaller restitution, 18.11). The Transform follows the body while it moves, so a client hears it where it is, and the item's `Velocity`
is the body's; when Jolt puts the body to sleep (its own half second under its sleep speed, 18.9) the body and its
shape leave the world and the item lies where it stopped, so pick-up and everything else that reads its Transform is
unchanged. A corpse is still set down by `BodyFall` (step 9), untouched. The message is unchanged and immediate.

**Impacts.** Every contact that begins makes one impact through `ImpactAcoustics.Between` at the contact's point,
with the contact's closing speed, the moving body as the hitter and the other thing as struck, both materials from
the contact (the floor's from the tile's triangle or piece it hit, not `PhysicsUtils.GetGroundHeight`). The threshold
is the impact law's own: `ImpactAcoustics.MinimumSpeed`, 0.4 m/s, "a scuff, not an event"; at the lightest shipped
item (a 0.4 kg torch) that is 59 dB at a metre, and `Between` returns no sound below it. A bounce makes a second,
quieter impact because the body really bounced.

The pair's restitution is the smaller of the two, not Jolt's own larger: the energy lost in an impact is lost in
both bodies, so a pair cannot rebound better than its lossier member against itself (docs/MATTER.md 2.4; the test
that used to expect the larger now expects the smaller). A body's figure is the material against itself; a floor's
is a hard ball dropped on it, because a floor is not struck by another floor. Concrete is 0.60 (BEN: a steel ball
on a concrete floor, 0.597), tile 0.82 (Q96: vitrified floor tiles under a 19 mm steel ball, 0.73 to 0.91, the
middle), mild steel 0.72 (PAL: mild steel on mild steel, 0.72 at the slow end); wood, carpet, brick, granite,
asphalt and plaster have no such measurement and take the 0.1 fallback. A 0.5 kg glass bottle (0.93) therefore
bounces at 0.60 on concrete, 0.72 on metal, and not at all on wood or carpet: in the lab it made four impacts on
concrete over 4.50 s, one on wood and one on carpet, and six on metal over 5.13 s. The concrete second impact is
2.0 dB under the first in peak (4.3 dB in the knock's level at a metre) and the third lower again; the fourth is a
tumbling box meeting a corner a little harder, 1.7 dB over the third and still 2.3 dB under the first.

The other `Between` arguments, read rather than copied: the hitter's mass is the item's. The struck mass is the
other item's when two moving items meet; for a tile or a door leaf it is a million kilograms, which the law's
reduced mass m1 m2 / (m1 + m2) makes the hitter's own to 0.01 % of a 100 kg item, where the old 500 times the mass
was 0.2 % low for every item. The struck face is the other item's own box (largest dimension as width, middle as
height, smallest as thickness), or, for a tile or leaf, the old scripted drop's 2 m by 2 m by 0.2 m slab: a mesh
body carries no panel size a contact can give. `struckIsFixed` is true for tiles and leaves (their ring is held by
their mounting) and false for a loose item (it rings free). The old `mass * 500f, 2f, 2f, 0.2f` was a stand-in for
the planet and a floor panel, and is kept only where a contact has nothing better.

**Throw.** `/throw [left|right|name]`, a text command and its aliases `/hurl` and `/toss`; no key is bound, and a key
is Cody's to choose. The item leaves the hand along the look, pitch included: the forward is +Z turned by the
player's own rotation, and `CreateFromYawPitchRoll` takes an increasing pitch toward -Y, so looking up (a negative
pitch) throws up. The release speed is `DroppedThings.ThrowSpeed`, v = 11.0 m^-0.2: Rod Cross, "Physics of overarm
throwing", American Journal of Physics 72(3) 305-312 (2004), measured objects from 57 g to 3.4 kg and fitted a power
law (his five throwers' exponent 0.12 to 0.20 below 0.73 kg, 0.33 to 0.42 above; over 60 times the mass the speed
fell by only 2.4). This one fit passes through his two measured ends: 19.45 m/s at 0.057 kg and 8.62 at 3.4 kg,
against his 19.5 and 8.5. A 0.4 kg torch leaves at 13.2 m/s, a 3.3 kg rifle at 8.7, a 5 kg crowbar at 8.0. The
holder's velocity adds to it. Over the 25 kg carrying limit an item is too heavy to throw and the refusal says so in words. Everything else is a drop: the same body, material, contacts and impacts; if a map's ground is
not ready the throw becomes the old scripted drop.

**The lab.** AudioLab `--drops` drops a 0.5 kg glass bottle, a 2 kg wooden block and a 5 kg steel crowbar on wood,
concrete, carpet and metal floors in a four-floor scene, and throws the bottle at concrete and the crowbar at wood.
Every impact is the contact's through the same `DroppedThings.Impact` the server uses, rendered through the shipped
hearing's placement (compression 0.45) with `TransientSynth`, and beside each is the old scripted drop of the same
item, floor and height, one impact at once at sqrt(2gh). 28 files in `~/.cache/openfps-build/drops/renders/`, 14 new
and 14 old, each with its peak and RMS printed and every impact's time, knock level at a metre and its own peak:
none clips and none holds a non-finite sample. The glass bottle on concrete is 4.50 s with four impacts: 0.467 s at
-14.5 dBFS (81.6 dB at a metre), 1.067 at -16.5, 1.433 at -18.5 and 1.500 at -16.8; peak -14.5, RMS -40.7. The old
one is 3.00 s with one impact at 0.000, peak -14.4, RMS -42.7. On wood: one impact at 0.467, -14.5 (RMS -44.9); on
carpet: one at 0.467, -14.5 (RMS -53.6); on metal: six, 0.467 to 2.133, the first -14.5 and the second -15.8. The
wooden block on every floor: one impact at 0.467, -11.8. The crowbar on concrete: five, 0.500 to 1.833, -9.9 to
-17.4; on metal: four, 0.500 to 2.133, -9.9 to -13.8; on wood and carpet: one at -9.9. A thrown bottle on concrete:
one impact at 0.267, -14.1, against the old hand-height drop's -14.4; a thrown crowbar on wood: one at 0.367, -9.6
against -9.9. The new files hold the fall's silence before the first contact and the bounces after it, which is what
the old script cannot.

**Tests** (`DroppedThingsTests`, 6): a 5 kg crowbar from the hand's 1.3 m first hits within 5 % of sqrt(2gh), rests
with its bottom on the `FloorAt` floor and leaves the body world; glass on concrete makes a second, quieter impact;
the same bottle on carpet bounces lower than on concrete, its first bounce rises less than the fall it came from,
and no contact meets the floor faster than the fall did; looking up throws up and looking down throws down; the
release speed is the law and 25 kg and over says too heavy; the tick with 1, 10 and 50 moving items is measured. The
classes that use `HandsService`, the command catalog and the physics tests ran beside them (249 and 282 tests) and
the four body/contact classes and the PhysicsBoundary guard passed again (79). The engine packages survey's `files.tsv` ratchet gains the two new server systems (628 to
630 files); the sound boundary's ratchets do not move (0 crossings, 6,956 layering, 355 statics, 0 unsorted).

**Heard.** Only item drops and throws move, because they are real now: the stored streams hold no item drop (the
only drops in them are raindrops), so no stream, replay or render moved and none was regenerated. A door leaf, a
vehicle, an approved sound and the door fingerprint are untouched.

**Left for step 8.** Scrape and roll: `ContactStream`'s Continued events now carry the slip speed and impulse that
only dropped items make, so the first dragged box and rolling barrel can drive scrape and roll sounds. Nothing has
yet exchanged momentum between an item and a person or a car (step 9 and step 13); a resting item is not a body, so
a thrown thing passes through one that has already stopped.

### 18.12 Item shapes and the rings of dropped things (2026-11-17)

Cody heard the drops and said wood, glass and metal all sounded like variations on a thunk: only the floor rang,
the blow took its pitch from the softer material, and the ring had one fixed set of partials. An item now
declares a shape, the dropped thing rings free by it, and the blow's brightness is the contact's.

**The data.** `ItemShapeKind` and `ItemShape` (`OpenFPS.Acoustics/ItemModes.cs`) name a block, a solid bar or rod,
a tube or pipe, a sheet or plate, or a cylindrical shell (a bottle, a can). A prefab gives `ItemShape` by name,
`ItemSize` as its full outer extents in metres, and optionally `ItemWallMetres`; the
`ItemComponent.ShapeKind`, `.ShapeSize` and `.ShapeWallMetres` fields are appended, so the positional wire is
still an append. A hollow shape with no wall declared takes the wall its declared mass makes at the material's
density. An item that declares nothing is the old cube of its mass at its density, as a `Block`; a
`ColliderComponent` still wins for the body's box. The shipped items declare: crowbar `Bar` 1 x 0.025 x 0.025 m;
sword `Bar` 0.85 x 0.04 x 0.007; torch `Bar` 0.2 x 0.035 x 0.035; Glock 17 `Block` 0.2 x 0.13 x 0.03; AKM `Bar`
0.88 x 0.10 x 0.06; M700 `Bar` 1.1 x 0.105 x 0.06; admin gun `Bar` 0.9 x 0.08 x 0.06; teleporter `Block` 0.15 x
0.08 x 0.02. The speedway's crowbar and torch take their shapes from those prefabs, so no generated map changed.
A corpse, a belongings bag and any other item made without a shape keep the cube.

**The laws.** A bar's free-free bending note is f_n = (beta_n L)^2 / (2 pi L^2) sqrt(E I / (rho A)), the section's
I = b h^3 / 12 and A = b h; beta_n L is 4.7300, 7.8532, 10.9956, 14.1372 (Rayleigh, The Theory of Sound, Vol. I,
2nd ed., section 170; Blevins, Formulas for Natural Frequency and Mode Shape, 1979, Table 8-1). A tube uses the
same law with I = pi (Ro^4 - Ri^4) / 4 and A = pi (Ro^2 - Ri^2). A sheet uses the plate law `PanelAcoustics.RingHz`
already has, 0.4755 t sqrt(E / rho) (m^2 / a^2 + n^2 / b^2) (Leissa, Vibration of Plates, NASA SP-160, 1969,
chapter 4). A cylindrical shell has its breathing mode c_p / (2 pi a), c_p = sqrt(E / (rho (1 - nu^2))), and its
inextensional bending modes (1 / (2 pi a^2)) sqrt(D / (rho h)) n (n^2 - 1) / sqrt(n^2 + 1), D = E h^3 /
(12 (1 - nu^2)) (Rayleigh, The Theory of Sound, Vol. II, section 233; Love, A Treatise on the Mathematical Theory
of Elasticity, 4th ed., section 285). A compact block takes the same free-free bending law from its own three sides,
its first modes: it is the fallback shape and has no closed-form first mode. Each mode's T60 is the existing
`PanelAcoustics.RingSeconds`, 2.2 / (loss factor x frequency), with no mounting loss, so steel rings for seconds,
glass high and long, and wood dies fast.

The blow is the contact's: Hertz's contact time t = 2.87 (m*^2 / (R E*^2 v))^(1/5), with m* the reduced mass,
1 / E* = (1 - nu1^2) / E1 + (1 - nu2^2) / E2 and v the closing speed (Johnson, Contact Mechanics, 1985, section
11.4). The contact radius R is half the item's smallest outer dimension: a face meets its floor on its edges.
The blow's note is 1 / t (Footsteps' corner, "the impact has little above 1/tau"), clamped 45 to 8000 Hz. The two
materials are both in E*, and both masses in m*, so steel on concrete is a short bright crack and wood on concrete
a longer, duller one.

**What changed and what did not.** `ImpactAcoustics.Dropped` is the drop and throw law: the Hertz knock, the
dropped thing's own ring with its mode ratios and per-mode T60s appended to `TransientSound`, and the struck
thing's ring exactly as `ImpactAcoustics.Between` has always made it. `DroppedThings.Impact`, `BodyWorldSystem`
and the old scripted landing in `HandsService` call it; every other `Between` caller (WallBumps, DrivingSystem's
crashes, CombatService's falls, FireSynth's table and the AudioLab's old bump) keeps the old law untouched. A
`Ring` with no mode arrays renders through the old three-partial path, and a `Knock` through the old path, byte for
byte; the guard test compares both against a copy of the old synthesiser. The body world now makes an item's box
from its declared shape, so a crowbar falls as a metre of bar rather than an 86 mm cube.

**Renders.** AudioLab `--drops` (out `~/.cache/openfps-build/rings/renders/`) now adds a steel bar (1 m, 25 mm
square), a steel pipe (1 m, 40 mm outer, 3 mm wall), an empty glass bottle (0.28 m), a wooden plank (1 x 0.1 x
0.025 m) and a plastic box, each from one metre onto concrete and onto wood, the new render beside the old
script's. All 20 shape files are below full scale, hold only finite samples and clip 0 samples. Peak / RMS dBFS,
predicted modes and the strongest tail peaks (the synth's +/-3 % strike jitter puts the measured peak within about
3 %):

| item, floor | peak / RMS | predicted | measured tail |
|---|---|---|---|
| steel bar, concrete | -9.4 / -30.3 | 130, 358, 701, 1159 Hz | 131, 363, 711, 1178 (floor 172) |
| steel bar, wood | -10.3 / -33.0 | 130, 358, 701, 1159 | 133, 363, 711, 1178 (floor 194) |
| steel pipe, concrete | -7.7 / -31.3 | 236, 650, 1275, 2107 | 241, 660, 1297, 2142 (floor 171) |
| steel pipe, wood | -9.2 / -34.2 | 236, 650, 1275, 2107 | 241, 660, 1297, 2142 (floor 194) |
| glass bottle, concrete | -11.4 / -37.7 | 1188, 3360, 6442, 10418 | 1208, 3326, 6380, 10316 (floor 171, 1176) |
| glass bottle, wood | -12.6 / -41.1 | 1188, 3360, 6442, 10418 | 1208, 3415, 6547, 10586 (floor 194) |
| wooden plank, concrete | -12.4 / -39.8 | 106, 291, 571, 944 | 106, 295, 582 (floor 165, 185, 398) |
| wooden plank, wood | -10.8 / -40.7 | 106, 291, 571, 944 | 106, 295, 579 (floor 172, 194, 215) |
| plastic box, concrete | -10.5 / -42.5 | 7748 | 7825 (floor 161, 401, 677; 7919 sideband) |
| plastic box, wood | -10.3 / -43.9 | 7748 | 7843 (floor 196, 466, 800; 7919 sideband) |

The steel bar's first four notes are the beam's roots; the pipe's are 1.8 times the bar's because a tube spends its
mass at a larger radius. The bottle's are the shell's bending modes; its breathing mode is at 23 kHz, above what
the ring carries. The plank's 944 Hz mode is below the strongest six in its short tail. The floor's own ring near
170 to 200 Hz is beside the item's modes, as it should be: both things ring.

**Tests.** `ItemShapeTests` (10): the beam's free-free ratios; steel ringing longer than wood; a free ring longer
than a mounted one; a tube above a bar of the same length and mass; steel on concrete a shorter contact than wood;
a drop taking its brightness from both materials and carrying its own modes; the shape crossing the wire through
MemoryPack; every shipped item declaring a shape and the cube fallback; every non-drop `Between` caller matching
the old law over 9,800 combinations; and the old Ring and Knock rendering byte for byte. The classes that use the
sound, the drops, the bodies, the doors, the glass, the fire and the feet ran beside them, and the stored emitter
streams, spoken lines, render fingerprint, drives, rail, walks, people and traffic replays stayed byte for byte.

**Wire.** The wire hash moved from `33911a144326` to `dc55222e4e23` (Common's appended item fields, Acoustics'
new file, and Sound's `TransientSound` and `ImpactAcoustics`), so the server and the Windows client deploy
together. The door fingerprint is still `d163818bf3ff`: `AcousticRegistry.cs` and the door model files did not
move, and the door render fingerprints pass unchanged.

### 18.13 The drop's resonance: radiation, excitation, support and colour (2026-11-18)

Cody heard round 1's shaped drops and said the glass sounded like a bell and the metal like church bells: "ring"
was the wrong word; a dropped thing's sound is an impact coloured by its resonance, short and dense, with the low
bending modes barely heard. Round 1 had given every mode the same amplitude and only the material's loss, so a bar
was a clean four-tone chord in the air. Round 2 works each mode's level and length from the shape, the contact and
the surface it landed on.

**Radiation.** Each mode's level is scaled by the shape's radiation efficiency at that mode's note and size. A
slender bar or tube in bending is a line dipole, sigma = (ka)^2 / (1 + (ka)^2) with a half the thickness or the
outer radius, nearly silent where ka is much below one (Fahy, *Sound and Structural Vibration*, 2nd ed., section
4.5; Morse and Ingard, *Theoretical Acoustics*, 1968, chapter 7). A free plate uses Maidanik's edge and corner
radiation below coincidence, about one above it (Maidanik, J. Acoust. Soc. Am. 34 (1962) 809; Leppington,
Broadbent and Heron, J. Sound Vib. 61 (1978) 1), with the two faces' dipole cancellation. A shell's breathing mode
is a compact source, (ka)^2 / (1 + (ka)^2); its n-th circumferential mode is a multipole, 1 / (1 + (n/kR)^(2n))
(Junger and Feit, *Sound, Structures and Their Interaction*, 2nd ed., chapter 7). A compact block uses the compact
source law at its own size.

**Excitation.** The amplitude of each mode comes from the Hertz blow's half-sine force pulse, whose normalised
spectrum is |cos(pi f tau) / (1 - (2 f tau)^2)|, one at zero and falling as 1/f^2 above 1/tau, with nulls at
f = 3/(2 tau), 5/(2 tau), ... (Harris and Crede, *Shock and Vibration Handbook*, 3rd ed., chapter 8; Thomson,
*Theory of Vibration with Applications*). The mode's own shape at the contact point multiplies it: a bar lands near
an end, a plate near a corner, with a seeded jitter, so two landings excite the modes differently (Rayleigh, *The
Theory of Sound*, Vol. I, 2nd ed., section 170; Blevins, *Formulas for Natural Frequency and Mode Shape*, 1979,
Table 8-1). A small per-mode roughness (a few parts in a thousand, the section's tolerance) keeps the ideal ratios
from sounding like a chord (Rayleigh I, section 68). Up to twelve modes are carried, so the impact is coloured and
a render stays cheap.

**The surface.** A landed thing is in contact with the floor, and the contact adds the struck material's loss,
weighted by the share of the joint's strain energy its compliance holds (the modal strain energy method, Ungar and
Kerwin, J. Acoust. Soc. Am. 34 (1962) 954; support loss, Hao, Erbil and Ayazi, J. Microelectromech. Syst. 12 (2003)
328). In the game's own materials that is 0.4 on carpet, 0.015 on concrete and 0.0002 on metal, so a bar on a
carpet stops dead and a bar on steel keeps its note. Each mode's T60 is 2.2 / (total loss factor x frequency)
through `PanelAcoustics.RingSeconds`, with no mounting loss: the dropped thing is free. The low mode's length can
be a second, but its radiation is tens of decibels below the kHz modes, so the heard tail is short.

**One energy, not a fixed -5 dB.** The blow and the resonance take the impact's level; each mode's amplitude in the
`TransientSound` is its own, from `TransientSound.ModeGains`, and the synth renders the modes with those levels.
The floor's own ring stays `ImpactAcoustics.Between`'s, at the level it always had. A `Ring` with no mode gains
still renders through round 1's equal-amplitude path, byte for byte.

**Renders.** AudioLab `--drops` re-rendered the 20 shape files over round 1's copies (kept in
`~/.cache/openfps-build/rings/renders/round1/`): a steel bar, steel pipe, glass bottle, wooden plank and plastic
box, each from one metre onto concrete and onto wood. `measure=DIR` measures a directory with the same numbers. All
20 are below full scale, hold only finite samples and clip 0 samples.

| item, floor | peak / RMS round 1 | peak / RMS round 2 | T30 round 1 | T30 round 2 |
|---|---|---|---|---|
| steel bar, concrete | -9.4 / -30.3 | -7.2 / -35.4 | 1.96 s | 0.13 s |
| steel bar, wood | -10.3 / -33.0 | -8.8 / -40.7 | 1.02 s | 0.10 s |
| steel pipe, concrete | -7.7 / -31.3 | -9.1 / -37.1 | 1.80 s | 0.12 s |
| steel pipe, wood | -9.2 / -34.2 | -8.8 / -41.3 | 0.99 s | 0.08 s |
| glass bottle, concrete | -11.4 / -37.7 | -11.6 / -40.3 | 1.36 s | 0.13 s |
| glass bottle, wood | -12.6 / -41.1 | -12.4 / -45.4 | 0.61 s | 0.09 s |
| wooden plank, concrete | -12.4 / -39.8 | -10.9 / -41.4 | 0.21 s | 0.12 s |
| wooden plank, wood | -10.8 / -40.7 | -12.5 / -42.6 | 0.22 s | 0.09 s |
| plastic box, concrete | -10.5 / -42.5 | -9.2 / -42.4 | 0.14 s | 0.13 s |
| plastic box, wood | -10.3 / -43.9 | -9.0 / -43.7 | 0.09 s | 0.09 s |

Octave levels over the first 300 ms, dBFS at 125, 250, 500, 1000, 2000, 4000 and 8000 Hz. The steel's clank is
in the first tens of milliseconds and then the floor's low ring is most of the 300 ms average; the glass's high
modes are just as short; wood's bands stay low and its tail is the dullest.

| item, floor | round 1 | round 2 |
|---|---|---|
| steel bar, concrete | -31 -31 -31 -31 -84 -81 | -43 -62 -59 -58 -82 -84 |
| steel bar, wood | -31 -31 -31 -31 -83 -80 | -48 -56 -76 -77 -77 -74 |
| steel pipe, concrete | -32 -63 -32 -32 -32 -80 | -43 -62 -57 -76 -75 -83 |
| steel pipe, wood | -32 -70 -32 -32 -32 -80 | -46 -70 -66 -86 -89 -87 |
| glass bottle, concrete | -48 -66 -81 -36 -44 -54 | -47 -65 -80 -71 -77 -106 |
| glass bottle, wood | -55 -75 -88 -36 -44 -53 | -55 -73 -88 -92 -105 -107 |
| wooden plank, concrete | -47 -56 -71 -108 -108 -105 | -45 -53 -66 -81 -79 -76 |
| wooden plank, wood | -54 -55 -68 -106 -106 -104 | -53 -53 -68 -84 -81 -78 |
| plastic box, concrete | -46 -64 -78 -108 -108 -99 | -46 -64 -78 -113 -112 -98 |
| plastic box, wood | -53 -72 -86 -110 -110 -100 | -53 -72 -86 -114 -113 -98 |

Predicted modes and measured tail peaks (the floor's own ring near 160-400 Hz is beside the item's, as both things
ring; the measured peaks are within the synth's and the section's few per cent):

| item, floor | predicted (strongest) | measured tail |
|---|---|---|
| steel bar, concrete | 700, 1161, 1727, 3214 Hz | 713, 1182, 1753 (floor 168, 394) |
| steel bar, wood | 699, 1154, 1727, 3217 Hz | 708, 1182 (floor 133, 195) |
| steel pipe, concrete | 648, 1270, 2108, 4387 Hz | 661, 1288, 2140, 4458 (floor 168, 394) |
| steel pipe, wood | 650, 1274, 2114, 3152 Hz | 658, 1293 (floor 195) |
| glass bottle, concrete | 1190, 3350, 6456, 10416 Hz | 1204, 3401, 6565, 10567 (floor 161, 401) |
| glass bottle, wood | 1189, 3358, 6459, 10425 Hz | 1201, 3416, 10576 (floor 182, 451) |
| wooden plank, concrete | 106, 291, 571, 948 Hz | 110, 297, 579 (floor 168, 394) |
| wooden plank, wood | 106, 291, 570, 942 Hz | 110, 297, 582 (floor 195) |
| plastic box, concrete | 7719 Hz | 7834 (floor 158, 404) |
| plastic box, wood | 7737 Hz | 7834 (floor 182, 451) |

The steel bar's 130 Hz mode is 37 dB below its strongest (a line dipole at ka = 0.03), and its tail falls 30 dB in
0.13 s rather than 1.96; the floor's ring near 170 Hz is what is left over the 300 ms. The bottle's 3.4 kHz mode is
the strongest and its 6.5 and 10.4 kHz modes are in the tail; on wood the support loss takes them in under 0.01 s,
so it is short and high. The plank's low modes stay weak and its tail is the dullest of the ten; the plastic box
is one compact mode at 7.7 kHz.

**Tests.** `ItemShapeTests` (16) now also hold a slender bar's low bending mode at least 12 dB below its kHz modes
(measured 37), the support loss carpet > concrete > metal and a carpet tail under a fifth of concrete's, the
half-sine spectrum's fall, the drop's blow and resonance both at the impact's level with per-mode gains, the gains
crossing the wire, and a moded `Ring` without gains rendering byte for byte as round 1 did. Every non-drop
`Between` caller and every non-drop Ring and Knock render still match their old copies.

**Wire.** The wire hash moved from `dc55222e4e23` to `91d439b602bb` (the appended `TransientSound.ModeGains` and
the Acoustics and Sound laws), so the server and the Windows client deploy together. The door fingerprint is still
`d163818bf3ff`; no door model file moved and the door render fingerprints pass unchanged.

### 18.14 Step 8, scrape and roll: the law and the lab (2026-12-01)

A contact that lasts is heard from the two surfaces' roughness shaking the two bodies. Sliding and rolling differ
only in how the roughness gets in; after that both drive the item's modes (`ItemModes.Free`, as a drop's), the
floor as a plate and, rolling, the item moved as a whole. `OpenFPS.Sound/Core/ContactNoise.cs` holds the law and
`ContactNoiseVoice.cs` plays it; nothing in either names an item. Lab only: no server or client code calls them
yet, so nothing in the game is heard differently.

**Sliding.** The power put into vibration is a measured share of the friction power. The anchor is Le Bot,
Bou-Chakra and Michon (Tribology Letters 41, 2011, 47; HAL hal-00573945), Table 1: stainless sliders on 2 mm plates
at Ra 5 µm and 6 cm/s put 0.26 to 0.57 per cent of mu N V into vibration; the middle at their 62 g slider is the
anchor. It is scaled by load (N^0.57, their thick slider against the thin), speed (V^(2 x 0.83)) and roughness
(Ra^2) from Ben Abdelounis, Le Bot, Perret-Liaudet and Zahouani (Wear 2010; HAL tel-00564502), held to the
measured range (0.01 to 0.12 m/s, 1 to 15 µm; past the top speed only V grows), and never more than 2 per cent of
mu N V. The shocks last 1e-4 s on steel (Dang, Perret-Liaudet, Scheibert and Le Bot, arXiv 1310.5252); a softer
pair's last longer as a Hertz contact's time does, E*^(-2/5) (Johnson, Contact Mechanics, 1985, 11.4), with the
same impulse, so a soft pair loses its top: 0.67 to 0.88 ms for wood, 0.17 for steel on concrete, 3.9 for
carpet. The power is shared between the bodies by mobility (Cremer and Heckl, Structure-Borne Sound, 5.7), and the
sliding contact damps the item's modes while it rubs (eta_c omega = 1700 s^-1 over the face, Le Bot Table 1).

**Rolling.** The round thing follows the floor's profile through the contact's spring (Thompson, Railway Noise and
Vibration, 2009, chapters 5 and 6; Southampton ISVR TM 859). The profile is self-affine, H = 0.8 (Persson, J. Phys.
Condens. Matter 17, 2005, R1), Rq = 1.25 Ra, flat below a 2 mm roll-off (an estimate: the table holds only Ra).
The patch averages away what is shorter than it (Ford and Thompson, J. Sound Vib. 293, 2006, 237); the contact is
a line for a cylinder and a point otherwise (Johnson 4.2, 4.3). The force can pull no harder than the weight
presses: past it the thing leaves the floor. The whole item radiates as an oscillating sphere of its volume (Fahy,
Sound and Structural Vibration, 4.5).

**Three rules found by the renders.**
- A porous floor is a covering. It makes the contact (its modulus, its shocks), and the structure under it is the
  plate and its unevenness is the texture: the carpet's own 2 mm is its pile, the soft layer, not a profile to
  climb. As its own 0.2 m plate the carpet was a light membrane and a rolled drum on it was 97 dB at a metre,
  louder than on concrete. With nothing known under a covering, the floor radiates nothing.
- The item's mobility is never less than its wall's as an infinite plate (Cremer and Heckl 5.4: a finite body's
  mean mobility is its infinite counterpart's). Counted from the few modes worked out, a 1.2 mm drum shell was
  as stiff as a block in the top bands and a 1 µm roughness pulled its whole weight.
- A mode rings at its own width once the rubbing stops; the voice had kept the sliding contact's width.

**Measured** (`--scrape-roll`, game level as an engine is: the loudest second is the declared level, 16 dB under
full scale, placed by the shipped hearing; levels at a metre, from `levels.txt`):

| thing | wood | concrete | carpet on concrete |
|---|---|---|---|
| wooden block 2 kg shoved at 3 m/s / dragged at 0.5 | 78.9 / 74.9 | 70.4 / 67.5 | 59.5 / 56.2 |
| plastic box 1 kg shoved / dragged | 72.7 / 69.6 | 67.2 / 65.1 | 55.4 / 53.1 |
| steel bar 4.9 kg shoved / dragged | 69.0 / 66.3 | 70.5 / 68.7 | 43.1 / 40.7 |
| glass bottle 0.5 kg rolled at 1 m/s | 67.4 | 72.4 | 65.2 |
| steel pipe 2.7 kg rolled | 74.8 | 77.7 | 70.2 |
| steel drum 19 kg rolled | 57.0 | 88.8 | 68.9 |

The bottle at 0.3 m/s on concrete is 71.1, within 1.3 dB of 1 m/s: on 0.5 mm concrete both pull its whole
weight. With the anchor's steel shocks unsoftened the wood drags are 3 to 4 dB louder and flat to 4 kHz (the three
"steel-shocks" files, the bracket for Cody's ear). No file clips, none holds a non-finite sample, and none clicks
after the landing (second difference against its 33 ms median).

**Tests.** `ContactNoiseTests` (12): the voice plays a band and a mode within 1.5 dB of what it was set; sliding
grows with speed, load and roughness and never passes 2 per cent of mu N V; a softer pair's shocks are longer and
its 2 kHz ten times down; a carpet radiates through what it lies on and nothing without it; a mode rings on a tick
after the rubbing; nothing is heard at rest; a rolled drum ten times rougher than 1 mm is not louder, and 1 µm is
20 dB quieter; every pressure finite.

**Wire.** Unchanged: the law and the voice are in `OpenFPS.Sound/Core`, which the wire hash leaves out, and the
lab and tests are not hashed. The door fingerprint is unchanged. `BodyWorld` gains no cylinder: the lab rolls
capsules on their sides, whose middles meet the floor along the same line.

**Left for the game, and Cody's decisions.**
1. The delivery. A lasting contact is not a `TransientSound`. Recommended: a contact message (begin with both
   materials, what lies under a covering, the item's mass and shape and where; then the load, slip and roll each
   tick; then end), the client building the pair off the placement thread (`Prepare` holds the modes) and hearing
   each tick there. It moves the wire hash, and `BodyWorld.AddCylinder` goes in with it.
2. Carpet's modulus. The table's 10 MPa is its backing; pile is nearer 0.1 to 1 MPa. On 10 MPa a 19 kg drum
   bounces near 60 Hz and the carpet roll stays 69 dB. A pile modulus of its own would quiet it, but the field
   is in the hashed materials and the bulk figure feeds the approved carpet footsteps and drops.
3. The shocks: softened by Hertz (as built) or the steel anchor's (the bracket).
4. The absolute levels: a 2 kg block shoved over wood at 79 dB at a metre is loud; the anchor is a steel slider,
   and nothing measured for wood or plastic has been found yet. The rolled drum is 89 dB on concrete and 57 on
   wood: concrete's 0.5 mm Ra makes it pull its whole weight, where wood's finer face does not. Whether 89 is a
   steel drum rolled over rough concrete is for the ear.

**Heard, and redone (Cody, 2026-12-01).** The renders "just sound like white noise", and the tyre squeals are not
real either. An averaged spectrum through noise has the level and not the events. Step 8 is redone as a contact
solved in time, one rule with drops, rolls, bounces, the air inside a ball and crumpling paper: docs/CONTACT_IN_TIME.md.
The law above stays as its level check.

Cody, 2026-12-01: 1, the contact message, as recommended. 2, carpet's pile gets a modulus of its own, used only for
what lies on it, so the approved footsteps and drops keep the bulk figure. 3, the shocks softened by Hertz, as built.
4, the levels are too loud ("that seems a bit loud"): the 79 dB shove over wood and the 89 dB drum on concrete come
down to a sourced figure, not by ear. The solved-in-time drags and rolls both pass (docs/CONTACT_IN_TIME.md), so the
game's scrape and roll are the solver's, and ContactNoise stays as the level check.

### 18.15 Step 10 surveyed: vehicle shells in the acoustic scene (2026-12-05)

Behind `LabLevers.VehicleShells`, built off by default and turned on when Cody approved the renders (2026-12-05); `OPENFPS_VEHICLE_SHELLS=0` turns it off, and off nothing changes.

**Survey.**
- Readers of `VehicleShadow`: `AudioWorld.Voices.Shadowed` (every owner's path), and the voice-request sites in
  `AudioWorld.cs`. Readers of `CabinWalls`: `AudioWorld.CabinEnclosure` (the ridden vehicle's closed-cabin loss, the
  open and doorway uplift) and the per-source cab path in `AudioWorld.Voices.cs`.
- Where vehicle sources are placed: `HeardPoint` (where a voice is heard from) and `src.Emission` (the point on the
  vehicle). Both were in the vehicle's body, so a shell would have hidden them from the ear.
- Thread: the worker (`AsyncAcousticWorker`) traces and commits. A third top scene, Direct, holds the tile instances
  and the vehicle shell instances; only the worker touches it, so no commit happens on the placement thread.
- Triangles per kind: school_bus 28; boxer4, diesel_truck, step_van and v10 36 each. All 46 vehicle kinds: 184
  meshes, 6000 triangles.
- Cost with 40 moving vehicles and 48 sources, 200 steps (`--vehicle-shells`): city, move and commit 0.89 ms mean,
  4.19 ms worst; the trace 0.22 ms mean without vehicles, 0.28 ms with. Speedway: commit 0.49 ms mean, 3.88 ms
  worst; trace 0.12 ms without, 0.19 ms with. On flat ground, 0.09 ms mean, 0.13 ms worst. The worst is the first
  commit of a step that moves everything; it is on the worker, never on `AudioWorld.Tick`.
- Far-vehicle rule: beyond 100 m, or beyond the 48 nearest, a vehicle is not in the scene and keeps the Maekawa
  `VehicleShadow`.

**As built.**
- Each vehicle's `BodyShell` is an instanced mesh. `iplInstancedMeshUpdateTransform` moves it each step; one commit
  for all. A new instance is enabled from creation, so it is disabled at once.
- A vehicle's own sources are projected out along the ray to the ear to the shell's outside (`VehicleShells.Outside`)
  and the worker re-places them at the vehicle's pose each step (`OwnerBody`, `OwnerLocal`), so the shell is not
  between a vehicle and its own voice but is between it and others.
- Calibration. One crossing of a shell takes what `CabinWalls.LossDb` says for a closed cabin
  (`ShellCrossingExponent = 1.5` cancels the material index's power of 2/3). Seat to street: school_bus
  -18.5/-21.8/-21.9 dB (150 Hz/1 kHz/4 kHz); boxer4, diesel_truck, step_van -19.9/-25.7/-26.0; v10
  -20.7/-29.7/-30.4. A line through a whole body crosses twice, at 1.5 times the dB (bus across
  -27.8/-32.7/-32.9). A vehicle with no cabin gets thin sheet materials.
- The ridden vehicle's `CabinEnclosure` keeps only the open and doorway uplift once the vehicle is in the scene.
- Steam Audio has no diffraction. The shell alone took a car behind a bus to -28/-33/-33 dB where the Maekawa
  model gave -3/-8/-14, and a real bus does not shut a car out so deep. So `VehicleShadow` stays for vehicles in
  the scene as the sound that goes round: the barrier's gain and the through-body gain add as power, never above the
  unobstructed level (`VehicleShadow.Leak`).

**Retire or stay.** `VehicleShadow` stays: for vehicles outside the scene (the far rule) and as the diffraction leak
for those inside, since the scene cannot bend sound over a roof. `CabinWalls` stays as the source of the shell's
calibration and for the open and doorway uplift. Neither is retired; the measurement is the bus case above.

**Measured in renders (AudioLab `--vehicle-shells-render`, flat ground, one fixed ear).** Before and after per
scenario, per-second level with the bus's own voice muted so only the car is heard: with the leak, the car behind the
bus stays within about 1.5 dB of the Maekawa-only render while the bus is between (0.5 to 1.3 dB lower), as designed:
the shell adds the real through-body path and an occluded line, and the leak keeps the depth where it was.
Without the leak it fell 20 dB deeper in every band. The cab render is dominated by
the cab's own engine, so the street outside is a small change (under 0.1 dB overall) and is heard only in the
bands. Two renders of the same scene differ by up to 7 dB in the seconds a car passes by (a timing wobble of the
file clock), so a pass-by level compared between runs needs the path's own numbers: for the lone car in the open,
occlusion 0 and EQ 1.0 in both modes at every step, so its own voice is not changed by its shell.

**Decision (Cody, 2026-12-05):** the renders in ~/openfps-listen/vehicle-shells/ are approved: "vehicle shells also sound good I heard those too". The lever stays as built, off by default; turning it on by default is for the reviewer.

**Wire hash and door fingerprint:** neither changes (no component, no door).
### 18.16 Step 9, people as eleven parts (2026-12-05)

A person is eleven parts: hips, trunk, head, two upper arms, two forearms with hands, two thighs, two lower legs with
feet. Struck, a part takes the impulse and the joints hold the pose. Knocked down or dead, the muscles let go and the
body falls as one, and its sound is the parts' real contacts. This replaces the scripted `BodyFall` behind a lever.

#### 18.16.1 Surveyed

- `CombatService.BodyFall` (called from `Kill`) sends two scripted impacts at the dead person's feet: the knees from
  half a metre, and the trunk from a metre 0.45 s later and 0.6 m on, both through `ImpactAcoustics.Between` with
  "Skin" on the floor's material. One sound for every death, on any floor, with no slope, wall or speed in it.
- The client hears nothing else of a fall; the walk's footsteps stop (the person is dead) and the body entity stays
  where the Transform says. A bullet that hits does not move the person at all.
- Which people get live parts: all 352 of the city's walkers cannot be live (below). The rule is that a person is
  parts when something happens to their body: a hit that lands on them, or a kill. They are released when the body
  rests, or after 20 s, or when the person is gone. Near-player kinematic parts (everyone within about 6 m following
  the walk's pose) are designed and not wired: a hit makes the parts then, with the pose the walk has at that moment.
- Measured cost (server tick, one thread, Release not assumed, `BodyWorld` only): making a person 0.07 ms (the first,
  6.8 ms of warm-up); following kinematically 1.49 ms a tick for 50 people and 6.66 ms for all 352; fallen and
  dynamic 2.2 ms for 10, 5.7 ms for 50, 29.5 ms for 352; disposing 352 takes 11.4 ms. A tick has 33 ms. So hits and
  kills on demand are cheap, 352 kinematic followers cost a fifth of a tick, and 352 fallen bodies at once are over
  budget, which the rule never asks of the server.
- The replays' exposure: nothing in the stored streams touches people as parts. PeopleReplay (run) is unchanged, and
  DrivingReplay, RailReplay, MovementReplay and PhysicsCrossMachine pass unchanged, plain and on four processors. With
  the lever off the server's behaviour is the old one, so no stored stream moves.

#### 18.16.2 The plan, as data

`OpenFPS.Physics/BodyPlan.cs` holds `BodyPlan.For(heightMetres, massKg)`: each part's mass, shape, centre of mass,
joint place and limits, scaled from the person's height and mass, with each source named in the file.

- Segment lengths and joint heights from Winter, Biomechanics and Motor Control of Human Movement (table 4.1, after
  Drillis and Contini): shoulder 0.818 h, hip 0.530 h, knee 0.285 h, ankle 0.039 h.
- Mass fractions and centres of mass from de Leva, J Biomech 29:1223-1230 (1996). Upper arm 2.71% and forearm with
  hand 1.62% were checked against a reproduction of the table. The other fractions are from memory of the table
  and sum to 100%; check them against the paper before they are relied on.
- Densities from Dempster (1955) in Winter (hand 1.16, forearm 1.13, upper arm 1.07, foot 1.10, leg 1.09, thigh 1.05,
  head 1.11, trunk 1.03 g/cm3), which give each limb its radius from its mass and length.
- Joint limits are the ranges of motion from the same textbook tables: hip, knee (flexion 135, no extension), shoulder
  and elbow. The knee is a hinge to within 3 degrees.
- A part is a capsule (limbs, head) or a box (hips, trunk), each with the person's mass at its fraction: the masses sum
  to the person's (a test).

Assumptions, not sourced: a joint's strength is 3 times the limb's weight at its lever (`JointStrength`); the reach of
a recovering step is 0.75 of the leg (`StepReach`); the drive's hold frequency 4 Hz and damping 1 while held, 0.15 limp;
the knee's solver tolerance 10 degrees under 400 N m; the shoulder's swing capped at 170 degrees by the solver; the
walk pose's swing capped at 40 degrees. Each is one named constant to change.

#### 18.16.3 Built

- `BodyWorld.Joints.cs`: six-degree-of-freedom joints with fixed translation and limited rotation, collision groups so
  a person's own parts do not collide, `AddImpulse`, `AddTorque`, motion switches. The binding has no motor targets, so
  the drive is my own: a proportional-derivative torque to each joint's pose target, using the part's principal
  inertia about the axis, applied equal and opposite to child and parent.
- `BodyPose.cs`: the walking pose from `Gait.StepLength`, which `StrideAccumulator` now uses too (its values did not
  change): swing from stride, hip extension 20 degrees, and the hip lifted so the stance foot stays on the floor.
- `Ragdoll.cs`: modes Following (parts are kinematic, set to the pose), Held (hips follow the person, the other parts
  dynamic and driven to the pose; let go after 0.6 s), Down (limp: the drive is damping only). `Strike` puts an impulse
  on the nearest part. It fells if the speed the hit gives the whole body, over sqrt(g / (0.55 h)), is more than the
  step reach (Hof, Gazendam and Sinke, J Biomech 38:1-8, 2005: the extrapolated centre of mass), which is about
  2.25 m/s for a 1.75 m person. A bullet's momentum (3 N s on 75 kg) is 0.04 m/s: it jolts the limb and does not fell.
  A kill makes the body limp.
- Server: `PeopleBodies` (new) makes, drives and releases the parts; `BodyWorldSystem.TryFell` and `TryStrike` are
  called from `CombatService.Kill` and the bullet's body hit; the sound is each part's first contact through
  `DroppedThings.Impact` (the person is "Skin", the floor the panel the drop law uses). Part-to-part contacts are not
  events. Lever: `BodyWorldSystem.BodyFalls`, env `OPENFPS_BODY_FALLS=1`, off by default, so the scripted fall plays
  until Cody approves.
- Tests (`RagdollTests`, `PeopleBodiesTests`): masses sum; joints hold their limits; a light impulse does not fell and
  a heavy one does; a fallen body rests; the fall's digest is the same on one and four processors; with the lever off nobody becomes parts;
  a killed body is heard through its parts and leaves the world; a light blow jolts and a heavy one fells.
- Renders: `AudioLab --body-falls`, in `~/openfps-listen/body-falls/` with a README, parts beside scripted on
  concrete, grass and carpet, walking, down a stair and against a wall. The head arrives last and loudest (about 91
  dB); a light hit makes no floor sound.

#### 18.16.4 Not done

Near-player kinematic parts (the pose followed for people within about 6 m, so a hit finds parts already in place)
are designed and not wired. A hit makes the parts from the pose at that moment, which is the same for a hit and
costs nothing until then.

### 18.18 Step 11 surveyed: door leaves as hinged bodies (2026-12-05)

Step 11 makes a swinging leaf (Hinged, PushBar, GlassPushBar, GlassPull) a body on a hinge. This is what reads and
writes a leaf today, and what the build keeps.

**Where a leaf's motion lives.** `DoorSystem.Step` (OpenFPS.Server/Systems/DoorSystem.cs) runs before `ParentSystem` on
the server tick. It lerps `DoorComponent.Openness` toward `Target` (`NextOpenness`, `TravelSeconds`), writes the leaf's pose
from the openness (`Place`: about its hinged edge, into the `ParentComponent` or the `Transform`, then `MoverPoses.Moved`),
fires the mechanical events (`Events`: Closer, Swing, Latch, and so on) and re-sends the portal's aperture when it has
changed by 15 percent. `Behave` holds a closer while somebody stands in the doorway and starts the closer after
`ClearSeconds`; `FirstInTheWay`/`Sweeps` stop a leaf at a person ("nobody is swept aside"); `TurnTheKey` holds it while a key turns.

**Who reads the state.** `Openness`, `Target` or the pose: the portal aperture the client builds its acoustics from
(`PortalComponent.ApertureSize`, announced through `SyncAudioComponent`); the client's triangle world through the leaf's
`Transform` and `MoverPoses` (`TriangleWorld.WithMoverPoses`) and the server's through `SyncGeometry`; `CommandHandler.Doors`
(/open, /close, door lists); `ServerPeopleView.OpenEnough` and `DoorManners` (a person walking through a door asks whether
it is open enough and opens it, `Set`); `CharacterSystem` (pedestrians); `VehicleSystem.Parking`; `CompositeService` (a
composite's door starts shut); `OccupancyService` (`EdgeSpeed(width, 1.1, 0.5)`, a fixed close for a crowd); the editor's
`LiveState`; `MapManager.cs:594`. All of them read `Openness` and the entity pose, so a body that writes `Openness` and the
pose each tick through `Place` changes none of them. `LatchZone` (0.12) and `DoorAcoustics.EdgeSpeed` are used by
`DoorSystem` only (and the lab's `DoorOpeningSpike`).

**What is replicated.** The wire carries the leaf's `Transform`/`ParentComponent` pose and the portal aperture, as now. No
field is added: the body's own state (angle, rate, mode) lives on the server and is not sent. The client hears a door only
through the events (`door:KIND:EVENT` labels with the render key) and the aperture.

**Each kind today.**

| kind | hand | closer | latch (today) |
|---|---|---|---|
| Hinged (knob, 0.9 s) | lerp at 1/0.9 openness per s, whatever the hand | none | arrival; `KnobDoorSound` picks Gentle 25 %, Normal 55 %, Hard 20 % by dice |
| PushBar (1.4 s) | lerp | after 1 s clear; sweep 4.5 s, last 12 percent at `SwingSeconds` (1.12 m/s at 1 m) | arrival; `PushBarSound` keyed by variant (entity id mod 4) |
| GlassPushBar (1.1 s) | lerp | sweep 4.5 s, latch zone at `SwingSeconds` | arrival; `GlassDoorSound` |
| GlassPull (1.0 s) | lerp | sweep 4.0 s | arrival |
| sliders, lifts | geared motor | none (powered) | none |

The latch zone of the game's closer comes in at 1.12 m/s, while the push-bar sound model's own closer comes into its latch
at 0.25, 0.35, 0.5 or 0.8 m/s by character (`PushBarDoor.Character(variant).LatchSpeed`, the glass door's 0.2 to 0.7). The game
and the model disagree by a factor of 1.4 to 4.5 today; a leaf on the closer's law cannot, because the latch valve holds the
rate (18.19).

**The sound models.** `PushBarDoor` and `GlassDoor` render only the closer's latch zone for a close (`ScriptCloserLatch`,
fifteen millimetres before the bevel meets the lip, at the character's latch speed); the sweep is not simulated, it is
the door's data (`CloseSeconds`). `KnobDoor` renders a close by one of four shuts, whose latch-edge speeds are
`StrikeSpeed`: Gentle 0.08, Normal 0.22, Hard 0.40, Slam 1.2 m/s. The sounds take only a key (variant, swing seconds, size, shut);
none takes the speed. The closer law (35 N m at the latch, 6 N m per radian, check valve 2 N m s; glass 30, 8, 2) is written in
each model as constants; they move to one home (`OpenFPS.Physics/DoorCloser.cs`, 18.19), so PushBarDoor.cs and GlassDoor.cs
change and `DoorModelFingerprint` changes with them, with no change to a rendered sample (the values are the same numbers).

**Leaf masses and inertias** (about the hinge, `m w^2/3`): knob door, 0.9 x 2.1 m hollow core, 13.4 kg and 3.6 kg m^2;
steel push-bar door 1.0 x 2.1 m, 46.6 kg and 15.5 kg m^2 (the city scales it to 1.1 m wide: 51.6 kg and 20.8 kg m^2); the glass front door
1.0 x 2.1 m of 12 mm glass in aluminium, about 52 kg. The city's 514 leaves are
already kinematic mesh bodies from step 7 (18.11: steady tick mean 0.107 ms). A door's mesh cannot be dynamic (Jolt has
no dynamic mesh), so the hinged body is a box of the leaf's size beside it, in a group that does not collide with its own mesh.

**The plan.** (1) The closer's law and the leaf's inertia are written once and read by the models and the game. (2) A leaf
is a body only while it moves or is held: a box, a hinge to a static frame and limits 0 to `SwingRadians`; at rest it is
removed and the leaf is the kinematic mesh, so standing leaves cost nothing. (3) A closer is the law's spring and valves as
a torque each step; a hand is a spring and damper toward its path; a hold is the same toward where it is. (4) The latch is
the leaf meeting its stop at shut; its edge speed is the leaf's rate a step before. (5) The server runs it behind
`OPENFPS_DOOR_BODIES=1`, off by default (the lever is a `BodyWorldSystem` property, like `OPENFPS_BODY_FALLS`; `LabLevers` is
the audio lab's class and a server lever cannot live in the Sound library). Off, `DoorSystem` is unchanged.

### 18.19 Step 11 as built: door leaves as hinged bodies (2026-12-05)

Built behind `OPENFPS_DOOR_BODIES=1` (`BodyWorldSystem.DoorBodies`), off by default. Off, `BodyWorldSystem.DoorLeaves` is null,
`DoorSystem` takes its old lerp path and nothing in any stream, replay or render changes (DoorBodiesTests checks the lerp is
still the lerp). On by default since Cody approved the renders (2026-12-08); `OPENFPS_DOOR_BODIES=0`
turns it off.

**Where it lives.** `OpenFPS.Physics/DoorCloser.cs` is the closer's law, the one home of 35 N m, 6 N m/rad and 2 N m s (glass 30, 8, 2),
read by `PushBarDoor`, `GlassDoor` and the game's leaves; OneConstantPerLaw fails a second copy. `OpenFPS.Physics/HingedLeaf.cs`
is the body: a box of the leaf's size and mass on a hinge to a static frame, limits 0 to `SwingRadians`, a group table that keeps the box off
its own mesh and frame (`HingedLeafKit`). Inertia is `m (w^2 + 4 h_t^2) / 3` about the hinge. `OpenFPS.Server/Systems/DoorLeafBodies.cs` holds the leaves
that are moving, per map. A leaf is made when something starts it moving (a hand, a closer, a hold) and dropped when it is shut
and still; a standing leaf is the kinematic mesh of step 7 and costs nothing. The box is the leaf less 5 mm of width and 1 cm of
height so it does not touch the floor or jamb it stands in; its masses are the models' (`KnobDoor.LeafMassKg` and the push-bar and glass equivalents).

**What turns a leaf.** A closer applies `DoorCloser.TorqueNm` before every step: the spring, the check valve against opening,
the latch valve holding the shutting rate at the character's latch speed in the last 12 per cent of the swing
(`LatchZoneShare`) and the sweep valve pacing the rest over `CloseSeconds`. A hand is a spring and damper toward a path that runs
at `SwingSeconds` (stiffness 170 per s squared, damping 0.7, at most 250 N at 0.9 of the width, the figures the sound models'
hands use) and is leashed to 0.2 of the swing ahead of the leaf, so a held-back leaf is not pushed past its limit by a runaway path.
A hold is the same spring toward where the leaf is. The latch is the leaf coming to its stop at zero: its edge speed is the
rate a step before, times the width. `SwingSeconds` stays the hand's intent; the legacy 25/55/20 dice is now the roll of the speed
the hand brings the leaf to the latch at (Gentle 0.08, Normal 0.22, Hard 0.40 m/s), and the shut that plays is
`KnobDoor.NearestShut` of the measured speed. `DoorSystem.HandLatchSpeedFor` fixes that speed for tests and renders.

**One tick of delay.** `DoorSystem.Step` runs before `BodyWorldSystem` on the server tick, so a leaf's openness, its latch event
and its sound lag the drive by one tick (33 ms). Every latch below includes it.

**In the swing.** A thing in the swing is met by contact: items lying within half a metre of a moving leaf's disc become bodies
for as long as it is near (`WakeItemsInTheSwing`, since a resting item is not a body), and the leaf stops against them. A person is
not a body; the existing doorway rule (`InTheWay`, 18.18) holds the leaf, and a hold drive keeps it where it is. A body in the way delays a shut and nothing else
does.

**Measured.**

| What | Figure |
|---|---|
| Closer from fully open, steel leaf, bare body (test rig) | latch at 4.633 s, edge 0.349 m/s (the law: 0.35 m/s), inertia 15.6 kg m^2 |
| `PushBarDoor`'s own closer, same character | first contact 42.9 ms, bolt in at 88.9 ms into its latch zone; the body stops at 100.0 ms at 0.350 m/s |
| Game push-bar leaf on the server, fully open | latched 4.67 s after release; the law gives 4.50 s |
| Same, lever off (the lerp) | 4.13 s; glass pull 3.67 s off, 4.17 s on; push-bar held 3 s then released 7.13 s off, 7.47 s on |
| Knob door, hand, Gentle / Normal / Hard | latches at 2.73 s, 1.50 s, 1.20 s; shut played 0 / 1 / 2 as asked (lever off: latch 0.90 s, shut by dice) |
| Cost, default map, per server tick | 10.6 us with nothing moving, 162 us with one leaf closing |

The 0.2 to 0.5 s the bodies take over the lerp is the latch valve: the game's old closer came into its latch zone at 1.12 m/s, the model's character is 0.25
to 0.8, and the law cannot do otherwise. A gentle hand shut takes 2.7 s because 0.08 m/s over the last 12 per cent of the swing is 2.1 s; that
is the speed the approved Gentle shut was rendered at, and is for Cody's ear (below). The city's 514 leaves were not run as one load: standing, none is a body by construction
(DoorBodiesTests, a leaf at rest is not a body); the cost of moving ones is per leaf, 0.15 ms.

**Fingerprints.** The wire hash moves from d848bb06f9e3 to baa199a66463 (server and Windows client deploy together). The door fingerprint moves from 2d28dcef761d to 78280b9a66fa because
`PushBarDoor.cs`, `GlassDoor.cs` and `KnobDoor.cs` now read `DoorCloser`, and `DoorCloser.cs` joins the files the fingerprint hashes
(`DoorModelSource`), so a change to a closer's numbers renames the stored renders; no sample changes (the numbers are the same) and the render
fingerprint tests and the door prewarm tests pass. A server's stored door renders are made again under the new name. The cart fingerprint is unchanged (44aa37215864).

**Decisions taken (Cody's to change).** (1) The lever lives on `BodyWorldSystem`, not `LabLevers`, since the Sound library cannot hold a server lever. (2) A hand's shut speed is
the old dice, as the person's intent; the sound follows the measured speed. (3) Sliding doors, lifts and powered doors stay as they were. (4) People are held by
the doorway rule, not by body contact, until step 9's parts are in the server world. (5) Glass pull doors exist only on
Magnolia and Albany, so their listening spot is there.

**Left.** The city as one load with the lever on has not been timed. The gentle shut's length is a question for the ear. A stuck leaf (a body not
let go of) is dropped when it stops, but a leaf held shut by a locked or turning key shares the hold drive and has no test of its own.

### 18.20 Stage 5 surveyed: moving air and loose layers (2026-12-05)

Survey and plan for stage 5, and the first slice's plan. It was written on main `86284da8` (branch
`moving-air`), after step 11. Nothing a player hears changes in this slice: the field is built, fed and
measured, and no reader names it yet.

**What exists today.**

- `WindField`, `WindAir` and `WindWeather` (`OpenFPS.Physics/Wind.cs`) are the weather's air: the mean
  ten-metre wind, the log law with height (z0 0.15 m), five carried eddies from 180 m to 5 m, hashed from a
  lattice and read at a UTC second. Horizontal only. Nothing in it knows of a building or a moving body.
  `WindWeather` ramps between one-second broadcasts; every client and the server's bullets read the same
  field at the same second.
- `AirSample` (`OpenFPS.Physics/PhysicsState.cs`) is the value type of 4.5: a place, a moment, a velocity,
  a turbulence intensity and a pressure deviation. `AirSample.Of` fills it with the weather alone and
  zero pressure. Its only reader is the server's bullets (`CombatService`); nothing that makes sound reads
  it.
- `EarWind` (`OpenFPS.Sound/EarWind.cs`) reads `WindWeather` directly: the level at each ear, direction and
  spectrum from the weather's gusts and the head's own movement. It has no shelter and no local
  disturbance. Its numbers are published and the renders were approved on the weather alone.
- Foliage and fire read the weather directly too: `FoliageSynth.ReadWind` calls
  `WindField.SpeedAt` at each bough, `FireSynth.ReadWind` at each flame, and `FireSpread`'s lean, rate of
  spread and flame shape call `WindField.VelocityAt` at their cells. `OpenFPS.Environment/AirLayers.cs`
  holds the wind's and temperature's profile for refraction; it is not local air and does not move a leaf.
- `VehicleShadow` (`OpenFPS.Audio/Acoustics`) is a sound barrier only. A vehicle is a box in the physics
  and a shadow in the acoustics; it moves no air.
- The water and ground state are the pattern a ground layer follows. `RoadWater` is one store per map,
  stepped by the server and sent whole; `PuddleField` is per road cell; `Runoff` is a ladder of
  reservoirs; `GroundWater` holds the drainage lines and ponds. `LandCoverMaterials`
  (`OpenFPS.World/OneWorld/LandCover.cs`) maps ESA WorldCover's classes to ground materials: tree cover
  and mangroves are `Foliage` (the forest floor, leaf litter for footsteps); grass, dirt, asphalt and
  water follow. There is no leaf-litter layer; leaves exist only as that material name.
- The server already holds what a disturbance needs. A vehicle has `Transform` (at the road, nose along
  its yaw), `ColliderComponent.Size` (width, height, length, or a wingspan for an aircraft),
  `VehicleComponent.Speed`, and `Velocity.Linear`; a driven car has `DriveComponent.Speed` and `Heading`;
  a player has `PlayerComponent`, a body collider and `Velocity.Linear`. The traffic step and
  `DrivingSystem` write these before `OccupancySystem`; a person running is the same body at
  `BodyConstants.WalkSpeed` (4.5 m/s) or a sprint.
- There is no air field of disturbances, no shelter factor, no leaf-litter store and no reader of them.

**The air field's shape.** One `AirField` per world in `OpenFPS.Physics`, beside `WindField`: the
weather, plus a list of a few dozen `AirMover`s near the listeners, each analytic. It is not a fluid grid
and it is never stepped as one. A mover carries its id, its box (centre, size, yaw), its velocity and its
length; its frontal area is width times height. `AirField.Sample(weather, at, heightAboveGround, seconds)`
returns the one `AirSample`: the weather's `AirSample.Of`, plus the sum of the disturbances at that point
and moment. The sample is allocation-free; the list is the only state.

A moving body makes three pieces, all seeded by a stable hash of the map id and the mover's id, never by
a clock and never by a shared `Random`:

- **The pressure pulse ahead and beside.** The air displaced by the body's frontal area: a flow away from
  the nose, strongest just ahead and beside the front, decaying with distance squared from the body's
  near face. Its pressure is `½ ρ U² Cp` with a positive stagnation coefficient ahead (a blunt bus,
  0.5 to 1.0) and a suction coefficient beside (about -0.3). The near-side cross-stream gust at a
  distance is fitted to the published peaks below; at the side it is about `U A / (2π r²)`, where `A` is
  the frontal area and `r` the distance from the body's centre, so a bus is felt further out than a car
  and a faster body is felt as `U` squared in pressure and as `U` in speed.
- **The turbulent wake behind.** A momentum wake dragged along the body's way: along the motion, a
  velocity of `U Cw (H / d)^¾` at distance `d` behind the tail and height `H`, spread laterally as a
  Gaussian whose width grows with `d`, and vertically over about a body height. The ¾ is the block
  vehicle's measured decay (Eskridge and Thompson, EPA Fluid Modeling Report 13); the turbulence
  intensity of the wake falls as `(H / d)^½` and is added to the weather's. A hashed eddy term of the
  body's size gives the wake its unsteady sideways buffet; because `d` grows as the body moves, the
  buffet at a fixed point dies with the passage in the measured way without any stored history. It is
  the bus's wake "several metres a second at the kerb that dies away over seconds" of 5.2.
- **The weather's wind**, added vectorially, with the larger of the two turbulence intensities. Still air
  with no mover samples exactly the weather's `AirSample`, as before.

The field is deterministic: the same movers, weather, point and second give the same sample on every
machine. It does not feed back into a body in this slice, and nothing that makes sound reads it.

**Shelter from the triangle world.** The weather's wind falls behind solids. `AirShelter` in Physics
takes the `TriangleWorld` (Geometry) and a point, casts a small fan of rays upwind and returns a factor
0 to 1 and the distance to the nearest solid; a wall within a metre is nearly full shelter, and the
acoustic map's openness is a first guess where no ray is wanted. The fan is cast on the worker or off
the tick, cached per listener while the geometry and the weather's direction hold (a metre of movement
or half a second of turn), and never on `ClientAudioSystem.Update`. The wind's own eddies are sheltered
too, so a doorway is calm and a roof edge is not. The same factor will scale the disturbances where a
mover is behind a wall from the listener.

**The leaf-litter layer.** `LitterField` in `OpenFPS.Environment` is the first loose layer, following the
water's pattern: one store per map, per ground cell, as data. A cell holds its kind (leaf litter, grit,
snow, sand), its cover and depth, its moisture and how much is aloft. It is seeded from the land cover:
tree cover and mangroves become leaf litter, with the season and the weather's moisture setting depth
and wetness; no per-map or per-place special case. Dry broad leaves lift at the threshold below; wet
ones not at all until they dry; lifted litter is carried by the field's `AirSample` at the surface and
set down when the air falls under the threshold. The server owns what lies where and the clients own
what flutters; the layer is sent as the road water is, or made from the same map data on each side, and
the flutter is a deterministic function of the layer, the air and the world time. It is heard as texture
events at the lift-and-land rate, and read by footsteps and tyres as the surface's top layer. It is not
one object per leaf.

**Every reader and what it will read.**

| Reader | Today | In stage 5 |
|---|---|---|
| `EarWind` | `WindWeather` at the head | `AirSample` at the head: weather plus disturbances, sheltered; the same weather-only answer bit for bit |
| `FoliageSynth.ReadWind` | `WindField.SpeedAt` at each bough | `AirSample` speed at each bough; the leaf and bough motion below it unchanged |
| `FireSynth.ReadWind`, `FireSpread`'s lean and spread | `WindField` at each flame and cell | `AirSample`: the fire leans and spreads in the local air; spread still uses the weather's mean |
| Flags, loose things, later | none | `AirSample` at them |
| The server's bullets | `AirSample.Of` (weather) | optionally the same field along the flight, once vehicles are fed; not in this slice |
| Footsteps and tyres | the ground material | the litter layer's top, where one lies |
| The litter's own texture | none | the air at the surface, at the lift threshold |

Nothing else reads the field. The voices, doors, renders and stored streams are not touched.

**Where each piece lives, by the EnginePackages layers.** `AirField`, `AirMover` and `AirShelter` are
Physics (layer 1, which references Geometry, Materials and Schema only). `LitterField` and its laws are
Environment (layer 2), which references Physics; the seeding from `LandCoverMaterials` is done by the
server (game, layer 9), since World (layer 5) is above Environment and the layer must not learn to read
it. `AirFieldSystem` (the server's feed) and the reader wiring are the game (Server, Client.Core, the
lab). EarWind, FoliageSynth and FireSynth stay in Sound (layer 3); FireSpread stays in Environment. No
new project reference is needed: Physics gains nothing, and Environment already references Physics.

**Threads and cost.** The server gathers movers after the last movement of a tick (traffic, characters,
driven cars, doors, bodies and occupancy all have moved): one query of the map's vehicles and players,
O(bodies), and no sampling. The budget is 0.05 ms on the city's traffic, and the stop-and-ask line is
0.5 ms. A client builds its own list from the snapshot off the placement thread (the worker or a
`PlacementThread.Heavy` job), keeps only movers near its listeners, and samples each listener on the tick
that needs one: O(a few dozen movers), no allocation, no ray cast, target under 10 µs a listener. The
shelter fan is the only heavy part and is cached off that thread. The litter's own step is the server's,
at a slower rate than the tick (once a second is enough for a layer that moves at metres a second), and
the client's flutter reads the stored layer per audio tick.

**Measured figures and their sources.** Every number below was read from the source named; none is
bought.

| Figure | Value | Source |
|---|---|---|
| Wake velocity deficit behind a block vehicle | decays as `(x/h)^-3/4`; turbulence as `(x/h)^-1/2`; profiles measured 10 to 80 heights downwind | R. E. Eskridge and R. S. Thompson, *Wake of a Block Vehicle in a Shear-Free Boundary Flow*, U.S. EPA Fluid Modeling Report No. 13 (open, nepis.epa.gov) |
| Vehicle wake measurement and theory near roadways | wake-passing is the largest component; 1 m eddies need 50 samples/s at 5 m/s | R. E. Eskridge and S. T. Rao, *Measurement and Prediction of Traffic-Induced Turbulence and Velocity Fields Near Roadways*, J. Climate Appl. Meteor. 22 (1983) 1431-1443 (open AMS PDF) |
| Cross-stream gust beside a truck | near the side, the cross-stream velocity V is about twice the along-stream U (1:16 truck models) | B. Ruck and P. Lichtneger, *Wind loads on flat boards and walls induced by passing vehicles*, GALA 2014 (open conference PDF) |
| Peak transient wind from a passing body | a 10 m/s scaled Ahmed body beside a wall at 0.75 vehicle widths gave a maximum transient wind of 10 m/s; simulation at 23 m/s gave 23 to 24 m/s at 0.75 W | Mineta Transportation Institute, *Experimental Investigations of Wind Shear from Passing a Vehicle*, report 24-44 / CA-MTI-2334, U.S. DOT ROSA-P (open) |
| Peak gust beside a passing pickup | 53.3 km/h (14.8 m/s), offset 1.35 m: 2.0 m/s peak wind-speed difference and 20 Pa pressure difference; negligible below 30 km/h | W. D. Lubitz and B. Rubie, *Wind Loads on Cyclists Due to Passing Vehicles*, CSME 2018 (open, YorkSpace) |
| Largest vehicle-induced air speed in a full-scale pedestrian study | 25.3 mph (11.3 m/s), a cab-over tractor-trailer at 0.6 to 1.8 m from the sensor, vehicle speeds 20 to 50 mph | Strauss, Inendino and Carnahan, SAE 2007-01-0758: the free abstract only was read; the paper is paywalled and is not used for the fit, only as an order check |
| Threshold wind speed that moves dry litter | the six tested litter types all move below 2 m/s at 0.1 m; the lowest is 0.7 m/s (*Cleistogenes squarrosa*), the highest 2.0 m/s (*Leymus chinensis* stems); threshold rises with fragment weight | Y. Yan et al., *Vegetation patches increase wind-blown litter accumulation in a semi-arid steppe of northern China*, Environ. Res. Lett. 11 (2016) 124008 (open access) |

What the fit has to reproduce, and the test's bands: a pickup-like box at 14.8 m/s with a 1.35 m gap
gives 2.0 m/s ± 25 % (the Lubitz point); a bus at 14 m/s with its centreline 3 m from the point gives a
peak of 1.5 to 5 m/s (the same law, larger than the pickup, under the tractor-trailer's 11.3 m/s); and
the wake's peak at 10 heights behind is 0.18 ± 0.05 of its peak at one height, from `10^-3/4`.

**The steps, in order, each with its check.**

1. **The air field** (this slice): `AirField`, `AirMover`, the weather-plus-disturbance sample and the
   deterministic wake; tests for the bus and pickup figures, the weather-alone answer and the cost.
   Check: the tests below, the guards, and the wire hash unchanged.
2. **The server's feed** (this slice): `AirFieldSystem` gathers the map's vehicles (traffic, driven cars,
   aircraft, machines) and its running people after the tick's movement; no reader. Check: the field holds
   exactly the moving bodies with their speeds and boxes, the city's traffic costs under 0.05 ms a tick,
   and nothing moves on the wire.
3. **Shelter** (next slice): `AirShelter` from the triangle world; check rays against a wall, the
   weather-only ear wind unchanged in the open, a calm behind a building, and the cost off the placement
   thread.
4. **EarWind reads `AirSample`**: the weather alone gives the same samples and renders; a bus pass adds a
   gust at the kerb; check the emitter stream replay changes only where a voice reads the air, and Cody
   hears it.
5. **Foliage and fire read `AirSample`**: check the weather-only renders are unchanged, a bus stirs a
   roadside tree and leans a flame, and the stored streams move only where the air does; Cody hears it.
6. **The leaf-litter layer** from the land cover: thresholds, lift, carry and set down; check dry leaves
   lift at 0.7 to 2.0 m/s, wet ones do not, the layer is deterministic and the layer's cost at one step a
   second is under the tick's budget.
7. **Litter heard and walked on**: texture events at the lift-and-land rate, footsteps and tyres reading
   the top layer; check the stored footsteps and streams move only where litter lies; Cody hears it.

Steps 3 to 7 wait on Cody's decisions below. Step 2 may stop short of the tick if Cody prefers the field
on demand; the code is the same.

**Decisions for Cody.** All six taken as recommended (Cody, 2026-12-07: "take all of deepseek's decisions").

1. **The near-field strength.** The open measurements disagree by an order of magnitude because they
   measure at different distances and in different company: a pickup's 2.0 m/s at 1.35 m, a scaled body
   beside a wall at about the vehicle's speed at 0.75 widths, and a tractor-trailer's 11.3 m/s at 0.6 to
   1.8 m. Recommended: fit the side gust to the pickup point and the 1/r² decay, let the bus at 3 m land
   at 2 to 3 m/s, keep the perturbing pressure and wake from the same law, and give the ear a listening
   bracket before the reader is wired. Tolerance ±25 % at the measured point; the wake decay ±0.05.
2. **The server's feed.** Recommended: gather every tick (it is a query and a few dozen structs, measured
   well under 0.05 ms) so the field is ready when a reader arrives; no wire field and no new component.
3. **People.** Recommended: include a person on foot moving faster than 2 m/s in the same pass as the
   vehicles. The game's walk is 4.5 m/s, so everyone moving is in; the disturbance is small (a 0.5 m
   frontal area against a bus's 8 m²), and it is what a person running past a fire or a leaf pile should
   do. Excluding walkers would be a second rule with no measurement behind it.
4. **Shelter.** Recommended: eight rays in a 90-degree fan upwind, the nearest solid's distance and a
   smooth 0-to-1 factor, cached per listener for half a second or a metre of movement, cast on the
   worker. More rays buy little for a factor the ear will judge.
5. **The first loose layer.** Recommended: dry broadleaf litter from tree cover, the threshold 0.7 to
   2.0 m/s at 0.1 m from the Yan et al. figures by fragment weight, wet litter held until its moisture
   falls; grit and snow wait for their own sources. The layer is data per ground cell, not objects.
6. **Who builds the disturbances.** 5.4 has each client build them from the bodies' states, and the
   server never feeds them back. Recommended: keep that. The server's `AirFieldSystem` of this slice is
   the reference and the cost measurement; the client will build the same list from its snapshot when a
   reader is wired, so no air is sent on the wire.

**As built (steps 1 and 2, 2026-12-05).** `OpenFPS.Physics/AirField.cs` holds `AirMover` and `AirField`:
the side gust fitted to Lubitz and Rubie's pickup, the `(H/d)^¾` wake with its `(H/d)^½` turbulence and
hashed buffet, the pressure pulse and suction, and the weather added as one `AirSample`. With no movers
the sample is exactly `AirSample.Of`; the hash of the map id seeds the buffet, there is no clock and no
stored history. `OpenFPS.Server/Systems/AirFieldSystem.cs` refills each map's field after the tick's
last movement from its vehicles and its people running (over 2 m/s, not seated), one query of each; the
server calls it after `OccupancySystem`. Nothing reads the field.

Measured (Debug, the city's traffic): 38 movers at once; the feed 8.8 µs a tick mean and 58.8 µs worst
over 270 ticks; a sample among them 10.5 µs; forty movers over a few hundred metres 6.3 µs a sample.
`AirFieldTests` (9): a pickup at 14.8 m/s and a 1.35 m clearance 2.31 m/s against the published 2.0; a
bus at 14 m/s and 3 m 3.04 m/s, and 4.81 at 22.2; the wake's ratio at ten heights 0.178 against the
measured `10^-3/4`; pressure +68.9, -20.7 and -17.2 Pa ahead, beside and behind; the weather alone
bit for bit; the same bodies and seed give the same air twice. The wire hash moves from
baa199a66463 to 7620ce2d5ff7 because the Physics source is hashed whole and `AirField.cs` is new;
nothing sent changed. The door fingerprint is 78280b9a66fa, unchanged. The ratchets: the engine
packages' files 703 to 705, the library's 563 to 564, the physics types gain `AirField` (P) and
`AirMover` (V); the allowances and crossings are unchanged.

**As built (steps 3 to 7, 2026-12-07).** Steps 3 to 6 are whole and step 7's top layer is in; the
texture events at the litter's lift-and-land rate are measured but not yet voiced.

- **Shelter.** `OpenFPS.Physics/AirShelter.cs` casts eight rays in a 90-degree fan upwind from a
  listener, 24 m long, and returns the nearest solid's distance and a smoothstep shelter: nearly
  full at a metre, exactly none at ten, and exactly the open with no world. `AirShelterCache` keeps
  a listener's reading while the triangle world's version, the place (within a metre), the wind's
  way (within 5 degrees) and half a second hold. The fan is cast on the background task that builds
  the client's air, never on a placement thread. Measured (Debug): 11.4 µs a fan of eight rays;
  fifty calls for a held listener cast once.
- **The lever.** `LabLevers.MovingAir` is off by default; `OPENFPS_MOVING_AIR=1` turns it on in the
  game and the lab's `--moving-air` sets it on its own world. With it off no air is built, every
  reader takes its weather-only path unchanged, and the stored streams, replays and render
  fingerprints are bit for bit as before (`AirShelterTests` and the guards).
- **The client's air.** `OpenFPS.Client.Core/AirFeed.cs` builds an `AirField` from the snapshot's
  moving bodies within 80 m, near the listener only, and the shelter at it, on a task off the
  placement thread; the finished `AirWorld` (field and weather share) is swapped into the world's
  weather whole. `EarWind.Hear`, `FoliageSynth.ReadWind`/`ReadWindAt` and `FireSynth.ReadWind` take
  it as an optional argument; with no movers and open shelter the sample is the weather's, bit for
  bit. The ear reads it once a block on the mixer; the tree at each bough; the flame at each place.
  Measured (Debug, the city): a sample among 38 movers 10.5 µs, forty movers 6.3 µs; the feed's
  rebuild is 8 Hz at most. No allocation and no ray cast where sounds are placed.
- **The litter layer.** `OpenFPS.Environment/LitterField.cs` is data per 8 m ground cell: kind,
  cover, depth, moisture, aloft and threshold. Tree cover (a material whose leaves property is set,
  `AcousticRegistry.IsLeaves`) becomes leaf litter, cover 1 and 0.04 m deep; its threshold is 0.7
  to 2.0 m/s at 0.1 m by a stable hash of the cell's place, the ends of Yan et al. 2016's six
  litter types (0.7 *Cleistogenes squarrosa*, 2.0 *Leymus chinensis* stems). Dry litter lifts at a
  speed over its threshold and settles when the air falls back below 0.85 of it; moisture above
  0.2 holds it wet, drying in 1800 s and wetting in 60 s. Aloft litter is carried downwind one
  step's travel and set down where the air has fallen. The step reads one air sample per 64 m of
  ground, so a kilometre of cover costs 0.91 ms a step (15,625 cells, Debug) against the 1 ms
  stop line. Deterministic: a hash, not a random or a clock.
- **Seeding and the server.** `OpenFPS.Server/Systems/LitterSystem.cs` seeds each map from its
  ground tiles' land cover (patches sorted by position, the grid built off the tick) and steps it
  once a second in the same weather and carried gust pattern the clients hear. A client seeds the
  same layer from the same tile definitions (`ClientAudioSystem.SeedLitter`) off the frame and
  steps it once a second with its own weather and moving air. No layer or air goes on the wire.
- **Litter heard and walked on.** A footstep's material becomes the leaves where the layer's top is
  litter (`ClientAudioSystem.GroundMaterial`, the table's leaves property), and a tyre whose footprint
  has litter under it reads the loose ground's surface (Gravel: no coherent stick-slip, the road's
  rolling) as a stand-in until litter has a texture of its own, both behind the lever. The layer reports
  its lift and land totals each step (`LiftedLastStep`, `LandedLastStep`) for a texture voice; none
  plays them yet, so a gust audibly lifting a patch is not in this build.
- **Renders.** `--moving-air` writes the ear, tree and flame, lever off beside lever on, with the
  same weather and seeds; `--footsteps Foliage Asphalt` is the walker's top-layer pair. Measured
  rms: ear -48.8 -> -46.2 dBFS (+2.6), tree -47.6 -> -47.3 (+0.3; Leq 46.2 -> 46.5 dB at a metre),
  flame -31.4 -> -30.9 (+0.5; Leq 62.6 -> 63.0), walker -36.6 -> -38.2 dBFS. Files in
  `~/.cache/openfps-build/moving-air-2/renders/` with a README.
- **Fingerprints and ratchets.** The wire hash moves from 8fecc2aa0eb4 (this checkout's build at
  98bc6ff8; the handoff's add2c6add2fa did not match it) to b1a73c6150ac because Physics, Environment
  and Sound sources are hashed whole; nothing sent changed. The door fingerprint f602fef7aaf8 and the
  cart 615dc05a020a are unchanged in the final tree: an intermediate state added a leaf-litter entry
  to `RoadSurfaces` and a name to `AcousticRegistry`, which moved both (those files are sources of
  both fingerprints), and the change was taken out rather than accepted. The library's files go 567
  to 570; the engine packages' 711 to 715; the allowances and crossings are unchanged.

### 18.21 The drop's three laws: resting points, the floor's own ring, a hollow box (2026-12-08)

Round 2 (18.13) left three things Cody heard as wrong, each for a law rather than a gain: a steel bar on concrete
stopped 30 dB in 0.13 s where a crowbar clangs on; the floor's own low ring led every drop in its first 150 ms, so
the items differed by a few dB above 1 kHz; and the plastic box was a solid block with one 7.7 kHz mode. Built on
branch `drop-laws` from main `df0793fc`. All three are in `ItemModes` (`OpenFPS.Acoustics`) and its one caller,
`ImpactAcoustics.Dropped`; nothing else that rings changes.

**1. A body rests on a few points.** Round 2 gave every mode the whole joint's support loss, as if the bar lay
along the floor over its length. A rigid thing on a plane is held by three points (`ItemModes.RestingPoints`),
since no bar or box is flat to the few micrometres a fourth would need. Each point is a Hertz contact under a third
of the weight, of stiffness k = (6 P R E*^2)^(1/3) (Johnson, *Contact Mechanics*, 1985, section 4.2), R the face's
half-thickness (`ItemShape.ContactRadiusMetres`); for the 4.9 kg steel bar on concrete k is about 10 MN/m. By
Rayleigh's principle (*The Theory of Sound*, vol. I, section 88) the points take 3 phi^2 k / (omega^2 M + 3 phi^2
k) of a mode's strain energy, and that share is lost at the contact's own loss factor (the modal strain energy
method, Ungar and Kerwin, J. Acoust. Soc. Am. 34 (1962) 954). The contact's loss is the floor's material loss in its
share of the joint (round 2's `SupportLoss`) plus the power the spring drives into the floor, k Re(Y) / omega, with
Y the point mobility of an infinite plate, 1 / (8 sqrt(B m'')) (Cremer, Heckl and Petersson, *Structure-Borne
Sound*, 3rd ed., 2005, section 5.3). A low mode the points pin loses nearly round 2's figure; a kHz mode, far
stiffer than three small contacts, keeps most of its ring. A pile floor (carpet, grass, gravel) takes the thing into
it along its face, so there the whole mode is in the joint as before. `ItemModes.Landed` is the drop's entry, with
the floor, its thickness and the weight (standard gravity); `ItemModes.Free` is unchanged for its other callers.

**2. The floor rings by its own mass.** The floor's ring was set 5 dB under the impact. It is now the same law as an
item's mode (18.13): the blow's spectrum at the floor's note times omega sqrt(sigma A) over the modal mass, with
the floor a plate of `DroppedThings`' 2 by 2 m by 0.2 m panel, Maidanik's sigma at its coincidence, its top face
only, met at no particular point (shape mean square one), modal mass rho t a b (`ItemModes.FloorGain`). Its level
is the impact's level plus 20 log10 of its gain over the item's strongest raw gain, so a 1900 kg slab sits far
under a 5 kg bar and a lighter, softer wooden floor less far. A thing with no modes in range (the wooden block)
has nothing to compare against and keeps the old 5 dB; `Between` (bullets, shells) keeps it too.

**3. A box is its walls.** `ItemShapeKind.Box` (appended, 6) is a hollow box: its largest face rings as a simply
supported plate, f = 0.4755 t sqrt(E / rho) (m^2/a^2 + n^2/b^2) (Leissa, *Vibration of Plates*, NASA SP-160, 1969,
chapter 4), the wall declared or the one the mass makes over all six faces at the material's density. The air shut
inside stiffens each odd-odd mode by rho0 c^2 (8 a b / (m n pi^2))^2 / V, the volume its face sweeps against the
box's own air (Pretlove, J. Sound Vib. 2 (1965) 197). Radiation is the plate's (Maidanik), modal mass rho t a b.
The 1 kg plastic box of 0.2 m sides has 3.8 mm walls: 138 Hz, 145 with its air, then 338, 544, 680, 886 Hz and up,
where it had one 7719 Hz mode. `first_aid_kit` (plastic, 0.45 kg) and `cardboard_box` (catalogued as Wood, 0.8 kg)
now declare `"ItemShape": "Box"`: the kit's lid rings from about 144 Hz, the carton's from about 100.

**Measured.** AudioLab `--drops`, Release, at game level, before on main `df0793fc` and after (renders and a
README in `~/openfps-listen/drop-laws/`). Peak and rms dBFS, then T30:

| item, floor | before | after | T30 before -> after |
|---|---|---|---|
| steel bar, concrete | -7.2 / -35.4 | -9.4 / -32.1 | 0.13 -> 1.70 s |
| steel pipe, concrete | -9.1 / -37.1 | -11.5 / -34.3 | 0.12 -> 1.53 s |
| glass bottle, concrete | -11.6 / -40.3 | -14.8 / -41.2 | 0.13 -> 0.11 s |
| wooden plank, concrete | -10.9 / -41.4 | -12.5 / -49.1 | 0.12 -> 0.14 s |
| plastic box, concrete | -9.2 / -42.4 | -13.3 / -48.4 | 0.13 -> 0.05 s |
| steel bar, wood | -8.8 / -40.7 | -8.6 / -35.9 | 0.10 -> 0.62 s |
| steel pipe, wood | -8.8 / -41.3 | -11.5 / -39.2 | 0.08 -> 0.70 s |
| glass bottle, wood | -12.4 / -45.4 | -14.8 / -48.8 | 0.09 -> 0.04 s |
| wooden plank, wood | -12.5 / -42.6 | -12.5 / -46.6 | 0.09 -> 0.14 s |
| plastic box, wood | -9.0 / -43.7 | -13.5 / -48.8 | 0.09 -> 0.04 s |

The floor's ring against the item's strongest mode, which was -5 dB for all: on concrete, bar -33.3, pipe -41.1,
bottle -69.8, plank -42.2, box -60.6 dB; on wood, -12.2, -25.2, -53.2, -26.0, -49.6. In the first 150 ms after
the blow, the 40 to 300 Hz band fell 13 to 30 dB on concrete and metal and the band above 1 kHz rose 6 to 11 dB
on steel. The steel bar's modes from 1 to 3 kHz now ring 0.9 to 1.6 s on concrete, 0.5 to 1.8 s on wood. The
wooden block (no modes in range) and every drop onto carpet render byte for byte as before. The crowbar on concrete
goes -7.9 / -35.6 to -9.1 / -31.2, on metal -7.0 / -29.3 to -9.6 / -29.6. Bodies fall through the same code:
`--body-falls` changes only its four concrete falls, each 2 to 5 dB quieter in rms (the stair fall -27.9 to -32.3),
since the slab's ring no longer stands 5 dB under them.

**Tests.** `ItemShapeTests` gains four: a bar lying on concrete rings above 1 kHz over 0.5 s and three times as
long as when held along its length; on carpet `Landed` equals `Free`; the slab rings more than 20 dB under the bar
and a wooden floor relatively louder; and the plastic box has at least four modes under 2 kHz, its lowest 120 to
180 Hz, where the block's lowest is over 4 kHz. The prefab test holds the kit and the carton as boxes.

**Wire.** The wire hash moves from `524bc13fa969` (main `df0793fc`) to `18f0db442bee`: the appended `Box` and the
Acoustics and Sound sources; the server and the Windows client deploy together. The door fingerprint stays
`f602fef7aaf8`.

**Left open.**
- Only the face a box lands on rings; its other five walls and their coupling through the air are not modelled.
- `ContactNoise` and the contact solver take the resting law since 2026-12-08 (18.24); the carrier does not, for the
  reasons given there. The weight uses the map's gravity wherever a caller passes it (18.24).
- The cardboard box was catalogued as Wood; it is Cardboard since 2026-12-08 (resonance index 64, docs/MATTER.md), its
  4 mm wall declared. Its modes moved from 103 to 610 Hz ringing up to 1.2 s, to 165 to 1,100 Hz dying in 0.05 to 0.5
  s, the strongest near 1 kHz for 60 ms; one metre onto concrete its RMS fell from -43.8 to -47.7 dBFS and its peak
  stayed at -13.9 (AudioLab --drops, 106 and 112). The number 18.17 is held by the body-falls branch, not lost.
- A glass bottle still bounces where it would break (18.11).

### 18.22 A drop is the floor too: the floor as built, the contact in time (2026-12-08)

Cody, after 18.21: the drops are better, but a steel bar on wood should be mostly the table's or the floor's knock,
the transient of the impact, not the bar ringing; what kind of wood, a table? (memory "a-drop-is-the-floor-too").
Two things were missing, each a law. The drop law struck an anonymous 2 by 2 m panel, not the floor as built, so a
table and a slab differed only by material; and its force was a half-sine of fixed shape, so the transient was a
gain on the item's modes, not a sound of its own. Built on branch `drop-floors` from main `148b2243`, in
`Drops` (`OpenFPS.Sound`, new), `StruckThings`, `ItemModes` and the server's `DroppedThings`.

**Decision: the contact is solved in time, by the strike engine.** Two ways were open: add laws to
`ImpactAcoustics.Dropped` (an acceleration-noise term and a floor knock beside the half-sine), or strike the floor
with the item as `StruckThings` already strikes a door or a wall. The second is taken. Its contact is Hunt and
Crossley's (`DoorPhysics.ContactRestitution`, Flores' damping) at four times the mixer's rate against the floor's
own modes, so the force's length and shape come from the two bodies, not a template; it already caps the force
where the harder dents the softer (Johnson, *Contact Mechanics*, 1985, chapter 6, pi R depth H), radiates the
struck plate's modes, its dense field and, below coincidence, the point-driven plate's near field rho0 F / (2 pi
m''), and gives the striker's acceleration noise beside its image in the floor (Richards, Westcott and Jeyapalan,
J. Sound Vib. 62 (1979) 547). Laws added to `Dropped` would have had to restate each of these beside a force shape
that is wrong for a light floor. `ContactSolver` was not used: it solves sustained contact (scrape and roll) and
was being changed by another branch. The item's own modes (`ItemModes.Body`, the resting law of 18.21) run at the
same fine step, driven by the same force, so its ring is the contact's, not a separate render.

**The floor is read from the geometry.** The server casts straight down from the landing through the world's
solids (`DroppedThings.FloorUnder`) and lists the layers it meets, touching each other, to 1.5 m. `Drops.TryFloor`
makes one rule of them: the face is the top layer; a porous top (carpet) is a pad over the first hard layer; the
structure is the hard layer, not the ground, of the most mass per area; the ground anywhere under it carries it.
`StruckThings.Describe` reads the structure as it reads anything struck: a leaf build is a deck between its joists
over a cavity, a thin box a plate held at its edges (a slab, a table top), a thick one a block. A slab carried by
the ground loses its ring into it (`GroundLossOf`, Amick and Monteiro's ground damping). The ground itself, a heap
of soft things, a wall (a contact normal under 0.7 upright) or nothing found keep the half-sine law. No map names
a floor.

**A hollow thing gives way through its wall.** A bottle or a box meets the floor with a wall, not a solid: the
wall is a plate in series with the contact. Its point impedance is 8 sqrt(B m''), B = E h^3 / (12 (1 - nu^2)),
m'' = rho h (Cremer, Heckl and Petersson, *Structure-Borne Sound*, 3rd ed., section 5.4); its stiffness is the
residual of the modes above those listed, pi^2 f_top times that impedance, f_top the highest listed mode (Ewins,
*Modal Testing*, 2nd ed., 4.3: the sum of 1 / (M omega_n^2) over a plate's flat modal density). The wall and the
contact are solved together each step (implicit in the wall, bisection on the force). Below the hollow thing's
first own note it moves as one body, a free body's response being its mass line there (Ewins); above it the
struck wall's give is its ring's, so its acceleration noise is the bulk's, low-passed at that note.
Where the thing is softer than the floor, its own hardness caps the force (cardboard, 0.2 MPa, on any floor). A
box's six walls are coupled through the air inside (Pretlove), where 18.21 rang only the face it lands on.

**The resting weight is the map's gravity** (`PhysicsConstants.GravityOf`), in the key, and `HandsService` and
AudioLab's old script take the item's `FixedMassKg`.

**Switch.** On since 2026-12-08 (branch `drop-fast`): landings on a built floor are heard in time, and
`OPENFPS_DROP_INTIME=0` on the server hears them by the half-sine law again. Two things held it off, and each was
answered by a law, not a scale:
- Level. The in-time drops are 15 to 40 dB over the half-sine ones because the half-sine's reference (74 dB for a
  newton second, `PanelAcoustics.ImpactReferenceDb`) is unsourced, and the contact's own level is physical: a 4.9
  kg bar on a 30 mm table drives the top with about 14 kN, and the point-driven plate's law, rho0 F / (2 pi r m''),
  gives about 140 dB at a metre before the strikes' footstep anchor (`StruckThings.LevelAnchorDb`, -15.8 dB) brings
  it to the game's scale. The one overstatement found was the thing's own stop: the compact dipole held to the top
  of the band, where a body as large as a wavelength radiates less. A dropped thing's stop now follows the rigid
  sphere's radiation, the compact dipole times 2 / (2 - (ka)^2 + 2ika) (Kinsler and Frey, *Fundamentals of
  Acoustics*, the oscillating sphere), a Butterworth low-pass at sqrt 2 c / (2 pi a), a the radius of the sphere of
  its volume: 620 Hz for a 20 cm block, 3.2 kHz for a bottle. A body part keeps its fitted radiation (the knuckle's
  volume is the moving mass its blow was fitted with), so the 67 struck renders are byte for byte as before.
- Time. A landing must render inside the 0.4 s a strike waits (`GlassRenderLateness`). Cold, the first took 0.42 s
  in Release: the client renders one landing at start and throws it away (`OneOffSounds.PrewarmDrops`), as it does
  the thunder. Steel on carpet took 0.45 to 0.75 s, and that was a fault in the contact: the force through a pad was
  held to the pad's hardness (carpet, 0.1 MPa) even after the thing had gone through it, so a bar sank 18 cm into 50
  mm of carpet and crept out for a second. Each layer is now held to its own hardness, the pile to the carpet's and
  the core to what is under it, and the bar meets the slab after 16 ms.

The server sends one transient whose key (`drop:`) carries the floor, the face, the item, the speed, the gravity and
a seed; the client renders it ahead on a worker at its own level (`OneOffSounds`), as it does a strike.

**Measured.** AudioLab `--drops floors`, debug, at game level (0 dBFS is about 113 dB SPL at 1 m): six things let go
from the hand onto four floors, a timber deck (16 mm boards on joists at 400 mm), a table top (30 mm, 1.2 by 0.75
m), a 120 mm slab on the ground and carpet on that slab. Renders and a README in `~/openfps-listen/drop-floors/`.
Peak and rms dBFS of the whole landing, half-sine then in time:

| thing, floor | half-sine | in time |
|---|---|---|
| steel bar, timber deck | -7.0 / -34.8 | -0.6 / -25.1 |
| steel crowbar, timber deck | -8.7 / -35.3 | 0.0 / -23.9 |
| glass bottle, timber deck | -14.5 / -48.5 | -2.6 / -25.4 |
| plastic box, timber deck | -12.5 / -44.0 | -1.4 / -23.9 |
| wooden block, timber deck | -11.8 / -42.1 | 0.0 / -28.4 |
| cardboard box, timber deck | -13.4 / -42.6 | -3.0 / -25.3 |
| steel bar, table top | -7.0 / -34.8 | 0.0 / -21.2 |
| glass bottle, table top | -14.5 / -48.5 | 0.0 / -31.4 |
| cardboard box, table top | -13.4 / -42.6 | -2.5 / -26.7 |
| steel bar, slab on the ground | -9.5 / -32.7 | -7.4 / -20.3 |
| glass bottle, slab on the ground | -14.5 / -40.6 | -2.8 / -37.7 |
| wooden block, slab on the ground | -11.8 / -40.7 | 0.0 / -46.6 |
| cardboard box, slab on the ground | -13.5 / -42.2 | -7.3 / -32.7 |
| steel bar, carpet on a slab | -9.9 / -46.2 | -15.7 / -41.2 |
| cardboard box, carpet on a slab | -13.6 / -48.8 | -8.5 / -33.5 |

The floor's part against the item's ring, first impact: the steel bar on the deck +33 dB at the peak (+24 in
energy), on the table +37 (+26); on the slab on the ground +2 at the peak and -13 in energy, so the bar rings
there. Parts, dB SPL at a metre: the bar on the deck is the deck's modes 112, its near field 92, the bar's stop 75
and its ring 79; on the slab the slab's modes 93 and the ring 91. The hollow wall took the stops of hollow things
from 145 to 156 dB in the first try to 79 to 106; the cardboard box is its own dull ring (98 to 107) over a stop of
78 to 81. The solid wooden block stops at 111 to 132 dB, its Hertz radius half its side. Seven of the 24 in-time
files touch full scale in the lab. A landing renders in 60 to 780 ms on a worker, the most on carpet.

After the switch (Release, warm, one landing on one core), in ms for a steel crowbar, a steel bar, a cardboard box
and a glass bottle at 4.8 m/s, on the city's floors as `FloorUnder` reads them:

| floor (/tp spot) | crowbar | bar | carton | bottle |
|---|---|---|---|---|
| carpet 10 mm on a slab (lab) | 172 | 173 | 75 | 48 |
| house, wood 60 mm on the ground (-415 106 0.1) | 95 | 98 | 92 | 49 |
| council dais, wood 450 mm on carpet on concrete (65 100.7 4.1) | 172 | 222 | 262 | 65 |
| garage, concrete 250 mm on the ground (-66 62 0.3) | 57 | 58 | 48 | 67 |
| hangar, concrete 260 mm (254 190 0.1) | 69 | 71 | 80 | 53 |
| clerks' office, carpet 50 mm on concrete 170 mm (47 111.6 0.1) | 84 | 86 | 72 | 106 |

On the clerks' carpet the steel things now reach the slab (contact 16 to 17 ms, peak 13.6 to 15.4 kN, 98 dB at a
metre); the bottle stops in the pile (81 ms, 385 N, 74 dB). Before the layer rule the bar there took 1.17 s of
contact at 715 N and 69 dB.

**Tests.** `DropsTests` (new, 10): the deck is its leaf on joists; a slab on the ground is carried, one alone is
not; carpet is a pad over the slab; the ground and a carpet on the ground keep the drop law; the key carries the
whole drop and refuses a still thing and a short key; the steel bar on the deck is the deck's knock over 20 dB above
its ring and at least 20 dB more so than on the slab; a cardboard box stops over 30 dB under a solid block; every
drop is finite and between 40 and 150 dB; the moon's gravity renders differently; a solid has no wall, a box its
declared one or what its mass makes over six faces.

**Wire.** The wire hash moves from `a45008a159aa` (main `148b2243`) to `7919c3103cdc` (`ItemModes`, `StruckThings`,
`Drops`): the server and the Windows client deploy together. The door fingerprint stays `fff597913732`: none of the
door models' sources changed, and the strike engine's new paths run only for a drop.

**Left open.**
- The in-time drops are 15 to 40 dB louder at the peak than the half-sine ones Cody heard. Nothing scales them;
  the level is the contact's (see Switch) and waits on Cody's ear. No calibrated drop recording is at hand.
- Whether a body part's stop should follow the rigid sphere too: it would need the knuckle refitted (Cody).
- The deck is its leaf between two joists; the joists' own beam modes are not in it.
- `FloorUnder` passes no form (`ShapeSpec`), so a round table top is a rectangle.
- A glass bottle still bounces where it would break (another branch).
### 18.23 Glass that breaks when it lands (2026-12-08)

Cody, 2026-12-08: "a glass bottle thrown on concrete ideally should shatter". Until now a bottle bounced where it
would break (18.11). Built on branch `glass-breaks` from main `148b2243`, rebased on `22f2b06d`. One rule decides for
everything brittle, from the blow and both materials, never by name: `BrittleFracture` (`OpenFPS.Physics`).

**Whether it breaks.** The wall is a thin plate struck at a point, and pushes back with its point impedance
Z = 8 sqrt(B m'') (Cremer, Heckl and Petersson, 2005, section 5.3), 282 N s/m for 3 mm of glass. The force is the
least of a share of Z v, the whole body's Hertz peak (Johnson, 1985, section 11.4) and the force at which a soft
floor yields, v sqrt(2 pi R H m). The stress is a clamped plate's under a patch (Roark, 7th ed., table 11.2 case
16); the strength is EN 572-1's 45 MPa, raised for a blow of a few milliseconds by EN 16612's load-duration law
(n = 16), and each piece draws its own place in its batch's Weibull spread from its item id, from the 5 % to the
95 %, so a bottle that survived one drop is as strong at the next. A material is brittle when it has a Weibull
modulus and a crack growth exponent (`MaterialProperties.WeibullModulus`, `CrackGrowthExponent`, docs/MATTER.md);
only Glass has them. Laminated glass is left out, since its interlayer holds the pieces.

**The figure it rests on.** Nentwig, Steinhoff, Adamec and Kunz, Int. J. Legal Med. 135, 2091-2100 (2021), doi
10.1007/s00414-021-02562-7, open access: 30 empty 0.5 l beer bottles (345 g) struck on their sides broke at 605 N on
average (318 to 952 N), in blows of 4 to 5 ms; the most a bottle took and held was 1209 N. Two numbers come from it.
The share of the point blow that reaches the wall, `LandingShare`, follows from the blow's length: a half-sine of
length T peaks at pi m v / (2 T), so the share is pi 0.345 / (2 x 282 x T), 0.38 to 0.48, and 0.43 is the middle
(it was 0.45, an estimate). The Weibull modulus, fitted to their table 1 (5 %, middle and 95 % at 267, 535 and
791 N), is 3.75 (it was 7, the textbook figure for flat float glass, which made a whole batch break at once). Their
bottle in this law, struck on its side against acrylic, breaks at 194, 406 and 621 N in blows of 3.8 ms (AudioLab
`--glass-vessel`): the same spread and a quarter weaker, as much as a wall 0.4 mm thicker would make up; their walls
were not measured. Nothing is fitted to their forces. An earlier draft credited the 605 N to Bolliger et al.
(2009); that was wrong, and Bolliger is cited only for a full bottle breaking under less than an empty one.

**Which part lands.** A thing let go turns as it falls. It meets the floor at the lowest corner of its lower end,
and unless it lands on its end that corner is off to the side of its middle, so the floor stops only m / (1 + d^2 /
k^2) of it (d the corner's reach across, k the radius of gyration; Goldsmith, *Impact*, 1960, chapter 2). The
server reads the attitude from the body itself: the rise is |long axis . contact normal|, the long axis being the
shape's longest side turned by the body's orientation (`BodyWorldSystem.Rise`). A batch (`BrittleFracture.Share`,
for the lab) averages 16 attitudes evenly spread in the sine of the rise. On concrete the impedance limits the
force, so the attitude matters little there; it matters where the Hertz or yielding limit holds, and in the
blow's length. Nentwig et al. found the base and the neck take much more but gave no figure, so every part of the
wall is taken as strong as the side.

**The floor's give.** A floor built as a plate (`BuiltThicknessMetres`) gives at the point too, and the two point
impedances act in series. Even a 21 mm pine board is about 2900 N s/m against the glass wall's 282, so a board takes
a tenth of the blow at most. What spares a bottle on wood is the wood's softness and the yielding limit. Only
TimberFloor has a build; Wood, Tile and Concrete do not give.

**How often it breaks.** The ginger beer bottle (560 g, 240 x 62 mm, 3 mm wall), share of a batch broken from 1 m,
2 m, thrown level (5.0 m/s into the floor) and thrown down (10.1 m/s); a set-down never breaks one:

| floor | before | after |
|---|---|---|
| concrete | 100 100 100 100 | 42 84 58 100 |
| tile | 100 100 100 100 | 48 90 65 100 |
| wood | 88 100 100 100 | 24 56 34 100 |
| carpet | 0 0 0 0 | 0 0 0 0 |
| grass | 0 0 0 8 | 0 0 0 2 |

Half a batch breaks let go from 1.14 m over concrete, 1.04 m over tile and 1.80 m over wood; never on carpet, and
only from tens of metres onto grass. A filled 250 ml bottle with a thinner wall breaks from 45 to 56 cm on concrete
(US patent 9169042 B2), lower as it should be.

**In the server.** `BodyWorldSystem` tries `Broke` on every first contact of a flying item with something fixed
(not with another flying item). A bottle that breaks is heard breaking (`DroppedThings.Broke`, one
`GlassFracture` vessel key), whatever it held is spilled where it broke (`Containers.Spill`: free, at the contact
point), and it leaves the world through the same `gone` callback as a thing lost in water. No pieces stay as
things.

**The sound.** `GlassFracture.Vessel.cs` adds a fourth part to the pane's key, `vessel`, with the bottle's length,
diameter, wall, mass, its speed into the floor and along it, and the floor. The client simulates it with the
pane's own pieces and contacts: the strike is the whole bottle's change of speed, cut short at half its impulse
where the wall gives (the crack); the crack crosses the bottle and kicks each piece loose; then every piece comes
down as a pane's pieces do (arrival, bounces, slide, the pile). The base rings as a free disc and the top as a ring
(Love), both damped by the cracks that run into them; the wall's shards are Grady's size for the strain rate the
blow makes (1.7 cm at 4 m/s, 8 mm at 12 m/s) and are heard by their contacts, not by rings. Against 18 CC0 smash
recordings (6 bottles), the length to -30 dB above 2 kHz is 0.37 to 1.06 s (bottles 0.24 to 1.16), the onset rise
21 to 229 us (21 to 333), but ours puts 0.69 to 0.92 of its energy in the first 20 ms (bottles 0.22 to 0.74), and
the 2 to 4 kHz octaves are 6 to 10 dB short of the bottles. Nothing in the physics yet says why; it is left, not
tuned by ear. Renders and a README are in `~/openfps-listen/glass-breaks/`.

**Shattered, not a few pieces (2026-12-08).** Cody, on the throw down: "tonally sounds good but it sounds like only
a couple pieces, not a bottle shattering". The whole wall had been cut at the strike's own strain rate, so every
piece was 8 mm to 1.7 cm; a flat 3 mm glass piece under about 5 cm has its first mode at 17 to 20 kHz or above, so
about ten pieces rang where they can be heard and the rest were ticks. A pane's pieces widen in proportion to their
distance from the hole (its radial cracks, `Sector`), and Grady's size goes as the strain rate to the power -2/3, so
the rate falls as the distance to the power -3/2 beyond the bottle's radius (`BlowSpread`). The wall is now cut in
1 cm patches, each at its own rate, up to 2,000 pieces (`MostPieces`); the 160 largest at 4 mm and over ring
(`MostShards`), and the crack front kicks each piece by the rate where it is. Near the strike the pieces are fine,
towards the far end several centimetres. Pieces made in the blow on the floor leave their first rebound at any
angle above it, evenly over the hemisphere (`BornOnFloor`), so some skid off at once: the gap of 0.1 to 0.6 s while
every piece was in the air is gone. A pane's pieces fall to the floor and still rebound straight up. Thrown down onto concrete, the level above 2 kHz against the loudest in
the windows 0.02 to 0.05, 0.05 to 0.1, 0.1 to 0.2 and 0.2 to 0.4 s rose from -23, -39, -58 and -63 dB to about -12,
-19, -30 and -30 (the 18 recordings: -4 to -30 in all four), and the share in the first 20 ms from 0.69 to 0.92 to
0.36 to 0.73. Still short: the recordings have more separate onsets, and our top octave is strong next to 2 to
4 kHz. The pane's renders are byte-identical. Renders and a README are in `~/openfps-listen/glass-shatter/`.

**Tests.** `BrittleFractureTests`: only Glass is brittle; a set-down never breaks, carpet and grass spare a bottle
and a hard throw down always breaks it; Nentwig's middle bottle breaks within the forces that broke theirs, in a 3
to 6 ms blow; half a batch breaks from 0.56 to 2 m over concrete, lower over tile and higher over wood; a level
landing stops less mass than a corner, a corner less than an end; a board gives a little and a slab not at all; the
vessel key round-trips and its render is heard within 6 dB of its declared level. `DroppedThingsTests`: a bottle
holding a coin, thrown down onto the default map's concrete, is heard once as a vessel break on that floor, leaves
the world, and the coin is loose where it broke.

**Wire.** The wire hash moves from `7919c3103cdc` (main `22f2b06d`) to `4c959d6433f6`: the appended `Vessel` part,
the glass's two new columns and the Physics, Sound and Materials sources; the server and the Windows client deploy
together. The door fingerprint moves from `fff597913732` to `dd1d8c7e76ed`, since `GlassFracture.cs` and the
registry are door model sources and `GlassFracture.Vessel.cs` joins them; the door renders are made again.

**Left open.**
- A landing with no body world (HandsService's fallback) never breaks a bottle, and neither does a contact with
  another flying thing.
- There is no liquid: a full bottle spills only the things in it, and is not weaker for being full.
- The sound has fewer separate onsets than the recordings, and its top octave is strong next to 2 to 4 kHz.
- No part of the bottle is stronger than another; the base and neck need a figure.
- The plain Wood floor has no build, so it does not give; only TimberFloor does.

### 18.24 Scrapes and rolls rest as a drop does (2026-12-08)

A thing rolled or lying on a floor rests on a few Hertz points as a dropped thing does, so its rings are as long as the
drop's. `ContactNoise.Prepare` (the open-loop spectrum) and `ContactSolver` (the contact in time) took `Free` and the
whole-joint `SupportLoss`, which treats the thing as pressed along a whole face: a steel pipe on concrete died in 0.1 s
where the same pipe dropped there rings for seconds. Both now call `ItemModes.Landed`, and the solver `ItemModes.Rested`,
which adds `RestingLoss` (the same function, 18.21) to each mode of the body the solver builds. Weight is mass times the
map's gravity (`PhysicsConstants.GravityOf`, the setup's `Gravity`, `Prepare`'s `gravity`), as 18.22 does.

**Kept on the whole-joint loss, and why.**
- A flat face dragged along (`FlatLength > 0`): it lies on the floor along the face, not on three points. Giving it the
  resting law let a steel bar dragged on concrete squeal (38 to 92 dB at 1 m), friction feeding a mode with no loss left.
- A porous floor (carpet, pile): `Landed` gives the whole-joint loss itself; the renders are identical.
- The carrier's wheel hub on its tread: the tyre is pressed round the whole rim, a face joint; the road is met by the
  tread's own Hertz patch, a spring solved in time.
- The carrier's riders on the frame: the wire or tray is the frame's own modal body in the loop, which each rider's
  contact spring drives. Adding the resting law's infinite plate (as thin as the wire) counted the support twice and took
  3 to 11 dB from the tins' and bottles' kilohertz ring on a pram or bed; reverted. The carts render identically before
  and after (69 of 70 files exact, one 1 dB at 8 kHz), and the cart fingerprint is unchanged.

**Measured** (AudioLab, Release, game level, ~/openfps-listen/rolls-rest/ with a README.txt). Rolled steel bar, pipe and
bottle on wood and concrete: 4 kHz and up 10 to 25 dB higher, 125 to 500 Hz 3 to 9 dB lower, rms up to 5 dB, peak within 2
dB (the mix compresses). `--scrape-roll` rolled things: 2 to 8 kHz up 1 to 10 dB, rms 0.3 to 2 dB. Drags and carpet are
unchanged, and so are the seven pushed things.

**Wire.** `ItemModes.cs` is in the wire hash (Acoustics) and in the cart fingerprint, so both move, merged over
18.23: the wire hash from `06a53c8f116d` to `02d53695d9c0` (the server and the Windows client deploy together) and
the cart fingerprint from `2ed983f8043a` to `4ae4ad876aa6` (clients render the carts once again, the same takes but
one 1 dB at 8 kHz). The door fingerprint stays `2e3eb8421f15`. `Mode` gains an appended `RadiationLoss` that no
stream stores. Tests: a bar's kilohertz loss on points under half the whole-joint loss on
concrete, carpet equal to the old, the moon no more lossy than Earth, `Rested` equal to `Body` plus `SupportLoss` on carpet.

**Left open.**
- Nothing in the game reaches `ContactNoise` or `ContactSolver` yet but the lab; the game passes no map gravity because
  it has no caller. A caller must pass `PhysicsConstants.GravityOf(world)`. (18.25: thrown things sliding now reach the
  solver at the map's gravity.)
- The rider on a wire is not on three Hertz points of its own; a rider support law would need the wire as a plate.

### 18.25 A thrown thing heard sliding on the floor (2026-12-09)

A dropped or thrown thing that slides along a floor is heard as it slides, through `ContactSolver` at the map's gravity
(CONTACT_IN_TIME.md section 22 for the solver's side). It answers 18.24's first open point: the game now reaches the
solver, and passes `PhysicsConstants.GravityOf(world)` (the body world's `Gravity`). `ContactNoise` is still reached by
nothing in the game, so it has no sound to retire (decision 3 of CONTACT_IN_TIME.md section 6); its law stays the level
check, below.

**On the server.** `BodyWorldSystem` reads the contact stream each tick (`Slid`). A flying thing slides while it touches a
floor (the normal at least `DroppedThings.FloorNormalY` up) that is not another flying thing, at its fastest slip on that
floor: heard from 0.1 m/s (`LooseContacts.StartSlipSpeed`), heard until under 0.03 m/s (`StopSlipSpeed`), so a slide
that slows past the start does not flicker. Two ticks of slide (`SlideStartTicks`) before it is heard, so a bounce is not a
slide; up to three ticks off the floor (`SlideHopTicks`) and it is the same slide, so a skip is not a new one. The key is
made once, when the slide is first heard: the thing as it drops (`Drop`, its shape, size, mass and material), the floor
under it as built (`FloorUnder`, then `LooseContacts.TryFloor`), whether it is under a roof (the drop's shelter ray), and
the map's gravity. `Program.TellSlides` sends each player the slides within earshot as `ContactSlides`, unreliable, every
tick there are any, and one empty message after the last.

**On the wire.** `ContactSlides` (union 52): each slide's entity, key and slip. A slide not said again for
`ContactSlides.HeldSeconds` (0.25 s, about eight ticks) has stopped. The wire hash moves (cb94302e66d5 on the branch,
from 96eb08d203c4), so the server and the Windows client deploy together.

**On the client.** `ClientWorldState.SetSlides` keeps the nearest `LooseContacts.VoicesAtOnce` (two) to the listener.
The snapshot gives that thing the slide's key as its sound (`EntitySnapshot.Slide`, `SnapshotSources.SlideSpec`) and its
slip in the lever slot; a stopped slide plays on at zero slip for half a second (`SlideLingerSeconds`) so its ring dies
rather than cuts, then the thing is silent again. The voice is a `ContactVoiceState` made on the render pool
(`VoiceBuilds`, model kind "contact", `MeasuredWhenMade`): the solver is set up and its first stretch rendered there, and
the level it measures ranks the voice. The drag follows the slip sent over 50 ms.

**Measured** (the five game things a player can throw, on five floors, `LooseContactsTests` and the lab; dB at a metre,
the solver's head, then the law `ContactNoise` gives the same contact):

| Thing | Wooden deck | Slab indoors | Slab outdoors | Carpet | Asphalt |
|---|---|---|---|---|---|
| rifle | 34.0 / 71.9 | 25.1 / 64.4 | 60.9 / 64.4 | 53.1 / 51.6 | 61.0 / 64.4 |
| axe | 39.5 / 67.2 | 57.4 / 82.7 | 86.8 / 82.7 | 50.4 / 48.9 | 68.6 / 72.7 |
| tin of beans | 47.4 / 55.5 | 50.7 / 56.0 | 63.9 / 56.0 | 48.4 / 34.7 | 51.6 / 44.2 |
| water bottle | 44.2 / 56.4 | 37.2 / 43.8 | 42.5 / 43.8 | 31.3 / 37.6 | 38.4 / 41.3 |
| basket | 44.0 / 66.3 | 32.3 / 72.0 | 44.4 / 72.0 | 43.0 / 48.6 | 41.4 / 66.8 |

On the rough floors (asphalt, an outdoor slab, carpet) the solver lands within a few dB of the law, either side. On a
smooth floor indoors and on wood it is 20 to 40 dB under: the solver's smooth floors carry little to excite the thing, the
law a fixed roughness. The loudest head is the axe on an outdoor slab, 86.8 dB (`LooseContacts.LoudestLevelDb`, 87, sets
the voice's range). Each voice's peak is held 48 dB over its level (`PeakHeadroomDb`).

**Cost and delay.** A voice costs 0.04 to 0.52 s of one core per second of slide (Release), so two at once. A slide is
first heard two ticks after it starts, plus the network, plus making the voice (30 to 600 ms, longest for the rifle on
wood). A change of slip, and the stop, are heard 0.25 to 0.7 s late, the render's lead.

**What slides.** Thrown level, or 0.3 rad up or down, on the test map's concrete at each prefab's size, mass and material:
the cardboard box, first aid kit, basket, bread, rice, water bottle, rifle and firewood land at 5 to 10 m/s and are heard
sliding for 1 to 2 s (30 to 56 ticks). A tin of beans, the dinner plate, the pan lid and the frying pan slide only when
thrown level, under 0.7 s. The shovel, the wrench set and a 1 kg gold bar hop, and a crowbar tumbles end over end:
touches of a tick each, heard only as drops. A wooden board thrown nearly flat slides about 2 s and is heard all the way
(`DroppedThingsTests`, at the map's gravity). Pushed things stay on their stored takes (`EntityState.Wheels`).

**Tests.** `ContactSlidesTests`: the message round trip, the nearest two heard, the linger, the empty message, and a slide
rendered from a key finite, under full scale, not silent, and quieter at zero slip. `DroppedThingsTests`: a board thrown
along the floor is heard on its own id, one key, at the map's gravity, until it stops. `LooseContactsTests`: the levels
above and the cost.

**Left open.**
- Smooth floors and wood are 20 to 40 dB under the law; Cody's ear decides whether that is right (decision 4 of 18.14:
  the law's levels were too loud).
- A long thing tumbling on concrete is heard only as drops; a scrape on each touch would need the contact's slip in the
  drop.
- The thing's roll (a tin, a bottle) is solved as a slide; the stream does not say which it is.

### 18.26 Litter from the trees, and the sound of leaves moving in a gust (2026-12-09)

Stage 5, step 7 continued. 18.20's layer was seeded from the ground tiles' land cover alone, and no shipped map's tiles
carry tree cover, so no map had a litter cell and nothing could be heard. Two parts are in: the layer now falls from the
leafy bodies that stand on the map, and the sound of moving leaves is a library synth that the lab can hear. It is not
yet played in the game.

**Litter from leafy bodies.** Every fixed, non-solid body whose material has the table's leaves property (a crown, a
hedge, a wood) drops litter under its footprint and drifting past it, out to 1.5 times the body's height
(`LitterField.DriftPerHeight`; `LitterSystem.Sources`). The cover falls off linearly to that edge, a simple stand-in
for the measured exponential fall-off. The 1.5 comes from a willow in Hokkaido: its upper crown dropped leaves 15 to
25 m from the trunk and its lower crown 5 to 15 m, further in the windy leaf-fall season
([J-STAGE willow leaf dispersal](https://www.jstage.jst.go.jp/article/jjfs/91/2/91_2_104/_article/-char/en); see also
the [Journal of the Japanese Forest Society](https://www.jstage.jst.go.jp/article/jjfs/96/3/96_132/_article/-char/en)
and the [VU wind-influenced litterfall model](https://research.vu.nl/en/publications/a-model-of-wind-influenced-leaf-litterfall-in-a-mixed-hardwood-fo/)).
A park crown 8 m deep then drops litter 12 m past its drip line, inside that band. When sources overlap a cell, the seed
keeps the largest cover any one of them gives. A footstep or a tyre reads the litter only on open ground
(`LitterField.LiesOn`: the table's ground family, not a carriageway), so leaves blown onto a road, a pavement or a floor
are not heard yet. The server seeds the layer off the tick and steps it there too (`LitterSystem`).

Measured: the city lays 938 litter cells, Elm Park's five trees each with cover of at least 0.5 under them, and the
client lays the same cells (`LitterFieldTests`). Magnolia lays 130,805 cells, seeded in 74 ms with a step of 10.1 ms
(Debug), and its client matches it cell for cell (`RealPlaceMapTests`). That step is ten times the 1 ms tick budget,
which is why it runs off the tick.

**The voice.** `OpenFPS.Sound/Core/Nature/LitterSynth.cs` is the sound of dry leaves tumbling over the bed. A lifted
leaf moves at 0.4 of the air speed at 0.1 m (`CreepShare`, unsourced). Its edge strikes the bed about twice per turn,
and one turn is a leaf's length, so the strike rate is moving leaves x 2 x leaf speed / leaf length. Each strike is the
crown's leaf strike (`FoliageSynth.LeafStrike`, now shared between the two synths): a tap followed by the membrane's
short ring. The dry leaf rings 1.6 times higher than a living one (`DryTone`, unsourced: drying stiffens the lamina).
The strike's force grows with its closing speed by the crown's law (power 1.2), and the closing speed is the leaf's
speed times a uniform cosine. The number of moving leaves comes from the layer: the aloft share times the patch's area
times a top layer one leaf thick (250 leaves of 40 cm² per square metre). The air is read live, so strikes come and go
with each gust inside the layer's one-second step. Still air or wet litter makes no sound. Above 6,000 strikes a second
the extra strikes are added as level, as the crown does. Each strike's distance is drawn evenly over a ring of ground
round the ear and falls off as 1/r, so the leaves nearest the feet are heard one by one over the merged far ones.

**Its anchor is measured, not chosen.** The crown's living-leaf strike was 20 dB too quiet for a dry leaf. Instead
the level comes from the game's own leaf footsteps. The 137 takes in `FOOTSTEPS/Leaves` were each brought to the
folder's median and played with full scale at `Loudness.FootstepDb` (68 dB, so 1 FS is 0.0502 Pa). They hold about 55
clicks per step over 328 ms, and the median click is 0.00125 Pa at a metre (75th percentile 0.00221), centred near
4.3 kHz. Those clicks were struck at the heel's speed, `Footsteps.HeelVelocityRatio` 0.28 x 1.4 m/s = 0.39 m/s, so
`DryStrikePascals` is 0.00125 at `DryStrikeSpeed` 0.39 m/s. A single synthesized strike at that speed peaks at a
median of 0.00140 Pa, +1.0 dB from the anchor (`LitterSynthTests`, within 1.5 dB).

**Lab renders** (`--litter out=DIR`). A 16 m square of dry litter, stepped once a second in a 10 m wind that rises
from 2 m/s to a gust, holds it for 6.4 s and falls back over 3 s, heard from inside the patch (leaves from 0.5 m to
9 m off). Each file is at game level: the 15 m/s gust's loudest second is placed as the source's level, 49.8 dB, at
compression 0.8, with one gain (-36.4 dB) for the whole set.

| Gust at 10 m | rms dBFS | loudest second | peak dBFS |
|---|---|---|---|
| 9 m/s | -80.0 | -72.0 | -40.3 |
| 12 m/s | -49.3 | -42.0 | -16.6 |
| 15 m/s | -43.4 | -36.4 | -14.8 |

At 6 m/s nothing lifts, since the air at 0.1 m stays under every threshold. At 15 m/s the layer's aloft share reaches
1.77 (litter carried in from upwind) and about 400,000 strikes a second. The same patch wet is silent. The spectrogram
shows separate broadband crackles over a 2 to 7 kHz bed. Compared with a leaf footstep take, the synth has less above
8 kHz and less at 1 to 2 kHz. This is noted and not yet fixed. The files are in ~/openfps-listen/leaves-in-a-gust/
with a README.

**Fingerprints and ratchets.** The wire hash moves from cb94302e66d5 to f9f5695ca366, because the Environment, Physics
and Sound sources are hashed whole. Nothing sent changed. `FoliageSynth`'s strike was moved into `LeafStrike` with the
same draws in the same order, so the trees are bit for bit as before: RenderFingerprint and EmitterStreamReplay pass,
and the door and cart fingerprints are unchanged. Each ratchet's files list gains `LitterSynth.cs`; the allowances,
layers, types and crossings are unchanged.

**Left open.**
- The voice in the game: built the same day, section 18.27.
- A tyre on litter still reads Gravel, because `RoadSurfaces` has no Grass or leaves entry. Adding one moves the door
  and cart fingerprints, so it waits for its own task.
- The lift-and-land totals (`LiftedLastStep`, `LandedLastStep`) are still not voiced as events of their own. The
  voice above hears the leaves while they move, not the instant a patch lifts.

### 18.27 The leaves heard in the game (2026-12-09)

Stage 5, step 7 continued: the voice of 18.26 played round the listener, behind `OPENFPS_MOVING_AIR=1`, as rain's
patches are.

**The cells heard.** `OpenFPS.Audio/Core/MovingLitter.cs` reads the client's layer (`IAudioSources.Litter`, set by
`ClientAudioSystem` only with the lever on) each frame, cell by cell, within four cells of the ear (32 m at 8 m cells).
A leaf-litter cell with leaves aloft scores its aloft share over the square of its distance, the power it brings to
the ear, and the four best are played (`LitterFeeds.Slots`). A cell keeps its slot while it stays among them, so a
voice does not jump; a slot let go is refilled only on the next frame, so one id is never stopped and started in the
same frame. These are single-cell reads while the layer's step runs off the thread, a few dozen a frame.

**Each slot.** The cell is a disc of its area on the ground under the ear's height, giving the synth its nearest and
furthest leaves (`NearMetres`, `FarMetres`; at least the ear's height). Its moving leaves are the aloft share times
the cell's area times 250 leaves a square metre, as in the lab, and its air is the world's weather at 0.1 m over the
cell's middle. `OpenFPS.Audio/Fmod/LitterVoices.cs` holds the feed and `LitterVoiceState`, which does what
`RainVoiceState` does: it renders pressure at the ear times the distance to the cell's middle, measures its own level
over 1.5 s, renders that level at a 60 dB reference and publishes it, and the survey places the voice by it
(`Hearing.Place`, the extent the distance). Until the first measurement it is placed at 30 dB at a metre. Under 10 dB
at a metre (near the threshold of hearing) it plays quieter rather than being lifted, so the first leaves of a gust stay
a few quiet leaves.

**Its headroom is measured.** The 10 ms peaks over the level, measured the way the voice measures it
(`--litter` now prints them), reach 33 dB at the 99.9th percentile when a 9 m/s gust moves a few leaves half a metre
off, and 27 dB with the game's nearest leaves at the ear's height. `HeadroomDb` is 35. Standing in a cell of 6,000
moving leaves in 4 m/s air, the voice renders at -34.6 dBFS with peaks at -17.7 and measures 60.7 dB at a metre
(`MovingLitterTests`).

**Its path.** Each slot asks the acoustic worker for a path from 0.5 m over the cell's middle (the ground is no wall),
every frame within 15 m and every second frame beyond, keeps the last answer, and is silent until the first one, so
leaves beyond a wall are heard through it. `VoiceKind.Litter` carries its own path (`HeardFrom.Own`); its probes are
`VoiceRegistry.LitterProbe(slot)`, below the rain's. The model table's `litter` row builds the voice from the key
`litter:<slot>`.

**Measured in Elm Park** (`/tp -340.0 168.0 0.1`, the client's layer from the city, a minute of steps). In the city's
default wind (4.5 m/s at 10 m) nothing lifts anywhere on the city, so nothing is heard. In a 12 m/s wind 68 cells lift,
four slots sound round the spot, the nearest 2.4 m off, and the one past the tree at (-338, 170) is occluded 0.77 by
its trunk.

**Fingerprints and ratchets.** The wire hash moves from f9f5695ca366 to f8047e1b8f2a, because `OpenFPS.Models` is
hashed whole and its table gained the row; nothing sent changed. The door renders are bit for bit and the cart
fingerprint is unchanged. Each ratchet's files list gains `MovingLitter.cs` and `LitterVoices.cs`.

**Left open.**
- The ground under every cell is taken at the listener's feet. Elm Park is flat; on a slope the nearest and furthest
  leaves and the probe's height are off by the slope.
- Only leaf litter is voiced; grit, snow and sand have no synth.
- A passing bus did not lift the litter: the client's step read the weather alone. Done in 18.28.

### 18.28 A passing bus lifts the leaves (2026-12-09)

Stage 5, step 7 continued (18.20 step 7, "under a passing bus"): the air a moving body pushes (`AirField`, 18.1) now
lifts the litter as the wind does, on the server's layer and the client's, behind `OPENFPS_MOVING_AIR=1`.

**Which bodies.** The client's step takes the moving air's last published list (`AirFeed`: the vehicles within 80 m of
the ear), copied when the step starts off the thread; the server's takes its map's `AirField` (`AirFieldSystem`:
every vehicle and anyone running). `LitterField.Step` gained the list as `movers`.

**Read along their ways.** A bus at 12 m/s crosses a cell in under a second, and its wake at the kerb is a metre or
two wide, so neither the 64 m air cells nor an 8 m cell's middle can see it. Each step is cut into pieces of 0.2 s;
in each, every body is set back along its velocity to the piece's middle, and every cell its air can reach is read at
points 2 m apart near the body, further apart where the wake has widened (half its width there), as the weather there
plus that body's air (`AirField.VelocityOf`, the movers' share of `Sample` with the arithmetic unchanged). A cell lifts
by the share of its points over the threshold, weighted by the piece's time, and the rest of the step by the weather
alone. A cell a body lifted does not settle that step, and the body's push is added to what carries its leaves aloft.
Where two bodies' air crosses one cell in one piece, the stronger is taken rather than their sum.

**Which cells are read.** Only where the weather alone leaves the leaves lying, and only where the body's air can
reach the threshold less the weather there (|w + d| is at most |w| + |d|), never below a quarter of the threshold.
`AirField.Reaches` bounds a body's air at a point, or over a whole cell with a margin, from the same terms with every
gap at its smallest and every shape at its largest, so a cell it skips is one the air could not tip. Reading every
cell within 80 m of each bus, and every point with the whole field, cost 185 ms a step for twenty buses; now about a
millisecond a bus.

**Measured.**
- A bus at 12 m/s, 0.8 m off the edge of a 16 m strip of leaves in still air: 0.20 of the cover lifted from four kerb
  cells, the leaves aloft all behind it, none in the cells ahead. A walker lifts nothing, and wet leaves stay down
  (`LitterFieldTests`). In still air a bus's air is over 0.7 m/s, the lightest leaf's threshold, within 41.0 m of
  its middle; past that bound it is under it at every bearing.
- Heard: a bus in still air by a 64 m patch lifts leaves that sound in four slots, the nearest over 20 m from the ear
  at the kerb (`MovingLitterTests`).
- On the city (`ABusUpMainStreetLiftsTheKerbsLeaves`): Main Street's east pavement under the street trees has 0.5 of
  its ground in leaves. The city's default wind lifts nothing there. A bus at 40 km/h up the outer lane lifts 3.75
  cells' worth over eight seconds, up the inner lane 2.46, and three cells sound at `/tp 7.5 30.0 0.2` (on the
  pavement by the tree at (8.2, 27), checked standable with AudioLab `--walk-pair map=city ears=7.5,1.7,30`).
- Cost: twenty buses at 15 m/s on a kilometre square of leaves, in a breeze just under the leaves' thresholds where a
  wake tips cells tens of metres back, add 16 to 29 ms to a step that otherwise takes 1 ms (it varies with what else
  the machine is doing). The step runs once a second off the tick's and the placement thread.

**Fingerprints.** The wire hash moves from f8047e1b8f2a to 41fbc1d4ba8f, because `OpenFPS.Physics` and
`OpenFPS.Environment` are hashed; nothing sent changed. The replays, door renders and cart fingerprint are unchanged.

**Left open.**
- Where the weather already lifts a cell, a body's air adds nothing to it; reading those out to 80 m in a gusty wind
  was most of the cost, and the leaves there are moving anyway.
- Two bodies' air in one cell at once is taken as the stronger, not summed.
- The body's air is read 0.1 m over the ground under the body, not under the cell: on a slope the two differ.

## Decisions (Cody, 2026-10-11)

- Approved as recommended, all ten (section 8), with two changes:
- **Soft bodies as well as rigid ones** ("I will want soft bodies as well as solid bodies"). This changes the
  rigid-body engine decision: our own solver was recommended for rigid bodies alone. Checked 2026-10-11 on
  the projects' own pages: Jolt Physics (MIT) lists soft bodies (a soft ball, cloth), ragdolls, wheeled and
  tracked vehicles, a full set of constraints, height-field terrain and triangle meshes, deterministic
  simulation, and x64 and ARM64 on Windows and Linux; JoltPhysicsSharp (MIT) binds it for .NET 9 and 10.
  BepuPhysics v2 (Apache-2.0, pure C#) lists no soft bodies.
- **The engine: Jolt Physics through JoltPhysicsSharp** (Cody: "yes record that"). Jolt solves rigid and soft
  bodies, joints and contacts inside `OpenFPS.Physics`, behind our own types: nothing outside Physics sees
  Jolt. Ours stays ours: the geometry (our BVH and Embree are the truth; each tile's shapes are handed to Jolt
  as they are to Steam Audio, and kept in step), the approved walk, the tyre model, ballistics, air and wind,
  fire, water, and every contact turned into a heard impact. The native library ships as FMOD's and Steam
  Audio's do (OpenFPS.Native). Stage 0 measures its cost and its soft bodies in our scenes before anything
  depends on it.
- **Gravity is a property of the world** ("adjusting the gravity as a property of the world will effect
  everything on the world"): one value per world, 9.80665 m/s² by default, read by everything that falls,
  rolls, flies, sloshes or sways (players, bodies, vehicles, projectiles, water, fire's buoyant plume,
  thrown objects), never a constant in code. Stage 2's "one constant per law" removes the 40 copies of 9.81.
