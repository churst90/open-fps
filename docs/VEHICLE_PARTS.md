# Vehicle parts

A plan to make every part of a vehicle that makes a sound make it from its own mechanism: tyres, suspension, the
body and its load, doors and closures, brakes, drivetrain and accessories. Written 2026-11-30 at Cody's request.

## Why

Cody, 2026-11-30: vehicles are what the next VPS update shows off ("I will update the vps when those are done"),
and then: "tires and suspension next please, any other part that could make sound on a vehicle. shocks. different
door noises for like big trucks, new cars, etc, sliding van doors and so forth". Earlier the same day: "if they have
real shells that means they also need real suspension, trailers on tractors bang when the tractor trailer goes over
bumps, or how loose trailers jump around".

The rules are the project's: one law per mechanism, each part's sound driven by its own physics, a published
measurement as the check, nothing fitted, nothing bought, no special case per vehicle or map. An approved sound is
not respecified: where a part already has an approved sound, the new mechanism reproduces it at that part's own
values before it is allowed to vary.

## What there is now

- **Tyres rolling** (`VehicleSynth.Tyre`): noise through a speed-dependent low-pass and a 400 Hz high-pass, anchored
  to the CNOSSOS-EU light-vehicle level at 20 m/s, rising 30 log v, plus one tread-block tone (blocks times wheel
  speed, one tone in phase on every tyre). The road surface does not enter: gravel, dirt, snow and ice roll as
  asphalt. The tyre's size enters only through the tone's pitch. No air cavity, no pitch sequencing of the tread, no
  load or width, no texture from the road's own surface.
- **Tyres sliding** (`TyreFriction`, `StickSlipVoice`): squeal, chirp and skid as one stick-slip continuum on the
  friction demand, shaped on one recording; approved. The surface decides only whether a slide keeps its note
  (`RoadSurfaces.StickSlipOf`).
- **Wet roads** (`WetTyres`, docs/WET_ROADS.md): ejection hiss, drops on the arch, bow wave, puddle splash. Approved.
- **A wheel meeting a step** (`WheelStrikes`): the level crossing's rails, predicted by the client from the map ahead
  of time and placed at the sample; clack, rail ring and the tread band's thump. Approved 2026-10-08.
- **The tyre's forces** (`WheelDynamics`): Pacejka's Magic Formula, combined slip, load sensitivity, wet grip.
- **Suspension**: none. A driven car rests on the mean of four ground rays (`WheelRays.Rest`); traffic on one sample
  under its middle. Nothing travels, nothing leaves the ground (docs/PHYSICS_BOUNDARY.md gaps 5 and 14).
- **Body**: the shell as a barrier (docs/GEOMETRY.md stage 6), the body's modes and the cabin as the engine's path
  out (`VehicleBody`), cabin wind noise from one anchor per vehicle. No rattles, no loose load, no creaks.
- **Doors**: one car door for every vehicle (`CarDoor`), octave bands fitted to one recording and approved
  2026-09-28; its own TODO says a van's sliding door and a truck's cab door wait for something to fit. Power windows
  are a mechanism (`CarWindow`). Building doors are mechanisms (`KnobDoor`, `PushBarDoor`, `SlidingDoor`).
- **Brakes**: the tyre's grip stands for the brakes; no brake torque, no pad, no disc. Air brakes on buses and their
  quick-release valves exist (`Pneumatics`, route stops).
- **Drivetrain**: the clutch and gearbox live only in the sound (`Driveline`); the server shifts instantly.
- **Accessories**: radiator fans, the alternator's load, horns and sirens. No belts, pumps, wipers or relays.

## Every part that sounds

Grouped by what drives it. Each item names its mechanism; the stages below take them in order.

**The tyre and the road.** Tread blocks striking the road and snapping out (impact and air pumping in the grooves,
the horn between tread and road raising 1 to 3 kHz); the tread's pitch sequence, which spreads the block tone; the
air cavity's ring (about c / pi D, 200 to 250 Hz on a car) carried into the cabin through the wheel; carcass and
belt vibration from the road's megatexture (low, rumbly on rough or patched roads); the surface itself: dense
asphalt, porous asphalt, concrete with joints, paving setts and cobbles, gravel (stones crushed, rolled and thrown
against the arches), dirt, packed snow (squeak and crunch with the cold), ice; road features met by one wheel at a
time: expansion and slab joints, manhole and utility covers, potholes and patches, kerbs, speed bumps, raised
markers, rumble strips (a drone at speed over spacing). Tyre parts: width, diameter, load, pressure, tread depth,
pattern, studs, a truck's dual wheels and a bike's narrow ones.

**Suspension.** Springs and dampers per wheel; the body's heave, pitch and roll; the wheel's hop; bump stops met on a
big bump or landing (a dull thud); top-out on rebound (a clunk); worn top mounts, drop links and bushes (knock,
clunk, creak); leaf springs on trucks (interleaf squeak, the shackle); air springs on buses (levelling valve hiss,
which the kneel already has); a car leaving the ground and landing.

**The body and what it carries.** Panels and trim buzzing, squeaking and rattling when the body's acceleration beats
their preload; loose things in the cabin, a pickup's bed or a van's back; a trailer on its hitch, the slack taken up
with a bang over a bump, a loose trailer bouncing on its own springs; tailgate chains; a roof rack's whistle; cargo
straps buzzing in the wind.

**Doors and closures.** Hinged doors by build (a light old car, a heavy new one with double seals and an airtight
cabin, a truck's tall steel cab door, a bus's folding doors); a van's sliding side door (rollers in three tracks,
the latch's catch at front and rear, a power door's motor and cable); a box truck's roll-up rear door; hatches and
tailgates on gas struts; a pickup's tailgate dropping onto its cables; bonnet and boot lids; central locking
actuators.

**Brakes.** Disc squeal (pad stick-slip on the disc, at light pressure and low speed, with temperature and
humidity); grinding of a worn pad's backing plate; drum brakes; ABS (the valves' pulses and the pump); the parking
brake's ratchet; a truck's engine brake (the compression release: the exhaust valve opened near top dead centre,
which the engine model can do from its own cylinder pressure); air brakes (exist).

**Drivetrain.** Gear whine at the mesh frequency (transmission error, helical against straight cut); the
differential's hypoid whine; clutch engagement and chatter; driveline clunk on load reversal; a worn CV joint's
clicking on full lock; a motorbike's chain; the gear change itself (synchro and gate).

**Accessories.** Belt squeal (cold start, the air-conditioning clutch engaging); power steering pump whine at full
lock; the air-conditioning compressor's clutch click; the fuel pump priming at key-on; wipers (motor, linkage, the
blade's chatter on a drying screen); the indicator relay's tick; a truck's reversing alarm; chimes; the exhaust
ticking as it cools (exists as a sound, not yet from the metal's heat).

## The design

One rule set, every vehicle, parts as data:
- **Physics where it is gameplay, sound where it is heard.** Suspension is physics: a car that pitches under
  braking, leaves the ground over a crest and lands is the server's (physics stage 6). The sounds of a road feature
  are predicted by the client ahead of time, as the rail strikes are, from the map and each wheel's path, so they are
  placed to the sample with no wire traffic. Where a sound needs the suspension's state (a bump stop met, a landing),
  the client runs the same suspension law from the same road profile, from `OpenFPS.Physics`, not a copy.
- **Parts as data.** Tyre size, pattern and pressure; spring rate, damping and travel; door mass, seal and latch;
  brake kind; each a `[Tunable]` field on the vehicle's preset with a sourced default and a plain description, so the
  schema editor and later the mechanic's shop (docs/ENGINE_TUNE.md) can change them.
- **Wear as a part.** A worn top mount, a dead damper, a glazed pad, a worn CV joint are values of the same parts,
  not extra sounds: the shop's faults to find by ear.
- **Cards.** Each mechanism's check is a published measurement: CNOSSOS-EU (Commission Directive (EU) 2015/996 and
  its 2021 amendment) for rolling noise by octave, category and surface; national road-surface correction tables
  that are open (the Dutch RMV 2012 surface table, which lists paving blocks); FHWA reports for rumble strips;
  open theses for cavity resonance, damper and bump-stop rates, ride frequencies and brake squeal. Recordings
  found online are measured as spectra only (as for the sliding doors), never shipped.

## Stages

Each new sound is behind a lab lever until Cody has heard it, measured before and after against its card.

1. **The tyre and the road.** Rolling noise by surface (the CNOSSOS surface corrections, gravel and dirt from
   stones crushed and thrown, snow and ice), by tyre (width, diameter, load, pressure, pattern with its pitch
   sequence, so the tone spreads as a real tread's does), the air cavity into the cabin. Then road features met
   wheel by wheel, generalising `WheelStrikes` from the rail's step to any profile (step up, step down, groove,
   bump, pothole, cover), and the city generator gives its roads what their class and age would have (joints in
   concrete slabs, covers, patches, potholes, speed bumps where the plan puts them). No wire change.
2. **Suspension in the physics.** Per wheel: spring, damper (bump and rebound), bump stop, the tyre's own vertical
   spring, the wheel's mass; the body's heave, pitch and roll; leaving the ground and landing (physics stage 6's
   first item, gaps 5 and 14, brought forward). Ride frequencies and damping ratios from open sources per kind
   (cars, pickups, vans, trucks, buses on air). The driving replay regenerates once, on purpose, and the wire hash
   moves (each wheel's travel and its speed join `WheelState`).
3. **Suspension heard.** Bump stops, top-out, the wheel's hop and the body's thump in the cabin, from the travel and
   its speed; worn parts as values; leaf-spring squeak and air-spring hiss on the vehicles that have them.
4. **The body and its load.** Buzz, squeak and rattle from the body's acceleration against each loose part's
   preload; loose things in the cabin and bed; trailers on a hitch with their slack (needs a joint, gap 11), and a
   tractor-trailer and a towed trailer added to the city's fleet.
5. **Doors and closures.** A door as a mechanism (leaf mass and speed, seal compression, latch catch, panel modes
   from its size and gauge, the cabin's air pushed out through its vents), whose economy-car instance reproduces the
   approved `CarDoor` within its own card before any other door is made from it; then the builds listed above, the
   sliding van door, the roll-up rear door, tailgates, bonnets and locks. May run beside stages 1 to 4: other files.
6. **Brakes.** Brake torque per wheel and the pad on the disc (physics stage 6's drivetrain item); squeal, grind,
   drum, ABS, the parking brake, the engine brake on the diesel trucks.
7. **Drivetrain and accessories.** Gear and differential whine, clutch, driveline clunk, CV clicks; belts, pumps,
   the compressor clutch, wipers, relays, the reversing alarm.
8. **Traffic under the same model** where its cost allows, measured with the city's 40 cars; beyond it the client's
   prediction of road features still sounds every wheel.

Stage 5 may run beside 1 to 4. Stage 6 needs 2. Stage 7's accessories may run beside anything; its drivetrain part
goes with physics stage 6.

## Decisions for Cody

1. Should the client run the suspension law itself for the sound (same code, same road profile), or only play what
   the server sends? Recommended: the client runs it; the wire carries only what gameplay needs, and the sound is
   placed to the sample, as the rail strikes are.
2. Should the city's roads get the features a real city's roads have (concrete slab joints, utility covers,
   patches, potholes by age, speed bumps by a rule of the street's use), made by the generator? Recommended: yes;
   they are what makes driving a street sound like that street.
3. Should the approved car door be rebuilt as a mechanism that must reproduce it, or kept as it is with new
   mechanisms only for the other doors? Recommended: rebuilt, with the approved render as its test, so a heavier door
   or a worn latch can follow from the same parts.
4. Which vehicles get worn parts by default in the city? Recommended: none until the shop exists; then traffic's age
   decides.
