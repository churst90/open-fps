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

  *Stage 1, done.* Census on `--busy-street sec=40 warm=15 graphics=cpu hour=12` in the Release lab, 12 CPUs under
  taskset (`nice -n 10`, `info` log under the artifacts folder), 11 interleaved pairs against main e44b7717. Runs with
  engine starves, late Mix jobs or an acoustic answer over 1 s were discarded as disturbed, as step 8 did; pairs 4 and
  10 were clean on both sides. `WorkPool` has 8 workers on 12 CPUs: the reserve is 4 (`ReservedFor(12)`), so one
  worker per spare core, floor 4, 4 trace leases, unchanged before and after; its thread group reads 23 on both sides
  because it holds the 8 workers and Steam Audio's 15 helper threads, which it already did in stage 0. The threads
  named `TracedReverb` (2) and `LateField` (1) are gone: alive 54 before and 52 after in both clean pairs (the list is
  otherwise the same, plus a transient .NET BGC thread). Trace jobs rose 356 to 659 and 352 to 658 in 40 s (the
  reverb's and late field's steps now among them); their own threads' 0.177 + 0.096 cores on main became WorkPool's
  5.940 to 6.194 and 5.919 to 6.008, total process cores 7.979 to 7.966 and 7.938 to 7.745. Placement pass: worst gap
  42 to 56 ms and 59 to 39 ms, worst pass 42 to 55 ms and 59 to 39 ms, 0 starves, 0 traced-tail blocks late, 0 late
  Mix jobs (of 299,174/291,324 and 285,768/285,626), 0 late Query/Trace/Build jobs, audio update waits 1.20 to 2.26
  and 1.27 to 2.37 ms on average (8.9 to 9.5 and 5.0 to 9.4 ms worst), so no starved placement pass. Acoustic worker:
  1571 to 1629 runs and 1639 to 1310, answer age 43 to 41 ms and 40 to 52 ms average (291 to 153 and 153 to 138 ms worst);
  echoes 280 to 277 and 280 to 276, age 17 to 19 ms both; reverb traces 171 to 160 and 171 to 159, late field 120 to 111
  and 120 to 112 (their refresh timer runs a little later after the read-back); mixer 43/47 and 42/47 % to 43/48 and
  43/46 %; nothing refused short of a stage. The acoustic worker's run count and age move both ways between the two
  clean pairs, within the spread of the other clean runs (acoustic runs 1566 to 2330 before, 1233 to 1629 after; age
  27 to 43 before, 41 to 56 after) and inside step 8's accepted eight-worker difference; the frame, snapshot and mixer
  cores are equal. So stage 1 is done: one worker per spare core, no starved placement pass, nothing slower in the
  placement pass or the frame, every stored stream and render equal to the bit.

  *Stage 1, the pool as built (step 1).* `WorkPool` in OpenFPS.Native/Platform, with its tests (WorkPoolTests), and no
  caller yet. Five classes, highest first (Mix, Placement, Query, Trace, Build), a queue each by earliest deadline;
  half the workers (the floor) serve only Mix and Placement; at most `cores - floor` Trace jobs run at once; a Trace
  job that has waited 2 s is served as a Query job and a Build job that has waited 10 s as a Trace job, first among
  them. A job finished after its deadline is counted per class (`Late`); `SubmitSteps` is the cutting rule (return
  true for more, queued again at its class); `Run<T>` replaces Task.Run; `Pressure` is 0 to 1; `Manual` runs jobs
  inline in submission order for the replays. Workers are `WorkPool.<n>`, set flush-to-zero, and off the floor are
  niced to 10 on Linux (BelowNormal on Windows, untested; the floor stays Normal). The host starts it with
  `WorkPool.Start(cores, options)`; `WorkPool.DefaultCores()` is the CPUs the process may use (sched_getaffinity,
  never above .NET's count) less 7, at least 2, or `OPENFPS_POOL_CORES`. The reserve, floor, ages and leases are
  options, Cody's defaults (decision 6) unchanged. Wire hash and door fingerprint do not move.

  *Stage 1, step 4 as built.* The engine tables' builders (EngineTables in Sound/Core/Engine/EngineTable.cs) no longer
  own threads: the host's `AudioEngineFacade` hands them `EngineTables.RunSteps`, which queues a job cut into steps
  with `SubmitSteps` at the Build class (the library project does not reach the pool; with the hook unset, as in a test,
  a lane runs on a thread of its own as before). A builder is now a lane, at most `Clamp(ProcessorCount/8, 1, 3)` of them,
  a job whose step takes the next model (kept ones first, then those to record, in the order asked for), reads or records
  it, and ends when nothing waits; the next `For` starts one. Recording is cut by `EngineTable.Recording`: the dyno's
  loops yield every 2048 samples (a few milliseconds), and `EngineTable.Build` runs the same steps one after the other,
  so a table is the same to the bit whichever worker takes which step and however many there are (proved in
  EngineTableCacheTests against hashes of tables made by the code before the cut). The budget (512 MB, checked as a
  model starts), the order, the share of equal models, the files on disk and a starving near engine holding its last
  cycle are as they were. The tables' niceness 19 becomes the pool's: Build runs only off the floor, at nice 10. Measured on the busy street (Release, 12 cores, 40 s, empty cache): tables 0.93 cores before and 0.93
  after (0.92 with OPENFPS_POOL_CORES=2), one table ready in each run (the first takes 30 to 45 s), worst loop
  iteration 12.5 ms before, 10.5 ms after (17.3 ms with two pool cores, one-off), 0 refused short of a stage in all.
  *Stage 1, steps 2, 3 and 5 as built.* The build and load work goes onto the pool as Build jobs, and the hosts start
  it: the GTK and Windows clients call `WorkPool.Start(WorkPool.DefaultCores())` before the audio engine and
  `Stop(drain: false)` after the session has stopped the mixer (nothing queued is worth waiting for at exit); the
  lab's busy-street and city-load spikes start it the same way. `BackgroundWork.Run` (bird, rain, spatial,
  reflection and one-off builds), `FlushToZero.Ahead` (voice builds, loudspeaker, cart and one-off renders), the
  three climb tables, the cabin trims, the source fields, the tyre octave bands, the ear-timbre measure, the litter
  seed and step, the air feed and the imported bodies are Build: the placement pass only polls them. The
  `BeaconAids` tones stay on the .NET pool: the Accessibility layer may not reference Native (EnginePackages). The loaders that were
  `BackgroundPriority.RunLowered` threads (geometry, tile acoustics, sky, people, pictures, the acoustic bake) are
  `BackgroundPriority.RunOnPool` Build jobs. The door prewarm was a thread per door list; it is now a stepped job (one
  door a step, back of the Build queue), with at most `cores - floor - 1` lists at once so one off-floor worker is
  always free for the bake. No Build job waits on another, so a pool of two cores cannot deadlock on them. Not moved
  (later steps): the traced reverb and late field, engine render pool, tail workers and acoustic worker (the
  engine tables went in step 4). Outputs are equal to the bit: wire hash and door fingerprint do not move.
  *Stage 1, step 9 as built.* `TracedEchoes` no longer owns a thread when a host started the pool
  (`WorkPool.IsStarted`, true after `Start`; `Current` makes a pool for anyone, so it cannot say). A trace is a stepped
  Trace job: step one takes the game thread's requests, adds new sources and sets every input (a few milliseconds),
  step two is the one `RunReflections` call, which Steam Audio cannot cut and which is the job's unit, and each
  step takes one Trace lease. The next trace is due a refresh (125 ms) after the last one ends, queued by a timer
  that only submits, as the thread slept after each. The simulator is made with numThreads 1 instead of 2 (decision
  6). Placement only polls: `TryGetParams` and the banks' generations are as they were, and a trace that is late
  leaves the last IR in place. With no pool started (tests, labs that never started one) the thread, its nice value
  and numThreads 2 are as before, so nothing stored moves. Measured on `--busy-street sec=40 warm=15 graphics=cpu
  hour=12` (Release, 12 cores, four runs of each, interleaved): the TracedEchoes thread 0.07 cores before, none after;
  traces 289, 276, 289, 289 before and 284, 266, 279, 283 after; thread time in traces 0.09 to 0.13 cores before and
  0.10 to 0.15 after (one thread does what two did); the answer's age (due to finished) 13, 18, 13, 13 ms on average
  before and 15, 24, 17, 16 after, at most 29 to 47 ms before and 35 to 53 after, so echoes are about 3 ms staler of
  a 125 ms refresh, all of it the trace taking longer on one thread (the pool's Trace jobs were never late and
  the queue was empty). Under twice, so numThreads stays 1. Worst loop iteration 11.5 to 16.7 ms before and 12.0 to
  15.9 after, bar one noisy run (31.5 ms, with other load on the machine); mixer 47 to 48 % before, 43 to 48 % after;
  nothing refused short of a stage in any run; the AcousticWorker group loses the simulator's extra thread
  (17 to 16). `TracedStages` still makes its stages on a `RunLowered` thread (a Build job, later). Wire hash and
  door fingerprint do not move.
  *Stage 1, step 6 as built.* The engine render pool (EngineRenderPool) runs on the shared pool as Mix jobs when
  `WorkPool.Started` is set (FmodAudioProvider passes it in); its own threads are gone in that mode. A job is one visit
  of one voice (`Produce(SliceSeconds)`, as the threads did), queued by deadline: now plus the seconds the voice's ring
  still holds (`IRenderedVoice.AheadSeconds`) plus a rank bias of 10 ms a place, so the loudest voices go first on a
  tie. After a visit the voice is queued again 8 ms later (the threads slept 2 ms; the mixer takes a block of 21 ms, so
  a sooner visit mostly finds nothing and at 2 ms the queue held 8,000 jobs a second). With no pool started (tests,
  labs that do not start one) the threaded path is kept unchanged, so stored streams and the lockstep Produce/Consume
  stay identical. Pool size (Cody, 2026-12-14): the reserve scales,
  `WorkPool.ReservedFor(cpus)` = a third of the CPUs, at least 3, at most 7, so 8 CPUs give 5 workers, 12 give 8, 16 give
  11, 24 give 17 and 32 give 25 (a pool of 5 on 12 CPUs starved: the pool, not the floor, was the limit). Measured in the
  lab (Release, interleaved, three runs each, starves per run; mixer late blocks were 1 to 18 on both sides):
  17 workers (12 CPUs under taskset, 24 reported, OPENFPS_POOL_CORES=17, main beside its 12 render threads): the
  8 s city load starved main 42, 0, 13 and the branch 0, 0, 0; the 30 s steady login 0, 0, 0 and 0, 0, 0; no Mix job late
  (0 of 19609 to 128606), engine cores 7.8 to 11.9 on both sides. 8 workers (12 CPUs, the default): the 8 s run starved main
  197, 32, 221 and the branch 0, 1, 0; the 30 s run main 1125, 5817, 2051 and the branch 379, 49, 0; Mix late 0 to 3 of
  3550 to 112637, engine cores main 5.5 to 6.1, branch 5.4 to 7.4. So eight workers beat main's twelve threads but do not
  reach zero in every run; seventeen do. Equal to the bit: wire hash and door fingerprint do not move.
  *Stage 1, step 7 as built.* The reverb tail workers (`TailWorkers`) are the pool's one real-time lane beside the mixer
  (decision 6). With a host-started pool (`WorkPool.IsStarted`) `TailWorkers.Register` asks the pool for its lane
  (`StartLanes`) instead of starting threads: the same one or two threads (a quarter of the CPUs, at most two), named
  `TailWorker0` and `TailWorker1`, Highest priority, flush-to-zero and `MixerThread.ClaimWorker` as before, and the same
  poll over the registered jobs (`TailWorkers.Pass`, the old loop). The lane threads end with the pool's `Stop`, and a
  pool that was stopped lets a later `Register` take the old threads again. They are polled, not submitted, because the
  mixer must never wait on a lock for a tail block and a pool job cannot preempt a running one. The lane counts against
  neither the workers nor the reserve: `Cores` (the workers) is unchanged and `Lanes` is a separate count, because a lane
  is a real-time thread that sleeps 1 ms between passes and must never queue behind a Trace or Build job; the reserve
  keeps its size and the machine has the same threads. Threads before and after: identical, two tail threads on 12 CPUs
  (the pool now owns them); no worker was added or removed. With no pool started (tests, labs that do not start one)
  the threads run exactly as before, so every stored stream is equal to the bit. Measured in the Release lab, 12 CPUs
  under taskset, interleaved against main 29e577be. Mixer late blocks, `--city-load engines=1 warm=1 sec=8` (seven runs
  each): main 3, 5, 5, 3, 8, 6, 6 and the branch 6, 7, 4, 2, 5, 7, 7 (mean 5.1 and 5.4); `sec=30` main 4, 4, 2, 3, 10, 11, 3 and
  the branch 5, 5, 3, 5, 5, 8, 9 (mean 5.3 and 5.7). The counts are noise of the same size on both sides (worst gap 37 to 44 ms
  on both). Engine starves, 8 s: main 36, 0, 781, 0, 1, 24, 6 and the branch 0, 0, 50, 0, 28, 0, 241; 30 s: main 32, 42,
  134, 31, 1042, 23186, 4144 and the branch 52, 120, 0, 7, 627, 3139, 2458 (a pool of 8 on 12 CPUs starves in the
  heavy runs on either side, as step 6 found; the branch is not worse in the heavy ones). `--busy-street sec=40 warm=15
  graphics=cpu hour=12`, three runs each: starves 0 on both sides, tail blocks a worker was late with 0 on both, TailWorker
  0.395, 0.381, 0.395 cores on main and 0.330, 0.372, 0.339 on the branch, mixer 57, 55, 48 % and 54, 55, 53 %, Mix
  jobs late 0 of 198773 and 247722 and 938 of 70287 on main (a noisy run) and 0 of 255235, 249415 and 258135 on the branch,
  Trace and Build jobs never late. At 17 workers (OPENFPS_POOL_CORES=17, 24 CPUs reported, three runs each): 8 s late blocks
  main 7, 1, 1 and branch 1, 7, 1; 30 s main 7, 6, 5 and branch 2, 3, 5; starves 0 on both sides but one main run (4);
  busy street starves 0, tail late 0, TailWorker 0.43, 0.25, 0.24 cores on main and 0.26, 0.25, 0.29 on the branch.
  Wire hash (1d7a2452ef53) and door fingerprint do not move.
  *Stage 1, step 8 as built.* The acoustic worker (`AsyncAcousticWorker`) has no thread of its own when a host started
  the pool: its runs are one Query job, queued when a request arrives and nothing is queued or running, queued again
  while requests wait, and never queued twice, so the simulator and every Phonon object are used by one thread at a
  time. A step runs whole runs back to back for up to 30 ms, then yields its worker. The first build cut each run into
  its parts (begin, solve, read, answers in 2 ms chunks, finish), one to a step: on the busy street the worker then
  managed 436 to 482 runs in 40 s against main's 2591 to 2995 and its answers were 159 to 177 ms old on average against
  20 to 25, because a step requeued alone waited behind Trace and Build jobs that had aged past their limit and so
  outranked Query. The cut bought nothing: a Query job never runs on a floor worker, so no Mix job waits for it. Niceness
  was not the cause (the pool at nice 0 was no faster). The simulator's numThreads was 1 already; Steam Audio's own 15
  helper threads are the same on both sides, only the worker's thread is gone. With no pool started the thread runs
  as before, so stored streams are equal to the bit. Measured in the Release lab, `--busy-street sec=40 warm=15
  graphics=cpu hour=12`, 12 CPUs under taskset, interleaved against main 77cad84c with the same counters: answer age
  on average 34, 25, 33 and 36 ms on the branch and 22, 25, 26 and 30 ms on main (at most 160 to 5126 and 206 to 427 ms;
  the 5126 ms run also had 11 late Mix jobs and fewer Mix jobs done, a disturbed run), runs 1740, 2444, 1952 and 1840
  against 2891, 2546, 2429 and 2188; Mix jobs late 11, 0, 0, 0 against 0, 0, 0, 5, Trace and Build never late. At 17
  workers (OPENFPS_POOL_CORES=17, all 24 CPUs): answer age 64 ms on the branch and 97 ms on main, Mix late 3 and 2 of
  about 376,000. The agent's `--city-load` runs on the cut build (three each, 8 s and 30 s) were no worse in mixer late
  blocks or starves. So with eight workers the answers are about 6 ms older on average, a third of a frame at 60 frames
  a second, and with seventeen they are fresher than main's. Not yet heard (decision 6: heard on the busy street).
  *Stage 1, the traced reverb and late field as built.* `TracedReverb` and `LateField` no longer own a thread when a host
  started the pool (`WorkPool.IsStarted`): each trace is one stepped Trace job, due on a timer a refresh after the last
  one ends, with the simulator's run as step one and the read-back and publish as step two, so the read-back (which costs
  more than the trace: stage 0's 58 % and 73 % of their threads) runs as a Trace step and never on a floor worker or the
  placement pass. `EnsureReader` still brings the next trace forward, as its wake event did. With no pool started (tests,
  labs that never started one) the thread, its nice value and the simulator's thread count are unchanged, so every stored
  stream and render is equal to the bit. The after-read silence block through each reader's own effect (`Adopt`) is
  unchanged and `IrSpectrumTests` passes. Tests (`TracedReverbPoolTests`, Steam Audio): a pooled reverb and late field
  trace and read back as Trace jobs, own no thread, read back on `WorkPool.1` or higher (`WorkPool.0` is the floor) and not
  on a placement thread; the existing `IrSpectrumTests` and `LateLawPlaceTests` pass. Wire hash (d66ff904e3cb) and door
  fingerprint (90de782fe5a3) do not move.
  *Stage 1, the stages' builder as built.* `TracedStages` makes its reverb stages as a Build job on the work pool
  (`WorkPool.Current.Submit(JobClass.Build, ..., "TracedStages")`) instead of a `RunLowered` thread; `WaitForMaking` and
  `Release` wait on the same task as before, which completes when the pool refuses the job too. A test
  (`TracedReverbPoolTests.TheReverbStagesBuilderIsABuildJobOnThePool`) holds it to a Build job and no own thread. Wire hash
  and door fingerprint do not move.
- **Stage 2, significance and budgets.** Parts 2 and 3. Done when a crowded street holds placement at its rate by
  tracing quiet sources less often, logged. The engines shed too (decision 5): over budget, the least significant
  synthesised engines go to their tables, never one within 6 dB of the loudest at the ear and never the player's own car,
  and come back when the street is under budget again. It is behind a lab switch and a game command so Cody can
  hear it in game against synthesis always.
  *Stage 2, significance as built.* Each source's significance is its level at the ear from the one rank the
  binaural pool and the provider's orderings already use: `VoiceManager.HeardLevel` over the emitter's own numbers,
  the render's headroom gain removed, with no path occlusion (the provider's `HeardHere`). `VoiceManager.HeardAtEar`
  is that rank for a placed `SpatialEmitter`; `AudioWorld` writes it to `AudioSource.Significance` as each source is
  placed, and the provider keeps its own `ActiveSound.Heard` from the same formula. No second ranking and no screen
  size. Test (`ProviderOneRankTests.The_significance_is_the_one_rank`): the helper equals `VoiceManager.Audibility`
  and the provider's `HeardHere` for a machine with headroom at 2, 15 and 80 m.
  *Stage 2, budgets as built.* `StageBudgets` (in `OpenFPS.Audio.Core`, on `AudioWorldOptions.StageBudgets`, off by
  default) gives each tracing system a share of a placement pass: paths 0.50, echoes 0.06, late field 0.10, reverb
  0.15. A share is busy core-seconds per second of placement (1.0 = one core busy through the pass), because the
  provider updates about four times per placement pass; the first attempt in milliseconds per provider pass never
  engaged (levels stayed 0) and was replaced after measuring. The provider measures each system's busy seconds from
  its own stats every 2 s over the wall time, moves a level up when over its share by more than 5 % and down when
  under 40 % of it (hysteresis). Paths are slowed by significance: each level brings in sources 3 dB further under
  the loudest path source (15, 12, 9, 6 dB under) and doubles every band already under, up to 16x, asking at most
  every `base update rate * stride` frames (`AudioWorld` path loop); quiet sources are skipped first and never the
  loudest. Echoes drop the quietest rigs (one a level, `ChooseEchoSources` keeps loudest first); the late field
  drops the quietest two candidates a level (`LateCandidates` is loudest first); the traced reverb doubles its
  refresh per level (`TracedReverb.RefreshScale`, inherited by rooms and cabins). One `Stage budgets` log line every
  2 s carries each cost against its share, levels, slowed sources by stride, requests skipped, the interval between
  successive path requests a source, echoes traced, late candidates and reverb scale. `StageBudgetTests` covers
  off-is-identity, quietest-first slowing, each system's shedding and return, the hysteresis band and path refresh
  counting. Nothing here changes placement: paths still ask base rates with budgets off, and placement passes are
  never slowed.
  *Stage 2, engines as built.* The engine render pool has a share too: 40 % of its workers busy (StageBudgets'
  `EnginesShare`). Over 105 % of that share the budget tables two more engines (one when only a little over); under
  40 % it brings one back. The candidates are the engines and machines the far/quiet rule leaves in full, never the
  player's own car (an engine whose `EngineVoiceState.Interior` is set stays `Full`, as the synth already renders
  it), and only when `Mix.ReducedFarEngines` and `Mix.FarEngineTables` are on, since this uses the existing
  `EngineDetail.Reduced` table path and its crossfade. An untabled engine must be at least 9 dB under the loudest at
  the ear to enter the budget; a tabled one returns as soon as it is within 6 dB (`QuietSpare`, the quiet rule's
  floor), so a car crossing that line does not go to its table and back every second. A tabled engine also keeps a
  3 dB place in the quietest-first order, so two engines at the edge do not swap tables. The target is clamped to
  the number of eligible engines and `Stage budgets` logs the engines actually tabled against that target;
  `DetailBase` keeps what the far/quiet rule chose before the budget so an engine returning to full does not stick
  in the far rule's 12 dB hysteresis, and each budget hand-over logs `Engine budget: ... to its table` / `back to
  full` (only when the detail actually changes to full). Tests
  (`StageBudgetTests.The_engine_budget_sheds_only_quiet_engines_never_loud_or_own_car`, plus the existing
  `EngineDetailTests` hand-over tests) cover the 6 dB floor, the 6-9 dB entry band, own car, quietest-first order,
  return on budget off and without tables.
  *Stage 2, the switch as built.* All of stage 2 is behind one lever, off by default: `AudioWorldOptions.StageBudgets`
  (`StageBudgets.On`). In the game `/budgets on` and `/budgets off` turn it on and off live, and plain `/budgets`
  says which and what each system last cost against its share and how many engines are tabled
  (`AudioEngineFacade.StageBudgetsStatus`); in the lab
  `--busy-street ... budgets=on` and `--city-load ... budgets=on` set the same lever (`AudioEngineFacade.SetStageBudgets`).
  With it off every helper is the identity, `TracedReverb.RefreshScale` is 1, the engine detail path is the existing
  far/quiet rule alone and no budget log is written.
  *Stage 2, done.* Release lab under 12 CPUs with taskset, runs interleaved. **Busy street** (`--busy-street ...
  sec=40 warm=15 graphics=cpu hour=12 info`), three clean runs each after discarding disturbed runs (stalls or
  starves): process cores fell 7.43 to 6.87 median (WorkPool 5.81 to 5.36, all 7.414-7.545 to 6.851-7.055), the
  acoustic worker 0.89 to 0.49 cores (answer age 21-24 to 8 ms, more but shorter runs 2509-2797 to 3762-3840),
  echoes 0.08 to 0.07, reverb traces 167-169 to 96-97; placement worst pass per run 31/37/42 to 31/32/33 ms and
  worst gap 31/38/43 to 31/33/34 ms, with per-window worst pass medians 17.5-20 ms off and 17-20.5 ms on, mixer
  average 39-40 % both, no starves or stalls. On, paths settle at level 4: 51-55 sources slowed (35-46 of them x16,
  5-9 x8, 3-4 x4, 2-4 x2), 841-874 path requests skipped per 2 s, each source's path request interval averaging
  0.44-0.64 s and reaching 3-4.8 s (last line 0.44 s/3.2 s), costing 0.46-0.49 of 0.50. Echoes settle level 4 (2 of
  6 rigs) at 0.07-0.08 of 0.06, over the share because ray tracing is the floor; the late field level 1-2 (12-14
  sources) costs 0.08-0.09 of 0.10; reverb level 1 (refresh x2) costs 0.09-0.10 of 0.15; engines busy 44-48 % of
  40 % with 0 tabled of target 1 at the end (the far/quiet rule already had 49 of 50 reduced; only two transient
  hand-overs, step_van and diesel_truck). **City login** (`--city-load ... sec=20 prerun=20 repeat=1 warm=1`, spot
  `/tp -14.2 157.1 0.1` Brandt Court stairwell, floor 0), three clean runs each (stalls/starves/high steady pass
  discarded): steady worst pass 17/16/16 ms off against 15/11/19 ms on, steady mixer at most 31/30/31 against
  27/25/27 %, worst startup placement pass 27/22/33 against 25/36/30 ms, position held 40-52 against 55-83 ms, no
  starves. On, paths are over at max level 0.66-0.72 of 0.50 (52 sources slowed, mostly x16, ~1220 skipped per 2 s,
  refresh mean ~0.40 s and max 2.7-3.0 s); echoes are over at max level 0.31-0.32 of 0.06 (2 of 6 rigs, ray floor);
  late field is 0.00 of 0.10 (one source); reverb is level 3 (refresh x4) at 0.11-0.13 of 0.15; engines are 54-55 %
  of 40 % with 5 tabled of target 7 at the last line and 24 table hand-overs over the 20 s load. The lab builds no
  engine tables (0 ready), so tabled engines ran reduced detail/cycle cache there; in game the kept tables are
  ready. `/budgets on|off` switches the lot live, off by default. Wire hash d66ff904e3cb and door fingerprint
  90de782fe5a3 do not move.
  *Stage 2, on in the game (2026-12-15).* Cody played with `/budgets on` and heard nothing lost ("sound good from what
  I can tell"), noting that the busy street is where it is hardest to judge, since what it sheds there is far cars
  under the near ones. Both game heads now turn it on when they build the audio facade (`ClientRunner` and the GTK
  client's `Program`); `/budgets off` turns it off for the session. The lab (`budgets=on`) and the tests keep it off,
  so every stored stream and render is as before.
- **Stage 3, the bake.** The tail first (the listener only, smallest, easiest to check), then the routes, then the
  pairs if stage 0 allows. Each behind a lab switch and a game command (like `/enginedetail`) so Cody can hear
  baked and live side by side before it becomes the default. This is the one stage that changes what is heard: by
  how much, at which `/tp` spots, is part of each step's report.
- **Stage 4, the headroom.** Part 5's list, priced, for Cody (see "Stage 4, the headroom, priced (2026-12-16)" below).
  The city login's steady worst pass read 5 ms higher on the branch than on main. Measured with the one-offs
  breakdown in `--city-load` (three interleaved runs each): it is the same first AR-15 shot on both sides (reflections
  6-10 ms, path 2-3 ms, 11-24 ms in all), and registering finished renders is 9 renders in under 1 ms, so nothing on
  the pool is waited for. The cost of that first shot was first-call compilation, fixed 2026-12-13 by the map
  arrival's warm-up (changes.md: the first one-off of a login no longer compiles the placement pipeline).

Stage 0 runs beside nothing that measures. Stages 1 and 3 touch different files and may run side by side; stage 2
follows stage 1.

## Stage 0, measured 2026-12-13

On the city, local main 4910b427, the lab on cores 12-23 with both test locks held. Two instruments:
`--bake-tail` (the tail) and `--bake-pairs` (routes, barriers, the late field), in OpenFPS.AudioLab/Spikes. The
tail's lab hooks in TracedReverb (a manual trace at a chosen point, its rays and threads) leave the game's path as it
was. Spots are /tp x east, y north, z height.

### Where the time goes

Cores (CPU seconds a second) over 40 s after 15 s of warming, by thread group:

| group | street, pictures' CPU side only | street, day pictures | street, night pictures |
|---|---|---|---|
| engines (EngineRender) | 3.67 | 4.09 | 4.57 |
| acoustic worker | 0.97 | 1.02 | 0.97 |
| engine tables | 0.89 | 0.90 | 0.88 |
| thread pool | 0.35 | 0.54 | 0.48 |
| FMOD mixer | 0.38 | 0.46 | 0.55 |
| TracedReverb | 0.33 | 0.41 | 0.46 |
| AudioUpdate (placement) | 0.32 | 0.38 | 0.42 |
| audio engine thread | 0.23 | 0.28 | 0.33 |
| TailWorker | 0.21 | 0.29 | 0.37 |
| LateField | 0.13 | 0.16 | 0.18 |
| TracedEchoes | 0.06 | 0.07 | 0.08 |
| pictures (render, driver, Filament) | 0.08 | 0.89 | 1.56 |
| all | 7.76 | 9.66 | 11.08 |

The game loop's work averages 0.45 / 0.62 / 0.85 ms (worst 11 / 22 / 34 ms). Sampled, the street's traced run says:
TracedReverb spends 58 % of its thread reading its answer back (an impulse through a private convolution), not
tracing; LateField 73 %. The acoustic worker's time is early reflections 53 %, the Steam Audio run 37 %, barriers
20 %; the thread pool's is the snapshot's unindexed bodies 18 %, occlusion rays 12 %, engine echo faces 10 %.

A city login: the scene's acoustic bake takes 429 ms, the mixer peaks at 32-34 %, the worst placement pass is 50 ms
in the first second (29 ms of it starting emitters) and 16-21 ms from 10 s on. The traced login had 14 starved
blocks, the clean one none.

What depends only on fixed geometry: the tail (TracedReverb, 0.33-0.46 cores) and the late field (0.13-0.18), less
the doors; the routes' graph; and of the worker's barriers and direct path, the clear lines, which are its cheap
part. That is about half a core of the street's eight to eleven, and two thirds of that half is the read-back.
The engines are four cores and the pictures up to one and a half. So the bake saves little time by itself; what it
buys is a steadier tail and late field at a fixed cost, and the cores it frees are small beside the read-back fix
and decision 5's engine tables.

### The ground to bake

Standable floor, from the geometry (a ray down every metre): 1.07 km2, of which 107,497 m2 (10 %) is in the 504
rooms and the rest out of doors; 237 of the 741 regions are open-air places. The tail's standing spots, by the
game's own StandingSpots: 265,424 at 2 m, 66,809 at 4 m, 16,634 at 8 m, about 9 % of them indoors. Floors reach 11
in the tallest tower.

### The tail

- Two live traces at one point agree on level and clarity (C80, C50) to the JND everywhere. They do not agree on
  decay time or late direction: indoors T20 is within 5 % for 70 % of trace pairs, late direction within 20 degrees
  for 48-60 %. SmoothTail's average is no steadier (T20 53 %). No bake can beat that floor, so for decay and late
  direction the bar is the live-live spread, not the standard's JND (Cody, 2026-12-13: no worse than live).
- Baked against live, 348 off-grid points, inside the JND at 1 kHz, blended only between grid points in the same
  place (the floor within 2 m and a clear line between them; without that test indoor level falls from 83 % to 70 %):

  | group | live-live (level / EDT / T20 / C80) | 2 m | 4 m | 8 m |
  |---|---|---|---|---|
  | indoor (120) | 100 / 84 / 70 / 99 % | 87 / 60 / 51 / 86 % | 83 / 40 / 46 / 73 % | 78 / 37 / 47 / 67 % |
  | upper floors (60) | 100 / 100 / 83 / 97 % | 93 / 90 / 73 / 75 % | 88 / 82 / 60 / 62 % | 90 / 82 / 55 / 53 % |
  | hard (48) | 100 / 75 / 69 / 98 % | 67 / 25 / 42 / 73 % | 58 / 10 / 38 / 54 % | 64 / 16 / 38 / 49 % |

  The indoor median error at 4 m is 0.3 dB in level, 0.5 dB in C80 and about 7 % in decay. The worst points are
  against hard walls where the decay is 0.08-0.10 s, so 5 % is 5 ms: /tp -264.9 -12.9 0.1, /tp -264.9 -108.1 0.1,
  and indoors /tp 200.6 82.1 6.9 (C80 20 dB off at 4 kHz) and /tp -35.6 44.4 5.6 (EDT 1.16 s against 0.66 s).
- Out of doors, 111 of 120 points have the 1 kHz tail 45 dB or more below the impulse: nothing to bake there but a
  level, and a threshold can stop tracing it too (stage 2).
- What a point holds, float16 and Brotli: the 9-channel response 245 KB (65 GB for the city at 2 m: out), the energy
  field per band and 10 ms bin 4.7 KB, the figures per band 0.3 KB. 10 ms bins break EDT on short decays (90 % in
  JND to 3 %), so the field needs fine bins in its first 100 ms.
- Time: 24-29 traces a second on 12 cores; the city at 2 / 4 / 8 m in 3.1 h / 46 min / 12 min. Four times the
  rays costs three times as long and gains nothing: the bake's error is the place, not the tracer's noise.
- Reach: level settles with the geometry within 25 m of the point, decay time within 100 m; late direction never
  settles. A cell's hash covers the geometry within 100 m (11 points measured; the shape is the finding).

### Routes, barriers and the late field

- Routes: the opening graph builds in 43 ms for the whole city (12 ms tile by tile with nothing changed), is 105 KB,
  repeats bit for bit, and a route query takes 28 us. Nothing to gain by baking it per pair. A door is a switch of 52
  bytes per door opening; the rooms' absorption is recomputed from the switches. A route's reach is its length, up to
  17 times the straight distance (p90 4.4).
- Barriers and the direct answer repeat bit for bit. A clear line costs 0.8 us live; the cost is in the minority
  under cover or near walls (0.3-1.3 ms). A baked grid holds the clear lines (98-100 % within 1 dB at 4-8 m) and not
  the hard ones (under cover 33-78 %, against walls 11-33 %, doorways 0 %). The bake would save time only where it
  is right, which is where the live answer is already cheap.
- Early reflections, 363 us median a pair (p90 1.3 ms), are a third of the worker; they repeat bit for bit but were
  not tried baked.
- The late field costs about 10 ms a source, ten times everything else for a pair. Two live traces in a room agree
  to 0.08 dB median (0.46 dB at most). Baked per room with a 4 m listener grid and an 8 m source grid, 201 pairs:
  80 % within 1 dB, median 0.49 dB, worst 3.3 dB (8 m listener grid 77 %, worst 4.3 dB). The blended direction is
  about 40 degrees off: bake the ratio, keep the direction live. Corridors and stairwells get no 8 m source point and
  stay live. In the open the field's reference gathers nothing, so it gives no answer and the game plays the
  enclosure stand-in; out there there is nothing to bake. Rooms only: 6,700 listeners, 15 MB within 100 m, about an
  hour on 10 cores, and fewer than that since the field answers only for sources in the listener's own place.

### What stage 3 builds

1. The tail: 2 m in rooms and at hard places, 8 m out of doors where the tail is not quiet, about 41,000 traces,
   half an hour on 12 cores, 13 MB as figures with early bins or about 190 MB as the energy field. Cells of 64 m
   keyed by the geometry within 100 m. The same-place blend. The game's 8192 rays.
2. The late field's ratio per room: 4 m listener grid, 8 m source grid, never a zero blended with a non-zero,
   direction live; corridors, stairwells and unbaked cells live. Not built: the ratio and direction come from one
   trace, and no direction short of tracing met the bar (Cody 2026-12-16, "Stage 3, step 2: the late field, measured").
3. Not built: the routes (live is already cheap), barriers and the direct answer (the bake is right only where live
   is cheap), early reflections (they stay live, paced by significance in stage 2).

Found on the way, not part of the bake: TracedReverb and LateField spend more time reading their answer out of
Steam Audio than tracing it (58 % and 73 % of their threads; 63-120 ms a read against 11-68 ms a trace). The game
does that four times a second; reading back only what is used is a stage 1 job.

## Stage 3, step 1: the stored form, measured and built 2026-12-13

On branch `bake-tail` from main `2ee20bb72`, the lab on cores 12-23 with the test locks held, stage 0's 348
off-grid points. Two forms were measured; the second is the one built.

**(a) Steam Audio's own baked reflections.** Probes at the stage 0 grid (2 m in rooms and at hard places, 8 m out
of doors), order 2 or order 1, 10 ms bins. A probe holds 21,610 bytes at order 2 and 9,610 at order 1 before
Brotli; the serialized probe batch compresses to 10,517 and 4,680 bytes a probe. On the city's 45,291 probes that
is 476 MB at order 2 and 212 MB at order 1. Inside the JND at 1 kHz (level / EDT / T20 / C80 %), against live:

| setting | indoor | upper floors | hard |
|---|---|---|---|
| order 2, 2 m | 89 / 53 / 54 / 80 | 88 / 75 / 58 / 57 | 60 / 33 / 38 / 69 |
| order 1, 2 m | 87 / 51 / 52 / 81 | 88 / 75 / 63 / 53 | 65 / 38 / 38 / 69 |

Stage 0's live-live floor is indoor 100 / 84 / 70 / 99, upper 100 / 100 / 83 / 97, hard 100 / 75 / 69 / 98. Order 1
holds level and clarity about as well as order 2, costs half the bytes, and fits the 300 MB stop, so it is the
form. Hard places stay at 2 m. The 4 m-room and shorter-duration settings were not needed and not measured.

**(b) The game's 9-band cross-energy field** was measured and rejected: 5,557 bytes a point, 228 MB, but indoors
C80 at 250 Hz was inside the JND at 11 % of points and upper floors' EDT at 0-10 %, far below stage 0's 2 m
figures; the field is filtered energy and the reconstruction filters the decay a second time.

**As built.** `mode=make` baked the city in 270 cells of 64 m in 2.9 min on 12 cores: 45,291 probes (24,636 in
rooms, 4,903 on upper floors, 15,752 out of doors), 214.8 MB of files after Brotli. A cell file holds a small
header (format version, key, cell, rate, order, duration, probe count) and Steam Audio's serialized probe batch,
Brotli'd. The reader loads a cell and its eight neighbours as Build jobs, checks the key of the geometry within
100 m, calls `iplProbeBatchCommit`, and the tracer adds and removes the batches with `iplSimulatorAddProbeBatch` /
`iplSimulatorRemoveProbeBatch` and commits before the next run. A missing, stale or other-rate cell answers live.
The bake is off by default: `OPENFPS_TAIL_BAKE` names the folder and `/bakedtail on | off` switches it.

The game's reader on stage 0's 348 off-grid points, against live on the same points (262 cells loaded, 30 cells
with no probes, 348 answered): inside the JND at 1 kHz, level / EDT / T20 / C80 were indoor 83 / 47 / 58 / 76,
upper floors 93 / 82 / 62 / 67, hard places 67 / 35 / 44 / 67, all points 73 / 51 / 54 / 68. Stage 0's live-live
floor at 2 m was indoor 87 / 60 / 51 / 86, upper 93 / 90 / 73 / 75, hard 67 / 25 / 42 / 73; the bake holds about
as well as the 2 m grid did. The outdoor points that have no quiet tail are poor (11 % level at 1 kHz in the ten
or so of them); outdoors the bar is the quiet tail, and those 8 m points were 59 / 51 / 55 / 65. The ten worst
were a hard wall's EDT 0.33 against 0.09 s, upper floors' C80 20 dB out, and outdoor decay; all twenty printed
spots are standing spots (`StandingSpots.In`). The direct read of the simulator result was checked again while
this was measured: max difference from convolution 3.8e-7 of the omni peak, so the first read's emptiness was
the lab's first trace at (0, 50, 0) claiming the check with an empty response, not a code change.

In the busy-street lab, three interleaved runs each under both test locks (`--busy-street sec=40 warm=15
graphics=cpu hour=12`): with the bake off all cores were 8.758 / 8.899 / 8.825 (median 8.825), TracedReverb
0.176 / 0.185 / 0.180 (median 0.180), TailWorker 0.272 / 0.282 / 0.299 (median 0.282), FMOD mixer 0.449 / 0.468 /
0.457; with the bake on, 9 cells loaded in 9 loads and 0 stale, and 167-168 of 170 listener traces answered (98%),
all cores 8.866 / 8.854 / 8.824 (median 8.854), TracedReverb 0.186 / 0.186 / 0.186 (median 0.186), TailWorker
0.276 / 0.285 / 0.290 (median 0.285), FMOD mixer 0.459 / 0.466 / 0.474. SetGeometry now moves the cell version only
when the geometry changes, so the listener moving no longer sends the nine cells back to disk on every update;
before that every update reloaded them.

The bake answered 98% of the listener traces and the cores did not fall. The last trace on the bake took 24.4 /
26.3 / 25.8 ms in the simulator, 35.8 / 41.4 / 46.9 ms to read back and build the late parts, of which SmoothTail
was 27.5 / 30.9 / 38.9 ms; live it was 22.6 / 21.0 / 23.2 ms in the simulator, 33.3 / 34.1 / 34.5 ms to read back
and build, SmoothTail 26.8 / 24.8 / 26.8 ms. The simulator's baked lookup was not cheaper than the live trace at
this spot, and the read-back and SmoothTail, most of TracedReverb's cost, are unchanged by the bake. The bake is
off by default and not yet heard.

**As built (2026-12-15, branch `reverb-readback`).** The traced reverb's build step was timed with
`--reverb-build reps=60 rays=8192`, 60 runs after a warm-up, interleaved against `4f2176a2b` at the same simulation
speed (about 186 ms a trace). Median milliseconds before / after: ReadBack (all) 5.029 / 2.678, SmoothTail.Add 4.972 /
4.631, BuildDirectional 5.628 / 2.871, BuildDiffuseLate 5.111 / 3.351, BuildLate 0.886 / 0.430, SmoothTail (all)
16.796 / 11.313, the read-back plus SmoothTail 21.885 / 14.004. LateField's ReadBack was 4.251 / 3.119 ms and its
PublishAnswers 4.818 / 3.682 ms (rest 0.563 / 0.562). The trace step allocates 7,328 / 120 bytes. The cuts: the
read-back inverts the first-order channels only through the directional window and the higher channels only from
the late window, taking the skipped covariance from the spectra; the directional build reuses the energy it summed
for the cut and transforms through `Fft`'s reference loads and stores with the same butterfly arithmetic; the
tail's all-zero leading partitions are cleared rather than transformed; SmoothTail keeps its smoothed bands, fade,
direction and segment tables and shapes with the same vector arithmetic, and `EarlyCopies`, `LastCopies` and
`FillLateShares` reuse kept buffers. `ReverbBuildHashTests` hashes are unchanged, the three replays pass unchanged,
and no stream or render was regenerated.
## Stage 3, step 2: the late field, measured 2026-12-16

On branch `bake-field` from main `67fe258f1`, the Release lab on cores 12-23 with both test locks:
stage 0's room pairs (seed 1, listeners from the city's halls and small rooms: 201 scored pairs from
61 listeners; 160 sampled pairs left out when the 4 m listener or 8 m source grid had no standable
same-place corner), the game's LateField at 4096 rays and 48 bounces, listener grid 4 m, source grid
8 m, blended bilinearly only among corners of the same place and floor and never mixing a zero ratio
with a non-zero (`--bake-field mode=direction`).

Two live traces at the same pair agree: ratio 100 % within 1 dB (median 0.12 dB, worst 1.07);
late direction median 22.65 degrees, p90 48.52, worst 118.88; directivity |I|/E difference median
0.01, p90 0.04, worst 0.10 (live |I|/E median 0.07, p90 0.13, worst 0.24). The baked ratio
reproduces stage 0: 78 % within 1 dB, median 0.52 dB, worst 3.30 dB. The blended directivity's
error against live is 0.02 median, 0.06 p90, 0.14 worst, within the live-live difference for 35 % of
pairs: about twice the live-live spread.

Direction choices, against the first live trace:

- (a) the baked direction and directivity blended from the grid: 45.1 degrees median, 81.9 p90, 132.4
  worst; within the live-live spread on 21 % of pairs (159 wrong). The wrong pairs' baked directivity
  has median 0.09, p90 0.12, worst 0.22 (live 0.08, 0.13, 0.24). Costs no trace; the blend is under
  0.01 us a pair. Energy-weighted, ratio-weighted and ratio*directivity-weighted blends and the
  nearest corner alone leave 42.8 to 52.9 degrees median and 17 to 21 % within.
- (b) a direction that costs no trace: the straight line to the source, weighted by the baked
  directivity: 112.8 degrees median, 149.2 p90, within the live-live spread on 4 %; the wrong pairs'
  directivity median 0.09, p90 0.12, worst 0.22. The opposite (arrival) direction is 67.2 degrees
  median, 8 % within. The opening graph's route query refuses a same-place pair in 1.83 us median
  (stage 0's 28 us is across places); inside a room it has no route to give a direction.
- (c) live only where the baked directivity is high enough that direction is heard: at a threshold of
  0.075 on the baked directivity, 73 % of pairs are traced live and no untraced pair has live
  |I|/E at or above 0.15; at 0.08, 59 % are traced and a pair with live |I|/E 0.18 is left untraced
  with its direction 129 degrees off. A threshold on the largest grid-corner directivity is no
  better: 0.10 traces 89 % and misses nothing at live |I|/E at least 0.15, while 0.12 traces 63 % and
  leaves a live |I|/E 0.18 pair 129 degrees off. To keep every pair with live |I|/E at least 0.15
  exact takes tracing 73 to 89 % of pairs live, saving at most 27 % of a single source's traces (a
  Release trace measured 26 ms for one source and the reference, 61 ms for four, 73 ms for eight,
  129 ms for sixteen; two traces a pair split over sources 27.7 ms median). In a room with several
  wanted sources the trace runs unless every one is under the threshold, so the saving falls to
  almost nothing. At the 3 % of pairs a high threshold would trace, untraced pairs with live
  |I|/E 0.20 are left 129 degrees off, heard beyond the bar.
- (d) other directions: the listener's own late direction from its existing tail trace, 51.5 degrees
  median and 17 % within; early reflections (363 us a pair), 99.6 and 80.4 degrees median; a 4 m
  source grid and a 2 m listener grid in separate 60-pair runs, 48.1 and 43.9 degrees median.

No choice meets the bar (ratio as stage 0 holds; direction and directivity no worse than two live
traces at the same point) and still saves time: the best zero-trace direction is twice the
live-live spread, the directional energy vector error is 0.05 median against live-live 0.04 (p90
0.13 against 0.07), and choice (c) reaches the bar only by tracing 73 to 89 % of pairs live, which
in a room with several wanted sources rarely skips the trace. Lowering the threshold to trace 3 % of
pairs leaves heard pairs wrong by more than 100 degrees. The task stops here and asks Cody rather
than building the bake.

Cody chose on 2026-12-16 to keep the late field live and close this step: the whole trace costs at most about a third
of a core, only indoors with several sources in the room, and every cheap direction is heard wrong somewhere. The
`--bake-field mode=direction` lab command stays as the instrument behind these numbers; nothing in the game changed.

## Stage 4, the headroom, priced (2026-12-16)

On branch `headroom` from main `3a750459a`, Release lab on cores 12-23 (12-core) and cores 16-23 (8-core), both
test locks held: `--busy-street sec=40 warm=15 graphics=cpu hour=12 info`, budgets on as in the game unless stated.
Runs alternated baseline and one change; a run with a starve, a late Mix job or an acoustic answer over 1 s that
its pair did not share was discarded (12-b4-base1: 915 starves, 9 late Mix, acoustic 5.4 s, placement 303 ms; many
8-core runs with unshared late Mix jobs; the dry weather runs below). Alternating 12-core baselines still ranged
7.03-7.59 cores, so deltas below are paired and anything smaller than that drift is called bounded, not precise.

### The baseline and the edge

Three fresh baseline runs each (12-core / 8-core ranges):

| cores | process | WorkPool | mixer % avg/peak | placement mean/worst ms | starves | late Mix | garbage MB/s | over-share lines |
|---|---|---|---|---|---|---|---|---|
| 12 | 7.385-7.474 | 5.749-5.802 | 41-42 / 44-46 | 7.53-7.79 / 23.0-26.8 | 0 | 0 | 34.2-39.1 | 20 |
| 8 | 6.559-6.625 | 4.810-4.832 | 45-46 / 47-49 | 8.06-8.16 / 25.6-41.1 | 185-277 | 0 | 46.8-47.9 | 20 |

Thread groups on 12 cores (cores, range of three): WorkPool 5.749-5.802; FMOD mixer 0.413-0.422; AudioUpdate
0.357-0.363; AudioEngineThread 0.250-0.254; .NET TP Worker 0.164-0.209; TailWorker 0.145-0.151; dotnet 0.100-0.102;
Pictures 0.092-0.095; server 0.069-0.073; .NET Tiered Comp 0.018-0.019; EngineRenderTick 0.011-0.012;
EngineRenderListener 0.002-0.003; .NET Timer 0.000. The acoustic worker (a WorkPool job) was 0.44-0.46 cores, its
oldest answer 48-58 ms; late field 0.08-0.09, traced echoes 0.08. On 8 cores: WorkPool 4.810-4.832; mixer
0.453-0.460; AudioUpdate 0.348-0.357; TailWorker 0.238-0.242; AudioEngineThread 0.232-0.240; TP Worker 0.155-0.206;
dotnet 0.097-0.098; Pictures 0.082-0.085; server 0.076-0.078; Tiered Comp 0.024-0.025; EngineRenderTick 0.005-0.006;
Listener 0.002; Timer 0.000; acoustic worker 0.36-0.37 cores with oldest answer 880-1354 ms; late field 0.05-0.06;
traced echoes 0.03. Engines were over their 40 % share in all 20 over-share lines per run on both machines; echoes
were over in 19 of 20 on 12 cores (2 of 6 rigs) and 0 on 8 cores (5-6 rigs); paths 0-1, late field 0-1, reverb 0-3.
On 12 cores budgets
settled at paths level 4 (51-55 slowed sources, about 840 skipped per 2 s, 0.45/0.50), echoes level 4 (2/6 rigs,
0.08/0.06), late field level 1 (14 sources, 0.08/0.10), reverb level 1 (refresh x2, 0.09/0.15), engines 47-48 % of
40 % with 0-1 tabled. On 8 cores paths level 2 (40 slowed, about 570 skipped, 0.39/0.50), echoes level 0, late
field level 0 (16 sources), reverb level 0, engines 75-79 % of 40 % with 0-1 tabled.

The placement target is one 60 Hz period, 17 ms. No kept run after warming had a placement stall warning; the
worst passes were brief outliers over the mean, and the edge was found by starves, not placement. On 12 cores the
edge was probed by synthesising more cars: `extra-cars=10 engine-voices=45` (51 cars: 45 synthesized, 6 borrowed)
gave 8.687 cores, WorkPool 6.919, mixer 47/58 %, placement 9.24/32.1 ms, 0 late Mix, acoustic 481 ms, and 28
starves (0.70/s); `engine-voices=60` (51 synthesized) gave 9.224 cores, WorkPool 7.334, mixer 46/49 %, placement
9.31/32.8 ms, 0 late Mix, acoustic 501 ms, 10 starves (0.25/s). The headroom is about 1.2 cores over the baseline
(WorkPool about +1.1 of its 8 workers; the pool reaches 6.9-7.3 of 8 at the edge), with mixer average 4-5 points
higher and peak 49-58 %. On 8 cores the baseline is already past the edge: WorkPool 4.81-4.83 of 5 workers busy,
185-277 starves in 40 s (4.6-6.9/s), and acoustic answers up to 1.35 s; headroom is 0.

### 1. Higher orders of reflection

**What changes.** One-off sounds search two or more bounces on a worker up to `EarlyReflections.MaxOrder` (3), with
first-order copies planned separately by `RoomEchoes`; impulses (`Knock`, decay at most 1 s) also follow flutter
up to order 16 and 24 arrivals. Sustained sources use `TracedEchoes` at ambisonic order 1 (4 channels), up to six
sources, refreshed every 125 ms; higher orders add channels and finer direction, not more rays. (An earlier
order-2 echo lab on Main Street judged higher-order sustained echoes inaudible; the measurement below is CPU.)

**Cost and scaling (measured for orders 1-3).** Headless `--traced-echoes`, six sources: order 1/2/3 traces took
16/29/33 ms first, 19/35/29 ms mean over ten; one rig's mix was 1.3 / 2.6 / 4.0 % of one core (4/9/16 channels;
median 277/555/862 us a block, 99th 372/912/1470 us). On the busy street (`echo-order=2` and `=3`):

| setting | 12 cores total | WorkPool | echo thread | mixer avg/peak | 8 cores total | WorkPool | echo thread | mixer avg/peak |
|---|---|---|---|---|---|---|---|---|
| order 2 | 7.668 (+0.187) | 5.923 (+0.138) | 0.15 vs 0.08 | 43/46 vs 42/45 | 6.565 (+0.048) | 4.843 (+0.008) | 0.06 vs 0.03 | 45/48 vs 44/46 |
| order 3 | 7.831 (+0.378) | 5.972 (+0.196) | 0.23 vs 0.08 | 43/46 vs 43/47 | 6.609 (+0.075) | 4.864 (+0.022) | 0.10 vs 0.03 | 45/47 vs 44/47 |

All four had 0 late Mix; the two 12-core runs had 0 starves (acoustic max 51-74 ms; placements 8.32/38.2 and
7.94/24.0 ms), the two 8-core runs shared the baseline starves (191 and 30) and reached acoustic max 956-958 ms.
Order 2 costs about +0.19 core (12) and +0.05 (8); order 3 +0.38 (12) and +0.08 (8); mixer
average rises ~1 point per order, within noise, while rig mix scales as the unit cost. On 8 cores baseline already
traces 5-6 sources at order 1; on 12 cores 2.

One-offs, measured on the box list at the busy-street ear (`--room-echoes ear=7,1.8,121 src=7,1.8,113`, 6753
solids): order 1 / 2 / 3 took 1.2 / 1.5 / 1.5 ms per sound, with flutter at order 3 4.6 ms (one arrival at that
spot); the game's triangle-world search in `OneOffSounds` is the 30-50 ms worker search recorded in
`docs/EFFICIENCY.md` stage 8. One-off rate on the busy street is 0.3/s (mostly horns, `Ring`, not impulses;
gunfire is `Knock` and already takes flutter), so 30-50 ms per event is ~0.01-0.02 core on average and
`--room-echoes` shows the box-list search at 1.2-1.5 ms. **Estimated:** orders 4 and up have no existing limit to
turn (raising `EarlyReflections.MaxOrder` is a library change): the upper-level search forms chains from the
strongest 8 mirrors per added order, so order 4 is up to 8x the order-3 chain search; at 0.3 events/s even 8 x
30-50 ms is about 0.07-0.12 core on the worker, with later arrival of the copies. Sustained order 4 would need a
finer ambisonic decode than order 3; from the 1.3 / 2.6 / 4.0 % rig curve it is about 5.7 % of one core per rig
(25 channels), estimated, about +0.03-0.04 core more than order 3 at two rigs from the rig mix alone (the measured
busy-street steps between orders 1 and 3 were larger: +0.19 per step on 12 cores and +0.04 on 8); what would measure
it is a lab order 4 run and a library channel allocation. **Changes what is heard: yes**, both one-off depth and sustained
order; Cody's ear needed.

### 2. More sources traced from where they are

**Late field.** `LateField` traces up to 16 sources from their places every 400 ms (4096 rays, 48 bounces,
order 1) for the per-source late ratio and direction; the provider drops the quietest candidates by significance
beyond that. Baseline had 14 sources on 12 cores and already 16 on 8. `late-share=1.0` raised 12 cores from 14 to
16: 7.528 cores (-0.059 paired, noise), WorkPool 5.830 (-0.030), mixer 42/48 vs 43/47 (-1), late field thread
0.10 vs 0.08, mean trace 45.1 vs 36.8 ms, 0 starves/late, placement 7.85/31.5 ms. On 8 cores it was already 16 and
moving the share changed nothing (6.521 vs 6.517, +0.004; mixer 44/45, late 0.06 vs 0.06). **Measured:** two extra
sources cost about 0.01 core (8 ms more trace time spread over 2.5 traces/s); per source about 0.006-0.01 core;
the 16-source trace costs 0.08-0.10 cores (12) / 0.05-0.06 (8). **Estimated:** raising the cap past 16 (a library
constant and array change in `LateField`) adds ~0.006-0.01 core per source (8 more: +0.05-0.08 cores 12,
+0.03-0.05 8); halving the 400 ms refresh (library `RefreshMs` and crossfade change) doubles the thread, roughly
+0.08-0.10 cores (12) / +0.05 (8) and halves answer age. Listener movement does not add work: the trace timer
and source count set the rate, rays from the listener are shared by all source slots, and movement changes the
answers, not the workload. **Changes what is heard: yes**, more or fresher late-field sources; Cody's ear.

**Direct-path survey.** Each playing source, engine, machine, horn and voiced-car owner asks the acoustic worker
for its path at a base rate of every frame within 15 m, every second frame from 15-50 m and every tenth frame past
50 m; the budget slows quiet sources by up to 16x and skips their requests. Baseline paths were 0.45/0.50 of a
pass at 51 slowed sources (x2 3, x4 5, x8 8, x16 35; 840 skipped per 2 s; refresh mean 414 ms, max 3.2 s) on 12
cores, and 0.39/0.50 at 40 slowed (x2 9, x4 31; 570 skipped; refresh mean 277 ms, max 5.8 s) on 8.
`paths-share=1.0` restored base rate for every source: 12 cores 7.859 (+0.287 paired; +0.46 against the fresh
median), WorkPool 6.146 (+0.309), mixer 43 unchanged, acoustic worker 0.45 to 0.88 cores (max answer 137 ms),
placement 7.93/55.1 ms, zero slowed, 0 starves/late; 8 cores 6.517 (-0.017 paired, within noise), WorkPool 4.840
(-0.002), mixer 43 vs 44 (-1), acoustic worker 0.35 to 0.53 cores (max 873 ms), placement 7.44/49.1 ms, zero
slowed, 0 late. **Measured:** allowing every slowed source and skipped request costs +0.47 acoustic-core over 51
slowed sources on 12 cores (about 0.006-0.01 core per slowed source), and +0.18 over 40 on 8 cores (about 0.004
each; the total was hidden by the saturated pool). **Estimated:** asking each source at twice the base rate is
not a switch (the loop's distance tiers and `paths-share` cap at 1.0); the worker cost is linear in path requests,
so twice base would be about 1.8 cores of paths on 12 (+0.8-0.9 over the full base rate) and 0.96 on 8 (+0.43-0.48),
before the 12-core pool runs out; what would measure it is a base-rate lever in the path loop (library/AudioWorld).
Listener movement does not change the base request rate (it is set by frame modulo and source distance), only
which geometry each request finds. **Changes what is heard: yes**, fewer stale or skipped paths; Cody's ear.

### 3. Echoes voiced for sustained sources where they are now not

**What changes.** Engines get up to two mirror-image echo copies each through `EngineReflections`
(`MaxEchoesPerEngine=2`), staged mean 21.6 on 12 cores and 14.1 on 8. Synthesized sources have no file to copy
(`PlaysCopies` is false for `IsSynth` and vehicles), so machines, trains, rain and siren get no copies; only the
loudest few sustained sources get a traced `TracedEchoes` rig (baseline 2 on 12 cores: an engine and the siren;
5-6 on 8 cores: engines and the siren; `ChooseEchoSources` keeps engines/machines/siren within a few dB of the
loudest, max 6 rigs, capped by `StageBudgets`). In the baseline voice census: 32 engines, 9 engine-distant
(borrowed), 1 engine intake, 20 machines, 5 rail voices, 16 rain, 1 siren; the non-engine sustained voices
(machine 20, rail 5, rain 16) have no mirror echoes and were not among the traced rigs.

**Cost and scaling (measured).** `engine-echoes=1` and `=0`:

| setting | 12 cores total | WorkPool | mixer avg/peak | staged copies | 8 cores total | WorkPool | mixer avg/peak | staged copies |
|---|---|---|---|---|---|---|---|---|
| 2 (0-copy pair) | 7.576 | 5.848 | 42/50 | 21.9 | 6.534 | 4.842 | 44/47 | 14.1 |
| 1 (own pairs) | 7.448 (-0.047) | 5.823 | 40/44 (-3) | 17.3 | 6.485 (-0.061) | 4.824 | 42/45 (-2) | 10.1 |
| 0 | 6.810 (-0.766) | 5.332 (-0.516) | 32/36 (-10) | 0 | 6.459 (-0.075) | 4.832 | 39/41 (-5) | 0 |

The 1-copy paired baselines were 7.495 (12 cores) and 6.546 (8 cores). The 0-copy run had 0 late Mix; the 12-core
run had 0 starves (placement 7.06/30.2 ms, acoustic 45 ms), the 8-core run shared the baseline starves (123 vs 183;
placement 7.23/22.3 ms, acoustic 879 ms). The 1-copy runs had 0 late Mix (92 starves on 8 cores, shared). Removing
all 21.9 copies on 12 cores saved 0.59-0.77 cores
(paired, ~0.027-0.035 per copy; WorkPool 0.024, FMOD mixer 0.10 including engine echoes 1.86 to 0.30 % of mixer,
binaural 13.49 to 9.82 %, fmodextra 15.19 to 11.61 %) and 10 mixer points (~0.46 point per copy); on 8 cores
removing 14.1 copies saved only 0.075-0.09 total cores (the WorkPool stays saturated at ~4.83) and 5 mixer points
(~0.35 point per copy). One copy costs ~0.03 core and ~0.5 mixer point on 12 cores, ~0.005-0.006 core total and
~0.35 mixer point on 8. **Estimated for sources now without them:** one mirror echo per machine (20), rail voice
(5) and rain (16) = 41 copies would cost 41 x 0.03 = ~1.1-1.4 cores and ~19 mixer points on 12 cores (mixer from
~42 to ~61 % average, peak above the 58 % edge), and ~0.20-0.25 cores total but ~14 mixer points on 8 cores (mixer
from ~46 to ~60 %, already starved); per 10 copies ~0.3 core and ~4.6 mixer points (12), ~0.06 core and ~3.5
mixer points (8). A cheaper alternative already in code is more traced echo rigs, covered above (`echoes-share=1.0`
took 12 cores from 2 to 5-6 rigs for +0.128 cores paired, echoes thread unchanged at 0.08, mixer unchanged; 8
cores already had 5-6 and changed by -0.04). Voicing synth sources needs provider/library work beyond the lab
(synth sources are not recorded files, and the engine echo slot path/mixer cap would need extending); what would
measure it is a lab switch on `EngineReflections`/provider covering `MachineState` voices. **Changes what is
heard: yes**; Cody's ear.

### 4. The budgets' own floors

With budgets off the street stops shedding: paths return to base rate, all 6 echo rigs trace, late field keeps 16
sources, reverb refresh stays x1, and no engine is tabled. On 12 cores `budgets=off` gave 7.838 cores, WorkPool
6.096, mixer 41/47 % (avg same, peak +4), placement 7.72/26.8 ms, acoustic worker 0.88 cores (max 162 ms), late field
0.10, traced echoes 0.08, 6 rigs/16 late sources, 0 starves/late, no `Stage budgets` lines; paired baseline was
7.238 (+0.600), fresh median 7.468 (+0.37), and the loss was almost all WorkPool (+0.444) and acoustic paths. On 8
cores the clean run `8-b2-budgetsoff2` (the same disturbance as clean baseline `8-b5-base2`: 121 vs 120 starves,
acoustic 1134 vs 1018 ms, 0 late Mix both) gave 6.664 cores vs 6.549 (+0.115), WorkPool 4.843 vs 4.854 (-0.011),
mixer 46/49 vs 44/47 (+2 avg/+2 peak), placement 8.35/37.5 vs 7.54/34.7 ms, acoustic worker 0.55 vs 0.35 cores,
late field 0.06, 0 late Mix, no over-share lines; even with budgets off the 8-core pool is still saturated and
starved. The ceiling of restoring every system's full rate is therefore about +0.45-0.60 cores (12 cores) and
about +0.1 core (8 cores, with +2 mixer points). **Changes what is heard: yes** (stale paths, suppressed echoes,
late sources and reverb return, tabled engines return to synthesis); this is the ceiling of what all items can
reach together, not a proposal for a default.

### 5. The environment work

**Crowds and footsteps.** Measured with `people=off`: the client normally listens to 358 bodies (420 NPCs, 140
moving, 130 within 200 m), producing 9907 other-body step events in 40 s (247.6/s; 2599 steps in the 15 s warm-up)
and staged mean Footsteps 3.0 (plus 0.5-0.7 copies). Turning them off cut 12-core cores from 7.273 to 6.993
(-0.280 paired; -0.48 against fresh median), WorkPool 5.741 to 5.663 (-0.078), AudioUpdate 0.349 to 0.292 (-0.057),
FMOD mixer 0.402 to 0.393 (-0.009), mixer average 41 to 40 % (-1 point), placement mean unchanged 7.43 ms; steps
went to 0; 0 starves/late. On 8 cores: 6.551 to 6.289 (-0.262), WorkPool 4.854 to 4.872 (+0.018), mixer 44 to 43 %
(-1), AudioUpdate 0.338 to 0.285 (-0.053), starves 122 to 71, steps 0. **Measured unit:** all 140 moving walkers
cost ~0.28-0.48 cores on 12 cores and ~0.26 on 8, or ~0.002-0.003 core per moving walker (about 1.8 steps/s each),
with ~0.007 mixer point per walker; per 1000 moving walkers estimated ~2.0-3.4 cores on 12 and ~1.9 on 8, about 7
mixer points; 500 walkers ~1.0-1.7 cores (12) / ~1.0 (8). The measured cost is already present in the baseline;
adding 1000 moving walkers is an estimated addition, and adding people changes what is heard (Cody's ear).

**Voices and speech.** The busy street delivered 0.3 audio events/s, **0.00 speech/s**; the lab's server tick does
not call `PedestrianSpeech.Update` (nor `CrowdSystem`), so no spoken line exists in these runs. `speech=off` changed
nothing measurable: 12 cores 7.259 vs paired 7.256 (+0.003), mixer 40/42 vs 41/45 (-1 avg, noise); 8 cores 6.527
vs 6.561 (-0.034), mixer 45/46 vs 43/45 (+2, noise); all within drift, 0 speech events. **Estimated where nothing
runs:** a spoken line is a `Hiss` non-impulse one-off with a recorded take; `OneOffSounds` takes no early echoes,
reflections, higher-order echo search or ground reflection for speech, so it adds one active binaural voice and its
path query, not a worker search; the recorded take's background render was not measured. Using the measured
engine-echo copy as a stand-in for one more simultaneous voice's mixer work: ~0.005 core (0.46 point) on 12 cores
and ~0.004 core (0.35 point) on 8; a line a second therefore costs roughly its share of an active voice, ~0.005
core on 12, and 10 lines/s ~0.05 core plus overlapping voices; 100 simultaneous voices ~0.5 core and ~46 mixer
points (12) / ~0.4 core and ~35 points (8), already past the mixer peak edge. A crowd of 140 walkers each speaking
once a minute (~2.3 lines/s) is ~0.01 core plus a handful of voices. What would measure it is the bench ticking
`PedestrianSpeech.Update` or a lab-only line-emitter; Cody's ear for any spoken line.

**More traffic.** Baseline: 41 cars on the map, 32 synthesized, 9 borrowed, 0 out of budget, 2 reflections per
engine; 24 machines voiced; 2 trains voiced. Adding 1 or 3 extra cars (`extra-cars=1`, `=3`) put them in the
borrowed pool (9 -> 10 -> 12 borrowed; still 32 synthesized, 0 out, 2 reflections/engine): 12 cores extra 1:
7.365 vs paired 7.329 (+0.036), mixer 41/44 vs 41/45 (avg same); extra 3: 7.410 vs 7.225 (+0.185), WorkPool 5.757
(+0.135), mixer 42/48 vs 41/43 (+1 avg); 8 cores extra 1: 6.581 vs 6.561 (+0.020), mixer 46/48 vs 43/45 (+3, noise);
extra 3: 6.583 vs 6.512 (+0.071), WorkPool 4.825, mixer 46/50 vs 44/47 (+2). All clean (0 late; starves shared with
the 8-core baseline; acoustic max 956-1392 ms 8, 44-50 ms 12). **Measured:** a borrowed car costs ~0.02-0.07 core
total (roughly 0.04) and 0-1 mixer point, so 3 extra cars ~0.1-0.18 cores (12) and ~0.07 cores (8); the borrowed
pool has room for only 3 more (cap 12 at baseline 9). **Estimated for a full synthesised car** (from the edge
probe, 13 more synthesized cars 32 -> 45, +1.22 cores and +5 mixer average points, 28 starves): ~0.09-0.10 core
and ~0.2-0.4 mixer point per car including its 2 echo copies, so 10 synthesized cars ~0.9-1.0 core (12) and
would consume the whole 12-core headroom; on 8 cores they add to an already starved pool. What would measure a
synthesized count is `engine-voices` raised past the borrowed cap (already used for the edge); Cody's ear for
more/less traffic.

**Weather.** Baseline rain 10 mm/h: 16 rain voices, 1-2 raindrops staged, late field 14-16 sources (most of them rain)
costing 0.08-0.09 cores on 12, 0.05-0.06 on 8. `rain=50`: 12 cores 7.158 vs paired 7.256 (-0.098, within drift),
8 cores 6.557 vs the clean baseline range 6.511-6.561 (+0.00-0.05; the b4 baselines carried 133-138 late Mix jobs
and were discarded), mixer 40/45 vs 41/45 (12) and 44/46 vs 44/45 (8), staged Rain still 16.0, RainDrop 1.2-1.6,
final late field 12 vs 14 on 12; 0 late Mix both, 12-core 0 starves (8-core 175 starves, shared with the baseline),
acoustic 51 ms (12) and 1369 ms (8, shared); **measured:** heavy rain against ordinary rain costs nothing
measurable in CPU because the same 16 patches and late sources do the work; it still changes level and sound
(Cody's ear). Dry `rain=0` could not be measured cleanly: with budgets on, all five runs (`12-b3-rain0`,
`12-b5-rain0`, `12-b6-rain0`, `8-b3-rain0`, `8-b5-rain0`) threw `ArgumentOutOfRangeException` from
`FmodAudioProvider.UpdateLateField()` from the start of the run (10,001-10,004 errors after warming on 12 cores,
5,568-5,578 on 8; 7-27 late Mix jobs on 12, 222-225 on 8; `Cars` dropped from 2 reflections to 0), because
`StageBudgets.LateCandidates(0)` returns `Math.Max(1, 0 - 2*level) = 1` for an empty list and line 2216 reads
`_lateCandidates[i]` for i = 0 on the empty list. They are invalid and excluded. Budgets off avoided the exception
(`dry-12-base` 8.005, late field 0.10, 0 late Mix; `dry-12-rain0` 7.667, mixer 37/41 vs 42/47, late field 0.01,
**191 late Mix**; `dry-8-base`
6.632, 45/50, 0 late Mix; `dry-8-rain0` 6.459, 41/46, late field 0.01, **550 late Mix**), but both dry pairs fail
the late-Mix rule, so they are observations only. **Estimated:** wet weather's rain voices plus 15 late-field
sources add roughly 0.2-0.5 core and 4-5 mixer points on 12 cores, and 0.15-0.3 core and 4 mixer points on 8; what
would measure it cleanly is a one-line guard in `StageBudgets.LateCandidates` for count 0 (outside the lab) and a
clean dry run; other weather (lightning, wind) is not ticked by the busy-street bench and is not estimated here.
Cody's ear for dry/heavy rain.
The guard was made the same day (53aaf98fa, `LateCandidates` never returns more than it was handed); the game had
the same fault in any quiet place with the budgets on, so the clean dry run is now possible and not yet taken.

### What fits

On 12 cores the headroom is about 1.2 cores to the first starve (WorkPool about 1.1; mixer average +4-5 points,
peak to 58 %, placement mean 9.3 ms still under 17 ms). The budgets-off ceiling alone consumes +0.45-0.60 cores,
leaving about 0.6-0.75 cores. That fits one large setting: traced echo order 3 (+0.38) or the full direct-path
survey (+0.29-0.46), not both, with near-zero items (two late-field sources +0.01, extra traced rigs within noise,
one-off order 3 negligible) and no room for a full sustained-echo set (+1.1-1.4 cores, +19 mixer points) or 1000
more moving walkers (+2.0-3.4 cores) or a full synthesised traffic increase (+0.9-1.0 core for 10 cars). So of
the five items, two fit together (budgets-off ceiling + one of orders/direct paths or the modest settings of
environment work), a third only at a cheaper setting (order 2 +0.19 fits beside the budget ceiling and echo rigs
in ~1.1 cores); the whole list does not fit in 12-core headroom. On 8 cores **none** fit: the baseline already
exhausts the pool (4.81-4.83 of 5 workers, 185-277 starves, acoustic answers up to 1.35 s), budgets off does not
free a core, and every measured addition either leaves total flat only because the pool is already saturated or
worsens the starves; only removing load (people off -0.26, engine echoes off -0.08, dry weather estimated) moves
the 8-core numbers downward.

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
   Answered further 2026-12-13, after stage 0: the live tracer misses the standard's 5 % against itself for decay
   time and late direction, so for those two the bar is no worse than live against live; level and clarity keep
   the standard's 1 dB.
4. Sean: answered 2026-12-12, told when the first library version with the pool is tagged.
5. Near engines on a crowded street: answered 2026-12-13, the middle ones read their tables when a street is over
   budget; the loudest (within 6 dB) and the player's own car never do. Cody hears it in game before it stays.
6. The pool's shape (stage 1's design): answered 2026-12-13, as recommended. Seven cores stay out of the pool for
   the threads with their own deadlines (the mixer, the audio thread, AudioUpdate, the game loop, the render
   thread and two for Filament), about 16 workers on 24, and `OPENFPS_POOL_CORES` overrides it. Steam Audio's
   simulators run one thread each on a pool worker instead of their own hidden threads, measured and then heard
   on the busy street. The tail workers keep their real-time lane for now, looked at again after the acoustic
   worker moves. Half the pool serves only engines and placement, raised if the starve count says so.
