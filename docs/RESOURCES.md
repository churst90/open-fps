# Resources

Where the game's CPU, memory and threads go, measured on 2026-12-09, and a plan to use less of them without
changing what the game does. Cody asked whether the engine, audio and graphics could do the same with less, or
whether nothing can be done. Something can: most of the cost is in a few places, and two of the savings change
nothing audible.

## 1. How it was measured

- **The busy street.** AudioLab `--busy-street` runs the real server and the whole client in one process in real
  time on the city at `/tp 7 121 0.2`, in 10 mm/h of rain. Its mix goes to a WAV file, not the speakers. Release
  build, 40 s measured after 10 s of warming, three runs. `ThreadCpu` (new, in the lab) reads each thread's CPU
  from /proc and groups the threads by name. With `info`, the provider's five-second "Mixer load" and "Mixer
  time" lines go to the lab log. The command is
  `OPENFPS_PROFILE=1 dotnet OpenFPS.AudioLab.dll --busy-street out=DIR sec=40 warm=10 every=10 info`.
- **The server alone.** The Release server on the city, with one MUD player logged in and standing still at the
  same spot, sampled for 60 s. `PerfProbe`'s 30-second report now ends with a memory line: resident size, managed
  heap, its free gaps, the collections and pauses since the last report, and what has been allocated since start.
  A heap dump was taken with dotnet-gcdump.
- **The machine.** 24 logical cores on a hybrid CPU (cores 0-3 and 12-15 fast). Synthesis on a slow core costs
  about 1.5 times as much.

## 2. What it costs now

### The client on a busy street: about 10 cores, 2.5 to 2.7 GB

| Thread group | Cores (three runs) | What it is |
|---|---|---|
| EngineRender (12 workers) | 5.98, 6.17, 6.76 | Every engine and machine voice, synthesised ahead of the mixer |
| main and unnamed | 1.48 to 1.62 | Game loop, in-process server tick, snapshots, `audio.update` |
| AcousticWorker | 1.21 to 1.29 | The acoustic surveys behind each voice |
| TracedReverb, LateField, TracedEchoes | 0.65 to 0.69 | The reverb and echo work done off the mixer |
| .NET collector and JIT | 0.2 | Background gen2 collections and tiered compilation |
| server | 0.05 to 0.06 | The server's own thread |
| **all** | **9.74 to 10.58** | |

- **The engine render pool is two thirds of the client.** 38 engines and machines are rendered there. 28 are
  at reduced detail, 5 are within 50 m, and 23 are past 150 m. The workers are 43 % busy, measured by time
  spent in `Produce`. That is 5.2 of their 6.2 cores. The rest is waking and sweeping.
- **The mixer was 65 % loaded** on average in the last run and 98 % at its worst. Our own units took about
  half of the mixer's time: traced reverb 22 %, traced echoes 12 %, binaural 10.5 %, engines 1.8 %, the ear
  stage 1.8 %, the rest under 1 % each. FMOD's own units took about 14 %. The mixer is one core, but its
  headroom is what limits how many voices can play.
- **The collector:**
  - a gen2 collection every 2 to 3 seconds;
  - pauses of 40 to 260 ms in each five-second window;
  - `audio.update` averages 5.3 ms, but its worst calls are 48 to 92 ms, which is where those pauses land.
- **Memory:** a peak of 2.5 to 2.7 GB resident for the client and its server together.

### The server alone: 0.06 to 0.19 cores, but 5 GB

- **CPU is small.** Broadcasting to one player takes 0.7 ms a tick. Nothing in the server's CPU is worth working
  on yet.
- **Memory is not small:**
  - 4.8 to 5 GB resident, with a 3.5 GB managed heap of which 1.1 to 1.8 GB is free gaps;
  - live objects are 1.8 GB (the heap dump);
  - 135 threads.
- **Biggest live objects:**
  - one 134 MB byte array, owner not yet identified;
  - the geometry's spans (35 MB);
  - `ServerGeometry.Filed` dictionaries (20 MB);
  - entity snapshots (8 MB);
  - the rest is many small objects, which the dump does not break down.
- **Starting is expensive.** The server allocates 35 GB and is paused by the collector for 8 to 10 s before the
  gateway opens, 20 s after start.
- **Standing still, it allocates 20 to 48 MB a second** with one player standing still.
- **Workstation collector.** No project sets any collector option, so every process uses .NET's workstation
  collector with its defaults.
- **The collector can be told to keep memory down.** With `DOTNET_GCConserveMemory=7` set (no code change), the
  same run measured:
  - 3.1 GB resident, down from 4.8;
  - a 2.5 GB heap with 634 MB of gaps;
  - 0.06 cores, no more than before;
  - pauses at rest of 50 to 68 ms in 30 s.

### Graphics: off by default, not measured live

- **Off by default.** Graphics is a settings checkbox, off unless someone turns it on, so it costs nothing in
  Cody's own game.
- **When it is on:**
  - The render thread runs below normal priority and draws as fast as the swap chain allows: 150 to 165 frames a
    second at 2560x1600 on Vulkan (GRAPHICS.md, stage 0).
  - A frame costs 10 to 14 ms in the lab's `--picture`, counting the read-back.
  - The sky is made again only when the sun moves (dc8bb585).
- **Not measured here.** The GPU's share and the frame cost in the running client would need the GUI client,
  which this survey did not run. Its garbage is measured below ("Garbage with graphics on").

### Disk

- **Roslyn rides along.** The server's Release output is 128 MB; 22 MB of it is Roslyn (Microsoft.CodeAnalysis),
  brought in by `Microsoft.EntityFrameworkCore.Design`. That package is used only to make migrations.

## 3. What already saves

These are in and on, and the plan builds on them rather than replacing them:

- **Reduced engine detail** (`EngineDetail.Reduced`): half rate for a voice 15 dB under the loudest. Offline a
  reduced voice costs 60 ms per second of sound against 141 ms at full detail. In the live pool both cost about
  twice that.
- **The cycle cache** for engine cycles (on unless `OPENFPS_CYCLE_CACHE=0`).
- **The adaptive engine budget** (`AudioWorld.ChooseLiveEngines`). It allows 32 engines and keeps the mixer
  under 70 %, with at most five starves a second.
- **Borrowed voices.** Up to 12 distant vehicles share another vehicle's render.
- **The binaural pool,** given out by rank.
- **The placement thread,** so nothing heavy runs where sounds are placed.
- **The render pool skips** what it cannot reach in time: the quietest voices starve first.

## 4. Done on 2026-12-09

Nothing here changes a sound, a wire byte, a stream or a room. The rooms were checked span by span on all four maps
(speedway, city, magnolia_tx, albany_or): the same spans and the same openings before and after.

- **The server's collector conserves memory** (item 1): `System.GC.ConserveMemory` = 7 in the server's project.
- **The unused EF Core design package is gone** (item 6). The server has no migrations; it makes its database with
  `EnsureCreated`. Roslyn left the server's output with it.
- **The server's start allocates half as much** (item 2): 17.3 GB sampled instead of 35 GB.
  - `RoomCells.Disjoint` asked LINQ for each cell's spans in a loop: 12 GB. It is a sweep along the row now. A piece
    lies between two cuts, so a span that covers its first cell covers all of it, and the answer is the same.
  - The room flood made a new claim array for each group and a new delegate for each page it asked for, and each
    page raster had its own scratch: about 10 GB. The claims come from the shared pool, the delegate is made once
    and the scratch is one pair a thread.
  - The city was flooded six times as its doors and entities arrived. A flood asked for while one runs now waits,
    and only the latest of those waiting runs: three floods.
- **The client's flood runs at its caller's priority.** `Parallel.ForEach` put the flood on the thread pool at full
  priority, beside the mixer, as the player was dropped in. It runs on the calling thread and its own helpers now,
  which on Linux inherit the build thread's nice.
- **A snapshot no longer copies the whole world** (item 3). Each of the client's snapshots copied every entity of
  the city, about ten thousand, into a dictionary of its own: a megabyte on the large-object heap about 150 times a
  second, which is what drove the gen2 collections. Snapshots now share one base of the entities, made again only
  when a definition changes, and hold only what moved (`EntityTable`). In the lab's city load (`--city-load`,
  30 s):
  - gen2 collections fell from about 50 to between 2 and 7;
  - all collections from about 528 to between 405 and 448, and their pauses from 1,442 ms to about 1,050 ms;
  - sampled allocations from 17.3 GB to 7.1 GB.
- **Engine reflections reuse their lists.** `EngineReflections.FindAll` grew new lists on every call: 1.4 GB in
  the same run, the largest allocator once the snapshots were gone.
- **Graphics is capped at 60 frames a second** (item 10). `OPENFPS_GRAPHICS_FPS` sets another cap, and 0 removes
  it. Each frame is due one period after the last was due, not after it ended, so slow frames do not drag the rate
  under the cap.
- **The lab's city load counts the reverb stages running and the echo rigs taken**, beside the mixer's load.

### Garbage, measured again on 2026-12-10 (lessgc-2)

Measured with EventPipe allocation ticks and GC events on the lab's `--busy-street` and `--city-load` (Release), on a
machine with a load average of 20 to 35 from other sessions.

- **Steady state, busy street:** 50 to 83 MB/s allocated, 4 to 6 collections a second, 15 to 24 ms of pause a second,
  longest pause 12 to 20 ms. The largest client site is `ClientWorldState.BuildSnapshot` (34 %: a per-snapshot
  dictionary and entity list, about 80 a second); `TracedReverb` is 15 MB/s and belongs to the traced-reverb work.
  No allocation was seen on FMOD's mixer thread.
- **City load:** about 150 MB/s, dominated by the client's room flood. Its block-sized arrays are over the shared
  array pool's million-element limit, so each group allocates its own on the large-object heap. A bounded pool for
  them was tried and did not pay (group blocks differ in size, so nearly every rent missed); it was taken out.
  Kept: the flood's float column maps come from the pool, and the queue is let go when a thread's work ends.
  Collections and pauses on the city load did not change measurably (7.7 to 7.9 a second, 1.0 s of pause in 15 s).
- **Collector settings, busy street, 12 to 45 s, two runs each, alternated:**

  | setting | collections/s | pause ms/s | longest pause ms |
  |---|---|---|---|
  | default | 4.3, 6.3 | 23.7, 19.6 | 20.5, 12.1 |
  | `DOTNET_GCgen0size=0x2000000` | 1.7, 1.6 | 10.7, 10.7 | 39.9, 33.5 |
  | `DOTNET_gcConcurrent=0` | 0.9, 0.9 | 14.9, 13.8 | 84.4, 109.5 |

  Fewer, larger collections halve the total pause but make each one two to eight times longer, and a pause longer
  than a mixer block is a late block. Nothing was put in the runtimeconfig: the default has the shortest pauses.

### Garbage with graphics on, 2026-12-10 (lessgc-gfx)

The lab's busy street now draws the pictures as the client does, off screen at 1280x720 on OpenGL
(`--busy-street graphics`; `Renderer.Start` with window 0). Release, EventPipe allocation ticks and GC events,
20 to 38 s, a load average of 4 to 17 from other sessions.

| | MB/s allocated | collections/s | pause ms/s | longest pause ms |
|---|---|---|---|---|
| graphics off | 66 | 6.8 | 14.2 | 4.3 |
| graphics on, before | 120 | 12.3 | 48.7 | 10.9 |
| graphics on, after | 50 | 4.9 | 19.2 | 7.9 |

- **Where the extra 54 MB/s came from:**
  - 35 MB/s on the render thread: `Scene.Place` made a 16-float array for every mesh, every frame (bodies,
    wheels, lamps and doors). The matrix now goes to Filament as it lies in memory; Filament copies it in the call.
  - 27 MB/s on the game loop: each tick made a new list of bodies, a list of found bodies, a list of parts per
    vehicle, a wheel array per vehicle and LINQ lists. Two sets of lists now take turns: the render thread draws
    from one while the next tick fills the other, and a set is filled again only once the render thread has
    finished placing the frame after it.
  - About 2 MB/s from enumerating interfaces on the render thread, and the car lights' LINQ.
- **What is left with graphics on** is mostly the crowd's background thread making bodies as people come near
  (about 3 MB/s) and fires; the snapshot and the traced reverb remain as with graphics off.
- **Not garbage: the mixer's load.** FMOD's mixer ran at 49 % of real time with graphics off and 64 % with them on,
  before and after this change alike: the render thread competes for the cores, which the collector does not explain.

## 5. The crackle when the city arrives

Cody hears the audio crackle when the client drops him into the city. The lab's city load reproduces it: blocks
late and the capture short, mostly in the first six seconds.

- **The mixer is near its limit as the city arrives:** 75 to 100 % of real time in the first ten seconds, on a
  machine with a load average of 8 to 15 from other sessions. Its time, from the game's own "Mixer time" lines:
  - traced reverb 25 to 44 %, with only 2 of 25 stages running (the listener's room and one other; the rest are
    already bypassed under -60 dB);
  - traced echoes 13 to 17 %, six rigs;
  - binaural 11 to 16 %;
  - engines 2 to 6 %;
  - FMOD's own units and mixing 17 to 23 %.
- **One stage, per 256-sample piece** (`--tail-cost`, a quiet core):
  - the listener's room: 540 us, 10 % of a core. The diffuse late field's convolution is 228 us of it;
  - another room: 737 us, 14 %, nearly all of it Steam Audio's order-2, nine-channel, two-second convolution.
- **Already as fast as rounding allows.** The late field's spectrum loop and its FFT are both vectorised, so a
  faster version would have to compute something different, and that changes the sound.
- **The collector stops the mixer.** Every DSP callback is managed code, so a gen0 pause holds the mixer until it
  ends. The snapshot work took the gen2 collections out; about 13 gen0 collections a second remain.
- **Tried and not kept:**
  - A larger gen0 budget (`DOTNET_GCgen0size`). In 20 s it took the collections from about 270 to 135 (16 MB),
    70 (32 MB) or 35 (64 MB), and the pauses from 700 ms to 440, 320 or 250. But the longest pause grew from about
    12 ms to 35 ms at 32 MB and 63 ms at 64 MB, and the late blocks did not move outside the noise. Worth measuring
    again on a quiet machine.
- **The mixer's own thread (2026-12-10, `MixerThread`).** FMOD's thread affinity does nothing on Linux, and FMOD
  never raises its mixer there: it ran at nice 0 beside the twelve engine renderers, on a slow core about 15 of 27
  seconds, and waited up to 293 ms in a second for a core at the load. Its time is real work, 65 to 80 % of a core
  in steady state, so where it runs is most of the margin. Now the mixer's first mix names the thread, keeps it to
  the cores with the highest top clock (only on a machine whose cores differ) and asks for SCHED_FIFO 10, falling
  back to a negative nice. The lab's city load, warmed, the same build with `OPENFPS_MIXER_THREAD=plain` and
  without, on a machine at a load of 12 to 15 from other sessions:

  | | late blocks | capture short | steady peak | last 15 s mean | mixer waiting |
  |---|---|---|---|---|---|
  | as FMOD made it | 43 | 47,612 | 99 % | 76 % | 21 ms a second |
  | claimed | 13 | 12,236 | 73 % | 63 % | 0 |

  Pinned and raised by hand from outside, three runs gave 15 to 21 late blocks and peaks of 67 to 73 %. No sound
  changes. The late blocks left fall in the first three seconds, beside 60 to 180 ms of collection a second.
- **The rest of the Steam Audio convolution off the mixer (2026-12-10, `OPENFPS_OFFMIX_REST`).** The tail's
  convolution already ran on `TailWorkers`; two more pieces of it moved there. The traced echo rigs (the capture
  and the two-bank mix: `TracedEchoRig`, `TracedEchoDsp.MixReadCore`) and the other rooms' traced reverb stages
  (`TracedReverbDsp.ReadCore`, every stage but the listener's room). The mixer copies a block in, plays the answer
  to the block before, and never waits, allocates or throws; an answer not ready is counted
  (`TailWorkers.CountLate`) and plays as silence. The cost is exactly one block (21.3 ms): the echoes and the other
  rooms' reverb come that much later. `OPENFPS_OFFMIX_REST=0` (or `LabLevers.OffMixRest = false`) keeps the inline
  path. Busy street, 40 s after a 10 s warm-up, two runs each at a machine load of 16 to 37 from other sessions:

  | | mixer, average / peak | FMOD mixer thread | traced reverb on the mixer | traced echoes on the mixer | TailWorker threads |
  |---|---|---|---|---|---|
  | inline | 74 to 77 % / 82 to 87 % | 0.73 to 0.75 cores | 17 to 18 % | 12 to 13 % | 0.07 cores |
  | offloaded | 57 to 60 % / 62 to 64 % | 0.56 to 0.59 cores | 9 to 11 % | 0.3 to 0.4 % | 0.36 cores |

  The reverb share left on the mixer is the listener's room, which stays there (its late field, SDM and diffuse
  tail share buffers with the mixer's own pieces). The busy street does not print the late count; the lab's city
  load does (20 s, warmed, two runs each at a load of 14 to 25, measured again on 2026-12-10):

  | | tail late blocks a run | engine starves a run | mixer, last 10 s |
  |---|---|---|---|
  | inline | 0 and 0 | 3,947 and 594 | 66 to 71 % |
  | offloaded, two workers | 6 and 6 | 14 and 3 | 47 to 48 % |
  | offloaded, four workers | 0 and 3 | 6 and 7 | 46 % |

  The late blocks fall in the first seconds, beside the collector and the engines' warm-up; settled, there are none
  or one in ten seconds. Each is one block (21.3 ms) of an echo or another room's tail left out. Four workers
  took off a few more and took about 0.04 cores more, so two were kept (`Clamp(cores / 4, 1, 2)`): every worker
  polls, and a polling thread keeps a core awake. With the mixer lighter, the engines starve far less at the start. The other
  `iplReflectionEffectApply` calls (`TracedReverb.ReadBack`, `LateField.ReadBack`) run on the tracer's and the late
  field's own threads, not the mixer's.
- **Tiered JIT off, measured, not put in (2026-12-16).** Release AudioLab on cores 12-23, interleaved runs of
  A (as built: tiered, call-counting delay 0), B (`DOTNET_TieredCompilation=0`), C (`DOTNET_TieredPGO=0`) and
  D (`DOTNET_TC_QuickJitForLoops=0`). The city load (`--city-load sec=10 repeat=1 warm=1`) now prints the time
  from process start to its first placement pass and the process CPU to there: A started in 12.02 to 15.08 s
  (27.2 to 32.4 s CPU; one warm-up gave up and was left out), B in 12.80 to 13.59 s (22.3 to 23.8 s), C in 12.01
  to 12.32 s (23.3 to 24.1 s), D in 12.22 to 14.08 s (24.2 to 28.9 s). In the first ten seconds A had 1 to 5
  late blocks (6 starves in A1 and 221 in A7, none in the rest), B 1 to 2 late blocks and longest passes 69 to
  106 ms, C no late blocks, no starves and longest passes 25 to 36 ms, D 1 to 3 late blocks and longest passes
  35 to 106 ms (81 starves in D1); traced-tail late blocks were 1 in A1 and 0 in every other run. In steady
  state (`--busy-street sec=40 warm=15 graphics=cpu hour=12`, 40 s after 15 s warming) A used 7.77 to 7.97
  cores with placement pass mean 7.95 to 8.65 ms, mixer 42 to 43 % average and 45 to 48 % peak, 20.7 to
  21.2 MB/s garbage; B 8.19 to 8.32 cores and 8.76 to 9.28 ms; C 8.18 to 8.31 cores and 8.73 to 9.23 ms; D
  8.00 to 8.08 cores and 8.47 to 8.76 ms in its three runs at the usual 2,000 passes (two disturbed runs had
  1,819 and 1,567 passes and 12.2 and 17.0 ms). B and D are not put in: both cost steady state and D does not
  better the first ten seconds. C alone gives the arrival gain (no late blocks, starves or long pass in the
  first ten seconds; lower start CPU) at about 0.25 cores and 0.7 ms of placement mean in steady state;
  nothing was put in. Cody chose on 2026-12-16 to leave C out too: its arrival gain lasts ten seconds, its
  steady-state cost the whole session.
- **What would cut the mixer's load, for Cody's ear:**
  - another room's reverb at order 1 instead of 2: four channels instead of nine, about half of its 14 %. The
    direction of that room's tail would be coarser;
  - fewer echo rigs than six.

## 6. The size of the map

Cody: ideally the size of the map should not change how the game performs. It did in three places; all three are
done.

- **The server floods only the maps people are on.** At start it floods the landing map; another map floods when
  somebody logs in to it or moves to it. A map nobody is on keeps its boxes, and the last flood it had. The server's
  hearing is made again when a flood lands, not only when the geometry changes: before, a hearing made from the
  boxes in the first seconds kept them until the next door swung.
- **The client floods the rooms round the player first.** It used to flood every room inside the map's bake, and on
  the city that flood never ran at all: the bake read the geometry before it was built, and the geometry's arrival
  found no map yet, so the client heard the city's boxes all session. Now the bake never floods. When the spawn
  arrives, the rooms within 50 m of it flood and are swapped in (120 of the city's 507, 1.2 to 2.1 s on four
  threads), then the rest flood in the background, keeping the near rooms' groups (7 to 12 s). Both floods
  end with the same rooms as one flood of them all, cell for cell (NearRoomsFirstTests).
- **The cost of each snapshot grew with the map** until the shared base above. It now grows with what moves.

The flood's memory was cut too, with its output unchanged (the same span and opening hashes on the city and
magnolia_tx). On the city, at four threads, a flood with measures went from 1,266 MB allocated to 884 MB; on
magnolia_tx, from 2,230 MB to 1,375 MB. The test for whether two rooms flooded apart share air walks both rooms'
runs instead of building a table of rows for every pair; the block of cells and the queue of claimed cells are
reused; the spans are counted before they are listed and merged in place.

While the client floods, the mixer still runs high: 100 to 115 % in the lab's city load for the seconds the far
rooms flood, with 9 to 17 collections a second. That run was on a machine Cody's own client held at 9 cores; it
needs measuring again on a quiet one.

## 7. The plan

Ranked by what each saves, with whether it can change a sound. "Silent" means the output is the same or within
rounding and needs no hearing. "Ear" means Cody must hear it before it stays on.

### Silent, first

1. **Tell the server's collector to conserve memory.** Done (section 4).
   - **Change:** `System.GC.ConserveMemory` = 7 in the server's project, as a `RuntimeHostConfigurationOption`.
     No code changes; the game does not change.
   - **Saves:** about 1.7 GB resident on the city, 35 % of the server, at no CPU cost measured. This matters on the
     VPS, where memory is what costs money.
   - **Checks:** a longer run with players moving, to see that the pauses stay small.
2. **Find what the server allocates at start and at rest.** Start done (section 4); rest still to do.
   - **Why:** 35 GB at start and 20 to 48 MB a second standing still are both far more than the world needs. The
     start costs 20 s before anyone can log in and 8 to 10 s of collector pauses.
   - **Method:** a dotnet-trace allocation profile of start and of a minute at rest, then fix the largest few.
     The likely places are the geometry build and the snapshot gathering, but this is unmeasured.
   - **Saves:** a faster start and fewer collections. It may also shrink the live heap, starting with the
     134 MB array.
   - **Checks:** wire bytes and replays must not move, and the guards cover that.
3. **Cut the client's allocations on the game loop.** The two largest done (section 4).
   - **Why:** the gen2 collections every 2 to 3 seconds are what put 48 to 92 ms into `audio.update`'s worst
     calls. A hitch there is a hitch in where sounds are placed.
   - **Method:**
     - count bytes allocated per named section, with `GC.GetAllocatedBytesForCurrentThread` in PerfProbe's
       timers;
     - fix the top few with pooled or reused buffers;
     - measure the gen2 rate and the worst `audio.update` before and after.
   - **Saves:** most of the 0.1 to 0.2 cores of collector work. More valuable is the hitch.
4. **Look at what the AcousticWorker spends its 1.25 cores on.**
   - **Why:** this is not yet known. Steam Audio's direct simulation is only 0.03 cores of it, so the rest is our
     own surveys (enclosure, shelter, reverb survey, reflections).
   - **Method:** name them in PerfProbe, then cut repeated work for a listener and sources that have not moved.
     That is a cache keyed on position, which gives the same answer and so changes no sound.
   - **Saves:** possibly most of a core; unknown until it is named.
5. **The mixer's traced reverb and echoes.** Measured (section 5): idle buses already stop, and the loops are
   already vectorised; what is left changes the sound.
   - **Why:** at 34 % of the mixer, they set its ceiling.
   - **Method:**
     - see whether a reverb bus with no head still runs its tail at full cost (2 of 24 buses had one);
     - see whether the inner loops vectorise.
   - **Saves:** an idle bus that stops when silent and resumes on its first send changes nothing heard.
     Vectorising changes the rounding only, so the render fingerprint is rechecked.
   - **Pays back:** headroom for more voices before the budget starts giving them up.
6. **Leave Roslyn out of the server's output.** Done (section 4).
   - **Change:** `ExcludeAssets` on the Design package, or a separate migrations project.
   - **Saves:** 22 MB of download and disk per server deploy. Small.

### Ear, after

7. **A third engine detail, "Far", at a quarter rate.**
   - **Who gets it:** voices past about 150 m or 25 dB under the loudest. That is 23 of the 38 voices on the
     street.
   - **Why it should not be heard:** at that distance the air has already taken most of what lies above a
     quarter of the sample rate.
   - **Saves:** about half of what those 23 cost now, roughly 1.5 to 2 cores of the 6.
   - **Ear:** Cody listens to the street with it on and off (`/enginedetail` gains a setting). Approved sounds
     are not respecified: near voices do not change.
8. **More borrowed voices, fewer own renders, for the far field.**
   - **Change:** a distant car that sounds like one already rendered borrows it, with its own Doppler and
     placement, instead of being synthesised.
   - **Saves:** today 8 are borrowed and 38 are rendered. Moving the cut nearer saves about 0.15 cores per voice
     moved.
   - **Ear:** a crowd of borrowed cars could sound alike, so this needs listening.
9. **A level floor for rendering.**
   - **Change:** stop rendering a voice that is more than about 35 dB under the loudest, and hand it to a
     borrowed voice.
   - **Saves:** with the mixer at 65 % the adaptive budget never fills, so today all 32 own engines are rendered
     even when masked.
   - **Ear:** says where the floor sits.
10. **A frame-rate cap for graphics.** Done (section 4).
    - **Change:** 60 frames a second by default when the pictures are on, settable.
    - **Saves:** about two thirds of the GPU and the render thread's time against 165. For a sighted watcher
      nothing is lost.
    - **Hearing:** none, but the frame cap is the graphics session's to place in its order.

### Not worth doing now

- **Server CPU.** At 0.06 to 0.19 cores, its CPU is not where the cost is.
- **The server collector or more GC threads:** they trade memory for throughput the server does not need.
- **Pinning the render pool to the fast cores.** It would cut CPU-seconds by up to a third but take those cores
  from the mixer and the game loop. It is worth a lab measurement only after items 7 to 9.

## 8. Order and what runs beside what

- **Items 1, 2 and 6 go together:** server only. They change no wire byte and no sound. They can run beside
  anything that does not touch the server's project file or startup.
- **Items 3 and 4:** client, measurement first. They can run beside items 1 and 2.
- **Item 5:** the mixer, after item 4. It touches `OpenFPS.Audio`, so not beside other mixer work.
- **Items 7, 8 and 9:** one task after another, each with a listening step through LISTEN_QUEUE.md.
- **Item 10:** goes to the graphics session.

## 9. Cody's decisions (2026-12-09)

1. Conserve memory on the server: yes. Done.
2. The Far detail tier (item 7): only as a physics A/B, not in the game for now.
3. Borrowed voices are not extended (items 8 and 9). A borrowed voice takes a nearby car's engine sound, rpm
   included, though each car keeps its own place, distance and Doppler, so nothing snaps; more of it would make
   the far field sound alike.
4. Graphics frame cap: 60 by default. Done.
