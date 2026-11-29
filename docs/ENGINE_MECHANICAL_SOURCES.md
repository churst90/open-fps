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
| Piston slap | impact at each side-thrust sign change, 3 per cycle measured (Dolatabadi); +3 dB for 3500 to 4250 rpm | thrust rises with load, clearance closes as the wall warms (Guo: +6 dB from 30 to 75 % load, +1 dB from 75 to 100 %) | 33 % (Kanda via Dolatabadi); about 25 % with timing gear rattle (Challen, summary only) | skirt clearance, piston mass, pin offset, oil film | impact energy goes into the block, surface velocity equals impact velocity (Dolatabadi Eq. 12); radiated power sigma rho c v^2 A (Narayan Eq. 5.16); no closed form for impact velocity found | `EngineSynth.cs` 1005-1020 stand-in `hit` from side thrust; `PistonMassKg` line 183; lab lever `LAB_SLAP`, off | octave bands and no-load slope against the RWTUV card |
| Crank bearing knock | once per firing at force reversal | follows peak gas force | not found | main and big-end clearance, oil film | none found; Narayan 3.8 says only that clearances make noise | none | none yet |
| Valvetrain | opening, seating and bounce impacts (Narayan 3.4); "40 log N" for valves, slap, gears and chain together (Anderton, summary only); major above 2000 to 3300 rpm on a six (Anderton and Zheng via Narayan) | none | 4.2 % at 2500 rpm | cam ramp velocity, lash, follower type, valve mass, spring rate | three sources named (Narayan 3.4); no seating-velocity rule found | `EngineSynth.cs` 1005-1020 `_click.Trigger` (exhaust 0.5/1.0, intake 0.45/0.9); 1123-1134 `mech` with `impactRpm`; `ValvetrainLevel` per preset (0.3 to 1.3) | band energy against rpm |
| Timing drive | tooth mesh at tooth count times speed; band 4000 Hz (Singh Table 1) | torsional input from firing | gear 5.9 % | drive type, tooth count, backlash | band only (Singh) | none | none yet |
| Fuel injection | pump and injector events; band 2000 Hz, "pump type" (Singh Table 1) | diesel pressure rises with load | 6.6 % | type (pump, rail, port, direct), pressure | not found | none | none yet |
| Oil pump | gear mesh with crank speed | none | 5.3 % | tooth count, speed ratio | not found | none | none yet |
| Accessories | pulley order times rpm; band 3000 Hz, alignment (Singh Table 1) | A/C and alternator load | within "other" 4.2 % | pulley ratios, list | not found | alternator whine at `AccessoryWhineOrder*rpm/60`, level `*0.045*min(1,rpm/2500)`; fan in `CoolingSystem`; blower whine | whine order in the spectrum |
| Gear rattle | torsional input against backlash, worst at low speed lightly loaded (Narayan 3.5) | lightly loaded | not found | backlash, torsional amplitude | mechanism only | none in the engine; `Gearbox` is in `VehicleProfile` | none yet |

## Sections

### Piston slap

The side thrust changes sign near top and bottom dead centre and the skirt crosses the clearance and hits the liner. Dolatabadi measured three slap events per cycle on a 96 mm bore, 62.1 mm stroke single; some valve events coincide with slap events and become less apparent as speed rises. His mean prediction against measurement was 106.59 against 109.45 dB over 3500 rpm at 40 Nm to 4250 rpm at 42 Nm, a rise of about 3 dB. He calls slap the largest mechanical source. Singh gives its band, 2300 to 8000 Hz, set by the skirt-liner gap. Guo found noise rising 6 dB from 30 to 75 % load and 1 dB more to 100 % because the wall warms and the gap closes: the load law is a gap law, not a thrust law.

Numbers: skirt clearance (Narayan uses 0.05 mm with SAE W30), piston mass, pin offset, oil viscosity. The code's piston mass is geometric scaling from one 474 g piston and is a lower bound. Impact velocity: no closed form found. Dolatabadi Eq. 12 equates surface velocity to impact velocity and Narayan Eq. 5.15 gives impact energy as force times squeeze distance; neither gives velocity from thrust and clearance. The next source to get is Ungar and Ross 1965, not read.

Model entry: an impulse at each sign change, driving the block modes above 2 kHz, sized by a sourced velocity once there is one. Stage 3e's stand-in added under 1.5 dB on cars, which is why its size matters.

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

1. Piston slap with a sourced impact velocity (needs Ungar and Ross 1965 or another source).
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
