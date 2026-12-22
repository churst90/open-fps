# The fleet: 1980s and 1990s vehicles, photo-realistic

The plan for graphics stage 6's bodies after 2026-12-19. Cody's request that day: traffic that looks like the 1980s
and 1990s with the occasional muscle car or antique; photo-realistic, with mirrors, door handles, chrome trim,
recesses and curves right for each era; good imported models kept and improved; real vehicles imported where the
licence allows; and makes of our own, so a street looks like many brands without copying any one.

## 1. What the bodies have today

Measured on main at 0a0f858a3 (docs/GRAPHICS.md 7.4 and its "as built" sections).
- Built bodies (`MeasuredBody`, `MeasuredBodies.json` "bodies"): the 1969-style coupe, the police saloon, and nine
  stand-ins (saloon, hatchback, estate, coupe, supercar, pickup, van, school bus, city bus). One lofted shell of 20
  points a ring; slots Panel, Door, Glass, Roof, Floor, Bumper, Grille, HeadLamp, TailLamp, Stripe, Interior,
  Indicator. Bumpers, grille and lamps are boxes on the ends. Door outlines are cut and swing open.
- Imported bodies (`ImportedBodies`, `tools/vehicles/bake.py`): twelve CC BY models (Charger LD widebody, Cadillac
  DeVille 1977-84, Caravan 1984-88, Corvette C7, Civic, the six of Comrade1280's pack, AE86). The bake drops
  badges, plates, mirrors, textures and wheels; doors are part of the panels and do not open.
- Missing on every vehicle: mirrors, door handles, chrome other than bumpers (window surrounds, drip rails, belt and
  rocker mouldings, grille surrounds), rub strips, number plates, wipers, aerials, exhaust tips, badges, panel gaps,
  and a cabin (seats, dashboard, wheel).
- Which body a vehicle wears is chosen by its preset, so every `i4_compact` on the street is the same car.

## 2. Makes of our own

Cody, 2026-12-19: brands of our own, different-looking, copying none. A group with several makes, as the real
carmakers had divisions, each with its own badge and its own design habits (grille, lamps, trim), so two saloons of
different makes on the same chassis still look different. Names are Cody's to choose (section 9); each is checked
against real car and truck makers, past and present, before it goes in. The group's own name, Openfield Motors (Cody's first idea was "Open Motors"), appears only where a parent company's would: the glass's etching, the credits.

The makes, Cody's choice on 2026-12-19 ("I like all of the names"), every one kept, each still to be checked against
real makers before its badge is made: Openfield Motors, the group; everyday saloons, hatchbacks, estates and minivans
Hartwell, Larkspur and Brightwater; muscle and performance Ironhawk, Hellbender and Stormcrow; luxury Ashcombe, Kingsmere
and Whitlock; trucks, SUVs and vans Anvil, Bulwark and Ridgeback; a Japanese-feeling import make Kazeno, Hoshida
and Aozora; a European-feeling one Lindholm and Valtora. "Calder" was left out: the city has a Calder Avenue. The checks of docs/VEHICLE_OUTLINES.md found two names in use by
recent vehicle companies, Open Motors (an electric-car platform) and Vandal (the Vandal One track car); Cody took
Openfield Motors and Hellbender in their place on 2026-12-20, both searched and found unused by any vehicle maker.
The other clashes found are old companies, a nickname or other trades, and those names stay.

Badges are drawn as geometry (a raised chrome or enamel shape on a base), not textures, so they catch light as a
real badge does; each make has one emblem and one wordmark style, and a model name on the boot lid where the era
put one.

**Emblems, checks and model names (2026-12-21).** The 17 emblems are our own simple geometric shapes, carried in
`MeasuredBodies.json` as a shape name and an enamel paint; none copies a real maker's badge. The checks below are
the shapes built for each make and the enamel in its `Badge` slot, then proposed model names chosen to fit each
make's kind of car. Each proposed name was searched for a real vehicle maker or model and found unused; the
collisions met in the search were rejected (Bramble Motors, Renault Ondine, Saker, Bellwether, Bellamy, Kaminari,
Cairn, Rook Design, STRiX eMotors and Citroën Squall), and Kumo and Sorairo appear only in an enthusiast game and
a caravan rental's name, not as a real vehicle maker or model.

| make | emblem (all on a chrome base) | enamel | wordmark | ornament | proposed model names |
|---|---|---|---|---|---|
| Hartwell | heart with a centre bar | red | standard | no | Ockham, Tarrow |
| Larkspur | wing with three feather steps | blue | wide | no | Quillon, Serein |
| Brightwater | rising half-sun over two horizon bars | gold | spaced | no | Tarn, Brume |
| Ironhawk | hawk head in profile with a beak point | red | narrow | no | Redoubt, Provost |
| Hellbender | flame with an inner tongue | orange | wide | no | Pyre, Kilnmark |
| Stormcrow | storm bolt with a folded wing | silver | narrow | no | Balefire, Skyshard |
| Ashcombe | ash leaf with a stem | green | spaced | yes | Eldergrove, Thornwick |
| Kingsmere | five-point crown with a base band | purple | standard | yes | Alderney, Ormolu |
| Whitlock | keyhole with a stem | white | wide | yes | Hearthstone, Thackeray |
| Anvil | anvil with a horn and feet | black | standard | no | Ballast, Shearwater |
| Bulwark | crenellated battlement | blue | narrow | no | Brindle, Redan |
| Ridgeback | three-peak ridge | green | wide | no | Coulter, Fell |
| Kazeno | three wind lines | teal | wide | no | Yumori, Suzuri |
| Hoshida | four-point star | gold | narrow | no | Tsukimi, Yugure |
| Aozora | cloud over a flat base | blue | spaced | no | Kumo, Sorairo |
| Lindholm | two-leaf sprig with a stem | green | standard | no | Skerry, Mellan |
| Valtora | V valley with a sun above it | red | wide | no | Vermiglia, Monteluce |

The checks against real badges: the heart is a plain heart, not a marque's; the wing is a stepped feather fan, not
Bentley's or Aston Martin's; the sun is a half-disc with two straight bars, not Nissan's or Datsun's; the hawk is
a side silhouette, not Pontiac's or Ford's bird; the flame is a two-tongued shape; the bolt is a single angular
zigzag, not Opel's; the leaf and sprig are single and paired pointed leaves; the crown, keyhole, anvil,
battlement, ridge, wind lines, four-point star, cloud and valley-sun are plain geometric marks with no ring,
letter or heraldic copy of a real maker's. Enamel colours are glossy paints in the paints table, with roughness
0.16 so a badge reads as glassy enamel beside the chrome.

## 3. The fleet mix

The city's traffic chooses a vehicle's body from the bodies that fit its preset's size class, by the vehicle's id,
the way the paint is chosen now (`Paints`): picture only, no wire change. A preset keeps its engine and its sound;
what changes is which of several bodies of its class it wears. Era shares for the city, Cody's request, not a
measured figure: 1980s about 45 %, 1990s about 40 %, 1960s-70s muscle cars and classics about 7 %, older antiques
about 2 %, newer (the kept imports) about 6 %.

Body types and their share of the city's cars and light trucks, estimates from the period's US sales mix, to be
replaced by a sourced registration figure when one is found:

| type | share | 1980s | 1990s |
|---|---|---|---|
| mid-size and full-size saloon | 30 % | boxy, rectangular sealed beams, chrome or 5-mph bumpers, optional vinyl landau roof | aero, flush composite lamps, body-colour fascias |
| compact and subcompact (hatch and saloon) | 18 % | small boxy hatch, black bumpers | rounded compact |
| pickup | 14 % | square body, chrome bumper and grille | rounded full-size and compact |
| estate | 6 % | woodgrain side panels, roof rack | aero estate |
| minivan | 8 % | first-generation box | jellybean |
| SUV | 7 % | two-door square SUV | four-door mid-size |
| sports coupe | 6 % | wedge with pop-up lamps | rounded coupe |
| luxury saloon | 5 % | long formal roof, opera windows, wire wheel covers | |
| taxi, police, delivery van | 6 % | 80s police saloon, taxi saloon | step van |

## 4. What makes a body look real

The checklist each body is built and checked against. Figures come from docs/VEHICLE_SOURCES.md (the research of
2026-12-19) with their sources; nothing here is taken from a single photograph of one car.
- Shape: feature lines (the shoulder crease, the beltline's edge) as sharp creases, not smoothed away; wheel-arch
  lips; tumblehome; the bonnet's and boot's crown; recesses where a lamp, handle or plate sits in the panel.
- Panel gaps: shut lines 3 to 5 mm wide and a few mm deep round doors, bonnet, boot and fuel flap, so a panel reads
  as a panel.
- Glass: set into a rubber or chrome surround of its era, with the black ceramic frit band on flush-glazed 1990s
  cars; a tint; the cabin seen through it.
- Mirrors by era: chrome on a stalk or base on the door skin (1960s-70s), black plastic on the sail panel at the
  window's front corner (1980s), body-colour aero housings (1990s); the glass a real mirror, reflecting the scene.
- Door handles by era: chrome push-button and bar, pull-up flaps (black or chrome), recessed body-colour pulls;
  each in its recess, at its height above the sill.
- Chrome and trim: window surrounds, drip rails, belt and rocker mouldings, rub strips with their inserts, bumper
  blades or impact bumpers with rubber strips, grille surrounds, hood ornaments where the make has one.
- Lamps: the era's sealed-beam sizes (7 in and 5 3/4 in round, 200 by 142 and 165 by 100 mm rectangular) behind a
  chrome bezel, or flush composite lamps from the mid-1980s; a lens with its inner reflector, not a flat face.
- The small things: number plates (US 12 by 6 in) in their recess with a lamp, wipers parked at the screen's foot,
  an aerial, exhaust tips, mud flaps on trucks, the fuel flap, the badges.
- Cabin: seats, a dashboard, a steering wheel and a rear-view mirror, enough to read through the glass, in the
  era's materials (vinyl, velour, plastic).

## 5. The builder

One generator for every made body, an extension of `MeasuredBody`, not a new system.
- Sections in data per body (`MeasuredBodies.json`): the outline curves as now, at a finer step and more points a
  ring, plus named feature lines that the loft keeps as creases.
- Parts as their own meshes on anchors the outline names (a mirror's base point, a handle's centre, a plate's
  recess): each part kind is one parametric shape with its era's variants (`BodyParts`), shared by every body.
- New slots for the parts' materials: Chrome, Rubber, MirrorGlass, Plate, Badge, Trim (black plastic), each with its
  coat, so a livery can make a trim black or chrome.
- The make's style in data: its grille pattern, lamp kind, trim colour, badge, so a body names its make and the rest
  follows.
- Imported bodies get the same parts where they lack them: the bake keeps a model's own mirrors as the Mirror slot
  (they were dropped because they stand outside the physics width; the fit now measures without them), and adds
  handles, plates and badges from anchors in the bake table where a model has none.

## 6. Steps

Each step ends with stills from the lab (`--picture park=`), seen by Claude and described to Cody in words, the
guards and a note in changes.md. A sighted look (Sean) is welcome at any step.
0. Sources (done 2026-12-19, DeepSeek): docs/VEHICLE_SOURCES.md, the real vehicles we can import and the era
   references for mirrors, handles and trim; the 1980s and 1990s body figures and make checks: docs/VEHICLE_OUTLINES.md.
1. Parts on the bodies we have (built on the built bodies 2026-12-19, seen in stills 2026-12-20: `MeasuredBody`
   bodies have mirrors, handles, window chrome/black trim, plates, wipers and aerials; imported bodies keep their own
   mirrors and are still to come). The new slots and coats.
2. The builder's finer shape (done 2026-12-20, seen in stills 2026-12-21: mounted parts had drawn half their faces, fixed): panel gaps, recessed
   lamps, creases, arch lips and 1990s glass frit bands; docs/GRAPHICS.md "Stage 6, the finer shape, as built".
3. The five 1980s bodies (done 2026-12-20, seen in stills and corrected 2026-12-20): the boxy saloon (with and
   without the landau roof), the small hatch, the woodgrain estate, the square-body pickup, the 1980s police
   saloon. Body chosen per vehicle by class.
4. The makes (done 2026-12-21, not yet seen in stills: no display; `MeasuredBody` makes table, per-vehicle make
   choice and police fleet make, grilles, emblems and stroke-font wordmarks, make trim and bumper habits, luxury
   bonnet ornament; docs/GRAPHICS.md "Stage 6, the makes, as built").
5. The 1990s bodies (done 2026-12-20, seen in stills 2026-12-20: aero saloon and compact rounded in plan): the aero saloon, the minivan
   (outline only, listed on no preset), the compact, the sports coupe with pop-up lamps, the rounded pickup.
   Body chosen per vehicle by class; bumpers take the vehicle's paint.
6. Cabins (done 2026-12-21, not yet seen in stills: no display; seats, dashboard, console, door cards, steering
   wheel, rear-view mirror, carpet, headliner, parcel shelf, colour-keyed textured trim and the nine imported
   bodies' fitted cabins; docs/GRAPHICS.md "Stage 6, the cabins, as built").
7. Real vehicles from docs/VEHICLE_SOURCES.md, imported in the order Cody picks, the antiques first among them.
8. The rest of the mix: SUVs, luxury saloon, taxi, the occasional muscle car.
9. The tractor unit (`diesel_truck`, the "Tunnel truck" on x=3), its own detailed body after the cabins (same files):
   done 2026-12-22, not yet seen in stills (no display), docs/GRAPHICS.md "Stage 6, the tractor, as built". The
   long-nosed 1987 Anvil tractor has its cab, flat-top sleeper, fuel and air tanks, battery box, steps, grab
   handles, stack, air cleaner, fifth wheel, deck, coils, mud flaps, quarter fenders, 22.5 in Budd wheels and
   dual drive tandem; fleet-white and owner-operator liveries with a side stripe are chosen by vehicle id.
10. A trailer (decision 5): its own physics, sound and wire step, planned before it is built.
    Planned in docs/TRAILER.md: figures and sources, the follower law, world and wire, sound, picture, stages and decisions.
    Cody answered its decisions 2026-12-22: 48 ft empty dry van, own truck starts bobtail and hitches later, tunnel truck on a loop with the first trailer, reverse and opening or roll-up doors and a reefer later.

Tyres (2026-12-21): each sidewall is now a curved section from bead to shoulder instead of one flat ring. Cody's
F9 of a pickup on 21 December showed tan tyres: the rubber is carbon black (0.023), and the lab drew the same tan
(85,82,69 against the game's 80,76,63) once set to that day; the low winter sun behind the eye lights a vertical
sidewall about twice as strongly as the road, and rough rubber's sheen at that angle doubles its diffuse share, so a
flat sidewall came out as one even tan disc. The curved section shades from a lit shoulder to a dark lower bulge.

## 7. What does not change

Bodies are drawn only: the wire hash and the door fingerprint do not move, and nothing heard changes. A new body
type that needs its own chassis or engine (a minivan, an SUV) gets a preset in its own step, which does change the
physics and sound and is said so there.

## 8. Rules kept from before

- No maker's badge, name or logo; a real shape used as a body style only (Cody, 2026-12-11).
- Never trace or measure the NC, ND or ripped models (Cody, 2026-12-13); licences CC0, public domain or CC BY only,
  credited in THIRD_PARTY_NOTICES.md.
- Generated bodies are homages, not replicas: a period's shared vocabulary is free, each car's signature
  combination is changed.

## 9. Decisions for Cody

1. The makes' names: answered 2026-12-19, all of them (section 2).
2. The era shares and type mix of section 3: answered 2026-12-19, as written ("continue with the plan as you outlined").
3. Which real vehicles to import first, once docs/VEHICLE_SOURCES.md is in.
4. The tractor's layout: answered 2026-12-21, the long-nosed American look ("option 2, the american look"). Its
   profile had been 6.4 m long with the front axle at +3.5 m and the drive tandem at -2.35 and -3.65 m (a 6.5 m
   wheelbase), so the wheels stood outside both ends, and its sound was a cab-over's. Now 8.5 m long on the same axles
   (0.75 m of bumper ahead of the front axle, 1.25 m of frame behind the tandem), 2.85 m to the roof of a day cab with a
   60 in flat-top sleeper, 120 in bumper to back of cab (the Kenworth W900B's and Freightliner FLD120's standard
   hood), the engine under a fibreglass bonnet (`EngineBaySpec.LongNose`, heard in front like a car's bay), the stack
   behind the sleeper. The truck's voice at a 50 km/h cruise rose 0.5 dB in the middle band and 0.6 dB at the top;
   it waits on Cody's ear. Today's profile still counts 18 tyres, a trailer's eight among them.
5. A trailer: answered 2026-12-21, yes. Articulated on the fifth wheel, its own collider, its eight tyres moved
   from the tractor's count to its own, its own sound. A physics, sound and wire step of its own.
