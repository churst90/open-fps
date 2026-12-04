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
- **Suspension**: a driven car stands on springs, dampers and tyres per wheel and leaves the ground (stage 2,
  2026-12-03); traffic still rests on one sample under its middle.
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

## Stage 1 results so far (2026-11-30)

Rolling noise by octave band, `LabLevers.RollingByOctave`: the game's since Cody approved it from renders
(2026-11-30); `LAB_ROLL=0` plays the old roar in the lab.

- The law: CNOSSOS-EU's rolling noise, L_WR = A_R + B_R lg(v / 70) in the eight octaves from 63 Hz to 8 kHz, for
  categories 1 to 3, from the amended Table F-1 of Directive (EU) 2021/1226. Categories 0 and 4 take category 1's
  table. The road's correction comes from the surface's new `RoadSurfaces.Texture` column: concrete takes fine
  broomed concrete (RIVM 2019-0023, Table F-4, its 70 to 120 km/h range clamped); asphalt is the reference road,
  and gravel, dirt, snow and ice roll as the reference until an open table for them is found.
- The level: the bands give the shape only. Their sum stays at the approved anchor, `TyreProfile.ReferenceDb`
  (84 dB at 1 m at 72 km/h per tyre), which is about 5 dB under the card's own level; the anchor is kept because
  the tyre's level was approved by ear. With the lever on, the tread tone is left out: the bands already hold it.
- The bank: each octave is a 6th-order Butterworth band (three sections each side, edges an octave apart), scaled
  to unit power for white noise. That is 48 biquads per tyre per sample. The coefficients take tens of
  milliseconds to build, so they are built when the engine voice is made, off the placement path.
- Three faults found on the way. With one noise shared by all bands, neighbouring bands cancelled at their common
  edge and the sum came 5 dB low with a tilted spectrum: each band now has its own noise. With 4th-order bands,
  the loud 1 and 2 kHz bands' skirts filled the quiet octaves (4 kHz read 4 dB over the card): the bands are 6th
  order now, and their gains are solved from each band's measured leakage into every octave. Where that solve asks
  a band for negative power (concrete above 2 kHz, where the card falls faster than any skirt), the band is
  silenced and the others solved again; its octave then reads up to 1.5 dB over the card.
- Measured, i4_economy's tyres alone at 1 m, dBA, lever on, octaves 63 Hz to 8 kHz then the total:

  | Speed | 63 | 125 | 250 | 500 | 1k | 2k | 4k | 8k | Total |
  |---|---|---|---|---|---|---|---|---|---|
  | 50 km/h | 41.9 | 53.8 | 62.0 | 73.4 | 82.6 | 79.1 | 70.2 | 55.7 | 84.8 |
  | 90 km/h | 53.9 | 65.2 | 70.9 | 80.2 | 90.8 | 88.3 | 79.1 | 66.4 | 93.2 |
  | 110 km/h | 50.0 | 69.1 | 73.0 | 81.9 | 93.3 | 91.8 | 83.7 | 70.0 | 96.1 |

  From 125 Hz to 8 kHz each octave is within about 1 dB of the card's shape (the card less 5 dB). The 63 Hz
  octave scatters by a few dB in the lab's short windows. Lever off, the same car reads 84.8 dBA at 50 km/h and
  94.2 at 90: the level is unchanged, the colour is what moves (the old shaping put 500 Hz level with 1 kHz at
  50 km/h; the card has 1 kHz 9 dB above it).
- Tested in `RollingOctavesTests`: the bands sum to the anchor at 72 km/h for each table, and the bank plays each
  table's shape within 0.6 dB per octave (one octave allowed to 2 dB, the concrete case) and its power within 0.5 dB.

- The bands are set from the speed every 64 samples of the voice's own count, not once per mixer block: set per
  block, the stream depended on the block's length (`BorrowedVoiceDopplerTests`).
- The city fleet's approved table (`CityFleetVoiceTests`) moved with it: the tyre-led cars 1 to 3 dB down below
  2 kHz and up to 0.6 dB up above it at 50 km/h.

The tread's pitch sequence, in the game at `LabLevers.TreadShare` 0.3 since Cody approved it from renders on
2026-11-30 (`LAB_TREAD=0` leaves it out in the lab), and `LabLevers.TreadUniform` (`LAB_TREAD_EVEN=1`, every block
one length, for comparison):

- What a tyre had: a block count (`TyreProfile.TreadBlocks`), all blocks one length, and with the octave bands on
  no tread at all. Real treads are not evenly spaced. Even blocks put the pattern's sound into one tone at the
  block rate and its harmonics (US3989780A); makers place three or four block lengths in a sequence that spreads
  it.
- The sequence: US4823853A's 64-pitch sequence of small, medium and large blocks, at 17-21-26 for a passenger
  tyre, 18-21-25 for a light truck and 19-21-24 for a medium or large truck (`TreadPitches`, new
  `TyreProfile.TreadSpacing`, passenger by default; the heavy truck and the two pickups take theirs). A tyre with
  another block count takes the sequence stretched or shrunk to it.
- The sound: a pulse at each block's leading edge as the wheel turns, split between the two samples it falls
  between, mixed into every octave band's noise as `TreadShare` of its power. Each pulse carries a third over the
  mean block rate, so above the block rate the lines hold the noise's power per hertz and the card's octaves are
  kept. Below it a tread has little to give: at share 0.3 the 63 to 250 Hz octaves fall about 1 dB, at share 1
  an even tread leaves them empty and a sequenced one 12 to 13 dB down.
- What sets the share: nothing found. Liljegren (Chalmers, 2008) measured a tread pattern's sequencing move energy
  between bands while the total barely moved (75.48 dBA as made, 75.37 randomised, 75.65 with three pitches), but
  no source gives the tread's part of the whole. Cody's ear set it at 0.3 in the sequence.
- Measured, one tyre at 72 km/h on the reference road, 68 blocks, radius 0.31 m (block rate 698 Hz), against the
  road alone:

  | Case | 63-250 Hz | 500 Hz | 1 kHz | 2 kHz | Total | Strongest line's share of 0.7 to 1.4 times the block rate |
  |---|---|---|---|---|---|---|
  | Even, share 0.3 | -0.9 to -1.3 | +3.8 | -0.3 | -0.4 | +0.26 dB | 47.7 % at 698 Hz |
  | Passenger, share 0.3 | -0.9 to -1.3 | +0.3 | +0.3 | +0.6 | +0.26 dB | 6.8 % at 780 Hz |
  | Truck, share 0.3 | -1.0 to -1.4 | +1.5 | -0.2 | +0.7 | +0.20 dB | 9.9 % at 708 Hz |
  | Even, share 1 | below -50 | +7.4 | -0.2 | -1.8 | +1.02 dB | 99.7 % at 698 Hz |
  | Passenger, share 1 | -12.5 to -13.2 | +0.6 | +1.1 | +1.4 | +0.75 dB | 12.0 % at 780 Hz |

- Tested in `RollingOctavesTests`: the edges go round once in the patent's lengths, a sequenced tread at share 0.3
  keeps every octave within 1.6 dB and the total within 1.2 dB, and the strongest line holds over 40 % of its span
  for even blocks and under 15 % for sequenced ones.
- The speedway pace car's tyres had 4 tread blocks (`PoliceCar`) where every other treaded tyre has 28 to 96; it
  takes the road interceptor's 60 (Cody, 2026-11-30). The race cars run slicks, no blocks, so no tread.

The tyre's air cavity, in the game at `LabLevers.CavityRing` since Cody approved it from renders on 2026-11-30
(`LAB_CAVITY=0` leaves it out in the lab):

- The law: the air in a tyre is a torus, and its first mode has one wavelength round it, f = c / L with
  L = 2 pi R_eff and R_eff halfway between the rim and the tread (Carlsson and Idoffsson, Chalmers 2022, eq. 2.1 to
  2.3, after O'Boy 2020). Rolling splits it into a wave with the tread and one against it, (c - v) / L and
  (c + v) / L. The sizes come from each axle's `TyreSize`, so nothing new is declared and the wire hash stays.
- Against Choi (Purdue 2023, table 5.6, five tyres at 30 mph): the law's split is 14 to 16 Hz where 12 to 18 Hz was
  measured, so the load's own split is inside it; its centre is 5 to 11 % under the measured one. The plain law is
  kept and the gap noted.
- The level: each peak stands over the wheel's own sound by a set amount, 5 dB for the lower wave and 10 dB for the
  upper (vertical) one, the two ends of Cao and Bolton's foam test (Inter-Noise 2018: filling the cavity took 5 to
  10 dB off the rim's two peaks), the upper the stronger at the hub (Choi, figures 5.12 and 5.13). Q 70, from Choi's
  208 Hz hub-force peak being about 3 Hz wide.
- Where: the cavity hardly radiates out of the tyre, so it rings only on what each wheel carries into the cabin
  (rolling, squeal and strikes), through the hub, in `EngineProcessor`'s cabin loop (`TyreCavity`). Outside the car
  nothing changes. The rail wheel strike keeps its own approved cavity tap.
- Measured, the small car (195/65R15, 215 Hz at rest) through the game's mixer from the driver's seat, against the
  lever off: peaks at 205 and 223 Hz at 50 km/h and 196 and 234 Hz at 100 km/h, within one 2.9 Hz bin of the law;
  7 dB up on the upper wave and 4 dB on the lower in that bin; total level within the run-to-run spread. At 50 km/h
  the engine still covers the band; at 100 km/h the upper peak stands 5 dB over the cabin round it. Heavy rain on
  the roof drowns it.
- Tested in `TyreCavityTests`: the split and centre against Choi's five tyres, one note at rest, each peak's gain
  and width, and unity far from them.
- Renders: `~/openfps-listen/tyres-cavity`, approved by Cody ("sounds good", 2026-11-30).
- A tyre's tread spacing was lost on a trip through the machine files (`MachineTests`), so a light truck's tyre came
  back as a passenger's. The tyre part now carries `treadSpacing`.

Road features met wheel by wheel, in the game since Cody approved the renders on 2026-11-30 (`LabLevers.RoadEnvelope`;
`LAB_ENVELOPE=0` leaves it out in the lab):

- The law: a rolling tyre does not follow the road point by point; its tread wraps a short obstacle and bridges a
  gap shorter than its patch. `TyreEnvelope` is Schmeitz's tandem elliptical cams (TU Delft thesis, 2004; the
  enveloping half of MF-Swift): two superellipse cams a contact spacing apart, each resting on the highest road
  point under it, in ten tracks across the tread; their mean less the cam height is the road the wheel feels.
  The shape is the fit for TNO's 205/60R15 at 2.2 bar (MF-Swift 6.2's `TNO_car205_60R15.tir`, the tyre the grip
  already uses): cams in free radii, the patch from the deflection. Other sizes and pressures take their
  stiffness by Rhyne's form (Tire Science and Technology 33(3), 2005) as a ratio to that tyre's.
- The shapes a wheel meets are `RoadRelief`: step, groove, ridge, hump, disc (a pothole or a cover, with its
  frame's gap), each turned to any angle, and summed. A crossing's rail is a 72 mm head (UIC 60's) 6 mm proud,
  beside a 65 mm flangeway about 50 mm deep.
- The strike: the front of the patch meeting an edge. Its pressure is linear in the vertical speed the climb
  gives the wheel (forward speed times the steepest slope), its length the climb's; both are anchored to the
  approved rail strike, so a car tyre at 4 kN over a 6 mm step at 30 km/h strikes exactly as before (100 dB at a
  metre, 17 ms). The front cams climb a 6 mm step 3 mm in 44 mm at a slope of 0.0979; the back cams climb the
  other 3 mm a patch later, a second, gentler push that is not struck. Only climbs strike.
- Measured on the reference tyre: a 50 mm groove the width of a flangeway dips the wheel 1.7 mm; a cover under
  half the tread lifts it half as far as one square under it; the rail head strikes as a 6 mm step does, since
  the head is wider than the front cams' climb.
- Every vehicle at 30 km/h (`--wheel-strike envelope`): square on, every tyre within 1.5 dB of the old law; the
  heavy tyres are the ones that move, a bus's 1.5 dB softer and 20 ms where the old patch rule gave 26 to 28
  (its patch was 45 % of the radius; the stiff truck tyre's is shorter than that). At 30 degrees a tyre strikes
  3 dB softer and 1.7 times longer on a motorcycle, 6 dB and twice as long on the small car, 9 dB and nearly
  three times as long on the widest racing tyres: one side of the tread meets the rail before the other.
- Where: each wheel's climb is built on the pool the first time a tyre (size, pressure, load to 100 N) meets a
  rail at an angle (to 5 degrees), marked `PlacementThread.Heavy`; a strike due before it is ready takes the
  old law. The city's crossings are square, so in the game the change is the heavy vehicles'.
- Tested in `TyreEnvelopeTests`: the reference tyre's stiffness and patch, Rhyne's trend, steps enveloped to
  their height and starting later than a rigid wheel's, the flangeway bridged, the cover half met, the anchor,
  the rail square and oblique, and nothing struck going down.
- Renders: `~/openfps-listen/tyres-envelope` (`--driving set=rails vehicle= angle=`), the school bus square on
  and the small car at 30 degrees, from the kerb and the seat, before and enveloped; approved by Cody. Measured in
  them: the bus's strikes within 2 dB of now, the small car's two loudest at the kerb 5 dB down.

The city's road features (decision 2), being built. They are derived, as level crossings are: the generator gives
each road what it cannot know from the geometry (its age, a concrete surface), and a rule in OpenFPS.World,
seeded by the road's id, puts the features where a real street's would be. They reach the client in the roads
message's JSON; the rule is in OpenFPS.World, so the wire hash moves with it. Each is a `RoadRelief` met wheel by
wheel through the envelope, with its own slap, thump and ring weights (a cast-iron cover rings, a concrete joint
does not). Behind a lab lever until heard.

- Sewer covers, built (lab only, `LabLevers.SewerCovers`, `--driving set=covers`): one at every junction, at each
  end of a line, and no more than 120 m apart between (Ten States Standards, 400 ft for sewers of 15 inches or
  less, as Illinois 35 IAC 370, Wisconsin NR 110.13 and Iowa adopt it), on the street's centreline, where the
  sanitary sewer runs (Mt. Holly NC, Sunnyvale CA, Sioux Falls SD and Norfolk VA put it there; storm sewers run
  behind the kerb, Iowa DOT, and are left out). Set flush to 13 mm below the surface (Connecticut DOT's permit
  specification, minus half an inch); Toronto's TS 4.50 holds a new one to 3 mm under a 3 m straightedge. Where
  in that range is the road's own, seeded by its id; a cover sinks as the backfill round its frame settles, so an
  older road's covers will sit lower, once the generator gives roads an age. The iron is 0.8 m across: EN 124's
  600 mm opening in its frame, the frame's ring assumed. `SewerCovers` puts 79 on the city. A wheel strikes as
  it climbs out over the far rim, struck iron weighted as the rail is; the climb is made on the pool 3 s ahead.
  A car in its lane straddles a centreline cover, so mostly turning cars meet them. Measured in the renders at
  30 km/h, 13 mm: the small car's strike 6 to 9 dB over its pass-by from the kerb, a couple of dB over the road
  in the seat; the bus's 6 dB over from the kerb.
- Concrete slab joints: transverse joints at 4.6 m (15 ft, FHWA Technical Advisory T 5040.30, 1990; the 2019
  advisory says practice has converged on 15 ft panels), and faulting across them measured to the millimetre in
  the wheel path (LTPP Distress Identification Manual, FHWA-HRT-13-092, JCP 12). Only on a road the generator
  makes concrete: Mill Road, Kiln Street, Tanner Road and Terminal Approach (decision 5, 2026-12-01). Slab
  joints since 2026-12-01, in the game since Cody approved them that day (`SlabJoints`, `LabLevers.SlabJoints`,
  `LAB_JOINTS=0` leaves them out, `--driving set=joints`): each joint is a
  sealant reservoir 13 mm wide, its sealant 3 to 6 mm down (FHWA-HIF-18-019), and the far slab's fault, strip by strip
  across the road, has the Rockdale streets' mean 0.31 mm and spreads of 0.49 mm between joints and 0.74 mm across one
  (TxDOT 0-7060-1, Tables 3.2 to 3.4), each lane faulting in its own traffic's direction. 96 on the city. The tyre sinks
  0.17 mm into the slot, so it climbs out onto a far slab up to 0.8 mm lower: about 80 % of wheel crossings strike, at
  81 to 100 dB peak, contact 0.2 to 4.5 ms; concrete does not ring. At 50 km/h the double knock of front and rear
  wheels folded 4 dB over the seat's road noise at 100 to 1000 Hz, faint to Cody; with the thump brought in through the
  hub at the force it carries rather than what the tyre radiates (`WheelStrikes.HubLift`), 7.1 dB. From the kerb it is
  under the rolling noise.
- Patches: at least 0.1 m², their edges settling by age; low severity under 6 mm, moderate 6 to 12, high over
  12 (LTPP manual, ACP 7). Potholes: at least 150 mm across; low under 25 mm deep, moderate 25 to 50, high over 50
  (ACP 8). How many a road of a given age carries has no open figure yet: HDM-4 starts potholes once wide cracking
  covers 20 % of the surface, and a pavement manager's curve (Federal Way, WA) puts a street in poor condition
  at about three quarters of a 20-year life. Covers go first, then joints; patches and potholes wait for a rate.
- Speed humps: about 75 mm (3 to 4 inches) over 3.7 m (12 ft), a speed table 6.7 m (22 ft) with a flat top, a
  foot short of the kerb for drainage (FHWA Traffic Calming ePrimer, module 3), 80 to 150 m apart (260 to 500 ft,
  ITE's guidance as counties quote it). A hump's slope is a tenth of a step's: it is heard through the suspension
  (stage 3), not struck.

Still to do in stage 1 (the covers approved by ear and in the game since 2026-12-01): the other road features above, and open sources for gravel, dirt,
snow and ice.

## Stage 2 results (2026-12-03)

The body on its springs, in the server's physics for every driven car (`Suspension`, `SuspensionSpec`):
- Each wheel is a quarter car: the tyre a spring that only pushes (it leaves the ground at no load), the wheel's
  own mass, and over it the spring, the damper (rebound twice bump), and a bump stop that stiffens as the square
  of its squeeze and tops out the same way at full droop. The body heaves, pitches and rolls on the four, six or
  ten of them. It runs in substeps of a quarter radian of its fastest mode (the wheel's hop), semi-implicit.
- The figures are by kind and sourced (`SuspensionSpec`'s comments): cars 1.2 Hz front and 1.35 rear (0.5 to 1.5
  Hz, the rear 10 to 20 % above for a flat ride, OptimumG), sports cars 1.5 and 1.65, pickups and vans on leaves 1.45
  and 1.6, a heavy truck's steer axle 1.5 Hz on leaves and its drive axles 1.0 on air, a school bus on leaves 1.5, a
  transit bus on air 1.0, the stock car 1.8 and the F1 car 3.5 (OptimumG's sedan racer and high-downforce ranges).
  Damping 0.3 of critical (the passenger-car mean, Ślaski), 0.7 on the racers. Tyres 230 kN/m rolling for cars,
  790 kN/m for trucks and buses. The unsprung mass is 11 % of the corner's standing load.
- The anti-roll bars make up the declared roll gradient (5 degrees per g for a car, 4 sports, 1.5 and 0.5 the
  racers) from the springs, shared between the axles as the planar model shares its load transfer, so a steady
  corner moves exactly the load the planar model did; the leaf-sprung and air vehicles have no bars.
- The body's pitch and roll inertias: pitch 0.95 of the yaw inertia, roll 0.20 M t² (Heydinger's measured
  vehicles), each less the wheels' own share.
- Each wheel's ground is a ray at the wheel where the car now is. A wheel drops off an edge at once and climbs one
  only as steeply as its rolling circle meets it, so a crawl takes a kerb a little at a time.
- The tyres' loads come from the springs, one tick late, so a light wheel grips less and a wheel in the air not at
  all. Traffic is unchanged (stage 8).

Measured in the tests (`SuspensionTests`): the economy car bounces at 1.151 Hz against the 1.172 its springs and
tyres in series give, and its damping ratio comes out 0.289 against 0.3. In a steady half-g corner each axle of the
economy car, the muscle car, the school bus and the diesel truck moves the planar model's load to the newton, and
the cars roll 5.00 degrees per g. Off a half-metre ledge the economy car flies, lands at 5.2 times its weight with
the springs closed 131 mm (onto the stops) and settles. Every preset stands still on its standing loads.

In the stored drives: Main Street at 90 km/h has 3.5 cm steps, where the rear goes light for a tick or two;
Magnolia's hill is terraced, and its 9 cm step taken at 38 km/h puts three times the car's weight on the front
before the car flies 0.3 s. The pose followed the wheels' mean before and never showed either.

The wire carries each wheel's travel (2 mm steps) and its speed (0.05 m/s steps) for stage 3: `WheelState` is
eleven bytes padded to twelve.

## Stage 5 results so far (2026-11-30)

- The car door as a mechanism, lab only (`CarDoorMechanism`, `LabLevers.CarDoorMechanism`).
  `CarDoorParts` holds the door in data, each value marked sourced, measured from the game's door, assumed, or
  anchored to the approved `CarDoor` (which one recording fixed). From the parts come the leaf's effective mass (a
  third of the whole, hinged at one edge), the seal as a spring from its closing energy (2.78 J, SAE 2014-36-0207)
  and stroke, the half-latch and full-latch strikes from the leaf's momentum, the bounce on the latch, the skin's
  loss by band, and the cabin's swell from the air pushed past the seal and out through the vents. Still taken
  from the recording: each strike's spectrum, the half-latch's share, the loss slope and the latch's stiffness.
- The economy car against the approved door, eight seeds: the shut's impact within 1.6 dB; 50 to 120 ms after
  it, within 2 dB below 2 kHz but 3, 5 and 9 dB down in the three top octaves, since the latch seats at 25.7 ms
  against 30 and the 16 ms skin ring has fallen further; 120 to 400 ms 2 to 4 dB down; the cabin's swell peaks
  at 25 ms against 56, its boom T60 0.60 s against 0.604. Opening within about 1 dB, the same timings.
- `--car-door-world` plays both through the mixer and HRTF from the road beside the car and from its seat.
  Doing so found that the ear model places a new rendered buffer without its measured timbre on the first play,
  so the first hearing of any one-off is louder than later ones (about 5 dB for the shut here). That is older than
  this stage and is in docs/BACKLOG.md.

Still to do in stage 5 (the mechanism approved by ear and in the game since 2026-12-01): the other builds, the sliding van door, the roll-up rear door,
tailgates, bonnets and locks.

## Decisions for Cody

1. Should the client run the suspension law itself for the sound (same code, same road profile), or only play what
   the server sends? Recommended: the client runs it; the wire carries only what gameplay needs, and the sound is
   placed to the sample, as the rail strikes are. Cody, 2026-12-01: as recommended.
2. Should the city's roads get the features a real city's roads have (concrete slab joints, utility covers,
   patches, potholes by age, speed bumps by a rule of the street's use), made by the generator? Recommended: yes;
   they are what makes driving a street sound like that street. Cody, 2026-11-30: yes.
3. Should the approved car door be rebuilt as a mechanism that must reproduce it, or kept as it is with new
   mechanisms only for the other doors? Recommended: rebuilt, with the approved render as its test, so a heavier door
   or a worn latch can follow from the same parts. Cody, 2026-11-30: rebuilt, beside the tyre
   work.
4. Which vehicles get worn parts by default in the city? Recommended: none until the shop exists; then traffic's age
   decides. Cody, 2026-12-01: as recommended.
5. Which of the city's streets should be concrete slabs? Recommended: the old industrial square (Mill Road, Kiln
   Street, Tanner Road) and Terminal Approach, where heavy vehicles turn; the rest stay asphalt. Their rolling
   noise changes with them (broomed concrete's own table), so it is heard before it is kept. Cody, 2026-12-01: yes.
