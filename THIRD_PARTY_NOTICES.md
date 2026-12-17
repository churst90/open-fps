# Third-party notices

OpenFPS itself is MIT licensed (`LICENSE`). It is built on, ships with or was made from the following, each under
its own terms. Anyone who forks OpenFPS takes these terms with it.

## Native libraries shipped with the clients

- **FMOD** (Firelight Technologies). Not open source. The release downloads carry it under Firelight's free
  licence for small developers; a fork that ships it needs its own FMOD licence from fmod.com. Audio engine by
  FMOD Studio by Firelight Technologies Pty Ltd.
- **Steam Audio** (Valve Corporation), Apache License 2.0.
- **Filament** (Google), Apache License 2.0, built into `openfps_filament` by `tools/build-filament.sh`. Its
  KTX2 reader carries Basis Universal (Binomial), Apache License 2.0, and Zstandard (Meta), BSD.
- **NVDA Controller Client** (NV Access), GNU LGPL 2.1, Windows client only; it is loaded as a separate DLL.
- **Jolt Physics** (Jorrit Rouwe), MIT, through JoltPhysicsSharp.
- **SQLite**, public domain, through SQLitePCLRaw (Apache License 2.0).
- **.NET runtime** (.NET Foundation), MIT, inside the self-contained downloads.

## .NET packages

MIT: Arch, BCrypt.Net-Next, GirCore, JoltPhysicsSharp, LiteNetLib, MemoryPack, NAudio, Parquet.Net,
Microsoft.EntityFrameworkCore, Microsoft.Extensions.DependencyInjection, Microsoft.CodeAnalysis, System.Speech.
Apache License 2.0: Serilog and its sinks. BSD 3-Clause: Concentus (a port of the Opus codec).

## Data the maps are made from

- **OpenStreetMap** contributors, Open Database License (ODbL): streets, buildings and addresses in the real
  places (Magnolia, Texas and Albany, Oregon). © OpenStreetMap contributors.
- **Overture Maps Foundation**: buildings and places, under ODbL and CDLA Permissive 2.0 by layer.
- **USGS 3DEP** elevation and **NLCD** land cover: public domain (United States Government works).
- **US Census Bureau TIGER/Line**: public domain.

## People

- **MakeHuman** (MPFB2, makehumancommunity.org): the base body, the targets it is shaped by and the game-engine
  skeleton, CC0 (MPFB2's LICENSE.md, section C), in `OpenFPS.Graphics/People.bin.br`. None of MPFB2's program code
  (GPL) is used.
- **MakeHuman community asset packs** (files.makehumancommunity.org/asset_packs): the coat (donitz_monk_robe,
  suits02), the skirt (toigo_skirt_with_lace_ruffle, skirts01) and the hood (culturalibre_hero-heroine_hood_1,
  masks01), CC0 as each item's own .mhclo says, fitted to the body in `OpenFPS.Graphics/Garments.bin.br`.
- **NHANES 2015-2018** (CDC) and the **US Census Bureau**'s population estimates: public domain. Heights, weights,
  waists and arms by sex, age and BMI.
- **ANSUR II** (US Army anthropometric survey, 2012): public domain. Girth laws; soldiers carry more muscle than the
  population, so they are used only where NHANES has no measure.

## Textures

The texture sets the pictures are drawn with (`OpenFPS.Graphics/SurfaceTextures.json`) are fetched by the client,
not carried in the downloads. They are CC0 (public domain) scans from Poly Haven (polyhaven.com) and ambientCG
(ambientcg.com); the manifest names each set's page and authors.

## Car models

Twelve car bodies in `OpenFPS.Graphics/Vehicles.bin.br` are reduced from Sketchfab models under CC BY 4.0
(creativecommons.org/licenses/by/4.0/). Each is changed: badges, plates and textures removed, wheels replaced,
reduced. The game draws its own wheels, paint and lamps.

- "Dodge Charger SRT Hellcat | High Quality" by takeover (sketchfab.com/takeoverteam):
  sketchfab.com/3d-models/dodge-charger-srt-hellcat-high-quality-b222b6cb1d2c485293546b4157f48ecf
- "1980s Cadillac" by scorpion81 (sketchfab.com/scorpion81):
  sketchfab.com/3d-models/1980s-cadillac-e0bbaf9283b2413a8dae9b991fe121ff
- "Dodge Mini Ram Van 1984" by Luquita (sketchfab.com/speedmodel):
  sketchfab.com/3d-models/dodge-mini-ram-van-1984-2756928a6bf941b785f9c4143094c970
- "Corvette Stingray" by Harri3D (sketchfab.com/harrisondorn):
  sketchfab.com/3d-models/corvette-stingray-edabade6d6074197ba73a52809e398a4
- "Honda civic" by Aldios (sketchfab.com/Aldios):
  sketchfab.com/3d-models/honda-civic-ff844e296f214e709c0d0691d031c68b
- "Generic passenger car pack" by Comrade1280 (sketchfab.com/comrade1280): the Saloon, Hatchback, Wagon, Pickup,
  Coupe and Sport cars of the pack are used.
  sketchfab.com/3d-models/generic-passenger-car-pack-20f9af9b8a404d5cb022ac6fe87f21f5
- "Toyota GT Apex Trueno AE86 stock JDM" by Raain86 (sketchfab.com/Raain86): the body is used.

CC BY 4.0, changed: badges, decals, plates, engine, cabin and textures removed (the pack's cars are split into their own bodies and their
texture's colours read to sort trim from paint), wheels replaced, reduced. The makers named in the titles
are not endorsed by, and have nothing to do with, this game.

## Sounds

The recorded sounds in `OpenFPS.Client/ASSETS/SOUNDS` are free to use. Most of what the game plays is
synthesised from physics in OpenFPS's own code.
