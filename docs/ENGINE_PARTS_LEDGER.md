# Engine parts ledger

One row per part of the engine voice: where it is built, what drives it, how its level moves with rpm and load, where its absolute level comes from, and whether it is on in the game. Read and measured only; no code was changed. Written 2026-11-29 against main def7a52e.

## What it finds, in short

- In the game the block is one part at the ear. A-weighted, `valves` (the valvetrain click voice) is within 0 to 2.5 dB of the whole block at every rpm and load on the four car presets (the 2.5 is full load at 4,000 rpm, where `thud` is 5 to 8 dB under the valves). The block's A-weighted growth with rpm (4.4 to 5 dB per doubling) is the valves' (4.4 to 4.9), and its A-weighted growth with load (0.6 to 2.2 dB) is the valves' (0.4 to 0.6) plus a little knock.
- Unweighted, the block is two parts. At idle `valves` (61 to 68 dB) and `thud` (58 to 62 dB) are within 4 dB. From no load to full load at 2,000 rpm `thud` grows 17 to 21 dB and `valves` 0.5 dB, so at full load `thud` is the block (84 to 91 dB against 62 to 77 for the valves).
- The parts split cleanly by driver. The combustion-driven parts (`knock`, `thud`) grow 17 to 28 dB with load and are the only block parts that do. The inertia or accessory-driven parts (`valves`, `whine`) grow 0.1 to 0.6 dB with load and 4 to 8 dB per doubling of rpm (A-weighted). That is the shape real petrol engines have, but with the wrong proportion: the combustion-driven part is far too load-sensitive and the rpm-driven parts are too weak in rpm.
- The only published whole-engine figure read in full (RWTUV table 6.7, via docs/SOUND_FROM_PHYSICS.md) has a 1.4 to 2 litre petrol car growing 8 dB from no load to full load at idle and 0.6 dB at rated speed, and 25 to 33 dB per decade of rpm (7.5 to 10 per doubling). The model's block unweighted grows 20 to 23 dB with load at idle and 11 to 13 dB at 4,000 rpm; A-weighted it grows 0.5 to 1.3 dB at idle and 1.3 to 2.2 at 4,000. Neither weighting matches: the idle load span is too large in the low bands and too small in the A-weighted total.
- Nothing in the block is an inertia force that grows with rpm squared and is independent of load, and nothing is a bearing, gear or chain noise that grows with rpm. Those are the parts a real engine has and the model lacks (section "Parts a real engine has that the model lacks"). The lab levers `LAB_INERTIA`, `LAB_SLAP` and `LAB_BODY` are the first steps toward them and are measured below.
- Every one of the model's absolute block levels hangs on bare constants, listed with file and line in "Bare constants". The block as a whole is anchored by one gain, `BlockRadiationGain`, fitted to published whole-engine levels.

## How it was measured

- Instruments: `--cards parts` (whole, block, intake and pipe, dB(A) at 7.5 m over hard ground, at five card rpm and three loads), and a scratch probe that reuses `LoadSweepSpike`'s `Bench` (the same driver, driveline and engine) and prints the engine's own part taps (`PartKnock`, `PartThud`, `PartValves`, `PartWhine`, `SlapOut`) at a held rpm, at the zero-torque throttle ("no load") and wide open ("full load"). Levels are at 1 m free field, dB re 20 micropascal, over a 2 s window after 3 s of settling, unweighted and A-weighted, at 1,000, 2,000 and 4,000 rpm.
- Gap in the instruments: `--load-sweep ... idleparts` prints the per-part taps at no load only, and `--cards parts` prints whole, block, intake and pipe but not the block's parts. So no committed instrument gives the parts at full load or at several rpm. The probe is a scratch file outside the repository (`~/.cache/openfps-build/parts-ledger/probe/Program.cs`, assembly name `OpenFPS.AudioLab` for `InternalsVisibleTo`). A `--load-sweep parts` mode that does what the probe does would close the gap; it is not added here because another agent is editing OpenFPS.AudioLab.
- "No load" is the throttle at which the held engine makes zero torque (found by a scan, as `LoadSweepSpike` does), so the pump and friction losses are all that the throttle pays. "Full load" is throttle 1.0 held at the rpm by the dyno; at 4,000 rpm the engines make 150 to 485 N m.
- The probe's `rest` column is `Block` minus the five part taps; in the base engine it is only rounding (starter off, turbo absent on these presets). Under a lever it holds the lever's output when that lever is not in a tap (`LAB_BODY`).
- A-weighting hides everything below 400 Hz, where the idle's missing body is (docs/EXHAUST_CARDS.md section 22), and the Volpe idle card is unweighted per octave. So both weightings are given, and the unweighted column is the one for the body.
- Presets: i4_economy (Hatchback), i4_midsize, v6 (Sedan6) and pickup_v8; plus diesel_i4, a school-bus diesel and the sport bike as checks.

## The ledger

File and line are in `OpenFPS.Sound/Core/Engine/EngineSynth.cs` unless another file is named. The block output is

`Block = (knockOut + thud + mech + whine) * (SlapKeep if slap) * BlockRadiationGain * overRated^2 + slapOut + bodyOut + pressureOut + StarterOut + Turbo()` (line 1263)

so the four parts in the bracket share one gain, and the lab parts and the starter and turbo are added outside it. rpm columns are dB per doubling of rpm from 1,000 to 4,000 rpm, A-weighted then unweighted, no load then full load; the load column is dB from no load to full load at 2,000 rpm, A-weighted then unweighted. Each is the range over i4_economy, i4_midsize, v6 and pickup_v8 (tables below hold every cell).

| Part | Where | Driver | rpm, no load (A / U) | rpm, full load (A / U) | load at 2,000 (A / U) | Where its level comes from | In the game |
|---|---|---|---|---|---|---|---|
| knock (`PartKnock`) | 1136 to 1175, out at 1173 to 1174 | combustion: the high-passed pressure-rise rate rung through bore modes and block modes | 13.8 to 14.9 / 15.1 to 15.7 | 12.1 to 13.3 / 12.8 to 13.9 | 19.7 to 28.0 / 19.7 to 27.6 | bare: `4.0e-9f` (1173), `StructureKnockGain` 0.50 (232), `gasRing * 0.05f` (1169), per preset `CombustionKnock` (Engines.cs); the mode frequencies are derived (Bessel roots over bore and gas temperature, 1157 to 1160) | on |
| thud (`PartThud`) | 1180 to 1181 | combustion: the 180 Hz low-passed sum of cylinder gauge pressures (`blockLow`) | 14.1 to 15.6 / 5.0 to 7.7 | 7.2 to 8.2 / 0.9 to 1.2 | 16.6 to 19.7 / 17.7 to 21.5 | bare: `5.0e-8f` (1181); the 180 Hz pole is a choice (alphas at 435 to 439) | on |
| valves (`PartValves`) | 1225 to 1236 | inertia: valve closing impacts (ClickVoice) rung through head modes, with a weak rpm factor `0.6 + 0.4 * min(1, rpm / 3000)` | 4.4 to 4.9 / 4.4 to 4.9 | 4.3 to 5.0 / 4.2 to 5.0 | 0.4 to 0.6 / 0.4 to 0.7 | bare: `StructureValveGain` 5.5 (232), `3.0f` (1236), the 0.6 and 0.4 and 3,000 (1233 to 1235), per preset `ValvetrainLevel` (Engines.cs); anchored by ear at the idle (comment, 1231 to 1232) | on |
| whine (`PartWhine`), alternator | 1239 to 1245 | accessory speed: alternator order times rpm (fundamental plus a 0.3 second harmonic), ramped in by `min(1, rpm / 2500)` | 7.6 to 7.7 / 3.9 to 4.0 | 7.5 to 7.6 / 3.9 | 0.1 to 0.3 / 0.1 to 0.2 | bare: `0.045f` (1244), the ramp (1244), per preset `AccessoryWhineLevel` and `AccessoryWhineOrder` (Engines.cs, default 0.15 and 16.8) | on |
| whine, blower | 1246 to 1252 | accessory speed with load: `0.3 + 0.7 * load` | not measured (no blower on these presets) | | | bare: `0.12f` (1251), per preset `BlowerWhineLevel` (the EMD 645 has 0.45) | on (locomotives, blown V8) |
| block anchor | 69, 72, 1253 to 1263 | none: a gain on the bracket, and `overRated^2` (petrol only) above 6,000 rpm | | | | `BlockRadiationGain` 2.371 = 10^(7.5/20) (69), fitted so a 13 litre truck six gives about 97 to 100 dB and a 1.6 litre four 82 to 86 at a metre (comment, 1253 to 1257); the 6,000 rpm knee is from Anderton's 50 log N + 30 log B (comment, 1258 to 1261) | on |
| starter (`StarterOut`) | 1544 to 1704, level 1553, 1642 | a motor and a pinion: armature speed, ring-gear engagement | cranking only | | | bare: `StarterDbAtOneMetre` 82 (1553), `StarterReferenceLitres` 1.6 (1557), `ArmatureKgM2` 1.5e-4 (1548); the starter model was rebuilt and approved by renders over six rounds | on |
| turbo and blower mechanics (`Turbo()`) | 1444 | exhaust energy through a shaft of lag `TurboLagSeconds`; whistle level `TurboWhistleLevel`; idle spool `TurboIdleSpool` | | | | bare, per preset (Engines.cs); the diesels and the blown V8 only | on |
| piston slap (`SlapStep`, `slapOut`) | 1213 to 1222, 1351 | gas side thrust plus inertia side thrust through the skirt clearance | 5.8 to 7.7 (A) | 4.7 to 7.7 (A) | 2.8 to 4.4 / 2.8 to 3.8 | one anchor: block mass from `SlapBlockFill` 0.4 (212, not sourced) and iron density 7,100 (471, 1320); `LAB_SLAP` with `SlapKeep` sets the share | lab only (`LAB_SLAP`) |
| reciprocating inertia (`LAB_INERTIA`) | hooks at 1074 to 1103 | inertia: piston acceleration times mass, a force that grows as rpm squared and does not depend on load | see "Lab levers" | | | derived from the engine's own piston mass and stroke; the lever's effect on the block is below | lab only |
| block acceleration (`LAB_ACCEL`) | 1190 to 1205, `AccelPathStep` | combustion: `blockLow` taken through a force-driven mode and a radiation efficiency, re-anchored at idle by `AccelAnchor` | 18.3 to 21.2 / 19.0 to 21.0 (block) | 15.3 to 21.9 / 13.7 to 16.1 | 20.8 to 28.8 / 18.5 to 23.2 (block) | derived chain (Narayan's textbook structure and radiation), one anchor per engine at its own idle (`AccelAnchorFor`, LoadSweepSpike.cs); `DefaultBlockLossFactor` 0.05 (275) is bare | lab only; fails the load rule |
| block body (`LAB_BODY`, `BodyStep`) | 1314 | combustion plus crank torque: a force or roll drive into a body mode | 6.5 to 8.3 / 2.9 to 4.1 (block) | 6.8 to 7.8 / -0.6 to -0.1 | 10.9 to 15.6 / 13.9 to 18.5 (block) | derived mode, anchored to the idle's missing level by the lever itself | lab only |
| block from pressure (`LAB_BLOCKP`, `PressureRadiation`) | 1290, constant 1284 | combustion: gauge pressure through Stoffels' structure attenuation | 6.5 to 8.4 / 8.1 to 10.1 (block) | 14.8 to 15.5 / 13.6 to 14.1 | 7.9 to 14.4 / 13.5 to 17.1 (block) | sourced: `StructureAttenuationAt1kHzDb` -104.4 dB (1284), read off Stoffels (Cambridge PhD 2007) Fig. 3.51 for five aluminium in-line fours of 1.6 to 2.0 L; slope 40 dB per decade | lab only; 30 dB under the idle's 125 Hz and 5 to 22 dB over at full load (EXHAUST_CARDS section 22) |
| accessory torque (`LAB_ACCESSORIES`, `AccessoryTorque`) | 748 | alternator electrical load as a crank torque; no sound | | | | sourced: Perreault and Caliskan, IEEE Trans. Power Electronics 19(3), 2004, Fig. 13 (efficiency 61 % at 1,800 rpm falling to 45 % at 6,000); `ElectricalLoadW` per profile | lab only, and silent |
| valve impact speed (`LAB_IMPACT`) | 1233 to 1235 | inertia: the seating speed of a valve is the cam ramp's lift rate times the crank's speed, so the impact grows with rpm | see "Lab levers" | | | the idle-anchored form `(0.6 + 0.4 * min(1, idle / 3000)) * rpm / idle` | lab only |
| intake (`Intake`) | IntakeNetwork.cs | gas flow: the pulse from each valve through runner, plenum and airbox (a waveguide network from the geometry), plus orifice turbulence | 2.1 to 11.1 (A) | 13.6 to 19.0 (A) | -4.5 to 5.3 (A) | derived from the geometry (runner, plenum, airbox, snorkel in `IntakeSpec`); bare: turbulence `intensity` 0.10 (260, "about ten per cent of the mean") and `* 8f` (262), `FlowNoiseLevel` default 1 (Engines.cs 321) | on |
| exhaust (`Exhaust`) | ExhaustNetwork.cs, ExhaustRadiation.cs, Waveguide.cs | gas flow: each cylinder's blowdown through the pipe network, radiated from the tailpipe by its directivity | 9.7 to 13.9 (A) | 2.1 to 8.7 (A) | 7.3 to 13.4 (A) | derived from cylinder gas state, pipe lengths and diameters; the source is complete at idle (EXHAUST_CARDS section 21); bare: `MaxPathSlew` 0.005 (ExhaustNetwork.cs 237) | on |
| engine bay (`BayRadiation`) | BayRadiation.cs 31 to 39 | none: how the bay leaks the block and intake out of the front and underneath | | | | bare: crossover 400 to 4,000 Hz (31), slew 0.05 s (32), bay half length 0.5 m (36), gap height 0.1 m (39); per vehicle `EngineBayLeakage` (Vehicles.cs 453; 0.8 on trucks and buses, 1 on bikes) | on |
| cooling fan | Vehicles.cs 499 to 505 (`CarRadiatorFan`), CoolingSystem.cs; built in OpenFPS.Audio/Fmod/EngineProcessor.cs about 650 to 666 | accessory speed or a relay: a car's fan is on a motor and its speed is the relay's (`ElectricFanSpec.TwoSpeed`), never the crank's; a truck's is on the crank through a viscous or on-off clutch | not in the engine taps | | | bare: `ReferenceDb` 64 and `SelfNoiseDb` 70 at a metre, seven blades, 0.36 m, 2,700 rpm (Vehicles.cs 501 to 504), carried down from a published broadband figure by tip speed cubed and blade area (comment, 496 to 498); coolant model constants in CoolingSystem.cs (thermostat 82 and 92 C, `DesignCelsius` 100) | on, live voice only (`FanMix`) |

### Reading the rows

- Only `knock` and `thud` are driven by the cylinder pressure, so they alone move 17 to 28 dB with load. Everything the bracket adds that is inertia or accessory driven (`valves`, `whine`) moves 0.1 to 0.7 dB.
- At full load, `thud` stops growing with rpm (0.9 to 1.2 dB per doubling unweighted): the model's full-load gauge pressure is nearly the same at every rpm, and the block's low band is a function of that pressure and nothing else. A real engine's block grows with rpm at full load too (RWTUV: 25 dB per decade).
- `valves` is the one part that is both always there and grows with rpm, and its rpm law is deliberately weak (`impactRpm` rises from 0.6 at idle to 1.0 at 3,000 rpm and stops), so 4.4 to 4.9 dB per doubling against 12 for Anderton's "40 log N" valves, slap, gears and chain.
- `whine` is flat in load and 7.6 dB per doubling A-weighted. It is 20 to 25 dB under the valves unweighted at idle, so it contributes nothing to the idle's body.

## Lab levers measured

Block level at 1 m, no load, dB unweighted / A-weighted, with the lever on. Full-load rows are left out because the dyno's full-load rpm (4,081 and so on) does not land on the table's rpm keys; the lever's full-load effect is in `probe-out.txt` for BLOCKP, ACCEL, BODY and SLAP (summarised in the ledger rows above).

| preset | lever | state | 1000 rpm | 2000 rpm | 4000 rpm | valves A at 1000 / 4000 | block A per doubling |
|---|---|---|---|---|---|---|---|
| i4_economy | base | no | 64 / 62 | 69 / 67 | 74 / 71 | 62 / 71 | 4.5 |
| i4_economy | `LAB_IMPACT` | no | 65 / 64 | 74 / 73 | 82 / 82 | 64 / 82 | 9.1 |
| i4_economy | `LAB_INERTIA` | no | 63 / 62 | 69 / 67 | 73 / 71 | 62 / 71 | 4.5 |
| i4_economy | `LAB_INERTIA` + slap | no | 64 / 62 | 69 / 67 | 73 / 72 | 62 / 71 | 4.5 |
| v6 | base | no | 64 / 63 | 70 / 68 | 76 / 73 | 63 / 73 | 5.0 |
| v6 | `LAB_IMPACT` | no | 66 / 66 | 75 / 75 | 85 / 85 | 66 / 85 | 9.6 |
| v6 | `LAB_INERTIA` | no | 64 / 63 | 70 / 68 | 76 / 73 | 63 / 73 | 5.0 |
| v6 | `LAB_INERTIA` + slap | no | 64 / 64 | 70 / 69 | 76 / 74 | 63 / 73 | 5.2 |

- `LAB_IMPACT` is the only lever that changes the rpm slope: it doubles the valves' slope (4.5 to 9.1 dB per doubling, i4_economy) and puts the whole block 11 dB up at 4,000 rpm. That is inside the published 7.5 to 12 dB per doubling, but it overshoots the idle by 2 dB at 1,000 rpm and by 11 dB at 4,000, so it is a shape change and not an idle fix.
- `LAB_INERTIA` (and inertia plus slap) changes the block by 0 to 1 dB at every rpm. The reciprocating force does not reach the block's radiating bands in the model; it is not a source of body as built.

## Measured tables

Base engine, no levers, 1 m free field, probe taps. Slap is off in the base engine. "intake" and "pipe" columns are the whole intake and exhaust voices at 1 m.


#### Base engine, A-weighted, 1 m free field

dB per doubling of rpm, no load, 1000 to 4000 rpm

| preset | knock | thud | valves | whine | slap | block | intake | pipe | whole |
|---|---|---|---|---|---|---|---|---|---|
| i4_economy | 14.5 | 15.6 | 4.4 | 7.6 | off | 4.5 | 6.1 | 12.0 | 5.2 |
| i4_midsize | 14.9 | 14.1 | 4.6 | 7.7 | off | 4.7 | 2.1 | 9.9 | 6.0 |
| v6 | 14.8 | 15.3 | 4.9 | 7.6 | off | 5.0 | 7.2 | 13.9 | 7.8 |
| pickup_v8 | 13.8 | 14.8 | 4.7 | 7.6 | off | 4.7 | 11.1 | 9.7 | 8.5 |

dB per doubling of rpm, full load, 1000 to 4000 rpm

| preset | knock | thud | valves | whine | slap | block | intake | pipe | whole |
|---|---|---|---|---|---|---|---|---|---|
| i4_economy | 13.3 | 8.2 | 4.3 | 7.5 | off | 5.3 | 16.1 | 8.7 | 8.5 |
| i4_midsize | 13.3 | 7.9 | 4.3 | 7.6 | off | 5.1 | 13.6 | 6.9 | 6.7 |
| v6 | 12.1 | 7.2 | 5.0 | 7.5 | off | 5.8 | 19.0 | 6.2 | 6.3 |
| pickup_v8 | 12.4 | 7.5 | 4.6 | 7.5 | off | 5.1 | 14.8 | 2.1 | 2.2 |

dB from no load to full load at 2000 rpm

| preset | knock | thud | valves | whine | slap | block | intake | pipe | whole |
|---|---|---|---|---|---|---|---|---|---|
| i4_economy | 19.7 | 17.2 | 0.5 | 0.3 | off | 1.7 | 4.7 | 13.4 | 7.1 |
| i4_midsize | 21.3 | 19.7 | 0.6 | 0.3 | off | 1.7 | -4.5 | 7.3 | 5.1 |
| v6 | 28.0 | 18.6 | 0.5 | 0.3 | off | 2.2 | 5.3 | 10.8 | 7.0 |
| pickup_v8 | 20.2 | 16.6 | 0.4 | 0.3 | off | 1.3 | -4.4 | 11.7 | 11.1 |


#### Base engine, unweighted, 1 m free field

dB per doubling of rpm, no load, 1000 to 4000 rpm

| preset | knock | thud | valves | whine | slap | block | intake | pipe | whole |
|---|---|---|---|---|---|---|---|---|---|
| i4_economy | 15.1 | 5.7 | 4.4 | 4.0 | off | 5.0 | 6.1 | 3.7 | 5.7 |
| i4_midsize | 15.3 | 5.0 | 4.6 | 4.0 | off | 4.7 | 2.1 | 3.1 | 3.7 |
| v6 | 15.7 | 7.7 | 4.9 | 3.9 | off | 6.0 | 7.2 | 12.3 | 9.1 |
| pickup_v8 | 15.2 | 7.5 | 4.7 | 4.0 | off | 5.6 | 10.5 | 6.6 | 6.4 |

dB per doubling of rpm, full load, 1000 to 4000 rpm

| preset | knock | thud | valves | whine | slap | block | intake | pipe | whole |
|---|---|---|---|---|---|---|---|---|---|
| i4_economy | 13.6 | 1.0 | 4.3 | 3.9 | off | 1.1 | 11.8 | 4.1 | 2.5 |
| i4_midsize | 13.9 | 1.0 | 4.2 | 3.9 | off | 1.0 | 8.7 | 1.9 | 1.2 |
| v6 | 12.8 | 0.9 | 5.0 | 3.9 | off | 1.0 | 12.6 | 0.3 | 1.4 |
| pickup_v8 | 13.3 | 1.2 | 4.6 | 3.9 | off | 1.3 | 9.8 | -0.9 | -0.5 |

dB from no load to full load at 2000 rpm

| preset | knock | thud | valves | whine | slap | block | intake | pipe | whole |
|---|---|---|---|---|---|---|---|---|---|
| i4_economy | 19.7 | 18.7 | 0.5 | 0.1 | off | 15.9 | 17.1 | 15.6 | 11.9 |
| i4_midsize | 21.7 | 21.1 | 0.7 | 0.1 | off | 16.7 | 7.6 | 10.5 | 8.2 |
| v6 | 27.6 | 21.5 | 0.6 | 0.2 | off | 17.9 | 11.9 | 12.5 | 17.4 |
| pickup_v8 | 20.4 | 17.7 | 0.4 | 0.2 | off | 14.7 | 0.6 | 8.3 | 9.2 |


#### Lab levers, A-weighted then unweighted: block and its low part

| preset | lever | block dB/dbl no load | block dB/dbl full | block no to full at 2000 | thud-tap no to full at 2000 | slap-tap no to full at 2000 |
|---|---|---|---|---|---|---|
| i4_economy A | base | 4.5 | 5.3 | 1.7 | 17.2 | - |
| i4_economy A | slap | 4.5 | 5.8 | 2.0 | 17.2 | 2.8 |
| i4_economy A | blockp | 7.5 | 15.5 | 10.1 | 22.5 | - |
| i4_economy A | body | 8.3 | 7.8 | 14.2 | 17.2 | - |
| i4_economy A | accel | 21.2 | 21.6 | 22.2 | 22.6 | - |
| i4_midsize A | base | 4.7 | 5.1 | 1.7 | 19.7 | - |
| i4_midsize A | slap | 5.3 | 5.3 | 2.2 | 19.7 | 4.4 |
| i4_midsize A | blockp | 6.5 | 14.9 | 8.4 | 24.9 | - |
| i4_midsize A | body | 7.7 | 7.6 | 15.6 | 19.7 | - |
| i4_midsize A | accel | 18.7 | 21.9 | 23.7 | 24.6 | - |
| v6 A | base | 5.0 | 5.8 | 2.2 | 18.6 | - |
| v6 A | slap | 5.2 | 5.4 | 2.2 | 18.6 | 3.7 |
| v6 A | blockp | 8.4 | 14.9 | 14.4 | 27.7 | - |
| v6 A | body | 7.9 | 7.2 | 14.2 | 18.6 | - |
| v6 A | accel | 20.3 | 15.3 | 28.8 | 29.1 | - |
| pickup_v8 A | base | 4.7 | 5.1 | 1.3 | 16.6 | - |
| pickup_v8 A | slap | 4.7 | 5.0 | 1.3 | 16.6 | 2.8 |
| pickup_v8 A | blockp | 7.3 | 14.8 | 7.9 | 21.7 | - |
| pickup_v8 A | body | 6.5 | 6.8 | 10.9 | 16.6 | - |
| pickup_v8 A | accel | 18.3 | 20.6 | 20.8 | 21.4 | - |
| i4_economy U | base | 5.0 | 1.1 | 15.9 | 18.7 | - |
| i4_economy U | slap | 5.0 | 1.1 | 15.5 | 18.7 | 2.8 |
| i4_economy U | blockp | 9.5 | 13.9 | 14.7 | 19.2 | - |
| i4_economy U | body | 3.5 | -0.1 | 16.9 | 18.7 | - |
| i4_economy U | accel | 21.0 | 16.1 | 19.2 | 19.3 | - |
| i4_midsize U | base | 4.7 | 1.0 | 16.7 | 21.1 | - |
| i4_midsize U | slap | 5.2 | 1.0 | 16.2 | 21.1 | 4.4 |
| i4_midsize U | blockp | 8.1 | 13.6 | 14.8 | 22.1 | - |
| i4_midsize U | body | 3.4 | -0.1 | 18.5 | 21.1 | - |
| i4_midsize U | accel | 19.2 | 15.9 | 21.8 | 21.9 | - |
| v6 U | base | 6.0 | 1.0 | 17.9 | 21.5 | - |
| v6 U | slap | 5.9 | 1.0 | 17.5 | 21.5 | 3.8 |
| v6 U | blockp | 10.1 | 13.6 | 17.1 | 21.9 | - |
| v6 U | body | 2.9 | -0.5 | 16.1 | 21.5 | - |
| v6 U | accel | 20.1 | 13.7 | 23.2 | 23.2 | - |
| pickup_v8 U | base | 5.6 | 1.3 | 14.7 | 17.7 | - |
| pickup_v8 U | slap | 5.5 | 1.3 | 14.5 | 17.7 | 3.1 |
| pickup_v8 U | blockp | 9.2 | 14.1 | 13.5 | 18.9 | - |
| pickup_v8 U | body | 4.1 | -0.6 | 13.9 | 17.7 | - |
| pickup_v8 U | accel | 19.0 | 14.7 | 18.5 | 18.6 | - |
#### Block output, no load to full load, by rpm (base engine)

| preset | weighting | 1000 rpm | 2000 rpm | 4000 rpm |
|---|---|---|---|---|
| i4_economy | unweighted | 20.5 | 15.9 | 12.6 |
| i4_economy | A | 0.6 | 1.7 | 2.1 |
| i4_midsize | unweighted | 20.9 | 16.7 | 13.5 |
| i4_midsize | A | 1.3 | 1.7 | 2.1 |
| v6 | unweighted | 23.1 | 17.9 | 13.1 |
| v6 | A | 0.7 | 2.2 | 2.2 |
| pickup_v8 | unweighted | 19.7 | 14.7 | 11.2 |
| pickup_v8 | A | 0.5 | 1.3 | 1.3 |

#### Absolute levels at 1 m, free field, base engine, unweighted / A (dB re 20 uPa)

| preset | state | knock | thud | valves | whine | block | intake | pipe | whole |
|---|---|---|---|---|---|---|---|---|---|
| i4_economy | no 999 rpm | 10 / 10 | 60 / 24 | 62 / 62 | 46 / 39 | 64 / 62 | 46 / 46 | 64 / 42 | 64 / 62 |
| i4_economy | full 1022 rpm | 33 / 33 | 84 / 52 | 62 / 62 | 46 / 39 | 84 / 63 | 59 / 46 | 83 / 69 | 87 / 70 |
| i4_economy | no 4000 rpm | 41 / 40 | 71 / 55 | 70 / 71 | 54 / 54 | 74 / 71 | 59 / 59 | 71 / 66 | 75 / 72 |
| i4_economy | full 4081 rpm | 60 / 59 | 86 / 69 | 70 / 71 | 54 / 54 | 86 / 73 | 83 / 78 | 91 / 86 | 92 / 87 |
| i4_midsize | no 1000 rpm | 10 / 9 | 58 / 24 | 62 / 62 | 46 / 39 | 63 / 62 | 54 / 54 | 72 / 52 | 71 / 63 |
| i4_midsize | full 1033 rpm | 33 / 32 | 84 / 53 | 62 / 63 | 46 / 39 | 84 / 63 | 63 / 46 | 86 / 71 | 89 / 71 |
| i4_midsize | no 3999 rpm | 40 / 39 | 68 / 52 | 71 / 71 | 54 / 54 | 72 / 71 | 58 / 58 | 78 / 72 | 78 / 75 |
| i4_midsize | full 4079 rpm | 60 / 59 | 86 / 68 | 71 / 71 | 54 / 54 | 86 / 73 | 80 / 73 | 89 / 84 | 91 / 85 |
| v6 | no 1000 rpm | 12 / 12 | 58 / 26 | 63 / 63 | 48 / 40 | 64 / 63 | 51 / 51 | 60 / 50 | 66 / 64 |
| v6 | full 1028 rpm | 37 / 37 | 87 / 56 | 63 / 63 | 48 / 41 | 87 / 64 | 59 / 39 | 88 / 72 | 89 / 72 |
| v6 | no 4000 rpm | 44 / 42 | 73 / 57 | 73 / 73 | 55 / 56 | 76 / 73 | 66 / 66 | 84 / 78 | 84 / 79 |
| v6 | full 4077 rpm | 63 / 61 | 89 / 71 | 73 / 73 | 55 / 56 | 89 / 75 | 84 / 77 | 88 / 84 | 92 / 85 |
| pickup_v8 | no 999 rpm | 18 / 18 | 62 / 29 | 68 / 68 | 46 / 39 | 69 / 68 | 49 / 47 | 79 / 69 | 80 / 72 |
| pickup_v8 | full 1021 rpm | 39 / 38 | 89 / 57 | 68 / 68 | 46 / 39 | 89 / 69 | 55 / 39 | 99 / 89 | 99 / 89 |
| pickup_v8 | no 4002 rpm | 49 / 46 | 77 / 59 | 77 / 78 | 54 / 54 | 80 / 78 | 70 / 69 | 92 / 88 | 92 / 89 |
| pickup_v8 | full 4086 rpm | 66 / 63 | 91 / 72 | 77 / 78 | 54 / 54 | 91 / 79 | 75 / 68 | 97 / 93 | 98 / 94 |

### `--cards parts`, dB(A) at 7.5 m over hard ground, zero load against full load

The committed instrument. Block moves 0.3 to 3.1 dB with load at every card state; the pipe moves 2 to 18 dB and the intake up to 26 dB at 3,500 rpm full load (the intake's large and unstable swings, including negative ones at idle, are not explained here and are not a trend). The block's growth with rpm at zero load is 43 to 57 dB over 1,000 to 4,500 rpm, about 4 to 5 dB per doubling, the same as the probe.

| preset | nnorm | rpm | whole zero / full (delta) | block zero / full (delta) | intake zero / full (delta) | pipe zero / full (delta) |
|---|---|---|---|---|---|---|
| i4_economy | 0.1 | 1165 | 44.8 / 53.4 (+8.6) | 43.0 / 43.3 (+0.3) | 25.9 / 26.9 (+1.0) | 38.1 / 51.2 (+13.1) |
| i4_economy | 0.3 | 1995 | 49.0 / 57.7 (+8.7) | 45.5 / 48.5 (+3.0) | 29.3 / 33.6 (+4.3) | 44.5 / 55.3 (+10.8) |
| i4_economy | 0.5 | 2825 | 50.0 / 60.0 (+10.0) | 48.8 / 51.3 (+2.5) | 41.8 / 46.6 (+4.8) | 39.3 / 58.1 (+18.8) |
| i4_economy | 0.7 | 3655 | 53.3 / 65.7 (+12.4) | 50.2 / 52.7 (+2.5) | 39.4 / 60.5 (+21.1) | 48.3 / 63.5 (+15.2) |
| i4_economy | 0.9 | 4485 | 54.0 / 64.4 (+10.4) | 51.8 / 54.1 (+2.3) | 37.9 / 57.7 (+19.8) | 47.5 / 62.3 (+14.8) |
| i4_midsize | 0.1 | 1148 | 43.8 / 54.7 (+10.9) | 42.0 / 43.6 (+1.6) | 33.7 / 27.6 (-6.1) | 36.3 / 52.5 (+16.2) |
| i4_midsize | 0.3 | 1944 | 53.2 / 60.4 (+7.2) | 46.0 / 48.0 (+2.0) | 43.5 / 40.5 (-3.0) | 50.1 / 58.5 (+8.4) |
| i4_midsize | 0.5 | 2740 | 54.6 / 62.5 (+7.9) | 49.6 / 51.2 (+1.6) | 41.2 / 53.2 (+12.0) | 51.2 / 59.7 (+8.5) |
| i4_midsize | 0.7 | 3536 | 54.8 / 67.7 (+12.9) | 50.7 / 52.9 (+2.2) | 38.9 / 65.0 (+26.1) | 51.1 / 63.7 (+12.6) |
| i4_midsize | 0.9 | 4332 | 58.9 / 65.3 (+6.4) | 51.4 / 53.8 (+2.4) | 40.6 / 56.0 (+15.4) | 55.9 / 62.6 (+6.7) |
| v6 | 0.1 | 1135 | 47.4 / 57.2 (+9.8) | 44.2 / 46.0 (+1.8) | 30.1 / 21.1 (-9.0) | 42.1 / 54.8 (+12.7) |
| v6 | 0.3 | 2045 | 51.8 / 59.4 (+7.6) | 47.6 / 50.4 (+2.8) | 35.0 / 38.3 (+3.3) | 48.2 / 56.6 (+8.4) |
| v6 | 0.5 | 2955 | 55.6 / 63.1 (+7.5) | 50.6 / 53.7 (+3.1) | 45.4 / 46.7 (+1.3) | 52.1 / 60.0 (+7.9) |
| v6 | 0.7 | 3865 | 62.6 / 64.8 (+2.2) | 52.8 / 55.7 (+2.9) | 46.2 / 55.3 (+9.1) | 60.6 / 62.5 (+1.9) |
| v6 | 0.9 | 4775 | 61.8 / 77.9 (+16.1) | 54.0 / 57.1 (+3.1) | 50.0 / 61.3 (+11.3) | 59.5 / 75.9 (+16.4) |
| pickup_v8 | 0.1 | 982 | 52.9 / 69.4 (+16.5) | 47.4 / 48.3 (+0.9) | 23.9 / 18.7 (-5.2) | 50.6 / 68.5 (+17.9) |
| pickup_v8 | 0.3 | 1746 | 59.7 / 72.0 (+12.3) | 50.5 / 52.5 (+2.0) | 30.6 / 30.6 (+0.0) | 58.4 / 70.9 (+12.5) |
| pickup_v8 | 0.5 | 2510 | 63.2 / 73.3 (+10.1) | 54.2 / 55.8 (+1.6) | 36.3 / 40.8 (+4.5) | 61.1 / 72.3 (+11.2) |
| pickup_v8 | 0.7 | 3274 | 68.5 / 73.7 (+5.2) | 56.5 / 57.5 (+1.0) | 43.5 / 44.1 (+0.6) | 67.5 / 72.6 (+5.1) |
| pickup_v8 | 0.9 | 4038 | 72.6 / 75.6 (+3.0) | 57.2 / 58.9 (+1.7) | 47.5 / 49.1 (+1.6) | 70.3 / 74.4 (+4.1) |
## Bare constants

Every number below sets a level or a shape and has no source or derivation next to it in the code. File is `OpenFPS.Sound/Core/Engine/EngineSynth.cs` unless named. Lines are against main def7a52e.

| Constant | Where | Sets | Standing |
|---|---|---|---|
| `BlockRadiationGain` 2.371 (10^(7.5/20)) | 69, 72, 1263 | the level of knock, thud, valves and whine together | fitted to two quoted whole-engine levels (13 L truck six 97 to 100 dB, 1.6 L four 82 to 86 dB at 1 m); not a law |
| `overRated` knee at 6,000 rpm, power 2 | 1258 to 1263 | petrol block growth above 6,000 rpm | Anderton's 50 log N + 30 log B, applied only above the knee; below it the block has no law of its own |
| `4.0e-9f` | 1173 | knock output scale | bare |
| `StructureKnockGain` 0.50 | 232 | knock structure transmission | bare |
| `gasRing * 0.05f` | 1169 | gas ring excitation share of knock | bare |
| `5.0e-8f` | 1181 | thud output scale (the whole low block) | bare; this is the constant that makes the 84 to 91 dB at full load |
| 180 Hz low-pass for `blockLow` | 435 to 439 | where thud lives | a choice |
| `StructureValveGain` 5.5 | 232 | valves structure transmission | bare |
| `3.0f` and `0.6 + 0.4 * min(1, rpm / 3000)` | 1233 to 1236 | valves level and rpm law | bare; anchored by ear at the idle (comment at 1231) |
| `0.045f` and `min(1, rpm / 2500)` | 1244 | alternator whine level and ramp | bare |
| `0.12f` | 1251 | blower whine level | bare |
| `SlapBlockFill` 0.4 | 212 | slap's block mass | bare |
| `DefaultBlockLossFactor` 0.05 | 275 | block damping for ACCEL | bare |
| `StarterDbAtOneMetre` 82, `StarterReferenceLitres` 1.6, `ArmatureKgM2` 1.5e-4 | 1553, 1557, 1548 | starter level and inertia | bare, approved by ear over six render rounds |
| intake turbulence `intensity` 0.10 and `* 8f` | 260, 262 | orifice noise | bare |
| `MaxPathSlew` 0.005 | ExhaustNetwork.cs 237 | exhaust path change rate | bare |
| bay crossover 400 to 4,000 Hz, slew 0.05 s, half length 0.5 m, gap 0.1 m | BayRadiation.cs 31 to 39 | what the bay leaks | bare |
| `CarRadiatorFan` ReferenceDb 64, SelfNoiseDb 70, seven blades, 0.36 m, 2,700 rpm | Vehicles.cs 499 to 505 | the cooling fan | carried down from a published figure by a stated scaling |
| per preset `CombustionKnock`, `ValvetrainLevel`, `AccessoryWhineLevel`, `AccessoryWhineOrder` (default 0.15 and 16.8), `BlowerWhineLevel`, `TurboWhistleLevel`, `FlowNoiseLevel` | Engines.cs `MechanicalSpec` 325 and each preset | per-engine level of each part | bare, set by ear; the only per-engine freedom in the block |

Sourced, not bare: `StructureAttenuationAt1kHzDb` -104.4 (1284, Stoffels); the accessory efficiency curve (748, Perreault and Caliskan); the bore-mode frequencies (1157 to 1160, Bessel roots); the starter's gearing and engagement (physical).

## The published trend

All figures are from free sources only. Where a paper was seen as a snippet and not read in full it is marked.

| Source | What it says | Used as |
|---|---|---|
| Austen and Priede, 1959 (snippet) | engine noise grows as speed cubed, 30 log N; load has little effect | petrol and diesel rpm slope 9 dB per doubling |
| Anderton (snippet, via Priede-style summary in docs/ENGINE_MECHANICAL_SOURCES.md) | 50 log N + 30 log B for the whole engine above the knee; 40 log N for valves, slap, gears and chain | 12 dB per doubling for mechanical parts |
| Challen (snippet) | diesels 25 to 35 dBA per decade of rpm | 7.5 to 10.5 dB per doubling |
| RWTUV table 6.7 (read in full, docs/SOUND_FROM_PHYSICS.md) | 1.4 to 2 L petrol car: 33 and 25 dB per decade of rpm; load adds 8 dB at idle and 0.6 dB at rated | the whole-engine target: 7.5 to 10 per doubling; load span 8 dB at idle and under 1 dB at rated |
| Dolatabadi 2015 (read in full) | piston slap 3 dB louder from 3,500 to 4,250 rpm | about 10 dB per doubling for slap |
| Guo 2015 | piston slap 6 dB louder from 30 to 75 % load | slap is a little load dependent |

Compared with the model:

| Quantity | Published | Model block, A | Model block, unweighted | Model whole |
|---|---|---|---|---|
| dB per doubling of rpm, no load | 7.5 to 10 | 4.5 to 5.0 | 4.7 to 6.0 | 5.2 to 8.5 A |
| dB per doubling of rpm, full load | 7.5 to 10 | 5.1 to 5.8 | 1.0 to 1.3 | -0.5 to 8.5 A |
| load, idle (1,000 rpm) | about 8 | 0.5 to 1.3 | 19.7 to 23.1 | 8.6 to 16.5 A at the card |
| load, rated rpm | about 0.6 | 1.3 to 2.2 | 11.2 to 13.5 | 3.0 to 16.1 A at the card |

The diesel presets are close to the published diesel trend at the block: diesel_i4 block A grows 69.8 to 88.4 dB from 1,000 to 4,000 rpm at no load (9.3 per doubling, published 7.5 to 10.5) and 83.4 to 102.2 at full load (9.4). Its load span at 2,000 rpm is 18 dB, which a diesel with a measured knock-dominated source can have; no free figure for diesel load span was found in full.

The model has the right trend for diesels, the wrong shape for petrol: petrol has a rpm-driven mechanical floor (valvetrain, slap, gears, chain, accessories) that grows 10 to 12 dB per doubling and does not depend on load, plus a combustion part that matters at idle and is small against the floor at speed. The model's petrol floor grows 4.5 to 5 dB per doubling and the combustion part dominates by 20 dB at full load.

## Parts a real engine has that the model lacks

Growth with rpm or load is the expectation from the mechanism and the published slopes above. "No free figure" means the free routes in "Not done" found no number.

| Part | Mechanism | Driver | Free figure | Should grow with |
|---|---|---|---|---|
| piston slap, inertia and side thrust | the piston changes side at top and bottom dead centre; side thrust is the gas force times the con-rod angle plus the reciprocating inertia times the same angle, across the skirt clearance | inertia plus gas; at idle and no load, inertia alone, so it is there at idle | Dolatabadi: +3 dB 3,500 to 4,250 rpm; Guo: +6 dB 30 to 75 % load | rpm strongly (about 10 dB per doubling), load a little |
| main and rod bearings | oil film knock at the crank's torque reversals, and hydrodynamic whine | gas and inertia load on the journals | no free figure | rpm, a little load |
| timing chain or belt | chain links engage the sprocket at a polygon frequency; a belt is quieter | crank speed times teeth | Anderton lumps it under 40 log N; no separate free figure | rpm, not load |
| accessory belt and pulleys | belt rib engagement and slip chirp; ribs per pulley | accessory speed | no free figure | rpm, load (alternator or AC on) |
| alternator whine and fan | electromagnetic whine at poles times speed, plus the cooling fan | accessory speed | the model has the whine (`whine`); the fan is not modelled | rpm, field load |
| power steering pump | vane or gear pump whine, higher when steering | accessory speed, steering pressure | no free figure | rpm, pressure |
| AC compressor cycling | a clutch click and a pump load on the crank every few seconds | switched | no free figure | on and off, rpm |
| fuel injectors and fuel pump | a tick at each injection in a direct-injection engine (high rail pressure); in-tank pump whine | injection rate, rpm | no free figure | rpm, load for the injection duration |
| electric cooling fan | a blade-pass tone; in the model it exists as `CarRadiatorFan` | a relay, not the crank | the model's own figures at Vehicles.cs 499 | off at speed in air, on in traffic |
| engine rocking on the mounts | the torque reaction rocks the engine on its mounts at a few Hz, so the body shakes the cabin and the block's low band modulates | crank torque against mount stiffness | no free figure | load, firing order |
| panels radiating | the oil pan, valve cover and intake manifold ring as plates, with radiation efficiency rising with frequency | block vibration | Narayan's textbook radiation efficiency, already the ACCEL chain's basis | follows the block's vibration |

## Other engines

All of these are `EngineSynth` with a different preset; none has its own block, so every change to the block above changes all of them.

- Motorcycles and the sport bike: `sportbike` and the V-twin and single presets (Engines.cs 2085 to 2146), built in the same synth with `EngineBayLeakage` 1. Probe, sportbike base, A: block 75.9 at 2,000, 79.9 at 4,000, 88.4 at 8,000 rpm at no load, 4.0 dB per doubling from 2,000 to 4,000 rpm and 8.5 from 4,000 to 8,000, and the valves are the block (75.9, 79.9, 88.1). No bay, so the block reaches the listener unshielded.
- Mowers and small machines: `SmallMachineSynth` (Core/Yard/SmallMachineSynth.cs 14, 80, 118) builds `EngineSynth` with a governor; the presets `mower_single` and `mower_twin`. They have the same block and the same missing parts, and are the quietest users of the block gain.
- Buses and trucks: `diesel_bus`, `diesel_truck`, `diesel_cummins` and the rest (Engines.cs), built by the vehicle in Vehicles.cs with a `FanClutchSpec` and `EngineBayLeakage` 0.8. Probe, school_bus base: block A 75.9 / 83.5 at no load 1,000 / 2,000 rpm and 88.4 / 102.3 at full load; knock (the diesel's combustion part) is the block at every state; the valves are within 3 dB of it at idle and 30 dB under it at full load.
- Diesels: knock dominates the block at every rpm and load (diesel_i4 at 2,000 rpm: knock 78 dB at no load, 97 at full load, valves 72), so the diesel block is entirely combustion driven; the petrol cure is not the diesel's. `overRated` does not apply.
- Piston aircraft: `aero_flat4` in the preset table, built through `AircraftSynth` (Core/Aircraft/AircraftSynth.cs), which I read only to its construction lines.
- Locomotives: `ge_7fdl16` and `emd_645e3` through `TrainSynth` (Core/Rail/TrainSynth.cs 62, 161); blower whine is on for the EMD 645.

## Ranked: what most likely is the idle's missing body and the load overshoot

1. The block has no rpm-driven, load-independent mechanical floor of the size a real engine has. At idle the model's block is the valves and thud at 58 to 68 dB; the Volpe card needs body at 125 Hz that no part supplies, and `LAB_INERTIA` as built does not reach the block (0 to 1 dB). A floor with a 40 log N law (Anderton) built from inertia side thrust (piston slap, at no load) would give the low-band level at idle and carry the rpm growth. Slap is the first candidate because it is already built and lab-only.
2. The load overshoot is `thud` alone: 5.0e-8f (line 1181) sets 84 to 91 dB at full load, and it grows 17 to 21 dB with load against 0.6 to 8 dB for a real petrol engine. Combustion pressure is the right driver for the load part but the share is far too large against the floor in item 1. The floor must be raised and the combustion share cut together.
3. The valves' weak rpm law (4.4 to 4.9 dB per doubling) holds the whole block's rpm slope below the published 7.5 to 10; `LAB_IMPACT` puts it at 9.1 to 9.6 and is the cheapest correction of the slope. It overshoots the idle by 2 dB, so it would need its anchor adjusted.
4. Bearings, chain or belt, and accessories supply the same rpm floor with no load dependence, none modelled; each has no free figure, so they would have to be set by sharing the Anderton figure, not sourced separately.
5. Engine rocking on the mounts supplies low-frequency body at idle when firing is uneven; the model has no mount or body motion in the block. Highest effect on the cabin and the first few metres, and not on the whole-engine far field.

## Not done and free routes tried

- Not added: a `--load-sweep parts` mode. No committed instrument gives per-part taps at full load or at several rpm; the scratch probe (not committed) did. Another agent is editing OpenFPS.AudioLab.
- Not read line by line: `ExhaustRadiation.cs`, `Waveguide.cs`, `CabinPaths.cs`, `EngineSynth.Detail.cs`, and the internals of `SmallMachineSynth`, `AircraftSynth` and `TrainSynth`. The exhaust row is summarised from docs/EXHAUST_CARDS.md sections 16 to 22.
- Not measured: a blower on a car preset, slap in the base engine (it is lab-only), the lever full-load rows at the fixed rpm keys, and the other engines beyond the five probes above (diesel_i4, school_bus, sportbike as checks).
- The school_bus row at 3,978 rpm is an overrun (negative torque, knock zero); ignore it.
- Anderton, Priede, Challen, Austen and Priede, Waters and Priede, Lalor, Grover and Priede were seen as snippets only (docs/ENGINE_MECHANICAL_SOURCES.md line 15). Free routes tried for them: the IOA proceedings PDFs (404 by WebFetch and by curl), the SCOPE host (did not resolve), the Cambridge repository copy of Stoffels (too large for WebFetch), and search snippets. Free routes for the rest are open: author copies and university repositories on the web, Google Scholar "all versions", and CORE, which have not all been tried. Nothing in this ledger needs the paywalled papers except the exact Anderton exponents, and those are quoted from the snippets.
- Free figures for bearings, chain, belts, power steering, AC cycling, injectors and mount rocking were not found; those rows say so.
