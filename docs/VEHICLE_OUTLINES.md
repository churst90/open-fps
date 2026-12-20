# The 1980s and 1990s body outlines and the makes checked

Research for `docs/VEHICLE_FLEET.md` steps 3, 4 and 5 (2026-12-19). Docs only: no code and no JSON were changed, and these are homages, not replicas. All figures are in the frame of `OpenFPS.Graphics/MeasuredBodies.json`: `s` is metres along the body from the rear axle (negative toward the tail), heights are metres from the road, widths are metres measured from the centreline, and angles are degrees from vertical. `rearTip` is minus the rear overhang and `frontTip` is wheelbase plus front overhang. Sources are cited as `A#` (published specifications) and `P#` (photographs used for proportion estimates); every entry marked **estimate** is judgement from those photographs or from the proportions of the cited published dimensions, not a published figure. Published lengths, wheelbases, widths, heights, tracks and tyre sizes were read from the cited pages and converted from millimetres or inches; where the sources disagree, the range shows both values. The city-preset sizes live in `VehicleProfile.Presets` in `OpenFPS.Sound/Vehicles.cs` (the handoff says `OpenFPS.Common`; the preset data is in `OpenFPS.Sound`); the lists are `CITY_CW` and `CITY_CCW` in `tools/gen_city.py` (A73).

## 1. Boxy four-door saloon, 1980s (full-size or mid-size)

The 1980s full-size and mid-size American saloon: three-box, upright glass, rectangular sealed beams, chrome or impact bumpers, a long flat bonnet and boot. The reference cars span the full-size (Caprice, Crown Victoria) and mid-size G-body (Cutlass Supreme) ends; the chosen body sits between them, so it carries no single car's wheelbase/width combination (A1-A15). Proportions were checked against P1-P6.

Sources for this body: A1 Wikipedia Ford LTD Crown Victoria; A2 Wikipedia Chevrolet Caprice; A3 Carfolio 1985 Caprice; A4 Caprice Classic 1985 statistics; A5 UltimateSpecs 1985 Caprice; A6 Wikipedia Oldsmobile Cutlass Supreme; A7 iSeeCars 1985 Cutlass Supreme; A8 TireBros24 1985 Cutlass Supreme tyres; A9 Carfolio 1985 Monte Carlo SS (G-body track and clearance reference); A12 Carfolio 1988 LTD Crown Victoria; A13 AutoDetective 1991 LTD Crown Victoria. Photos: P1 1985 Cutlass Supreme Brougham coupe front right (CC BY-SA 4.0, MercurySable99); P2 the same coupe rear right (CC BY-SA 4.0, MercurySable99); P3 1985 Cutlass Supreme sedan front left (CC0, BlueCrabRedCrab); P4 1986 Caprice Classic Sedan (CC BY-SA 4.0, Urbansuburban86); P5 Chevrolet Caprice Classic 1985 (public domain, Razor83); P6 1985 Ford LTD Crown Victoria two-door front left (CC BY-SA 4.0, Accord14).

| field | range | chosen | source |
|---|---|---|---|
| overall length | 5.080-5.405 m | 5.26 m | A1, A2, A3, A4, A6, A7 |
| wheelbase | 2.743-2.946 m | 2.82 m | A1, A3, A7 |
| rear overhang / rearTip | total overhang 2.34-2.46 m; split est. | 1.32 / -1.32 m | A1-A3, A6-A7; split est. P1-P6 |
| front overhang / frontTip | total overhang 2.34-2.46 m; split est. | 1.12 / 3.94 m | A1-A3, A6-A7; split est. P1-P6 |
| width | 1.803-1.969 m | 1.90 m | A1, A2, A6 |
| height | 1.394-1.435 m | 1.42 m | A1, A2, A6 |
| track front / rear | 1.486-1.580 / 1.468-1.608 m | 1.55 / 1.53 m | A13, A9 (G-body); est. where unlisted |
| tyres | P195/75R14 to P215/70R15 | P205/75R15 | A3, A8, A13 |
| ground clearance; sill/rocker height | clearance 0.150-0.152 m; rocker est. 0.24-0.29 m | 0.151 m; 0.26 m | A3, A9; rocker est. P1-P6 |
| belt line height | est. 0.95-1.00 m | 0.98 m | est. P1-P6 and heights A1-A6 |
| bonnet height at windscreen foot / nose | est. 0.98-1.03 / 0.84-0.90 m | 1.00 / 0.86 m | est. P1-P6 |
| boot/deck height | est. 0.95-1.00 m | 0.98 m | est. P1-P6 |
| roof height / length | height 1.394-1.435 m; length est. 1.45-1.65 m | 1.42 m / 1.55 m, s = -0.25 to 1.30 | height A1-A6; length est. P1-P6 |
| windscreen rake and s range | est. 53-60 deg; foot s = 1.90-2.00 | 55 deg, s = 1.30 (head) to 1.90 (foot) | est. P1-P6 |
| back window rake and s range | est. 52-62 deg; base s = -0.95 to -0.80 | 57.8 deg, s = -0.95 (base) to -0.25 (head) | est. P1-P6 |
| A-pillar | base foot est. 1.90-2.00, top est. 1.25-1.35 | base s = 1.90, top s = 1.30 | est. P1-P6 |
| B-pillar | est. 0.35-0.50 | s = 0.42 | est. P1-P6 |
| C-pillar | top est. -0.30 to -0.20, base est. -1.00 to -0.85 | top s = -0.25, base s = -0.95 | est. P1-P6 |
| doors | 4 side doors, front hinged; est. wheel arches r = 0.37 front, 0.35 rear | front door s = 0.42 to 1.86, y = 0.28 to 1.40; rear door s = -0.82 to 0.42, y = 0.28 to 1.40 (top rear corner at s = -0.18, y = 1.40; bottom rear at s = -0.82, y = 0.58) | est. P1-P6 |
| side windows | 2 per side, chrome/rubber surround | front: (0.46,1.00), (1.25,1.40), (1.60,1.40), (1.83,1.00); rear: (-0.85,1.00), (-0.15,1.40), (0.38,1.40), (0.38,1.00) | est. P1-P6 |
| tumblehome half-widths sill / belt / roof | max half-width 0.90-0.985 m; est. sill 0.86-0.90, belt 0.84-0.93, roof 0.64-0.74 | sill 0.90, belt 0.91, roof 0.73 (max side 0.95) | max from A1-A2; split est. P1-P6 |
| nose plan | square, flat grille; corner radius est. 0.05-0.10 m | half-width 0.88 at nose, r = 0.07 m, squareness 0.93 of max width | est. P1-P6 |
| tail plan | square, flat boot; corner radius est. 0.05-0.08 m | half-width 0.90, r = 0.06 m, squareness 0.95 | est. P1-P6 |
| lamps | two rectangular sealed beams, 200 x 142 mm, chrome bezels; amber corner indicators | each lamp centre x = +/-0.66, y = 0.68-0.822, flush at frontTip (s = 3.94); amber 80 x 100 mm at x = +/-0.80-0.88, y = 0.56-0.66; tail red 360 x 140 mm at x = +/-0.54-0.90, y = 0.70-0.84 | size A41; positions est. P1-P6 |
| nearest existing body | generic `sedan` (4.88 x 1.84 x 1.45 m) in form; `saloon2011` (5.38 x 1.99 x 1.48 m) closest at the full-size end | `sedan`; note `saloon2011` proximity | A73 and MeasuredBodies.json |
| city presets by size | v6/i6_street 4.90 x 1.85 x 1.45; i4_midsize 4.85 x 1.84 x 1.45; police_interceptor 5.10 x 2.00 x 1.55 | v6, i6_street, i4_midsize; police_interceptor at full-size end | A73 |

Corrected 2026-12-20 after the lab stills: the back window and C-pillar estimates above made a fastback. As built,
the back window runs from s = -0.50 (base) to 0.0 (head), 48.7 deg, the roof from 0.0 to 1.30, the B-pillar sits at
s = 0.74 and the rear door's foot steps round the rear arch (docs/GRAPHICS.md "Stage 6, the 1980s bodies, as
built"). The landau's back window is -0.55 to -0.20 and its door starts at 0.44; the police saloon follows the
saloon.

Two-door formal-roof variant: the same period's mid-size G-body coupe (Cutlass Supreme Brougham, Buick Regal, Monte Carlo) with a padded vinyl landau roof over the rear half, a formal near-upright rear window and opera windows set in a broad C-pillar. Reference cars: A6, A7, A9, A10, A11; P1 and P2 show the Cutlass Brougham coupe roof, opera window and landau rear quarter, P6 shows the Crown Victoria two-door roof. The variant keeps the saloon's front and mid-body proportions but is shorter in wheelbase and length, lower in height, and has one long door per side.

| field (variant) | range | chosen | source |
|---|---|---|---|
| overall length / wheelbase | 5.055-5.141 / 2.743-2.746 m | 5.10 / 2.745 m | A7, A9, A10 |
| rear overhang / rearTip; front overhang / frontTip | total overhang 2.31-2.40 m; split est. | 1.27 / -1.27 m; 1.085 / 3.83 m | A7-A10; split est. P1-P2, P6 |
| width / height | 1.803-1.824 / 1.372-1.394 m | 1.82 / 1.38 m | A7, A9, A10 |
| track front / rear | 1.486 / 1.468 m | 1.49 / 1.47 m | A9 |
| tyres | P195/75R14 to P215/65R15 | P205/70R14 | A8, A9 |
| ground clearance; sill | 0.150-0.152 m; rocker est. 0.24-0.28 m | 0.151 m; 0.25 m | A9; est. P1-P2, P6 |
| belt / deck / roof height | est. 0.93-0.98 / 0.89-0.94 / published 1.372-1.394 m | 0.96 / 0.92 / 1.38 m | est. P1-P2, P6; height A7-A10 |
| bonnet at windscreen foot / nose | est. 0.94-0.99 / 0.82-0.87 m | 0.98 / 0.85 m | est. P1-P2, P6 |
| roof length, range | est. 1.25-1.45 m | 1.35 m, s = -0.35 to 1.00 (vinyl landau from s = -0.90 to 0.95, over roof and C-pillar) | est. P1-P2, P6 |
| windscreen rake and s range | est. 56-61 deg | 58.4 deg, s = 1.00 (head) to 1.65 (foot) | est. P1-P2, P6 |
| back window rake and s range | formal upright, est. 40-47 deg | 43.1 deg, s = -0.78 (base) to -0.35 (head) | est. P1-P2, P6 |
| A / B / C pillars | A base est. 1.65, top 1.00; no B-pillar (two-door); C top -0.35, base -0.85 | A: 1.65 to 1.00; C: -0.35 to -0.85; B: none | est. P1-P2, P6 |
| doors | 2 long doors | one per side, s = -0.32 to 1.62, y = 0.28 to 1.36; top front joins A-pillar at (1.00,1.36) | est. P1-P2, P6 |
| side windows and opera windows | one main window per side + opera window in C-pillar, est. 0.28-0.36 x 0.14-0.18 m | main: (-0.28,0.99), (0.05,1.35), (0.95,1.35), (1.58,0.99); opera: (-0.76,0.93), (-0.46,0.93), (-0.46,1.09), (-0.76,1.09) | est. P1-P2, P6 |
| tumblehome sill / belt / roof | max half-width 0.90-0.912 m | sill 0.86, belt 0.87, roof 0.70 (max side 0.91) | width A7, A9, A10; split est. P1-P2, P6 |
| lamps | quad rectangular sealed beams 165 x 100 mm (two per side), chrome bezels; vertical rear lamps | front: two per side at x = +/-0.50-0.665 and +/-0.675-0.84, y = 0.66-0.76; amber corner x = +/-0.84-0.90, y = 0.58-0.68; tail red 160 x 340 mm at x = +/-0.70-0.86, y = 0.66-1.00 | sizes A41; positions est. P1-P2, P6 |
| nearest existing body / preset | `coupe` (4.90 x 1.90 x 1.35 m); v6/i6_street/i4_midsize (4.85-4.90 m), boxer4_street (4.60 m) | `coupe`; v6, i6_street, i4_midsize | A73 and MeasuredBodies.json |

## 2. Small front-drive hatchback, 1980s (three- and five-door)

The 1980s small hatchback: transverse front engine and front drive, two-box body, upright rear hatch, short overhangs, black or body-colour bumpers, rectangular or round sealed beams. Reference cars span the European (Golf Mk2), American (Escort) and Japanese (Civic) expressions (A16-A23); P1-P5 were used for proportions.

Sources: A16 Wikipedia Volkswagen Golf Mk2; A17 Carfolio 1985 Golf GTi; A18 Wikipedia Ford Escort (North America); A19 AutoDetective 1988 Ford Escort; A20 TireBros24 1985 Escort tyres; A21 Wikipedia Honda Civic (third generation); A22 AutoCentrum 1986-87 Civic 1.5 GTi hatchback; A23 CarsGuide 1986 Civic dimensions. Photos: P1 85-86 Golf 2 (public domain, Taxiguy57); P2 1987 Volkswagen Golf (CC BY 2.0, Niels de Wit); P3 88-90 Ford Escort LX 5-door (public domain, IFCAR); P4 1985 1986 Honda Civic (CC BY 2.0, Rutger van der Maar); P5 1985 Honda Civic 1.3 Luxe (CC BY 2.0, Rutger van der Maar).

| field | range | chosen | source |
|---|---|---|---|
| overall length | 3.810-4.303 m | 4.05 m | A16, A18, A21 |
| wheelbase | 2.380-2.475 m | 2.42 m | A16, A18, A21 |
| rear overhang / rearTip | total overhang 1.43-1.91 m; split est. | 0.70 / -0.70 m | A16-A21; split est. P1-P5 |
| front overhang / frontTip | total overhang 1.43-1.91 m; split est. | 0.93 / 3.35 m | A16-A21; split est. P1-P5 |
| width | 1.625-1.700 m | 1.66 m | A16, A18, A21 |
| height | 1.340-1.415 m | 1.38 m | A16, A18, A21 |
| track front / rear | 1.389-1.427 / 1.415-1.422 m | 1.41 / 1.42 m | A17, A19, A22 |
| tyres | 165/70R13 to 175/80R13 | 175/70R13 | A17, A20, A22 |
| ground clearance; sill/rocker | clearance 0.125-0.165 m; rocker est. 0.20-0.25 m | 0.135 m; 0.22 m | A17, A22, A23; rocker est. P1-P5 |
| belt line height | est. 0.92-0.97 m | 0.94 m | est. P1-P5 |
| bonnet at windscreen foot / nose | est. 0.94-1.00 / 0.82-0.88 m | 0.97 / 0.85 m | est. P1-P5 |
| deck / hatch lower edge height | est. 0.94-1.00 m | 0.98 m | est. P1-P5 |
| roof height / length | height 1.340-1.415 m; length est. 1.30-1.50 m | 1.38 m / 1.40 m, s = -0.30 to 1.10 | height A16-A21; length est. P1-P5 |
| windscreen rake and s range | est. 54-59 deg | 56.5 deg, s = 1.10 (head) to 1.72 (foot) | est. P1-P5 |
| back window rake and s range | hatch, est. 40-47 deg | 43.5 deg, s = -0.68 (base) to -0.30 (head) | est. P1-P5 |
| A-pillar | base est. 1.70-1.78, top est. 1.05-1.15 | base s = 1.72, top s = 1.10 | est. P1-P5 |
| B-pillar | est. 0.35-0.60 (3-door has one at 0.38; 5-door at 0.55) | 0.38 (3-door) / 0.55 (5-door) | est. P1-P5 |
| C / D pillar | top est. -0.35 to -0.25; tailgate base s = -0.68 | C top s = -0.30, base s = -0.68; hatch frame at tailgate | est. P1-P5 |
| doors | 3-door: 2 long doors; 5-door: 4 doors; both hatch tailgate | 3-door door s = 0.35 to 1.68, y = 0.21 to 1.36; 5-door front s = 0.55 to 1.68, rear s = -0.35 to 0.55, same heights | est. P1-P5 |
| side windows | 3-door: one long door window + quarter glass; 5-door: two door windows + rear quarter | 3-door front: (0.58,0.96), (0.72,1.34), (1.08,1.34), (1.58,0.96), quarter (-0.65,0.95), (-0.30,1.34), (0.31,1.34), (0.31,0.95); 5-door front: (0.58,0.96), (0.72,1.34), (1.08,1.34), (1.58,0.96), rear: (-0.30,0.96), (-0.10,1.34), (0.52,1.34), (0.52,0.96) | est. P1-P5 |
| tumblehome sill / belt / roof | max half-width 0.812-0.85 m | sill 0.78, belt 0.80, roof 0.68 (max side 0.83) | width A16-A21; split est. P1-P5 |
| nose plan | slightly rounded box, corner radius est. 0.06-0.10 m | half-width 0.78, r = 0.08 m, squareness 0.94 | est. P1-P5 |
| tail plan | near-vertical hatch, square corners | half-width 0.80, r = 0.06 m, squareness 0.96 | est. P1-P5 |
| lamps | rectangular sealed beams 165 x 100 mm, chrome bezels; amber bumper indicators | each lamp x = +/-0.52-0.68, y = 0.63-0.73, at frontTip (s = 3.35) / corner; indicators x = +/-0.66-0.76, y = 0.50-0.58; tail red 240 x 140 mm at x = +/-0.56-0.80, y = 0.72-0.88 | size A41; positions est. P1-P5 |
| nearest existing body | `hatchback` (4.25 x 1.78 x 1.45 m) | `hatchback` | MeasuredBodies.json |
| city presets by size | i4_economy 4.10 x 1.75 x 1.45; i4_sport_street 4.25 x 1.80 x 1.45; i4_turbo 4.30 x 1.80 x 1.45; i4_compact 4.60 x 1.75 x 1.45 | i4_economy (closest length/width/class), i4_sport_street, i4_turbo | A73 |

## 3. Mid-size estate with woodgrain panels and roof rack, 1980s

The 1980s American mid-size estate: a front-drive or rear-drive four-door wagon with a long roof, near-upright tailgate glass, full-length side glass, woodgrain side and tailgate panels (the Country Squire/Brougham trim habit) and a two-rail roof rack. Reference cars: Taurus wagon, Cutlass Ciera Cruiser, Celebrity wagon (A24-A29); P1-P5 show roof length, tailgate rake, roof rack and woodgrain placement.

Sources: A24 Wikipedia Ford Taurus (first generation); A25 Carfolio 1988 Taurus LX Wagon; A26 Wikipedia Chevrolet Celebrity; A27 Carfolio 1984 Celebrity; A28 Carfolio 1988 Cutlass Ciera Cruiser Wagon; A29 Wikipedia Oldsmobile Cutlass Ciera. Photos: P1 Oldsmobile Cutlass Cruiser front (public domain, IFCAR); P2 89-91 Ford Taurus wagon (public domain, IFCAR); P3 1990 Chevrolet Celebrity Wagon (CC0, Cutlass); P4 1st Ford Taurus wagon rear (public domain, IFCAR); P5 Chevrolet-Celebrity-wagon (public domain, IFCAR).

| field | range | chosen | source |
|---|---|---|---|
| overall length | 4.846-4.935 m | 4.88 m | A25, A28; Celebrity A26 |
| wheelbase | 2.662-2.695 m | 2.68 m | A24, A25, A26, A28 |
| rear overhang / rearTip | total overhang 2.18-2.27 m; split est. | 1.27 / -1.27 m | A24-A29; split est. P1-P5 |
| front overhang / frontTip | total overhang 2.18-2.27 m; split est. | 0.93 / 3.61 m | A24-A29; split est. P1-P5 |
| width | 1.760-1.800 m | 1.78 m | A24, A25, A26, A28 |
| height | 1.374-1.400 m | 1.39 m | A24, A25, A28 |
| track front / rear | 1.491-1.565 / 1.448-1.537 m | 1.52 / 1.48 m | A25, A27, A28 |
| tyres | P185/75R14 to P195/70R14 | P195/75R14 | A25, A27, A28 |
| ground clearance; sill/rocker | clearance 0.130-0.140 m; rocker est. 0.21-0.26 m | 0.135 m; 0.23 m | A25, A27, A28; rocker est. P1-P5 |
| belt line height | est. 0.93-0.98 m | 0.95 m | est. P1-P5 |
| bonnet at windscreen foot / nose | est. 0.96-1.02 / 0.83-0.89 m | 0.99 / 0.86 m | est. P1-P5 |
| deck / tailgate sill height | est. 0.92-0.99 m | 0.96 m | est. P1-P5 |
| roof height / length | height 1.374-1.400 m; length est. 2.15-2.40 m | 1.39 m / 2.28 m, s = -0.98 to 1.30 | height A24-A28; length est. P1-P5 |
| windscreen rake and s range | est. 55-60 deg | 57.2 deg, s = 1.30 (head) to 1.92 (foot) | est. P1-P5 |
| back window rake and s range | near-upright tailgate glass, est. 25-34 deg | 29.2 deg, s = -1.22 (base) to -0.98 (head) | est. P1-P5 |
| A-pillar | base est. 1.90-2.00, top est. 1.25-1.35 | base s = 1.92, top s = 1.30 | est. P1-P5 |
| B-pillar | est. 0.40-0.50 | s = 0.45 | est. P1-P5 |
| C / D pillar | C est. -0.40 to -0.50; D (tailgate) base est. -1.25 to -1.18, top -1.00 to -0.95 | C s = -0.45; D base -1.22, top -0.98 | est. P1-P5 |
| doors | 4 side doors + tailgate | front s = 0.45 to 1.84, y = 0.24 to 1.37; rear s = -0.45 to 0.45, y = 0.24 to 1.37 (rear edge bottom -0.45, top -0.15 at y = 1.37; C-pillar line to -0.50 at belt); tailgate s = -1.27 | est. P1-P5 |
| side windows | 3 per side: front door, rear door, long cargo quarter | front: (0.48,0.97), (0.65,1.36), (1.25,1.36), (1.82,0.97); rear door: (-0.42,0.97), (-0.18,1.36), (0.42,1.36), (0.42,0.97); cargo: (-1.12,0.99), (-0.92,1.37), (-0.50,1.37), (-0.50,0.99) | est. P1-P5 |
| tumblehome sill / belt / roof | max half-width 0.88-0.90 m | sill 0.86, belt 0.86, roof 0.69 (max side 0.89) | width A24-A28; split est. P1-P5 |
| woodgrain side panels | est. 0.34-0.42 m tall, from lower body to below belt; bright edge strips est. 10-15 mm; tailgate panel too | y = 0.42 to 0.82, inset 4 mm, bright strip 12 mm around; also tailgate panel y = 0.44 to 0.90 | trim habit docs/VEHICLE_SOURCES.md Part B; dimensions est. P1-P5 |
| roof rack | 2 longitudinal rails + 2 crossbars; est. rail 0.04 m wide, 0.04 m above roof | rails x = +/-0.62, y = 1.43 (roof + 0.04), s = -1.05 to 1.15; crossbars at s = -0.55 and 0.55, 0.04 m wide, 0.03 m tall | est. P1-P5 |
| nose plan | square, slightly rounded; r = 0.05-0.09 m | half-width 0.87, r = 0.07 m, squareness 0.94 | est. P1-P5 |
| tail plan | square tailgate, r = 0.04-0.07 m | half-width 0.88, r = 0.06 m, squareness 0.96 | est. P1-P5 |
| lamps | rectangular sealed beams 200 x 142 mm, chrome bezels; vertical rear lamps | front lamp centre x = +/-0.64, y = 0.68-0.822, at frontTip; amber corner x = +/-0.79-0.86, y = 0.60-0.70; tail red 160 x 340 mm at x = +/-0.70-0.86, y = 0.66-1.00 | size A41; positions est. P1-P5 |
| nearest existing body | `wagon` (4.70 x 1.80 x 1.50 m) | `wagon` | MeasuredBodies.json |
| city presets by size | boxer4_street/boxer4 4.70 x 1.80 x 1.50; i4_midsize/v6/i6_street 4.85-4.90 m | boxer4_street by class; i4_midsize or v6 by length | A73 |

## 4. Square-body full-size pickup, 1980s (regular cab, long bed)

The 1980s square-body American half-ton: separate cab and long bed, flat panels, upright glass, chrome or painted rectangular grille, single rectangular sealed beams, two-wheel-drive road height. Reference cars: Chevrolet C10, Ford F-150, Dodge Ram D150 (A30-A39); P1-P5 show cab, bed and wheel-arch proportions. The 1985 GM truck brochure downloaded as a scanned PDF had no text layer and is not used; the 1985 Ford brochure's payload/tyre page gave the tyre range (A35).

Sources: A30 Wikipedia Chevrolet C/K (third generation); A31 CarWhere 1985 C10; A32 iSeeCars 1985 C/K 10 Series; A33 Wikipedia Ford F-Series (seventh generation); A34 CarWhere 1985 F150; A35 1985 Ford F-Series brochure PDF (own OCR in evidence); A36 Wikipedia Ram pickup; A37 Carweek 1985 Ram 150 trims; A38 AutoDetective 1991 Dodge D150; A39 AutoDetective 1988 Dodge D150. Photos: P1 1985 Chevrolet C10 Custom Deluxe 8' Fleetside front right (CC BY-SA 4.0, MercurySable99); P2 1986 Ford F-150 XL (CC BY-SA 4.0, Bretbmorgan); P3 1985 Dodge Ram (public domain, JCyrusTheGreat); P4 1985 Dodge Ram Prospector (CC BY 2.0, Jeremy); P5 1983 D150 with Slant6 (CC BY-SA 3.0, G.Goodwin Jr. & Snark).

| field | range | chosen | source |
|---|---|---|---|
| overall length | 5.283-5.418 m | 5.36 m | A30, A31, A33, A34, A36, A37 |
| wheelbase | 3.327-3.378 m | 3.35 m | A30, A31, A33, A34, A36, A38 |
| rear overhang / rearTip | total overhang 1.91-2.05 m; split est. | 1.18 / -1.18 m | A30-A39; split est. P1-P5 |
| front overhang / frontTip | total overhang 1.91-2.05 m; split est. | 0.83 / 4.18 m | A30-A39; split est. P1-P5 |
| width | 1.956-2.032 m | 2.00 m | A30-A37 |
| height | 1.77-1.85 m (2WD) | 1.80 m | A30-A37 |
| track front / rear | 1.63-1.67 / 1.61-1.67 m (D150 A38; C10/F-150 est.) | 1.63 / 1.61 m | A38; est. P1-P5 for C10/F-150 |
| tyres | P195/75R15 to P235/75R15 | P225/75R15 | A35, A38, A39 |
| ground clearance; sill/rocker | no published figure read; est. clearance 0.19-0.22 m, rocker 0.48-0.56 m | 0.20 m; 0.52 m | est. P1-P5; A30-A39 |
| belt line / bed rail height | bed rail est. 1.16-1.25 m; cab belt est. 1.20-1.26 m | 1.20 m (bed rail); 1.22 m (cab belt) | est. P1-P5 |
| bonnet at windscreen foot / nose | est. 1.23-1.30 / 1.08-1.16 m | 1.26 / 1.12 m | est. P1-P5 |
| bed floor / deck height | bed floor est. 0.84-0.92 m; top of tailgate = bed rail 1.20 m | 0.88 m floor; 1.20 m rail | est. P1-P5 |
| roof height / length | height 1.77-1.85 m; cab roof est. 1.05-1.18 m long | 1.80 m / 1.10 m, s = 1.32 to 2.42 | height A30-A37; length est. P1-P5 |
| windscreen rake and s range | est. 47-52 deg | 49.4 deg, s = 2.42 (head) to 3.05 (foot) | est. P1-P5 |
| back window rake and s range | near-vertical cab rear glass, est. 5-12 deg | 7.3 deg, s = 1.26 (base) to 1.32 (head) | est. P1-P5 |
| A / B / C pillars | A base 3.05, top 2.42; B (cab rear) s = 1.35; no C-pillar (regular cab) | A: 3.05 to 2.42; B: 1.35; cab rear window frame s = 1.26-1.32 | est. P1-P5 |
| doors | 2 doors, one per side; est. wheel arch front r = 0.43, rear r = 0.40 | door s = 1.35 to 2.80, y = 0.52 to 1.76; top front joins A-pillar at (2.42,1.76); bottom front 2.80, y = 0.52 | est. P1-P5 |
| side window | one per side + small rear cab quarter | (1.42,1.24), (1.42,1.70), (2.30,1.70), (2.68,1.24) | est. P1-P5 |
| tumblehome sill / belt / roof | max half-width = width/2 = 0.978-1.016 m | sill 0.94, belt 0.97, roof 0.78 (max side 1.00) | width A30-A37; split est. P1-P5 |
| bed | 8-ft long bed, 2.44 m; floor 0.88 m; inside half-width est. 0.80 m | bed s = -1.18 to 1.26 (2.44 m); inner half-width 0.80; side walls 0.04 thick; tailgate 0.04 thick | est. P1-P5; body length A30-A37 |
| nose / tail plan | very square; r = 0.04-0.08 m | nose half-width 0.96, r = 0.06; tail half-width 0.98, r = 0.04; squareness 0.96 / 0.98 | est. P1-P5 |
| lamps | two rectangular sealed beams 200 x 142 mm in chrome bezels; amber indicators; vertical red tail lamps | front lamp x = +/-0.68-0.88, y = 0.98-1.122, s = 4.18; indicators x = +/-0.82-0.92, y = 0.84-0.92; tail red 120 x 280 mm at x = +/-0.86-0.98, y = 0.80-1.08 | size A41; positions est. P1-P5 |
| nearest existing body | `pickup` (5.89 x 2.00 x 1.95 m, crew cab short bed) | `pickup` | MeasuredBodies.json |
| city presets by size | pickup_v8_flowmaster 5.80 x 2.00 x 1.90; cummins_compound 5.90 x 2.00 x 1.95; duramax_compound 6.00 x 2.00 x 2.00; (non-city Pickup 5.30 x 1.90 x 1.80) | pickup_v8_flowmaster by width/height; non-city Pickup by length | A73 |

## 5. 1980s police saloon

The full-size rear-drive American saloon in police form: Caprice 9C1, LTD Crown Victoria Police Package or Diplomat. The base body reuses the boxy saloon of section 1; this section gives a separate set of figures for the police body and its fittings (A1-A15, A40-A41). Fitting sizes and placements are estimates from period police cars in P1-P5; P2 is a 2011-on Caprice PPV, used only for the generic push-bar/spotlight/light-bar vocabulary, not for 1980s proportions.

Sources: A1, A2, A3, A4, A13, A14 (Wikipedia Dodge Diplomat), A15 (AutoDetective 1988 Dodge Diplomat), A40 (docs/GRAPHICS.md section 7.4 stage 6 step 6, light bar and flash), A41 (docs/VEHICLE_SOURCES.md Part B, lamps and trim). Photos: P1 Dodge Diplomat NYPD police car (CC BY 2.0, Patrik Levai); P2 Carlsbad Police Chevrolet Caprice (CC BY-SA 4.0, Noah Wulf; modern car, fittings only); P3 Chevrolet Caprice Classic 1985 (public domain, Razor83); P4 1986 Caprice Classic Sedan (CC BY-SA 4.0, Urbansuburban86); P5 1985 Ford LTD Crown Victoria two-door (CC BY-SA 4.0, Accord14).

| field | range | chosen | source |
|---|---|---|---|
| overall length | 5.197-5.405 m | 5.32 m | A2, A3, A1, A14, A15 |
| wheelbase | 2.860-2.946 m | 2.92 m | A1, A3, A14, A15 |
| rear overhang / rearTip | total overhang 2.34-2.46 m; split est. | 1.30 / -1.30 m | A1-A3, A14-A15; split est. P1-P5 |
| front overhang / frontTip | total overhang 2.34-2.46 m; split est. | 1.10 / 4.02 m | A1-A3, A14-A15; split est. P1-P5 |
| width | 1.839-1.969 m | 1.92 m | A1, A2, A14, A15 |
| height | 1.400-1.435 m | 1.42 m | A1, A2, A14, A15 |
| track front / rear | 1.537-1.580 / 1.524-1.608 m | 1.56 / 1.55 m | A13, A15, A9 |
| tyres | P205/75R15 to P215/70R15 | P205/75R15 | A3, A13, A15 |
| ground clearance; sill/rocker | clearance 0.150-0.152 m; rocker est. 0.25-0.30 m | 0.152 m; 0.28 m | A3, A9; rocker est. P1-P5 |
| belt line height | est. 0.96-1.01 m | 0.99 m | est. P1-P5 |
| bonnet at windscreen foot / nose | est. 0.99-1.03 / 0.84-0.90 m | 1.01 / 0.87 m | est. P1-P5 |
| deck height | est. 0.96-1.01 m | 0.99 m | est. P1-P5 |
| roof height / length | height 1.400-1.435 m; length est. 1.45-1.65 m | 1.42 m / 1.55 m, s = -0.25 to 1.30 | height A1-A15; length est. P1-P5 |
| windscreen rake and s range | est. 54-59 deg | 56.5 deg, s = 1.30 (head) to 1.92 (foot) | est. P1-P5 |
| back window rake and s range | est. 53-61 deg | 58.4 deg, s = -0.95 (base) to -0.25 (head) | est. P1-P5 |
| A / B / C pillars | A base 1.92, top 1.30; B est. 0.40-0.52; C top -0.25, base -0.95 | A: 1.92 to 1.30; B: 0.45; C: -0.25 to -0.95 | est. P1-P5 |
| doors | 4 doors; front and rear door outlines as section 1 | front s = 0.45 to 1.88; rear s = -0.82 to 0.45, y = 0.27 to 1.40 | est. P1-P5 |
| side windows | 2 per side, otherwise as section 1 | front: (0.49,1.01), (1.28,1.40), (1.62,1.40), (1.85,1.01); rear: (-0.85,1.01), (-0.15,1.40), (0.41,1.40), (0.41,1.01) | est. P1-P5 |
| tumblehome sill / belt / roof | max half-width 0.92-0.985 m | sill 0.90, belt 0.92, roof 0.74 (max side 0.96) | width A1-A15; split est. P1-P5 |
| nose / tail plan | square; r = 0.05-0.08 m | nose half 0.89 r = 0.07; tail half 0.91 r = 0.06; squareness 0.93 / 0.95 | est. P1-P5 |
| lamps | two rectangular sealed beams 200 x 142 mm (or 165 x 100 mm on some), amber corner indicators; red tail lamps | front x = +/-0.56-0.76 at y = 0.68-0.822 (s = 4.02); amber x = +/-0.80-0.88 y = 0.56-0.66; tail red 360 x 140 mm x = +/-0.54-0.90 y = 0.70-0.84 | size A41; positions est. P1-P5 |
| push bar | heavy black steel, est. 1.2-1.4 m wide, 0.35-0.45 m tall, stands 0.25-0.35 m ahead of bumper, two uprights + one crossbar | 1.30 m wide x 0.42 m tall, two 60 x 60 mm uprights at x = +/-0.42, crossbar 1.30 x 0.12 x 0.08 m at y = 0.62-0.74; projects 0.30 m ahead of front bumper (to s = 4.25 when fitted), 4 mm mounts; body-side length not changed | est. P1-P2 |
| spotlight | one or two round 150-180 mm spotlights on A-pillar stalk; driver side standard, passenger optional | one 150 mm round lamp on left (driver) A-pillar, centre x = -0.88, y = 1.02, s = 1.85, 100 mm stalk; optional right | est. P1-P5 |
| roof light bar | est. 1.1-1.3 m wide x 0.10-0.15 m tall x 0.25-0.32 m deep; red/blue halves; flash 1.5 Hz each colour | 1.20 x 0.12 x 0.30 m, centre s = 0.55, y = 1.42 + 0.06 = 1.48; red left, blue right; 1.5 Hz alternation | A40; dimensions est. P1-P2 |
| wheels / tyres | 15 x 7 in steel wheels, small centre dog-dish cap or chrome hubcap; blackwall heavy-duty tyres | rim 0.381 m dia x 0.178 m wide; centres at s = 0 and 2.92, x = +/-0.78 / +/-0.775; small 0.10 m cap; no full covers or wire | A3, A13, A15; steel/DogDish look A40 and P1; fitment est. |
| nearest existing body | `saloon2011` (5.38 x 1.99 x 1.48 m) existing police saloon; `sedan` smaller | `saloon2011`; `sedan` if a smaller body is wanted | MeasuredBodies.json |
| city presets by size | police_interceptor 5.10 x 2.00 x 1.55 (city); police_v8 (speedway); v6/i6_street/i4_midsize if non-police | police_interceptor; v6/i6_street as smaller fallback | A73 |

## 6. Aero mid-size saloon, 1990s

The 1990s aero mid-size saloon: rounded plan, flush composite headlamps, body-colour fascias, more raked windscreen and back window, integrated bumpers, and a shorter, higher boot than the 1980s three-box. Reference cars: Ford Taurus, Chevrolet Lumina, Dodge Intrepid (A42-A47); P1-P4 show glass rake, flush lamps and plan roundness.

Sources: A42 Wikipedia Ford Taurus (second generation); A43 Carfolio 1994 Taurus GL; A44 Wikipedia Chevrolet Lumina; A45 AutoDetective 1993 Lumina; A46 Wikipedia Dodge Intrepid; A47 AutoDetective 1994 Intrepid. Photos: P1 1992 Ford Taurus GL Sedan front right (CC BY-SA 4.0, MercurySable99); P2 1990 Chevrolet Lumina (public domain, IFCAR); P3 1995 Chevrolet Lumina LS (CC BY 2.0, Niels de Wit); P4 Dodge Intrepid LB 1993-1997 (CC BY 2.5, EGS).

| field | range | chosen | source |
|---|---|---|---|
| overall length | 4.877-5.123 m | 5.00 m | A42, A43, A44, A45, A46, A47 |
| wheelbase | 2.692-2.870 m | 2.78 m | A42, A43, A45, A47 |
| rear overhang / rearTip | total overhang 2.19-2.31 m; split est. | 1.26 / -1.26 m | A42-A47; split est. P1-P4 |
| front overhang / frontTip | total overhang 2.19-2.31 m; split est. | 0.96 / 3.74 m | A42-A47; split est. P1-P4 |
| width | 1.796-1.890 m | 1.83 m | A42, A43, A45, A47 |
| height | 1.361-1.430 m | 1.39 m | A42, A43, A45, A47 |
| track front / rear | 1.511-1.575 / 1.473-1.575 m | 1.54 / 1.52 m | A43, A45, A47 |
| tyres | P195/75R14 to P205/70R15 | P205/70R15 | A43, A45, A47 |
| ground clearance; sill/rocker | clearance 0.137 m published (Taurus); other two not read, est. 0.130-0.145 m; rocker est. 0.21-0.26 m | 0.137 m; 0.23 m | A43; est. P1-P4 |
| belt line height | est. 0.95-0.99 m | 0.97 m | est. P1-P4 and heights A42-A47 |
| bonnet at windscreen foot / nose | est. 0.97-1.01 / 0.79-0.85 m | 0.99 / 0.82 m | est. P1-P4 |
| boot/deck height | est. 0.98-1.04 m | 1.01 m | est. P1-P4 |
| roof height / length | height 1.361-1.430 m; length est. 1.50-1.70 m | 1.39 m / 1.60 m, s = -0.15 to 1.45 | height A42-A47; length est. P1-P4 |
| windscreen rake and s range | est. 59-65 deg | 61.9 deg, s = 1.45 (head) to 2.20 (foot) | est. P1-P4 |
| back window rake and s range | est. 62-68 deg | 64.6 deg, s = -0.95 (base) to -0.15 (head) | est. P1-P4 |
| A-pillar | base est. 2.15-2.25, top est. 1.40-1.50 | base s = 2.20, top s = 1.45 | est. P1-P4 |
| B-pillar | est. 0.38-0.48 | s = 0.42 | est. P1-P4 |
| C-pillar | top est. -0.20 to -0.10, base est. -1.00 to -0.90 | top s = -0.15, base s = -0.95 | est. P1-P4 |
| doors | 4 side doors, front hinged; est. arches r = 0.36 front, 0.34 rear | front s = 0.42 to 2.10, y = 0.23 to 1.37 (top front joins A-pillar at 1.45,1.37); rear s = -0.90 to 0.42, y = 0.23 to 1.37 (top rear corner -0.08,1.37; bottom rear -0.92,0.55; wheel arch r = 0.34) | est. P1-P4 |
| side windows | 2 per side, flush composite/rubber surround | front: (0.45,0.99), (0.60,1.36), (1.22,1.36), (1.98,0.99); rear: (-0.85,0.99), (-0.08,1.36), (0.38,1.36), (0.38,0.99) | est. P1-P4 |
| tumblehome sill / belt / roof | max half-width 0.898-0.945 m; belt-rail crest est. 0.40-0.44 m | sill 0.86, belt 0.87, roof 0.63 (max side 0.915) | width A42-A47; split est. P1-P4 |
| nose plan | rounded, tapered; corner radius est. 0.10-0.16 m | half-width 0.86, r = 0.14 m, squareness 0.84 | est. P1-P4 |
| tail plan | rounded boot corners; r est. 0.09-0.14 m | half-width 0.88, r = 0.12 m, squareness 0.86 | est. P1-P4 |
| lamps | composite flush headlamp cluster per side, clear fluted lens, amber indicator outboard; wraparound corner | each 480 x 140 mm, x = +/-0.36-0.84, y = 0.68-0.82, at s = 3.74, wrapping 30 mm; amber x = +/-0.74-0.86, y = 0.58-0.66; tail red 440 x 140 mm at x = +/-0.42-0.86, y = 0.74-0.88 | size A41; composite kind and positions est. P1-P4 |
| nearest existing body | `sedan` (4.88 x 1.84 x 1.45 m) | `sedan` | MeasuredBodies.json |
| city presets by size | v6/i6_street 4.90 x 1.85 x 1.45; i4_midsize 4.85 x 1.84 x 1.45 | v6, i6_street, i4_midsize | A73 |

Corrected 2026-12-20 while typing the outline (docs/GRAPHICS.md "Stage 6, the 1990s bodies, as built"): the back
window base moved from -0.95 to -0.75 and its head and the roof rear from -0.15 to -0.05, so the boot is 0.51 m
(the sheet's 0.31 m read as a fastback) and the back window 0.70 m at 61.5 deg (sheet 0.80 m at 64.6 deg) with roof
1.50 m. The B-pillar moved from 0.42 to 0.72 and the doors shortened to front s = 0.72 to 2.05 (1.33 m, sheet
1.68 m) and rear s = -0.45 to 0.72 (1.17 m, sheet 1.32 m), the rear door's foot stepping round the rear arch; the
side windows shortened to match (front 0.76 to 1.98, rear -0.42 to 0.68). The headlamp boxes' y moved from
0.68-0.82 to 0.67-0.81 so they sit under the nose belt, since the fittings clip a lamp top at the end belt minus
10 mm. Typed proportions: boot 0.51 m, back window 0.70 m at 61.5 deg, roof 1.50 m, bonnet 1.54 m, front door
1.33 m, rear door 1.17 m.

## 7. Front-drive “jellybean” minivan, 1990s

The 1990s one-box minivan: rounded nose, short bonnet, cab-forward windscreen, long flat roof, sliding side door, vertical tail lamps and a rounded one-box plan. Reference cars: Dodge Caravan/Grand Caravan (short- and long-wheelbase range), Ford Windstar, Mercury Villager (A48-A55); P1-P3 show the one-box profile and sliding-door window split.

Sources: A48 Wikipedia Dodge Caravan; A49 AutoDetective 1994 Dodge Caravan; A50 AutoDetective 1993 Dodge Grand Caravan; A51 Wikipedia Ford Windstar; A52 AutoDetective 1996 Ford Windstar; A53 Wikipedia Mercury Villager; A54 AutoDetective 1995 Mercury Villager; A55 AutoDetective 1996 Mercury Villager. Photos: P1 '92-'93 Dodge Caravan SWB (public domain, Bull-Doser); P2 1st Ford Windstar (public domain, IFCAR); P3 1993-1995 Mercury Villager (public domain, IFCAR).

| field | range | chosen | source |
|---|---|---|---|
| overall length | 4.524-5.110 m | 4.85 m | A48, A49, A51, A52, A53, A54 |
| wheelbase | 2.850-3.066 m | 2.92 m | A49, A52, A54 |
| rear overhang / rearTip | total overhang 1.67-2.04 m; split est. | 0.98 / -0.98 m | A49-A55; split est. P1-P3 |
| front overhang / frontTip | total overhang 1.67-2.04 m; split est. | 0.95 / 3.87 m | A49-A55; split est. P1-P3 |
| width | 1.829-1.915 m | 1.87 m | A49, A52, A54 |
| height | 1.636-1.727 m | 1.68 m | A49, A52, A54 |
| track front / rear | 1.521-1.633 / 1.577-1.610 m | 1.58 / 1.60 m | A49, A52, A54 |
| tyres | 195/75R14 to P215/70R15 | P205/70R15 | A49, A52, A54 |
| ground clearance; sill/rocker | no published clearance read; est. 0.14-0.18 m; rocker est. 0.27-0.33 m | 0.15 m; 0.30 m | est. P1-P3 |
| belt line height | est. 1.04-1.10 m | 1.08 m | est. P1-P3 and heights A49-A54 |
| bonnet at windscreen foot / nose | est. 1.08-1.15 / 0.90-0.98 m | 1.12 / 0.94 m | est. P1-P3 |
| hatch/deck sill height | est. 1.01-1.09 m | 1.05 m | est. P1-P3 |
| roof height / length | height 1.636-1.727 m; length est. 2.20-2.40 m | 1.68 m / 2.28 m, s = -0.78 to 1.50 | height A49-A54; length est. P1-P3 |
| windscreen rake and s range | est. 57-62 deg | 59.5 deg, s = 1.50 (head) to 2.45 (foot) | est. P1-P3 |
| back window rake and s range | near-upright hatch, est. 13-19 deg | 15.9 deg, s = -0.96 (base) to -0.78 (head) | est. P1-P3 |
| A-pillar | base est. 2.40-2.50, top est. 1.45-1.55 | base s = 2.45, top s = 1.50 | est. P1-P3 |
| B-pillar | est. 0.50-0.60 | s = 0.55 | est. P1-P3 |
| C / D pillar | sliding-door pillar est. -0.40 to -0.50; D (tailgate) base -0.99 to -0.93, top -0.80 to -0.76 | sliding rear pillar s = -0.45; D base s = -0.96, top -0.78 | est. P1-P3 |
| doors | 5: two front doors, two sliding side doors, one hatch | front s = 0.55 to 2.25, y = 0.32 to 1.64; sliding s = -0.45 to 0.55, y = 0.32 to 1.64; hatch s = -0.98 | est. P1-P3 |
| side windows | 3 per side | front: (0.58,1.08), (0.72,1.63), (1.42,1.63), (2.20,1.08); sliding: (-0.42,1.08), (-0.30,1.63), (0.52,1.63), (0.52,1.08); quarter: (-0.92,1.08), (-0.82,1.63), (-0.48,1.63), (-0.48,1.08) | est. P1-P3 |
| tumblehome sill / belt / roof | max half-width 0.915-0.958 m | sill 0.88, belt 0.90, roof 0.72 (max side 0.935) | width A49-A54; split est. P1-P3 |
| nose plan | very rounded one-box nose; r = 0.10-0.16 m | half-width 0.86, r = 0.14, squareness 0.82 | est. P1-P3 |
| tail plan | rounded vertical tail; r = 0.08-0.12 m | half-width 0.90, r = 0.10, squareness 0.84 | est. P1-P3 |
| lamps | composite flush swept headlamps, amber corner indicators; vertical tail lamps | front each 450 x 130 mm at x = +/-0.395-0.845, y = 0.80-0.93; indicators x = +/-0.78-0.88, y = 0.68-0.78; tail red 150 x 420 mm at x = +/-0.72-0.87, y = 0.88-1.30 | size A41; composite kind and positions est. P1-P3 |
| nearest existing body | `wagon` (4.70 x 1.80 x 1.50 m) closest in length/width; `van` (6.50 x 2.30 x 3.00 m) much larger | `wagon` for scale, no existing minivan body | MeasuredBodies.json |
| city presets by size | boxer4_street/boxer4 4.70 x 1.80 x 1.50; i4_midsize/v6/i6_street 4.85-4.90 m; no city minivan preset | boxer4_street by class; i4_midsize/v6 by length; height 1.68 m exceeds saloon/estate presets (1.45-1.55), so a minivan preset is a later step if wanted (fleet section 7) | A73; docs/VEHICLE_FLEET.md section 7 |

Corrected 2026-12-20 while typing the outline: the rear quarter window's top rear corner moved from (-0.82,1.63)
to (-0.80,1.58), because the sheet point stood above the back-window top line (1.54 m at s = -0.82). The sliding
door's foot steps round the rear arch instead of running at the sheet's y = 0.32 over it. The vertical tail lamps
are typed from the sheet (y = 0.88 to 1.30), but the fittings clip a lamp top at the end belt minus 10 mm, so they
stop near the 1.05 m hatch sill. Typed proportions: boot 0.02 m (no boot), back window 0.18 m at 15.9 deg, roof
2.28 m, bonnet 1.42 m, front door 1.70 m, sliding door 1.00 m. The minivan is listed on no preset.

## 8. Rounded compact saloon, 1990s

The 1990s rounded compact saloon: short bonnet and boot, rounded plan, flush composite headlamps, body-colour bumpers, more upright roof and compact glass than the aero mid-size. Reference cars: Ford Escort LX sedan, Saturn SL2, Honda Civic sedan (A18, A56-A60); P1-P4 show the rounded ends and window outline. P3-P4 are the Escort five-door; they are used only for the shared front/round shape, since the saloon's boot adds about 0.20-0.25 m behind the rear wheel.

Sources: A18 Wikipedia Ford Escort (North America), 1991-96 section; A56 Wikipedia Saturn S-Series; A57 AutoDetective 1994 Saturn S-Series; A58 Wikipedia Honda Civic (fifth generation); A59 AutoDetective 1994 Honda Civic; A60 Carfolio 1994 Honda Civic 1.6 LS. Photos: P1 1994 Saturn SL2 front left (CC BY-SA 4.0, MercurySable99); P2 1994 Honda Civic GLi sedan (public domain, OSX); P3 1993 Ford Escort LX 5-dr front left (CC BY-SA 3.0, Mr.choppers); P4 the same rear left (CC BY-SA 3.0, Mr.choppers).

| field | range | chosen | source |
|---|---|---|---|
| overall length | 4.340-4.478 m | 4.40 m | A18, A56, A57, A58 |
| wheelbase | 2.499-2.621 m | 2.55 m | A18, A56, A57, A58 |
| rear overhang / rearTip | total overhang 1.77-1.88 m; split est. | 0.96 / -0.96 m | A18, A56-A58; split est. P1-P4 |
| front overhang / frontTip | total overhang 1.77-1.88 m; split est. | 0.89 / 3.44 m | A18, A56-A58; split est. P1-P4 |
| width | 1.694-1.717 m | 1.70 m | A18, A56, A58 |
| height | 1.313-1.339 m | 1.33 m | A18, A56, A58 |
| track front / rear | 1.435-1.475 / 1.422-1.470 m | 1.46 / 1.45 m | A57, A59, A60 |
| tyres | 165/70R13 to 175/70R14 | 175/70R14 | A57, A59, A60 |
| ground clearance; sill/rocker | no published clearance read; est. 0.130-0.150 m; rocker est. 0.20-0.24 m | 0.135 m; 0.22 m | est. P1-P4 |
| belt line height | est. 0.91-0.95 m | 0.93 m | est. P1-P4 and heights A18, A56-A58 |
| bonnet at windscreen foot / nose | est. 0.93-0.97 / 0.78-0.83 m | 0.95 / 0.80 m | est. P1-P4 |
| boot/deck height | est. 0.91-0.96 m | 0.94 m | est. P1-P4 |
| roof height / length | height 1.313-1.339 m; length est. 1.42-1.62 m | 1.33 m / 1.52 m, s = -0.12 to 1.40 | height A18, A56-A58; length est. P1-P4 |
| windscreen rake and s range | est. 60-65 deg | 62.2 deg, s = 1.40 (head) to 2.12 (foot) | est. P1-P4 |
| back window rake and s range | est. 60-65 deg | 62.2 deg, s = -0.86 (base) to -0.12 (head) | est. P1-P4 |
| A-pillar | base est. 2.08-2.16, top est. 1.36-1.44 | base s = 2.12, top s = 1.40 | est. P1-P4 |
| B-pillar | est. 0.30-0.40 | s = 0.35 | est. P1-P4 |
| C-pillar | top est. -0.16 to -0.08, base est. -0.90 to -0.82 | top s = -0.12, base s = -0.86 | est. P1-P4 |
| doors | 4 side doors, front hinged; est. arches r = 0.32 front, 0.30 rear | front s = 0.35 to 2.05, y = 0.22 to 1.31; rear s = -0.82 to 0.35, y = 0.22 to 1.31 (top rear -0.06, bottom rear -0.84, y = 0.54) | est. P1-P4 |
| side windows | 2 per side | front: (0.38,0.95), (0.54,1.30), (1.18,1.30), (1.92,0.95); rear: (-0.78,0.95), (-0.06,1.30), (0.32,1.30), (0.32,0.95) | est. P1-P4 |
| tumblehome sill / belt / roof | max half-width 0.847-0.859 m | sill 0.80, belt 0.82, roof 0.60 (max side 0.85) | width A18, A56-A58; split est. P1-P4 |
| nose plan | rounded compact; r = 0.10-0.14 m | half-width 0.79, r = 0.12, squareness 0.86 | est. P1-P4 |
| tail plan | rounded boot; r = 0.08-0.12 m | half-width 0.81, r = 0.10, squareness 0.88 | est. P1-P4 |
| lamps | composite flush headlamps, rounded-rectangular; amber bumper indicators; wide red tail lamps | front each 300 x 120 mm at x = +/-0.40-0.70, y = 0.66-0.78; amber x = +/-0.68-0.82, y = 0.52-0.60; tail red 280 x 120 mm at x = +/-0.52-0.80, y = 0.68-0.80 | size A41; composite kind and positions est. P1-P4 |
| nearest existing body | `sedan` (4.88 x 1.84 x 1.45 m) in form; `hatchback` (4.25 x 1.78 x 1.45 m) closest in length | `sedan` by form; `hatchback` by length | MeasuredBodies.json |
| city presets by size | i4_economy 4.10 x 1.75 x 1.45; i4_sport_street 4.25 x 1.80 x 1.45; i4_turbo 4.30 x 1.80 x 1.45; i4_compact 4.60 x 1.75 x 1.45 | i4_turbo or i4_sport_street by length; i4_compact by width; all are 0.12 m taller than this body | A73 |

Corrected 2026-12-20 while typing the outline: the back window base moved from -0.86 to -0.56 with its head still
-0.12 (C-pillar base -0.56), so the boot is 0.40 m (the sheet's 0.10 m read as a hatchback's) and the back window
0.44 m at 48.4 deg (sheet 62.2 deg), more upright than the aero saloon. The B-pillar moved from 0.35 to 0.78 and
the doors shortened to front s = 0.78 to 2.05 (1.27 m, sheet 1.70 m) and rear s = -0.38 to 0.78 (1.16 m, sheet
1.17 m), the rear door trailing edge moving from -0.82 to -0.38 and its foot stepping round the rear arch; the
side windows shortened to match (front 0.82 to 1.90, rear -0.34 to 0.74). Typed proportions: boot 0.40 m, back
window 0.44 m at 48.4 deg, roof 1.52 m, bonnet 1.32 m, front door 1.27 m, rear door 1.16 m.

## 9. Sports coupe with pop-up headlamps, 1990s

The 1990s pop-up-lamp sports coupe: low wedge, short deck or fastback, long door, raked windscreen, concealed rectangular lamps under flush bonnet covers, wide tyres and a low belt. Reference cars: Mazda RX-7 FD, Chevrolet Corvette C4, Toyota MR2 SW20 (A61-A66); P1-P6 show the low roof, fast glass and lamp-cover proportion. The RX-7 FD is used for the coupe profile, the C4 for the long-bonnet/low-roof proportion and the MR2 for the shorter mid-engine wheelbase, so the chosen car borrows no single one's combination.

Sources: A61 Wikipedia Mazda RX-7; A62 Carfolio 1993 Mazda RX-7; A63 Wikipedia Chevrolet Corvette (C4); A64 AutoDetective 1991 Corvette; A65 Wikipedia Toyota MR2; A66 Carfolio 1993 Toyota MR2 Turbo. Photos: P1 FD Mazda RX-7 (CC BY 2.0, Aaron Lai); P2 1984 Chevrolet Corvette C4 Coupe 5.8 front (CC BY-SA 4.0, Vauxford); P3 1995 Chevrolet Corvette (CC BY 2.0, Greg Gjerdingen); P4 1992 Toyota MR2 GT 2.0 side (CC BY-SA 4.0, Vauxford); P5 1989-1991 Toyota MR2 (SW20) G-Limited coupe (CC BY 2.0, FotoSleuth); P6 Toyota MR2 W2 1992 (CC BY-SA 3.0, Benjamin Schikora).

| field | range | chosen | source |
|---|---|---|---|
| overall length | 4.140-4.536 m | 4.35 m | A61, A62, A63, A64, A65, A66 |
| wheelbase | 2.400-2.446 m | 2.43 m | A62, A64, A65, A66 |
| rear overhang / rearTip | total overhang 1.74-2.09 m; split est. | 1.00 / -1.00 m | A62-A66; split est. P1-P6 |
| front overhang / frontTip | total overhang 1.74-2.09 m; split est. | 0.92 / 3.35 m | A62-A66; split est. P1-P6 |
| width | 1.695-1.803 m | 1.76 m | A61, A62, A63, A65, A66 |
| height | 1.186-1.240 m | 1.22 m | A61-A66 |
| track front / rear | 1.461-1.514 / 1.450-1.534 m | 1.50 / 1.50 m | A62, A64, A66 |
| tyres | 205/50R15 to 275/40ZR17 | P225/50R16 | A62, A64, A66 |
| ground clearance; sill/rocker | 0.135 m published (MR2); RX-7/C4 not read, est. 0.115-0.140 m; rocker est. 0.18-0.23 m | 0.135 m; 0.20 m | A66; rocker est. P1-P6 |
| belt line height | est. 0.87-0.92 m | 0.89 m | est. P1-P6 and heights A61-A66 |
| bonnet at windscreen foot / nose | est. 0.88-0.95 / 0.64-0.72 m | 0.92 / 0.68 m | est. P1-P6 |
| boot/deck height | est. 0.86-0.94 m | 0.90 m | est. P1-P6 |
| roof height / length | height 1.186-1.240 m; length est. 1.10-1.30 m | 1.22 m / 1.20 m, s = -0.15 to 1.05 | height A61-A66; length est. P1-P6 |
| windscreen rake and s range | est. 67-72 deg | 69.0 deg, s = 1.05 (head) to 1.83 (foot) | est. P1-P6 |
| back window rake and s range | est. 63-68 deg | 65.4 deg, s = -0.85 (base) to -0.15 (head) | est. P1-P6 |
| A / B / C pillars | A base 1.83, top 1.05; B (door rear) est. -0.10 to 0.00; C top -0.15, base -0.85 | A: 1.83 to 1.05; B: -0.05; C: -0.15 to -0.85 | est. P1-P6 |
| doors | 2 long doors, one per side; est. arches r = 0.34 front, 0.34 rear | door s = -0.05 to 1.80, y = 0.20 to 1.18 (top front 1.05,1.18; bottom front 1.80, y = 0.20) | est. P1-P6 |
| side window | one per side, no separate quarter | (-0.02,0.90), (0.10,1.17), (1.00,1.17), (1.73,0.90) | est. P1-P6 |
| tumblehome sill / belt / roof | max half-width 0.847-0.902 m | sill 0.82, belt 0.84, roof 0.60 (max side 0.88) | width A61-A66; split est. P1-P6 |
| nose plan | low rounded wedge, tapered; r = 0.12-0.16 m | half-width 0.80, r = 0.14, squareness 0.80 | est. P1-P6 |
| tail plan | rounded, wide tail; r = 0.10-0.14 m | half-width 0.85, r = 0.12, squareness 0.84 | est. P1-P6 |
| pop-up lamps | two 165 x 100 mm rectangular sealed-beam units under flush bonnet covers; raised at speed or when lit | raised each side centre x = +/-0.52, lamp 165 x 100 mm, y = 0.78-0.88, s = 2.90-3.20; cover flush in bonnet at s = 2.85-3.15, x = +/-0.38-0.68, y follows bonnet (about 0.74-0.80); rise 0.10 m and tilt forward 15 deg when open | size A41; placement and motion est. P1-P6 |
| other lamps | amber front indicators in bumper; red tail lamps | amber x = +/-0.72-0.84, y = 0.52-0.60; tail red 320 x 130 mm at x = +/-0.48-0.80, y = 0.76-0.89 | size A41; positions est. P1-P6 |
| nearest existing body | `coupe` (4.90 x 1.90 x 1.35 m) by layout; `supercar` (4.60 x 2.00 x 1.20 m) by height/length; imported `sports_coupe` uses `coupe` | `coupe`; note `supercar` proximity | MeasuredBodies.json |
| city presets by size | i4_sport_street 4.25 x 1.80 x 1.45; i4_turbo 4.30 x 1.80 x 1.45; v8_mild 4.90 x 1.90 x 1.35 | i4_sport_street or i4_turbo by length/width; v8_mild by class/height; no city sports-coupe preset | A73 |

Corrected 2026-12-20 while typing the outline: the sheet's single door s = -0.05 to 1.80 (1.85 m) and side window
s = -0.02 to 1.73 (1.75 m) read as a limousine-long door. The door trailing edge is 0.25 with its foot stepping
round the rear arch, making the door 0.25 to 1.80 (1.55 m) and the B-pillar 0.25, and the side window runs 0.29 to
1.73 with its top rear corner at 0.41. The pop-up lamps are typed as the hidden 165 x 100 mm lamps at x = +/-0.52,
y = 0.78-0.88, s = 3.05 (the sheet's raised range 2.90-3.20, its centre); the closed cover is the body-colour
bonnet and no separate cover box is drawn. The fittings cannot yet cut a cover opening or draw the cover's rise and
15 deg tilt. Typed proportions: boot/deck 0.15 m (fastback), back window 0.70 m at 65.4 deg, roof 1.20 m, bonnet
1.52 m, door 1.55 m.

## 10. Rounded full-size pickup, 1990s

The 1990s rounded American half-ton: smoother body sides, rounded cab corners, flush composite headlamps, integrated bumpers and a taller, wider cab and bed than the 1980s square body. Reference cars: 1997 Ford F-150 tenth generation, 1995 Chevrolet C/K 1500, 1995 Dodge Ram 1500 (A67-A72); P2-P4 show the rounded cab and bed sides. P1 is a 1992-96 ninth-generation F-150 (it was the downloaded file, not a 1997 truck) and is used only for the cab/bed relationship, not for tenth-generation dimensions.

Sources: A67 Wikipedia Ford F-Series (tenth generation); A68 AutoDetective 1997 F-150; A69 Wikipedia Chevrolet C/K (fourth generation); A70 AutoDetective 1995 C/K 1500; A71 AutoDetective 1995 Dodge Ram 1500; A72 AutoDetective 1995 Dodge Ram 2500 (same cab and 8-ft bed as 1500 LD). Photos: P1 Ford F-150 -- 09-07-2009 (public domain, IFCAR; 1992-96 truck, shape only); P2 '94-'96 Chevrolet C-K Regular Cab (public domain, Bull-Doser); P3 1995 Dodge Ram 1500 in Emerald Green Metallic front left (CC BY-SA 4.0, Elise240SX); P4 1995 Dodge Ram 1500 front left 06-11-2021 (CC BY-SA 4.0, SsmIntrigue).

| field | range | chosen | source |
|---|---|---|---|
| overall length | 5.413-5.692 m | 5.55 m | A67, A69, A71, A72 |
| wheelbase | 3.340-3.526 m | 3.45 m | A67, A69, A72 |
| rear overhang / rearTip | total overhang 2.07-2.27 m; split est. | 1.22 / -1.22 m | A67-A72; split est. P1-P4 |
| front overhang / frontTip | total overhang 2.07-2.27 m; split est. | 0.88 / 4.33 m | A67-A72; split est. P1-P4 |
| width | 1.951-2.019 m | 1.98 m | A67, A69, A71, A72 |
| height | 1.831-1.859 m | 1.85 m | A67, A69, A71, A72 |
| track front / rear | 1.616-1.742 / 1.616-1.727 m (F-150 tenth-gen figure not listed in A68, est. inside range) | 1.66 / 1.65 m | A70, A72; est. A67-A68 |
| tyres | 225/75R16 to 235/75R15 | P235/75R15 | A68, A70, A72 |
| ground clearance; sill/rocker | clearance 0.185 m published for 1997 F-150 short bed; C/K/Ram not read, est. 0.18-0.20 m; rocker est. 0.49-0.56 m | 0.185 m; 0.52 m | A68; rocker est. P1-P4 |
| bed rail / cab belt height | bed rail est. 1.23-1.31 m; cab belt est. 1.25-1.31 m | 1.27 m bed rail; 1.28 m cab belt | est. P1-P4 |
| bonnet at windscreen foot / nose | est. 1.26-1.34 / 1.06-1.14 m | 1.30 / 1.10 m | est. P1-P4 |
| bed floor / deck height | bed floor est. 0.83-0.91 m; top of tailgate = bed rail | 0.87 m floor; 1.27 m rail | est. P1-P4 |
| roof height / length | height 1.831-1.859 m; roof est. 1.08-1.22 m long | 1.85 m / 1.15 m, s = 1.30 to 2.45 | height A67-A72; length est. P1-P4 |
| windscreen rake and s range | est. 48-52 deg | 49.8 deg, s = 2.45 (head) to 3.10 (foot) | est. P1-P4 |
| back window rake and s range | near-vertical, est. 6-12 deg | 9.1 deg, s = 1.22 (base) to 1.30 (head) | est. P1-P4 |
| A / B / C pillars | A base 3.10, top 2.45; B (cab rear) est. 1.30-1.36; no C-pillar (regular cab) | A: 3.10 to 2.45; B: 1.32; cab rear window frame s = 1.22-1.30 | est. P1-P4 |
| doors | 2 doors, one per side; est. arches r = 0.44 front, 0.42 rear | door s = 1.32 to 2.80, y = 0.54 to 1.81 (top front 2.45,1.81; bottom front 2.80, y = 0.54) | est. P1-P4 |
| side window | one per side | (1.40,1.30), (1.40,1.76), (2.28,1.76), (2.66,1.30) | est. P1-P4 |
| tumblehome sill / belt / roof | max half-width 0.976-1.010 m | sill 0.94, belt 0.965, roof 0.78 (max side 0.99) | width A67-A72; split est. P1-P4 |
| bed | 8-ft long bed, 2.44 m; floor 0.87 m; inside half-width est. 0.80 m | bed s = -1.22 to 1.22 (2.44 m); inner half-width 0.80; walls 0.04 thick; tailgate 0.04 thick | est. P1-P4; body length A67-A72 |
| nose / tail plan | rounded corners; r = 0.08-0.15 m | nose half 0.94, r = 0.12; tail half 0.96, r = 0.08; squareness 0.92 / 0.94 | est. P1-P4 |
| lamps | composite flush swept headlamps per side; amber indicators; vertical red tail lamps | front each 400 x 160 mm at x = +/-0.42-0.82, y = 1.00-1.16; indicators x = +/-0.68-0.88, y = 0.90-0.98; tail red 150 x 350 mm at x = +/-0.80-0.95, y = 0.90-1.25 | size A41; composite kind and positions est. P1-P4 |
| nearest existing body | `pickup` (5.89 x 2.00 x 1.95 m, crew cab short bed) | `pickup` | MeasuredBodies.json |
| city presets by size | pickup_v8_flowmaster 5.80 x 2.00 x 1.90; cummins_compound 5.90 x 2.00 x 1.95; duramax_compound 6.00 x 2.00 x 2.00; (non-city Pickup 5.30 x 1.90 x 1.80) | pickup_v8_flowmaster (closest city preset); non-city Pickup by length | A73 |

Corrected 2026-12-20 while typing the outline: the nose bonnet height moved from 1.10 to 1.17 m so the 400 x 160 mm
flush composite headlamps (y = 1.00-1.16) sit whole under the hood edge, because the fittings clip a lamp top at
the end belt minus 10 mm (1.17 - 0.01 = 1.16). The tailgate top and bed rail are 1.27 m so the 150 x 350 mm tail
lamps (y = 0.90-1.25) fit whole. Typed proportions: bed/deck 2.44 m, back window 0.08 m at 7.9 deg from the typed
curves (the sheet's 9.1 deg estimate), roof 1.15 m, bonnet 1.23 m, door 1.48 m.

Preset sizes used above, read from `VehicleProfile.Presets` (A73): `i4_economy` 4.10 x 1.75 x 1.45; `i4_compact` 4.60 x 1.75 x 1.45; `v6` and `i6_street` 4.90 x 1.85 x 1.45; `i4_sport_street` 4.25 x 1.80 x 1.45; `i4_turbo` 4.30 x 1.80 x 1.45; `i4_midsize` 4.85 x 1.84 x 1.45; `boxer4_street`/`boxer4` 4.70 x 1.80 x 1.50; `v8_mild` 4.90 x 1.90 x 1.35; `police_interceptor` 5.10 x 2.00 x 1.55; `pickup_v8_flowmaster` 5.80 x 2.00 x 1.90; `cummins_compound` 5.90 x 2.00 x 1.95; `duramax_compound` 6.00 x 2.00 x 2.00. Non-city presets mentioned for comparison: `Pickup` 5.30 x 1.90 x 1.80; `police_v8` (speedway). Existing body sizes used for the nearest-body column are from `OpenFPS.Graphics/MeasuredBodies.json` (read only): `sedan` 4.88 x 1.84 x 1.45; `wagon` 4.70 x 1.80 x 1.50; `hatchback` 4.25 x 1.78 x 1.45; `coupe` 4.90 x 1.90 x 1.35; `supercar` 4.60 x 2.00 x 1.20; `pickup` 5.89 x 2.00 x 1.95; `saloon2011` 5.38 x 1.99 x 1.48; `van` 6.50 x 2.30 x 3.00.

## Part B: the makes checked

Searches covered Wikipedia's car-brand, defunct-manufacturer and coachbuilder articles and general Web searches (car, truck, motorcycle and coachbuilder terms), plus the sites linked below; the trademark registers could not be queried without JavaScript or login (see Sources and what could not be read). A conflict does not remove Cody's name; the suggested alternative is in the same spirit and is Cody's to accept or refuse. The table's verdict uses "clear" where no real vehicle maker or well-known vehicle product line of that name was found, and "conflict" where one was.

| make | verdict | finding | link |
|---|---|---|---|
| Open Motors | conflict | Open Motors (formerly OSVehicle), a Y Combinator-backed EV-platform company (Winter 2016 batch, YC status "Inactive"), headquarters Silicon Valley with Italian/Turin connections; builds the TABBY EVO open modular EV platform and the EDIT white-label EV. A real vehicle-platform maker/designer, so the group name is not clear. Suggested close alternative: **Openmark Motors**. | https://www.ycombinator.com/companies/open-motors ; https://www.openmotors.co/company/ ; https://www.openmotors.co/evplatform/ |
| Hartwell | conflict | George Hartwell Ltd of Bournemouth, UK, Rootes/Sunbeam-Talbot dealer and tuner: built the Hartwell Coupe (a two-seat roadster conversion of the Sunbeam-Talbot 90 drophead, c. 1952-53) whose idea led to the Sunbeam Alpine; later Chairman of Harrington; the family dealership is still described as long-established. Bellhouse Hartwell was also a coachbuilder/bus-body maker. Suggested close alternative: **Hartlow**. | https://www.imps4ever.info/tech/tuners_builders/hartwell_history.html ; https://www.hemmings.com/stories/uphill-climber-1955-sunbeam-alpine-sports-mk-iii/ |
| Larkspur | clear | No car, truck, motorcycle or coachbuilder maker, and no well-known vehicle product line, found of that name; Larkspur, California, a Kaiser-Frazer/Toyota dealer and a transit/racing-team name were the only hits. | — |
| Brightwater | clear | No vehicle maker or product line found. Adjacent non-maker uses: Brightwater Technologies (UK tyre-pressure monitoring, founded 1999), Brightwater Engineering (NZ industrial/forestry machinery), Brightwater Community Shuttle (Toronto transit operator). | — |
| Ironhawk | clear | No vehicle maker or product line found. Adjacent non-maker uses: Ironhawk Car Company (modern classic muscle-car dealer, not a maker), Ironhawk Industrial (snowplow blades/defense equipment), an Ironhawk software/defense brand. | — |
| Vandal | conflict | Vandal Cars Inc. (Detroit/Pontiac/Troy, Michigan, c. 2019) built the Vandal One, a single-seat carbon-monocoque track car with a Honda Civic Type R K20C1 engine, 555-565 kg dry, from $119,700; a real low-volume car maker. Suggested close alternative: **Vandrel**. | https://www.autoblog.com/news/vandal-one-track-car-civic-type-r-engine ; https://www.roadandtrack.com/new-cars/future-cars/a26470385/the-american-made-vandal-one-r-packs-560-horsepower/ ; https://www.secret-classics.com/en/vandal-one-2/ |
| Stormcrow | clear | No road-vehicle maker or vehicle product line found. Uses found: Stormcrow Overland (overlanding gear/exhibitor), Stormcrow virtual vehicles in Second Life, "Stormcrow" as a BAE Systems countermeasure name and in Tolkien/BattleTech fiction; none makes road vehicles. | — |
| Ashcombe | clear | No vehicle maker found. Uses found: a village/parish and Baron Ashcombe/title in England, The Ashcombe School, and Helderburg's "Ashcomb" (one word different spelling) Defender commission; none is a maker. | — |
| Kingsmere | clear | No vehicle maker or product line found. Kingsmere Cars (taxi/private hire) and Kingsmere Bikes (motorcycle repair) in Bicester, UK, are service businesses, not makers; other hits are lakes/places. | — |
| Whitlock | conflict | Whitlock of London, coachbuilder from 1778, entered cars in 1903 with the Whitlock Century; the Whitlock Automobile Company marketed Whitlock-Aster cars (1904-06, Aster chassis), and the firm continued with commercial/bus/coach bodies until 1991. Suggested close alternative: **Whitlocke**. | https://en.wikipedia.org/wiki/Whitlock_(manufacturing) ; https://en.wikipedia.org/wiki/Ateliers_de_Construction_Mecanique_l%27Aster |
| Anvil | conflict | Anvil Motociclette (Milan/Emilia, Italy, founded 2012) is a custom motorcycle builder and design studio; Anvil Motorcycles (UK) and Anvil Auto (US parts) also use the name. Suggested close alternative: **Anvildale**. | https://www.anvilmotociclette.com/ ; https://www.indianmotorcycle.media/anvilxindian-a-qa-with-san-marco-and-phonz-122354/ |
| Bulwark | clear | No car, truck, motorcycle or coachbuilder maker found. Other uses: Bulwark Lubricants (automotive oils) and HMS Bulwark; neither makes vehicles. | — |
| Ridgeback | conflict | Ridgeback is a British bicycle brand (road, urban, utility, youth, mountain; distributed by Sportline UK); Ridgeback Service Bodies (Mordialloc, Victoria, Australia) has made aluminium ute/truck service bodies since 1996; Ridgeback is also a Cougar-derived armoured vehicle variant in British service (see Ocelot/Foxhound). Suggested close alternative: **Ridgemoor**. | https://en.wikipedia.org/wiki/Ridgeback_(brand) ; https://www.ridgebackbodies.com.au/ ; https://en.wikipedia.org/wiki/Ocelot_(vehicle) |
| Kazeno | conflict | "Kazeno Ranger" (風のレンジャー, "Ranger of the Wind") is the common Japanese nickname for the third-generation Hino Ranger medium/heavy truck (1980-89, Hino Motors, Japan); English Wikipedia calls the early third-generation truck "Wind Ranger" and the facelift "Ranger +5"/"ONE UP Ranger +5". Kazeno Racing (Indonesian exhaust brand, est. 1998) also uses the name. A well-known vehicle line name despite not being an official make. Suggested close alternative: **Kazemori**. | https://ja.wikipedia.org/wiki/日野・レンジャー ; https://en.wikipedia.org/wiki/Hino_Ranger |
| Hoshida | clear | No vehicle maker found. Hoshida Kotsu Co., Ltd. (Osaka taxi/transport) and Hoshida Shoun (Ibaraki trucking/logistics) are transport operators, not makers; also a station/place name and artist surname. | — |
| Aozora | clear | No vehicle maker found. AOZORA COMPANY (Niigata used-car dealer/rental/loan business) is a retailer, not a manufacturer; "aozora" is the common Japanese word for blue sky. | — |
| Lindholm | clear | No vehicle maker found. Lindholm Biler (Danish used-car dealer since 1976) and Swedish dealers are retailers; remaining hits are people/places. | — |
| Valtora | clear | No vehicle maker found; a South African aftermarket brand (body kits/accessories, mainly for Jetour vehicles) uses the name, plus aviation/clothing uses. Aftermarket/trademark-adjacent, but not a vehicle maker. Suggested close alternative if wanted: **Valtora** needs no change for maker conflict, or **Valtorra** if the aftermarket mark is a worry. | https://valtoraauto.com/ |

## Sources

Part A references:
- A1: Wikipedia, *Ford LTD Crown Victoria* — https://en.wikipedia.org/wiki/Ford_LTD_Crown_Victoria
- A2: Wikipedia, *Chevrolet Caprice* — https://en.wikipedia.org/wiki/Chevrolet_Caprice
- A3: Carfolio, 1985 Chevrolet Caprice — https://www.carfolio.com/chevrolet-caprice-85448
- A4: Caprice Classic 1985 statistics — https://www.capriceclassic.com/onamarie.geo/chevy1985.html
- A5: UltimateSpecs, 1985 Chevrolet Caprice 3 Sedan 5.0 V8 — https://www.ultimatespecs.com/car-specs/Chevrolet/144063/Chevrolet-Caprice-3-Sedan-1985-50-V8-165HP-Automatic-4-speed.html
- A6: Wikipedia, *Oldsmobile Cutlass Supreme* — https://en.wikipedia.org/wiki/Oldsmobile_Cutlass_Supreme
- A7: iSeeCars, 1985 Oldsmobile Cutlass Supreme dimensions — https://www.iseecars.com/car/1985-oldsmobile-cutlass_supreme-dimensions
- A8: TireBros24, 1985 Oldsmobile Cutlass Supreme tire sizes — https://www.tirebros24.com/vehicles/oldsmobile/cutlass-supreme/1985
- A9: Carfolio, 1985 Chevrolet Monte Carlo SS (G-body track/clearance reference) — https://www.carfolio.com/chevrolet-monte-carlo-ss-102740
- A10: Wikipedia, *Buick Regal* — https://en.wikipedia.org/wiki/Buick_Regal
- A11: Carfolio, 1987 Buick Regal Grand National — https://www.carfolio.com/buick-regal-grand-national-100639
- A12: Carfolio, 1988 Ford LTD Crown Victoria — https://www.carfolio.com/ford-ltd-crown-victoria-717354
- A13: AutoDetective, 1991 Ford LTD Crown Victoria — https://www.autodetective.com/directory/1991/ford/ltd-crown-victoria/
- A14: Wikipedia, *Dodge Diplomat* — https://en.wikipedia.org/wiki/Dodge_Diplomat
- A15: AutoDetective, 1988 Dodge Diplomat — https://www.autodetective.com/directory/1988/dodge/diplomat/
- A16: Wikipedia, *Volkswagen Golf Mk2* — https://en.wikipedia.org/wiki/Volkswagen_Golf_Mk2
- A17: Carfolio, 1985 Volkswagen Golf GTi — https://www.carfolio.com/volkswagen-golf-gti-39534
- A18: Wikipedia, *Ford Escort (North America)* — https://en.wikipedia.org/wiki/Ford_Escort_(North_America)
- A19: AutoDetective, 1988 Ford Escort — https://www.autodetective.com/directory/1988/ford/escort/
- A20: TireBros24, 1985 Ford Escort tire sizes — https://www.tirebros24.com/vehicles/ford/escort/1985
- A21: Wikipedia, *Honda Civic (third generation)* — https://en.wikipedia.org/wiki/Honda_Civic_(third_generation)
- A22: AutoCentrum, 1986-87 Honda Civic 1.5 GTi hatchback — https://www.autocentrum.pl/dane-techniczne/honda/civic/iii/hatchback/silnik-benzynowy-1.5-gti-90km-1986-1987/
- A23: CarsGuide, 1986 Honda Civic dimensions — https://www.carsguide.com.au/honda/civic/car-dimensions/1986
- A24: Wikipedia, *Ford Taurus (first generation)* — https://en.wikipedia.org/wiki/Ford_Taurus_(first_generation)
- A25: Carfolio, 1988 Ford Taurus LX Wagon — https://www.carfolio.com/ford-taurus-lx-wagon-717299
- A26: Wikipedia, *Chevrolet Celebrity* — https://en.wikipedia.org/wiki/Chevrolet_Celebrity
- A27: Carfolio, 1984 Chevrolet Celebrity — https://www.carfolio.com/chevrolet-celebrity-647229
- A28: Carfolio, 1988 Oldsmobile Cutlass Ciera Cruiser Wagon — https://www.carfolio.com/oldsmobile-cutlass-ciera-cruiser-wagon-580580
- A29: Wikipedia, *Oldsmobile Cutlass Ciera* — https://en.wikipedia.org/wiki/Oldsmobile_Cutlass_Ciera
- A30: Wikipedia, *Chevrolet C/K (third generation)* — https://en.wikipedia.org/wiki/Chevrolet_C/K_(third_generation)
- A31: CarWhere, 1985 Chevrolet C10 — https://www.carwhere.com/specs/chevrolet/c10-pickup/1985
- A32: iSeeCars, 1985 Chevrolet C/K 10 Series dimensions — https://www.iseecars.com/car/1985-chevrolet-c/k_10_series-dimensions
- A33: Wikipedia, *Ford F-Series (seventh generation)* — https://en.wikipedia.org/wiki/Ford_F-Series_(seventh_generation)
- A34: CarWhere, 1985 Ford F150 — https://www.carwhere.com/specs/ford/f150-pickup/1985
- A35: 1985 Ford F-Series pickup brochure (scanned PDF; own OCR in evidence) — https://xr793.com/wp-content/uploads/2020/05/1985-Ford-F-Series-Pickup-Rev.pdf
- A36: Wikipedia, *Ram pickup* — https://en.wikipedia.org/wiki/Ram_pickup
- A37: Carweek, 1985 Dodge Ram 150 trims — https://www.carweek.com/research/dodge/ram-150/1985/compare
- A38: AutoDetective, 1991 Dodge D150 — https://www.autodetective.com/directory/1991/dodge/d150/
- A39: AutoDetective, 1988 Dodge D150 — https://www.autodetective.com/directory/1988/dodge/d150/
- A40: `docs/GRAPHICS.md`, section 7.4 stage 6 step 6 (light bar 1.2 m, red/blue, 1.5 Hz alternating flashes; SAE J595)
- A41: `docs/VEHICLE_SOURCES.md` Part B (era features, lamp types/sizes and trim)
- A42: Wikipedia, *Ford Taurus (second generation)* — https://en.wikipedia.org/wiki/Ford_Taurus_(second_generation)
- A43: Carfolio, 1994 Ford Taurus GL — https://www.carfolio.com/ford-taurus-gl-775698
- A44: Wikipedia, *Chevrolet Lumina* — https://en.wikipedia.org/wiki/Chevrolet_Lumina
- A45: AutoDetective, 1993 Chevrolet Lumina — https://www.autodetective.com/directory/1993/chevrolet/lumina/
- A46: Wikipedia, *Dodge Intrepid* — https://en.wikipedia.org/wiki/Dodge_Intrepid
- A47: AutoDetective, 1994 Dodge Intrepid — https://www.autodetective.com/directory/1994/dodge/intrepid/
- A48: Wikipedia, *Dodge Caravan* — https://en.wikipedia.org/wiki/Dodge_Caravan
- A49: AutoDetective, 1994 Dodge Caravan — https://www.autodetective.com/directory/1994/dodge/caravan/
- A50: AutoDetective, 1993 Dodge Grand Caravan — https://www.autodetective.com/directory/1993/dodge/grand-caravan/
- A51: Wikipedia, *Ford Windstar* — https://en.wikipedia.org/wiki/Ford_Windstar
- A52: AutoDetective, 1996 Ford Windstar — https://www.autodetective.com/directory/1996/ford/windstar/
- A53: Wikipedia, *Mercury Villager* — https://en.wikipedia.org/wiki/Mercury_Villager
- A54: AutoDetective, 1995 Mercury Villager — https://www.autodetective.com/directory/1995/mercury/villager/
- A55: AutoDetective, 1996 Mercury Villager — https://www.autodetective.com/directory/1996/mercury/villager/
- A56: Wikipedia, *Saturn S-Series* — https://en.wikipedia.org/wiki/Saturn_S-Series
- A57: AutoDetective, 1994 Saturn S-Series — https://www.autodetective.com/directory/1994/saturn/s-series/
- A58: Wikipedia, *Honda Civic (fifth generation)* — https://en.wikipedia.org/wiki/Honda_Civic_(fifth_generation)
- A59: AutoDetective, 1994 Honda Civic — https://www.autodetective.com/directory/1994/honda/civic/
- A60: Carfolio, 1994 Honda Civic 1.6 LS — https://www.carfolio.com/honda-civic-1.6-ls-22737
- A61: Wikipedia, *Mazda RX-7* — https://en.wikipedia.org/wiki/Mazda_RX-7
- A62: Carfolio, 1993 Mazda RX-7 — https://www.carfolio.com/mazda-rx-7-94039
- A63: Wikipedia, *Chevrolet Corvette (C4)* — https://en.wikipedia.org/wiki/Chevrolet_Corvette_(C4)
- A64: AutoDetective, 1991 Chevrolet Corvette — https://www.autodetective.com/directory/1991/chevrolet/corvette/
- A65: Wikipedia, *Toyota MR2* — https://en.wikipedia.org/wiki/Toyota_MR2
- A66: Carfolio, 1993 Toyota MR2 Turbo — https://www.carfolio.com/toyota-mr2-turbo-102146
- A67: Wikipedia, *Ford F-Series (tenth generation)* — https://en.wikipedia.org/wiki/Ford_F-Series_(tenth_generation)
- A68: AutoDetective, 1997 Ford F-150 — https://www.autodetective.com/directory/1997/ford/f-150/
- A69: Wikipedia, *Chevrolet C/K (fourth generation)* — https://en.wikipedia.org/wiki/Chevrolet_C/K_(fourth_generation)
- A70: AutoDetective, 1995 Chevrolet C/K 1500 — https://www.autodetective.com/directory/1995/chevrolet/ck-1500/
- A71: AutoDetective, 1995 Dodge Ram 1500 — https://www.autodetective.com/directory/1995/dodge/ram-1500/
- A72: AutoDetective, 1995 Dodge Ram 2500 — https://www.autodetective.com/directory/1995/dodge/ram-2500/
- A73: `OpenFPS.Sound/Vehicles.cs` (`VehicleProfile.Presets`, read only), `OpenFPS.Models/VehicleSpec.cs`, `tools/gen_city.py` (`CITY_CW` and `CITY_CCW`), `OpenFPS.Graphics/MeasuredBodies.json` (read only), `docs/VEHICLE_FLEET.md` sections 3, 4, 7 and 8

Photographs used for proportion estimates (all on Wikimedia Commons; nothing copied into the repository; titles, artists and licences as recorded from the Commons API):
- P1-P6 of section 1: *1985 Oldsmobile Cutlass Supreme Brougham coupe, front right, 08-25-2024.jpg* and *rear right, 08-25-2024.jpg* (CC BY-SA 4.0, MercurySable99); *1985 Oldsmobile Cutlass Supreme sedan in Dark Chestnut Metallic, front left, 1-11-2021.jpg* (CC0, BlueCrabRedCrab); *1986 Caprice Classic Sedan.jpg* (CC BY-SA 4.0, Urbansuburban86); *Chevrolet Caprice Classic 1985.jpg* (public domain, Razor83); *1985 Ford LTD Crown Victoria 2-door sedan, front left.jpg* (CC BY-SA 4.0, Accord14).
- P1-P5 of section 2: *85-86 Golf 2.jpg* (public domain, Taxiguy57); *1987 Volkswagen Golf (8789147884).jpg* (CC BY 2.0, Niels de Wit); *88-90 Ford Escort LX 5-door.jpg* (public domain, IFCAR); *1985 1986 Honda Civic (52257002942).jpg* and *1985 Honda Civic 1.3 Luxe.jpg* (CC BY 2.0, Rutger van der Maar).
- P1-P5 of section 3: *Oldsmobile Cutlass Cruiser front.jpg*, *89-91 Ford Taurus wagon.jpg*, *1st Ford Taurus wagon -- 04-11-2012 rear 2.JPG* and *Chevrolet-Celebrity-wagon.jpg* (public domain, IFCAR); *1990 Chevrolet Celebrity Wagon in Silver Metallic, front left, 07-16-2022.jpg* (CC0, Cutlass).
- P1-P5 of section 4: *1985 Chevrolet C10 Custom Deluxe 8' Fleetside, front right, 06-16-2024.jpg* (CC BY-SA 4.0, MercurySable99); *1986 Ford F-150 XL.jpg* (CC BY-SA 4.0, Bretbmorgan); *1985 Dodge Ram.JPG* (public domain, JCyrusTheGreat); *1985 Dodge Ram Prospector (24607946289).jpg* (CC BY 2.0, Jeremy from Sydney, Australia); *1983 D150 with SLANT6.jpg* (CC BY-SA 3.0, G.Goodwin Jr. & Snark).
- P1-P5 of section 5: *Dodge Diplomat NYPD police car.jpg* (CC BY 2.0, Patrik Levai); *Carlsbad Police Chevrolet Caprice.jpg* (CC BY-SA 4.0, Noah Wulf; modern car, fittings only); *Chevrolet Caprice Classic 1985.jpg* (public domain, Razor83); *1986 Caprice Classic Sedan.jpg* (CC BY-SA 4.0, Urbansuburban86); *1985 Ford LTD Crown Victoria 2-door sedan, front left.jpg* (CC BY-SA 4.0, Accord14).
- P1-P4 of section 6: *1992 Ford Taurus GL Sedan, front right, 02-06-2023.jpg* (CC BY-SA 4.0, MercurySable99); *1990-Chevrolet-Lumina.jpg* (public domain, IFCAR); *1995 Chevrolet Lumina LS (10333826246).jpg* (CC BY 2.0, Niels de Wit); *Dodge Intrepid LB 1993-1997 19feb2007.jpg* (CC BY 2.5, EGS).
- P1-P3 of section 7: *'92-'93 Dodge Caravan SWB.jpg* (public domain, Bull-Doser); *1st Ford Windstar.jpg* and *1993-1995 Mercury Villager.jpg* (public domain, IFCAR).
- P1-P4 of section 8: *1994 Saturn SL2, front left.jpg* (CC BY-SA 4.0, MercurySable99); *1994 Honda Civic (EG) GLi sedan (2015-08-07) 01.jpg* (public domain, OSX); *1993 Ford Escort LX 5-dr front left.jpg* and *rear left.jpg* (CC BY-SA 3.0, Mr.choppers).
- P1-P6 of section 9: *FD Mazda RX-7.jpg* (CC BY 2.0, Aaron Lai); *1984 Chevrolet Corvette C4 Coupe 5.8 Front.jpg* (CC BY-SA 4.0, Vauxford); *1995 Chevrolet Corvette (27195366603) (cropped).jpg* (CC BY 2.0, Greg Gjerdingen); *1992 Toyota MR2 GT 2.0 Side.jpg* (CC BY-SA 4.0, Vauxford); *1989-1991 Toyota MR2 (SW20) G-Limited coupe (13813691874).jpg* (CC BY 2.0, FotoSleuth); *Toyota MR2 W2 Baujahr 1992 in 8J2 mica blue metallic.JPG* (CC BY-SA 3.0, Benjamin Schikora).
- P1-P4 of section 10: *Ford F-150 -- 09-07-2009.jpg* (public domain, IFCAR; 1992-96 truck, shape only); *'94-'96 Chevrolet C-K Regular Cab.jpg* (public domain, Bull-Doser); *1995 Dodge Ram 1500 in Emerald Green Metallic, Front Left, 09-07-2022.jpg* (CC BY-SA 4.0, Elise240SX); *1995 Dodge Ram 1500, Front Left, 06-11-2021.jpg* (CC BY-SA 4.0, SsmIntrigue).

Limits and what could not be read:
- The trademark registers were reachable only as JavaScript/anti-bot shells: USPTO's new Trademark Search is an Angular app (a guessed JSON API path returned 404), EUIPO eSearch loads its results with JavaScript, and WIPO Global Brand Database serves an Altcha challenge page; no register query without login/JavaScript could be run. The Part B verdicts are therefore based on Wikipedia, general Web search and the linked maker/dealer pages, not on register searches.
- The 1985 GM truck brochure downloaded as a 383-page scanned PDF with no text layer (`pdftotext` returned no lines) and was not OCRed; 1985 C10 figures come from A30-A32, A38-A39 and photos instead. The 1985 Ford brochure OCR is messy but its payload/tyre table was readable (A35).
- Wikipedia infobox dimensions generally do not footnote each figure; they were cross-checked against Carfolio, AutoDetective, CarWhere, CarsGuide, AutoCentrum and the period Ford brochure where available, and the ranges show disagreements (for example RX-7 wheelbase/track and Crown Victoria rear track). Published "ground clearance" is not always at the sill; table values marked estimate are read from photo proportions and the cited overall dimensions.
- The downloaded F-150 photo is a 1992-96 truck, not the 1997 tenth-generation truck; it was used only for general cab/bed shape (P1 of section 10). The Escort photo in section 8 is a five-door, not the saloon; only its shared rounded front and greenhouse were used. The Carlsbad Caprice police photo in section 5 is a 2011-on car, used only for the generic police-fittings vocabulary.
- No `inbox/` models were traced, measured or viewed; no maker's name, badge or logo is copied into a body; files under `evidence/` are scratch and are not committed.
