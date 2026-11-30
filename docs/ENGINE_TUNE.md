# The engine as a tune

A plan to make each engine's fuel, air and spark follow from its parts, as a real engine's calibration does, so that
changing a part changes the sound for the right reason. Written 2026-11-30 at Cody's request, on the flame-law branch
(`reversion-fresh-air`, 70540b1e), after the flame law could not idle the i6.

## Why

The flame law (docs/EXHAUST_CARDS.md, the burn length from the flame's own speed) made the engines sound better to Cody
but left them idling on the edge of misfire: the i6 "keeps restarting". The cause is not the flame law. The model makes
2.4 to 3.4 times the Wisconsin Intek's measured indicated work per gram of trapped charge at light load, so an idling
engine needs too little air, pulls the manifold down to 0.15 bar, carries a 40 % residual and misfires.

That excess is hidden by a fitted number. `CalibrateHeat` scales each engine's heat release until the closed cycle makes
the preset's published peak torque at its peak-torque rpm. On the i6 the scale is 1.14, which is 105 % of the fuel's
heating value: more energy than the fuel holds. A fitted number that makes full load right moves the error to light
load, and light load is where an idle lives.

Cody's question (2026-11-30): is every engine tuned with its own figures, so we chase a number that differs for every
engine? The answer this plan rests on: the laws are the same for every engine and only the parts differ. Where a
number is fitted per engine instead of derived from its parts, the sound cannot follow a part change, and that is
also what stands in the way of the mechanic's shop Cody wants.

## What each engine has now

The parts, all declared per preset in `OpenFPS.Sound/Engines.cs` with `[Tunable]` ranges and descriptions (63 of them),
which the schema editor already exposes:
- Bore, stroke, rod ratio, compression ratio, cylinder count and layout, strokes per cycle.
- Cams: duration, lift, ramp share, lobe centre; valves per cylinder, diameter, port flow coefficient.
- Intake: runner length and diameter, plenum volume, throttle bore, airbox volume, snorkel, airbox absorption.
- Exhaust: primaries (length, spread, diameter), collector, crossover kind, balance tube, mid pipe, muffler kind and its
  chambers, packing and resonator, tailpipe, wall loss.
- Inertia, cranking speed, alternator, idle speed, redline.

The numbers that are set or fitted per engine instead of following from the parts:
- The heat scale (`CalibrateHeat`), fitted to peak torque. The one that hides the light-load error.
- Friction torque and its rise per 1000 rpm. The EPA Chevrolet 2.5 L motored friction is 0.88 to 2.5 bar from 1000
  to 5000 rpm; the economy preset is 1.2 to 1.5 times that (docs/SOUND_FROM_PHYSICS.md, stage 3d).
- The spark table, written for the old burn rule. Under the flame law the idle's half-burn point lands 47 to 92
  degrees after top dead centre, where a real calibration puts it near 8 to 10.
- Idle control gain, idle roughness, idle manifold pressure (`IdleMapBar`), cycle-to-cycle variation, exhaust gas
  temperatures at idle, full load and valve opening, turbo lag and idle shaft speed, peak boost.
- The flame constant, measured on two chambers (the Intek and the Chrysler), not yet per chamber kind.

What a real engine has that the model lacks: a fuel system with its own behaviour (a carburettor's metering,
accelerator pump, power valve and choke; port or direct injection), a mixture that is anything but stoichiometric,
an ignition with its own advance law (a distributor's weights and vacuum can), an air filter's pressure drop, a
compressor map for a supercharger or turbo, a knock limit, and faults on one cylinder.

## The data in hand

- EPA NVFEL engine maps and benchmark test data, public domain: Mazda 2.0 L SkyActiv, Mazda 2.5 L, Toyota A25A-FKS,
  Honda 1.5 L turbo, Ford 1.6 L EcoBoost, BMW N57 diesel, Chevrolet 2.5 L with a motored-friction sheet. Fuel flow,
  BMEP, efficiency, spark, MAP, lambda, cam phase over speed and load, idle included. The downloads sit in a
  worktree's `research_notes/Sound from physics/dl/` (gitignored; never committed). Stage 3d of
  docs/SOUND_FROM_PHYSICS.md compared the model with them on main.
- The Wisconsin Intek single (B. P. Albert's thesis, 2004): 50 cases at fixed spark with measured pressures, CA50 and
  residual; and the Chrysler chamber thesis used for the flame constant.
- Two real cam cards (docs/EXHAUST_CARDS.md section 28).

## The data still wanted, all free

- Idle vacuum: shop manuals for stock engines (about 17 to 21 inHg), and cam makers' catalogues for the vacuum their
  cams leave at idle (often 10 to 12 inHg for a big cam). The direct test of an idle.
- A friction law from the parts: the Patton, Nitschke and Heywood correlation (bearings, rings, valvetrain, pumps,
  from bore, stroke, valve count and journal sizes), as quoted in open theses.
- MBT spark and knock limits against load: the EPA sheets log spark; open theses give knock-limited spark.
- Combustion efficiency against mixture (the share of fuel that burns): open theses quoting Heywood's chart.
- Carburettor metering (venturi and jet flow laws, accelerator pump, power valve), distributor advance curves
  (factory specifications in service manuals), and published supercharger and turbo compressor maps.
- Cody's rule stands: nothing bought. A figure that cannot be found in an open source is said to be missing.

## The design

One engine, every regime, three steps, each a law:
1. Air from breathing. The cams, valves, runners, throttle, filter and compressor decide the trapped charge and its
   residual. This exists, apart from the filter and the compressor map.
2. Fuel from the fuel system. An injector meters to a target mixture; a carburettor meters from the air's flow through
   its venturi. The heat released is the fuel's heating value times the share that burns. No fitted scale.
3. Spark from the ignition. Advance for best torque (the half-burn point near 8 to 10 degrees after top dead centre),
   pulled back where the end gas would knock; or a distributor's mechanical and vacuum curves.

A real engine's computer is calibrated on a dyno by a procedure: spark swept to best torque or to knock, fuel to a
target mixture per regime, idle air to hold the idle speed. The model can run the same procedure on a virtual dyno
when an engine is built or a part is changed, and play on the maps it made. Full-load torque then stops being a target
and becomes a check: the preset's published power and torque must come out within a stated margin, from parts alone.

The procedure is physics, not fitting, but it cannot fix a wrong model. Tuning only after the energy accounts add up
is the order that keeps it honest.

Nothing heavy runs where sounds are placed: the dyno runs when the engine is built or changed, off the placement
thread (`PlacementThread`, `VoiceBuilds`), and its maps are cached per engine and part set.

## Stages

Each stage is behind a lab lever until Cody has heard it, measures before and after, and changes no approved sound
until a stage says so.

1. **The energy ledger.** Measurement and lab code only. A lab mode that splits each cycle's fuel energy into work,
   wall heat, exhaust enthalpy, pumping, friction and unburned fuel, at idle, no load, BMEP 1, 2, 4 and full load,
   for the stock presets, with the flame law on and off, and the same grid read from the EPA maps (fuel per cycle,
   MAP, spark, efficiency). Find the term that makes the model's light-load work per charge too high, and say what
   heat scale each engine would need if that term were right. No sound changes.
2. **Friction from the parts.** The correlation from bore, stroke, valve count and bearings, checked against the
   EPA Chevrolet motored-friction sheet. A lab lever.
3. **Heat from the fuel.** Replace the fitted heat scale with heating value times combustion efficiency, after the
   ledger's missing term is in. Full-load torque becomes a check against the published figure. A lab lever.
4. **The virtual dyno.** Spark to best torque within a knock limit, mixture to target per regime, idle air to hold the
   idle; maps cached per engine. The spark tables in `Engines.cs` go.
5. **Idle against the world.** Every preset's idle vacuum against shop manuals and cam catalogues, the flame law on,
   every preset idling steadily (the i6 included). This is when the flame-law branch merges. Renders for Cody.
6. **Fuel systems.** Carburettor (venturi metering, idle circuit, accelerator pump, power valve, choke), port and
   direct injection. The muscle cars get carburettors.
7. **Ignition.** Distributor (centrifugal and vacuum advance, points), coil-on-plug computer control.
8. **Induction.** Air filter and airbox pressure drop; supercharger (Roots, screw, centrifugal) and turbo by
   compressor map instead of a peak boost.
9. **Faults.** A dead plug, a weak coil, a vacuum leak, an exhaust leak, a worn lobe, a blocked catalyst, a lean or
   rich mixture, each on one cylinder or the whole engine, from the same laws.
10. **The F1 engine.** Cody, 2026-11-30: it still needs a lot of work. Taken again once stages 1 to 5 hold, with its
    own published figures.

Stages 1 and 2 may run beside each other (the ledger is lab code, friction a new rule in `EngineSynth`, different
methods). Stage 3 needs both. Stages 6 to 9 need 4 and may run beside each other one part at a time.

## The mechanic's shop

Cody, 2026-11-30: "as I tweak different things about an engine it will change the sound", and "turn as much of the
research into tangible gameplay in whatever way we can, preserving that idea of realism". The shop belongs to the
living world (docs/LIVING_WORLD.md) and is designed with Cody before anything is built. What the stages make possible:
- Part swaps with real trade-offs: a bigger cam gives top end, a lumpy idle, low vacuum and weak power brakes; headers,
  intake, carburettor size, gearing, a supercharger.
- Tools that speak a number: vacuum gauge, timing light, compression tester per cylinder, a dyno pull read as power
  and torque, a mixture meter.
- A mechanic's stethoscope: an ear on the block, the intake or one exhaust outlet, which the model keeps as separate
  sources already.
- Adjustments: base timing, idle screw, jets, mixture.
- Faults to find by ear: the vacuum leak's hiss and high idle, the dead cylinder's miss.
- Engine reports: one written card per engine, its parts, its numbers and their sources, which is also the shop's
  spec sheet. The cards come out of the stages as they are done.

The parts already live in `[Tunable]` fields with labels, ranges and plain descriptions, and the schema editor reads
them, so the shop starts from an interface that works with a screen reader.

## Decisions for Cody

Cody took all four recommendations on 2026-11-30, after reading the stage 1 results: the flame-law branch waits for
stage 5; power within 10 % of the published figure; the dyno in the game, off the placement thread; the vacuum gauge
and the timing light first.

1. Does the flame-law branch wait for stage 5, or merge earlier with the flame law off? Recommended: wait; nothing on
   it changes the game with its levers off, but the mass-balance fix stalls four race presets.
2. How close must a preset's power come to its published figure once torque is a check, not a target? Recommended:
   within 10 %, and a preset that misses says which part is wrong.
3. Should the virtual dyno run in the game when a part changes, or only in the lab, with its maps stored with the
   preset? Recommended: in the game, off the placement thread, so the shop works.
4. Which shop tools first, once stage 5 is done? Recommended: the vacuum gauge and the timing light, because they read
   what stages 4 and 5 make.

## Results

### Stage 1: the energy ledger

Measured on `engine-tune-1` at `4e9b0b92`, 30 November 2026. This stage is lab code and read-only figures only:
no sound, stream, render, replay or wire change.

#### The instrument and how to run it

The lab mode is `--load-sweep <presets> ledger`, kept separate from `grid` because the energy split needs a wide
header and a per-cycle tap set that would swamp the map table. It prints, for one cylinder-cycle at each grid point:
trapped fresh mass, trapped fuel, residual share, MAP, spark, CA50, burn length, the heat scale and its share of the
heating value; fuel energy; gross indicated work; pumping; the three friction parts; wall heat; net exhaust and intake
enthalpy; the gas left at exhaust opening (EVO) minus the gas at intake closing (IVC); unburned fuel; the temperature
clamp; the closure; and the lever flags. The closure is

`heat - gross - pump - wall - exhaust - intake - clamp`.

`OpenFPS.Sound` gained only read-only figures and taps: `EngineSynth.HeatScaleInUse`,
`EngineSynth.ClosedCycleChargeKg`, and `EngineTaps.EvoJ`, `IvcJ`, `WallJ`, `HoutE`, `HinE`, `HoutI`, `HinI` and
`ClampJ`. Nothing the engine computes changed.

Build and run:

```
tools/build-local.sh ~/.cache/openfps-build/engine-tune-1 OpenFPS.AudioLab
cd ~/.cache/openfps-build/engine-tune-1/bin/OpenFPS.AudioLab/debug
TMPDIR=~/.cache/openfps-build/engine-tune-1/tmp taskset -c 0-5 \
  dotnet OpenFPS.AudioLab.dll --load-sweep i4_economy i4_midsize v6 i6 ledger sec=1 win=0.5
```

The same with `LAB_WALL=1`, and with `LAB_WALL=1 LAB_FLAME=1 LAB_FLAMEK=7.48 LAB_FLAMEE=0.3`. The Intek cases used
`LAB_SPARKFIX=19` because the thesis held spark at 19 degrees before top dead centre; the model's own spark at those
points is 20 to 24 degrees before top dead centre. The Intek's aircard matches each measured fresh charge where the
throttle scan can; at some points the model traps 12 to 30 per cent more fresh charge than the measured case, and the
per-gram figures are used so the comparison does not depend on the total.

The ledger closes within 5 per cent of the fuel's energy at the points used for the conclusions. The one term that
did not close was the cylinder's temperature clamp at 3200 K: without a tap for it, the i6 at 4076 rpm and full load
closed to 17.8 per cent, and the clamp was 15.1 per cent of the fuel. With `clampJ` printed and subtracted, the
selected points close within 5 per cent, most within 3, except the flame law's high-residual points, where it misfires
or the burn does not finish and the scheduled heat is not the released heat (the Intek at idle and BMEP 2, the i6 at
idle). A
3-second settle on the Intek wall case at 1600 rpm closed to -3.1 per cent at BMEP 2 and 1.2 per cent at full load;
the 1-second grid's -8.9 per cent at BMEP 2 was the short window. Those unstable points are shown with the tables and
are not used for the term.

#### The EPA grid

The script is `~/.cache/openfps-build/engine-tune-1/epa_grid.py`, outside the repository. It reads the xlsx files as
zip archives with Python's `zipfile` and `xml.etree`, takes sheet 2 (`Steady State`) of each test-data file, skips the
Mazda 2.5's cylinder-deactivation rows, and picks the nearest steady point to each model grid point. Fuel is per
cycle per litre; brake efficiency comes from the sheet's BTE or from BSFC; lambda is the sheet's value, or air/fuel
for the Chevrolet, whose sheet has no spark or lambda column. Displacements are 1.998 L (Mazda 2.0), 2.488 L (Mazda
2.5), 2.487 L (Toyota A25A) and 2.457 L (Chevrolet 2.5); lower heating values are 43.0 MJ/kg except the Chevrolet's
41.047 MJ/kg from its sheet. The Chevrolet has no idle row below 1000 rpm, so its row is the nearest steady point.

**Table 5. EPA steady-state grid, naturally aspirated petrols (brake work).**

| engine | target | rpm | BMEP bar | fuel mg/L/cyc | BTE % | MAP kPa | spark deg BTDC | lambda | work J/g |
|---|---|---|---|---|---|---|---|---|---|
| mazda20 | idle | 767 | 0.23 | 11.1 | 4.9 | 28.5 | 13.7 | 1.00 | 165 |
| mazda20 | 1000/1 | 998 | 1.25 | 14.5 | 20.1 | 40.8 | 34.7 | 1.01 | 632 |
| mazda20 | 1500/2 | 1497 | 1.87 | 17.0 | 25.7 | 43.4 | 44.8 | 1.00 | 729 |
| mazda20 | 2000/4 | 1996 | 3.77 | 25.7 | 34.2 | 78.6 | 42.3 | 1.00 | 918 |
| mazda20 | 3000/8 | 2995 | 7.50 | 47.6 | 36.7 | 84.2 | 21.9 | 1.00 | 980 |
| mazda20 | 4000/8 | 3995 | 7.55 | 49.8 | 35.3 | 71.8 | 22.1 | 1.00 | 958 |
| mazda25 | idle | 700 | -0.06 | 12.1 |  | 25.6 | -1.9 | 1.09 | -29 |
| mazda25 | 1000/1 | 998 | 0.74 | 12.1 | 14.3 | 28.7 | 28.2 | 0.99 | 394 |
| mazda25 | 1500/2 | 1497 | 1.97 | 18.3 | 25.1 | 48.5 | 36.3 | 0.99 | 691 |
| mazda25 | 2000/4 | 1997 | 4.20 | 29.6 | 33.1 | 78.2 | 52.1 | 0.99 | 910 |
| mazda25 | 3000/8 | 2994 | 8.16 | 51.6 | 37.0 | 86.5 | 16.7 | 0.99 | 1017 |
| mazda25 | 4000/8 | 3994 | 7.77 | 51.6 | 35.2 | 65.9 | 16.4 | 0.99 | 968 |
| toyota | idle | 807 | 0.06 | 9.3 | 1.4 | 22.1 | 7.0 | 1.02 | 37 |
| toyota | 1000/1 | 1003 | 0.85 | 11.9 | 16.7 | 31.4 | 32.4 | 1.02 | 447 |
| toyota | 1500/2 | 1499 | 1.61 | 15.3 | 24.7 | 44.8 | 28.1 | 1.01 | 666 |
| toyota | 2000/4 | 2017 | 4.29 | 28.7 | 35.0 | 74.6 | 27.1 | 1.00 | 953 |
| toyota | 3000/8 | 2995 | 8.09 | 49.0 | 38.7 | 95.3 | 18.6 | 1.00 | 1051 |
| toyota | 4000/8 | 3571 | 8.12 | 49.9 | 38.2 | 90.8 | 17.8 | 1.00 | 1038 |
| chevy | idle | 1000 | 1.45 | 18.2 | 19.3 | 38.5 |  | 0.93 | 540 |
| chevy | 1000/2 | 1000 | 1.98 | 21.8 | 22.1 | 43.6 |  | 0.92 | 622 |
| chevy | 1500/2 | 1500 | 1.97 | 17.5 | 27.5 | 42.6 |  | 0.93 | 770 |
| chevy | 2000/4 | 2000 | 4.03 | 29.9 | 32.8 | 77.6 |  | 0.94 | 907 |
| chevy | 3000/8 | 3000 | 8.09 | 54.1 | 36.4 | 97.2 |  | 0.94 | 1007 |
| chevy | 4000/8 | 4000 | 7.92 | 56.7 | 34.0 | 90.9 |  | 0.93 | 955 |

The EPA figures are brake work; the Intek's are indicated. The model's brake efficiency is on these maps at part
load (stage 3d), but its indicated work per gram is high; friction and pumping hide the difference at the brake. The
EPA grid therefore checks the model's *brake* behaviour and the idle manifold pressure, not the indicated work that
the Intek tests.

#### The model ledger

**Table 1. Model at idle (zero brake torque).**

| preset | levers | rpm | BMEP | MAP kPa | fresh mg | residual | IMEPg J/g | net J/g | gross/heat | scale | LHV % | wall/fuel | clamp/fuel |
|---|---|---|---|---|---|---|---|---|---|---|---|---|---|
| i4_economy | off | 750 | -0.08 | 16.7 | 60.7 | 15.4 | 1257 | 723 | 0.458 | 1.03 | 95 | 0.000 | 0.000 |
| i4_economy | wall on | 750 | -0.06 | 18.2 | 66.2 | 16.7 | 1154 | 672 | 0.357 | 1.23 | 113 | 0.350 | 0.000 |
| i4_economy | wall+flame | 749 | -0.14 | 18.9 | 71.5 | 14.0 | 1101 | 631 | 0.345 | 1.23 | 113 | 0.318 | 0.000 |
| i4_midsize | off | 749 | -0.06 | 14.5 | 82.8 | 17.8 | 1240 | 568 | 0.463 | 0.99 | 91 | 0.000 | 0.000 |
| i4_midsize | wall on | 749 | -0.06 | 15.5 | 89.5 | 18.6 | 1146 | 524 | 0.376 | 1.15 | 106 | 0.293 | 0.000 |
| i4_midsize | wall+flame | 749 | -0.04 | 16.1 | 96.6 | 16.1 | 1069 | 498 | 0.357 | 1.15 | 106 | 0.258 | -0.000 |
| v6 | off | 679 | -0.12 | 18.0 | 85.0 | 22.5 | 1301 | 738 | 0.443 | 1.12 | 103 | 0.000 | -0.000 |
| v6 | wall on | 679 | -0.16 | 19.4 | 88.8 | 23.6 | 1209 | 679 | 0.356 | 1.31 | 121 | 0.316 | -0.000 |
| v6 | wall+flame | 679 | -0.43 | 18.4 | 85.5 | 23.0 | 1082 | 524 | 0.322 | 1.31 | 121 | 0.261 | -0.000 |
| i6 | off | 699 | -0.10 | 23.0 | 78.7 | 31.3 | 1158 | 677 | 0.388 | 1.14 | 104 | 0.000 | -0.000 |
| i6 | wall on | 700 | -0.08 | 23.8 | 82.3 | 31.0 | 1114 | 660 | 0.331 | 1.33 | 123 | 0.257 | 0.000 |
| i6 | wall+flame | 699 | -0.97 | 20.0 | 64.7 | 35.6 | 835 | 189 | 0.242 | 1.33 | 123 | 0.191 | 0.000 |
| v8_mild | off | 701 | -0.21 | 22.7 | 114.6 | 23.6 | 1136 | 703 | 0.443 | 0.98 | 91 | 0.000 | -0.000 |
| v8_mild | wall on | 701 | -0.25 | 23.2 | 115.8 | 24.2 | 1100 | 674 | 0.368 | 1.20 | 110 | 0.245 | 0.000 |
| v8_mild | wall+flame | 700 | -0.11 | 24.4 | 125.4 | 22.5 | 1035 | 663 | 0.332 | 1.20 | 110 | 0.228 | -0.000 |
| pickup_v8 | off | 600 | -0.65 | 24.0 | 100.9 | 37.1 | 886 | 374 | 0.409 | 1.02 | 94 | 0.000 | -0.000 |
| pickup_v8 | wall on | 600 | -0.65 | 24.3 | 102.2 | 36.9 | 868 | 364 | 0.351 | 1.20 | 110 | 0.159 | -0.000 |
| pickup_v8 | wall+flame | 599 | -0.89 | 24.5 | 101.3 | 37.7 | 720 | 212 | 0.232 | 1.20 | 110 | 0.154 | 0.000 |
| boxer4 | off | 701 | -0.05 | 17.5 | 95.9 | 20.7 | 1251 | 728 | 0.429 | 1.11 | 102 | 0.000 | 0.000 |
| boxer4 | wall on | 699 | -0.21 | 17.7 | 93.9 | 23.1 | 1188 | 643 | 0.354 | 1.30 | 120 | 0.300 | -0.000 |
| boxer4 | wall+flame | 699 | -0.17 | 18.9 | 103.3 | 20.0 | 1096 | 609 | 0.325 | 1.30 | 120 | 0.263 | -0.000 |
| intek_zero | off | 1598 | -0.84 | 33.9 | 12.8 | 39.3 | 1422 | 445 | 0.404 | 1.60 | 147 | 0.000 | -0.000 |
| intek_zero | wall on | 1598 | -0.83 | 37.3 | 13.9 | 37.9 | 1295 | 410 | 0.323 | 1.60 | 147 | 0.167 | -0.000 |
| intek_zero | wall+flame | 1595 | -1.59 | 36.7 | 12.6 | 48.0 | 452 | -587 | 0.178 | 1.60 | 147 | 0.059 | 0.241 |

**Table 2. Model at BMEP 2 (about 1500-2000 rpm).**

| preset | levers | rpm | BMEP | MAP kPa | fresh mg | residual | IMEPg J/g | net J/g | gross/heat | scale | LHV % | wall/fuel | clamp/fuel |
|---|---|---|---|---|---|---|---|---|---|---|---|---|---|
| i4_economy | off | 2007 | 2.03 | 32.9 | 127.6 | 7.3 | 1352 | 1132 | 0.498 | 1.03 | 95 | 0.000 | -0.000 |
| i4_economy | wall on | 2007 | 1.95 | 33.7 | 131.9 | 7.8 | 1281 | 1070 | 0.404 | 1.23 | 113 | 0.263 | 0.000 |
| i4_economy | wall+flame | 2007 | 1.93 | 35.2 | 142.6 | 6.3 | 1210 | 1017 | 0.380 | 1.23 | 113 | 0.177 | -0.000 |
| i4_midsize | off | 2006 | 2.42 | 35.5 | 205.1 | 7.3 | 1289 | 1069 | 0.502 | 0.99 | 91 | 0.000 | -0.000 |
| i4_midsize | wall on | 2007 | 2.44 | 36.3 | 209.4 | 7.8 | 1267 | 1052 | 0.424 | 1.15 | 106 | 0.223 | -0.000 |
| i4_midsize | wall+flame | 2008 | 3.06 | 42.6 | 257.1 | 5.9 | 1168 | 1011 | 0.392 | 1.15 | 106 | 0.150 | -0.000 |
| v6 | off | 2007 | 2.02 | 30.5 | 173.8 | 8.3 | 1468 | 1221 | 0.509 | 1.12 | 103 | 0.000 | 0.002 |
| v6 | wall on | 2007 | 1.94 | 31.3 | 179.1 | 8.7 | 1398 | 1159 | 0.414 | 1.31 | 121 | 0.271 | 0.001 |
| v6 | wall+flame | 2007 | 2.00 | 33.5 | 197.2 | 7.2 | 1281 | 1072 | 0.381 | 1.31 | 121 | 0.169 | -0.000 |
| i6 | off | 2006 | 1.96 | 31.3 | 151.5 | 10.9 | 1437 | 1187 | 0.497 | 1.14 | 104 | 0.000 | -0.000 |
| i6 | wall on | 2006 | 2.02 | 31.7 | 153.5 | 11.2 | 1436 | 1190 | 0.416 | 1.33 | 123 | 0.263 | -0.000 |
| i6 | wall+flame | 2006 | 2.05 | 34.4 | 173.7 | 9.4 | 1273 | 1062 | 0.369 | 1.33 | 123 | 0.168 | 0.000 |
| v8_mild | off | 2011 | 3.05 | 43.8 | 272.2 | 7.4 | 1301 | 1155 | 0.506 | 0.98 | 91 | 0.000 | -0.000 |
| v8_mild | wall on | 2011 | 2.66 | 41.5 | 254.4 | 8.1 | 1302 | 1140 | 0.420 | 1.20 | 110 | 0.227 | -0.000 |
| v8_mild | wall+flame | 2012 | 3.44 | 47.7 | 302.4 | 6.5 | 1246 | 1122 | 0.400 | 1.20 | 110 | 0.149 | -0.000 |
| pickup_v8 | off | 2009 | 2.69 | 39.5 | 251.6 | 9.1 | 1353 | 1165 | 0.516 | 1.02 | 94 | 0.000 | -0.000 |
| pickup_v8 | wall on | 2008 | 2.61 | 39.9 | 253.8 | 9.4 | 1321 | 1136 | 0.431 | 1.20 | 110 | 0.216 | 0.000 |
| pickup_v8 | wall+flame | 2013 | 2.89 | 43.5 | 282.4 | 7.9 | 1247 | 1088 | 0.402 | 1.20 | 110 | 0.141 | -0.000 |
| boxer4 | off | 2005 | 1.88 | 30.5 | 187.9 | 8.4 | 1425 | 1173 | 0.495 | 1.11 | 102 | 0.000 | 0.001 |
| boxer4 | wall on | 2006 | 1.95 | 31.5 | 196.4 | 8.7 | 1384 | 1147 | 0.412 | 1.30 | 120 | 0.262 | 0.001 |
| boxer4 | wall+flame | 2008 | 2.07 | 33.7 | 217.1 | 7.1 | 1246 | 1040 | 0.371 | 1.30 | 120 | 0.158 | 0.000 |
| intek_zero | off | 1613 | 1.52 | 75.6 | 48.3 | 12.9 | 1124 | 909 | 0.261 | 1.60 | 147 | 0.000 | 0.326 |
| intek_zero | wall on | 1615 | 1.91 | 78.0 | 56.3 | 12.0 | 1250 | 1039 | 0.287 | 1.60 | 147 | 0.318 | 0.189 |
| intek_zero | wall+flame | 1614 | 2.23 | 80.1 | 58.8 | 9.8 | 1088 | 940 | 0.255 | 1.60 | 147 | 0.142 | 0.047 |

**Table 3. Model at full load (grid top rpm).**

| preset | levers | rpm | BMEP | MAP kPa | fresh mg | residual | IMEPg J/g | net J/g | gross/heat | scale | LHV % | wall/fuel | clamp/fuel |
|---|---|---|---|---|---|---|---|---|---|---|---|---|---|
| i4_economy | off | 4079 | 11.89 | 100.1 | 452.8 | 3.2 | 1280 | 1242 | 0.476 | 1.03 | 95 | 0.000 | 0.061 |
| i4_economy | wall on | 4075 | 11.18 | 100.1 | 452.4 | 3.4 | 1216 | 1178 | 0.386 | 1.23 | 113 | 0.168 | 0.131 |
| i4_economy | wall+flame | 4085 | 12.41 | 100.1 | 453.4 | 2.8 | 1333 | 1294 | 0.418 | 1.23 | 113 | 0.119 | 0.000 |
| i4_midsize | off | 4074 | 11.74 | 100.1 | 680.4 | 3.6 | 1258 | 1197 | 0.489 | 0.99 | 91 | 0.000 | 0.035 |
| i4_midsize | wall on | 4076 | 11.20 | 100.1 | 679.8 | 3.9 | 1207 | 1147 | 0.405 | 1.15 | 106 | 0.148 | 0.092 |
| i4_midsize | wall+flame | 4074 | 11.79 | 100.1 | 681.7 | 3.2 | 1268 | 1205 | 0.425 | 1.15 | 106 | 0.105 | -0.000 |
| v6 | off | 4077 | 12.30 | 100.6 | 661.9 | 2.9 | 1281 | 1261 | 0.442 | 1.12 | 103 | 0.000 | 0.140 |
| v6 | wall on | 4076 | 11.55 | 100.6 | 662.4 | 3.0 | 1213 | 1192 | 0.363 | 1.31 | 121 | 0.159 | 0.207 |
| v6 | wall+flame | 4092 | 13.99 | 100.6 | 660.4 | 2.5 | 1439 | 1422 | 0.427 | 1.31 | 121 | 0.118 | 0.002 |
| i6 | off | 4076 | 11.89 | 100.7 | 569.7 | 2.3 | 1265 | 1225 | 0.431 | 1.14 | 104 | 0.000 | 0.155 |
| i6 | wall on | 4068 | 11.06 | 100.7 | 569.0 | 2.5 | 1204 | 1163 | 0.347 | 1.33 | 123 | 0.161 | 0.256 |
| i6 | wall+flame | 4089 | 14.00 | 100.7 | 570.8 | 2.0 | 1454 | 1417 | 0.423 | 1.33 | 123 | 0.122 | 0.004 |
| v8_mild | off | 3065 | 11.33 | 101.0 | 666.1 | 3.4 | 1290 | 1272 | 0.507 | 0.98 | 91 | 0.000 | 0.015 |
| v8_mild | wall on | 3061 | 10.70 | 101.0 | 666.1 | 3.6 | 1231 | 1212 | 0.395 | 1.20 | 110 | 0.186 | 0.097 |
| v8_mild | wall+flame | 3065 | 11.75 | 101.0 | 665.9 | 3.1 | 1335 | 1318 | 0.429 | 1.20 | 110 | 0.121 | 0.000 |
| pickup_v8 | off | 4086 | 11.44 | 100.2 | 732.2 | 3.1 | 1301 | 1241 | 0.494 | 1.02 | 94 | 0.000 | 0.047 |
| pickup_v8 | wall on | 4082 | 10.76 | 100.2 | 731.2 | 3.3 | 1248 | 1188 | 0.404 | 1.20 | 110 | 0.156 | 0.116 |
| pickup_v8 | wall+flame | 4091 | 11.99 | 100.2 | 733.9 | 2.7 | 1365 | 1306 | 0.438 | 1.20 | 110 | 0.102 | -0.000 |
| boxer4 | off | 4081 | 12.16 | 100.4 | 720.3 | 3.2 | 1262 | 1225 | 0.439 | 1.11 | 102 | 0.000 | 0.127 |
| boxer4 | wall on | 4076 | 11.46 | 100.4 | 720.4 | 3.4 | 1218 | 1181 | 0.358 | 1.30 | 120 | 0.152 | 0.231 |
| boxer4 | wall+flame | 4092 | 13.85 | 100.4 | 720.1 | 2.8 | 1416 | 1380 | 0.419 | 1.30 | 120 | 0.112 | 0.002 |
| intek_zero | off | 2002 | 9.35 | 100.7 | 156.7 | 5.5 | 1165 | 1146 | 0.272 | 1.60 | 147 | 0.000 | 0.501 |
| intek_zero | wall on | 1796 | 9.15 | 100.8 | 155.4 | 5.8 | 1172 | 1156 | 0.276 | 1.60 | 147 | 0.261 | 0.316 |
| intek_zero | wall+flame | 1373 | 10.44 | 101.0 | 152.0 | 5.4 | 1162 | 1153 | 0.278 | 1.60 | 147 | 0.238 | 0.149 |

The Intek wall+flame idle row is a stall or misfire (net -587 J/g, residual 0.48) and is shown but not used; the i6
wall+flame idle is also on the edge (net 189 J/g, residual 0.356). The
model's gross indicated work per gram of fresh charge is nearly flat with load, 886 to 1468 J/g at every preset,
while the Intek's measured net work is 293 to 503 J/g. The heat screen is doing most of the work: the gross/heat
ratio is 0.24 to 0.52, and the brake efficiency is lower only because friction and pumping take 20 to 60 per cent of
the fuel at light load. The residual rises at idle (0.14 to 0.48), and the heaviest idle (pickup, Intek) is on the
misfire edge.

#### The term found

The heat scale above 1 is not a fuel property. It is the reciprocal of the charge the closed-cycle calibration is run
on. `CalibrateHeat` fills the cylinder at intake closing with air at one atmosphere and 330 K and fits the scale until
that closed cycle makes the preset's published peak torque. The live engine at full load traps more fresh charge.

**Table 4. The heat scale and the charge it is fitted on.**

| preset | peak rpm | published Nm | live Nm | current scale | closed charge mg | live fresh mg | closed/live | predicted scale | scale for live target | clamp/fuel |
|---|---|---|---|---|---|---|---|---|---|---|
| i4_economy | 4079 | 150 | 150.1 | 1.03 | 420.6 | 453.3 | 0.928 | 0.956 | 1.029 | 0.058 |
| i4_midsize | 4076 | 240 | 232.6 | 0.99 | 656.4 | 680.4 | 0.965 | 0.955 | 1.021 | 0.035 |
| v6 | 4587 | 340 | 332.7 | 1.12 | 589.8 | 683.1 | 0.863 | 0.967 | 1.145 | 0.160 |
| i6 | 4281 | 300 | 284.3 | 1.14 | 515.0 | 583.7 | 0.882 | 1.006 | 1.203 | 0.151 |
| v8_mild | 3267 | 420 | 432.2 | 0.98 | 651.0 | 662.0 | 0.983 | 0.964 | 0.952 | 0.025 |
| pickup_v8 | 4088 | 450 | 485.1 | 1.02 | 665.1 | 731.3 | 0.909 | 0.928 | 0.946 | 0.049 |
| boxer4 | 4080 | 240 | 236.1 | 1.11 | 637.8 | 717.3 | 0.889 | 0.987 | 1.128 | 0.128 |
| v8_muscle | 3663 | 750 | 639.7 | 1.39 | 827.9 | 932.4 | 0.888 | 1.234 | 1.630 | 0.364 |
| v8_bigcam | 4273 | 880 | 746.7 | 1.60 | 880.6 | 1002.2 | 0.879 | 1.406 | 1.886 | 0.471 |
| intek_zero | 2637 | 7.4 | 10.8 | 1.60 | 105.3 | 146.6 | 0.718 | 1.149 | 1.096 | 0.542 |

The scale tracks the inverse charge ratio: i6 1/0.882 = 1.134 against 1.14; i4_economy 1/0.928 = 1.078 against
1.03; v6 1/0.863 = 1.159 against 1.12; boxer4 1/0.889 = 1.125 against 1.11; pickup 1/0.909 = 1.100 against 1.02;
v8_mild 1/0.983 = 1.017 against 0.98; Intek 1/0.718 = 1.393 against the 1.60 clamp (the 2409 rpm full row gave
1/0.667 = 1.50). The seven modern presets would need 0.93 to 1.01 if the calibration used the charge the engine
actually traps; the Intek would need 1.07 to 1.15. Those are at or below the fuel's heating value. The muscle
presets are the exception: the 3200 K clamp removes 36 to 47 per cent of their fuel at full load, so their live
torque is 15 per cent below published and the scale would have to be 1.63 and 1.89 to hit it, above the 1.6 clamp.
The charge term alone is not enough to make the live engine's torque; the gas-heating term must be fixed with it.

At light load the same scale is applied per kilogram of fresh charge, so the model releases more heat than the fuel
holds: 0.92 times the scale is 0.90 to 1.47 of the lower heating value across the presets (i6 105 per cent, Intek 147
per cent). That is the hidden excess. Table 6 compares the Intek's measured cases with the model at the thesis's
fixed spark 19 degrees before top dead centre.

**Table 6. The Wisconsin Intek, measured cases against the model at fixed spark 19 deg BTDC.**

| case rpm/load | measured net J/g | model net off J/g | ratio | model net wall+flame J/g | ratio | net at scale 1.10 J/g | ratio | measured residual | model residual off | model residual wall+flame | measured CA50 | model CA50 wall+flame |
|---|---|---|---|---|---|---|---|---|---|---|---|---|
| 3060/25 | 503 | 1073 | 2.13 | 1115 | 2.22 | 766 | 1.52 | 0.136 | 0.072 | 0.061 | 29.0 | 25.6 |
| 3060/10 | 415 | 1124 | 2.71 | 1022 | 2.46 | 702 | 1.69 | 0.155 | 0.082 | 0.068 | 35.5 | 27.7 |
| 1750/25 | 480 | 1122 | 2.34 | 1067 | 2.22 | 733 | 1.53 | 0.161 | 0.082 | 0.075 | 26.0 | 26.0 |
| 1750/10 | 399 | 1120 | 2.81 | 1029 | 2.58 | 707 | 1.77 | 0.208 | 0.098 | 0.088 | 34.0 | 29.4 |
| 1200/25 | 401 | 1095 | 2.73 | 1117 | 2.79 | 767 | 1.92 | 0.184 | 0.080 | 0.077 | 23.5 | 20.7 |
| 1200/10 | 293 | 1089 | 3.72 | 1107 | 3.78 | 761 | 2.60 | 0.227 | 0.098 | 0.091 | 36.5 | 25.7 |

The raw ratios are 2.13 to 3.72. Setting the scale to the charge-corrected 1.10 removes 31 per cent of the Intek's
work and leaves 1.52 to 2.60. The flame law and wall heat are already in the wall+flame column and do not close the
rest.

What each candidate does, measured:

| candidate | measurement | what it explains |
|---|---|---|
| heat released above the fuel's energy (the heat scale) | heat/fuel = 0.92 x scale = 1.47 on the Intek, 1.05 on the i6, 0.90 to 1.03 on i4_economy through boxer4, and 1.28 and 1.47 on the two muscle presets; the scale is the inverse closed/live charge ratio | the heat scale itself, and 31 per cent of the Intek's excess (1.6 to 1.10); 12 per cent on the i6 (1.14 to 1.006); 3 to 9 per cent on the other stock presets |
| no combustion inefficiency at any mixture or residual | the model's fixed 0.92 is close to the measured Intek's combustion efficiency, about 0.87 from its CO and HC (BSCO 1,176 g/kWh at 3060/10 against 347 at 3060/100, BSHC 60.2 against 14.7, Heywood Eq. 4.69); the scale, not the 0.92, is what takes the heat above 100 per cent | 5 to 15 per cent after the scale is corrected, not the 2.4 to 3.7 times |
| wall heat off by default | walls take 10 to 35 per cent of the fuel when on; turning them on changes the matched Intek's net work by -8 to +1 per cent (the high-speed high-load point is unchanged, 1,073 to 1,084; the light points fall 4 to 8 per cent, 1,089 to 1,004 at 1200/10) | 0 to 8 per cent, 4 to 8 at the light points |
| the gas's heating with temperature | the 3200 K clamp takes 2.5 to 54 per cent of the fuel at full load (i4_midsize 3.5, i4_economy 5.8, boxer4 12.8, i6 15.1, v6 16.0, Intek 50.1 at 2409 and 54.2 at 2637, v8_muscle 36.4, v8_bigcam 47.1), 0 to 33 per cent at BMEP 2 | a full-load and thermodynamic error, not the light-load excess; it makes the live torque miss published (i6 284 against 300 Nm, v8_muscle 640 against 750, v8_bigcam 747 against 880) and must be fixed before the torque check |
| crevice and blow-by absent | not modelled; open literature puts crevice and blow-by at a few per cent of the charge (Heywood) | 1 to 3 per cent |
| the trapped charge counted wrongly | the model's trapped residual is 0.061 to 0.102 against the Intek's measured 0.136 to 0.227; the zero-overlap cam carries about half the measured residual (the flame-law branch's finding) | the largest remaining light-load difference; the model's charge is 6 to 13 points cleaner, so its flame stays fast and early; not quantified to a single factor without a gas-exchange fix |
| the burn's phasing | at fixed spark 19 the model's CA50 is 9.6 to 11.9 degrees with the old burn and 20.7 to 29.4 with the flame law, against the measured 23.5 to 36.5; the flame law changes the matched net work by -5 to +4 per cent | 5 per cent or less; it is not the excess |
| anything else | friction and pumping take 20 to 60 per cent of the fuel at light load and hide the indicated excess at the brake; they do not change the indicated work | not the indicated excess |

The chain that remains after the heat scale is corrected is the model's still-high indicated efficiency: the real
Intek's usable heat is about 0.87 of its lower heating value, its trapped residual is twice the model's, and its
walls are hotter and its charge dirtier than the model's. Those terms together are the 1.5 to 2.6 times that remains.
No one of them is 2.4 times; the stage 2 and 3 fixes must add them.

#### The predicted idle

The heat scale correction is a proportional prediction: for the same friction torque the idle's fresh charge must
rise by the ratio of the old scale to the corrected one, and the manifold pressure follows the trapped fresh mass at
the same volumetric efficiency. The residual falls as the charge rises. This is not a run; the idle governor and the
volumetric efficiency would move it.

**Table 7. Predicted idle after the charge term is right.**

| preset | idle rpm | idle MAP now | idle residual now | scale now | predicted scale | predicted MAP | predicted residual | EPA idle MAP | on the misfire edge now? | after? |
|---|---|---|---|---|---|---|---|---|---|---|
| i4_economy | 750 | 16.7 | 15.4 | 1.03 | 0.956 | 18.0 | 14.3 | 25-28 | no | no |
| i4_midsize | 749 | 14.5 | 17.8 | 0.99 | 0.955 | 15.0 | 17.2 | 25-28 | no | no |
| v6 | 679 | 18.0 | 22.5 | 1.12 | 0.967 | 20.8 | 19.4 | 25-28 | no | no |
| i6 | 699 | 23.0 | 31.3 | 1.14 | 1.006 | 26.1 | 27.6 | 25-28 | yes | no |
| v8_mild | 701 | 22.7 | 23.6 | 0.98 | 0.964 | 23.1 | 23.2 | 25-28 | no | no |
| pickup_v8 | 600 | 24.0 | 37.1 | 1.02 | 0.928 | 26.4 | 33.8 | 25-28 | yes | yes |
| boxer4 | 701 | 17.5 | 20.7 | 1.11 | 0.987 | 19.7 | 18.4 | 25-28 | no | no |
| intek_zero | 1598 | 33.9 | 39.3 | 1.60 | 1.100 | 49.3 | 27.0 | 25-28 | yes | no |

The i6 is the clean case: its idle manifold pressure would rise from 23.0 to 26.1 kPa, inside the EPA's 25 to 28 kPa,
and its residual would fall from 0.313 to 0.276, below the 0.3 misfire edge. The pickup would still be on the edge
(0.371 to 0.338), and the Intek's residual would fall below it; the Intek's manifold pressure is not comparable
to a car idle. The i4s, v6, v8_mild and boxer4 stay below the EPA band, so the charge term is not their whole idle problem;
their idle manifold pressure is set by friction and pumping, which is stage 2's subject. The prediction says the
charge term alone takes the i6 off the edge; it does not say every idle is fixed.

#### What stages 2 and 3 should do first

- Stage 3 must run the heat from the live trapped charge, not from atmospheric air at intake closing. With that
  charge the scale is 0.93 to 1.01 on the modern presets and about 1.1 on the Intek, not 1.03 to 1.6. Full-load
  torque then becomes the check the plan wants, and it will miss by 5 to 15 per cent until the gas heating and the
  wall heat are right; the muscle presets miss by 15 per cent now.
- The gas's constant specific heat is the first full-load error to fix. The 3200 K clamp is a symptom: it takes 15
  per cent of the i6's fuel, 16 per cent of the v6's, and half the Intek's at full load. A real burned-gas cp at
  2500 to 3200 K is higher than the model's constant 1.16 kJ/kgK (Heywood, Internal Combustion Engine Fundamentals,
  the burned-gas property charts); the model's temperature and pressure are too high before the clamp. This is
  stage 3's heat law, not stage 2.
- The residual is the largest remaining light-load difference: the model traps half the Intek's residual at the
  zero-overlap cam, so its flame stays fast and its CA50 stays early. Stage 3's combustion efficiency alone will not
  close the 1.5 to 2.6 times that remains; the gas exchange, or the flame law's residual dependence, must be fixed
  first. The flame law itself is not the term.
- Stage 2's friction law matters for the idle manifold pressure even though it does not explain the indicated
  excess: the EPA Chevrolet motored sheet is the check. Do not tune idle with the heat scale.
- Keep the flame law behind its lever and off in the game until stage 5. The phasing term is 5 per cent or less at
  these points.

#### Judgment calls

- The temperature-clamp tap was added because the ledger could not meet the 5 per cent closure without it. It is a
  meter of the gas-heating candidate, not a change to the computation; the only code change is the tap write when a
  lab taps object is attached.
- `ledger` is a separate mode, not extra `grid` columns, so the stage 3d map table keeps its shape and the quick
  sweep stays readable.
- The Intek aircard used `LAB_SPARKFIX=19` to match the thesis's fixed spark; the model's own spark is 20 to 24
  degrees before top dead centre at those cases.
- The EPA nearest-point choice weights rpm and BMEP equally; the Mazda 2.5's cylinder-deactivation rows are
  excluded; the Chevrolet has no spark column and its lambda is derived from air and fuel; its idle row is the
  nearest steady point at 1000 rpm. The first version of the script multiplied brake efficiency by 100 twice; the
  table above is after the fix.
- The Intek's predicted scale uses 1.10, between the 1.07 and 1.15 the two full-load rows give.
- The optional muscle presets have their peak full-load rows only; the full three-grid run was not made. Their
  clamp shares and torque misses are in Table 4.
- The wall+flame points at high residual are misfires or partial burns; they are shown in the tables but not used to
  judge a term. The wall and off points, and the wall+flame aircard at the measured charges, are stable.
