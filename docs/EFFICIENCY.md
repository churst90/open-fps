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
