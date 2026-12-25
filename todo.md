# To do

The order of work, and only that. Cut down on 2026-11-27 from 1,543 lines: what was done or decided went word for
word to [docs/DONE_2026-11.md](docs/DONE_2026-11.md) (earlier, [docs/DONE_2026-10.md](docs/DONE_2026-10.md)), what
waits on Cody's ear to [docs/LISTEN_QUEUE.md](docs/LISTEN_QUEUE.md), and everything planned but not in the order
to [docs/BACKLOG.md](docs/BACKLOG.md). Finished work is recorded in [changes.md](changes.md) and `git log`.
Keep this file short: an item that is done leaves it, with its record in changes.md and its plan's doc.
"(Cody)" marks what waits on Cody's ear or word.

## Where things stand

- Released 2026-12-25: 0.11.2 (fewer placement stalls, a brushed car's horn placed right, wall fittings drawn with their
  walls, train sources not drawn as people, tail threads stopped on dispose), both clients and library/v0.11.2, the
  same build as 0.11.0; the server is unchanged.
- Released 2026-12-24: 0.11.1 (the tunnel roof's own bounce colour, riders of an unseen carrier hidden, Linux FMOD
  2.03.16), the same build as 0.11.0, with the server, both clients and library/v0.11.1.
- Released 2026-12-24: 0.11.0 (snow lying and packed, the semi truck and its trailer on the tunnel loop, the 1980s and
  1990s fleet, held air and weather, the tunnel lit), the server and clients (Linux and Windows each) and
  library/v0.11.0, on one commit at build f386bca3fc14 (the wire hash). Door fingerprint afa3bf98cd2f, cart fingerprint
  d7fc5c73ae59, engine table fingerprint a27b6e3c73fc. Push, tag and deploy only when Cody says so, each time; the
  server and the Windows client deploy together.
- The plans and where each stands: sound library (docs/SOUND_LIBRARY_BOUNDARY.md) stages 0 to 8, tags 0.1 to 0.11.2 (0.10
  on 2026-12-17, one work pool, budgets on, each room's own tail, night colour, people in clothes, mouse look); engine packages (docs/ENGINE_PACKAGES.md) all
  stages but a few leftovers (backlog, "Left from the special-cases audit"); physics (docs/PHYSICS_BOUNDARY.md) stages
  0 to 3 and stage 4's steps 1 to 7 and step 8 in the lab; geometry (docs/GEOMETRY.md) stages 1 to 4 and the first
  half of 6, stage 5 held; a source heard from the whole of itself (docs/RUNNING_WATER.md 15) steps 0 to 5; sound
  sources (docs/SOUND_SOURCES.md) designed, decisions answered 2026-11-19, nothing built; the player's units
  (docs/REAL_WEATHER.md) stages 1 to 3; loudness at the ear (docs/LOUDNESS_AT_THE_EAR.md) rule (e) built and on,
  2026-11-27; sound levels from published measurements (docs/SOUND_FROM_PHYSICS.md) planned 2026-11-27; a living world
  (docs/LIVING_WORLD.md) stages 1, 2 and the first half of 3.

## Next, in order

The order Cody set on 2026-12-05 (docs/OPEN_WORLD.md): the engine first, then the things in it, then the roles.
- The server (docs/SERVER_PLAN.md, Cody 2026-12-14: "make the server more robust ... manage any number of
  players", plan approved at large). Batches 1, 2 and 3 and the safety items beside them except the Program.cs
  split are done (changes.md, 2026-12-14 and 2026-12-15). Next:
- Efficiency (docs/EFFICIENCY.md, Cody 2026-12-10): stages 0 to 3 done (an empty server 140 % of a
  core to 19 %; no starves on arriving at the city; where a login's time and garbage go, and the garbage
  that could go without changing who reads what). Stage 4's lab renders approved by Cody; stage 5 put them in the
  game: far cars read their model's table at about 3.5 % of a core against 10 to 13 at half rate (heard by Cody,
  "sound great"), and the built tables are kept on disk, recorded once instead of at every start. Released in 0.9.0.
- Worked out ahead, run on one pool (docs/BAKE_AND_SCHEDULE.md, Cody 2026-12-12: right after the efficiency runs of
  2026-12-12): all five decisions answered; stage 0 measured 2026-12-13 (BAKE_AND_SCHEDULE.md, "Stage 0,
  measured"): stage 3 bakes the tail and the late field's ratio in rooms, not the routes or barriers. Stage 1 is
  done and measured 2026-12-15 (BAKE_AND_SCHEDULE.md, "Stage 1, done"): one worker per spare core, no starved
  placement pass, nothing slower; stage 2 is done and measured 2026-12-15 (BAKE_AND_SCHEDULE.md, "Stage 2, done"):
  significance per source, the per-system tracing shares and engines shedding to their tables, on in the game
  since Cody heard it (2026-12-15; /budgets off, and the lab's budgets=on); the busy street took 0.56 of a core less (7.43 to 6.87) with quieter paths, the
  city login held its steady pass and mixer, and the open over-share floors are logged. Stage 3 baked the tail
  (`/bakedtail`, off, unheard); the late field stays live (Cody 2026-12-16: no cheap direction met the bar). Stage 4
  priced the headroom (BAKE_AND_SCHEDULE.md, "Stage 4, the headroom, priced"): about 1.2 cores spare on 12, for Cody.
  Decay time and late direction are held to no worse than live against live (Cody, 2026-12-13).
- Graphics (docs/GRAPHICS.md, Cody 2026-12-07: engine work, near the top, beside the rest): the world drawn in the
  same client by Filament used as a library, a settings checkbox, its own thread, in the window or full screen.
  Stages 0 to 2 are in on Linux and in library v0.6.0 (changes.md). Stage 3, light (GRAPHICS.md 7.1): all six
  steps are in (sun, moon, clear sky, night, exposure, shadows, and lamps: 196 street lights and 100 lit rooms on
  the city). Stage 4, surfaces (7.2): all six steps are in (texture sets, glass, water, car paint); the textures
  wait for the VPS's domain to be hosted. Stage 6, vehicles (7.4): steps 1 to 3 are in (wheels, steering, the body
  on its springs), and stand-in bodies, paints and rims for every car, van and bus (2026-12-10). The OpenGL or
  Vulkan setting is in, Auto by default: Vulkan on a discrete card, OpenGL on an integrated one (2026-12-16). Stage 7, people (Cody, 2026-12-10: MakeHuman, NPCs first,
  no one's likeness): steps 1 and 2 are in (standing bodies sized to the population, the nearest 48 drawn, walking
  from the sound's gait; 0.9.0). Steps 3 to 6, skin, clothes, weave and fitted garments, are in (0.10.0). Next: the fleet (docs/VEHICLE_FLEET.md, Cody 2026-12-19: 1980s and 1990s traffic, photo-realistic, makes of our own), then stages 8 to 10. Stage 9, speed: the shadow passes draw half
  as much at night (814 to 418 draws, GRAPHICS.md "fewer draws in the shadow passes"); the settings are in. Stage 5, wear and weather (7.3): all six steps are in (wet surfaces, rain rings, rain falling,
  tyre marks, fire and smoke, dirt and worn paths). Graphics is pushed when its stages are done or before the next
  library release (Cody, 2026-12-08). The Windows graphics library is built by GitHub Actions on each push that changes the C face; it has not yet drawn on a Windows PC. The mixer's
  dropouts with the pictures on are counted (2026-12-16: 4 to 17 late blocks of about 1880 in 40 s); which part of the
  pictures causes them is not measured.
- The client's crackle (Cody, 2026-12-10; docs/RESOURCES.md section 5): measured on a quiet machine, the mixer
  thread runs at 81 to 103 % on the city. Three steps before Cody chooses between the two options again: the
  quiet measurement (done), the traced reverb and echoes convolved off the mixer with a head and tail split, and
  the client's garbage cut. Then the investigation (2026-12-10): the mixer's thread kept to the fast cores at
  real-time priority (in); tiered JIT off measured as the next silent step.
- Near engines and the draw threads (graphics session, 2026-12-12): the tables are built in parallel and a starving
  engine holds its last cycle, and an engine whose treble reaches the ear under the threshold of hearing reads its
  table (approved by Cody, EFFICIENCY.md stage 7). Then the client's stalls with the pictures on (Cody, 2026-12-12;
  EFFICIENCY.md stage 8): the snapshot and traced reverb garbage cut, one-offs' far echoes searched on a worker, the
  stairs beacon and the audio thread's rate fixed. Cody's run of 2026-12-21 (Main and Foundry Streets, 552 s, the
  pictures on) read from its log: no starve, late block or stuck voice, mixer 47 % mean and 74 % at most. Next, from
  that log: (1) three placement stalls of 105 to 174 ms, each mostly the one-offs' update (64 to 95 ms in one pass,
  by stairwell and glass doors); find which one-off and take it off the placement thread. (2) Far trains (300 to
  500 m) placed at positions up to 3.3 s old, about once a minute. (3) 46 sources jumping 15 to 50 dB and back
  within 0.1 to 0.4 s ([POP]), most through the Brandt Court stairwell's walls (a lorry 19 m away -77 to -24 dB; four
  sources at once on its landing); unheard by Cody so far. (4) A metal contact's model names no vehicle
  ("Model table: 'contact:1|Metal|...' names no vehicle"), so its grille is guessed 1.9 m ahead. The master limiter
  carried about 8 dB on average and 10 to 13 dB for minutes on Main Street; it sounded fine.
- Sean's report of 2026-12-10: four points taken that day; the rest are in docs/BACKLOG.md, "Sean's report of
  2026-12-10, the rest".
- Contact stage 7, delivery to the game (docs/CONTACT_IN_TIME.md sections 11 to 21): the cart and the six other
  pushed things are in the game, heard from stored takes and standing in the places. Cody approved the six for now
  (2026-12-08) and heard the cart good in the game (2026-12-10). No map has a hospital yet, so no hospital bed is placed.
  A thrown thing sliding on a floor is heard through the solver (2026-12-09, docs/PHYSICS_BOUNDARY.md 18.25), not yet
  heard by Cody (docs/LISTEN_QUEUE.md).
- Physics stage 5, step 7 (Cody, 2026-12-09: "go ahead and do physics stage 5"): litter falls from the trees and
  the sound of leaves moving is a library synth, heard in the lab and now in the game round the listener
  (docs/PHYSICS_BOUNDARY.md 18.26 and 18.27), and a passing bus lifts the leaves (18.28). Both heard good in the
  game (2026-12-10); the walk on leaves is still in docs/LISTEN_QUEUE.md.
- Snow, tyres in loose ground, traction and flooding (Cody, 2026-12-09; docs/SNOW_AND_TRACTION.md): the snow
  pack as data is in (2026-12-21), the ground reads it (step 2), wheels and feet pack it to black ice (step 3) and
  loose snow slows and stops cars (step 4) and tyres crush and throw the leaves (step 5, 2026-12-22); next snow's
  own crunch and squeak (step 6).
  Cody's four decisions are in its section 7 (2026-12-10).
- Then the environment, things (taking from several, the cart as a container, food, money as a ledger; the
  catalogue and cooking's heat and words are in, cooking's sound is its stage 2, docs/COOKING.md 5),
  the audio camera (hearing round you, through a window, over an edge), the city as the test bed (city hall built
  2026-12-07; the grocery store, bank, library, park and the rest next), and a forest joined to the city (docs/OPEN_WORLD.md 3 to 7, its decisions in section 9).
- The roles after that: item 5 is held until then.

1. Sound levels from published measurements (docs/SOUND_FROM_PHYSICS.md): stages 1, 2, 3A, 3c to 3e and piston
   slap merged (lab only or behind lab levers, off); stage 3B held (it lowers approved idles 3 to 15 dB). The block
   lacks the engine's mechanical sources (docs/ENGINE_MECHANICAL_SOURCES.md). Open: the diesel's gross indicated
   efficiency (62 to 71 % against about 45 %). The full record to 2026-12-01 is in docs/DONE_2026-11.md.
2. Engines against published measurements (docs/EXHAUST_CARDS.md sections 1 to 37, docs/ENGINE_TUNE.md,
   docs/STARTERS_AND_FUEL.md), behind lab levers; the muffler's loss, the turbine's pass, the packed core, the
   engine bay and the open end are on in the game (2026-12-03, heard in the city). The full record to 2026-12-01 is in
   docs/DONE_2026-11.md. Cody approved the idle chain's character (LAB_CHAIN, "that's the body") and the big cam's
   lope, and said an engine built from a real engine's parts is enough for now.
   - The engine as a tune: stages 1 to 5c merged. 5b lets the turbulent flame carry the idle past 39 % burnt gas,
     so the i6 and the pickup V8 no longer die after the start flare; the v6 still hunts (about 630 to 730 rpm).
   - 5c adds the plant-based idle controller behind LAB_IDLECTL, off (docs/ENGINE_TUNE.md "Stage 5, third round"):
     the mean is within 11 rpm and the air steady, and the pickup, i6 and all-off midsize improve; the raw 25 rpm
     band remains, the v6's A/C dip grows, and the smooth all-on engines are a little rougher, so it is not ready
     to switch on.
   - The carburettor's set follows Holley and GM (1/8 turn, lean drop) and is made ahead where a voice is built; both
     carburetted cars start and idle on it. Open: the game's own driver floods their pull-away at about 150 rpm
     (docs/STARTERS_AND_FUEL.md §4), so the lab driver's blips and the film are not the only things in the way.
   - The ten liked levers and wall heat are on in the game (2026-12-02, changes.md); CARB, SCREW and BREAKUP wait
     for the game driver's pull-away flood.
   - Cody 2026-12-02: diesels start with almost no exhaust. The turbine's measured pass answered it (docs/EXHAUST_CARDS.md
     32 and 33): the diesel's idle is a knock with body under it and lands at its published 73 to 75 dB(A). The W16's four pipes cancel as an even
     sixteen does; Bugatti's sequential turbos (one per bank valved shut at low speed) are the physical difference
     between its pipes, the switch speed unsourced.
     The mower's torque (2026-12-03, docs/YARD_MACHINES.md): the single's cylinder makes Honda's GX160 figure
     (10.4 N m against 10.3); the GXV160's 9.6 is its intake and exhaust, not yet parts. Thick grass slows the push
     mower 72 rpm against an unsourced 150; one test held for it (SmallMachineTests), saying why. The twin makes 34.9
     against 32 by displacement.
   - Starters, carburettors and the W16 hypercar merged (LAB_STARTER, LAB_CARB, LAB_SCREW).
   - The renders waiting on Cody are listed in docs/LISTEN_QUEUE.md, "Lab renders".
3. Vehicle parts (docs/VEHICLE_PARTS.md, Cody 2026-11-30: "tires and suspension next please, any other part
   that could make sound on a vehicle"): the tyre and the road (stage 1, in part), suspension in the physics
   (stage 2, done 2026-12-03, docs/VEHICLE_PARTS.md), then suspension heard, body and load with trailers, doors per kind (beside 1 to 4),
   brakes, drivetrain and accessories. Cody has answered all five of the plan's decisions.
4. Physics, stage 4 (docs/PHYSICS_BOUNDARY.md section 18): steps 1 to 11 are built. Step 8, scrape and roll, was
   redone as a contact solved in time (docs/CONTACT_IN_TIME.md) and delivered to the game in its stage 7; Cody
   approved the six pushed things' renders for now (2026-12-08). Step 10, vehicle shells in the acoustic scene, is
   on since 2026-12-05, and step 11, door leaves as hinged bodies, on since 2026-12-08 (both approved from renders).
   Step 9, people as eleven parts, is built behind `OPENFPS_BODY_FALLS=1`; its fall's sound is parked (docs/BACKLOG.md,
   "Bodies and wheels"). Step 7's three open drop laws are in (2026-12-08, section 18.21), and drops striking the
   floor as built, the contact in time (18.22), are on since 2026-12-08 (`OPENFPS_DROP_INTIME=0` turns them off):
   both wait on Cody's ear. Glass bottles break where they land (2026-12-08, section 18.23):
   Cody approved the shatter ("sounds great now"). Scrapes and rolls rest by the drop's law (18.24), renders waiting. Step 12, soft bodies, waits for Cody to name a first use.
5. A living world (docs/LIVING_WORLD.md): stage 1 (drivers as people) and stage 2 (walkers hear and see through
   the world, the library's `Hearing` and `Sight`) merged 2026-12-04. Stage 3's first half (minds, fleeing,
   hiding, a silent call, running) merged 2026-12-04. Held (Cody, 2026-12-05) until docs/OPEN_WORLD.md sections 2
   to 7 are done. Cody answered the plan's decisions 1 to 8.
6. Traffic, Sean's faults one at a time (Cody, 2026-10-21: "taken slowly"): the deadlock breaker again, with the
   rule its revert found (a walker at the kerb gives way to a body that will sweep the end of its crossing);
   then bodies overlapping inside junctions (21) and holds short at merges (287); then lane changes and
   junctions that list their roads; breakdowns, flashers and tow trucks last, each from a cause that exists.
7. Sound sources (docs/SOUND_SOURCES.md): stages 0 and 1, stage 2 beside them, then as its section 5.3 allows.
   Its first sound Cody hears is a song from its top on a test source (stage 3 or 5).
8. Answered and not built:
   - the lightning cue at the flash (docs/BACKLOG.md, "Decisions (Cody)"): one pulse per return stroke, three or
     four timbres rendered for Cody to choose;
   - a beacon behind a wall asked of the simulator, `/beacons path new|old`, compared by Cody at the barn;
   - a made-up map's weather as static or changing, the creator's setting, sunny, calm and 75 °F unless set.
9. A source heard from the whole of itself, steps 6 to 8 (docs/RUNNING_WATER.md 15.9): crowds as seat blocks,
    far traffic along the roads, a path per near piece. The fire's renders on step 5's cut, to check its
    approved sound stands.
10. Then detail, in this order: weather as a system and wind on things (docs/MATTER.md 5.3, docs/REAL_WEATHER.md);
    footsteps through the structure; the struck sounds from Cody's notes; cars in full detail; the world's lots,
    addresses and roads (docs/WORLD_STREAMING.md); then the living world's stages 2 onward.

Held: the audio warm start's parts 4 to 6 (docs/AUDIO_WARM_START.md; only if a measurement names them); geometry
stage 5, diggable ground (until wanted); physics stage 6 (after stage 4).

## Waiting on Cody

- Listening: docs/LISTEN_QUEUE.md, everything built since 2026-10-14 with its /tp spots. Clear it in each play
  session so heard work does not pile up.
- docs/OPEN_WORLD.md section 9: decisions 4 to 8 (energy, nature finds, the places, the forest, animal calls) and
  10 (the audio camera's key). Cody approved 1 to 3, 9 and 11 on 2026-12-05.
