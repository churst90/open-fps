# Graphics: the world drawn from what it is made of

The plan for drawing the world in the client: a renderer used as a library beside the audio engine, a setting that
turns it on, and light that falls out of materials and geometry the way sound does. Written 2026-12-07 against main
at 16c65bf5. Nothing is built yet.

## Contents

1. What Cody asked for
2. What already exists
3. The renderer
4. How it sits in the client
5. Light from physics
6. Checking pictures without a sighted eye
7. The stages
8. What may run beside what
9. Decisions for Cody
10. What is free to use

## 1. What Cody asked for

Cody, 2026-12-07:
- "a checkbox toggle in the client settings ... on its own thread ontop of the client like the audio engine does."
- "I don't want a separate program, it should be part of the same client with the option of staying in the window or
  going full screen."
- "This would be part of the engine, not necessarily gameplay so I want to put this towards the top of the list."
- The audience is "anyone who wants to play and have fun without being bored with the graphics", and the graphics
  are to be "as good as we can possibly get them".
- There is no sighted tester. Section 6 says how pictures are checked without one.

The game stays audio first. The picture reads the same world as the sound and never becomes its source of truth:
nothing the server, the physics or the sound does may depend on whether graphics are on.

## 2. What already exists

What the renderer can use, and what it cannot yet:
- The world is triangles with materials (docs/GEOMETRY.md). `ClientGeometry.Built` is an immutable `TriangleWorld`,
  published off the game thread, so a renderer can read it without a lock. A `MeshAsset` carries a surface slot for
  each triangle, and whoever places it names each slot's material.
- Each vehicle kind has a closed shell from its parts list (`BodyShell`), with faces named panel, door, glass, roof
  and underside.
- Mesh assets the server names are fetched and cached on disk by `MeshAssetFetcher`. Textures and models can follow
  the same pattern.
- `ClientWorldState` holds every entity's interpolated transform and velocity, and `OtherBodies` and
  `StrideAccumulator` know when each foot lands.
- `OpenFPS.Astronomy` places the sun and the moon. `OpenFPS.Environment` has the clock, weather, rain, water on
  roads, fire and wind.
- `MaterialProperties` (`OpenFPS.Materials`) knows each material's density, hardness and roughness in millimetres. It
  knows nothing about light: no colour, no gloss, no metal.
- Both clients run a `GameLoop` thread and a `Watchdog` thread beside the UI thread. The GTK client's `GameWindow`
  draws nothing on purpose: it is the focus target Orca reads through AT-SPI. The Windows client is WinForms.
- The surfaces the generators make have no texture coordinates. Nothing has ever needed them.
- F11 is free in both clients. F12 is the world editor.

## 3. The renderer

Google Filament, used as a library in the way FMOD and Steam Audio are used.

Why Filament:
- It is a library, not an engine that owns the program. The client keeps its windows, its loop, its speech and its
  sound, and calls Filament from a thread of its own. Godot was the first candidate (2026-12-07), but it wants to be
  the program: its window, its main loop and its interface. Putting it inside a client that already has all three
  means rebuilding the client inside Godot and risking its screen reader support.
- It renders physically: materials are described by measured quantities (base colour, roughness, metalness,
  clearcoat for car paint, transmission for glass), lights in real units (lux, candela), and a camera with
  aperture, shutter and ISO. That matches the rule the sound is built on.
- What it ships with, read from its README and releases on 2026-12-07:
  - Version 1.81.1, released 2026-12-04, Apache 2.0 licence.
  - OpenGL 4.1 or later, Vulkan 1.0 and WebGPU backends on Linux and Windows.
  - A glTF 2.0 loader (`gltfio`) with skins, joints and morph targets, so animated people and car models load from
    one standard format.
  - Image-based lighting tools (`cmgen`, `libiblprefilter`).
  - A prebuilt Linux archive (72.8 MB) holding the libraries and the host tools, such as the material compiler
    `matc`.
- Its API is C++ only, with no C API. The client reaches it through a small C library of our own, built against
  Filament and kept in `lib/` beside libfmod and libphonon. OpenFPS.Native wraps it as it wraps those two.

What is not known yet, and stage 0 finds out:
- Whether Filament draws into a Wayland window natively. Its build notes list only X11 libraries for Linux. Not
  needed (Cody, 2026-12-07): screen reader users run X11, so the GTK client draws under X11 and says so elsewhere.
- Whether the release has a prebuilt Windows archive. It has (`filament-v1.81.1-windows.tgz`, 870 MB, MSVC static
  libraries for each C runtime), with no WebGPU backend.
- How the C library is built for Windows from this Linux machine, since the Windows client is cross-built here with
  `-p:EnableWindowsTargeting=true`. It is not: MSVC builds it on a GitHub Actions Windows runner
  (`.github/workflows/filament-windows.yml`, chosen by Cody 2026-12-07), against the `mt` libraries so the DLL needs
  no Visual C++ runtime. The artifact is named by the git hash of the C face's sources, and `publish-windows.sh`
  fetches the one matching its own sources (`tools/fetch-filament-windows.sh`), so a zip never carries a DLL built
  from other code. Cross-building with clang-cl was the other way; it needs Microsoft's SDK fetched under its
  licence and may not read MSVC's libraries.

What Filament does not do, and we write in C#:
- what to draw and in what detail at a distance
- which tiles are in view
- blending animations together
- placing feet on the ground

The rejected options:
- Writing our own renderer on Silk.NET is years of work to reach what Filament already does.
- Stride has a weak Linux side and is built around its own editor and loop.
- Unity and Unreal own the program, and come with licences and editors we cannot use.

## 4. How it sits in the client

- **The setting.** `ClientSettings.Graphics` is a checkbox, off by default, in both Settings dialogs.
  `ClientSettings.FullScreen` is a second checkbox, and F11 toggles it while playing. Both are real, labelled
  checkboxes that speak their state. Turning graphics on or off takes effect without a restart.
- **Off costs nothing.** With graphics off, no native renderer is loaded, no thread is started and no GPU is touched.
  The client is what it is today.
- **Its own thread.** A `Render` thread, below the mixer's priority. It reads published things only: the triangle
  world as `ClientGeometry` publishes it, and a copy of the interpolated transforms handed over once a frame. It
  never takes a lock the placement thread holds (memory "placement-thread"). Graphics may drop a frame; audio may not.
- **Failure is spoken.** If the renderer cannot start or loses its device, the client says why ("Graphics could not
  start: no Vulkan device"), switches graphics off for this run and carries on. A renderer fault must not take the
  client down (memory "mixer-callbacks-must-not-free" is the same lesson for sound).
- **In the window.** The picture fills the game window. In the Windows client it goes into a panel's HWND. In the
  GTK client, stage 0 chooses between Filament drawing into the window's own surface (X11, or Wayland if Filament
  can) and Filament drawing off screen into a GPU buffer that GTK shows as a texture (`GdkDmabufTexture`, GTK 4.14
  and later), which works under either. If neither holds up, the same process opens a second window for the
  picture, and Cody is asked first (section 9).
- **The screen reader is untouched.** Focus, keys, speech and chat behave the same with the picture on, off or full
  screen. The drawing surface takes no focus and adds nothing to the accessibility tree, so Orca and NVDA read the
  window as they do now. This is tested in stage 1, by hand with both screen readers and by a test of the window's
  focus chain.
- **Packages.** `OpenFPS.Graphics` is the managed renderer, a library project like Sound and Physics (Cody,
  2026-12-07): it turns the triangle world, the light cards and the entities into Filament scenes, and knows nothing
  of sound. It goes into `LibraryBoundaryTests.LibraryAssemblies` with the references it may have (Geometry,
  Materials, Native, Environment, Astronomy), and a host that wants pictures references it as it references Audio. The C library and its wrapper go in `OpenFPS.Native`.
  `OpenFPS.Client.Core` gains a `ClientGraphicsSystem` beside `ClientAudioSystem`, and each client head hosts the
  surface: these are the game, the library's host, as the audio's adapters are. The new project goes into the boundary surveys' reader and `tools/engine_packages/classify.py`. A
  ratchet keeps graphics and sound from referencing each other.
- **The wire.** Nothing changes until people have looks of their own (stage 7). The server sends what it sends
  today, and the picture is made from it.

## 5. Light from physics

The rule is the one the sound follows (memories "no-special-cases" and "sound-from-physics"): a picture falls out of
materials, geometry, the sun and the weather, never from a per-map touch-up.

- **A light card for every material.** Beside each acoustic material is an optical one: base colour as measured
  albedo, roughness, metalness, and for glass and water their transmission and index of refraction. Each value has
  a source on its line, as the acoustic ones do. Measured sources that cost nothing come first (memory
  "no-money-for-papers"). Stage 2 checks the CC0 values at physicallybased.info and the spectral albedos in
  published surveys. A test keeps every material in `AcousticRegistry` with a light card, so a new material cannot
  arrive without one (the same idea as the ModelKindTable guard).
- **Textures by projection.** The generators make no texture coordinates, and adding them to every generator would
  be a rule per shape. Surfaces are instead textured by projecting along the three axes and blending by the
  surface's direction (triplanar mapping), at the material's real scale: a British brick's face is 215 by 65 mm
  whatever wall it is on. Only models brought in from outside (people, car bodies) carry their own coordinates.
- **Texture sets from scanned materials.** CC0 sets from ambientCG and Poly Haven give colour, roughness, normal and
  height maps. They are photographed from real surfaces, so they are measurement in their own way. The light card
  says which set a material uses, and the set's average colour is checked against the card's measured albedo.
- **Sun, sky and night.** The sun's direction from `OpenFPS.Astronomy` and its brightness in lux from its height
  and the air. The sky's colour from a published clear-sky model, worked out from the sun rather than taken from a
  photograph. Clouds and rain from `WorldWeather`. At night, the moon, and lamps placed where the map's lamps are.
  The camera exposes in real units, as an eye or a camera would.
- **Wear where the physics puts it.** Wet roads where `RoadWater` says there is water (darker, glossier, puddles in
  the low spots), dirt where the geometry closes in (corners, the foot of walls), worn paths where people walk, tyre
  marks where cars brake hard, scorch where `Fire` burned. This replaces most of the hand set-dressing a large studio
  pays for.

## 6. Checking pictures without a sighted eye

The ear checks the sound. For pictures there is no eye on the team, so the checking is done by instruments, by
Claude looking, and by measuring against real photographs.

- **The camera instrument.** A tool renders any `/tp` spot facing any way to a PNG, with no window, on software
  Vulkan (Mesa's lavapipe) so it runs on any machine and on CI. Every stage leaves a fixed set of spots, rendered
  before and after each change, like the door renders.
- **Claude looks at every render.** Claude reads images. Each change gets its renders looked at and described:
  what is in view, what looks wrong. A second agent with no context looks too, as a fresh pair of eyes.
- **Failures that can be measured are measured**, not left to a look:
  - textures missing or stretched (texel density per square metre)
  - things floating or sunk (gap at every contact)
  - one thing through another (interpenetration)
  - flicker between two surfaces too close together
  - pictures too dark or blown out (exposure histogram)
  - feet sliding while planted (foot speed during the stance phase)
  - frame time over budget
- **Real photographs as the yardstick.** For a street, a wall or a car park in daylight, the renders are compared with
  CC0 photographs of real ones: colour, brightness spread, contrast, how much fine detail. This is the CC0
  recordings method (memory "a-body-fall-is-not-a-click") turned to light.
- **Players later.** Once sighted players are in the game, a command lets anyone say what looks wrong at the spot
  they stand on, and it is logged with the position and the direction they face.
- **Honest limits.** Claude can tell broken from right far better than ugly from beautiful. Motion is judged from
  frame sequences and from measured quantities, not watched. Faces will lag behind everything else.

## 7. The stages

Each stage ends with renders at fixed spots, the guards and a note in changes.md. Builds stay at 0 warnings,
including the Windows client.

0. **Can we draw in the client's window?** The C library against the Filament release. One lit, coloured cube on a
   `Render` thread in the GTK window under X11 (Wayland is not needed: screen reader users run X11), and in the
   WinForms window. On, off, windowed and full screen. Measured: Orca still reads the window, the mixer's dropout
   count does not change (`AudioDiagnostics`), and the frame time. One headless render to PNG on lavapipe. Settles
   the in-window question of section 4 and the Windows build. A spike on its branch; small. Done on Linux
   2026-12-07: an X11 child window of the game window, 150 to 165 frames a second at 2560x1600 on Vulkan, Orca
   unaffected (Cody). The Windows build is a GitHub Actions job (section 3), first run on the push that carries it;
   the dropout count is still to do. Vulkan is tried first, then OpenGL, for machines with no Vulkan driver.
1. **The checkbox.** The two settings, F11, the spoken failure, `ClientGraphicsSystem`, the `OpenFPS.Graphics`
   project, its place in the surveys and the ratchet. A first-person camera at the player's eyes following their
   facing. Tested with Orca and NVDA. Nothing in the scene yet but the sky's colour. Done on Linux 2026-12-07 and
   checked by Cody with Orca; the picture follows the audio camera when it is up. NVDA waits on the Windows build.
2. **The world in flat colours.** The light cards, every material with one. Tiles of `ClientGeometry.Built` as
   Filament meshes, one colour per material. Other people as capsules and vehicles as their `BodyShell`, moving.
   The camera instrument. This is where a sighted person can first follow Cody around. Done on Linux 2026-12-07:
   `LightCards` in `OpenFPS.Materials` gives every material a card (26 measured, 30 estimates, a test that lets the
   estimates only fall); `WorldPicture` sorts each piece of the triangle world into one flat-shaded mesh a
   material on a niced thread and hands it to Filament under 4 ms a frame; people are two boxes (clothes and a
   head) their collider's height, vehicles their `BodyShell` in its face materials, anything else its collider
   box. Glass is drawn as its 4 per cent reflection until stage 4. One fixed sun stands in for stage 3. The
   camera instrument is AudioLab `--picture` (a `/tp` spot, headings, pitch, size). The city spawn renders in
   about 300 ms (77,280 triangles in 527 pieces): pavement, road, ground, brick blocks with window strips and
   their shadows. The instrument draws the map's fixed world; people and vehicles moving are in the client and
   tested, and a test picture puts a person and a bus on a lawn. Vehicles come out nearly black: their panels are
   steel by their acoustic card, and bare metal with only a flat sky to reflect is dark. Paint is a layer the
   acoustic card does not have; it comes with car paint in stage 4.
3. **Light.** Sun and sky from astronomy and weather, shadows, the physical camera, night and lamps.
4. **Surfaces.** Triplanar texture sets per material, normal maps, how they are fetched and kept. Glass, water and
   car paint as their own physical kinds.
5. **Wear and weather.** Wet roads and puddles, rain falling, dirt by enclosure, worn paths, tyre marks, fire and
   smoke.
6. **Vehicles.** Bodies at their `VehicleSpec` sizes: the shell first, then CC0 bodies where the shape matters.
   Wheels turning and steering from the physics, suspension travel, lights, brake lights and sirens from `Signals`,
   doors as they open.
7. **People.** Bodies made from parameters (height, build, age) by a Blender script using MakeHuman's MPFB, CC0
   clothing, a skeleton. Walking driven by the gait the sound already uses, so a foot lands in the picture when it
   is heard; feet placed on kerbs and stairs. CC0 animation sets for the rest. Each player's look goes on the wire,
   appended (memory "component-wire-format"), so the wire hash changes here. Faces last.
8. **Things.** Items in hand, shop shelves and their stock, carts, props.
9. **The whole city at speed.** Detail by distance, only the tiles in view, many copies of one thing drawn at once,
   and quality settings (low, medium, high) for slower machines.
10. **Finish.** Anti-aliasing, glare from bright lights, a film-like tone curve, particles (rain, spray, dust,
    smoke).

Stages 0 to 2 are the "basic graphics" milestone: the world drawn, with people and cars moving in it. Stages 3 to 6
are where it starts to look good. Stage 7 is the longest: people are the hardest thing in graphics.

## 8. What may run beside what

- Stages 0 and 1 touch new projects, `OpenFPS.Native`, `ClientSettings`, the two Settings dialogs and the two game
  windows. The work in progress (contact delivery, doors, your own feet, the money ledger) touches sound, physics
  and the server, so stages 0 and 1 can run beside it. `ClientSettings` and the GTK `Menus.cs` are the only files
  likely to meet, and a merge there is small.
- Stage 2 adds the light cards to `OpenFPS.Materials`. Anything else changing the material table runs before or
  after it, not beside it.
- Stages 5 and 6 read the environment and vehicle code. They run after any work changing those files' public shapes,
  based on it.
- Stage 7 changes the wire, so the server and the Windows client deploy together then.

## 9. Decisions for Cody

Answered 2026-12-07: Cody approved the recommendation on all seven ("I approve your recommendations for all
questions"). So: Filament as a library; a second window only as a fallback, asked first; F11; textures fetched the
first time graphics are turned on; realistic; a player's look chosen from lists in words; stage 0 next, beside the
work in progress. Cody also asked that stages 0 to 2 be done before library v0.6 is cut, so v0.6 is the first
version with graphics.

1. **The renderer.** Filament, as a library in our own client (recommended); Godot, with the client rebuilt inside
   it; or our own renderer on Silk.NET.
2. **Where the picture goes if it cannot share the window.** Stage 0 tries hard to draw inside the game window. If
   Linux will not allow it, a second window from the same program is the fallback. Asked only if it comes to that.
3. **The full-screen key.** F11, which is free in both clients and is the usual key for it (recommended), or another.
4. **How the textures reach players.** In the client download, which makes the Windows zip some hundreds of
   megabytes larger, or fetched and kept on disk the first time graphics are turned on, as the meshes are
   (recommended).
5. **The look.** Realistic, as the physics already is (recommended), or stylised, which is easier on people and
   faces but goes against the rule that everything comes from what it really is.
6. **How a player chooses their look** (stage 7). From lists in words (height, build, skin, hair, clothes), so a
   blind player can choose as easily as a sighted one (recommended), or generated for them.
7. **Its place in the order.** Stage 0 next, beside the work in progress, then stages 1 and 2, then the order goes
   on with graphics running alongside (recommended).

## 10. What is free to use

A survey of free models, textures and motion for stages 4 to 8, made 2026-12-07 from the sites' own catalogues
(Poly Haven's and Sketchfab's public interfaces, counted) and their licence pages. Public domain (CC0) is taken
first; attribution (CC-BY) is usable, with the author named in the credits. Licences that forbid passing the file on
inside another product (most "free" models on TurboSquid, CGTrader and Free3D) are not usable: a game download does
exactly that.

- **Textures (stage 4): plenty, and good.** ambientCG has over 2,000 CC0 scanned materials up to 8K; Poly Haven 875
  CC0 textures. Both photograph real surfaces with colour, roughness, normal and height maps, at the quality
  commercial games use. Every material in the light cards can have a set.
- **Things (stage 8): good where they exist.** Poly Haven has 522 CC0 models, scanned or modelled to a high standard:
  props 176, industrial 98, furniture 85, tools 70, containers 68, plants 57, rocks 37, seating 34, electronics 32,
  lighting 30, appliances 22, trees 20, buildings 13. Shop stock, street clutter and furnished rooms can be filled
  from it. The Smithsonian has about 3,600 CC0 scans, accurate but museum objects.
- **Trees.** Poly Haven's 20 trees are fine for a park; a forest wants trees grown by rule, as the generators build the
  city.
- **People (stage 7): covered.** MakeHuman's bodies and core assets are CC0 (the MPFB plugin itself is GPL, which
  does not reach what it makes). Community clothes are a mix of CC0 and CC-BY, item by item. Quaternius's Universal
  Animation Library is CC0; Carnegie Mellon's motion capture may go inside a sold product but not be resold as data.
  The plan already drives walking from the sound's gait.
- **Vehicles (stage 6): the gap.** Not one CC0 road vehicle turned up: Poly Haven has a car under a cover, a tyre and
  two wheel rims; Sketchfab's CC0 vehicles are museum scans (boats, wagons, about forty aircraft); Kenney's 45 CC0 cars
  and Quaternius's are deliberately toy-like, which the realistic look (decision 5) rules out. CC-BY vehicles exist
  and some are usable, at about the standard of a game from 2010:
  - comrade1280's "Generic passenger car pack" (12 cars: saloon, estate, hatchbacks, minivan, pickup, SUVs, a sports
    car; 69,000 triangles in all) and "Generic civil service vehicles pack" (police car, taxi, ambulance, fire
    engine, school bus, city bus, tow truck, refuse lorry, van; 93,000).
  - DanielZhabotinsky's 1980s and 1990s cars under made-up names (a police saloon, a van and its ambulance, pickups;
    about 20,000 triangles each, textured, worn).
  Most of them, and nearly all of the most-liked free cars on Sketchfab (Porsche, BMW, Toyota, Fiat, Volvo, a
  Mercedes van), are copies of real makers' cars, some with the badge renamed. A car maker's design is protected,
  which is why commercial games license them; a public game should not carry copies.
- **The measured route for vehicles.** Wikimedia Commons sorts freely licensed car photographs by view: about 400
  side views, 450 front and 660 rear at the top level, and about a hundred subcategories under each. The outline of a
  type of vehicle (saloon, van, bus) can be measured from many of them, scaled by the wheel, averaged, and built as a
  body by a Blender script, then checked by laying our render's outline over the photographs (section 6). That
  gives every vehicle the same method, no maker's design and the realistic look; the CC-BY packs above can stand in
  meanwhile, or be measured against.

Sources: polyhaven.com (api.polyhaven.com), ambientcg.com, sketchfab.com (api.sketchfab.com/v3/search),
kenney.nl/assets/car-kit, quaternius.itch.io, 3d.si.edu/cc0, static.makehumancommunity.org/about/license.html,
extensions.blender.org/add-ons/mpfb, mocap.cs.cmu.edu, commons.wikimedia.org.
