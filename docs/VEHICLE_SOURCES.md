# Vehicle sources: real car models we may import, and era references for mirrors, handles and trim

Research for graphics stage 6, done 2026-12-19 on branch `vehicle-sources`. It answers two questions: (a) which
real vehicles have 3D models we may put in the MIT game, including commercial use; (b) how mirrors, handles, trim,
lamps and small fittings looked by era, so the generated bodies get them right. No model file was downloaded.

## What counts, and how the licences were checked

Usable: CC0, public domain, CC BY 4.0 or CC BY 3.0 (credit in `THIRD_PARTY_NOTICES.md`). Not usable: CC BY-NC,
CC BY-ND, CC BY-SA (share-alike conflicts with MIT for the library), "editorial use", "personal use", Sketchfab's
"Standard" or "Editorial" store licences, anything with no stated licence, and anything plainly ripped from a
commercial game. Every usable entry below is either CC0/CC BY 4.0 or another listed open licence, as stated on the
model's own record or page.

How each licence was checked:

- Sketchfab: the search was restricted to downloadable models with `license=by` or `license=cc0` through
  `api.sketchfab.com/v3/search`; each listed model's licence was then read from that model's own API record
  `api.sketchfab.com/v3/models/<uid>`, which shows `label: "CC Attribution"`, `fullName: "Creative Commons
  Attribution"`, requirements "Author must be credited. Commercial use is allowed." and licence URL
  `http://creativecommons.org/licenses/by/4.0/` (CC BY 4.0), or the equivalent CC0 record. The Sketchfab viewer
  HTML pages returned an empty body on webfetch for all new entries (JavaScript-rendered), so the page's visible
  "License:" line could not be read for them; the API record is the model's own record, not a search snippet. One
  already-banked model page ("1980s Cadillac") did load early in the run and showed "License: CC Attribution".
  This page-load limit is repeated under "What could not be checked".
- BlendSwap: each blend page was read and its licence label recorded (`CC0 1.0` or `CC-BY 4.0`); the Fan Art flag
  was checked because BlendSwap Fan Art cannot be used commercially.
- Kenney and OpenGameArt: the asset page's licence line was read (`CC0`).
- Smithsonian 3D, Poly Haven, Wikimedia Commons, NASA 3D, Blender demo files: catalogues/APIs were searched; the
  results are under "Other open sources".

Counts, triangle and vertex figures, archive formats, texture/material counts and descriptions come from each
model's own record or page. Contents are only what the description or tags state; most pages do not list separate
parts, so "not stated" is used freely. No preview image was inspected (no sighted check), so detail ratings rest
on triangle/vertex counts, material and texture counts, tags, file formats and the description, and say so.

Trademark: our bake removes badges, names and logos anyway. A CC licence covers the model author's copyright, not
the maker's trademarks or trade dress; entries note shape-level trade-dress risks without claiming legal
certainty. Antique and defunct makers (Ford Model T, Duesenberg, Packard, Studebaker, Tucker) are the least likely
to raise trade-dress claims.

Already in the game bank (`tools/vehicles/bake.py`, credited in `THIRD_PARTY_NOTICES.md`), not counted below:
takeover's "Dodge Charger SRT Hellcat | High Quality" (2015-on Charger), scorpion81's "1980s Cadillac" (1980s
Fleetwood Brougham; 1.8M faces, 923k verts, CC BY 4.0), Luquita's "Dodge Mini Ram Van 1984", Harri3D's "Corvette
Stingray" (C7), Aldios' "Honda civic" (10th gen), Comrade1280's "Generic passenger car pack" (ten low-poly cars,
six baked) and Raain86's "Toyota GT Apex Trueno AE86 stock JDM". All CC BY 4.0.

Formats note: every Sketchfab entry below offers GLB, glTF, source and USDZ archives unless the row says otherwise
(Sketchfab's own `archives` list; `source` is the uploader's original format, whose extension is not stated).
BlendSwap entries are `.blend` files.

---

# Part A: real vehicles we can import

## Before 1930 (antique): 5 usable

| Real vehicle (years) | Model, author, URL | Licence | Faces / verts | Includes (as page states) | Detail (basis) | Trademark note |
|---|---|---|---|---|---|---|
| Ford Model T (1908-1927; years not stated on page) | "Ford Model T v2 Downloadable" — Libau Media (robinmikart) — https://sketchfab.com/3d-models/ford-model-t-v2-downloadable-028ff3c03a284216801eb05623c5b2a3 | CC BY 4.0 (model record) | 42,890 / 26,033; 10 materials, 1 texture | third remake for author's game; parts not stated | 3/5 — 42.9k faces, 10 materials, only 1 texture | Ford mark active; historic Model T shape unlikely trade dress; badges removed |
| Ford Model A (1928-1932) | "Ford Model A downloadable" — Libau Media (robinmikart) — https://sketchfab.com/3d-models/ford-model-a-downloadable-a47c505c928c4706b32231ac4c8f802a | CC BY 4.0 (model record) | 38,262 / 20,987; 15 materials, 1 texture | described as a base for 4-door, open-top, truck and bus variants; parts not stated | 3/5 — 38.3k faces, 15 materials, 1 texture | 1928-32 shape; low risk after Ford badge/script removal |
| 1928 Chevrolet Tudor | "1928 Chevy Tudor" — Libau Media (robinmikart) — https://sketchfab.com/3d-models/1928-chevy-tudor-875f36225e0b416e97c49176d1d30c91 | CC BY 4.0 (model record) | 59,783 / 33,351; 27 materials, 28 textures; 1 animation | parts not stated; tagged 1920s/antique | 4/5 — 59.8k faces, 27 materials, 28 textures | antique 1928 Chevrolet; low risk after bowtie/name removal |
| Ford Model T (year not stated) | "Ford T" — diegor_12 — https://sketchfab.com/3d-models/ford-t-3f601062f25f4987abf18a089e66fbb7 | CC BY 4.0 (model record) | 57,332 / 29,509; 3 materials, 16 textures | says bodywork and spoked wheels recreated; other parts not stated | 4/5 — 57.3k faces, 16 textures, only 3 materials | antique Model T; low risk after badge removal |
| Volvo PV4 (1920s tags; 1927-1929) | "Volvo PV4 V2 Downloadable" — Libau Media (robinmikart) — https://sketchfab.com/3d-models/volvo-pv4-v2-downloadable-4ee791d8d2de47c5ba1b132db990da77 | CC BY 4.0 (model record) | 26,714 / 15,229; 9 materials, 2 textures | described as a low-poly remake of an earlier ~220k-tri model; parts not stated | 3/5 — 26.7k faces, deliberately reduced below 30k | 1920s PV4 shape historic; low risk after badge removal |

No complete Duesenberg, Packard or pre-1930 Studebaker usable model was found: Duesenberg searches gave only a wheel
template; Studebaker gave two wreck scans (see rejected). A Rolls-Royce search returned HTTP 408 and a later
Phantom search only modern cars; no pre-1930 Rolls-Royce candidate.

## 1930-1959: 6 usable

| Real vehicle (years) | Model, author, URL | Licence | Faces / verts | Includes (as page states) | Detail (basis) | Trademark note |
|---|---|---|---|---|---|---|
| 1955 Packard Patrician ("based on") | "1955 American Sedan (Packard based) FREE" — Libau Media (robinmikart) — https://sketchfab.com/3d-models/1955-american-sedan-packard-based-free-28d583f8d4bd4ce39dac2869fb77a197 | CC BY 4.0 (model record) | 68,589 / 38,716; 20 materials, 28 textures; 6 animations | about 70k tris; low-poly tyres/wheels; non-triangulated; "initial version without joint objects"; zip has textures and `.blend` | 4/5 — 68.6k faces, 28 textures; wheels low-poly | Packard defunct (1958); low risk after script/crest removal |
| 1951 Studebaker Starlight Coupe (Bullet-Nose) | "Studebaker - Car Model" — Allie2k — https://sketchfab.com/3d-models/studebaker-car-model-c7578ec0f82043e6b392fcdf9b00c743 | CC BY 4.0 (model record) | 70,910 / 36,666; 14 materials, 1 texture | "simplistic interior", "highly realistic exterior", wheel meshes separate and spinnable | 4/5 — 70.9k faces, explicit interior and separate wheels, 1 texture | Studebaker defunct (1966); distinctive bullet nose is historic; badges removed |
| 1954-1957 Mercedes-Benz 300 SL Gullwing (W198) | "Mercedes-Benz 300 SL Gullwing" — Lexyc16 — https://sketchfab.com/3d-models/mercedes-benz-300-sl-gullwing-505241c829c540a4921533000736904e | CC BY 4.0 (model record) | 96,160 / 49,068; 14 materials, 3 textures | description is model history only; parts not stated | 4/5 — 96.2k faces, 14 materials, 3 textures | Mercedes active; gullwing silhouette, star and grille could be trade dress; treat shape with caution |
| 1959 Cadillac Eldorado Biarritz | "Cadillac" — Gary (bandicooty1) — https://sketchfab.com/3d-models/cadillac-9be2e620c66541d6a1c6493812db2704 | CC BY 4.0 (model record) | 298,640 / 139,873; 21 materials, 6 textures | description only names a 1959 Eldorado Biarritz; parts not stated; 2014 upload | 5/5 — 298.6k faces, 21 materials | Cadillac/GM active; crest, tailfins and grille styling caution; remove emblems |
| 1938/39 Ford-Vairogs (model not stated) | "FREE 1938/39 Vairogs v.2 (new version)" — Libau Media (robinmikart) — https://sketchfab.com/3d-models/free-193839-vairogs-v2-new-version-e3a9b187643c4bbb84c485b1dd2a53a3 | CC BY 4.0 (model record) | 79,324 / 43,997; 18 materials, 27 textures | description is Ford-Vairogs history; rework; parts not stated | 4/5 — 79.3k faces, 27 textures, staff-picked | Ford-Vairogs defunct; 1930s Ford-derived shape historic; low risk after badges removed |
| 1930s Volvo PV654 Sedan (used as taxis in Sweden) | "Volvo PV654 Sedan Free v2" — Libau Media (robinmikart) — https://sketchfab.com/3d-models/volvo-pv654-sedan-free-v2-65f8f21ef0824e62b9fe36d17ebd8b99 | CC BY 4.0 (model record) | 47,458 / 25,049; 16 materials, 5 textures | 6-cylinder 4-door 6-seater; description history; parts not stated | 3/5 — 47.5k faces, 16 materials, 5 textures | 1930s Volvo shape historic; low risk after badge removal |

## 1960s-1970s (muscle and classics): 5 usable

| Real vehicle (years) | Model, author, URL | Licence | Faces / verts | Includes (as page states) | Detail (basis) | Trademark note |
|---|---|---|---|---|---|---|
| 1969 Ford Mustang Mach 1 (year from tag) | "Ford Mustang Mach 1" — BaldGuyMartin — https://sketchfab.com/3d-models/ford-mustang-mach-1-fd8d342bb5ad45a999c5908fa0311b58 | CC BY 4.0 (model record) | 398,184 / 209,447; 17 materials, 36 textures | school project in Blender, textured in Substance Painter; parts not stated | 5/5 — 398k faces, 36 textures up to 4096 | Ford active; Mustang/Mach 1 names, pony and grille are marks/trade dress; remove all |
| 1969 Chevrolet Camaro COPO | "1969 Copo Camaro Chevy" — Kryox Shade (kryoxshade) — https://sketchfab.com/3d-models/1969-copo-camaro-chevy-523cd491be494b76a665029c20000336 | CC BY 4.0 (model record) | 1,428,800 / 715,710; 24 materials, 9 textures | "Modeled in Blender"; no part list | 5/5 — 1.43M faces, 24 materials; very heavy | Chevrolet/GM active; Camaro/COPO names, bowtie and badges; shape caution |
| 1969 Dodge Charger | "Dodge Charger 1969" — Ilya_1392 — https://sketchfab.com/3d-models/dodge-charger-1969-5d0a26841d5145289b72b7198469d872 | CC BY 4.0 (model record) | 138,079 / 77,906; 4 materials, 17 textures | game model, low-poly, optimised for modern game engines; parts not stated | 4/5 — 138k faces, 17 textures, 4 materials | Stellantis/Dodge active; Charger name, badges, grille styling; shape caution |
| 1975 Porsche 911 (930) Turbo | "FREE 1975 Porsche 911 (930) Turbo" — Lionsharp Studios (lionsharp) — https://sketchfab.com/3d-models/free-1975-porsche-911-930-turbo-8568d9d14a994b9cae59499f0dbed21e | CC BY 4.0 (model record) | 241,265 / 133,458; 14 materials, 33 textures (27 in GLB) | game-ready ~200k tris plus ~40k-tri ClearCoat; Pirelli P7 Cinturato tyres, 16 in Fuchs rims; parts not stated | 5/5 — 241k faces, 33 textures, specific tyre/rim detail | Porsche active; 911 silhouette, whale-tail, Fuchs wheels protected; page itself says design copyright belongs to Porsche AG — highest caution |
| Datsun 280Z (Nissan S30, 1975-1978; years not stated) | "[FREE] Datsun 280Z" — Martin Trafas (TinoD2) — https://sketchfab.com/3d-models/free-datsun-280z-0789ab2ece9442de94b3c41595e0ecbd | CC BY 4.0 (model record) | 106,812 / 59,100; 15 materials, 33 textures | links additional `.blend/.obj/.fbx` and textures; parts not stated | 4/5 — 106.8k faces, 33 textures, staff-picked | Nissan active; Datsun/Nissan/Z marks; Z fastback shape caution; badges removed |

## 1980s: 13 usable

| Real vehicle (years) | Model, author, URL | Licence | Faces / verts | Includes (as page states) | Detail (basis) | Trademark note |
|---|---|---|---|---|---|---|
| BMW M3 E30 (1986-1991) | "[FREE] BMW M3 E30" — Martin Trafas (TinoD2) — https://sketchfab.com/3d-models/free-bmw-m3-e30-ac3c7013434e403e8faff87948caf422 | CC BY 4.0 (model record) | 117,261 / 64,095; 15 materials, 25 textures | flared arches, front spoiler, rear wing; other parts not stated | 5/5 — 117k faces, 25 textures up to 4096 | BMW active; roundel, kidney grille and M3 badges; kidney grille trade dress; remove badges |
| Audi Quattro S1 (Group B rally; years not stated) | "Audi Quattro S1" — TonyWony — https://sketchfab.com/3d-models/audi-quattro-s1-402697365eaa41a68a543b71d0e0bfa8 | CC BY 4.0 (model record) | 46,562 / 24,273; 1 material, 5 textures | "textured in the group b rally racing"; parts not stated | 4/5 — 46k faces but 1 material, sparse description | Audi rings/Quattro script/livery; remove badges/decals |
| Volkswagen Golf Mk2 (1983-1992) | "Volkswagen Golf Mk2" — Neo_minigan (neominigan) — https://sketchfab.com/3d-models/volkswagen-golf-mk2-23e8f278995448e7be905b0777a31529 | CC BY 4.0 (model record) | 1,854,262 / 1,132,942; 28 materials, 28 textures | tags photoscan/photogrammetry; description is history; parts not stated | 5/5 — 1.85M-face scan, but scan topology | VW roundel/Golf badging; hatch shape generic; badges removed |
| Toyota Sprinter Trueno AE86 Zenki (1983-1987) | "Toyota AE86 Sprinter Trueno Zenki" — Martin Trafas (TinoD2) — https://sketchfab.com/3d-models/toyota-ae86-sprinter-trueno-zenki-a5737bf3cc9b4179a6e5ebe173ff70d9 | CC BY 4.0 (model record) | 706,225 / 367,340; 21 materials, 38 textures | description says interior included, doors not completely modelled; other parts not stated | 5/5 — 706k faces, 38 textures | Toyota/Trueno marks; pop-up lamp shape; different upload from the bank's AE86; badges removed |
| Porsche 911 (930) Turbo 1975 (1975-1989) | "Porsche 911 (930) Turbo 1975" — Lexyc16 — https://sketchfab.com/3d-models/porsche-911-930-turbo-1975-de1ffd344c41481892511f7fd332c136 | CC BY 4.0 (model record) | 61,232 / 34,295; 13 materials, 5 textures | description history only; parts not stated | 4/5 — 61k faces, only 5 textures up to 1024 | Porsche shape/trade-dress caution; remove crest and Turbo script |
| Volvo 240 (240GL and Turbo; years not stated, 1980s tags) | "Volvo 240 styled sedan car downloadable" — Libau Media (robinmikart) — https://sketchfab.com/3d-models/volvo-240-styled-sedan-car-downloadable-66697669831b47cea7874fc8c4544e74 | CC BY 4.0 (model record) | 63,396 / 34,238; 12 materials, 2 textures | two versions (240GL wheel covers, Turbo five-spoke), all objects separate, not rigged; other parts not stated | 4/5 — 63k faces, 12 materials | Volvo badge and grille slash; badges removed |
| Ford Sierra RS500 Cosworth (1987) | "ford Cosword 500 Rs" (typo on page) — Azzwert (mihailov14123) — https://sketchfab.com/3d-models/ford-cosword-500-rs-46b8921971c345098e07cfa309de08e8 | CC BY 4.0 (model record) | 148,176 / 96,224; 45 materials, 33 textures | RS500 engine/homologation history; parts not stated | 4/5 — 148k faces, 45 materials | Ford oval, Cosworth/RS500 decals; remove badging |
| Chevrolet Camaro IROC-Z (1982-1992) | "Chevrolet Camaro IROC-Z" — Randomness (throwbackthursdaymodels) — https://sketchfab.com/3d-models/chevrolet-camaro-iroc-z-091551ed13de40b59a39f3937114d6f4 | CC BY 4.0 (model record) | 68,838 / 41,171; 40 materials, 19 textures | description is third-generation history; parts not stated | 4/5 — 69k faces, 40 materials, 19 textures | Chevrolet bowtie and IROC-Z decals; remove badging |
| LADA 2107 | "LADA 2107" — tiunov.se — https://sketchfab.com/3d-models/lada-2107-31201f80892b404a8e49c272490a664c | CC BY 4.0 (model record) | 105,221 / 67,688; 16 materials, 2 textures | description empty | 4/5 — 105k faces, 2 textures only | Lada/VAZ marks; badges removed |
| Lada 2107 | "Lada 2107" — Aslan (Aslan_) — https://sketchfab.com/3d-models/lada-2107-55bd23c141284e758e4eacc01df14037 | CC BY 4.0 (model record) | 106,997 / 60,025; 35 materials, 10 textures | description only a note on view configuration | 4/5 — 107k faces, better textures than the other 2107 | Lada/VAZ marks; badges removed |
| Trabant 601-type bakelite car (year not stated) | "Trabant bakelite car" — 3dhdscan — https://sketchfab.com/3d-models/trabant-bakelite-car-d907bcd7b796449eb8d00615357445af | CC BY 4.0 (model record) | 93,323 / 47,039; 2 materials, 6 textures | photogrammetry from 1,143 photos, rough first scan; description admits missing interior parts | 4/5 — 93k faces, scan; 6 textures | defunct Trabant; badges removed |
| Saab 900 combi GLE 1979 | "Saab 900 combi GLE 1979" — Nieve5677 (niev) — https://sketchfab.com/3d-models/saab-900-combi-gle-1979-a4adffbfe10247dd8f1ea47e6ab946eb | CC BY 4.0 (model record) | 658,212 / 378,471; 17 materials, 0 textures | description empty; untextured | 3/5 — 658k faces but 0 textures | Saab defunct; badges removed |
| Volkswagen Golf Mk1 (Tuning) | "Volkswagen Golf mk1 [Tuning]" — Black Snow (BlackSnow02) — https://sketchfab.com/3d-models/volkswagen-golf-mk1-tuning-191d4905f1274cee8539a39a0a672fd9 | CC BY 4.0 (model record) | 249,891 / 134,947; 40 materials, 9 textures | description empty; tuned variant, not stock | 3/5 — 250k faces, tuned, no description | VW/Golf marks; modified body |

## 1990s: 9 usable

| Real vehicle (years) | Model, author, URL | Licence | Faces / verts | Includes (as page states) | Detail (basis) | Trademark note |
|---|---|---|---|---|---|---|
| Toyota Supra Mk IV (1994 per title) | "Toyota Supra MK IV (1994)" — Martin Trafas (TinoD2) — https://sketchfab.com/3d-models/toyota-supra-mk-iv-1994-eb9bb1eb41db431cb078088ae1ce45f8 | CC BY 4.0 (model record) | 261,968 / 137,310; 17 materials, 29 textures | description only a joke and ArtStation links; parts not stated | 5/5 — 262k faces, 29 textures | Toyota/Supra marks and rear wing; badges removed |
| Mazda Miata MX-5 (generation not stated) | "Mazda Miata mx-5" — Black Snow (BlackSnow02) — https://sketchfab.com/3d-models/mazda-miata-mx-5-e074e29ccc3847dca74ed5e9cb92d3e7 | CC BY 4.0 (model record) | 414,524 / 226,964; 50 materials, 9 textures | description empty | 4/5 — 414k faces, 50 materials, only 9 textures | Mazda/MX-5 marks; badges removed |
| Honda NSX (1990) | "Honda NSX 1990" — Lexyc16 — https://sketchfab.com/3d-models/honda-nsx-1990-1cc15628a00a4739a6b6c01128927c8d | CC BY 4.0 (model record) | 101,006 / 53,205; 20 materials, 4 textures | made in Blender 2.90; parts not stated | 4/5 — 101k faces, 20 materials, 4 textures | Honda/Acura badge and NSX lettering; badges removed |
| Fiat Punto GT (1995) | "(FREE) 1995 Fiat Punto GT" — Lionsharp Studios (lionsharp) — https://sketchfab.com/3d-models/free-1995-fiat-punto-gt-48db6facb4b64e99b60f36b8c01185e1 | CC BY 4.0 (model record) | 35,168 / 19,818; 9 materials, 20 textures | modelled in Blender 2014, textured in Photoshop; also glTF-AR; parts not stated | 4/5 — 35k faces, 20 textures up to 4096 | Fiat/Punto marks; badges removed |
| Honda Civic Ferio EK (model year 2000) | "Honda Civic Ferio EK 2000" — Merc_TV (szymonpasterczyk) — https://sketchfab.com/3d-models/honda-civic-ferio-ek-2000-b0c754a1aff24e31bcf8a8df7c92d721 | CC BY 4.0 (model record) | 514,755 / 280,633; 67 materials, 20 textures | description empty | 4/5 — 515k faces, 67 materials, no description | Honda/Civic/Ferio marks; badges removed; not the bank's 10th-gen Civic |
| Renault Clio Williams (1993) | "Renault Clio Williams" — Mona x Supercars (Car2022) — https://sketchfab.com/3d-models/renault-clio-williams-1dad7e4438c74f3b8bac1ab72acd78ed | CC BY 4.0 (model record) | 238,326 / 125,493; 14 materials, 23 textures | description gives 1993 hatchback specs; provenance not stated, tags unity | 4/5 — 238k faces, 23 textures; verify provenance before use | Renault/Williams marks; badges removed |
| Mazda Miata MX-5 NA | "Mazda Miata MX-5 NA" — Lexyc16 — https://sketchfab.com/3d-models/mazda-miata-mx-5-na-d51fcd44b74f4daf8012c41e0400c041 | CC BY 4.0 (model record) | 52,340 / 27,786; 12 materials, 1 texture | "Maded in blender 2.82a" | 3/5 — 52k faces, 1 texture; simpler than Black Snow's Miata | Mazda/MX-5 marks; badges removed |
| BMW E36 | "Imperfect Black BMW E36" — Xali — https://www.blendswap.com/blend/24561 | CC-BY 4.0 (read on blend page) | body almost 19,000 faces, not subdivided; `.blend` 34.4 MB | no underside; interior not stated; comments request one | 3/5 — body ~19k faces, no underside | BMW E36 shape; badges not stated |
| Peugeot 205 (low-poly fallback only) | "Vehicle - Peugeot 205" — Thcyrax (thcyrax) — https://sketchfab.com/3d-models/vehicle-peugeot-205-527949cddab34ea4b3b334b9a137d1be | CC BY 4.0 (model record) | 2,592 / 1,327; 1 material, 1 texture | description only links; shadeless low-poly | 1/5 — 2,592 faces; listed only because no detailed 205 was found | Peugeot marks; low-poly |

## 2000s on: 7 usable

| Real vehicle (years) | Model, author, URL | Licence | Faces / verts | Includes (as page states) | Detail (basis) | Trademark note |
|---|---|---|---|---|---|---|
| Ford Mustang GT (2005-2009) | "2005 Ford Mustang GT" — Ricy (ngon_3d) — https://sketchfab.com/3d-models/2005-ford-mustang-gt-26b6b60cf2804370ac3c64424242dc1f | CC BY 4.0 (model record) | 82,135 / 47,180; 71 materials, 41 textures | description says GT version of author's 2005 Mustang; parts not stated | 4/5 — 82k faces, 71 materials, 41 textures | Ford oval, pony and GT emblems; S197 retro shape has trade-dress value |
| 2001 Ford Crown Victoria Police Interceptor (CVPI P71) | "2001 Crown Victoria Police Interceptor Game Prop" — 8sianDude (haoliu95) — https://sketchfab.com/3d-models/2001-crown-victoria-police-interceptor-game-prop-9f30d360cee343efb5a441978ddb57bd | CC BY 4.0 (model record) | 42,420 / 23,844; 7 materials, 36 textures | Blender model for an L4D2 mod, 2k materials, lightbar "based on Federal Signal Vector", "loosely modelled on 2001 Crown Victoria"; parts not stated | 3/5 — author calls it low-poly game prop, approximate proportions | Ford oval/CVPI markings; Federal Signal Vector lightbar is a third-party product design; neutralise/remove |
| 2009 Dodge Charger SRT8 | "2009 Dodge Charger SRT8 F5" — DisneyCars (supercarmodels) — https://sketchfab.com/3d-models/2009-dodge-charger-srt8-f5-275e188f3a604c11b3be998408e0d67e | CC BY 4.0 (model record) | 32,986 / 18,974; 12 materials, 11 textures | description empty; provenance not stated | 3/5 — 33k faces, textures capped 512px, no description | Dodge crosshair grille and SRT8 badge; crosshair grille is trade dress; provenance weak |
| Jeep Wrangler (generation/year not stated) | "Jeep Wrangler 3D Model" — Suyog modak (Suyogmodak) — https://sketchfab.com/3d-models/jeep-wrangler-3d-model-531f120594d946be8cd9d87b5095f856 | CC BY 4.0 (model record) | 892,670 / 449,884; 20 materials, 8 textures | made in Maya, textures in Substance Painter/Photoshop; parts not stated | 5/5 — 893k faces, 20 materials | Jeep seven-slot grille and round headlamps are registered trade dress; shape-level risk |
| Hummer H1 (year not stated) | "Hummer H1 (Retry School)" — Voxel_CG (voxel_cg) — https://sketchfab.com/3d-models/hummer-h1-retry-school-580511d3b2df43f2bd2edda79655428c | CC BY 4.0 (model record) | 725,315 / 354,938; 12 materials, 0 textures | description empty; tags glass, armored, military; untextured | 4/5 — 725k faces, 0 textures | Hummer H1/HMMWV shape and vertical-slot grille strong trade-dress concern |
| 2001 Toyota Tacoma Double Cab Limited | "Toyota Tacoma Double Cab Limited 2001" — Nieve5677 (niev) — https://sketchfab.com/3d-models/toyota-tacoma-double-cab-limited-2001-b924067a9344490b836d5cdd04308f9c | CC BY 4.0 (model record) | 947,216 / 572,563; 19 materials, 0 textures | description empty; untextured | 3/5 — 947k faces, 0 textures | Toyota/Tacoma marks; badges removed |
| Aston Martin Rapide | "Aston Martin Rapide cycles" — natholas — https://www.blendswap.com/blend/4505 | CC0 1.0 (read on blend page) | polycount not stated; `.blend` 1.00 MB | basic interior, animated; comments flag right-side doors unless mirror modifier active | 2/5 — very small 1 MB file, basic | Aston Martin Rapide shape; badges not stated |

## Commercial vehicles (trucks, buses, vans, taxis, police): 11 usable

| Real vehicle (years) | Model, author, URL | Licence | Faces / verts | Includes (as page states) | Detail (basis) | Trademark note |
|---|---|---|---|---|---|---|
| 2000s Ford Crown Victoria police car (inferred from tags; description does not name maker) | "Police car [police]" — SpatialNeglect (jeandiz) — https://sketchfab.com/3d-models/police-car-9166b13b6ae341f4bfc093edb71d74f4 | CC BY 4.0 (model record) | 256,420 / 129,657; 10 textures, GLB up to 4K | not stated | 5/5 — 256k faces, 4K textures | Crown Victoria shape/badge status not stated; remove markings |
| 2001 Ford Crown Victoria taxi (CVPI P71 per title/tags) | "2001 Crown Victoria Taxi Game Prop" — 8sianDude (haoliu95) — https://sketchfab.com/3d-models/2001-crown-victoria-taxi-game-prop-2429a825ff1646568e8e6e1453f9c501 | CC BY 4.0 (model record) | 33,922 / 19,126; 34 textures, 2K | not stated (game prop) | 4/5 — 34k faces, 34 textures | Ford name/badges/taxi livery; removed |
| Ural-4320 fire truck | "Ural4320 fire truck" — tnikita — https://sketchfab.com/3d-models/ural4320-fire-truck-2fe3fc190ae14c67a4f4ca22627619a3 | CC BY 4.0 (model record) | 65,211 / 58,657; 5 textures (10 in GLB, 2K) | description empty | 4/5 — 65k faces, 2K textures | Ural cab/body shape; badges not stated |
| School bus 3D scan (Williamsburg, NY per notes) | "School bus" — alban — https://sketchfab.com/3d-models/school-bus-d22d36e8883943cf8733120fde611c48 | CC BY 4.0 (model record) | 164,992 / 82,861; 1 texture at 4K | photogrammetry; interior not confirmed | 4/5 — 165k-face scan, scan topology | generic school bus shape; markings/badges not stated |
| M35 2½-ton 6x6 military cargo truck | "M35 2½-ton Cargo Truck (Raw Scan)" — Renafox (kryik1023) — https://sketchfab.com/3d-models/m35-212-ton-cargo-truck-raw-scan-10d8bfecd24c48519d4fd327b905edb0 | CC BY 4.0 (model record) | 2,500,000 / 1,249,874; 1 texture at 8K | raw photogrammetry scan; not game-ready | 5/5 visual fidelity, very heavy raw mesh | historical military truck; markings not stated |
| FSC Żuk van (Polish People's Republic era) | "(FREE) Żuk 3D model" — Lionsharp Studios (lionsharp) — https://sketchfab.com/3d-models/free-zuk-3d-model-bb4OJb5V4L0hgYjM3vtGvPB7ZMt | CC BY 4.0 (model record) | 11,771 / 6,149; 1 material, 4 textures | simple low-poly model; description gives history only | 3/5 — 11.8k faces, older low-poly | defunct FSC/Żuk; badges not stated |
| GMC Motorhome (reimagined front, 1970s-80s) | "FREE GMC Motorhome reimagined low poly" — Lionsharp Studios (lionsharp) — https://sketchfab.com/3d-models/free-gmc-motorhome-reimagined-low-poly-6hiH0iyDqXqtdD9wbqSbyLLhKmz | CC BY 4.0 (model record) | 43,401 / 23,461; 4 materials, 7 textures | redesigned front and other details, low-poly, designed for easy interior building, no baked normals, pre-PBR | 3/5 — 43k faces, author calls it low-poly | GMC name/badge; redesigned not accurate stock shape |
| DAF XF 105 truck with fictitious trailer | "DAF XF 105 - Truck" — Kartoffelphantom — https://www.blendswap.com/blend/17233 | CC-BY 4.0 (read on blend page) | polycount not stated; `.blend` 398 KB | low-poly truck and trailer; packed textures may need relinking | 3/5 — small low-poly file | DAF cab shape; badge/texture status not stated |
| Peterbilt 359 (author: "based on, not sure how accurate") | "Peterbilt 359" — thomaswornall — https://www.blendswap.com/blend/8115 | CC0 1.0 (read on blend page) | polycount not stated; `.blend` 5.87 MB | tags include trailer; contents not stated | 3/5 — 5.87 MB blend, author unsure of accuracy | Peterbilt shape; badges not stated |
| Volkswagen Type 2 T1 van | "VolksWagen old Van T1 Rigged & animated" — dj3dim — https://www.blendswap.com/blend/28688 | CC0 1.0 (read on blend page) | polycount not stated; `.blend` 25.9 MB | low-poly, rigged, animated | 3/5 — low-poly rigged | VW T1 design (iconic, possible trade-dress caution); badges not stated |
| Kaiser Jeep M725 military ambulance | "M725 Military Ambulance" — Renafox (kryik1023) — https://sketchfab.com/3d-models/m725-military-ambulance-fbeafdb305114e4eb331d1b69d5fe094 | CC BY 4.0 (model record) | 2,478 / 1,420; 1 material, 5 textures | gameready retopologised version with simple PBR textures of a scan | 2/5 — 2,478 faces, low-poly | Kaiser Jeep M725 shape; Jeep trade-dress caution |

## Motorcycles and scooters: 5 usable

| Real vehicle (years) | Model, author, URL | Licence | Faces / verts | Includes (as page states) | Detail (basis) | Trademark note |
|---|---|---|---|---|---|---|
| Yamaha Vino scooter | "Vino" — minghau — https://sketchfab.com/3d-models/vino-2205f4e69bc64df3aab03c71ab9d7492 | CC BY 4.0 (model record) | 95,599 / 49,484; 25 textures | not stated beyond Yamaha Vino | 5/5 — 95.6k faces, 25 textures, 4K in GLB | Yamaha Vino design; badges not stated |
| Yamaha FZ-09/MT-09-based naked street bike (aftermarket headlight, not stock) | "Three Cylinder Naked Street Bike" — Jamie Hamel-Smith (jamie3d) — https://sketchfab.com/3d-models/three-cylinder-naked-street-bike-0897a975845647919728095d117a6255 | CC BY 4.0 (model record) | 565,548 / 291,541; 47 materials, 0 textures | all-quad geometry, no textures | 5/5 geometry, needs materials | FZ-09/MT-09-based, not stock; badges not stated |
| Aprilia Mana 850 motorcycle | "Aprilia 850 Mana Motorcycle" — astrowhiz — https://www.blendswap.com/blend/19568 | CC0 1.0 (read on blend page) | 415,981 faces, 813,853 tris, 422,212 verts, 238 objects; `.blend` 9.93 MB | bare geometry, no materials/textures, subdivision modifiers only | 5/5 geometry, untextured | Aprilia design; badges not present (no textures) |
| 1983 BMW R80 custom cafe racer | "BMW R80 Mobster" — FullyCroisened — https://www.blendswap.com/blend/14012 | CC-BY 4.0 (read on blend page) | polycount not stated; `.blend` 7.91 MB | custom based on a Pipeburn-feature 1983 R80 | 4/5 — Staff Pick, detail from 7.91 MB blend | BMW R80-based custom; badges not stated |
| Vespa Primavera 125 ET3 (1976) | "Old Scooter" — Nadia Ribitis (ribitis) — https://sketchfab.com/3d-models/old-scooter-5e9b5072b2224ba982366490ad5f31d9 | CC BY 4.0 (model record) | 1,793 / 2,180; 2 materials, 7 textures | low-poly scooter | 2/5 — 1,793 faces, low-poly | Piaggio/Vespa design; badges not stated |

## Fictional/generic vehicles with usable licences (not real vehicles)

These are not real vehicles, so they are not counted above. They are useful as era-correct stand-ins with no
maker's design. All Daniel Zhabotinsky models are CC BY 4.0 (model records) and the author calls them generic.

| Subject | Model, author, URL | Licence | Faces / verts | Detail |
|---|---|---|---|---|
| 1970s-style US van ambulance | "Shvan '92 Ambulance [ambulance]" — DanielZhabotinsky — https://sketchfab.com/3d-models/shvan-92-ambulance-low-poly-model-2856dd3c61f940909dced9a5c0379484 | CC BY 4.0 | 25,943 / 15,609; 21 textures | 4/5 — 26k faces, 4K textures |
| 1970s NY-style taxicab | "Canyon '75 Taxi [taxi]" — DanielZhabotinsky — https://sketchfab.com/3d-models/canyon-75-taxi-low-poly-model-9e8f92a215784f3d8aaaaeab1bef54c4 | CC BY 4.0 | 20,037 / 12,098; 21 textures | 4/5 — 20k faces, textured interior mentioned |
| 1980s American police sedan | "Fairheaven LT '80 Cop Cruiser [police]" — DanielZhabotinsky — https://sketchfab.com/3d-models/fairheaven-lt-80-cop-cruiser-low-poly-model-61766c1e6e1e4b2b803c174f33433a74 | CC BY 4.0 | 19,505 / 12,037; 19 textures | 3/5 — 19.5k faces |
| 1990s Japanese 3-ton box truck | "LCT 3000 '95 [truck]" — DanielZhabotinsky — https://sketchfab.com/3d-models/lct-3000-95-low-poly-model-663a0953c038434a918cb85725c88ffa | CC BY 4.0 | 18,947 / 11,754; 20 textures | 3/5 — 19k faces |
| generic panel van | "Shvan '92 - Low poly model" — DanielZhabotinsky — https://sketchfab.com/3d-models/shvan-92-low-poly-model-09d718c9cf72401b8534d265a06a803f | CC BY 4.0 | 23,045 / 13,762; 20 textures | 3/5 |
| generic old French delivery van | "French delivery van - Low poly model" — DanielZhabotinsky — https://sketchfab.com/3d-models/french-delivery-van-low-poly-model-a350a422d200485ea57778dc42139edc | CC BY 4.0 | 6,963 / 4,009; 11 textures | 2/5 |
| 1960s-inspired car loosely based on Ford Anglia | "60's Car" — KurtisC — https://www.blendswap.com/blend/25287 | CC-BY 4.0 | polycount not stated; `.blend` 32 MB | 4/5 — exterior and interior done, HDRI packed |
| generic city bus | "3D Bus" — ajanhallinta — https://opengameart.org/content/3d-bus | CC0 (asset page) | 5,669 faces / 7,352 verts / 14,507 tris | 2/5 — no textures, no interior |
| generic low-poly car kit (45 assets) | "Car Kit" — Kenney — https://kenney.nl/assets/car-kit | CC0 License (asset page) | counts not captured | 1/5 — low-poly, not real makes |

Comrade1280's "Generic passenger car pack" is already in the bank (ten low-poly cars, six used, CC BY 4.0):
https://sketchfab.com/3d-models/generic-passenger-car-pack-20f9af9b8a404d5cb022ac6fe87f21f5.

## Other open sources

- **Poly Haven:** no road vehicles. All 522 model assets were checked; only a car under a cover, tyres and wheel
  rims exist, no complete car. (Textures from Poly Haven are already used and credited.)
- **Smithsonian 3D:** no road vehicles found. API searches for automobile, motorcycle, truck, bus returned 0;
  "car" matched only a Pullman Palace Car Company step stool.
- **NASA 3D Resources:** no road vehicles; spacecraft, rovers and the Space Exploration Vehicle only.
- **Wikimedia Commons 3D:** no stable usable road-vehicle model. `File:BMW M3 (E30).stl` is CC BY 4.0 (5.59 MB
  STL, by Martin Trafas, from Sketchfab) but has been nominated for deletion since 29 Apr 2026 over car-body
  copyright; `File:Aston Martin F1 AMR23.stl` is CC BY 4.0 but a race car; `File:Utah VW Bug.stl` is CC BY-SA 4.0
  (not usable).
- **Blender demo files:** page returned 403; not checked.
- **TurboSquid free:** excluded; its licence is TurboSquid's own Standard License, not CC, and the pages returned
  403. See rejected.
- **BlendSwap:** usable models are in the tables above (Aprilia Mana, DAF XF 105, Peterbilt 359, Aston Martin
  Rapide, 60's Car, BMW E36, VW Type 2 T1, BMW R80); Fan Art entries were rejected. The already-banked 1980s
  Cadillac's page links its origin blend, `https://www.blendswap.com/blend/17174`.

## Rejected and excluded

Counts by era/group are in the summary after the tables. "Rejected" includes licence failures, game rips and
unclear provenance, low detail, untextured or duplicate entries, and entries that were usable in principle but
outside the queried era or already in the bank. Each line gives the licence as read and the reason.

| Era / group | Model (author) — URL | Licence as read | Reason |
|---|---|---|---|
| before 1930 | Studebaker Erskine 1929 du Lac des Seize Îles — Christian Rémillard — https://sketchfab.com/3d-models/studebaker-erskine-1929-du-lac-des-seize-iles-ace086468f1b44c5bd70dc149bb66944 | CC BY 4.0 | underwater wreck scan, not clean/drivable |
| before 1930 | Duesenberg Model A Template — Bucciallist — https://sketchfab.com/3d-models/duesenberg-model-a-template-5bc156fad4544370a190835c252ea30f | CC BY 4.0 | wheel template only, not a complete car |
| 1930-1959 | 1956 Chevrolet Bel Air Nomad — Free Vehicle Archive — https://sketchfab.com/3d-models/1956-chevrolet-bel-air-nomad-efd82e3b0a5e415a921853c88e2a18ab | CC BY 4.0 | archive/reupload, description only a Patreon link; provenance not stated |
| 1930-1959 | Cadillac El Dorado Biarritz — Mona x Supercars — https://sketchfab.com/3d-models/cadillac-el-dorado-biarritz-7ca034dcd8454d6ebd7aca4a2d0bab2b | CC BY 4.0 | identical geometry to an earlier DisneyCars upload; provenance unclear |
| 1930-1959 | Studebaker (Free Raw Scan) — Renafox — https://sketchfab.com/3d-models/studebaker-free-raw-scan-3e78369d41844a318f1c8184034cd025 | CC BY 4.0 | 2.5M-face raw scan of an abandoned wreck |
| 1930-1959 | Cadillac Eldorado Biarritz 1959 — johngrigni — https://www.blendswap.com/blend/10858 | CC0 1.0 label, Fan Art flag | Fan Art cannot be used commercially; description rebuilds logo |
| 1960s-1970s | Lucifer's Corvette - 1960 Chevrolet Corvette C1 — sharing — https://sketchfab.com/3d-models/lucifers-corvette-1960-chevrolet-corvette-c1-507ee2e6d6a34a3db7bf8373c70fecff | CC BY 4.0 | "Model is from Forza Motorsport 4" — game rip |
| 1960s-1970s | F&F 8 Dominic Toretto's ICE Dodge Charger — kevin — https://sketchfab.com/3d-models/ff-8-dominic-torettos-ice-dodge-charger-ffb8bead6c2642bbbd02a71b0b19e5b9 | CC BY 4.0 | custom film car, movie-derived |
| 1960s-1970s | Ford Mustang John Bowe 1969 — vecarz — https://sketchfab.com/3d-models/ford-mustang-john-bowe-1969-wwwvecarzcom-91a5454aaf02492a9c7e959b8eb6db9f | CC BY 4.0 | reupload/aggregator, provenance unclear |
| 1960s-1970s | Camarado (camaro + eldorado) — Vyacheslav — https://sketchfab.com/3d-models/camarado-camaro-eldorado-b333b3e6066443debac98c0ab1897e13 | CC BY 4.0 | mashup crediting SketchUp Warehouse authors and Forza parts |
| 1960s-1970s | Fiat 500 x Outlaw — Subin — https://sketchfab.com/3d-models/fiat-500-x-outlaw-f412bdec4b494692b9d5d9c03f4178ad | CC BY 4.0 | custom build using another Sketchfab model's assets; not stock |
| 1960s-1970s | Muscle Car Concept — ViktorKom — https://sketchfab.com/3d-models/muscle-car-concept-aa5dbdc7d492478ababfd4d385b8339f | CC BY 4.0 | fictional concept |
| 1960s-1970s | Old Worn Car — dylanheyes — https://sketchfab.com/3d-models/old-worn-car-2c948fba548a4a11bee8a78f007fa5fb | CC BY 4.0 | stylised prop inspired by Ford Anglia; not accurate |
| 1960s-1970s | Renault 5 Alpine 1976 — Configcars — https://sketchfab.com/3d-models/none-2dd7ba1a033b4cd296b57039f183f1b1 | CC BY 4.0 label, but description reserves private use/do not distribute | licence conflict |
| 1960s-1970s | Flying Trabant (Final Takeoff) — CG Boost — https://sketchfab.com/3d-models/none-44de9112ce564d35be97a06c302a2fe3 | CC BY 4.0 | artistic flying car, not a real vehicle |
| 1980s | 2017 Pandem BMW E30 V1.5 bodykit — Ddiaz Design — https://sketchfab.com/3d-models/none-776628e54c494c42b730282d58d09114 | CC BY 4.0 | "Based on a Need For Speed Heat 3d model" |
| 1980s | Abandoned Car - BMW E30 Sedan — ROH3D — https://sketchfab.com/3d-models/none-32498418a32d43a78d0847ce4c55fcb0 | CC BY 4.0 | wrecked prop |
| 1980s | Low Poly Car - BMW E30 1985 White — ROH3D — https://sketchfab.com/3d-models/none-9dea494b447e442fafbddfc7eccbf158 | CC BY 4.0 | 13,076 faces, lower detail than chosen E30 |
| 1980s | FX Mk1 (Volkswagen Golf Mk1) — ImperialBlue3D — https://sketchfab.com/3d-models/none-8dc118c3e2ce40a2b7d550b0ae404949 | CC BY 4.0 | 712 faces, PS1-style |
| 1980s | Volkswagen Jetta 2 1986 (Highpoly) — Pan Max — https://sketchfab.com/3d-models/none-7805392209c44fffa6b4decda5510e69 | CC BY 4.0 | 4.1M faces, 0 textures, no description |
| 1980s | Lowpoly Car - Saab 900 — Albn — https://sketchfab.com/3d-models/none-41dbc827790b4d67a75d1a41db6f6ae4 | CC BY 4.0 | 934 faces |
| 1980s | SAAB 900 Aero Vent 3D Scan — Aniwaa — https://sketchfab.com/3d-models/none-df7562df0d69442489c929cafbd52d3e | CC BY 4.0 | a single vent part, not a car |
| 1980s | Low Poly cars pack — matisosanimation — https://sketchfab.com/3d-models/none-1d942e1a2f564690a5d703fdc08657b3 | CC BY 4.0 | low-detail background cars |
| 1980s | Audi S1 E-tron Quattro Hoonitron — sohyalebret — https://sketchfab.com/3d-models/none-886137732aed4174a46863bd0a49f691 | CC BY 4.0 | modern one-off EV concept, not 1980s road car |
| 1980s | BMW M3 Coupe (E30) [stance style] — Myedsu — https://sketchfab.com/3d-models/none-e622086e10a947739c3de39c51abac2f | CC BY 4.0 | modified stance derivative, redundant |
| already in bank | Dodge Charger SRT Hellcat \| High Quality — takeover — https://sketchfab.com/3d-models/none-b222b6cb1d2c485293546b4157f48ecf | CC BY 4.0 | already in bank |
| already in bank | 2020 Dodge Charger SRT Hellcat Redeye — DisneyCars — https://sketchfab.com/3d-models/none-8576f795be454cbe89a6e8d0d7eb62dc | CC BY 4.0 | variant already in bank |
| already in bank | 2020 Dodge Charger SRT Hellcat — Emmanual Robinson, Jr. — https://sketchfab.com/3d-models/none-9cef6ba307f04949a27a98424a17ed4c | CC BY 4.0 | variant already in bank |
| already in bank | Dodge Charger SRT 2018 — 3D Cars Studio — https://sketchfab.com/3d-models/none-a483293021d34c7887234beaec9760ab | CC BY 4.0 | variant already in bank |
| 1990s | Asphalt 8 - All Cars [v1.0.0] — IWillSearchNewModelz — https://sketchfab.com/3d-models/none-273613cebfbe43318c3e69a7f0d04e59 | CC BY 4.0 | ripped Gameloft game pack |
| 1990s | Cicada - Retro Cartoon Car — RCC Design — https://sketchfab.com/3d-models/none-135b16b4f77249d8ad13185270f94251 | CC BY 4.0 | fictional cartoon car |
| 1990s | hummer h1 monster truck — amogusstrikesback2 — https://sketchfab.com/3d-models/none-7e4f8f59f69647c2a51466e49723a053 | CC BY 4.0 | monster variant, provenance unsafe |
| 1990s | hummer h2 monster truck — amogusstrikesback2 — https://sketchfab.com/3d-models/none-f94bab11672f4894959eaa4c14f6d36f | CC BY 4.0 | "from several boombit games" — rip |
| 1990s | Honda Legend Coupe - FREE — NETRUNNER_pl — https://sketchfab.com/3d-models/none-d2f4eed9cbae4b879d44d00b85152213 | CC BY 4.0 | 18,582 faces, self-described low-poly |
| 1990s | Nouvelle Peugeot 208 - lowpoly — Gruny — https://sketchfab.com/3d-models/none-3d4a1578573645de9a2915e93b7edcf7 | CC BY 4.0 | 2,440 faces, 2019 car (wrong model/era) |
| 2000s on | 2020 Chevrolet Corvette C8 Stingray Convertible — Ddiaz Design — https://sketchfab.com/3d-models/2020-chevrolet-corvette-c8-stingray-convertible-01d63aa7013347acbfa62bc00e0b2df6 | CC BY 4.0 | "Model from CSR2" — game rip |
| 2000s on | 2006 Dodge Charger Photoscan — Giz — https://sketchfab.com/3d-models/none-c0d39638e8bf456ebea69e4932254172 | CC BY 4.0 | rough Polycam scan made from a YouTube video |
| 2000s on | Dodge Charger 2009-Unmarked — David_Holiday — https://sketchfab.com/3d-models/none-c0a458a292ac46c38dde54960c4875ed | CC BY 4.0 | 3 textures at max resolution 2, spam description |
| 2000s on | Dodge Charger 2009- Police — David_Holiday — https://sketchfab.com/3d-models/none-f029e2d321ce4686b5490616ac265fab | CC BY 4.0 | 38k faces, 8 textures at 512px, upload-screen text |
| 2000s on | Dodge Challenger SRT DEMON SDC — SDC PERFORMANCE — https://sketchfab.com/3d-models/none-54d229c2c0ff4eac8bc872f50b25e36c | CC BY 4.0 | 1 texture, described as low-poly design, near-Hellcat |
| 2000s on | Off-Road Dodge Challenger SRT Demon SDC — SDC PERFORMANCE — https://sketchfab.com/3d-models/none-2c2d4cd37cc44de78d2b0a8c3ea4af8b | CC BY 4.0 | off-road tuned variant, 1 texture |
| 2000s on | 2019 Toyota Tacoma — David_Holiday — https://sketchfab.com/3d-models/none-8bb91f037ec64151ba72279c50ce5c20 | CC BY 4.0 | 1 texture at 512px, spam description |
| 2000s on | 2005 \| Ford GTX1 Roadster — sohyalebret — https://sketchfab.com/3d-models/none-ff3c65ca3d444fef95c464209c13dfd2 | CC BY 4.0 | one-off roadster, not a production Mustang |
| 2000s on | 2021 Audi R8 V10 Performance Quattro — DisneyCars — https://sketchfab.com/3d-models/none-8dd1c237238244d1a2a49d764d321b87 | CC BY 4.0 | modern supercar outside requested eras |
| 2000s on | Honda NSX GT GT500 2017 — vecarz — https://sketchfab.com/3d-models/none-06191f5bef694146bd0472af4af8b7b9 | CC BY 4.0 | modern race car, not 1990s NSX |
| other / licence | 2021 Lamborghini Countach LPI 800-4 — Lexyc16 — https://sketchfab.com/3d-models/2021-lamborghini-countach-lpi-800-4-d76b94884432422b966d1a7f8815afb5 | CC BY-NC 4.0 (record; no commercial use) | non-commercial |
| other / licence | Nissan Fairlady Z S30 (240Z) 1978 — Lexyc16 — https://sketchfab.com/3d-models/nissan-fairlady-z-s30240z-1978-0d9286ebb8cc426e993e1d398b874a34 | CC BY-NC 4.0 (record) | non-commercial |
| other / licence | Dirty Lada (lowpoly from scan) — Renafox — https://sketchfab.com/3d-models/dirty-lada-lowpoly-from-scan-946ec7c06c5e408280d6e6415a7200ea | CC BY-NC-SA 4.0 (record) | non-commercial + share-alike |
| other / licence | (FREE) 1972 Datsun 240k GT — Lionsharp Studios — https://sketchfab.com/3d-models/free-1972-datsun-240k-gt-b2303a552b444e5b8637fdf5169b41cb | CC BY-SA 4.0 (record) | share-alike |
| other / licence | Chevrolet Caprice Police Car -94 (Free Asset) — tiedtke — https://sketchfab.com/3d-models/chevrolet-caprice-police-car-94-free-asset-d584584c00fd4468829de876c3fd9372 | CC BY-ND 4.0 (record) | no derivatives |
| other / licence | Cartoon Prototype Car — RCC Design — https://sketchfab.com/3d-models/cartoon-prototype-car-88b89d3074cb4946a353ab990d1ff6a2 | Sketchfab Editorial (record) | editorial only, not downloadable |
| other / licence | Soviet flying car - Bukhanka — rustard — https://sketchfab.com/3d-models/soviet-flying-car-bukhanka-055cce8464404eff9504140bd786b5a2 | Sketchfab Standard (record) | proprietary store licence, not downloadable |
| other / provenance | Oshkosh M1070 HET — 42manako — https://sketchfab.com/3d-models/oshkosh-m1070-het-d1761adbbf534f13bc6519ecae231acb | CC BY 4.0 record, description says "Model ripped from CoD" | game rip |
| other / licence | TurboSquid Free Car 1 and Free Low Poly Vehicles Pack — https://www.turbosquid.com/3d-models/free-car-1-930099 and https://www.turbosquid.com/3d-models/free-low-poly-vehicles-pack-3d-model-1926290 | TurboSquid Standard License (indexed record; pages 403) | proprietary licence, not CC |
| other / licence | VolksWagen Golf MK4 (1.4 Petrol) — BlendSwap 3469 — https://www.blendswap.com/blend/3469 | CC0 1.0 label, Fan Art flag | Fan Art cannot be used commercially |

## Part A summary and first ten imports

Usable candidates listed (new, real vehicles; the 7 bank models are not counted): before 1930, 5; 1930-1959, 6;
1960s-1970s, 5; 1980s, 13; 1990s, 9; 2000s on, 7; commercial, 11; motorcycles, 5; **61 usable in total**, plus
9 fictional/generic usable entries. Rejected/excluded rows in the table above: before 1930, 2; 1930-1959, 4;
1960s-1970s, 9; 1980s (including four already-bank variants), 14; 1990s, 6; 2000s on, 10;
other/commercial/motorcycle/licence, 10; **55 rejected or excluded in total**. Main reasons: game rips or unclear
provenance/reuploads (about 16); too low detail, untextured, a single part or weak textures (about 18);
NC/ND/SA/Editorial/Standard/private-use/Fan Art licence conflicts (about 11); fictional/custom/not stock or wrong
era (about 10).

Ten to import first for Cody's 1980s-1990s city with an occasional muscle car and antique:

1. **1928 Chevrolet Tudor** — the only pre-1930 model here with 28 textures and 27 materials at 59.8k faces
   (4/5), antique detail, CC BY 4.0. Antique and defunct-era shape, low trade-dress risk.
2. **1951 Studebaker Starlight Coupe** — 70.9k faces, explicit interior, separate spinnable wheels, defunct
   Studebaker marque and a distinctive bullet nose, CC BY 4.0.
3. **1955 Packard Patrician ("Packard based")** — 68.6k faces, 28 textures, 20 materials, defunct Packard,
   CC BY 4.0; useful 1950s sedan shape.
4. **1969 Ford Mustang Mach 1** — the best muscle-car model by detail: 398k faces, 36 textures up to 4096,
   CC BY 4.0; badges/pony removed and shape treated with care.
5. **1986-1991 BMW M3 E30** — 117k faces, 25 textures, 15 materials, clean game-ready 1980s sports saloon,
   CC BY 4.0; kidney grille and badges removed.
6. **1980s Volvo 240** — 63.4k faces, 12 materials, two versions (240GL and Turbo) with separate objects,
   not rigged, CC BY 4.0; a boxy everyday 1980s saloon.
7. **1982-1992 Chevrolet Camaro IROC-Z** — 68.8k faces, 40 materials, 19 textures, CC BY 4.0; US 1980s coupe
   for the city streets, badges removed.
8. **1995 Fiat Punto GT** — 35.2k faces, 20 textures up to 4096, CC BY 4.0; a compact 1990s European hatchback.
9. **1990 Honda NSX** — 101k faces, 20 materials, CC BY 4.0; the occasional 1990s sports car.
10. **Honda Civic Ferio EK 2000** — 515k faces, 67 materials, 20 textures, CC BY 4.0; a late-1990s/2000 compact
    saloon for everyday traffic (different generation from the bank's 10th-gen Civic).

Next after those, for commercial traffic: the 2001 Crown Victoria Police Interceptor and the 2001 Crown Victoria
Taxi (both 8sianDude, CC BY 4.0) and SpatialNeglect's high-detail police car (inferred Crown Victoria), once
markings and the Federal Signal-style lightbar are removed; and the school bus scan (alban, CC BY 4.0) for the
1990s city. The 1980s Golf Mk2 and Saab 900/Golf Mk1 models are best studied for shapes and details rather than
imported whole where they are multi-hundred-thousand- to multi-million-face scans or untextured.

---

# Part B: references for mirrors, handles, trim, lamps and fittings by era

No Wikimedia Commons photograph was chosen, so no photo licence is listed here. Figures come from the regulations,
technical reports, owners'/service publications, parts catalogues, patents and secondary histories listed at the
end; each is cited. "estimate" means modelling judgement, not a measured source; "unverified" means a secondary or
period claim not confirmed in a primary rule.

## Era summary in a few lines

- **1960s-1970s:** chrome push-button or pull-up flap handles; round chrome door mirrors through about 1967,
  rectangular from 1968, often driver-side only (US federal rule from 1 Jan 1968 required inside + driver-side
  outside, passenger side only if the inside mirror failed the field of view); chrome bumpers with overriders,
  bright window/drip/belt/rocker trim, vinyl landau roofs and opera windows on personal-luxury coupes; round
  sealed-beam headlamps (two 7 in or four 5¾ in), rectangular sealed beams from 1974 (165x100 mm) and 1976
  (200x142 mm); vent windows disappear 1968-early 1970s; fixed fender aerial; hidden single exhaust on ordinary
  cars, twin chrome tips on performance V8s; no side markers before 1969.
- **1980s:** body-colour aero teardrop mirrors (e.g. 1982 Sierra Ghia, E30 glass 155x95 mm), black plastic on
  base trims; recessed pull or first flush paddle door handles (1982 Sierra credited with flush handles);
  body-colour urethane/polycarbonate bumpers and fascias, black rub strips, blacked-out trim, chrome only on
  luxury; composite flush headlamps allowed from 1984 (first US use 1984 Lincoln Mark VII) but most cars still
  rectangular sealed beams; bonded windscreens and early flush side glass (1982 Audi 100 C3); hidden wipers and
  in-glass antennas common; 5-mph US bumper rule eased to 2.5 mph for MY1983; ordinary single exhaust tucked
  away, polished/stainless tips on sporty trims.
- **1990s:** rounded body-colour or black plastic mirrors, repeaters appear late in the decade on upper trims;
  body-colour pull handles, visible lock cylinders, black plastic on base cars, hidden rear handles on some
  (Alfa 156 1997); body-colour bumpers standard, black plastic on base trucks/vans, rub strips and black SUV/MPV
  cladding; clear-lens headlamps and clear tail-lens trend after 1998 Altezza; HID on luxury (BMW E32 1991,
  Lincoln Mark VIII 1996); LED centre stop lamp (1992 Seville); flush bonded glass, two black wipers, mast or
  rear-window in-glass aerial, rain sensor (1995 E-Class); plain steel tailpipe common, chrome/polished tip a
  sport/luxury cue.
- **2000s:** larger mirrors, repeaters spreading down the range, chrome caps niche; body-colour handles
  mainstream, chrome on luxury, flush/retractable niche, smart keys but visible lock cylinders common; chrome
  accent revival and blackout packages; dark lower cladding spreading body-colour; LED tail lamps spread from the
  2000 DeVille; HID/projector upper trims, EU washers and automatic levelling above 2,000 lumens; privacy glass
  common on SUV rear glass, beam-blade wipers on premium cars, shark-fin aerial from 2001 BMW 7 Series and 2005
  Lexus IS; larger chrome/oval/trapezoid exhaust finishers, twin/quad on performance and luxury; EU front
  pedestrian-protection rules (2003/102/EC) push low-profile badges instead of mascots.

## 1. Mirrors

**US rule (FMVSS 111).** Effective 1 January 1968, each new passenger car needed an inside mirror and a
driver-side outside mirror; a passenger-side outside mirror was required only if the inside mirror failed the
field-of-view requirement, otherwise optional. NHTSA confirmed that reading in 1977 and 1985; the 1982 final rule
allowed convex or plane supplemental passenger mirrors [S1][S2][S3][S4]. **Europe:** Directive 71/127/EEC and UN
Regulation No. 46 likewise started with a driver-side exterior mirror plus interior mirror, the passenger mirror
conditional on the interior field of view; current R46 02-series (in force 2005) requires mirrors on both sides
for M1 cars [S5][S6]. A 1960s or 1970s car with only one outside mirror is therefore period-correct; both mirrors
became normal on upper trims in the 1970s and common on base cars in the 1980s, but the right mirror was not
federally mandated throughout that period [S1][S4][S7].

**1960s round mirrors.** A 1960-65 Falcon round reproduction measures 114.3 mm head, 98.4 mm glass, 130.2 mm
base and 104.8 mm mounting-hole centres [S10]; NPD lists a 108 mm outside-diameter round glass for the same
period [S11]. Use a round glass about 98-108 mm in a 114-122 mm housing on a short 40-70 mm stalk, chrome-plated
(base fairing optional) (estimate).

**1970s rectangular and "bullet" mirrors.** Cadillac changed from round to rectangular mirrors for 1968 [S8][S9].
The 1970-81 GM "bullet"/sport mirror uses a rounded-rectangular glass 129.5 x 74.8 mm [S12]. The UK Tex mirror
used 1974-83 has a painted metal head 145 x 90 mm and a 79 x 30 mm base, two 7 mm holes 36 mm apart [S13][S14].
Use a housing about 140-150 mm wide and 85-95 mm tall with glass 125-130 x 70-75 mm (estimate rounded from those
measured parts), chrome or satin black. The GM "bullet" is a rounded-rectangle mirror, not a round 1960s mirror.

**1980s aero/teardrop mirrors.** BMW E30 wing-mirror glass is 155 x 95 mm [S15]. The 1982 Ford Sierra Ghia had
body-coloured enclosed "aerodynamically contoured" mirrors rather than bright rectangular ones [S16]. Model a
smooth rounded housing about 175-190 x 100-115 mm with glass about 150-160 x 90-100 mm, body-colour cap and a
narrow integrated foot instead of a chrome stem (housing projection estimate).

**Placement and finish, 1960s-1980s.** Door mounting immediately below the A-pillar or vent-window corner is the
normal 1960s-70s US position; fender/wing mounting persisted earlier and on some sports cars and European/
Japanese models into the 1970s [S7]. Place the mirror head 100-160 mm below the beltline and 60-120 mm behind the
front edge of the door, standing 70-120 mm off the door skin (estimate; adjust to period photograph). Chrome or
stainless was standard through the 1960s; satin black appears in the 1970s (Triumph's catalogue says black
mirrors were original from 1975 on, using the same casting as the earlier chrome mirror) [S58]; body colour is a
1980s feature [S16]. Model recipe: 1960-67 round chrome head on a short stalk, driver's side only unless a period
photo shows the right mirror; 1968-79 rectangular/rounded-rectangle chrome or black housing, often driver side
only; 1982+ body-colour teardrop housing blended into the door.

**1990s-2000s.** Current FMVSS 111 still requires an interior mirror and a unit-magnification driver-side
exterior mirror, with the passenger-side mirror required only if the interior mirror fails the field of view;
convex passenger mirrors have been allowed since September 1982, radius 889-1,651 mm, with the "Objects in Mirror
Are Closer Than They Appear" marking [T1][T2]. UNECE R46 requires a Class I interior mirror and Class III main
exterior mirrors on both sides of an M1 car; Class II is an optional alternative [T3]. R46 Class III must show a
4 m-wide strip of road from 20 m behind the driver's eyes plus 1 m of ground from 4 m behind; Class I interior
must show a 20 m-wide strip from 60 m behind [T3]. Minimum reflecting surface for Class III is a base
`a = 130/sqrt(1+1000/r)` mm and segment `b = 70` mm (flat mirror `a = 130` mm); Class I `a = 150/sqrt(1+1000/r)`
with a 40 mm-high rectangle; Class II `a = 170/sqrt(1+1000/r)`, segment `b = 200` mm [T3]. Typical 1990s-2000s
passenger-car mirror glass mean was 172 x 101 mm in a 64-car US sample, glass centre 931 mm above ground, inner
edge about 52 mm outboard of the body side; the centre interior mirror in another sample was 237 x 57 mm [T4][T5].
Combined pickup/SUV/minivan sample mean was 187 x 125 mm, glass centre 1,183 mm above ground, minivans 184 x 116
mm at 1,146 mm [T6]. Passenger mirror curvature mean about 1,098 mm, range 972-1,504 mm, on 36 sampled cars [T5].
Black grained plastic was normal on base mirrors and mounts; body-colour caps became the upper-trim norm, black
returning as a sporty/utility choice and chrome caps remaining occasional luxury trim; the door-sail base is
usually black plastic even when the cap is body-colour [T31]. Power adjustment on upper trims, heated/power-folding
moving down from luxury during the period. Integrated turn repeaters appear late in the 1990s (Mercedes W220
1998 [T32]; Ford offered them on the 1996 Bronco [T33]) and spread on upper trims through the 2000s.

## 2. Door handles

**1960s-1980s forms.** The 1967-69 Camaro outer handle is die-cast zinc, triple chrome plated, with a push button
[S19]. The 1973-91 GM pickup handle is also push-button, reproduced in chrome or black powder coat [S20][S21].
For a 1960s car model a chrome bar about 120-160 mm long, 20-30 mm tall, projecting 25-40 mm, with a 12-18 mm
button at one end (construction sourced; dimensions estimate). AROnline dates the shift to near-flush flap handles
to the late 1960s: Fiat 124 (1966), Ford Cortina Mk3 (1970), Hillman Avenger (1970), vertically hinged Morris
Marina (1971); AMC's 1968 AMX is credited with an early US flat paddle [S18]. Model as a flat lift-up or pull-out
lever 100-140 mm long on a 130-160 mm plate, projecting 25-40 mm, chrome or black (estimate). A pull lever set in a
stamped finger pocket or recess (recessed pull) is the late-1970s/1980s transition; the 1982 Ford Sierra is
credited with flush door handles [S17], and a 1989 Mazda patent describes hiding a flush handle behind window
trim, noting earlier recessed handles as antecedents [S62]. Model the 1980s flush handle as a body-colour or black
flat paddle nearly flush in the door skin or window-trim recess, about 150-180 mm long and 25-35 mm tall, with
20-40 mm pull travel (estimate).

**Measured dimensions and placement.** A classic replacement "Sports" handle is 178 mm long x 20 mm wide x 35 mm
high, projects 32 mm, with 117 mm mounting centres [S22]. A modern grip study found reference handles 30.1 x
19.6 mm in section, tested section heights 26-35 mm and widths 14.5-22 mm, comfort preferring 26 mm height and
22 mm width [S23]. Design guidance says the outside handle should sit as close to the rear edge of the door as
possible, the grasp opening must admit four fingers of a 95th-percentile male hand, and height should fall between
short-woman shoulder reach and tall-male wrist height [S24]. For 1960s-70s cars a handle centre about 600-800 mm
above ground (roughly 250-350 mm above the rocker and 100-200 mm below the beltline), leading edge 50-100 mm
ahead of the rear door edge, reads correctly; 1970s-80s cars are usually 100 mm higher (estimate). Push-button
travel about 5-10 mm, lift/pull 15-30 mm, flush paddle 20-40 mm, finger clearance 25-35 mm (estimate). A separate
chrome lock cylinder below or beside the handle is typical 1960s-70s; integrated lock cylinders belong mainly to
the 1980s (estimate). Cadillac's history adds a useful date: hinged door pull handles replaced the former door
pull straps for 1975 [S8].

**1990s-2000s.** A POSTECH study of modern handles found a preferred moving-handle section of about 26 mm high x
22 mm wide [T29]. Overall exterior pull handles are typically roughly 130-180 mm long, flap handles with a finger
recess roughly 120-160 x 60-80 mm (estimate). Handles normally sit just below the beltline near the rear edge of
each door, front-door handles forward of the B-pillar and rear-door handles forward of the C-pillar, about
0.90-1.05 m above ground on passenger cars, higher on SUVs and pickups (estimate). Classic pull-bar/flap handles,
often black plastic below top trim, with a visible lock cylinder in the handle face or immediately below it, are
the 1990s norm; remote central locking existed from the late 1980s on luxury cars but the mechanical key
remained [T30]. Late 1990s changes: smoother body-colour handles, chrome on luxury, a few flush/hidden designs;
BMW cites its 1997 E46 lever handle as a break from the exposed-lock pull handle and the 2000 Z8 used chrome
integrated handles [T27]; the 1997 Alfa 156 hid the rear handles in the C-pillar [T28]. In the 2000s body-colour
handles are standard on upper trims, chrome continues on luxury, pull handles dominate, flush/retractable handles
remain niche, and smart-key systems allow keyless starting on luxury cars but most cars still have a visible
lock cylinder (generalisation).

## 3. Chrome, bright trim, bumpers, roofs and ornaments

**Brightwork rules.** Bright window surrounds, drip rails, belt mouldings, bodyside strips, rocker mouldings,
wheel-lip mouldings, vinyl roofs, opera windows and woodgrain were trim-level features, not federal requirements:
standard on upper series, optional or deleted on base models. In the 1971-74 Maverick, bright window frames, drip
rails, belt and wheel-lip moldings were part of the trim package; later years mixed black rubber or colour-keyed
strips with fewer bright pieces [S30]. The 1970-81 Camaro bodyside moulding is a bright aluminium strip with a
black vinyl insert [S59]; use that construction for 1970s mouldings and plain vinyl/rubber strips for blacked-out
models. Typical strip dimensions (estimate): belt moulding 10-20 mm wide and 5-15 mm proud; drip rail 10-20 mm
wide and 15-25 mm tall; rocker moulding 40-80 mm tall; wheel-lip arch trim 10-20 mm wide. Place them just outside
the rubber weatherstrip with a 1-3 mm shadow gap so they read as separate parts.

**Bumpers and the 5-mph rule.** Chrome-plated steel bumpers with overriders were normal in the 1960s. The 1968
Pontiac GTO Endura nose and 1968-74 Corvette body-colour bumper covers show painted/plastic faces predated the
rule [S28]. FMVSS 215 first applied to MY1973 cars from 1 September 1972, requiring 5-mph front and 2.5-mph rear
protection; MY1974 cars from 1 September 1973 got 5-mph front and rear plus 3-mph corner protection [S25][S28].
Part 581 continued the bumper standard from 1977, and in 1982 NHTSA reduced the passenger-car requirement to
2.5 mph front/rear and 1.5-mph corners for MY1983 [S26][S27]. Rubber bumper strips were not required; NHTSA said
the standard specified performance only [S27][S28]. 1973-74 cars commonly used heavy impact bars or bumper guards
with black rubber faces [S28]; 1978-81 Camaros used urethane bumper covers [S60], and the 1982 Sierra used
body-coloured polycarbonate bumpers [S16]. Model: 1960-72 chrome bar bumper; 1973-79 thick impact bar with
20-35 mm black rubber strip; 1978-85 body-colour urethane bumper covers with an integrated black rub strip
[S60]; from 1982 Sierra-style smooth body-colour plastic fascias wrap around the corners with no exposed chrome
[S16]. Fascia depth roughly 70-120 mm and height 130-200 mm (estimate); keep a slim black seam between bumper and
bodywork.

**Vinyl roofs and landau roofs.** Full vinyl roofs date back to the 1956 Cadillac Eldorado Seville and 1962
Thunderbird; the 1967 Imperial Crown Coupe popularised the half-vinyl canopy, and the 1970 AMC Javelin was the
first called "Landau" [S31]. By the mid-1970s the padded landau roof with C-pillar Landau bars and an opera
window was a standard personal-luxury coupe cue (1972 Continental Mark IV; 1973 Monte Carlo Landau) [S31]; Cadillac
added thin opera windows for 1975 and a padded Cabriolet roof with bright metal forward divider strip for 1974
[S8]. Model as 5-10 mm of padding under grained vinyl over the rear half of the roof (estimate), with chrome
Landau bars about 200-300 mm tall on the C-pillar (estimate). Opera windows are fixed, dark-tinted rear-quarter
windows roughly 250-400 mm wide x 120-200 mm tall on 1970s coupes (estimate). Vinyl roofs faded from new cars
during the late 1980s (estimate).

**Woodgrain, grilles, hood ornaments.** Factory simulated woodgrain appeared on the 1966 Caprice Estate, 1970-91
Jeep Wagoneer and 1973-76 El Camino Estate [S61]; for 1970s-80s models apply it as a brown vinyl/acrylic decal
panel on body sides and tailgate with thin bright edge strips; leave it off 1960s sedans and most 1980s compacts
(estimate). 1960s grilles are chrome-plated bars in a chrome surround; 1970s cars mix black plastic inserts with
bright surrounds; the 1982 Sierra used a body-colour three-vent grille on L/GL and no grille on Ghia [S16][S30].
Model a recessed dark opening with horizontal or egg-crate bars and a 15-30 mm bright or body-colour surround,
about 100-180 mm tall (estimate). Fixed stand-up hood ornaments and spinner wheel protrusions largely disappeared
from US cars after the 1968 model year; blunt and spring-loaded ornaments continued (1973 Thunderbird, 1974
Ambassador, 1986 Wagoneer) [S32][S33]. I did not verify a specific FMVSS section prohibiting them, so no blanket
federal ban is stated; model fixed chrome ornaments only on pre-1968 cars, after that a flush badge or low
spring-loaded ornament. Brightwork timeline: 1960s bright surrounds, drip rails, belt and rocker mouldings and
chrome bumpers; early-mid 1970s bright trim on upper trims, rubber/vinyl inserts, impact bumpers; late 1970s
blacked-out trim on sport packages; 1980s black or body-colour trim, smooth fascias, chrome restricted to luxury
accents [S16][S29][S30].

**1990s-2000s brightwork and cladding.** Body-colour plastic bumpers are standard on passenger cars by the 1990s;
black textured plastic persisted on base trucks, vans and some lower trims. Thick black or body-colour rub strips
run along doors and bumper corners on many 1990s cars and gradually shrink or disappear in the 2000s
(generalisation). Chrome and bright anodised trim retreated from the mid-1980s; 1990s cars used brightwork
selectively on grille frames, window surrounds, mirror caps and luxury trim; the late 1990s and 2000s saw a
chrome-accent revival alongside blackout and chrome-deletion sport packages [T34]. Dark lower cladding and
wheel-arch flares were common on 1990s SUVs and MPVs; Subaru's 1995 Outback was a Legacy wagon with plastic body
cladding (lifted suspension for 1996), and body-colour cladding becomes more common during the 2000s [T35].
Chrysler's 2001 PT Cruiser launch material explicitly described its retro design [T36]; the 2002-05 Ford
Thunderbird used a chrome-look egg-crate grille recalling the 1955-57 car [T37]. Stand-up mascots decline
through the 1980s-2000s from aerodynamics and pedestrian-safety rules [T38]; EU frontal pedestrian-protection
rules under Directive 2003/102/EC phased in during the mid-2000s, pushing low-profile badges or retractable
mascots [T39].

## 4. Lamps

**US sealed beams and dates.** From 1940 US cars required two 7-inch (178 mm) round sealed-beam headlamps; from
1957 four 5¾-inch (146 mm) round lamps were permitted [S34]. So 1960s US cars have either two large round lenses
or four smaller round lenses in chrome bezels. FMVSS 108 in 1968 required twin or quad round sealed beams and
prohibited decorative or protective covers in front of operating headlamps; covered-lamp cars such as the
US-market E-type and pre-1968 Beetle lost their covers [S34]. Rectangular sealed beams were permitted from 1974:
four 165 x 100 mm units; two 200 x 142 mm units followed on 1 November 1976 (MY1977) [S34][S35]. 1974-79 US cars
therefore mix round and rectangular lamps; rectangular became dominant by 1979. A 2 June 1983 final rule allowed
replaceable-bulb headlamps with non-standard shapes; the first US-market car was the 1984 Lincoln Mark VII
[S34][S36]. Model 1984+ composite lamps as a flush clear polycarbonate lens over a reflector with no separate
chrome bezel; most 1980s cars still used rectangular sealed beams in chrome or black bezels.

**Europe and lens optics.** Europe never required sealed beams; rectangular lamps appeared in 1960 on the Ford
Taunus P3 (Hella) and Citroën Ami 6 (Cibié) with replaceable bulbs and fluted lenses; H1 halogen arrived in 1962
and H4 in 1971 [S34][S40]. Model 1960s-70s European cars with round or rectangular H1/H4 lamps, clear fluted
glass, chrome or black bezels; composite aero lamps were common earlier in Europe than in the US. Through the
1980s most lenses were fluted glass distributing the beam; clear-lens complex-reflector lamps appeared first on
the 1987 Dodge Monaco/Eagle Premier and Citroën XM, and the 1990 Honda Accord was the first US-market example
[S34]. Do not put clear smooth lenses on ordinary 1960s-80s cars. Hidden headlamps were optional on 1960s-80s
sports/personal cars (1963 Corvette, 1967-70 Cougar, 1968-82 Corvette, 1970-81 Camaro RS, 1982 Firebird), using
vacuum or electric doors [S34]; not a default feature. French-market cars had selective-yellow headlamps from 1937
to 1992 [S34]. Fog and driving lamps were optional throughout: round chrome housings in the 1960s, rectangular
black or chrome in the 1970s-80s (estimate).

**Side markers and colours.** Before 1969 no side markers were required on passenger cars [S35]. For 1 January
1969-31 December 1969, side markers could be any combination of lamps or reflectors, amber front and red rear;
from 1 January 1970 four lamps and four reflectors were required, one of each at front and rear on each side, at
least 15 inches (381 mm) high [S35][S38]. From 1 January 1969 new sub-80-inch vehicles required amber parking
lamps [S37]; current FMVSS 108 requires amber front turn signals and permits parking lamps amber or white [S39].
Pre-1969 US cars commonly used clear/white front parking/turn lenses; from 1969 front lenses are normally amber.
Clear parking lenses can appear again later where separate from amber indicators [S39]. Tail lamps must be red;
rear turn signals may be red or amber [S38][S39]. Through the 1970s most US cars used combined red tail/stop/turn
lenses, while many European and sporty imports used separate amber rear indicators; by the late 1980s amber rear
indicators were more common on US sporty cars (estimate/period pattern). UN Regulation No. 6 entered into force on
15 October 1967 and requires amber direction indicators [S41][S42]; the UK was already proposing amber
standardisation in 1961 [S43]. Model European 1970s-80s cars with amber front and rear indicators, and side
repeaters on the front wings as a common 1970s-80s fitment (estimate).

**1990s-2000s lamps.** US composite replaceable-bulb headlamps began in 1984; 9004 halogen bulbs are dated 1983
and 9005/9006 1987 in UMTRI's history [T7]. By the late 1990s clear-lens aerodynamic lamps were normal even
though US low-beam photometry and aiming rules remained separate from ECE practice [T8]. BMW introduced
series-production xenon on the E32 7 Series in 1991 [T11]; the 1996 Lincoln Mark VIII was an early US HID
application [T12]. In Europe R98 entered into force 15 April 1996 and R112 on 21 September 2001 [T9]; R48
requires headlamp cleaning and automatic levelling above 2,000 lumens [T10]; FMVSS 108 has no equivalent
cleaning/levelling requirement [T8]. HID was optional upper-trim equipment through the 2000s, not a 1990s
default. US passenger cars have a centre high-mounted stop lamp [T8]; the 1992 Cadillac Seville used an LED
CHMSL, and the 2000 Cadillac DeVille was described by its supplier as the first US-made consumer car/truck with
all-LED combination tail/brake lamps [T13]. Clear tail lenses became a factory trend after the 1998 Toyota
Altezza [T14]; white/clear lenses with red and amber bulbs or red LED elements are a late-1990s/2000s cue. US
rear indicators may be red or amber, frequently combined with the brake lamp; European R48 practice uses amber
direction indicators, so red rear turn lamps are a US-market cue. Front indicators are amber in both. US cars
usually have amber front and red rear side markers/reflectors under FMVSS 108 [T8]; European cars commonly have
small amber repeaters behind the front wheel. DRLs were not a period-wide feature in the US and not yet the
European default during most of the 1990s-2000s; treat them as an option or a late-period premium cue.

## 5. Glass, wipers, aerials, plates and exhaust

**Vent windows and glazing, 1960s-1980s.** The front-door triangular vent window was normal in the 1960s; the
1968 Camaro deleted it with Astro Ventilation, Cadillac dropped it for 1968, and most cars lost it by the early
1970s (pickups retained it into the 1970s) [S44][S8]. Model it as a triangular glass panel ahead of the main door
glass with a chrome/stainless division bar, rubber seal and small latch. Glass stayed mostly in rubber gaskets
with bright frames through the 1970s. The 1982 Audi 100 C3 introduced flush side glass and recessed rain gutters,
and the 1982 Sierra used a bonded windscreen [S47][S16][S17]. For 1980s aero cars, model bonded glass with a
10-20 mm black ceramic border instead of a chrome gasket [S47]. Many 1980s cars retained black rubber windscreen
gaskets and exposed door frames; full flush glazing is a late-1980s/1990s norm (estimate). 1960s-70s windshields
are curved laminated glass; side windows are mostly flat or slightly single-curved tempered glass; compound-curved
side glass becomes common in the late 1980s/1990s (estimate).

**Wipers, 1960s-1980s.** 1960s cars generally had two-speed electric wipers; 1968 Cadillac had three speeds as
standard [S8]. Hidden wipers that park below the hood line appeared on 1967 Pontiac and 1968 Cadillac and spread
across GM by 1975 [S45]. Intermittent wipers were invented by Robert Kearns; Ford offered them first in 1969, GM
in 1974 and Chrysler in 1977 [S46]. Wiper arms are bright stainless/chrome in the 1960s and satin black more often
in the 1970s-80s (estimate). Rear wipers are common on 1970s-80s European hatchbacks and estates and on 1980s US
hatchbacks/minivans (estimate).

**Aerials, 1960s-2000s.** Through the 1960s-70s the default is a fixed chrome-base mast on the front right wing
(US) or near the A-pillar/cowl or rear wing (Europe), typically a three-section telescoping mast about 0.7-1.0 m
tall (estimate) [S48]. Power retractable antennas were a luxury option in the 1960s-70s and common on luxury cars
in the 1970s-80s [S48]. GM pioneered in-glass windshield antennas in the 1970s; they were widely used in the
1980s [S48]. Model a 1960s-70s car with a fender mast unless it is a luxury car with a power antenna; many 1980s
cars have no visible mast. 1990s cars typically have a fixed mast at the front fender or rear roof, or a
power-retractable mast on luxury cars; rear-window in-glass aerials also appear in the 1990s. Compact fixed poles
spread in the 2000s; the shark-fin aerial first appeared on the 2001 BMW 7 Series and reached Japan on the 2005
Lexus IS [T20].

**Glass, wipers and aerials, 1990s-2000s.** Flush side glass is normal by the 1990s; a secondary timeline cites
the 1982 Audi 100 and 1986 Ford Taurus as milestones toward flush glazing and handles [T16]. Visible black ceramic
frit and a flush surface are the modelling cues. A secondary "transparent shade band" appeared on the 1997 Nissan
180SX, reducing UV transmission from about 31% to 8% [T15]. US passenger-car glazing normally requires at least
70% light transmission; NHTSA interpretations permit darker rear glass in MPVs/SUVs, which is why deep privacy
tint concentrates behind the front row on those vehicles [T17][T18]; regular passenger cars of the period
usually have green/grey tint rather than limousine-dark rear glass. Two black articulated wipers with visible
arms are the 1990s norm, some parking partly under the cowl; Mercedes introduced rain-sensing wipers on the 1995
E-Class [T19]. Flat/beam blades appear on premium cars around 2000 and spread through the 2000s, but conventional
frame blades remain common on ordinary cars throughout the period (generalisation). Rear wipers are common on
hatchbacks, wagons and SUVs and absent on sedans.

**Plates.** US 12 x 6 inch (305 x 152 mm; AAMVA uses 12 x 6 in = 304.8 x 152.4 mm) plates were agreed in 1956
with two mounting holes; mount centrally on the rear bumper/valance and, in most states, on the front bumper
[S49][T21][T22]. Use embossed metal with state colours and a visible plate-light above the rear plate (estimate
for lamp placement). Europe: most plates are 520 x 110 mm or 520 x 120 mm; older national variants include
440 x 120 mm in Finland and 360 x 110 mm front plates in Italy [S50]. The EU type-approval rule requires mounting
spaces of 520 x 120 mm or 340 x 240 mm [T23]; Germany and France use 520 x 110 mm plates [T24], Austria
520 x 120 mm [T25], so a 520 x 110 mm plate in a roughly 520 x 120 mm recess is a safe 1990s-2000s default unless
modelling Austria. The EU blue band with stars came only with Council Regulation (EC) No. 2411/98 (3 November
1998), specifying a blue band at the extreme left at least 98 mm high and 40-50 mm wide; it does not set plate
dimensions [S51][S50]. 1960s-80s European cars should therefore have no blue EU band: white/yellow embossed metal
plates with black characters and national marks (estimate). Japan: medium passenger plate 330 x 165 mm, large
plate 440 x 220 mm [T26].

**Exhaust, 1960s-1980s.** Most 1960s cars had a single exhaust with a hidden turn-down tip behind the rear wheel
or under the bumper; dual exhausts and visible chrome tips were mainly on V8 performance cars [S53]. Model the
base car with no visible tip beyond the valance. For 1969-72 Chevelle SS, the chrome tips extend 2.44 in
(62 mm) +/- 0.25 in (6 mm) beyond the lower valance and hang 0.88 in (22 mm) below it [S54][S55]. 1970 Camaro
tips exit straight; 1971-72 tips angle inward [S57]. The aftermarket F-body "hockey stick" tip is 20 in (508 mm)
long with a 2.5 in (64 mm) inlet, a 45-degree cut and 4.25 in (108 mm) vertical drop [S56] (aftermarket, not
stock). Typical aftermarket angle-cut chrome tips measure 1¾ in (44.5 mm) ID x 8 in (203 mm) long x 2 in
(51 mm) high, 2 in (51 mm) ID x 9 in (229 mm) x 2¼ in (57 mm), 2¼ in (57 mm) ID x 11 in (279 mm) x 2½ in
(64 mm), and 2½ in (64 mm) ID x 13 in (330 mm) x 2½ in (64 mm) [S52]. Use 45-degree angle cut and 50-65 mm
diameter for period-looking 1970s performance tips; aftermarket, so verify the individual car. Base 1980s cars
generally used a single exhaust with a hidden turn-down; performance and upmarket cars used dual exhausts with
larger chrome/stainless tips, often oval/rectangular or angled round, about 45-65 mm diameter and projecting
30-80 mm past the valance (estimate; diameter range supported by tip sizes [S52]). Model recipe: 1960s hidden
single turndown under the valance; 1970s hidden single on base cars, twin chrome angle-cut tips on performance
models (straight or angled inward per model); 1980s hidden single on base cars, visible polished/stainless dual
or large single tip on sporty trims. Place dual tips symmetrically about the centreline, 30-65 mm below the
valance and 40-62 mm beyond it where period references show visible tips.

**Exhaust, 1990s-2000s.** A secondary overview traces decorative exhaust tips to the 1950s/1960s and notes they
became widespread even on economy cars by the 2010s, sometimes as cosmetic finishers with the real pipe hidden
[T40]. For 1990-2009 model them as a gradual upgrade: plain round steel pipes on base cars, polished round/oval
tips on sport and luxury trims, and larger integrated bumper finishers becoming common in the 2000s. Twin tips on
upper-trim V6/V8 cars and SUVs; twin/quad tips on performance and luxury in the 2000s; plain pipes still common
on base cars.

## Sources for Part B

1960s-1980s sources, labelled S:

- S1 https://www.ecfr.gov/current/title-49/subtitle-B/chapter-V/part-571/subpart-B/section-571.111
- S2 https://crashstats.nhtsa.dot.gov/Api/Public/Publication/812354
- S3 https://www.nhtsa.gov/interpretations/77-127
- S4 https://www.nhtsa.gov/interpretations/8517a
- S5 https://eur-lex.europa.eu/legal-content/EN/TXT/HTML/?uri=CELEX%3A31971L0127
- S6 https://unece.org/fileadmin/DAM/trans/main/wp29/wp29regs/2013/R046r5e.pdf
- S7 https://en.wikipedia.org/wiki/Side-view_mirror
- S8 https://en.wikipedia.org/wiki/Cadillac_de_Ville_series
- S9 https://en.wikipedia.org/wiki/Cadillac_Eldorado
- S10 https://falconparts.com/1960-1965-outside-rear-view-mirrors.html
- S11 https://tbirdparts.com/wp/wp-content/uploads/2018/07/Bird-Nest-2019-Catalog.pdf
- S12 https://www.oerparts.com/product/9606231.html
- S13 https://www.ratsport.com/tex-black-door-mirror-c2x10126261
- S14 https://www.classiccaraccessories.co.nz/products/black-exterior-mirrors-tex
- S15 https://www.autodoc.parts/iparlux/9527820
- S16 https://autocatalogarchive.com/wp/wp-content/uploads/2025/09/Ford-Sierra-1982-UK.pdf
- S17 https://viaretro.com/2022/02/great-drives-ford-sierra-sapphire-gls/
- S18 https://www.aronline.co.uk/opinion/morris-marina-doorhandles/
- S19 https://www.oerparts.com/product/r5001.html
- S20 https://www.oerparts.com/product/6272581.html
- S21 https://www.classicindustries.com/product/6272581b.html
- S22 https://www.steevesagencies.com/wp-content/uploads/2015/03/Section-B-Exterior-Handles.pdf
- S23 http://center.postech.ac.kr/homepage_data/publication_dissertation_thesis/MS_HayoungJung.pdf
- S24 https://ftp.idu.ac.id/wp-content/uploads/ebook/ip/BUKU%20ERGONOMI/BUKU%20INGGRIS/Ergonomics%20in%20the%20Automotive%20Design%20Process.pdf
- S25 https://www.nhtsa.gov/interpretations/aiam1084
- S26 https://www.nhtsa.gov/interpretations/16-000385-49-cfr-part-581-response-alliance-global
- S27 https://www.motor1.com/features/810335/why-cars-dont-have-rubber-bumpers-anymore/
- S28 https://www.carscoops.com/2022/07/why-1970s-cars-had-big-bumpers-and-they-werent-all-ugly/
- S29 https://driventowrite.com/2015/06/13/theme-evolution-from-iron-bars-to-plastic-assemblies/
- S30 https://www.fordmaverick.com/yrtoyr.htm
- S31 https://www.curbsideclassic.com/automotive-histories/automotive-history-the-history-of-the-vinyl-roof-part-2-peak-vinyl/
- S32 https://en.wikipedia.org/wiki/Hood_ornament
- S33 https://www.thehenryford.org/collections/explore/sets/detail/motor-mascots?AssetId=THF152948
- S34 https://en.wikipedia.org/wiki/Headlamp
- S35 https://crashstats.nhtsa.dot.gov/Api/Public/Publication/803390
- S36 https://www.nhtsa.gov/interpretations/1983-249
- S37 https://www.nhtsa.gov/interpretations/nht68-242
- S38 https://www.nhtsa.gov/interpretations/nht70-11
- S39 https://www.ecfr.gov/current/title-49/subtitle-B/chapter-V/part-571/subpart-B/section-571.108
- S40 https://www.hella.com/en/Company/History-3893/
- S41 https://unece.org/sites/default/files/2025-05/R06r7e.pdf
- S42 https://treaties-prod.un.org/doc/Publication/MTDSG/Volume%20I/Chapter%20XI/XI-B-16-6.en.pdf
- S43 https://api.parliament.uk/historic-hansard/lords/1961/aug/01/flashing-direction-indicators-on-cars
- S44 https://www.shopfesler.com/blogs/news/why-vent-windows-disappeared-astro-ventilation
- S45 https://www.curbsideclassic.com/blog/tech/curbside-tech-a-deep-dive-into-gm-wiper-systems-part-1/
- S46 https://www.newyorker.com/magazine/1993/01/11/the-flash-of-genius
- S47 https://www.hemmings.com/stories/the-art-of-engineering/
- S48 https://itstillruns.com/history-car-antennas-5124498.html
- S49 https://www.aamva.org/getmedia/12dbc407-04e0-4655-a934-207a28324e6c/Best-Practices-Guide-for-Improving-ALPR.pdf
- S50 https://en.wikipedia.org/wiki/European_vehicle_registration_plate
- S51 https://eur-lex.europa.eu/legal-content/EN/TXT/PDF/?uri=OJ%3AL%3A1998%3A299%3AFULL
- S52 https://classicexhaust440.com/products/inside-roll-angle-cut-tips-copy
- S53 https://autouniversum.wordpress.com/2022/09/24/jettisoning-the-by-products-of-combustion-then-and-now/
- S54 https://www.chevelles.com/threads/1969-1970-exhaust-tips.61375/
- S55 https://www.chevelles.com/threads/70-72-exhaust-tip-length-beyond-bumpers.75512/
- S56 https://www.pypesexhaust.com/product/1967-1981-f-body-long-hockey-stick-exhaust-tips-25-inch-inlet-304-stainless-steel-evt58
- S57 https://www.nastyz28.com/threads/exhaust-tips-qs-whats-correct.91534/
- S58 https://mossmotors.com/media/wysiwyg/catalogpdf/sp7_catalog_web.pdf
- S59 https://www.camarocentral.com/1970_1981_Camaro_Body_Molding_Kit_with_Black_Insert_p/77420.htm
- S60 https://www.tamrazs.com/1978-81-camaro-front-bumper-urethane.html
- S61 https://en.wikipedia.org/wiki/Woodie
- S62 https://patents.justia.com/patent/5340174

1990s-2000s sources, labelled T:

- T1 https://www.ecfr.gov/current/title-49/section-571.111
- T2 https://www.govinfo.gov/content/pkg/FR-1982-09-02/pdf/FR-1982-09-02.pdf
- T3 https://unece.org/sites/default/files/2024-02/R046r7e%281%29.pdf
- T4 https://backend.production.deepblue-documents.lib.umich.edu/server/api/core/bitstreams/7cb062fc-64e6-4638-a642-fa8940fcfa60/content
- T5 https://deepblue.lib.umich.edu/bitstream/handle/2027.42/49416/UMTRI-2000-23.pdf?sequence=1
- T6 https://deepblue.lib.umich.edu/bitstreams/6d48ea8a-107f-4359-938e-089433a8ff35/download
- T7 https://backend.production.deepblue-documents.lib.umich.edu/server/api/core/bitstreams/2e68ee4e-d57c-424c-bf19-1f4163afcea8/content
- T8 https://www.ecfr.gov/current/title-49/section-571.108
- T9 https://www.rdw.nl/-/media/rdwnl/documenten/fabrikanten/naslag/entry-dates-ece-regulations.pdf
- T10 https://eur-lex.europa.eu/eli/reg/2016/1723/oj/eng
- T11 https://www.bmwgroup-classic.com/en/history/historic-modeloverview-bmw/product-description-page.ad-1357-1.bmw-7-series-sedan-e32.content.html
- T12 https://en.wikipedia.org/wiki/Xenon_HID_headlamp
- T13 https://chemistry.beloit.edu/BlueLight/pages/hp/11oct99.html
- T14 https://bestcarweb.jp/news/159193?prd=3
- T15 https://www.nsg.co.jp/ja-jp/media/ir-updates/archive/announcements-1997/rear-window-shade-band-features-a-transparent-automobile
- T16 https://www.shopfesler.com/blogs/news/when-did-cars-get-flush-glass
- T17 https://www.nhtsa.gov/interpretations/1983-132
- T18 https://www.nhtsa.gov/interpretations/nht98-63
- T19 https://www.telecompaper.com/news/mercedes-develops-rain-sensitive-wipers--58881
- T20 https://bestcarweb.jp/feature/column/592686?prd=2
- T21 https://www.aamva.org/getmedia/12dbc407-04e0-4655-a934-207a28324e6c/Best-Practices-Guide-for-Improving-ALPR.pdf
- T22 https://aamva.org/getmedia/646bcc8a-219b-47d8-b5cd-726240473163/License-Plate-Standard-Edition-3_September-2025-Update.pdf
- T23 https://eur-lex.europa.eu/eli/reg_impl/2021/535/oj/eng
- T24 https://www.gesetze-im-internet.de/fzv_2023/anlage_4.html
- T25 https://www.ris.bka.gv.at/Dokumente/Bundesnormen/NOR40267389/NOR40267389.html
- T26 https://en.wikipedia.org/wiki/Vehicle_registration_plates_of_Japan
- T27 https://www.bmwblog.com/2020/04/12/bmw-door-handle-design-the-evolution-over-the-years
- T28 https://driventowrite.com/2020/07/21/hidden-door-handles-not-an-appreciation
- T29 https://oasis.postech.ac.kr/handle/2014.oak/92815
- T30 https://www.hella.com/partnerworld/us/News-Page/How-remote-car-keys-work-18714
- T31 https://www.webcartop.jp/2021/03/674471
- T32 https://www.carwow.co.uk/mercedes/s-class/news/10220/mercedes-s-class-tech-trends
- T33 https://media.lmctruck.com/pdf/FD/0010.pdf
- T34 https://driventowrite.com/2014/07/18/chrome-trim
- T35 https://www.motortrend.com/news/subaru-outback-model-history-photo-gallery
- T36 https://media.stellantisnorthamerica.com/newsrelease.do?fIId=541&id=381&mid
- T37 https://thunderbirdspecialties.com/2002-2005-thunderbird-grilles-stock-or-aftermarket
- T38 https://www.mentalfloss.com/transportation/cars-trucks/why-cars-dont-have-hood-ornaments-anymore
- T39 https://publications.europa.eu/resource/cellar/2509fe12-c174-4b40-9a3c-f967baa10df6.0004.01/DOC_1
- T40 https://www.tunnelram.net/news-blog/2019/4/16/exhaust-tips-a-styling-history

## What could not be checked

- **Sketchfab viewer HTML pages:** every new entry's viewer page returned an empty body on webfetch (JavaScript
  rendering or bot blocking), so the visible "License:" line on those pages could not be read; the licence was
  taken from each model's own Sketchfab API record (`/v3/models/<uid>`, the same record the page displays), not
  from a search snippet. One already-banked page loaded early on and confirmed "License: CC Attribution". Rejected
  rows whose licence came from the search API listing rather than a separate model-record fetch are marked by
  their search-record values; for a future import, re-check the licence lines on the pages in a browser.
- **Model contents and visual detail:** no model file was downloaded and no preview image inspected. "Contents"
  is what the description/tags state; interiors, separate glass, mirrors, handles and whether badges are geometry
  or texture could not be confirmed. Detail ratings are from counts, materials/textures, tags and descriptions,
  not from sighted review. Triangle counts are the platforms' viewer counts; baked size after decimation is not
  measured.
- **Page-load failures:** Rolls-Royce search returned HTTP 408; TurboSquid pages returned 403 (licence taken from
  the indexed record); Blender demo files returned 403; some search queries returned only irrelevant items. Those
  entries were left out of the usable list.
- **Part B:** several figures come from secondary sources (Wikipedia, period parts sellers, forum threads,
  popular-history articles); these are cited as such. Standard sizes and FMVSS/ECE dates were read from
  NHTSA/eCFR/UNECE texts where cited, but original SAE/ECE standards and owners' manuals were not opened in every
  case, and no part was measured first-hand. Estimates are marked. No Wikimedia Commons photograph was used, so no
  photo licence is listed.
- **Trade dress and maker rights:** no legal check was made. The CC licences cover the model authors' copyright
  only; the maker's marks and design rights are a separate question for Cody, especially for Jeep, Hummer,
  Porsche, Rolls-Royce, Ferrari and VW Beetle shapes.

