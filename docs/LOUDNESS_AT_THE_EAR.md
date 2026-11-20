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
  real level. A source quieter than that is lifted (a footstep at 10 m plays 14 dB over real), and a louder
  one is pulled down (a car at 7.5 m plays 6 to 8 dB under life, 62.5 against 68 to 70 dB(A)). The pull-down is
  fixed at the source's reference distance, so it is the same 14 dB for the car at 7.5 m as at 100 m, where the
  car is nearly inaudible and was never loud.
- Recommended: rule (c) below. A source at or under the pivot (70 declared dB) at 1.2 m keeps the law it has, at
  every distance, so every approved quiet sound (footsteps, a machine, a fountain) is what it is. A louder source
  has its pull-down taken from the level actually at the ear, above the pivot, with a shallower slope above a
  knee at 95 so a gun does not need the limiter. A car at 7.5 m rises 8.8 dB to 71.3 dB SPL (life 68 to 70.6); a far siren at 400 m rises 19 dB to
  69.4 (life about 70 to 74); the talker at a metre, footsteps and a window air conditioner do not move; the talker
  at 5 m rises 6.8 dB, as under (b).
- The cost is the distance cue of loud sources. Above the pivot a source falls 2.7 dB per doubling of distance
  where today it falls 6, and 0.8 above the knee. That is Cody's 2026-11-17 decision read the other way
  round (section 3.1), and it is decision 1 below, with the alternative that keeps the real falloff.
- Cost in the mixer: one `log10` and a few multiplies per voice per update, where the mixer already computes the
  distance law per voice (FmodAudioProvider.cs:4762). Not heavy; nothing new on the placement thread.
- No source, render or stream was changed to make this document. AudioLab gained `--loudness-law` (the table of
  section 4) and `--game-levels set=law` (the renders). The wire hash and the door fingerprint do not move.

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
- (e) The alternative that keeps the real falloff: each source declares a working distance (a car 7.5 m, the
  ISO 362 distance; a siren or rifle 100 m; a person 1.2 m), and the compression is taken there, then 1/d on
  both sides of it. At 7.5 m it is rule (c)'s level exactly (-13.5 dBFS), and the car falls 6 dB per doubling
  after it. Nearer than the working distance it is flat, as every source is nearer than its reference today.
  It needs one declared number per kind of source, which is data on a model like `ReferenceDb`, not a map
  constant.

### 3.1 Against 2026-11-17

Cody's decision of 2026-11-17 is that every source falls off by its real amount. Rule (b) breaks it
everywhere: at 0.45 six dB per doubling becomes 2.7 for a car, a talker at 5 m (6.8 dB over today's) and a
footstep at 10 m (10 dB over), and a quiet far thing comes up. It is not recommended. Rule (c) shares the
car and the talker, but not the footstep.

Rule (c) breaks it only where the level at the ear is over the pivot, 70 declared dB: the car within 30 m, a
talker within about 10 m, the siren out to 400 m. There it falls 2.7 dB per doubling to the knee at 95 and 0.8
above (a rifle's per doubling is 0 at 5 m, -0.8 at 10, -1.6 at 20, -2.4 at 40, -3.3 at 80; today it is 0 to
40 m and 6 after). Below the pivot, which is everything far, it falls at the real 6. His own words on the loud
end, "what lies above full scale is brought down by the mix's own compression ... a near shot stays louder
than a far one by a compressed share of the real difference", are compression of the excess at the ear, which
is what (c) does; the car, which was not above full scale, was compressed too anyway.

Rule (e) keeps the decision whole and costs a declared distance per source.

### 3.2 The cost where gain follows distance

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

## 4. The numbers

`OpenFPS.AudioLab --loudness-law` calls the real `Loudness.PlaceAt`. dBFS is the digital level, SPL through
`DesignFullScaleDb` (100.81) and the convention (-28 a line, -16 a physical voice, 0 an impulse peak). Life
figures: S = sourced, A = arithmetic from a declared level, M = from memory. The air and ground are in the mixer,
not here, so life for far figures is before air.

| case | real at ear | today dBFS / SPL | (b) dBFS / SPL | (c) dBFS / SPL | life |
|---|---|---|---|---|---|
| talker 1 m | 60.8 | -10.5 / 62.3 | -10.5 / 62.3 | -10.5 / 62.3 | 62.35 (S, ANSI S3.5) |
| talker 5 m | 48.4 | -22.9 / 50.0 | -16.0 / 56.8 | -16.0 / 56.8 | 48.4 (A) |
| footsteps 1 m | 38.4 | -20.5 / 52.3 | -20.5 / 52.3 | -20.5 / 52.3 | about 50 (M) |
| footsteps 10 m | 20.0 | -38.9 / 33.9 | -28.8 / 44.0 | -38.9 / 33.9 | about 30 (M) |
| car 7.5 m | 66.0 | -22.3 / 62.5 | -13.5 / 71.3 | -13.5 / 71.3 | 68 at 40 km/h, 70.6 at 50 (M, section 5) |
| car 10 m | 63.5 | -24.8 / 60.1 | -14.6 / 70.2 | -14.6 / 70.2 | 66 to 68.6 (A) |
| car 30 m | 54.0 | -34.3 / 50.5 | -18.9 / 65.9 | -18.9 / 65.9 | 56 to 58.6 (A) |
| rifle 5.56, 5 m (peak) | 151 | 0 / 100.8 | 0 / 100.8 | 0 / 100.8 | 151 (A, declared 165) |
| rifle 20 m | 139 | 0 / 100.8 | 0 / 100.8 | -1.6 / 99.2 | 139 (A) |
| rifle 100 m | 125 | -8.0 / 92.8 | 0 / 100.8 | -3.5 / 97.3 | 125 (A) |
| glass breaking 5 m (peak) | 123 | 0 / 100.8 | 0 / 100.8 | -3.8 / 97.0 | 123 (A, survey 137 at 1 m) |
| siren 100 W, 20 m | 87.7 | -8.3 / 76.5 | -3.7 / 81.1 | -6.5 / 78.3 | 103.5 (A, spec 120 at 3 m) |
| siren 100 W, 400 m | 61.7 | -34.3 / 50.5 | -15.5 / 69.4 | -15.5 / 69.4 | 70 to 74 (A, spec, less air) |
| window AC 3 m | 42.0 | -28.7 / 56.1 | -24.3 / 60.5 | -28.7 / 56.1 | 58 declared (distance assumed) |

Rows not in the table: the idling engine at 3 m and rain. The idle lift lives in the mixer
(`CompensateLevel`) and rain is placed per drop and as an area (RainField.cs:1118), so neither is one declared
level through `PlaceAt`; neither changes under (c) while it stays below the pivot at the ear, which a drop
and an idle at 3 m do. "Real at ear" is the game's convention (declared level less spreading less 16 or 28),
so the siren's 61.7 is the game's reading of a 120 dB(3 m) head, 16 dB under the spec.

What (c) does in the table: the car, the far siren, the glass and the talker at 5 m move; the talker at a
metre, the footsteps, the air conditioner and the rifle at 5 m do not. (b) moves everything quiet and far as
well, which the footstep at 10 m and the air conditioner show. The car's fall per doubling, 7.5 to 240 m: today -6.0 each;
(b) and (c) -2.7 to 30 m, then (b) stays at -2.7 and (c) is -6.1 from 60 m on.

Gap to life for (c): the car at 7.5 m is +1.3 over the 40 km/h figure and +0.7 over the 50; the far siren is
within a few dB of the spec; glass and rifle sit at the ceiling or just under it, where reality is
(over 120 dB) overloaded anyway.

## 5. Engine against tyres at cruise

CNOSSOS-EU (Directive (EU) 2015/996 Annex II, amended 2021/1226; the JRC reference report) gives light vehicles
(category 1) a rolling and a propulsion sound power per octave band, L = A + B log10(v/70) for rolling and
A + B (v - 70)/70 for propulsion. The directive's Table F-1 could not be fetched in this session: EUR-Lex
returned nothing readable, the JRC, HAL and TII PDFs were blocked or unreadable, and CadnaA's page names the
table without its numbers. The coefficients below are from memory of the 2015/996 table, are not sourced, and
2021/1226 corrected the A values (the B values are unchanged), so every number in this section carries that
doubt.

From memory (octave bands 63 Hz to 8 kHz): rolling A 79.7, 85.7, 84.5, 90.2, 97.3, 93.9, 84.1, 74.3 and B 30.0,
41.5, 38.9, 25.7, 32.5, 37.2, 39.0, 40.0; propulsion A 94.5, 89.2, 88.0, 85.9, 84.2, 86.9, 83.3, 76.1 and B -1.3,
7.2, 7.7, 8.0 (the rest 8.0). A-weighted, a hemisphere at 7.5 m (power less 20 log 7.5 less 8):

| speed | rolling | propulsion | total | game total (7.5 m, LAFmax) |
|---|---|---|---|---|
| 30 km/h | 61.9 | 61.8 | 64.9 | not measured |
| 40 km/h | 66.1 | 62.9 | 67.8 | 62.5 (economy) |
| 50 km/h | 69.3 | 64.0 | 70.5 | 64.6 |
| 70 km/h | 74.3 | 66.3 | 74.9 | the tyre anchor is 73 (Vehicles.cs:176) |

The 70 km/h total agrees with the game's own tyre anchor, which is some check on the memory.

The game's parts (`--car-fronts i4_economy cruise speed=40 parts`, the economy car, parts with the idle lift
off): tyres are worth 14.9 dB at 10 m coming and 17.7 to 18.6 going, 15.6 at 5 m; the exhaust, intake, block,
body, bay and fan together are worth under 0.3 dB (0.0 to 0.8 at 20 m). Muting all the engine parts changes the
total by under 0.2 dB. The instrument's "dB SPL" is dBFS + 94 with no ground and no ears and reads 12 to 13
dB under the mixer (it gives 46.2 dB(A) at 10 m where the mixer measures 60.3 LAFmax); only differences are used.

Which part is off: propulsion. In CNOSSOS the engine's power at 40 km/h is 3.2 dB under the tyres', so it
should add 1.7 dB to the total; the game's engine adds under 0.2, so it is at least 14 dB under the tyres'
level against CNOSSOS's 3, about 11 dB or more too quiet in the cruise mix (the amount is a lower bound: the
parts are too small to measure). The tyres are 3.6 dB low at 40 km/h (62.5 against 66.1) and 4.7 at 50
(64.6 against 69.3), consistent with the whole car being 5.3 low at 40. This is why the loudness law alone
cannot make the car right: rule (c) lifts the whole car 8.8 dB, which fixes the total and leaves the balance of
parts as it is. Not changed here; propulsion is its own task (todo item A, and the engine tasks).

## 6. `/levels`, the listening calibration and Sean's +20 dB

- `/levels` (ClientGameSession.cs:1933, `ClientSettings.LevelCompression`) is the compression c, 0.2 to 1. The
  ceiling follows it (`RenderCeilingDbAt`), the pivot's rendered level is held, so at any c a source of 70
  declared dB at the ear plays where the shipped mix put it. Rule (a) uses c in the compression of the excess
  at the reference. Rules (b) and (c) use the same c for the slope above the pivot, so `/levels` keeps its
  meaning: 1.0 is real everywhere, lower squeezes more. At c = 1 rule (c) is the real level with no pull-down,
  and a loud source goes over full scale and is dealt with by `OverloadDb` and the soft ceiling.
- `ListeningCalibration` (ListeningCalibration.cs:69, `ReferenceGainDb`) plays a reference sound at a level
  chosen from the listener's own playback (`ListeningLevelDb`), so the world's loudness is set against the
  player's speech, for any player. It moves the ear model's tone correction and the reference tone, not the
  law; it works under any rule, and (c) leaves it as it is.
- Sean's +20 dB on `SetWorldVolumeDb` (stops at +12, FmodAudioProvider.cs:5812) is a gain on the whole world
  group, above the law. Under (a) a world 6 to 8 dB too quiet for its loud things needed it; under (c) the
  loud things (cars, sirens) rise 9 to 19 dB without it, and the quiet ones (a talker, footsteps) rise not at
  all, so what +20 dB would still do is lift the quiet sources and the screen reader's neighbours with them. The
  honest reading of Sean's -33 dB is that his street holds cars, which (c) lifts and a master gain would
  lift with the footsteps; the calibration answers the rest. Raising the +12 stop is not recommended
  as the fix and is not needed by (c); it is Cody's call.

## 7. Build stages (rule (c))

Each stage is its own commit on its own branch from main, guards run on every one.

1. The law as a function. `Loudness.AtEarCorrectionDb(levelDb, distance, compression)` and the knee constants,
   pure, with tests that tabulate section 4 and check (c) equals (a), at every distance, for every declared
   level that is at or under the pivot at 1.2 m (shown algebraically: both are S - 0.55 S_ref - 50.4). Nothing calls it. Guards:
   LibraryBoundary, EnginePackages, PhysicsBoundary, OneConstantPerLaw, ModelKindTable. No render, wire or door
   change. Runs beside any task that does not touch Loudness.cs.
2. The mixer applies it behind `OPENFPS_LOUDNESS_LAW=knee`, default off and bit-identical. `SpatialEmitter.LevelDb`
   gives the level for the physical voices and the one-shots; entity emitters need the declared level carried
   (an appended component field, so the wire hash moves: server and Windows client deploy together). Guards:
   all in CLAUDE.md, the replays with `-e DOTNET_PROCESSOR_COUNT=4`, WorldWireBytes, EnvironmentWireBytes.
   Streams regenerated: none while off. Door fingerprint: no.
3. Ranges. `AudibleRange` grows where (c) is louder (the far siren, the far car). Server and client both call it,
   so they move together; a source's range is sent, so check WorldWireBytes. Guards as stage 2.
4. The engine lift and the one-shots. `CompensateLevel`'s lift stays at the reference and K(d) follows; one-shots
   take K at play. Renders changed: every car and machine voice (louder by K), the siren and horn, gunfire above
   the knee. Stored streams: EmitterStreamReplay and SpokenLinesReplay and the physics replays are checked; the
   emitters' streams change if the declared level enters them, regenerated in their own last commit, voice by
   voice. Door fingerprint: no, unless a door's declared level crosses the pivot at the ear (a door at 3 m is
   about 60, under it).
5. The default flips to (c), with a listening round by Cody on the renders (section 9) first. Approved
   renders that change: anything loud beyond about 8 m: cars, buses, trains, sirens, aircraft; the doors, speech,
   footsteps, a talker and the machines inside 3 m do not. Wire: the hash from stage 2 only.

Parallel: stages 1 and 2 touch Loudness.cs, HearingSettings.cs and FmodAudioProvider.cs and run in order; the
engine package and physics boundary plans' stages that touch other files run beside them.

## 8. Decisions for Cody

1. Is a loud source's falloff allowed to shrink above the pivot (2.7 dB per doubling, 0.8 above the knee), as
   in (c)? Recommended: yes, for the car, the siren and sources like them; it is the only way a rule with
   no per-source data gets the car right. The alternative is (e), a declared working distance per source, which
   keeps 6 dB per doubling everywhere and your 2026-11-17 decision whole, at the cost of one number per model.
2. Gunfire: let a shot lose only 0.8 dB per doubling above the knee (a rifle at 100 m about 4.5 dB louder than
   today, in dBFS terms), or keep today's flat-to-40-m-then-6? Recommended: the knee, with `OverloadDb` still
   ducking the world. The alternative keeps the far shot quiet (92.8 dB peak at 100 m against 125 real).
3. Where the knee sits: 95 declared dB at the ear and slope 0.137, so a 165 dB rifle just reaches full scale at 5
   m. Recommended as drawn; moving it changes only guns and glass.
4. Does a quiet source keep its lift under (c)? Recommended: yes, it is the approved sound of every close
   voice, footstep and machine. The alternative (rule (b)) drops the lift in exchange for a consistent slope and
   moves everything far.
5. Propulsion is 14 dB or more under the tyres' share at cruise. Make it its own task after (c), not part of it
   (recommended), or first (the alternative, so the balance of parts is right before the whole is lifted)?
6. Sean's +20 dB: leave `SetWorldVolumeDb` at +12 (recommended), or raise the stop to +20 for those who want it?

## 9. Renders, instrument and sources

Renders are in `inbox/loudness-at-the-ear-2026-11-20/` (README.md there). They go through the real mixer and
the binaural path at game level (0 direct voices without HRTF), with today's law at the source and the other
laws applied afterwards to each source's own stem by the difference between the laws at its distance (the mixer
is linear below its ceiling, and the stems are summed afterwards). The rifle proxy is a generic impact at 165 dB, and
in the mixer it did not fall with distance (peaks -1.7 dBFS at 5 m and -1.1 at 100 m, the soft ceiling), so
the rifle files were dropped and the guns stand on the table.

Instruments: `OpenFPS.AudioLab --loudness-law` (section 4's table) and `--game-levels set=law` (the renders).
Sources: ANSI S3.5 and the declared levels in `OpenFPS.Sound` (`Loudness.cs:23` ff., `Signals.cs:658`,
`Vehicles.cs:811`, `GlassFracture.cs:203`); todo.md item A; Directive (EU) 2015/996, Annex II (the coefficients
in section 5 are from memory, not read from it).
