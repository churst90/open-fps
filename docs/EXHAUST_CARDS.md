# Exhaust cards: mufflers and pipes against published measurements

Research and measurement, 2026-11-28, no sound change: the model's pipes sit 3 to 10 dB under the few published
stationary levels that could be found (and are unchecked for the V8 pickup and the bus), the muffler kinds have no
published level differences to hold them to, and the economy car's no-load tailpipe dips because its blowdown pulse
goes to zero where the cylinder pressure at exhaust opening meets the exhaust back pressure.

Cody asked (2026-11-28) for the mufflers and pipes to be checked against published measurements, "to be on the safe side".
Each exhaust pipe is its own source with its own 0 to 1 driver and its own card (docs/SOUND_FROM_PHYSICS.md section 3).
The wire hash (d1569359043b) and the door fingerprint (d163818bf3ff) are unchanged. No game sound, stream or render
changed. The only code is a lab instrument, `--exhaust-cards` (`OpenFPS.AudioLab/Spikes/ExhaustCardsSpike.cs`), which
reads and prints.

## 1. What the stationary test is

ISO 5130 is the stationary test, and EU Regulation 540/2014 Annex II 4.2 (read in full, consolidated text) is how type
approval records it. Microphone 0.5 m from the outlet, 45 degrees to the outlet axis, at outlet height and at least 0.2 m
above the ground; engine in neutral. The target speed is 3/4 of the rated speed when that is 5000 rpm or less, and 1/2
of it above (the German registration-document rule for bikes says the same, from the motorradonline article, read in
full). The recorded value is the largest fast-weighted dB(A) reading, taken over the speed hold and the throttle release
that follows, from three valid runs within 2 dB(A), at the loudest outlet. The standard's own wording makes the figure
specific to the vehicle; it is not a limit and carries no limit in the EU for cars. Makers publish it with the rpm.

The model's older `--cards` "ISO 5130" rows used 75 and 50 percent of the redline, steady rms, which are not this rule.
The new instrument uses the rule (rated rpm from `EngineRating.RatedRpm`), the steady rms over the last second (the
standard reads a maximum, which for a steady hold is 1 to 2 dB higher; not measured here), +3.0 dB for the hard ground as
every other card row, per pipe (the other pipes muted) and for the whole.

## 2. Cards found

| Vehicle kind | Published stationary level | At | Source | Firmness |
| --- | --- | --- | --- | --- |
| Petrol 1.0 T-GDI, 1.2 MPI, 1.4, 1.6 T-GDI (Kia Europe range) | 75.1, 74, 76.8, 77 dB(A) | 3750 rpm | Kia Austria and Ireland pages, from the type-approval figures: kia.com/at/haendler/swed/kaufberater/motorgeraeuschpegel.html and kia.com/ie/purchase-guide/engine-audio-levels/ | Maker's published type-approval value. Read in part: the tables came through garbled and two pages disagreed on the drive-by value of the 1.6 (70 and 67) but not on the stationary 77 |
| Petrol V6 turbo | about 82 dB(A) (81.9) | from the same pages | same | One entry; engine speed not confirmed |
| Light diesel four (Kia range) | 73 to 75 dB(A) | 2850 to 3000 rpm | same | Same as the petrols |
| Sports bike, 999 cc, 199 PS at 13500 | 95 dB(A) (BMW S 1000 RR, 2018) | rule says 6750 rpm; the page gives none | motorraddatenbank page, read in full; the German bike tables put the Suzuki GSX-R1000R and Ducati at 95 too (search snippet) | Registration value |
| Car, 350Z, stock UK back box with aftermarket Y-pipe | 81 dB at 4500 rpm, 0.5 m | | A forum post (snippet) | Forum grade. Not used as a card |
| Motorcycle half throttle, stock against a loud aftermarket pipe | 98 against 116 dB, SAE J1287 geometry | | A magazine page (snippet) | Vendor test, one bike. Shows the size of the gap only |

Not found: a V8 pickup, a bus or a truck stationary value (the UK VCA table is an ASP.NET form that refused a plain
fetch, and its "cars and noise" page returned 403; the Australian Green Vehicle Guide carries no noise field); no EU or
UK type-approval table for a V6 or V8 petrol car other than the one V6 above; no measured level difference between a stock
muffler and a chambered, glasspack or straight-pipe system on the same engine in a test with the standard's geometry (the
forum and magazine reports are different distances, different rpm and no baseline). The makers' own sound ratings
(Flowmaster "mild, moderate, aggressive") carry no dB(A) and are marketing labels.

Transmission and insertion loss per muffler kind, from what the search found (all snippets, none of the PDFs was
opened in full, so none of this is a card; it fixes the shape only):
- A reactive muffler (expansion chamber, resonator) has a series of humps and zero-attenuation frequencies between
  them, and attenuates well at low frequency (patent text quoting the textbook; Munjal's book was not reached).
- A dissipative (absorptive) muffler's loss is "generally an inclined straight line against frequency", effective above
  about 500 Hz and poor at the firing frequency (same source).
- A European conference paper puts dissipative silencers' loss at mid frequencies, 250 Hz to 2 kHz, and reactive silencers'
  large loss in narrow bands.
- A perforated pipe with loose packing behaves like an open expansion chamber below about 400 Hz (a result found only as a
  snippet), which is the closest published thing to a glasspack.
- Insertion loss is a system figure; transmission loss is the muffler's own. There is no standard way to turn either into
  octave bands, so numbers differ with the method (SAE 2016-01-1317, the abstract only).

Open sources for per-band curves with numbers (Munjal, Selamet, the Kentucky Vibro-Acoustics muffler webinar,
core.ac.uk theses) were found but not read.

## 3. The model against the cards

Instrument: `--exhaust-cards [preset ...]`. The ISO rule rpm for each preset, one second steady, +3.0 dB ground. The
published values are maximum readings from other cars of the same kind, so the gap is a size, not a pass or a fail.

| Preset (what it stands for) | Rated rpm | Rule rpm | Model dB(A) | Published | Gap |
| --- | --- | --- | --- | --- | --- |
| i4_economy | 4900 | 3675 | 70.5 | 74 to 77 at 3750 | -3.5 to -6.5 |
| i4_midsize | 4730 | 3548 | 75.0 | 77 at 3750 (1.6 T-GDI) | -2 |
| v6 | 5230 | 2615 | 78.9 | about 82 | -3 (rule rpm 2615, not the real car's) |
| pickup_v8, two outlets | 4420 | 3315 | 87.6 and 89.0 per pipe, 91.1 whole | none found | unchecked |
| diesel_i4 | 3160 | 2370 | 64.9 | 73 to 75 at 2850 to 3000 | -8 to -10 (a lower redline than the real diesels: the rule rpm is 2370 against about 3000) |
| sportbike | 11770 | 5885 | 87.5 | 95 at about 6750 | -7.5 (rpm 13 percent under, worth about 2 to 3 dB) |
| transit_bus | 1850 | 1388 | 81.1 | none found | unchecked |

By band, unweighted, whole, at the rule rpm (63, 125, 250, 500, 1k, 2k, 4k, 8k Hz), dB:

| Preset | 63 | 125 | 250 | 500 | 1k | 2k | 4k | 8k | unweighted total |
| --- | --- | --- | --- | --- | --- | --- | --- | --- | --- |
| i4_economy | 50.9 | 61.0 | 68.2 | 75.0 | 56.2 | 49.9 | 34.9 | 25.2 | 75.7 |
| i4_midsize | 62.4 | 71.6 | 75.8 | 78.4 | 59.9 | 51.4 | 40.6 | 32.1 | 81.4 |
| v6 | 54.1 | 69.7 | 82.1 | 80.2 | 66.2 | 59.8 | 45.4 | 35.6 | 84.4 |
| pickup_v8 (whole) | 81.0 | 74.7 | 97.7 | 89.0 | 79.8 | 78.4 | 67.1 | 59.5 | 98.5 |
| diesel_i4 | 50.9 | 75.5 | 67.3 | 60.6 | 53.8 | 48.1 | 34.6 | 27.5 | 76.2 |
| sportbike | 56.7 | 63.0 | 90.4 | 84.9 | 78.9 | 82.9 | 68.1 | 56.4 | 92.3 |
| transit_bus | 90.8 | 75.6 | 73.8 | 79.5 | 78.5 | 70.8 | 59.0 | 50.5 | 91.7 |

(A narrow band at 500 Hz on the economy car, 75.0, stands 19 dB above its 1 kHz band: the tailpipe's pipe resonance and
its firing orders; the published data has no band table to check it against.) The per-pipe rows are in the
instrument's output; on the pickup the two pipes are 87.6 and 89.0, within 1.4 dB of each other, as two outlets of one
bank pair should be.

What is off, by size: the stock-muffler cars are 2 to 6 dB under, the diesel 8 to 10, the bike 7.5. None is over. The
diesel and the bike use presets whose redline is lower than the real engines', so part of their gap is the rule's
rpm and not the pipe. The bus and the pickup could not be judged.

## 4. The muffler kinds on the same engine

Instrument: `--exhaust-cards swap`. The engine and everything else stay; the muffler is replaced by each kind's own
default spec (`StraightPipe`, `Chambered40`, `Glasspack`, `Stock`). Whole, dB(A), at the ISO rule, and the model's
insertion loss against the straight pipe.

| Preset | Straight | Chambered | Glasspack | Stock | IL chambered | IL glasspack | IL stock |
| --- | --- | --- | --- | --- | --- | --- | --- |
| i4_economy | 93.5 | 92.5 | 90.7 | 70.5 | 1.0 | 2.8 | 23.0 |
| i4_midsize | 103.5 | 96.7 | 98.3 | 75.0 | 6.9 | 5.2 | 28.5 |
| v6 | 108.1 | 102.7 | 104.0 | 78.9 | 5.4 | 4.1 | 29.2 |
| pickup_v8 | 107.1 | 99.3 | 102.1 | 76.8 | 7.8 | 5.1 | 30.4 |
| diesel_i4 | 94.7 | 90.0 | 91.3 | 64.0 | 4.7 | 3.4 | 30.6 |
| sportbike | 110.3 | 103.9 | 104.4 | 78.2 | 6.5 | 5.9 | 32.2 |
| transit_bus | 103.4 | 91.8 | 99.4 | 72.7 | 11.6 | 4.0 | 30.7 |

Stock is the preset's own muffler on the economy and midsize cars and the V6, so those rows repeat.

Insertion loss by octave band (63 to 8 kHz), dB, the V6 as the example, then the spread over the seven:
- Chambered: -4.2, 4.5, 5.9, 4.0, 7.9, 9.9, 5.2, 11.7. Negative at 63 Hz on six of seven presets (the chambers amplify
  below their first quarter-wave: real, an insertion loss can be negative at a resonance).
- Glasspack: 0.9, 9.3, 5.6, 4.5, 3.1, 4.5, 4.5, 7.9. Low at 63 Hz and rising toward 8 kHz on the shape the sources
  describe, but 3 to 8 dB, where a packed silencer of a metre gives 15 to 30 dB at 1 to 4 kHz (textbook value, not
  re-read here).
- Stock: 16.9, 36.9, 24.8, 26.5, 34.9, 39.4, 46.6, 44.4 on the V6; over the seven 13 to 24 at 63 Hz, 27 to 40 at 125,
  and 36 to 47 at 4 to 8 kHz.

Against the sources: the shapes agree (reactive loses low and humps; the packed kind loses more with frequency), and
the stock can is the quietest by 20 dB over both aftermarket kinds, as a type-approved muffler is. The sizes cannot
be held to a published table: none was found for the same engine, and what the sources say is qualitative. What
is on record, loosely: a stock-to-aftermarket gap of about 18 dB on a motorcycle at half throttle (a vendor test), and
the model's stock-to-straight gap of 23 to 32 dB.

## 5. Why the economy car's no-load tailpipe falls from idle

The instruments: `--load-sweep i4_economy` (the cylinder's state at overrun, zero torque, 5, 10, 25, 50 and 100 percent
of the torque at each rpm; pipe level at 1 m, free field) and `--engine-taps` (the pulse at the port and at each stage).

At zero brake torque the pipe at 1 m, dB(A): 45.7 at 749 rpm, 54.4 at 1200, 59.8 at 1700, 60.7 at 2000, 56.6 at 2300,
55.8 at 2800, 64.9 at 3600, 63.8 at 4400. It rises from idle to 2000 rpm, dips 5 dB between 2000 and 2800, then rises.
SOUND_FROM_PHYSICS.md saw the same dip in its `--cards` tables.

The pulse at the exhaust port against rpm and the stages after it (engine-taps, dB re 20 micropascals, throttles that leave
the torque near zero): port 165.3, 171.1, 170.8, 167.8, 165.5, 163.0, 165.3 at 800, 1200, 1700, 2000, 2200, 2600, 3200
rpm and 175.4 at 3640; before the muffler 152.0 to 162.8, after it 135.1 to 142.0; the open end ("direct") 63.6, 68.0,
69.8, 66.4, 65.2, 64.2, 66.3 and 71.4 at 3640. The muffler's output varies 7 dB while the port varies 12: the
stages after the port follow the port, compressed.

The falling term is the size of the blowdown at exhaust opening, which is proportional to the cylinder pressure at
exhaust opening less the back pressure at the valve. At zero torque the cylinder pressure at exhaust opening (EVO) rises
with rpm because friction does: 0.82, 0.95, 0.97, 1.07, 1.14, 1.23, 1.34 bar at 749, 1700, 2000, 2300, 2800, 3600,
4400 rpm. Back pressure at the valve was not printed; the null's place (EVO 1.07 to 1.22 bar) says it is about 1.1 to 1.2 bar. The pulse is large where EVO is below it (idle: the pipe's
gas rushes into the cylinder), goes through a null where the two are equal, and grows again above. The null is
where the dip is: the lowest pipe level at each rpm is the state where EVO is 1.07 to 1.22 bar (5 percent load at 750 to 2000 rpm, zero torque at 2300). Evidence from the same
sweep: at 2000 rpm the pipe is 60.7 dB(A) at zero torque, 53.6 at 5 percent of the torque (EVO 1.15), 59.9 at 10, 66.3 at
25; at 1700 rpm 59.8, 52.1, 58.8, 65.8; at 750 rpm 45.7, 39.9, 50.6, 60.6. Between zero torque and 5 percent load
the pipe falls 6 to 7 dB, then rises 20 dB by 25 percent: a U against load around the null at every rpm.

Why the null sits on "no load" for this engine: the zero-torque manifold pressure is low and does not rise with rpm as
friction does (mean MAP at zero torque 15.6, 21.5, 20.7, 22.6, 12.2, 14.3, 18.8, 24.4 kPa; trapped mass 70, 92, 81, 83,
89, 94, 102, 111 mg). From 2000 to 2300 rpm the MAP falls 10 kPa while the trapped mass rises 7 percent: the plate opens 20 percent (0.051 to 0.061) while the mean manifold
pressure drops, which is where the intake's tuning shows (the intake's raw level jumps 73 to 85 dB between 2000 and 2200
rpm); the cause of the manifold dip itself was not traced. So EVO at zero torque climbs through the back pressure over 2000 to 2800 rpm.

Do real engines do this? Not found cited. The null is physics, since a blowdown pulse is proportional to the pressure
difference at the valve. Whether a real engine at no load in neutral sits on it is another matter: a real car idles at a
manifold pressure of about 30 to 40 kPa (from memory, not cited here) against the model's 15 to 25, which would put the
real EVO higher and the null at a lower rpm or none. JGL Acoustics (snippet) puts full load only about 10 dB over no load,
and no source found shows a dip with rpm at no load. So the model's mechanism is physical but the zero-torque
manifold pressure is lower than a real engine's; this stage did not establish which side is wrong. The model's
zero-torque load is the low-pressure end of the card's idea of "no load".

A larger finding in the same table: on overrun (throttle shut, engine driven) the pipe is as loud as full load and louder
above 3000 rpm: 74.0 dB(A) at 2000 rpm against 73.7 at full throttle, 88.1 at 3581 rpm against 79.4 at full throttle,
83.3 at 4374 against 79.6. At overrun the cylinder is at 0.09 to 0.7 bar at exhaust opening, so the exhaust gas rushes
in. Real exhausts on overrun are quiet apart from fuel-cut pops, and the in-rush wave in the pipe is a rarefaction no
deeper than the gas pressure itself (about 1 bar), where a full-load blowdown is plus 4 bar. By that reasoning the
overrun should be about 15 dB under full load, not equal or over. No measurement was found; the reasoning is mine and
unproven. This is the thing most likely to matter for the game: every lift-off and every engine-braking coast plays it.

## 6. What the 0 to 1 driver of each pipe is, and whether the card's top state is the right 1

Today the driver is not one number. Each pipe is fed by the gas of the cylinders collected into it
(`ExhaustSpec.CollectorGroups`): the blowdown pulse at each cylinder's exhaust opening (set by the cylinder pressure at
exhaust opening less back pressure, which is set by the trapped mass, the burn and the rpm), the exhaust gas
temperature (idle to full-load Celsius, a lag of 1.2 s heating and 3.5 s cooling), and the mass flow
(`_massFlowLp`) that carries the jet and the pipe's wall losses. The jet and the pipe's own flow noise ride the mass flow.
So "0 to 1" is the engine's rpm and load together, two axes, and the pipe's level is not monotonic in either, as the
dip and the overrun above show.

The card's top state, ISO 5130, is not a "1". It is a no-load, mid-rpm hold (3/4 of rated for the economy car, 3675 rpm)
in neutral, taken to check a pipe is as approved, not to say how loud the pipe gets. Full load at 4400 rpm is 16 dB over
it on the economy car (zero torque 63.8 at 4400 rpm against 79.6 at full load, A-weighted at 1 m). A pipe's top state is
full load at the rated speed: the R51 pass-by at full throttle includes the tyres, so no card for the pipe alone covers it
and none was found. The sensible card, the one for "1", is the stationary level with the engine under load, which the
type approvals do not publish; the stationary value is the card for a middle state at best.

## 7. What a fix would be, and what it would move

Proposed as rules, not levels, in this order:

1. The blowdown must be bounded by physics at both signs. The pipe's pressure on overrun (the in-rush) should not exceed
   a rarefaction of about the ambient pressure, and the wave amplitude should follow the pressure ratio across the valve,
   with the sign. If the current in-rush is a number, it comes from a choked valve flow into a cylinder at 0.05 bar; the
   check is a solver one: the exhaust pulse on overrun from the cylinder model against the same pulse at full load. A fix
   would change every lift-off and coast sound on every engine; the approved idles and cruises have throttle but no load
   in some states and need a listen. It would not change the live idle or the full-throttle sound (the overrun alone).
2. The zero-torque manifold pressure of the model against a real engine's (30 to 40 kPa at idle, from memory): found from
   the friction model (`FrictionNm`, `FrictionNmPerKrpm`) and the pumping loss. A rule: the friction mean pressure
   as a function of rpm from a published curve (Heywood or Chen-Flynn), which the model's economy car already follows at
   1.67 bar at 2000 rpm. Moving it moves the dip and every idle-to-cruise sound; the idle was approved by ear.
3. The stationary card: swap the redline stand-in for the rated rule in `--cards` (the instrument here already does), and
   read the maximum fast-weighted value, not the steady mean. This changes no sound.
4. The muffler kinds: no change proposed until a published insertion-loss curve per kind is found (Munjal's tables, the
   Kentucky webinar, a thesis on the packed silencer). The glasspack's 3 to 8 dB is small against a textbook figure, but the
   textbook figure was not read here.

Approved sounds a fix would move: fix 1 would move lift-off and coasts on every preset (the live voice has them
approved by ear), and the police car, the bus air-brake stops and the freight deceleration if they go through overrun;
fix 2 would move the idle-to-cruise of every spark-ignition preset, including the approved idles. Neither is planned; both are for Cody.

## 8. Decisions for Cody

1. Is the overrun pipe level (as loud as full load) to be corrected as a rule (fix 1)? It is the clearest finding, but
   it is the one that changes approved coasts. The recommended answer: yes, after a listen at a `/tp` spot on a coast.
2. Does the zero-torque manifold pressure move toward a real engine's (fix 2)? It changes the idle and every idle-to-cruise.
   The recommended answer: not until fix 1 is heard, since the dip may be a smaller matter once the overrun is right.
3. Is the stationary ISO 5130 level the pipe's card, or does the pipe get a full-load card as its "1"? None is published
   for the pipe alone. The recommended answer: keep the stationary level as the card for the middle state and say so.

## 9. What could not be found, and how the sources were read

- Read in full: EU Regulation 540/2014 Annex II (the stationary test, consolidated text); the motorradonline article
  on the stationary test; the motorraddatenbank entry for the S 1000 RR.
- Read in part or as snippets: the Kia tables (garbled, two pages disagree on one drive-by figure), the German bike
  figures, the muffler-type descriptions (patent texts and a conference snippet), the forum and magazine level
  comparisons, JGL Acoustics (via SOUND_FROM_PHYSICS.md). None of the muffler papers' PDFs was opened.
- Not found: any stationary figure for a V8 pickup, a bus or a truck; a stock-against-aftermarket comparison with the
  standard's geometry; a per-band transmission-loss table per kind; a published curve of exhaust level against load
  from no load down to overrun.
- Not done: no maximum-reading mode in the instrument (the model reads a steady rms); no sweep of the other
  presets for the zero-torque null (only the economy car); no test run; no cross-machine run of the new instrument
  (it is lab only and not in the replays).

## 10. Overrun

Lab only, behind `LabLevers.BurnHeatsPipe` (off by default; AudioLab env `LAB_BURNHEAT=1`). Nothing reaches the game.

Published evidence: none found for the tailpipe level of a motored (fuel-cut) engine against full load. What exists is
the mechanism (a closed throttle with the fuel cut passes air and no combustion product, the exhaust is cool and the
pulses are weak), seen only in patent text and abstracts. The card therefore rests on the mechanism, not on a figure,
and the only figure we can hold the model to is the one already in section 7: a coasting engine is not louder than full
load. The model has overrun 0.3 to 14 dB above it (economy car 74.0 against 73.7 dB(A) at 2000 rpm, 88.1 against 79.4 at
3600, 83.3 against 79.6 at 4374).

Where it goes wrong (`--overrun-trace i4_economy rpm=3600 thr=0,1`, dB re 20 uPa in the pipe):

| stage        | closed throttle | full load |
|--------------|-----------------|-----------|
| port, rms    | 187.9 (-64 to +123 kPa) | 182.0 (-14 to +63 kPa) |
| before muffler | 174.4         | 175.0     |
| after muffler  | 146.8         | 154.1     |
| direct, tail | 93.5            | 84.8      |

The valve and the muffler are doing their jobs. The port is wrong: with the throttle closed the exhaust valve reverses
a large mass of pipe gas into the cylinder (26 mg to 137 mg a cycle), and the pipe's gas is still at the work-proxy
temperature `_portK` (`0.3 rpm/redline + 0.7 open`, no fuel term), that is, hot, though no cylinder has burned. A hot
reversing gas through the orifice gives a big pulse, and the larger the speed of sound the louder and the more of the
pulse is in the low bands. At 3600 rpm the charges misfire (burn quality 0.02), so nothing heated the pipe.

The rule (EngineSynth.cs, UpdateSlow, just before the `_portK` lag; the share is gathered in DecideCharge): the pipe's
excess temperature over ambient is scaled by the recent share of cylinders that burned, `_burnLp`, a 0.5 s lag of the
fraction of charges not misfired. A cylinder that did not burn heated nothing. One rule for every engine and state: at
full load, idle and cruise the share is 1 and the line is unchanged; no state is named and no constant is a level.

Measured with `--load-sweep` on seven presets, lever off then on (out/cmp in the work folder; pipe dB(A) at the tailpipe
unless said):

| preset, rpm      | off  | on   | change |
|------------------|------|------|--------|
| economy 3481 overrun | 88.6 | 86.8 | -1.8 |
| economy 4141 overrun | 85.6 | 82.5 | -3.1 |
| midsize 3486 overrun | 93.3 | 85.0 | -8.3 |
| midsize 4004 overrun | 93.6 | 85.6 | -8.0 |
| v6 3480 overrun      | 90.8 | 88.6 | -2.2 |
| v6 4421 overrun      | 84.9 | 82.0 | -2.9 |
| pickup_v8 3478 overrun | 94.3 | 91.4 | -2.9 |
| pickup_v8 3732 overrun | 90.7 | 91.7 | +1.0 |
| sportbike 9946 overrun | 100.2 | 95.0 | -5.2 |
| 2000 rpm overrun, every preset | unchanged | unchanged | 0.0 |
| diesel, bus, idle rows | unchanged | unchanged | 0.0 |

Full load, idle and the 50 km/h cruise stay within 0.5 dB on the pipe. The exceptions, all at low load: midsize 4020 rpm
zero throttle +0.9, midsize 2002 rpm 5 percent -0.7, economy 4165 rpm zero -0.6, and one whole-vehicle dB(A) of +1.2
(midsize 3568 rpm, full load). Nothing moves by more than 0.5 dB at full load on the pipe (the largest is -0.3).

Not solved, and not hidden:

- Economy overrun at 3481 rpm is still about 9 dB above its full load (86.8 against 77.7). The rule only helps where the
  charges misfire; the mean share there is not near zero.
- At 2000 rpm the model still burns on a closed throttle, so the overrun levels there do not move (74.0 against 73.7).
  The cause is that the model has no fuel cut: a real engine stops injecting on overrun, this one keeps burning what
  little air and heavy residual it has.
- Closed-throttle manifold pressure is 6 to 10 kPa and the residual is heavy; reversion is larger than a real engine's.
- Pickup V8 at 3732 rpm rose by 1.0 dB.

Decisions for Cody: whether the model gets a fuel cut on closed throttle above idle (a separate rule, which would also
settle the 2000 rpm rows), and whether closed-throttle MAP gets its own look. The lever is not in the game until the
renders (`inbox/exhaust-overrun-2026-11-28/`) have been heard.

## 11. Fuel cut on overrun

A real engine computer stops injecting when the driver has lifted off and the engine is turning fast; the model kept
burning what little air it had, so the overrun tailpipe stayed too loud. Lab lever `FuelCut` (`LAB_FUELCUT=1`), off by
default, chained to `BurnHeatsPipe`. It is not in the game.

The published rule (deceleration fuel cut, DFCO). The sources were read for the conditions, not for any sound:
- Haltech support, "Decel", "Decel Min RPM" and "Decel Cut Delay Time" (support.haltech.com/portal/en/kb/articles/decel,
  decel-elite, decel-min-rpm, decel-cut-delay-time): throttle shut below a threshold, rpm above a cut-in speed that is an
  offset above idle (default 400 rpm), a delay of 200 to 500 ms before the cut, fuel back when rpm falls under the
  restore speed or the pedal is touched.
- HP Tuners CORE ECU Parameter Guide, Engine Protection, Deceleration Fuel Cut (docs.hptuners.com; parameters "DFCO
  Enabled", "Engine Speed Minimum Threshold" and its "Hysteresis", "Delay", "Enable Throttle Position", "Enable Engine
  Coolant Temperature Minimum"): the same shape, with a restore speed below the cut-in speed (hysteresis), a pedal
  threshold and a warm engine required.
- rusEFI `dfco.cpp` and wiki "Fuel" (rusefi.com/docs/html/dfco_8cpp_source.html): throttle under a threshold, rpm over a
  threshold, coolant over a minimum, a delay timer, hysteresis on rpm.
- VEMS "soft fuel cut" (vems.hu/vt/help/v3/v3_soft_fuel_cut.html): some ECUs return fuel gradually; most return it at once.

Not found: a published cut-in speed as a share of idle for a given car, and any figure for how fast real fuel returns
(only that it returns, sometimes with an enrichment pulse). Coolant is not modelled here; the engine is assumed warm.

The rule as built (`EngineSynth.UpdateSlow`, line 1683, and `DecideCharge`, line 1721), one rule for every engine:
- Pedal shut (throttle under 0.02, ignition on) and rpm above idle + 300 + 400 for 0.3 s: the injectors shut.
- Fuel returns at once when rpm falls under idle + 300 or the pedal opens. The 400 is Haltech's default offset and the
  0.3 s is inside Haltech's range. The 300 rpm restore margin is my staging, not sourced: it keeps the restore above
  the idle governor's reach so the engine does not stall.
- A cut charge does not burn, heats nothing, cannot misfire, and counts as not burned for `BurnHeatsPipe`, so the pipe
  cools and the two levers chain. `FuelCut` alone leaves the pipe hot (its temperature comes from the work proxy) and
  overrun is then louder (i4_economy 77.7 dB(A) against 74.0 at 1991 rpm, 89.3 against 86.8 at 3481). Use both.
- The inputs are the pedal, rpm and the engine's own idle speed. No level, gain, per-preset number or sound state.

Diesel: the fuel fraction already follows the pedal (`0.04 + 0.96 pedal`), so at overrun a diesel injects a 4 percent
floor. The cut shuts the charge for a diesel too, which is what a real diesel does (injection stops on overrun apart from
the governor's idle fuel). Carburettor and older engines: a carburettor has no cut, it burns lean on overrun and pops.
The model has no flag for it. Proposed, not added: a data field `FuelDelivery` (Injected or Carburetted) on the engine,
with `FuelCut` applying only to Injected. No preset is declared a carburettor today, so nothing needs it yet; add it
with the first one. `IdleGovernorGain` is documented as 0 for a carburettor, but no preset has 0.

Pops: `OverrunPopRate` (0.5 to 14 across the presets) needs a misfired cylinder. While the engine is cut nothing
misfires, so the pops are gone during the cut and can return only below the restore speed, near idle. They are neither
removed nor retuned; they follow from the rule. Real cars that pop on overrun do so with the cut disabled or a tune that
keeps fuel in, which is what the lever off represents.

Engine braking: game physics (server and client) never reads the synth; only `EngineProcessor` and `ClientGameSession`
reference it. The bench `VehicleSynth.Render` feeds the synth's load torque back, so only the bench's coast-down changes:
a cut engine slows faster (sportbike engine-brake-50 fell to 1581 rpm in one second, against 2261 burn-only).

Measured (`--load-sweep`, whole-engine dB(A), overrun minus full load at the same rpm; four configurations: base,
`BurnHeatsPipe`, `FuelCut`, both). Base against both levers:
- i4_economy 1992 rpm +0.2 / +1.7, 3481 +7.6 / +0.6, 4141 +2.6 / -0.1.
- i4_midsize 1994 +1.5 / +1.6, 3486 +10.4 / +0.9, 4004 +8.7 / +1.2.
- v6 1993 +0.3 / 0.0, 3480 +6.7 / -1.8, 4421 -2.8 / -5.7.
- pickup_v8 1991 -0.3 / -8.1, 3478 +1.9 / -1.6, 3732 -2.1 / -0.4.
- diesel_i4 1993 -23.9 / -24.8, 3489 -21.2 / -24.5. sportbike 2000 -4.3 / -8.4, 9946 -3.9 / -6.8.
- transit_bus 1992 -12.8 / -12.6, 2363 -13.3 / -14.7.

Idle rows move under 0.5 dB except i4_midsize and the sportbike at the closed-pedal "zero" rows (-0.6 to -3.8 dB),
which are overrun by definition. Rows with the pedal open (5 to 100 percent) moved up to 1 to 2 dB on i4_midsize and
the pickup in some configurations, including `BurnHeatsPipe` alone, which has no effect there; that much is the sweep's
own spread. The sportbike 5 percent row at 2001 rpm fell 4.4 to 4.7 dB with the cut, which is not noise: its 5 percent
pedal reads under the 0.02 throttle threshold or the throttle reads lower than the pedal. Not yet looked into. The 50
km/h cruise check was not run separately; the cruise sweep rows are the 2000 rpm rows above.

Restore (`--overrun-render`, coast-to-idle-60, both levers): the rpm falls to idle and settles with no stall. The
lowest rpm after the first second is 677 on i4_economy (idle 750), 622 on v6 (680), 366 on pickup_v8 (600) and 1576 on
sportbike (idle 1300; it has not reached idle in 45 s). These are the same order as burn-only (676, 624, 292, 1941). The
renders' peaks sit at the lift-off, up to 2 dB higher in the cut files for the pickup engine-brake and the sportbike
pairs; the restore itself shows no measured thump. Cody should listen at the lift-off.

Approved sounds: the lever is lab only, so with it off nothing moves (the guards and the replays pass). If it were
switched on in the game, everything that coasts above idle + 700 rpm would lose its overrun pops and quieten: traffic and
speedway lift-offs, the police car, buses at stops, air-brake stops.

Listening: `inbox/fuel-cut-2026-11-28/` holds each coast twice, `-burn` (`BurnHeatsPipe` alone) and `-burncut` (both),
one scale for the pair, no clipping (a pair is scaled down together when either would clip).

## 12. The idle's body

Cody, 2026-11-29, listening to the coast to idle: at idle he hears only the ticking and the upper-end rattle of the
engine, and expects the engine with full body. The brief's lead was a charge too small at no load, so the blowdown
that gives an exhaust its body is weak and the ticks stand alone. This section measures that and builds the one
physical term the evidence names (the alternator), which turns out not to be the cause.

### Cards

Found:
- Idle manifold pressure: Suzuki Jimny M13 service manual 6A1-6 (p. 487), 59 to 73 kPa gauge vacuum, so 28 to 42 kPa
  absolute (already read in docs/SOUND_FROM_PHYSICS.md, stage 3c). The model idles at 14 to 18 kPa on the three small
  engines. Firm for one engine; no second source was found.
- Alternator load: Hyundai 2019 measurements put the average electrical draw on a cycle near 192 W; Perreault 2004
  (alternator efficiency, 61 % at idle falling with speed) gives the conversion to shaft power. The PDFs were read
  under `research_notes/Idle body/dl/` (ignored, not committed).

Not found:
- A published tailpipe level at idle for a petrol car near the economy car (stationary-test data is at half or three
  quarters of rated rpm, not at idle).
- A published idle spectrum, or the firing-order share against the mechanical share at idle.
- The Chen-Flynn coefficients (the friction check was therefore not made against a correlation; `FrictionNm` stands).
- A real idle recording in the repo: the `inbox` idle files are renders of this model, not references.

### What the idle is made of today

`--load-sweep idlebands` (new) splits the engine's own idle by octave, dB at 1 m free field, throttle at zero brake
torque. A-weighted, lever off:

| preset | rpm | MAP kPa | block | intake | pipe | whole |
| --- | --- | --- | --- | --- | --- | --- |
| i4_economy | 750 | 15.7 | 61.0 | 44.7 | 46.1 | 61.2 |
| i4_midsize | 751 | 14.4 | 61.0 | 49.3 | 50.3 | 61.6 |
| v6 | 681 | 15.9 | 60.7 | 48.0 | 44.6 | 61.0 |
| pickup_v8 | 601 | 39.7 | 64.8 | 38.4 | 80.0 | 80.1 |
| sportbike | 1305 | 37.0 | 72.8 | 39.1 | 78.1 | 79.2 |

The three small engines idle at 61 dB(A) and the block is the whole of it: the pipe is 15 dB below. The block's
1 to 4 kHz octaves sit at 56 to 57 dB (unweighted) and do not change with load (the block reads 60 dB(A) at idle,
5, 10 and 25 % load on the economy car), so this is Cody's ticking and rattle: the structure's response to the
combustion pressure rise (6 bar per degree at idle), always present. The body is the pipe at 63 to 250 Hz (62 to 69 dB
unweighted on the small cars), 15 to 20 dB under the block in A-weighting. The pickup and the sportbike already idle at
MAP 37 to 40 kPa with a pipe at 80 dB(A) and are not thin. So the thin idle is the three small petrol engines, and
the pipe's weakness there is the charge. Side and 3 m behind were not measured: `--car-fronts` gives front and rear
taps only.

### Why the charge is small

Per firing, the economy model burns about 4 mg of fuel and traps 70 mg of gas, 14 % residual. A 1.3 litre engine at
28 to 42 kPa traps about 134 mg per cylinder and burns about 5.6 mg per firing at a published idle fuel flow. The
fuel is the same; the trapped mass is twice as much. So the model's gap is not fresh charge: a real idle runs on a
charge that is roughly half exhaust and backflow dilution (a fresh share of 0.5 to 0.6), and the model's 14 % residual
makes a charge that is fresh and small. That dilution is the missing term, and it is not built: it is set by valve
overlap and the intake and exhaust pressures, and it needs the valve events of each engine as data. This is my
reading of the Jimny and Heywood figures, not a cited number.

What the sources do name is a loss the model leaves out. A real engine at idle also carries its alternator. The model
had friction (FMEP 1.22 bar) and pumping (PMEP -0.85 bar) only.

### The lever (Accessories)

`LabLevers.Accessories` (`LAB_ACCESSORIES=1`) adds the alternator's torque at the crank: the machine's electrical load
over the alternator's efficiency, as a constant-power load, so the torque falls as 1 over the shaft speed. Efficiency
runs from 61 % at 1,800 alternator rpm down by 0.16 over 4,200 rpm (Perreault), clamped to 40 to 61 %; the alternator is
unexcited below 500 alternator rpm. `EngineProfile.ElectricalLoadW` (200 W on the cars and pickups, 0 elsewhere) and
`AlternatorRatio` (2.4) are data about the machine. Code: `EngineSynth.AccessoryTorque` and the friction line in the
crank dynamics; `Friction()` and the heat calibration are untouched.

Measured, lever off then on (`--load-sweep`, zero brake torque):
- i4_economy at 749 rpm: MAP 15.6 to 18.1 kPa, trapped 70 to 79 mg, residual 14.3 to 11.6 %, pressure at exhaust
  opening 0.82 to 0.95 bar, tailpipe 45.7 to 40.6 dB(A) (down 5), whole 61.0 to 60.9.
- i4_midsize 750: MAP 14.4 to 15.1, tailpipe 50.3 to 49.5. v6 681: MAP 15.9 to 17.4, pipe 44.1 to 43.6. pickup_v8 and
  sportbike: no change (the sportbike has no load; the pickup idles above the null).
- 2,000 rpm no load: MAP up 0.5 to 0.8 kPa, whole within 0.6 dB. 3,500 and 4,100 rpm: within 0.3 dB.
- Full load: within 0.5 dB on the pipe on every preset and rpm; the whole moved +0.8 (economy 3,563 rpm) and +1.3
  (midsize 3,568 rpm), which is the sweep's own spread (the pipe at those rows moved under 0.3).
- With BurnHeatsPipe and FuelCut also on (economy, v6, pickup, idle and 2,000 rpm): the same, idle pipe 45.3 to 41.6 on
  the economy car.
- Stationary card (`--exhaust-cards`, now reading the env levers): economy 70.5 to 71.3 dB(A), midsize 75.0 to 74.0,
  v6 78.9 to 78.9, pickup 91.1 to 91.2, diesel 64.9 to 65.2. The deficit against type approval does not close.
- The no-load dip at 2,000 to 2,800 rpm does not close.

Why the pipe falls at idle: the pulse is proportional to the pressure at exhaust opening less the back pressure, and
the idle sits just under the null at about 1.1 bar. Raising the charge raises the opening pressure toward the null
from below, so the pulse gets smaller before it grows. Only a charge that carries the opening pressure well over the
null, as 28 to 42 kPa with twice the trapped mass would, makes the body. The alternator alone moves the idle the wrong
way for the tailpipe and by 2.4 kPa for the charge.

Idle steadiness: rpm held at 749 to 751 in every sweep row; the idle governor does not hunt with the lever on.

The stage 3B tests with the lever on (a temporary environment hook in the engine, not committed): TwoOutletMachine and
Cabin pass (TheIntakeVoiceCarriesSomethingWorthHearing included); CarFrontTests.AnIdlingHatchbackIsLouderInFrontThanBehind
fails, front minus behind 4.8 dB against the 6 to 14 dB range (the idle tailpipe at the rear is quieter, which the lever
causes); CityFleetVoiceTests.EveryCityVehicleSoundsAsApproved fails on i4_turbo, 0.3 to 0.4 dB over the approved table.
With the lever off all five pass.

Verdict: the lever is real physics and off by default, and does not give the idle its body. The next term is the
residual and backflow dilution at low manifold pressure.

Guards: the CLAUDE.md list (194), the four replays plain and with DOTNET_PROCESSOR_COUNT=4 (36 each), the engine and
exhaust classes (131 passed, 1 skipped, 1 failed: `VehicleMotionTests.APresetBecomesTheRightKindOfThing`, which fails on
main). Five builds at 0 warnings. No wire type, door or stream file is touched and the lever is off; the two wire-bytes guards
pass and RenderFingerprint, EmitterStreamReplay and the replays are unchanged. The door fingerprint (d163818bf3ff) is
unchanged. The wire hash is not: the alternator figures went into OpenFPS.Sound/Engines.cs, which the hash reads, and it moved
from d1569359043b to a4a488a085f2 (read from the build later; no tool printing it was run then). Sections 16 to 19 call
d1569359043b unchanged; read that as a4a488a085f2. The server and the Windows client deploy together at the next push.

## 13. The idle's charge and its ticking

The economy car idles with a charge about half a real idle's and sounds like ticking and an upper-end rattle. Section 12
named the missing term as residual and backflow dilution at low manifold pressure. This section measures the residual
against a published card, names the term that is off, builds one rule behind a lab lever, and says why it is not the answer.

### The card

Fox, Cheng and Heywood (SAE 931025) give the residual mass fraction as
y = 1.266 * OF/N * (Pi/Pe)^-0.87 * sqrt|Pe - Pi| + 0.632 * (phi * Pi/Pe)^-0.74 / rc,
with OF the overlap factor (valve overlap degrees times the smaller valve's flow area over the bore swept volume), N rpm,
Pi and Pe the intake and exhaust pressure in kPa and rc the compression ratio. The paper itself was not reachable; the
form is read from a thesis that quotes it (Jain 2025, TU Delft), the units are assumed (degrees, cm, cm3 per cylinder, rpm,
kPa), and the card is firm only for OF 0.52 to 1.43. The presets' overlap factors come out at 0.000 to 0.03, far below that
range, so the first term is nil and the card reads as the clearance term alone: 25 % at 15 kPa on the economy and midsize
cars, 24 % on the V6, 22 % on the pickup, 20 % on the sportbike, 16 % and 15 % on the diesel and the bus. `--residual-card`
prints it. Read it as "about a quarter at a throttled idle", not as a figure to fit to.

### Model against the card (lever off), idle

| Preset | MAP kPa | Trapped mg | Residual | Card at 15 kPa |
|---|---|---|---|---|
| i4_economy | 15.6 | 70 | 14.3 % | 25 % |
| i4_midsize | 14.4 | 101 | 16.0 % | 25 % |
| v6 | 15.9 | 102 | 19.5 % | 24 % |
| pickup_v8 | 18.2 | 130 | 32.5 % | 22 % |
| sportbike | 36.9 | 92 | 27.5 % | 20 % |
| diesel_i4 | 101 | 798 | 4.8 % | not a throttled engine |
| transit_bus | 101 | 1444 | 4.6 % | not a throttled engine |

The three throttled cars sit 5 to 11 points under the card; the pickup and the sportbike sit over it. Nothing here is per
preset: they differ by overlap, compression ratio and MAP.

### The term that is off

The residual is the burnt mass left in the cylinder when the intake valve closes. At TDC on the economy car the retained
exhaust is 10.7 mg at 1356 K and 0.99 bar. A real engine's retained exhaust at TDC is about 900 to 1000 K, because the
gas has been cooling against the head, piston and ports for the whole exhaust stroke. The model's cylinder wall heat
(`WallHeat`) acts only with both valves shut, so while the exhaust valve is open the gas loses nothing to the walls and
the retained charge is too hot and too thin. The overlap flows are small (the exhaust valve returns 1.5 mg, the intake takes
2.5 mg out over 2.5 ms) and the runner carry behaves as designed; they are not the term.

### The rule: lab lever GasExchangeHeat

`LabLevers.GasExchangeHeat` (`LAB_GASHEAT=1`, off by default) applies Woschni's gas-exchange form of the heat-transfer
coefficient while either valve is open: the constant 6.18 times the mean piston speed, with no combustion term, the same
rule that `WallHeat` uses with both valves shut (there 2.28 times the piston speed plus the combustion term). One rule,
no level, no constant per preset, no branch on idle. The correlation is the test.

On the economy car at idle: TDC temperature 1356 K to 954 K, retained mass 10.7 to 15.1 mg, residual 14.3 to 17.7 %
(card 25 %), MAP 15.6 to 16.9 kPa, trapped mass 70 to 75.5 mg. The other throttled presets move the same way, by 0.6 to 4
points of residual at idle; the diesel and the bus, which are unthrottled, do not move (4.8 to 4.9 and 4.6 to 4.6). Idle
rpm holds 749 to 751 in every row; the idle controller does not hunt and nothing misfires.

With wall heat on in the game (2026-12-02) the base moves: the v6's idle residual is 36 % with this lever off and 29 %
with it on, so the two heat terms are not yet one law. `IdleResidualTests` holds wall heat off to test this lever alone.

### Why it is not the answer: the pipe falls

The economy car's idle tailpipe goes from 45.7 to 40.7 dB(A) with the lever on, the wrong way for the body of the idle.
The pipe's pulse follows the cylinder pressure at exhaust opening less the back pressure (about 1.1 bar); the idle's
pressure there is 0.82 bar, below the blowdown null, so a cooler, fuller charge that lifts it to 0.87 bar moves the cylinder
toward the null and the pulse shrinks before it grows. Brackets on the economy idle, diagnosis only, none left in the code:

| Case | MAP | Pressure at exhaust opening | Pipe, dB(A) |
|---|---|---|---|
| base | 15.6 kPa | 0.82 bar | 45.7 |
| residual held at 25 % | about 20 kPa | 1.02 bar | 36.4 |
| spark 10 degrees | 17.0 kPa | 0.93 bar | 41.5 |
| LAB_WALL | 18.2 kPa | 0.75 bar | 47.9 |
| WALL, GASHEAT, ACCESSORIES and spark 10 together | 20.5 kPa | 1.01 bar | 34.2 |
| load row at MAP 29.9 kPa | 29.9 kPa | 1.43 bar | 52.1 |
| load row at MAP 42.9 kPa | 42.9 kPa | 2.05 bar | 58.6 |

The dip is a passing stage. At a real idle's MAP (28 to 42 kPa) the pipe would be 52 to 60 dB(A), 7 to 15 dB over today.
No term tried takes MAP past about 21 kPa; at 30 to 40 kPa the model still has 1.2 to 3 bar of net IMEP to spare, so the
next question is the gross indicated efficiency and the idle losses, not the residual. That is not this task.

Spark: the model idles at about 19 degrees BTDC before the idle trim (`SparkAngle`). Real idle timing from Suzuki service
manuals is about 5 to 17 degrees (Swift G13 9 to 15, Vitara J20 5 to 15, Grand Vitara M16 7 to 17; initial 5 plus or minus
3); the M13A figure was not found. Retarding to 10 degrees lifts MAP only to 17.0 kPa and drops the pipe 4 dB, as the table
shows. It is a candidate for a sourced rule, not changed here.

### Full load, 2000 rpm, stationary card (lever on against off)

Full load at idle rpm moves 0.6 dB on the economy pipe (66.7 to 66.1 at 760 rpm), over the 0.5 dB limit. At 2000 rpm the
full-load pipe moves 0.0 to 0.8 dB on every preset (economy 73.7 to 73.5, midsize 76.4 to 76.2, v6 75.0 to 74.9, pickup
92.0 to 91.6, sportbike 84.1 to 83.8, diesel 75.3 to 75.2, bus 90.0 to 89.2). The diesel at 3664 rpm moves 3.8 dB because
its turbo held 197 kPa off and 239 kPa on; that row is the boost, not the rule. Torque rises 1 to 6 Nm (economy 166.1 to
168.9 Nm at 760 rpm) because the cooler gas exchange fills the cylinder 1 to 2 % more (trapped 443 to 449 mg). My reading,
not measured: the gas is cooled through blowdown and the exhaust stroke, so the blowdown pulse is smaller. Reported, not tuned.

No-load 2000 rpm rows, the proxy for the 50 km/h cruise (a cruise check was not run separately), pipe dB(A) off to on:
economy 60.7 to 60.7, midsize 68.5 to 65.6, v6 65.3 to 63.4, pickup 79.6 to 80.2, sportbike 78.3 to 78.1, diesel 62.1 to
62.0, bus 81.0 to 80.3. Midsize and V6 move more than 1 dB; the midsize zero-torque point itself shifts (MAP 12.0 to 13.6).

The ISO 5130 stationary card at three quarters of rated rpm (`--exhaust-cards`), pipe dB(A) off to on: economy 70.5 to
71.6, midsize 75.0 to 74.0, v6 78.9 to 79.4, pickup pipe 1 87.6 to 88.3 and pipe 2 89.0 to 92.0, diesel 64.9 to 64.9,
sportbike 87.5 to 87.1, bus 81.1 to 81.0. The pickup's second pipe moves 3 dB. The lever is off in the game, so none of this
reaches a sound; it is the cost of turning the rule on.

The five stage 3B tests with the lever on (a temporary hook, removed): CarFrontTests, TwoOutletMachineTests (with
TheIntakeVoiceCarriesSomethingWorthHearing) and CabinTests pass; CityFleetVoiceTests.EveryCityVehicleSoundsAsApproved fails
because at least eleven city vehicles move against the approved table, by up to 2.1 dB (i4_turbo low band 91.3 against
89.2, vtwin_slipon low 97.7 against 95.8, police_interceptor low 80.8 against 78.9). With the lever off all five pass.
Turning the rule on would mean approving the fleet again by ear.

### Part B: where the 1 to 4 kHz shelf comes from

`--load-sweep idleparts <preset> rpms=idle,2000` splits the block's output at 1 m by octave and by part. At idle,
A-weighted, the block's 1 kHz, 2 kHz and 4 kHz octaves are 57.3, 56.6 and 50.5 dB on the economy car, 56.1, 56.9 and 50.9
on the midsize and 56.6, 58.2 and 52.4 on the V6. The valve part has 57.3, 56.6 and 50.5 on the economy car in the same
octaves (57.6, 55.4, 49.1 unweighted), so the valve part is the shelf: it equals the block there to within 0.1 dB. Knock is
4 dB in those octaves, thud is below -35 dB above 1 kHz, the accessory whine is two tones near 250 and 500 Hz, and the
remainder is below -80 dB. Overall A-weighted the valves are 60.8 dB of the block's 60.8. At 2000 rpm the valves are 66.8
of 66.9 (midsize 66.8 of 66.9, V6 68.1 of 68.2) and the knock 24.5, 22.7 and 23.1.

Against docs/ENGINE_MECHANICAL_SOURCES.md: Kanda's chart gives the valvetrain 4.2 % of the engine's mechanical noise, and
seating noise goes with rpm squared. The model's valve part is the whole block at idle and 99 % of it at 2000 rpm, where
4.2 % would be 14 dB below it; the other mechanical parts are not at their Kanda shares either, so the ratio is not a
direct test, but the shelf is the valve part alone. The rise from 750 to 2000 rpm is 6.0 dB on the economy valve part
against 8.5 dB for a power that goes as rpm squared, so the level is not being driven by the seating law. This is measured
and reported only. No fix is built: a sourced rule for how loud the valve part is against the combustion and thud parts at
idle is the next piece, and it would move every approved idle.

### Part C: the midsize car stalled on coasting to idle with the fuel cut

The i4_midsize coast-to-idle with `BurnHeatsPipe` and `FuelCut` on and `Accessories` off died (peak -37.7 dBFS), while with
`Accessories` on it idled. The cause was not the restore threshold. The cut engaged on the start flare (pedal shut, rpm above
idle + 700), and the idle air controller's integral wound down to zero through the cut, so when the car pulled away at about
2.2 s the plate was shut and the engine died. The fix is in the fuel cut's rule: `_idleIntegral` holds while the fuel is cut,
as an engine computer holds its idle valve on deceleration. It is a rule on the controller, not on a preset.
`ExhaustOverrunTests.ACarPullsAwayAfterAStartFlareWithTheCutOn` fails without it (rpm 0) and passes with it. Coast-to-idle
with both levers on now: midsize starts at 3866 rpm and its lowest is 619, economy 4509 and 678, pickup 3328 and 327. The
pickup dips under idle with and without the cut; that is the queued restore-dip item, not this one. The fix is in the
earlier commit 8ca54c69 and acts only with `FuelCut` on, which is off by default.

### Guards, wire hash and door fingerprint

Run with the lever off: the CLAUDE.md guard list and the new IdleResidualTests (198 passed), the four physics replays one by
one (DrivingReplayTests, RailReplayTests, MovementReplayTests, PhysicsCrossMachine), plain and with
`-e DOTNET_PROCESSOR_COUNT=4` (36 each, all passed), and the engine and exhaust classes (152 passed, 2 skipped, 1 failed:
`VehicleMotionTests.APresetBecomesTheRightKindOfThing`, which fails on main). The server, GTK client, AudioLab, Tests and
the Windows client (`-p:EnableWindowsTargeting=true`) build at 0 warnings. The wire hash (d1569359043b) and the door
fingerprint (d163818bf3ff) are unchanged: no wire type, door or stream file is touched, the lever and the fuel cut are off
by default, and WorldWireBytes, EnvironmentWireBytes and RenderFingerprint pass; no tool printing the two values was run.
No render could change in the game. No renders were made, since nothing lifts the pipe.

## 14. The idle's work and losses

Question: why does the model idle on half a real engine's air (zero-torque MAP 14 to 18 kPa against 28 to 42)? Answer: no
single term could be shown wrong against a figure I could read, so nothing is built; the balance, the two terms that look
wrong in opposite directions, and what is needed to settle them are below. New instrument: `--load-sweep <presets>
idlebalance rpms=idle` prints each term per cycle in bar at the zero-torque throttle (levers from the environment).

### Published figures read

- Friction by sub-assembly, motored, 1000 rpm, oil at 90 C (Lubricants 2019, 7, 105, "Investigations of the Friction Losses of
  Different Engine Concepts, Part 2", read in full in the open-access PDF, sections 3.1 to 3.3). Gasoline engine 2 (1.99 L,
  CR 8.6): valve train with timing drive and seals 0.16 bar; main bearings 0.07; big ends about 0.03; piston group about
  0.13 to 0.17 (gasoline engine 1, 1.78 L, 0.17 at 1000 rpm motored, 90 C). Together about 0.4 bar. It leaves out the oil pump,
  water pump and alternator. The same paper shows load raising each part: piston group 0.17 motored to 0.35 at 40 bar peak
  pressure and 1000 rpm; main bearings 0.05 to 0.31 at 70 bar; so friction is not a load-free constant.
- Idle fuel (ORNL Fact of the Week #861, Argonne data, no load, accessories off): 2.0 L compacts 0.16 and 0.17 gal/h, which is
  0.61 to 0.64 L/h or 0.31 L/h per litre; a 2.5 L sedan about 1.0 L/h.
- Not found: FMEP at idle from SAE 890836 (Patton, Nitschke, Heywood) or SAE 2003-01-0725 (Sandoval and Heywood), both paywalled;
  the MIT thesis behind the latter answered 429 and was not read. PMEP at idle, gross and net IMEP at idle, and idle combustion
  (burn duration, cycle-to-cycle variation, combustion efficiency) were not found in anything I could read. The Suzuki idle
  MAP and timing are from sections 12 and 13.

### The model's balance at idle (lever off, bar per cycle)

| preset | MAP kPa | fuel (44 MJ/kg) | heat released | gross | pumping | friction const | friction per rpm | accessories | net |
|---|---|---|---|---|---|---|---|---|---|
| i4_economy 750 rpm | 15.7 | 4.20 | 4.02 | 1.88 | -0.85 | 0.96 | 0.27 | 0 | -0.19 |
| i4_midsize 751 rpm | 14.4 | 3.79 | 3.54 | 1.64 | -0.86 | 0.61 | 0.17 | 0 | -0.01 |
| v6 681 rpm | 15.9 | 3.98 | 4.13 | 1.87 | -0.85 | 0.97 | 0.24 | 0 | -0.19 |

The wall heat is not in the default model: heat released less gross (2.1 to 2.3 bar) is everything the exhaust carries.
Gross indicated efficiency (gross over fuel) is 43 to 47 %. Fuel per litre matches ORNL (model 0.26 to 0.29 L/h per litre
against 0.31), so the fresh charge is not the error. With `LAB_WALL=1` the economy car goes to MAP 18.2 kPa, fuel 4.83, gross
1.98, gross over fuel 41 %; with `LAB_ACCESSORIES=1` MAP 18.1 kPa, gross 2.24, accessories 0.33, 46 %.

### What is off, and why it is not built

- The gross indicated efficiency at idle, 43 to 47 % (39 to 43 % with the wall heat), is higher than a petrol engine at a
  throttled, retarded, dilute idle can give; it is the model's full-load calibration (`_heatScale`) carried to a point where
  real heat loss, burn time and combustion efficiency are all worse. I have no read figure for it, so it is a candidate only.
- The friction, 1.22 bar on the economy car, is about three times the 0.4 bar the sub-assemblies add up to, and it is
  load-free while the paper shows it rising with load. A friction that rises with peak pressure would lower the idle's
  friction but would also lower the throttle and the MAP the idle needs, the wrong way for the ear. It would also move full
  load unless each profile's constants were refitted, and a refit per profile is a per-preset number.
- Ruled out as the one cause: fuel (matches), accessories and wall heat and gas-exchange heat (MAP 18 to 21 kPa at most), the
  residual (14 to 17 % against about 25 %, worth about 15 % of density).
- The two errors pull opposite ways: lower friction wants less air, a lower efficiency wants more. Fixing either alone could
  move the idle further from a real one, so neither was built. The way forward is a heat-loss law at idle fitted to a sourced
  indicated-efficiency curve plus a load-dependent friction from SAE 890836, built together behind one lever; it needs those
  figures, which I could not read.

No lever, test or render changed; no game sound, stream, wire hash or door fingerprint moves.

### What the idle fuel pins (added on merge)

- At idle the net work is zero, so with the fuel held to the ORNL figure, gross work equals friction plus pumping. The
  efficiency and the friction are then one finding, not two that pull apart: if the friction is near the paper's 0.4 bar
  plus the pumps and alternator (about 0.6 bar, the pumps unsourced), the gross must fall to about 1.3 to 1.5 bar, an
  indicated efficiency of about 30 to 35 % on the same fuel. Fixing both together moves the fuel little.
- The fuel also pins the MAP, through the fill. The economy car's 4.20 bar of fuel is 9.5 mg per litre per cycle, 140 mg of
  air, about 0.8 of what the manifold's density at 15.7 kPa would put in. The ORNL fuel at the Suzuki manual's 28 to 42 kPa
  would mean a fill of 0.3 to 0.45. Either a real idle fills its cylinders far worse than the model does (more residual,
  more backflow in the overlap, a hotter charge), or the two figures belong to engines and conditions too different to
  compare. Correcting the efficiency and friction at fixed fuel does not raise the MAP.
- For the pipe, the pressure at exhaust opening follows the charge's pressure (the MAP times the fill) and the share of
  its heat left unconverted. A lower efficiency leaves more in the gas, so the pipe moves toward the blowdown null at
  1.1 bar before it rises past it.
- The next figure is one engine's own idle data: MAP, air mass flow (MAF, g/s) and injection time together, from a service
  manual's data list or a published OBD log. That gives the real fill at idle against the model's 0.8. Until that pair is
  read, neither the losses nor the fill should be changed.
- Units of Fox's overlap factor, checked: the thesis quotes a valid range of 0.52 to 1.43. In metres the presets come out
  100 times larger than in the centimetres used above: economy and midsize 0.0 to 0.1, v6 0.3, pickup 0.9, sports bike
  3.2. The small cars' residual card stays about 25 % either way; the pickup and the sports bike would read a few per cent
  higher.

## 15. One real idle

Question: do real small petrol engines idle on the model's air (MAP 14 to 16 kPa, fill 0.8), and is a real idle's exhaust-opening
pressure above the blowdown null (about 1.1 bar)? Answer: real idles run at MAP 22 to 28 kPa on a fill of 0.37 to 0.53, but on
about the same fuel and 10 to 35 % less air per litre than the model; the cylinder pressure at exhaust opening was not found. Nothing
is built and OpenFPS.Sound is unchanged.

### Figures read (engine, conditions, source, part read)

All from the US EPA National Vehicle and Fuel Emissions Laboratory engine-benchmarking data packages (public steady-state engine
maps, Tier 2 fuel, warm engine, "Steady State" sheet of each Test Data workbook: speed, torque, MAP, air by laminar flow element, fuel
by meter, lambda). Fill is air per cycle (g/s times 120 over rpm) over manifold density at 300 K (MAP over 287.05 times 300) times
the displacement; at 320 K every fill is 6 % lower. "Stoich" means air taken from fuel flow times lambda times 14.3, because the
Mazda's air meter reads 11 to 13 to 1 at low flow against 14.3 at load (it under-reads about 20 % at idle flow).

| Engine | rpm, torque | MAP kPa | air g/s | fuel g/s | fill, measured air | fill, stoich air | fuel mg/L/cycle | air g/s/L |
|---|---|---|---|---|---|---|---|---|
| Mazda 2.0 L SkyActiv, 14:1 (package dated 2018-03) | 848, 2.5 Nm | 25.5 | 1.54 | 0.136 | 0.37 | 0.47 | 9.6 | 0.77 |
| same | 922, 1.4 Nm | 25.2 | 1.71 | 0.143 | 0.38 | 0.46 | 9.3 | 0.86 |
| same | 997, 2.1 Nm | 24.5 | 1.93 | 0.160 | 0.41 | 0.48 | 9.6 | 0.97 |
| same | 1247, -0.1 Nm | 22.4 | 2.29 | 0.182 | 0.42 | 0.48 | 8.8 | 1.15 |
| Toyota 2.5 L A25A-FKS (package dated 2020-07) | 807, 1.1 Nm | 22.1 | not read | 0.155 | not read | 0.53 | 9.3 | 0.91 (stoich) |
| Toyota A25A-FKS | 777, 3.5 Nm | 22.3 | not read | 0.155 | not read | about 0.53 | 9.6 | about 0.9 (stoich) |
| Chevrolet 2.5 L Ecotec LCV (Malibu), earlier read | 1000, 28 Nm | 38.5 | 5.12 | | 0.55 | | 0.32 to 0.45 L/h per L | 2.05 |

The Mazda's zero-torque MAP, read down its load line at 848 rpm (2.5, 10, 20 Nm: 25.5, 29.9, 37.6 kPa), is about 25 kPa; the
Toyota's is 22 kPa at 807 rpm. The Suzuki manuals (earlier, 26 to 48 kPa) agree. Fuel per litre per cycle is 9.3 to 9.6 mg on both
engines: the same as ORNL's idle fuel (about 10.2 at 750 rpm) and the model's 8.6 to 9.5. So the earlier two figures do not
disagree about fuel; they disagree about MAP because MAP is what the real engine needs to pass its air, not what the fuel pins.

The Mazda's motoring sheet gives the load a real engine's idle must carry as well: zero fuel at 894 rpm, -5.3 Nm (BMEP -0.34 bar,
cold-ish test cell), -10.6 Nm at 1015 rpm (-0.67 bar); this is net motored friction plus pumping at wide-open-ish closed throttle,
the same order as the model's net of -0.5 to -0.9 bar at overrun. Not read in detail.

### Not found

- Cylinder pressure at idle (exhaust-opening pressure, peak and its angle, IMEP): no indicator trace at idle or the lightest load
  in any open source I could reach. The EPA packages hold none (no cylinder-pressure channels in the steady-state sheets, the
  FEV reports and the SAE 2015-01-1140 and 2019-01-0249 papers give none); a web search turned up only method papers.
- Indicated efficiency at idle: none. Net brake figures exist (Mazda BTE 3.9 % at 848 rpm, 2.5 Nm) but brake efficiency at
  zero torque says nothing about gross indicated efficiency.
- Injection time with injector flow: not given in the packages (the "Injector Fuel Flow" column is a calibration estimate and at
  idle differs from the fuel meter by 10 to 40 %, so the fuel meter was used).
- A service-manual data list with MAF and MAP on one warm idle for one engine of 1.0 to 3.5 L, other than those above, was not
  reached (manual sites refused or truncated).

### The model, same measures

`--load-sweep i4_economy i4_midsize v6 [gasexchange | idlebalance] rpms=idle`, zero-torque throttle, levers off (default sweep, at
749, 750 and 681 rpm). Fresh air is trapped mass times (1 - residual); fill is fresh air over manifold density at 300 K times the
displacement.

| | model i4_economy 1.60 L | model i4_midsize 2.49 L | model v6 3.46 L | real (Mazda 2.0, Toyota 2.5) |
|---|---|---|---|---|
| MAP kPa | 15.6 | 14.4 | 15.9 | 22 to 28 |
| fill | 0.83 | 0.81 | 0.77 | 0.37 to 0.53 |
| fuel mg/L/cycle | 9.5 | 8.6 | 9.1 | 9.3 to 9.6 |
| air g/s/L (at the model's rpm; real read near 850) | 0.94 | 0.85 | 0.81 | 0.77 (0.68 scaled to 750 rpm); stoich 0.91 at 807 |
| pressure at exhaust opening, bar | 0.82 | 0.74 | 0.89 | not found |
| peak pressure, bar | 6.3 | 5.5 | 5.7 | not found |
| gross indicated efficiency | 45 % | 43 % | 47 % | not found |

Fuel is not off. MAP is low by 7 to 13 kPa (a real idle's is 1.5 to 1.8 times the model's). Fill is high by a factor of 1.6 to 2.2
against the measured-air Mazda and 1.5 to 1.6 against the stoich-air figures. The model's air per litre is 10 to 38 % above the
Mazda's measured air and within about 5 % of the Toyota's stoich figure: the model passes about the right air and
needs a manifold pressure half of what a real engine has to pass it. Trapped mass in the cylinder (fill times MAP) is the same
in model and real to within 10 %, so the cylinder's own pressure at intake closing is of the same order; the difference sits in what
the real engine does between manifold and cylinder, which the model's gas exchange does not show (the model's intake valve and
port are less restrictive, or its trapped charge is larger relative to the air it passes: trapped 14 to 19 % residual, a real
residual card says about 25 %).

### Verdict

- Off: MAP (low by 7 to 13 kPa, a ratio of 0.5 to 0.65) and fill (0.8 against 0.4 to 0.5). Not off: fuel per litre per cycle; air
  per litre within about 10 to 40 %.
- Exhaust-opening pressure at idle against the 1.1 bar null: not measured. By the trapped-mass argument above the real cylinder
  holds about the model's mass and so reaches about the model's 0.75 to 0.9 bar if its burn and heat loss are alike, which puts it
  below the null and the idle pulse negative; but a lower real gross efficiency (the section 14 finding: 30 to 35 % implied,
  model 43 to 47 %) leaves more heat in the gas at exhaust opening and would lift the pressure above the model's. These pull in
  opposite directions and no trace settles it. I cannot say the real pulse is positive or negative.
- No law named wrong. The one place to look, should the pipe be settled, is not the idle fuel but the intake: the real engine
  holds twice the manifold pressure for the same air, so something between plenum and cylinder (valve lift and timing at idle,
  the throttle's leakage, late intake closing) passes less per kPa than the model's intake does. What would settle it: a
  warm-idle cylinder-pressure trace (any engine of 1 to 3.5 L, with MAP) from a thesis or an SAE paper behind the paywall.

Downloads for this section are in `research_notes/One real idle/dl/` (not committed).

## 16. The idle by octave (research and measurement, no sound change)

Why: Cody (2026-11-29) hears the economy car's idle as only the ticking and the upper-end rattle, and expects the engine with full
body. This section sets the model's idle beside every real idle spectrum I could find, by octave, and says which bands are short.

### What was found

One source of idle spectra for ordinary petrol cars, and it is not an engine paper:

- Volpe / NHTSA, "Quieter Cars and the Safety of Blind Pedestrians", Phase 2 final report (Table 39 "Idle A-weighted levels, dB(A), ICE vehicles, measured (uncorrected)"): 19 internal-combustion cars and light trucks, one-third
  octave bands 12.5 Hz to 10 kHz, stationary and warm, measured to SAE J2889-1: microphone line at the front of the vehicle,
  2 m either side of the centreline, 1.2 m up (the report's Figure 3), on an asphalt test pad. The Phase 1 report gives the same cars
  as bar charts at 3.66 m. Engines are 1.4 to 5.7 L, four to eight cylinders, so the table is a fleet, not one engine. I added the
  third octaves into octaves by energy (the script is in the ignored downloads). Its overall idle level is 52.6 to 60.1 dB(A),
  median 55.4.

Not found, after the Volpe, SAE, Acta Acustica and B&K Technical Review searches:

- No whole-engine idle spectrum on a test bed at 1 m (octave or sound power). Bench papers give loaded or run-up levels, never a warm idle.
- No tailpipe spectrum at 0.5 m at idle for a petrol car.
- No source breakdown of a running idle by band (combustion, mechanical, intake, exhaust, fan, accessories). The old rules of thumb
  (combustion and mechanical noise each about equal at idle on a petrol engine) have no octave split behind them that I could open.
  So what fills 125 to 500 Hz at idle is not known to me from a figure; the table below says only how much is missing.

### The model against the fleet

Model: `--load-sweep idlebands <preset> rpms=idle`, whole voice, A-weighted, at 1 m in free field, taken down 6.0 dB to 2 m by the
inverse-square law. Real: the Volpe fleet median at 2 m, which lies on pavement (up to 3 to 6 dB of ground reflection the model does
not have) and above an ambient floor of 30 to 40 dB(A) that props up the lowest bands (63 to 250 Hz): there the real figure is an upper
bound on the car, so the shortfall below is a lower bound. All dB(A).

| band | real min / median / max | i4_economy | i4_midsize | v6 | part that makes the model's band |
|---|---|---|---|---|---|
| 63 Hz | 32.5 / 35.5 / 37.1 | 27.1 (-8.4) | 33.5 (-2.0) | 18.4 (-17.1) | pipe firing harmonics; thud is 22 dB at 1 m |
| 125 Hz | 37.9 / 40.7 / 46.8 | 23.9 (-16.8) | 30.2 (-10.5) | 24.1 (-16.6) | pipe; block 16 dB at 1 m |
| 250 Hz | 40.1 / 42.8 / 45.4 | 38.6 (-4.2) | 43.0 (+0.2) | 37.8 (-5.0) | pipe 44, accessory whine 32, block 33 |
| 500 Hz | 43.9 / 46.9 / 50.7 | 40.7 (-6.2) | 42.9 (-4.0) | 44.0 (-2.9) | valves 46 to 50, pipe 35 to 42 |
| 1 kHz | 46.1 / 51.3 / 53.8 | 51.4 (+0.1) | 50.2 (-1.1) | 50.6 (-0.7) | valves |
| 2 kHz | 46.4 / 49.6 / 55.4 | 50.6 (+1.0) | 51.0 (+1.4) | 52.3 (+2.7) | valves |
| 4 kHz | 44.3 / 47.3 / 54.9 | 44.9 (-2.4) | 46.0 (-1.3) | 46.9 (-0.4) | valves, then intake |
| 8 kHz | 35.0 / 39.7 / 48.7 | 35.0 (-4.7) | 39.3 (-0.4) | 38.6 (-1.1) | intake (41 dB at 1 m; block 30) |
| overall | 52.6 / 55.4 / 60.1 | 55.0 | 55.6 | 55.1 | |

Numbers in brackets are model minus real median. The model's overall level is right on all three presets, as is everything from 1 to
4 kHz (within 3 dB). The ticking and rattle Cody hears are therefore not too loud: they are the right size, and the body under them is
short.

### The bands that are off

- 125 Hz: 10 to 17 dB short on every preset. The model has here only the tailpipe's firing harmonics (the 5th harmonic of the 25 Hz
  firing frequency on a four) and 15 dB of block. Real idle has 38 to 47 dB(A) here with the pad's ambient at about 35, so at least
  10 dB is missing even on the fleet's quietest car, and more against the loudest.
- 63 Hz: short by 2 (midsize) to 17 dB (v6). The v6 fires at 34 Hz at 681 rpm, so only the second firing harmonic (68 Hz) falls in this octave and it is weak there, so this band swings with the engine. It lies below the ambient floor, so I would not weigh it.
- 250 to 500 Hz: 3 to 6 dB short on the economy four and the v6. Midsize is on the median at 250 Hz.
- 8 kHz, economy only: 4.7 dB short; the airbox takes 13 dB off its intake, a pinned figure, so I leave it.

### Which real source is missing, and where it would live

I have no figure that apportions the real idle, so these are candidates, ordered by how well the model's own structure points at them.
The model is built so that the block part is one anchored mechanism sum, which is why nothing breaks the 125 to 500 Hz gap but the pipe:

1. Combustion noise through the block below 500 Hz. The thud is the cylinder pressure low-passed at 180 Hz
   (`OpenFPS.Sound/Core/Engine/EngineSynth.cs:429`, `:1152`) and, in the lab path, the textbook structure and radiation chain
   (`:1168`) that falls at 6 dB per octave above its mode; at 125 Hz it is 15 dB at 1 m on the economy four and 0.8 dB at 250 Hz. The
   real law is the Anderton / AVL combustion-noise spectrum: broad, falling at about 10 dB per octave from a peak near 200 to 400 Hz
   at idle, rather than a low-pass cut at 180 Hz. The pressure rise at idle is also uncertain (section 15: the model's fill is
   double, its manifold pressure half), so this source and the open fill question may be one finding.
2. Mechanical and accessory noise, 125 to 500 Hz: the crank and cam drive, the oil pump and the alternator. The model has the accessory
   whine as a two-tone at 250 and 500 Hz only (`EngineSynth.cs:1204-1210`, `AccessoryWhineOrder`, 32 dB at 1 m) and nothing broadband
   below the valves' shelf (`:1186`).
3. Cooling fan and radiator: idle warm, the model's fan is off (0.00 of full speed in `--car-fronts`; `CoolingFan` and `ElectricFan` in
   `OpenFPS.Sound/Vehicles.cs:786-893`). A real electric fan cycles on in the fleet's tests, with a blade-pass hum and broadband at
   100 to 500 Hz. This would add to the real figure, not the model's, and is a reason the real median is a little high.
4. The exhaust shell and the body (radiated from the underbody and the catalyst can, not the tailpipe): the pipe model already splits shell and
   pipe (`EngineSynth.cs:1097-1099`); the shell's low-frequency share has no published idle figure I found.

No figure or law I found fixes any of these, so no lever is proposed. What would settle it: one engine's idle third-octave
spectrum at 1 m from a test cell (a thesis or a paywalled SAE paper), and an idle source apportionment (a noise-source ranking by
masking or by coherence).

### Not changed

No sound changes and no change in OpenFPS.Sound; AudioLab builds at 0 warnings and only docs changed, so no test run is needed.
Wire hash d1569359043b and door fingerprint d163818bf3ff are unchanged. Downloads are in `research_notes/Idle by octave/dl/`
(not committed).

## 17. The idle's body (the card as an instrument; no lever built)

Why: section 16 found 125 Hz 10 to 17 dB short and no source with a figure behind it. This section turns the card into an
instrument and a ratchet, measures each candidate at the real microphones, and says which has a published law. None has.

### The instrument and the ratchet

`--idle-card [preset ...]` (`OpenFPS.AudioLab/Spikes/IdleCardMeasure.cs`, `IdleCardSpike.cs`) renders each car standing warm at idle
through the voice the game builds (the `--car-fronts` path: `EngineVoiceState` with its two taps, the front one with block and
intake, the rear one with pipe and shell, each a metre from its place on the body, then 1/d). The microphones are J2889-1's: on the
line across the front, 2 m either side, 1.2 m up; the two are added by energy and halved. Octaves are summed from the spectrum
(Welch, 1.4 s Hann) with the A weighting, and printed beside the Volpe min, median and max (`OpenFPS.Sound/idle_octave_card.json`,
the 19 cars' third octaves added to octaves, Table 39 of DOT HS 811 496). It prints free field and over a hard ground (each tap
mirrored in a rigid plane, coherent), the pad being asphalt; the lab had no ground, so the ground is the instrument's. The ratchet is
on the ground figure: `OpenFPS.Tests/IdleOctaveCardTests.cs` with `OpenFPS.Tests/SoundCards/idle_octave_ratchet.tsv`. A band may not
get further from the fleet by more than 0.5 dB, and the file is lowered when a band gets nearer by more than 1.5 dB.

### Why this is lower than section 16

Section 16 took the bench output at 1 m and subtracted 6 dB, as if every part sat 2 m from the microphone. The microphones are at the
front and the tailpipe is at the rear, about 4 m away, so the pipe, which was all the model had at 63 to 125 Hz, falls a further
6 to 7 dB. The front tap (block and intake) has to carry the idle there, and below 250 Hz it has almost nothing. Model minus the
Volpe median, over ground, dB(A) (free field is 3 to 6 dB lower in the low bands):

| band | i4_economy | i4_midsize | v6 | pickup_v8 |
|---|---|---|---|---|
| 63 Hz | -11.8 | -8.2 | -22.2 | -6.9 |
| 125 Hz | -27.4 | -19.6 | -24.1 | -14.2 |
| 250 Hz | -13.4 | -7.0 | -12.2 | -2.7 |
| 500 Hz | -11.5 | -7.6 | -6.7 | -0.5 |
| 1 kHz | -2.5 | -4.7 | -6.2 | -0.5 |
| 2 kHz | -3.7 | +0.1 | -1.1 | +4.4 |
| 4 kHz | -5.3 | -2.7 | -4.7 | +0.9 |
| 8 kHz | -7.8 | -2.4 | -6.1 | -11.7 |
| overall | -4.1 | -2.7 | -4.2 | +1.4 |

The sportbike, the diesel four and the transit bus print without a card: Volpe has no motorcycle and no diesel bus.

### What each candidate gives at the microphones (economy four, over ground)

- The block's low radiation, stage 3e chain (`LAB_ACCEL=1`): 125 Hz 13.3 to 29.9 dB(A), so the deficit goes from -27.4 to -10.8 (61 %
  of the gap); 63 Hz +2; 250 Hz and 1 to 8 kHz unchanged. Midsize 125 Hz -19.6 to -11.5, v6 -24.1 to -13.8. But the chain's level is not
  a source: `AccelAnchor` is set so the idle's total thud energy equals the old thud's (`docs/SOUND_FROM_PHYSICS.md`, stage 3e), and
  that energy sat below 40 Hz. The chain moves the same energy up to where the ear and the fleet are; it does not say how much energy
  a block radiates. Any absolute level I gave it would be read off the Volpe median, which the brief forbids.
- Inertia forces (`LAB_INERTIA=1`): no change at idle, the second-order force is too small at 750 rpm.
- Accessories (`LAB_ACCESSORIES=1`): 125 Hz 13.3 to 11.1 (the idle throttle moves), 250 Hz 29.4 to 24.3. Down, not up.
- Intake orifice: the front tap holds block and intake together; under 250 Hz it is 8 to 17 dB(A), so the intake adds nothing there, and it is a 4 to 8 kHz source.
- Exhaust shell and pipe: the rear tap is 14 dB(A) at 125 Hz and 29 at 250 Hz over ground, 4 m from the microphones.
- Engine bay as a partly closed box: not modelled apart from the bay shading of the taps; no figure for its low-frequency
  insertion loss at idle.

### Why no lever

A rule needs a published level, not a shape. The shape (combustion pressure through the structure, radiating as acceleration) is in
the model and closes 61 % of the 125 Hz gap on the economy four, but its level is the old thud's, not a source's. No absolute figure
for a petrol block's radiated third-octave level at idle was found (section 16 searched the Volpe, SAE, Acta Acustica and B&K
reports; the Anderton and AVL falling-spectrum summary is second-hand and gives a shape, not a level). What would settle it: one
engine's no-load third-octave sound power or 1 m level on a test cell, or a structure attenuation curve (cylinder pressure level
minus radiated level, by third octave) for a petrol block. With either, `BlockAcceleration`'s anchor stops being the old thud and
becomes a sourced level, and the renders follow.

### Not done, and unchanged

No `LabLevers` switch, no engine change, no renders (the lever closes none of the gap by a rule). Stage 3e's lever is the one already
in `LabLevers`; this task only measured it. Not run: the replays with `DOTNET_PROCESSOR_COUNT=4`, and the server, GTK, Windows
and AudioLab builds beyond AudioLab and Tests (no engine or wire code changed; AudioLab and Tests build at 0 warnings). Wire hash
d1569359043b and door fingerprint d163818bf3ff are unchanged (one embedded JSON added to OpenFPS.Sound, not in either hash).

## 18. The block's level (research, no lever built)

Why: section 17 named the one figure that would turn the stage 3e chain's level from the old thud's into a source's: a structure
attenuation curve, cylinder pressure level minus radiated level at 1 m, by third octave. This section looked for it in open sources.
It is not there in a form a rule can use, so nothing was built: no `BlockFromPressure` switch, no `LAB_BLOCKP`, no renders, no
engine change.

### What the curve is

The combustion noise meters (Lucas Industries Noise Centre, 1980s; AVL's later one) filter the measured cylinder pressure spectrum
by a "structural attenuation" and then A-weight it. The result is defined as the combustion noise level one metre from the engine
if only combustion were radiating (Soderberg, Chalmers master's thesis 2013:19, section 2.6). The Lucas curve is the average of the
structural responses of several diesel engines, each measured as radiated noise at four 1 m positions against cylinder pressure.
So it estimates an absolute level at 1 m, not a relative index. It is a diesel average. Sandia's HCCI work (Dernotte, Dec and Ji,
SAE 2014-01-1272, OSTI 1123537) applies "the generic AVL curve" the way the algorithm of Shahlari, Hocking, Kurtz and Ghandhi
(SAE 2013-01-1659) documents it, and the USCAR light-duty noise guideline recommends one generic curve because "all engines have
similar attenuation function shape". The meters' shape is stated qualitatively: high attenuation under about 2 kHz, least between
about 1 and 5 kHz, falling again above (Chalmers, and a Sandia and an Indian diesel thesis that cite it).

### What was not found

- A table or a formula. Every open source that uses the curve shows it as a plot, never as dB by third octave. The one reproduction
  I could read is Figure 2 of the Sandia paper, on a linear axis from 0 to 10 kHz with the attenuation scale running from -170 to
  -80 dB. Read off it (to about 3 dB): peak near -88 dB at 2 kHz, about -105 at 5 kHz, about -125 at 10 kHz. Below 500 Hz the curve
  is a vertical rise at the left edge of that axis, so 31.5 to 500 Hz, the band the idle is short in, cannot be read at all. The
  axis is also not stated against a unit (the pressure spectrum there is in bar^2/Hz and the sound pressure is taken against 20 uPa), so
  I cannot say that the offset to a level at 1 m is the figure on the axis.
- The tabulated values are in the Shahlari paper (a paid SAE paper; its algorithm is said to hold the filter and a Matlab listing)
  and in Anderton's and Russell's papers, none of which I could open.
- A petrol figure. I found no structure attenuation curve for a spark-ignition engine, and none that compares a light alloy block
  with an iron one. A search snippet says a classic study puts a petrol engine's structural force at 1000 Hz about 33 dB below a
  diesel's. That is the force, not the attenuation, I did not read it in full, and it cannot be applied as a correction.
- The diesel check (diesel_i4 full load against a measured diesel block level) has no figure to run against either.

### Why nothing was built

The brief's rule needs one published curve to apply as it stands, and the part that matters, 63 to 500 Hz, has no readable value.
Digitising the linear plot above 1 kHz would give a curve for the band the model already has right (1 to 4 kHz is within 3 dB at the
microphones), and would invent the band it lacks. Applying the diesel curve unchanged to a petrol block would also be a guess that
nothing here supports. What would settle it: the tabulated curve from Shahlari et al. or the Lucas meter's published
third-octave table; or one petrol engine's cylinder pressure and radiated third-octave level at 1 m taken together, from which
the attenuation falls out by subtraction.

### Not changed

No sound, code, stream or render changed; only docs. Wire hash d1569359043b and door fingerprint d163818bf3ff are unchanged. No
build or test run was needed. Downloads are in `research_notes/Block level/dl/` (ignored, not committed).

## 19. The body under load (idle-body-rule, lab lever `LAB_BODY`)

Question: is there a physical path for the real idle's 63 to 250 Hz body that does not overshoot with load the way the stage 3e
chain (`LAB_ACCEL=1`) does? The chain is anchored on the idle's motoring pressure, so at full load it adds up to 27 dB against the
stage 1 cards. Result: no block path built here reaches the Volpe median at idle and stays inside the load cards. Nothing is
proposed for the game; the lever is kept off by default so the measurements can be repeated. Stopping for Cody's word on the move.

### What was built

`LabLevers.BlockBody` (env `LAB_BODY=force` or `roll`) adds a pressure at 1 m, outside the block's anchor like the slap, in
`EngineSynth.BodyStep`. It uses the stage 3e structure mode and sphere radiation, but at an absolute scale from the block's mass
(7100 kg/m3 times the slap's fill, the sphere of the block radius) and rho c a, not an anchor.

- `force`: the cylinders' gas force (cylinder pressure less atmosphere, times piston area) drives the mode. Gas forces are internal
  to block, head and crank, so the block sees them only through the structure, stiffness-controlled below the mode.
- `roll`: the only net external torque on the block is the reaction of the crank's net torque, so the block rocks on its mounts with
  angular acceleration minus the crank torque over the block's roll inertia (0.4 m a^2, a solid sphere), leaked at 5 Hz for the mount
  rate. Its surface speed is a v, radiated with monopole efficiency. A rolling body is really a quadrupole (efficiency about
  (ka)^6), so this is an upper bound, not an estimate.

### Measured (ground column of `--idle-card`, dB(A), Volpe median 125 Hz is 40.7)

| economy         | 63 Hz | 125 Hz | 250 Hz | 1 to 4 kHz |
| off             | 23.7  | 13.3   | 29.4   | unchanged  |
| LAB_ACCEL       | 25.7  | 29.9   | 30.1   | unchanged  |
| force           | 23.1  | 13.6   | 29.4   | unchanged  |
| roll            | 43.2  | 31.0   | 29.4   | unchanged  |

Midsize: off 27.3 / 21.1, accel 28.4 / 29.2, force 27.2 / 21.0, roll 42.3 / 30.9 (63 / 125 Hz). V6 roll: 34.6 / 19.5 against off
12.3 / 16.7.

- `force` does nothing (0.3 dB at 125 Hz). The structure is stiff below its mode, so the gas force radiates almost nothing there;
  that is what the model already says.
- `roll` lifts 125 Hz as far as `LAB_ACCEL` on the fours (31.0 against 29.9), but 63 Hz goes to 43 dB(A), 7 to 8 dB over the Volpe
  median, and nothing at 250 Hz. A body rocking on soft mounts is a low-frequency source; it cannot fill 125 to 250 Hz.
- Load, economy, `--load-sweep` block level unweighted at 2000 rpm, full load: off 74.5, roll 85.1 (+10.6), `LAB_ACCEL` 99.8
  (+25). At 0.85 of rated, full load: off 82.9, roll 91.7 (+8.8), accel 121.6 (+39 as the lab prints the block alone). So roll
  overshoots the stage 1 cards by less than the chain but still by about 9 to 11 dB, because the crank's net torque grows with
  load like the cylinder pressure does.

### Not found

- A sourced law that gives the 125 Hz idle body from the block. Oil pan and cover radiation below 1 kHz needs panel mass, damping and
  area per engine, which no source I could read gives; none was invented.
- A published engine mount roll mode or block roll inertia rule; the 0.4 m a^2 and the 5 Hz leak are stated assumptions.

### Move, by band, if wanted

Nothing in the block's mechanics here lifts 125 Hz without lifting 63 Hz and load. If the body is to be closed in the model, the
source is not the block: candidates left are the accessories' broadband noise and the intake and exhaust shells at 125 to 250 Hz,
each needing its own published card. Waiting for Cody's word. No renders were made (the rule did not meet the acceptance).

### Not changed

Lever off by default; the game never sets it. No stream, render or door changed. Wire hash d1569359043b and door fingerprint
d163818bf3ff are unchanged.

## 20. The idle's spark and friction

Section 19 left the pipe: at idle the cylinder pressure at exhaust opening is 0.74 to 0.89 bar, under the blowdown null of about
1.1 bar, and section 14 blamed an idle efficiency of 43 to 47 % (sourced 30 to 35 %) and a friction of 1.2 bar. This section asks
whether the spark and the friction are the cause. Result: a spark that follows load lifts the pressure but makes the idle quieter,
not fuller, and the friction scaling is not sourced. Nothing in the game changed.

### Where the model sets them

- Spark: `EngineSynth.SparkAngle`. It is a table, `8 + 22 * min(1, rpm / 3200) + 6 * (1 - load)` degrees before top centre, plus the
  idle governor's trim `_idleSparkTrim` (clamped to -12 .. +8, to -30 in a start flare). `load` is `(MAP / atmosphere - 0.3) / 0.7`
  clamped to 0..1, so at idle (MAP 14 to 16 kPa) load is zero and the table gives 8 + 5.2 + 6 = 19.2 degrees. It is a hand-set
  table of speed and manifold pressure, not a minimum-best-torque search and not a trim, so nothing in it knows that an engine
  computer holds the spark back at light load.
- Friction: `EngineSynth.Friction(rpm) = Profile.FrictionNm + FrictionNmPerKrpm * rpm * 1e-3`, a torque at the crank, applied in the
  crank sum with the accessory torque. At idle it comes to 0.96 + 0.27 bar on the economy car and 0.61 + 0.17 on the midsize.

### What was found

Spark at light load, from the EPA benchmark packages of two engines (the "Steady State" sheets log spark timing, MAP, torque and
fuel):

- Toyota A25A-FKS 2.5 L, 2018 (Atkinson, 13:1, coolant 80 to 89 C): 807 rpm, 1.1 Nm (BMEP 0.06 bar, MAP 22 kPa) 7.0 degrees;
  777 rpm, 3.5 Nm 8.9; 1153 rpm, 2.2 Nm 7.1; and at 807 rpm 14 Nm 20, 26 Nm 14.5, 52 Nm 11.8, 99 Nm 6.5 (knock limited); 1153 rpm,
  11.5 Nm 33. So spark is held near 7 to 9 degrees at near-zero torque at any speed and is back at 20 to 34 degrees by a BMEP of
  0.6 to 0.9 bar: a sharp step, in fuel per litre of cylinder per cycle 9.3 to 9.6 mg below it and 10.4 to 11.9 mg above.
- Mazda 2.0 SkyActiv, 2014 (tethered ECU on a held-speed dyno): 848 rpm, 2.5 Nm, MAP 25.5 kPa 28 degrees; 767 rpm, 3.7 Nm 13.7;
  1247 rpm, -0.1 Nm 35.8; 715 rpm, 29 Nm 1.1. This engine shows no torque reserve, only a retard at low speed.
- A patent on idle speed control gives an exemplary idle spark of 13 degrees (10 to 16) and says idle control uses at most about
  30 % of the torque reserve; the Suzuki manuals give 5 to 17.

The two engines disagree, so the law is one engine's. Friction at idle speed: the Lubricants 2019, 7, 105 whole-engine
breakdown (about 0.4 bar from the sub-assemblies at 1000 rpm, 90 C, plus pumps) could not be fetched in full (403), and its scaling
with speed and load is not sourced, so no friction lever was built. A Heywood-type whole-engine fmep of about 1.1 bar at 750 rpm,
recalled and not checked, would put the model's 1.2 bar near the right place.

### The lever

`LabLevers.SparkReserve` (env `LAB_SPARK` in AudioLab, off by default, new line at the end of the class). In `SparkAngle` the
table's advance is blended toward 8 degrees with a smoothstep over fuel per litre of cylinder per cycle, 9.7 mg to 11.3 mg
(`SparkReserveDegrees`, `SparkReserveLowMgPerL`, `SparkReserveHighMgPerL`). One law of load, no idle branch, no per-preset number;
the governor's trim is added after it. Diesels are untouched.

### Measured, lever off then on (standing idle, lab dyno)

The tables were taken with the low edge at 9.8 mg; it was moved to 9.7 because 9.8 is read as a gravity constant by
OneConstantPerLawTests. A rerun at 9.7 moves every figure by 0.6 dB or less (idle card economy 63 Hz -13.9 instead of -14.5, midsize
63 Hz -10.3, pressure at exhaust opening 0.90, 0.83, 1.02 bar) and changes no conclusion.

| | MAP kPa | fuel bar | gross bar | gross / fuel | p at exhaust opening | T at exhaust opening | gas mass |
|---|---|---|---|---|---|---|---|
| i4_economy off | 15.7 | 4.20 | 1.88 | 45 % | 0.82 bar | 1734 K | 69.7 mg |
| i4_economy on | 16.0 | 4.30 | 1.72 | 40 % | 0.90 | 1883 | 70.3 |
| i4_midsize off | 14.4 | 3.79 | 1.64 | 43 % | 0.74 | 1696 | 100.3 |
| i4_midsize on | 14.8 | 4.00 | 1.52 | 38 % | 0.82 | 1823 | 104.0 |
| v6 off | 15.9 | 3.98 | 1.87 | 47 % | 0.89 | 1816 | 101.4 |
| v6 on | 16.4 | 4.17 | 1.74 | 42 % | 1.00 | 1975 | 104.5 |

The fuel's energy as shares of the fuel (no wall heat is modelled here): work on the piston 45 / 43 / 47 % off and 40 / 38 / 42 %
on; unburned 4 / 7 / -4 % off and 5 / 8 / -4 % on; heat left in the gas at exhaust opening 51 / 50 / 57 % off and 55 / 54 / 62 % on.
Residual of the charge 14 / 16 / 19 % off, 13 / 14 / 18 % on.

Is the low pressure too little gas or too cool a gas? The gas is not cool: 1700 to 1800 K at exhaust opening, hotter with the
lever. It is too little gas: the manifold is at 14 to 16 kPa where a real idle holds about twice that, so the trapped mass is
70 to 100 mg and p = mRT / V stays low whatever the temperature. The spark lever raises the pressure by heating, 0.08 to 0.12 bar,
but cannot supply the mass. A sourced petrol energy balance at idle (work, coolant, exhaust) was not found; textbook part-load
balances (about a third each to work, coolant and exhaust) are for loaded running and are not put beside these.

| idle card (ground, dB re the Volpe median) | 63 Hz off to on | 125 Hz | 250 Hz |
|---|---|---|---|
| i4_economy | -11.8 to -14.5 | -27.4 to -28.0 | -13.4 to -15.4 |
| i4_midsize | -8.2 to -10.5 | -19.6 to -21.1 | -7.0 to -9.1 |
| v6 | -22.2 to -21.2 | -24.1 to -23.0 | -12.2 to -11.2 |
| pickup_v8 | -6.9 to -8.7 | -14.2 to -13.4 | -2.7 to -2.5 |

The pipe at idle (A-weighted) falls 3.0 dB on the economy car (46.0 to 43.0) and 1.8 on the midsize (50.3 to 48.5), the 63 Hz band
33.5 to 30.8 and 39.4 to 37.2: less work means less to blow down, and the pressure at exhaust opening is not the pipe's drive by
itself. The diesels, sportbike and transit bus: the diesels are unchanged, the sportbike moves by 0.3 dB.

Full load at 2,000 and 3,600 rpm: pipe within 0.2 dB, brake torque within 0.6 %. The midsize at 3,600 rpm shows whole +1.0 dB and
intake +2.3 dB, because the idle-air integral (`idleA` 0.001) carries from the light-load points of the sweep and the throttle
differs (0.878 against 1.0); the spark itself is identical there, the lever being fully off at full load. Cruise at 50 km/h
(`--cards parts`): whole -0.2, +0.1 and -0.1 dB. 

### Tests with the lever on (temporary hook, removed)

CarFrontTests, TwoOutletMachineTests, CabinTests, CityFleetVoiceTests, SoundCardsTests and the pull-away
`ACarPullsAwayAfterAStartFlareWithTheCutOn`: all pass (39 of 40). `IdleOctaveCardTests.NoBandGetsFurtherFromTheFleet` fails: eight
bands worse by 0.5 to 2.3 dB (economy 63, 125, 250 Hz; midsize 63, 125, 250, 500 Hz; pickup 63 Hz). The pull-away holds its idle.

### Move, by band, if wanted

None is proposed. The lever does what the physics says (more heat in the gas, higher pressure at exhaust opening) and the idle gets
quieter in 63 to 250 Hz, against the acceptance. The missing piece is the charge: a real idle holds about twice the manifold
pressure with about half the charge residual, which is section 15's lever, not the spark's. Waiting for Cody's word. No renders were
made: the pipe at idle fell instead of rising by 3 dB.

### Not changed

Lever off by default; the game never sets it. No friction lever (scaling not sourced). No stream, render or door changed. Wire hash
a4a488a085f2 and door fingerprint d163818bf3ff are unchanged.

## 21. The pipe at idle: a rear card, and whether the blowdown null is real

Lab only. No lever was built: the model drops no sourced part of the valve's flow. No stream, render or door changed. Wire hash
a4a488a085f2 and door fingerprint d163818bf3ff are unchanged.

### A rear card

None found. The Volpe front card (SAE J2889-1: 2 m either side of the car, 1.2 m up) is the only stationary idle spectrum we hold.
Volpe Phase 1 and 2 (reports v9474 and v9475) measure the rear only as 5 to 6 mph reverse pass-bys on the side line, which are not a
behind-the-car idle. The IISc thesis on exhaust-noise prediction (Krishna Mohan Kumar, 2018) gives the blowdown and displacement mass
flow of a diesel at load and says nothing of idle or no load. So `--idle-card` gets no rear column and IdleOctaveCardTests no new
ratchet: there is nothing to hold a number to. A rear card needs a tailpipe measurement at idle from a cited source.

### The instrument

`--pipe-split <presets> [sec=] [rpm= thrs=]` (`PipeSplitSpike`, lab only). The exhaust valve is a nonlinear boundary solved against a
linear waveguide (`SolveValve`); the pipe sees the orifice's volume velocity. Between the valve and the open end the network is
linear, so one part of that flow can be sent alone down a shadow copy of the network and the parts add to the whole
(`LabLevers.ValveSplit`, `EngineSynth.SplitStep`; off unless a lab sets `EngineTaps.Split`). Each step of each cylinder's valve flow
goes into one part: in-rush if the flow is into the cylinder; blowdown if it is out and the cylinder has not yet reached the port
pressure since the valve opened; displacement if it is out after that. The sum of the three against the whole is -37 to -57 dB at the
firing frequency and its next two harmonics (the check column), so the split loses nothing.

### What the valve flow is at idle

Levels at the firing frequency f, 2f and 3f. Port is the pressure at the valve ends (dB re 20 uPa), open is the pipe's direct
radiation at 1 m (dB re 20 uPa, before jet noise), flow is the volume velocity summed over cylinders (dB re 1 litre/s).

| car, part | port f | 2f | 3f | open f | 2f | 3f | flow f | 2f | 3f |
|---|---|---|---|---|---|---|---|---|---|
| i4_economy 760 rpm, f 25.3 Hz | | | | | | | | | |
| blowdown | 95.1 | 101.6 | 86.0 | -7.4 | -0.4 | -13.1 | -55.3 | -56.8 | -60.5 |
| displacement | 156.7 | 144.1 | 113.9 | 53.3 | 41.6 | 14.8 | 5.4 | -13.4 | -31.0 |
| in-rush | 154.1 | 158.7 | 141.2 | 50.6 | 56.2 | 42.2 | 2.6 | 1.3 | -3.8 |
| whole | 159.9 | 159.3 | 141.0 | 56.5 | 56.8 | 41.8 | 8.5 | 1.9 | -4.0 |
| i4_midsize 747 rpm, f 24.9 Hz | | | | | | | | | |
| blowdown | 90.4 | 94.0 | 79.8 | -10.8 | -7.1 | -16.9 | -58.9 | -62.0 | -63.4 |
| displacement | 148.8 | 139.4 | 110.3 | 47.3 | 38.6 | 13.7 | -0.7 | -16.8 | -33.1 |
| in-rush | 155.8 | 157.0 | 138.6 | 54.2 | 56.0 | 42.9 | 6.2 | 1.0 | -3.8 |
| whole | 157.6 | 157.3 | 138.5 | 56.0 | 56.3 | 42.8 | 8.0 | 1.2 | -3.6 |
| v6 686 rpm, f 34.3 Hz | | | | | | | | | |
| blowdown | 98.4 | 96.8 | 68.3 | -4.4 | -3.3 | -15.5 | -59.4 | -46.8 | -51.5 |
| displacement | 156.0 | 117.1 | 99.4 | 53.6 | 17.4 | 9.4 | -0.3 | -26.2 | -25.4 |
| in-rush | 161.9 | 134.8 | 121.7 | 59.5 | 35.1 | 29.9 | 5.5 | -8.3 | -5.0 |
| whole | 162.8 | 133.8 | 121.7 | 60.4 | 34.1 | 30.2 | 6.4 | -9.5 | -4.8 |

The parts do not add as levels, because they carry different phases. At idle the sound is in-rush and displacement; the blowdown
is about 60 dB under the whole at the open end. The model's cylinder is at 0.74 to 0.89 bar when the exhaust valve opens, below the
port's 1.1 bar, so nothing blows down: the gas comes back in first (in-rush) and is then pushed out (displacement). That is the null:
at idle there is no blowdown pulse.

### Is the displacement flow in the model's pipe source, and is it lost on the way?

It is in the source: the pipe's drive is the valve's whole flow, and the displacement is a large part of it. At the open end and at f
it is 3.2 dB under the whole on the economy car, 8.7 on the midsize and 6.8 on the V6. It is not cancelled or lost between valve and
open end. It goes through the same linear network as the other parts (sum check above), and the volume velocity out of the open end is
6 to 9.5 dB under the valve's at f (the reactive muffler's low-frequency transmission loss), the same for every part. So the null
is not an artefact of a missing source term.

### How deep is the null at the open end

The displacement is a floor under it: at f the open end can be no more than 3 to 9 dB under the whole while the displacement is
present, and the in-rush and displacement do not cancel (the economy's whole is 3.2 dB over the displacement alone and 5.9 dB over the
in-rush alone). The blowdown is 60 dB down and decides nothing.

With load the blowdown arrives (economy car held at 750 rpm, open f: whole 56.0 at throttle 0.03; blowdown 63.2 against whole 62.2
at 0.05; blowdown 74.4 against displacement 61.9 and in-rush 40.1 at 0.25). At 2000 rpm and throttle 0.03 the blowdown is zero and
the in-rush leads. No source figure for the depth of a blowdown null at idle in a petrol engine was found; the IISc thesis (diesel, at
load) shows the blowdown carrying most of the flow and the displacement following after bottom dead centre, which is the division the
model makes at load.

### Verdict

The null is physical and the displacement source is present; no lever. This agrees with section 19 (no block path gives the idle
its body) and section 20 (the spark reserve quietens it): the pipe's source terms are not what is missing. The idle is short of gas
mass, which is section 15's charge.

### Not changed

No lever, no render, no stream. New lab instrument `--pipe-split`; two read-only properties on `ExhaustNetwork` (`DirectRadiated`,
`ExitFlow`); the split exists only when a lab sets `EngineTaps.Split`.


## 22. A sourced level for the block

Searched for a published absolute level of the engine block at idle, to give the stage 3e block chain (`AccelAnchor`, LAB_ACCEL) a
level that comes from a source and not from the old thud's energy. One petrol figure exists and it was built as a lab lever
(`LAB_BLOCKP`, `LabLevers.BlockFromPressure`, off by default). It does not give the idle its body and it fails the load rule, so it
stays a lever and nothing is turned on.

### The figure

Stoffels (Cambridge PhD, 2007, Fig. 3.51) gives the average structure attenuation, cylinder pressure to radiated sound at 1 m, for five
1.6 to 2.0 L aluminium in-line-four petrol engines, measured by detonation in a non-rotating engine. Read off the plot (about 3 dB
reading error): about -105 dB(A) per third octave at 1 kHz, a 12 dB per octave rise below the knee and two one-poles at 3.5 kHz above
2.5 kHz. Below 200 Hz it is an extrapolation, not a measurement. Unweighted it is radiated pressure = c times the second derivative of
the cylinder pressure, with c from -104.4 dB at 1 kHz (the A-weighting taken off). Searched and not usable: Bies and Hansen's casing
law (UFC 3-450-01 Eq. B-6, Tables B-16 and B-17, PWL = 93 + 10 log hp plus corrections) is for industrial diesel and gas engines at rated
power with no load term; the Anderton and SAE 820363 laws were not available in a readable copy. No block-material term is sourced
(the five engines are aluminium), so applying the figure to the iron V8s is an assumption.

### The rule

`EngineSynth.PressureRadiation` (`OpenFPS.Sound/Core/Engine/EngineSynth.cs`): the summed gauge cylinder pressure, differentiated twice
and low-passed at 3.5 kHz, times `PressureRadiationScale`. One law in the engine's own quantities (the computed cylinder pressures
and so bore, rpm and load); no per-preset number, no idle branch. With the lever on, petrol engines replace the old thud with it,
and it goes to the block output after the block radiation gain; diesels keep the old thud (the figure is petrol).

### Measurements, lever on against off

Idle card (`--idle-card`, front tap, dB(A) at 125 Hz against the Volpe median 40.7): the law gives the front tap only 6 to 7 dB(A)
at 125 Hz; the ground figure at 125 Hz moves -0.1 to +2.5 dB, under the 3 dB bar for renders. 63 Hz gets worse on the economy
(-11.8 to -16.8 against the median), the V6 (-22.2 to -27.0) and the midsize (-8.2 to -9.3), so the idle card ratchet would fail.
250 Hz and up are unchanged. The pickup V8 is unchanged; the sportbike moves -1 dB at 125 Hz; diesel_i4 and transit_bus do not move.

Stationary card (`--cards parts`, block column, dB(A) at 7.5 m, full load): economy 1995 rpm 48.5 to 57.2, 2825 rpm 51.3 to 67.8,
3655 rpm 52.7 to 72.2, 4485 rpm 54.1 to 76.6; pickup V8 1790 rpm 52.5 to 56.7, 2510 rpm 55.8 to 66.6, 3345 rpm 57.5 to 74.6, 4125 rpm
58.9 to 78.3. The whole moves by up to 12.5 dB on the economy (2.9, 8.9, 6.2, 12.5) and 0.3 to 3.6 dB on the pickup at full load. At no load the block rises 3 to 8 dB above 2800 rpm on the economy (51.8 to 59.7 at 4485 rpm). The pipe does not move, and the cruise at 50 km/h on the card does not change. The
second derivative of the pressure makes the block grow with load and rpm far faster than the cars' front figures do, so the rule "full
load within 1 dB" fails by 5 to 22 dB at the block and up to 12.5 dB at the whole.

Closure check (`--load-sweep pressuretest`, economy at 2000 rpm): the thud tap alone reads 56 dB(A) overall at 0.7 bar BMEP, 63.5 at 4
bar, 67 at 6 bar, 75 at 12 bar, with the third-octave 125 and 200 to 315 Hz bands (the firing harmonics) 40 to 55 dB(A). Stoffels'
Figs. 3.55 and 3.56 give the direct combustion share at 2000 rpm and 4 bar BMEP as 13 to 27 dB(A) at 125 to 250 Hz against a measured
34 to 51: so at those bands the combustion pressure is not the source, the structure's excitation is. The reference level of his
combustion figure is not stated, so the model's absolute agreement with his curve was not closed.

### Verdict

Combustion pressure through the published attenuation does not supply the idle's body: at idle it is 30 dB or more under the Volpe
125 Hz, and the same law at load is too loud. The body is structure excitation (piston slap, bearings, valvetrain, which the idle
has at its own load-dependent levels). The one document that would settle it: Stoffels chapter 3.1 and Figs. 3.53 and 3.54 (the
measured radiated spectra and the load-dependent transfer of structure-borne excitation), or a readable copy of Anderton's engine
noise law or SAE 820363, either of which gives an absolute radiated level at idle per bore and speed.

### Not done

Renders (the lift is under 3 dB). The coast-to-idle and light pull-away runs, and the named test classes with a lever hook, were not
run: the full-load card above already fails the rule by far more than any test margin. The iron-block assumption is not tested.
New lab instrument `--load-sweep pressuretest` (rpm and throttle, A-weighted third octaves of the thud tap and the BMEP it gives).

## 23. The inertia chain

Lab lever `LAB_CHAIN` (`LabLevers.InertiaChain`, off by default; `LAB_CHAIN=gas` or `inertia` keeps one drive). It asks whether the
idle's missing 125 Hz body is the engine shaking on its mounts into the car's steel panels. Sections 19 and 22 showed the block's own
mechanics and the combustion pressure through Stoffels' attenuation do not give it. Code: `OpenFPS.Sound/Core/Engine/BodyChain.cs`, hooked
at `EngineSynth` after `bodyOut` (the chain step) and in the force loop (where `fIn * lever` and `fIn` are summed). Nothing outside `Core/`
changed, so the wire hash and the door fingerprint stay.

### What it adds over what exists

- `LAB_INERTIA` adds the reciprocating force into `blockLow`, the 180 Hz low-passed pressure that feeds the thud tap: a force that goes
  straight into a radiation gain. It moves the block 0 to 1 dB (docs/ENGINE_PARTS_LEDGER.md) because it has no mounts and no sheet: the
  force at orders 1 and 2 (12 to 25 Hz at idle) is far under the 125 Hz band.
- `LAB_SLAP` (`SlapStep`, `SlapBlockFill` 0.4, not sourced) rings the block's structure modes with the side-thrust impulse. At idle the
  `--idle-card` moves 125 Hz by 0.0 dB on all four cars (13.3, 21.1, 16.6, 26.5 dB(A), before and after). Slap is not part of the chain:
  the side force is the (gas + inertia) force times the tangent of the rod angle, a small share of the shaking force, and it goes through
  the block wall, which is where `LAB_SLAP` already puts it.
- The chain adds what neither has: the engine as a body on its mounts (bounce and roll), the crank's reaction torque (the gas torque the
  sim's crank equation makes the net torque, plus the inertia torque it leaves out), the force into the body, and a sheet's mobility and
  radiation.

### The law, step by step, with sources

1. Forces. Reciprocating inertia `F = -m r w^2 (cos th + lambda cos 2th)` per cylinder (slider-crank kinematics, the engine's own bore,
   stroke, rod length, firing order) with piston mass `PistonMassKg(bore) = 404 bore^3` (the existing Mahle fit). Gas torque is the crank's
   net torque from the computed cylinder pressures; the block's reaction is minus that. The inertia torque `sum(fIn * lever)` is added
   because the sim's crank equation leaves it out. Derived, no new constant.
2. Engine on mounts (derived; assumed numbers marked). Mass: 2.4 times the model's iron-fill block mass (assumed; a 1.6 L four comes out
   at 103 kg, V6 235, V8 352, diesel four 177, bus 492). Mounts from a static deflection of 3 mm (assumed): bounce 9.1 Hz, roll 14.4 Hz
   (roll inertia 0.4 M a^2, assumed), damping ratio 0.1 (rubber; assumed). Powertrain-mount papers put roll under 14 Hz and body modes
   above 30 to 35 Hz, which these match. The force into the body is the spring and damper force. Transmissibility at 12.5, 25, 63 and
   125 Hz: 1.12, 0.17, 0.036, 0.016.
3. The panel (`Plate.CarSheet`: 0.75 mm steel, 1 m^2, perimeter 4 m, loss factor 0.05; all assumed, typical body-in-white gauge and a
   treated sheet). Infinite-plate point mobility `1 / (8 sqrt(B' m''))` (Cremer and Heckl) = 0.018 m/s per N. Radiated power from the energy
   balance `W = eta w M v^2` with Maidanik's sub-critical efficiency; the pressure at a metre is `p^2 = W rho c / (4 pi)`: 70.7, 69.2 and
   67.8 dB re 20 uPa per newton at 63, 125 and 250 Hz. The critical frequency is 15.9 kHz, so everything here is far under it. Below the
   statistical frequency `1 / (eta n)` = 47 Hz (n = modes per Hz, sqrt(3) A / (h c_L) = 0.43) the sheet answers as separate modes, not a
   field, so the model high-passes there (12 dB per octave). Applied as a flat gain at 125 Hz, a shelf following the f^(-1/4) slope, and
   that high pass (`BodyChain.Step`).
4. The block's wall from the same formulas (`Plate.BlockWall`: 5 mm aluminium, 0.1 m^2, loss factor 0.05): 72.8, 71.5 and 70.2 dB per
   newton at 63, 125 and 250 Hz, only 2.3 dB more than the car sheet. So per newton the two radiate alike. What separates the two paths is
   the force: through the mounts a firing-rate force is down 36 dB at 125 Hz; into the block wall it is the cylinder's own force, and that
   path is unknown (a cylinder's force into the wall is not a point load), so no level is claimed for it.

`--chain-law [preset...]` prints these laws and the per-preset masses and mount transmissibilities.

### One law for every piston engine

Every number comes from the engine's own bore, stroke, rod, cylinders, firing order and computed pressures, plus the mount, mass-ratio and
sheet assumptions above, stated once in `BodyChain`. There is no per-preset constant and no idle branch. A motorcycle takes it with its
frame as the sheet, a mower with its deck, a bus with its body shell; those are different `Plate` and mount sets, not built: the lab
applies the car sheet to every preset, and none of those panels was measured, so that is the open part. The bus and diesel numbers below
show what it costs.

### Measurements, lever on against off

Idle card (`--idle-card`, ground column, dB(A); Volpe median 35.5, 40.7, 42.8 at 63, 125, 250 Hz):

| preset | 63 Hz | 125 Hz | 250 Hz | overall |
|---|---|---|---|---|
| i4_economy | 23.7 to 51.1 | 13.3 to 35.4 | 29.4 unchanged | 51.4 to 54.5 |
| i4_midsize | 27.3 to 51.0 | 21.1 to 36.8 | unchanged | 52.8 to 55.3 |
| v6 | 13.3 to 44.3 | 16.6 to 25.0 | unchanged | 51.3 to 54.4 |
| pickup_v8 | 28.6 to 44.3 | 26.5 to 30.1 | unchanged | 56.9 to 58.7 |
| sportbike | 48.6 to 65.3 | 51.7 to 51.4 | unchanged | 73.9 to 74.4 |
| diesel_i4 | 34.2 to 68.3 | 30.1 to 55.4 | 27.9 to 45.2 | 59.8 to 69.7 |
| transit_bus | 28.1 to 57.1 | 29.9 to 54.2 | 36.5 to 49.2 | 51.0 to 62.0 |

The 125 Hz lift on the cars is 3.6 to 22 dB (economy 22), over the 3 dB bar, so renders were made. The median is a check, never a fit: the
economy and midsize land 4 to 6 dB under it at 125 Hz, but 63 Hz overshoots by 15 dB (51 against 35.5) on both, and 250 Hz does not move.
Ablation: gas torque alone (`LAB_CHAIN=gas`) reproduces the table (economy 125 Hz 35.4); inertia alone (`LAB_CHAIN=inertia`) moves 125 Hz by
under 0.2 dB on the cars (63 Hz +1.3 on the economy, +6.7 on the V6). The inertia force has only orders 1 and 2, which at idle are 12.5 and
25 Hz, under the sheet's statistical frequency. So the idle body this lever gives is the gas torque's reaction through the roll mount, not
inertia. The sportbike's inertia alone lifts 63 Hz from 48.6 to 63.8 because its second order reaches 100 Hz near 3,000 rpm.

Stationary card (`--cards parts`, block column dB(A) at 7.5 m, hard ground; whole in brackets), off to on:

| preset | cruise 50 km/h | no load, nnorm 0.1 | full load 0.1 | full load 0.5 | full load 0.9 |
|---|---|---|---|---|---|
| i4_economy | 47.9 to 52.5 (57.5 to 58.0) | 43.0 to 45.3 | 43.3 to 65.8 (53.4 to 66.1) | 51.3 to 69.3 (60.0 to 69.7) | 54.1 to 71.4 (64.4 to 70.6) |
| i4_midsize | 46.6 to 51.2 (56.6 to 57.2) | 42.0 to 46.7 | 43.6 to 66.4 (54.7 to 66.6) | 51.2 to 71.7 (62.5 to 72.2) | 53.8 to 73.6 (65.3 to 73.1) |
| v6 | 49.5 to 53.1 (56.6 to 57.7) | 44.2 to 47.2 | 46.0 to 67.3 (57.2 to 67.4) | 53.7 to 70.5 (63.1 to 72.0) | 57.1 to 68.8 (77.9 to 78.8) |
| pickup_v8 | 53.0 to 53.1 | 47.4 to 49.9 | 48.3 to 66.0 (69.4 to 71.8) | 55.8 to 72.4 (73.3 to 75.5) | 58.9 to 73.3 (75.6 to 77.5) |
| diesel_i4 | 52.3 to 63.6 | 50.4 to 61.1 | 63.3 to 71.0 | 77.0 to 80.0 | 81.7 to 84.3 |
| transit_bus | 60.2 to 68.7 | 57.3 to 66.6 | 65.0 to 70.0 | 70.9 to 74.2 | 73.7 to 76.7 |

The full-load rule (within 1 dB at the stationary card and the car fronts) fails: at full load the block moves 11 to 22 dB on the four
cars and the whole 1 to 12.7 dB; cruise at 50 km/h moves the whole by 0.5 to 1.1 dB on the three cars and the block by 4.6. The move is all
under 250 Hz: the pipe column does not change, and the tests below put the live voice's low band up 15 to 22 dB. The rule fails, so
nothing is turned on, and this waits for Cody's word.

Growth (block dB(A) at 7.5 m, nnorm 0.1 to 0.9, dB per doubling of rpm; load is no load to full load), off / on, against the free published
trend (RWTUV table 6.7, quoted in `docs/SOUND_FROM_PHYSICS.md`, 1.4 to 2 L petrol cars: 25 to 33 dB per decade, 7.5 to 10 per doubling;
load adds 8 dB at idle and 0.6 dB at rated speed):

| preset | rpm, no load | rpm, full load | load at nnorm 0.1 | load at nnorm 0.9 |
|---|---|---|---|---|
| i4_economy | 4.5 / 11.7 | 5.6 / 2.9 | 0.3 / 20.5 | 2.3 / 3.3 |
| i4_midsize | 4.9 / 13.6 | 5.3 / 3.8 | 1.6 / 19.7 | 2.4 / 0.9 |
| v6 | 4.7 / 9.5 | 5.4 / 0.7 | 1.8 / 20.1 | 3.1 / 1.9 |
| pickup_v8 | 4.8 / 4.7 | 5.2 / 3.6 | 0.9 / 16.1 | 1.7 / 13.8 |
| sportbike | 8.2 / 10.9 | 10.3 / 7.1 | 1.0 / 9.5 | 5.6 / 1.2 |
| diesel_i4 | 8.5 / 5.3 | 11.7 / 8.5 | 12.9 / 9.9 | 18.0 / 15.0 |
| transit_bus | 7.0 / 3.9 | 8.0 / 6.2 | 7.7 / 3.4 | 8.8 / 5.8 |

With the chain the no-load rpm growth is 9.5 to 13.6 dB per doubling on three of the cars (published 7.5 to 10; the old 4.5 to 4.9 is under
it), and the load span at idle is 16 to 20 dB (published 8; the old A-weighted figure was 0.3 to 1.8, the unweighted 20 to 23). The load
span at rated speed is 1 to 3 dB against 0.6, close. The full-load rpm growth falls to 0.7 to 3.8, under the published figure. So the chain
fixes the rpm shape at no load and overshoots the load span at idle (the gas torque pulse is the load-dependent part, as with `LAB_BODY`).

What it implies for the old thud (`5.0e-8f`, EngineSynth.cs, the 180 Hz gauge pressure that grows 17 to 21 dB with load): the chain's main
drive is the same gas torque, so it carries the same load dependence, does not relieve the thud and cannot replace it; added on top it
doubles the load span. A body with the right idle and the published load span needs a part that is load independent and grows with rpm
squared (the ledger's first-ranked missing part), not a second combustion-driven one. The thud is not changed here.

Coast to idle (`--overrun-render scenario=coast-to-idle-60`, with `LAB_CHAIN=1`): coast rms -25.4 to -18.7 dBFS (economy), -24.3 to -18.6
(midsize), -25.2 to -20.5 (V6); the share under 250 Hz goes from 53, 77 and 63 % to 100 %. The level follows the run down with the revs; no
overshoot appeared at idle, but the whole coast is a low rumble. Light pull-away: the car-front instrument's 10 km/h pass-by at 2 m stands
in (no throttle-scripted pull-away exists): 49.7 to 68.1 dB (economy), 51.3 to 71.8 (midsize), 49.0 to 66.9 (V6).

Tests with a temporary hook (the lever on by default from an environment variable, removed before the commit): CarFrontTests,
TwoOutletMachineTests, CabinTests, CityFleetVoiceTests, SoundCardsTests, IdleOctaveCardTests and ExhaustOverrunTests: 8 of 46 failed.
TwoOutletMachineTests, SoundCardsTests and ExhaustOverrunTests passed.
- CarFrontTests.TheFanIsHeardFromTheFrontOnAHotDay: the fan adds 0.0 dB at the front tap (asserted to add more).
- CityFleetVoiceTests.EveryCityVehicleSoundsAsApproved: the live voice's low band up 15.0 dB (i4_economy), 22.2 (i4_midsize), 15.8 (i4_compact),
  24.2 (diesel_i4), 22.1 (diesel_truck), 21.2 (mail_truck), 20.7 (step_van), 16.1 (transit_bus); the mid band moves 0 to 9 dB on the cars.
- CabinTests: three fail (hatchback inside 90.6 dB against a 45 to 70 window; inside 89.7 against outside 94.3; the idle lift 17.5 where the law says 5.3).
- StarterInCabinTests, caught by the same filter: the seat is 5.4 dB (bus) and 3.2 dB (interceptor) under the kerb above 300 Hz.
- IdleOctaveCardTests.NoBandGetsFurtherFromTheFleet: 63 Hz is +15.6 against -11.8 in the ratchet on the economy, +15.5 against -8.2 on the
  midsize, +8.8 against -22.2 on the V6, +8.8 against -6.9 on the pickup (three worse, the V6 nearer); 125 Hz is better on all four (-5.3 against
  -27.4, -3.9 against -19.6, -15.7 against -24.1, -10.6 against -14.2); the pickup's overall gets worse (+3.2 against +1.4).

Renders (lever off and on; i4_economy, i4_midsize, v6; game level, both native libs): idle front at 2 m, a 10 km/h pass-by and the 45 s coast
to idle, in `inbox/inertia-chain-2026-11-29/` (not committed). Idle front rms -45.2, -45.7, -45.8 dBFS off and -20.3, -21.4, -19.5 on; the 63,
125 and 250 Hz octaves are up 25 to 30 dB each and 500 Hz and above are unchanged to within 2 dB or lower. No file clips; the only silent 50 ms
window is one at the start of each pass-by.

### Verdict and not done

The chain is a physical route to the idle's 125 Hz, and it reaches the card on the economy and midsize (35.4 and 36.8 against a median 40.7),
where block radiation and combustion pressure through the block did not. The gas torque's reaction through the roll mount does it, not
inertia. It fails four checks, so it stays off: 63 Hz overshoots by 15 dB, the full-load rule fails (block +11 to 22 dB), the idle load span is
16 to 20 dB against 8, and the diesel and the bus overshoot at every band. The mount stiffness, the mass ratio and the sheet's loss factor are
assumed, and the roll mode sits near the idle's first order, so the idle level is sensitive to the 3 mm choice. Not built: the V-bank angle (the
shaking forces are summed on one axis), engine internal modes and the direct structure-borne path above the rigid-body model, a frame or deck
plate for bikes and mowers, and a throttle-scripted pull-away render.

## 24. The mount-shake body at its level

Cody heard section 23's renders and said that is the body he means and it sounds good. The mechanism is right: the gas torque's reaction
through the roll mount into the car's sheet metal. What was wrong is the level (idle front about 25 dB over off, 63 Hz 9 to 16 dB over the
Volpe card, 125 Hz 4 to 16 dB under it) and how it grows (full-load block up 11 to 22 dB where the rule is 1 dB, idle load span 16 to
20 dB against RWTUV's 8, no-load growth 9.5 to 13.6 dB per doubling of rpm against 7.5 to 10). This section replaces each assumption that
set those levels with a derivation where an open figure exists, builds the result as lab lever `LAB_CHAIN=body`, and measures it.
Everything is behind the lever, off by default, in OpenFPS.Sound/Core, so the wire hash a4a488a085f2 and the door fingerprint
d163818bf3ff are unchanged.

### What was replaced, and from what

| Section 23 assumption | Now | Source |
|---|---|---|
| One 1 m2 sheet of 0.75 mm, loss 0.05, point mobility 0.018 m/s/N | The whole car: power in = F^2 Re(Y), Y the attachment's mobility; energy spread over the body-in-white; radiated from the car's own panels | Derived (below) |
| Shelf corners 100 and 180 Hz | Removed. An eight-section first-order pole and zero cascade whose slope is the law's own (f to the 1/4 in pressure, about 1.5 dB per octave) | Derived: the law's exponent |
| High pass at the sheet's statistical frequency | Same rule on the whole shell (`BodyStatisticalHz`), so nothing is cut in the band | Cremer and Heckl, as before |
| 3 mm mount sag, damping 0.1, engine mass 2.4 times the block, roll inertia 0.4 M a^2 | Kept. Bounce 9.1 Hz and roll 14.4 Hz | Assumed; no open figure found |

New constants, in `CarShell` (OpenFPS.Sound/Core/Engine/BodyChain.cs lines 39 to 46): `BodyMassShare` 0.25 of the curb mass for the
body-in-white, `SteelShare` 0.7 of the car's box area 2(LW+LH+WH) that is panel, `IsolationRatio` 10. The shell loss factor is
`Plate.CarSheet`'s 0.05. All are assumptions with a physical reading and no open figure behind them: the CORDIS lightweight-body reports
give body-in-white masses (115 to 229 kg for whole shells) but no mass share, and no attachment-stiffness rule or treated-panel loss factor
was found in an open thesis, note or report. The 10 times rule is the textbook isolation rule (the receiver's dynamic stiffness at least
ten times the mount's). Cross-check by derivation: the infinite-beam mobility of a 100 by 60 by 1.4 mm box rail at 125 Hz is about
1.7e-4 m/s/N, a dynamic stiffness of about 3.3 N/um, against about 0.33 N/um for the mount, so ten times holds for a box-section
attachment. The mount constants stay where they were (BodyChain.cs lines 63 and 64).

### The law (BodyChain.cs lines 80 to 111, 131, 135, 139)

1. Where the mount lands. Power into the body is F^2 Re(Y_att), with Re(Y) = omega / (10 K sqrt 2) from the isolation rule. It rises with
   frequency, so the power tilts from 63 toward 125 Hz, and it is far under the 0.018 m/s/N of a free thin sheet, which is most of why
   section 23's chain was so loud.
2. Where the power goes. Energy E = P / (eta omega) spread over the shell mass; radiated power is the panel area times Maidanik's sigma times
   rho c v^2. Written out, p^2/F^2 = (rho c)^2 sigma A_p Re(Y) / (4 pi eta omega M_b). Re(Y) grows as omega, so omega cancels and the
   pressure goes as f^(1/4). `--chain-law` prints the level per newton for each car.
3. The mount: unchanged and assumed. The share of a force through it is 1.12 at 12.5 Hz, 0.17 at 25, 0.036 at 63, 0.016 at 125.
4. The torque. The reaction on the block is minus the crank's true torque. The simulation's net torque lacks the pistons' inertia torque,
   `chainT` supplies it, and their sum is the true torque, so the sign is right as written. They oppose (correlation -0.9). `--chain-torque`
   prints the power left after they add, as a share of the sum of their separate powers. It is lowest where the inertia torque matches the
   gas torque, at about 2,000 to 3,000 rpm at light throttle (0.13 to 0.21) and at 6,100 rpm at full throttle on the I4 (0.16), and is never
   zero, so there is no rpm at which the chain's torque cancels.
5. The thud. `LAB_CHAIN=body-nothud` silences the old 180 Hz thud so the chain is the only low body. It moves the idle card's 63 Hz up
   1 to 4 dB (table below), so the two partly oppose there. It is not what sets the level, so `body` (thud kept) is the mode to judge.
6. The shelf. Removed in the body mode; `ShelfZeroHz` and `ShelfPoleHz` stay for the old mode only.

### Measured (lever against off)

Idle card, dB(A) on the ground column at 63, 125 and 250 Hz (Volpe median 35.5, 40.7, 42.8):

| Car | off | section 23 chain | body | body-nothud |
|---|---|---|---|---|
| i4_economy | 23.7, 13.3, 29.4 | 51.1, 35.4, 29.4 | 25.7, 16.0, 29.4 | 27.5, 17.8, 29.4 |
| i4_midsize | 27.3, 21.1, 35.8 | 51.0, 36.8, 35.8 | 26.9, 21.6, 35.8 | 27.6, 22.0, 35.8 |
| v6 | 13.3, 16.6, 30.6 | 44.2, 24.9, 30.6 | 14.8, 16.6, 30.6 | 16.3, 16.5, 30.6 |
| pickup_v8 | 28.6, 26.5, 40.1 | 44.3, 30.0, 40.1 | 28.8, 26.4, 40.1 | 29.0, 26.4, 40.1 |
| sportbike | 48.6, 51.7, 60.2 | 65.3, 51.4, 60.3 | 53.1, 51.7, 60.2 | 53.4, 51.3, 60.1 |
| diesel_i4 | 34.2, 30.1, 27.9 | 68.2, 55.3, 45.2 | 38.9, 28.6, 29.5 | 42.7, 29.2, 27.6 |
| transit_bus | 28.1, 29.9, 36.5 | 57.1, 54.0, 49.1 | 14.6, 28.4, 36.8 | 19.1, 27.4, 36.1 |

The body law does not reproduce the 125 Hz lift section 23's sheet gave (economy 35.4); it moves the economy's 125 Hz from 13.3 to 16.0.

Block card (`--cards parts`), block level, off against body, at 0.1, 0.5 and 0.9 of rated speed, and cruise at 50 km/h:

| Car | no load | full load | cruise 50 |
|---|---|---|---|
| i4_economy | 43.0 / 48.8 / 51.8 against 43.0 / 48.8 / 52.2 | 43.3 / 51.3 / 54.1 against 44.5 / 51.3 / 54.0 | 47.9 against 47.9 |
| i4_midsize | 42.0 / 49.6 / 51.4 against 42.0 / 49.7 / 52.4 | 43.6 / 51.2 / 53.8 against 45.0 / 51.3 / 53.6 | 46.6 against 46.6 |
| v6 | 44.2 / 50.6 / 54.0 against 44.2 / 50.6 / 54.1 | 46.0 / 53.7 / 57.1 against 46.2 / 53.8 / 57.1 | 49.5 against 49.5 |
| pickup_v8 | 47.4 / 54.2 / 57.2 against the same | 48.3 / 55.8 / 58.9 against 48.3 / 55.9 / 59.0 | 53.0 against 53.0 |
| diesel_i4 | 50.4 / 59.2 / 63.7 against the same | 63.3 / 77.0 / 81.7 against the same | 52.3 against 52.3 |
| transit_bus | 57.3 / 61.9 / 64.9 against the same | 65.0 / 70.9 / 73.7 against the same | 60.2 against 60.1 |

The full-load rule (within 1 dB of off) holds at 0.5 and 0.9 of rated speed on every car, and at 0.1 the economy is 1.2 dB over and the
midsize 1.4 over. Cruise is within 0.1 dB. The section 23 chain was 17 to 22 dB up at 0.1 and 11 to 20 at 0.9 on the cars.

The body mode leaves the growth per doubling and the idle load span at off's own values, so it neither fixes nor worsens them: no-load
growth 4.9 and 5.3 against off's 4.7 and 5.7 (economy), the idle span 8.8 against 8.6 (economy), 11.0 against 10.9 (midsize), 9.8 on the
V6, 16.5 on the pickup. The span the chain made (16 to 20 dB) is gone only because the body adds almost nothing to the block card. The
growth and span misses that remain (the pickup's 16.5, the V6 and diesel growth) are off's, and are not this section's.

Coast to idle and the slow pass-by (`--overrun-render`, `--car-fronts`, game level, both native libs, economy, midsize and V6): idle front
rms off -45.3, -45.8, -45.7 dBFS; section 23 -20.1, -21.2, -19.4; body -33.5, -35.9, -40.7. In the economy's front, off to body is
14.7 dB in each of the 31, 63, 125 and 250 Hz octaves (9.8 on the midsize, 6.5 on the V6), where section 23 was 28. Above 500 Hz the three
agree to within 2 dB. Pass-by at 10 km/h rms off -46.4, -44.4, -46.9; section 23 -27.1, -23.6, -28.1; body -43.1, -38.1, -45.6. Coast to
idle rms (economy) off -25.4, section 23 -18.8, body -24.7. No file clips and no render has a gap other than its first window.

Not reconciled: the idle card (A-weighted at the J2889 microphones, no idle lift) moves 0 to 2.7 dB at 63 and 125 Hz, while the
car-fronts renders move 6.5 to 14.7 dB across 31 to 250 Hz. Physical level (`level=physical`) gives the same 16 dB as game level, so the idle
lift is not the cause. I did not find why the two instruments differ. Listen to the renders before trusting either number.

### Tests with the lever on

A temporary hook (removed before the commit) made the body mode the default for every engine the tests build. Failures:
- CarFrontTests.TheFanIsHeardFromTheFrontOnAHotDay: the fan adds 0.9 dB at the front tap (asserted to add more).
- CityFleetVoiceTests.EveryCityVehicleSoundsAsApproved: the low band moves +3.5 dB (diesel_i4), +3.7 (diesel_truck), +0.7 (i4_midsize),
  -0.8 (i4_turbo).
- CabinTests: AHatchbackInsideIsAsLoudAsOne (76.9 dB against 45 to 70) and AnIdlingEngineIsLiftedByTheLoudnessLaw (18.5 against 9.8 to 15.8).
- IdleOctaveCardTests.NoBandGetsFurtherFromTheFleet: three bands got better than the ratchet (economy 63 Hz, 125 Hz and V6 63 Hz), none worse.
TwoOutletMachine, SoundCards, ExhaustOverrun and StarterInCabin passed.

### Verdict and not done

The derived law is a small source. It passes the 1 dB full-load and cruise rule, and the growth and span stay as off has them, but it does
not reproduce the body at the level section 23 gave it: in the renders it is 6.5 to 14.7 dB over off at idle, 10 to 20 dB under section 23's, with the
same shake. Whether that is the level Cody wants is for his ear. To reach section 23's level would need another source (a stiffer
coupling than the isolation rule gives, a smaller body share, or the engine's internal structure-borne path), and each is an assumption
this section could not source. The lever stays off.

Not done: no open source for the 10 times rule, the body mass share or the panel loss factor; the mount stiffness, damping, engine mass and
roll inertia are still section 23's numbers; the two instruments' disagreement; V-bank angle, engine internal modes and a deck for bikes and
mowers; the lever is not in the game.


## 25. Does a small engine blow down at idle

Research and measurement, lab only. The answer is that no law was found wrong in a way that brings a small car's exhaust opening
over the port's pressure, so no lever was built. The two instruments disagreed because of the measurement, not the model. Wire hash
a4a488a085f2 and door fingerprint d163818bf3ff are unchanged; no stream or render changed.

### The two instruments (step 0)

Section 24 saw `--idle-card` add 0 to 2.7 dB at 63 and 125 Hz for `LAB_CHAIN=body` on i4_economy, and an idle front 2 m render (measured
with sox sinc 88-177 Hz) rise 14.6 dB. The renders were measured wrongly. Sox's `sinc 88-177` has a transition band far wider than the
octave, so the 31 and 63 Hz energy leaks into it. Checked on the raw physical front tap of the economy car (Welch spectrum, Hann
windows of 0.34 s, octaves from the centre over and under the square root of two, dB re 20 uPa at 1 m, off against body):

| octave | 31 | 63 | 125 | 250 | 500 |
|---|---|---|---|---|---|
| FFT, unweighted | 57.1 to 73.1 | 48.5 to 59.1 | 31.2 to 31.1 | 39.0 to 39.0 | 42.2 to 42.2 |
| sox default sinc, same band | | 44.0 to 59.3 | 48.3 to 63.6 | 47.1 to 62.3 | |
| sox sinc with 8191 taps, 88-177 | | | 30.7 to 34.2 | | |

The body lever adds 16 dB at 31 Hz and 10.6 dB at 63 Hz and nothing at 125 Hz and above. The card is right: it A-weights (63 Hz
minus 26 dB, 31 Hz minus 39) and so shows the 63 Hz octave's 10 dB (its front tap column, 17.3 to 27.3 dB(A)) but nothing at 125 Hz.
The renders' lift is the 31 and 63 Hz octaves, unweighted, and it is real; the 14.6 dB was read in the wrong band. Where the body
sits, 31 and 63 Hz, an ear at game level hears it as a thump, and the card does not count it. So the card's A-weighting hides the
band the chain works in; judge it with the unweighted octave levels. `--car-fronts level=physical` now prints the front and rear tap's
octave levels from 31 Hz, unweighted and A-weighted (`IdleCardMeasure.OctaveLevels`), so no render is measured by sox's band filter.

### Real cylinder pressure at exhaust opening (step 1): not found

Searched: theses (OSU, Chalmers, UWTSD, Nottingham, Brunel by title and abstract), Pico's guided-test library, SAE abstracts, patents. No
open source gives a firing idle trace of a 1.4 to 2.5 L petrol engine read at its EVO. What was found:

- Pico Technology's guided test, "In-cylinder pressure (idle)": a trace with injection and ignition disabled, so motored, with no
  engine or rpm: on the intake stroke the cylinder goes to minus 650 to minus 750 mbar gauge (a manifold of about 26 to 36 kPa
  absolute, as the EPA engines' 22 to 28 in section 15), and at the end of the expansion stroke the pressure sits below atmospheric
  ("a depression pocket") before it rises at EVO. This is the motored case, not combustion: it shows what the pressure at EVO would
  be with no heat added.
- A polytropic exponent of about 1.3 for both compression and expansion (the textbook figure in the combustion-state patent US 5,076,098
  and the diagnostics patent US 9,903,293; the expansion index is lowest at stoichiometric and rises lean; a turbocharged diesel's
  compression index is 1.33 to 1.38 in SAE 2017-01-2252, its abstract). Not idle figures.
- Nothing for the engine, rpm, MAP or IMEP of a firing idle trace.

### Real exhaust port pressure at idle (step 2)

Time-mean exhaust back pressure at idle on a warm petrol engine: under 1.5 psi (10 kPa) generally, GM's service limit 1.25 psi
(8.6 kPa), an ASE study guide's hot-idle limit 0.5 psi (3.5 kPa). These are service limits on the mean, read at an upstream oxygen sensor
port with a gauge, not measurements of a pulse, so they bound the mean only. A patent on exhaust flow metering says the pulsations at
idle reach up to 600 percent of the mean (an unreadable scan; no absolute figure read). The pipe's own mean in the model at idle
(`--load-sweep gasexchange`, the exhaust port's mean gauge pressure over the overlap) is minus 0.2 to minus 2.9 kPa, inside the service
limits on the low side. So the mean port pressure is not the part to doubt: the null sits at about 1.0 to 1.1 bar; what decides it is the
cylinder.

### The model against them (step 3)

`--load-sweep <presets> idlebalance rpms=idle` now also prints cylinder 0's cycle-averaged trace: peak and angle, EVO angle and pressure,
the expansion polytrope from the peak to EVO and from 20 degrees after the peak (past the burn), and the compression polytrope.
Lever off:

| | i4_economy | i4_midsize | v6 | pickup_v8 |
|---|---|---|---|---|
| rpm, MAP kPa | 750, 15.7 | 751, 14.4 | 681, 15.9 | 601, 39.6 |
| IMEPg bar, gross over fuel | 1.88, 45 % | 1.64, 43 % | 1.87, 47 % | 4.10, 43 % |
| peak bar at angle ATDC | 6.67 at 17.5 | 5.65 at 18.0 | 6.10 at 19.0 | 14.6 at 16.0 |
| EVO angle ATDC, Pevo bar | 144, 0.84 | 144, 0.74 | 134, 0.93 | 116, 2.22 |
| gas at EVO, K | 1734 | 1696 | 1816 | 1717 |
| expansion n, peak to EVO / after peak+20 | 1.03 / 1.26 | 1.02 / 1.25 | 0.96 / 1.21 | 0.92 / 1.18 |
| compression n | 1.33 | 1.33 | 1.33 | 1.33 |
| residual, fill (section 15) | 14 %, 0.83 | 16 %, 0.81 | 19 %, 0.77 | 18 % |
| mean exhaust port, kPa gauge | -1.2 | -2.9 | -0.2 | -0.5 |

With `LAB_WALL=1` (the existing wall-heat lever): economy MAP 18.2 kPa, gross over fuel 41 %, peak 7.69 bar, Pevo 0.75, expansion n
1.15 / 1.40; midsize Pevo 0.65, n 1.09 / 1.36; V6 Pevo 0.83, n 1.05 / 1.33. The sourced exponent of about 1.3 lies between the lever's
off (1.21 to 1.26 after the burn) and on (1.33 to 1.40).

### Which law is off

None that crosses the null. The reasons:

- Compression exponent 1.33 and peak at 17 to 19 degrees after top centre are in the ordinary range. The expansion exponent after the
  burn, 1.21 to 1.26, is 0.04 to 0.09 under the 1.3 of the sources: no heat leaves the gas, which is the missing wall heat of section
  14. Putting it in lowers Pevo (0.65 to 0.83), farther from the null.
- Lower efficiency (section 14's sourced 30 to 35 % against the model's 43 to 47 %) leaves up to about 0.5 bar of fuel energy more in the
  gas at EVO, a rise of the order of 15 % in its temperature (1734 to about 2000 K) and so of Pevo (0.82 to about 0.95 bar), by the ideal
  gas law at the same trapped mass. Reaching 1.1 bar needs about 2300 K at EVO, which no burned gas of an idling engine has after
  expansion over a ratio of ten.
- Trapped mass: derived from the EPA Mazda 2.0 L at 848 rpm (air 1.54 g/s, fuel 0.136 g/s, 25 percent residual), 79 mg per cylinder in
  0.5 L. At CR 14 and EVO at 144 degrees (V about 13 times the clearance) the gas law gives 0.76 bar at the model's 1700 K and 1.03 bar at
  2300 K. So a real small engine of that size is also under the null unless it is hotter than any burned gas can be.
- The pickup's idle is a cam that opens at 116 degrees with a fill of 0.4 (MAP 39.6 kPa): Pevo 2.2 bar, above the null, as the V8 section
  19 found. That is the big cam, not a law.

So the model's small cars sit below the null with the real engine's trapped mass, and the sourced figures that exist (a motored idle
trace below atmospheric at EVO, mean back pressure of a few kPa) agree. What a firing trace would add is whether the real burn leaves the
cylinder above 1.1 bar for a small engine: the bounds above say not, but an indicated trace of a 1.4 to 2.5 L engine at idle with
MAP and the exhaust port pressure would settle it. Without it the pipe's idle blowdown stays a null, as sections 19 and 21 said, and
the idle body the mount-shake chain cannot reach is not in the pipe by this evidence.

### Not done

No lever was built (no law found wrong, and no per-preset number or idle branch is justified by this evidence). Not read: a firing idle
trace, a measured pipe pulse at idle, the Nottingham and Brunel theses' text (repositories answered 404 or a bot check), SAE papers
behind the paywall. The Pico figures are a diagnostics page, not a measurement report.

New lab output only: `OpenFPS.Sound/Core/LabLevers.cs` (`EngineTaps.TraceP`, `TraceT`, `TraceN`, `EvoPhase`, filled for cylinder 0
while an instrument holds taps), `EngineSynth` (two lines filling them), `IdleCardMeasure.OctaveLevels`, the `--car-fronts level=physical`
octave print, and the `--load-sweep idlebalance` trace line. Guards named in CLAUDE.md, the four replays plain and with
`DOTNET_PROCESSOR_COUNT=4`, and the engine classes pass; only VehicleMotionTests.APresetBecomesTheRightKindOfThing fails, as expected.
Five builds (server, GTK client, AudioLab, Tests, Windows client) at 0 warnings.

## 26. Cycle-to-cycle variation and the lope

Lab lever `LAB_CYCLEVAR=1` (`LabLevers.CycleVariation`, off by default; `EngineSynth.CycleVariation.cs`). Off, `DecideCharge` is what it was,
byte for byte (the same random draws in the same order).

### What the old code did

`DecideCharge` scaled each cycle's heat by a quality q built from bare constants: a walk shared by the whole engine with memory 0.72, a
spread of `CombustionVariation` plus 0.30 times a dilution ramp starting at 0.22, a roughness term, and a bimodal fall below q 0.45. None of
those numbers had a source, and the walk made one cycle follow the last.

### Figures found (free sources only)

- Laminar flame speed against the burnt fraction x of the charge, S/S0 = 1 - 2.06 x^0.77 (Rhodes and Keck, quoted in Heywood's textbook and
  in the open theses read). It is zero at x = 0.39, so the flame cannot be kept going past about 39 % residual and slows steeply before it.
- Maldonado and Kaul (ORNL, 2020, open at OSTI): their cycle model takes uncorrelated heat release noise of 2 % and a residual-dependent
  sigmoid; the lag-1 correlation of consecutive cycles comes from the residual the valves carry over, not from a stochastic walk. Finney et
  al.'s review of deterministic cyclic variability says the same.
- Johansson (Lund, SAE 962084, open copy): the flame development angle (the 0 to 0.5 % burn) and burn duration are what vary, and turbulence
  explains about half the kernel's variance. The 0-0.5 % duration spread was about 0.5 to 0.6 crank degrees at full load and 2.5 times
  that at light load with residual.
- COV of IMEP bands, secondary sources only: under 2 % is smooth, 5 to 10 % noticeable, over 10 % misfires and partial burns.
- Not found: a COV of IMEP at idle for a long-duration cam (a big V8). The model's number below is a check, not a match.

### The rule

Petrol only (diesels keep the old path). The mean charge q (the dilution ramp that sets it, the trim, the bimodal fall) is unchanged,
so no approved sound is respecified. What changes: the walk and the three bare spread terms are gone; the heat varies by 2 %
uncorrelated (`HeatReleaseCov`); and the burn's length is scaled by 1 + (KernelSpread / S(x)) times a unit Gaussian, S(x) the Rhodes and Keck
ratio at the cylinder's own residual, clamped to 90 % of the stopping dilution (`VaryBurn`). A longer burn shifts the heat late, which
lowers the work, and heat not out by exhaust opening is lost in proportion to the Wiebe burn that is done by then. Ratio check: at the idle
residual of 0.2, 1/S is 2.5, the same factor as Johansson's light load over full load.

`KernelSpread` (0.05, the relative spread of the burn at full flame speed) is a constant set by the card, not a sourced figure: Johansson's
spread is of the same order but belongs to one engine. It was set so i4_economy at idle stays near its lever-off COV (9.3 against 8.6 %).
At 0.10 the stock cars doubled their COV, which no source supports.

### Cycle card (`--load-sweep cyclecard <presets> rpms=idle,1500 sec=4 win=20`)

IMEP is net over the whole cycle at the zero-torque throttle, so it is small and its COV reads high; compare off with on, not with the bands.
Off, then on (COV, partial burn share, misfires, lag 1, peak angle spread in crank degrees):

    preset               rpm    off COV  on COV   on partial  on misfire  on lag-1  peak angle sd off / on
    i4_economy           750    8.6 %    9.3 %    0.6 %       0           -0.04     0.3 / 1.9
    i4_midsize           750    10.1 %   12.5 %   2.2 %       0           -0.11     0.4 / 2.4
    v6                   680    8.8 %    12.3 %   2.7 %       0           -0.05     0.5 / 3.9
    pickup_v8            600    5.9 %    8.0 %    0           0           0.03      0.7 / 4.5
    v8_mild              704    9.1 %    9.0 %    0.1 %       0           0.70      0.3 / 1.4
    v8_muscle            725    10.0 %   21.3 %   12.3 %      0           0.00      3.5 / 8.5
    v8_bigcam            905    14.8 %   35.6 %   21.5 %      1.3 %       -0.06     4.5 / 8.2
    police_interceptor   684    5.6 %    7.4 %    0.1 %       0           -0.02     0.4 / 3.6
    v10                  754    9.0 %    12.4 %   2.2 %       0           0.27      1.0 / 6.4

Off, the lag-1 was 0.2 to 0.3 on most presets (the walk). On, it is near zero, as the sources say, except v8_mild (0.70, 0.77 off) and
v10 (0.27, 0.63 off), where it comes from the valves' carry-over and not from a walk. At 1500 rpm and a light throttle the lever-off muscle
and big cam already show 13 to 14 % partial burns, and on they misfire 25 and 18 %: their modelled residual there is past the flame's limit.

The big cams overshoot. The model's residual at their idle (44 to 46 %) is above the 39 % at which Rhodes and Keck's flame stops, so the
law, applied honestly, gives them far more roughness than a real big-cam idle has. The fault is the residual (the open item of sections 20
to 22), not the variation rule. Nothing was tuned to hide it.

### Sound

`--idle-card` by octave, seven cars, lever off against on: all within 1.2 dB at 63, 125 and 250 Hz and 0.3 dB overall, except v6 at 63 Hz
(+2.4 dB) and pickup_v8 at 63 Hz (+1.6 dB); sportbike, diesels and bus unchanged. `--cards parts` whole, engine and pipe rows differ by up to 1.9 dB. Renders
(inbox, not committed): the small cars change by about 1 dB or less; v8_muscle loses 3 dB at 31 Hz and its loudest peak falls from full
scale to 0.36 at the rear; with `LAB_CHAIN=1` the big cams keep the low rumble (muscle +12.8 and +9.7 dB at 31 and 63 Hz over off, bigcam
+8.6 and +6.7) and the lope makes it irregular.

### Not done

Not read: the Nottingham and Brunel theses (the repositories answered a bot check or timed out), the SAE papers behind the paywall. No idle
COV for a big cam was found. The completeness term and the burn scaling are only as good as `BurnDuration` and the Wiebe shape they sit on.
Lever off is the default; on is for listening.

## 27. The car from behind at idle

Research and measurement, lab only. No law was found wrong with a sourced figure, so no lever was built. Cody (11-29) said the valve
clatter seems too loud, or the engine too quiet, and that the front of a car is louder than the back where the exhaust is. The
instrument `--idle-rear` answers where each part sits; the sourced figures for the rear are few and mostly soft. Wire hash a4a488a085f2
and door fingerprint d163818bf3ff are unchanged; no stream or render of the game changed.

### The instrument (step 3)

`--idle-rear [preset ...] [sec=S] [swap] [flat] [free]` runs the engine voice as the game builds it, warm at idle, and reads its two
taps at five microphone places, 1.2 m up, over a rigid ground (each tap mirrored in it), 1/d from each tap's place on the body, octaves
31 Hz to 8 kHz by the idle card's Welch method (never sox's default sinc), A-weighted and flat: the J2889-1 front plane (2 m either
side at the front bumper, the Volpe card's), the same pair at the rear bumper (NHTSA's "rear plane"), the centreline 2 m ahead of the
front bumper and 2 m behind the rear one, and abeam. The parts: pipe is the rear tap; valves is the front tap less the same voice with
`ValvetrainLevel` 0 (the same seed, so the difference is the valve part alone); block is the rest of the front tap. `swap` runs the
muffler kinds on one car. It has no body shadow: a tap is heard by 1/d wherever the microphone is, so what the car's body does between
the engine and a microphone behind it is not in the table.

### What is sourced (steps 1 and 2)

Front against rear on a real idling car, from open sources:

- NHTSA's FMVSS 141 final rule (81 FR 90416, 2016, VRTC stationary directivity): for the ICE cars "the sound pressure level behind the
  vehicle was 6 to 10 dB lower than that directly in front of the vehicle"; for hybrids and EVs with a speaker 12 to 15 dB. Four ICE
  cars in all (the same research used three hybrids and one EV); the notice gives no distance or car per figure.
- The Phase 3 comparison of the J2889-1 pair against a pair at the rear plane gave about 2.3 dBA lower at the rear plane and 4.5 dBA
  lower on the centreline (a search-result summary of the rule's analysis; the RIA itself would not download, so this one is not read
  at the source).

The rear level of one car, stock against aftermarket:

- A Mustang owners' muffler table: open pipe 91 dB at idle against 80 to 87 dB with mufflers (distance not stated, a forum table).
- A Porsche 993 owner (Rennlist): 63 dB at idle at 15 ft behind and 2 ft up, A-weighted, stock; the same thread lists a motorsport
  muffler at 75.1 to 79.9 dB at idle.
- A Corvette side-pipe thread: 81 to 84 dB unbaffled and 71 to 75 dB muffled, phone apps.
- SAE J2825 at idle (0.5 m, 45 degrees from the outlet, 92 dBA limit), motorcycles: a 2009 touring bike stock 78.4 dB and with slip-on
  mufflers 84.6 dB (6 dB over); Kawasaki forum, stock about 85, a silencer 3.5 dB over, none 11 dB over.
- Vendor and shop pages: a stock car 70 to 80 dB at idle and a straight pipe 100 to 110 dB; another page 82 dB for a straight-through
  muffler on a test pipe. Weighting, meter and distance not stated.

No open source was found that gives the front and the rear levels of one idling car together with the muffler, nor an idle tailpipe
spectrum of a stock car against an aftermarket one on the same car with the same meter. The rear-plane figures above are the best there
is; the two NHTSA numbers are the only measure of front against rear, and they are for stock cars.

### The model, unchanged (steps 3 and 4)

dB(A), the energy mean of each microphone group, 1.2 m up, over a rigid ground:

| car (muffler) | front plane | rear plane | front minus rear plane | centre front minus centre rear |
|---|---|---|---|---|
| i4_economy (stock) | 51.3 | 46.2 | +5.1 | +4.6 |
| i4_midsize (stock) | 52.8 | 48.1 | +4.7 | +2.0 |
| v6 (stock) | 51.4 | 45.2 | +6.1 | +6.0 |
| pickup_v8 (stock) | 57.0 | 59.5 | -2.5 | -6.3 |
| v8_mild (absorptive) | 61.9 | 73.5 | -11.6 | -12.8 |
| police_interceptor (stock) | 56.3 | 63.7 | -7.4 | -8.7 |
| v8_muscle (chambered 40) | 76.7 | 87.4 | -10.7 | -14.3 |
| v8_bigcam (chambered 40) | 80.7 | 91.5 | -10.8 | -14.1 |

The Volpe fleet's idle (19 cars, the front plane, 1.4 to 5.7 L) runs 52.5 to 60.1 dB(A), median 55.7. The three small cars sit inside
it. With a stock muffler the V8 presets sit in or just over it (v8_muscle 63.6, v8_bigcam 68.4 at the front plane when the swap
gives them the stock muffler), and with the 40-series chambered muffler they sit 21 and 25 dB over the fleet median and 17 and 21 over its loudest car; a
Flowmaster-class muffler is louder than stock at idle on a real V8, but there is no fleet figure for it.

The parts, front plane, 1 kHz, 2 kHz and 4 kHz octaves, i4_economy: whole 48.8, 45.8, 42.0; valves 48.8, 45.7, 41.7; block 17.9, 26.4,
30.3. The valve part is the whole of the front's 1 to 4 kHz on all three small cars (midsize and V6 within 0.5 dB), 12 to 31 dB over the
rest of the front tap. Against the fleet median (51.3, 49.6, 47.3) the whole is 2.5, 3.8 and 5.3 dB under.

Which part is off:

1. **Clatter too loud at the front: the share is wrong, not the level.** The valve part carries the whole 1 to 4 kHz at a level that
   matches the fleet's. Turning it down would take the cars off the Volpe card by 3 to 5 dB more. The valve law was not the cause: section
   13 found the valve part equals the whole block in the shelf at idle, and Kanda gives the valvetrain 4.2 percent of mechanical noise at
   2500 rpm (14 dB under the rest), against 12 to 31 dB over it here. The rest of the engine's mid band (the card is the whole engine's)
   is missing under the valve part, and the 125 Hz body is 10 to 17 dB short (sections 16 to 24). So "the clatter is too loud, or the
   engine is quiet" is the second: the clatter is at the card's level and what should sit under it does not. No lever turns it down.
2. **Pipe too quiet at the rear: no, for the small cars.** Their pipe is 38.7 dB(A) at the rear plane against the block's 28.6; the
   pipe holds the rear below 500 Hz and the front tap's clatter, going round, the rest (see 3).
3. **Block heard too strongly from behind: only by the instrument.** On the economy car the rear plane's 1 to 4 kHz (42.2, 41.1,
   36.1) is the valve part, 4.6 to 6.6 dB under the front's, with the pipe 21 to 41 dB under it. That is 1/d only; a body between the engine
   and a microphone behind it takes some of it off. The front minus the rear is then 5.1 against NHTSA's 6 to 10 (directly in front
   against behind, our "centre" pair gives 4.6) and 2.3 to 4.5 dBA (planes): inside the sourced spread, so the small cars have no
   fault to find.
4. **Muffler loss at idle: the largest gap, and soft.** The model's stock muffler is 22.9 dB under the chambered at the V8 muscle car's
   rear plane (64.5 against 87.4; the big cam 74.0 against 91.5; the economy car's 46.2 against 65.5 with no muffler). The sourced
   differences between stock and aftermarket at idle are 3.5 to 6 dB (the motorcycles), 4 to 11 dB (open pipe against the Mustang
   mufflers), and the straight pipe 7.8 dB over the chambered in the model against that 4 to 11. The Porsche's 63 dB at 15 ft (4.6 m)
   is 70 dB at 2 m by 1/d, and the stock V8 presets at the rear plane are 64.5 and 74.0, so they bracket it from 6 dB under to 4 dB over
   (a stock car, one speaker position, A-weighted by an app or a meter of unknown class). So the chambered V8 at idle sits well over any open
   figure for an aftermarket muffler against a stock one, but every open figure is a motorcycle or a forum table with the distance
   unstated, and section 4 found no insertion-loss figure for the muffler kinds. This is a question for a card, not a law proved wrong.
5. **V8s: the back is louder than the front by 11 to 14 dB, the opposite of Cody's report and of the 6 to 10 dB.** With the stock
   muffler the same cars are -0.9 and -5.6 dB (still not 6 to 10 the other way). The sum of causes is items 1 and 4: the front has no
   body under its clatter (the muscle car's block at the front plane is 29 to 54 dB(A) under its pipe from 63 to 500 Hz; the
   fleet's 125 Hz median is 40.7 and the model's block there 20.6), and the chambered muffler lets the pipe through. The
   hood-open case is the engine bay's own sound close by, where this plane at 2 m does not apply.

### Swap at idle (the Flowmaster comparison)

Rear plane, dB(A), whole, A-weighted (the muffler kinds on one car, `--idle-rear swap`):

| car | straight | chambered | glasspack | stock |
|---|---|---|---|---|
| i4_economy | 65.5 | 64.4 | 61.2 | 46.2 |
| v8_muscle | 95.2 | 85.9 | 93.1 | 64.5 |
| v8_bigcam | 100.2 | 91.5 | 96.1 | 74.0 |

The V8 presets' own mufflers are tuned chambered ones (87.4 and 91.5), 1.5 dB over the kind's default in the table. The chambered
muffler is 1 to 9 dB under a straight pipe on these three cars and the stock one 18 to 21 dB under the chambered and 19 to 31 under the
straight pipe.

### Decision

Nothing built. The only law whose output could be tied to a sourced front-against-rear figure is the pipe's loss through the muffler,
and the sourced differences are motorcycle and forum numbers. The figure that would settle it: one car's idle tailpipe level (A-weighted,
a stated distance and angle, a stated meter) with its stock muffler and with a named aftermarket one (a Flowmaster 40 on a Mustang or a
Chevrolet V8 is the common pair), or the Phase 3 VRTC stationary table by car (the 360 degree scan the rule's 6 to 10 dB came from),
which would give the front and rear of each car and the muffler it had.

### Renders and what to listen for

Four cars at game level (both native libraries), 15 s of idle, standing 2 m ahead of the front bumper, 2 m behind the rear bumper and
abeam at 2 m (`--car-fronts ... side level=game`). In the inbox, not committed (`inbox/exhaust-rear-2026-11-29/`). Levels as `--car-fronts` prints them
(unweighted, dBFS plus 94): economy 51.7 front, 56.3 rear, 51.2 side; V6 51.6, 54.5, 53.1; muscle car
63.3, 75.7, 70.1; big cam 65.1, 77.6, 72.1. No gaps (each second within 2.5 dB of the mean). The muscle car's rear render clips: its peak
is full scale with a flat-factor of 24 dB, because the lab's WAV has no master limiter; the game's has one. Check by ear: the economy
car and the V6 should be louder behind (a low rumble at the pipe) with the clatter in front; the V8s are louder behind by 12 dB, which
is the model's own answer, not a finding that it is right.

## 28. A bigger cam

Research and measurement, lab only. Cody (11-30), after hearing the big V8s idle with the lope and the body effect: "can you make the cam
bigger and beefier to make the cam and idle way more choppy and lopy?" Two real big-block cam cards were run in place of the current cam.
No game preset changed (`V8BigCam` is as it was), no law was changed, no stall needed a fix. Wire hash a4a488a085f2 and door fingerprint
d163818bf3ff are unchanged (only AudioLab changed). Renders are in the inbox, not committed.

### The cards (step 1)

Free sources only; no paper bought, no PDF or text of a catalogue kept in the repo. Figures are the maker's, advertised / at 0.050 in,
intake / exhaust.

    card                          advertised   at 0.050   gross lift in   LSA   rpm range    where read
    Lunati 40110927 drag race     330 / 340    279 / 289  0.680 / 0.695   110   4400-8200    CNC Motorsports listing, from search summaries (the page itself refused)
    Comp 11-752-14 drag race      318 / 338    285 / 300  0.824 / 0.800   114   5000-9000    Summit Racing product page (the page text also shows 313 for the intake)
    Crower 01488 race             309 / 316    276 / 280  0.728 / 0.716   108   4800-8300    crower.com
    Crane drag roller, 4 rows     286-324 adv  254-284    0.714-0.737     110-114            Racecar Engineering catalogue 2020-21, page 227

None of them lists the intake centreline, an idle speed, an idle vacuum, or a converter for idle (Crane's rows name a converter by stall:
"3500+", "4000+", "race"). Crower and Crane say only that a radical cam lowers vacuum. The narrow separations the brief named (104 to 108 on
340 to 360 degrees, big block) are not in free catalogues: the bigger cards are at 110 to 114. Lunati and Comp were taken as the two largest
with a complete row; Crower 01488 is the same size class and was not run.

So the two cards are bigger than the current cam in lift (17.3 / 17.7 and 20.9 / 20.3 mm against 16.0) and in duration at 0.050 in, but
not in overlap: 115 and 100 degrees against the current cam's 111 (330 / 324 on centres 246 and 462). The sourced bigger cams are beefier
but not lopier on the one number that makes a lope.

### The mapping (step 2)

`cam=current|lunati|comp` on any AudioLab instrument (`LabCams.cs`, applied once in `Program.cs` before a vehicle is resolved; it replaces the
`v8_bigcam` preset's engine only). Each lobe takes: DurationDegrees = the advertised figure; MaxLiftMm = the gross lift in times 25.4;
CentrelineDegrees from the lobe separation with the preset's own 6 degrees of intake advance (intake centre 360 + LSA - 6, exhaust centre
360 - LSA - 6; the current cam is the same rule at 108); RampFraction solved so the model's lift law (lift = max x cos2(pi/2 x angle / half
duration) to the power 0.6 + 2 ramp) gives the card's duration at 0.050 in at the valve, 0.050 x 1.7 (the rocker ratio Crane's rows use).
That gives ramps 0.065 / 0.061 (Lunati) and 0.012 / 0.022 (Comp), shorter than the current 0.13 because the cards' duration at 0.050 is long
against their advertised: no number was chosen by ear. The 1.7 is an assumption for Lunati and Comp (Comp's page says only "high-ratio
rockers"). IdleRpm (900) and IdleMapBar (0.35) stayed the preset's; IdleMapBar is an input only to the idle bypass-area estimate, and the
manifold pressure at idle is measured (current 72.8 kPa, Lunati 86.4, Comp 87.3): the model needs more idle air on the bigger lobes. No idle
vacuum was converted because none was found. `--engine-trace` now applies the environment's lab levers as `--load-sweep` does.

### Measured (step 3)

`--load-sweep v8_bigcam rpms=idle cam=...`, held at 900 rpm on the bench, the zero-torque row:

    cam       levers  residual  qual  Pevo  pipe dB(A)  block dB(A)  MAP kPa
    current   off     46.2      0.45  2.91  94.7        74.2         72.8
    current   on      46.2      0.53  2.77  90.7        74.1         72.4
    lunati    off     47.7      0.37  3.16  96.8        73.1         86.3
    lunati    on      47.7      0.40  2.90  89.6        73.0         86.4
    comp      off     46.6      0.40  3.53  97.4        73.0         87.2
    comp      on      46.6      0.48  3.42  91.9        72.9         87.1

`--load-sweep cyclecard rpms=idle sec=4 win=20`:

    cam       lever  COV      partial   misfire   lag-1
    current   off    14.8 %   3.7 %     0         0.06
    current   on     35.6 %   21.5 %    1.3 %    -0.06
    lunati    off    13.9 %   3.4 %     0         0.12
    lunati    on     45.0 %   26.8 %    2.6 %     0.00
    comp      off    11.8 %   1.6 %     0         0.06
    comp      on     47.7 %   26.7 %    3.5 %    -0.02

At 905 rpm the engine fires about 60 times a second, so lever on the weak firings (partial) per second are 13 current, 16 Lunati, 16 Comp;
missed ones 0.8, 1.6 and 2.1. Lever off the cards are no rougher than the current cam (13.9 and 11.8 against 14.8 %): with less overlap than
the current cam the modelled residual is not higher (47.7 and 46.6 against 46.2 %, much the same), so the lope the cards add comes from
the lever's own law at a residual already past the 39 % limit, and from their higher MAP and Pevo spread. The residual is again the model's
open item (sections 20 to 22), not the cards.

`--engine-trace v8_bigcam idle sec=20` (the car's own driver, after the first 8 s), rpm mean / sd / min / max:

    cam       lever off                lever on
    current   1290 / 99 / 1067 / 1526  1271 / 59 / 1151 / 1425
    lunati    1158 / 135 / 784 / 1422  1131 / 90 / 892 / 1341
    comp      1316 / 129 / 1033 / 1638 1297 / 88 / 1130 / 1500

None stalls, hunts away or races: all three run a hunting idle around 1130 to 1320 rpm, above the 900 the dyno holds (the driver's idle,
the same for the current cam), and the lope on narrows the spread. No stall means no fix was looked for.

COV against an open figure: no idle COV for a long-overlap race engine was found in free sources. The usual driveability bound for
production engines (about 10 % COV of IMEP, Heywood) is from memory and not checked here; the lever-off figures (12 to 15 %) are near it,
the lever-on figures (36 to 48 %) are far past it, as section 26 already said for the current cam. This is a check, not a fit; nothing was
tuned.

### Renders (step 4)

`--car-fronts v8_bigcam side sec=15 trim=-6 cam=...` for the three cams and tags off, lope, chain, chainlope (LAB_CYCLEVAR, LAB_CHAIN), at
front, rear and side 2 m: 36 files. Every file peaks at or under -6.2 dBFS, so the -6 trim of Cody's last folder holds for all; none
clips; the sox flat factor is 0 (two files read 4.4, with a peak 20 dB under full scale and one sample at that level: not clipping); no
gaps (about 10 ms of leading silence). Steep-filter octaves (sox `sinc -t 4`), difference against the same cam's off, front 31 / 63 Hz:
chain +9 / +7 (current), +10 / +13 (Lunati), +11 / +9 (Comp); chain and lope +15 / +11, +16 / +17, +16 / +12. Rear: chain and chain and lope
within 3 dB at 31 and 63 Hz. The lope lowers the level: Lunati 3.7 dB in front and 4.4 behind (7 to 8 dB at 250 Hz), Comp 2 dB, current 1 dB.
A weak and missing firings count taken from the waveform's envelope does not separate the versions (3 to 5 weak and 7 to 11 missing a
second at lever off, from eight overlapping pipes); the cycle card above is the count.

### Drive-by (added)

`--car-fronts cruise v8_bigcam speed=KMH [throttle=X] noparts trim=-6 cam=...` (cruise now takes `trim=DB`): 30, 50, 80 and 110 km/h at the
default throttle, and a full-throttle pass at 50 km/h, for each cam with tags off and chainlope; 60 files, each half-pass (coming, going)
its own file. The gear and rpm are the model's driver's: 30 km/h 1650 rpm gear 2; 50 km/h 2140 gear 3; 80 km/h 2330 gear 4; 110 km/h
3200 gear 4; the same for every cam within 25 rpm. `throttle=1` is a real full-load pull (throttle 1.00, gear 3): 3054 rpm current, 2985
Lunati, 2941 Comp; the pass is 1 to 8 dB louder at the kerb than the cruise one. Peaks -11.3 to -25 dBFS, no clipping, no gaps inside a pass
(the coming files start 120 ms silent). At 30 km/h the engine is not idling; the lope is there at 1650 rpm and 4 % throttle.

### Not done

No idle or vacuum figure for a big-block roller cam was found, so IdleRpm and the manifold pressure are the preset's and the model's. No
narrow-separation big-block card of the size in the brief was found free. Lunati 40110927 was read from search summaries, not its page.
The intake centreline is the preset's 6 degrees of advance. The rocker ratio 1.7 is Crane's, assumed for both cards. Crower 01488 was not
rendered. Whether a real bigger cam would idle choppier than the model's current one is not answered by these cards: their overlap is
not larger.

## 29. Stage 5: the idle's residual and the flame that carries it

The gas exchange work began from the Fox, Cheng and Heywood residual correlation (SAE 931025, as printed in the U Tokyo 2011
thesis appendix D, Eq. D-4): `Xr = C1 (OF/N)(Pi/Pe)^-0.87 sqrt(Pe-Pi) + C2 phi (Pi/Pe)^-0.74 / rc`, with C1 1.266 and C2
0.632, and `OF = (1.45/B)(107 + 7.8 theta + theta^2)(Lv,max Dv / B^2)`. The thesis's worked case (B 86 mm, Lv,max 8.5 mm,
Dv 31 mm, theta 14, rc 10.1) gives OF 0.247606052, which the formula reproduces. The lab's `fch` overlap factor is not that
quantity: it is the lift integral in deg/m, so the "Fox 21 per cent" it printed for the i6 was not the card's own figure.
With the source's OF the correlation puts the i6 at about 31 per cent at its idle manifold pressure, close to the 28 to 31
per cent the model traps, so the balance's residual is not the whole fault.

Rhodes and Keck's laminar dilution factor (Heywood, Internal Combustion Engine Fundamentals, Fig. 9-26 and Eq. 9.38),
`S_L/S_L0 = 1 - 2.06 x^0.77`, reaches zero at x = 0.387. The i6 and pickup idle on the rich side of 0.39 during the start
flare and cannot recover on the laminar speed alone. LabLevers.GasExchangeHeat is the sourced temperature law for the
residual (Woschni's gas-exchange heat); it was measured, and on its own it stalls the i6 and pickup, as it did in section
13. It is not in the all-on set.

The new law is LabLevers.TurbulentFlame (`LAB_TURBULENT`), off by default. It keeps Rhodes and Keck's laminar loss and adds
Damkohler's turbulent speed, `S_T = S_L + u'`, with `u' = S_p/2` from the turbulence intensity at TDC that scales with mean
piston speed (Heywood, Fig. 8-11). The eddies' share is weighted by `1 - S_L/S_L0`, so an undiluted charge burns exactly as
before and the law has no fitted constant and no per-preset number. It was measured with `LAB_SPARK` (the torque reserve)
and without; the spark does not close the i6/pickup stall.

The idle air controller was checked: it holds the preset's speed with an authority of 3x the idle bypass area; raising that
to 6x did not clear the stall, and with the balance on the i6 sits at 0.39 residual and the pickup at 0.40. The balance is
the source of the extra residual; without `LAB_BALANCE` the same engines hold (i6 736-751 rpm at 16 kPa, pickup 594-682 at
18-20 kPa), but the stage 5 all-on set keeps the balance because it is a stage 4 law.

All-on for stage 5 is the five stage-4 levers plus `LAB_TURBULENT`, `LAB_SPARK`, `LAB_ACCESSORIES` and `LAB_FUELCUT`;
`LAB_GASHEAT` is excluded because it stalls the same engines. Measured at 12 s, engine trace, all-on:

    preset        rpm          MAP kPa   residual   misfires/100   state
    i4_economy    750          17        16 %       0              holds
    i4_midsize    752          15        17 %       0              holds
    v6            634-728      17-19     25-27 %    0              hunts
    i6            0            1000      38 %       0              stalls
    v8_mild       679-702      19        29-31 %    0              holds
    pickup_v8     0            1000      37 %       0              stalls
    boxer4        673-698      17-18     23-25 %    0              holds
    v8_bigcam     579-1182     75-89     37-49 %    0-50           hunts
    v8_bigcam comp 791-942     90-94     37-49 %    0-50           hunts

The start flare is where the i6 and pickup die: they pass 0.39 residual before the flame law can pull them back, and the
idle air governor is still winding open. The MAP stays far below the EPA's 25 to 28 kPa (the Jimny manual's 28 to 42 kPa is
the only per-preset idle vacuum found; no figures were found for the others), and no constant was fitted to move it. The
low bands of the idle card move with the charge for the holding engines; the stalled ones are named in the render READMEs.
The stage 4 full-load table, dyno and ledger were rerun with this set and are reported as measured, not tuned.


## 30. Stage 5, second round: every stock engine idles

The stage 5 idle had two stalls: the i6 and the pickup V8 crossed 0.39 burnt gas and the laminar extinction test
stopped a flame the model's own turbulent law was carrying. This round fixes that law, measures the idle's energy
split on a free idle rather than a held one, and says where the vacuum and the hunts still stand. One engine law
changed; nothing else in the engine moved with the levers off.

### The start, in words

The pickup and i6 do not die on their first charge. At 1.75 s the pickup's first firing is at 1746 rpm on 2 per cent
residual, and the i6's at 2102 rpm on 6 per cent: both light. The pickup's flare then crosses 39 per cent at 2.25 s
and, under the old extinction test, 100 per cent of that charge misfired; it recovers as the idle air opens. What
kills it later is the settled idle: at 5.25 s it is at 645 rpm and 38.6 per cent, at 5.5 s at 213 rpm and 39.0 per
cent with 62.5 per cent misfiring, and by 5.76 s it is stopped. The i6 is slower: it sits at 725 to 770 rpm and 34 to
37 per cent for seconds, reaches 38.9 per cent at 9.03 s with a third of the charges misfiring, and is at 54 rpm by
9.28 s on 39.3 per cent. The 39 per cent is exactly Rhodes and Keck's zero (Heywood, Internal Combustion Engine
Fundamentals, Fig. 9-26 and Eq. 9.38, `S_L/S_L0 = 1 - 2.06 x^0.77`, zero at 0.387), and the old test applied it even
when `LabLevers.TurbulentFlame` had added Damkohler's `S_T = S_L + u'`.

The candidates a real calibration carries were tested against their sources. Speeduino's manual (Cranking and ASE
pages) gives a cranking ignition advance of 5 to 10 degrees before top dead centre and an after-start enrichment of
about 5 per cent hot, 50 per cent cold, lasting 1 to 2 s hot and up to 20 s cold, over the cranking enrichment.
rusEFI's cranking page gives 0.6 to 0.8 lambda while cranking, a 1.2 after-start multiplier for a number of cycles,
5 to 10 degrees of cranking advance (5 to 15 less than idle), and an idle air valve held at about 50 per cent while
cranking. The model's first charges already trap 2 to 6 per cent residual and light without any of this; extra fuel
or less advance would not carry the later 39 per cent charge. The idle air is not slow either: it is at 0.005 of the
bore at 1.75 s and 0.001 by 2.0 s, so it is open and then closing, not winding open while the flame dies. The stall
is the extinction test, not the start mixture, spark or valve.

The law now reads: under `TurbulentFlame` the laminar stop is not applied; `VaryBurn` still scales the heat by the
share of the burn that finishes before exhaust opening, so a charge too slow to finish still loses heat. It has no
new constant and no per-preset number. Measured with the all-on set at 20 s, the i6 holds 636 to 763 rpm (mean 694)
at 21.7 kPa and the pickup 512 to 687 (mean 603) at 22.9 kPa, no misfires; before the law both were at 0 rpm and
1,000 kPa by 9.3 and 5.8 s. The pickup still hunts more than the others.

### The idle's vacuum and its losses

The free-idle ledger is a new instrument, `--idle-lab <presets> ledger sec=12 win=4` (the source is
`OpenFPS.AudioLab/Spikes/IdleLabSpike.cs`; the watch mode prints speed, manifold pressure, idle air and burn every
20 ms). It runs the driver's crank and idle with no brake, clears the taps after the start, and divides by the
cycles trapped in the window, so it measures the idle the car actually holds. The stage-1 `--load-sweep ledger` holds
the speed on the dyno and its zero-throttle point is still the start-recovery air, not the free idle; the numbers
below are the free ones.

i4_economy at 750 rpm, all-on, per cylinder-cycle; the second column is the same with `LAB_WALL=1`:

| term | all-on | with wall heat |
|---|---:|---:|
| MAP, kPa | 17.8 | 19.1 |
| fresh air, mg | 62.5 | 74.2 |
| residual | 15.6 % | 16.5 % |
| fuel energy, J | 176.2 | 209.3 |
| heat released, J | 170.7 | 203.2 |
| gross work, J | 72.7 (41.3 %) | 72.0 (34.4 %) |
| pumping, J | -33.3 | -32.5 |
| wall heat, J | 0.0 (0.0 %) | 56.7 (27.1 %) |
| exhaust enthalpy, J | 142.3 | 124.3 |
| intake enthalpy, J | -12.0 | -17.8 |
| friction, J (bar) | 26.1 (0.65) | 26.3 (0.65) |
| accessories, J (bar) | 13.2 (0.33) | 13.0 (0.33) |
| brake, J | 0.0 | 0.2 |

The terms against the published figures:

- **Friction** is 0.65 bar at 750 rpm on the model. Knauder et al., Lubricants 2019, 7, 105, measured 0.4 bar for the
  sub-assemblies at 1,000 rpm and 90 C (valvetrain 0.16, mains 0.07, big ends 0.03, piston group 0.13 to 0.17),
  excluding the pumps. The model is above that, not short.
- **Oil and water pumps and the alternator**: the Patton, Nitschke and Heywood auxiliary term is 8.3 kPa, and the
  loaded 200 W alternator at the idle is 0.26 bar by Perreault's efficiency and the measured Toyota alternator load;
  the model's 0.33 bar is in that range. `LAB_ACCESSORIES` is on.
- **Pumping** is 0.83 bar at 17.8 kPa, higher than a real idle's, because the model needs a lower MAP to make the
  same work; it is a loss that is too large, not too small.
- **Combustion efficiency** is 96.9 per cent (170.7 of 176.2 J). Heywood's warmed petrol engine is about 95 per cent
  (2 to 3 per cent HC plus 1 to 2 per cent CO); the model is two points high, worth under half a kPa, not the gap.
- **Heat to the walls** is the one term that is zero in the all-on set. Woschni's law is already in the model behind
  `LabLevers.WallHeat` (`LAB_WALL`, off by default); on, it takes 56.7 J, 27.1 per cent of the fuel, and the gross
  efficiency falls from 41.3 to 34.4 per cent. I did not find an open, idle-specific coolant-plus-oil percentage to
  put beside that figure; the energy-balance diagrams (MIT 2.61 lecture 18 after Heywood Fig. 12-1) separate "to
  coolant" and "combustion chamber wall heat transfer", and a warm idle cannot send zero to either. The model's zero
  is the short term by construction, and its own wall law puts the split in the range where the rest of the terms sit.
- **Gross indicated efficiency** is 41.3 per cent with the wall off and 34.4 per cent with it on. The full-load
  indicated efficiency of a real petrol engine is about 35 to 40 per cent, and a throttled, dilute idle is lower, so
  34.4 is not high; 41.3 is. No idle-specific indicated-efficiency curve was found, so this is a check, not a fit.

The short term is therefore the wall heat. The existing lever is the fix and is off by default; it is not in the
stage-5 all-on set, which is why the all-on MAP stays low. It does not close the gap on its own: with it on, the
i4_economy is at 19.1 kPa, the i6 at 28.2 kPa (but hunting 359 to 1,161 rpm at 20 s), the pickup at 26.1 kPa, and the
v6 at 18.3 kPa. The remaining difference is the fill: the i4 traps 74.2 mg of fresh air at 19.1 kPa, where the EPA's
Mazda 2.0 traps about 55 mg at 25.5 to 28.5 kPa; the model's fill is 0.47 to 0.81 against the measured 0.27 to 0.48.
That is section 15's finding, not a missing loss, and no loss can move it without over-filling the cylinder.

An idle-only wall-heat lever was tried: apply Woschni's heat when the pedal is shut and the speed is below 1.5 times
the idle. It stalls the v6 and i6, because the step in wall loss arrives while the idle's torque reserve is at its
thinnest. A full `LAB_WALL` at idle at 20 s lets the i6 hunt 359 to 1,161 rpm. Neither is shipped, and no second
lever was added: the wall heat lever already exists and is off, and a new lever that stalls is not a fix.

### The hunts

The v6 with all-on holds 636 to 703 rpm at the 0.25 s trace (67 rpm), and a 20 ms watch of the same idle shows 624
to 729 rpm (105 rpm) with a slow period of about 1.1 to 1.8 s. The idle air swings 0.00037 to 0.00118 and the spark
-12.5 to 0 degrees; the burn quality stays at 1 and the cycle card's COV of IMEP is 4.0 per cent with no misfires.
With every lever off the v6 swings 631 to 725 rpm, so the stage-5 laws did not create the hunt. `LAB_BALANCE=0`
narrows it to 662 to 697; the balance's residual changes the amplitude but is not the only cause. The governor gain
sweep is the controller's signature: gain 1 gives 654 to 748, 2 gives 631 to 733, 4 (the preset) 636 to 703, 6 gives
652 to 707, 8 gives 654 to 716, 20 gives 656 to 706, and 50 goes unstable at 613 to 1,069. The published idle-speed
controller is a feedforward load table plus a closed loop, typically gain-scheduled, on the throttle and spark
(Yildiz et al., MIT, "Adaptive Posicast Controller for the Idle Speed Control Problem", introduction): the model has
no feedforward, so its integral carries the accessory load, and one preset gain serves every engine. That is the
controller, not the combustion. A plant-based feedforward or gain schedule would be a new law; it was not built,
because the model has no stored plant (inertia, plenum, torque sensitivity) and a gain from these sweeps would be a
fit. The measured figure is reported: the stock v6 does not hold 25 rpm.

The pickup (512 to 687 rpm) is both: COV 7.7 per cent, 0.9 per cent partial burns, and the same air-and-spark surge.
The Comp big cam holds 845 to 944 rpm, COV 8.6 per cent, 1.7 per cent partial burns, no misfires; its lope is the
overlap and residual (82 to 92 per cent MAP is not the issue; the residual is 40 per cent), and a big cam is allowed
to lope. The stage-5 table's 0 to 50 misfires per hundred on the big cams are gone with the extinction fix.

### The idle card

`--idle-card` at warm idle, two microphones by energy, ground, model minus the Volpe median, dB; off / all-on:

| preset | 63 | 125 | 250 | 500 | 1k | 2k | 4k | 8k | overall |
|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| i4_economy | -11.8 / -12.5 | -27.4 / -25.1 | -13.4 / -13.0 | -11.5 / -11.6 | -2.5 / -2.4 | -3.7 / -3.7 | -5.3 / -5.3 | -7.8 / -8.2 | -4.1 / -4.1 |
| i4_midsize | -8.2 / -9.1 | -19.6 / -20.7 | -7.0 / -8.6 | -7.6 / -7.8 | -4.7 / -4.6 | +0.1 / +0.1 | -2.7 / -2.9 | -2.4 / -3.4 | -2.7 / -2.8 |
| v6 | -22.2 / -17.5 | -24.1 / -22.2 | -12.2 / -10.9 | -6.7 / -7.2 | -6.2 / -6.6 | -1.1 / -1.8 | -4.7 / -4.9 | -6.1 / -6.9 | -4.2 / -4.7 |
| i6 | -2.7 / -1.1 | +12.5 / +15.0 | +5.5 / +7.7 | +2.3 / +1.6 | -1.0 / -1.0 | +3.1 / +2.8 | -1.4 / -1.4 | -1.6 / -2.9 | +3.0 / +4.0 |
| pickup_v8 | -6.9 / -4.1 | -14.2 / -13.6 | -2.7 / -2.7 | -0.5 / -1.6 | -0.5 / -0.7 | +4.4 / +4.3 | +0.9 / +1.1 | -11.7 / -12.1 | +1.4 / +1.3 |
| v8_mild | +0.7 / +2.9 | +11.1 / +12.3 | +9.4 / +8.5 | +8.8 / +5.9 | +1.5 / +0.4 | +7.9 / +5.2 | +0.8 / -0.1 | +1.6 / +2.4 | +6.4 / +4.7 |
| boxer4 | +2.6 / +6.7 | +7.7 / +9.6 | +6.2 / +6.1 | -1.7 / -2.1 | -5.9 / -6.3 | -0.9 / -1.0 | -4.2 / -4.5 | +0.5 / +0.1 | -0.3 / +0.1 |

The laws move the low bands by at most 5 dB. The 63 and 125 Hz bands stay short on the i4_economy (12.5 and 25.1
dB) and the v6 (17.5 and 22.2 dB); the i4_midsize's 125 Hz is 20.7 short. The i6 and pickup now appear at all,
because they now idle. `LAB_CHAIN` and the body chain were not touched. With the MAP not right, the remaining
shortfall is reported, not filled with gain.

### Tests, guards and ratchets

The new class `EngineIdleStage5bTests` has 8 tests: the seven stock presets (i4_economy, i4_midsize, v6, i6,
pickup_v8, v8_mild, boxer4) idle at over 400 rpm after a 0.6 s crank and 12 s of idle with every stage-5 lever on,
and the pickup's idle at more than 40 per cent burnt gas keeps burning with `TurbulentFlame` on while the same
engine with the lever off still takes the laminar stop. It passed 8 of 8.

The guard and engine runs, each filtered, in this order: guards 86 passed; stream and voice guards 73; render
fingerprint, binaural and reverb 29; EngineSynth, detail, mutation and continuity 47 passed with 1 skipped
(`BigCam_IdlesRougherThanStockCam`); friction, heat, dyno and render cost 23; render pool, reflections and switch-off
15; idle residual, idle card, overrun and radiation 21; knock, sound cards, shared movement and tyre friction 32;
the four replays 36 plain and 36 with `-e DOTNET_PROCESSOR_COUNT=4`. All passed; no stored stream, render or replay
moved with the levers off, and `RenderFingerprint` passed, including `engine.v8_muscle`. The two surveys were rerun;
the EnginePackages and LibraryBoundary files, types, allowed and layer lists are unchanged (2,138 types, 184,799
edges, 1,368 statics, 6,055 static refs, 2,723 asset uses, 651 files, 10 crossings). The wire hash after the commit is
`fdfae1397eaa`; the door fingerprint is `d163818bf3ff`; no new `[Tunable]`.

### Renders

`~/.cache/openfps-build/engine-tune-5b/renders/`, 72 16-bit WAVs, one gain for all of them: `trim=-14 dB`. That gain
was needed because the i6's free rev comes within 0.4 dB of full scale at -6 and clipped at -8; at -14 the largest
peak is 0.927 of full scale (-0.66 dBFS), no file clips, and the longest run of exact zero is 2.2 ms. The folder's
`README.txt` lists every file's RMS and peak and what to listen for; the idle files:

| preset | idle off RMS / peak | idle laws RMS / peak |
|---|---:|---:|
| i4_economy | -66.2 / -47.5 | -62.3 / -42.4 |
| i6 | -53.5 / -25.4 | -50.5 / -24.2 |
| pickup_v8 | -55.5 / -37.5 | -55.1 / -35.9 |
| v6 | -64.7 / -44.6 | -61.6 / -44.5 |
| v8_bigcam comp | -37.6 / -21.8 | -40.9 / -21.7 |
| v8_mild | -49.3 / -23.2 | -46.9 / -24.4 |

`slap/` has 48 files (six presets, four states, off and on); its RMS runs -66.2 to -25.0 dBFS and its peaks -52.3 to
-0.7 dBFS. `game/` has 24 files (four presets, front 2 m, rear 2 m, pass-by at 10 km/h, off and on); its RMS runs
-60.2 to -44.3 dBFS and its peaks -44.9 to -25.8 dBFS. The full game level table:

| file | RMS dBFS | peak dBFS |
|---|---:|---:|
| i4_economy_1_now_idle_front2m.wav | -59.2 | -40.6 |
| i4_economy_1_now_idle_rear2m.wav | -54.8 | -41.6 |
| i4_economy_1_now_passby10.wav | -59.0 | -39.5 |
| i4_economy_2_laws_idle_front2m.wav | -59.8 | -40.9 |
| i4_economy_2_laws_idle_rear2m.wav | -54.7 | -42.9 |
| i4_economy_2_laws_passby10.wav | -59.3 | -39.5 |
| i6_1_now_idle_front2m.wav | -57.9 | -40.1 |
| i6_1_now_idle_rear2m.wav | -45.9 | -27.5 |
| i6_1_now_passby10.wav | -46.7 | -25.8 |
| i6_2_laws_idle_front2m.wav | -56.1 | -42.2 |
| i6_2_laws_idle_rear2m.wav | -44.2 | -30.4 |
| i6_2_laws_passby10.wav | -46.5 | -28.1 |
| pickup_v8_1_now_idle_front2m.wav | -56.4 | -43.3 |
| pickup_v8_1_now_idle_rear2m.wav | -44.8 | -34.1 |
| pickup_v8_1_now_passby10.wav | -55.5 | -37.7 |
| pickup_v8_2_laws_idle_front2m.wav | -56.9 | -43.3 |
| pickup_v8_2_laws_idle_rear2m.wav | -46.0 | -35.7 |
| pickup_v8_2_laws_passby10.wav | -56.1 | -40.2 |
| v6_1_now_idle_front2m.wav | -59.7 | -42.4 |
| v6_1_now_idle_rear2m.wav | -56.5 | -44.9 |
| v6_1_now_passby10.wav | -59.8 | -39.5 |
| v6_2_laws_idle_front2m.wav | -60.2 | -43.2 |
| v6_2_laws_idle_rear2m.wav | -53.5 | -44.1 |
| v6_2_laws_passby10.wav | -57.4 | -39.1 |

The hunts, stalls and misfires are named in the README: the v6 hunts in both folds at idle, the pickup hunts more
with the laws on, the i6 does not stall and does not misfire with the laws, and the Comp big cam lopes without
misfiring. The i6's free rev is the loudest file; the one gain is why it is 14 dB down.

### Sources and what was not read

- Rhodes and Keck's laminar factor and its zero: Heywood, Internal Combustion Engine Fundamentals, Fig. 9-26 and Eq.
  9.38, as already in `EngineSynth.CycleVariation.cs`; Damkohler's `S_T = S_L + u'` with `u' = S_p/2`: Heywood Fig.
  8-11, already in `EngineSynth.CycleVariation.cs`. The new law adds no constant.
- Cranking and after-start fuel and spark: Speeduino manual, "Cranking" and "ASE",
  https://wiki.speeduino.com/en/configuration/Cranking and https://wiki.speeduino.com/en/configuration/ASE; rusEFI
  wiki, "Cranking", https://wiki.rusefi.com/Cranking/ (read 1 December 2026).
- Idle speed control structure: Y. Yildiz et al., "Adaptive Posicast Controller for the Idle Speed Control Problem",
  MIT, 2009, `research_notes/Engine tune/dl/Yildiz-MIT-idle-speed-control.pdf`, introduction and Section I.
- Friction: Knauder et al., Lubricants 2019, 7, 105, sections 3.1 to 3.3, as read for section 14; Patton, Nitschke
  and Heywood's auxiliary term, 8.32 kPa, quoted in Kamil 2014, Eq. 7; the loaded alternator from Perreault's
  efficiency and the Toyota alternator bench, as in section 4.
- Heat flow: MIT 2.61 Internal Combustion Engines, lecture 18, "Engine heat transfer", after Heywood Fig. 12-1
  (energy-flow diagram), https://ocw.mit.edu/courses/2-61-internal-combustion-engines-spring-2017/.
- Not found free: an idle-specific coolant-plus-oil percentage, and an idle gross-indicated-efficiency curve. The
  wall figure above is the model's own Woschni run, not a published idle split, and is labelled as such.

### Judgment calls

- The extinction skip is a consistency fix, not a new combustion model: the turbulent speed the lever already adds
  is what carries the flame, and the burn's completeness still takes its late-burn loss. With `LAB_TURBULENT` off,
  the old laminar stop is unchanged and no stored sound moves.
- The wall heat is the short term, but it is a full-load law and is not in the 5b all-on set. Its lever stays off;
  an idle-only variant was tried and stalls, so the honest result is the low MAP, not a new lever that idles badly.
- The v6's hunt is the controller's, and fixing it needs a plant model and a feedforward the repo does not have. The
  gain sweep is reported rather than fitted. The stock v6's 25 rpm target is not met.
- The pickup's start still flares to about 1,850 rpm and the i6's to about 2,100; a production after-start enrichment
  and its spark would reduce that, but it is not what killed them and the start's sound is Claude's work.
- The idle card's low bands are short and the MAP is not right; the report names both and does not fill either with
  gain or a fitted constant.
- The renders use -14 dB rather than the stage 4's -6 dB because the i6's free rev clips above -11; the one gain is
  stated in the README and no file is normalised.
- The free-idle ledger is a new instrument, and its `--idle-lab` watch and ledger are lab-only; nothing in the game
  calls them.

### Commits

- `bff027cc` the turbulent extinction fix, `--idle-lab`, and `EngineIdleStage5bTests`; wire hash `fdfae1397eaa`; door
  fingerprint `d163818bf3ff`.
- The results commit that adds this section; wire hash `fdfae1397eaa`.

## 31. Stage 5, third round: the idle controller

The 5b report named the next work: a feedforward load table and a gain-scheduled closed loop on throttle and spark,
because the v6's hunt was the controller. This round builds it behind `LabLevers.IdleControl` (`LAB_IDLECTL`), off
in the game. The full derivation, sources, gains and tables are in `docs/ENGINE_TUNE.md`, "Stage 5, third round";
this section is the card and the result in the exhaust plan's terms. The wire hash is `6697bea49384` and the door
fingerprint `d163818bf3ff`; neither moved, and nothing in the game is switched on.

The controller has three parts. The feedforward is the air a known load needs as a share of the air the engine's
friction already needs, with the alternator, driveline, fan clutch and air conditioner now engine torque inputs (all
zero in the game). The air loop is a slow integral whose gains come from the engine's inertia, the live manifold fill
time and the friction slope, its crossover a tenth of the plant's natural frequency. The spark loop is a fast PD on
the fast part of the speed error, holding a reserve ten degrees below MBT; MBT comes from the engine's own closed
cycle at its idle charge (34 degrees on the stock presets; `LAB_SPARK`'s 8 degrees is the lower clamp). Every gain is
the engine's plant; no preset gain is used, and `IdleGovernorGain` is not consulted on a stock injected engine with
the lever on. A charge over 60 per cent burnt gas is a race cam: the fast loops cannot see a clean cycle there, so
it keeps the old low-governor and lopes. Carburettor and diesel keep their own controllers.

**The idle card.** `--idle-card` at 6 s, two microphones by energy, ground, model minus the Volpe median, dB; 5b
all-on / with `LAB_IDLECTL`:

| preset | 63 | 125 | 250 | 500 | 1k | 2k | 4k | 8k | overall |
|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| i4_economy | -17.9 / -16.8 | -30.8 / -30.7 | -16.1 / -15.3 | -13.2 / -13.3 | -5.7 / -5.5 | -3.9 / -3.8 | -7.5 / -7.6 | -10.1 / -10.1 | -6.1 / -6.0 |
| i4_midsize | -14.8 / -15.0 | -26.4 / -27.7 | -13.0 / -13.8 | -10.3 / -11.2 | -6.8 / -7.7 | -4.3 / -5.1 | -7.0 / -7.6 | -5.5 / -5.7 | -6.3 / -7.1 |
| v6 | -22.8 / -20.7 | -27.5 / -23.4 | -15.5 / -14.7 | -9.7 / -9.8 | -7.7 / -7.5 | -5.1 / -5.0 | -7.2 / -7.8 | -8.9 / -9.6 | -7.1 / -7.1 |
| i6 | -6.1 / -6.3 | +9.4 / +5.4 | +2.6 / -0.8 | -1.9 / -3.4 | -2.6 / -2.9 | -1.4 / -1.7 | -4.8 / -5.9 | -4.8 / -7.0 | -0.3 / -1.9 |
| pickup_v8 | -8.8 / -10.9 | -18.2 / -20.0 | -7.9 / -8.6 | -3.5 / -4.7 | -2.1 / -3.4 | +0.5 / -0.9 | -2.5 / -3.7 | -14.3 / -15.7 | -1.7 / -3.0 |
| v8_mild | -3.1 / -1.3 | +6.4 / +4.0 | +2.9 / +2.4 | +2.6 / +2.0 | +1.1 / +0.8 | +3.7 / +3.3 | +1.3 / +1.2 | +0.5 / -0.6 | +2.6 / +2.1 |
| boxer4 | +1.0 / +1.2 | +3.8 / +3.8 | +0.5 / -0.6 | -5.2 / -5.2 | -6.1 / -6.2 | -3.6 / -3.8 | -5.4 / -5.8 | -1.9 / -2.8 | -3.3 / -3.6 |

The controller moves every band by at most 2.5 dB; the low bands are as short as 5b left them and are not filled
with gain. The v6's 63 and 125 Hz are 20.7 and 23.4 short, the i4_midsize's 125 Hz 27.7; `LAB_CHAIN` was not touched.

**The idle and the loads.** At 44.1 kHz, 24 s and a 10 s window, the mean is within 11 rpm of the target on every
stock preset and there are no misfires. The controller improves the worst cases: all-off i4_midsize 8.40 to 2.45 per
cent COV, all-on pickup 12.89 to 6.08, all-on i6 4.35 to 3.54. It leaves the all-on v6 slightly rougher (2.57 to
2.88) and adds about a point to the all-on v8 and boxer (1.71 to 2.94, 2.31 to 3.02). The 25 rpm raw band is still
not met on the v6 and pickup; the mean and the air are. A 20 per cent A/C torque step is back within 25 rpm in 0.6
to 2.3 s with the controller, against 3.1 s on the stock v6 and never inside 8 s on the stock i6 and v8; the v6's
dip grows from 48 to 102 rpm while its recovery improves from 3.1 to 0.8 s. The stock pickup takes 7.8 s, the
controller 1.9. The pickup's inherent ripple still dips about 220 rpm on a 20 per cent step at the 48 kHz game rate,
which is why its test uses the lower 10 per cent of Hanon's A/C range.

**The big cam.** `v8_bigcam` measures 83 per cent burnt gas at its 900 rpm idle; the controller does not act there
and the old governor lopes it. Stock all-on 900 rpm (856-937), 1.71 per cent COV; with the lever 899 (862-932), 1.45
per cent, no misfires, no stall. The lope is not flattened. The 5b's 8.6 per cent was that report's own Comp
big-block measurement; this is the 44.1 kHz free idle.

**Tests and renders.** `EngineIdleStage5cTests` passes 18 of 18; with the 5b class, 26 of 26. The engine and vehicle
classes pass 312 with the known `BigCam_IdlesRougherThanStockCam` skip; the replays 36 plain and 36 with
`DOTNET_PROCESSOR_COUNT=4`; the guards 192 passed, with the two survey ratchets fixed by the new file's list line,
then LibraryBoundary and EnginePackages 35 of 35. The surveys move from 2,138 to 2,148 types, 184,799 to 185,587
edges and 651 to 656 files, 10 crossings; types, layers and allowed unchanged. The renders are 72 files in
`~/.cache/openfps-build/engine-tune-5c/renders/`, the `1_5b` and `2_control` folds: `game/` no trim (largest peak
0.454), `slap/` -14 dB (largest 0.927), no clipping, the pass-by lead 98.7 ms and no silence after the first tenth.
The README names the hunts and the lope.

The controller is a lab result, not ready to switch on: it holds the mean and steadies the air, and it helps the
pickup, the i6 and the all-off midsize, but the raw 25 rpm band remains and the smooth all-on engines are a little
rougher. The next round is the air/spark split against the charge's own spread, not a preset gain.

### Commits

- `d404188a` the controller, `LAB_IDLECTL`, `--idle-control`, `EngineIdleStage5cTests` and the survey lists; wire
  hash `6697bea49384`; door fingerprint `d163818bf3ff`.
- The results commit that adds this section; wire hash `6697bea49384`.

## 32. Where a muffler's losses act (lab lever `MufflerLossLaw`, on in the game)

Cody, 2026-12-02: "diesel engines start and I hear almost no exhaust." Instrument: `--exhaust-cards <preset> parts`
(the preset's muffler with one loss taken out at a time, against a straight pipe) and `source` (the straight pipe with
one source setting changed), each with `rpm=N` or `rpm=idle`. dB(A) at 0.5 m, 45 degrees, hard ground.

### Where the diesel's idle goes (lever off)

| Case, 750 rpm | diesel_i4 | i4_economy (1063 to 1167 rpm) |
| --- | --- | --- |
| Straight pipe | 75.2 | 91.0 |
| Straight pipe, no turbine | 83.8 | (none) |
| Own muffler | 42.5 (insertion loss 32.7) | 67.1 (23.9) |
| No baffle | 56.3 | |

- The muffler: the diesel's takes 32.7 dB(A) at idle, the petrol's 23.9. EPA Victoria gives a muffler's whole effect as 15
  to 25 dB(A). The baffle alone is 14 of the diesel's 33.
- The source: the diesel's straight pipe is 16 dB under the petrol's at idle, although its cylinder pressure at exhaust
  opening is twice the petrol's (1.91 against 0.89 bar, `--load-sweep grid rpms=idle`). The turbine takes 8.6 of it;
  without it the diesel is still 7 dB under, and 24 dB under at 250 Hz (70.8 against 94.8). The gas temperature (180
  against 330 C), the wall loss (2.5 against 1.8) and the mid pipe's length each move it by 1.4 dB or less. Why the
  higher pressure makes less sound is not found yet.
- It is the cylinders, not the pipes. `--exhaust-cards <preset> source pipes=<other>` prints the sum of the pressures at
  the exhaust valves beside the radiated level and puts the other preset's exhaust, straight, with no turbine, on this
  engine. At idle the diesel's valves carry 148 and 137 dB at 125 and 250 Hz against the petrol's 165 and 162. The
  diesel's engine into the petrol's exhaust: 144.8 dB at 250 Hz at the valves, 84.0 dB(A) radiated. The petrol's engine
  into the diesel's exhaust: 162.6 dB at 250 Hz, 93.2 dB(A). The 63 Hz band is within 10 dB either way. Section 13 found
  the petrol's idle pressure at exhaust opening below the back pressure (0.82 to 0.89 bar against about 1.1), so its
  pulse at the valve is an inflow; the diesel's is an outflow from 1.9 bar, larger and smoother. Which one a real pair
  of engines shows needs a sourced idle spectrum at the port or the tailpipe; none was found (2026-12-02).

### The law

Off, a baffled chamber is a flat gain on both travelling waves at every frequency (`Pipe.SetExtraLoss`), and so is the
packing. That damps the still pressure in a can at low frequency, which a partition does not do. On:

- A partition is a resistance in series between its two chambers (`Junction.Series`): the pressure across it drives the
  volume velocity through it, and equal pressures lose nothing. The resistance is the orifice's linearised drop, R = 2
  dp / Q, and dp rises as Q squared, so R rises with the mean flow. It is anchored where the old gain was: at full-load
  flow a partition passes the preset's share 1 - BaffleLoss / 2 of what the bare area change would. Only partitions
  carry it (N - 1 for N chambers); the last chamber's far end is the outlet.
- The packing keeps only its corner's low-pass, not its flat gain.
- Check against a measured drop: Rakosi (Annals of the University of Oradea, 2015) gives a diesel passenger car's muffler
  2 to 5 mmHg at no load and 15 to 30 at half load, both at 1500 to 1800 rpm. The model's partitions scaled to the
  2.8 litre at 1800 rpm and no load give about 11 mmHg against his 12 to 20 scaled. His sound levels (about 90 dB(A) at no
  load) are not usable as free-field readings and were not used.

### Measured, lever off (`LAB_MUFFLER=0`), partitions only (`LAB_MUFFLER=baffle`), all on (the game since 2026-12-03)

| Preset, rule rpm | off | partitions | all | published (section 3) |
| --- | --- | --- | --- | --- |
| i4_economy 3664 | 71.3 | 77.2 | 79.9 | 74 to 77 |
| i4_midsize 3546 | 75.0 | 82.9 | | 77 |
| v6 2612 | 78.1 | 83.7 | 86.0 | about 82 |
| diesel_i4 2835 | 71.3 | 66.9 | 68.6 | 73 to 75 at 2850 to 3000 |
| diesel_truck 1168 | 71.1 | 75.2 | 77.4 | |
| v8_mild 3112 | 104.3 | | 109.6 | |
| w16 2561 | 93.1 | | 95.8 | |
| v10 2598 | 108.9 | | 111.9 | |

| Preset, idle | off | partitions | all |
| --- | --- | --- | --- |
| diesel_i4 754 | 42.5 | 51.0 | 52.7 |
| diesel_truck 604 | 60.1 | 64.9 | 67.2 |
| i4_economy | 67.1 | 77.3 | 79.5 |
| v6 | 78.9 | 84.0 | 86.3 |
| v8_mild 733 | 76.9 | | 81.8 |
| w16 833 | 77.3 | | 79.3 |
| v10 780 | 89.4 | | 91.5 |

The law raises every engine at idle (2 to 12 dB) and every petrol at the rule speed (3 to 9), so petrols that were 2 to 6
under their cards go 0 to 6 over. It lowers the light diesel at its card speed, where an unthrottled engine's flow is near
full and the partitions are near their full-load loss. The diesel's idle gains 10 dB and stays 27 under the economy car,
so the muffler is not the diesel's problem: the source is (above). On in the game since 2026-12-03 by Cody's ear on the
cars and trucks; `LAB_MUFFLER=0` turns it off in the lab. The law moves every approved engine; the diesel's complaint is
answered by the pair with the turbine's pass (section 33), not this law alone. The economy car's held idle speed rises
with it (1167 to 1243 rpm), so the back pressure the
partitions carry reaches the engine. In this instrument the midsize car stalls at a held idle with the lever off (119 rpm)
and holds 1290 with it on; that is the instrument's held idle, not the game's free one, and was not followed further.

## 33. What a turbine passes (lab lever `TurbineLossMeasured`, on in the game)

The diesel's deficit against its published stationary level was mostly the stand-in's speed. At the rule's 2,370 rpm
(three quarters of the preset's 3,160) it reads 64.9 dB(A); at the Kia diesels' own 2,925 (`rpm=2925`) it reads 71.7,
against their published 73 to 75 (section 1), 1.3 to 3.3 dB short. The rest of the quiet is the turbine. With the
straight pipe, taking the turbine out lifts the diesel 8.6 dB(A) at idle and 7.4 at 2,925, 10 to 13 dB at 63 and 125 Hz.
At 2,925 the diesel's valves carry what the petrol's do (169 and 172 dB at 125 and 250 Hz against 173 and 172); only at
idle are they 17 to 25 dB lower (section 32).

The turbine in `ExhaustNetwork` passes half of every low wave (6 dB) and low-passes at 2.5 kHz, neither sourced.
Measured turbines pass more. Tiikoja's thesis (TalTech, 2014; the KTH CCGEx rig; Paper I is SAE 2011-01-1525) measured
three passenger-car turbochargers as acoustic two-ports at running flows. Its figure 26, plotted against the Helmholtz
number ka, shows the turbines' loss in the direction of the flow at about 1 to 2 dB below ka 0.2, "almost constant,
determined by the losses", rising with mass flow, then climbing to about 8 dB near ka 0.4 as the housing's free volume
acts as a small expansion chamber. The figures are read from the plot (the curves are not tabulated), so they are good
to a dB or so.

The lever passes 1.5 dB at the low end and puts the corner at ka 0.3 of the collector's radius at the gas's sound speed
there. The share it does not pass is reflected as before. On in the game since 2026-12-03 by Cody's ear on the cars and
trucks; `LAB_TURBINE=0` turns it off in the lab. The loss's rise with mass flow is not modelled: the plot does not give
it per flow.

Stock exhaust, ISO 5130, dB(A) at 0.5 m (`--exhaust-cards <preset> rpm=idle|2925`):

| Preset | rpm | off | turbine | muffler law | both |
|---|---|---|---|---|---|
| diesel_i4 | idle 754 | 42.5 | 46.8 | 52.7 | 54.5 |
| diesel_i4 | 2,925 | 71.7 | 77.2 | 69.1 | 73.5 |
| i4_turbo | idle 858 | 71.2 | 75.3 | 73.7 | 78.3 |
| i4_turbo | 2,925 | 94.1 | 97.4 | 96.8 | 102.4 |
| w16 | idle 833 | 77.3 | 81.6 | 79.3 | 85.0 |
| w16 | 2,925 | 88.5 | 92.8 | 91.7 | 98.8 |

The transit bus does not move: its engine is not turbocharged. With both sourced laws on, the diesel lands at 73.5 dB(A)
at the Kia diesels' speed, inside their 73 to 75, and its idle rises 12 dB. Neither alone does it: the turbine alone is
2 dB over, the muffler law alone 4 under. The turbo petrol and the W16 have no published stationary level, and both
are already loud for a stock car, so they are not a check; they rise 4 to 10 dB. On in the game since 2026-12-03 by
Cody's ear on the cars and trucks; it changes every turbocharged engine, and the pair was heard. `LAB_TURBINE=0` and
`LAB_MUFFLER=0` turn each off in the lab.

## 34. A packed core is a lined duct (`PackedCoreLaw`, on in the game since 2026-12-03)

Cody, 2026-12-03, on the single: "sounds a bit too hollow ... like it's coming through a straw", then "or the exhaust is
too long I meant". Measured at idle, the single was one tone at 217 Hz with only odd harmonics above it (650, 1,100,
1,560 Hz): a pipe closed at the valve end, a clarinet. The cause was the silencer. `AddAbsorptive` built it as a plain
pipe the core's width with a flat loss and a corner on it, so the whole system was one uniform tube.

A stepped header was tried first (38, 44 and 51 mm against 42, 42 and 45). It moved the peaks about 10 Hz and kept the
odd series, so it is not in the code.

A packed silencer is a perforated core inside a can of fibre, here six times the core's area. The core's plane wave sees
the packing as its wall. The packing is a rigid-backed layer with Delany and Bazley's impedance and wavenumber (Applied
Acoustics 3, 1970), and the core's wave is kz² = k0² − 2i·k0·β/a. The layer's depth is the can's volume over the core's
wall, a(ratio − 1)/2, so at low frequency its compliance is the whole can's. The fibre's flow resistivity is Owens
Corning's for texturized glass fibre at 100 kg/m³, 4,896 Pa s/m² to ASTM C522 (I. Lee, Ohio State dissertation 2005,
table 5.1), scaled with the gas's viscosity because it is Darcy's. The perforate is taken as open; Lee's cores were 8 and
26 % open.

`PackedCore.Fit` reads three things from the law: the slowness (sound's speed over the wave's) and the flat loss at
150 Hz, where the wall's own loss is matched, and the corner where the packing takes 3 dB more over the section's length,
found by halving. The pipe's impedance is divided by the slowness and its delay multiplied by it. The fit is redone when
the gas moves more than 5 K. For the single (45 mm core, ratio 6, 0.15 m, 550 K) the slowness is 2.66, between √6
(adiabatic, an empty can) and √(1.33 × 6) (isothermal, fibre holding the heat); the flat loss is 0.19 dB and the corner
471 Hz. Nothing in it is set per preset. `LAB_PACKED=1`.

On the single at idle (the physical level, octave bands against the total) the 217 Hz series goes. The lowest
peak falls to 129 Hz, those above it (369, 838, then a series from 944 Hz) no longer line up, 125 Hz rises from −9.5 to
−1.4 dB, 250 falls from −0.7 to −8.9, and 1 kHz sits at −34.6. At the game's level the master limiter's largest cut on
the launch falls from 14.9 dB to 10.3.

Packed silencers, ISO 5130, dB(A) at 0.5 m with the turbine and muffler laws on (`--exhaust-cards <preset>`, at the
rule's speed unless marked):

| Preset | rpm | off | packed | 125 Hz off / packed | 1 kHz off / packed |
|---|---|---|---|---|---|
| single | idle 2,030 | 100.1 | 93.8 | 96.1 / 103.9 | 86.5 / 67.8 |
| single | 4,180 | 105.4 | 100.3 | 102.8 / 111.5 | 103.5 / 82.7 |
| vtwin_slipon | 3,120 | 107.0 | 92.5 | 116.9 / 102.2 | 100.5 / 86.3 |
| v8_glasspack | 3,285 | 115.4 | 104.2 | 113.7 / 105.1 | 111.2 / 92.6 |
| i4_midsize | 3,546 | 85.5 | 77.4 | 79.7 / 83.0 | 71.2 / 55.9 |
| diesel_i4 | 2,290 | 66.1 | 65.8 | 73.4 / 76.5 | 61.1 / 46.4 |

Every factory muffler has a packed section too (`MufflerKind.Baffled` builds one behind its chambers), so the law reaches
31 of the 46 presets, not only the glasspacks. The whole fleet, at the rule's speed, dB(A), off and packed:

| Preset | off | packed | change |
|---|---|---|---|
| transit_bus, school_bus_na | 85.5 | 69.5 | -16.0 |
| vtwin_slipon | 107.0 | 92.5 | -14.5 |
| police_interceptor | 106.0 | 91.9 | -14.1 |
| v8_flatplane | 112.9 | 99.3 | -13.6 |
| v10, v12 | 112.0, 102.3 | 98.5, 88.8 | -13.5 |
| v8_mild | 109.7 | 97.3 | -12.4 |
| school_bus | 76.7 | 65.1 | -11.6 |
| v8_glasspack | 115.4 | 104.2 | -11.2 |
| boxer4_street | 91.5 | 80.5 | -11.0 |
| i4_sport | 110.8 | 100.0 | -10.8 |
| w16 | 95.0 | 84.9 | -10.1 |
| boxer4 | 102.2 | 92.2 | -10.0 |
| i6 | 100.3 | 90.8 | -9.5 |
| step_van | 72.5 | 63.6 | -8.9 |
| vtwin_stock | 85.5 | 77.0 | -8.5 |
| i4_midsize | 85.5 | 77.4 | -8.1 |
| i4_sport_street | 96.6 | 89.1 | -7.5 |
| diesel_truck | 75.9 | 68.9 | -7.0 |
| i4_turbo, pickup_v8, powerstroke73 | 94.9, 94.9, 72.1 | 88.6, 88.7, 65.9 | -6.2 to -6.3 |
| i6_street, mail_truck | 84.0, 77.5 | 78.3, 71.8 | -5.7 |
| i4_economy | 79.8 | 74.5 | -5.3 |
| single | 105.4 | 100.3 | -5.1 |
| i4_compact | 78.2 | 73.5 | -4.7 |
| sportbike | 96.9 | 93.8 | -3.1 |
| v6 | 85.9 | 83.7 | -2.2 |
| diesel_i4 | 66.1 | 65.8 | -0.3 |

Unchanged (no packed section): charger440, the Cummins and Duramax diesels, f1_v10, nascar_v8, pickup_v8_flowmaster,
police_v8, the four muscle-car V8s with chambered or open pipes, v8_sports, vtwin.

Against the cards of section 2 the law is the better fit. With the muffler law on, the four cars with a published
stationary level were 2 to 9 dB over it; packed, they are within 2: i4_midsize 77.4 against 77, i4_economy 74.5 against
74 to 77, v6 83.7 against about 82, sportbike 93.8 against 95 at a rule speed 13 % under the real bike's. Most of what it
takes is above 500 Hz, 15 to 25 dB at 1 to 4 kHz, which is where a dissipative muffler is said to work (section 2). The
buses and the trucks have no card; the buses lose 16 dB(A), and Cody heard the diesels as quiet before the turbine law.
Renders of ten presets off and packed went to ~/openfps-listen/packed-fleet; the law went on with sections 35 and 36
(section 37).

## 35. The engine bay is a room (`BayCompartmentLaw`, on in the game since 2026-12-03)

Cody, 2026-12-03, on the packed fleet: the exhaust's tone is good but "really quiet compared to the engine clatter",
even on the V10, and "it doesn't sound like the engine is under a hood". The bay was one flat pressure share
(`EngineBaySpec.Leakage`, about -4 dB on a car, the same at every frequency), so the clatter left as a clean copy, and
the buses and the truck had no bay at all.

`BayCompartment` works the same energy balance per band (125, 500, 2,000 and 8,000 Hz, crossed at 250, 1,000 and
4,000): what leaves is (openings + bonnet area x its mass-law transmission) / all the absorption, where the liners
absorb by Delany and Bazley behind a 1,000 rayl fleece facing (flow resistivity from Bies and Hansen's glass-fibre
law, 7 um fibre), and bare metal and the engine at 0.05. Of what leaves, the mean absorption is the share that left on
its first flight; the rest is the room's field, which rings at Eyring's decay through Schroeder all-passes spaced at
the bay's mean free time. A spec with no volume keeps its flat share. Each body now has its own compartment
(`VehicleProfile.Compartment`): a car, the classic car, the pickup and the van keep their bays with their insides
described; the truck is a cab-over, the school bus a doghouse, the city bus a rear engine room under a 13 kg/m2 lid
with 40 mm of lining, the mid-engined supercars a glass-and-steel deck, the stock car and the F1 car thin covers.
Bikes have none. `--bay-law` prints it all.

A car's bay now lets out -1.0, -3.2, -5.1 and -5.1 dB at the four bands against the flat -4.0, and rings 78 ms at
the bottom and 32 ms at the top; the buses lose 1.0 to 4.3 dB. On the game's voice (`--ride`, LAB_PACKED=1) it changes
the whole drive's level by no more than 0.2 dB on the cars and 1.0 dB on the school bus: the hood is a character, not
the level cure.

The level was two other things. The `--start-launch` renders go through `VehicleSynth`, whose front is the intake and
the block at full strength with no bay at all, so the packed-fleet files had the clatter at least 4 dB over the game.
And on the game's voice the packed rule takes the V10 12.5 dB and the flat-plane V8 11.5 dB off the whole drive (the
other cars 3.7 to 5.1): at the V10's idle the pipe loses 16 dB at 125 Hz and 19 to 25 dB from 1 to 4 kHz, which leaves
the bay over it above 500 Hz. Its stationary level packed, 98.5 dB(A), is in the range of published V10 sports cars;
whether its low revs are too tame is Cody's to hear (renders in ~/openfps-listen/hood-ride, now, packed, and packed
with the hood).

## 36. The flow's loss at the open end, the glass pack's can, and the launch heard side on (`EndStrouhalLaw`, on in the game since 2026-12-03)

The open end took the flow's share of the reflection, (1-M)/(1+M), at every frequency. Peters, Hirschberg, Reijnen and
Wijnands (J. Fluid Mech. 256, 1993) measured it only where the wave's period is long against the time the flow takes to
cross the radius (Strouhal ka/M below about 1, measured from 0.065 to 0.33), and with Munt's and Cargill's theory the
reflection returns to its value without flow near ka/M = pi. `EndStrouhalLaw` splits the two with one pole at ka/M = 1,
f = U / (2 pi a). At 3,800 rpm, packed, it raises the radiation at 1 m by 0.2 to 0.9 dB on the interceptor, the V10 and
the glass-pack V8, at either end of the throttle: a correct law, not a level.

`MufflerSpec.Glasspack` kept the chambered silencer's expansion ratio of 6. A glass pack's can is a 3.5-inch body over a
2.5-inch core (MagnaFlow 13156, JEGS 30287), twice the bore's area, so it is 2 now. The slip-on on the bikes keeps 6,
the one Cody approved; its can is about five times its bore. The ratio acts only under `PackedCoreLaw`, so no shipped
render moves.

`--engine-launch <preset ...> [kmh=] [side=]` drives the car past a listener side on through the game's provider, with
both of the game's voices: the main voice at the tailpipe and the bay's own front voice (`FrontVoice`) at the front,
split by `Merging.Share` as AudioWorld splits them. At 7.5 m the interceptor, the glass-pack V8 and the truck (ends 3.4
to 3.6 m apart) and the bus (9.9 m) are fully split; the V10's ends are 1.1 m apart behind the seats and its front voice
gets 31 % of the bay, as in the game. Cody, 2026-12-03: "sounds great now", where the single voice put the engine on top
of the exhaust. A live lab render needs a Release build: a debug V10 synthesises at 0.91 times real time on the slow
cores, never gets a lead ahead and stays silent.

What the side profile shows is the next fix. At 3,800 rpm packed, the wave after the muffler grows 16.6 dB from closed
throttle to full on the interceptor and 15.3 dB on the V10, but the radiation at 1 m grows 0.7 and 4.7 dB, and the
interceptor's whole exhaust at 1 m falls from 95.1 to 90.6. A real exhaust grows about 10 dB from no load to full load.

The valve is not what holds it. `--engine-taps ... bands` now traces the first cylinder's port while its valve is open
and counts the samples whose flow the pipe's cap (0.6 of the sound speed over the primary's area) held: none, at either
throttle, on the interceptor or the V10. The pulse does grow with load: on the interceptor at 3,800 rpm the port's peak
goes from 0.21 to 0.46 bar and the flow out from 46 to 149 g/s, with the cylinder opening at 0.81 and 5.6 bar. What
keeps the firing band level is the shut throttle's own pulse: the cylinder opens below the pipe's pressure and takes
exhaust back at 36 g/s (the V10 69), so a rarefaction as deep as the blowdown's rise stands beside the displacement
pulse, and their pair puts more into twice the firing rate (500 Hz on a V8) than the full-load pulse does. That is the
physics of a throttled cylinder, not a fault found. The side profile gets 7 to 10 dB from idle to the pull on the cars,
rpm and load together, and Cody heard it as right (2026-12-03), so the law stays as it is until a measured part-load port
trace says otherwise.

## 37. The three laws on in the game (2026-12-03)

Cody heard the side-on launches with all three laws and approved them ("everything in there sounds great in the side
profile"), so `PackedCoreLaw`, `BayCompartmentLaw` and `EndStrouhalLaw` default to on. In the lab LAB_PACKED=0,
LAB_BAY=0 and LAB_ENDST=0 turn each off again. Four declared levels were measured again on the live voice
(`--voice-levels`, against the ±3.5 dB of DeclaredSourceLevelMatchesTheLiveVoice); the rest stayed inside it:

- the slip-on V-twin 116 to 120 dB (119.9 measured): its packed cans are a lined duct, near an open pipe unweighted
  while the packing takes 1 kHz down 14 dB;
- the sport four 104 to 101 (100.5), the boxer 103 to 99 (98.8) and the school bus 99 to 94 (94.4): the bay keeps
  their clatter's top in.

On the Volpe idle card (idle_octave_ratchet.tsv) 125 Hz comes 3.9 to 6.5 dB nearer on all four cars and 500 Hz 2.2 to
3.0 nearer on the three cars; the economy car's 250 Hz goes 2.4 further, the V6's 63 Hz 2.8 and its overall 1.4, the
pickup's 500 Hz and 1 kHz 1.0 and 1.6. Nothing was tuned to the card.

On the city's cruise (CityFleetVoiceTests) the transit bus falls 5.8 dB in the middle band and 8.6 at the top, the
sport four, the straight-six and the boxer 4.5 to 5.9 in the middle, the slip-on V-twin 9 to 10 dB in every band, the
diesel truck 1.5 to 4.4; the mild V8's open can rises 6.1 dB in the low band. The idle loudness lift is now checked
both ways: unweighted it is the law's, and with the ear model a bass idle is lifted further (the economy car 16.2 dB
against the law's 10.2).

The aeroplane's flat-four is declared with a packed can (Absorptive, 0.4, 0.3 m), and the packed law makes it bassier,
so its disc plane is no longer its loudest side (114.4 dB against 115.2 directly below). Whether a light aircraft's
muffler is packed at all is open; the two Cessna 172 mufflers QAA sells are baffled and plain, and neither names
packing ([with baffles](https://www.qaa.com/products/aircraft-exhaust-system/cessna-172-rg-muffler-with-internal-baffles),
[without](https://www.qaa.com/products/aircraft-exhaust-system/new-pma-cessna-172rs-inconel-muffler-no-baffles)).

