# Levels set by hand, and the economy exhaust at cruise

Cody (2026-11-27) wants each object's sound power derived from what it is and what it is doing, propagation
physical, and one reproduction rule with no per-kind number. This is the survey of where that is not yet so
(Part A) and a stage-by-stage reading of the economy car's exhaust at cruise (Part B). Nothing here changes
game code. Rows are numbers found by search of the sound path (`ReferenceDb`, `SourceLevelDb`, `*Db =`
constants, mix factors, anchors); a row that is a table of presets counts once and names how many values it
holds. Not every file was read line by line: where a row says "unread" the number was found, its origin was
not traced.

Origin words: sourced (a published figure), fit (fitted to a recording or measurement), ear (approved by Cody
by ear), derived (computed from physical quantities the object carries), unknown (no comment says).

## Part A: the survey

### Conventions that every sound passes through

These are not per-kind numbers but they decide every level, so they come first. 11 rows.

| What | File:line | Number | Origin | Could be derived from |
|---|---|---|---|---|
| PivotDb, the level the compression turns about | Loudness.cs:59 | 70 dB | ear (a street scene was 40 dB down at "real") | stays a convention |
| ShippedCeilingDb, level that reaches full scale | Loudness.cs:60 | 112 dB | ear (a door slam at -28 dBFS was dull) | follows the pivot and the compression |
| DefaultCompression | Loudness.cs:72 | 0.45 | ear | convention |
| Reference distance clamp | Loudness.cs:89, :92 | 40 m, 1.2 m | unknown | extent of the source (already used) |
| Working distances, person / road vehicle / train | Loudness.cs:128-132 | 1.2, 7.5, 7.5 m | sourced (ISO 362-1, ISO 3095); rule (e), shipped | a per-kind number by construction |
| PhysicalRmsDbfs | Loudness.cs:194 | -16 dBFS (= -PeakHeadroomDb) | derived from the 16 dB crest headroom | crest factor of the signal |
| ReferenceRmsDbfs (a speech line) | Loudness.cs:197, ReferenceVoice.cs:19 | -28 dBFS | ear | convention |
| ReferenceVoice.NormalDb | ReferenceVoice.cs:12 | 62.35 dB | sourced (ANSI S3.5 talker) | stays |
| DesignFullScaleDb | Loudness.cs:204-212 | about 100.81 dB SPL for 0 dBFS | derived from the talker and the speech line | stays |
| MasterMakeupDb | FmodAudioProvider.cs:986 | +6 dB | ear | one master number |
| OverloadMaxDb, UnweightedMaxLiftDb | FmodAudioProvider.cs:2296, EngineProcessor.cs:976 | 24 dB, 20 dB | unknown | guards, not levels |

### Group 1: vibrating surfaces and impacts (footsteps, doors, drops, rain)

Already derived: every dropped or struck thing goes through `PanelAcoustics.ImpactReferenceDb` (one joule is
74 dB at a metre); glass fracture, bullet hits, debris and ricochets are computed from the energy carried.
26 rows; 6 derived, 20 by hand.

| What | File:line | Number | Origin | Object already carries |
|---|---|---|---|---|
| ImpactReferenceDb | OpenFPS.Acoustics/PanelAcoustics.cs:38 | 74 dB per joule at 1 m | fit | the one constant; everything below should reduce to it |
| FootstepDb | Loudness.cs:48 | 68 dB | derived by hand arithmetic (about 2 J, 78 dB, less 10 for sole and floor) | body mass, step speed, floor material: compute joules per step |
| Own footstep bone conduction | AudioWorld.cs:3851 | +8 dB | unknown | body path loss |
| Footstep level jitter, boost, slope | AudioWorld.cs:3918, :3958 | 1 dB, boostDb, slopeDb | unknown | gait speed, ground slope |
| TakeLevels correction | Fmod/TakeLevels.cs:13-40 | each take to its bank median, cap 18 dB | measured per file | recordings only; a model would not need it |
| CasingDb | Loudness.cs:38 | 75 dB | unknown | brass mass, drop height, floor material: the impact law |
| StruckThings TailDb and concrete anchor | StruckThings.cs:175, :213 | 70 dB; anchor measured against the concrete bank | fit | mass, strike speed, material |
| Knob door open | KnobDoor.cs:148, :164 | 105.5 dB peak, 70.5 dB(A) | fit to recordings | leaf mass, closing speed, latch, closer |
| Door knock | DoorKnock.cs:25 | 80 dB | unknown ("a firm knock") | hand mass and speed, door impedance |
| Door latch click | Doors.cs:246 | 74 dB | unknown | latch spring energy |
| Door record LevelDb | Doors.cs:125-145 | per door model | unread | leaf mass, size, swing speed |
| Push-bar, glass, sliding, elevator doors, lock cylinder | PushBarDoor.cs:154, GlassDoor.cs:175, SlidingDoor.cs:189, ElevatorDoor.cs:113, LockCylinder.cs:119 | full-scale level 0 as a placeholder, measured from the render | fit to the render | same |
| Car door, car window | CarDoor.cs, CarWindow.cs | per-band shape, level unread | fit | door mass, closing speed |
| Glass fracture | GlassFracture.cs:186, ImpactAcoustics.cs:232-257 | DeclaredDb(spec) | derived | pane area, thickness |
| Bullet hit, debris | BulletImpact.cs:231, :242 | energy law | derived | bullet mass and speed |
| Ricochet whine | Ricochet.cs:400 | BulletFlyby.Spl | derived | bullet mass and speed |
| One-off echo trail | ImpactAcoustics.cs:66, :160 | level minus 5 dB | unknown | surface reflectivity |
| Hand-over sounds | HandOverSounds.cs:78 | LevelDb(prefabId) | unknown | item mass, material |
| Teleporter | TeleporterSounds.cs:79 | LevelDb(kind) | unknown | none (a designed sound) |
| Applause | Applause.cs:32 | 92 dB per clap | fit (the slow-clap recording) | palm area, closing speed, count |
| Breathing | Breathing.cs:31, :34, :37 | 22, 56, 30 dB | unknown | airflow, mouth area |
| Rain voice reference | Fmod/RainVoices.cs:122 | 60 dB | unknown | drop mass, fall speed, drops per area per second |
| Rain on roofs | Audio/RainField.cs:61, :551 | SilentRoofDb 25, MaxEdgeLossDb 20 dB | unknown | roof material, area, rain rate |
| Wet tyre ejection, bow, splash | Core/WetTyres.cs:28, :51, :56 (FallbackDrops 120 at :57) | 83, 66, 92 dB | unknown | water film depth, wheel speed, tread |
| Rail wheel and rail rolling | Core/Rail/RailNoise.cs:222 | speed law; level unread | fit | wheel and rail roughness, speed |
| Train drive tones | Trains.cs:539, :566 | Inverter 86/0, Gear 90/92, MotorHum 82/86, Blower 76/80 dB | fit | motor power, gear ratio, speed |

### Group 2: pulsating flow (engine exhaust and intake, burners, brakes)

Already derived: the pulse itself (cylinder gas state, Wiebe burn, valve flow, waveguide exhaust and intake)
is physics, and so is its level. What is hand set is the scale it is read at, the anchors on the parts with no
physics, and the mix. 23 rows; 5 derived, 18 by hand.

| What | File:line | Number | Origin | Object already carries |
|---|---|---|---|---|
| Declared SourceLevelDb per vehicle preset | Vehicles.cs, 47 sites (economy 99.5 at :820, :841) | 60 to 138 dB | fit to the full-load render ("116.5 measured" comments) | displacement, rpm, torque: the engine knows its own pressure |
| Default SourceLevelDb, PeakHeadroomDb | Vehicles.cs:537, :547 | 116, 16 dB | unknown | engine power |
| EngineSourceLevelDb | Audio/Core/AudioWorld.cs:166 | 116 dB | unknown | same |
| PascalsAtFullScale | Vehicles.cs:550, EngineProcessor.cs:262 | 12 Pa economy, derived from the declaration | derived | the declaration and the physics are two numbers for one fact |
| Block anchor BlockRadiationGain | EngineSynth.cs:69, :973-985 | 2.371 (7.5 dB) | fit ("the block had no anchor") | block mass, surface area, cylinder pressure |
| Knock and thud scales | EngineSynth.cs:938, :946 | 4.0e-9, 5.0e-8 | fit | pressure rise rate, bearing loads |
| Exhaust, intake, block, body, fan mix | EngineProcessor.cs:274-279 | 1 each | by construction | none needed |
| TyreMix | EngineProcessor.cs:268 (DefaultTyreMix 1.4) | 1.4 | fit ("squeal 20 dB under an engine") | none: it holds two hand anchors in step |
| PerAxle | EngineProcessor.cs:278 | 0.6 x 1.414 | by construction | tyres per axle |
| Rolling noise per axle | EngineProcessor.cs:1005-1010 | per-tyre Pa over (PerAxle x TyreMix) | derived from tyre ReferenceDb | tyre load, speed |
| Engine bay leakage | Vehicles.cs, per vehicle (0.15 car, 0.30 pickup, 0.8 bus and truck, 1 bike) | 0.15 to 1 | fit | bay opening area, panel mass |
| Idle lift (CompensateLevel) | EngineProcessor.cs:960-1010 | the law on the deficit, no cap with the ear model | derived | declared minus running level |
| Muffler elements | ExhaustNetwork.cs:306-380 | absorption 0.6, corner 450 to 9000 Hz, extra loss 1 - 0.35a, resonator Q | fit | muffler volume, perforation, packing |
| FlowLoss | ExhaustNetwork.cs:441 | per-engine coefficient x flow ratio | fit | mass flow (already used) |
| Intake AirboxLossDb, Level | Engines.cs, IntakeSpec | per engine | fit | airbox volume, filter area |
| Pipe radiation | Core/Engine/ExhaustRadiation.cs | w = (ka)^2/(1+(ka)^2) | derived | tailpipe radius |
| Locomotive stack | Trains.cs:326 | 112 dB | sourced | engine power |
| Turbo, compressor constants | EngineSynth.cs after :1000 | several | fit | boost pressure, wheel speed |
| Vehicle shadow cap | Audio/Acoustics/VehicleShadow.cs:22 | 15 dB | unknown | body size |
| Gas hob burners | GasHob.cs:468, :500, :510 | 47, 45.5, 40 dB | fit | gas flow, orifice area |
| Pneumatics (air brakes, compressor) | Pneumatics.cs | pressures and volumes | sourced | derived from pressure and volume |
| Crossing gate motor | CrossingGates.cs:29, :45 | 62 dB | unknown | motor power |
| Small machine engines | SmallMachines.cs:367, :389 | 65, 59 dB | fit | motor power |

### Group 3: flow over bodies (fans, tyres, wind, water, fire, rotors)

Already derived: ground channel water level from discharge and slope (GroundChannels.cs:196,
`LevelDb(kind, litres/s, slope) + LengthDb`). 12 rows holding about 60 values; 1 derived.

| What | File:line | Number | Origin | Object already carries |
|---|---|---|---|---|
| Tyre ReferenceDb (one tyre at 72 km/h) | Vehicles.cs:176 | 84 dB; the 73 dB(A) at 7.5 m for a car at 70 km/h is its source | sourced (pass-by, CNOSSOS 103 dB at 70 km/h) | tyre width, load, tread, speed |
| Tyre overrides | Vehicles.cs:271, :281, :289 | 80, 82, 85 dB | fit | tread, roughness |
| Squeal SquealDb | Vehicles.cs:200, :282, :290 | 92 dB | fit | friction work (slip speed times force) |
| Cooling fans | Vehicles.cs:502, :1129, :1189 | 64/70, 88/93, 86/91 dB (reference/self noise) | fit | blade count, tip speed, diameter |
| Wind at the ear | EarWind.cs:72, :82, :84, :86 | 85 dB, +8, 1.5, 1.5 | fit | wind speed |
| Foliage and nature presets | NatureModels.cs:190, :324, :343 | 75, 48, 45 dB | fit | leaf area, wind speed |
| Fire (nine places) | NatureModels, Fire presets | SourceLevelDb per preset | ear (approved 10-07) | heat release, area |
| Running water presets | RunningWater.cs:339, :368, :401, :439, :465, :497, :532, :548, :577, :605 | 67.5, 51, 58.5, 53.5, 67, 48, 57, 21.5, 52, 60 dB | ear, fit | discharge, drop height, area |
| Waves and shores | Waves.cs:346, :369, :392, :408, :432, :459, :487, :515, :544, :563, :582 | 67, 64, 51.5, 46, 48.5, 85, 92.5, 66, 60, 61, 68 dB | fit | wave height, period, shore length |
| Ground channels | GroundChannels.cs:165, :196 | level computed | derived | discharge, slope, length |
| Aircraft rotors and fans | Aircraft.cs:235, :276, :326, :375, :380 | 118, 124, 128, 112, 104 dB | fit | blade count, tip speed, thrust |
| Small machines (blowers, mowers, air conditioners) | SmallMachines.cs:306-389 | 93, 95, 66, 58 dB reference; 92, 96, 65, 59 source | fit | blade area, rpm, motor power |

### Group 4: jets

Already derived: one Lighthill law for every jet, found by muting the jet on all 28 presets. Its constants
are coefficients, not per-kind levels. 4 rows; 3 derived.

| What | File:line | Number | Origin | Object already carries |
|---|---|---|---|---|
| Lighthill law over exit velocity, area, temperature | Waveguide JetNoise | one law | derived | nozzle area, exit velocity |
| Aircraft SourceLevelDb beside the derived value | Aircraft.cs:261, :309, :360, :393 | 117, 120, 138, 104 dB ("116.5 measured") | fit | thrust, mass flow |
| Tailpipe jet | ExhaustNetwork.cs:640-660 | end configured from mean velocity | derived | flow |
| Extent and engine count | Aircraft.cs | span, engines | derived | wingspan |

### Group 5: electroacoustic (sirens, horns, bells, loudspeakers, UI)

Already derived: a loudspeaker's rated SPL is `SensitivityDb + 10 log10(watts)` (Loudspeakers.cs:194), so a
siren level follows from driver and amplifier. 10 rows holding about 30 values; 1 derived.

| What | File:line | Number | Origin | Object already carries |
|---|---|---|---|---|
| Loudspeaker rated SPL | Loudspeakers.cs:194, :217, :242 | 106, 110 dB per watt | sourced | rated watts |
| Siren heads | SirenSpec, Loudspeakers | 120 dB at 3 m as declared | sourced | driver, horn, watts |
| Air horns | Signals.cs:105-183 | 139, 137, 131, 124, 126, 118 dB | sourced (retuned 09-25) | supply pressure, bell size |
| Electric horns | Signals.cs:291-322 | 112, 108, 116, 105 dB | sourced | coil power |
| Train horns and whistles | Signals.cs:395-427 | 133, 134, 131, 124 dB | sourced | steam pressure, orifice |
| Bells | Signals.cs:525-549 | 86, 110, 95 dB | sourced | clapper mass, strike speed, bell mass |
| Honk selection | Honk.cs:61-71 | takes the preset's ReferenceDb | lookup | same |
| Crossing gate bell | CrossingGates.cs:29-45, Server RailSystem.cs:236 | 62 dB motor, bell by layout | unknown | |
| Beacons, UI sounds, chimes | OpenFPS.Client | per-cue gains, not inventoried | unknown | none (designed sounds) |
| Admin gun hit mode | AdminGun.cs:292 | 58 dB | unknown | |

### Group 6: voice

Already derived: voice chat level is `NormalDb - SpeechRmsDbfs` (AudioWorld.cs:3603, :4065), the speaker's own
microphone level against the reference. 9 rows; 3 derived.

| What | File:line | Number | Origin | Object already carries |
|---|---|---|---|---|
| Normal talker | ReferenceVoice.cs:12 | 62.35 dB | sourced | |
| Voice chat, own voice | AudioWorld.cs:3603, :4065 | from mic RMS | derived | speaker's measured level |
| Pedestrian and NPC TTS lines | Models/Speech/Speech.cs:21 | NormalDb | derived from the convention | speech effort |
| Alex NPC categories | unread | | unknown | |
| Birds CallDb | Birds.cs:59, :70, :77, :86 | 74, 70, 64, 86 dB | sourced, fit | body mass, syrinx size |
| Birds StartleDb | Birds.cs:62, :71, :80, :89 | 80, 82, 88, 95 dB | unknown | wing size |
| Breathing | Breathing.cs:31-37 | 22, 56, 30 dB | unknown | |
| Speech low-end cut, BS.1770 loudness | unread | | fit | |
| Ear-model listening level | Hearing/EarModel.cs:12 | 62.35, range 40 to 90 dB | convention | |

### Group 7: explosive (gunfire, thunder)

Already derived: bullet whizz, hit and debris from energy. Muzzle levels are hand set. 5 rows holding about 14
values; 2 derived.

| What | File:line | Number | Origin | Object already carries |
|---|---|---|---|---|
| 5.56, 7.62, 9 mm, .45, .357, 12 ga, .308 | Loudness.cs:23-35 | 165, 159, 160, 157, 164, 160, 167 dB at the shooter | sourced (hearing-protection tables) | powder charge, barrel length, bore |
| Report trail level | Weapons.cs:57-389 | 0.05 to 0.25 | fit | |
| Bullet flyby | BulletFlyby.cs:231, :267 | derived | derived | bullet mass, speed |
| Lightning | Server LightningSystem.cs:30 | 175 dB | sourced | stroke energy |
| Thunder audible floor | Core/Thunder.cs:53 | 30 dB | unknown | |

### Totals

| Group | Rows | Derived |
|---|---|---|
| Conventions | 11 | 3 |
| Vibrating surfaces and impacts | 26 | 6 |
| Pulsating flow | 23 | 5 |
| Flow over bodies | 12 | 1 |
| Jets | 4 | 3 |
| Electroacoustic | 10 | 1 |
| Voice | 9 | 3 |
| Explosive | 5 | 2 |

The ten numbers that move the mix most, with file:line:

1. Working distances, 1.2 / 7.5 / 7.5 m (Loudness.cs:128-132): they place every person, road vehicle and train.
2. Declared SourceLevelDb per vehicle (Vehicles.cs, 47 sites; economy 99.5 at :820): places the voice and scales the synthesis.
3. Tyre ReferenceDb 84 dB (Vehicles.cs:176) and overrides (:271, :281, :289): tyres are 12 to 17 dB over the economy engine at cruise.
4. PivotDb, ShippedCeilingDb, DefaultCompression, 70 / 112 / 0.45 (Loudness.cs:59, :60, :72): the whole law.
5. MasterMakeupDb +6 dB (FmodAudioProvider.cs:986).
6. TyreMix 1.4 and PerAxle 0.6 x 1.414 (EngineProcessor.cs:268, :278): tie squeal and rolling to the engine's scale.
7. BlockRadiationGain 2.371 (EngineSynth.cs:69): the block is the loudest engine part at cruise (62.9 dB(A) at 1 m against 51.8 for the exhaust).
8. FootstepDb 68 dB (Loudness.cs:48): your own steps.
9. Firearm levels 157 to 167 dB (Loudness.cs:23-35).
10. Speech NormalDb 62.35 and ReferenceRmsDbfs -28 (ReferenceVoice.cs:12, :19): every voice.

Near misses: door levels (KnobDoor.cs:148), engine bay leakage per vehicle, RainVoices.ReferenceDb
(RainVoices.cs:122), siren and horn declarations (Signals.cs:105-322).

### What could replace them

Nearly every row in groups 1 to 3 carries what a derivation needs. Impacts reduce to the one joule constant
(mass, speed, material); flow over bodies to a velocity power law (tip speed, discharge, area);
electroacoustic to watts and sensitivity. The engines are the exception: the pulse is physics, but two
numbers describe one fact (the declared SourceLevelDb and the pressure the engine makes), and a test pins them
only at full load. Part B shows what that leaves at part load.

## Part B: the economy exhaust at cruise

### The two numbers

Section 5 of LOUDNESS_AT_THE_EAR.md gives the economy exhaust as 51.8 dB(A) at 1 m (`--car-fronts cruise`) and
65.8 dB (`--engine-trace`). They are the same pulse measured two ways.

- `--engine-trace` (EngineOrderSpike.cs:82) prints the raw tailpipe pressure, unweighted, dB re 20 micropascals,
  as the model makes it, before the mix and before directivity.
- `--car-fronts` (CarFrontSpike.Cruise.cs:588-596, the "at 1 m" table) is the live voice with only the
  exhaust kept, at 1 m with the car abeam, A-weighted, through the pipe's directivity (ExhaustRadiation.cs)
  and PascalsAtFullScale (12 Pa).

Reconciling from the printed octave bands, 63 Hz to 8 kHz: 36.2, 22.3, 50.7, 44.1, 36.9, 29.5, 16.4, 1.8 dB(A).
Undoing the A-weighting (-26.2, -16.1, -8.6, -3.2, 0, +1.2, +1.1, -1.1 dB) gives about 62.4, 38.4, 59.3,
47.3 dB and little else, which sums to 64.2 dB unweighted. So 51.8 against 65.8 is about 12.5 dB of
A-weighting (the economy exhaust is almost all under 300 Hz) and about 1.6 dB of directivity and scale (abeam,
the pipe is a little under its mouth value). The two numbers agree; the confusing part is the weighting.

### Instruments and what was measured

`--engine-trace <preset> rpm= thr= sec=` columns: speed, manifold pressure (MAP), idle air, throttle, torque,
burn quality q, dilution, port peak pressure (bar, PortPeak), then exhaust, intake and block dB SPL.
`--car-fronts <p> cruise speed=50 bands` gives the live voice at the ear; its 1 m table gives each part alone.
`--voice-levels <p> parts` gives full-load 1 m levels. Run on the worktree build of AudioLab with libphonon and
libfmod copied in; steady state at 5 to 9 s.

Intermediate stages (collector, pipe before and after the muffler, jet versus shell) were not tapped: reading
them needs temporary taps inside ExhaustNetwork.Step, and I did not make them. The table says so where a stage
has no reading, and the analysis rests on charge, port peak, tailpipe and the live voice.

### i4_economy at 1920 rpm: cruise (throttle 0.06, MAP 0.26 bar, 10 to 11 Nm) against full load (throttle 1.0, 166 Nm)

| Stage | File:line | Cruise | Full load | Change |
|---|---|---|---|---|
| Cylinder charge (MAP) and DecideCharge | EngineSynth.cs:1384 | 0.26 bar | about 1 bar | 12 dB of charge density |
| Torque, `load` clamp | EngineSynth.cs:666 | 10 Nm, q 1.00, clamp inert | 166 Nm, q 1.01 | 24 dB |
| Exhaust port peak pressure (OrificeFlow) | EngineSynth.cs:1471, PortPeak | 0.03 bar | 0.19 bar | 16 dB |
| Runner, collector, pipe | ExhaustNetwork.cs:441-480 | not tapped | not tapped | flow loss grows with flow |
| Muffler insertion loss | ExhaustNetwork.cs:306-380 | not tapped; constants flow-independent | same | same dB at both loads |
| Tailpipe orifice, jet, shell (engine-trace exh) | ExhaustNetwork.cs:395-404, :640-660 | 66.0 dB | 85.7 dB | 19.7 dB |
| Ear scale, 1 m, abeam, A-weighted (car-fronts) | CarFrontSpike.Cruise.cs:588-596 | 51.8 dB(A) (64.2 unweighted) | 70.8 dB(A) (throttle=1.0 pass) | 19.0 dB(A) |
| Full-load source level (voice-levels) | EngineCostSpike.cs:247 | n/a | 90.1 dB | |
| Part gain in the parts list (ExhaustMix) | EngineProcessor.cs:274 | 1 | 1 | none |
| Placement into the mix (working distance 7.5 m) | Loudness.cs:130, EngineProcessor.cs:1280-1660 | exhaust worth 0.0 to 0.2 dB of the heard total at 10 to 20 m | | inaudible at cruise |
| Heard total, A, game level, 10 m | car-fronts | 47.5 coming, 50.0 going | | tyres worth 14.5 to 21 dB of it |

Other outlets, same trace: intake 49.4 dB cruise and 65.2 full; block 70.8 and 85.2 dB (the live voice at 1 m
reads 62.9 dB(A) for the block at cruise, against 51.8 for the exhaust).

The tailpipe falls 19.7 dB from full load to cruise, the port peak 16 dB and the charge 12 dB: the exhaust follows the
manifold-pressure charge, as section 5 found, not the clamp.

### pickup_v8 at 1780 rpm: cruise (throttle 0.08, MAP 0.30 bar, 58 Nm) against full load (573 Nm)

| Stage | Cruise | Full load | Change |
|---|---|---|---|
| Cylinder charge (MAP) | 0.30 bar | about 1 bar | 10 dB |
| Port peak pressure | 0.09 bar | 0.26 bar | 9.2 dB |
| Tailpipe (engine-trace exh) | 89.9 dB | 95.7 dB | 5.8 dB |
| Intake | 55.4 dB | 57.4 dB | 2.0 dB |
| Block | 76.5 dB | 90.1 dB | 13.6 dB |
| Muffler | open pipes (Flowmaster), not tapped | | |
| Ear scale, 1 m, A | not read | not read | |
| Heard at 10 m coming/going, A, game level | 46.2 / 52.8 dB(A); exhaust worth 6.2 / 10.5 dB, tyres 1.2 / 0.4 dB | | |

### Part-load behaviour that looks unphysical

Candidates only; none fixed, and where a stage was not tapped it is a suspicion.

1. The economy tailpipe falls 19.7 dB while its port peak falls 16 dB; the pickup's falls 5.8 dB for a
   9.2 dB port fall. The pickup's cruise tailpipe is 24 dB over the economy car's for a port peak only 9.5 dB
   higher. Open pipes against a baffled muffler explain part of it. The rest may be the mapping from port
   pressure to tail level changing with load (`_flowLossFraction` grows with flow, the muffler loss is a fixed
   filter). The collector-to-muffler stage is the one to tap.
2. The block and intake fall 14 to 16 dB with load, but their anchors (BlockRadiationGain 2.371, the intake
   spec) were set at full load. At cruise the block is 11 dB over the economy exhaust at 1 m, A-weighted, and
   it is a hand anchor.
3. PascalsAtFullScale and the declared level are set from the full-load render (99.5 declared, 99.6
   measured). Part load is whatever the physics gives; the test pins full load only, so a part-load error is
   not caught.
4. The engine is 12 to 17.5 dB under its tyres because the tyre ReferenceDb (84 dB per tyre, TyreMix 1.4) is a
   hand anchor set against full-load engines, and tyres never fall with load.
5. The idle lift (EngineProcessor.cs:960-1010) is derived, but it lifts a voice toward the declaration's
   law; at cruise the exhaust it lifts is almost entirely under 300 Hz, which the ear model discounts.
6. Not found: a gate, a floor, or a loss that grows at low flow in the code read. `_flowLossFraction` grows
   with flow (physical) and the muffler extra loss is fixed.

### Not done

- Intermediate stages (collector, post-pipe, post-muffler, jet versus shell) were not tapped.
- The pickup's 1 m ear-scale level was not read, and `--voice-levels` for the pickup said it never reached full
  load.
- Part A rows marked unread or not inventoried (door model levels, UI sounds and beacons, Alex NPC, speech
  voicing, car door bands, fire and foliage presets by name) were found by search but not traced.
- The full-load ear-scale figure for the economy car (70.8 dB(A)) is from a throttle=1.0 pass that does not
  hold the speed, as CarFrontSpike warns.
