# To do

The order of work, and only that. Cut down on 2026-11-27 from 1,543 lines: what was done or decided went word for
word to [docs/DONE_2026-11.md](docs/DONE_2026-11.md) (earlier, [docs/DONE_2026-10.md](docs/DONE_2026-10.md)), what
waits on Cody's ear to [docs/LISTEN_QUEUE.md](docs/LISTEN_QUEUE.md), and everything planned but not in the order
to [docs/BACKLOG.md](docs/BACKLOG.md). Finished work is recorded in [changes.md](changes.md) and `git log`.
Keep this file short: an item that is done leaves it, with its record in changes.md and its plan's doc.
"(Cody)" marks what waits on Cody's ear or word.

## Where things stand

- Local `main` is about 65 commits past the last push (`6d58867c`, 2026-11-18, tagged `library/v0.3.0`). The last
  deploy was 3fc38430512b on 2026-10-08. Wire hash d1569359043b and door fingerprint d163818bf3ff, both changed
  since the deploy: the server and the Windows client go out together, and the door renders are made again
  once. Push and deploy only when Cody says so, each time.
- The plans and where each stands: sound library (docs/SOUND_LIBRARY_BOUNDARY.md) stages 0 to 8, tags 0.1 to
  0.3; engine packages (docs/ENGINE_PACKAGES.md) all stages but a few leftovers (backlog, "Left from the
  special-cases audit"); physics (docs/PHYSICS_BOUNDARY.md) stages 0 to 3 and stage 4's steps 1 to 7; geometry
  (docs/GEOMETRY.md) stages 1 to 4 and the first half of 6, stage 5 held; a source heard from the whole of
  itself (docs/RUNNING_WATER.md 15) steps 0 to 5; sound sources (docs/SOUND_SOURCES.md) designed, decisions
  answered 2026-11-19, nothing built; the player's units (docs/REAL_WEATHER.md) stages 1 to 3; loudness at the
  ear (docs/LOUDNESS_AT_THE_EAR.md) rule (e) built and on, 2026-11-27; sound levels from
  published measurements (docs/SOUND_FROM_PHYSICS.md) planned 2026-11-27; a living world (docs/LIVING_WORLD.md) designed 2026-11-27.

## Next, in order

1. Sound levels from published measurements (docs/SOUND_FROM_PHYSICS.md, Cody 2026-11-27): each kind of thing
   that makes sound gets a card (a published measurement of the real thing), a driver from 0 to 1 (how hard it is
   working, from its physics) and a test against the card; nothing set by hand. Survey: docs/HAND_SET_LEVELS.md.
   Stage 1 done 2026-11-27 (cards, `OpenFPS.AudioLab --cards`, SoundCardsTests). Stages 2 and 2b measured.
   Stage 3A merged: RWTUV propulsion cards on normalised rpm, ratchet 739. Stage 3B (the block's rpm law,
   branch sound-cards-3, renders in inbox/sound-cards-stage3-2026-11-27/) is held: anchored at rated speed it
   lowers idle 3 to 15 dB and fails five tests of approved idle and cabin balance. Against the cards the model
   is quiet at no load (idle, free rev) while cruise matches. Stages 3c and 3d merged (lab only). Against EPA
   engine maps the petrol efficiency is right and no-load fuel is even 15 to 45 % high, so a thin charge is not
   the cause. Stage 3e merged (lab only, four rounds): no filter on the block's one force (gas
   pressure) closes the load span (model 12 to 27 dB, card 8 at idle speed to 1 at rated), and a smooth inertia
   force and a stand-in piston slap add under 1.5 dB on cars. The block lacks the engine's mechanical sources:
   impacts at clearances (slap with a sourced impact velocity, bearing knock at load reversal), valvetrain and
   timing drive, injection, accessories. The survey is merged
   (docs/ENGINE_MECHANICAL_SOURCES.md, research only): one published share chart (one engine, 2500 rpm) ranks
   slap, injection, gears, oil pump, valves; most sources have no numeric rule found. Cody 2026-11-28: go. Piston
   slap merged (lab lever, off): its impact speed from the piston's own motion closes at most 1.1 dB of the load
   span; its level rests on one unsourced constant (SlapBlockFill 0.4). Renders in inbox/engine-slap-2026-11-28/ (Cody).
   Separate fault for later: the diesel's gross indicated efficiency is 62 to 71 % against about 45 %.
   Found on main, not caused by stage 3: VehicleMotionTests.APresetBecomesTheRightKindOfThing fails (car range
   2892 against 3000, line 398).
2. Mufflers and pipes against published measurements (Cody, 2026-11-28: "its own thing, to be on the safe
   side"). Each exhaust pipe is its own source with its own 0 to 1 driver (the gas through it) and card, the
   stationary test at 0.5 m (ISO 5130), as docs/SOUND_FROM_PHYSICS.md section 3 sets out.
   Measured 2026-11-28 (docs/EXHAUST_CARDS.md, `--exhaust-cards`, no sound change): against EU type-approval
   stationary levels the model is under on every preset checked (economy -3.5 to -6.5 dB, V6 -3, diesel -8 to
   -10, sports bike -7.5), never over. Overrun (throttle shut, coasting) is as loud as full load or louder (88.1
   against 79.4 dB(A) at 3,600 rpm on the economy car). No published insertion loss per muffler kind was found.
   Overrun merged (lab lever BurnHeatsPipe, off; docs/EXHAUST_CARDS.md section 10): the pipe gas pushed back into
   an unburned cylinder was still at pipe heat; a cylinder that did not burn now heats nothing. Coasting falls 2
   to 8 dB above about 3,500 rpm, but not at 2,000 rpm or on the economy car at 3,481 (still 9 dB over its full
   load), because the model never cuts fuel on overrun. Cody heard the renders 2026-11-28: "fine, maybe slightly
   better". Fuel cut on overrun merged the same day (lab lever FuelCut, off; docs/EXHAUST_CARDS.md section 11):
   pedal shut above idle + 700 rpm for 0.3 s (Haltech's default offset and delay), fuel back below idle + 300
   (unsourced margin). With BurnHeatsPipe, coasting comes within about 1.7 dB of full load on every preset; overrun
   pops go while the fuel is cut. Cody heard them 2026-11-29: fine. He also said the economy car's idle is a thin tick and
   rattle with no body. Measured 2026-11-29 (docs/EXHAUST_CARDS.md section 12): the small engines' idle is all block,
   its 1 to 4 kHz octaves fixed at 56 to 57 dB, the pipe 15 dB under; the idle charge is half a real one's (MAP 14
   to 18 kPa against 28 to 42, residual 14 %). The alternator's load merged as lab lever Accessories (off): sourced,
   but it moves the pipe toward the blowdown null (-5 dB). Idle residual merged 2026-11-29 (lab lever
   GasExchangeHeat, off; docs/EXHAUST_CARDS.md section 13): the retained gas was 1356 K against about 950, and
   Woschni's gas-exchange heat brings the residual from 14 to 18 % (card about 25 %), but MAP only to 17 kPa and the
   pipe 5 dB down, still short of the null; with it on, the city fleet's approved levels move up to 2.1 dB. The
   ticking is the valvetrain: it is the whole of the block's 1 to 4 kHz at idle, and nothing else in the block
   fills that range. The fuel cut's start-flare stall is fixed (the idle air holds while the fuel is cut). Idle
   losses measured (section 14, no lever): gross efficiency 43 to 47 %, friction 1.2 bar against about 0.6, but
   the idle fuel matches ORNL, so those two are one finding, and the MAP gap is the cylinder's fill (model about
   0.8). One real idle merged (section 15, EPA benchmark data): real idles run 22 to 28 kPa with fill 0.37 to 0.53 on
   the same fuel and air as the model; no published idle cylinder-pressure trace was found, so the pipe has no card
   yet. The idle by octave merged (section 16, Volpe/NHTSA fleet of 19 cars at J2889-1 microphones): overall and 1 to 4
   kHz right within 3 dB, so the ticking is the right size; 125 Hz 10 to 17 dB short and 250 to 500 Hz 3 to 6 short,
   the missing body. The card is an instrument now (`--idle-card`, J2889-1 microphones, ratchet IdleOctaveCardTests;
   section 17): over ground 125 Hz is 14 to 27 dB(A) short. The stage 3e block chain closes 61 % of it but its level
   copies the old thud. The published structure attenuation curve (Lucas / AVL) is open only as a plot that cannot
   be read below 500 Hz (section 18); the table is in SAE 2013-01-1659 (Shahlari), not open. Cody heard
   inbox/idle-accel-2026-11-29/ (LAB_ACCEL off and on): "a little better but it is an improvement for sure". The chain
   overshoots under load (stage 3e). Section 19 (LAB_BODY force and roll): nothing in the block's mechanics lifts 125 Hz
   without also lifting 63 Hz and full load. Section 20 (LAB_SPARK, a torque reserve from the Toyota A25A's EPA map): the
   gas at exhaust opening is hot (1700 to 1800 K) but there is too little of it, and the retard quietens the idle 2 to 3
   dB, because the idle sits just under the blowdown null (0.74 to 0.89 bar against about 1.1). Every route toward a real
   idle has lowered the pipe for that reason. Section 21 (`--pipe-split`): the null is physical. At idle the
   pipe is in-rush and displacement, both present and reaching the open end, so the pipe's source is complete. Section 22
   (LAB_BLOCKP, Stoffels' attenuation for five aluminium petrol fours): combustion pressure through the block is 30 dB
   under the idle's 125 Hz and 5 to 22 dB too loud at full load, so the body is structure excitation (slap, bearings,
   valvetrain), not combustion; Shahlari's table would give the same kind of curve and is not worth buying.
   docs/ENGINE_PARTS_LEDGER.md: the block grows 4.5 to 5 dB per doubling of rpm against RWTUV's 7.5 to 10, and the
   thud (bare `5.0e-8f`) is the load overshoot, 17 to 21 dB from no load to full against 8. Section 23 (LAB_CHAIN,
   the engine on its mounts into a steel sheet): gas torque through the roll mount lifts the idle 125 Hz to 25 to 37
   dB(A), but 63 Hz goes 9 to 16 dB past the card and full load 11 to 22 dB; inertia alone gives nothing at idle and
   grows too fast with rpm. Cody approved the chain's character ("that's the body"); its level from sourced mounts and
   body (section 24, LAB_CHAIN=body: attachment by the isolation rule, whole shell, panels by the car's size) keeps
   full load and cruise within 1 dB but is 10 to 20 dB under section 23 at idle; the idle card and the car-front renders
   disagreed; section 25 found the sox band filter leaked, and the body adds +16 dB at 31 Hz, +5 at 63, nothing at
   125 (the approved section 23 chain: +29, +26, +19). Cody 2026-11-29: no audible difference from off; it stays off. Renders in inbox/chain-level-2026-11-29. At idle the big-cam V8s open the exhaust at 2.2 to 2.9 bar and the pipe leads the
   block by 20 dB, as Cody hears a muscle car; the small cars open it at 0.8 to 0.9 bar, under the 1.1 bar null, and
   have no blowdown. Next, in Cody's order (2026-11-29): (a) whether a real small engine's exhaust pulses at idle, from
   free idle cylinder-pressure traces (sections 15 and 21 left it open), since the pipe may carry the body the shake
   cannot. Section 25: no open firing idle trace; the model's expansion n is 0.04 to 0.09 under the sourced 1.3, which
   lowers Pevo further, so the small cars stay under the null and the body is not in the pipe. (b) then cycle-to-cycle combustion variation (BACKLOG), the lope, upstream of both pipe and chain. Cody 2026-11-29: the body routes left in section 24 (stiffer mounts, a smaller body share, the block's inner path) are not worth chasing; an engine built to a real engine's specification from its real parts is enough for now. He hears the valve clatter as too loud and the front of the car louder than the back, where the exhaust is. Section 26 merged (lab lever LAB_CYCLEVAR, off): the burn varies from Rhodes and Keck's flame speed at the cylinder's residual; stock cars 7 to 12 % COV, the big cams 21 and 36 % because their modelled idle residual (44 to 46 %) is past the flame's 39 % limit. Section 27 merged (lab only): the valves are the small cars' whole front 1 to 4 kHz and sit 2.5 to 5.3 dB under the Volpe median, so the engine under them is missing, not the clatter too loud; small cars' front minus rear +4.7 to +6.1 dB(A) is inside NHTSA's 2.3 to 10; the V8s are 11 to 14 dB louder behind; stock against chambered muffler 18 to 23 dB at the rear against 3.5 to 11 in open figures (no card). Renders for Cody: inbox/big-v8-idle-2026-11-29 (24 files, trim -6 dB).
   The engine as a tune (docs/ENGINE_TUNE.md, Cody 2026-11-30): the flame law idles on the edge of misfire because the
   heat scale is fitted to peak torque (105 % of the fuel's energy on the i6), which leaves light load too efficient.
   Stages: energy ledger, friction from the parts, heat from the fuel, a virtual dyno for spark, fuel and idle air,
   idle against real vacuum figures, then carburettors, distributors, induction and faults, the F1 engine, and a
   mechanic's shop. Stage 1 (the ledger, lab only) delegated 2026-11-30; the branch merges at stage 5.
3. A moving source heard ahead and behind (Cody, 2026-11-27, asking how a car's sound bunches up as it comes and
   spreads as it goes). Today a continuous voice is heard where its source is now, its flight time taken only
   at its start, and its level has no motion term: Doppler moves the pitch alone. In life a moving source is
   louder ahead and quieter behind by the convective factor, a power of (1 - M cos θ) whose exponent depends on
   the kind of source (to be sourced): under a decibel either way at 50 km/h, a few decibels at the speedway's
   300 km/h. And it is heard from where it was when the sound left it, which squeezes the approach in time and
   stretches the going. The bullet's flyby already uses both (`BulletFlyby`). Measure first in AudioLab on
   pass-bys at 50 and 300 km/h; then one rule for every moving source, so nothing changes for a still one. The
   balance of a car's parts coming against going was measured 2026-11-19 (B2, docs/DONE_2026-11.md): within 3.5
   dB for 16 of 19 presets, the rest loud pipes beaming behind, as approved.
4. Ship (Cody): push, then the VPS and the Windows zip together, when Cody says. Seven weeks of work is on no
   server; hearing it in the real game is what clears docs/LISTEN_QUEUE.md.
5. Physics, stage 4 (docs/PHYSICS_BOUNDARY.md section 18): step 8, scrape and roll (a box dragged, a barrel
   rolling), and beside it step 10, geometry stage 6's second half (vehicle meshes in the acoustic scene); then
   step 9, people as eleven parts that fall when hit or shot, which the living world's fights and a driver pulled
   from a seat stand on. Step 11 (doors as hinged bodies) last, by ear. The dropped things of step 7 left three
   laws to set (docs/DONE_2026-11.md, item 9): a body touching at a few points, the floor's ring against the
   dropped thing's, a hollow box of plate walls.
6. A living world, stage 1 (docs/LIVING_WORLD.md): every traffic driver a person in the controlling seat, the
   vehicle's voice name retired, nothing heard differently. May run beside item 4. Stage 2's perception query
   ("how loud is this source at that point", server side) is designed into the sound library before its next
   tag. The plan's six decisions are Cody's.
7. Traffic, Sean's faults one at a time (Cody, 2026-10-21: "taken slowly"): the deadlock breaker again, with the
   rule its revert found (a walker at the kerb gives way to a body that will sweep the end of its crossing);
   then bodies overlapping inside junctions (21) and holds short at merges (287); then lane changes and
   junctions that list their roads; breakdowns, flashers and tow trucks last, each from a cause that exists.
8. Sound sources (docs/SOUND_SOURCES.md): stages 0 and 1, stage 2 beside them, then as its section 5.3 allows.
   Its first sound Cody hears is a song from its top on a test source (stage 3 or 5).
9. Answered and not built:
   - the lightning cue at the flash (docs/BACKLOG.md, "Decisions (Cody)"): one pulse per return stroke, three or
     four timbres rendered for Cody to choose;
   - a beacon behind a wall asked of the simulator, `/beacons path new|old`, compared by Cody at the barn;
   - a made-up map's weather as static or changing, the creator's setting, sunny, calm and 75 °F unless set.
10. A source heard from the whole of itself, steps 6 to 8 (docs/RUNNING_WATER.md 15.9): crowds as seat blocks,
    far traffic along the roads, a path per near piece. The fire's renders on step 5's cut, to check its
    approved sound stands.
11. Then detail, in this order: weather as a system and wind on things (docs/MATTER.md 5.3, docs/REAL_WEATHER.md);
    footsteps through the structure; the struck sounds from Cody's notes; cars in full detail; the world's lots,
    addresses and roads (docs/WORLD_STREAMING.md); then the living world's stages 2 onward.

Held: the audio warm start's parts 4 to 6 (docs/AUDIO_WARM_START.md; only if a measurement names them); geometry
stage 5, diggable ground (until wanted); physics stages 5 and 6 (after stage 4).

## Waiting on Cody

- Listening: docs/LISTEN_QUEUE.md, everything built since 2026-10-14 with its /tp spots. Clear it in each play
  session so heard work does not pile up.
- Door renders that end while they ring (docs/LISTEN_QUEUE.md, first item): run each door model on until its
  sound is 60 dB under its peak, every door render made again once?
- The living world's six decisions (docs/LIVING_WORLD.md section 15).
