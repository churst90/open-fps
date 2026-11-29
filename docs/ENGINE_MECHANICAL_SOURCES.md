# Engine mechanical sources

The block's load-independent noise is a short list of impact and drive sources, each with a few numbers derived from the engine's own data; this survey ranks them, says what is sourced and what is not, and proposes one stage per source.

No code or sound changed with this document. The wire hash (d1569359043b) and the door fingerprint (d163818bf3ff) cannot change from it.

## Why

Stage 3e (docs/SOUND_FROM_PHYSICS.md, rounds one to four) tried four filters on the cylinder gas pressure and a smooth inertia force. Every one leaves the full-minus-no-load span at 12 to 27 dB where the card (RWTUV) falls from about 8 dB at idle to about 1 dB at rated. The card's load-independent part is not combustion and not a smooth force. The literature calls it mechanical noise: impacts at clearances and drives that run with speed, not with load. Cody asked whether each part must be defined by material and shape. The answer agreed is no geometric model: a parts list of sources, each with a few physical numbers, following the literature's split of excitation force, structure transfer, radiation.

## Reading status

Read in full: Dolatabadi 2015 (piston slap model and measurements), Singh, Bharadwaj and Narayan 2016 (Tehnicki glasnik 10, 29-37, a review), Guo et al. 2015 (ICMMCCE, marine diesel, 4 cylinders), the source chapters of Narayan's 2016 Roma Tre thesis (sections 1, 3 and 5, and the structure attenuation part of section 4), EPA 1974 "Preliminary Cost and Technology Information on Medium and Heavy Duty Trucks" (pages 15 to 36, public domain, scanned and OCRed).

Seen only in search summaries or abstracts, so not to be relied on for numbers: Priede, Challen, Anderton, Austen and Priede, Waters and Priede (SAE 720636), Lalor, Grover and Priede (SAE 800402), Trella, Mason and Karsick (SAE 780174), Tung and Crocker 1982, Ungar and Ross 1965, Kanda, Okubo and Yonezawa (SAE 900014, seen only as Dolatabadi's Fig. 1), Cho 2002, SAE 951236, SAE 940695, SAE 800406. DOT-TSC-NHTSA-79-45 (Toth 1979) was downloaded but only 14 of 194 scanned pages were read.

## Table

Shares are Dolatabadi's Fig. 1 (from Kanda et al. 1990, a 3-cylinder water-cooled engine at 2500 rpm, total about 92 dBA), read off the bar chart by eye, so +-1 dB: combustion 87, slap 86, injection 79, gear 78.5, oil pump 78, valve 77, other 77. Energy sums give combustion 41 %, slap 33 %, injection 6.6 %, gear 5.9 %, oil pump 5.3 %, valve 4.2 %, other 4.2 %. The title of SAE 900014 is about diesels while Dolatabadi labels the engine gasoline: treat it as one engine, not a law.

| Mechanism | rpm law | load law | share | numbers needed | rule source | what the code has | test |
|---|---|---|---|---|---|---|---|
| Piston slap | impact at each side-thrust sign change, 3 per cycle measured (Dolatabadi); +3 dB for 3500 to 4250 rpm | thrust rises with load, clearance closes as the wall warms (Guo: +6 dB from 30 to 75 % load, +1 dB from 75 to 100 %) | 33 % (Kanda via Dolatabadi); about 25 % with timing gear rattle (Challen, summary only) | skirt clearance, piston mass, pin offset, oil film | impact energy goes into the block, surface velocity equals impact velocity (Dolatabadi Eq. 12); radiated power sigma rho c v^2 A (Narayan Eq. 5.16); no closed form for impact velocity found | `EngineSynth.SlapStep` (stage 1, see "Stage 1 results: piston slap"); `PistonMassKg(bore)`; lab lever `LAB_SLAP`, off | octave bands and no-load slope against the RWTUV card |
| Crank bearing knock | once per firing at force reversal | follows peak gas force | not found | main and big-end clearance, oil film | none found; Narayan 3.8 says only that clearances make noise | none | none yet |
| Valvetrain | opening, seating and bounce impacts (Narayan 3.4); "40 log N" for valves, slap, gears and chain together (Anderton, summary only); major above 2000 to 3300 rpm on a six (Anderton and Zheng via Narayan) | none | 4.2 % at 2500 rpm | cam ramp velocity, lash, follower type, valve mass, spring rate | three sources named (Narayan 3.4); no seating-velocity rule found | `EngineSynth.cs` 1005-1020 `_click.Trigger` (exhaust 0.5/1.0, intake 0.45/0.9); 1123-1134 `mech` with `impactRpm`; `ValvetrainLevel` per preset (0.3 to 1.3) | band energy against rpm |
| Timing drive | tooth mesh at tooth count times speed; band 4000 Hz (Singh Table 1) | torsional input from firing | gear 5.9 % | drive type, tooth count, backlash | band only (Singh) | none | none yet |
| Fuel injection | pump and injector events; band 2000 Hz, "pump type" (Singh Table 1) | diesel pressure rises with load | 6.6 % | type (pump, rail, port, direct), pressure | not found | none | none yet |
| Oil pump | gear mesh with crank speed | none | 5.3 % | tooth count, speed ratio | not found | none | none yet |
| Accessories | pulley order times rpm; band 3000 Hz, alignment (Singh Table 1) | A/C and alternator load | within "other" 4.2 % | pulley ratios, list | not found | alternator whine at `AccessoryWhineOrder*rpm/60`, level `*0.045*min(1,rpm/2500)`; fan in `CoolingSystem`; blower whine | whine order in the spectrum |
| Gear rattle | torsional input against backlash, worst at low speed lightly loaded (Narayan 3.5) | lightly loaded | not found | backlash, torsional amplitude | mechanism only | none in the engine; `Gearbox` is in `VehicleProfile` | none yet |

## Sections

### Piston slap

Built in stage 1, lab only: see "Stage 1 results: piston slap" below, which supersedes the survey's notes on the
impact speed and piston mass in this section.

The side thrust changes sign near top and bottom dead centre and the skirt crosses the clearance and hits the liner. Dolatabadi measured three slap events per cycle on a 96 mm bore, 62.1 mm stroke single; some valve events coincide with slap events and become less apparent as speed rises. His mean prediction against measurement was 106.59 against 109.45 dB over 3500 rpm at 40 Nm to 4250 rpm at 42 Nm, a rise of about 3 dB. He calls slap the largest mechanical source. Singh gives its band, 2300 to 8000 Hz, set by the skirt-liner gap. Guo found noise rising 6 dB from 30 to 75 % load and 1 dB more to 100 % because the wall warms and the gap closes: the load law is a gap law, not a thrust law.

Numbers: skirt clearance (Narayan uses 0.05 mm with SAE W30), piston mass, pin offset, oil viscosity. The code's piston mass is geometric scaling from one 474 g piston and is a lower bound. Impact velocity: no closed form found. Dolatabadi Eq. 12 equates surface velocity to impact velocity and Narayan Eq. 5.15 gives impact energy as force times squeeze distance; neither gives velocity from thrust and clearance. The next source to get is Ungar and Ross 1965, not read.

Model entry (built in stage 1, lab only): an impulse at each sign change, driving the block modes above 2 kHz, sized by a sourced velocity once there is one. Stage 3e's stand-in added under 1.5 dB on cars, which is why its size matters.

### Crank bearing knock

At load reversal the journal crosses its oil film. Nothing numeric was found. Narayan 3.8 says only that clearances make bearing noise and that torsional and bending rumble is induced by them. The rule is unsourced; find Lalor, Grover and Priede 1980 (abstract only so far) or leave this source out and say so.

### Valvetrain

Narayan 3.4: cam acceleration, impacts at opening between cam and follower, at seating and bounce at speed, and friction vibration at low speed. Band 500 to 2000 Hz, set by acceleration and seat gap (Singh Table 1). Share 4.2 % at 2500 rpm in Fig. 1, larger above 2000 to 3300 rpm on a six. Anderton's 40 log N covers valves, slap, gears and chain together, so it cannot be applied to valves alone. The code's clicks are sized by the per-preset `ValvetrainLevel`, which this stage should replace with data from cam ramp, lash and follower type.

### Timing drive

Gear whine at 4000 Hz, the number of teeth the factor (Singh Table 1). Guo finds the pulley side of a diesel loud above 1250 Hz, mainly gears. Singh item 2 lists chain or belt noise radiated from the cover. No rpm or load law, share or number was found beyond the 5.9 % gear bar. A tone at tooth-mesh frequency follows from tooth count and speed ratio alone; the rattle at low speed needs backlash.

### Fuel injection

Singh Table 1: 2000 Hz, depends on pump type. Fig. 1: 6.6 %. Narayan's thesis shows split injection lowering combustion noise; the injector's own mechanical click was not quantified. Diesel combustion is already modelled (memory "diesel-combustion-model"); injection as a mechanical source needs type and pressure fields and a rule not found.

### Oil pump

Fig. 1: 5.3 %. A gear pump, tone at tooth count times speed. Nothing else found.

### Accessories

Singh Table 1: 3000 Hz, set by alignment. Singh items 3 and 4 list oil pump, belt, pulley and fan. The code has the alternator whine and the cooling fan; power steering, A/C and water pump are not there.

### Gear rattle

Narayan 3.5: clearance between meshing teeth, oscillating torque lightly loaded, tooth separation, impacts; depends on teeth, size and torsional input. The gearbox belongs to the vehicle, not the engine. No numbers found.

### Anything else the literature names

Narayan's lead-cover survey of a diesel (114 dBA total) put valve cover at 21 %, muffler 10 %, front gear cover 8 % and oil pan 7 % of the sound power: covers are separate radiators. Singh Table 2 lists surface levels from 73.7 dBA (oil pan) to 79 (crank case). EPA 1974: engine-structure level of trucks is 75 to 77 dBA petrol and 76 to 85 dBA diesel at 50 ft, engine size or power is not a determining factor, quieting covers give 2 to 3 dBA; machinery forces named are piston slap (Ungar and Ross 1965), crank-linkage moments, valves and gear trains, fuel pumps, superchargers and turbochargers. "Size is not a determining factor" warns against any share that scales with displacement.

## Structure and radiation

The code puts six modes at 620, 800, 1300, 1800, 2700 and 3600 Hz scaled by sqrt(0.125/bore), Q = pi f 0.006, then a 5.5 kHz two-pole. Findings:

- Structure attenuation. Narayan section 4 reports the structure response of a high-speed direct-injection diesel falls about 10 dBA over 500 Hz to 5 kHz and 12 dB above 5 kHz (second hand, from other papers). That supports a falling response like the 5.5 kHz low-pass; it gives no mode frequencies.
- Radiation efficiency. Narayan: critical frequencies of diesel components lie at 400 to 800 Hz, efficiency rises about 40 dB per decade below, and the critical point is where k r is about 4 for a sphere of the engine's volume. Stage 3e's sigma = (ka)^2/(1+(ka)^2) puts ka = 1 at 211 to 399 Hz. The two knees differ; Narayan's is a handbook figure at second hand. Check it before reusing Stage 3e's chain.
- Size and material. Only one scale, sqrt(0.125/bore), is in the code and none of it is sourced. Narayan and Singh say treated covers (sump, valve cover) gain about 3 dB, so covers have their own modes. Aluminium against iron changes the loss factor.
- Loss factor. Stage 3e's 0.05 came from a search summary. This survey did not find a loss factor read in full: none of the downloaded papers gives one, and the IOA papers (Matthews, Yuan) could not be downloaded. Still open.

Conclusion: six fixed resonators place the spectral shape of the impacts (band-limited, falling) but cannot claim real modes. No size dependence beyond sqrt(bore) is sourced. The radiation knee needs the kr = 4 check before use.

## Ranking

By Fig. 1 (one engine at 2500 rpm) the order is combustion, slap, injection, gear, oil pump, valve. For other classes the literature supports only these, from summaries: naturally aspirated direct-injection diesels are combustion dominated and mechanical noise controls only in high-speed petrol and in turbocharged diesels at full load (Priede); truck engine-structure levels do not follow size (EPA 1974). So:

- Petrol cars: slap, then valvetrain (grows with rpm), then gear, oil pump, accessories.
- Diesels: slap, injection, timing drive.
- Trucks: as diesels; EPA gives levels, not shares.
- Bikes: valvetrain and chain by speed, slap on the singles; Dolatabadi's single (3500 to 4250 rpm) is the only measured bike-like case.

This is a ranking from one chart, not a measurement per class, and each stage's card must say so.

## Build order

One stage per source, biggest share first.

1. Piston slap: the piston's own motion across the clearance gives the impact velocity (built, lab only; see "Stage 1 results").
2. Valvetrain from cam ramp, lash and follower type, replacing `ValvetrainLevel`.
3. Fuel injection (diesel pump, rail, petrol injectors).
4. Timing drive (tone from tooth counts, rattle).
5. Oil pump.
6. Accessories beyond the alternator.
7. Gear rattle (vehicle side, with the gearbox).
8. Bearing knock, only if a rule is found.

Each stage ends with a card (published measurement), a 0-1 driver from physics and a test against the card, as docs/SOUND_FROM_PHYSICS.md asks.

## Keeping approved idle

One anchor per engine at its own idle with no load: `AccelAnchor` (`LoadSweepSpike.AccelAnchorFor`). A new source adds energy at idle too, so each stage re-anchors: its idle output is subtracted from the idle target, so the idle sum is what the approved sound was and only the behaviour with rpm and load moves. A source with a steep speed law (valves, Anderton's 40 log N) is small at idle and large at rated, which is the shape that makes the load-independent part grow relative to the combustion part with rpm, as the card shows. At full throttle the anchors are 82 to 86 dB at 1 m for the 1.6 L four and 97 to 100 for the 13 L six; they sit inside `BlockRadiationGain` (+7.5 dB). A new source must keep both inside their ranges; `--load-sweep anchors` is run before and after each stage and any render that changes is named in the commit.

## Data each preset gains

Derived from what the engine is, never a per-preset sound level. Already present: bore, stroke, rod ratio, cam lobes, valve specs, idle and redline rpm. New:

- cam and follower type (flat tappet, roller, bucket, pushrod), lash (solid or hydraulic), valve mass, spring rate;
- timing drive type (chain, belt, gears) and tooth or link counts;
- injection type (pump, rail, port, direct) and pressure;
- block material (iron or aluminium), skirt clearance, piston mass and pin offset, main and big-end clearances;
- oil pump type and tooth count;
- accessory list (alternator, water pump, power steering, A/C, fan, belt) with pulley ratios;
- gearbox backlash (vehicle side).

`MechanicalSpec`'s ValvetrainLevel, CombustionKnock and AccessoryWhineLevel are per-preset sound numbers; the stages replace them in spirit with the fields above.

## What Cody would hear first

Slap: a dry tick in the 2 to 8 kHz band on petrol cars and a harder clatter on diesels that does not fade with load. Then the valve stage adds a tick that rises toward the top of the rev range. Renders to make: each engine at idle, mid rpm and rated, no load and full load, before and after each stage, with `--load-sweep bands` for the bands and the card's slopes as the test.

## Decisions for Cody

1. Is slap the first stage even though its impact velocity has no sourced rule yet (it needs Ungar and Ross 1965 or Lalor, Grover and Priede 1980)?
2. May the ranking rest on one chart (Fig. 1) until better shares are found?
3. Drop bearing knock for now?
4. Accept the loss factor as a stated gap, or obtain the SAE and IOA papers?

## What could not be found

- A per-source share for trucks, diesels or bikes (EPA 1974 gives structure levels only).
- Impact velocity from thrust and clearance for slap.
- A numeric rule for bearing knock, timing drive, injection mechanical noise, oil pump, accessories or gear rattle.
- A valve seating velocity or cam ramp rule.
- A loss factor for an engine block read in full.
- The IOA papers (Challen, Anderton, Head and Wake) and the Southampton and core.ac.uk papers: the servers returned bot-block pages.
- Most of DOT-TSC-NHTSA-79-45 was not read.

## Sources

- Dolatabadi, N. 2015, piston slap paper, with Fig. 1 from Kanda, Okubo and Yonezawa, SAE 900014, 1990.
- Singh, A., Bharadwaj, S., Narayan, S. 2016, "Analysis of Various NVH Sources of a Combustion Engine", Tehnicki glasnik 10 (1-2), 29-37.
- Guo, Y. R. et al. 2015, "Noise Distribution of the Internal Combustion Engine", ICMMCCE 2015, Atlantis Press.
- Narayan, S. 2016, PhD thesis, University of Roma Tre.
- US EPA 1974, "Preliminary Cost and Technology Information on Medium and Heavy Duty Trucks" (public domain).
- Summaries only: see Reading status.

## Stage 1 results: piston slap

Built 2026-11-28 on branch engine-slap, lab only: `PistonSlap` (env `LAB_SLAP=1`) is off by default and the game path is unchanged with it off. Nothing was tuned; every number is sourced or marked as not.

### What the model does

Each piston is a point mass in its skirt clearance with m y'' = F_side, F_side = (gas force + reciprocating inertia force) tan(phi), sin(phi) = (r/L) sin(theta) (Dolatabadi Eq. 1). The piston rests on the wall the thrust presses it to, leaves from rest when the thrust changes sign, crosses the diametral clearance c and strikes the other wall at the integrated speed. The strike is plastic (restitution 0), so the impulse is m v, the smallest an impact can have. The impulse is delivered as a half-sine pulse whose length is the Hertz contact time of a cylinder in a bore, t = 2.87 (m^2 / (R E*^2 v))^0.2, with R = 2 r_p^2 / c and E* from aluminium on cast iron (72 and 110 GPa, Poisson 0.33 and 0.27, textbook values, not read in this task). That comes to about 70 microseconds, roughly three samples, so the pulse's length changes the spectrum little: the skirt strike is close to an impulse for everything the block radiates below about 6 kHz.

The impulse drives its own copy of the six block structure modes (same frequencies and Q as the valves' bank, own state) divided by the block mass, so the bank's first output is the block's surface velocity J/M. Pressure at 1 m is rho c a v with a the block radius (Narayan Eq. 5.16 with sigma 1 above ka = 1; Dolatabadi Eq. 12 used literally, the whole block moving at the impact speed, would give about 119 dB and was rejected). The structure modes top out near 4.3 kHz on a 96 mm bore, so the 4 to 8 kHz band is carried only by the modal skirts and the two 5.5 kHz poles that follow; Singh's 2300 to 8000 Hz band for slap is not fully reached by the modes.

Taps (`EngineTaps`): `Slap` (power), `SlapHits`, `SlapV`, `SlapVMax`, `SlapJ`. `AudioLab --load-sweep` prints the slap's own dB(A) and unweighted level, hits per cylinder per cycle, and mean and maximum impact speed. `--load-sweep slapkeep` prints the idle re-anchor per preset.

### Sources and what is not sourced

- Skirt clearance: 0.00075 in per inch of piston diameter, cold, diametral, aluminium piston (SAE Maintenance Methods Coordinating Committee, "Pistons to Fit Reconditioned Cylinders", 1943, read via govinfo). Mahle's Hemi 6.4 L drop-in forged 4032 piston gives 0.0025 to 0.0033 in at 4.09 in bore, midpoint 0.00071 per inch, so the two agree. Mahle racing forgings run 0.0009 to 0.0016 per inch. A warm engine runs tighter than cold; the model has no warming.
- Piston mass: 453 g at 4.090 in (Mahle Hemi 6.4 L drop-in), which is 0.404 g per cubic centimetre of bore cubed; `PistonMassKg(bore) = 404 bore^3`. Mahle racing pistons run 0.44 to 0.49. No diesel piston rule was found, so a diesel piston is a lower bound. Whether the 453 g includes the pin is not stated. This replaces the old 474 g at 96 mm (0.536), so `PistonMassKg` now returns about 25 % less; the inertia lever (`LAB_INERTIA`, lab only) moves with it and its round-four numbers are not the same as before.
- Pin offset: no rule was read, so none is built.
- Oil squeeze film: not modelled. The film would cushion the strike and spread it in time; the plastic strike is the unsoftened upper bound on the impulse's sharpness, and the lower bound on its size.
- Piston tilt (secondary motion, the piston rocking about the pin as well as translating): left out. It would add a second strike per crossing at the skirt's other end and make the speed at the skirt's top and bottom differ; it needs the pin offset and the skirt profile, neither of which is sourced.
- `SlapBlockFill = 0.4`: the share of a solid iron sphere of the block's radius taken as the block's mass that moves with the impact. NOT SOURCED. It sets the absolute level of the slap. It is the one constant the slap's size depends on beyond the sourced clearance and mass.

### Idle re-anchor

The approved idle must not move. The instrument finds, per engine, `SlapKeep` = sqrt(1 - slap power / (block power - slap power)) from six seconds of the engine's own idle, and the block's other parts (knock, thud, valves, whine) are scaled by it with the lever on. Values (`--load-sweep slapkeep`): i4_economy 0.9986, i4_midsize 0.9886, v6 0.9814, pickup_v8 0.9988, diesel_i4 0.9981, school_bus 0.9981, sportbike 0.9919. The slap is 10 to 17 dB under the idle block on all seven, so the scale is within 2 % of 1.

Lever off against on at the lowest idle row (no load), dB(A) whole: i4_economy 61.0 to 61.2, i4_midsize 61.5 to 61.8, v6 60.6 to 61.1, pickup_v8 65.9 to 66.0, diesel_i4 67.2 to 67.5, school_bus 72.3 to 72.2, sportbike 78.9 to 78.9. Unweighted whole and block move 0.0 to 0.5 dB. The v6 sits at the 0.5 dB limit.

### Measured, lever off against on

Engines at the four speeds (idle, 2,000, 3,500 and 0.85 of rated), no load, 5, 10, 25, 50 and 100 % pedal (`--load-sweep`, whole dB(A) at 1 m, off to on):

- Whole at full load is unchanged within 0.6 dB everywhere. The 1.6 L anchors (82 to 86 dB) hold: i4_economy 83.2 to 83.6 and i4_midsize 84.9 to 85.0 at 0.85 of rated; the 13 L six's 97 to 100 dB anchor is the diesel and school_bus rows, 100.1 to 100.0 and 103.7 to 103.7 (their level is not in the lever's reach).
- No load moves up by 0.0 to 1.2 dB on the petrol cars at 2,000 rpm and above, and 0.0 to 0.5 on the diesels, bus and bike.
- The slap's own level is 49 to 85 dB(A): i4_economy 50 at idle, 60 at 2,000, 66 at 3,500, 65 to 73 at 0.85 of rated; the 14,000 rpm sportbike 84 to 85 at 10,000.
- Impact speed: mean 0.10 to 0.53 m/s and maximum 0.20 to 1.58 m/s, rising with rpm and a little with load. Sportbike's 1.58 m/s is at 10,000 rpm full load.
- Hits: 6 per cylinder per four-stroke cycle on nearly every row (4.6 to 10 at the edges). Dolatabadi measured three events per cycle on his single; the model has six wall strikes where the thrust changes sign twice around each of the two firing-adjacent turns. The extra strikes are small (the larger ones carry most of the energy), but the count does not match, and no tuning was done to make it.
- Load span closure against the RWTUV card (about 8 dB at idle falling to about 1 at rated; the model's 12 to 27): whole 100 % minus no load, off then on: i4_economy 6.9 to 6.9 at idle, 7.0 to 6.5 at 2,000, 9.6 to 8.5 at 3,500; i4_midsize 7.9 to 7.7, 5.8 to 5.8, 10.1 to 9.5; v6 9.8 to 9.4, 6.5 to 6.2, 4.5 to 4.3; pickup_v8 21.2 to 21.1, 11.6 to 11.5, 5.3 to 5.3; diesel_i4 10.8 to 10.4, 17.9 to 18.3, 12.1 to 12.2; school_bus 11.5 to 11.6, 18.6 to 18.5, 16.4 to 16.4; sportbike 4.3 to 4.4, 4.6 to 4.6, 5.9 to 5.7. The slap closes at most 1.1 dB of the span (i4_economy at 3,500) and mostly none: it is 9 to 17 dB under the whole, so a level that rises 3 to 5 dB with load cannot fill the gap. The span the card shows at high rpm is not closed by this source.
- Dolatabadi 2015 (+3 dB from 3,500 to 4,250 rpm): i4_economy's slap at full load goes from 67.5 to 72.6 dB(A) (+5), no load 66.2 to 65.3 (-1); i4_midsize full 70.1 to 70.1 (0). The rise is in the right direction on one engine and absent on another; the engine is a 4-cylinder, not his 96 mm single, and no 96 by 62.1 mm single was run.
- Guo 2015 (+6 dB from 30 to 75 % load, +1 dB from 75 to 100 %): i4_economy at 2,000 rpm the slap goes 59.9 (no load) 59.9 (25 %) 62.1 (50 %) 62.8 (100 %). That is +2.2 dB over the 25 to 50 % step and +0.7 dB over 50 to 100 %: the thrust alone gives the shape (a rise then a flattening) at about a third of the size. The rest of Guo's +6 dB probably needs the clearance to close as the engine warms, which is not built.
- `--cards parts`: `--cards parts` on all seven presets, 103 rows each, dB(A) at 7.5 m on hard ground, lever off against on: intake and pipe columns are identical; whole moves by at most +2.4 dB (i4_midsize road load at 0.9 of rated, 54.9 to 57.3; i4_economy no load at 0.9, 54.0 to 55.5) and the engine (block) column by at most +3.9 dB, in the same few high-rpm, low-load rows where the slap is within a few dB of the block. Elsewhere under 1 dB.

### Stage 3B tests with the lever on

The five test states of stage 3B were run with the lever on (a temporary uncommitted environment hook in the engine's lever field, removed afterwards; the tests pass no lab): CarFrontTests, TwoOutletMachineTests (including TheIntakeVoiceCarriesSomethingWorthHearing), CabinTests and CityFleetVoiceTests, 27 tests, all pass. The intake test's margin under round four's levers was -0.986 and is not worse with this lever on.

### What this does not do

The slap is a sourced, physical, small addition. It does not close the load span and its absolute level rests on one unsourced constant. It was off in every approved render, and is off in the game. Whether it should become the game's path depends on what Cody hears (`inbox/engine-slap-2026-11-28/`).

### Renders and guards

Renders (`inbox/engine-slap-2026-11-28/`, gitignored): four presets by four states, off and on, game level, no clipping. RMS moves by at most 0.3 dB; octave bands move by under 0.7 dB except i4_economy at 2 and 4 kHz (+1.3 to +3.5 dB at the loaded and revving states) and the sportbike's 1 kHz at its free rev (+1.2). diesel_i4's free rev to 0.85 of rated is near silent (-61 dBFS) with the lever off and on: the scripted rev cuts that engine out; it is not caused by the slap.

Guards pass: LibraryBoundary and the rest of the CLAUDE.md list (194 tests), the four replays plain and with DOTNET_PROCESSOR_COUNT=4 (36 each), and the engine classes (239 passed, 1 skipped, 1 failed: `VehicleMotionTests.APresetBecomesTheRightKindOfThing`, which also fails on main). OneConstantPerLaw caught a bare 1.2 and 343 in the slap's radiation constant; it now reads `Air.Reference`. Five builds at 0 warnings. No wire type, door or stream file is touched and the lever is off, so the wire hash (d1569359043b) and door fingerprint (d163818bf3ff) are unchanged by construction; the two wire-bytes guards pass. No tool printing the two values was found in the time, so they were not re-printed.
