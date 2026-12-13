# Efficiency

Making the client and the server cheaper to run without changing what is heard (Cody, 2026-12-10). The stages are
taken in order; a sound is changed only in stage 4, and only on Cody's ear.

## Stages

0. Measure a quiet machine: CPU and wakeups per thread, and where the time goes.
1. Wakeups: threads that look for work on a short sleep when they could wait for it, and the engines that starve
   when a player arrives.
2. Profiling: the acoustic worker (about 1.25 cores in play), RecomputeEar, what a quiet room costs, the engine
   synthesis loops. No sound changes.
3. Garbage: BuildSnapshot, the traced reverb, the server.
4. Wavetables in the lab: far engines recorded at about 150 m and 300 m and played back against the synthesis, at game
   level, with the CPU each costs. Into the game only if Cody's ear agrees, behind `/enginedetail`.
5. Wavetables in the game: a far engine reads its model's table, built in the background, instead of running at half
   rate. `/enginedetail on`, `half` and `off` compare them.

## How it is measured

Per thread, from /proc: CPU, and voluntary and involuntary switches a second (a voluntary switch is one wakeup).
Where the time goes, from `dotnet-trace collect --profile dotnet-sampled-thread-time`, read by leaf CPU time; the
sums overcount cores, so they are read as shares.

## Stage 0: the server with nobody on it

Four maps loaded (city, speedway, albany_or, magnolia_tx), after one visit to the city, 2026-12-10:

| | CPU | wakeups a second |
|---|---|---|
| Before | 140 % | 8,300 |
| After | 19 % | 300 |

Where it went:

- Physics: 92 threads named Worker, 23 for each map, waking 6,800 times a second and fighting over the contact
  callback's lock. BodyWorld asked for no workers with `numThreads = 0`, and the native side reads anything below one
  as cores minus one. One worker a map now.
- The NPC speech's hearing: rebuilt at each door swing that a spoken line followed, 0.7 to 1.2 s of regions each,
  back to back on the city. A new one now waits 5 s after the last.
- The loop: a 1 ms sleep with nobody connected. It sleeps until the next tick when no client is connected, and stays
  at 1 ms with one, for voice.

The 18 % left is the tick itself on four maps: the vehicles, people and doors stepping. That is stage 2.

## Stage 1: the client's wakeups

- The engine render pool: up to twelve workers, each looking every 2 ms (6,000 wakeups a second) even with no engine
  in earshot. A worker beyond the number of voices now looks every 20 ms, when the next list is due.
- The acoustic worker looked for requests every millisecond. It waits for one now, with a 50 ms timeout.
- The tail workers are left at 1 ms: the other rooms' reverb runs a block (21 ms) behind on them, and there are two.

## Stage 1: the engines that starved on arrival

At a city login 37 engines and 26 machines start within a second. Each new voice's first visit from the render pool
used to render its whole first fill in one go: a tenth of a second of warm-up and a quarter-second lead, 80 to 290 ms
of work on cold code. Every worker was inside one of those, and voices that had already started went unvisited for
130 to 450 ms and ran dry, though each of their own top-ups took under 15 ms (a probe at each starve, 2026-12-10). A
visit now renders what the mixer played since the last one and at most 50 ms more (`EngineRenderPool.SliceSeconds`),
so a new voice fills over several visits and the sweep keeps coming round. It is heard only once its whole lead is
in, as before. The labs and tests still fill in one go.

`--city-load warm=1 sec=8 repeat=1`, starves in the first five seconds, six runs each, alternated on a loaded machine
(load average 13 to 19): without the slice 0, 12, 6, 10, 9 and 11; with it 0 in every run. Starves later in a run
come from the machine being short of cores, not the arrival.

## Stage 2: where a city login's time goes

`--city-load warm=1 sec=20 repeat=1`, Release, traced by thread time, 2026-12-10. CPU over the 22 s run:

| Thread | Cores | What inside it |
|---|---|---|
| Engine render workers (12) | 9.0 | The engines' synthesis, 89 %: the driveline's step 67 %, the detail runner 25 %, the exhaust 13 %, the wave lines 11 %, temperature from energy 8 %. Machines 5 %. |
| Mixer (Steam Audio's callback) | 1.0 | Placing the voices. |
| Acoustic worker | 0.9 | The reflection search 49 % (the material lookup 7 % of the worker), the barrier gains round openings 36 %, the routes 14 %. |
| Audio tick | 0.8 | The provider's update 0.17 of a core, two thirds of it applying the acoustic filters. |
| Tail and echo workers (4) | 1.3 | The traced reverb and echoes. |

- The engines are most of the client, and their loops are chaotic: any change that is not exact moves every sample
  within seconds. What would make them cheaper changes the sound, and is stage 4's question for Cody's ear.
- Garbage costs every thread. 163 collections in 20 s paused the client 684 ms in all, and each pause stops all twelve
  render workers and the mixer with them: 6 % of the workers' time was spent waiting at a collection. (A trace shows
  that wait under whatever call the thread was parked at, mostly the audio clock's read; it is not the clock's cost.)
- The material lookup in the reflection search now keeps the last name asked on each thread, which neighbouring
  surfaces mostly share; the answer is the same.

## Stage 3: the garbage

Allocation sampled from 15 s to 26 s of the same run, the lab's server included: 71 MB a second. The client's part:

| Where | MB a second |
|---|---|
| The world snapshot, rebuilt at every change of the world (`ClientWorldState.BuildSnapshot`), 138 a second | 28 |
| The traced reverb's impulse responses and read-back | 16 |
| Interpolation placing each entity (`ClientWorldState.Place`) | 8 |
| The reverb buses' routing each frame | 2 |
| Which machines are heard (`ChooseLiveMachines`, `HeardLevel`): strings | 2 |

What changed, each giving the same values as before:

- A snapshot holds over its shared base only the entities that differ from it, to the bit. Fewer than hoped: almost
  every placed entity on the city moves every frame, so the overlay fell only from 219 MB to 181 in the window.
- The reverb buses are ranked in two kept lists, not a query.
- Machines' timbres are found by their folder as a span, not a string cut from the id.
- A gas hob's key is parsed once per key, not once per frame.
- The loudness law's placement for a kind with a working distance is handed the distance, not a closure over it.
- A tyre's climb keeps its scratch on its thread.
- A train lane's slots, the server's drivers and the walkers' minds no longer make a closure on the path that does
  not need it: the compiler makes a closure where the variables it captures come into scope, before any early exit.

Tried and left: a larger first generation (`DOTNET_GCgen0size`). At 64 MB the 20 s run collected 26 times, not 195,
and paused 450 ms in all, not 699, but its longest pause was 64 ms (97 ms at 256 MB) against 16, and the mixer's
worst late block went from 39 ms to 86. One long stop is worse for the sound than many short ones.

Left for later, each needing a change in who may read what:

- The snapshot's own copy of every moving entity (`DynamicEntities`), 11 MB a second. Readers could look them up in
  the table instead, at a lookup each.
- `Place` writes transforms and velocities into concurrent dictionaries, whose values too large to write in one
  instruction take a new node per write: 8 MB a second. Writing them in place needs every reader under a lock.
- The traced reverb's impulse responses are its product, handed to the convolver that plays them; reusing them needs
  the convolver to hand the old one back.

## Stage 4: wavetables in the lab

`OpenFPS.AudioLab --wavetable [preset ...]` (WavetableSpike). Each model plays its own synthesis once on a dyno: at
rpm steps of 5 % from just under idle to the redline, and at seven loads, it keeps six whole crank cycles and one
more for the join. A car then reads its own model's table at its own rpm and load. One crank phase drives the four
neighbouring points, so their firings line up; at each cycle's end it picks another kept cycle at random, never the
same twice running, and crossfades over a quarter cycle from the last one's continuation. Only the engine's three
outputs (exhaust, intake, block) are replaced, through a lab hook on the engine voice (`TapsOverride`, null in the
game); the engine still runs for its speed, so both drives have the same rpm to the sample, and everything after
the engine (radiation, body, bay, ground, place, Doppler, air) is the same.

The load is the manifold pressure, not the throttle. With the throttle as the load, cruising cars were 4 to 10 dB
off in their exhaust: at 1,900 rpm a throttle of 0.08 was 0.20 bar in the car, and 0.1 was 0.40 on the dyno, and
the manifold lags the plate. The dyno steers its throttle to each target pressure (closed, 0.2, 0.3, 0.45, 0.6 and
0.8 bar, and open), and the car is read between the two points whose pressures bracket its own. A turbo diesel's
load is its boost: with the pedal as the load the step van was 1.8 dB loud overall and 7 dB loud at 300 m, because
a spooled turbo on the dyno and an unspooled one pulling away sound apart at the same pedal.

A 24 s town drive (cruise, pull away, slow nearly to a walk, pull again), on one core of the desk machine, Release:

| Car | Full voice | Far tier | Table | Table, all octaves | Worst octave | Table size |
|---|---|---|---|---|---|---|
| i4_midsize | 17.8 % | 10.2 % | 4.8 % | 0.0 dB | -1.2 (500 Hz) | 89 MB |
| v6 | 21.0 % | 12.7 % | 3.2 % | -0.2 dB | +2.1 (63 Hz) | 101 MB |
| step_van | 22.1 % | 12.5 % | 4.2 % | -0.5 dB | -1.8 (8 kHz) | 82 MB |

The table's cost is the voice less its engine, plus the read (0.35 to 0.5 % of a core). Its errors are left in
transients: the intake on a closed throttle is 5 to 19 dB short (the overrun's intake depends on more than rpm and
pressure), and a turbo diesel pulling away at low boost is several dB off in its exhaust. At 8 % steps, four
cycles and five loads a table is 30 to 33 MB, its octaves within 2.5 dB; stored as half floats, 15. The nine city
models would then hold about 140 MB.

The renders, at 150 m and 300 m, full, far tier and table, at game level: `~/openfps-listen/wavetables` (Cody).
Cody heard them on 2026-12-11: "so close that who's going to know the difference really at that distance". Next:
into the game behind `/enginedetail`, the tables built ahead off the placement thread.

## Stage 5: wavetables in the game

A far engine (EngineDetail.Reduced) whose model has a table reads it instead of running its engine at half rate
(EngineSynth.Table.cs). The tables are built one model at a time on a background thread of their own, as each model is
first asked for (EngineTables), in the game's settings: rpm steps of 8 %, four cycles a point and five loads (the plate
shut, 0.25, 0.45 and 0.7 bar and wide open for petrol; 3, 25 and 67 % of the boost for a turbo diesel), stored as 16
bits with a scale per tap and point. That is a third of the set Cody heard. A model takes 27 to 40 s of one core to
build and holds 13 to 17 MB; the budget is 512 MB (OPENFPS_ENGINE_TABLES_MB; 256 until 2026-12-12, under the city fleet's 330), and up to three builders run at once (one until 2026-12-12). Until its table is ready an engine runs
at half rate as before.

In the lab the engine's speed came from the engine itself; in the game nothing is integrated, so the table carries a
crank of its own (TableCrank): the torque recorded at its rpm and load against what the driveline asks, through the
engine's inertia, so the driver, the gears and the governor still see an engine. The load is a fractional index
between the recorded loads. For petrol it is led by the pedal through the plate: each point's opening (the plate and
the idle air, as recorded) and pressure give the draw a choked orifice needs (the nozzle flow law), and a pedal's
opening is matched to the pressure that draws it. Interpolating the pedal straight between recorded points put the
manifold at 0.81 bar at 4,000 rpm and half pedal, where the engine holds 0.98. The load lags the pedal as the manifold
does (0.05 s), and a turbo diesel's lags by its turbo on the way up only: a lifted pedal cuts the fuel within a cycle,
and at half the turbo's lag down a step van in neutral between gears flared to 4,800 rpm. A diesel's rack takes the
larger of the pedal and the fuel its governor last held, as the synthesis does. The idle governor is a speed loop on
the load itself, and the limiter cuts it above the redline.

A hand-over to the table runs the twin on while the table warms and fades in; back to full, the twin is seated where the
table's crank left it (angle, speed, manifold, plenum, turbo) and fades in the same way.

The same 24 s town drive, one core, Release, the game's tables:

| Car | Full voice | Far tier | Table | Table, all octaves | Worst octave | rpm off, largest/mean | Table size | Build |
|---|---|---|---|---|---|---|---|---|
| i4_midsize | 16.4 % | 10.0 % | 3.8 % | -0.3 dB | -1.9 (500 Hz) | 1,529/156 | 14.7 MB | 27 s |
| v6 | 21.4 % | 12.8 % | 3.7 % | -1.2 dB | -2.6 (500 Hz) | 1,858/136 | 16.5 MB | 40 s |
| step_van | 20.7 % | 12.3 % | 3.3 % | -0.9 dB | -2.0 (125 Hz) | 1,148/174 | 13.4 MB | 28 s |

The engine alone costs about 1 % of a core read from its table, against 13 to 18 % synthesised. The rpm differences
are where the table's car and the full one part ways: the driver's choices follow what each engine did, so a blip in
neutral or a slipped clutch at walking pace puts one ahead of the other for a second; cruises and pulls agree within
about 1 %. The renders show no clicks at the cycle joins: in every 10 ms window the sharpest sample step against the
local level is no larger than the full engine's (1.0, 1.5 and 2.3 against 2.7, 3.6 and 2.0).

A test (EngineDetailTests) hands a car to a coarse table at 2 s and back at 8 s: it plays 0.6 dB under the car never
changed, its crank moves no more from block to block, and the hand-overs step the level by 1.1 and 1.5 dB against the
car's own worst of 2.0.

A bare MixSettings has the tables off; the game's (FromEnvironment) has them on unless OPENFPS_ENGINE_TABLES=0, and the
tests set that, so no table is built behind a render or a test.

Built tables are kept on disk (2026-12-11), so a model is recorded once, not at every start: about eleven minutes of
one core for the 23 models heard from the city's spawn before (5 to 58 s each). The client keeps them beside its door renders, in rendercache/engine-<hash>-v1
under the local application data (or OPENFPS_RENDER_CACHE; `off` keeps none), the folder named by a hash of the engine
synthesis's sources (EngineModelFingerprint, OpenFPS.Sound.csproj) so a changed engine records them again and the
previous build's folder is removed. Each file is named by its model and a hash of its whole profile, the rate and the
recording settings (EngineTables.Key), and holds that key, so a retuned model is recorded again and no file is read for
another. A game table is 13 to 15 MB on disk and reads back in 6 to 50 ms against 5 to 58 s to record; tables on disk are
read ahead of any still to be recorded. Equal models share one table: a mower's profile is made afresh for each mower,
and six mowers recorded the same table six times. They are not shipped with the Windows client: the city's 23 would add
about 300 MB to the zip, and the first run's half-rate engines are what every run had before. The 23 hold 301 MB, so
the 256 MB budget keeps about 19 and the rest stay at half rate.
EngineTableCacheTests: a table read back is the one written, a key changes with the profile, the rate and the valve
jet, and a kept table is read, not recorded.

## Stage 6: a city login with the tables

The lab's city login (AudioLab `--city-load sec=40 repeat=1 warm=1 tables=DIR`, the server in the same process),
threads sampled from /proc between 12 and 37 s after the first voice, with every table already on disk:

| | Total | Engine render | Acoustic worker | Thread pool | Main thread | FMOD mixer | Traced reverb | Tail workers |
|---|---|---|---|---|---|---|---|---|
| Half rate (tables off) | 12.3 cores | 7.4 | | | | | | |
| Tables, 256 MB | 9.8 | 5.2 | 1.8 | 1.1 | 0.6 | 0.4 | 0.4 | 0.3 |
| Tables, faster reflection search | 9.8 | 5.4 | 1.7 | 1.0 | 0.6 | 0.4 | 0.4 | 0.3 |

The acoustic worker's figure includes Steam Audio's four native threads (0.16 to 0.19 cores each), which carry its name.
The machine was not idle for the last row (load 9), and the engine render threads moved 0.2 cores between runs that
changed nothing they do.

Where the engine render threads go (dotnet-trace, 20 s): about half is the near engines in full, 19 of them at the spawn
(the exhaust network 11 %, the wave lines 9 %, the gas temperature 6 %, the valves 4 %); the tyres 15 %; machines and
blade rows 6 %; the tables 4 % and the twins 3 %. About 9 % of the samples are threads waiting on a collection.

The acoustic worker spends half its time on barrier gains (the two-edge route round a box, Diffraction.MinimiseOnPair,
was 30 % on its own), a third on the room's early reflections, and 15 % asking for routes. On the thread pool, the
engines' reflection search was 61 %, and most of that was sorting the thousands of faces within 260 m of the path.

Two exact cuts (2026-12-11): the faces are gathered through a bitset and read back in order, with no sort (the search
went from 61 to 42 % of the pool), and the two-edge minimiser works out the far edge's half of each step once instead
of 49 times (MinimiseOnPair 30 to 20 % of the acoustic worker). The minimiser's answers were checked against the old
code to the bit over 200,000 random edge pairs, degenerate edges included. Together they save about 0.3 of a core.

What leads now is the near engines in full, about 2.6 cores. Cutting them changes what is heard: fewer full engines,
tables nearer the listener, or a cheaper exhaust network.

## Stage 7: quiet engines go to their tables (2026-12-12, approved by Cody the same day)

Per second at the garage (`--city-load engines=1`), the cost was not the settled street, where 1 to 3 engines run in
full once the tables are in. It was the arrival, 26 to 30 engines in full and 8 to 11 cores in the first 4 s, and the
quiet moments: once the near car had gone, the loudest engine left was a car 130 m off, and 23 engines within 15 dB
of it ran in full. Moving the 15 dB line closer would save about 0.3 of a core and hit the near cars first.

A second rule now goes beside the rank (FmodAudioProvider.TrebleUnheard): an engine runs reduced, and so reads its
table, when what reduced detail takes away, its 10 and 12.5 kHz bands, reaches the ear under the threshold of hearing
(ISO 226:2023: 13.9 and 12.3 dB SPL), whatever else is playing. The treble is each model's loudest top-band share heard
while it ran in full, on the level the voice plays at the ear with the air's loss at 8 kHz (less than these bands
lose) and the ear's high shelf, occlusion left out as the rank leaves it out. It comes back to full 3 dB over the
threshold. The engines within 6 dB of the loudest are left to the rank: the ear follows them, and there a table's own
octave differences (up to 2.6 dB) could be heard where the treble is not. Without that the loudest car, 31 m off,
went to its table.

The garage (/tp 13.5 -98.5 0.1), one Release build, the same tables, two passes of 30 s:

| | Arrival, s 1 to 4 | After | Most in full after arrival |
|---|---|---|---|
| Rank only, first pass | 10.9 cores, 28 in full | 5.6 cores | 23 |
| Both rules, first pass | 6.5 cores, 8 in full | 3.0 cores | 8 |
| Rank only, second pass | 9.0 cores | 4.1 cores | 5 |
| Both rules, second pass | 4.7 cores | 2.6 cores | 5 |

The nearest engine the new rule reduced was 61 m off. A fresh model has no treble until it has run in full for about a
second, so the first second of an arrival is unchanged. `OPENFPS_ENGINE_QUIET=0` and `/enginedetail quiet off` leave
the rank alone, for the A/B. Cody played the city with it on while the tables were recorded again from none and
approved it (2026-12-12: "everything honestly sounds great"); the client logged no starve in 8 minutes. The lever is outside MixSettings (EngineDetailLevers): that file is one of the engine
tables' sources, and a lever must not record the tables again.

## Stage 8: the client's stalls with the pictures on (2026-12-12)

Cody's city run with graphics on (12-12, 8 minutes) logged 18 collections a second, placement passes of 50 to 93 ms,
the audio thread at 160 to 200 Hz of its 250, and voices placed from positions up to 4.4 s old. Measured with the
busy street in Release (`--busy-street graphics`, dotnet-trace, 30 s): 96.9 MB/s of garbage, 7.3 collections a second
and 25.9 ms a second paused. The largest were the client's world snapshot (ClientWorldState.BuildSnapshot, 19.4 MB/s),
the traced reverb's builds (16.3), the crowd's first fitting in the pictures (11.9, once) and the engine tables'
recording (9.0, only while they record).

- The client's snapshots no longer copy every moving thing: DynamicEntities reads them from the snapshot's own
  table by the shared base's ids (MovingEntities), the id lists are the base's, and each thing's position and
  velocity are written in place in one cell (PlacedThing) instead of a new dictionary node a write. BuildSnapshot
  19.4 to 8.5 MB/s, the interpolation's 3.8 MB/s gone. What is left is the things that differ from the base, one
  entry each, which is the data itself.
- The traced reverb keeps its build's scratch buffers from one trace to the next (the transform's work arrays, the 20
  directional windows, the late window, the first-order channels): 16.3 to 3.9 MB/s, the responses equal to the bit.
  The responses themselves are still made new: a stage crossfades from the one it holds however long it sat idle, so
  reusing them needs a count of who holds each.
- "one-offs" in the placement pass was the search for a one-off's copies of copies down a street (order 2 and up),
  30 to 76 ms a clap or a door. It runs on a worker now when the triangle world is there, and its copies play in the
  first update after: each keeps its source's start and starts early by how late it was found, so it is heard when
  the search in line had it heard (OneOffEchoSearchTests, within 1 ms), or is dropped if that is later than its own
  flight. One-offs after: 0 to 5 ms on the busy street. The box world's search and a moving sound's search again stay
  in line.
- "host" in the placement pass was the beacons: the stairs' floor beacons paired every stair marker with every other
  each pass, 9 ms with beacons on. They are kept until a stair marker moves, turns or is renamed: 0 to 4 ms after.
- The audio thread slept 4 ms after a tick counted in whole milliseconds, so a 0.5 ms tick counted as none and the
  thread ran near 205 Hz with nothing else to do. It sleeps to a deadline 4 ms on from the last now.
- The 4.4 s stale positions were a train's voice held empty for 4 s after the train left, and one-shots, which stay
  where they happened. Neither is counted now, and the warning names the sound.
- "voice sweep" (up to 34 ms in Cody's run) does little of its own: 6 passes over 3 ms in 40 s on the city lab, none
  of it the mixer's lock. Its long passes are taken to be collections landing in it.

## Stage 9: the game loop with the pictures off it (2026-12-13)

Cody's city run with the pictures on (12-12) ran the loop at 60 to 108 Hz with worst iterations of 16 to 42 ms,
against 161 to 183 Hz and 4 to 9 ms with them off, and turning keys reached the ears late. The busy street was
measured in Release with `graphics=cpu`: the pictures' CPU side with no renderer, each frame taken as drawn the moment
it is published, and the game's loop shape, including the 250 Hz audio thread the game runs beside the loop (the
benches without the pictures step the audio frame on the loop instead). The parts are PerfProbe's (`OPENFPS_PROFILE=1`):
poll and tick, the tick's interpolation and snapshot (the lab stands still, so its SimStep is these), OtherBodies, the
audio update, the pictures, the wait and the whole iteration's work without the wait. Three runs each, 30 s after 15 s
of warming, at hour 12 and 22, on the twelve build cores; a run more than 25% off the others was thrown away, and
several were, the machine being shared with three other agents. Means and worsts across the three kept runs:

| ms an iteration | day before | day after | night before | night after |
|---|---|---|---|---|
| Loop rate | 83 Hz (75 to 91) | 170 Hz (165 to 177) | 96 Hz (95 to 97) | 158 Hz (151 to 172) |
| Work, wait excluded | 5.7 to 8.0 | 3.6 to 4.0 | 5.0 to 5.2 | 3.8 to 4.8 |
| Whole iteration worst | 50 to 69 (the old probe's work held its 12 to 16 ms wait) | 44 to 58 | 38 to 69 (with the wait) | 52 to 536 |
| Audio update (mean / worst) | 7.8 to 9.7 / 40 to 51 | 9.0 to 9.8 / 43 to 51 | 7.0 to 7.2 / 28 to 41 | 9.4 to 11.1 / 51 to 254 |
| OtherBodies | 0.33 / 5 to 9 | 0.32 to 0.36 / 12 to 14 | 0.28 to 0.30 / 5 to 10 | 0.31 to 0.35 / 9 to 15 |
| Snapshot | 0.28 to 0.33 / 6 to 10 | 0.34 to 0.39 / 10 to 22 | 0.27 to 0.28 / 8 to 21 | 0.39 to 0.45 / 9 to 17 |
| Pictures on the loop | 0.56 to 0.74 / 9.5 to 18.0 | 0.04 to 0.05 / 6 to 8 | 0.47 to 0.53 / 14.5 to 22.7 | 0.05 to 0.07 / 11 to 23 |
| The pictures' tick, now on its thread | - | 0.55 to 0.61 / 14 to 22 | - | 0.55 to 0.66 / 15 to 78 |
| Wait | 5.3 / 12 to 16 | 2.0 / 15 to 17 | 5.3 / 12 to 14 | 1.9 to 2.2 / 15 to 26 |

The loop's own work, the wait excluded, fell from 5.7 to 8.0 ms to 3.6 to 4.0 by day and from 5.0 to 5.2 to 3.8 to
4.8 by night, and its rate rose by most of the same again: the old loop slept 5 ms *after* its work, so an iteration
was the work plus 5.3 ms; the pacer sleeps to a deadline 5 ms on from the last, so an iteration is the work or 5 ms,
whichever is longer. The pictures' tick moved whole: its
0.5 to 0.7 ms mean and its 9 to 23 ms worst are now on a thread of their own, and the loop keeps only the pose and the
handoff (0.04 to 0.07 ms). The target of a worst iteration under 8 ms is not reached, and not by these moves: the
audio update, which places every source on the loop at 60 Hz, is 7 to 10 ms a pass before the change and 9 to 11
after it (this work neither sped it up nor slowed it down; the loop's rate and the shared machine moved the mean), and
its worst pass of 43 to 51 ms by day, and 51 to 254 ms at night, is the largest part of the loop's worst iteration in
every kept run. That pass is
docs/SOUND_LIBRARY_BOUNDARY.md's, not this stage's; it is the next thing to take off the loop. The 536 ms worst of
one night run is a stall of the shared machine inside that pass (254 ms), not a sum of the parts.

What changed:

- `ClientGraphicsSystem.Update` now only poses the camera (published at once, so the view never lags) and hands the
  pictures one immutable `Handoff`: the snapshot, the pose, the own id, the clock, the wind and the world time. A
  "Pictures" thread, started at the first tick with a head attached, does the rest: `Fill`, the fire frame, the sky and
  the light, the exposure, and every request, in the order the loop made them. It takes the newest handoff and never
  queues an older one, so the pictures are the newest tick behind by a fill at most; it fills only once the render
  thread has drawn the previous frame, as the loop did, so the two Filled sets are never written under a reader. The
  render thread still reads a Frame published in one Volatile write, and no seam was needed in Renderer.cs.
- The world clock the pictures read between updates is one immutable `TimeBase` record swapped with Volatile, not
  plain fields the game loop rewrites; `SetWorldTime` still publishes the new light at once.
- `OtherBodies.WalkOf` is called by the pictures' thread now, so each update publishes the walking bodies' strides in
  one lock-guarded table (a body's entry is reused, so it is not garbage); `Clear` empties it with the bodies.
- Both game loops wait through one shared `GameLoopPacer` in Client.Core: 5 ms deadlines (200 Hz, the old sleep's rate
  to a deadline), a timed sleep of what is left of the period, and a late iteration restarts the period from now
  rather than running the missed ones back to back. The rate is set by the socket and by how fresh a snapshot is when
  a sound is placed: placement is capped at 60 Hz and the fixed step is 30 Hz. Waking early on a server message was
  not done: LiteNetLib receives only inside `PollEvents` on the loop, so it would need reception moved to another
  thread, and `HandleMessage`'s world state is the loop's; at 5 ms the gain is not worth that. The probe names are in
  both heads' loops (`loop.poll`, `loop.tick`, `loop.sim`, `loop.continuous`, `loop.wait`, `loop.work`) and in
  `ContinuousUpdate` (`loop.others`, `loop.audio`, `loop.pictures`, `loop.guidance`), for Cody's next run.
- A frame filled on the pictures' thread is the frame the loop filled in line, field by field:
  `PictureHandoffTests` fills one both ways from the same snapshot and compares every body, wheel, part and car light.
  Nothing heard or seen changes; the wire hash and the door fingerprint did not move.

## Stage 10: the middle-sized collections (2026-12-12)

Measured on the busy street with no pictures (this sandbox has no GPU), Release, twelve of the machine's cores, each
run in its own process: 40 s of census and sampling after 60 s of warming, so the server's one-time room flood has
already landed. Three runs before any change: 24.5, 25.3 and 24.4 MB/s of garbage; 1.33, 1.57 and 1.57 gen1 collections
a second; 6.2, 7.7 and 5.9 ms a second paused; 6.8, 7.1 and 6.7 MB/s promoted out of gen0. A heap dump at a steady
moment held 3.6 MB in gen1: 2.74 MB of float arrays (the traced reverb's tails and its read-back), 0.32 MB of the
snapshot's own entries, 0.17 MB of network states and 0.10 MB of acoustic paths. What is promoted is mostly the traced
reverb's responses, which are `sound-cpu`'s files; the client's own share is the snapshot and the state buffers.

What changed, each exact (the same values to the bit):

- A merged world-state packet looked its states up with `FindIndex` and a lambda, which made a predicate and a closure
  for every state, about 0.7 MB/s on the street; a plain loop finds the same first match.
- The reverb buses' portal leakage was a LINQ query per bus per pass (a closure and iterators, 0.13 MB/s); a loop
  takes the same nearest portal by distance then id.
- The traced echoes made a hash set, a list, a list of leaving voices and a per-train dictionary every pass, 250 a
  second (0.2 MB/s); they are kept with the provider and cleared.
- The voice budget's candidates were a class, 0.13 MB/s of objects at 250 passes a second; they are a value now.
- A recorded take's level correction built its path and asked the disk for every voice on every attribute pass, 250
  times a second; the answer is kept by sound id until the sounds folder changes.

The code alone left the street's rate where it was to the eye (24.2 MB/s after, against 24.4 to 25.3 before; the
sites above total under 1 MB/s and the runs spread more than that). The collector's setting is what the middle
collections needed.

Server GC, in both client project files (`ServerGarbageCollection`): one heap per core, so each core's allocations
fill their own gen0 and a collection no longer walks a heap every core has been writing. The same three runs:

| Busy street, three runs | Before | After, server GC |
|---|---|---|
| Garbage | 24.5, 25.3, 24.4 MB/s | 22.7, 17.2, 21.6 MB/s |
| gen1 collections | 1.33, 1.57, 1.57 a second | 0.03, 0, 0 a second |
| Paused | 6.2, 7.7, 5.9 ms a second | 3.0, 3.4, 1.5 ms a second |
| Promoted out of gen0 | 6.8, 7.1, 6.7 MB/s | 1.7, 1.3, 1.2 MB/s |
| Managed heap at the end | | 870, 900, 932 MB |

The middle collections are at most a fiftieth of the baseline rather than a quarter, the pauses a little over a third,
and what survives into gen1 a fifth; the allocation rate is not what the setting moves (the after runs' spread is the
traffic's). A two-minute run stayed there: 6 gen0, 2 gen1 and 4 gen2 collections in 120 s, 2.4 ms a second paused and
the heap at 1.2 GB at most. The longest single pause is longer than the workstation's (52 to 99 ms against 10 to 40),
because there are far fewer of them; at a city login the load's 153 collections and 592 ms became 15 and 190 ms.

A city login (`--city-load repeat=2`; half-rate engines, since the lab keeps no table cache), one run each: 90.5 to
84.7 MB/s over the whole run, gen1 2.21 to 0.11 a second, paused 31.6 to 23.6 ms a second; load 1's collections 153 to
15, load 2's 132 to 7. The login's largest garbage is the room flood's huge scratch arrays (it rents arrays too large
for the shared pool and keeps none of them), 8.3 MB/s interleaved through the two loads, and the traced reverb's
responses; neither is in this task's files.

The rate target (halved again) is not met within these files. What is left on the street, by rate, and whose it is:

- The traced reverb's responses and read-back, 8.5 to 10.5 MB/s (`LateTailIr.FromWindowed` 5.2, `SmoothTail.BuildLate`
  1.3, `DiffuseLateIr` 1.0, `TracedReverb.ReadBack` 0.8): `sound-cpu`, whose recycling needs a count of who holds each
  response (stage 8).
- Engine-table recording, 3.3 MB/s while it records (only the first run of each model; the game reads the tables from
  disk after that): `sound-cpu`'s engine synthesis.
- The acoustic worker's path building and the engine echoes, 0.9 and 0.5 MB/s: `sound-cpu`.
- The snapshot's own entry for each moved thing, 6.5 MB/s: the data itself (stage 8), made new every frame because
  every moving thing's interpolated transform is new; reusing it needs every reader to say when it has let a snapshot go.
- The network's state arrays and the lab's own serialisation, 1.3 MB/s: the protocol and the instrument.
- The room flood's scratch arrays at a login, 8.3 MB/s: a dedicated pool for the large blocks would keep them across
  floods; the flood's answers would be the same.

Nothing heard changes: the guards were run as before, the wire hash and the door fingerprint do not move. Server GC
changes no value any system reads; it changes where the managed heaps are and how often they are collected.

Checked at the merge against the mixer, since stage 3 left a larger gen0 for its longest pause: the city login
(`--city-load warm=1 sec=20 repeat=1`, engine tables off, Release, twelve cores), workstation and server GC
alternated five times, one run on each side thrown out as disturbed (a 249 ms and a 488 ms stall, neither a
collection). Over the other four of each: blocks late 11, 4, 5, 3 against 8, 2, 3, 2; engine starves 26, 11, 0,
13 against none; paused 511 to 641 ms in all against 100 to 224; the worst gap between blocks 40, 48, 40, 41 ms
against 71, 50, 53, 43; the longest collection 14 to 26 ms against 33 to 66. Server GC is kept for fewer late
blocks and no starves, at about 10 ms more on the worst gap. `DOTNET_gcServer=0` puts the workstation collector
back for one run, without a build.

## Stage 11: the sound's CPU (2026-12-13)

Cody's city run (12-12) put the sound at 6 of the client's 10 cores: EngineRender 3.0 to 3.7, AcousticWorkerT 1.2,
.NET's thread pool 0.7 to 0.8, the FMOD mixer 0.5 to 0.6 and TracedReverb 0.47. The target was half of that with every
sample unchanged. The exact cuts below are real and safe; together they are about 2 to 3 % of the engine's CPU, and the
census cannot resolve them on the busy street. Halving the sound without changing a sample was not reachable: the cost
is per-sample engine arithmetic, Steam Audio's native tracing and the mixer's native HRTF, and each exists to make the
samples that are heard.

Measured on 2026-12-13, Release AudioLab, this branch (HEAD 404e069b) against its own baseline, the busy street
(`--busy-street out=DIR sec=40 warm=10 info`), pinned to cores 12-23 at nice 10 with both test slots held, three runs
each. The machine was shared with three other agents' builds, and the street's live content differs run to run
(41 cars, 9 borrowed, 24 machines in Cody's run), so a run more than 25 % off its pair was taken as disturbed:

| | Run 1 | Run 2 | Run 3 | EngineRender | AcousticWorkerT | engine tables | .NET TP | mixer | TracedReverb |
|---|---|---|---|---|---|---|---|---|---|
| Before | 8.54 | 8.41 | 5.73 (disturbed) | 4.12-4.17 | 1.02-1.03 | 0.91-0.92 | 0.47-0.53 | 0.42 | 0.36-0.37 |
| After | 8.54 | 6.49 (disturbed) | 8.61 | 4.20-4.31 | 0.99-1.01 | 0.89-0.90 | 0.48 | 0.44 | 0.38-0.39 |

The two agreeing runs on each side put the whole sound at 8.4 to 8.6 cores here, unmoved; the lab's engine-table
recording (0.89 to 0.92 of that) is the game's cached tables and does not appear in Cody's census. The before run 3 was
the disturbed one: the acoustic simulation reported a ray budget exceeded and the render pool had 2.78 cores. The
after run 2 was disturbed the same way (46 ms simulation, 0.66 acoustic, 3.13 engine).

The engine-only bench (`--pool-cost offline voices=16 sec=10`, one thread) is where the methods rank: 2.67
core-seconds per second of sound at the quietest baseline run (167 ms per voice-second), with StepLive 33.2 %, WaveLine
11.9 %, TemperatureFromEnergy 10.4 %, SolveValve 6.2 %, ExhaustNetwork.Step 5.8 %, RollingOctaves.Bank.Next 5.4 %,
Synthesize 3.9 %, CombustionGas.EnergyBurned 2.9 %, EnergyAt 2.7 % and EnthalpyAt 2.3 %. The shared machine put the
same bench's wall time anywhere from 2.3 to 4.0 core-seconds during these runs, so only shares of a matched trace are
used. Two matched 10 s traces of that bench (same 16 voices, before and after) kept the same total samples (65,843 and
65,668) and moved two leaves: Bank.Next 1,822 to 1,448 samples (-20 %) and WaveLine.Write 3,711 to 3,028 (-18 %).

- `RollingOctaves.Bank.Next` now filters one stage at a time with the eight octave bands as `Vector<float>` lanes,
  from a coefficient table stored stage-major. The noise stays one xorshift draw per band in the same order, each
  lane's arithmetic is the scalar loop's expression in the same order, and the band sum is unchanged. This is the
  tyre's octave bank, run twice a sample for every car and machine.
- `WaveLine.Write` skips the delay ratio and its division for a line with no steepening (every backward line): the
  delay is the constant `_d0`, and the crossing test, interpolation and output are the same.
- Tried and left out: fusing `CombustionGas.Temperature`'s energy and cp species evaluations into one helper. It was
  bit-identical but added about 3,600 samples to the same 10 s trace (the helper did not inline and its tuple stayed
  live across the products), so the fused version is not in this commit.

The output is equal to the bit: `--pool-cost render` of the lab's nine engine scenes (v8 idle and rev, i4 distant, bus
idle and pullaway, truck distant, bike rev, F1 lap, pickup inside) before and after is `--pool-cost diff`'s "Every
render bit-identical", and `EmitterStreamReplayTests`, `SpokenLinesReplayTests`, `RenderFingerprintTests` and
`PlacementThreadTests` pass unchanged (53 passed, 3 skipped). `RollingOctavesTests` and `EngineHeatFromFuelTests` pass
(24).

What is left, at today's prices:

1. Full-engine per-sample integration: StepLive, the waveguides, the temperature solve, the valves and the two
   networks, 60 % of the engine bench. Every sample is heard and the cost is mostly `sinf/cosf/sqrtf` per cylinder and
   Newton/regula-falsi solves. A lower engine rate, more table detail, or fewer full engines changes what is heard.
   All engines reduced, for scale: 2.67 to 1.14 core-seconds per second of sound on the same bench (-57 %), with the
   audible difference stage 7 measured and Cody accepted only for the quiet ones.
2. Acoustic tracing: the Steam Audio simulators behind AcousticWorkerT (about 0.7 of its 1.0 to 1.2 cores; the group
   is the worker, the main simulator, TracedEchoes' 2, LateField's 1 and up to 7 traced-reverb buses' 2 each, whose
   native threads inherit the name, 19 or more of the 29), plus `EngineReflections.FindAll` and the unindexed snapshot
   copy on the thread pool (0.47 to 0.53 cores). Fewer rays, bounces or traces per second is a different reflection.
3. The mixer's own callback: native HRTF through Steam Audio (`SteamAudioDsp.RenderCore`, 1.05 % of all samples) and
   the tails' convolutions (TailWorker 0.23 to 0.25, TracedReverb 0.36 to 0.39), native work that is the sound.
4. Threads: EngineRender runs 12 workers in the game and 6 in the lab; the sampled workers were about 90 % busy with
   synthesis, so fewer would not do the same work in the same time. TailWorkers runs 2 at Highest, polling every 1 ms
   (0.23 to 0.25 cores with the convolutions); waking them from a job signal instead is untried because the mixer must
   not take a lock. The 12 render workers on 24 hardware threads and the 29 AcousticWorkerT threads (the native
   simulators included) are threads, not cores: their CPU is the work above.
5. Small exacts left: the tyre level and cutoff are computed twice per sample (once per axle) from the same speed;
   `Spectrum.Fft` runs for each voice's 4-per-second level check; `SolveValve` recomputes `OrificeFor` and the two
   square roots per solve. None was measured above the noise.

The further reflections and paths Cody wants would be added on top of this unchanged; the tracing costs above are the
price of each additional source (a source at 4096 rays and one bounce took 46 ms against a 16.7 ms frame in the
disturbed run, so the budget, not the cores alone, is the limit).

## Stage 12: the audio update off the game loop (2026-12-13)

Stage 9 left the audio update as the loop's worst part: 8.4 to 8.6 ms a pass at 60 Hz, 37 to 85 ms at worst, with
`OtherBodies.Update` (9 to 16 ms worst) beside it every iteration. The pass now runs on an `AudioUpdate` thread of its
own. The loop publishes one immutable `Handoff` a tick (snapshot, listener, camera ears, body shelter and material,
rider, own id, clock) with `Volatile.Write`, and the thread takes the newest. Everything else the loop calls on the
audio side is a command queued in call order and applied before the next pass; what the loop reads back (the place,
the camera's place, the driver's readout, temperature and rain) is published whole by the pass. Other bodies run on
the same thread, once per handoff, before the pass. Both heads pass `audioThread: true`; tests, `AudioWarmUp` and the
city-load lab keep the pass inline, so the replays are untouched.

Measured on the busy street (Release, `graphics=cpu`, twelve cores, three runs a side, day and night): the loop's
work 3.3 to 3.4 ms a mean iteration to 0.56 to 0.61, its worst 38 to 85 ms to 22 to 28, the rate 179 to 182 Hz to
200 (its pace). The audio thread holds 0.33 cores and its pass keeps its old mean. A one-shot from the loop now waits
0.65 to 3.6 ms for the pass that places it, 22 ms at worst. `AudioHandoffTests` drive the same calls inline and
threaded and compare the emitter and step streams entry by entry: equal. The loop's worst is now the snapshot build,
interpolation and the network decode.

## Stage 13: the traced reverb's responses recycled (2026-12-13)

The traced reverb made a new impulse response every trace (`LateTailIr.FromWindowed`, `SmoothTail.BuildLate`,
`DiffuseLateIr`, `TracedReverb.ReadBack`), and they lived long enough to be promoted. Each tracer now keeps a
`ResponsePool`. A convolver holds a response while it plays it or fades to it; the tracer retires a replaced response
with a stamp taken from the reverb DSP's started-block count after the new one is published, and pools it once the
finished-block count has passed the stamp and nothing holds it. The mixer takes no lock and allocates nothing. A
stage that is freed lets go of its responses. `ResponsePoolTests` build runs of responses fresh and recycled and
compare every sample, and check that a field being faded to is not pooled.

Busy street (Release, `sec=40 warm=60`, gc-verbose, three alternated pairs): garbage 26 to 27 MB/s to 18 to 19,
middle collections 1.0 to 1.2 a second to 0.23 to 0.28, paused 9.1 to 9.5 ms a second to 6.7. The four response sites
are gone from the allocation trace. City login (`--city-load warm=1 sec=20 repeat=1`, engine tables off, six pairs):
late blocks 7.7 against 10.3 on average, the worst gap unchanged at 38 to 45 ms. Bursts of engine starves (hundreds a
second for five seconds) came on both sides alike while another agent's lab ran outside the test slots.

What is left on the street: the snapshot's own entries, about 9.4 MB/s, now the largest; the engine tables' recording
in the lab; the network's state arrays. At a login, the room flood's scratch arrays (`OpenFPS.Geometry/Triangles/
RoomFlood.cs`): about 25 MB/s in the shared pool's rents and the flood's own grids.

## Stage 14: the snapshot's entries hold only the motion (2026-12-13)

Stage 13 left the largest garbage in the client as the snapshot's own entries: 9.4 MB/s sampled on the busy street,
almost all of it the `Entry<int, EntitySnapshot>[]` a `Dictionary` keeps behind each snapshot (`ClientWorldState.
BuildSnapshot`, `EntityTable`), and `WorldSnapshot` itself about 0.9. Exactly measured on the building thread, one
street snapshot cost 45.0, 45.0 and 45.0 KB for 286 entries: the whole of every placed thing, its transform scale,
wheels and switches included, copied again every frame, and the dictionary's node round it.

What the server moved is now held as its motion alone: id, position, rotation and velocity, over an `EntityFrame` the
snapshots share until the server says something different about it (the transform's scale, whether it is placed yet,
tyre demand, switches, lever, grounding and wheels). The entries are kept sorted by id once the builder seals the
table, and found by a binary search; an entry set whole, by a slide or a test, still wins. The base, the moving list
and the three id lists are as stage 8 left them. The frame is made on the snapshot build, under its lock, and is
immutable after; a map clearing or a thing leaving drops its own. `SnapshotDeltaTests` build a run of 48 snapshots with
states, wheels, slides, definitions arriving and a thing removed, twice: once the new way, and once with the base
rebuilt from every definition each step, which is the full copy the old build stored. Every entity's every field, the
moving list, the audible, region and marker lists and the slides compare equal; `SnapshotSharingTests`,
`HotPathTests`, `AudioHandoffTests`, `PictureHandoffTests` and `PlacementThreadTests` pass unchanged, and so do the
three sound replays.

Busy street (Release, `sec=40 warm=60`, twelve cores, three alternated pairs of builds, read by a counter around
`BuildSnapshot` and by the collector's own figures): the snapshot's allocation 45.0, 45.0, 45.0 KB a build to 18.8,
18.8, 19.2 (42 %), 12.1 to 12.6 MB/s to 4.4 to 5.1. The whole process: garbage 19.6 to 20.7 MB/s to 11.4 to 13.2,
gen0 collections 2.35 to 2.45 a second to 1.35 to 1.57, gen1 0.30 to 0.20 to 0.25, paused 5.4 to 5.6 ms a second to
3.7 to 4.7. The lab's loop builds 270 to 286 snapshots a second here; the game builds one per 30 Hz fixed step,
because only `SimStep` advances the interpolation (`UpdateInterpolation`) and `ContinuousUpdate` reads the same one
(the build is stamped by the world version). The count per build is therefore the game's comparison.

With the pictures' CPU side, day and night, three runs a side (a run more than a quarter off its pair was thrown out and
run again): the loop's own work a mean 0.49 to 0.58 ms an iteration before and 0.47 to 0.51 after, the snapshot's part
0.21 to 0.26 ms before and 0.19 to 0.22 after, interpolation 0.21 to 0.23 either way, the network decode 0.004 to 0.010
before and 0.004 to 0.006 after. The target of a worst iteration under 8 ms is not reached, and
not by the snapshot: the lab now records the slowest iterations with how much of each the collector paused the
process. Iterations of 9 to 29 ms took the time in one part with 0 ms of collection pause in them (a snapshot build of
28 ms against its 0.23 ms mean, an interpolation of 15 ms, a picture handoff of 14 ms), and iterations of 7.7 to 20 ms
had 2.0 to 15.5 ms of collection in them. The parts' own means are the same as before; the stalls are the thread not
running on this shared machine, and collections landing in a part. A run with a 256 MB gen0 budget (0.2 collections a
second, against 2.4) still showed 25 to 27 ms snapshot builds, so its own work is not the worst part.

City login (`--city-load warm=1 sec=20 repeat=1`, engine tables off, three alternated pairs): late blocks 5, 4 and 5
to 2, 3 and 2; the worst gap 45, 37 and 38 ms to 33, 45 and 38; the collections in a load 25, 25 and 26 to 13, 13 and
13.

What is left on the street, by rate: the sound's arrays (3.5 MB/s, the traced reverb's `Single[]`), the network's
decoded state arrays (0.9), and the snapshot's motion arrays (4.9 sampled). The wire hash moved from 30225ed3b373 to
629f28ae60b3, because it hashes every source of `OpenFPS.Common` and `EntityTable.cs` is one; the wire format is not
changed, and the door fingerprint stays 86b7d2f299bb.

## Stage 15: the room flood's scratch (2026-12-13)

At a login the room flood (`RoomFlood.Flood`, `RoomCells.From`) was the largest garbage. It rented its claim and
state arrays from the shared pool, whose buckets cap the size they keep, so a city block's arrays were dropped; and
every cluster, every block growth and every flood made a fresh claim, state, sky columns, queue, room bounds,
lining arrays, page grids and lists. Large arrays go on the large-object heap and are collected only by full
collections, which is when the mixer plays.

Each flood worker now rents a `Scratch` at the start of its thread and returns it at the end: the claim and sky
columns, queue and side lists, room bounds and counts, the sets of rooms meeting, touching openings, opening and sky
cells, the lining arrays, the group dictionary and cell lists. A pool keeps them for the next flood, keyed by origin
and bounded (a flood with no cache gets a private pool that dies with it). Two floods do not share one: a worker has
one scratch, and a block is only ever that worker's. Growth moves the state and claim in place when the array
already holds the new block, copying rows from the top down and clearing the added slab after, so a kept grid grows
without a new one; otherwise it takes a spare or makes one. The per-room run lists are made at their exact length
after a first counting pass. `RoomCells.From` builds the air and wall spans in the worker's lists too; only the
`Span[]` handed out is new.

The page store is kept too, while the same world, layers, origin and openings flood again - the client's near rooms
then all its rooms, and the same city on the next load. It is compared exactly on every instance's shape signature,
owner, place and turn and on the openings, so the kept pages can never be another geometry's; floods reading it are
counted, and when the world changes its pages go back to a bounded pool of page arrays and opening dictionaries. A
page raster and block are one per worker thread, and the openings near a page are found in that thread's list
instead of a new set, sort and closure.

Measured on Release, twelve cores, a city login (`--city-load warm=1 sec=20 repeat=2`, engine tables off) with
gc-verbose, three runs; the medians:

| | before | after |
|---|---|---|
| allocation, whole run | 5,090 MB, 105 MB/s | 3,200 MB, 68.5 MB/s |
| the flood's sites | 3,346 MB | 1,229 MB |
| `ushort[]` / `Solidity[]` | 673 / 467 MB | 256 / 160 MB |
| `Span[]` / `Run[]` | 656 / 208 MB | 306 / 76 MB |
| gen0 / gen1 / gen2 collections | 153-156 / 102 / 14 | 114-115 / 78-79 / 11 |
| paused, load 1 / load 2 | 593 / 566 ms | 244 / 146 ms |
| longest pause, load 1 / load 2 | 20 / 23 ms | 18 / 12 ms |
| large-object heap at the end | 1,432 MB | 1,166 MB |
| flood, server | 1,095 ms | 801 ms |
| flood, near / all, load 1 | 979 / 4,570 ms | 601 / 2,600 ms |
| flood, near / all, load 2 | 1,073 / 4,405 ms | 519 / 2,432 ms |

The mixer on three alternated `repeat=1` pairs: blocks late 4, 4, 2 before and 2, 2, 2 after; the worst gap 44 to 51
ms before and 35 to 43 after; starves 0 to 7 before and 0 to 3 after. The answers are the same to the bit:
`RoomFloodTests` floods a run of maps (small rooms, a room three metres across, that room twice, the city, then a
small room again) both with no cache and with one cache kept, and compares every room, run, lining, cell, span,
opening and wall-cell answer exactly; the other flood tests and the replays pass unchanged.

Re-run after merging on top of stage 14, without the GC trace (which slows garbage-heavy code and so made the times
before look worse): three alternated `repeat=2` city logins each way. The client's whole flood 3,189 to 3,522 ms
before and 2,649 to 3,046 ms after (medians 3,320 and 2,850, 14 % less); its near rooms 640 to 734 ms before and 544
to 665 after; the server's 1,022 to 1,116 ms before and 934 to 1,097 after. Blocks late 1+3, 3+3, 2+2 before and
3+0, 0+0, 3+0 after. The allocation and pauses are the gain; the time is a smaller one than the table's.

What the trace still shows is mostly live, not garbage: the first claim and state arrays of each worker (about 26
MB/s) and the answers handed out (the `Span[]` and the rooms' `Run[]`). The arrays a flood pays for and drops are now
its growth spares and the pages of a world that changed. Making the flood ahead with the map bake (docs/
BAKE_AND_SCHEDULE.md, decision 2) would take even the first fill off the login.
