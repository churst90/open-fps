# Starters, batteries and carburettors

How an engine is started and fed before injection, as parts with their own physics. Cody 2026-12-01: "the starter
sound is definitely not great, we'll need to model a real starter as each vehicle I think has a different type",
then "correctly design the carburettor, battery, starter and any other part you need, make it realistic".
Both are lab levers, off: `LabLevers.Starter` (LAB_STARTER) and `LabLevers.Carburettor` (LAB_CARB) with
`LabLevers.IdleScrew` (LAB_SCREW). Off, every engine is the one the game plays now.

## 1. The starting circuit (StarterMotor.cs, EngineSynth.Starting.cs)

The battery's open-circuit voltage behind its own resistance and the cables', driving a DC motor. Nothing sets the
cranking speed: it is where the motor's torque meets the engine's compression and friction, and the current and the
sag follow from the back-EMF.

- Motor. Each starter is described by the two bench tests a shop manual gives: no load (volts, amperes, pinion rpm)
  and lock (volts, amperes, pinion torque). The lock test gives the resistance, the no-load test the flux at light
  current and the losses. A series field's flux grows with current and saturates, I/(I + Is); a magnet's falls as the
  armature pushes back, 1 - I/Id; a compound motor's shunt coil holds its no-load flux. Two tests fit any of the three.
  Losses: all the no-load torque, half fixed and half with speed (estimated split).
- Measured starters the others are scaled from: the 2000 Chevrolet Tracker's 1.4 kW gear-reduction magnet starter
  (shop manual limits: 11 V 90 A 3000 rpm no load, 4 V 980 A 23 N m lock), and the 1954 Cadillac's Delco-Remy
  direct-drive starter (10.1 V 95 A 3500 rpm; 5.2 V 460 A 14.9 N m). A starter known only by its rating takes its
  field's reference scaled by the rating, with the pinion's speed by the drive: direct 3500 rpm, Chrysler's offset
  reduction 2200 (its manual gives 1950 to 2450), planetary 3000.
- Ratings by rule when not given: petrol 1 kW at 1.6 litres plus 0.23 kW per litre; diesel 0.6 kW per litre, at least 2
  (Pearson, Diesel Engine Starting Systems).
- Battery. Open circuit 11.9 V flat to 12.6 V full. Resistance from the cold-cranking rating (SAE J537: the current
  held 30 s at -18 C down to 7.2 V), halving from -18 to 20 C. Cold-cranking amperes by rule: petrol 350 + 70 per
  litre, diesel 220 per litre for the whole bank. Cables and contacts 1 mOhm unless given.
- The solenoid: the plunger moves, the pinion lands on the ring (the clunk 20 ms after the click), then the main
  contacts close and the motor gets the battery.
- Reduction gears: a planetary set's ring (12-tooth sun, typical) or an offset drive's 12-tooth armature gear whine at
  their mesh; a direct drive has none. The ring gear's mesh is heard at the ring's own tooth count.
- Letting go. A driver on a key lets go 0.15 s (an auditory simple reaction, 140 to 160 ms in Kosinski's review)
  after hearing the engine run faster than the starter alone can turn it. An engine computer behind a start button
  cuts the starter halfway between that speed and idle (Haltech, GEMS), or after 10 s (the top of Haltech's 0.5 to
  10 s range). The speed either one goes by is the pace over one compression: a cranking engine slows into each
  compression and runs on out of it, and its peaks pass the starter's free speed before anything has fired. Judged
  on the raw speed, the Charger's key was let go at 0.47 s and 159 rpm, before it caught.

The fitted starters:

| Engine | Starter | Source |
|---|---|---|
| 7.4 big-cam V8 | Delco-Remy direct drive, compound, 9-tooth pinion on a 166-tooth ring (18.4:1); no-load test at the middle of the manual's limits (9 V, 45 to 74 A, 4100 to 6300 rpm), the Cadillac's lock test | GM 1969 Buick chassis manual (Delco-Remy 1108392) |
| Charger 440 | Chrysler offset reduction, series field, 3.5:1, by rule | Chrysler service manual |
| Diesel truck I6 | Delco Remy 39MT: planetary, wound field, 7.3 kW; 11-tooth pinion on a 113-tooth ring; three batteries of 925 CCA and 1.5 mOhm of cable (both estimates) | Delco Remy's 39MT sheet; ISX flywheel |
| Flat-plane V8, V10, V12, W16 | Planetary, magnet field, start button, by rule | class |

Measured with the lever on (`--start-launch ... crank-only`, LAB_STARTER=1):

| Engine | Cranks at, rpm | Mean A | Inrush A | Volts at worst | Free rpm | Let go |
|---|---|---|---|---|---|---|
| v8_bigcam | 215 | 167 | 825 | 11.8 | 396 | key, 1.30 s |
| v10 | 232 | 383 | 2061 | 10.9 | 252 | button, 1.00 s |
| v12 | 235 | 299 | 1713 | 11.1 | 253 | button, 1.01 s |
| v8_flatplane | 259 | 231 | 1484 | 11.0 | 254 | button, 0.89 s |
| diesel_truck | 253 | 1322 | 3420 | 9.0 | 302 | key, 1.66 s |
| charger440 | 178 | 379 | 1570 | 10.9 | 194 | key, 1.14 s |
| w16 | 229 | 410 | 2006 | 10.9 | 252 | button, 1.01 s |

All crank inside the 150 to 300 rpm a healthy starter gives, and each catches 0.9 to 1.5 s after the key. Sources:
[Chevrolet 1970](https://www.manualslib.com/manual/819889/Chevrolet-1970.html?page=11) and the other owner's
manuals below for how a driver starts; SAE J537 for the battery.

## 2. The carburettor (Carburettor.cs, EngineSynth.Carburettor.cs)

A downdraught four-barrel and the wetted manifold under it. Each circuit is an orifice driven by its own pressure, so
fuel goes as the square root of its pressure, as the air through the venturi does.

- Size: Holley's rule, litres x 61.02 x redline x 0.85 / 3456 cfm at 1.5 inHg, unless given.
- Main jet: the booster venturi multiplies the venturi's signal two to three times (2.5 taken); the fuel lifts about
  15 mm from the bowl to the nozzle (estimate), so below that head the main jet gives nothing and above it holds its
  mixture (14.3:1). Jetted at the rated flow.
- Power valve: opens below half the idle vacuum by Holley's rule (a long cam idling at low vacuum does not open it at
  idle), closing again 0.5 inHg above (estimate); 12.5 to 13:1 open.
- Idle circuit: driven by the manifold's vacuum at the idle port, jetted at the declared idle and then set on the
  running engine to lean best idle (below); the plate's edge passes the port and transfer slot over the first
  quarter of its travel (estimate).
- Accelerator pump: 3 cc on a full stroke (Holley's "30 cc" pump), out through its nozzle in 0.2 s (estimate).
- Wall film (Aquino, SAE 810494; Hendricks and Sorenson, SAE 900616): the share landing on the walls is the plate's
  open share, and the film evaporates in 0.269 s on a warm engine. Hendricks and Sorenson identified both on a warm
  1.1 L central-injection Ford: X(a) = 1 - cos(1.0844 (a - 7 degrees)), fuel on the walls in proportion to the throat
  the plate opens, none at small angles and 0.22 at 43.5 degrees; tau the mean of the series, independent of the
  throttle. Aquino's own warm figure on the 5 L central-injection V8, as Bidan et al. (LAAS 94432, 1994) quote it, is
  -0.106 + a/46, at most 0.28. The share is the intake's own plate law (IntakeNetwork.PlateShare), not a second one.
- Combustion: Metghalchi and Keck's laminar flame speed of isooctane against the mixture, 0.263 - 0.847 (phi - 1.13)^2
  m/s, which is zero at 0.57 and 1.69, the limits past which the charge does not light; the burn lengthens as that
  speed to the -2/3; the heat a rich or lean charge releases follows Heywood's combustion efficiency.
- A distributor sparks from the first revolution; nothing trims the idle spark and nothing cuts fuel on the overrun.
- Starting a warm carburetted engine: the pedal a third (Buick, 1962 and 1963) to halfway down (Chevrolet, 1969 and
  1970) and not pumped; taken as 0.4. Sources:
  [Chevrolet 1970](https://www.manualslib.com/manual/819889/Chevrolet-1970.html?page=11),
  [Camaro 1969](https://manuals.online/gmc/automobile/chevrolet-camaro-1969/user-manual/1j6rg),
  [Corvette 1964](https://www.corvsport.com/wp-content/uploads/2018/02/Corvette-1964-Owners-Manual.pdf),
  [Buick 1962](https://teambuick.com/reference/library/62_chassis_l/files/3-b.pdf),
  [Buick 1963](https://teambuick.com/reference/library/63_chassis_l/files/3-b.pdf).

Fitted: the 7.4 big-cam V8 and the Charger 440, both sized and jetted by the rules.

The idle is set as a mechanic sets it (Holley's idle procedure), once, on the running engine (LAB_SCREW=1,
EngineSynth.ScrewAir):

1. Warm up: the first hold of the idle speed after the start is not read, since the start's fuel is still settling
   in the manifold. Read as the best, it beat every turn after it.
2. Lean best idle: the mixture screw goes 5 % leaner a turn at a time while the idle keeps gaining, and back to the
   best when a turn loses. At one speed a gain is less air for that speed, so the idle controller stands in for the
   hand on the speed screw, and its mean air over 3 s (after 1 s of settling) is the gauge. A gain under 1 % is a
   lope's noise. If the first turn leaner loses, the best is richer and the screw goes that way. At most 20 turns.
3. The speed screw last, read again on the best mixture, with the power valve placed at half the vacuum then
   measured. Locked on the best reading's own air instead, the big cam ran down from 900 rpm and stalled in 2 s.

After that nothing touches the idle air: where the idle settles after a rev is the engine's own balance. Where the
best mixture lies is the engine's own too. Set to a fixed 1.05, the big cam's diluted charge stalled; it wants a
rich idle.

A set is kept per part set and lever setting, as the dyno's maps are, so only the first engine built of a part set
pays for it: 15 to 40 s of running at idle, too long to happen where a voice is built. Before the lever goes on in
the game, the set has to be made ahead, on a bench.

Measured (stage 5b's levers on, LAB_STARTER=1 LAB_CARB=1 LAB_SCREW=1; `--start-launch`, CarburettorIdleTests):

| Engine | Idle, rpm | Range | Declared | Mixture | MAP, kPa | Turns |
|---|---|---|---|---|---|---|
| v8_bigcam | 869 | 828 to 909 | 900 | 1.10 | 85 | 4 |
| charger440 | 754 | 711 to 792 | 750 | 1.30 | 32 | 4 |

On the idle controller alone (LAB_CARB without LAB_SCREW) the mixture is 1.23 and 1.41. The turns a set takes and
the mixture it ends on vary from run to run by the readings' noise: the same Charger ended at 1.08 after 8 turns
in `--engine-trace`. With stage 5b's levers off, the big cam's reversion swings its mixture 1.2 to 4.8 and it
stalls.

Left open: the lab driver's rev hold works the pedal between closed and about 0.6 several times a second. On a
carburettor every push down is a pump shot, so a held blip runs at a mixture of 4 to 17 with misfires. The pump is
right; a foot moves slower. The driver is every engine's, and its blips are approved, so it waits for a decision.

Left open: the Charger floods after its start (traced 2026-12-01, LAB_STARTER, LAB_CARB and LAB_SCREW on). It catches
at 1.2 s with the pedal at 0.4 and runs at 740 rpm with the manifold at 0.99 bar, misfiring lean (0.3 to 0.5) while
six tenths of the fuel lands on the walls. The starter lets go, the pedal comes up, the plate's air falls from 49 to
5.6 g/s, and the 0.45 g on the walls evaporates into it: the mixture climbs to 3.4, past the rich limit of 1.69, and
nothing burns from 1.5 s to the stop at 2.2 s. Each restart pushes the pedal to 0.4 again, one more pump shot, and the
same happens at 4.0 and 5.5 s, so the first rev starts from 332 rpm; the rev hold is not what stalls it. The big cam
idles at 0.55 bar and takes more air at idle, so the same film does not drown it. What decides it is the film's share
and evaporation time against the manifold pressure (0.25 + 0.35 x bar, 0.15 + 0.6 x bar s), which were estimates.

With the published film (branch carb-film, 2026-12-01) the Charger starts, flares to 1,790 rpm and idles at 730 to 800
with the film at 0.06 g at most. The big cam no longer catches: it idles at 150 to 230 rpm at 101 kPa, mixture 0.22.
The old film had held 0.3 g of the pump's shot and fed it back over the next half second, which kept the mixture
near 1.0 until the engine caught at 0.7 s; now the shot reaches the cylinders at once, at a mixture of 9 to 17 that
does not light, and is spent by 0.4 s. During cranking at a 0.4 pedal the plate is past the transfer slot and the
venturi's signal (about 95 Pa at 32 g/s) is under the 109 Pa the fuel lifts to the nozzle, so the pump is the only
fuel. What is not known is where a pump's shot goes: Hendricks's share is for fuel the air carries as spray, and a
pump squirts a liquid jet into air barely moving. No measurement of it was found; the nozzle's lift and the booster's
gain that decide the main jet at cranking are estimates as well.

## 3. The W16 hypercar (Engines.cs W16QuadTurbo, RunningGear.Chiron, Vehicles.Hypercar)

An 8.0 litre W16: two narrow-angle VR8 banks at 90 degrees, 86 x 86 mm, 64 valves, about 400 kg, four turbochargers in
two sequential stages, 1500 PS and 1600 N m from 2000 to 6000 rpm, a titanium exhaust
([Wikipedia](https://en.wikipedia.org/wiki/Bugatti_W16_engine),
[the maker's release of 2022-07-29](https://newsroom.bugatti.com/press-releases/bugatti-w16-engine-the-last-of-its-kind)).

- Firing every 45 degrees. The published order was not found; the one here alternates the banks at 45 degrees and
  each bank's turbines at 90, so every turbine sees an even 180.
- Four cylinders to each close-coupled turbine, and each turbine its own system to its own tailpipe. The maker's
  Geneva 2016 release gives a titanium silencer and six tailpipes, four facing rearward and two pointing down
  ([Bugatti](https://newsroom.bugatti.com/press-releases/geneva-international-motor-show-2016)); the four rearward
  ones are placed in a cluster at the middle of the diffuser, about 18 by 10 cm (estimate), and the silencer is
  the straight-through absorptive can.
- Idle 800 and redline 6900 rpm, compression 9 and boost 1.24 bar gauge are the figures commonly quoted, to confirm.
  Friction is the per-litre figure the V10 and V12 share; the valves are an 86 mm four-valve head's (class).
- Starter: planetary, magnet field, start button, by rule (2.5 kW).
- Chassis ([Wikipedia](https://en.wikipedia.org/wiki/Bugatti_Chiron),
  [autotijd.be](https://autotijd.be/en/dimensions/bugatti/chiron/w16-1500-hp-awd-3586),
  [tyres](https://www.bugatti.com/models/centodieci)): 285/30 ZR20 front and 355/25 ZR21 rear, all four driven, track
  1.749 / 1.661 m, wheelbase 2711 mm, 4.54 x 2.04 x 1.21 m, 1996 kg. Weight share 0.42 front and a 0.445 m centre of
  gravity are class values (the 458, the C7 Corvette), to confirm. Drag area 0.75 m^2, estimate.
- Gearbox: seven-speed twin-clutch, 0.08 s shifts. The ratios are by rule: first to 100 km/h and seventh to 420 km/h at
  6700 rpm, geometric between, final drive 3.2.
- Level: 114 dB declared, the live voice measures 113.8. No published stationary (UN R51) or pass-by figure for the
  car was found. First fitted with a road car's baffled silencers, the exhaust measured 98.5 dB at full load and 7.6
  dB under the intake at idle, the only car in the fleet louder at the front than the back: Cody heard "no exhaust,
  just the front". With the absorptive can the exhaust is 17.7 dB over the intake at idle and 115.6 dB at full load
  (`--tap-balance`, `--engine-levels`), under the open V10 (120) and V12 (127). Its successor passes the 72 dB
  drive-by limit with a real exhaust
  ([autoevolution](https://www.autoevolution.com/news/the-bugatti-tourbillon-s-v16-passes-strict-72-db-noise-regulations-without-faking-its-exhaust-note-275130.html)).
- Four even banks summed at one point cancel every order below the eighth (each turbine's stream fires every 180
  degrees, the four 45 degrees apart); the outlets' few centimetres apart bring back only the high end, as on the car.
