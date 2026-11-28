# Sound levels from published measurements

The plan for every sound in the game to take its level from a published measurement of the real thing, with the
physics moving it from moment to moment, and a test that checks the two agree. Nobody sets a level by hand.
Written 2026-11-27 from Cody's direction and the survey in [HAND_SET_LEVELS.md](HAND_SET_LEVELS.md). Nothing is
built.

## Contents

1. Summary
2. Cody's direction
3. The rule: a card, a driver, a check
4. What does not change
5. The first case: road vehicles, and the economy car at cruise
6. Cards to find, by group
7. Stages
8. Decisions for Cody
9. Sources

## 1. Summary

- Each kind of thing that makes sound has a card: a published measurement of the real thing, with its level, the
  distance it was measured at and the state it was in. At least its top state; its everyday states too where they
  are published (a car standing, passing at 50 km/h, accelerating).
- Each sound has a driver from 0 to 1: how hard the thing is working now, against the card's top state. 0 is
  silent; 1 is the card's top level. A car's driver is its engine and its speed; a door's is how hard it was
  shut; a squeak toy's is how hard it was squeezed. Two things at 1 are not equally loud: each 1 is its own card's
  level, and the game plays them at their real difference.
- Between 0 and 1 the level comes from the thing's own model where it has one (the engine, the tyres, the jets,
  water, fire). Where it has none, from the way its sound is made: energy for a knock or a slam, flow speed for
  air and water. The first-principles laws of the earlier plan are kept only for this, and to fill a state no
  card has.
- A test checks every kind against its card. A model that misses a published state by more than the tolerance
  fails, and the failure points at the part of the model that is off. It is never fixed with a gain.
- A kind with no published measurement borrows the nearest real thing's card (same mechanism, similar size and
  material, scaled by size), and is marked borrowed so it can be checked by ear.
- Propagation stays as it is. Echoes, reverb and outdoor reflections already follow the level that leaves the
  source, so a right level gives right reflections with nothing set by hand.
- The first case is the road vehicles. Their cards are published at three states (standing, accelerating past,
  steady at 30 to 70 km/h). The economy car at 50 km/h fails today: its engine is 17.5 dB under its tyres where the
  amended CNOSSOS table puts 6.9.

## 2. Cody's direction

Cody, 2026-11-27, first: "sound in general should be implemented with properties of sound that follows the
object ... each thing that produces sound that is created should also have the resulting sound to adjust in volume
without anyone having to set this variable manually", and "this isn't just for vehicles, this is for anything in
the game that is made that makes sound."

Then, on the first version of this plan (one physical law per mechanism): "could we find published measurements
and then build a volume scale from 0 to 1, 0 being silent 1 being full volume and then as the thing produces more
noise like a car revving it would dynamically jump in volume ... a squeak toy is quieter than a jet engine but
should still have a 0 to 1 scale ... a backfiring car is loud, or the higher the bike revs the louder it gets and
thus correct outdoor reflections would fall out as a result without manual adjustment of everything." Decided:
"yes please write the plan this way i think it might be more realistic."

Why this is better than laws alone: half the constants a first-principles law needs are not published, while
measurements of real things are. A law still gives the shape between measured states.

## 3. The rule: a card, a driver, a check

### The card

A card is data, one per kind of thing, read by the game and by the tests:

- what was measured, and the source (author or standard, table or clause, and whether it was read in full);
- one or more states, each with its level, its weighting (A-weighted or flat), its distance, and the state's
  physical description (rpm and load, speed, impact energy, input power, vocal effort);
- which state is the top (driver 1);
- borrowed or not, and from what.

A card never holds a gain or a trim. If a source gives a range (cars of a class vary by several decibels), the card
keeps the range and the check uses it.

### The driver

The driver is a physical quantity the thing already has, as a fraction of its value in the card's top state:

| how the sound is made | driver | level between 0 and 1 |
|---|---|---|
| a model exists (engine, tyres, jets, water, fire, rotors) | the model's own state: rpm, load, speed, flow, heat | the model's output; the card checks it |
| an impact (knock, slam, step, drop, squeeze) | impact energy | 10 lg of the energy fraction: twice the energy, 3 dB |
| flow past a body (a fan, wind, a whistle) | flow speed | the dipole law, 60 lg of the speed fraction |
| a pulsing flow (exhaust, a burner) | flow speed | the monopole law, 40 lg |
| a jet | jet speed | Lighthill, 80 lg (already the game's law) |
| a loudspeaker, horn or siren | input power | 10 lg of the power fraction |
| a voice | vocal effort | the card's own effort states |
| an explosion (gunfire, a backfire) | the energy released | 10 lg of the energy fraction; a backfire is its own card, not a point on the engine's |

A driver of 0 is silent. A state below the top is wherever the physics puts it: a car's idle is not 0, it is the
idle the engine model makes, and the card's idle state checks it.

### The check

One test per card. For a kind with a model, the model is run at each state on the card (in AudioLab, with the
instruments that measure it today) and its level at the card's distance and weighting is compared. For a kind
without a model, the check is that its played level at driver 1 is the card's level.

- Inside the tolerance: passes.
- Outside: fails, naming the state and the gap. The fix is in the model's physics, found by following the sound
  stage by stage, as HAND_SET_LEVELS.md Part B does for the economy exhaust. A gain to pass the test is not a fix.
- A ratchet counts the kinds without a card and the borrowed ones; the count can only fall, and a new sound with
  neither a card nor a borrowed one fails.

## 4. What does not change

- The way to the ear: spreading from the source's size, ISO 9613 air, ground, walls, blocking, other vehicles,
  reflections and the traced reverb. Nothing in it is per kind. The open part, a moving source louder ahead and
  quieter behind, is todo item 2 and applies to everything that moves.
- Playback: one compression about a pivot (70 dB, 0.45, ceiling 112), with distance falling at its full rate. The
  per-kind working distance of rule (e) (1.2 m a person, 7.5 m a vehicle) can come from the source's size instead,
  by ISO 3744's measuring radius (at least twice the source's size, never under 1 m). That is stage 6, measured
  before anything changes.
- Approved sounds. A card that disagrees with an approved sound is a finding brought to Cody with renders, not a
  change made quietly.

## 5. The first case: road vehicles, and the economy car at cruise

### A vehicle is three sources

Cody, 2026-11-27: "vehicles are 3 things: wheel noise on the ground whatever that ground is. you have the engine
noise itself and then you have the exhaust and that exhaust comes out of a pipe(s) and those are I would guess
slightly different per pipe. so each of these 3 things should probably have their own 0 to 1 scale as well."

So a vehicle has a card and a driver for each source, and the whole vehicle is checked as well:

| source | where it is in the model | driver | its own card |
|---|---|---|---|
| each tyre on its ground | the tyre voices, per wheel, with the ground's material | speed, load on the wheel, the ground | the tyre's rolling noise at a speed on a reference surface (EU tyre label, UN R117 coast-by), with the ground's correction (CNOSSOS road surfaces) |
| the engine: the block, and the intake leaving through the bay | `Block`, the intake, `EngineBayLeakage` | rpm and load | the engine's level at 1 m against rpm and load |
| each exhaust pipe | each outlet of the exhaust network (`TailpipeCount`) | the gas through that pipe: rpm and charge, as the network splits it | the stationary exhaust test at 0.5 m from the outlet (ISO 5130) |
| the whole vehicle | the sum, heard | all of the above | ISO 362 pass-by, CNOSSOS propulsion and rolling at steady speed |

Each pipe is its own source because pipes differ: length, silencer, where they leave the body, and the share of
the gas each takes. Ground other than the reference surface takes its published correction where there is one
(porous asphalt, concrete, cobbles) and is marked borrowed where there is none (gravel, grass, wet). The whole
vehicle's cards check that the three add up; a part that passes its own card while the whole fails says the
balance between parts is off.

### Published states

Published states for a car, each a card state:

| state | standard | what it gives |
|---|---|---|
| standing, at about three quarters of the rpm of maximum power, 0.5 m from the tailpipe | ISO 5130 | the exhaust alone, absolute |
| accelerating past at 50 km/h, 7.5 m | ISO 362 | the whole car at a hard pull |
| steady at 30 to 70 km/h, propulsion and rolling apart | CNOSSOS-EU, Directive 2021/1226 Table F-1 | cruise, the balance of engine and tyres |

The amended CNOSSOS table (read) puts a light vehicle's propulsion under its rolling by 1.7, 4.8, 6.9 and 9.6 dB at
30, 40, 50 and 70 km/h, crossing near 26 km/h. Measured in the game (LOUDNESS_AT_THE_EAR.md section 5): the economy
car's engine is 17.5 dB under its tyres at 50 km/h, 10.6 past the card; the pickup's 5.0, 1.9 under it. The tyres
are within 2 to 3 dB of CNOSSOS rolling at 1 m.

The economy car's exhaust, stage by stage at 1920 rpm (HAND_SET_LEVELS.md Part B):

| stage | cruise | full load | change |
|---|---|---|---|
| charge, MAP | 0.26 bar | about 1 bar | 12 dB |
| port peak (EngineSynth.cs:1471) | 0.03 bar | 0.19 bar | 16 dB |
| runner, collector, pipe, silencer | not tapped | not tapped | |
| tailpipe (`--engine-trace`) | 66.0 dB | 85.7 dB | 19.7 dB |
| block at 1 m | 70.8 dB | 85.2 dB | 14.4 dB |
| intake | 49.4 dB | 65.2 dB | 15.8 dB |

Where to look, none yet a finding: the tailpipe falls further than the port and the charge, and one rule of thumb
puts a full-load exhaust only about 10 dB over no load (JGL Acoustics, a large diesel); the block and intake were
anchored at full load only; the tyre level is a hand anchor. The cards decide which is off: a car whose CNOSSOS
state passes and whose ISO 5130 state fails has a wrong exhaust, and so on.

## 6. Cards to find, by group

Candidate sources, none read for this plan unless marked. The survey's rows (HAND_SET_LEVELS.md) say which numbers
each card would replace.

| group | kinds | candidate sources |
|---|---|---|
| road vehicles | cars, pickups, buses, trucks, motorcycles | ISO 5130, ISO 362, CNOSSOS-EU categories 1 to 4 (read) |
| rail | trains, trams, level crossing bells | ISO 3095 pass-by, CNOSSOS-EU rail |
| aircraft | the 28 presets | certification levels (ICAO Annex 16); the jet law already checked by ear |
| machines | mowers, air conditioners, fans, generators | declared sound power on the label (EU outdoor equipment directive 2000/14/EC), maker data sheets |
| signals | sirens, horns, bells, loudspeakers | maker ratings (level at a distance for an input power) |
| voice | talkers, Alex, pedestrians | vocal effort levels (ANSI S3.5, ISO 9921), Hopkins, Graetzer and Seiffert 2026 |
| impacts | footsteps, doors, knocks, drops | published measurements to be found; the game's impact law (74 dB per joule) as the shape |
| water, fire, wind | creeks, fountains, rain, fires, gusts | published field measurements to be found; the models give the shape |
| explosive | gunfire, backfires, thunder | published muzzle-blast measurements at a distance and angle; to be found |
| birds | the species in BirdLife | published song levels per species, to be found |

Where a group finds nothing, its kinds borrow, marked borrowed, and wait for Cody's ear.

## 7. Stages

Each stage measures before it changes anything, says what every approved sound in it does, and brings renders at
game level when anything audible moves.

0. The survey and this plan. Done 2026-11-27.
1. The card and the check. A card format in data; an AudioLab instrument that runs a kind at each card state and
   prints model against card; the test and its tolerance; the ratchet's count. Cards for the road presets, one
   per source (each tyre on the reference surface, the engine, each exhaust pipe) and one for the whole vehicle,
   from the EU tyre label and UN R117, published engine levels at 1 m, ISO 5130, ISO 362 and CNOSSOS. Output: a
   table of every road preset, pass or fail per source and state. No sound changes. Started 2026-11-27.
2. The economy car at cruise, and every engine that fails stage 1's table. Follow the failing state stage by stage
   (tap the exhaust network between port and tailpipe; the block and intake against load), name the part of the
   model that is off, fix it for every engine. Idle and full throttle kept where their cards pass. Renders of the
   economy car, the pickup and the bus at idle, cruise and full throttle.
3. Rail and aircraft cards: checks against models that exist and are approved by ear. Failures come to Cody as
   findings first.
4. Kinds with a hand level and no model, group by group in Cody's order: each hand number replaced by a card and a
   driver, the played level at driver 1 checked against the card, renders for anything that moves.
5. Borrowed cards for whatever is left, the ratchet at zero unborrowed, and the guard on: a new sound without a
   card fails.
6. The working distance from the source's size (section 4): measured on every kind, then decided.

Stage 1 may run beside todo item 2 (moving sources); they touch different files.

## 8. Decisions for Cody

1. The tolerance for a check. Proposed: 3 dB, or the source's own range where it gives one (cars of one class
   spread several decibels in pass-by tests).
2. When a card and an approved sound disagree. Proposed: the card wins only when it measures the same kind of
   thing in the same state; then renders and Cody's ear first.
3. The order of stage 4's groups. Proposed: machines and signals (labels and ratings are easy to find), then
   voices, water, fire and wind, gunfire, impacts last.
4. Borrowed cards: accepted as a stopgap, each listed for an ear check.
5. The working distance from size: measure in stage 6, then decide.

## 9. Sources

- ISO 3744:2010, clauses 3.11 and 7.2.3 (read in full): measuring radius r >= 2 d0, at least 1 m.
- Directive (EU) 2021/1226 amending 2015/996, point 19(a), Annex II Table F-1 (read, Polish OJ text; RIVM 2019-0023
  section 16.29): CNOSSOS propulsion and rolling.
- ISO 5130 (stationary exhaust) and ISO 362 (pass-by): named, not yet read for this plan.
- JGL Acoustics, "Engine Exhaust Noise Control" (snippet): full load about 10 dB over no load.
- Hopkins, Graetzer and Seiffert, Acta Acustica 2026, doi 10.1051/aacus/2026053 (not read): speech sound power.
- Clerwall, "HDR Audio", GDC 2009 (summary only): a moving window on real levels; considered for playback and not
  planned, because it drops quiet cues under loud ones.
- The research notes, saying what was read and what was a snippet:
  [research_notes/Sound from physics/notes.md](../research_notes/Sound%20from%20physics/notes.md). The survey is
  [HAND_SET_LEVELS.md](HAND_SET_LEVELS.md).
