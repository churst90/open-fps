# Loudness at the ear

The loudness law compresses each source where it is loudest, at its reference distance, and then lets it fall at
the real rate. This plan asks whether it should compress by the level that reaches the ear, and how far to go
without losing the distance cue. Design only: nothing in the game changes with this document. It follows
todo.md item A ("The world heard quiet"), written 2026-11-20 on `loudness-at-the-ear-plan`.

## Contents

1. Summary
2. The law today
3. Candidate rules
4. The numbers
5. Engine against tyres at cruise
6. `/levels`, the listening calibration and Sean's +20 dB
7. Build stages
8. Decisions for Cody
9. Renders, instrument and sources

## 1. Summary

- Today's law is neutral at one point: a source whose level at 1.2 m is about 62 dB SPL (a talker) plays at its
  real level. A source quieter than that is lifted (a footstep at 10 m plays 14 dB over what its declared level
  gives there), and a louder one is pulled down (a car at 7.5 m plays 5.3 dB under life: 62.5 against 67.8 dB(A)).
  The pull-down is fixed at the source's reference distance, so it is the same for the car at 7.5 m as at 100 m,
  where the car is nearly inaudible and was never loud.
- Two rules were worked through against life (section 4). Rule (c), a knee in the level at the ear, fixes the
  car at 7.5 m and the far siren and gives up the real falloff of loud sources: it puts the talker at 5 m 8.4 dB
  over life (today 1.6 over) and the car at 30 m 10.1 dB over (today 5.3 under). Rule (e), a working
  distance per kind of source, takes the compression where the kind of source is measured and keeps the real 6 dB
  per doubling everywhere. At 7.5 m it gives the car exactly (c)'s level, 71.3 dB SPL (3.5 over the 40 km/h
  figure); the talker at 5 m stays at today's 50.0 (1.6 over); the car at 30 m is 59.3
  (3.5 over, a constant offset of the whole car, not a growing one). (e) is nearer life on the talker and car
  rows; (c) is nearer on the far siren (2.6 under against 21.5 under today, 9.3 under with (e) at a chosen 100 m)
  and the far rifle (3.5 under the full-scale cap at 100 m against 8.0 under for (e) and today).
- Recommended: rule (e), for the kinds of source that have a standard measuring distance: people (1 m, ANSI
  S3.5), road vehicles and trains (7.5 m, ISO 362 and ISO 3095). A source with no declared working distance
  plays exactly as today, so every approved sound that is not shown wrong (footsteps, machines, fountains, doors,
  gunfire) is bit for bit what it is. Where (e) cannot help from a standard, the far siren and gunfire,
  it says so and leaves them alone until Cody chooses (decisions 2 and 3): a siren's working distance has no
  standard and the one that puts it near life is chosen, not derived.
- What a working distance is (section 3.3): a declared number per kind of source, like `ReferenceDb`; it can be
  taken from the standard that the source's own declared level comes from rather than chosen for the mix; and
  until a source declares one, it behaves as today. Its effect where nothing clips is one constant: today's law
  plus (1 - c) x 20 log10(W / 1.2) dB, 8.8 dB for 7.5 m.
- Cost in the mixer: none per update. (e) is today's `PlaceAt` with a different reference, worked out when the
  voice is placed. (c) needed a log10 and a few multiplies per voice per update; it is kept as the alternative.
- No source, render or stream was changed to make this document. AudioLab gained `--loudness-law` (the table of
  section 4) and `--game-levels set=law` (the renders, in three versions). The wire hash and the door fingerprint
  do not move.


## 2. The law today

All of it is in `OpenFPS.Sound/Loudness.cs` unless said.

- Pivot and ceiling. `PivotDb` 70 (line 59), `ShippedCeilingDb` 112 (60), `PivotRenderedDb` =
  (70 - 112) x 0.45 = -18.9 dBFS (63), `RenderCeilingDbAt(c)` = 70 - (-18.9)/c (67): 112 at the shipped
  compression, the level at the ear that plays at full scale. `DefaultCompression` 0.45 (72), `MinCompression`
  0.2 (73).
- Compression applied: `PlaceAt(level, c)` (107). The reference distance is `10^((L - ceiling)/20)` held to
  `MinReferenceDistance` 1.2 and `MaxReferenceDistance` 40 (82, 86). What is left at the reference is
  compressed: rendered dB = (L - 20 log reference - ceiling) x c, gain = min(1, 10^(rendered/20)). A 159 dB rifle
  gets a 40 m reference (the clamp) and full scale out to 40 m; a footstep and a talker get 1.2 m and all their
  quietness in the gain.
- Distance. `RenderedGain(gain, reference, range, d)` (250): 1/d from the reference, a fade over the last quarter
  of the range. Applied per voice per update in `ApplyAcousticFilters`, FmodAudioProvider.cs:4762, from where the
  source is. So the compression is constant with distance and the falloff is the full 6 dB per doubling.
- Design full scale. `DesignFullScaleDb` (143) = 100.81 dB SPL for 0 dBFS: derived so a normal voice at a
  metre (ANSI S3.5, 62.35 dB) plays at its real level at 0.45. The listener's `ListeningLevelDb` moves only the
  ear model's tone correction (HearingSettings.cs:136 `PlayedAtEarDb`). `MasterMakeupDb` is +6 on the master
  (FmodAudioProvider.cs:985; OPENFPS_MASTER_MAKEUP_DB).
- Conventions. A recording or a render declares its buffer's full scale at a metre, and a speech line sits
  28 dB under it (`ReferenceRmsDbfs`); a physical voice declares a level that plays `PhysicalRmsDbfs` = 16 dB
  under full scale. Played SPL = 100.81 + rendered dBFS + (-28 or -16). This reproduces the measurements: the
  talker 62.3 (measured 62.5), the economy car at 40 km/h 62.5 at 7.5 m and 60.1 at 10 m (measured 62.5, 60.3).
- Ear model. `PlaceAt(level, timbre, c, earModel)` (155) and `PlaceHeard` (190) run the same law on the speech
  line as loud as the source (ISO 532-1). Measured effect: a car about 1.2 to 1.4 dB lower, the talker 0.9 higher.
  The tables below are the unweighted law; the ear model sits on top of every rule alike.
- Engine idle lift. `EngineVoiceState.CompensateLevel` (EngineProcessor.cs:964, set at FmodAudioProvider.cs:3457)
  lifts a voice to where the law places what its declared level is: `LiftDb` from `PlacedDb` of the declared
  level, at EngineProcessor.cs:985 (unweighted) and 1002 (timbre), cached by compression (about 1322). It is a
  placement at the reference, not at the listener.
- Above full scale. `OverloadDb` (233): a sound whose level at the ear is over the ceiling ducks the rest of the
  world by (excess x 0.45), up to `OverloadMaxDb` 24 (FmodAudioProvider.cs:2295, used at 2301 and 3687).
- Callers. Placement: `Hearing.Place(` in BeaconAids.cs:181, BirdLife.cs:446, NearDrops.cs:317, RainField.cs:1118,
  AudioWorld.Trains.cs:280, OneOffSounds.cs (745, 750, 1358, 1516, 1572, 1653), AudioWorld.cs (1254, 1595, 2679,
  2866, 2922, 3080, 3199, 3247, 3266, 3287, 3325, 3594, 3928, 4056, 4514), WoodChorus.cs:90, TrainVoicing.cs:140.
  `PlacedDb`: EngineProcessor.cs:985, 1002; FmodAudioProvider.Ear.cs:151, 169. `RenderCeilingDb`:
  FmodAudioProvider.Ear.cs:305 and EarWind.cs:215. `Compression` in FireSynth.cs:1538. `AudibleRange` with
  `DefaultCompression` on the server: CompositeService.cs:714, CrossingSystem.cs:111, 182, MapDrainage.cs:191,
  373, VehicleSystem.cs:316, 356, RailSystem.cs:217; on the client in AudioWorld, OneOffSounds and RainField.
  The setting: `ClientSettings.LevelCompression` (ClientSettings.cs:44, 62, 176), `/levels`
  (ClientGameSession.cs:1933), `ListeningCalibration.ReferenceGainDb` (OpenFPS.Accessibility/
  ListeningCalibration.cs:69).
- Measured. At a metre the talker is 62.5 dB(A); the economy car at 40 km/h is 62.5 (7.5 m) and 60.3 (10 m),
  at 50 km/h 64.6 and 62.4; midsize 62.6, 60.0 and 65.1, 62.1 (`--game-levels set=carvoice`). Sycamore Lane's
  quiet-road mix is about -34 dB RMS (Sean's -33).

## 3. Candidate rules

A level at the ear S is the declared level less 20 log d (nothing closer than 1.2 m). X is what the mixer plays,
dBFS of the declared buffer. The pivot sits at S = 70, X = -18.9.

- (a) Today. Compress at the reference, fall at 1/d.
- (b) By the level at the ear, symmetric about the pivot. X = -18.9 + 0.45 (S - 70), at most 0 dBFS. Every source
  falls 2.7 dB per doubling at every distance.
- (c) At the ear above the pivot, a knee. Below the pivot X = (S - 88.9) plus the source's own lift (1 - c) x
  max(0, 70 - S at 1.2 m), exactly today's: a quiet source keeps its lift and falls at the real 6 dB. From 70
  to 95, X = -18.9 + 0.45 (S - 70). Above 95, slope 0.137, so a 165 dB rifle reaches 0 dBFS at 151 dB (5 m)
  and the limiter is not needed. At most 0.
- (d) A higher pivot under (a). Pinning the talker at 62.35 dB and asking a car at 7.5 m for 69 needs the car
  at 0 dBFS at its reference: a compression slope of 1.16, past the 1.0 of no compression. It cannot be done by
  moving the pivot; the car at 1.2 m is real 98 dB, which only a decompression would play.
- (e) A working distance per kind of source. The compression is taken at the source's working distance W
  instead of at its reference distance, and the level then falls at the real 1/d on both sides of W, at most 0
  dBFS: X(d) = min(0, c (S(W) - 112) + 20 log10(W / max(d, 1.2))), S(W) the level at W. A source with no W (or
  one at the 1.2 m floor) is rule (a) unchanged. Where nothing clips and the source's reference clamps to 1.2 m
  (a person, a car, a machine) this is today's law plus one constant, (1 - c) x 20 log10(W / 1.2): 4.4 dB for
  W 3 m, 8.8 dB for 7.5 m, 21.1 dB for 100 m. So the falloff is today's real 6 dB per doubling at every distance,
  and a W of 1.2 m (a person at ANSI S3.5's metre) is today exactly. Nearer than W the source keeps rising at
  6 dB per doubling until it reaches 0 dBFS (the car at 1.6 m), where today it is flat inside 1.2 m.

### 3.1 Against 2026-11-17

Cody's decision of 2026-11-17 is that every source falls off by its real amount.

- Rule (e) keeps it whole: 6.0 dB per doubling for every source at every distance (table 4.2), apart from
  the flat top where a source is at full scale (a siren with W 100 m, flat to 32 m; a rifle, flat out to 40 m
  as today). It costs the declared distance per kind of source.
- Rule (b) breaks it everywhere: at 0.45 six dB per doubling becomes 2.7 for a car, a talker at 5 m (6.8 dB over
  today's) and a footstep at 10 m (10 dB over), and a quiet far thing comes up. Not recommended.
- Rule (c) breaks it only where the level at the ear is over the pivot, 70 declared dB: the car within 30 m, a
  talker within about 10 m, the siren out to 400 m. There it falls 2.7 dB per doubling to the knee at 95 and 0.8
  above (a rifle's per doubling is 0 at 5 m, -0.8 at 10, -1.6 at 20, -2.4 at 40, -3.3 at 80; today it is 0 to
  40 m and 6 after); below the pivot, everything far, it falls at the real 6. His own words on the loud end,
  "what lies above full scale is brought down by the mix's own compression ... a near shot stays louder than a
  far one by a compressed share of the real difference", are compression of the excess at the ear, which is what
  (c) does; but the car and the talker are not above full scale, and the table shows what (c) does to them: the
  talker at 5 m 8.4 over life where today it is 1.6 over, and the car at 30 m 10.1 over where today it is 5.3
  under. A speech distance cue that today gets right is the first thing (c) breaks, and for a blind player
  that is the cost that matters most.

### 3.2 The cost where gain follows distance

(Rules (b) and (c); (e) needs none of this.)

Rules (b) and (c) need the gain to follow the distance. The mixer already recomputes
`Loudness.RenderedGain` per voice per update (FmodAudioProvider.cs:4762, from the source's position). A rule
that is a function of S adds `log10`, a few multiplies and two compares per voice per update: about a
microsecond a voice, 100 voices a tenth of a millisecond, no allocation, nothing that waits. It is not the
heavy work CLAUDE.md fences off, and it needs no `PlacementThread.Heavy()`; the inputs are the voice's declared
level (already on `SpatialEmitter.LevelDb`, used by `OverloadDb`) and the distance it already has. One-shots
are placed once at play time and need no recompute unless the listener walks, which a one-shot's 1/d already
does at the mixer. The engine idle lift (`CompensateLevel`) stays a placement at the reference and (c)'s K(d)
multiplies it, so the lift cache by compression stays valid. Rule (e) needs no recompute at all: it is today's
`PlaceAt` with a different reference.

### 3.3 What a working distance is

A working distance is a declared number per kind of source, written where the kind declares its level
(`ReferenceDb` and the model tables), not a number for a map or a place. It is the distance at which the
compression is taken, so it is the distance at which the source plays the level the mix gives a source of that
loudness; every distance either side is the real 1/d from there. It is not free to choose, because the declared
level of most kinds already comes from a measurement at a standard distance, and the working distance is that
distance:

| kind | W | where it comes from |
|---|---|---|
| a person | 1.2 m | ANSI S3.5 gives the voice at 1 m; 1.2 m is the floor nothing is closer than, so it is today's law |
| a road vehicle | 7.5 m | ISO 362-1 pass-by distance; CNOSSOS and the game's own `--game-levels` measure there |
| a train | 7.5 m | ISO 3095 measures at 7.5 m from the track centre |
| an aircraft | not set | ICAO Annex 16 reference points are 120 m and more; no render yet shows it wrong |
| a siren | not derivable | the spec gives 120 dB at 3 m; the vehicle's 7.5 m does nothing for it; see below |
| gunfire | none | with W 40 m, the reference it has today, the cap would hold a rifle at full scale to 118 m where today it falls from 40 m; left as today |
| a machine, footsteps, a fountain | none | approved as they are; W 3 m for the air conditioner would add 4.4 dB |

So most W can be derived from something physical, the standard distance of the quantity the declared level is: it
is why a car's level is what it is at 7.5 m and why a talker's is at a metre. What cannot be derived is a W for a
source whose range is a hundred decibels: a siren is specified at 3 m, where it is above full scale, so the cap
discards the pull-down; W 3 m would play it 4.5 dB under today at 400 m (46 dB SPL). The W that puts it near life
(100 to 400 m, "where a siren is heard") is a mix decision, and sits in the table as one: W 100 m gives
62.7 dB at 400 m (9.3 under life) and a full-scale flat top out to 32 m; W 400 m gives (c)'s 69.4 and a flat top
out to 67 m. That is the per-source number Cody did not want, and the plan does not hide it: the siren is
decision 2.

A source with no declared W behaves as today, bit for bit: the reference distance clamped to 1.2 to 40 m and the
compression taken there. So the rule can be adopted one kind at a time, and an approved sound is not
respecified unless its kind declares a W. The cost of a W is also a lift for everything of that kind at once (a
parked car's idle and a car's horn along with its cruise); stage 4 below checks the idle lift
(`CompensateLevel`) because it is a difference of two placements, which stays consistent if the same W goes with
both.

## 4. The numbers

`OpenFPS.AudioLab --loudness-law` calls the real `Loudness.PlaceAt` for today's law and the written rules for the
others, and prints this table. dB SPL is the digital level through `DesignFullScaleDb` (100.81) and the
convention (-28 a line, -16 a physical voice, 0 an impulse peak). Each law's cell is the level played and, in
brackets, played minus life. Life: ANSI S3.5 for the talker, the 40 km/h CNOSSOS figure at 7.5 m (67.8,
section 5, from memory) less spreading for the car, the declared level less spreading for gunfire and glass, the
spec (120 dB at 3 m, less air, 70 to 74) for the siren, memory for footsteps, and the declared 58 dB for the
air conditioner. The air and ground are in the mixer, not here. A * marks a case whose life is over what the
source can play at 0 dBFS (151 dB peak for a rifle at 5 m; 84.8 for a physical voice); the error is then taken
against that ceiling. W is the working distance rule (e) used; a dash is none, so (e) is today's law.

### 4.1 Level at the ear

| case | W | today | (b) | (c) | (e) | life |
|---|---|---|---|---|---|---|
| talker 1 m | - | 62.3 (0.0) | 62.3 (0.0) | 62.3 (0.0) | 62.3 (0.0) | 62.35 |
| talker 5 m | - | 50.0 (+1.6) | 56.8 (+8.4) | 56.8 (+8.4) | 50.0 (+1.6) | 48.4 |
| footsteps 1 m | - | 52.3 (+2.3) | 52.3 (+2.3) | 52.3 (+2.3) | 52.3 (+2.3) | about 50 (M) |
| footsteps 10 m | - | 33.9 (+3.9) | 44.0 (+14.0) | 33.9 (+3.9) | 33.9 (+3.9) | about 30 (M) |
| car 7.5 m | 7.5 | 62.5 (-5.3) | 71.3 (+3.5) | 71.3 (+3.5) | 71.3 (+3.5) | 67.8 |
| car 10 m | 7.5 | 60.1 (-5.3) | 70.2 (+4.9) | 70.2 (+4.9) | 68.8 (+3.5) | 65.3 |
| car 30 m | 7.5 | 50.5 (-5.3) | 65.9 (+10.1) | 65.9 (+10.1) | 59.3 (+3.5) | 55.8 |
| rifle 5.56, 5 m (peak) | - | 100.8 (0.0*) | 100.8 (0.0*) | 100.8 (0.0*) | 100.8 (0.0*) | 151 |
| rifle 20 m | - | 100.8 (0.0*) | 100.8 (0.0*) | 99.2 (-1.6*) | 100.8 (0.0*) | 139 |
| rifle 100 m | - | 92.8 (-8.0*) | 100.8 (0.0*) | 97.3 (-3.5*) | 92.8 (-8.0*) | 125 |
| glass breaking 5 m (peak) | - | 100.8 (0.0*) | 100.8 (0.0*) | 97.0 (-3.8*) | 100.8 (0.0*) | 123 |
| siren 100 W, 20 m | 7.5 | 76.5 (-8.3*) | 81.1 (-3.7*) | 78.3 (-6.5*) | 76.4 (-8.4*) | 103.5 |
| siren 100 W, 20 m | 100 | as above | as above | as above | 84.8 (0.0*) | 103.5 |
| siren 100 W, 400 m | 7.5 | 50.5 (-21.5) | 69.4 (-2.6) | 69.4 (-2.6) | 50.4 (-21.6) | 72 |
| siren 100 W, 400 m | 100 | as above | as above | as above | 62.7 (-9.3) | 72 |
| window AC 3 m | - | 56.1 (-1.9) | 60.5 (+2.5) | 56.1 (-1.9) | 56.1 (-1.9) | 58 declared |

Rows not in the table: the idling engine at 3 m and rain. The idle lift lives in the mixer (`CompensateLevel`) and
rain is placed per drop and as an area (RainField.cs:1118), so neither is one declared level through `PlaceAt`;
neither changes under (c) while it stays below the pivot at the ear. Under (e) a vehicle's idle is lifted with its
cruise if the engine voice carries the vehicle's W (stage 4 decides). The car at 40 km/h is the speed of the
render and the game's own measurement; at 50 km/h life is 2.7 dB higher (70.5 at 7.5 m) and the game's car 2.1 dB louder
(64.6), so the error is +2.9 under (c) and (e) and -5.9 today. The `*` for the rifle and glass is the full-scale cap, not a law's fault;
the siren's 103.5 at 20 m is above the 84.8 a physical voice can play, which is the convention of section 2, and
is why the siren at 20 m is under life under every rule.

### 4.2 Falloff

dBFS played, by distance. A real 6.0 dB per doubling is a fall of 6.0 between rows that double.

Car, 99.5 dB declared, W 7.5 m for (e):

| d | today | (b) | (c) | (e) |
|---|---|---|---|---|
| 1.2 m | -6.3 | -6.3 | -7.3 | 0.0 (capped) |
| 2.5 m | -12.7 | -9.2 | -9.2 | -4.0 |
| 4 m | -16.8 | -11.0 | -11.0 | -8.0 |
| 7.5 m | -22.3 | -13.5 | -13.5 | -13.5 |
| 15 m | -28.3 | -16.2 | -16.2 | -19.5 |
| 30 m | -34.3 | -18.9 | -18.9 | -25.5 |
| 60 m | -40.3 | -21.6 | -25.0 | -31.6 |
| 120 m | -46.3 | -24.3 | -31.0 | -37.6 |
| 240 m | -52.4 | -27.0 | -37.0 | -43.6 |

Today and (e) fall 6.0 per doubling throughout, (e) 8.8 dB higher than today. (b) and (c) fall 2.7 per doubling to
30 m, then (b) stays at 2.7 and (c) returns to about 6. Inside 7.5 m (e) rises at the real 6 dB per doubling to 0
dBFS at 1.6 m, so a near pass still gets louder, as today; (b) and (c) also fall 2.7 per doubling near the car.

Rifle, 165 dB declared; (e) has no W and is today's:

| d | 5 m | 10 | 20 | 40 | 80 | 160 | 320 | 640 |
|---|---|---|---|---|---|---|---|---|
| today and (e) | 0.0 | 0.0 | 0.0 | 0.0 | -6.0 | -12.0 | -18.1 | -24.1 |
| (b) | 0.0 | 0.0 | 0.0 | 0.0 | 0.0 | 0.0 | 0.0 | -1.4 |
| (c) | 0.0 | -0.8 | -1.6 | -2.4 | -3.3 | -4.1 | -4.9 | -5.7 |

Siren, 129.7 dB declared:

| d | 3 m | 8 | 20 | 32 | 100 | 200 | 400 | 800 |
|---|---|---|---|---|---|---|---|---|
| today | 0.0 | -0.4 | -8.3 | -12.4 | -22.3 | -28.3 | -34.3 | -40.4 |
| (c) | -4.2 | -5.4 | -6.5 | -7.0 | -10.0 | -12.7 | -15.5 | -18.2 |
| (e) W 7.5 | 0.0 | -0.5 | -8.4 | -12.5 | -22.4 | -28.4 | -34.5 | -40.5 |
| (e) W 100 | 0.0 | 0.0 | 0.0 | -0.1 | -10.0 | -16.1 | -22.1 | -28.1 |
| (e) W 400 | 0.0 | 0.0 | 0.0 | 0.0 | -3.4 | -9.4 | -15.5 | -21.5 |

### 4.3 Where each rule is right and wrong

- Today is right for the talker at every distance (+1.6 at 5 m, the small excess is the game's 28 dB line against
  ANSI's figure), for footsteps and for the air conditioner, and wrong for the car by a constant 5.3 dB under
  and the far siren by 21.5 under. Its pull-down does not depend on distance, so a loud source is as wrong at
  400 m as at 7.5.
- (b) is right for the loud and wrong for everything else: the car at 7.5 m, 3.5 over, but footsteps at 10 m 14
  over and the talker at 5 m 8.4 over. It moves what was approved.
- (c) is right where the level at the ear is high: the car at 7.5 m, the siren at 400 m (2.6 under), the rifle
  and glass at depth. It is wrong for what a player compares by distance: the talker at 5 m (8.4 over, where
  today's 1.6 over is right), and the car at 30 m (10.1 over, trading 5.3 under for the opposite error), because
  it shrinks the falloff above the pivot to 2.7 dB per doubling. It is right for the car only near 7.5 m.
- (e) is right where the kind has a standard distance: the talker and the car, with the real falloff. The car
  is a constant 3.5 over at 40 km/h from 7.5 m out to any distance, an offset of the whole car and not a
  distance error: the law lifts the whole car 8.8 dB where the tyres were 3.6 low and the propulsion 11 or more
  (section 5), so the over-lift is the part of the car that was right. It is wrong where the source has no
  standard W: the far siren (21.6 under with the vehicle's 7.5 m; 9.3 under with a chosen 100 m, flat at full
  scale to 32 m) and the far rifle (8.0 under, today's). Footsteps, the air conditioner and glass stay as they
  are by having no W.
- Both (c) and (e) lift the car as a whole and leave the balance of its parts wrong (section 5): propulsion is
  the next thing to fix, and the 3.5 over is partly its cost.

## 5. Engine against tyres at cruise

Why the economy car's engine is 12 to 17 dB under its tyres at 30 to 70 km/h, against CNOSSOS-EU's 0 to 8 dB.
Measured 2026-11-27 with `--car-fronts <preset> cruise speed=N bands`, `--voice-levels` and `--engine-trace`.
Nothing in the game was changed; the proposal at the end is for Cody.

### The source

CNOSSOS-EU road model, category 1 (light vehicles), Directive (EU) 2015/996 Annex II, Table F-1, read from
EUR-Lex and checked against the JRC reference report (Kephalopoulos, Paviotti, Anfosso-Ledee, EUR 25379 EN, 2012):
the two agree, and both match the coefficients this section carried from memory, to the digit. The 2021/1226
amendment act was not read. Rolling is LWR = AR + BR lg(v/70); propulsion is LWP = AP + BP (v - 70)/70 at steady
speed on a flat road (the acceleration term CP is separate and zero here); octave bands 63 Hz to 8 kHz.
Rolling A 79.7, 85.7, 84.5, 90.2, 97.3, 93.9, 84.1, 74.3, B 30.0, 41.5, 38.9, 25.7, 32.5, 37.2, 39.0, 40.0.
Propulsion A 94.5, 89.2, 88.0, 85.9, 84.2, 86.9, 83.3, 76.1, B -1.3, 7.2, 7.7, 8.0 (and 8.0 for the rest).

A second, independent check of the balance: Sandberg ("Tyre/road noise, myths and realities", 2001, and the
1979 paper) puts the speed where tyre and power-unit noise are equal for cars at constant speed at 40 to 50
km/h, with tyres louder above; later papers (Chalmers, Polimi) say tyres lead above 25 to 30 km/h and
a 2025 Euro-Acoustics paper 40 km/h for combustion cars. These come from search results and the papers'
abstracts, not read in full. All agree that at 50 km/h propulsion is within a few decibels of rolling, not 17.

Correction (2026-11-27): the 2015 table is superseded. Directive (EU) 2021/1226, point 19(a), amends Table F-1
(read in the Polish Official Journal text, checked against RIVM report 2019-0023 section 16.29). Summed A-weighted,
category 1 propulsion sits under rolling by 1.7, 4.8, 6.9 and 9.6 dB at 30, 40, 50 and 70 km/h, crossing near
26 km/h. The gaps below use the old 5.3 at 50 and 8.0 at 70; against the amended table the economy car is 10.6 dB
past at 50 km/h, not 12.2, and the pickup 1.9 dB under. The conclusion stands. The plan that follows on from this
section is [SOUND_FROM_PHYSICS.md](SOUND_FROM_PHYSICS.md).

### CNOSSOS, A-weighted, hemisphere (Lp = LW - 8 - 20 lg r)

| speed | rolling at 1 m | propulsion at 1 m | propulsion under rolling | total at 7.5 m |
|---|---|---|---|---|
| 30 km/h | 79.4 | 79.3 | 0.1 | 64.9 |
| 40 km/h | 83.6 | 80.4 | 3.2 | 67.8 |
| 50 km/h | 86.8 | 81.5 | 5.3 | 70.5 |
| 70 km/h | 91.8 | 83.8 | 8.0 | 74.9 |

By band at 50 km/h (A-weighted, 63 Hz to 8 kHz), propulsion minus rolling: +19.6, +7.5, +7.0, -2.8, -10.6,
-3.8, +2.6, +5.4. Propulsion carries the low bands and rolling the 500 Hz to 2 kHz bands.

### The game, per part

Cruise rows, listener 7.5 m off the path, ear 1.2 m, 10 m abeam coming, A-weighted, the instrument's own scale
(dBFS + 94, no ground or ears; only differences are used). Gear, rpm and throttle are the virtual driver's.

| preset, speed | rpm, gear, throttle | engine | tyres | tyres over engine | CNOSSOS gap | engine short by |
|---|---|---|---|---|---|---|
| i4_economy 30 | 2223, 2, 0.06 | 21.6 | 33.6 | 12.0 | 0.1 | 11.9 |
| i4_economy 50 | 1917, 4, 0.06 | 23.3 | 40.8 | 17.5 | 5.3 | 12.2 |
| i4_economy 70 | 2142, 5, 0.08 | 29.5 | 46.9 | 17.4 | 8.0 | 9.4 |
| pickup_v8 30 | 1643, 2, 0.07 | 30.3 | 32.7 | 2.4 | 0.1 | 2.3 |
| pickup_v8 50 | 1776, 3, 0.08 | 34.8 | 39.8 | 5.0 | 5.3 | -0.3 |
| pickup_v8 70 | 1875, 4, 0.09 | 35.0 | 45.6 | 10.6 | 8.0 | 2.6 |
| transit_bus 30 | 1873, 3, 0.34 | 40.8 | 36.8 | -4.0 | n/a | n/a |
| transit_bus 50 | 1259, 5, 0.46 | 37.4 | 45.4 | 8.0 | n/a | n/a |
| transit_bus 70 | 1309, 6, 0.70 | 39.9 | 49.8 | 9.9 | n/a | n/a |

Going away the gaps are 3 to 6 dB smaller for the economy car (the pipe points back). The bus is category 3
in CNOSSOS, whose table was not taken then; the semi is checked against it below ("The semi against CNOSSOS
category 3").
Tyres against CNOSSOS rolling, at 1 m and 50 km/h: economy 84.8 (CNOSSOS 86.8), pickup 83.8, bus 87.3. The
tyres are within 2 to 3 dB of the standard; this is not a tyre problem.

The engine at 1 m, 50 km/h, by part (dB(A); PascalsAtFullScale 12, 13 and 9 Pa), and the same engine held at the
same speed with the pedal at 1.0 for the load swing:

| preset | exhaust | intake | block | engine | engine, pedal 1.0 | CNOSSOS propulsion |
|---|---|---|---|---|---|---|
| i4_economy | 51.8 | 43.7 | 62.9 | 63.2 | 75.1 | 81.5 |
| pickup_v8 | 77.2 | 49.4 | 70.9 | 78.4 | 87.4 | 81.5 |
| transit_bus | 70.4 | 45.2 | 82.3 | 82.5 | n/a | n/a |

The economy car's exhaust is 25 dB under the pickup's at the same rpm (1917 and 1776) and the same throttle
(0.06 and 0.08), its engine 15 dB under. In octave bands the economy's 63 to 250 Hz is 20 to 30 dB under the
pickup's (exhaust at 250 Hz 50.7 against 76.5), which is where CNOSSOS has propulsion.

### The cause

The bench, tailpipe only, dB SPL with no ears, held at the cruise rpm (`--engine-trace <p> rpm= thr=`):

| preset | throttle | MAP bar | torque Nm | exhaust | intake | block |
|---|---|---|---|---|---|---|
| i4_economy 1920 rpm | 0.06 | 0.26 | 11 | 66.4 | 49.5 | 70.8 |
| i4_economy 1960 rpm | 1.00 | 1.00 | 167 | 85.5 | 65.5 | 85.2 |
| pickup_v8 1780 rpm | 0.08 | 0.30 | 58 | 91.5 | 55.5 | 76.2 |
| pickup_v8 1820 rpm | 1.00 | 1.00 | 584 | 95.5 | 57.5 | 90.1 |

The exhaust of the economy car swings 19 dB from the cruise load to full load; the pickup's swings 4. Both are
the same code, so the difference is where each sits against `load = clamp((MAP / atmosphere - 0.3) / 0.7, 0, 1)`
(EngineSynth.cs:666), the load that sets the blowdown pulse's amplitude ("ten times idle at full throttle", the
class summary) and the burn. At cruise the economy engine's manifold is at 0.26 bar, under that floor, so its
load is 0 and it is rendered at its idle pulse while it carries 11 Nm (7 per cent of its full torque, a true
light cruise). The pickup's idle pulse is already loud (a big cam: reversion and overlap), so its cruise is
near its full-load level. The exhaust level at constant rpm is therefore decided by one clamp whose floor
(0.3 bar) is a constant for every engine, not by what the engine carries.

Other lines checked and ruled out:

- The virtual driver's cruise throttle (0.06 to 0.09 on the cars) is right: the road load at 50 km/h is 3 to 4
  kW, 11 Nm at 1900 rpm for the hatchback. Forcing the pedal to 0.3 gives the same exhaust as 1.0 (70.6 and
  70.8 at 1 m), so the swing is all between 0.06 and 0.3, at the foot of the clamp.
- Even at full throttle at the same rpm the economy engine (75.1 at 1 m) is 6.4 under CNOSSOS propulsion
  (81.5), so the load clamp is not all of it: the rpm is the cruise's (1900 to 2200), not the full-load 5200 at
  which the declared 100 dB is set, and the 4-cylinder block and pipe radiate little there.
- The block (62.9) is load-independent (the valvetrain) and 11 dB over the exhaust; the intake at 43.7 is
  under both. Muffler insertion loss and the block/body anchor are the same at cruise as at full load, so
  neither adds a cruise-specific loss. The idle lift (`CompensateLevel`) is a fade that is off in these parts.
- Tyres have an anchor (Vehicles.cs:176, 73 dB(A) at 7.5 m at 70 km/h, CNOSSOS rolling 74.3). Propulsion has
  none: the engine's cruise level is whatever the physics and the declared full-load level (`SourceLevelDb`)
  give, with no check at any part-load point.
- The 1 m full-load total of the economy car is on its declaration (99.6 against 100, `--voice-levels`), so
  the model is right where it was set and wrong a long way down the load axis.

### Proposed rule (not built)

The missing piece is a part-load anchor for propulsion, the way the tyre has its 73 dB: at cruise, a light
vehicle's engine, A-weighted, should sit about 5 dB under its tyres at 50 km/h (CNOSSOS 5.3) and 8 under at 70,
level with them at 30. The lift each preset needs at 10 m coming, from the table: economy +11.9, +12.2, +9.4
dB at 30, 50 and 70 km/h; pickup +2.3, -0.3, +2.6; the bus none (no reference). By part for the economy car at 50
km/h (1 m, dB(A), 63.2 now, 75.1 at the pedal at 1.0): the exhaust would carry most of it, +12 to +19 (the whole
swing the pickup does not have), the block +0 to 6 (it is already 11 over the exhaust, and CNOSSOS puts the
mass of propulsion at 63 to 250 Hz where the block is 37 to 50), the intake nothing. The rule that should do
it is physical: the pulse amplitude and the block take their load from the torque the engine delivers against its
full-load torque (11 of 167 Nm, 7 per cent), not from a manifold floor that no engine has to match, with the
floor taken per engine from its own idle manifold pressure.

Why it is not built here: the load clamp also sets every engine's idle, and a per-engine floor moves the idle
pulse of each approved engine, which the brief rules out without Cody. A rule that touches only part load
(torque against full torque, blended in above the idle load) would leave idle and full throttle alone and move
the economy car at 30 to 70 km/h by 9 to 12 dB and the pickup by 0 to 3. It needs its own listening, the pass-by
renders at 10 m and 50 km/h, before and after, and the replays and the sweep by subject. Nothing here
changes a stream, the wire hash (76462a50fa10) or the door fingerprint (d163818bf3ff).

### Decided (Cody, 2026-11-27)

After reading the findings above Cody said "yes build the cruise fix". Building it began with a check of the
claim it rests on, and the claim did not hold; see the next subsection. Nothing was built.

### The load clamp is inert at cruise (measured 2026-11-27, after the decision)

Before writing the torque-based load, `load` and `open` were forced in a scratch build (not kept) to the values
a torque rule would give, at the economy car's cruise held on the bench (`--engine-trace i4_economy rpm=1920
thr=0.06`, MAP 0.26 bar, 11 Nm, exhaust dB SPL at the tailpipe):

| forced value | exhaust dB with `load` forced (`EngineSynth.cs:666`) | exhaust dB with `open` forced (line 1362) |
|---|---|---|
| 0 (today) | 65.8 | 65.7 |
| 0.07 (the torque fraction) | 65.9 | 66.2 |
| 0.3 | 65.8 | 67.8 |
| 1 | 65.9 | 72.2 |

So section 5's cause is wrong. `load` (line 666) reaches only the spark advance (6 degrees over its range), the
burn's length (10 degrees), the idle roughness and the blower whine; it does not touch the pulse's amplitude.
That comes from the charge the cylinder takes, that is from the manifold pressure itself, and the 19 dB swing
from cruise to full load is that physics. The pedal sweep at 1900 rpm, economy: throttle 0.06, 0.10, 0.15, 0.20,
0.30 and 1.0 give MAP 0.26, 0.43, 0.73, 0.86, 0.96 and 1.00 bar, 11, 54, 116, 139, 166 and 169 Nm, exhaust 65.9,
74.3, 81.1, 83.8, 85.6 and 86.2 dB; the pickup's exhaust is 80.6, 88.5, 94.7, 93.8, 95.5 and 95.6. The class
summary's "load sets the pulse's amplitude (ten times idle at full throttle)" is old. The pedal 0.3 giving
the same exhaust as 1.0, which looked like the clamp's foot, is the manifold already full (MAP 0.96 against
1.00). `open` (line 1362) only sets the exhaust gas temperature (`work`, so the speed of sound in the pipe); at
the economy car's 7 per cent torque a torque rule moves it by 0.4 dB. A torque-based load with idle and full
load bit for bit would move the economy car's cruise by under 1 dB, not the 9 to 12 dB section 5 asked of it, and
would put a rule in the engine for nothing, so it was not built.

What the bench says instead. At the cruise rpm the economy engine is quiet at every load: with the pedal at 1.0
and 1900 rpm its engine is 75.1 dB at 1 m against CNOSSOS propulsion's 81.5, 6.4 under before any part load is
involved, and its exhaust, intake and block are each low (51.8, 43.7 and 62.9 dB at 1 m at cruise). The gap is
the level of the whole engine at 1900 to 2200 rpm, which the declared 100 dB at the full-load rpm (5200) does
not set; and it is not the same across the road presets. Tyres over engine at 10 m coming, 50 km/h, from the same
instrument (`--car-fronts <p> cruise speed=50 bands`), 2026-11-27, CNOSSOS 5.3 for a car:

| preset | engine dBA | tyres dBA | tyres over engine | rpm, gear, throttle |
|---|---|---|---|---|
| boxer4_street | 27.9 | 40.5 | 12.6 | 1655 rpm g4 thr 0.06 |
| cummins_compound | 42.5 | 33.9 | -8.6 | 1951 rpm g3 thr 0.06 |
| duramax_compound | 43.4 | 33.2 | -10.2 | 1733 rpm g3 thr 0.04 |
| i4_compact | 22.5 | 40.8 | 18.3 | 1913 rpm g4 thr 0.07 |
| i4_economy | 23.3 | 40.8 | 17.5 | 1917 rpm g4 thr 0.06 |
| i4_midsize | 27.3 | 41.8 | 14.5 | 1528 rpm g4 thr 0.07 |
| i4_sport_street | 29.5 | 39.8 | 10.3 | 2116 rpm g4 thr 0.05 |
| i4_turbo | 29.4 | 34.7 | 5.3 | 2063 rpm g3 thr 0.05 |
| i6_street | 23.2 | 40.6 | 17.4 | 1930 rpm g3 thr 0.06 |
| mail_truck | 28.3 | 43.8 | 15.5 | 1464 rpm g3 thr 0.09 |
| pickup_v8 | 34.8 | 39.8 | 5.0 | 1776 rpm g3 thr 0.08 |
| pickup_v8_flowmaster | 41.0 | 35.4 | -5.6 | 1774 rpm g3 thr 0.06 |
| police_interceptor | 36.9 | 40.3 | 3.4 | 1830 rpm g3 thr 0.07 |
| single | 47.7 | 29.6 | -18.1 | 4237 rpm g5 thr 0.06 |
| step_van | 38.3 | 43.4 | 5.1 | 1529 rpm g4 thr 0.25 |
| transit_bus | 37.4 | 45.4 | 8.0 | 1259 rpm g5 thr 0.46 |
| v6 | 21.7 | 37.7 | 16.0 | 1918 rpm g4 thr 0.06 |
| v8_mild | 40.0 | 34.4 | -5.6 | 1466 rpm g4 thr 0.06 |
| vtwin_slipon | 35.3 | 29.1 | -6.2 | 1968 rpm g3 thr 0.07 |
| vtwin_stock | 32.1 | 36.1 | 4.0 | 1970 rpm g3 thr 0.07 |

Tyres more than 10 dB over the engine (CNOSSOS 5.3): i4_economy, i4_compact, i6_street, v6, mail_truck,
i4_midsize, boxer4_street and i4_sport_street, the quiet petrol vehicles with a small exhaust. Over it (engine
louder than tyres, where CNOSSOS has it 5 dB under): the two compound diesels, the flowmaster pickup, v8_mild, the single and the slip-on vtwin. So a
propulsion anchor on the level at cruise would have to lower some presets as well as lift others; that is a
decision about the approved exhausts and not a load rule, and it waits on Cody (todo item 1 stays open, with
this cause).

### The semi against CNOSSOS category 3 (measured 2026-12-01)

Sean said the semi "sounds like a hard drive in a box". Nothing in the game was changed. Source: CNOSSOS-EU
category 3 (heavy vehicles), the EU coefficients from RIVM report 2019-0023's erratum (page 98, section 16.29.2),
which match `RollingOctaves.cs`: rolling A 91.7, 96.2, 98.2, 104.9, 105.1, 98.5, 91.1, 85.6, B 30.0, 33.5,
31.3, 25.4, 31.8, 37.1, 38.6, 40.6; propulsion A 108.8, 104.2, 103.5, 102.9, 102.6, 98.5, 93.8, 87.5, B 0.0,
3.0, 4.6, 5.0 (and 5.0 for the rest). CNOSSOS is a fleet's mean in steady traffic, so it is a reference, not a
target for one truck, and it says nothing about idle.

`--car-fronts diesel_truck cruise speed=50 bands nowav`: the virtual driver holds 1,325 rpm in gear 6 at a
throttle of 0.18 (70 km/h: 1,286 rpm, gear 7, 0.24). dB(A) at 1 m, octave bands 63 Hz to 8 kHz, then the sum:

| 50 km/h | 63 | 125 | 250 | 500 | 1k | 2k | 4k | 8k | sum |
|---|---|---|---|---|---|---|---|---|---|
| game engine (everything but the tyres) | 58.7 | 60.8 | 58.0 | 69.1 | 75.6 | 70.4 | 59.8 | 42.3 | 77.7 |
| of which exhaust | 56.3 | 59.8 | 56.8 | 60.5 | 60.6 | 56.0 | 38.4 | 30.4 | 66.6 |
| of which block | 50.1 | 49.7 | 51.6 | 69.0 | 76.6 | 71.2 | 61.0 | 42.9 | 78.4 |
| CNOSSOS propulsion | 74.6 | 79.2 | 85.6 | 90.3 | 93.2 | 90.3 | 85.4 | 77.0 | 97.1 |
| game tyres | 46.1 | 62.4 | 73.3 | 86.1 | 88.7 | 83.3 | 74.7 | 67.7 | 91.5 |
| CNOSSOS rolling | 53.1 | 67.2 | 77.0 | 90.0 | 92.5 | 86.3 | 78.5 | 70.6 | 95.2 |

At 70 km/h the engine sums to 77.3 against CNOSSOS's 98.5, and the tyres to 96.6 against 99.7. The tyres are
within about 4 dB of the fleet. The engine is 16 to 28 dB short in every band (-16 at 63 Hz, -18 at 125, -28 at
250, -21 at 500, -18 at 1 kHz, -20 at 2 kHz, -26 at 4 kHz), about 19 dB(A) in all, and its shape is wrong as
well as its level: CNOSSOS's heavy-vehicle propulsion is loudest at 63 Hz unweighted and falls steadily, where
the game's is a 1 kHz peak from the block with almost nothing under 500 Hz and the exhaust 12 dB down. A small
box ringing at 1 kHz with no body under it is the hard drive. In the game the engine is 14 dB under the tyres;
CNOSSOS has it 1.8 dB over at 50 km/h.

The truck's own propulsion card (TRL/RWTUV heavy truck, `--cards diesel_truck`, at 7.5 m) says where the
shortfall is: at low load the engine fails by 15.9 to 17.9 dB at every speed from 696 to 1,464 rpm, and at full
load it passes from 1,080 rpm up (-2.6, +1.3, +1.7). So the full-load level is right and the light-load level is
not. The load sweep (`--load-sweep diesel_truck`, whole engine at 1 m, dB(A)) shows the span: at 1,326 rpm 79.5
at zero torque, 84.1 at 5 %, 87.1 at 10 %, 92.3 at 25 %, 96.2 at 50 % and 99.9 at 100 %: about 20 dB from no
load to full. Austen and Priede (1959, snippet only) say a diesel's noise changes little with load, and the truck's
card spans 9.1 dB from low to full load at 696 rpm, falling to 1.7 at 1,464. The same sweep's pressure-rise rate is
1.5 bar per degree at no load against 28 at full load; a direct-injection diesel's light-load combustion is
premixed after a long ignition delay, which is what keeps it loud, and the model's rise at light load looks too
gentle. That is a lead, not a measured fact: no free figure for a heavy diesel's rise rate by load has been read
yet.

What this points to, for Cody to decide when the engine work reaches the diesels: the diesel load span (the
combustion source at light load), not the exhaust or the tyres. Stage 5 of the engine tune is petrol gas exchange
and does not touch it. A category 3 propulsion card in octaves (from the table above) would make the shape as well
as the level checkable; it is not added yet.

## 6. `/levels`, the listening calibration and Sean's +20 dB

- `/levels` (ClientGameSession.cs:1933, `ClientSettings.LevelCompression`) is the compression c, 0.2 to 1. The
  ceiling follows it (`RenderCeilingDbAt`), the pivot's rendered level is held, so at any c a source of 70
  declared dB at the ear plays where the shipped mix put it. Rule (a) uses c in the compression of the excess
  at the reference. Rule (e) uses it the same way, at W, so `/levels` keeps its meaning: 1.0 is real everywhere
  (the lift (1 - c) x 20 log10(W / 1.2) is zero at c = 1, so a working distance changes nothing for a player who
  asks for no compression), lower squeezes more. A loud source goes over full scale at c = 1 and is dealt
  with by `OverloadDb` and the soft ceiling.
- `ListeningCalibration` (ListeningCalibration.cs:69, `ReferenceGainDb`) plays a reference sound at a level
  chosen from the listener's own playback (`ListeningLevelDb`), so the world's loudness is set against the
  player's speech, for any player. It moves the ear model's tone correction and the reference tone, not the
  law; it works under any rule, and (e) leaves it as it is.
- Sean's +20 dB on `SetWorldVolumeDb` (stops at +12, FmodAudioProvider.cs:5812) is a gain on the whole world
  group, above the law. Under (a) a world 6 to 8 dB too quiet for its loud things needed it; under (e) the
  vehicles rise 8.8 dB without it, and the quiet ones (a talker, footsteps) not at all, so what +20 dB would
  still do is lift the quiet sources and the screen reader's neighbours with them. The honest reading of Sean's
  -33 dB is that his street holds cars, which (e) lifts and a master gain would lift with the footsteps; the
  calibration answers the rest. Raising the +12 stop is not recommended as the fix and is not needed by (e); it
  is Cody's call.

## 7. Build stages (rule (e))

Each stage is its own commit on its own branch from main, guards run on every one.

1. The law as a function. In `Loudness`, `PlaceAt(sourceLevelDb, compression, workingDistance)`: with a working
   distance at or under `MinReferenceDistance` it returns exactly today's pair, otherwise the gain at 1.2 m and
   the reference distance that make X(d) of section 3 (`min(1, 10^(...))` for the gain, the distance where it
   reaches 1 for the reference), so the mixer's `RenderedGain` needs no change. Pure; tests that tabulate section
   4 and check that no W is bit-identical to (a) at every level and distance, and that W x (1 - c) is the
   difference where nothing is capped. Nothing calls it. Guards: LibraryBoundary, EnginePackages,
   PhysicsBoundary, OneConstantPerLaw, ModelKindTable. No render, wire or door change. Runs beside any task that
   does not touch Loudness.cs.
2. The working distance as data. A `WorkingDistance` beside `ReferenceDb` on the vehicle, rail and speech kinds,
   with its source (ISO 362-1, ISO 3095, ANSI S3.5) in the comment; a person 1.2 m, a vehicle and a train 7.5 m,
   everything else none. It lives on the model, which both sides already read, so it is expected to need no
   field on the wire; WorldWireBytes and EnvironmentWireBytes say so, and if it does, the wire hash moves and
   the server and the Windows client deploy together. Guards: all in CLAUDE.md, the replays with
   `-e DOTNET_PROCESSOR_COUNT=4`. Nothing sounds different yet.
3. Ranges. `AudibleRange` is the distance a source is heard to, from the level it plays; a car is 8.8 dB louder
   so its range grows by 2.7 times. Server and client both call it, so they move together; check
   WorldWireBytes and that no traffic rule that read the range (CrossingSystem, VehicleSystem) moves with it.
4. The placements. `Hearing.Place` takes the kind's W; the engine's `CompensateLevel` lift is the difference of
   two placements and takes the same W on both sides, so a parked car's idle is lifted by the same 8.8 dB as its
   cruise and checked against the idle measurements; one-shots (the horn, a door slam) take it at play. Renders
   that change: every road vehicle and train voice (louder by 8.8 dB below the cap), the horn and the siren as the
   vehicle's, gunfire not. Stored streams: EmitterStreamReplay and SpokenLinesReplay and the physics replays
   are checked; the emitters' streams change if the placement enters them, regenerated in their own last commit,
   voice by voice. Door fingerprint: no.
5. The default flips on, behind a listening round by Cody on the renders (section 9) first. Approved renders that
   change: vehicles and trains beyond a few metres, and every sound that sits near them; the doors, speech,
   footsteps and machines do not. The siren and gunfire wait for decisions 2 and 3.

Parallel: stages 1 and 2 touch Loudness.cs and the kinds' declarations and run in order; the engine package and
physics boundary plans' stages that touch other files run beside them. Rule (c) stays in the instrument as the
alternative; its stages (a per-update correction in the mixer, a declared level carried to entity emitters,
which does move the wire hash) are not planned unless decision 1 asks for it.

## 8. Decisions for Cody

The numbers favour rule (e): it is nearer life than (c) on the talker at 5 m and the car at 10 and 30 m, equal at
7.5 m, keeps the 2026-11-17 decision whole, needs no per-update work and leaves every approved sound with no W
exactly as it is. (c) is nearer on the far siren and the far rifle, where (e) has no standard to take.

1. Rule (e), working distances for people (1.2 m), road vehicles and trains (7.5 m), nothing else yet. Recommended.
   The alternative is rule (c): it needs no declared number, but it shrinks every loud source's falloff to 2.7
   dB per doubling (0.8 above 95 declared dB), which breaks the 2026-11-17 decision for the car and puts the
   talker at 5 m 8.4 dB over life. Which a blind player needs, a car whose far end is too loud or one whose
   nearer end is too quiet, is yours to hear: the renders have both.
2. The siren. (e) with the vehicle's 7.5 m leaves it as today (21.6 under life at 400 m). A W of 100 m puts it 9.3
   under and flat at full scale to 32 m; 400 m gives (c)'s 69.4 and a flat top to 67 m. Neither is derivable from
   a standard: it is a number chosen by ear. Recommended: leave it as today until you have heard
   `siren400m_work.wav` and `siren20m_work.wav`; or let the siren use rule (c)'s knee alone, which needs the
   per-update correction of stage 2 of the old plan.
3. Gunfire: no W (as today, a rifle at 100 m 8.0 under the cap against 3.5 under with (c)), or take (c)'s 0.8
   dB per doubling above the knee for it only? Recommended: as today; `OverloadDb` still ducks the world.
4. The air conditioner and the machines have no W: they stay as approved. Giving the air conditioner its 3 m
   would add 4.4 dB. Recommended: none until a render shows one wrong.
5. Propulsion is 11 dB or more under its share at cruise (section 5). Recommended: its own task after (e)
   (the car's 3.5 over is partly its cost); the alternative is first, so the balance of the parts is right before
   the whole is lifted.
6. Sean's +20 dB: leave `SetWorldVolumeDb` at +12 (recommended), or raise the stop to +20 for those who want it?

### Decided (Cody, 2026-11-27)

Cody heard the renders in `inbox/loudness-at-the-ear-2026-11-20/` and said "the rendered clips seem fine,
proceed". He took every recommendation above:

1. Rule (e): people 1.2 m, road vehicles and trains 7.5 m, nothing else.
2. The siren has no W of its own: it goes with the vehicle's horn and siren, and plays as approved (20 m 87.8,
   400 m 60.5 dB SPL, the same with the rule on and off). The first build compressed it at 7.5 m and put it 8 dB
   lower at every distance, and a train 5.6 dB lower. That was a flaw in the law, not in the siren: a source
   already held at full scale past its reference had its excess above the ceiling compressed as well. The law is
   fixed (below), and the siren, the horn and the trains take their kind's distance like every other source.
3. Gunfire: no W.
4. The air conditioner and the machines: no W.
5. Propulsion under the tyres at cruise: its own later task, not in this change.
6. `SetWorldVolumeDb` stays at +12.

Built on branch `loudness-rule-e`, one commit a stage; the default is on (`Loudness.WorkingDistancesShipped`),
`OPENFPS_WORKING_DISTANCES=0` turns it off. The sitting-in cab voice takes no W anywhere (its level is already
pressure at the ear).

The law as fixed: the compression point is the farther of W and the old law's own reference (where the source
reaches the ceiling). A source whose reference is already past W is placed exactly as without a W; a quieter one
is compressed from W. The two meet where the old reference equals W, so the law has no jump there (a test finds
that level by bisection and compares either side). The same rule is in `PlaceAt` and in `PlaceHeard`, the ear
model's path, where the law is in loudness units and a loud tonal source has its reference far past 7.5 m.

What the game's mixer measured (AudioLab `--game-levels set=carvoice`, `set=faults`, `set=law`, `set=trains`, with
the switch off and on; active level, dB SPL):

- Road vehicles are louder, as planned: i4_economy 40 km/h at 7.5 m 56.4 to 65.1 and at 10 m 55.3 to 63.9 (+8.7),
  pickup_v8 +7.4 and +7.3, transit_bus +5.3 and +5.2, police_interceptor +6.7 at both. The louder and the more
  ear-sensitive the engine, the less it gains, because the ear model puts its reference nearer 7.5 m.
- The siren (20 m 87.8, 400 m 60.5) and the rifle at 100 m are identical on and off. The amtrak crossing at 15 m
  is equal within 0.3 dB (LAFmax 87.7 to 87.5, LAeq 79.2 both), as are freight, steam and metro (within 0.3 dB).
  Only light_rail moves, +0.9 dB LAFmax and +2.8 dB LAeq (73.4 to 76.2), because its reference was under 7.5 m.
- One-offs from a vehicle (a door, a crash) take none: ISO 362-1's distance is the pass-by's.
- The talker, footsteps, landing aircraft and the air conditioners are unchanged within 0.5 dB.
- A rule, not a map: the plan's table is unweighted, so a source placed in loudness units can differ from it.
  Any later kind that takes a W is to be measured in the mixer first.

Approved (Cody, 2026-11-27): he heard the built law's renders (`inbox/loudness-rule-e-2026-11-27/`, moved to
`approved/loudness/` on approval) and said "loudness rule seems to sound fine". Not yet heard in the game.

## 9. Renders, instrument and sources

Renders are in `inbox/loudness-at-the-ear-2026-11-20/` (README.md there), each in three versions: `_today`,
`_work` (rule (e), with W 1.2 m for the talker, 7.5 m for the car, 100 m for the siren) and `_knee` (rule (c)).
They go through the real mixer and the binaural path at game level (24 mixer-load lines, all "0 direct
voice(s) without HRTF"), with today's law at the source and the other laws applied afterwards to each source's own
stem by the difference between the laws at its distance (the mixer is linear below its ceiling, and the stems are
summed afterwards). Measured RMS / peak, dBFS, both ears:

| scene | today | (e) | (c) |
|---|---|---|---|
| talker at 1 m with a car at 10 m | -33.3 / -15.3 | -29.4 / -13.5 | -26.6 / -12.1 |
| siren at 400 m | -42.9 / -34.6 | -30.6 / -22.3 | -24.0 / -15.7 |
| siren at 20 m | -15.8 / -7.8 | -9.1 / -1.0 | -14.0 / -5.9 |

None clips; the (e) siren at 20 m was scaled down 1.5 dB to peak -1 dBFS because the rule plays it at full scale.
The capture is not bit-reproducible between runs (peaks move by up to about 1 dB). The rifle proxy is a generic
impact at 165 dB, and in the mixer it did not fall with distance (peaks -1.7 dBFS at 5 m and -1.1 at 100 m, the
soft ceiling), so the rifle was left out and the guns stand on the table.

Instruments: `OpenFPS.AudioLab --loudness-law` (section 4's table, with the (e) column and its errors) and
`--game-levels set=law` (the renders). Sources: ANSI S3.5 and the declared levels in `OpenFPS.Sound`
(`Loudness.cs:23` ff., `Signals.cs:658`, `Vehicles.cs:811`, `GlassFracture.cs:203`); ISO 362-1 and ISO 3095 for the
working distances (named from memory, not read in this session); todo.md item A; Directive (EU) 2015/996, Annex II
(the coefficients in section 5 are from memory, not read from it).
