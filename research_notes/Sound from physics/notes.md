# Sound from physics: what the literature gives (research only)

Tags: FETCHED = I read the source text itself (or a page that quotes it, named). SNIPPET = search summary only.
NOT SOURCED = I did not find it; no estimate is offered. Figures marked "derived" are my arithmetic on a fetched figure.
Scope was widened mid-task to every sound mechanism. Coverage of the non-vehicle mechanisms is thin; section 6 says exactly what is missing.

## 1. Measurement distance against source size

### 1.1 ISO 3744:2010 (FETCHED, full text read)
- 3.11 characteristic source dimension d0: "distance from the origin of the co-ordinate system to the farthest corner of the reference box", in metres. The origin O is the middle point of the reference box plus its images in the reflecting plane(s), in the ground plane (clause 7.1 text, fig. 1). For a box on one floor plane, d0 = sqrt((l1/2)^2 + (l2/2)^2 + l3^2) (derived from the definition).
- 7.2.3 hemispherical surface: "the measurement radius, r, shall be equal to or greater than twice the characteristic source dimension, d0, not less than 1 m and not greater than 16 m." Small products measured over a limited frequency range: r may be below 1 m but not below 0.5 m. Note: r under 1 m limits the low-frequency range.
- Parallelepiped surface (7.2.4 area): measurement distance d at least 0.25 m, preferably 1 m or more. Cylinder case (7.2.5): d1, d2 preferably 1 m, neither below 0.5 m.
- The standard gives no derivation or rationale for the factor 2 and no extended-source or line-source rule (it only lets you choose the parallelepiped or cylinder instead). The text defines the radius by size only, so a size-only rule exists in the standard: r = max(2 d0, 1 m). It is a test-geometry rule for getting sound power to grade-2 accuracy, not a statement of where the far field starts.
- ISO 3745:2012 (preview, FETCHED): same definitions of d0 (3.14) and measurement radius; radius rule text not in the preview. ISO 3746:1979 (preview, FETCHED), 7.3.1: hemisphere radius "at least twice the major source dimension, i.e. twice the largest dimension of the reference box (l1, l2 or l3)", radii 1, 2, 4, 6, 8, 10, 12, 14 or 16 m. So the 1979 rule used the largest box side; the 2010 rule uses the corner distance.
- ISO 3740 overview: NOT SOURCED (not read).

### 1.2 Vehicle and person distances
- ISO 3095:1975 railway noise (preview, FETCHED): measuring microphone at 7.5 m from the track centre (clauses 6.1, 8.4, 9.1; "microphone is 7.5 m"); if another distance is used it must be stated. Site check (6.1): surroundings of the microphone up to 50 m free of large reflecting objects for 7.5 m; check by a small source, level should fall about 6 dB per doubling of distance (example 5 m to 10 m). No rationale for 7.5 m is given in the text I read.
- ISO 362 7.5 m, ANSI S3.5 1 m: NOT SOURCED (no rationale found; the ISO 362-1:2022 and ISO 3095:2025 previews came back as HTML, unusable). Do not claim a derivation of these distances.

### 1.3 Extended and line sources
- Finite incoherent line source, snippet-level formula: Lp = L'W - 8 - 10 log10 d + 10 log10[2 atan(L / 2d)] (L'W is power per metre). Behaviour: about -3 dB per doubling of distance for d well under L/2, -6 dB per doubling for d well over L/2. SNIPPET (textbook formula as summarised in search; primary page not fetched).
- A near-field extent in closed form (D, D^2/lambda): NOT SOURCED.
- Answer to "can a working distance be derived from size alone": the only sourced size-only rule is the ISO 3744 / 3746 test radius r = max(2 d0, 1 m). It is a measurement-geometry rule, not a perceptual pivot. The 1 m floor is a constant. The sources give no rule that yields 7.5 m for a car, 1.2 m for a person and so on; 7.5 m for ISO 362 and ISO 3095 is an adopted convention.

## 2. Acoustic efficiency per mechanism
- Lighthill eighth-power law: standard form W ~ K rho U^8 L^2 / c^5 (jet), dipole U^6, monopole U^4. SNIPPET. A Wikipedia fetch gave a different arrangement (rho c^5), which I regard as unreliable; the constants K were NOT SOURCED here.
- Radiation efficiency, W = rho c S sigma <v^2>: SNIPPET only (standard definition). sigma against ka and coincidence for plates, from Fahy, Cremer and Heckl, Beranek and Ver: NOT SOURCED (no copy fetched).
- Impact: Sarradj, "Walking noise and its characterization", ICA 2001 (FETCHED): airborne sound energy for a hard sphere of volume V suddenly stopped at speed U0 is E = (1/4) rho0 V U0^2 (eq. 1, cited there from another reference), and impact sound is dominated by structure-borne bending waves in the plate; the author says the airborne estimate needs U0, which is hard to know. No efficiency fraction is given.
- Combustion (flames): Strahle, "Combustion Noise", NASA CR-162571 / JIAA TR-7, Stanford, 1977 (FETCHED, OCR'd, introduction): "a well-behaved device will radiate 10^-6 to 10^-5 [as read from OCR; the exponents are partly garbled, treat as 1e-6 to 1e-5] of its thermal input as noise sound power"; in a true instability about 10^-3 (OCR: "10^-?"). Nomenclature defines thermoacoustic efficiency as sound power over thermal input. Strahle says combustors above 2e6 Btu/hr (600 kW) are the usual noise-abatement threshold.
- Bies and Hansen / Beranek and Ver tables of efficiency per machine: not obtained directly; see section 3.2 for the machine formulas that the Arup Strutt help pages quote from Bies and Hansen (FETCHED pages, secondary).

## 3. The engine at light load

### 3.1 CNOSSOS-EU propulsion against rolling (FETCHED, computed)
Sources: JRC CNOSSOS-EU reference report, Tables III.A.1-5 (original); Directive (EU) 2015/996 Annex II Table F-1 as published (Austrian text); Directive (EU) 2021/1226 (Polish OJ text, point 19(a), amended Table F-1); RIVM report 2019-0023 section 16.29 (corrected table). Model: LWR = AR + BR lg(v/70), LWP = AP + BP (v-70)/70, octave bands 63 Hz-8 kHz, categories 1, 2, 3, 4a, 4b. I computed A-weighted sums with a script.
- Category 1, old table: propulsion minus rolling = -0.1, -3.2, -5.3, -8.0 dB at 30, 40, 50, 70 km/h. Total at 7.5 m (hemisphere from the power level) 64.9, 67.8, 70.5, 74.9 dB.
- Category 1, amended 2021/1226: -1.7, -4.8, -6.9, -9.6 dB; total 67.0, 70.1, 72.9, 77.5 dB; crossover (propulsion = rolling) near 25.8 km/h.
- Category 2, amended: crossover near 72.6 km/h; propulsion minus rolling +7.3 at 30, +2.7 at 50, +0.2 at 70 km/h.
- Category 3, amended: crossover near 60.7 km/h; +7.2 at 30, +1.8 at 50, -1.3 at 70 km/h.
- The project doc LOUDNESS_AT_THE_EAR.md section 5 quotes "5.3 dB at 50 km/h": that is the superseded table. The amended table gives 6.9 dB at 50 km/h and 9.6 dB at 70 km/h, and a crossover near 26 km/h not near 30. So for a small petrol car at 50 km/h CNOSSOS puts propulsion about 7 dB under rolling, not 5.
- Second source for the crossover (Sandberg and Ejsmont, Tyre/Road Noise Reference Book, 2002): NOT FETCHED. Snippet-level: literature gives 40-50 km/h in older work and 25-30 km/h in later papers. Treat as unsourced.

### 3.2 Machine and engine power laws quoted from Bies and Hansen (FETCHED pages from Arup Strutt help, which cite the book; the book itself not read)
- Internal combustion engine (Bies and Hansen, Engineering Noise Control, pp. 549-551): exhaust LW = 120 + 10 log10(kW) - K - l_ex/2 dB re 1 pW, K = 0 without turbocharger, 6 with, l_ex exhaust pipe length; casing LW = 93 + 10 log10(kW) + A + B + C + D (rpm, fuel, cylinder arrangement, air intake corrections from Table 11.21, values not obtained); inlet LW = 95 + 5 log10(kW) - l/1.8. These are for full rated power; the kW in them is rated or running power, so a part-load dependence enters only through kW. A part-load tailpipe correction is NOT in these formulas.
- Fan: LW = 40 + 10 log10(Q) + 20 log10(P), Q in m3/s, P static pressure in Pa (Strutt FanNoise page citing ASHRAE Handbook p47.4 and Arup). Snippet: original Beranek, Kamperman and Allen 1955 form PWL = 100 + 10 log HP + 10 log p(in. wg); SI power form 67 + 10 log kW + 10 log P.
- Compressors (Bies and Hansen pp. 515-519; Miller Table 7-15): rotary and reciprocating LW = 90 + 10 log10 kW; centrifugal casing 79 + 10 log10 kW; centrifugal unmuffled inlet 80 + 10 log10 kW.
- Generators (Bies and Hansen p. 554): LW = 84 + 10 log10(MW) + 6.6 log10(rpm), alternator only.
- Small electric motors (Bies and Hansen pp. 553-554): Lp at 1 m = 17 + 17 log10 kW + 15 log10 rpm below 40 kW; 28 + 10 log10 kW + 15 log10 rpm above 40 kW.
- Conversion to acoustic efficiency (derived from the formulas above, 1 kW = 1000 W): exhaust 120 dB re 1 pW = 1 W per kW, efficiency 1e-3 (before pipe-length term and muffler); casing 93 dB = 2.0e-3 W per kW, 2e-6; compressor 90 dB = 1.0e-3 W per kW, 1e-6.
- Engine speed and bore: snippet only (Commercial Motor 1971 on ISVR work, Challen, Anderton): intensity roughly rises as bore^5 and rpm^(2.8 to 3); predictions "can be based solely on speed and bore". Anderton: petrol engine structure noise at 1000 rpm about 33 dB under the diesel. Load dependence at fixed rpm for petrol, exhaust orifice noise vs mass flow, muffler insertion loss vs flow, part-load against full-load tailpipe level, ISO 5130 numbers: NOT SOURCED. One snippet says genset sound power rises with load much faster with open exhaust than with exhaust fully attenuated, so exhaust dominates as load rises (qualitative only, no numbers).

## 4. Hand-declared sources
- Human voice, siren and horn, gunfire muzzle blast fraction: NOT SOURCED with a document I read. Search summaries gave the speech relation P = 4 pi r^2 10^(SPL/10) x 1e-12 W (identity, derived) but no vocal efficiency figure I could attribute.
- Footsteps: Sarradj (above) is the only fetched item, and gives the impact-energy form, not a fraction.
- Door slams: NOT SOURCED.
- Raindrop impacts: snippet only, sound energy about proportional to kinetic energy with a separate bubble mechanism; no fetched figure.
- Flames: Strahle, 1e-6 to 1e-5 of thermal input (FETCHED, above).

## 5. Reproduction
Not researched to a fetched source: DICE HDR audio, Wwise HDR, ASWG-R001, film dialogue anchoring, Stevens' power law (exponent about 0.3 on intensity, i.e. 0.6 on pressure; commonly cited, SNIPPET-level knowledge only and not verified here), ISO 532. NOT SOURCED.

## 6. Not sourced, plainly
Why 7.5 m (ISO 362, ISO 3095) and 1 m (ANSI S3.5) were chosen; closed-form near-field extent; ISO 3740; Lighthill constants; radiation efficiency curves; Beranek and Ver and Bies and Hansen efficiency tables (only formulas via Arup pages); Anderton and Priede laws beyond snippet exponents; exhaust orifice, muffler, part-load tailpipe and ISO 5130 numbers; Sandberg and Ejsmont crossover; all of vocal, siren, horn, gunfire, door, scrape, roll, rain-on-surface, running-water, wave, fountain, wind, bird, animal, rail-rolling and aircraft power laws; every item in section 5.

## 7. Added by the lead session (searches, 2026-11-27)

- Reproduction, DICE HDR audio (Clerwall, GDC 2009, slides https://media.gdcvault.com/gdc09/slides/GDC09_Clerwall_HDRAudio.pdf;
  search summary of the slides, not read in full): every sound is specified in dB SPL from real measurements, its
  level at the listener follows from distance and angle; a window (MinTop, Size, ReleaseTime) sits on the loudness
  scale and the loudest sound heard pushes it up; sounds under the window's floor are culled. "Not compression":
  sounds play uncompressed inside the window. Loudness taken as a proxy for importance. No per-sound mix level.
- Radiation of a vibrating surface (snippet, several sources): W = rho c S sigma <v^2>; sigma rises to about 1 above
  coincidence; below it edge and corner radiation dominate (Maidanik, Leppington); a code library uses
  sigma ~ perimeter x wavelength / (4 pi area) well below coincidence (unverified).
- Exhaust at part load (snippet): full-load exhaust about 10 dB over no-load at the same speed (JGL Acoustics guide,
  large diesel); petrol engine noise "considerably less at low load" than diesel (SAE 590127, 1959); muffler
  insertion loss varies with load. The game's economy exhaust swings 19 to 20 dB from cruise to full load at 1900 rpm
  for a 3.85x MAP ratio (11.7 dB if amplitude followed MAP): a lead to check, not a finding.
- Far field of an extended source (snippet): practical rules 3 x largest dimension (loudspeaker practice,
  underwater noise screening) or the Fraunhofer-type D^2/lambda; ISO 3744 uses r >= 2 d0 for measurement.
- Speech (snippet): normal 70, raised 76, very loud 82, shout 88 dB SPL at 0.3 m; about 63 microwatts for a slightly
  raised voice; Hopkins, Graetzer, Seiffert 2026 (Acta Acustica, doi 10.1051/aacus/2026053) measured sound power
  of speech by vocal effort (values not read).

## Stage 2b (propulsion at cruise: the card, the rpm law, the drivetrain)

Read in full or in the parts named (PDFs and text extracts kept locally under dl/, out of git: the repo is public):
- TRL/RWTUV, "Noise reduction by road vehicle noise" project report PR SE/652/03 (2003), folder circabc_noise_reduction:
  sections 3 (propulsion function), 5 (source ranking, 5.2 drivetrain) and 6 (tables 6.2 and 6.4 to 6.7).
- IMAGINE D11 (2007), folder imagine_d11: 2.2, 2.3, 3.1.1, 3.6.3, 3.6.4, 4.4.2 to 4.4.6 (fuel, van and age corrections).
- Heusser, Jaeggi, Elser, Grunder, Pieren (Empa, TCS), "Comparing measured pass-by levels of accelerating battery
  electric cars and combustion engine cars", Forum Acusticum 2025, folder fa2025_227: the whole paper (4 pages).
- JRC CNOSSOS-EU report: III.2.1 to III.2.4 and Appendix III-A (text kept outside the repo).
Not read, and why: Austen and Priede 1959 (SAE 590127, paywalled; search snippets only), Anderton, Challen, Andrews
(IOA publication links return 404), Braun et al 2013 review (Loughborough server refuses, 403/empty), Forssen,
Hoffmann and Kropp 2018 (folder chalmers_507933; downloaded, used only to confirm CNOSSOS splits propulsion and
rolling at a transition frequency, no figure taken).
