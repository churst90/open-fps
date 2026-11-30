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

1. Does the flame-law branch wait for stage 5, or merge earlier with the flame law off? Recommended: wait; nothing on
   it changes the game with its levers off, but the mass-balance fix stalls four race presets.
2. How close must a preset's power come to its published figure once torque is a check, not a target? Recommended:
   within 10 %, and a preset that misses says which part is wrong.
3. Should the virtual dyno run in the game when a part changes, or only in the lab, with its maps stored with the
   preset? Recommended: in the game, off the placement thread, so the shop works.
4. Which shop tools first, once stage 5 is done? Recommended: the vacuum gauge and the timing light, because they read
   what stages 4 and 5 make.

## Results

None yet. Each stage adds its section here.
