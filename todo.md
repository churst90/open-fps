# To do

The order of work, and only that. Cut down on 2026-11-27 from 1,543 lines: what was done or decided went word for
word to [docs/DONE_2026-11.md](docs/DONE_2026-11.md) (earlier, [docs/DONE_2026-10.md](docs/DONE_2026-10.md)), what
waits on Cody's ear to [docs/LISTEN_QUEUE.md](docs/LISTEN_QUEUE.md), and everything planned but not in the order
to [docs/BACKLOG.md](docs/BACKLOG.md). Finished work is recorded in [changes.md](changes.md) and `git log`.
Keep this file short: an item that is done leaves it, with its record in changes.md and its plan's doc.
"(Cody)" marks what waits on Cody's ear or word.

## Where things stand

- Shipped 2026-12-04: pushed to GitHub, tagged library/v0.5.0, the VPS and the Windows zip at build
  d848bb06f9e3 (the wire hash; the VPS ran 7ada58fcb510 before, kept as ~debian/openfps-server-backup-7ada58fcb510.tar.gz).
  Door fingerprint 2d28dcef761d, cart fingerprint b7e456acabc5 (44aa37215864 on branch pushed-six). Push and deploy only when Cody says so, each time.
- The plans and where each stands: sound library (docs/SOUND_LIBRARY_BOUNDARY.md) stages 0 to 8, tags 0.1 to 0.5 (0.5
  on 2026-12-04, the perception query built and things a person pushes); engine packages (docs/ENGINE_PACKAGES.md) all
  stages but a few leftovers (backlog, "Left from the special-cases audit"); physics (docs/PHYSICS_BOUNDARY.md) stages
  0 to 3 and stage 4's steps 1 to 7 and step 8 in the lab; geometry (docs/GEOMETRY.md) stages 1 to 4 and the first
  half of 6, stage 5 held; a source heard from the whole of itself (docs/RUNNING_WATER.md 15) steps 0 to 5; sound
  sources (docs/SOUND_SOURCES.md) designed, decisions answered 2026-11-19, nothing built; the player's units
  (docs/REAL_WEATHER.md) stages 1 to 3; loudness at the ear (docs/LOUDNESS_AT_THE_EAR.md) rule (e) built and on,
  2026-11-27; sound levels from published measurements (docs/SOUND_FROM_PHYSICS.md) planned 2026-11-27; a living world
  (docs/LIVING_WORLD.md) stages 1, 2 and the first half of 3.

## Next, in order

The order Cody set on 2026-12-05 (docs/OPEN_WORLD.md): the engine first, then the things in it, then the roles.
- Graphics (docs/GRAPHICS.md, Cody 2026-12-07: engine work, near the top, beside the rest): the world drawn in the
  same client by Filament used as a library, a settings checkbox, its own thread, in the window or full screen. Stage
  0 next, the spike that draws in both clients' windows; it runs beside the items below. Cody approved all seven
  decisions (section 9) and wants stages 0 to 2 in before library v0.6 is cut.
- Contact stage 7, delivery to the game (docs/CONTACT_IN_TIME.md sections 11 to 21): the cart and the six other
  pushed things are in the game, heard from stored takes and standing in the places; they await Cody's ear there
  (docs/LISTEN_QUEUE.md). No map has a hospital yet, so no hospital bed is placed.
- Doors after physics step 11 (Cody, 2026-12-05; steps 9 to 11 are in, step 9's fall heard as flesh is parked in
  docs/BACKLOG.md, "Bodies and wheels"). A closer now shuts behind you (docs/LISTEN_QUEUE.md). The steel push bar's
  push is 6 dB under its release: a faster hand bracketed, waiting on Cody's ear and on which door and side they used.
  The knob door's gentle shut and a door heard as part of its wall: DeepSeek, branch doors-in-wall.
- Your own feet left and right (Cody, 2026-12-05). Measured through the HRTF in `--room-walk width=`: at the game's
  0.15 m (`StrideAccumulator.StepWidth`) each step swings about 2 dB above 2 kHz and 33 us between the ears, at 0.30 m
  3.7 dB and 117 us, at a person's 6 cm almost nothing; people walk with the feet about 12 cm apart (Donelan et al.
  2001). Renders in ~/openfps-listen/feet/for-cody/ wait on Cody's ear (docs/LISTEN_QUEUE.md).
- Then the environment, things (taking from several, the cart as a container, food, cooking, money as a ledger),
  the audio camera (hearing round you, through a window, over an edge), the city as the test bed with city hall as
  the spawn, and a forest joined to the city (docs/OPEN_WORLD.md 3 to 7, its decisions in section 9).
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
4. Physics, stage 4 (docs/PHYSICS_BOUNDARY.md section 18): step 8, scrape and roll, has its law and lab renders
   (18.14), which Cody heard as white noise (2026-12-01). It is redone as a contact solved in time
   (docs/CONTACT_IN_TIME.md): one rule for scrapes, rolls, bounces, air inside, paper and crumpling, built in the
   lab stage by stage. Stage 1's drags and rolls passed (Cody, 2026-12-01) and the decisions are made: a contact
   message on the wire, carpet's pile its own modulus, Hertz's shocks, levels brought down to a sourced figure, thin
   metal (foil, cans, a car's panels) the first sheets. Stage 2, the floor's build, is in the lab (2026-12-02), and its level (2026-12-03, section 10: the trolley's Ln 72.9 dB against the measured 70). Next: its delivery to the game, stage 7. Beside it step 10, geometry stage 6's second half (vehicle meshes in the acoustic scene); then
   step 9, people as eleven parts that fall when hit or shot, which the living world's fights and a driver pulled
   from a seat stand on. Step 11 (doors as hinged bodies) last, by ear. The dropped things of step 7 left three
   laws to set (docs/DONE_2026-11.md, item 9): a body touching at a few points, the floor's ring against the
   dropped thing's, a hollow box of plate walls.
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
stage 5, diggable ground (until wanted); physics stages 5 and 6 (after stage 4).

## Waiting on Cody

- Listening: docs/LISTEN_QUEUE.md, everything built since 2026-10-14 with its /tp spots. Clear it in each play
  session so heard work does not pile up.
- docs/OPEN_WORLD.md section 9: decisions 4 to 8 (energy, nature finds, the places, the forest, animal calls) and
  10 (the audio camera's key). Cody approved 1 to 3, 9 and 11 on 2026-12-05.
