# Backlog

Everything planned that is not in todo.md's order: open questions, findings, topics by subject, "Next",
"Later" and ideas. Moved out of todo.md on 2026-11-27 word for word; where an item here says "Next, in order" it
means todo.md. An item is taken into todo.md when its turn comes.

## Now, by subject

### The rain-rings picture test depends on the wall clock
`WetnessTests.Rain_rings_the_standing_water` failed 3 times in 11 class runs on 88be9e8c4 and passed 16 of 16 on
v0.11.1 with the same native library (graphics session, 2026-12-25). Nothing on the rings' path changed between them.
The rings are timed by Filament's user time (`wet.fs`, `getUserTimeMod`) and each place rings by chance each turn, so
a picture taken at a quiet moment reads 0.0 % changed against the 0.05 % limit. The fix is for picture tests to pin
that clock (a native-library change), not to lower the limit.

### Day rain under one display level
Found 2026-12-15 in rain round 4. By day against an overcast brick wall (395.7 cd/m2, EV100 14, T 25 ms, pupil
2.30 mm, drop 5052.1 cd/m2), the eye's contrast threshold (Crumey 2014, refitting Blackwell 1946) is
0.0027-0.0032; rain stands 2.7-9.1 times over it for 1 mm drops, 7.5-22.6 for 2 mm and 23.6-48.0 for 4 mm
(0.5 mm 0.9-3.2), yet the drawn change is only 0.22-0.66, 0.58-1.60 and 1.78-3.30 display levels (0.5 mm
0.08-0.23; EV100 12.72 gives 0.10-0.30, 0.28-0.84, 0.76-2.04 and 2.32-4.20), the eye-visible 1-2 mm drops
under one display level (0.1 to 2.0 levels). Showing the rain needs a display rule (for example the local tone
curve or dithering of the streak layer), not a stronger drop.

### `--voice-levels` reads NaN on two presets
Found 2026-12-03 while re-declaring levels for the exhaust laws: the Flowmaster pickup and the mail truck come back
NaN from `--voice-levels`, so their declared levels were checked another way (the pickup's 117 at full throttle on
the live voice). Shelved by Cody the same day. Find which stage of the live voice gives the NaN before trusting the
tool on a new preset.

### The diesel truck dips at 1,300 rpm
Found 2026-12-03 on the load sweep: the diesel truck's level falls at about 1,300 rpm and recovers above it.
Shelved by Cody the same day. Unknown whether it is the turbine, the muffler or the firing band crossing a pipe
null; measure the port and the tailpipe either side of it first.

### A first hearing is placed without its timbre
Found 2026-11-30 by `--car-door-world`: the ear model measures a rendered buffer the first time it plays
(`FmodAudioProvider.Ear.cs`, `RequestTimbre`), and until the measurement is back the voice is placed without it.
The car door's first shut was about 5 dB louder than the same shut 4 s later. Every one-off a player hears for
the first time is placed so: measure the buffer when it is registered, off the mixer thread, before it first plays.

### Left from the special-cases audit
Built 2026-10-11 and 12, unheard (docs/SPECIAL_CASES_AUDIT.md; the whole of P0 to P8 is in docs/DONE_2026-10.md).
- P5: storeys in `MapTracker.Floors` from the building; the glass door's sound key reading the prefab's glazing.
  (Cody) Is a bus shelter's canopy "a roof" to the scope? Which doors do Alex's haunts take as front entrances?
  Done 2026-12-03 (docs/SPECIAL_CASES_AUDIT.md, "Canopies and every entrance"): a canopy is a roof, and Alex
  waits at every entrance. The rule for the first: a top stood on is a roof when it shelters a standable floor
  under it (a canopy, a porch, a carport), not only when a room's air is under it; it changes what the scope and
  the people tracker say, not the acoustics (a canopy stays shelter, not an enclosure). For the second, `Haunts`
  takes every entrance `MapTracker.IsEntrance` finds, not doors named "front". The P5's storeys and glass key
  remain.
- P3a: S17 (ask by movement). P6: beacons (their wall test is tuned by ear) and birds asking the worker (by ear).
- P3d: (Cody) the rain's 40 dB and a bump's 85 dB starting levels.
- P4: (Cody) the path at the choosers (the worker would be asked about every contender); a budget for sirens,
  horns and talkers.
  Cody, 2026-12-03, yes to the proposal: no budget of their own; sirens, horns and talkers join the one audibility ranking
  (level at the ear, as engines are), with speech near or to the player and the player's own vehicle never
  dropped, and a dropped one held until it is loud enough again. The choosers keep counting no path until a heard
  case says otherwise, since counting walls means asking Steam Audio about every contender.
- P6, the rain: the pool not yet measured with `--pop-hunt`.
- P7: an aircraft on a circuit has no ground run, so one whose circuit came down to a runway would be at cruise.
- P8: S21, `VehicleShadow` on the shared `Diffraction`, deferred until geometry stage 6 gives vehicles bodies.
- Engine packages: the catalogue's readers onto an instance and the folders named by the host (stage 2);
  `GroundWater.OfMaterial`'s runoff class by name, a runoff cover column in the table (stage 3); the parking
  state (stage 10); a view of a vehicle for the laws (physics stage 6); `EditorKeys.Enabled` as an option the
  session holds and the editor's folders as one options value (stage 8).
- Sound library: the door models' levers are all that is left of the statics stage 5 left (19.13, 19.14), with
  the next door model change. The geometric acoustics' traces and A/Bs, the geometry's switches and
  `ExtendedSources.TreePlaces` are values now.
- Regions become places: which tiles a room is sent with, and the indoor flag, until the flood can decide them
  at load (docs/GEOMETRY.md 12.6, step 4).


### Matter
Cody, 2026-10-10: every material interacts with every other as in real life; wind moves things
physically and its sound comes only from what it moves; a built thing sounds by its material, size and
shape. The design and its order of work are in docs/MATTER.md. Steps 1 (the material table), 2 (struck
things) and 4 (water over the ground) are built, and fire by fuel (step 3) has its stage 1; next are
weather as a system and wind on things ("Next, in order", item 14), then gases and chemistry.

### Loudspeakers
The PA horn and the megaphone as amplifier, driver and horn: approved by ear 2026-10-10
(inbox/loudspeaker-2026-10-10). The sound is settled; open, without changing it: a column speaker and a
ceiling speaker as presets (a datasheet each; the Baffled mounting is built); the traced echoes are fed
the speaker's on-axis spectrum at its radiated level, not band by band; one-off world sounds
(WorldSound) cannot name a loudspeaker yet; the first play of a recording not yet loaded is started by
the provider after the budget has let it go, and its placement goes stale for the line (seen once on the
old PA in --loudspeaker game).


### Seen, not changed (from the probable bugs of 2026-10-07)
The rest were fixed and merged (246a4e1c, 7a9b6c85).
- A recorded loop's copy starts at its source's play position only to the nearest mixer block, so its
  delay off one wall came out 41 ms in one run and 57 ms in another.
- A pocket's ring on a hull starts one block (2.7 ms) after the pocket itself (`HullPlate.Ring` is
  queued after the block's drives were laid down).


### Decisions (Cody)
The open questions for Cody, in one place. A few that belong to one item stay with it, marked (Cody).
- Real weather (docs/REAL_WEATHER.md section 12): all seven answered 2026-11-17, with the units, a made-up map's
  static or changing weather and the generic climate ("Decided (Cody, 2026-11-17)").
- The scope and the push mower (audit P2): DONE 2026-11-18. Whatever declares a walking operator
  (`SmallMachineSpec.WalkedBehind`, the rule `OtherBodies` already uses for the footsteps) has a person with it:
  `SightKinds.Classify` reads `ModelBody.Walks`, so the scope and the people tracker say person; a machine with
  no operator is still not picked out.
- The editor and sound ids (audit P2): answered 2026-11-17, yes. `ModelKinds.TryModelOfSound` answers for every
  kind through the model kind table (each row its `LibraryKind`), so no model is out of the editor's reach by
  being missed off a list; trains and woods first, then horns, aircraft, gates, sirens and rain as each gets
  its editing page (docs/SPECIAL_CASES_AUDIT.md, P2 leftovers).
- A beacon behind a wall (audit P6, "P3b as built"): answered 2026-11-17, try it by ear. Each blip asks the
  simulator under `SourceProbeId(sourceId)` and decides on its answer when there is one, the tracer until then,
  behind `/beacons path new|old` (old the default until Cody approves). Cody compares at the barn (tuned there
  2026-10-10) and a few other walls; listening spots checked with `--walk-pair`.
- Reflections following a moving talker, and himself: he will check again.
- Loudness law: anything over about 126 dB peak at 1 m (gunshots, glass, a thin plate) plays at full
  scale out to the 40 m clamp, so 5 m and 20 m sound the same (`Loudness.Place`). Explosions wait on it.
  Answered 2026-11-17: distance always counts. Every source falls off by its real amount; what lies above full
  scale is brought down by the mix's own loudness compression (`LevelCompression`), not clamped, so a near shot
  stays louder than a far one by a compressed share of the real difference; a short limiter at the master
  catches the sharpest peaks. Gunshots and glass are approved sounds: near and far renders go to Cody before
  it merges.
- City temperature: not intended. Answered 2026-11-17: a generic climate (95 °F summers, 25 °F winters) for
  every made-up map, a map's temperature absolute, not an offset (docs/REAL_WEATHER.md).
- Car fans: real pickups and vans mostly have a belt-driven viscous-clutch fan (not modelled); the car
  fan's 205 Hz hum is 23 dB over its noise; a 3.4 kHz block mode is 12 dB louder from the front.
- Lightning cue at the flash: answered 2026-11-17, a sound at the flash, with its own setting (on by default).
  Cody: "have that sound mean something, be distinct from any other sound and actually imitate the visual
  flashing of the lightning because it isn't always just a single clean flash." The cue follows the strike the
  thunder already comes from (`LightningStrike`): one pulse per return stroke at the model's own stroke count
  and real interstroke gaps (tens of milliseconds), a dimmer flicker for a cloud flash's long, branching
  discharge; brightness from the flash's energy; level from distance, as light dims; from the flash's
  direction, a point for a ground strike and spread along the channel for a cloud flash, so the kind comes out
  of where the light is, never said. The thunder follows on its real delay. Its timbre is new, shared with no
  beacon, cue or UI sound; three or four candidates rendered for Cody to choose by ear.
- The scope hint ("Nobody in view..."): parked by Cody 2026-10-05.
- The commuter cars at a cruise are mostly tyre noise on one shared tyre, 11-20 dB over their engines
  ("too reverby, all the same", inbox/vehicles-2026-10-05).
- The Elm Park fountain's basin overflow: +4.6 dB on its side; not connected.
- A tap and its plug: answered 2026-11-17, two controls. E works the tap alone; the plug is its own action
  (Shift+E, the knock's key, on a basin rather than a door: what you face decides, and the knock at a door is
  unchanged). A tap can then run with the plug out, and a basin can be filled and left standing. Retires
  `PlugWhileRunning` (docs/RUNNING_WATER.md); spoken: "plug in", "plug out". DONE 2026-11-18: the plug is
  `SoundEmitterComponent.PlugIn`, appended to the component and carried like the tap's switch, so changing it
  neither restarts the voice nor empties the basin; `FlowBasin.PlugIn` is only where a placed basin starts
  (in for a sink and a washbasin, out for a shower). Shift+E at a faced basin in reach says "plug in" or
  "plug out"; a faced door still knocks.
- Steam Audio pathing: answered 2026-11-17, remove it. It never ran (`enablePathing: false`), its bake was the
  2026-09 stutter, and OpeningRoutes finds every route from the map's own openings. DONE 2026-11-18: the option,
  bake and probe state are gone from `SteamAudioSimulator` and its callers; no render or stream moved, since
  none used it.
- Server `/move` for map owners: answered 2026-11-17. A map's owner may `/move` themselves by coordinates on a
  map they own (`MapService.IsOwner`, as `OwnsHere` asks); moving anybody else stays `move-player`, staff only,
  and everywhere else `/move` stays staff only.
- `/savemap` on a generated map: answered 2026-11-17, refuse it. The command says which generator makes the map
  and to change that instead; hand-made and player maps save as now. Whether a map is generated comes from the
  map itself (a mark its generator writes), never a list of map names.
- Hardening limits in play: chat 6 then one every 2 s; commands 20 then 5/s; editor changes 20 then
  4/s; `/join` 3 then one every 10 s; chat 512 characters, commands 1,024; no cap on model versions.
  Answered 2026-11-17: keep them as they are.
- MemoryPack's string-length overflow (one packet crashed the server): Cody said report it privately
  (2026-11-17), but Cysharp had already fixed it in 1.22.0 (2026-11-11, PR #477: `GetSpanReference` compares
  as unsigned and `GetNextSpan` throws on a negative size), so no report. DONE 2026-11-18: MemoryPack is 1.22.0,
  `WireCheck` stays as our own guard, no MEMPACK043 warning, the wire hash and stored streams unchanged.
- Sound library: CI compares renders by tolerance; 430 KB per stream regeneration. Settled by use: both have run
  since 2026-10-11 (docs/SOUND_LIBRARY_BOUNDARY.md 13.3 and 13.4, the maths probe's tolerant fallback).
  (`ColliderShape` went to `OpenFPS.Geometry` with the namespace rename, 2026-10-17; decision 4, MemoryPack,
  was taken 2026-10-10.)
- Streaming: a menu control for `/detail`; tree counts and cost of distant woods (+0.5 core); the cab's
  own reverb adds up to 20 dB at the bottom, so it is unchanged.

### Housekeeping finds
Left by the 2026-10-07 housekeeping; none changes sound.
- `ReachingFrom`'s two branches return the same point; `OccupancyService.Moving` stops getting in
  above 2.0 m/s for a driven car and 1.0 m/s for a map's bus; on tiled maps, confirm how the broadcast
  forgets dynamic things a client knew (Program.cs).
- `SharedMovementEngine`'s `stepped = true` is never read; `WindModel` and `WindField` overlapped (done 2026-10-27, docs/PHYSICS_BOUNDARY.md 16.7);
  `TransientSound` lacks its APPEND ONLY marker; `PhysicsUtils.GroundMaterial` returns its input.
- `ElevatorDoor.faceAtFoot` and `PushBarDoor.railHit` are kept only for the random sequence: retire them
  with a render regeneration.
- Stale code comment: `OpenFPS.Audio/RainField.cs` 38 lists gutters, downpipes and run-off as missing (built 2026-10-06).
- `OpenFPS.Sound/MachineParts.cs` 83: the TODO on a part's `ExtentMetres` still names ClientAudioSystem's
  car-sized `MathF.Max(reference, 3f)`, which is gone (engines are placed by their outlet separation
  through `Loudness.Place`). Check whether anything reads a part's extent, then wire it or drop the TODO.

### Doors
- The lift's close is soft: no bump and no rebounds.
- The glass front door's bar push is about 5 dB over the steel door's.
- The knob door's push is about 9 dB over its pull; turn clicks about 30 dB under the release; soft
  knocks after a close; the hard close 17-20 dB over the normal one.
- Not made: the lift reversing, the closer's sweep, a knock on the outside lever, the shop door's
  roller catch.
- A door leaf swings through furniture and walls.
- Footsteps, car doors and the knock declare a level against their peak, as doors did before
  2026-10-04 (14-29 dB low). The knock (`DoorKnock`) may also be about 20 dB short at 1-2 kHz.
- The terminal's road-side steel door, automatic if it is the public way in (Cody). The towers' stairwells
  have their push-bar fire doors since 2026-10-11 (one from every storey's corridor).
- Locks, and a door beacon that says locked or unlocked (Cody, 2026-12-01, after GTA's map icons). Doors have
  no lock yet; LIVING_WORLD section 9 gives shops and houses locked doors. Once they do, the door beacon gets a
  locked form, heard as a change in the blip itself (a dull or closed timbre, in the beacons' knock, bell or low
  tone family), not a second sound. The beacon tells the lock and nothing else, on every door (Cody); what a
  place is and when it opens is on its sign.
- Signs (Cody, 2026-12-01). A place's name, opening hours and other facts are written on a sign: a thing on a wall,
  a post or a door, with its text as data and a size for its letters. Signs are a beacon kind of their own and a
  kind for comma and period. A sign is read only from where it could be read: within the distance its letter
  height allows, in enough light (a lit sign at night, an unlit one only by day or a torch), and from its front.
  Proposed keys: P on a sign in reach says its largest line (the name); a read key opens the whole text as a list,
  line by line at the player's pace, so speech and braille both follow it. Further than legible, the sign is
  named as "a sign" and its beacon still leads there. Legibility from letter height and light is to be taken from
  a sign-legibility source, not chosen.

### People waiting at a kerb (parked 2026-12-25)
Cody's F9 captures show people waiting to cross standing in a dead straight line at touching distance. A rule was
built (DeepSeek branch `kerb-queue`, last commit 0e188d24b, in the `open-fps-c` sandbox; its measurements are in that
clone's `evidence/`): Fruin's queueing level of service C, 0.9 m apart, in id-ranked clusters three wide, off the
road. Cody left it out of 0.11.2 (2026-12-25) because `PhysicsCrossMachineTests` rejects it: the clusters were
grouped by distance, so on other maths a hair's drift puts a person in another group, the group re-ranks, and a
still person stands 2 cm aside (line 5407, mover 245, second 14). Spreading by speed failed the same guard (a speed
slip turned into 2 cm across the path); spreading by distance to the kerb broke the 0.9 m spacing and the smooth-step
assert instead. The way that should hold: group by the crossing each person waits for (`WaitingFor`, exact state
already in the simulation) and rank by id, so a target depends on no float threshold; a join or leave then slips in
time, along the movers' own paths. Pictures only: nothing heard changes.

### Roles, bodies, admin gun, keys
- `/undo` covers `/put` only: not `/place` or `/spawn`, and not after a reconnect (`/edit undo` covers
  the editor).
- Spawned walkers get no crosswalks.
- Old single grants of "tp" were dropped. Moderators need a teleporter.
- Walkers have no names of their own ("body of a pedestrian"); only Alex is named.
- Trains cannot be frozen.
- Who holds which keys (Cody, later). Keyed doors work, and everyone can open them now.

### Network (Cody)
1.75 Mbit/s for three players after the 2026-10-05 trim. The rest, with measured savings, is in
docs/PLAN_2026-10-05.md section 6:
1. Rate by distance (5 Hz beyond 150 m): merged 2026-10-10, 48-54 % measured (docs/WORLD_STREAMING.md,
   "Far things less often").
2. A byte budget per packet filled by priority: caps the worst case.
3. Only the change, against what the client confirmed: about 30 %.
4. Traffic run on the client from routes, with corrections from the server: most of what remains.
5. Parts placed from their parent: about 7 %.
6. Voice: cull by distance, send nothing in silence, 32 kbit/s.
7. LZ4 compression: 10-15 %.

Sean's voice stopped being heard after he changed his audio device (2026-10-04). Needs his client log
and the server's voice line.

### Walls
- A source just behind a building corner made of two boxes gets no diffraction route (the 5 cm joint
  padding in `RouteIsClear`). Fix without reopening the shut-door crack leak.
- Floors: one 15 cm slab between storeys in the city's towers (37.9/54/80 dB against a lab slab's
  40/54/83) is merged (8406509a, unheard). Other generators (houses, the terminal, the garage) were not
  checked for doubled slabs.
- Footsteps through the structure (Next, in order, item 14). A neighbour's steps are mostly impact into
  the slab; the game has only the airborne part, about 10 dB short on a carpeted floor and the wrong
  shape (a click, not a thud). Plan: the slab's normalised impact level from its own airborne loss by Ver's relation,
  Ln(f) = 38 + 30 lg f - R(f) (homogeneous slab; checks against a bare 152 mm slab's Ln,w 79, IIC 27);
  a resilient covering's improvement 40 lg(f/f0) above f0 = (1/2 pi) sqrt(s/m) from its dynamic
  stiffness (a material property: carpet on underlay 20-35 dB, IIC 26 bare to 60-67 carpeted,
  McGunnigle 2002); a footfall's force against the tapping machine per footwear (heels near it above
  100 Hz, socks and bare feet more below 100 Hz: Kylliainen et al. 2015, Acta Acustica 101(5)); the
  result radiated from the ceiling under the foot into the room below as a second voice per step.
  Needs footwear in the game (the bank has Carpet/barefoot; nothing chooses it).
- No cavity resonances or air leaks in walls: sealed glazing is about 10 dB optimistic in the mids. A shut door's
  gaps are modelled (2026-10-17, `DoorGaps`); a wall's vents and cracks are not.
- A shut steel stair door leaks as much as a wooden flat door now (-17 dB mid, by the same 3 mm and 10 mm gaps):
  if the city's stair doors are smoke-sealed fire doors, `steel_door` should declare its seals.
- Steam Audio counts walls in a row as (2n+1)/3 of one; the tracer counts them exactly.
- A line run along a sheet pays a panel as thick as its run (2026-10-11): a thin plate's law carried to a
  block, which overstates a thick wall's high band, and no flanking path of its own through the sheet's
  junctions. (The real places' walls, 25 cm of solid wood, are framed now and keep their panel: docs/GEOMETRY.md
  12.6, "Timber walls are framed".)
- Timber walls are framed (2026-10-11, unheard). Next: measure the sound change, `--barrier-sweep map=X n=4000
  seed=1` and `outdoor n=2000` with `server=DIR` (the maps before, whose prefabs are all still there) and
  `dump=FILE`, both places; `--path-probe` at 31907 Bobcat Lane (ear in bedroom 2 -18.8,1.75,20.1; the street
  -5,0.7,20.1; bedroom 3 -18.8,1.2,23.7). Left: the room's face of a medium-detail house is its cladding's
  material (one entity has one material: an assembly's inner plies have no face of their own to reflections or the
  room survey); ceilings are still a two-leaf plaster box 6 cm thick (one board on joists under an attic in a real
  house); metal buildings are 25 cm of solid steel (a steel frame clad in sheet); brick ties are no bridge (Sharp's
  point connection is not in the model); every stud is a 2x4 at 16 in. (Albany's newer houses are 2x6: no era in
  the data); a knock on a wall (StruckThings) reads its box as one stuff; a lintel too short to be a sheet is crossed
  apart from its plasterboard (Constructions.IsSheet).
- Diffraction is evaluated at 200/1250/8000 Hz, not the band averages transmission uses.

### Placing sounds
Nothing that takes longer than a frame belongs on the two threads that place sounds (PlacementThread;
models are made in VoiceBuilds, reverb stages in TracedStages, traces off TracedReverbSet's lock, cabin
path trims and other rooms' fields on the thread pool, all 2026-10-12). Left, each to be moved the same way:
- A map's birds, worked out on the first pass after the map loads (part of the load burst, Next, in order,
  item 6): 1.3-2.6 s on the city, every source still
  (`--room-change`, "birds" in the stall line). It is the map load, not a room change, but it is heard.
- The ear model's recompute (`FmodAudioProvider.RecomputeEar`, every 0.1 s a voice): 5-7 ms a voice in a
  debug build, and voices started together recompute in the same tick (40-80 ms ticks in a debug lab, 4-6 ms
  in release). Fine in the game's release build; spread or move it if it grows.
- Smaller, and within a frame or two: each new voice's first path (`FirstAnswer`, the hand-rolled tracer,
  1-4 ms, 10-20 cold), and the first frame of a session compiling the audio code (170-190 ms in the train
  lab).
- Subnormal numbers: the threads that render ahead flush them since 2026-10-16 (`FlushToZero`), as FMOD's
  mixer thread already did. Left: AudioLab `--subnormals` on an Intel machine, for the plain column the AMD
  one cannot show, and on Windows, to see that FMOD's mixer thread flushes there too. Thunder and the glass
  fracture split a render across the thread pool (Parallel.For), and only the thread that started one is
  flushed; the others are as the pool left them.

### Acoustics
- The room answering at once (early tail): clap in a main-street lobby and in flat 01F. Is 20-100 ms
  too strong? Speech and steady sounds get no copies; a per-source early part would fix it (Cody).
- Pops on the Main Street pavement and in Selby House and Marlow Tower; is the city too busy with cars
  heard over the roofs (Cody)? The pavement's are gone (2026-10-11: the way over the car park and the tower
  gave up after four boxes; 41-56 a minute to 0). Left: Marlow Tower's floor 1 stairwell, 4 to 11 a minute
  (`--pop-hunt ear=-11.05,4.9,-100.84`, `/tp -10.8 -104.2 3.28`), a car on Dock Street from -57/-83/-100 to
  -35/-52/-80 dB for 4 m of road, x -19.5 to -15.5. The guard's half is done (2026-10-11, unheard): a way
  round one thing that runs on through another is paid as the diffraction times what its legs pass through
  (docs/GEOMETRY.md 12.6, "Round one thing, through another"), so beside the stretch it is -45/-70/-100, and
  11 excursions in two minutes are 8. The stretch itself is done too (2026-10-11, unheard): a solid gone
  into by its edge pays what the line runs through of it (docs/GEOMETRY.md 12.6, "A solid gone into by its
  edge"), and the stairwell has no pops (10 to 0 in two minutes). The dip left there is filled too
  (2026-10-11, unheard): a way round an edge buried in another box pays that box once (docs/GEOMETRY.md
  12.6, "When an edge is buried"), so those 4 m of road are -45/-67/-93, within Maekawa's grazing loss of
  the brick beside them; listen. Older finds
  of `--pop-hunt`: a car's straight line through one wall as it passes a gap (-80 to -62 dB for 200-400 ms),
  and up to 19 dB between over the wall and over the roof under the covered hall west of Main Street.
- 58 Alder Street's fenced back garden is indoors to the server's survey, with nothing over it (found by the
  city's floor test, 2026-10-11).
- A made-up driveway is a straight strip: a house with none clear from the road (Albany 25, Magnolia 4, most
  behind another house) has none. A drive that bends round would give them one.
- The ground in the way (2026-10-11, unheard; docs/GEOMETRY.md 12.6, "The ground in the way"): a line or leg
  through the earth passes nothing and goes over the ground's profile; Steam Audio's ground no longer passes
  its cover's figure; the one-shot path goes over the ground too. Steam Audio made no tile scene on the places
  until the same day (a solid of more than 64 corners): what Cody heard there was the hand-rolled tracer.
  Listen at the spots in 12.6. Left: the shadow boundary steps from nothing to 5 dB (CNOSSOS-EU's lit side to
  -λ/20, and its flatness test, RIVM 2019-0023 5.4, for boxes and ground alike, a change of the law); rounded
  brows (ITU-R P.526); round the end of a ridge; a house on the rise is gone over only; a source in a creek's
  tilted water box takes the box's highest corner.
- The late tail: boomy below 500 Hz, narrow above 2 kHz? A second noise per ear above 1 kHz would cost
  25 MB and twice the convolution (Cody).
- Below 120 Hz the tail of a room you are not in is identical in both ears.
- A voice's ground reflection flanges, so voices have none. The ground as it answers is built (below);
  next, a lab render with head and body movement on both ends.
- Blocked sources come from one edge at a time. If a siren behind buildings wanders again, blend the
  routes by energy.
- The traced echoes convolve at 1,024 samples and arrive about 20 ms late.
- Furnished flats: curtains and shelves (a sofa and a bed per flat since 2026-09-29).
- The traced decay of the tunnel and the garage against real figures.
- Beacons: door range 12 m to 6 m, and lifting beacons when a louder sound is near (proposed, Cody).
- The trace threads (TracedReverb, TracedEchoes, LateField) run at nice +10 since 2026-10-09. Unchecked:
  whether Steam Audio's second worker (numThreads 2) inherits it; `ps -L -o tid,ni,comm -p PID` while
  playing shows each thread's nice.

### Water
- A big river's bank in a calm is silent: an eddy's wave never breaks (`breaks = !eddy`).
- Shingle reaches the master limiter at 3 m: the plunging breakers (90.9 dB), not the stones.
- Boats too clicky; lake lows 15-25 dB under the recordings (which carry mic wind).
- Showers 11-22 dB darker than the recordings at 4-16 kHz; the dripping tap rings steel where real
  drips plink into water; the violent-rain gutter outlet 4-6 dB heavy at 250-500 Hz.
- Not built: toilet flush and cistern refill (its parts written down, docs/RUNNING_WATER.md section 14); the plug as its own control; NPCs using taps; pipe walls
  radiating; trap seals; snowmelt.
- Water over the ground: approved by ear 2026-10-10 (inbox/water-over-terrain-2026-10-10, "water over
  terrain sounds good"); keep how it sounds. Next (docs/RUNNING_WATER.md 13.9): the shallow-water model
  near players; poured water heard on the lines; soil groups by place (SSURGO) instead of B everywhere; culverts as falls; the world's
  50 m drainage margin agrees with the whole on only 57 % of Magnolia's big-line cells (250 m: 88 %), so a
  wider window or Barnes's tiled Priority-Flood next; base flow from a climate.
- Magnolia keeps 2,078 ponds (262,000 m³) of 10,566 hollows: check against the aerial photos that the
  big ones are real (stock ponds, flatwood hollows) and not grading under roads and drives.
- AudioLab `--waves levels heard=` ignores `parts=`.
- A thrown or dropped thing that reaches open water goes in with a splash, sinks or floats (docs/OPEN_WORLD.md 7.8,
  done 2026-12-07): the bullet's water-entry law from the thing's own mass, size and speed, `Immersion` for the fall,
  a floater at its draft, a sunk thing on the box's bottom out of reach. Left: the entry is straight on whatever the
  angle (no skip off a flat throw); a thing does not tumble or drift in the water, and a floater does not drift
  with a current or the waves; sinking and floating are heard only as the entry (a sunk thing, a bob and a
  wading person make no sound underwater); a thing thrown into a pond that is no box (the places' ground water)
  vanishes; with water you are in (OPEN_WORLD section 2), wading and swimming and a hand reaching in for what sank.

### Gunfire
Synthesis to spec; recordings are the yardstick only.
- The shotgun has no recording to fit to.
- Casings that land and bounce where they fall.
- Dry fire: five guns share one "hammer falls" contact (Cody: fine for now). The revolver's empty and
  partial reloads are listed twice in the render.
- A proper fire message in the protocol (fire is a text command).
- AudioLab: `GunSpecSpike` does not read its angle; every angle renders on axis.

### Bodies and wheels
Plan: [docs/NEXT_BODIES_WHEELS_ROADS.md](NEXT_BODIES_WHEELS_ROADS.md). Roads as data and per-wheel
physics are done.
- Stage 2: moving bodies in the acoustic scene (vehicles from their panels, people as soft bodies), so
  a bus or a crowd blocks sound like a wall of its size and material (geometry stage 6 with physics
  stage 4; Next, in order, item 9).
- Stage 4: rolling noise per wheel outside the car (inside it is per wheel since 2026-10-06), left and
  right as separate directions, the surface under each, joints struck by each axle.
- Soft ground (Cody, 2026-12-08): how far a wheel or a foot sinks into dirt, sand, mud and snow, from published
  terramechanics (Bekker's pressure-sinkage law and Wong's rolling resistance, sourced at the step), and what the
  sinking does to rolling resistance, grip and the sound of the contact. The picture's tyre tracks and footprints
  are drawn from it afterwards (docs/GRAPHICS.md 7.3; footprints with stage 7).
- Turning paths cut over the kerb on the 7 m estate roads (a junction connector needs a kerb-aware
  radius).
- No physical value hard-coded in a model or map; presets move to data (engines and vehicles are
  editable library kinds since 2026-10-07).
- Stage 5: traffic lights and accessible pedestrian signals.
- A body landing heard as flesh, parked by Cody 2026-12-05 after five rounds. Branch `body-falls-flesh` (a08fa1b7,
  unmerged) solves each part's landing in time: Hertz contact with Hunt and Crossley damping, the air squeezed out
  from under it, the floor's own modes (docs/PHYSICS_BOUNDARY.md 18.17 there). Cody heard round 3 as "just static";
  round 4 removed the steps that made it. Measured against eleven CC0 recordings of real falls
  (~/openfps-listen/body-falls/reference, README.txt and fallmeasure.py there): a real fall is one low thump with a
  continuous rustle of clothing and sliding for about 250 ms; ours is separate slap ticks over silence. Missing: the
  clothing's friction and the body sliding (with scrape and roll), a thump on a slab on the ground (only a wooden
  floor gives one now), and the head, a 2 ms click 10 dB over the hips. Renders: ~/openfps-listen/body-falls/4_thump.

### Pushed things (docs/CONTACT_IN_TIME.md sections 13 to 15)
Shelved by Cody, 2026-12-04: "the brightness can wait ... shelve the rest".
- The cart's brightness: its loudest octave is 2 kHz, the recordings' 4 to 8 kHz.
- The weld spring: the empty basket's floor rung through its welds (about 4.8e5 N/m between chassis and basket).
- A deck or nose plate driven by the chassis tube's modes as well as the frame's rigid motion.
- The wheelie bin's walls as a curved, ribbed shell, whose lowest modes stand far above a flat plate's; the bin hums
  at 63 Hz on smooth floors until then.
- A recording of each pushed thing (hand truck, bin, flat-bed, pram, luggage trolley, bed) to check its level.
- A wheel meeting a kerb's edge (section 15): the ray finds the top at once, so a castor steps up in one step instead
  of rolling onto the edge and stopping against a tall one.
- A figure for how a walking person damps what they push (section 15 uses critical damping, a choice).

### Leaves in a gust heard (Cody, 2026-12-09)
Heard from ~/openfps-listen/leaves-in-a-gust/ and approved for now. "A little sizzly like the high end is cut off", with
"that low bitrate quality". This matches what was measured before sending: against a leaf footstep take, the synth has
less above 8 kHz and less at 1 to 2 kHz (docs/PHYSICS_BOUNDARY.md 18.26). Two places to look: the strike's ring
(`FoliageSynth.LeafStrike`'s burst, its top at 7 kHz times `DryTone`, about 11 kHz) stops short of a dry leaf's
crackle, and every strike shares one spectrum shape, where a real bed's strikes differ leaf by leaf. Measure the takes'
band balance first, then change the dry strike only: the crown's living leaf is approved and stays as it is.
In the game (docs/PHYSICS_BOUNDARY.md 18.27) three things are left: the ground under each cell is taken at the
listener's feet, not read per cell; and only leaf litter has a voice. A passing bus's air now lifts the litter
(18.28).

### Scrapes, rolls and boxes heard (Cody, 2026-12-09)
Heard from ~/openfps-listen/rolls-rest/ and in the game; the drops approved for now, the carts approved.
- The cardboard box and the plastic box (the first aid kit) dropped on wood sound small, "a quick tick". A box should
  sound like a box: the panels drumming on the air inside, the flaps and the corners, not one short knock.
- Dragged on carpet (the contact solver, `--contact` files 13 to 15): "more poppy than cleanly dragging". The pile
  should give a continuous soft brush, not separate pops.
- A steel bar rolled on carpet (file 16): far too bumpy, "like the bar is square", with no ring. The bar's
  faces are flat, so it rolls over its corners; a round bar or pipe should be what rolls, and a bar should tip over.
- The broomed slab (files 24 to 27) sounds like concrete, which it is; its broomed texture is not heard as more than
  that.
- The open-loop scrape and roll (`--scrape-roll`) sound mostly like white noise. It is the old law, kept as the level
  check only; the game's slides and the contact folder are the solver in time, which Cody heard as better.
- From the slides in the game (18.25): smooth concrete and wood 20 to 40 dB under the old law; a crowbar tumbling end
  over end heard only as landings, no scrape at each touch; a rolling tin played as a slide.

### Left from the 2026-10-01 mutation triage
[docs/MUTATION_2026-10-01.md](MUTATION_2026-10-01.md)
- A car stopped for a crossing on a turn can have a front corner up to 0.36 m inside the walkers'
  strip. Work each stop out from the body's corners.
- A car the deadlock breaker lets go creeps at about 0.3 m/s for 6-9 s before it enters.
- When the smoothed lap runs ahead, a car in a junction can count as on the next lane.
- Test gaps: `/scan` output; door swing time and sound sets; composites walled solid, ghost
  collision, ungroup; parking door claims; your own car into a wall; pairs talking and reactions;
  crowd cooldown and radius; passenger view and velocity; the game clock at midnight.

### Tests
- Mutation testing is on hold (Cody 2026-10-02). When it resumes: Common in three sections, then
  Client.Core; server sections only for files changed since (`--since`). Client (`VoiceManager`,
  `VehicleShadow`, `BeaconAids`, `BirdLife`): 39.2 %, survivors not yet done. Harness
  `~/.cache/openfps-stryker`; results docs/MUTATION_2026-09-24.md and docs/MUTATION_2026-10-01.md.
- Untested in ClientAudioSystem: the starvation path, `PlayReferenceVoice`, `SubmitLanding`.
- `HotPathTests.RemovingNothingDoesNotInvalidateTheSnapshot` failed once in a big mixed run on 2026-10-16 and
  passes alone. Watch for it on GitHub's runners.

### Zones (Cody)
- Cody, 2026-12-03: safe zones, where guns do not fire and no crime can be done (docs/LIVING_WORLD.md section 15).
- Cody, 2026-12-04: a safe zone is one of the places of a kind a map owner marks (police station, hospital, fire
  station, shop, safe zone), each bringing its people and rules (docs/LIVING_WORLD.md section 15, 2026-12-04).
- Today, indoors, the zone said is the room whose flood holds you (since 2026-10-10: a room is a name and a
  point, its air flooded from its walls); outdoors a zone is a named box in the map, and the smallest box
  you stand in is the one said.
- Proposal: a building names its own zone from its rooms; a free-standing zone (park, plaza, car park)
  stays a box; a zone inside a zone is said as the inner one, the outer on the where-am-I key.

### Bump sounds
Built and merged 2026-10-10 (fb9868f9; docs/MATTER.md 7.5): a bump is a body (palm, boot toe, shoulder) striking what
you walked into by modal synthesis, with the near-field radiation below coincidence, the palm and knuckle
through their pad to the bone, and the level anchored to the footstep takes (-15.8 dB). Renders in
inbox/struck-things-2026-10-10. Still open: the plaster stud wall bump is 10-15 dB short at 125 Hz-1 kHz
against a recorded body slam into plaster; the car's rattle is busier than recorded ones; bumping a
person is still the old impact.
Heard by Cody 2026-10-10 (low priority, after geometry and the library reorganisation; Next, in order,
item 14): the aluminium bar sounds like a bright bell; running into the car sounds crunchy and staticky;
the fence and the glass door sound the same tonally, and the fence does not sound like a fence; the
aluminium sheet is far too sustained and tonal. Kept in the game meanwhile.

### Tunnel portals by day
Found 2026-12-24 with the tunnel lights (docs/GRAPHICS.md 7.1, Tunnel lights). The Main Street tunnel is lit to its
interior level all day, but 100 m is past the 80 ft (24 m) under which AASHTO asks for no daytime lighting, and the draft
European tunnel lighting standard would add a threshold zone at each portal by day: 0.5 SD (25 m at 50 km/h) at k times
the access luminance L20, then a linear fall to 0.4 of it over the next 25 m, k 0.03 for class 2, so 120 to 210 cd/m2 for
an L20 of 4 000 to 7 000. That is a second group of fittings that is on by DAY, the opposite of a photocell
(`Photocell` is dusk-on only), stepped with the sky's luminance in ratios no more than 3:1. It needs a
daylight-switched flag on `Lamp` and the portal groups in `tools/gen_city.py`. Until then the tunnel is a black hole at
noon seen from outside, as a tunnel with no boost is.

## Next

### Worked out ahead, run on one pool (plan 2026-12-12)

docs/BAKE_AND_SCHEDULE.md: bake what the map's fixed geometry decides (the tail, routes, late energy, barriers, lamp
shadows), run the rest on one pool of workers with a budget per system and a significance per thing, and spend the
headroom on more reflections. Stage 0 measures after the four efficiency runs of 2026-12-12 merge; five decisions
wait on Cody.

### Using fewer resources (survey 2026-12-09)

docs/RESOURCES.md: where the CPU and memory go, measured on the busy street and the server alone, and ten
savings in order. The silent ones first (the server's collector told to conserve memory, the allocations at start
and at rest, the client's gen2 hitches, the acoustic worker, the reverb's idle buses); then those Cody must hear (a
quarter-rate far engine detail, more borrowed voices, a level floor); a graphics frame cap for the graphics
session. Four decisions wait on Cody in its section 6.

### Sean's report of 2026-12-10, the rest (inbox/2026-12-10-resonance-since-11-20)

Three of its points were taken on 2026-12-10 (openings counted once, kerbs mirrored by the ground, a sound
naming its body); the following driver's patch was taken, taken out of 0.8.0, and taken again on 2026-12-12
(changes.md). The rest, each to check or build when its turn comes:
- Road joints and covers (his question 3): the library derives them from the roads. Check whether our rule puts a
  cover in every lane of a one-way road.
- Mixer units (his question 4): a bass limiter as an optional library unit; ear cups and their kinds; the
  noise-cancelling shelf, which Sean prefers; and the near-field blend that centres a sound at the head
  (AtTheHead) made a rule rather than a distance.
- His older asks (1.3): shop speakers, a body's sounds moving with it, one voice crossing over to two. Check each
  against library/v0.7.0 before building; some may be in.
- The room flood (2.4), beside items 2 and 3 taken: no floor, so air below the map's lowest point counts as open
  (item 1); a skylight makes its whole column outdoors (item 4); a doorway cell goes to the nearer seed (item 5,
  `RoomCells.Disjoint`); faces by name (item 6); boxes drawn short of their walls.
- Tests (2.5): the idling car's test misses its margin by 0.1 dB on Windows.
- Sounds the library lacks that his game made itself (item 11): later.

### A host's own sound at a place (Cody, 2026-12-21)

docs/SOUND_LIBRARY_BOUNDARY.md section 24: a buffer of samples handed in by name and played at a place with a level at
a metre, so Sean's made nature is heard on the library's engine. Asked by Sean on 2026-10-24 and 2026-12-20.

### Made nature, Sean's work (Cody, 2026-12-21: backlog, credited to Sean)

Built on Sean's own engine (inbox/resonance-traffic-2026-12-20), to take for the library when its turn comes, with
credit to Sean in changes.md, LIBRARY_CHANGES.md and the sounds' notes:
- Birds traced from real recordings (`NoteTrace`): each note read every 2 ms and made again as tones and banded breath,
  about 2 MB of tables for four birds. Sean heard them as "so so soooo much better" than modelled tones.
- Insects and frogs that call in their season, from degree-days on the climate table (ERA5); where each kind lives
  from GBIF's occurrence counts; calling months fitted to GBIF's recordings (made and recorded months agree 0.67 to
  0.80). Resonance's `tools/nature/`.
- Levels for made calls from their loudest 125 ms, not their full scale: real levels rose 7 to 14 dB. Check whether
  our BirdLife declares by full scale.
- Farm animals as map data: a map lists its herds, each with day and night ground and water as named zones; their day
  follows local sunrise and sunset, they reach their night ground by the people's route map, and they react to
  someone near.
Needs section 24 first for any of it made by Sean's code rather than ours.

### Boats (Cody, 2026-12-09)

A rowing boat, a canoe and a small motor boat. They float, so they wait for buoyancy on the water bodies and a
hull's drag; then they are vehicles like the cars, with oars or an outboard as their parts. Their look is the
graphics session's. The other things Cody named the same day (cans, bottles, cups, bags, clothing) are
docs/SNOW_AND_TRACTION.md section 5.

### Air moved by things, leaves, impacts (asked 2026-10-11; physics stages 4 and 5)
- A passing bus's air (`AirField`, docs/PHYSICS_BOUNDARY.md 18.1) is felt at the ears and lifts the leaf litter
  (18.28). Left: the foliage and loose things other than litter do not read it yet.
- Leaves on the ground: the litter layer is built (`LitterField`, 2026-12-07, behind the moving-air lever) and
  a step on it plays the recorded leaf footsteps. Left: the lift and set down heard as texture events at their
  rate, and leaves on a hard floor. Cody, 2026-12-07: the recordings sound like "leaves on dirt, not leaves on
  concrete"; a thin layer on a pavement wants the hard floor's step under the leaves' crunch. Leave it for now.
- Impacts: a vehicle that hits something stops and the impact is heard (`ImpactAcoustics`), but no momentum
  passes on (`DrivingSystem.cs:388`, "TODO: the impulse and the damage"). Wanted: bodies with mass and
  velocity, momentum exchanged on contact with restitution, a struck person or object thrown and landing
  (`BodyFall` for the sound), damage from the closing speed.
- Physics as one project: surveyed and decided 2026-10-11 (docs/PHYSICS_BOUNDARY.md; Next, in order, item
  9). The bodies and contacts are physics stage 4 (Jolt through JoltPhysicsSharp), the moving air and
  loose layers (leaf litter) stage 5.

### Doors as live models (filed 2026-10-05, not started)
The door models are physical but rendered once per key, slower than real time, and replayed from the
handle; the leaf does not swing in the world. Cody wants the squeak in the hinge and the leaf's sound
from the swinging leaf. Needs: the leaf swinging on the server from how it was pushed; the model faster
than real time (find what is slow first: probably the leaf's modes and the contacts); taps at each
hinge, the latch edge and the leaf. Knob door first, the approved renders as the yardstick. Large.

### Real places from open data
tools/gen_osm.py; docs/MAPS_FROM_REAL_PLACES.md. Magnolia and Albany are built, stream by tile and are
copied into the one world. The world's own tiles are made by the server on demand from 3DEP (ground),
ESA WorldCover (land cover), OpenStreetMap (roads and woods) and Overture (buildings and driveways);
docs/WORLD_STREAMING.md, stage 2 as built.
- Addresses (Overture's addresses theme) and lots on the world's tiles, then the world's roads as RoadData
  for traffic (Next, in order, item 14). Overture release 2026-09-23.1 will be withdrawn around the end of
  November 2026: moving to a newer one is a new generator version.
- Real weather for real places: designed (docs/REAL_WEATHER.md, 2026-10-10): Open-Meteo for the conditions,
  METAR to correct them near the ground; the clock decided 2026-10-11 (real local time); six decisions open
  (Decisions, above). With weather as a system (Next, in order, item 14).
- The sun and the moon for the player (Cody, 2026-10-11; docs/SKY.md): the calculations and the sentence
  are built (`OpenFPS.Astronomy`). The readout key and `/sky` come with the weather's clock, in
  docs/REAL_WEATHER.md stage 1: they need the world's real local time and each place's zone.
- Traffic volumes from published counts (average daily traffic by road), with time-of-day curves.

### Map editor
Phases 1 to 3 are built (docs/WORLD_EDITOR.md). Left from phase 3 (section 18, "What the existing road
and rail data cannot carry"): joining an editor road to the others with junctions and putting traffic on
it; a railway with two ends; crossings' bells live, and the bed cut where a road crosses; underground
stations with platforms and stairs, and a tunnel as a named place; more than one kind of character life.
Also missing: copy, rename, delete and publish maps; checks ("this room has no door"); groups as one
composite (only if building houses needs it); a preview of a wall being struck. A slip in the build
phrases: in `/edit build column 0.3 by 3 ahead 2` the 2 is read as a size and the phrase refused
(`WorldEditor.TryShapePhrase` adds "ahead" and counts the number with the sizes); "distance 2" works.

### Graphics (docs/GRAPHICS.md)
- A vehicle's paint chosen in an editor (Cody, 2026-12-08): until then a car's colour is picked in the client from
  published popularity shares by its id (stage 4, step 6), and an editor choice would need the colour on the wire.
- Interior walls that end flush with an outer wall's face are coplanar with it, so the picture flickers between the
  two there with the draw order (found in stage 4). Rule for `tools/gen_city.py`: an interior wall stops at the
  outer wall's inner face. Check that no sound path depends on the overlap before changing it.
- Ice's absorption per metre at red, green and blue (Warren and Brandt 2008 has it, if a free copy of the table is
  found), and whether ice in the wind should glint; today it is drawn clear with none.
- Water that rises and falls with its trains (a displaced mesh), for the sea and the larger ponds; today the trains
  bend the light only.
- Wheels and tyres drawn as what they are (Cody, 2026-12-10): styled rims, a Cragar S/S-type five-spoke mag for
  example, and tyres with their sidewall and tread, from published sizes. Then parts as things in the world: a rack
  of tyres in a parts store you can carry, an item in your inventory until it is fitted to a car. That is the
  things and shops work (docs/LIVING_WORLD.md) as much as graphics, so it waits for the city's redesign.
- Traffic's turn signals: the bits and the lamps are there (2026-12-10); the route planner would set them before a
  turn or a lane change.
- The dipped beam's 15° rise on the near side, which a round cone cannot draw.
- The texture tier (2K or 1K) as a setting with stage 9's quality settings; today `OPENFPS_TEXTURE_TIER`.
- The texture host: upload `tools/textures/pack.py`'s 2k and 1k folders to the VPS when its domain is up, and make
  that URL `SurfaceTextures.Host`'s default.
- People who differ as people do (Cody, 2026-12-13), after stage 7's walking and level of detail. No pictures put on
  a body and no one real person: each NPC is drawn from measured spreads, so faces vary the way a crowd does. Face
  shape from MakeHuman's ancestry and face modifiers, set by published facial measurements per population (means and
  spreads, Farkas and the like, open copies only), sampled whole so the wide overlap between groups stays and no face
  is a group's average. Skin tone from measured skin reflectance; hair from published types (straight to coiled) and
  colour from its melanin, greying with age; eyebrows, eyes and facial hair the same way. The city's mix of people from
  census figures for the kind of place it is. MakeHuman's own assets where they are CC0; any community asset checked
  for its licence first. Prompts, if a picture model is ever used to check the result, never name a person, and no
  face is Cody's.

### Weather, the rest
- Snow and ice underfoot: measure before synthesising (synthetic footsteps failed three times);
  recordings may be the answer.
- Wind tilting the rain onto walls and windows (a vertical pane takes no drops today); ear-wind shelter
  that depends on the wind's direction (a wall upwind).
- Grip on snow and ice from the weather (0.2 and 0.1 exist in `RoadSurfaces`, from map materials only).
- Snow lying on the ground (Cody, 2026-12-08: an environment task, not graphics): how deep it builds while snow
  falls and how fast it melts, from what the server already sends of the weather. One depth then feeds the three
  lines above it: fresh snow absorbs sound strongly, so a snowy street is quieter; footsteps crunch; grip falls.
  The picture draws it last (docs/GRAPHICS.md 7.3).
- A more physical weather model: fronts, clouds, fog, a random walk instead of four fixed states.
- Cloud cover as weather (Cody, 2026-12-07, with graphics stage 3): the weather has no clouds of its own; the
  road water and the air's layers read a cloud share off the humidity (`RoadWaterLaw.CloudFrom`). Cover, base
  height and kind as the weather's own state, made more robust, so the sky drawn (docs/GRAPHICS.md 7.1), the
  sun's light, the road water's drying and the air's layers all read the same clouds.
- Ear wind assumptions to check: the per-angle figures, a helmet's 12 dB, the open-window cabin airflow.
- Wet roads, not modelled: wipers, ruts, porous asphalt, puddles away from kerbs, spray in the air
  (docs/WET_ROADS.md section 6). In a car the wet tyres are about 12 dB up, against a recalled 2-5.
- Rain: in a car at moderate rain the 10 ms kurtosis is 4.5, just over the recordings; sleet and hail
  stay sharp ticks (no recording to compare).

### The ground reflection, done properly (discussed 2026-10-06)
Built 2026-10-16, unheard (docs/CLIENT_NOTES.md, "The ground by its impedance"): Delany-Bazley
impedance from Nord2000's flow resistivities, the spherical wave's reflection, Clifford and Lataitis'
coherence; it only takes from the approved copy. Asphalt is dense asphalt, Nord2000's H, since 2026-10-16
(Cody): water in a road's gutter keeps its top. Left:
- what the law would add (the far top over any ground, water and concrete at a hundred metres, 1 to 4 dB),
  held back as approved (Cody's call);
- roughness and the scattered share (the 20 dB floor stands in); the ground mixed over the Fresnel zone
  instead of one bounce point; μ² from the weather (measured 2026-10-16: the surface layer's would move a lawn's
  middle band 3.5 dB down on a calm night and 4.5 up in a 10 m/s wind at 100 m; held, Cody's call); the tyre
  share and textures seen by the law;
- speech could take the ground as band gains with no copy at all, which cannot flange.
Moving bodies go into the acoustic scene with Bodies and wheels stage 2.

### Fire, the rest
Fire at any size is built and approved (docs/FIRE.md). Fire that burns what is there, stage 1, is built
(docs/FIRE.md section 12, 2026-10-10; approved by ear 2026-10-10, inbox/fire-fuel-2026-10-10): a fire over a
shape, fuel as a property of things, catching by heat and brands, lightning, rain and water. Stage 2, in order:
- aggregation by audibility, so a forest burning is tens of emitters (FIRE.md 12.8);
- surface fire over the ground: fronts of marker points at Rothermel's rate where land cover and zones say
  there is fuel (12.5);
- structures: a house as a zone with its fuel load, rooms, windows and roof as parts; fences and floors;
- the fire's own wind round a big fire, heard (12.6);
- the roar's places following the flame height as a fire grows; slope on terrain;
- litter and grass fitted to the prescribed burns among the recordings;
- water as a substance (hoses, buckets, water over the ground) through FireSpread.AddWater; a grease fire.
  Water over the ground is built (`GroundWaterSystem.WaterReaching`), but FireSystem does not ask it yet.
Also open:
- the crown fire against a real crown-fire recording (none found);
- the car against more than two recordings;
- smoke explosions in a closed building.

### The gas hob, the rest (2026-10-10)
Built, measured against fifteen recordings; round 2 approved by ear 2026-10-10 (docs/GAS_HOB.md
sections 10 and 11). Open:
- a gas hob in the houses (the flats have theirs, 2026-12-07, docs/COOKING.md);
- the pan's effect on the burner's sound (it shields the cap and the sparks), an oven and a grill; a North American range's
  own mains, pressure and injectors (its switching and no flame safety are in: `hob4`, `hob4_reignite`);
- if the tick is still too present: the hob top's image is idealised (fully coherent), and its 2 kHz octave
  is 6.6 dB over the recordings' median (docs/GAS_HOB.md section 4).

### Water you are in or on (asked 2026-10-06)
After the triangle geometry and real terrain (geometry stage 3), which give water a surface and depth:
- Under water: sound about 4.3 times faster, so direction is mostly lost; little from the air above;
  muffled, partly bone-conducted hearing; rain on the surface overhead, snapping shrimp; your own breath
  bubbles. Needs swimming and diving.
- Boats as floating vehicles that pitch and roll, the hull heard from inside, wavelets slapping it.
- Sea surf and shingle are on no map yet.

### Explosions
Charge as TNT equivalent; peak overpressure and positive-phase duration from Kingery-Bulmash scaled
distance; the Friedlander waveform near, a low boom far; ground reflection; the city's echoes; glass
that breaks above an overpressure. Needs the loudness law fixed for very loud sounds first.

### Cars in full detail (Cody, 2026-10-08)
Cody: "I want cars to be very detailed and we need to model the parts that matter." From the AK Engine
Synth video (inbox, transcribed): ours is the more physical model; these are what to take and what to add.
- Pre-computed cycles for distant cars (agreed): our own engine model renders each engine type's cycles over
  a grid of rpm and load, denser at low rpm where the sound changes fastest, several cycles per point so the
  variation survives. Made at first launch and kept on disk per build, like the door renders, and shipped in
  the Windows zip. Near and driven cars stay live; distant and borrowed cars play the stored cycles.
  Done per engine (2026-10-09, EngineSynth.Detail.cs, CycleCache): a far engine running steadily replays its
  own last six cycles, and runs live at half rate otherwise; a cruising far car replays about 60 % of the
  time. Left: the grid per type, so a far car accelerating, braking or hunting at idle replays too (the
  live half-rate engine covers those now), with the crank's speed from the grid's mean torque.
- Cycle-to-cycle combustion variation: peak pressure, timing and burn rate vary from cycle to cycle and
  cylinder to cylinder, more at idle, light load and with big cam overlap; occasional misfires. The lopey,
  choppy idle of a cammed V8 comes from this.
- Suspension: springs, dampers, bump stops and bushes per wheel from the per-wheel physics; strut knock,
  top-mount clunk, bottoming out, creaks, and body panels and loose trim rattling, each driven by the real
  impulse at that wheel (as the AK video does for collisions and bumps, but modelled, not sampled).
- Trailers (Cody, 2026-11-30: "trailers on tractors bang when the tractor trailer goes over bumps, or how loose
  trailers jump around"): a trailer as its own body on a hitch joint (a fifth wheel or a ball), with the coupling's
  slack. The bang is the slack taken up against its stops, its impulse from the two bodies' relative motion over a
  bump; an empty or loose trailer bounces on its own springs and lands. The city has no tractor-trailer or towed
  trailer yet; the riding mower's is a prefab. Needs suspension (physics stage 6) and joints (gap 11); the same
  mechanism as a freight train's slack run-in (gap 18).
  Planned in docs/TRAILER.md (2026-12-21): the 1985-1995 dry van's figures, follower law, wire, sound, picture, stages and decisions.
- Drivetrain: gear whine at the mesh frequency (teeth times shaft speed), helical against straight-cut,
  differential whine, clutch engagement, driveline clunk on load reversal, a dog-box's clunk, the synchro.
- Tyres: tread-block noise from the pattern, the tyre cavity's air resonance (about 200-250 Hz), stones
  picked up and thrown, the surface under each wheel (the rail grooves' clack is approved by ear 2026-10-08).
- F1 above about 12,300 rpm: model the pulses steepening at high pressure (a small 1D gas-flow solver in the
  primaries), the fault the convolution approach cannot fix either.

### Vehicles: what is still simple
- Bodies: a driven car is about ten boxes; traffic cars are one box; no vehicle is in the acoustic
  scene, so nothing reflects off a car.
- Suspension: a driven car pitches and rolls on four wheel rays, but has no springs; traffic has one
  ground sample under the middle.
- Brakes: ideal sharing by load, no brake torque, no wheel inertia, no ABS.
- The server shifts instantly; the clutch exists only in the sound.
- No belt or alternator whine of its own.
- Fuel: a tank per vehicle, use from power, sputter and stall when dry, gas stations with pumps, the
  nozzle click and the fill.
- Road classes: the city has no highway. Arterials at 40-45 mph and highways at 65 mph, with lane
  changes, on and off ramps.

### Vehicles
- Crossing gates are sounds only: no arm in the world, nothing stops a player's car.
- The semi's engine is about 19 dB(A) under CNOSSOS category 3 at cruise and has no body under 500 Hz (Sean:
  "a hard drive in a box"). Its full-load level passes its card; light load fails by 16 to 18 dB, a 20 dB load
  span where a diesel's is a few. The diesel load span is the lead (LOUDNESS_AT_THE_EAR section 5, "The semi").
- From the driver's seat a horn's first 0.15-0.3 s is about 16 dB louder than the rest (street-life
  honks too): find what lets a loud close source through late.
- The city's runway is 588 m: only the light single can land and take off on it.
- In a car seat, cranking carries sub-20 Hz pressure 13-16 dB over everything audible. Decide with the
  cabin model.
- Cabin: 250 Hz-1 kHz and idle are still more alike in the two ears than a real cabin; the tread tone
  is one tone in phase on every tyre.
- The airliner's squeal note (430 Hz): a squeal or a groan? (Cody)
- From the 2026-09-30 set-aside (they sound good):
  - `Steepening` is capped at 1.5 (ExhaustNetwork.cs 122): the sports bike's 1.6 and the V-twin's 2.0
    do nothing.
  - `WallLossMultiplier` and the pickups' pipe size and steepening have no anchor.
  - A narrow tailpipe radiates less bass (`Waveguide.cs`); not checked.
  - `single` and `vtwin_stock` never measured on `--voice-levels`.
  - The 2.8 turbo diesel is jet-heavy.
  - Motorbike exhausts too long ("farting into a bottle"); about 0.5 m.
  - The diesel pickup that sounds backwards (turbo lag, fuelling, gear changes).
  - A V10 and a V12 from sourced firing orders and headers.
  - One table for every preset: declared level, live level, bay leakage, extent.
  - Buses about 5 dB under real life; a big cam's idle lope; the sports bike's pull-away surge.

### Shapes other than boxes
Geometry stages 1 to 4 are built and merged: the triangle world, wedges, stairs and arches (stage 2),
terrain (stage 3), and stage 4 (eb529bfe, 2026-10-10, unheard; docs/GEOMETRY.md section 12): the shape
library (round, outlined, roofed, swept), real footprints and roofs on Magnolia and Albany, round trunks,
kerbs, glTF and OBJ import with mesh assets on the wire, shapes in the quick build. Rooms derived from
seeds by flood were switched on 2026-10-10 and approved by ear, and regions became places in five steps by
2026-10-11 (12.6). Left of stage 4 (GEOMETRY.md 12.6):
- Sound points on models (MATTER.md 8): where a model's sound parts are, read by machine parts and emitters.
  Begun: struck sounds read the shape a part has (a pitched roof struck as its deck, a flight as one step).
- Facets as polygons for the engine echoes; per-surface materials in the image sources.
- Doors' remaining misses on Albany (16; GEOMETRY.md 12.6 item 4), not rechecked since the floods' openings
  (step 3), which ended the openings found in flooded rooms' faces (item 5).
Then stage 6's second half, vehicles and bodies in the acoustic scene, with physics stage 4 (Next, in order,
item 9); its first half, each vehicle's body as one closed mesh, was built 2026-10-12. Stage 5, diggable
ground with strata, is held until wanted; forests, ocean maps and boats.

### Experience and badges
Rules, categories and tiers in docs/PLAN_2026-10-05.md section 3: scored by difficulty and variety,
judged by the server, five tiers per category. Marksmanship, driving, exploration and community can
start now. `/profile` then shows level and badges.

### The wider world
In order, each needing the one before: money (a ledger), banks, shops and selling, mail, NPC lives
(home, job, a day's schedule). Then: what a body is for (selling it, once there is money).

### The sword and melee
An "Iron Sword" item exists; nothing swings it. Model it like the doors: the blade's modes, the draw
along the scabbard, the swing's air, strikes per material. Melee itself (swing, reach, block, hit).

### Flying a helicopter
Helicopters can be given and spawned but only stand. Flying needs its own controls (collective,
cyclic, pedals on keys). Giving jets later; the only jet is the airliner.

### People, phones and characters
- Still to generate: the characters (gang crew, delivery driver, police and the rest) and the
  vocalisations, from `~/npc-lines-2026-09-28`; conversations then get their laughs.
- The footstep bank's labels need a check by ear (`inbox/footstep-file-review-2026-09-28`, 193 clips)
  (Cody). Then jog and run by speed, scuffs on turns, a shoe per person.
- A phone model: ringtones through a small speaker, vibration on a table and in a pocket, the far side
  heard from the earpiece up close, coverage from cell towers later.
- Two people walking together, sharing a line from `pairs.py`.
- Characters: an east-end crew that warns a stranger in stages and shoots at the last; a delivery
  driver who knocks and calls out.
- Alex: no shops on the city for him yet; cars do not yield to him.
- Machines to model: elevators, garage doors, leaf blowers, fridges, smartphones, a piano that plays
  MIDI. What to record: `~/Desktop/openfps-sounds-to-source.md`.

### Building services (Cody: after the core sounds)
Corridor ventilation, fridges, extractor fans, pipes, lift machinery and electrical hum as physical
sources placed by the generator; an inner lobby door in the towers. Asked 2026-10-05: gas stove
burners (built 2026-10-10 as the gas hob, not yet on a map), cookware (sizzle, boiling, a lid rattling),
HVAC with ducts and vents, and electricity with a power grid (substations and lines as data; an outage
silences fridges, fans and lights). Taps, sinks and showers are built.

### A map's own sounds
A map or server carries a sound pack: named cues (login, chat, menus, beacons), each a short
recording or a synthesiser recipe, cached by the client, normalised on import, and switchable off by
the player. Anything missing uses the built-in sound.

### The new city
Plan: [docs/NEXT_CITY_10KM.md](NEXT_CITY_10KM.md): a 10 x 10 km city, shapes other than boxes,
and building a map in the game. Streaming stage 2, real terrain and the shape library it waited on are
built.

### Load and stuck-voice checks
Some may already be fixed; confirm before fixing again.
- The city's load burst, measured 2026-10-17: Next, in order, item 6 (docs/AUDIO_WARM_START.md).
- The speedway's 40-car load has never been measured.
- Two field-wide silences of about 150 ms.
- A voice placed at a position 1.9 s old.
- The PA announcement that never decodes.
- Vehicles stopping close in front of the player.
- The VPS map load time with batched definitions (1.7 s on the loopback). If long, cache maps by
  `MapManifest.Checksum`.

### Server
- A command to change a password (your own, and an admin resetting someone's).
- Bans by address (account bans are built: `/ban`, `/unban`, `/bans`, 2026-10-09).
- `/restart` and `/reloadmap` for admins.
- The default admin is `admin` / `admin123` unless `OPENFPS_ADMIN_PASSWORD` is set: make the first run
  ask.
- A failed port bind still logs "started" (`NetworkService.Start` ignores the result). Fail loudly.
- `/savemap` rewrites a map as plain JSON and loses its comments.
- Name locks and rate-limit counts are in memory and reset on restart.
- The MUD listens on all interfaces in plain text. Decide whether a public server should listen for it
  at all, or only on localhost (Cody).
- Saving world state across restarts (vaporized and spawned things come back or vanish).

### Client
- The client sends interact only within 3 m; the server allows 5 m.

### Sound synthesis to come
- Refraction: built 2026-10-16, unheard (docs/CLIENT_NOTES.md, "Sound bent by the wind and the air's
  layers"). Left: the thunder on the same profile and depth (it moves up to 25 dB, Cody's call); fences and
  buildings shadowing less under sound bent down; the shore (land or water by one point); a map's own latitude.
  The stir comes from the surface layer since 2026-10-16 (CLIENT_NOTES.md, "The air's stir from the surface
  layer"): still air swings nothing. Left: a calm clear night still swings the treble 2.4 to 2.9 dB past 150 m
  by the Rytov law (a question for Cody); the afternoon's convective eddies (they scale with the boundary
  layer's depth, which the weather does not have); the ground's coherence on the same stir (it moves a lawn's
  middle band up to 4.5 dB at 100 m, so it stays at 5e-6 until Cody says).
- The wind's direction: built 2026-10-16, unheard (docs/CLIENT_NOTES.md, "Where the wind comes from"). Left:
  a prevailing direction per world or real place (one for the server now, 250), and real weather's direction
  where a place has it (docs/REAL_WEATHER.md); the southern hemisphere's turns are the other way; rain does not
  read the wind in sound yet; the day's turn of the wind's strength (stronger by day) is not modelled.

## Later

### Acoustics
- Synthetic footsteps (parked 2026-09-28 after three failures by ear). If tried again: fit only the
  dry first 30-60 ms, give the heel the body's weight, and give each loose surface its own mechanism.
- Aggregation for traffic and crowds: many distant sources heard as one extended source (woods done; the rule
  is "Next, in order" item 9, steps 6 and 7).
- Fused early reflections (inside 50 ms) by convolution or delay taps.
- One acoustic path per machine: a wall between you and one end of a bus is not modelled; machines
  with several radiators are still one point.
- A check that the HRTF voice count holds through a crowd reaction.
- Masking (partial loudness), designed in docs/EAR_MODEL.md.

### Engines and vehicles
- Idle hunting on the NASCAR, muscle car and V10.
- F1 above 12,300 rpm, and its airbox as a Helmholtz volume.
- Exhaust pipe delays that follow gas temperature.
- Tyres on gravel.
- Fit the body `Coupling` and `ShellLevel` to recordings.
- Collision damage (`DrivingSystem` has no impulse or damage).
- Walking about inside a moving bus.
- Getting into traffic cars.

### World and gameplay
- The siren switches off at every short stop; real crews keep it on through a junction.
- Elevators: the lift doors are modelled, but there is no car, shaft or machine, and none on the city.
  Signal sounds in `inbox/elevator sounds`.
- Crowds; gunfire as occasional world events.
- A crowd murmur from the recorded chatter (8 or more talkers), for the grandstand and busy places.
- Crowd reaction lines to generate: cheers, gasps, laughter, groans.
- Speedway crowd: three stand blocks never react; the first reaction of each kind is silent; the clap
  balance; crowd reflections.
- Held items that rattle, a sound for jumping off, footstep loudness that follows speed.

### Platform and server
- A stress test with 50 or more bots.
- Check the SQLite package for security updates again before each release (3.50.3 since 2026-10-11, for
  CVE-2025-6965).

## Ideas

- Curved kerbs along a whole road (a swept profile per run, not per 20 m piece).
- A real mourning dove; wing flaps when a flock is startled.
- Walking speed: 4.5 m/s is a jog.
- Mac client; a web version.
- Engine braking, rev-matched downshifts, gear whine.
