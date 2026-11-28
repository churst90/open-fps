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
