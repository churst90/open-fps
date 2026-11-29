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
   table of every road preset, pass or fail per source and state. No sound changes. Done 2026-11-27 (see
   Stage 1 results).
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

## Stage 1 results

Stage 1 measures and changes no game sound. The card format is `OpenFPS.Sound/SoundCards.cs` with its data in
`OpenFPS.Sound/cards.json` (22 cards, 12 of them borrowed). The instrument is
`OpenFPS.AudioLab --cards [preset ... | all] [facts] [nopipe] [nolive]`; a full run takes 15 to 20 minutes. The
full per-state output (model, card, gap, result, note) is `OpenFPS.Tests/SoundCards/results.txt`, and the failing
states are the ratchet, `OpenFPS.Tests/SoundCards/ratchet.tsv`, read by `SoundCardsTests`. Cells below are states
passing over states checked; report-only rows (ISO 5130) are left out.

The ground, stated once. The model is metered free field: the lab voice's `GroundReflection` is never given a
ground (`Set` is not called, so `Process` returns its input), and the 1 m level is `PascalsAtFullScale` over the
signal. Every card here was measured or derived over a hard reflecting ground: CNOSSOS's Lp = LW - 8 - 20 lg r is
a hemisphere (3 dB over the sphere's LW - 11; Directive 2021/1226 has the spreading as Adiv = 20 lg d + 11 and
the ground as Aground), R51 and R117 are run on an ISO 10844 track, and ISO 5130 puts the microphone over the
ground. So every model level that is compared with a card has the reflecting ground's incoherent, broadband
10 lg 2 = 3.0 dB added first, for every kind of card (tyre, engine, exhaust pipe, vehicle, R51, R117, ISO 5130).
The model column of results.txt includes it. The gap (propulsion minus rolling) is a difference and takes none. The
first run of this stage compared the free-field model with the hemisphere's levels, which put 3 dB against the
model everywhere; the figures below are the corrected ones.

| Preset | Tyre | Engine | Exhaust pipes | Whole vehicle |
|---|---|---|---|---|
| boxer4 | 4/5 | 4/4 | 0/4 | 2/9 |
| boxer4_street | 4/5 | 4/4 | 4/4 | 6/9 |
| charger440 | 2/5 | 4/4 | 0/8 | 2/9 |
| cummins_compound | 3/5 | 0/4 | 0/4 | 1/9 |
| diesel_cummins | 3/5 | 4/4 | 0/4 | 3/9 |
| diesel_cummins_na | 2/5 | 3/4 | 0/4 | 0/9 |
| diesel_i4 | 2/5 | 4/4 | 4/4 | 1/9 |
| diesel_truck | 0/1 | - | - | 0/4 |
| duramax_compound | 4/5 | 0/4 | 0/4 | 0/9 |
| i4_compact | 4/5 | 4/4 | 4/4 | 6/9 |
| i4_economy | 4/5 | 4/4 | 4/4 | 5/9 |
| i4_midsize | 4/5 | 4/4 | 4/4 | 7/9 |
| i4_sport | 4/5 | 4/4 | 0/4 | 1/9 |
| i4_sport_street | 4/5 | 4/4 | 2/4 | 8/9 |
| i4_turbo | 3/5 | 4/4 | 0/4 | 5/9 |
| i6 | 4/5 | 4/4 | 0/4 | 0/9 |
| i6_street | 4/5 | 4/4 | 4/4 | 3/9 |
| mail_truck | 4/5 | 4/4 | 4/4 | 4/9 |
| pickup_v8 | 2/5 | 4/4 | 3/8 | 6/9 |
| pickup_v8_flowmaster | 2/5 | 4/4 | 0/8 | 1/9 |
| police_interceptor | 3/5 | 4/4 | 0/8 | 6/9 |
| police_v8 | 1/5 | 4/4 | 0/8 | 0/9 |
| powerstroke73 | 1/5 | 3/4 | 4/4 | 4/9 |
| school_bus | 0/1 | - | - | 0/4 |
| school_bus_na | 0/1 | - | - | 1/4 |
| step_van | 0/1 | - | - | 0/4 |
| transit_bus | 0/1 | - | - | 1/4 |
| v10 | 0/5 | 0/4 | 0/8 | 0/9 |
| v12 | 2/5 | 4/4 | 0/8 | 0/9 |
| v6 | 3/5 | 4/4 | 4/4 | 6/9 |
| v8_bigcam | 4/5 | 4/4 | 0/8 | 0/9 |
| v8_blown | 4/5 | 4/4 | 0/8 | 0/9 |
| v8_flatplane | 1/5 | 3/4 | 0/8 | 0/9 |
| v8_glasspack | 4/5 | 4/4 | 0/8 | 0/9 |
| v8_mild | 3/5 | 4/4 | 0/8 | 1/9 |
| v8_muscle | 4/5 | 4/4 | 0/8 | 0/9 |
| v8_open_headers | 4/5 | 4/4 | 0/8 | 0/9 |
| v8_sports | 3/5 | 4/4 | 0/8 | 1/9 |
| All | 100/170 | 117/132 | 41/192 | 81/317 |

Reading the table:

- Tyres: 100 of 170 states pass. Against CNOSSOS rolling at 1 m the tyre is 0.4 to 5.7 dB under (99 of 132 states
  within 3 dB); the economy car is within 2.7 dB at every speed. Against the R117 limit 37 of 38 states are over
  the range top, by up to 7.8 dB (economy car 78.1 against 74, 4.1 over). The category 2 and 3 vehicles (buses,
  step van, diesel truck) have no rolling level, so only R117 applies to them, and all five are over it by 2.9
  to 7.8 dB.
- Engines: 117 of 132 pass, but the card is a borrowed ceiling (CNOSSOS propulsion), so a pass says only that the
  engine is under it. The economy car is 15 to 18 dB under. The 15 failures are on cummins_compound,
  diesel_cummins_na, duramax_compound, powerstroke73, v10 and v8_flatplane.
- Exhaust pipes: 41 of 192 pass, against the same borrowed ceiling. The pipes that fail are over it by up to 51 dB
  at 1 m. Eleven presets have a pipe under the ceiling at some speed (boxer4_street, diesel_i4, i4_compact,
  i4_economy, i4_midsize, i4_sport_street, i6_street, mail_truck, pickup_v8, powerstroke73, v6); every pipe of the
  others is over it at every state.
- Whole vehicle: 81 of 317 pass. The totals at 7.5 m are 5.4 under to 37.2 over (52 of 132 within 3 dB):
  21 presets are over at some speed, 7 under. The propulsion-minus-rolling gap passes for 17 of 131 category 1
  states (model minus card -12.3 to +44.3 dB) and 0 of 15 category 2 and 3 states. R51 wide open at 50 km/h
  passes for 10 of 37 presets.

The economy car (i4_economy), model against card, in dB, free field plus the ground's 3.0 dB:

| State | Tyre at 1 m | Engine at 1 m | Exhaust pipe at 1 m | Gap | Total at 7.5 m |
|---|---|---|---|---|---|
| 30 km/h | 79.6 vs 82.3 PASS | 65.9 PASS | 66.1 PASS | -4.1 vs -1.7 PASS | 63.5 vs 67.0 FAIL |
| 40 km/h | 84.9 vs 86.4 PASS | 65.7 PASS | 79.9 PASS | -8.2 vs -4.8 FAIL | 68.0 vs 70.1 PASS |
| 50 km/h | 88.4 vs 89.6 PASS | 65.4 PASS | 77.1 PASS | -13.4 vs -6.9 FAIL | 71.0 vs 72.9 PASS |
| 70 km/h | 93.7 vs 94.5 PASS | 66.5 PASS | 79.9 PASS | -17.0 vs -9.6 FAIL | 76.2 vs 77.5 PASS |

The car has one pipe. R117 at 80 km/h: 78.1 against the range top 74 (FAIL). R51 wide open at 50 km/h: 72.2
against the range top 75 (PASS). ISO 5130, report only: 75.6 dB at 75 % of redline and 70.9 dB at 50 %, at 0.5 m.

Why the economy car's gap at 50 km/h is -13.4 here and 17.5 in section 5 of LOUDNESS_AT_THE_EAR.md (the gap here
is propulsion minus rolling, so tyres over propulsion is +13.4): both are the live voice's parts, not the bench.
The gap's "propulsion" is the live voice with the tyres muted (`CardParts["propulsion"]`, TyreMix = 0): the block,
the intake through the bay, the fan and the exhaust part (all pipes together) as the game plays them at the
virtual driver's rpm and throttle. The exhaust number in it is therefore the live all-pipes part, not the bench
pipe sum. Section 5's 17.5 is the same pair of parts (its "engine" is `("engine", TyreMix = 0)` in Cruise.cs, and
it is tyres over that), but metered 10 m from the path with the car coming, where the tailpipe points away; here
it is 1 m abeam. The two differ by 4 dB, the size of the direction effect section 5 itself notes ("going away the
gaps are 3 to 6 dB smaller"), so the figures agree. The pipe sum on the bench is a different thing and is not in
the gap: at the same cruise states it reads 66.1, 79.9, 77.1 and 79.9 dB against the live exhaust part's 73.5,
74.2, 72.0 and 74.4 (both with the ground).

Notes:

- Each pipe is metered alone on the bench: `VehicleSynth.Render` with `LabLevers.SoloTailpipe`, minus
  20 lg N (N from `EngineSynth.Describe`). The live voice cannot take the solo lever after it is built, so the
  live all-pipes part is printed beside the bench sum. They disagree where the load is low, because the live
  throttle reads about 0.00 at cruise and the bench holds rpm and load from the voice's last sample. The bench is
  not corrected; both numbers are in the notes column.
- States the instrument cannot hold exactly: the R51 pass-by is a held 50 km/h with the throttle forced to 1, not
  an accelerating car; rpm on the bench is held to within 3 %; ISO 5130 uses 75 % and 50 % of the redline because
  rated rpm is not in the data, and has no 45-degree directivity; the 7.5 m level is the 1 m level less
  20 lg 7.5 (spherical spreading), with the ground's 3.0 dB added as above.
- Vehicle class is read from mass, tyre count and redline, never the name (`VehicleClass.Of`): two tyres or fewer
  is category 4; redline over 9000 rpm is a racing car with no road category (f1_v10, nascar_v8); up to 3500 kg on
  four tyres or fewer is category 1, up to six tyres category 2, more category 3. The tyre class (C1 to 2500 kg,
  C2 to 7500 kg, C3 above) is this card set's own line. The 3200 kg heavy diesel pickups are category 1 by the
  3.5 t rule. The EU label class (A, B, C) was not assigned because tyre width is not in the data.
- Ground surface: only asphalt has a published tyre-noise basis. Concrete, gravel, dirt, snow and ice have borrowed
  cards from asphalt; no per-surface figure was found.
- Borrowed cards (12): vehicle.cnossos.cat4 and vehicle.none (nothing to borrow), tyre.none, the five surface cards
  (asphalt), engine.ceiling.cat1 (CNOSSOS propulsion as a ceiling), engine.none, exhaust.ceiling.cat1 (same) and
  exhaust.none. The engine and exhaust cards are ceilings, not targets: no published engine-alone or per-pipe level
  at 1 m for an ordinary car was found, and the ISO 5130 card has no level (the result is vehicle-specific by the
  standard's own wording). Category 2 and 3 vehicle cards give the propulsion-minus-rolling balance only.
- What was read: CNOSSOS Table F-1 in full; Regulation 540/2014 Annex III and Regulation 2020/740 Annex I part C in
  full; the R117 limits in full; ISO 5130 scope and clause 6.3 in full (preview). Snippet only: the R117 reference
  speed and Annex 3 correction (UNECE text not obtained) and ISO 5130's target-speed fraction. Not found: the
  sources of the 82 to 86 and 97 to 100 dB engine figures in LOUDNESS_AT_THE_EAR.md, and any published ISO 5130
  value for an ordinary car.
- The ratchet is the failing states (472). After the ground correction it is not a subset of the first run's 564:
  48 states that passed with the model 3 dB low now fail with it 3 dB higher (engines and pipes now over their
  ceiling, totals now over). From here it may only shrink. `SoundCardsTests` also holds the borrowed count (12) and
  one live check of the economy car at 50 km/h.

## Stage 2 results

Stage 2 asked why the economy car's propulsion is far too quiet against its tyres at cruise (gap -13.4 dB at
50 km/h against -6.9, -17.0 against -9.6 at 70) and why it grows too slowly with speed. The answer so far is a
finding, not a fix: no sound changed, and no rule in the engine or the exhaust is shown to be off.

### What was added

Lab-only taps, behind `LabLevers.Taps` (an `EngineTaps` object; null in the game, so the live path pays one null
test per exhaust step and per block sample). They read the exhaust network at the port, before and after the
muffler, direct (open-end radiation) and jet, and the block's knock, thud, valve clicks and whine, the intake
before and after its airbox, the charge pressure and load. Two instruments:

- `--engine-taps <preset ...> [rpm= thrs= sec= last=]`: the engine held at one rpm on the dyno, at each throttle.
- `--engine-taps cruise [wot] <preset ...> [speeds=]`: the live voice at a steady speed, in the gear and at the
  throttle the driver picks (`wot`: the same speed with the throttle forced to 1).

Levels are unweighted dB re 20 uPa. The exhaust stages before the open end are waves in the pipe, not pressure at
a metre. Where the instrument cannot hold a state: the dyno holds rpm by a viscous brake, so its 0.06 throttle is
a no-load state at the engine's own friction (torque 11 Nm), not a driven cruise; the cruise instrument takes
the driver's gear and throttle, so its loads are the road's.

### Published facts used (all search-result snippets only; no paper was read in full)

Austen and Priede 1959: engine noise grows about as speed cubed, with little change with load, petrol much less at
low load than diesel. Raff: petrol load effect small beyond a transition speed. An Egyptian study of a silenced
exhaust at 2000 rpm: flat to about 60 percent load. A JGL note: about 10 dB from no load to full load. CNOSSOS-EU
(Directive 2021/1226 Table F-1, read) gives propulsion minus rolling of -1.7, -4.8, -6.9 and -9.6 dB at 30, 40,
50 and 70 km/h. With CNOSSOS's own rolling (82.3 to 94.5 dB at 1 m) propulsion is 80.6 dB at 30 km/h and 84.9 at
70: it grows 4.3 dB. The JRC CNOSSOS
report (acceleration, gradient and propulsion sections) was downloaded but not yet read.

### Measured, economy car (i4_economy)

Live voice at cruise, the driver's gear (port and stages are unweighted):

| km/h | gear | rpm  | throttle | Nm | MAP bar | load | port dB | after muffler | tailpipe direct | block | intake |
|------|------|------|----------|----|---------|------|---------|---------------|-----------------|-------|--------|
| 30   | 2    | 2214 | 0.06     | 7  | 0.25    | 0.00 | 165.2   | 136.2         | 64.7            | 70.9  | 51.4   |
| 40   | 3    | 2018 | 0.06     | 10 | 0.27    | 0.00 | 166.3   | 136.4         | 66.1            | 70.9  | 49.4   |
| 50   | 4    | 1918 | 0.06     | 15 | 0.28    | 0.00 | 168.3   | 137.2         | 67.9            | 71.8  | 49.0   |
| 70   | 5    | 2142 | 0.08     | 24 | 0.34    | 0.05 | 170.0   | 138.8         | 70.3            | 73.6  | 49.5   |

The same speeds with the throttle forced to 1: 141 to 166 Nm, MAP 1.01, tailpipe direct 82 to 87 dB, block
85.4 to 85.8, intake 67 to 77.

On the dyno at 1920 rpm, throttle 0.06, 0.09, 0.12, 0.16, 0.20, 0.25, 1.0: torque 11, 42, 81, 121, 143, 156, 169 Nm;
tailpipe direct 66.2, 72.3, 77.5, 81.7, 83.8, 85.1, 86.1 dB; block 71.1, 76.0, 80.0, 82.7, 84.0, 84.7, 85.2 dB (thud
69.3 to 85.2; knock 26 to 44; valve clicks 65 to 66 at every load; whine 51). The muffler takes 19.0 dB at no load
and 18.8 at full load: it is linear. The jet term is 40 to 60 dB under the pipe at every load.

### Measured, pickup (pickup_v8_flowmaster)

Cruise 30 to 70 km/h: gear 2 to 4, 1634 to 2179 rpm, throttle 0.05 to 0.07, 22 to 60 Nm, MAP 0.22 to 0.26; tailpipe
direct 90.4 to 94.6 dB, block 72.8 to 74.9. Forced to full throttle: 586 to 654 Nm, tailpipe direct 100.6 to 101.8,
block 89.6 to 90.5. On the dyno at 1800 rpm from 0.06 to 1.0 throttle the tailpipe rises only 7.5 dB (93.5 to
101.1), the block 14.4 dB (75.2 to 89.6).

### What the measurements say

1. Road load is not the cause. At 50 km/h the economy car asks 15 Nm at 1918 rpm, 3.0 kW at the crank, and 1.6 kW
   at 30 km/h; for a 1,200 kg car with rolling resistance 0.012 and a drag area of 0.65 m2 that is the right
   size (my arithmetic, not a sourced figure). The engine's zero-torque MAP at 2,000 rpm, about 0.25 bar, is where
   a real engine's lies. The cruise load is small because the road asks little.
2. The block follows the cylinder: its thud term follows the gauge pressure and falls 16 dB from full load to
   no load, the knock 18 dB, the valve clicks not at all, the whole block 14 dB. The snippets say about 10 dB
   (JGL) and "petrol much less at low load" (Austen and Priede), so the block is within 4 dB of what is
   published, and not a rule that explains 6.5 dB.
3. The economy car's tailpipe falls 20 dB from full load to no load because its port pulse does (166.6 against
   186.5 dB, the blowdown over a cylinder at 0.26 bar); the pickup's falls 7.5 dB because its long cam overlap
   keeps a strong pulse at the port at no load. Both are the cylinder and the cam, from data. The snippet that says
   a silenced exhaust is flat to 60 percent load holds for the economy car as modelled too: its tailpipe is
   4.4 dB under full at load 0.66.
4. The growth with speed cannot come from the engine's load rules: the driver keeps 1,900 to 2,200 rpm at
   every cruise speed (gear 2 to 5), so rpm does not rise, and the load rises only 0.00 to 0.05. CNOSSOS
   propulsion grows 4.3 dB between 30 and 70 km/h; the model's (75.5 to 76.7 dB at 1 m, stage 1 rows) grows
   1.2 dB. The larger fault is the level: 5.1 dB under the card at 30 km/h, 7.7 at 50 and 8.2 at 70. The model's
   tyres also grow 1.9 dB more than CNOSSOS rolling over the same range (14.1 against 12.2), which is part of the
   widening gap. CNOSSOS category 1 is a fleet mean of petrol and diesel cars, so a quiet petrol four may sit
   under it; a petrol-only card would say how far.
5. Nothing in the road-car voice is a drivetrain: no gearbox, final drive, driveshaft or wheel-bearing noise. That
   source is the one that exists only when the car moves, grows with speed, and is absent at idle in neutral. It is
   the likeliest missing part, and the only one that would raise cruise without raising the idle (any rule that
   lifts the no-load block or pipe lifts the idle, which was approved by ear, because idle is also a no-load state).

### Not done, and why

No sound was changed. A change to the block's or the pipe's load dependence would move the idle, and the figures
for it are single snippet values. A drivetrain voice is a new source and needs a published measurement read in full
and Cody's decision, not an anchor set to the card. The cards, results.txt and ratchet.tsv are unchanged; no render,
stream, wire hash or door fingerprint changed, and there are no stage 2 renders because there is nothing to hear.
Stage 2b, if wanted: read the JRC report's propulsion section and a gearbox and final drive noise source in full,
then decide.

## Stage 2b results

Stage 2b asked why the economy car's propulsion at cruise is 5.1, 7.7 and 8.2 dB under CNOSSOS category 1 at 30,
50 and 70 km/h (ground +3 dB applied) and grows 1.2 dB over that range where CNOSSOS grows 4.3. Three causes were
tested: the card (a petrol and diesel fleet mean), the block's rpm law, and a missing drivetrain. No sound, card or
ratchet changed. The sources, and which parts were read, are in `research_notes/Sound from physics/notes.md`; every
figure below comes from a text read in full for the part named, except Austen and Priede, which stays a snippet.

### Answers

1. The card is a fleet mean, and the model is not far from an independent petrol source. IMAGINE D11 corrections give
   a petrol car 0.57 dB under the fleet mean for fuel (0 % diesel) and 0.53 dB for no vans: about 1.1 dB. The
   TRL/RWTUV propulsion model (PR SE/652/03, section 3 and table 6.7) for a petrol car of 1.4 to 2 litres from 1996
   gives a low-load level (below 10 % of rated power) of 50.0 + 30.0 nnorm dB(A) at 7.5 m, nnorm = (n - nidle) /
   (rated - nidle). At the economy car's own cruise rpm (idle 750, rated taken as 6000) and 17.5 dB to reach 1 m
   (the card's own LW - 8 - 20 lg r), against the model and CNOSSOS:

   | km/h | rpm (gear) | RWTUV, 1 m | model | CNOSSOS | model - RWTUV | CNOSSOS - RWTUV |
   |------|------------|-----------|-------|---------|---------------|-----------------|
   | 30   | 2214 (2)   | 75.9      | 75.5  | 80.6    | -0.4          | +4.7            |
   | 50   | 1918 (4)   | 74.2      | 75.0  | 82.7    | +0.8          | +8.5            |
   | 70   | 2142 (5)   | 75.4      | 76.7  | 84.9    | +1.3          | +9.5            |

   The cruise power is under 10 % of rated at all three speeds (3 kW at 50 km/h, 5 kW at 70), so no load term
   applies. A quiet petrol four should give 76, 74 and 75 dB(A) at 1 m by this source, about 5, 8 and 10 dB under the
   CNOSSOS mean; the model is within 1.3 dB of it. Empa's pairs of battery and combustion cars (Heusser et al 2025,
   nine pairs, 7.5 m, constant speed) found the mean pass-by levels of the two within 0.5 dB at 30, 50 and 60 km/h:
   combustion propulsion adds under 0.5 dB to the electric car's tyres, which puts it at least 9 dB under the rolling
   noise, where CNOSSOS's gap at 30 km/h (-1.7) would add 1.8. That is one measured set pointing the same way.
   Single cars spread: 61 to 67 dB at 30 km/h and 68 to 72 at 50 across all cars (BEV and combustion), a 4 to 6 dB
   range, so a 5 dB gap to a mean is not by itself a fault. The accuracy of the 17.5 dB conversion (point source over
   hard ground) is about 2 dB.
2. The block does not grow with rpm as engines do. The sources: RWTUV table 6.7 gives 30.0 dB from idle to rated at
   low load and 22.6 dB at full load for the 1.4 to 2 litre petrol car, over a 0.90 decade range: 33 and 25 dB per
   decade of rpm (28 to 34 and 25 for the other petrol and diesel car classes); Austen and Priede (snippet only): about
   30 lg rpm, little load effect; Challen (snippet): diesels 25 to 35 dB per decade. The load effect falls with rpm in
   the source: full load adds 8 dB at idle and 0.6 dB at rated for the same car. The model, fitted on the dyno
   (`--engine-taps`, ten speeds 800 to 5200 rpm, unweighted per part, `research_notes/Sound from physics/stage2b_dyno_taps.txt`):

   | preset | block, no load | block, full | intake, no load | intake, full | tailpipe, no load | tailpipe, full |
   |---|---|---|---|---|---|---|
   | i4_economy | -6.8 | 3.2 | 27.5 | 35.0 | 19.8 | 6.4 |
   | i4_midsize | 0.9 | 1.9 | 10.8 | 31.8 | 38.1 | 4.1 |
   | v6 | -5.3 | 2.6 | 23.2 | 41.4 | 21.3 | 10.6 |
   | pickup_v8 | -0.4 | 3.8 | 22.6 | 40.0 | 15.3 | -4.2 |
   | diesel_i4 | 2.1 | 16.9 | 33.2 | 36.4 | 30.4 | 14.9 |

   dB per decade of rpm. The block grows 2 to 4 dB per decade at full load on the petrol engines and falls or is flat
   at no load, against 25 to 33 in the source; only the diesel at full load (knock) comes near. The intake is near the
   source at full load on some engines and low on the i4_midsize at no load. The tailpipe at no load runs 15 to 38
   but is not a line: it falls from 800 to 2200 rpm on the economy car (73 to 65 dB) and rises above 2800. The
   tailpipe at full load is flat or falls (6, 4, 11, -4 dB per decade) where the source's whole-car full-load slope is
   25. The block's load span is 14 dB at every rpm where the source has 8 dB at idle and under 1 dB at rated. So the
   rpm law is wrong in shape, and the model's `overRated` term (50 lg N above 6000 rpm, petrol only, from Anderton)
   is the only place the code has the source's steepness.
3. A drivetrain is small. RWTUV 5.2 (TRL's own measurements of the sources of a pass-by, read) puts the drivetrain
   (gears, final drive, bearings) more than 10 dB under the vehicle's total for current cars and calls it
   insignificant; added to the rest that is at most 0.4 dB. CNOSSOS and IMAGINE both carry gears inside propulsion,
   not outside it. Empa's result above bounds the whole of a combustion car's propulsion, driveline included, to
   under 0.5 dB over an electric car's tyres at constant speed. No stand-alone measured paper on transmission and final
   drive noise at 30 to 70 km/h was obtained (Andrews, IOA, returned 404); this answer rests on RWTUV and Empa.

### Which cause accounts for the gap

| | 30 km/h | 50 km/h | 70 km/h |
|---|---|---|---|
| gap, model under CNOSSOS mean | 5.1 | 7.7 | 8.2 |
| CNOSSOS above the RWTUV petrol curve at the car's rpm | 4.7 | 8.5 | 9.5 |
| model above that curve (it shrinks the gap) | -0.4 | +0.8 | +1.3 |
| of the CNOSSOS excess: fuel and vans (IMAGINE) | 1.1 | 1.1 | 1.1 |
| of the CNOSSOS excess: left over | 3.6 | 7.4 | 8.4 |
| drivetrain, upper bound, already inside the RWTUV curve | 0.4 | 0.4 | 0.4 |

The left-over (3.6, 7.4 and 8.4 dB after the fuel and van correction) is the difference between CNOSSOS and the
RWTUV model for the same engine speed, and the model is within 1.3 dB of RWTUV. CNOSSOS's category 1
propulsion reads as that of a fleet driven in traffic: to reach its 80.6, 82.7 and 84.9 dB the RWTUV low-load curve
would need 2850, 3200 and 3550 rpm in this car, and the cruise rpm of one car held to the road load (1900 to 2200) is
not that. This was not shown from CNOSSOS's own measurements, so it is the likeliest reading, not a finding. The
growth with speed follows: RWTUV is a function of rpm only below 10 % load, and the economy car's rpm is 2214, 1918
and 2142 at the three speeds, so RWTUV grows -0.5 dB where the model grows 1.2 and CNOSSOS 4.3. The 4.3 is a fleet
trend (higher gears at a higher rpm, more load), not a property of one car held in a sensible gear.

So the cruise gap is mostly the card (a mean over the fleet's driving), a little the fuel and class (1.1 dB), and
nothing measurable the drivetrain. The rpm law is a real fault in shape that the cruise gap does not show, because
the car cruises at about 2000 rpm whatever the speed. It matters at idle, in low gears and at full throttle.

### Changes proposed, not made

1. The block's rpm law (`OpenFPS.Sound/Core/Engine/EngineSynth.cs`, the `Block = ...` line and `BlockLawReferenceRpm`):
   replace the petrol-only `overRated` term by one law from idle to redline: block amplitude scaled by
   (rpm / 2000)^(n/20) with n near 30 dB per decade, anchored so the economy car at 2000 rpm and the truck diesel are
   unchanged (the approved anchor); and let the thud term's load span shrink with rpm as the source's does. Idle
   (750 to 800 rpm, no load): the block falls about 12 dB; the block at 1 m is already about 12 dB under the exhaust
   there (77.6 less 16.5 for the bay leakage, against 73), so the idle total changes under 0.3 dB. Full throttle at
   5000 rpm: the block rises about 12 dB, the total about 0.6 dB on the economy car (block 82 at 1 m against the
   tailpipe's 90), more on an engine with a quiet exhaust. A render changes; it needs a listen.
2. The idle-to-cruise shape of the tailpipe at no load (the dip to 65 dB at 2200 rpm on the economy car): not a rule
   found yet. The source rises 7 dB over the same range. It would be found in the manifold pressure the throttle
   leaves at a held rpm, not in the pipe, and needs its own stage.
3. The card: not changed (see below). A drivetrain: nothing to add; a gear whine for a car would be 0.4 dB or less in
   the cruise total, so it should be added only for its character, as Cody's ear asks, not for level.

### Card

No petrol-only card was added. The only one derivable from what was read is CNOSSOS category 1 less 1.1 dB, a number
made from IMAGINE's fuel and van shares and not a measurement; the better source (RWTUV) is a function of engine
speed, which a card keyed on road speed cannot hold without a gear map of its own. `--cards`, the ratchet and
FailingStates are unchanged, so SoundCardsTests, LibraryBoundary and EnginePackages were not rerun; nothing in the
game or the checks moved (wire hash 680b190a61b8, door fingerprint d163818bf3ff).

### Not done

- Austen and Priede, Anderton and Challen are snippets (paywall, 404). The 30 lg rpm figure is from their snippets
  and RWTUV's table, not from the originals.
- No stand-alone measured transmission paper was read; the drivetrain answer rests on RWTUV 5.2 and Empa 2025.
- The petrol-only card was not made.
- The dyno was run at ten speeds from 800 to 5200 rpm with a throttle of 0.06 (no load, at the engine's friction) and
  1.0, six seconds each, not to each preset's redline; the diesel's own redline is lower than 5200.

## 8. Decisions

Cody approved all five on 2026-11-27 (decision 1 as recommended).

1. The tolerance for a check. Approved 2026-11-27: the card's own range where it gives one; otherwise
   3 dB for a typical value; a limit passes at or under the limit. 3 dB because single cars of one class scatter
   2 to 3 dB around CNOSSOS's fleet mean, survey-grade measurements carry 1.5 to 3 dB of their own, and a 3 dB
   change is about the smallest a listener notices in a running sound. A gap (propulsion against rolling) takes
   the same 3 dB.
2. When a card and an approved sound disagree: the card wins only when it measures the same kind of thing in the
   same state; then renders and Cody's ear first. Approved.
3. The order of stage 4's groups: machines and signals, then voices, water, fire and wind, gunfire, impacts last.
   Approved.
4. Borrowed cards: accepted as a stopgap, each listed for an ear check. Approved.
5. The working distance from size: measure in stage 6, then decide. Approved.

## 9. Sources

- ISO 3744:2010, clauses 3.11 and 7.2.3 (read in full): measuring radius r >= 2 d0, at least 1 m.
- Directive (EU) 2021/1226 amending 2015/996, point 19(a), Annex II Table F-1 (read, Polish OJ text; RIVM 2019-0023
  section 16.29): CNOSSOS propulsion and rolling.
- ISO 5130:2019 (stationary exhaust; scope and clause 6.3 read in full from the preview, the target-speed fraction
  snippet only): microphone at 0.5 m and 45 degrees, one measurement per outlet, a vehicle-specific reference level.
- UN R51, R117 and Regulations 540/2014, 661/2009 and 2020/740 (limits and label classes, see Stage 1 results).
- ISO 362 (pass-by): named, not read; R51 and R117 stand in for it.
- JGL Acoustics, "Engine Exhaust Noise Control" (snippet): full load about 10 dB over no load.
- Hopkins, Graetzer and Seiffert, Acta Acustica 2026, doi 10.1051/aacus/2026053 (not read): speech sound power.
- Clerwall, "HDR Audio", GDC 2009 (summary only): a moving window on real levels; considered for playback and not
  planned, because it drops quiet cues under loud ones.
- The research notes, saying what was read and what was a snippet:
  [research_notes/Sound from physics/notes.md](../research_notes/Sound%20from%20physics/notes.md). The survey is
  [HAND_SET_LEVELS.md](HAND_SET_LEVELS.md).

## Stage 3c results

Why an unloaded engine is quiet against the RWTUV cards, measured with `--load-sweep` (new; block, intake, tailpipe and
whole, A-weighted and unweighted, with the engine's own MAP, IMEP, FMEP, PMEP, EVO and peak pressure, rise rate,
residual, burn quality and fuel flow).

- Load dependence at idle is right (whole A, full minus zero load: economy 6.9, midsize 7.9, v6 9.8 dB; card 8). Higher
  up it is 5 to 11 dB against the card's 0.6, and it lives in the tailpipe (13 to 21 dB, following EVO pressure
  0.8 to 5.4 bar and trapped mass), not the block, which is flat with load.
- The petrol block rises only about 14 log N with rpm. The cards rise 24 dB over 0.1 to 0.9 of rated.
- FMEP (1.2 to 1.7 bar economy and v6) and PMEP follow MAP and are not the fault. Idle MAP is low (9 to 16 kPa; 30 to 40
  expected) and low-charge combustion stays efficient (burn quality 1.0, residual 14 to 19 %); both are open, not fixed.
- Rule tried: a valve seats at cam-ramp lift rate times crank speed, so the valvetrain impact is proportional to rpm.
  The game has 0.6 + 0.4 min(1, rpm/3000), flat above 3000. Lab lever `ImpactSpeed` (EngineSynth, off by default)
  anchors it at the engine's idle, so idle does not move. Dyno result, economy, low load whole against the card:
  gap -5.9, -5.9, -7.6, -9.9, -12.8 dB at 0.1 to 0.9 (was -8.2 to -23.0). Full load gap -6.5 to -11.4 (was -6.9 to -13.9).
- Still needed on top: a block law of about another 12 log N from idle upward, and the low-charge combustion rule.
- Not read in full (paywalled or unavailable): Heywood, Patton/Nitschke/Heywood 1989, Chen and Flynn, Priede,
  Heisler, Anderton. Their relations here are from memory and unverified. RWTUV 3.1.1 was read.
### Round two (wall heat, the card's own state, the lever on every path)

All levers are lab-only and off by default; the game sound, streams, wire hash and door fingerprint are unchanged.
`--load-sweep`, `--cards`, the road cruise, idle and R51 paths now read `LAB_IMPACT=1` and `LAB_WALL=1` from the environment.

Wall heat (`LabLevers.WallHeat`)
- Real idle manifold vacuum, read in full: Suzuki Jimny M13 service manual 6A1-6 (p. 487), 59 to 73 kPa gauge
  vacuum at idle, so 28 to 42 kPa absolute. The model idles at 15.6 kPa, so it makes too little air do the idle work.
- Before the lever the model had no wall heat at all (gross indicated efficiency about 51 % at every load, and `_heatScale`
  is one constant). The lever adds Woschni's law, one law for every engine including diesel: h = 3.26 B^-0.2 p^0.8 T^-0.55
  w^0.8 (p in kPa, B in m), w = 2.28 Up + 0.00324 Vd Tr/(pr Vr) (p - pmot) in combustion and expansion (Jain 2025, TU Delft
  MSc, eqs 2.39 and 2.40, section 2.6 read in full), on the wall at 420 K.
  `_heatScaleWall` is re-anchored by the closed-cycle full-load torque at the peak-torque rpm.
- Result, economy car at idle: MAP 15.6 to 18.2 kPa, fuel 0.46 to 0.53 L/h, EVO pressure 0.82 to 0.73 bar. It is
  about a 9 % efficiency term at idle, not the 40 % that real idle MAP needs. Parts at the card states move by about 1 dB
  (whole), the tailpipe by up to 4 dB at a few idle states; nothing closes the gap to the cards.
- Not finished: the live full-load torque is 4 to 7 % lower with the lever on than off, so the re-anchor at the peak-torque
  rpm does not hold in the live engine.
- The larger term is idle spark retard and slow, dilute burn at 15 to 20 % residual. No source for it was read in full
  (search results only: Ayala/Gerty/Heywood SAE 2006-01-0229, an MIT residual-gas thesis); so nothing was built on it.

The card's state (`--load-sweep revs`)
- RWTUV measured on a rev from idle to rated and back, so the engine is loaded by its own inertia. A free rev in
  neutral, economy car, throttle by a slow ramp controller, levers off: torque share of full load during the rev up
  is 3 to 10 % over 5 and 10 s revs and 36 to 54 % at the low half of a 2 s rev (IMEP 2.8 to 4.1 bar over 5 s,
  against 2.0 to 3.4 held at zero load).
- Whole A on the way up against the held zero load, dB: 2 s +3 to +9 (transient loads), 5 s +1 to +3, 10 s +0 to +2.
  So the measuring state explains about 1 to 3 dB of the card's high-nnorm gap at 5 to 10 s, up to 9 dB at 2 s, and
  the card gap at nnorm 0.9 (12.8 dB with `ImpactSpeed`, 23 dB without) is mostly the model. The same with wall heat on is
  within 1 dB of the same figures.

`ImpactSpeed` on every road preset and bike (eight presets, `--cards parts`, A and unweighted; `cmp3c.py` in the scratchpad)
- It is not finished. Whole A at the 30 to 70 km/h cruise rises 1.4 to 2.6 dB for the petrol cars, 3.9 to 4.6 for the
  sport bike and 3.4 to 4.9 dB for diesels and buses; the block rises 5 to 7 dB. At full load and at 0.9 of rated the block
  rises 9 to 12 dB (up to 15 dB for the sport bike at zero load), the tailpipe none. The V-twin whole level is unchanged
  (its pipe dominates). Both levers on differ from `ImpactSpeed` alone by under 1.5 dB.
- The law (valve seating speed proportional to rpm, anchored at the engine's idle) is physics from memory. No source read
  in full supports it, and it is not to go into the game on this evidence.
- Not measured: the five stage 3B tests (CarFrontTests idle front against behind, TwoOutletMachineTests, two CabinTests,
  CityFleetVoiceTests) with the levers on; no test hook reads the lever, so their states were not reproduced.

## Stage 3d results

Question: is the model's efficiency off the real engine maps, and is that why an unloaded engine is quiet? Answer for
petrol: no. The efficiency is on the maps to within a few points. The quiet is not a cylinder-state fault. Nothing was
built: no rule is needed for petrol efficiency, and no sound changed (game, renders, streams, wire hash and door
fingerprint are untouched; the only code change is the lab's `--load-sweep grid`).

### The maps (EPA public domain, read from the downloaded data; the files themselves are not committed)

EPA NVFEL "ALPHA" engine maps and the benchmarking test-data packages, from
<https://www.epa.gov/vehicle-and-fuel-emissions-testing/combining-data-complete-engine-alpha-maps> and
<https://www.epa.gov/vehicle-and-fuel-emissions-testing/benchmarking-advanced-low-emission-light-duty-vehicle-technology>.
Used: Mazda 2.0 L (2014), Mazda 2.5 L Skyactiv-G (2018), Toyota 2.5 L A25A-FKS (2018) as the naturally aspirated
petrols; Honda 1.5 L L15B7 turbo (2016) and Ford 1.6 L EcoBoost (2013) as turbo petrols; BMW 3.0 L N57 diesel (2015,
sheet "Engine Mapping v2"); Chevrolet 2.5 L (2013), sheet "Motored Friction". Channels: BMEP, BSFC and brake thermal
efficiency, fuel meter flow, spark timing, intake manifold pressure, lambda, cam phases; for the N57 the in-cylinder
analysis channels CAS_EAIMEP, CAS_EANMEP, CAS_EAPMEP, CAS_EACA50, CAS_EACA90 and P_INTAKE.
Downloads live in `research_notes/Sound from physics/dl/` (gitignored).

### The model on the same grid (`--load-sweep grid`, levers off)

`OpenFPS.AudioLab --load-sweep grid <preset> [rpm=...] [sec=3] [win=1]` holds idle and 1000, 1500, 2000, 3000, 4000
rpm at BMEP 8, 4, 2, 1, 0 bar and full load, and prints fuel, brake and gross indicated efficiency, IMEP, PMEP, FMEP,
MAP, EVO pressure, burn quality and residual. Brake thermal efficiency, i4_economy (per cent, rpm idle/1000/1500/2000/
3000/4000):

| Load | Model | Maps (NA petrol, nearest rpm) |
|---|---|---|
| Full | 44.5 45.3 44.6 44.3 39.2 37.9 | 30 to 37 |
| BMEP 8 | 40.8 40.1 41.0 39.4 36.8 34.6 | 33 to 39 |
| BMEP 4 | 32.2 31.9 31.7 31.1 29.3 26.4 | 31 to 35 |
| BMEP 2 | 24.2 23.5 22.5 22.1 19.8 18.0 | 22 to 25 |
| BMEP 1 | 15.6 13.3 14.5 14.0 12.7 10.9 | 14 to 21 |

i4_midsize is the same within 1 point (full 45.1 to 39.1, BMEP 4 34.7 to 29.3). With WallHeat on, economy full load is
40.9 to 35.6 and the part-load values drop 1 to 3 points.

Where the model leaves the maps, and by how much:
- Full load and BMEP 8, 4 to 9 points too efficient, and full load is 13 bar BMEP from idle to 2000 rpm (a naturally
  aspirated engine makes 8 to 10 bar at 1000 rpm). One heat constant is anchored at the peak-torque rpm only.
- Part load, within the maps' spread at BMEP 1 to 4.
- No-load fuel 15 to 45 % over: economy 0.29, 0.46, 0.75, 0.98, 1.68, 2.5 L/h per litre at idle, 1000, 1500, 2000,
  3000, 4000 rpm; maps 0.33 to 0.39, 0.52 to 0.72, 0.71 to 0.89, 1.17 to 1.38, 1.72 to 2.0 (the idle row is under).
- Diesel (diesel_i4 against the N57): brake efficiency 52 to 55 % at 8 bar and 1000 to 1500 rpm against the map's 37 to
  40 %; gross indicated efficiency 62 to 71 % against about 45 % (N57: IMEPn over brake leaves 1.2 bar of friction and
  pumping at 8 bar). This is 10 to 17 points too high and is the one clearly wrong efficiency. Fuel at 8 bar is
  1.35 L/h per litre against the map's 2.0. Real diesels do not pass about 46 %.
- MAP: real maps run 41 to 50 kPa at BMEP 2 and 58 to 80 at 4 against the model's 28 to 33 and 41 to 44; idle 25 to
  28 kPa against 15.5. Their fresh share of the manifold charge is 0.5 to 0.6 at light load, the model's 0.7 to 0.83.
- Spark: the maps run 25 to 45 degrees BTDC at part load against 19 to 25 in the model; the Mazda 2.0 idles at 28.

### The split into terms

- Friction. The EPA Chevrolet 2.5 L motored FMEP is 0.88, 1.08, 1.43, 1.95, 2.5 bar at 1000 to 5000 rpm; the preset
  economy car makes 1.31, 1.67, 2.02, 2.37 (1.2 to 1.5 times). It is a preset constant, not a rule, and it lowers
  efficiency, so correcting it would raise it further at part load.
- Wall heat: Woschni, in the model behind WallHeat, worth 1 to 4 points (stage 3c).
- Combustion phasing, burn duration at high residual, low density: the maps give spark and (N57) CA50 and CA90 but the
  model's spark is later than the maps' by 6 to 20 degrees and its burn stays quick at 10 to 16 % residual. No source was
  read in full for the burn law, so nothing is built. The efficiency does not need it: the model is already on the maps.
- Full-load excess and the missing manifold charge heating: open, both lower the model's full-load efficiency toward the maps.

### What turns cylinder state into level

The cards at full load show it. EVO pressure is 5.3 to 5.4 bar from 766 to 4081 rpm and BMEP and efficiency are on the
maps, yet the economy car's whole at 7.5 m is 7 to 14 dB under the card at full load, as under at no load (8 to 23).
So the quiet is in the radiation, not the thermodynamics. Parts, dB(A) at 7.5 m, economy, nnorm 0.1/0.3/0.5/0.7/0.9:
- block no load 43.0, 45.5, 48.8, 50.2, 51.8 (about 15 log N); full 43.3, 48.5, 51.3, 52.7, 54.1.
- tailpipe no load 25.9, 29.3, 41.8, 39.4, 37.9, falling with rpm at constant load above 0.5, which no exhaust does;
  full 26.9, 33.6, 46.6, 60.5, 57.7, 34 dB in a 3.1x rpm span (58 log N) then down at 0.9.
- whole no load 44.8, 49.0, 50.0, 53.3, 54.0 against the card's 53, 59, 65, 71, 77 (41 log N); full 53.4 to 64.4 against
  60.3 to 78.3 (31 log N). The model rises 15 to 19 log N.
- At low rpm the whole is the intake (51.2 at full, 0.1) with the pipe 24 dB under it.
The block's rpm law (stage 3c, another 12 log N) and the tailpipe's rpm law and its fall above 0.5 of rated are the
terms to fix next, each with its own source; the efficiency is not.

### Not done

No lever or rule was built, so there is no "sound with the rule on", no before and after table, no `--cards parts` run
on the other presets, and the five tests stage 3B broke (CarFrontTests idle front against behind, TwoOutletMachineTests
bus engine against tailpipe, the two CabinTests, CityFleetVoiceTests) were not recomputed; they stay as stage 3c left them.
The midsize and diesel grids were run with levers off only. Turbo petrols were compared by their maps only.

## Stage 3e results

Question: should the block radiate its surface acceleration instead of the cylinder pressure? Answer: it closes most of
the no-load gap and overshoots at full load by 8 to 13 dB, so as specified (one anchor at idle, one 180 Hz pole) it is
not a rule to adopt yet. It is built as a lab lever (`LabLevers.BlockAcceleration`, env `LAB_ACCEL=1`), off by default.
No game sound, render, stream, wire hash or door fingerprint changed.

### Sources

Read: the Lemans loudspeaker course (Gazengel and Herzog, part 4.2, "Pressure radiated by a single source"), as HTML
text with its formulas stripped, so only the prose was read: a small source's pressure goes with the surface
acceleration times the area, falls as 1/r, and arrives after the travel time. Penn State (Dan Russell), "Resonance
Regions", read through a page summary: a driven damped mass on a spring is stiffness-controlled below its resonance,
damping-controlled at it and mass-controlled above it. That page does not discuss acceleration.
Not read in full (403, 404, binary or unreachable): the Anderton thesis (Southampton 52103), Southampton 459170 and
467169, the Challen and Cuschieri IOA papers, the SCOPE 24 chapter and the Illinois PHYS406 slides. Nothing on engine
noise against rpm (the 30 to 50 log N figures) was read in full; those come from search snippets only and are not used
as evidence here. No paper's text or PDF is committed.

### The lever

Where `thud` was the low-passed cylinder force (`_blockLp`), the lever takes the second difference of the low-passed
block signal (the surface acceleration, times rate squared), passes it through the same 180 Hz one-pole, and scales it by
one number per engine, `AccelAnchor`. The anchor is sqrt(sum of the old thud squared / sum of the acceleration squared)
over 6 s of the engine's own idle with no load (`LoadSweepSpike.AccelAnchorFor`), so the new thud has exactly the old
thud's level at idle and nothing else is fitted: no per-preset number. Everything above idle follows from the physics.
Instruments take it from `LAB_ACCEL=1`; `--load-sweep anchors` prints each preset's anchor.

### What it did (7 presets, WallHeat and ImpactSpeed off, `--cards parts` and `--load-sweep`)

Slope of the whole against log10 rpm at no load (dB per log10 rpm, card in brackets): i4_economy 15.8 to 50.8 (40.3),
i4_midsize 23.3 to 47.0 (42.3), v6 25.5 to 52.1 (38.9), pickup_v8 31.3 to 41.1 (39.6), diesel_i4 29.7 to 37.6 (50.6),
sportbike 24.4 to 29.5 (36.1). The no-load gap to the
card (whole dB(A) at 7.5 m, nnorm 0.1 to 0.9) for i4_economy went from -8.2 .. -23.0 to -7.6, -4.7, -0.6, -0.6, -2.9;
the pickup is within 2.3 dB all along, the sportbike within 4 dB, the school bus within 5 dB. The intake and tailpipe
columns do not move: the block carries the whole change. At 50 km/h cruise the whole moves 0.2 to 0.4 dB on the petrol
cars, 7.4 dB on diesel_i4 (52.3 to 59.7) and 3.5 dB on the school bus (57.9 to 61.4): those two idle low and heavy.

At full load it overshoots: i4_economy gap +0.2, +8.8, +12.7, +12.3, +11.4 against the card; i4_midsize up to +11.5; v6
+4.2 to +10.8; pickup +8.3 to +3.1; sportbike up to +5.7; school_bus -0.6 to +10.7. diesel_i4 was already over its card at
full load (+12 to +18) and gets worse. The load dependence of the rate of pressure rise is much stronger than that of the
pressure itself, and the one-pole left a +6 dB per octave slope from 180 Hz up to Nyquist (the second difference is
+12, the pole -6), not a slope kept under the first mode as this section first said. Round two replaces the path.
Load-sweep rows move by tens of dB at the highest rpm (i4_economy 3745 rpm 100 %: block 72.4 to 106.0 dB(A) at 1 m), the
same overshoot. Idle is nearly unchanged on petrol (60.2 to 60.2) and +5 to +7 dB on the diesel and the school bus.

### The five tests stage 3B broke, with the lever on

Run with a temporary, uncommitted hook in `EngineVoiceState` that applied the lever and each preset's anchor
(removed before the commit). Passes: CarFrontTests.AnIdlingHatchbackIsLouderInFrontThanBehind,
TwoOutletMachineTests.AnIdlingBusIsLouderAtItsEngineThanAtItsTailpipe, CabinTests.InsideIsQuieterAndDarkerThanOutside,
CabinTests.AHatchbackInsideIsAsLoudAsOne. Fails: CabinTests.AnIdlingEngineIsLiftedByTheLoudnessLaw (lifted 21.2 dB, the
law says 17.7, window 14.7 to 20.7: the lever raises the live idle by 3.5 dB, 88.5 dB), and
CityFleetVoiceTests.EveryCityVehicleSoundsAsApproved: at 50 km/h the low, mid and high bands move by +0 to +14 dB
(i4_economy low 74.9 to 84.3, mid 86.4 to 89.5, high 81.7 to 82.3; v6 low 78.7 to 92.6; the big diesels, which idle
under load, move by 1 to 7 dB). The lever therefore changes the approved city sounds a lot, and as it stands cannot be
the game's rule without Cody's ear and a new table.

### Why the no-load tailpipe falls above 0.5 of rated (41.8, 39.4, 37.9)

Not a block or acceleration effect (the lever does not touch it). `--engine-taps` on i4_economy at the no-load throttle
shows the wave at the exhaust port falls to 163.7 dB at 2824 rpm against 172.4 at 1995 and 172.2 at 3656, with the
radiated direct level at 65.8, 71.0 and 72.2 dB. The no-load throttle that the zero-torque search finds is not monotone in
rpm: manifold pressure 22.3, 14.3, 19.2 and 24.5 kPa at 1995, 2824, 3655 and 4485 rpm, and the pressure at exhaust valve
opening follows it (0.96, 1.13, 1.23, 1.34 bar against peak 11.4, 15.9, 18.5, 19.8 bar). The dip is the blowdown wave
in ExhaustNetwork following the cylinder state at the zero-torque point, which the throttle search sets from friction.
Left unfixed, as asked.

### Separate fault, not worked on

The diesel's gross indicated efficiency (62 to 71 %, against about 45 % for the N57) is too high; stage 3d found it. It
is a cylinder-state fault for a later stage and it adds to the diesel's overshoot here.

### Not done

The two-pole variant was tried in round two (below). No listening: the lever is lab only. No `--cards` renders were made with the lever on. The stage 3B
tests were not changed; with the lever on two of the tests fail and their windows would need Cody's decision.

### Round two: the corrected path

The round-one path rose at +6 dB per octave from 180 Hz to Nyquist (see above). It is replaced, behind the same lever
`LAB_ACCEL`, by the response of a force-driven single mode: acceleration over force = w^2 / (k - m w^2 + j w c), which is
w^2 under the mode, a peak at it, flat above it. Built as a resonant second-order high-pass at the block's first mode
(`structHz[0]`, 620 Hz, times the bore factor `sizeScale`, so 642 to 795 Hz on these presets) followed by a two-pole
Butterworth low-pass at the same frequency, so above the mode the knock and structure resonators take over. Net: +12 dB per
octave under the mode, a peak, -12 dB per octave above. Damping is the struct resonators' own, a 6 ms decay (Q = pi f 0.006,
12 to 15), "cast iron's damping" in the code. No loss factor for a cast block was found in the stage 3d sources or the code,
so that figure is borrowed and is a guess for this purpose. The one anchor per engine, at its own idle with no load, is as in
round one. Magnitude from an impulse through the filter code (`--load-sweep response`), in dB:

| preset | mode, Q | 100 Hz | 300 Hz | 620 Hz | 1240 Hz | 2500 Hz |
|---|---|---|---|---|---|---|
| i4_economy | 780 Hz, 14.7 | -35.6 | -15.3 | 3.1 | -4.4 | -19.6 |
| diesel_i4 | 715 Hz, 13.5 | -34.0 | -13.6 | 7.4 | -6.6 | -21.2 |
| school_bus | 642 Hz, 12.1 | -32.1 | -11.3 | 16.3 | -9.1 | -23.2 |
| sportbike | 795 Hz, 15.0 | -35.9 | -15.7 | 2.4 | -3.9 | -19.2 |

From 100 to 300 Hz it rises 20 to 21 dB over 1.58 octaves (about +13 dB per octave, the +12 plus the approach to the
peak), it peaks at the mode, and from 1240 to 2500 Hz it falls 15 dB over one octave. The shape is as intended.

#### Round one against round two (whole dB(A) at 7.5 m, `--cards parts`)

Gap to the card at nnorm 0.1, 0.3, 0.5, 0.7, 0.9 (off is the lever off). No load:

| preset | off | round 1 | round 2 | slope off / r1 / r2 / card |
|---|---|---|---|---|
| i4_economy | -8.2 -10.0 -15.0 -17.7 -23.0 | -7.6 -4.7 -0.6 -0.6 -2.9 | -4.8 -0.2 +8.2 +12.9 +15.3 | 15.8 / 50.8 / 76.7 / 40.3 |
| i4_midsize | -9.3 -6.1 -10.9 -16.9 -19.0 | -9.1 -5.1 -3.9 -4.1 -7.4 | -8.6 -2.8 +3.3 +9.6 +12.9 | 23.3 / 47.0 / 80.5 / 42.3 |
| v6 | -7.7 -9.5 -11.9 -11.1 -18.1 | -7.3 -5.0 +1.3 +1.5 -1.3 | -5.6 +0.8 +13.2 +14.6 +22.1 | 25.5 / 52.1 / 83.3 / 38.9 |
| pickup_v8 | -2.2 -1.6 -4.3 -5.2 -7.3 | -2.3 -2.2 -0.2 -2.5 -1.1 | -2.2 -1.3 +5.6 +12.1 +9.9 | 31.3 / 41.1 / 63.9 / 39.6 |
| diesel_i4 | -3.6 -4.8 -6.7 -10.5 -13.5 | +4.9 +4.6 +3.9 +1.4 -1.7 | +9.4 +7.3 +5.7 +1.6 -1.1 | 29.7 / 37.6 / 28.5 / 50.6 |
| sportbike | -0.4 -2.7 -7.0 -6.0 -8.1 | -0.5 -2.7 -6.5 -5.2 -3.8 | -0.5 -2.5 -0.7 +2.8 +6.1 | 24.4 / 29.5 / 45.6 / 36.1 |
| school_bus | -10.7 -9.8 -10.8 -11.2 -13.3 | -4.8 -4.2 -4.4 -4.0 -4.7 | -2.4 -2.1 -2.8 -4.5 -5.7 | 23.8 / 31.9 / 20.7 / 31.1 |

Full load:

| preset | off | round 1 | round 2 | slope off / r1 / r2 / card |
|---|---|---|---|---|
| i4_economy | -6.9 -7.1 -9.3 -8.1 -13.9 | +0.2 +8.8 +12.7 +12.3 +11.4 | +3.6 +17.9 +26.8 +26.0 +23.5 | 20.9 / 50.2 / 67.2 / 30.2 |
| i4_midsize | -6.6 -5.4 -7.8 -7.1 -14.0 | -0.5 +7.7 +11.2 +11.5 +8.9 | +2.8 +14.8 +23.0 +24.8 +21.2 | 20.8 / 48.9 / 66.7 / 30.7 |
| v6 | -4.3 -9.1 -12.4 -17.7 -11.6 | +4.2 +9.6 +10.8 +8.7 +5.8 | +17.3 +22.6 +25.3 +20.9 +16.8 | 27.5 / 47.7 / 45.2 / 44.0 |
| pickup_v8 | +7.9 +3.5 -2.2 -8.8 -13.9 | +8.3 +8.6 +8.9 +7.0 +3.1 | +8.7 +13.1 +19.8 +18.6 +10.7 | 9.3 / 38.1 / 54.0 / 44.7 |
| diesel_i4 | +3.0 +5.2 +7.2 +6.4 +2.6 | +13.0 +15.5 +17.7 +16.1 +12.2 | +18.0 +18.2 +19.5 +17.9 +16.1 | 41.6 / 40.6 / 37.0 / 39.7 |
| sportbike | -6.1 -8.0 -7.2 -3.1 -7.2 | -4.0 -1.3 +0.4 +5.0 +5.7 | +4.3 +10.4 +10.6 +14.3 +13.2 | 28.8 / 42.7 / 41.5 / 27.4 |
| school_bus | -7.8 -4.2 -0.1 +4.2 +5.2 | -0.6 +3.6 +7.4 +10.2 +10.7 | +1.8 +6.4 +9.2 +13.0 +14.2 | 51.0 / 45.2 / 47.6 / 8.8 |

Load span, full load minus no load, whole dB(A), at nnorm 0.1, 0.5, 0.9:

| preset | card | off | round 1 | round 2 |
|---|---|---|---|---|
| i4_economy | 7.3 4.3 1.3 | 8.6 10.0 10.4 | 15.1 17.6 15.6 | 15.7 22.9 9.5 |
| i4_midsize | 8.2 4.8 1.4 | 10.9 7.9 6.4 | 16.8 19.9 17.7 | 19.6 24.5 9.7 |
| v6 | 6.4 8.0 9.6 | 9.8 7.5 16.1 | 17.9 17.5 16.7 | 29.3 20.1 4.3 |
| pickup_v8 | 6.4 8.0 9.6 | 16.5 10.1 3.0 | 17.0 17.1 13.8 | 17.3 22.2 10.4 |
| diesel_i4 | 6.4 3.8 1.2 | 13.0 17.7 17.3 | 14.5 17.6 15.1 | 15.0 17.6 18.4 |
| sportbike | 9.5 6.5 3.6 | 3.8 6.3 4.5 | 6.0 13.4 13.1 | 14.3 17.8 10.7 |
| school_bus | 8.6 4.9 1.2 | 11.5 15.6 19.7 | 12.8 16.7 16.6 | 12.8 16.9 21.1 |

Sweep and cruise (`--load-sweep`, whole dB(A) at 1 m, lever off then on). Idle, no load: i4_economy 60.2 to 60.4, v6 61.0 to
61.1, pickup 65.9 to 66.0, diesel_i4 67.4 to 78.6, school_bus 73.1 to 80.2. Idle, full load: i4_economy 68.1 to 75.2, v6 70.9
to 87.1, diesel_i4 77.9 to 93.2, school_bus 84.1 to 92.6, sportbike 83.4 to 86.1. Rated, full load: i4_economy 86.3 to 129.0,
v6 97.1 to 130.4, pickup 94.5 to 129.6, sportbike 103.8 to 134.3, diesel_i4 101.6 to 113.5, school_bus 101.4 to 109.0. Cruise
at 50 km/h, whole: i4_economy 57.5 to 58.4 (round one 57.8), i4_midsize 56.6 to 57.1, v6 56.6 to 59.1 (round one 57.0),
pickup 67.6 to 68.2, diesel_i4 52.3 to 59.9, sportbike 66.6 unchanged, school_bus 57.9 to 62.0. Every row that moves by over
0.5 dB is the block; the intake and tailpipe columns are identical with the lever on and off.

#### Answers

Does the corrected law close the no-load gap without overshooting at full load? No. It is worse than round one on both
counts. At no load it closes the gap only at nnorm 0.1 to 0.3 (i4_economy -4.8, -0.2) and then overshoots by 3 to 22 dB on
the petrol cars from 0.5 to 0.9; the no-load slope is 64 to 83 against the card's 39 to 42. At full load the gap grows to
+3 to +27 dB (v6 +16.8 to +25.3, i4_economy up to +26.8, diesel_i4 +16 to +20).

What is left, per preset. i4_economy, i4_midsize, v6, pickup_v8: no-load gap right at 0.1 to 0.3 (v6 and i4_midsize still 6
to 9 dB low at 0.1), over by 3 to 22 dB from 0.5; full load over by 3 to 27 dB. sportbike: no load within 0.7 dB at 0.5 and
over 6 dB at 0.9; full load over by 4 to 14 dB. diesel_i4: over at every point, no load +9 falling to -1 and full load +16 to
+20 (its cylinder state is too efficient, see the separate fault below). school_bus: the best at no load (-2.1 to -5.7), full
load over by 2 to 14 dB; its card slope at full load, 8.8 dB per log10 rpm, is far below anything the model gives (47.6).

Does the law give the card's load span shrinking with rpm? Not in a form that matches. The card span shrinks from 6 to 9 dB
at 0.1 to 1 to 4 dB at 0.9 on the i4s, the diesel, the sportbike and the school bus (the v6 and pickup cards grow, 6.4 to
9.6). The model's span with the lever on is 13 to 29 dB at 0.1 and 0.5 (the round-two peak makes it larger than round
one), and at 0.9 it falls to 9.5 and 9.7 on the two i4s and 4.3 on the v6 (card 9.6), but is 18.4 and 21.1 on the diesel and
the school bus, which rise. Lever off, the span is 4 to 18 dB with no common trend. The law does not deliver the shrinkage;
it makes the span at nnorm 0.1 and 0.5 too large.

Which band carries the full-load overshoot? No band spectrum was taken, so this rests on two indirect readings. First,
at full load the A-weighted and unweighted block levels are close (i4_economy 3745 rpm: 124.4 against 126.0 dB), against
13.5 dB apart with the lever off (72.4 against 85.9), so the added energy is in the A-weighted passband, roughly 500 Hz to
4 kHz: the mode and its -12 dB per octave skirt, not the lows. Second, the city table puts the biggest moves in the mid band
for the v6 (+20.0), the boxer (+16.8), diesel_truck (+10.2) and the step van (+8.1), and in the low band for the four-cylinder
cars (+11 to +15). The likely cause is the peak at the mode (Q 12 to 15, +2 to +16 dB at the mode on these presets): it
amplifies the force content at 640 to 800 Hz, which grows with rpm and load. This is a reading, not a measurement.

#### The five stage 3B tests with round two (a temporary hook, removed before the commit)

Passes: CarFrontTests.AnIdlingHatchbackIsLouderInFrontThanBehind,
TwoOutletMachineTests.AnIdlingBusIsLouderAtItsEngineThanAtItsTailpipe, CabinTests.InsideIsQuieterAndDarkerThanOutside,
CabinTests.AnIdlingEngineIsLiftedByTheLoudnessLaw. Fails: CabinTests.AHatchbackInsideIsAsLoudAsOne (87.6 dB, window 65
to 85) and CityFleetVoiceTests.EveryCityVehicleSoundsAsApproved. In round one the loudness-law test failed and the hatchback
test passed; they have swapped. A sixth test, TwoOutletMachineTests.TheIntakeVoiceCarriesSomethingWorthHearing, also fails
with the lever on (3.9 dB, window -30 to -1); it is not one of the five and was not looked into.

Largest band move per preset in CityFleetVoiceTests, approved to lever on, round two (round one in brackets): boxer4_street
+16.8 mid (+8.9 low); cummins_compound +1.1 high (+1.3 mid); diesel_i4 +4.0 high (+3.8 low); diesel_truck +10.2 mid (+6.4
mid); duramax_compound +1.3 high (-1.4 low); i4_compact +11.2 low (+8.7); i4_economy +12.0 low (+9.4); i4_midsize +14.4 low
(+10.8); i4_sport_street +10.0 high (+3.5 low); i4_turbo +2.6 high (+1.5 mid); i6_street +15.3 low (+13.0); mail_truck
+10.6 low (+8.3); pickup_v8_flowmaster +0.9 low (+0.6); police_interceptor +10.4 low (+8.6); single +1.7 high (within
0.5); step_van +8.1 mid (+5.7); transit_bus +5.1 mid (+5.1 high); v6 +20.0 mid (+13.9 low); v8_mild +0.7 mid (within 0.5);
vtwin_slipon +0.6 mid (within 0.5); vtwin_stock +8.2 mid (+5.6 low). Every move is larger than in round one except the
transit bus (equal), cummins_compound and duramax_compound (small either way).

#### Wire hash and door fingerprint

Found the way stage 3c did: the build writes them as constants, `obj/OpenFPS.Common/debug/WireContract.g.cs` and
`obj/OpenFPS.Sound/debug/DoorModelFingerprint.g.cs` under the artifacts folder. After the round-two build the wire hash is
d1569359043b (the same as local main, so no joint server and client deploy) and the door fingerprint is d163818bf3ff (no
door renders to make again).

#### Not done

The damping is borrowed from the struct resonators (no loss factor for a cast block was found), not fitted. No band
spectrum was taken to confirm which band carries the overshoot. No variant without the peak (a heavily damped mode, or a plain
second-order Butterworth high-pass at a lower frequency) was tried. No listening and no `--cards` renders. The sixth
failing test was not looked into.

### Round three: the textbook chain (structure, then radiation efficiency)

Round two's note above that the peak is "likely" the cause of the overshoot is answered below by a band spectrum: the peak
is part of it, but the larger part is how much force the pressure puts at the mode at full load against at the anchor.

The path, behind the same lever `LAB_ACCEL`, replacing round two's:

1. Structure. A force-driven single mode's velocity over force is s / (m s^2 + c s + k): stiffness-controlled (w F) under the
   first mode, mass-controlled (F / (w m)) over it, a peak of Q = 1 / eta at it. Built as a constant-skirt-gain band pass
   (`EngineSynth.AccelPathCoefficients`) at the existing first mode (`structHz[0]`, 620 Hz at a 125 mm bore, scaled by the
   bore: 642 to 795 Hz on these presets).
2. Radiation. Pressure goes as sqrt(sigma) times velocity, sigma = (ka)^2 / (1 + (ka)^2), the pulsating sphere. sqrt(sigma) is
   the magnitude of a first-order high pass at ka = 1, f = c / (2 pi a), c = 343 m/s.
3. The size a is the radius of the sphere of the block's volume, from bore, stroke and cylinder count only
   (`EngineSynth.BlockRadius`): per cylinder a slab 1.25 bores long, 2 bores wide and (2 strokes + 1 bore) high, so
   V = cylinders x 1.25 bore x 2 bore x (2 stroke + bore) and a = (3 V / 4 pi)^(1/3). There is no per-preset number.
4. Net: w^2 under ka = 1, w from there to the mode, 1/w above it. No second low pass.
5. One anchor per engine at its own idle with no load, as before (`--load-sweep anchors`; the anchors are different numbers,
   i4_economy 1.06e-5 against round two's 2.24e-5, because the path has a different gain at the idle's harmonics).

The loss factor. A damping table for metal structures gives a viscous damping ratio zeta of 0.02 to 0.04 for continuous
metal structures and 0.03 to 0.07 with joints (read through a search summary, not the full table), and eta = 2 zeta, so 0.04
to 0.08 and 0.06 to 0.14. A material figure for gray cast iron, about 0.001 (a Stuttgart study, also a search summary), is
the material alone, not a bolted block with a head, pan and mounts. The brief's 0.02 to 0.05 was not found as such. The
default is `DefaultBlockLossFactor` = 0.05, Q = 20. One thing in the brief does not hold: Q = 1 / eta, so eta 0.02 to 0.05 is a
Q of 20 to 50, sharper than round two's Q of 12 to 15 (eta 0.07 to 0.08), not broader. So round two's Q was not the reason for
its peak; round three's peak is higher still. A single mode also overstates a peak: a real block has overlapping modes above
about 640 Hz. The unread sources (the IOA Matthews and Yuan papers were not reachable, one PDF was binary) may hold a
better figure. A run with eta = 0.14 (`LAB_ETA=0.14`) is below.

The block's size. The formula gives a = 13.7 to 25.8 cm and ka = 1 at 211 to 399 Hz, not 110 to 180 Hz. A block 0.3 to 0.5 m
across has a radius of 0.15 to 0.25 m, so ka = 1 at 220 to 360 Hz; 110 to 180 Hz would need a radius of 0.3 to 0.5 m, a
block as large as a truck engine. The corner is nearer the mode than the brief supposed, so the +6 dB per octave stretch
between them is short: under one octave on the petrol presets.

Magnitude from an impulse through the filter code (`--load-sweep response`, eta 0.05), dB:

| preset | mode | a | ka = 1 | 100 Hz | 300 Hz | 620 Hz | 1240 Hz | 2500 Hz |
|---|---|---|---|---|---|---|---|---|
| i4_economy | 780 Hz | 15.3 cm | 356 Hz | -29.1 | -10.7 | 5.4 | 0.0 | -9.4 |
| i4_midsize | 731 Hz | 17.7 cm | 309 Hz | -27.3 | -9.3 | 8.6 | -1.2 | -10.1 |
| v6 | 715 Hz | 20.2 cm | 270 Hz | -26.1 | -8.5 | 10.0 | -1.5 | -10.3 |
| pickup_v8 | 707 Hz | 23.1 cm | 236 Hz | -25.0 | -7.8 | 10.8 | -1.6 | -10.4 |
| diesel_i4 | 715 Hz | 18.4 cm | 297 Hz | -26.8 | -8.8 | 9.8 | -1.6 | -10.3 |
| sportbike | 795 Hz | 13.7 cm | 399 Hz | -30.2 | -11.6 | 4.4 | 0.3 | -9.2 |
| school_bus | 642 Hz | 25.8 cm | 211 Hz | -23.3 | -6.2 | 20.8 | -3.2 | -11.3 |

Above the mode it falls about 10 dB over the octave 1240 to 2500 Hz (the bilinear mapping adds a little), -6 dB per octave
plus the skirt of the peak.

#### Rounds one, two and three side by side (whole dB(A) at 7.5 m, `--cards parts`)

Gap to the card at nnorm 0.1, 0.3, 0.5, 0.7, 0.9, and the slope per log10 rpm (off / round 1 / round 2 / round 3 / card).
No load:

| preset | off | round 1 | round 2 | round 3 | slope |
|---|---|---|---|---|---|
| i4_economy | -8.2 -10.0 -15.0 -17.7 -23.0 | -7.6 -4.7 -0.6 -0.6 -2.9 | -4.8 -0.2 +8.2 +12.9 +15.3 | -6.0 -1.9 +5.3 +9.3 +11.8 | 15.8 / 50.8 / 76.7 / 72.2 / 40.3 |
| i4_midsize | -9.3 -6.1 -10.9 -16.9 -19.0 | -9.1 -5.1 -3.9 -4.1 -7.4 | -8.6 -2.8 +3.3 +9.6 +12.9 | -8.9 -3.9 +0.6 +6.0 +10.5 | 23.3 / 47.0 / 80.5 / 75.5 / 42.3 |
| v6 | -7.7 -9.5 -11.9 -11.1 -18.1 | -7.3 -5.0 +1.3 +1.5 -1.3 | -5.6 +0.8 +13.2 +14.6 +22.1 | -6.6 -1.5 +9.1 +10.0 +20.4 | 25.5 / 52.1 / 83.3 / 80.0 / 38.9 |
| pickup_v8 | -2.2 -1.6 -4.3 -5.2 -7.3 | -2.3 -2.2 -0.2 -2.5 -1.1 | -2.2 -1.3 +5.6 +12.1 +9.9 | -2.3 -1.9 +2.2 +6.7 +4.8 | 31.3 / 41.1 / 63.9 / 54.3 / 39.6 |
| diesel_i4 | -3.6 -4.8 -6.7 -10.5 -13.5 | +4.9 +4.6 +3.9 +1.4 -1.7 | +9.4 +7.3 +5.7 +1.6 -1.1 | +9.5 +6.9 +6.8 +1.5 -1.9 | 29.7 / 37.6 / 28.5 / 27.5 / 50.6 |
| sportbike | -0.4 -2.7 -7.0 -6.0 -8.1 | -0.5 -2.7 -6.5 -5.2 -3.8 | -0.5 -2.5 -0.7 +2.8 +6.1 | -0.5 -2.6 -2.1 +1.5 +4.5 | 24.4 / 29.5 / 45.6 / 43.0 / 36.1 |
| school_bus | -10.7 -9.8 -10.8 -11.2 -13.3 | -4.8 -4.2 -4.4 -4.0 -4.7 | -2.4 -2.1 -2.8 -4.5 -5.7 | -2.0 -1.9 -1.3 -5.4 -6.6 | 23.8 / 31.9 / 20.7 / 16.6 / 31.1 |

Full load:

| preset | off | round 1 | round 2 | round 3 | slope |
|---|---|---|---|---|---|
| i4_economy | -6.9 -7.1 -9.3 -8.1 -13.9 | +0.2 +8.8 +12.7 +12.3 +11.4 | +3.6 +17.9 +26.8 +26.0 +23.5 | +2.5 +15.3 +25.0 +24.4 +23.2 | 20.9 / 50.2 / 67.2 / 68.3 / 30.2 |
| i4_midsize | -6.6 -5.4 -7.8 -7.1 -14.0 | -0.5 +7.7 +11.2 +11.5 +8.9 | +2.8 +14.8 +23.0 +24.8 +21.2 | +1.5 +12.2 +20.3 +24.5 +21.1 | 20.8 / 48.9 / 66.7 / 69.2 / 30.7 |
| v6 | -4.3 -9.1 -12.4 -17.7 -11.6 | +4.2 +9.6 +10.8 +8.7 +5.8 | +17.3 +22.6 +25.3 +20.9 +16.8 | +13.6 +18.9 +21.4 +18.3 +16.6 | 27.5 / 47.7 / 45.2 / 49.6 / 44.0 |
| pickup_v8 | +7.9 +3.5 -2.2 -8.8 -13.9 | +8.3 +8.6 +8.9 +7.0 +3.1 | +8.7 +13.1 +19.8 +18.6 +10.7 | +8.5 +10.5 +16.6 +16.9 +8.9 | 9.3 / 38.1 / 54.0 / 51.7 / 44.7 |
| diesel_i4 | +3.0 +5.2 +7.2 +6.4 +2.6 | +13.0 +15.5 +17.7 +16.1 +12.2 | +18.0 +18.2 +19.5 +17.9 +16.1 | +18.3 +18.3 +19.2 +17.0 +16.3 | 41.6 / 40.6 / 37.0 / 35.7 / 39.7 |
| sportbike | -6.1 -8.0 -7.2 -3.1 -7.2 | -4.0 -1.3 +0.4 +5.0 +5.7 | +4.3 +10.4 +10.6 +14.3 +13.2 | +4.4 +9.1 +9.1 +13.1 +12.6 | 28.8 / 42.7 / 41.5 / 40.2 / 27.4 |
| school_bus | -7.8 -4.2 -0.1 +4.2 +5.2 | -0.6 +3.6 +7.4 +10.2 +10.7 | +1.8 +6.4 +9.2 +13.0 +14.2 | +1.8 +7.9 +9.7 +13.2 +15.1 | 51.0 / 45.2 / 47.6 / 48.3 / 8.8 |

Mean absolute gap to the card over the five nnorm, no load / full load:

| preset | off | round 1 | round 2 | round 3 |
|---|---|---|---|---|
| i4_economy | 14.8 / 9.1 | 3.3 / 9.1 | 8.3 / 19.6 | 6.9 / 18.1 |
| i4_midsize | 12.4 / 8.2 | 5.9 / 8.0 | 7.4 / 17.3 | 6.0 / 15.9 |
| v6 | 11.7 / 11.0 | 3.3 / 7.8 | 11.3 / 20.6 | 9.5 / 17.8 |
| pickup_v8 | 4.1 / 7.3 | 1.7 / 7.2 | 6.2 / 14.2 | 3.6 / 12.3 |
| diesel_i4 | 7.8 / 4.9 | 3.3 / 14.9 | 5.0 / 17.9 | 5.3 / 17.8 |
| sportbike | 4.8 / 6.3 | 3.7 / 3.3 | 2.5 / 10.6 | 2.2 / 9.7 |
| school_bus | 11.2 / 4.3 | 4.4 / 6.5 | 3.5 / 8.9 | 3.4 / 9.5 |

Load span, full minus no load, whole dB(A), at nnorm 0.1, 0.5, 0.9:

| preset | card | off | round 1 | round 2 | round 3 |
|---|---|---|---|---|---|
| i4_economy | 7.3 4.3 1.3 | 8.6 10.0 10.4 | 15.1 17.6 15.6 | 15.7 22.9 9.5 | 15.8 24.0 12.7 |
| i4_midsize | 8.2 4.8 1.4 | 10.9 7.9 6.4 | 16.8 19.9 17.7 | 19.6 24.5 9.7 | 18.6 24.5 12.0 |
| v6 | 6.4 8.0 9.6 | 9.8 7.5 16.1 | 17.9 17.5 16.7 | 29.3 20.1 4.3 | 26.6 20.3 5.8 |
| pickup_v8 | 6.4 8.0 9.6 | 16.5 10.1 3.0 | 17.0 17.1 13.8 | 17.3 22.2 10.4 | 17.2 22.4 13.7 |
| diesel_i4 | 6.4 3.8 1.2 | 13.0 17.7 17.3 | 14.5 17.6 15.1 | 15.0 17.6 18.4 | 15.2 16.2 19.4 |
| sportbike | 9.5 6.5 3.6 | 3.8 6.3 4.5 | 6.0 13.4 13.1 | 14.3 17.8 10.7 | 14.4 17.7 11.7 |
| school_bus | 8.6 4.9 1.2 | 11.5 15.6 19.7 | 12.8 16.7 16.6 | 12.8 16.9 21.1 | 12.4 15.9 22.9 |

The loss factor at eta 0.14 (Q 7), slope per log10 rpm and the gap at nnorm 0.9 (`--cards parts` only; eta 0.05 / eta 0.14):

| preset | load | slope, 0.05 | slope, 0.14 | card | gap at 0.9 |
|---|---|---|---|---|---|
| i4_economy | none | 72.2 | 69.1 | 40.3 | +11.8 / +8.8 |
| i4_economy | full | 68.3 | 63.8 | 30.2 | +23.2 / +20.8 |
| i4_midsize | none | 75.5 | 66.2 | 42.3 | +10.5 / +4.2 |
| i4_midsize | full | 69.2 | 62.5 | 30.7 | +21.1 / +18.1 |
| v6 | none | 80.0 | 71.4 | 38.9 | +20.4 / +12.2 |
| v6 | full | 49.6 | 53.1 | 44.0 | +16.6 / +14.9 |
| pickup_v8 | none | 54.3 | 53.0 | 39.6 | +4.8 / +4.6 |
| pickup_v8 | full | 51.7 | 49.4 | 44.7 | +8.9 / +8.5 |
| diesel_i4 | none | 27.5 | 29.8 | 50.6 | -1.9 / -1.0 |
| diesel_i4 | full | 35.7 | 37.4 | 39.7 | +16.3 / +14.8 |
| sportbike | none | 43.0 | 41.6 | 36.1 | +4.5 / +3.9 |
| sportbike | full | 40.2 | 46.2 | 27.4 | +12.6 / +12.2 |
| school_bus | none | 16.6 | 22.9 | 31.1 | -6.6 / -5.7 |
| school_bus | full | 48.3 | 45.7 | 8.8 | +15.1 / +12.7 |

Even a Q of 7 leaves the no-load slopes of the two i4s and the v6 at 66 to 71 (card 39 to 42). The peak is not what makes the slopes steep.

Sweep and cruise (`--load-sweep`) are in `sweep_on.txt` (not committed). Every row that moves by over 0.5 dB is the block;
the intake and tailpipe columns are identical with the lever on and off.

#### Where the overshoot lives: octave bands of the block at full load, nnorm 0.9 (unweighted, dB at 1 m, `--load-sweep bands`)

| band | i4_economy 4485 rpm off | on | on minus off | diesel_i4 2919 rpm off | on | on minus off |
|---|---|---|---|---|---|---|
| 63 Hz | 37.2 | 49.7 | +12.5 | 50.1 | 44.5 | -5.6 |
| 125 Hz | 80.4 | 107.4 | +27.0 | 86.0 | 83.0 | -3.0 |
| 250 Hz | 71.7 | 113.4 | +41.7 | 70.8 | 89.1 | +18.3 |
| 500 Hz | 66.4 | 119.6 | +53.2 | 94.0 | 116.4 | +22.4 |
| 1 kHz | 70.0 | 129.5 | +59.5 | 94.7 | 104.5 | +9.8 |
| 2 kHz | 67.1 | 83.7 | +16.6 | 98.0 | 97.2 | -0.8 |
| 4 kHz | 61.3 | 67.3 | +6.0 | 88.4 | 88.2 | -0.2 |
| 8 kHz | 41.6 | 50.2 | +8.6 | 87.6 | 87.6 | 0.0 |

On the petrol four the overshoot is the 250 Hz to 1 kHz bands, 42 to 60 dB above lever off, the octave holding the mode
(500 Hz band edges 354 to 707 Hz, 1 kHz band 707 to 1414 Hz; the mode is 780 Hz). The lows (63, 125 Hz) are 12 to 27 dB
up. On the diesel the knock and valves already carry 500 Hz to 8 kHz and the path adds 22 dB at 500 Hz and 10 dB at 1 kHz;
above 2 kHz it adds nothing (within 0.8 dB). So the path does not double the knock path above the mode on the diesel; on
the petrol four it lifts 2 kHz by 16.6 dB (the knock is buried there on a petrol engine, so that is the path alone).

The reason is the anchor. The anchor is set where the cylinder gauge pressure is the motoring compression and expansion
(smooth, nearly all in the first few harmonics of the firing frequency), so the path's gain is set by almost no force at
500 Hz to 1 kHz. At full load the pressure rises steeply when the charge burns and its spectrum is broad; the force at the
mode is then far above what it was at the anchor (the band table shows 53 to 60 dB more output than lever off at 500 Hz to
1 kHz), content the thud's 180 Hz pole had been keeping out. This is the reading of the table, not a separate measurement. Any filter that does not
remove that content overshoots at full load by the amount the filter passes it, whatever its shape under the mode: eta 0.05
against 0.14 and round two's Q make a few decibels of difference, not tens.

#### The five stage 3B tests with round three (a temporary hook, removed before the commit)

Passes: CarFrontTests.AnIdlingHatchbackIsLouderInFrontThanBehind,
TwoOutletMachineTests.AnIdlingBusIsLouderAtItsEngineThanAtItsTailpipe, CabinTests.InsideIsQuieterAndDarkerThanOutside,
CabinTests.AnIdlingEngineIsLiftedByTheLoudnessLaw. Fails: CabinTests.AHatchbackInsideIsAsLoudAsOne (86.3 dB, window 65 to 85)
and CityFleetVoiceTests.EveryCityVehicleSoundsAsApproved. The sixth test, TwoOutletMachineTests.TheIntakeVoiceCarriesSomething
WorthHearing, fails by 0.014 dB (-0.986 dB, window -30 to -1); in round two it failed at 3.9 dB. The hook was applied to
all 45 engine presets with the round-three anchors; a first pass with seven anchors only moved the seven.

Largest band move per preset in CityFleetVoiceTests, approved to lever on, round three (round two in brackets): boxer4_street
+13.6 mid (+16.8); cummins_compound +1.2 high (+1.1); diesel_i4 +4.1 high (+4.0); diesel_truck +10.4 mid (+10.2);
duramax_compound +1.0 high (+1.3); i4_compact +10.3 low (+11.2); i4_economy +11.1 low (+12.0); i4_midsize +12.9 low (+14.4);
i4_sport_street +7.3 high (+10.0); i4_turbo +2.2 high (+2.6); i6_street +14.3 low (+15.3); mail_truck +9.7 low (+10.6);
pickup_v8_flowmaster +0.7 low (+0.9); police_interceptor +9.5 low (+10.4); single +1.8 high (+1.7); step_van +9.0 mid
(+8.1); transit_bus +5.3 mid (+5.1); v6 +16.3 low (+20.0 mid); vtwin_stock +6.9 mid (+8.2). Mostly 1 to 4 dB smaller than
round two, and still large.

#### What the lever's answers are

Does it put the no-load and full-load slopes within the card's range, and by how much is each preset off? No. No-load slopes
of the four petrol cars are 72.2, 75.5, 80.0 and 54.3 against 40.3, 42.3, 38.9 and 39.6, so 14 to 41 per log10 rpm too
steep; round one was 50.8, 47.0, 52.1 and 41.1, nearer. The sportbike is 43.0 against 36.1 (7 steep), the diesel 27.5
against 50.6 (23 shallow) and the school bus 16.6 against 31.1 (14.5 shallow). Full-load slopes are 68.3, 69.2, 49.6, 51.7,
35.7, 40.2 and 48.3 against 30.2, 30.7, 44.0, 44.7, 39.7, 27.4 and 8.8: 38 to 39 too steep on the i4s, 5 to 7 on the v6 and
pickup, 4 shallow on the diesel, 13 steep on the sportbike and 39.5 on the school bus. Round three is no better than round
two and worse than round one: the theory put the knee and the 1/w skirt where the model's force has most content.

What is left of the load span problem? All of it. The card's span falls from 6 to 10 dB at nnorm 0.1 to 1 to 4 dB at 0.9
for the i4s, the diesel, the sportbike and the school bus; the model's is 12 to 27 dB at 0.1 and 0.5 and 5.8 to 23 dB at
0.9. Only the v6 shrinks at 0.9 (5.8), and the card's v6 grows. The two i4s fall from 24 dB at 0.5 to 12 to 13 at 0.9,
still ten times the card.

Which physical quantity carries the model's too-large load span? Not the block's transfer function: four filters (a 180 Hz
pole, w^2 to Nyquist, a force-driven mode with a low pass, and this chain) all leave a span of 12 to 27 dB. What changes
with load is the force that goes into the path, and the code gives the block only one force.

#### What the code has for the load-independent part of a real engine's noise (not built)

- Thud. `thud = _blockLp * 5.0e-8f`, with `_blockLp` a 180 Hz pole on `blockLow`, the sum over cylinders of
  `cy.Pressure - Gas.Atmosphere`. It is linear in the cylinder gauge pressure with no load-independent term. The gauge
  pressure includes the motoring compression (load-independent), but the burn adds to it by an amount that grows with
  charge, so it is not a force that exists with the throttle shut.
- Knock. `knock += dp` while `cy.Burning`, the rate of pressure rise, driven through the structure resonators and
  `CombustionKnock`: zero without combustion, so it is purely a load term (a real engine's is too, a large part of it).
- Inertia force of the reciprocating mass, m r w^2 (and the second-order term at 2 w): not in the code. The piston and rod
  masses are not parameters, and the crank dynamics uses the crank's inertia as one lump (`e.InertiaKgM2`). The geometry
  (`_crankRadius`, `_rodLength`) is used for the volume and the torque lever only. This force grows as rpm squared with no
  load, which is the load-independent term the card has (its span shrinks with rpm because this term takes over from the
  pressure force). As an order of magnitude with typical masses (mine, not from the code or a source), a 0.4 kg piston and a third of a
  rod on a 43 mm crank radius at 6000 rpm give about 7 kN per cylinder against a peak gas force of 30 kN or more at full
  load, so it matters at the top of the speed range only.
- Piston slap: not in the code (no side-force model; the piston's lateral motion and clearance are not parameters). The
  comment at the block's anchor names it among the sources of the 40 log N that petrol blocks show above 6,000 rpm.
- Valvetrain. `_click` is triggered as each valve leaves and lands its seat and drives `_structValves`, scaled by
  `impactRpm`: `0.6 + 0.4 * min(1, rpm / 3000)`, or with the lab lever `ImpactSpeed` an impact that follows the cam's lift
  rate times the speed. It grows with rpm and is independent of load. Of the three it is the one the code has.
- Friction. `Friction(rpm)` is a torque that slows the crank and goes into the crank dynamics; it is not a radiated source.

My reading, unproven here: the card's falling span with rpm is the inertia force (m r w^2) and the valvetrain taking over
from the pressure force as the pressure force's share at the anchor-dominant bands falls. The model has a valvetrain term
(rpm-dependent, load-independent) but no inertia force; the block's path has only the pressure. Adding the inertia force
as a second input to the same path, with the piston and rod masses taken from the bore and stroke by a stated rule, is the
test that would say. Not built, as asked.

Round four built it and the reading did not hold: see "Round four: the reciprocating inertia force and piston slap" below.

#### Wire hash and door fingerprint

After the round-three build: the wire hash is d1569359043b (unchanged, so no joint server and client deploy) and the door
fingerprint is d163818bf3ff (unchanged, no door renders to make again).

#### Not done

The unread loss-factor sources (the IOA papers, one PDF) were not read, and the eta figures come from search summaries. No
overlapping modes (the single mode overstates the peak). No inertia force or piston slap, as asked. No `--cards` renders and
no listening. The anchor is still taken at the idle, which is the cause of the full-load overshoot above; a second anchor at
a loaded point would fix the level there and not the shape, and was not tried because the brief asks for one anchor. The
lever stays off; nothing in the game changed.

### Round four: the reciprocating inertia force and piston slap

The question: does the card's load span fall with rpm because a load-independent force (the reciprocating inertia) takes over
from the gas force, with the code giving the block only the gas force? Answer, measured: no. The inertia force changes the
whole by 0.0 to 0.6 dB on the approved path and on rounds one and three, and the span does not fall. What it does and why it
cannot show is below. Nothing in the game changed; both new levers are off by default.

What was built (lab only; `LAB_INERTIA=1` and `LAB_SLAP=1`, each independent of `LAB_ACCEL`):

1. Inertia. Per cylinder, F = -m r w^2 (cos t + lambda cos 2t), lambda = r / L from the code's crank radius and rod length
   (slider-crank, the force along the bore on the crank). It is added to that cylinder's gas force where the block force is
   summed: `blockLow` is gauge pressure, so the inertia force goes in as F / piston area, and neither term is rescaled.
2. The reciprocating mass comes from the bore: `EngineSynth.PistonMassKg(bore)`, 0.474 kg at 96 mm times (bore / 96 mm)^3.
   There is NO formula from Taylor or Heywood behind this: I could not find one. The only anchor is a published 474 g piston
   for a GM L83 (an article; the bore is not stated there and 96 mm is my assumption), the cube is geometric similarity, and
   the rod's small end, the pin and the rings are not added, so the mass is a lower bound. The figures on the sportbike (about
   13 kN at 10,700 rpm) rest on this.
3. Piston slap. The side thrust on the liner is (gas + inertia) tan(phi), sin(phi) = lambda sin(t) (Dolatabadi et al., J. Sound
   Vib. 352, 2015, Eq. 1). Each sign change of the thrust is one impulse through the knock resonators, sized by the step of the
   thrust over that sample times the rate. THAT SIZE IS NOT SOURCED: the paper takes the surface vibration velocity as the
   impact velocity (its Eq. 12, energy conservation) and gives no closed form for the impact velocity from the thrust, so the
   thrust rate is a stand-in I chose. Slap does run: 200 to 3400 hits per measuring window (two per cylinder per revolution,
   `slap hits` in `--load-sweep bands`).
4. Measured through the approved lever-off path and through round one's path (`LAB_ACCEL=r1`, the second difference of the
   block force through the 180 Hz pole, restored as an option) and round three's chain (`LAB_ACCEL=1`).
5. The anchor stays one per engine at its own idle with no load, and is taken again with the force in.

Idle before re-anchoring: with the inertia force in, the idle's block signal rose by 0.4 dB (i4_economy), 0.6 (i4_midsize),
1.4 (sportbike), 0.1 (diesel_i4) and 0.0 (v6, pickup_v8, school_bus), on round one's path; round three's path the same to
0.2 dB. The anchors moved by those amounts and no more.

#### The forces

Peak force per cylinder, N: the gas force is (gauge pressure) x (piston area) at each sample, the maximum over the measuring
window and the cylinders, taken before any filter, and NOT a sum over cylinders. The inertia force is the formula above.
The no-load state is the throttle that gives zero brake torque (the card's no load), found by the same scan the card uses.

| preset | nnorm | rpm | no load: gas / inertia / inertia over gas | full load: gas / inertia / inertia over gas |
|---|---|---|---|---|
| i4_economy | 0.1 | 1165 | 1800 / 257 / 0.14 | 33367 / 266 / 0.01 |
| i4_economy | 0.9 | 4485 | 10443 / 3813 / 0.37 | 49449 / 3964 / 0.08 |
| i4_midsize | 0.1 | 1148 | 4673 / 444 / 0.10 | 42829 / 456 / 0.01 |
| i4_midsize | 0.9 | 4332 | 9631 / 6326 / 0.66 | 54273 / 6544 / 0.12 |
| v6 | 0.1 | 1135 | 2481 / 414 / 0.17 | 54377 / 429 / 0.01 |
| v6 | 0.9 | 4775 | 15722 / 7332 / 0.47 | 74552 / 7604 / 0.10 |
| pickup_v8 | 0.1 | 982 | 3834 / 369 / 0.10 | 50306 / 385 / 0.01 |
| pickup_v8 | 0.9 | 4038 | 18817 / 6256 / 0.33 | 79299 / 6514 / 0.08 |
| diesel_i4 | 0.1 | 991 | 27618 / 384 / 0.01 | 44900 / 390 / 0.01 |
| diesel_i4 | 0.9 | 2919 | 30251 / 3372 / 0.11 | 88514 / 3519 / 0.04 |
| sportbike | 0.1 | 2347 | 2254 / 617 / 0.27 | 52202 / 641 / 0.01 |
| sportbike | 0.9 | 10723 | 17894 / 12895 / 0.72 | 56279 / 13253 / 0.24 |
| school_bus | 0.1 | 815 | 42290 / 567 / 0.01 | 74475 / 579 / 0.01 |
| school_bus | 0.9 | 1735 | 44081 / 2602 / 0.06 | 130833 / 2775 / 0.02 |

A correction to my own first reading. My first bands run held "no load" at a closed throttle, where the engine is motoring and
the peak gas force on the i4_economy was 482 N; the card's no load is 1.8 kN at 0.1 and 10.4 kN at 0.9 (the compression
stroke with the throttle that just carries the engine). On that closed throttle the inertia peak was five to nine times the
gas peak, and the inertia line stood 21 dB out of its octave band; at the card's no load it is 0.4 times the gas peak on the
i4_economy and 0.7 on the sportbike, and the same line moves by 2 to 5 dB. The bands table below uses the card's state. The
inertia force is at most 0.72 of the gas force at no load and 0.24 at full load.

#### Octave bands of the block

Change when the inertia force is put in (round one's path, dB, nnorm 0.9, 125 Hz band for the cars and the 500 Hz band for the
sportbike, where twice the rotation frequency lies; every other band moves by 1.4 dB or less on all presets):

| preset | no load | full load |
|---|---|---|
| i4_economy | -2.4 (125 Hz) | -3.8 |
| i4_midsize | +4.8 (125 Hz) | -5.6 |
| diesel_i4 | -5.3 (125 Hz) | -1.8 |
| sportbike | +7.8 (500 Hz) | -9.7 |
| v6, pickup_v8, school_bus | 0.0 | 0.0 |

The inertia force lifts or lowers exactly one band: the one holding the second order (twice the rotation frequency), because
the primary term sums to zero across the cylinders of an in-line four and both orders sum to zero on the v6, the v8 and the
in-line six bus (their lines are exactly zero, which is balance, not a missing term). It lowers the band at full load because
the inertia force opposes the gas peak near the top of the stroke. At nnorm 0.1 it moves nothing by more than 0.6 dB (the
sportbike's 63 Hz band falls 5.7 dB at no load). Adding slap changes no band by more than 0.3 dB.

#### The load span

Whole dB(A) at 7.5 m, full minus no load, nnorm 0.1, 0.5, 0.9. Card, then the approved path (off), round one with the inertia
force and slap, round three with them:

| preset | card | off | round one, inertia and slap | round three, inertia and slap |
|---|---|---|---|---|
| i4_economy | 7.3 4.3 1.3 | 8.6 10.0 10.4 | 14.9 17.7 15.8 | 15.6 24.1 13.0 |
| i4_midsize | 8.2 4.8 1.4 | 10.9 7.9 6.2 | 16.4 19.8 17.5 | 18.1 24.7 12.5 |
| v6 | 6.4 8.0 9.6 | 9.8 7.5 16.1 | 17.9 17.5 16.7 | 26.6 20.3 5.8 |
| pickup_v8 | 6.4 8.0 9.6 | 16.5 10.1 3.0 | 17.0 17.1 13.8 | 17.2 22.4 13.7 |
| diesel_i4 | 6.4 3.8 1.2 | 13.0 17.7 17.3 | 14.4 17.6 15.2 | 15.2 16.2 19.5 |
| sportbike | 9.5 6.5 3.6 | 3.8 6.3 4.7 | 5.6 12.1 10.1 | 13.3 17.2 12.0 |
| school_bus | 8.6 4.9 1.2 | 11.5 15.6 19.7 | 12.8 16.7 16.6 | 12.4 15.9 22.9 |

The card's span falls with rpm on four presets (7.3 to 1.3, 8.2 to 1.4, 6.4 to 1.2, 8.6 to 1.2). The model's does not on any
path: the approved path's span is unchanged by the inertia force and slap to 0.1 dB, and rounds one and three move by 0.0 to
0.4 dB on the cars (the sportbike's round-one spans fall by 1.3 and 3.0 dB at nnorm 0.5 and 0.9, 13.4 to 12.1 and 13.1 to
10.1, and are still 3 times the card's at 0.9). The no-load gap and slope tables change by 0.0 to 0.5 dB.

At idle, 0.75 and 1.0 of rated, the largest whole-level change from the inertia force and slap over the zero, road and full
states is 0.0 dB(A) on the v6, the pickup, the school bus; 0.1 on the diesel; 1.1 to 1.3 on the two in-line fours and 5.9 on
the sportbike (round one, in the overrun state at 11,700 rpm, where the gas force is smallest); on the approved path 0.3 dB or
less. Unweighted the in-line fours move 5 dB and the sportbike 8.7 in the same state (the second-order line, 0.7 kHz and
below, which the A-weighting takes down).

#### The stage 3B tests and the city (a temporary hook, removed before the commit)

The hook sets round three's path, the inertia force and slap on every engine the tests build, with an anchor taken again for
each of the 45 engines. (A first pass of mine ran a stale test build without the hook and passed everything; it was thrown
away, the Tests project was rebuilt with the hook and these are the rebuilt results.) Of the 26 tests in CarFront,
TwoOutletMachine and Cabin, 25 pass; `TheIntakeVoiceCarriesSomethingWorthHearing` fails at -0.986 against a range ending at -1,
as it did in round three, which also failed `AHatchbackInsideIsAsLoudAsOne` (that one passes now). `EveryCityVehicleSoundsAsApproved`
fails as in round three. Largest band move per preset in the city (round three, then with the inertia force and slap), dB:
boxer4_street +13.6 / +13.0, i4_compact +10.3 / +8.9, i4_economy +11.1 / +10.0, i4_midsize +12.9 / +11.1, i4_sport_street
+7.3 / +6.7, mail_truck +9.7 / +7.7, vtwin_stock +6.9 / +5.6 (low), diesel_i4 +4.1 / +4.0, v6 +16.3 / +16.3, i6_street +14.3 /
+14.3, diesel_truck +10.4 / +10.4, police_interceptor +9.5 / +9.5, step_van +9.0 / +9.0, transit_bus +5.3 / +5.3; the rest
within 0.4 dB of round three. The largest move is still the v6's +16.3 dB, and the inertia force removes at most 2 dB of it.

#### Which part carried it, what is left, and why it cannot show

Neither carries the load span. The inertia force enters as a smooth sum of two lines at once and twice the rotation frequency
(75 and 150 Hz at 4,485 rpm), and at the card's no-load state its peak is only 0.1 to 0.7 of the gas force's. The gas force's
dp over each cylinder's pressure pulse is broadband from about 250 Hz to 2 kHz, so the whole's no-load level at nnorm 0.9
(gaps off: -7 to -23 dB(A) to the card) is set by the gas harmonics, not by two low lines that the A-weighting takes down by
10 to 20 dB. Slap, as built, is a one-sample impulse of a few hundred newtons at each reversal through the knock resonators,
small against the dp drive; adding it moved no band by more than 0.3 dB. Its size is a stand-in; a clearance-based impact velocity
with a source might be larger and was not found.

What is left, as a statement of what the structure needs: the card's no load at high rpm is louder than the model's by 7
to 23 dB(A) on the approved path with a source the code does not have. The measured candidates are the ones outside this round:
the block's impacts from clearances (slap with a sourced impact velocity, crankshaft bearing knock at load reversal, which
the code does not model at all, an inertia reversal at the bearing at TDC), valvetrain and chain noise growing with rpm, and
a second anchor at a loaded point. The coordinator's remark is borne out by the numbers: a smooth inertia force carries only
the first two orders, and it takes impacts at clearances to make it audible.

#### Wire hash and door fingerprint

The wire hash is d1569359043b and the door fingerprint is d163818bf3ff, both unchanged.

#### Not done

No source for the piston mass scaling or for the slap's impact size (both said above). No crankshaft bearing knock. No second
anchor. No listening. The rod, pin and ring masses are not in the reciprocating mass. Both levers stay off; no game sound,
stream or render changed.
