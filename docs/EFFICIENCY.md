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
