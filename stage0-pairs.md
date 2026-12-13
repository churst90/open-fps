## Stage 0, the routes and the pairs (measured 12-13 on the city)

Instrument: `OpenFPS.AudioLab --bake-pairs [map=city] [part=a,b1,b2,b3,b4,b5] [seed=1] [perband=60] [listeners=] [repeats=] [blisteners=] [llisteners=]`
(`OpenFPS.AudioLab/Spikes/BakePairsSpike.cs`). Read only: no library hook was added (the tile cache's two internal
maps are read by reflection). Run on CPUs 12-23, nice 10, `DOTNET_PROCESSOR_COUNT=12`, release build. Every cost
below is one thread unless it says otherwise (the worker's trace is one thread; the late field has one thread of its
own). Spots are printed as /tp types them (x east, y north, z height). Nothing here moves a stream, render, wire
hash or door fingerprint.

The city: 9,779 static definitions, 6,753 scene boxes (532 door leaves), 741 region entities, play area 1040 x 920 m.

### A. The routes through openings

Build, one thread:

| build | time | note |
|---|---|---|
| whole, from the box list | 43 ms median (36 to 57) | index 20, solids 4, openings derived 3, sides 6 |
| tile by tile, cold cache | 41 ms | plus the triangle store itself, 33 ms, which Steam Audio's tiles share |
| tile by tile, warm cache, nothing changed | 12 ms | 776 kept |
| one box moved 0.3 m (at /tp -20.9 -102.7 0.0) | 28 ms | 120 openings derived, 656 kept |

- 13 tiles (250 m), 59.7 openings a tile on average, so about 3 ms a tile cold. 776 openings (532 door, 181 open
  face, 63 doorway), 0 problems.
- Deterministic: two whole builds and two cold tiled builds hash identically (plain positional serialisation,
  SHA-256); a warm tiled build equals a cold one. Whole against tiled differ in the door-dependent bytes only; the
  fixed-geometry bytes hash the same (F669BBC789AB).
- Size, plain form: 105,354 bytes for 776 openings and 515 nodes (136 bytes an opening). Fixed geometry 70,158,
  door-dependent 26,972, room absorption areas 8,224. The scene's solids are not stored again.
- What a door changes. All 532 leaves swung open: Tau, LeafCover, Gaps and the contents of the opening change in all
  532 door openings; the fixed fields (centre, normal, extents, nodes, A side) in none; the room absorption areas
  (the openings' area times Tau counts in them) change in 502 of 515 nodes. So a door switch holds, per door opening,
  Tau (3 floats), LeafCover, Gaps (3 floats), and the absorption of its two nodes: 52 bytes plain, 28 KB for the whole
  map. The graph's fixed part (openings, nodes, frames) does not depend on doors at all.
- The reach of an opening, for a per-cell hash: the tiles its box touches, median 2, p90 3, max 5 (250 m tiles); the
  box's diagonal median 12.5 m, p90 29 m, p99 270 m (the 1 % are open faces of large regions).

Route queries, 600 sampled pairs, 150 in each band, listeners half out of doors and half in rooms:

| straight distance | route found | query when found (median / p90 / max) | route length (median / p90 / max) |
|---|---|---|---|
| 3-10 m | 30 of 150 | 8 / 1960 / 7750 us | 8.9 / 99 / 140 m |
| 10-30 m | 64 | 10 / 1230 / 2190 us | 32 / 129 / 183 m |
| 30-100 m | 68 | 64 / 1150 / 2040 us | 114 / 181 / 258 m |
| 100-300 m | 58 | 47 / 300 / 1660 us | 248 / 322 / 412 m |

- A pair on the same node, or with no route, costs under 1 us; the source's side alone 0.9 us median, one more ear
  with the side held 0.04 us median (p90 25 us). The worker-side measurement in B has routes at 28 us median (90 us max)
  for different places.
- Of the 220 found routes, 143 evaluated the 4 routes allowed, 33 only one. Route length against straight distance:
  median 1.36, p90 4.4, p99 15, max 17.
- "Within reach" for a route has to be the route's length, not the straight distance. A pair 3-10 m apart through a
  wall has a route of 99 to 140 m (p90 to max); one 100-300 m apart has up to 412 m. A cell's hash must hold the
  openings whose route could still be heard, that is, within the audible range along the route.

### B. The per-pair parts

Cost of one part, one thread, 160 pairs (40 in each distance band):

| part | median | p90 | p99 | max |
|---|---|---|---|---|
| Steam Audio direct trace (16 occlusion samples, 8 transmission rays), per source in a batch | 10.7 us | 13 us | 14.5 us | 14.5 us |
| BarrierGains | 0.8 us (a clear line stops early) | 482 us | 844 us | 1.3 ms |
| SimulatorCorrection | 0.4 us | 2.9 us | 14 us | 27 us |
| Route, different places | 28 us | 40 us | 67 us | 89 us |
| early reflections, triangle world | 363 us | 1.27 ms | 2.1 ms | 4.4 ms |
| early reflections, box list | 586 us | 1.9 ms | 2.3 ms | 2.3 ms |

- BarrierGains by band, median / p90: 3-10 m 0.3 / 124 us; 10-30 m 0.4 / 379 us; 30-100 m 165 / 476 us; 100-300 m
  339 / 679 us. Early reflections by band, median: 162, 184, 305, 1076 us.
- The worker end to end, one worker thread: 48 sources against one ear, 1.74 ms median a source (p90 3.3 ms); a source
  alone in a tick, 1.06 ms median (the latency floor). So a pair costs about 1 ms today, and nearly all of it is the
  barrier search and the early reflections; the direct trace is 1 %.
- The late field: one trace run, 4096 rays and 48 bounces on its own thread, scene without open ground: 1 source and
  the reference 34 ms median (p90 69), 4 sources 57 ms, 16 sources 155 ms (p90 249, max 373). That is about 10 ms a
  source at 16, the most expensive per-pair part by ten times.

The pair space (b2). Floor area is summed from the geometry, not sampled: a vertical ray down every 1 m column of the
play area (956,800 rays, 9 s on 12 threads), every crossing of the movement layer, and a crossing counts as floor when
it is the top face of a solid entered from outside any other solid, its normal is within 45 degrees of up, and nothing
counted lies within 1.8 m above it. Standable area is 1.07 km2 (the play area is 0.96 km2: the upper floors count
again).

| | out of doors | in a room |
|---|---|---|
| ground floor (below 2.5 m) | 920,250 m2 | 32,304 m2 |
| above it | 38,102 m2 | 75,193 m2 |

Per storey of 3.2 m, out of doors / in a room: 0: 920,274 / 32,313; 1: 8,133 / 27,840; 2: 17,431 / 8,671; 3: 2,695 /
16,996; 4: 5 / 8,665; 5: 9,814 / 13,012. Rooms are 10.1 % of the standable area (107,497 m2), not the 3.4 % of the
earlier point sampling (which counted hollow building interiors as standable ground and so also the 98.9 %).

Cross-check against the 741 region entities. Their own plan areas (size.X x size.Z, overlapping) sum to 189,783 m2 on
the ground floor and 86,296 m2 above, but 237 of the 741 are open-air places by the opening graph's own test (streets,
parks, yards: 156,014 m2 of the ground-floor figure), and 504 are rooms: 33,768 m2 on the ground floor and 77,107 m2
above. The geometry finds 32,299 m2 (96 %) and 75,198 m2 (98 %) in those rooms, and every room has floor found. The
190,000 m2 was mostly open air, which is why the room share is small. By size class (entities, own area, floor found):
corridor 51 / 7,781 / 7,249 m2; hall 570 / 255,495 / 249,384 m2 (of it 91,809 in rooms; 356 halls are rooms, the rest
open-air places); small 118 / 12,753 / 10,916 m2; stairwell 2 / 49 / 52 m2.

Audible reach (Loudness.AudibleRange, 0.45 compression): footsteps and voices 374 m, a car or shout 1365 m, a horn or
gunshot the 3000 m cap.

Pairs = listener points x source points within the reach (source density the map-wide standable density, edges
ignored). Bytes: barrier 5, route 7, late 4 (16 all three). Time at 1 ms a pair (the worker's cost, without the late
field) on 10 cores:

| spacing | reach | listener points | pairs | per 100 m cell | 16 B a pair | time at 1 ms, 10 cores |
|---|---|---|---|---|---|---|
| 2 m | 30 m | 266,000 | 2.1e8 | 2.2e6 | 3.4 GB | 5.8 h |
| 2 m | 100 m | 266,000 | 2.3e9 | 2.4e7 | 37 GB | 65 h |
| 2 m | 300 m | 266,000 | 2.1e10 | 2.2e8 | 336 GB | 583 h |
| 4 m | 30 m | 66,600 | 1.3e7 | 1.4e5 | 0.21 GB | 0.4 h |
| 4 m | 100 m | 66,600 | 1.5e8 | 1.5e6 | 2.3 GB | 4.0 h |
| 4 m | 300 m | 66,600 | 1.3e9 | 1.4e7 | 21 GB | 36 h |
| 8 m | 30 m | 16,700 | 8.2e5 | 8.6e3 | 0.01 GB | 0.0 h |
| 8 m | 100 m | 16,700 | 9.1e6 | 9.5e4 | 0.15 GB | 0.3 h |
| 8 m | 300 m | 16,700 | 8.2e7 | 8.6e5 | 1.3 GB | 2.3 h |

The full pair space is too big at 2 m at any reach over 30 m, and at 4 m beyond 100 m. The late field at about 10 ms a
source multiplies those times by ten. The indoor-only bake, late field alone (4 bytes a pair), listeners in a room
only (107,497 m2): listener grid 4 m is 6,719 listeners, 8 m is 1,680. Sources on an 8 m grid, counting every standable
source point within the reach: within 30 m 49 sources a listener, 3.3e5 pairs (4 m grid), 1 MB, about 1 core-hour of
late-field time; within 100 m 547 sources, 3.7e6 pairs, 15 MB, 10 core-hours (1 h on 10 cores); the 8 m listener grid
within 100 m is 9.2e5 pairs, 4 MB, 0.3 h on 10 cores. The late field answers only for sources in the listener's own
place (LateCandidates takes sources whose TargetRegionId is the listener's), so a bake keyed to the room needs far fewer
sources than the map-wide count: the figures are an upper bound.

Determinism (b3, b4):
- Barrier, direct and early reflections are deterministic: the same pair asked twice through the worker gave the same
  answer in all 60 of 60 asks, 0.00 dB in every band.
- The late field is not exactly. Live against live, 4 traces of the same 114 pairs (30 listeners, half in the open; 288
  pairs had answers, 174 of them no late energy in any trace; 12 of 30 listeners, out in the open, got no answer; indoors
  see b5 below, where no listener was silent and no pair had no energy): ratio
  difference between any two traces median 0.07 dB, p90 1.28 dB, p99 8.2 dB, max 47.5 dB; 85 % within 1 dB, 74 %
  within 0.5 dB. Direction, largest angle from the traces' mean: median 0.1 deg, p90 33 deg, p99 107 deg. Directivity
  range p90 0.11. Three pairs came out bit for bit equal. The answer is one broadband energy ratio plus a direction, not
  octave bands, so a per-band JND cannot be tested on it. By distance (10-30 m, 53 pairs): median 0.17 dB, p90 1.3 dB;
  30-100 m: p90 4.6 dB.

Baked against live (b4): the direct answer's three band gains, the nearest grid points blended bilinearly in dB at
each end (up to 16 pairs), 386 off-grid pairs at 50 listeners, asked through the worker. Share of pairs with all
three bands within 1 dB; "room" is the same blend with only the corners in the point's own room or open air.

| spacing | all | clear (225) | under cover (129) | against a wall (23) | doorway (2) | blocked (6) | worst error |
|---|---|---|---|---|---|---|---|
| 2 m | 89 % (room 90 %) | 100 % | 78 % | 33 % | 0 % | 83 % | 17.3 dB |
| 4 m | 82 % (room 84 %) | 99 % | 57 % | 33 % | 0 % | 50 % | 27.0 dB |
| 8 m | 71 % (room 81 %) | 98 % | 33 % | 11 % | 0 % | 50 % | 44.1 dB |

- Per band, all pairs, within 1 dB at 2 / 4 / 8 m: low 93 / 85 / 74 %, mid 95 / 90 / 81 %, high 95 / 90 / 80 %. The
  low band is worst.
- The live answer has no spread to hold against this (0.00 dB), so every miss is bake error.
- Worst cases, /tp (listener to source): 26.1 67.0 12.4 to 30.1 56.7 12.4 (17 dB at 2 m, against a wall, upper floor);
  -20.0 192.0 9.4 to -21.8 198.1 9.4 (27 dB at 4 m, against a wall); -6.1 240.0 0.2 to -11.6 235.3 0.1 (44 dB at 8 m,
  against a wall); 197.3 137.8 0.2 to 199.5 129.6 0.1 (30 dB at 8 m, under cover).
- Bearing error, median / p90: 0.04 / 0.8 deg at 2 m, 0.16 / 6.4 deg at 4 m, 1.0 / 21 deg at 8 m.
- The late field, listener on a grid point, source between four grid points (24 / 39 / 20 pairs at 2 / 4 / 8 m, out
  of doors and in): ratio within 1 dB of a live trace in 71 / 69 / 40 % of the pairs. That blend mixed zeros with
  non-zeros (a corner with no late energy blended in, errors of 22 to 72 dB at p99), the rule b5 below corrects.

The late field indoors (b5, `part=b5 lspacing=4|8`), the repeat asked for. Listeners in rooms only (the 504 rooms),
off the grid, 8 sources each in the listener's own room at the same floor (1.5 to 26 m away), bilinear blend in dB
over the four listener corners and four source corners (8 m source grid), each corner a live trace from the grid
listener to the grid source; a corner with no late energy is never blended with one that has some (it would be flagged
and the pair left unscored). A second live trace at the real listener and sources sits beside it. One late-field
thread, 4096 rays, 48 bounces, 400 ms refresh.

| listener grid | pairs | baked vs live within 1 dB | median / p90 / max error | direction median / p90 | live vs live within 1 dB | live vs live median / max |
|---|---|---|---|---|---|---|
| 4 m | 201 (hall 150, small 51) | 80 % | 0.49 / 1.89 / 3.33 dB | 39 / 69 deg | 100 % | 0.08 / 0.46 dB |
| 8 m | 202 (hall 166, small 36) | 77 % | 0.41 / 2.21 / 4.30 dB | 42 / 83 deg | 100 % | 0.09 / 0.38 dB |

- By room size, within 1 dB: 4 m grid hall 81 %, small 78 %; 8 m grid hall 79 %, small 67 % (small rooms are the
  worst, and the least covered). Corridors (45 rooms) and stairwells (2) gave no pair at all: the 8 m source grid
  has no point inside them (a corridor is under 3.5 m wide, a stairwell under 60 m2), so a baked 8 m source grid
  answers nothing there and the live trace stays; the instrument counted 236 (4 m) and 393 (8 m) listeners or sources with no usable corner
  (all corridors and stairwells, most small rooms, some halls), against 118 and 166 listeners that gave pairs.
- The flags: indoors no listener was silent (the reference always gathered energy) and no pair had zero late energy
  (all 403 pairs scored), so the zero rule never fired here. It matters outdoors only.
- The live trace repeats to 0.08 dB median and 0.46 dB at most indoors (100 % within 1 dB), tighter than the
  85 % over the earlier mixed sample, whose spread came from the open-air pairs. The baked ratio is therefore
  about 0.4 to 0.5 dB off on a typical pair and 2 to 4 dB at the worst, and the bake error, not the trace's noise, is
  what decides.
- The direction is not bakeable this way: blending the corners' direction vectors gives 39 to 42 degrees median off
  the live direction (p90 69 to 83), probably because each corner's direction points from a different listener position (not tested).
  Store the late ratio, and compute the direction live (or per listener cell, not per pair).
- Worst five (4 m grid, hall unless said), /tp listener to source: 3.3 dB -14.2 -31.3 3.4 to -17.8 -22.9 3.4 (9.1 m);
  3.3 dB 26.1 194.0 3.4 to 22.1 201.7 3.4; 3.1 dB -14.2 -67.0 15.4 to -18.2 -72.5 15.4; 2.9 dB small 26.1 -86.1 3.4 to
  22.1 -89.9 3.4; 2.8 dB 14.4 47.5 24.4 to 18.5 52.8 24.4. Worst five (8 m grid): 4.3 dB -14.2 -31.3 3.4 to -17.8
  -22.9 3.4; 3.0 dB small -369.0 109.4 0.2 to -368.0 112.9 0.2; 2.9 dB small 26.1 -34.9 9.4 to 22.1 -31.4 9.4; 2.9 dB
  14.4 194.0 9.4 to 18.4 200.7 9.4; 2.7 dB -14.2 -67.0 15.4 to -18.2 -72.5 15.4.

The open-air "no answer" (12 of 30 listeners), from the code. It is the reference source gathering nothing, so the ratio
is undefined. `LateField.Trace` (OpenFPS.Audio/SteamAudio/LateField.cs, line 197) puts a reference source at the listener
as slot 0 and writes each answer as the source's late energy divided by the reference's; when the reference's own late
energy is not above 1e-12 (or its measure fails), which is what a listener in the open gets (rays leave and nothing
comes back; the listener scene has no open ground), the trace returns without writing any answer, and the
previous answers are left in place with their old time and place. What the game plays: `UpdateLateField` in
FmodAudioProvider asks only for sources of the listener's place; an old answer is rejected by `SpeaksFor` (its place
is not the listener's, or older than 3 s), so no source has an own answer; `LateLaw` fits the place's law only from
at least two fresh answers more than 1.5 m away, so the law is NaN; `LateSend` therefore falls to the stand-in:
min(d, 1) x max(d, 1)^enclosure, the listener's measured enclosure (clamped to 0..1; at 0 the send is 1 for any
source past a metre, the direct sound's level with no late distance fall), and the lean (`_tailBias`) eases
to zero. The open-air tail is thus the enclosure-driven stand-in, never a blend of an undefined ratio.

### C. What to bake and what to keep live

- Routes: do not bake the routes per pair. The graph builds in 43 ms (tile by tile 41 ms cold, 12 ms with nothing
  changed, 28 ms for a moved box), is 105 KB, and a route query is 28 us. Keep the graph live; the bake's part is the
  fixed side keyed per cell (70 KB for the whole map), and a door switch holds 52 bytes a door opening plus the
  absorption of its rooms (502 of 515 change when doors move, so the absorption must be recomputed from the switch,
  not stored per door). A route's reach is its length: key the cell on the openings within the audible range along
  routes, which can be four times the straight distance.
- Barriers and the direct answer: 4 to 8 m grids hold for clear pairs (98 to 100 %) and not for the hard points (under
  cover 33 to 78 %, against walls 11 to 33 %, doorways 0 %). The live cost is small (about 1 ms with everything, 0.8 us
  median when the line is clear). A bake of the barrier alone at 8 m / 100 m is 8.5e6 pairs, 43 MB at 5 bytes; at
  4 m / 100 m 1.4e8 pairs, 0.7 GB. Worth it only as a first answer for clear lines, with the live search kept for any
  pair that is not clear, near a wall or under cover (the instrument's kinds can be decided from the geometry at
  bake time, and stored as a flag in the cell). The rest stays live, paced by significance.
- Late energy: the one worth baking, because it is the costliest by ten times (about 10 ms a source against 1 ms for
  everything else), and indoors a baked ratio is 0.4 to 0.5 dB off a live trace at the median (77 to 80 % within 1 dB,
  worst 3 to 4 dB) against 0.08 dB between two live traces. Bake the ratio per listener cell for rooms at a 4 m
  listener grid and an 8 m source grid (6,700 listeners, 3.3e5 pairs within 30 m, megabytes), keep the live trace for
  an unbaked or hard point, corridors, stairwells and small rooms (no 8 m source corner inside them), and the
  direction (a blended direction is 40 degrees off). Store "no late energy" as a flag and never blend it with a
  non-zero (it did not occur indoors here; out in the open the reference gathers nothing and the field says so by
  giving no answer).

Surprises:
- Barrier answers are far cheaper than expected when the line is clear (0.8 us median) but 0.3 to 1.3 ms when it is
  not, so the cost is in the minority of hard pairs, not spread evenly.
- The late field's reference at the listener gathers nothing in the open (12 of 30 listeners): the field is a room
  property, and a street listener has no late answer at all; the game falls back on the enclosure stand-in there.
- Same-room corner selection barely helps at 2 and 4 m (error is from position inside a room and under overhangs, not
  from corners through walls) and helps at 8 m (71 to 81 %).
- The 190,000 m2 of region entities on the ground floor is mostly open-air places (156,000 m2 of it); the rooms hold
  34,000 m2 there and the geometry finds 96 % of it. Rooms are about a tenth of what can be stood on.
