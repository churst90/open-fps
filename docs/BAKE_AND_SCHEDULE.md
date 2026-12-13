# Worked out ahead, run on one pool

A plan for the next large step in efficiency: work out once what the map's fixed geometry decides, run what is
left on one pool of workers with a budget per system, and spend what that frees on more reflections and more of
the world. Written 2026-12-12 after Cody's question of how studios build their engines. Nothing is built yet.

## Why

Cody's city run on 2026-12-12 kept about 10 cores busy, the sound about 6 of them. On the busy street in the lab
(Release, 12 cores, no pictures, 30 s; the `loop-off` run's baseline the same night), the sound's threads used:

- EngineRender 4.07 cores, engine tables 0.93 (only while they record), the FMOD mixer 0.43;
- AcousticWorkerT 1.04, TracedReverb 0.40, TailWorker 0.24, LateField 0.16, TracedEchoes 0.07;
- .NET's pool workers 0.45, the audio thread 0.27.

Two habits set this apart from how commercial engines are built.

- Everything is computed live. The tail is traced from the listener a few times a second (TracedReverb); each
  source's late energy is traced from where it is (LateField); the direct paths, barriers, routes through openings
  and early reflections are searched for every voice (AsyncAcousticWorker); the lamps' shadows are drawn every
  frame. Most of what these answer depends only on the map's geometry and materials, which do not move. Engines
  built for games bake that part (Project Acoustics in Gears of War 4, Steam Audio's own baked reverb and
  reflections, cached shadow maps for lights whose cones hold nothing moving) and compute live only what moves.
- Each system starts its own threads. EngineRenderPool, TailWorkers, AsyncAcousticWorker (and the threads Steam
  Audio starts under it: 29 named AcousticWorkerT in Cody's census), TracedReverb, LateField, TracedEchoes,
  BackgroundWork, VoiceBuilds, the pictures' runner, FMOD, Filament and .NET's own pool all compete for 24 hardware
  threads. Cody's 394 ms placement stall at 21:17:12 was 8 to 15 ms of work and the rest time the thread did not
  get. Engines built for games run one worker per core, cut the work into jobs with priorities and deadlines, and
  give each system a share of the frame it cannot exceed; a system over its share drops quality, not frames.

The rule that sound falls out of physics, materials and geometry, with no special cases, stays whole: a bake is
the same trace from the same geometry and materials, run once per map instead of every frame. The difference
between a baked and a live answer is a number this plan measures and a guard holds.

## What this plan does not change

- The engines' synthesis is not baked by place; it is already baked by state where Cody approved it (far and
  quiet engines read their model's table, docs/EFFICIENCY.md stages 4 to 7). Loud engines and the player's own car stay
  synthesised always; the middle ones go to their tables only when a street is over its budget (decision 5).
- Nothing is baked while a client loads. The Steam Audio pathing bake (2026-09) cost about 100 s of a core at
  load on the speedway, stuttered every source and was removed on 2026-11-18 (docs/AUDIO_GHOSTS_AND_STUTTERS.md,
  docs/BACKLOG.md). A bake here is made ahead (decision 2), and a client without it answers live, as now.

## The parts

1. **One pool.** One set of workers sized to the cores left after the mixer, the audio thread, the game loop,
   the render thread and Filament's driver thread. Each job has a priority and, where it feeds the mixer, a
   deadline: the engines' rings and the convolvers' blocks first, then placement's helpers, then acoustic queries,
   then traces, then background builds. The pools above become callers of it. The library owns it, since its
   threads are the library's; the host hands it the pictures' jobs and says how many cores it may use.
2. **A significance per thing.** One number for each source and body: how loud it is at the ear (the audibility
   ranking the binaural pool already uses) and, with the pictures on, how large it is on the screen. It sets each
   system's effort: whether an engine is synthesised or read from its table (within what Cody approved), how often
   a source's paths and echoes are traced, whether its echoes are voiced, how often the pictures refit it.
3. **Budgets.** Each system's share of a frame, measured and logged. Over its share, it sheds by significance:
   the least significant source is traced less often first. Placement is never shed.
4. **The bake.** For each map, made from its geometry and materials and keyed by their hash:
   - the tail: a response per point of a grid the listener can stand on, read and blended between the nearest
     points instead of traced (TracedReverb);
   - the routes through openings between places (OpeningRoutes' graph), with doors as switches on it;
   - the late energy and the direct path's barriers per pair of grid points, where stage 0 finds them small
     enough to keep (Project Acoustics' layout: per listener point, a field over source points);
   - for the pictures, lamp shadow maps cached while nothing moves in their cones (the `gpu-night` work), and the
     fixed geometry merged.
   Moving things stay live: cars as barriers (VehicleShadow), doors as they swing, traced echoes of a moving
   source (TracedEchoes), one-offs' first reflections.
5. **Spending the headroom.** Higher orders of reflection, more sources traced from where they are, echoes voiced
   for sustained sources where they now are not, the environment work in docs/LIVING_WORLD.md: listed with what
   each costs at the new prices, for Cody to choose.

## Stages

- **Stage 0, measure (read-only).** After the four runs of 2026-12-12 (`loop-off`, `gc-middle`, `sound-cpu`,
  `gpu-night`) are merged, so their changes are in the numbers. On the busy street, a city login and the game
  with the pictures on: each thread group's cores and what work inside it; for each acoustic answer, the share
  that depends only on fixed geometry; for the tail, routes, late energy and barriers, the size of a city bake at
  2, 4 and 8 m spacing, how long it takes, and how far a baked answer is from the live one at a few hundred
  points (dB per band, decay time, direction). Its numbers decide which parts of stage 3 are built.
- **Stage 1, one pool.** The pools in part 1 move onto it one at a time, every stored stream and render equal to
  the bit after each. Done when the census shows one worker per spare core, no starved placement pass on the
  busy street, and nothing slower.
- **Stage 2, significance and budgets.** Parts 2 and 3. Done when a crowded street holds placement at its rate by
  tracing quiet sources less often, logged. The engines shed too (decision 5): over budget, the least significant
  synthesised engines go to their tables, never one within 6 dB of the loudest at the ear and never the player's own car,
  and come back when the street is under budget again. It is behind a lab switch and a game command so Cody can
  hear it in game against synthesis always.
- **Stage 3, the bake.** The tail first (the listener only, smallest, easiest to check), then the routes, then the
  pairs if stage 0 allows. Each behind a lab switch and a game command (like `/enginedetail`) so Cody can hear
  baked and live side by side before it becomes the default. This is the one stage that changes what is heard: by
  how much, at which `/tp` spots, is part of each step's report.
- **Stage 4, the headroom.** Part 5's list, priced, for Cody.

Stage 0 runs beside nothing that measures. Stages 1 and 3 touch different files and may run side by side; stage 2
follows stage 1.

## The library and Sean

The pool, the significance and the bake's reader and writer belong in the library: the pools they replace are in
`OpenFPS.Audio`, the acoustics they bake are in `OpenFPS.Acoustics`, and Resonance would gain the same as open-fps.
What stays in open-fps: when and where a map is baked, where the file is kept, the pictures' jobs, and the game
loop. The host interface grows by a core count, a way to submit jobs and a bake to load; LIBRARY_CHANGES.md records
each change, and Sean hears of it before the first release that has it (decision 4).

## Decisions for Cody

1. Where this goes in the order: answered 2026-12-12, right after the efficiency runs of 2026-12-12.
2. Where the bake is made: answered 2026-12-13, with the map generator, shipped with the client and the server.
   It is stored per cell of the map, each cell keyed by the hash of the geometry and materials within its reach, so
   a change to the map makes only the cells near it stale. A stale or missing cell answers live, and a
   low-priority worker bakes it again later; nothing is baked while a client loads.
3. How close a baked answer must be: answered 2026-12-13, measured, then heard. First the spread between two live
   traces at the same point, since the tracer's rays are random. Then the baked answer is held, per octave band,
   within the smallest differences a listener notices (ISO 3382-1: about 5 % of the decay time, 1 dB of level and
   of clarity), at points between the grid's and at hard ones: doorways, under overhangs, against walls. Then
   Cody hears baked and live side by side at `/tp` spots, and once approved the numbers become a stored guard.
4. Sean: answered 2026-12-12, told when the first library version with the pool is tagged.
5. Near engines on a crowded street: answered 2026-12-13, the middle ones read their tables when a street is over
   budget; the loudest (within 6 dB) and the player's own car never do. Cody hears it in game before it stays.
