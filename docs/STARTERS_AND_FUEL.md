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

The procedure is Holley's (199R7849-2, Idle Mixture Needles): the screws are seated lightly and backed out 1-1/2
turns, then turned in 1/8 turn at a time, both equally, until the idle pulls the highest vacuum it will without the
speed screw touched. A turn that loses is given back, and the first turn leaner losing sends the screws the other way.
If the idle falls 50 rpm while a lean step is being turned, the mechanic stops and gives the step back: that is GM's
lean drop, the 1974 Chevrolet procedure's 650 to 600 rpm. The size of the adjustment is the manuals'; the flow through
one 1/8 turn is still an estimate, 5 %, because the manuals give the turn and where to stop, not the taper's flow. A
set is kept per part set and lever setting, as the dyno's maps are, so only the first engine built of a part set pays
for it. It is made on a bench engine where a voice is built (`VoiceBuilds`, marked `PlacementThread.Heavy`): about 15 s
for the big cam and 30 s for the Charger of bench time on this machine, 24.9 and 48.9 s of running, and every voice
built after it starts on the set with no turn of the screw.

Measured (stage 5b's levers on, LAB_STARTER=1 LAB_CARB=1 LAB_SCREW=1 LAB_BREAKUP=1; `--start-launch`, the bench):

| Engine | Idle, rpm | Range | Declared | Mixture | MAP, kPa | Best |
|---|---|---|---|---|---|---|
| v8_bigcam | 900 | 865 to 933 | 900 | 1.16 | 84 | 1/8 turn in |
| charger440 | 759 | 685 to 817 | 750 | 1.09 | 31 | 7/8 turn in |

On the idle controller alone (LAB_CARB without LAB_SCREW) the mixture is 1.23 and 1.41. The turns a set takes and
the mixture it ends on vary from run to run by the readings' noise. With stage 5b's levers off, the big cam's
reversion swings its mixture 1.2 to 4.8 and it stalls.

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
with the film at 0.06 g at most. The big cam's start was left open there: during cranking at a 0.4 pedal the plate is
past the transfer slot and the venturi's signal (about 95 Pa at 32 g/s) is under the 109 Pa the fuel lifts to the
nozzle, so the pump is the only fuel, and where its shot goes is the breakup rule in §3. The set ahead and the game's
own driver's launch, which keeps the levers off, are in §4.

## 3. Where the fuel goes: breakup

The pump's shot is the only fuel while a carburetted engine cranks, and where it goes decides whether the engine
catches. `LabLevers.FuelBreakup` (LAB_BREAKUP, off) answers it with one law for every circuit and every carburetted
engine: a liquid only leaves its circuit as spray if the air at the outlet breaks it up, and otherwise lands on the
manifold's walls and reaches the cylinders through the film. Off, every circuit's fuel follows the plate's share as
before, so no stored output moves.

The gas Weber number is the ratio of the air's dynamic pressure on the liquid to surface tension, We = rho_a U^2 d /
sigma, with U the relative speed between the air and the liquid and d the liquid's scale (the discharge hole's
diameter). A liquid jet breaks up in the second wind-induced regime above We 13 and is atomized at the nozzle above
We 40.3 (Reitz's regimes; Ranz's and Lin and Reitz's boundaries); a low-viscosity drop in a shock breaks above We 13
(Hinze), and Pilch and Erdman's compilation puts the droplet threshold at 12. The share between those boundaries is
a linear blend, an estimate: the sources give the regimes, not a share. The pump's discharge scale is Holley's
0.031 in stock primary "shooter" on a 750 cfm 4150, the main jet's and idle port's are the 1 mm metering orifices
Arias measured; gasoline's surface tension is 0.022 N/m at 15.6 C. The air speeds come from the air the model already
meters: the pump's jet meets the venturi's mean speed at the outlet, from the carburettor's rated cfm at 1.5 inHg;
the main nozzle meets the booster's, the venturi's speed times the square root of the booster's 2.5 gain; the idle
port meets the plate gap's, from four 1.688 in throttle bores at the plate's open share plus its leak, at most the
speed of sound. Spray then takes Hendricks and Sorenson's plate share and the rest of the metered fuel is liquid on
the walls, evaporating with the film's 0.269 s.

At cranking the pump's jet is slow and the venturi's air is slower: the shot leaves at about 4 m/s from each hole
and the venturi's mean speed is about 7 m/s at 32 g/s, so We is about 0.5, far below 13. Every drop of the shot is
liquid and joins the film; its peak is 0.40 g on the big cam and 0.37 g on the Charger. The big cam then catches on
the film's evaporation, where the old spray-only path sent the shot to the cylinders at once at a mixture of 9 to 17
and spent it by 0.4 s. At load the main nozzle's booster air is over 100 m/s and the pump's venturi air is over 60,
so both are atomized; at idle the plate's gap air is faster still, so the idle port's fuel is spray.

Measured with the twelve levers on (the stage-5b engine levers with the starter, carburettor and screw), `--start-launch <preset> crank-only trace` (rpm, MAP, phi and film every
0.05 s while cranking and every 0.25 s at idle), with and without LAB_BREAKUP:

| Engine | Breakup | Catch | Crank phi, peak / mean | Film peak | Flare | Idle | Mixture |
|---|---|---|---|---|---|---|---|
| v8_bigcam | off | none | 17.7 / 3.3 | 0.08 g | none | 190 rpm (148-229), screws warming | 0.22 |
| v8_bigcam | on | 0.70 s | 10.6 / 2.4 | 0.40 g | 1,400 rpm | 892 rpm (836-912) before the set; 772 (712-830) after it | 1.22, then 1.13 |
| charger440 | off | 0.70 s, a stall to 74 rpm, then it recovers | 12.5 / 2.5 (2,561 at 0.05 s) | 0.08 g | 1,786 rpm | 749 rpm (693-801), the set still on the speed screw | 1.10 |
| charger440 | on | 0.70 s | 2.9 / 1.8 (219 at 0.05 s) | 0.37 g | 1,362 rpm | 756 rpm (720-792), set after 8 turns | 1.14 |

The mean is over 0.10 to 0.85 s; the 0.05 s figures are the shot arriving before any air has been drawn. The big
cam's set is where a finding lies, not the breakup rule: its fourth lean turn crosses the diluted charge's lean
limit and stalls it at 28.5 s. The bench, whose key is released after the starter's let-go, is left cranking with the
pedal up and ends at 194 rpm; a held key (CarburettorStartTests) restarts it with a fresh pump shot, and the speed
screw is then read during the recovery, leaving 772 rpm, 14 % below the declared 900. That is the screw's set's own
behaviour around a stall; a mechanic's stall guard or a richer idle jet would be a change to the set, which is not
this lever's.

The full launches (`--start-launch <preset>`, the twelve levers on) put the start, two blips and the pull-away
through the driver. The big cam with the lever on idles through all three idle phases (674-1470, 604-1216 and
589-1242 rpm) and no rev stalls (2,915 and 3,921 rpm); off, it never idles (50-2423, 621-1101, 558-1291). The
Charger stalls in both: off its idle phases fall to 153 and 50 rpm and it pulls away at 211 rpm; on its first idle
falls to 50 rpm and its second rev reaches 180 rpm before it recovers and pulls away at 825. The driver's rev hold
works the pedal several times a second, and with the rule each push is liquid on the walls at the low blip air
flows; the film from several pushes in a row is what the Charger's second idle and rev fall through. The rule did
not touch the driver; the existing "Left open" on its blips stands. With the ten levers on and the set made ahead
(2026-12-02, §4's renders) the big cam's first rev reaches 49 rpm and both third idles fall to 50 rpm, so the blip
item is unchanged; the game driver's own pull-away flood is §4.

The first tip-in from idle, from `--engine-trace <preset> idle blip sec=6` (phi every 0.25 s), shows the carburettor's
lean dip before the rich tail: the big cam goes from 1.23 to 0.90 and then 2.39, the Charger from 1.45 to 1.04 and
then 1.65. Off, the Charger's first sample is 1.94: the spray is rich at once and there is no lean dip. No measured
air/fuel trace for a carburettor was found; Haltech describes a carburettor's lean spike and long rich tail, and the
closest published numbers are Ladommatos and Rose's port-injected 25:1 spike and about 10:1 rich dip (Proc. IMechE
212 D, 1998, abstract). The driver's later samples (25.95, 10.49 and so on) are its rapid pumping, the existing open
item.

Sources, by file in research_notes/Carburettor/dl/ where one was fetched:

- Hinze, AIChE Journal 1(3), 1955, pp. 289-295: the critical Weber number for a low-viscosity drop in a shock is 13
  (the abstract's lowest case).
- Reitz's thesis (Princeton, 1978) and Reitz and Bracco, Physics of Fluids 25, 1982, p. 1730: the four jet regimes.
  Lin and Reitz, Annual Review of Fluid Mechanics 30, 1998, pp. 85-105, gives the boundaries used here, Rayleigh
  below 0.4, first wind-induced to 13, second wind-induced to 40.3, atomization above.
- Trettel, "Reevaluating the jet breakup regime diagram", Atomization and Sprays 2020 (preprint at engrxiv 740):
  the same conventional boundaries, with the caution that Ranz's 13 and Reitz's 40.3 are theoretical and 40.3 was
  miscalculated. The blend between them is therefore an estimate.
- Pilch and Erdman, International Journal of Multiphase Flow 13(6), 1987, pp. 741-757: the droplet critical Weber
  number is 12, bag breakup 12 to 50 (the Indian Institute of Science review, 2019, table 1, PDF p. 2, reproduces it).
- Heywood, Internal Combustion Engine Fundamentals, 1988, chapter 7, pp. 282 and 314-318 (PDF pages 156 and 172-174):
  fuel enters as a liquid jet, most of it impacts the throttle plate and manifold floor at low air flows, a venturi
  over 100 m/s atomizes it, the throttle's edge makes the finest drops at small openings, and a warm film's time
  constant is of order 2 s.
- Arias, Numerical and Experimental Study of Small Engine Carburetors, Wisconsin 2005, sections 2.3.2 and 2.5 (thesis
  pages 25 and 33-35; PDF pages 47 and 55-57): carburettor metering orifices are around 1 mm, the fuel leaves the tube at about 1 m/s, the venturi
  throat is about 60 m/s, and Hinze's critical Weber number puts the largest stable drop at 14.5.
- Miller, Mixture Preparation in Automotive Spark-Ignition Engines, UCL 1992, sections 1.2.1 and 1.4.4 (PDF pages
  18 and 30): Finlay's carburettor droplets are 6 to 8 micrometres at the lightest loads and about 70 at wide open, and
  the throttle's edge atomizes further at part load.
- Holley's tuning instructions 199R7849-2 (PDF p. 7: pump nozzles 0.025 to 0.052 in, stamped with the hole size) and its 750
  cfm 4150 sheet (0.031 in primary shooter); the Holley 4150 and Brawler sheets give the 1.688 in throttle bore and
  1.25 to 1.38 in venturi. The product pages returned a Cloudflare challenge, so the figures are from their
  specification tables as indexed.
- Engineering ToolBox's liquids table (CRC): gasoline's surface tension in air at 15.6 C is 0.022 N/m.


## 4. The launch holds it off (2026-12-02)

The carburettor, its fixed idle screws and the breakup rule are measured and ready, but they are not on in the game:
a carburetted car cannot pull away under the game's own driver. The three levers stay off (`LabLevers.Carburettor`,
`IdleScrew`, `FuelBreakup`), which is the state the game already ships; the lab turns them on with `LAB_CARB=1`,
`LAB_SCREW=1` and `LAB_BREAKUP=1`. This is the task's stop rule (`HANDOFF-carb-on.md`): if a carburetted engine still
stalls or floods with the game's own drivers after the set and the ahead set, report it and stop before switching on.

**The set.** The procedure is Holley's and GM's (§2): 1/8 turn at a time from 1-1/2 turns out, the highest idle
vacuum, a lean step given back if the idle falls 50 rpm, then the speed screw. With the breakup rule on, the bench set
the big cam 1/8 turn in at 900 rpm (865 to 933; mixture 1.16, MAP 84 kPa) and the Charger 7/8 turn in at 759 (685 to
817; 1.09, MAP 31), both within 2 % of the declared idle. The big cam's fourth lean turn no longer stalls it. The set is
made on a bench where a voice is built (`VoiceBuilds`, marked `PlacementThread.Heavy`): 15.4 s of wall time for the big
cam and 29.5 s for the Charger, 24.9 and 48.9 s of running, and every voice built after it starts on the set. A voice's
first idle reports "set after N/8 turn"; no screw turns while a player listens.

**The game's driver.** `VirtualDriver` is the only thing in the game that works an engine's pedal. Traffic and the
player's own car follow a speed the server sends, and the client's engine picks up the pedal from that; the lab's
`Driver` is the one that blips. Driven cold through `VirtualDriver` (`--shift-trace <preset> cold`, the set ahead), both
presets catch, idle on the set and then fail the pull-away:

| Preset | Catch | Flare | Idle on the set | Pull-away |
|---|---|---|---|---|
| v8_bigcam | 0.8 s | 1,971 rpm | 929 to 959 rpm | falls to 123 to 360 rpm, 2 km/h |
| charger440 | 0.8 s | 1,797 rpm | 738 to 824 rpm | falls to 46 to 296 rpm, 2 to 3 km/h |

The cause is the driver's launch against a carburettor's transition. It takes the pedal to 0.9 while the clutch, at its
bite, drags the engine from idle to about 150 rpm. At 150 rpm and a 0.9 pedal the manifold reads 101 kPa, so the idle
circuit has neither vacuum nor plate edge; the venturi's signal is under the 109 Pa the fuel lifts to the nozzle, so the
main jet gives nothing; only the pump's shot feeds, and with the breakup rule at that air flow all of it lands on the
walls. The film reaches the cylinders at phi 5 to 9, past the rich limit, and then dries: the engine hangs near
150 rpm and the car creeps at 2 km/h. With `LAB_BREAKUP=0`, where the shot goes straight to the cylinders, the same
drive pulls away (the big cam to 1,793 rpm and 4 km/h by 6.6 s, 20 km/h by 8.4; the Charger to 1,821 rpm, 18 km/h by
8.4); with the carburettor off it pulls away too (2,157 and 1,939 rpm at 6.6 s). The lab driver's blips are still the
separate open item of §2 and §3: with the set ahead and the ten
levers on, the big cam's first rev in the 2026-12-02 renders reaches 49 rpm and both third idles dip to 50 rpm.
That driver is approved and was left alone.

A fix for the launch would be the pump, the film's law or the game driver's launch, all outside this task's remit. The
levers stay off until one is decided.

**What was kept.** The procedure, the ahead set and their tests are in the code behind the levers, off in the game, so
no game engine moves: the wire hash (0bacffe8ed26) and the door fingerprint (d163818bf3ff) do not change, and the
stored streams and the render fingerprint are not remade. The one hash that moved is `TheLeverOffKeepsTheOldCrank`'s
(`0766C390...`), from the ten levers and the engine work that joined the branch; it is named in the test. `ScrewSets`
now keeps the steps (N/8 turn) rather than whole turns, and the state strings say "set after N/8 turn" and
"setting, N/8 turn".

**Renders.** `~/.cache/openfps-build/carb-on/renders`, from `--start-launch v8_bigcam charger440` with the lab's
`LAB_CARB=1 LAB_SCREW=1 LAB_BREAKUP=1` and `tag=on-lab`, and without them and `tag=off` for the game's current defaults.
The on-lab start-stop files idle 60 s (`idle=60`) so the set can be heard holding; the off start-stop files are the
lab's 6 s. Every file is at the game's level with one gain for the folder, trim 0 (no file clips): the loudest peak is
-1.0 dBFS and nothing reaches full scale. The on-lab launch files name the lab driver's blips: the big cam's first rev
(5.5 to 7.5 s, reached 49 rpm) and both cars' third idle (12.4 to 15.4 s, 50 rpm). The pull-away flood these files do
not contain, because the game's defaults are off.

| File | RMS | Peak |
|---|---|---|
| v8_bigcam_launch_on-lab.wav | -17.7 dBFS | -1.0 dBFS |
| v8_bigcam_startstop_on-lab.wav | -22.1 | -1.0 |
| charger440_launch_on-lab.wav | -21.0 | -1.6 |
| charger440_startstop_on-lab.wav | -27.1 | -7.2 |
| v8_bigcam_launch_off.wav | -18.1 | -1.0 |
| v8_bigcam_startstop_off.wav | -21.8 | -1.0 |
| charger440_launch_off.wav | -23.4 | -1.0 |
| charger440_startstop_off.wav | -28.8 | -7.6 |

## 5. The W16 hypercar (Engines.cs W16QuadTurbo, RunningGear.Chiron, Vehicles.Hypercar)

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
