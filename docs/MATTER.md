# Matter: what things are made of, and how they act on each other

Cody's direction, 2026-10-10: every material in the game should interact with every other the way it does in
real life. Fire and weather are one example, water another. Wind must move things physically, and its sound
must come from the things it moves, never from a recording playing where nothing is making it. A thing a
player builds sounds the way its material, size and shape make it sound.

This is the design that fire, water, weather, wind, the gas stove, bump sounds and the editor's building all
sit on, so they are built on one foundation instead of each inventing its own. Nothing here is built yet
unless it says so. It extends the rules already kept everywhere: sound falls out of materials and geometry,
never per-map constants (memory: no special cases), and a sound is a model of the thing, not of the sound.

## Contents

1. The rule
2. Materials: one table of physical properties
3. Solids
4. Liquids
5. Gases and air
6. How they act on each other
7. Struck things: sound from material, size and shape
8. Things built from parts
9. Chemistry
10. Order of work
11. Open questions

## 1. The rule

- A material is a set of measured physical properties with a source for each. Everything a material does
  (how it sounds struck, what it lets through, how it burns, how wet it gets, how it breaks) is computed from
  those properties, not looked up in a per-behaviour table.
- A thing is geometry plus a material (or several, for a thing made of parts). Its size and shape matter as
  much as its material: a 2 cm aluminium cube and a 2 m aluminium sheet are the same stuff and sound nothing
  alike.
- Interactions are physical: energy, mass and heat move between things by the laws that move them. A fire
  goes out because water carried its heat away, not because a rule says water beats fire.
- Where a full simulation costs too much, a cheaper model of the same physics is used near nobody, and the
  full one near players. The cheap and the full must agree where they meet.

## 2. Materials: one table of physical properties

### 2.1 What existed (before 2.4)

`AcousticRegistry` (now `OpenFPS.Acoustics/AcousticRegistry.cs`) held about 24 materials (Generic, Wood, Metal, Fence, Concrete, Marble,
Carpet, Glass, Plastic, Grass, Audience, Dirt, Gravel, Brick, Asphalt, Tile, Foliage, Plaster, AcousticTile,
Rubber, Leather, BootRubber, Skin, Water). Each already carried absorption and transmission per band,
scattering, density, Young's modulus and a loss factor (internal damping), and whether it is porous. "Metal"
is steel. An unknown name fell back to Generic silently; since 2.4 it is logged once as a warning.

### 2.2 What a material needs

Grouped by what uses them. Every value cited (engineering handbooks, MatWeb, Ashby's materials selection
charts, fire engineering references).

- Mechanical: density; Young's modulus; Poisson's ratio; loss factor, and how it changes with frequency (wood
  and plastics damp their high modes much faster than metals do); strength (when it cracks, bends, breaks);
  hardness (how a contact with it feels: a finger on glass is a short hard contact, on rubber a long soft one).
- Acoustic: absorption and scattering per band (have), transmission derived from the mechanical numbers for
  airtight panels (have, `WallTransmission`), porosity (have).
- Thermal: specific heat; thermal conductivity; melting point; and for fuels, the temperature at which it gives
  off burnable gas, its heat of combustion, how much of it there is per square metre, and its moisture.
- Water: whether it soaks water up, how much, and how fast it dries; what wetness does to it (heavier, burns
  poorly, sounds duller, grips less).
- Surface: roughness (friction, how a scrape sounds, how a reflection smears).

### 2.3 The periodic table, and why it is not enough on its own

Elements matter, but most of what a game world is made of is not an element. The properties that make a
sound or a fire come from structure as much as from composition:

- Carbon is graphite (soft, dull, grey) and diamond (the stiffest thing there is): same element, completely
  different sound and behaviour.
- Iron, cast iron and steel are almost the same atoms; steel rings, cast iron clanks.
- Glass and quartz are both silica; concrete, brick, wood, plastics, rubber and skin are compounds or
  composites whose properties come from how they are put together.

So the material table is a library in families, each entry with its properties:

- Elements and pure metals: aluminium, iron, copper, lead, tin, zinc, titanium, gold, silver, and so on.
- Alloys: steels (mild, stainless), cast iron, brass, bronze, aluminium alloys.
- Stone, ceramic and glass: granite, marble, sandstone, slate, concrete, brick, terracotta, porcelain, soda-lime
  glass, laminated and toughened glass.
- Wood, by species (oak, pine, maple, balsa, plywood, MDF), with the grain: wood is several times stiffer
  along the grain than across it, which is why a plank and a block of the same wood sound different.
- Polymers: PVC, nylon, acrylic, polycarbonate, polyethylene, rubber, foam.
- Natural and soft: soil by type, sand, clay, ice, snow, leather, fabric, flesh.
- Liquids and gases (sections 4 and 5).

The periodic table is the right starting point for chemistry (section 9) and for the elemental entries;
the library above is what the game's things are made of. Existing names stay valid and map to entries (Metal
to mild steel, and so on).

### 2.4 The material table (built 2026-10-10)

`AcousticRegistry` holds 50 materials (51 with None). Every existing name kept every figure it had, to the
bit: `AcousticRegistryTests.TheMaterialsThatSoundedBeforeAreUnchanged` pins all 25 rows, and the render
fingerprint and the emitter-stream replay did not move. Added to every row: family, Poisson's ratio, how the
loss factor moves with frequency, the modulus across the grain, hardness, roughness, strength, specific heat,
conductivity, melting point, water uptake and vapour resistance. The fuel fields (`PyrolysisC`,
`HeatOfCombustionMJKg`) are there and empty, for the fire work to fill.

- 26 new materials in families: metals (Aluminium, StainlessSteel, CastIron, Copper, Brass, Bronze, Lead,
  Titanium; Metal is mild steel), stone, ceramic and glass (Granite, Sandstone, LaminatedGlass), woods (Oak,
  Pine, Maple, Plywood, MDF, with the grain: E along it, E across it in brackets), polymers (PVC, Acrylic,
  Polycarbonate, Nylon, Foam), ground (Sand, Clay, Ice, Snow) and soft (Fabric). New indices 32 to 57.
- A new material's face (absorption, scattering, transmission, porosity) is the existing material whose
  surface it shares (aluminium's is Metal's, oak's Wood's), except Foam, Snow and Fabric, which absorb in
  their own way and carry their own published curves.
- Five built things (2026-10-24, indices 59 to 63): Canvas, HollowDoor, Rock, SheetMetal and TimberFloor. A thing that is
  not one stuff is the single stuff that weighs and bends like it at its usual thickness, `BuiltThicknessMetres`, and
  `SurfaceMassKgM2` is density times that (Canvas 0.41, HollowDoor 10, SheetMetal 7.85, TimberFloor 35; Rock is a stuff,
  zero). Each figure's source or estimate is on its line in `AcousticRegistry.AddMatter`. The floor's double leaf is the
  box's WallBuild or an assembly, not the row. Rock, SheetMetal and the door keep the strike and ricochet face of the
  material they were made like (Granite, Metal, Wood's figures as a Panel), so the ricochet table gains no row.
- Cardboard (2026-12-08, index 64): corrugated board at 4 mm, 0.56 kg/m2, made like HollowDoor (a light panel) with
  its moduli along and across the flutes. A box declares its wall (`ItemWallMetres`), since a box's mass also holds
  its doubled flaps and tape.
- Aliases: Steel and MildSteel are Metal, Aluminum is Aluminium, SodaLimeGlass is Glass, Soil is Dirt,
  Porcelain and CeramicTile are Tile, Plasterboard and Gypsum are Plaster, Stainless is StainlessSteel.
  An alias reads its material; lists show only the table's own names.
- Flow resistivity (2026-10-16, `FlowResistivityKPa`): the ground's, kPa s/m², for the ground by its impedance
  (docs/CLIENT_NOTES.md, "The ground by its impedance"). Grass 200, Foliage 31.5, Dirt and Gravel 500, Sand 300
  (an estimate between two classes), Snow 12.5, Clay 2,000, Asphalt 200,000 (dense asphalt, Nord2000's H; it was
  G's 20,000 until Cody chose H for the city's roads, 2026-10-16), Concrete 200,000, Water and Ice
  rigid; none elsewhere. Sources NORD (Nord2000's ground classes, DELTA report AV 1849/00) and EPD (Embleton,
  Piercy and Daigle, J. Acoust. Soc. Am. 74 (1983) 1239), on `AcousticRegistry.AddGroundImpedance`.
- GlassWool (2026-10-11, index 58): the glass-fibre batt between a timber wall's studs, its own face like
  Foam's. Softer than the air in it, so between two boards it is a cavity, not a bond
  (`WallTransmission.IsCavity`; docs/GEOMETRY.md 12.6, "Timber walls are framed").
- `LossFactor` is the loss at 1 kHz, and `LossAt(f)` is it times (f / 1 kHz) to the `LossExponent`: 0 for
  metal, glass and stone, 0.8 for wood (the Rayleigh fit DoorPhysics.WoodLoss already used), 0.3 for
  polymers. Nothing that read `LossFactor` before reads it differently.
- An unknown name is still Generic (a plastic) at run time, but now it is logged once per name as a
  warning (`[MATERIAL]`, naming the table), as is an unknown resonance index; `PrefabValidator` still refuses
  one when authoring.
- `--materials` in AudioLab prints this table.

| Material | Family | rho kg/m3 | E GPa (across) | Poisson | loss at 1 kHz (exp) | c_L m/s | hardness MPa | Ra mm | strength MPa | cp J/kgK | k W/mK | melts C | water % | mu |
|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|
| Aluminium | metal | 2700 | 69 | 0.33 | 0.0001 | 5055 | 1050 | 0.0008 | 310 | 896 | 167 | 650 | 0 | inf |
| Titanium | metal | 4430 | 114 | 0.34 | 0.0002 | 5073 | 3420 | 0.0008 | 950 | 526 | 6.7 | 1650 | 0 | inf |
| CastIron | metal | 7200 | 100 | 0.26 | 0.005 | 3727 | 2160 | 0.0063 | 214 | 490 | 46 | 1200 | 0 | inf |
| Fence | metal | 7850 | 200 | 0.29 | 0.0004 | 5048 | 1270 | 0.0016 | 440 | 486 | 51.9 | 1450 | 0 | inf |
| Metal | metal | 7850 | 200 | 0.29 | 0.0002 | 5048 | 1270 | 0.0016 | 440 | 486 | 51.9 | 1450 | 0 | inf |
| StainlessSteel | metal | 8000 | 193 | 0.29 | 0.0002 | 4912 | 1270 | 0.0004 | 505 | 500 | 16.2 | 1400 | 0 | inf |
| Brass | metal | 8530 | 110 | 0.35 | 0.0008 | 3591 | 980 | 0.0008 | 340 | 375 | 120 | 915 | 0 | inf |
| Bronze | metal | 8800 | 110 | 0.34 | 0.0003 | 3536 | 1270 | 0.0016 | 300 | 380 | 50 | 950 | 0 | inf |
| Copper | metal | 8940 | 117 | 0.34 | 0.002 | 3618 | 490 | 0.0008 | 220 | 385 | 391 | 1083 | 0 | inf |
| Lead | metal | 11340 | 16 | 0.44 | 0.015 | 1188 | 49 | 0.0032 | 17 | 129 | 35 | 327 | 0 | inf |
| Brick | stone | 1900 | 15 | 0.15 | 0.02 | 2810 | 150 | 1 | 3 | 1000 | 0.77 | no | 12 | 10 |
| Sandstone | stone | 2300 | 15 | 0.2 | 0.02 | 2554 | 300 | 0.5 | 5 | 1000 | 2.3 | 1650 | 5 | 40 |
| Tile | stone | 2300 | 60 | 0.25 | 0.005 | 5108 | 6000 | 0.0005 | 35 | 840 | 1.3 | 1300 | 0.5 | inf |
| Concrete | stone | 2400 | 30 | 0.2 | 0.015 | 3536 | 120 | 0.5 | 3 | 1000 | 2 | no | 5 | 100 |
| Granite | stone | 2700 | 50 | 0.25 | 0.004 | 4303 | 6000 | 0.001 | 15 | 1000 | 2.8 | 1250 | 0.2 | 10000 |
| Marble | stone | 2700 | 60 | 0.27 | 0.002 | 4714 | 1300 | 0.0005 | 15 | 1000 | 3.5 | no | 0.2 | 10000 |
| Glass | glass | 2500 | 70 | 0.22 | 0.001 | 5292 | 5400 | 0.00001 | 45 | 720 | 1 | 726 | 0 | inf |
| LaminatedGlass | glass | 2500 | 70 | 0.22 | 0.04 | 5292 | 5400 | 0.00001 | 45 | 760 | 0.9 | 726 | 0 | inf |
| Pine | wood | 570 | 12.3 (0.96) | 0.33 | 0.01 (0.8) | 4645 | 16 | 0.01 | 88 | 1600 | 0.13 | no | 30 | 50 |
| Plywood | wood | 600 | 5.4 (3.2) | 0.2 | 0.013 (0.8) | 3000 | 25 | 0.01 | 40 | 1600 | 0.13 | no | 30 | 200 |
| Wood | wood | 650 | 11 (0.8) | 0.37 | 0.03 (0.8) | 4114 | 25 | 0.01 | 80 | 1600 | 0.13 | no | 30 | 50 |
| Maple | wood | 705 | 12.6 (0.82) | 0.42 | 0.008 (0.8) | 4228 | 40 | 0.01 | 109 | 1600 | 0.18 | no | 30 | 50 |
| MDF | wood | 750 | 3.5 | 0.25 | 0.025 (0.8) | 2160 | 40 | 0.005 | 30 | 1700 | 0.18 | no | 12 | 20 |
| Oak | wood | 760 | 12.3 (0.89) | 0.37 | 0.012 (0.8) | 4023 | 34 | 0.01 | 105 | 1600 | 0.18 | no | 30 | 50 |
| Foam | polymer | 30 | 0.00005 | 0.3 | 0.3 | 41 | 0.02 | 0.5 | 0.1 | 1400 | 0.04 | no | 1000 | 3 |
| Plastic | polymer | 1100 | 2.5 | 0.37 | 0.05 (0.3) | 1508 | 100 | 0.0008 | 40 | 1500 | 0.2 | 220 | 0.3 | 10000 |
| Rubber | polymer | 1100 | 0.02 | 0.48 | 0.25 (0.3) | 135 | 3 | 0.005 | 15 | 1100 | 0.13 | no | 1 | 10000 |
| Nylon | polymer | 1140 | 2.5 | 0.39 | 0.03 (0.3) | 1481 | 120 | 0.0008 | 75 | 1700 | 0.25 | 255 | 1.3 | 50000 |
| Acrylic | polymer | 1190 | 3.2 | 0.37 | 0.03 (0.3) | 1640 | 200 | 0.0002 | 70 | 1500 | 0.2 | 160 | 0.3 | 10000 |
| Generic | polymer | 1200 | 5 | 0.35 | 0.02 (0.3) | 2041 | 100 | 0.001 | 40 | 1500 | 0.2 | 220 | 0.5 | 10000 |
| Polycarbonate | polymer | 1200 | 2.3 | 0.37 | 0.015 (0.3) | 1384 | 150 | 0.0002 | 65 | 1200 | 0.2 | 260 | 0.15 | 5000 |
| BootRubber | polymer | 1250 | 0.2 | 0.48 | 0.2 (0.3) | 400 | 10 | 0.005 | 15 | 1400 | 0.17 | no | 1 | 10000 |
| PVC | polymer | 1400 | 3 | 0.38 | 0.02 (0.3) | 1464 | 150 | 0.0008 | 50 | 1000 | 0.17 | 200 | 0.1 | 50000 |
| GlassWool | building | 10 | 0.000001 | 0.2 | 0.3 | 10 | 0.01 | 1 | 0.01 | 1030 | 0.04 | 650 | 1 | 1 |
| AcousticTile | building | 250 | 0.05 | 0.2 | 0.3 | 447 | 0.5 | 1 | 0.5 | 1030 | 0.04 | no | 1 | 1 |
| Plaster | building | 800 | 3 | 0.2 | 0.03 | 1936 | 20 | 0.05 | 5 | 1000 | 0.25 | no | 10 | 8 |
| Snow | ground | 300 | 0.002 | 0.2 | 0.2 | 82 | 0.05 | 1 | 0.02 | 2050 | 0.13 | 0 | 5 | 2 |
| Grass | ground | 400 | 0.005 | 0.3 | 0.6 | 112 | 0.5 | 20 | 0 | 1670 | 1.5 | no | 30 | 50 |
| Ice | ground | 917 | 9 | 0.33 | 0.005 | 3133 | 60 | 0.0001 | 1.5 | 2000 | 2.3 | 0 | 0 | inf |
| Dirt | ground | 1600 | 0.05 | 0.3 | 0.5 | 177 | 1 | 2 | 0.01 | 1670 | 1.5 | no | 25 | 50 |
| Sand | ground | 1600 | 0.03 | 0.3 | 0.1 | 137 | 0.3 | 0.5 | 0 | 910 | 2 | 1700 | 22 | 50 |
| Gravel | ground | 1700 | 0.35 | 0.3 | 0.55 | 454 | 1 | 20 | 0 | 910 | 2 | 1250 | 3 | 50 |
| Clay | ground | 1800 | 0.03 | 0.4 | 0.06 | 129 | 0.2 | 0.5 | 0.02 | 1670 | 1.5 | no | 40 | 50 |
| Asphalt | ground | 2300 | 3 | 0.35 | 0.18 (0.3) | 1142 | 10 | 1 | 2 | 1000 | 0.7 | 50 | 0.5 | 50000 |
| Carpet | soft | 200 | 0.01 | 0.3 | 0.4 | 224 | 0.1 | 2 | 5 | 1300 | 0.06 | 220 | 20 | 5 |
| Audience | soft | 300 | 0.01 | 0.45 | 0.5 | 183 | 0.1 | 10 | 1 | 3500 | 0.37 | no | 0 | 100 |
| Fabric | soft | 300 | 0.0001 | 0.3 | 0.3 | 18 | 0.05 | 0.5 | 10 | 1300 | 0.06 | no | 25 | 5 |
| Foliage | soft | 500 | 0.01 | 0.3 | 0.6 | 141 | 0.1 | 5 | 1 | 2000 | 0.3 | no | 100 | 10 |
| Leather | soft | 900 | 0.45 | 0.4 | 0.12 (0.3) | 707 | 20 | 0.02 | 20 | 1500 | 0.16 | no | 30 | 1000 |
| Skin | soft | 1050 | 0.0015 | 0.49 | 0.45 | 38 | 0.05 | 0.03 | 15 | 3500 | 0.37 | no | 5 | 100 |
| Water | liquid | 1000 | 2.2 | 0.5 | 0.5 | 1483 | 0 | 0 | 0 | 4182 | 0.6 | 0 | 0 | 0 |

"melts C": no means it chars, burns, calcines or decomposes before it would melt (wood, concrete, gypsum);
glass and bitumen give their softening point. mu: EN ISO 10456's vapour resistance factor, inf for metal
and glass. Density, modulus and loss of the 25 rows that were there before are as they were, including
where a handbook would now say otherwise (concrete's loss of 0.015 is three times the handbook's 0.005):
changing them would change sounds that were heard and approved.

#### Sources

Each value's source is on the line that sets it in `AcousticRegistry.AddMatter`, by these keys. EST marks an
estimate, and the line says from what.

- BH: Bies and Hansen, Engineering Noise Control, 4th ed. (2009), Appendix C, properties of materials:
  density, Young's modulus, Poisson's ratio and loss factor of aluminium, steel, copper, lead, glass, brick,
  concrete, plywood, plexiglass.
- CHP: Cremer, Heckl and Petersson, Structure-Borne Sound, 3rd ed. (2005), chapter 3: loss factors of metals,
  glass, building materials and plastics.
- ASM: ASM Handbook vol. 2 and the MatWeb data sheets for the named alloys (6061-T6, AISI 1018, 304, grey
  iron A48 class 30, C11000, C26000, C51000/C90700, pure lead, Ti-6Al-4V): hardness, strength, specific
  heat, conductivity, melting range.
- WH: USDA Forest Products Laboratory, Wood Handbook, FPL-GTR-190 (2010): specific gravity, modulus of
  elasticity and of rupture (tables 5-3), the elastic ratios and Poisson's ratios (tables 5-1 and 5-2), fibre
  saturation (chapter 4).
- ON: Ono and Norimoto, Jpn. J. Appl. Phys. 22 (1983) 611: wood's loss along the grain, 0.005 to 0.015.
- RYL: Ren, Yeh and Lin's Rayleigh-form wood loss, alpha/w + beta w, as DoorPhysics.WoodLoss already used it.
- ISO: EN ISO 10456:2007, table 3: conductivity, specific heat and vapour resistance of building materials.
- EN572: EN 572-1:2012, soda-lime silicate glass.
- ASHBY: Ashby, Materials Selection in Mechanical Design, 4th ed. (2011), appendix C: polymers, foams and
  elastomers.
- D570: ASTM D570, 24 h water absorption, MatWeb's typical values.
- ROCK: Toksoz and Johnston (eds.), Seismic Wave Attenuation (SEG, 1981): rock Q of 30 to 400, loss 1/Q.
- SOIL: Hardin and Drnevich, J. Soil Mech. Found. Div. 98 (1972): soil damping ratios of 2 to 10 %.
- ICE: Petrenko and Whitworth, Physics of Ice (1999); Schulson, JOM 51(2) (1999).
- SNOW: Mellor, A review of basic snow mechanics, IAHS 114 (1975); Sturm et al., J. Glaciol. 43 (1997).
- DUCK: Duck, Physical Properties of Tissue (1990).
- FIN: typical surface finishes (ISO 1302 and machinists' Ra tables).

The estimates worth checking first, because a struck sound leans on them: cast iron's loss (0.005, from its
damping capacity), bronze's (0.0003, from bell partials' Q), laminated glass's (0.04, the middle of
published PVB measurements), MDF's (0.025), and every soft and ground material's hardness.

#### Friction and restitution (2026-10-16)

Three columns physics stage 4 reads for every contact (docs/PHYSICS_BOUNDARY.md, stage 4). A body's figures are
the material against itself, clean and dry. A floor's restitution is a hard ball dropped on it: a floor is not
struck by another floor, and a hard ball is how floors are tested. That figure is the floor's own loss with the
ball's small loss in it, and it is used as the floor's value. Pairs combine by the geometric mean of the two
frictions and the smaller of the two restitutions (changed 2026-11-17; decision 2 of docs/ENGINE_PACKAGES.md
section 13 said the larger): the energy lost in an impact is lost in both bodies, so a pair cannot rebound better
than its lossier member against itself. A pair of the same material gives back the figure measured for it. Pairs
the rule gets wrong (rubber on asphalt, a tyre on ice: `RoadSurfaces` holds them now, from Wong) go in a short
table of measured pairs when stage 4 needs it.

- `StaticFriction` and `KineticFriction`: coefficients of friction on itself. A range in the source is taken at
  its middle.
- `Restitution`: the coefficient of restitution on itself at a low speed (a few metres a second), where it does
  not yet fall with speed; for a floor, a hard ball on it at that speed.
- An empty cell is null: no measurement was found, and none was guessed. A reader must not take it as zero.

| Material | static | sliding | restitution | source |
|---|---|---|---|---|
| Metal | 0.74 | 0.57 | 0.72 | RM, mild steel on mild steel; PAL, a mild steel ball on a mild steel plate, 0.72 at the slow end of 55 to 118 in/s, falling to 0.64 |
| Fence | 0.74 | 0.57 | 0.72 | as Metal: galvanised mild steel, and every other figure of its row is Metal's |
| Aluminium | 1.2 | 1.4 | | RM, 1.05 to 1.35 and 1.4: clean aluminium galls, so it slides harder than it starts. RM-E's incline in ordinary air gives 0.57 for the same pair |
| CastIron | 1.1 | 0.15 | | RM: its graphite lubricates the slide |
| Copper | 1.0 | | | RM |
| Lead | 0.90 | | | RM-E |
| Titanium | 0.36 | 0.30 | | RM, Ti-6Al-4V on itself, flat on flat |
| Glass | 0.95 | 0.4 | 0.93 | RM, 0.9 to 1.0 and 0.4; TANG, glass beads onto a glass plate, 0.926 |
| LaminatedGlass | 0.95 | 0.4 | | as Glass: its faces are float glass. Its restitution is the interlayer's as well, and unmeasured |
| Concrete | | 0.65 | 0.60 | RM-C, cement on cement blocks; BEN, a steel ball bearing on a concrete floor, 0.597 (the floor's loss, the ball's small) |
| Brick | | 0.68 | | RM-C gives brick on brick twice, 0.7 and 0.65: the mean |
| Granite | | 0.6 | | RM-C |
| Tile | | | 0.82 | Q96, vitrified floor tiles on a concrete bed under a 19 mm steel ball, 0.73 to 0.91: the middle |
| Wood | 0.38 | | | RM, wood on clean wood 0.25 to 0.5 |
| Oak | 0.62 | 0.48 | | RM, along the grain (across it 0.54 and 0.32) |
| Acrylic | 0.8 | | | RM, Plexiglas on Plexiglas |
| Nylon | 0.2 | | | RM, 0.15 to 0.25 |
| Rubber | 1.16 | | | ETB, which names no source of its own |
| Dirt | 0.58 | | | GTD, loam 28 to 32 degrees (Minnesota DOT): tan 30 |
| Sand | 0.57 | | | GTD, loose sand 29 to 30 degrees (Peck, Hanson and Thornburn): tan 29.5 |
| Clay | 0.42 | | | GTD, clay 18 to 28 degrees (Minnesota DOT): tan 23. Clay has a cohesion besides, which this does not hold |
| Gravel | 0.70 | | | GTD, loose sandy gravel 35 degrees (Carter and Bentley): tan 35 |
| Ice | 0.3 | 0.035 | | ETB, ice on ice at -12 C; the table's ice is near -10 C |

Empty, with no measurement of the material on itself found: StainlessSteel, Brass, Bronze, Marble, Sandstone,
Pine, Maple, Plywood, MDF, Plastic, PVC, Polycarbonate, BootRubber, Foam, Leather, Skin, Audience, Carpet,
Foliage, Fabric, Grass, Asphalt, Snow, Plaster, AcousticTile, GlassWool and Generic; and every restitution but
Glass's, Metal's (and Fence's), Concrete's and Tile's. Carpet, asphalt, plaster, brick and granite have no
floor measurement either, and their restitution is the unmeasured fallback (0.1): a dull knock, not a bounce.
Water is a liquid, and None is no material: they have neither. The soils' figures are a mass of the soil
sheared on itself (the tangent of its drained friction angle), so they have no separate sliding figure.

Restitution was the harder search. It is not one number for a material: it falls with speed once the contact
yields (from well under a metre a second for mild steel), and a sphere on a thin plate loses energy to the plate
(Sondergaard, Chaney and Brennen, J. Appl. Mech. 57 (1990) 694). Published measurements are mostly of a sphere on
another material (glass on granite, brass or rubber blocks), so they are not a material's figure against itself.
For a **floor**, a hard ball on it is the measurement: the floor is the lossier body, the ball's loss is small,
and the figure is the floor's own; concrete and tile are measured that way, and the figure is used as the floor's
value. Mild steel is measured against itself (PAL). Carpet, asphalt, plaster, brick, granite and the woods have no
such measurement here, and are left empty.

Sources, on the lines of `AcousticRegistry.AddContact`:

- RM: R. Beardmore, Roymech, "Coefficient of friction" (archived 2019-02-01), compiled from Machinery's Handbook
  (18th ed.), Kempe's Engineers Year Book (1980), Davis's Concise Metals Engineering Data Book (ASM) and Gieck's
  Engineering Formulas (7th ed.); RM-E is its table for elements (an incline in air at room temperature and 50 %
  humidity), RM-C its table for civil engineering materials (sliding).
- ETB: The Engineering ToolBox, "Friction and friction coefficients" (2004). It names no source; its two figures
  used here are the ones to replace first.
- GTD: Geotechdata.info, "Angle of friction" (2013), a soil's drained friction angle by its USCS class, from Peck,
  Hanson and Thornburn, Foundation Engineering (1974); Carter and Bentley, Correlations of Soil Properties (1991);
  and Minnesota DOT, Pavement Design (2007).
- TANG: Tang, Song, Dong and Song, "Measurement of restitution and friction coefficients for granular particles
  and discrete element simulation for the tests of glass beads", Materials 12 (2019) 3170, table 3.
- PAL: Palazzolo, "Influence of Temperature and Impact Velocity on the Coefficient of Restitution", NASA NTRS
  19950004401, reporting Groper's mild steel ball on a mild steel plate: 0.72 at the slow end of 55 to 118 in/s,
  falling to 0.64, at room temperature.
- BEN: Bennett and Meepagala, "Coefficients of Restitution", The Physics Factbook (2005): a steel ball bearing
  (0.597), a wooden ball (0.603) and a glass marble (0.658) dropped 92 cm on a concrete floor. The steel ball's
  0.60 is the floor's own loss with the ball's small loss in it.
- Q96: Qualicer 96, "Determination of impact resistance by measurement of coefficient of restitution", table 1:
  vitrified floor tiles on a concrete bed, a 19 mm (3/4 in) steel ball, 0.73 to 0.91; the middle 0.82.

The figures checked at those pages; the original handbooks were not opened. Marks' Standard Handbook for
Mechanical Engineers (table 3.2.1) is recalled to hold the same metal, glass and oak figures, but was not checked.

#### Brittle fracture (2026-12-08)

Two columns `BrittleFracture` reads when a thing lands (docs/PHYSICS_BOUNDARY.md, "Glass that breaks when it lands").
Only Glass has them; every other material is null, and a null thing does not break on landing.

- `WeibullModulus`: how widely one piece's strength scatters about another's. Glass 3.75, fitted to the 20 empty
  0.5 l beer bottles that Nentwig, Steinhoff, Adamec and Kunz broke on their sides (Int. J. Legal Med. 135,
  2091-2100, 2021, open access, table 1: 318 to 922 N, median 535 N). That is a bottle's scatter, wall and wear
  included; flat float glass scatters less, 5 to 10 (Haldimann, EPFL thesis 3671, 2006, chapter 3), but nothing
  flat breaks on landing yet.
- `CrackGrowthExponent`: n in the slow crack growth law; glass is stronger under a short blow by (t / t_ref)^(-1/n).
  Glass 16, from EN 16612:2019's load-duration factor k_mod = 0.663 t^(-1/16), t in hours, which also puts the
  reference time of `StrengthMPa` (EN 572-1's 45 MPa) at 0.663^16 h, about five seconds.
- LaminatedGlass is left out: its interlayer holds the pieces, so it cracks without coming apart.

#### What a material is to a player (2026-10-16)

Five places decided by a material's name; they read a property now, so every material that has it gets the
behaviour (docs/ENGINE_PACKAGES.md 3.1). Every row answered as its name did, but laminated glass, which is glass;
snow, ice and solid timber were given ground names after.

- `GroundName`: what open ground of it is called to someone standing on it, where no named place is over them.
  Concrete "sidewalk", Asphalt "road", Grass "grass", Dirt "dirt", Gravel "gravel", Sand "sand", Wood, Oak, Pine
  and Maple "boardwalk", Metal "metal grating", Water "water", Snow "snow", Ice "ice" (snow, ice and the solid
  timbers since 2026-10-16); the rest have none, and the place is "outside". Plywood and MDF are sheets that do not
  lie open to the weather, so they are not ground. Set row by row, not by "like": ice is water's face to sound, not
  water underfoot.
- `Carriageway`: a road's carriageway is laid in it, so the driving aids take a box of it for a stretch of road.
  Asphalt alone: the generators lay the footways in concrete.
- `Pales`: a material that is a row of pales, not a slab. Fence: a pale 65 mm by 3 mm between rails a metre apart,
  which a blow meets (`StruckThings.Describe`).
- `Leaves` (a canopy, to the rain's surface map) and the glass family (`IsGlass`, the editor's windows and a
  shape's glass surfaces) were there already.

## 3. Solids

A solid is geometry (triangles, docs/GEOMETRY.md) plus its material. It has today: collision, footstep and
impact material, transmission per band, absorption and reflection. Still to add, all from the material:

- Heat: it warms, conducts, and above its pyrolysis temperature gives off burnable gas (the fire design,
  docs/FIRE.md "Fire that burns what is there", being written now).
- Strength: it cracks, bends or breaks under a force bigger than it can take. Glass breaking exists; walls,
  wood and furniture do not break yet.
- Wetness: rain and water soak in by its porosity; wet wood is heavier, slower to burn and duller to strike.
- Change over time: wood burns to char then ash; metal rusts slowly; ground can be dug (geometry stage 5).

## 4. Liquids

### 4.1 What exists

Water is sound and a budget, not a substance: rain falls (rate, drop size), run-off fills gutters, drains and
downpipes and keeps them running after the rain stops (`Runoff`: a timed reservoir per roof or street, the
rational method), puddles form on roads (wet tyres, spray), and creeks, fountains, sinks and shores are placed
sources (docs/RUNNING_WATER.md, docs/WAVES_AND_SHORES.md, docs/WET_ROADS.md).

Built 2026-10-10 (docs/RUNNING_WATER.md section 13), the cheap version of 4.2's first two points: every world
tile and every map on the survey works out once which way each 2 m cell drains (Priority-Flood and D8, from the
tile and a margin round it; a map's whole place at once) and stores it with the tile; the map joins its tiles,
keeps the hollows that hold water as ponds and puddles (a hollow a road holds back drains through its culvert),
and the rain on each surface runs off by TR-55's curve number down the lines with each surface's own travel
time (Manning's n per surface), plus groundwater base flow. Where enough gathers, a running-water voice is placed
automatically (a rivulet, a roadside ditch, a creek, water over paving); Magnolia has 749 lines and 4,152 voices.
Water can be added at a point (`GroundWaterSystem.AddWater`: a bucket, a hose, a burst main) and runs downhill
soaking in; `WetnessAt` and `WaterReaching` say how wet a place is and how much water is reaching a burning thing.
Not yet: the full shallow-water model near players (13.9 says how it plugs in), poured water heard, soil by
place, other liquids.

### 4.2 How it should work

- Gravity: water flows downhill at a speed set by the slope and the roughness of what it runs over (Manning's
  equation), collects in hollows (depression storage), and soaks into the ground by soil type and wetness
  (infiltration; land cover from the world tiles gives the soil).
- Cheap, everywhere: each world tile works out once, from its terrain, which way each spot drains and how much
  ground drains through it (flow accumulation). Rain then runs along those paths with the run-off timing
  already built. Creeks and ditches come out of the ground's shape and the rain instead of being placed.
- Full, near players: a shallow-water simulation on a local grid for water that is thrown, poured, burst or
  hosed, so it spreads, finds the low spots and runs away downhill.
- Sound follows the flow: running-water voices take their flow rate and depth from the simulation, the way
  they take them from a placed source's settings today.
- Other liquids (oil, fuel) use the same flow with their own density, viscosity and whether they mix with
  water. Burning fuel floats on water and spreads with it.
- Freezing and melting by temperature: ice, snow and slush (snow is not run-off today; melt would make it so).

## 5. Gases and air

### 5.1 What exists

Air is the one gas the game simulates: temperature, humidity and wind (the weather's fronts and gusts), the
air's absorption of sound (ISO 9613-1), the wind in your ears (`EarWind`). Nothing can be released into it.

Where the wind comes from is the weather's, and nothing else's (Cody, 2026-10-16: "wind sound should actually
follow the wind directions, not random"). Each front blows from round a prevailing direction, turned by the front
(`WorldEnvironmentSystem.FrontWind`), and the day turns it ten degrees either way; the server sends the result,
so every client has the same direction at the same moment. At a place the field's own eddies swing it either side
(`WindField.Swing`, the same eddies as the gusts, carried the same way), and everything the wind moves reads that
one vector: your ears, the trees, the fires, the fire's spread and the bending of far sounds. docs/CLIENT_NOTES.md,
"Where the wind comes from".

### 5.2 How it should work

- Released gases as puffs that the wind carries, that rise if hot or light and sink if heavy, and that thin as
  they spread (Gaussian puffs; a few dozen near players). Smoke, steam, and fuel gases (natural gas is lighter
  than air and rises; propane is heavier and pools on the floor).
- Fuel gases burn only between their flammable limits (methane about 5 to 15 % in air): a leak in a shut
  kitchen can reach the range and go off from a spark; outdoors it blows away first.
- Smoke matters for fire (oxygen, choking players) and later for graphics; it hardly changes sound.
- Air bending sound: temperature and wind change with height, so sound curves up on a hot afternoon and back
  down to you on a still night or downwind (already on the realism list in docs/CODY_ASKS_2026-10-08.md).

### 5.3 Wind acts on things

Wind is a force, and its sound comes only from what it moves or passes:

- Leaves and branches (foliage), long grass, crops.
- Wires, railings and thin poles (aeolian tones: a cylinder sheds vortices at about 0.2 times the wind speed
  over its diameter, which is why wires sing).
- Gaps, edges and openings (whistles, door gaps, a window open a crack).
- Flags, tarps and anything loose: banging, flapping, rattling, a gate on its latch, a door swinging, litter
  skittering, a bin blown over.
- Your own ears and head (`EarWind`, exists).
- Fire: spread, flame lean, embers.
- Water: ripples and waves on open water (waves exist, docs/WAVES_AND_SHORES.md).

Nothing plays wind where nothing is there to be moved: an empty car park in a breeze is quiet apart from your
ears and the far trees.

## 6. How they act on each other

The pairings that matter for play and for sound, each by the physics that drives it:

- Water on fire: puts it out mostly by cooling. Heating water takes energy and turning it to steam takes more
  than five times as much again (2.26 MJ/kg), which pulls the fuel's surface below the temperature at which it
  gives off burnable gas, so the flames run out of fuel. The steam also pushes air away from the fuel, and wet
  fuel nearby needs far more heat to catch. On burning oil or grease, water flashes to steam and throws the
  burning oil out: water does not always put a fire out. Sound: sizzle and steam hiss where water meets hot
  fuel, the roar collapsing, the crackle thinning, smouldering ticks.
- Rain on fire: light rain on a big fire turns to steam before it reaches the fuel; heavy, steady rain soaks the
  fuel bed, stops the spread, then the fire.
- Weather on fire: wind (spread, flame lean, embers carried), humidity and rain (fuel moisture), heat (fuel
  drying out), lightning (ignition).
- Fire on weather: a big fire draws air in toward its base and its hot plume rises and gusts, locally and
  audibly. Modelled round big fires. Fire-made thunderclouds (pyrocumulonimbus) are regional and left out.
- Fire on solids: heats, chars, burns, cracks glass (windows exist in the house fire), weakens and collapses
  structures, melts plastics and some metals (aluminium at 660 C).
- Water on solids: wets them (heavier, duller, slippery, slower to burn), rusts iron over time, freezes in
  cracks.
- Wind on everything: section 5.3.
- Heat on water: boils (a pot on the stove), steams, evaporates puddles in the sun.
- Cold on water: ice, snow; on solids: brittleness, contraction ticks (a car's exhaust cooling ticks today as
  a sound; it should come from the metal cooling).

## 7. Struck things: sound from material, size and shape

### 7.1 The physics

When something is struck, it rings in its own vibration modes, each a frequency with its own decay:

- The frequencies come from the shape, the size and the material's stiffness over its density. For a given
  shape every mode scales as the speed of sound in the material, sqrt(E / rho), over the size: double the size
  and every note drops an octave; aluminium and steel have almost the same sqrt(E / rho), so the same cube
  rings at almost the same pitch in either, while lead (soft and heavy) rings far lower and dies at once.
  For thin things thickness matters too: a plate's notes go as its thickness over its span squared.
- The decay comes mostly from the material's internal damping (the loss factor), not its density: aluminium
  and steel have tiny loss factors and ring for seconds, glass less, wood and plastics much less, concrete,
  brick and rubber hardly at all. Radiation into the air, and what the thing rests on or is held by, add their
  own damping: a bell on a string rings, the same bell on a cushion clunks. Concrete and brick go "thud" because
  they are heavily damped, massive, and fixed to the ground, so almost nothing rings.
- Density sets how hard it is to get going: the same tap moves a heavy block less, so it is quieter.
- The striker sets which modes are heard: a fingertip is soft and stays in contact for a few milliseconds, so
  it excites only the low modes (a dull tap); a knuckle, a key or a metal rod is hard and short, so it reaches
  the high modes (a bright click or ping). This is Hertzian contact: the stiffness and mass of both things and
  the speed of the strike give the contact time and force.
- Shape sets the pattern of the notes: a bar's overtones are not a string's, a plate's are denser, a hollow
  shell (a can, a pipe, a bell) has its own. That pattern is most of what tells the ear "bar", "sheet", "box".

### 7.2 How it is synthesised

Modal synthesis, an established method (van den Doel, Kry and Pai, "FoleyAutomatic", SIGGRAPH 2001; O'Brien,
Shen and Gatchalian 2002; Bonneel et al. 2008). For each shape, its modes are worked out once (analytically for
bars, plates, blocks, tubes and shells; by finite elements for any other mesh, offline or when a builder saves
the shape). Because modes scale by sqrt(E / rho) over the size, one computation per shape serves every
material and every size. Playing a strike is then a few dozen damped resonators driven by the contact force:
cheap, a fraction of an engine voice. Where a strike hits on the shape changes how strongly each mode is
excited (strike a bar in the middle and its odd modes ring; near the end, all of them).

### 7.3 What it gives the game

- The builder: start with an aluminium cube of a chosen size; tap it with a finger and hear a short, bright,
  pitched tap that rings; make it bigger and the note drops; make it concrete and it thuds; make it a thin
  sheet and it wobbles and booms.
- Bumps (todo "Bump sounds": today always the same woofy thunk): a body walking or running into a wall, a
  door, a car or a fence is a strike with a soft, heavy striker (a person, about 70 kg, a long contact) and the
  struck thing's modes. A plaster wall gives a low thud with its studs; a glass door shakes in its frame and
  rattles at its latch and hinges (the door models already have play and rattle: memory "clack is a loose bar");
  a steel fence rings and buzzes; a car body booms and its panels rattle.
- Slaps, knocks (the knock on Shift+E today is fitted to one recording), thrown and dropped objects, a can kicked
  down the street, hail on different roofs, an object scraped along another (the same modes driven by friction
  instead of a strike).

### 7.4 Honest limits

Simple rigid things (bars, bells, cubes, sheets, pipes, glass) synthesise convincingly with this method.
Complex ones (a wall struck by a body, wood with its grain, a whole door) need care and fitting against
recordings used as the spec, never played: the footstep and door work showed how many rounds that can take
(memory: synthesis failures; doors need detail and level). Band balance is measured before anything is played.

### 7.5 What was built (2026-10-10, heard by Cody the same day)

`OpenFPS.Sound/StruckModes.cs` (the modes) and `OpenFPS.Sound/StruckThings.cs` (strikers, contacts,
rendering, keys); `OpenFPS.Client.Core/WallBumps.cs` (bumps). Merged fb9868f9; shapes read by
`StruckThings.Describe(form:)` since geometry stage 4 (docs/GEOMETRY.md 12.6 item 2).

Heard 2026-10-10, low priority (after geometry and the library reorganisation): the aluminium bar sounds
like a bright bell; running into the car sounds crunchy and staticky; the fence and the glass door sound
the same tonally, and the fence does not sound like a fence; the aluminium sheet is far too sustained and
tonal. Kept in the game meanwhile (todo.md, "Bump sounds").

- Shapes. A bar (Euler-Bernoulli, free-free or pinned, with Rayleigh-Timoshenko's correction, and twisting
  when struck off its centre line); a plate held at its edges (Huber's orthotropic plate, so wood's grain
  counts; each mode's radiation from Rayleigh's integral towards the listener, so the modes add coherently
  as the approved doors' do); a free sheet (Warburton); a tube (beam modes and the wall's ring modes); a
  closed sheet box (its face over the air inside); a solid block by Rayleigh-Ritz on Legendre polynomials,
  split by its eight symmetry classes, solved once per aspect and Poisson's ratio (about 150 ms) and kept.
  Checked: a slender bar is within 2 % of Euler-Bernoulli with the 1 : 2.76 : 5.40 pattern; a plate's
  fundamental to 0.5 %; a free square's twist within 5 % of Leissa; a long Ritz block within 4 % of the
  bar; order 8 against 10 within 1 %. Every note scales as sqrt(E / rho) over the size: a cube five times
  bigger is five times lower, steel and aluminium alike, lead a quarter.
- Losses. The material's loss at each mode's frequency (2.4), the radiation the mode sends out, and the
  holding: hung (almost nothing), resting on the ground, in a hand, or built in (EN 12354-1's edge coupling
  or the mounting loss; a pane in gaskets takes GlassDoor's measured 0.02 + 3/f).
- Above a panel's 60th mode a dense field (DoorPhysics.DenseField) carries its modes, through a port tuned
  an octave under it; there, below coincidence, the point-driven plate's own law (rho0 F / 2 pi m'') stands
  in for the near field round the blow: the todo's "radiation efficiency below a panel's critical
  frequency".
- Strikers: fingertip, knuckle, palm, the toe of a boot, a body (the measured shoulder-check spring), a
  steel rod, and a heel for the anchor. Hertz contacts from both moduli and the striker's radius, a loss by
  restitution (Flores), denting where a hard striker passes the struck thing's hardness, and a pad over a
  core: a knuckle is a millimetre of skin over bone, and the bone through the skin is the knock's crack.
  The knuckle's mass, skin and pad are fitted to the "Heavy Door Knocks" recording: 2.7 dB rms of band
  shape from 125 Hz to 16 kHz, held by StruckThingsTests.
- What else sounds: each striker's own stop and a free thing's own motion (acceleration noise, cancelled
  by its image near a surface), what a resting thing pushes into the ground (resting on three asperity
  contacts, so a cube bounces on the floor), and a loose fit (a door's latch play, a pale's bolt, a part
  in a car's door): a gap with mounted stops at each end, which rattles.
- Level. Pressure at a metre in pascals, from the physics, then one anchor for every strike: the model's
  heel on a 150 mm slab is moved to where the footstep bank plays a step on concrete (A-weighted, loudest
  20 ms, the takes measured: median -22.0 dBFS). The anchor is -15.8 dB.
- Cost. Rendered once per key on a worker (like the door models), never in a mixer callback: a few dozen to
  a hundred modes stepped exactly, at four times the mixer's rate only while anything touches. A cube or
  a bar 30 to 120 ms, a sheet or a bump into a panel 250 to 600 ms. A first hearing may wait up to 0.4 s
  for its render, as glass does; then the buffer is cached by its key.
- In the game. A bump (WallBumps) is now a body strike on what you walked into, as StruckThings.Describe
  reads its box: a stud wall's board between its studs over its cavity, a glass door loose in its latch,
  a fence's pale on its bolt, a vehicle's body panels, any thin box a plate, anything long a bar, anything
  else a block. Bumping a person is still the old impact of two bodies. Shift+E (/knock) with no door in
  reach knocks three times on the solid thing in front of you; /tap taps twice with a fingertip. A door
  keeps its own knock.
- Instruments: `--struck` (one strike, its modes and bands; `parts` shows each part alone), `--struck
  fit`, `--struck anchor`, `--struck renders`, `--materials`. Renders in inbox/struck-things-2026-10-10.

Open: the plaster wall bump is 10 to 15 dB short at 125 Hz to 1 kHz against a recorded body slam; the
car's rattle is busier than recorded ones; joined parts (section 8) are not modelled yet; a thing's support
when struck in the game is from its box only (resting or built), not what it stands on.

## 8. Things built from parts

- A built thing is parts, each with its material and shape, joined.
- Joined parts ring together: a struck tabletop rings through its legs; a joint adds damping, and a loose joint
  rattles (a contact that opens and closes, the same nonlinearity as the door's loose bar).
- Individual parts make no sound of their own; the assembly makes the sound when it is touched, struck, moved
  or driven, and each part contributes where it is: a strike on the glass of a door is heard from the glass,
  the rattle from the latch.
- Sound sources on a model have a place, a size and a directivity on it (an engine under the bonnet, a horn's
  mouth, a mower's deck under the engine): docs/GEOMETRY.md stage 4 and the editor's models. Cars already have
  this (memory: machines as parts); most other things do not.

## 9. Chemistry

A chemistry layer is possible later, as data: reactions with their ingredients, conditions (temperature,
contact, mixing), energy released or taken, and products. Combustion is one reaction already being modelled
(fuel and oxygen to heat, gas and ash). Others with clear physical consequences and sounds: a metal in acid
(fizzing gas), sodium in water (heat, hydrogen, a bang), rust (slow), alloys made by melting metals together,
gas mixtures reaching their flammable range (section 5.2). The sound comes from the consequences (gas
released, heat, a bang), not from the reaction itself. Full chemistry is enormous; the layer would start with a
small set of reactions that matter to play and grow from there.

## 10. Order of work

Agreed direction with Cody, 2026-10-10. Each step uses the one material table.

1. The material table: the properties in 2.2 for every existing material, with sources, and the families in
   2.3 started (common metals, alloys, stone and glass, woods, polymers, soils). Existing names keep working.
   Built 2026-10-10 (section 2.4; fb9868f9); no sound changed.
2. Struck things (section 7) for simple shapes, with a tap and knock in the builder, then bumps against walls,
   glass doors, fences and cars; fitted against recordings as the spec. Built 2026-10-10 (section 7.5;
   fb9868f9), heard the same day with notes; the polish waits (todo.md, Next, in order, item 7).
3. Fire driven by fuel, with water and rain putting it out and the fire's own local wind. Stage 1 built and
   approved by ear 2026-10-10 (docs/FIRE.md section 12); the fire's own wind is designed, not built, and
   stage 2 (aggregation, surface fire, structures) is in todo.md, "Fire, the rest".
4. Water draining over terrain, the cheap per-tile version (section 4.2), with the world tiles. Built
   2026-10-10, approved by ear the same day (docs/RUNNING_WATER.md 13; inbox/water-over-terrain-2026-10-10).
5. Weather as a system (todo.md, Next, in order, item 7; real weather for the real places in docs/REAL_WEATHER.md): rain, wind, wet roads, fuel moisture and fire
   tied together.
6. Wind acting on things (section 5.3): wires, gaps, flags, loose objects, all from the wind field. With 5,
   the first of the detail work after the sound library and geometry stages (todo.md).
7. Released gases (smoke, steam, fuel leaks), then chemistry.

## 11. Open questions

- How many materials to start the library with, and whether players can define new ones (properties typed in
  the editor, checked against physical limits).
- Wood's grain (direction-dependent stiffness): whether every wooden part carries a grain direction.
- How much of the shallow-water and gas simulation the server runs (authoritative) and how much clients run
  for sound only.
