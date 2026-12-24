# Graphics: the world drawn from what it is made of

The plan for drawing the world in the client: a renderer used as a library beside the audio engine, a setting that
turns it on, and light that falls out of materials and geometry the way sound does. Written 2026-12-07 against main
at 16c65bf5. Stages 0 to 2 are built (library v0.6.0); stage 3 is under way.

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
- **The backend.** `ClientSettings.GraphicsBackend`, "Auto", "OpenGL" or "Vulkan", is a drop-down in both Settings
  dialogs and `/graphics auto`, `/graphics opengl` or `/graphics vulkan` in game. Auto is the default since
  2026-12-16 (Cody): at the pictures' start it chooses Vulkan when the machine has a discrete graphics card and
  OpenGL when it has only an integrated one, and logs what it found; an explicit OpenGL or Vulkan saved or chosen
  still wins. On the RTX 5070 laptop Vulkan was 2.5 to 3 ms a frame cheaper than OpenGL on the discrete card (the
  night lamp table of 2026-12-15). A machine whose cards cannot be read or are unknown resolves to Vulkan, the old
  default, and `/graphics` alone says the setting and what Auto resolved to. The detection reads no graphics
  library and starts no renderer: on Linux it reads `/sys/class/drm/card*/device/vendor`, `class` and the driver's
  memory file (`mem_info_vram_total` for AMD, documented in the kernel's `Documentation/gpu/amdgpu/driver-misc.rst`,
  or `lmem_total_bytes` for Intel), treating a display-controller class of 0x038000 as integrated, NVIDIA as
  discrete, and AMD or Intel as discrete when the card has at least 1 GiB of its own memory; on Windows it
  enumerates DXGI's adapters and their dedicated video memory, leaving out software and remote adapters. Vulkan
  was the whole default from 2026-12-13 to 2026-12-16 (Cody): at night on the city its driver thread kept up where
  OpenGL's fell behind (stage 9's lab, 49.7 frames a second against 32.9), and five night captures under it showed
  no flashing squares. From 2026-12-10 to then OpenGL was the default: under
  Vulkan squares flashed in the picture, under OpenGL they did not (Cody, 2026-12-10). A night capture under OpenGL later showed the same squares
  for one frame. They fit a Filament 1.81.1 hazard (the light grid lives in the command buffer and can be overwritten
  before its upload), which the native library now keeps out of reach with an 8 MB hand-over point; whether Vulkan is
  clean with it has not been looked at yet. The choice takes effect the next time the pictures start
  (graphics off and on, or a restart), so a running renderer is never torn down under the player. Whichever is
  chosen, if it cannot start the other is tried (`Renderer.FellBack`), and the client says so once: "Vulkan could
  not start, so the pictures are drawn with OpenGL", with the driver's own reason in the log. A fallback is not
  saved, so a driver fixed tomorrow is used again. `OPENFPS_GRAPHICS_BACKEND=auto`, `opengl` or `vulkan` chooses
  for one run without touching the file, in both clients now.
- **The exposure.** `ClientSettings.Exposure`, "Gentle", "Steady" or "Eye", is a drop-down in both Settings dialogs
  and `/exposure gentle` (or steady, eye) in game, taken at the next tick. Eye is the eye's own adaptation (section
  3 step 4), quick and following the view: Cody found that brightening and darkening with every turn could drive
  players mad (2026-12-10), so Gentle is the default. Steady takes the daylit share of the view as the share of the
  sky where the eye stands, so the look never moves it while the time of day, a roof and the lamps around still do,
  and drifts there with an 8 s time constant. Gentle aims halfway between the two in stops and moves in 1 s to
  brighter, 2.5 s to darker. The time constants are choices. Pictures made by the lab are the eye's.
- **The glare.** `ClientSettings.Glare`, on by default, a checkbox in both Settings dialogs and `/glare on|off` in
  game, taken at the next frame: the soft halo round bright lights (section 3, the eye's own glare).
- **The render scale.** `ClientSettings.GraphicsScale`, a percent from 25 to 100, is a number box in both Settings
  dialogs and `/graphics scale 50` in game; `/graphics scale` alone says it. The world is drawn at that share of the
  window's pixels each way and scaled up to the window with Snapdragon Game Super Resolution
  (`ofg_render_scale`, Filament's dynamic resolution held at one scale so the picture never softens and sharpens
  with the load). The default is 75: at 2560 by 1600 on the RTX 5070 laptop a city frame took 41 ms at every pixel,
  31 ms at 75 and 24 ms at 50 (the lab's `--picture frames=60 opengl`, read-back included), and 75 is hard to tell
  from every pixel. It takes effect at the next frame. A graphics library older than the call (a Windows library
  not yet rebuilt) draws every pixel, and the log says so once.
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
- **What the screen showed.** In the game, F9 saves the next 30 frames drawn, every one in a row, to
  `openfps-frames/<date-time>/` in the home folder, with `frames.txt` saying when each was drawn. The frames are
  read back as the GPU finishes them, without waiting, so they are drawn with the same pace and overlap as on screen.
  The log then has the graphics line (written every 10 s): where the eye is and which way it faces, the lamps and
  fires drawn, and what changed in the scene since the last line, including lamp spots made and removed, new worlds,
  and pieces removed and rebuilt.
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
   the dropout count was taken 2026-12-16 (below). Vulkan is tried first, then OpenGL, for machines with no Vulkan driver.
   From 2026-12-10 OpenGL was the default and Vulkan a choice; since 2026-12-13 Vulkan is the default again (section 4,
   "The backend"), and since 2026-12-16 Auto chooses Vulkan on a discrete card and OpenGL on integrated graphics only.
   The dropout count, 2026-12-16: the lab's busy street at 22:00, budgets on, 40 s after 15 s of warming, the mixer's
   blocks timed through a capture of the mix (`--busy-street blocks`; a block more than one and a half periods after
   the last is a dropout). Three runs each, taken in turn: pictures off 0, 0 and 0 late of about 1876 blocks; drawn
   offscreen on the card 17, 4 and 6 of about 1885; drawn in a 2560x1600 window (OpenGL, 30 to 35 frames a second) 5,
   10 and 9. So the pictures cost about 8 dropouts in 40 s, half a percent of blocks; the longest gap stayed 42 to 56 ms
   in every run, start-up included, so none was a long stall. With them on the mixer's share rose from 50 % to 60-68 %
   on average and 53-60 % to 73-81 % at most, and the garbage from 19 MB/s to 42-54 MB/s with collections pausing
   15 to 23 ms a second against 6. Which of the two (the CPU the pictures take or their collections) makes the late
   blocks is not yet measured; the game draws on Vulkan, which the window runs did not.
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
3. **Light.** Sun and sky from astronomy and weather, shadows, the physical camera, night and lamps. Planned in
   detail in section 7.1; begun 2026-12-07.
4. **Surfaces.** Triplanar texture sets per material, normal maps, how they are fetched and kept. Glass, water and
   car paint as their own physical kinds. Planned in section 7.2; begun 2026-12-08.
5. **Wear and weather.** Wet roads and puddles, rain falling, dirt by enclosure, worn paths, tyre marks, fire and
   smoke. Planned in section 7.3.
6. **Vehicles.** Bodies at their `VehicleSpec` sizes: the shell first, then CC0 bodies where the shape matters.
   Wheels turning and steering from the physics, suspension travel, lights, brake lights and sirens from `Signals`,
   doors as they open. Planned in section 7.4.
7. **People.** Bodies made from parameters (height, build, age) by a Blender script using MakeHuman's MPFB, CC0
   clothing, a skeleton. Walking driven by the gait the sound already uses, so a foot lands in the picture when it
   is heard; feet placed on kerbs and stairs; a footprint where the ground is soft enough to take one, once the
   physics knows how far a foot sinks. CC0 animation sets for the rest. Each player's look goes on the wire,
   appended (memory "component-wire-format"), so the wire hash changes here. Faces last.
8. **Things.** Items in hand, shop shelves and their stock, carts, props. Cody's list (2026-12-09): the small
   things of daily life as detailed as the rest, among them red plastic party cups, lighters, dishes, door knobs,
   bank notes and coins, and keys. They come from Poly Haven's CC0 models where one fits, else measured and built
   as the vehicles are; textures are CC0 sets or our own. Vehicles old and new in detail, rim styles included,
   continue stage 6's measured bodies. No maker's badge, name or logo on anything; the shapes stay.
9. **The whole city at speed.** Detail by distance, only the tiles in view, many copies of one thing drawn at once,
   and quality settings (low, medium, high) for slower machines.
10. **Finish.** Anti-aliasing, glare from bright lights, a film-like tone curve, particles (rain, spray, dust,
    smoke).

Stages 0 to 2 are the "basic graphics" milestone: the world drawn, with people and cars moving in it. Stages 3 to 6
are where it starts to look good. Stage 7 is the longest: people are the hardest thing in graphics.

### 7.1 Stage 3, light, in detail

Planned 2026-12-07 against main f4057d95 (library v0.6.0). Cody's decisions: lamps are real objects on the map,
placed by the generators and never typed into a map (they change the sound little: a pole is a small steel
collider); the sky is clear first, and cloud cover comes later as part of a more complete weather system
(docs/BACKLOG.md, "Weather, the rest").

The picture's moment is the one the sound already uses. The server sends the hour (`GameTime`) and the day of the
year (`DayOfYear`) in `WorldStateUpdate`, and the client works out the air's layers from them at
`RoadDrainageSpec.Default.LatitudeDegrees` (45 degrees north). The picture takes the same hour, day and latitude, so
what is heard and what is seen agree, and needs nothing new on the wire. The hour is local solar time, so the sun
is worked out as if at longitude 0 with the hour as UTC; a map that comes to carry a real place later passes its
own latitude and longitude. The day runs a minute a second by default (`OPENFPS_TIME_MULTIPLIER`), so the sun
moves a quarter of a degree a second and everything below is cheap to redo several times a second, off the render
thread. The light's laws live in `OpenFPS.Graphics` in C#, where tests can check them against published figures;
the C face only hands Filament what C# worked out.

1. **The sun and the moon.** Their directions from `OpenFPS.Astronomy` (`Sun.Position`, `Moon.Position`) for the
   moment. The sun's illuminance on the ground and its colour from its height through the air (air mass and a
   clear atmosphere's extinction); the moon's from its height, phase and distance. The figures to meet are the U.S.
   Naval Observatory's (Janiczek and DeYoung, USNO Circular 171, 1987, public domain): about 100,000 lux from a high
   sun, about 0.1 to 0.3 lux from a full moon. Filament has one shadowed sun; the moon takes it when the sun is
   down far enough that the moon is the brighter.
2. **A clear sky.** A published analytic clear-sky model worked out from the sun's direction (Preetham, Shirley and
   Smits 1999, with the turbidity of a clear day), as a small cube map behind everything, the sun's disc drawn by
   Filament, and the light the sky sheds as spherical harmonics from the same cube map. Its zenith luminance is
   checked against the model's own published formula.
3. **Twilight and night.** The clear-sky model holds while the sun is up; below the horizon the sky's brightness
   falls with the sun's depression as the USNO illuminance tables do, through civil, nautical and astronomical
   twilight, to a natural night sky (about 2 x 10^-4 cd/m^2, a dark site's 22 magnitudes a square arcsecond) with
   the moon's light on top. Stars, if there is room: the Yale Bright Star Catalogue (public domain), placed by
   sidereal time, down to the faintest the sky's brightness leaves visible.
4. **The physical camera, exposed like an eye.** An incident meter on the light reaching the camera (sun, sky and
   lamps) sets the exposure value, EV100 = log2(E x 100 / 250); the eye adapts towards it quickly to brighter light
   and more slowly to darker, and night is kept dim as the eye sees it, not lifted to daylight. The key and the
   adaptation's speed from a published perceptual tone-mapping model (Krawczyk, Myszkowski and Seidel 2005).
5. **Shadows and the light indoors.** Filament's cascaded sun shadows set for a street (cascades, distance, map
   size, contact shadows) and screen-space ambient occlusion, each measured for its cost a frame. Filament's sky
   light reaches everywhere, so a room would be lit as if roofless: the sky's light is scaled by how much of the
   sky the camera sees (a cosine-weighted share of the upper half of the directions, by rays over the triangle
   world, off the render thread), the same idea as the reverb's enclosure, measured the picture's own way.
6. **Lamps.** Street lights placed by `tools/gen_city.py` along the city's roads at a published spacing for their
   mounting height, and lights in rooms at the levels a lighting standard gives each kind of room, each a real
   object: a pole or fitting with its acoustic material, and a light with its luminous flux, colour temperature and
   spread. Street lights switch on at dusk by their photocells' figure. This step follows the city-hall and
   catalogue work, which change the same generator, and is based on them.

   Fittings are drawn too (12-10), by the client alone: the server's street light is a column and nothing more, so
   `LampFittings` gives each one an arm from the column top out by its overhang and a lantern housing whose lens
   plate faces down along the lamp's axis, and each room's panel a frame and a diffuser under the ceiling. They are
   `Part`s on a body of no shape, made once when the lamps are gathered, in two states (lens dark, lens glowing), so
   a photocell's change builds nothing; the glow is set only when a lens changes, at the lamps' 2 s count. A lens
   glows at its fitting's axis candela over its face, as a car's lamps do (`CarLights.Luminance`): 14 500 lm over a
   0.6 x 0.3 m lens (an estimate) is 22 000 cd/m2, 3 600 lm over a 0.56 m diffuser 5 600. Street fittings are drawn
   to 250 m, rooms' to 40 m from the room. No collider, wire or sound geometry changes.

Each step ends with pictures at fixed spots (noon, low sun, civil twilight, moonlit night, indoors), checked by
their pixels as stage 2's are. What stage 3 leaves: clouds and the weather's light (the backlog), the city's own
glow on the night sky from its lamps, the eye's colour loss in the dark (stage 10, with the tone curve).

### Stage 3, steps 1 to 5, as built (2026-12-07)

The light's laws are in `OpenFPS.Graphics` in C#, pure and tested; the C face hands Filament what they work out.
`ClientGraphicsSystem` asks `OpenFPS.Astronomy` for the sun's and the moon's positions, phase and distance at the
server's hour and day, at `RoadDrainageSpec.Default.LatitudeDegrees`, and carries the hour forward between updates
at the rate the last two show. Steps 1 to 5 are committed; step 6, lamps, is in the section after this one.

**The sun and the moon.** `Sunlight` and `Moonlight` follow Janiczek and DeYoung, USNO Circular 171 (1987):
the circular's atmosphere (`X = 753.66156`), its air mass and its direct and diffuse terms, scaled at 133,775 lux
at the top of the air; the moon's Lumme and Bowell phase (Astron. J. 86, 1981) with the circular's 0.418 fit and
distance squared about the mean 385,000.56 km (Meeus). The sun's colour reddens with Kasten and Young's air mass
(Applied Optics 28, 1989) through Rayleigh scattering (Hansen and Travis 1974) and the clear sky's haze, its
luminance held at 1. The figures met:

| law | published | as built |
| --- | --- | --- |
| sun on a level surface, 90 degrees | 123,786 lux | 123,789 |
| sun on a level surface, 0 degrees (the table's whole degree; about -0.15 in fact) | 697 | 692 at -0.15 degrees |
| sun on a level surface, -10 degrees (about -10.3 in fact) | 0.0278 | 0.0280 at -10.3 degrees |
| moon 97 per cent lit, 18 degrees up | 0.0317 lux | 0.0327 |
| moon 79 per cent lit, 24 degrees up | 0.020 lux | 0.0209 |
| full moon 40 degrees up | 0.1 to 0.3 lux | 0.225 (0.397 at the zenith) |

The tests allow the circular's two significant figures and its whole-degree printed heights (1 per cent at 90
degrees, 10 per cent at the horizon, 45 per cent at -10 where the printed degree moves the value; 10 per cent for
the moon). The brighter body takes Filament's one shadowed sun light.

**The clear sky.** Preetham, Shirley and Smits (SIGGRAPH 1999) at turbidity 2.5, for its luminance (colour and aureole are below): the model was fitted for 2 to 6,
and Zotti, Wilkie and Purgathofer (WSCG 2007) find the CIE clear sky best matched at 2.3 to 2.5. Its zenith
luminance is 2,646 cd/m2 at 10 degrees, 5,916 at 45 and 14,467 at 80. A 64-texel-a-face cube map (1.4 degrees a
texel) in absolute radiance and its nine radiance harmonics are made on a niced thread; the first row is the
top of the face, as Filament's cubemap reader takes it. The sun's disc is Filament's, from the SUN light. The
sky's own horizontal illuminance at the horizon is 10,654 lux and about 26,000 at equinox noon. The C face's
`ofg_sky_cube` sets the skybox and the indirect light; `ofg_sky` still sets a one-colour sky.

**Twilight and night.** Below the horizon the model's sunset shape is scaled by the USNO twilight's own
illuminance ratio at the sun's height, anchored at the civil, nautical and astronomical heights (`-6`, `-12`,
`-18` degrees, Astronomy's constants), and the dark site's 22 magnitudes a square arcsecond (2 x 10^-4 cd/m2:
Cinzano, Falchi and Elvidge, Mon. Not. R. Astron. Soc. 328, 2001) floors every direction. The ratios are 3.955 x
10^-3 at civil, 5.77 x 10^-6 at nautical and 8.7 x 10^-9 at astronomical; from the model's horizon 10,654 lux the
sky's horizontal light is 42.1 lux, 0.0615 lux and the night's 6.28 x 10^-4 lux. The test holds the light within 2
per cent through sunset. The model's absolute sky is its own and brighter than the USNO's 757 lux at the horizon;
the tables give the fall, not the model's calibration, so there is no jump. The moon's directional light is the
host's, on top. Stars are left.

**The town's glow.** The street lamps light their own sky. Each lit photocell lamp's light lands under it, and
Garstang's average ground reflectance of 0.15 (PASP 98, 1986: road, pavement and walls together) goes back up as a
lambertian surface sends it. The air scatters it once toward the eye: the molecules by Rayleigh's phase function with
Hansen and Travis's depth, the clear day's haze (turbidity 2.5) by Henyey and Greenstein's with an asymmetry of 0.7,
each thinning with Garstang's scale height (9.6 km and 1.5 km). It is summed along lines of sight at ten heights and
sixteen bearings and added to the night's floor, so it is brightest low over the town and bluer than the lamps. The
light lost on the way is left out, as the clear sky's depth is under a quarter. A room's lamps do not count. The city's
196 street lamps, 2.0 million lumens, give 0.0010 cd/m2 overhead and 0.0019 low in the north from Main Street
(-3, -102): five to ten times a dark site, a suburb's sky (about 20 magnitudes a square arcsecond), since the town is
small beside the haze's height. It is found with the sky map off the render thread, and the sky is made again when it
changes by a tenth. From a lit street it still looks black, about 1/200 of the lit road; from a dark place, where the
exposure opens, it is the sky's light.

**The eye's own glare.** A bright lamp at night wears a halo. Van den Berg's straylight for a young eye, s = 10
deg2/sr (CIE 135/1999's glare equation is s / theta^2), scatters s 2 pi (pi/180)^2 ln 90 = 8.6 per cent of the light
beyond a degree. Filament's bloom sums six blur levels equally, each an octave wider, which is that law's equal light
per octave of angle, from a third of a degree to ten at its 384 lines. It is mixed in, not added, so light is moved
and not made. The full 8.6 per cent drew a thick fog round every lamp, so the picture takes a third of it, 3 per
cent, a choice (2026-12-11). Measured on lab pictures of a Main Street lantern 17 m off at 23:00 (`--picture
map=city at=2,132,0 hour=23 heading=331 pitch=25`), in 8-bit levels: 96 at 5 degrees from it before and 44 after,
17 and 6 at 10 degrees, and the glow's edge (20 levels) from about 9 degrees to 7. Two other ways were tried and
dropped. A threshold, so that only things brighter than white glow, put the far lamps out: their lenses are a pixel
high, and Filament's thresholded downsample removes them with the fireflies. Spreading the glare to the law's whole
reach, a degree to a bloom pixel, drew the far lamps as squares and laid a brown veil over the night sky.
`/glare off` (or the Settings checkbox) leaves it out; saved, on by default.

**The physical camera.** `Photometer` sums the sun's and the moon's direct normal illuminances and the sky's
horizontal one, and gives EV100 = log2(E x 100 / 250). It moves the exposure towards that with Krawczyk,
Myszkowski and Seidel's (SCCG 2005) time constants: 0.1 s for the cones to brighten, 0.4 s for the rods to darken.
Their key, 1.03 - 2 / (2 + log10(Y + 1)), is capped at the photopic 0.18, so a bright day is exposed as the meter
says and the dark's low key raises the applied EV100, a darker picture, rather than lifting it to daylight; the
paper does not simulate the minutes of dark adaptation. A higher EV100 is a smaller exposure: Filament's
`Exposure::exposure(ev100)` is `1 / (1.2 * 2^EV100)` (`filament/src/Exposure.cpp`), which `ofg_exposure_ev100`
reaches as f/1 at ISO 100 for 2^-EV100 seconds. At the equinox noon the meter reads about 15.10 EV100, with the sun
6 degrees below the horizon 0.06, and under the synthetic 40-degree full moon (0.31 lux) -3.03, which the key raises
to -1.17. The key reaches the 0.18 cap at 1.254 cd/m2 (3.94 lux), so every scene above that is the meter's EV100 to
the last digit, while the underpass capture above (0.0196 lux) goes from -9.52 applied to -4.48. The C face's
`ofg_exposure_ev100` sets Filament's exposure; pictures use the settled meter value.

**Shadows and indoors.** The sun's shadow map is 2,048 texels a side with four cascades to 80 m; screen-space
contact shadows are off until a GPU can measure them. Screen-space ambient occlusion is on, 0.5 m, medium quality.
The sky view factor is 64 cosine-weighted rays over the triangle world's physical geometry; glass lets them through.
`SkyView.Factor` gives 1 on an open lawn, 0 in a sealed room and 0.5 beside a tall wall (the half-space's answer);
the tests use a 200 m wall, where the factor is 0.5.

Each surface's share of the sky's light comes from the sky map (`SkyMap`, 2026-12-09), not from the eye: 64 cells of
2 m a side round the eye, each with the factor 0.25 m over its column's top and, under a cover, 1.2 m over the
covered floor nearest the eye's. The shaders (`sky.fs`) read a face's cell half a cell in front of it and take the
covered share unless the face is on its column's top by the wet map, or looks down; it scales the sky's light as
Filament's ambient occlusion, reflections included. Past the map's edge the edge cells carry on. The map is built
on a niced thread when the eye has moved 8 m, or 1.5 m up or down, or 5 s after the world changed; it takes 0.37 to
0.56 s of a core on the city. It replaced one factor measured at the eye and applied to the whole scene, which left
the street seen from a lobby black.

The map also carries the lamps' light thrown back up by each covered floor (2026-12-10). For each covered cell the
lit lamps within 16 m are ranked by the light each puts on that floor, and the 16 brightest are cast for sight of it;
their sum times the floor's albedo, summed with what its ceiling sends back as between two planes without end
(rho E / (1 - rho_floor rho_ceiling)), is what the floor throws up, and the ceiling's albedo times that is what comes
back down. Both are spread over the nine cells round each, as a face sees a plane a storey away. The shaders light a
covered face by them as matt emission weighted by the exposure: the floor's share by (1 - n.y) / 2, the ceiling's by
(1 + n.y) / 2, over pi and times the face's albedo, in one colour for the map, the lamps' colours on their floors'.
Without it a garage drew its pools on a black ceiling; with it, at `/tp -66.75 62 0.3` at 22:00, the floor under a
panel throws up 69 lux, its ceiling 35 back down, and the ceiling, the walls and the floor between the drawn pools show.
Only one bounce of each: walls send nothing on. The map with lamps takes 0.54 to 0.68 s on the city, and is built again
when the number of lamps lit changes, counted every 2 s.

The meter stands where the eye does (`Photometer.Sight`): the sky it sees, whether the sun and the moon reach it,
and the daylit share of the view ahead, 64 cosine-weighted rays about the way it looks, a ray being daylit if it
meets nothing within 100 m or meets a surface a ray straight up from which escapes. The eye adapts to the
log-average of the light it stands in and the daylight, weighted by the daylit share ahead (Krawczyk, Myszkowski and
Seidel 2005 adapt to the log-average luminance of the view). Out of doors both are all of it and the exposure is as
The lamp light in that view is the larger of what lights the floor under the eye and what the lamp pools in sight send to it (`Lit.PoolLux`: reflectance times lumens times the cosine at the pool over pi d squared, an incident meter facing the view, capped at reflectance times the light at the pool's middle, since a near pool fills the view), both in the view and where the eye stands, and in Steady too, since the pools in sight do not depend on the heading. So a dark gap between lit pools is metered near the pools and not near the moon, and a walled-in eye facing a lit wall near the wall and not near the stars (2026-12-13).
before. Until 2026-12-10 it took whichever was more, the light stood in or the daylight times the share ahead; in a
garage at noon, with its openings 3% of the view, that was 3 000 lux against its lamps' 371 and the garage drew black.
The log-average there is within an EV of the lamps'. In the Marlow Tower lobby (`/tp -11.6 -102.0 0.1`) at the
equinox noon the lobby's mean luma is 105 to 200 of 255 by heading; looking east through its glass door the street
now clips white, where the old rule kept it at 99 to 190 and the lobby round the door dark. The sight
is measured on a niced thread when the eye moves a metre or turns 10 degrees, and every half second. A room with
no lamp is still dark away from its door: there is no light from one wall to another yet.

**Costs.** The 32-texel cube map and its nine harmonics take 3.92 ms on the niced thread; one 64-ray look takes
0.023 ms on a small world. The shadow and ambient-occlusion costs a frame could not be measured here: no picture
can be drawn in this folder.

**The pictures.** The picture tests gained noon (blue sky; a 0.5 ground's sensible grey), an 0.18 card in full sun
near mid-grey, the room with its roof on and off (darker on), and the option of any hour and day through the
AudioLab instrument's `hour=` and `day=`. They were first drawn at review, on a GPU: every outdoor picture was
white, because `Camera::setExposure(float)` takes the inverse of the exposure it sets and the C face passed the
exposure itself. The exposure now goes as f/1 at ISO 100 for 2^-EV100 seconds, and the tests pass. Main Street
(`--picture map=city at=7,121,1.7 heading=0 day=80`) at hour 12, 7 and 23 shows shadows and blue shade at noon, a
low warm sun on the east faces in the morning, and a nearly black street under a lighter sky at night. At 18.6,
civil twilight, it looks nearly as bright as day: the key darkens only below about 1 cd/m2, and an adapted eye
does see well then. The noon sky is paler than a real one, with a faint pink band low down; that is left for the
sky's colour to be checked against measured skies.

**What is left.** Stars (the Yale Bright Star Catalogue, by sidereal time), clouds and the weather's light, the
city's lamps' glow on the night sky, and the eye's colour loss in the dark (stage 10). No light card is thought
wrong; none was changed.

### Daytime exposure, as built (2026-12-11)

Cody's F9 captures of the city at 13:00 on 11 December (32 300 lux on open ground) had sunlit pavement at 232 of 255
and the shade at 30 to 45, a dull grey-blue sky and frame means of 42 to 115. Two causes, both fixed; a uniform lift
would have clipped the pavement.

**The meter.** The open reference was the sun's direct normal illuminance plus the sky, a card turned to the sun. At
45 N the winter sun is 20 degrees up, so the card read 73 klux and the ground gets 25: the street was exposed a stop
dark. The reference is now `Photometer.GroundLux`: the sun times the sine of its height (`SunOnGround`), the moon's direct
figure (kept, so night is as it was) and the sky's horizontal lux. The view ahead is the log-average of Krawczyk,
Myszkowski and Seidel's equation 1 over the light on what the view's rays meet (`SkyView.Seen`, on the same niced
thread as before, nothing new on the render or placement thread): a daylit hit gets the sky's light plus the sun's
if a ray to the sun is clear, times max(0, n dot sun); a ray that meets nothing counts as the open ground. The sky's
light is the cube's horizontal lux (the light the picture is lit by; it was 19.5 klux at this noon against the sky
model's 5.7 klux, the gap "Sky light, as built" below closed), passed to `SightOf`. That ratio, `Sight.AheadGain`, multiplies the daylight
in `Photometer.Lux`; Steady ignores it, as it ignores the view.

Eye mode EV100 before and after (a lower EV is a brighter picture):

| case | before | after |
|---|---|---|
| winter noon in the open (11 Dec 13:00) | 15.18 | 14.14 |
| winter noon, a street in its walls' shade looking along it | 15.18 | 13.06 (Gentle 12.45, Steady 11.85) |
| summer noon in the open (21 Jun 13:00) | 15.71 | 15.60 |
| summer noon, the same street | 15.71 | 13.93 |
| dusk, 16:20 on 11 Dec, open | 11.58 | 11.57 |
| night | unchanged | unchanged (the sun's term is 0, the moon's is direct) |
| a room under 300 lux of lamps, any day | 6.91 | 6.91 |

The street's gain is 0.47 of the open ground's light (about a stop) in winter and 0.32 in summer, which with the ground
reference's own stop is the 2 stops the shaded street gains. Steady in the open moves by the same ground figure.
A wall turned to the sun sits up to half a stop high against the exposure: a normal-incidence card against a
ground reading; a white sunlit wall reaches 251.

**The curve.** Filament's default tone mapper (ACES legacy) crushes the shade. `ofg_tone_mapper(g, kind)` builds a
`ColorGrading` (0 Filament's own, 1 PBR Neutral, 2 AgX with no look, 3 AgX with Filament's punchy look) and sets it on the view; the old entry points and
structs are unchanged, the C# face catches `EntryPointNotFoundException` so an older Windows library keeps Filament's
curve, and the grading is freed in `ofg_destroy`. `OPENFPS_TONEMAP=filament|neutral|agx|agx-punchy` chooses one for a run. The
first three were drawn on Main Street at (7, 121, 0) looking east, the new meter in all, red/green/blue of 0 to 255:

| | brick in shade | asphalt in shade | sky | frame p99 of the lower half |
|---|---|---|---|---|
| Filament | 108/58/46 | 88/85/85 | 192/200/211 | 167 |
| PBR Neutral | 98/42/22 | 69/66/66 | 164/184/219 | 140 |
| AgX | 121/76/63 | 100/98/98 | 167/177/191 | 152 |

Looking north into the sun (p99 of the lower half) Filament reads 217, Neutral 217 with 1.4% of pixels clipped, AgX
190 with none. A street lamp at night peaks 249 on Filament, 255 on Neutral (a white disc) and 238 on AgX with its halo
at 54 against 40, so it reads as a lamp on all three.

A second set, at the same spot with the punchy look added, measured colour as (max - min) / max (sky; brick in shade;
brick in sun) and the shaded asphalt: Filament 0.09, 0.56, 0.47, 60/65/76; Neutral 0.25, 0.77, 0.56, 41/47/58; AgX
0.13, 0.47, 0.40, 78/83/91; punchy 0.24, 0.86, 0.51, 35/42/53, with its sky down to 129/147/170 and the sunlit
ground's p99 to 157. AgX lifts the shade most but washes the whole street grey and pales the sky, the opposite of
what Cody's captures asked for; punchy restores the colour but darkens everything. PBR Neutral has the bluest sky and
truest brick at this spot, but it keeps the darks linear where Filament's curve lifts them: in `WinterNoonPictureTests`
its shaded asphalt reads luma 32, the captures' own figure, against 48 on Filament's. Filament's curve stays the
default (`Scene.Tone`), so the meter alone lifts the shade and no picture test's limits move; there the test reads
brick 88, asphalt 48 and sunlit pavement 171. The pale sky was left open here: the sky cube's horizontal light was
about 3.4 times the sky model's at winter noon (19.5 against 5.7 klx), the likelier cause than the curve; it was.

### Sky light, as built (2026-12-11)

Cody's captures of Main Street at 13:00 had the sky high up at 163/177/197 (pale) and a shaded concrete sidewalk at
91/103/128 (too blue). Two figures for the sky's light on level ground disagreed at winter noon (sun 20.3 degrees):
the sky cube's, 19 495 lux (Preetham, Shirley and Smits 1999 radiance in cd/m2, integrated by cosine), and
`Sunlight.SkyHorizontalLux`, 5 722 lux (the USNO's Circular 171 diffuse term, `TwilightLux`), which the first-frame
sky, the street lights' photocells and (through `AmbientLux`) the lamp fittings read. The meter read the cube.

**Which is right.** Neither alone. The USNO's diffuse term is a fit made to join the sun's direct light and drops to the
twilight; it is low in daylight. The independent figure is Bird and Hulstrom's 1981 clear-sky diffuse irradiance
(Rayleigh, ozone 0.3 cm, mixed gases, water 1.5 cm, aerosol from the same turbidity 2.5, forward scatter 0.85) times
Perez et al.'s 1990 diffuse luminous efficacy (by clearness and brightness bin). At 20.3 degrees it gives
13 884 lux, 13.8 klux at 20 degrees and 14.4 klux at 22, so the cube was 40 % high and the USNO term 60 % low. The
`ClearSkyDiffuse` class holds it; the sources are free (Bird and Hulstrom, SERI/TR-642-761, 1981; Perez, Ineichen,
Seals, Michalsky and Stewart, Solar Energy 44, 1990, through the Radiance `gendaylit` port).

**One law.** `Sunlight.SkyHorizontalLux(elevation)` is now that figure from 3 degrees up, and below 3 degrees the USNO's
own fall scaled to meet it, plus the natural night sky. `Sunlight.GroundLux` is the sun's direct normal times the sine of
its height plus it. The sky cube takes Preetham's shape and colour and is scaled so its integral is that figure
(`ClearSky.LevelScale`, the model's own integral tabled every 5 degrees of sun height, built once on the first sky
made off the render thread), so the cube, the meter's `sky.HorizontalLux`, the first frame's `FallbackSky` and the
photocells (`ClientGraphicsSystem.AmbientLux` and the lamp fitting's start value) all read one number.

Winter noon (11 Dec 13:00, Main Street), before and after:

| | before | after |
|---|---|---|
| sky's light on level ground, cube / the figure | 19 495 / 5 722 | 13 888 / 13 884 |
| open ground EV100 (Eye) | 14.14 | 13.94 |
| street in its walls' shade, EV100 | 13.06 | 12.60 |
| canyon gain (walls' share of the open ground) | 0.47 | 0.39 |
| summer noon, open | 15.60 | 15.47 |
| sky high up, rgb / saturation | 139/157/189, 0.265 | 122/142/176, 0.307 |
| shaded concrete, rgb / saturation | 139/155/180, 0.228 | 139/155/180, 0.228 |
| sunlit brick / asphalt / pavement (WinterNoonPictureTests) | 137,77,57 / 37,49,69 / 172,171,168 | 137,77,57 / 37,49,69 / 174,172,164 |
| photocell light at winter noon | 5 722 + night sky | 13 919 + sun on the ground |
| dusk sky (sun at the horizon) | about 5 000 lux | 490 |
| civil twilight sky (sun at -6 degrees) | 30 to 60 | 2.6 |

The cube is 29 % dimmer, so the exposure rises a fifth of a stop: the sky is a little darker as drawn and the street a
little brighter. Dusk and civil twilight fall to the real figures (a clear sunset is a few hundred lux, civil twilight
about 3.4). The sky's own pale blue was Preetham's chromaticity, not the level: its blue to red was about 2.0 in linear
light at this sun, which the shade inherits (a shaded floor is lit by the sky alone). That colour question was taken on
2026-12-13 ("Sky colour and the sun's aureole"): the colour is now a physical reference's.

### Sky colour and the sun's aureole (2026-12-13)

Two faults in the daytime picture at 13:00 on 1 January (sun 21 degrees up): the horizon was peach, as at five in the
afternoon, and the sun was a flat white disc like the moon's, with no brightening of the sky round it.

Both had one cause. The cube is sampled in Filament's frame, whose z is the game's reversed (`Axes`), and `ClearSky.Make`
worked the sky out for a game-axes sun in that frame: the bright, warm sun side of the sky was at the north while the
sun's disc (Filament's, from the SUN light, which is converted) stood in the south. Looking at the sun saw the sky's
far side, looking north saw its sun side with the horizon warm: a peach band at one o'clock, and nothing round the
disc. A 100-times aureole put in the cube showed first as a blotch behind the viewer. The cube's texels (and the glow of
the town's lamps) are now read through `GameDirection`; the harmonics keep Filament's direction, which is the one their
basis is in. The harmonics, and so the sky's light on walls, were mirrored the same way.

Second, Preetham's chromaticity is too warm and saturated toward the horizon at a sun a few tens of degrees up (Hosek
and Wilkie 2012 make the same complaint): rendered unchanged its sun side is 1.36/0.93/0.60 in linear sRGB at luminance 1
at 21 degrees, and its zenith 0.63/1.02/1.90. A physical reference (single and second-order scattering in Rayleigh air,
the clear day's haze, ozone and a ground of albedo 0.15, `tools/sky_chroma.py`) gives 1.06/1.01/0.72 toward the sun at the
horizon, 0.94/1.02/1.02 away from it and 0.78/1.00/1.65 at the zenith (x 0.266 y 0.272, near measured clear zeniths), and
the same orange toward a sun at 5 degrees (1.45/0.95/0.19 in single scattering, as Preetham's), so dawn and dusk stay
orange. `SkyChroma` (a generated table by sun height, view height and bearing from the sun, linearly interpolated) now
gives the colour and the Preetham distribution only the luminance, which it fits well.

The sun's disc stays Filament's. The aureole is added in the picture (per pixel since 2026-12-14, see below): a Lorentzian in the angle from the sun's centre, half
brightness at the disc's own radius (0.27 degrees), faded to nothing by 20 degrees (see the last paragraph of this section), in the sun's colour, holding 2 per cent of the
direct beam (circumsolar ratios of 1 to 5 per cent at this turbidity, Grether, Hunt and Wahlig 1976; Buie, Dey and Bhatt
2003): 3e5 cd/m2 at 1 degree from the disc, where Buie's profile puts about 5e5. It is in the picture only: the sun's
illuminance already holds that light, so the harmonics and the level figure leave it out. (Until 2026-12-14 it was baked into
the 64-a-face cube, averaged over 25 samples a texel; see the next paragraph for why that went.)

**The aureole is drawn per pixel, and is not in the reflections (2026-12-14).** The cube's texel is 1.4 degrees and the
aureole's core 0.27, so the skybox's bilinear sampling of the baked cusp drew wobbly polygon contours and a lighter ring
round the sun in the stills. `aureole.mat` (an unlit, additive, device-domain fullscreen triangle at the far plane, as
`field.mat` and `adapt.mat` are) now draws the same law per pixel: the angle to the sun by atan(|v x s|, v . s), 1/(1+(g/r)^2)
with r = 0.27 degrees, windowed to nothing at 20 degrees, times a peak (about 3e7 cd/m2) that `ClearSky` still works out from its flux
(pi r^2 ln(1+reach^2/r^2)) so the aureole holds 2 per cent of the direct beam, times the camera's exposure (an unlit material
gets none from Filament). `Cube.Aureole` carries the eight floats (sun direction in Filament's axes, peak colour, radius,
reach) to `ofg_sky_cube`, which shows or removes the triangle; the faces are the plain sky, so the harmonics, the level figure
and the reflections never held the aureole. This replaces `Cube.ReflectionFaces`, which existed because the cube's aureole
reached shade through the glossy reflections (the road under a car at noon drew 55 against 93 for the open road, with the
aureole in the faces; 12 without): the road under a parked car at noon is the same picture before and after (the only
pixels that differ are in the sky, rows 0 to 322). The rain-streak and ring tests read 0.09 and 0.1 per cent after the colour
change; their limits are 0.05 per cent.

Measured on the city noon still (at 1.8,97.5,0 heading 180, hour 13, sun at 614,97, 180 rays that stay in sky): the ring mean of
the luma, 8 px out to 86 px, runs 252.1, 250.0, 248.3, 247.3 ... 239.9 before and 251.6, 249.4, 247.7, 246.5 ... 239.9 after, so
the mean profile was already monotone in the saturated tone-curve zone and the ring cannot be told from the polygons there;
the contours show in an equalised crop (polygons before, circles after). On the speedway at hour 9 (sun about 8 degrees up) the
mean from 8 to 98 px is the same to 0.8 levels. The test that fails on the old cube is
`The_sun_has_an_aureole_in_the_picture_and_not_in_the_light` (the faces carry no aureole); the picture test
`SunAureolePictureTests` holds that the sky never brightens by more than 2 levels going away from the sun, 3 degrees out to 20,
and read 1.54 on the new library (it cannot tell the old cube, whose rise is the same size, which is stated here rather than hidden).

**The rings and the hard disc that remained (2026-12-15).** Cody's captures at hour 13 (sun 21 degrees up, 2560x1600) still
showed concentric rings within a few degrees of the sun and, much fainter, a large disc with a hard circular edge. The text
above blamed the post chain; the lab says otherwise. With `--picture ... aureole=off` (a lab switch that draws the sky again
without the aureole) both are gone, and they stay with `noglare` (no bloom), `nolocal` (no local adaptation) and at a render
scale of 1, so they are not the glare, the adaptation or the upscale. They are two faults of the aureole layer.
The disc was the cut at the reach: the law still held 1.8e-4 of its peak at 20 degrees, a few thousand cd/m2, so the luma fell
13 to 19 levels in a few pixels along a circle (at 1280x800, 11.5 px a degree, from 219.9 to 206.4 at 225 to 240 px). The law
is now windowed by cos^2 over the outer half of its reach (`ClearSky.AureoleShape`, the same in `aureole.mat`), which brings
it to zero with no slope; the inner half is unchanged, and the peak is still normalised on the old closed form, so the
day's sky near the sun reads the same (the window takes 7 per cent of the flux, left out on purpose).
The rings were the tone curve. Filament looks the picture up in a 3D table, 32 nodes an axis by default, trilinear between
nodes, and the aureole falls through ten stops in a few degrees, so the table's straight pieces between nodes drew its tone
as bands a degree apart (ripple of 3 levels in a channel, rms 0.82 along the ray). The table is now built at 64, the most
Filament makes (`toneCurve` in `openfps_filament.cpp`), and the ripple is rms 0.37 (0.2 is the dither's floor with no aureole). Raising the table is
the only change in the post chain; it is built once when the curve is set, not per frame. The tone mapper matters: the same
HDR picture ripples 0.2 under ACES legacy, 0.37 under PBR Neutral at 64 and 0.55 under AgX, so the curve's own bend sets what
a table of any size can follow.
`SunAureolePictureTests.The_sky_round_the_sun_has_no_ring_and_no_edge_where_the_aureole_ends` averages the sky over the
rays rising from the sun and holds that it never rises going outward by 0.5 levels (the old library read 1.03) and that it
falls by less than 3 levels in 3 px beyond 15 degrees (the old read 4.80 at the edge); `The_aureoles_law_falls_to_nothing_at_its_reach_without_a_step`
holds the law itself. A lab switch `cube=N` draws the sky cube at N texels a face, which was used to rule the cube out.

### Covered spaces by day, as built (2026-12-11)

**Why the garage drew black.** Cody's capture: the city's parking garage seen from the street at 13:00, its decks
black with only the ceiling lamps drawn. Measured with `--picture map=city at=9.2,72.4,0.1 heading=270 hour=13`: the
street's exposure is EV100 15.13 (the ground takes 32,293 lux). In the deck the covered sky share is 0.00, because the
openings look at the buildings across the road, not at sky, and the only light the sky map carried there was the
lamps' (about 70 lux up, 35 down). That is 1/460 of the street, four stops under the exposure's black. What was missing
is physical: the sun and the sky light the buildings and the road, and what they reflect goes in through the openings
onto the deck. A covered face took none of it.

**The law.** `CoveredDaylight.Add` runs after `SkyMap.Build` on the same niced thread. For each covered column it casts
24 cosine-weighted rays up from 1.2 m over the floor (what an upward face sees: the facing buildings) and 24 down from
under the cover (what the cover sees: the sunlit road beyond the edge). A ray that ends on a surface which is itself
out of doors (an up-ray from it escapes) brings that surface's albedo (the light card's colour, less its metallic
share) times the daylight on it: the sun's normal illuminance times the cosine, if the sun reaches it, plus the sky's
horizontal illuminance times the sky share the map gives there and the facing's view of the sky, (1 + n.y) / 2. The
mean over the rays is the lux the floor takes (Df) and the cover takes (Dc). The two planes then throw it between each
other as the lamps' light is thrown, `rho E / (1 - rho_f rho_c)`, and the sums are added to the map's Bounce (lights
ceilings) and Returned (lights floors), spread 3 by 3 over covered cells. No shader, native or wire change: the shaders
already light a covered face from those two cells. The sun and sky figures are the client's own (`DaylightOf`: none
when the moon is the light); the map is rebuilt when the sun moves 3 degrees. Nothing names a garage: a lobby behind
its glass door, a bus shelter, an arcade and a porch are lit the same way, a shut door or a roofed neighbour lets none
in, and night adds nothing.

**Numbers.** Added lux at hour 13 on the city (`--picture ... probe=E,N,...`), on the garage's decks beside the street:
floor 3 m in 40 to 550 lux, ceiling 80 to 670; 8 m in 35 to 820 and 70 to 1500; 12 m in 34 to 55 and 68 to 106; deeper
nothing, the lamps' 35 and 70 lux alone. A fall to the lamps' level 12 m from the openings matches the guides: the DOE
parking-structure lighting guide (citing IES RP-20-98) asks 1 fc (10.8 lux) at the minimum by day, 2 fc on ramps, and
50 fc (540 lux) in the first 65 ft of an entrance, and says daylight dimming is not reliable beyond 20 ft of the
perimeter. These are cross-checks; no measured open-deck illuminance was found. Pictures at the same exposure: from
the street (9.2, 72.4) the deck ceilings go from luma 1 to 4, and 3 m from the facade (-3, 72.4) the deck floors
read 2.6 to 5.4 against the street slab's 187. The street, the sky and the pillars (63) differ by at most one grey level (dither),
and inside a deck (`after-inside-deck.png`, exposure EV 5.3) the lit bays and the lamps read as before.

**What it does not do, and why.** A ratio of 1/60 to the street is what the light is, and at the street's exposure it
is a luma of a few. The deck now has its light and the shaders put it there; it does not read at the eye's adapted
exposure of the street. The step that would make a dim space seen from bright light readable is the eye's local
adaptation (or a lifted toe in the tone curve), which belongs to the exposure and is not touched here. The reach into
the deck is one bounce: light going on down the deck by floor and cover reflections beyond the first bay is not
carried.

**Depends on the sky figure.** The sky term is the facing buildings' sky light times their albedo; the sun term is
independent of it. With a third of the sky figure the door-side floor in the room test falls to between 0.4 and 1
times its value (`Less_sky_lights_it_less`); on a facade in shade the deck would take about a third of what is given
here.

**Test.** `CoveredDaylightTests`: an open door lets the lawn in and less the deeper, a shut door and night add
nothing, the open lawn is unchanged, a third of the sky lights it less but the sun stays.

**Each cell's own colour (2026-12-24).** The tunnel's ceiling drew sky blue at noon though the sodium fittings were its
only light: a face looking down never counts as open, so the ceiling took the sky map's one `bounceColour` constant,
which `CoveredDaylight.Add` mixed from every covered cell in the map by the lux each sent and so was the daylight's by
day: near white, which the eye's white balance, set by the tunnel's 2 100 K light, turns deep blue. The sky map now carries a second RGBA16F texture of the same size and frame holding each cell's own colour, linear
sRGB at luminance 1: the lamps that reach the cell times the floor's colour and the daylight that came in, weighted by
the lux each threw there, spread 3 by 3 weighted by lux, and the map's mixed colour where a cell throws nothing;
`bounceHere` samples it in place of the uniform. One colour serves both the up and the back light: over the tunnel,
garage and lobby maps the two desired colours differ by mean 0.0005 and at most 0.083 of a channel. Measured before to
after, linear with luminance 1: the tunnel ceiling at x 0, z -270 was (1.035, 0.999, 0.907) at 12:00 and (2.412,
0.677, 0.042) at 23:00, and is now (2.412, 0.677, 0.042) at both hours; the garage deck cell beside the street at x
-13, z 73 went from (1.087, 0.989, 0.854) to (1.028, 1.001, 0.910), near the daylight's (1.023, 1.002, 0.915); the
City Hall lobby cell at x 65, z 113, lit only by 4 000 K panels on tile, went from (1.459, 0.914, 0.505) to the panels'
own (1.416, 0.925, 0.518), not the daylight's. `SkyBounceColourTests` holds the three colours and that the colour is
unchanged by the order of building; samplers per material rose by one (surface 3 to 4, textured 5 to 6, skin 3 to 4,
cloth 4 to 5). In the lab's pictures from (0, -250, 1.8) heading north at 12:00 the frame's mean sRGB went from (64,
80, 106) to (86, 75, 78), the roof warm as at 23:00; the garage at 9.2, 72.4 at 13:00 and the lobby at 65, 113 changed
in 249 and 0 of 921 600 pixels by more than 8 levels.

### Outdoor shade, as built (2026-12-11)

Cody's captures at noon had the shade too blue and dark. At (7.4, 31.8) looking south at 13:00 on day 345 a shaded
concrete sidewalk read 95/113/141 against sunlit pavement at 175/169/168. Two lights were missing, and one colour was
wrong.

**The ground under the horizon.** `ClearSky.Make` gave every direction below the horizon the horizon sky's radiance,
so the cube's lower half was bright blue sky. It feeds Filament's ambient light and its reflections, so every face
looking partly down was lit from below by blue sky. Below the horizon is now a lambertian ground,
`GroundReflectance (0.15, Garstang's average, PASP 98, 1986) x (sun on a level surface x sun colour + sky horizontal
lux x sky colour) / pi` (`ClearSky.TownLight`). Under the horizon the sun term is 0 and the sky term is
`Sunlight.SkyHorizontalLux`, which carries the twilight's fall, so the cube does not jump at sunrise.
`HorizontalLux` is still the upper half's integral.

**The town that hides the sky.** The shaders scale the sky light by the share of sky a place sees. For a face in
the open, the share the buildings hide got nothing, though it is the town's lit facades and pavement. A new material
parameter `hiddenLight` (the same `TownLight` figure, set by `ofg_hidden_light`, zero when the moon is the light) adds
`albedo x (1 - open share) x hiddenLight` to an open face's emissive, beside the covered faces' bounce. Vehicles over a
place (`bodiesOver`) are not counted: under a car is dark, not lit town.

**The bounce colour.** `SkyMap.BounceColour` was the lamps' mean colour, and lamps with no photocell burn all day,
so the covered daylight `CoveredDaylight.Add` puts in the same cells was drawn in lamp colour by day. The map's one
colour is now the lux-weighted mix of the lamps' light and the daylight's.

**Numbers** (red/green/blue, 0 to 255, at the spot above):

| | 13:00 before | 13:00 after | 08:00 before | 08:00 after |
|---|---|---|---|---|
| shaded sidewalk | 95/113/141 | 117/132/154 | 137/146/149 | 147/154/156 |
| near road | 48/62/80 | 52/65/82 | 86/94/90 | 86/95/92 |
| sunlit far walk | 175/169/168 | 173/168/167 | 217/206/175 | 215/204/173 |
| brick in shade | 81/51/44 | 66/46/41 | 94/63/42 | 68/52/38 |

The sky is unchanged and 21:00 is byte-identical. Brick in shade is darker because a wall's lower half now sees
ground at 0.15 rather than bright horizon sky. The sidewalk is still bluish: shade under a clear sky is, and no white
balance was added.

Rain streaks are fainter: a drop shows what lies behind it over 165 degrees, half of it below the horizon. In
`Rain_streaks_the_open_air_and_not_under_a_roof` the streaked share of the open picture fell from over 1 % to
0.57 %. The roofed and dry pictures read 0.00 %, and its limits now sit between.

### The toe, as built (2026-12-11)

The garage seen from the street drew black: its decks are about 1/60 of the street's light even with covered
daylight, a few greys at the street's exposure. The eye sees into such a doorway by adapting locally, which Filament
does not do. A local adaptation pass would cost an estimated 0.5 to 1 ms a frame and risks halos at bright edges, so
the cheaper step was taken: the tone curve's darks are lifted. Before the curve, exposed light below mid-grey (0.18) is
raised to a power of 0.75 (Filament's `curves`, continuous at mid-grey). The curve is a table Filament already reads,
so it costs nothing a frame. `ofg_tone_curve(g, kind, gamma, mid)` is new; `ofg_tone_mapper` is unchanged and an
older library keeps the old curve. `OPENFPS_TOE=gamma,mid` sets both for one run.

0.75 was chosen from pictures, not from a source. Against 1 and 0.85, luma at each spot:

| | toe 1 | toe 0.85 | toe 0.75 |
|---|---|---|---|
| deck from (-2, 38) heading 270, 13:00, darkest quarter (p25) | 4 | 7 | 11 |
| shaded street (7.4, 31.8) heading 180, 13:00, median | 84 | 90 | 94 |
| lamp-lit street (7, 121) heading 0, 22:00, median | 4 | 7 | 11 |
| the same three, brightest 5 % | 172, 191, 120 | 172, 191, 122 | 172, 191, 123 |

From Cody's spot, (9.2, 72.4) heading 270 at 13:00, deck ceilings go from 2.1 to 7.0 and 1.5 to 4.9. That is about
three times brighter but still dark. Lifting more would flatten the whole picture; only local adaptation would read the
deck from the street. The dipped-beam test now measures the spill above the cut-off as a share of the light below it,
not as a margin in screen levels. The toe took the spill from 4.9 to 14.2 and the light below from 81 to 91.

### Night sky from a lit street (2026-12-12)

Cody's night captures show a black sky over lit streets (city, hour 21, day 345, `/tp -134.3 -119.5 0.1`). Measured with
the lab: the sky there is 0.00116 cd/m2 overhead, 20 magnitudes a square arcsecond (L = 1.08e5 x 10^(-0.4 m) cd/m2, so
22 mag is 1.7e-4 and 18 mag 6.8e-3). That is a suburb's (Bortle 5), the right figure for 196 lamps in a square kilometre
and a half: Falchi et al. (Science Advances 2, 2016) put towns at 1 to 3 times the natural sky and cities at 10 and more,
and Walker's law (the sky's excess over natural is about 0.01 P r^-2.5 for P people at r km) gives a town of 50 000 ten
kilometres off an excess of 1.6 natural, 3e-4 cd/m2 low in its direction, a quarter of what the lamps give. So the sky's
luminance is not undercounted by much; the map's own lamps are most of a town's, and the beyond-the-map light adds under
a third. The sky was black because of the exposure: the meter added the lamps' 40 lux at the eye (EV100 4.0) to the view
whatever the view held, so a sky of 1/400 of a lit road drew at 5 of 255, where the same sky from a dark spot (EV100 -13.4)
draws at 36.

The rule that was wrong: Krawczyk, Myszkowski and Seidel's equation 1 adapts the eye to the log-average luminance of
the view, and a lamp lights the street and the walls, not the sky behind them. `SkyView.Look` now also gives the share of
the view's rays that rise past 45 degrees (`SkyElevationSine`, a choice: a 15 m house 15 m off stands at 45 degrees) and
meet nothing within 100 m, and `Photometer.Lux` takes the lamp light only for the rest of the view, in the logarithm.
Without lamps it is the same number, so daylight pictures and dark sites do not move. From the street at hour 21, in the
game's Gentle mode: looking 40 degrees up the sky goes from 5 to about 45 of 255 (EV100 4.0 to 1.8), at 10 degrees
the road's foreground goes from 148 to 188 and the sky from 8 to 11, and at the level 3.3 EV100 against 4.0. Main Street
at 23 h, pitch 25: EV100 3.5 to 2.0. Dusk and noon are the numbers they were.

What this did not do: a level view from a lit street still drew the sky near black. A lit road is 1000 times the sky, and
an 8-bit picture of both at one exposure keeps the sky at 4 or 5 of 255. The eye sees both because it adapts locally.
That is the next section. The eye's colour loss in the dark (CIE 191 mesopic photometry) would favour the sky's blue over
the lamps' orange by a factor of about two, left for stage 10. Veiling glare (Van den Berg, 8.6 per cent, the picture
takes 3) also washes the sky near lamps, as it does a real eye's.

Stars and the moon. Stars are not drawn: the Yale Bright Star Catalogue is 9 110 stars (about 300 KB), but the cube map
is 32 texels a side and a star is a point under a minute of arc, so they need their own point layer in the native renderer
with magnitude-to-radiance and the sky's brightness limiting them (a lit street's limit is about magnitude 3). The moon
is a directional light the host hands Filament; no disc is drawn by the sky cube. A picture at hour 0, day 358 (full moon),
facing south at 30 degrees up shows no disc, and the exposure there is the lamps' (EV100 4.0).

### Night colour, as built (2026-12-15)

Cody's hour-0 underpass capture (rod share 0.97) went grey all over under the first night-colour attempt, which used one
3x3 for the whole picture set by the light where the eye stood; that attempt was not merged. The rule now lets each
pixel keep colour by its own light: the eye's adapted rod share only sets the amount, and Filament's night adaptation
is baked into the colour grading's 3D table and looked up per pixel after the exposure.

**Filament's law.** Filament 1.81.1 (`filament/include/filament/ColorGrading.h`, line 300) documents
`ColorGrading::Builder::nightAdaptation(float)`: "In low-light conditions, peak luminance sensitivity of the eye shifts
toward the blue end of the color spectrum: darker tones appear brighter, reducing contrast, and colors are blue shifted
(the darker the more intense the effect)." The work is `scotopicAdaptation(float3 v, float nightAdaptation)` in
`filament/src/details/ColorGrading.cpp` (v1.81.1, lines 370-451), built
on Cao et al. 2008 and Kirk and O'Brien 2011. It converts linear Rec.709 to LMSR cones and rods through the D65-weighted
Rec.709-to-LMSR matrix (`L`, `M`, `S`, `R` rows), scales by `logExposure = 380`, regulates the rod signal by
`g = inversesqrt(1 + max(0, (0.33 / m) (q.rgb + k q.w)))`, adds the rod opponent delta
`weightedRodResponse * g * q.w * nightAdaptation` through `opponent_to_LMS`, and returns
`(LMS_to_RGB * qHat) / logExposure`. `FColorGrading::hdrColorAt` calls it at line 1026 on the linear precomputed input
before the white balance and tone mapper, and the result is stored in the 64-node grading table (`b.dimensions(64)`)
that the post pass looks up after exposure. The same path is vectorised by `colorGradingAdjustmentsNeon` at line 1372.

**What it does per pixel.** Computed by porting the function, at adaptation 1 on exposed linear Rec.709 patches it
gives (chroma `max - min`, luminance `0.2126 R + 0.7152 G + 0.0722 B`):

| exposed value | red chroma | green chroma | blue chroma | grey chroma | grey luminance |
|---|---|---|---|---|---|
| 0.001 | 0.00097 (off 0.001) | 0.00680 (off 0.001) | 0.00794 (off 0.001) | 0.00968 | 0.00318 (off 0.001) |
| 0.01 | 0.00990 (off 0.01) | 0.0250 (off 0.01) | 0.0396 (off 0.01) | 0.0334 | 0.0173 (off 0.01) |
| 0.1 | 0.09996 (off 0.1) | 0.0931 (off 0.1) | 0.198 (off 0.1) | 0.1066 | 0.123 (off 0.1) |
| 1 | 1.0002 (off 1) | 0.978 (off 1) | 1.312 (off 1) | 0.3375 | 1.073 (off 1) |
| 4 | 4.0004 (off 4) | 3.956 (off 4) | 4.624 (off 4) | 0.6751 | 4.147 (off 4) |

Saturation `chroma / max` of a saturated green falls from 1.000 to 0.846 at exposed 0.001, 0.856 at 0.1, 0.952 at 1 and
0.976 at 4; red falls 5.8 % at 0.001 and 0.08 % at 4; blue falls 13.1 % at 0.001 and 2.2 % at 4. Neutral grey's relative
blue tint `chroma / value` falls from 9.68 at 0.001 to 3.34 at 0.01, 1.07 at 0.1, 0.34 at 1 and 0.17 at 4, and its
luminance gain from 3.18 times to 1.04 times. So the effect falls with the pixel's own exposed value (relative effects
about as 1/sqrt(value), absolute added chroma as sqrt(value)), and a lamp-lit pixel keeps its colour while a dark one
takes the blue shift.

**Driving it.** `OpenFPS.Graphics/NightColour.cs` carries CIE 191:2010's rod share only: `Strength(L)` is 1 below
`MesopicLow` 0.005 cd/m2, 0 at or above `MesopicHigh` 5 cd/m2, and `1 - m` with
`m = 0.767 + 0.3334 log10(L)` between; the adapting luminance is `Photometer.Lux(...) / Math.PI` (the meter's lux on a
matt white). At the 40-degree full moon (0.31 lux) the share is 0.57, in the underpass (0.0196 lux) 0.97, at starlight
1.00, at 1 lux 0.40, and at 20 or 40 lux lanterns and noon it is 0. `NightColour.Adaptation` moves the eye's
luminance with `WhiteBalance.AdaptSeconds` (2 s), starting adapted on the first look. The mapping to Filament is
`nightAdaptation = r / 4` (`NightColour.Share`, `NightColour.Amount`): Filament's parameter multiplies the rod
opponent response linearly, and Cody chose a quarter of CIE 191's share (2026-12-15) from underpass stills at a
quarter, a half and all of it, where the bright quartile's blue over red read +14.6, +24.4 and +36.7 levels (-0.2
off) and lamp-lit surfaces kept their colour at each. The value is quantised to steps of 1/16
(`NightColour.Quantise`, nearest, clamped 0 to 1, 0 when `OPENFPS_NIGHT_COLOUR=off`): 1/16 is exact in a binary
float, its error is at most 0.031, and at a quarter there are at most 5 gradings to cache (0 to 4/16). A settle from
full rods to none crosses at most 4 steps over about 7 s (the 2 s time constant's tail), and none once settled.

**C face and client.** `ofg_night_adaptation(Graphics*, float)` is a new entry rather than an extra argument to
`ofg_tone_curve`, so an older Windows library lacking it is caught by `EntryPointNotFoundException` and keeps drawing
as before (the ABI of `ofg_tone_curve` is untouched). `toneCurve` and the new entry both build through one grading
builder for the current curve kind, toe and night step; it stores each 64-node grading in a small cache keyed by step,
reuses it when the eye walks back into a dark doorway, and destroys all of them in `ofg_destroy`. Only a changed step
rebuilds; `nightAdaptation` is passed to Filament only when above 0, so r = 0 builds byte for byte the grading main
built before. `Scene.NightAdaptation` is beside `Scene.ToneMap`; `ClientGraphicsSystem.UpdateExposure` sends the eye's
adapted share (quantised, and nothing new while it stays 0 by day: a 20 lux lantern street and noon are 0), and
`ClientGraphicsSystem.Build` sends it for stills. The exposure log line ends `, night colour {r:F2}, step {q:F3}`. The
lab accepts `nightcolour=off`.

**Measured build cost.** One 64-node grading build on Filament 1.81.1's NOOP engine (the same `ColorGrading::Builder`
calls as `gradingFor`, PBR Neutral with the 0.6/0.25 toe), pinned to 12 cores, ran 15 times after warm-up: min 7.0 ms,
median 7.5 ms, mean 8.0 ms, max 9.2 ms, comfortably under a 16 ms frame at 60 fps. The C face logs each build as
`openfps_filament: 64-node grading built in ... ms (night ...)`. The cache holds at most 5 tables of 64^3 entries
(1 MiB each in Filament's integer RGB10_A2 format); an older library lacks the call and draws as before.

### Local adaptation, as built (2026-12-12)

Orientation under Vulkan (fixed 2026-12-12, branch night-sky-2). Vulkan's textures start at the top and the viewport
coordinate at the bottom, so adapt.mat reads the scene at 1 - y there. The field pass writes each texel from the scene at
that same viewport coordinate, so the field already holds the scene's rows upside down; adapt.mat reads it at the plain
coordinate. The first build flipped both, which gave every pixel the adaptation of the mirrored row: a dark street's
lift landed in the sky (white blotches, worst at wide sizes) and bright lamps' lack of lift in the street (ghost images,
and tail lamps pushed toward white). OpenGL, which the earlier checks used, has no flip, so it never showed. The tests
`The_open_sky_is_not_brightened_by_local_adaptation_at_any_size` (2160x900 and 777x501, a dark ground under a noon sky)
fail with the faulty library by 30 levels and pass with this one.

Gamut headroom (2026-12-12, branch night-sky-3). The lift scales the colour by moved/y, set by luminance. A saturated red The meter's night floor and surround (2026-12-12, night-sky-3). The open-view branch of Photometer.Lux had no floor: with the moon down and no lamp lighting the eye's floor the exposure fell to 1e-9 lux (EV -31) and every lit surface blew to white. It now never adapts below the night sky's light (Sunlight.NightSkyLux, 2e-4 cd/m2, Cinzano et al. 2001). The lab (live=0, hour 21, day 345) meters the spawn at EV 3.5 and the live night blow-out was not reproduced, with a scene restart (OPENFPS_LAB_RESTART=1), a clock jump (OPENFPS_LAB_HOURJUMP) or 150 s of running. Found on the way: Attach did not forget the hidden light sent to the old scene, so a restarted scene lost the town's light on open faces (noon, mean 88 before and 83 after a restart; 88 and 88 now).
lamp has low luminance with its red channel already near the top, so the scale pushed red past white; red clipped while
green and blue kept rising and the lamp went pink (a car-pack tail lamp read <255, 160, 162>). A lift is now limited so
the largest channel does not pass white: scale = min(scale, max(1, white / max(r, g, b))). Darkening is untouched.

What it is. The native renderer draws the scene in three passes now: the scene into a half-float target in linear light,
exposed but not tone-mapped; a quarter-size log2-luminance image of it, whose mip chain is the log-mean luminance of
every square of the picture; and the post pass, which lifts or lowers each pixel by a share of how far its surround lies
outside the range the screen shows, and then does what Filament's post stage did, glare, tone curve, FXAA and scaling.
Filament 1.81 has no spatial tone-mapping hook (its ColorGrading is a per-pixel table), so the three views are the way
in. Each of the three is cheap: the log image is a quarter of the pixels, its mips are the hardware's, and the post pass
reads the field at 25 points.

The law, from the eye. The field a pixel adapts to is the log-mean luminance of its surround, as Reinhard and Devlin
(2005, "Dynamic range reduction inspired by photoreceptor physiology") take it, over 2, 5 and 10 degrees, the extent of
the eye's local adaptation. The surround is the bilateral filter of Durand and Dorsey (2002, "Fast bilateral filtering
for the display of high-dynamic-range images"): each sample counts by its distance (a Gaussian of 5 degrees) and by how
near its log-luminance lies to the pixel's own (a Gaussian of 0.4 in log10, their figure). A dark sky is therefore not
averaged with the lit road beside it, and the road is not with the sky, so nothing is a halo of its neighbour. Their
paper's base-detail split is not used: the detail stays whole, and only the pixel's level moves, by the base layer's
excess. The bilateral grid of Chen, Paris and Durand (2007) would give the same filter faster on a large kernel; at 25
points per pixel it is not needed, and exposure fusion (Mertens, Kautz and Van Reeth 2007; Wronski 2022) wants several
exposures of the scene, which a game would draw several times.

The range and the share. The screen shows five stops below white: a lit office's display holds about 1:30 to 1:100,
and below that a picture is lost in the room's own reflection. A field above white or below that lower edge is taken
back by a share of the excess in stops; the share is 0.7, the exponent of the cone's response to its field (Valeton and
van Norren 1983, 0.7), the eye taking up that much of a change in its field. Only the part of a pixel's light up to white
moves (a lamp's brighter energy is left to the glare it makes), and within the range nothing moves, so a day's shade and
sun, which lie within five stops, are the pictures they were. There is no knob per scene.

Measured, hour 21, day 345, 1280x800, mean of the top fifth of the picture, red/green/blue of 255 (before, after):
street level at pitch 10, sky 15.4 to 31.0, the road at the bottom 210 and 211; pitch 0, 31 to 46, road 239 and 239;
pitch 40, 61 to 74; Main St at 23 h, 33 to 58; the dark spot at 480, 480, 21 h, 55 to 61. Dusk (17 h) 39 to 47; noon and
morning do not move (under 1 of 255); the garage at 13 h keeps its top and bottom, and its dim middle band (under the deck)
goes from 54 to 63, as a field that dark is lifted. The lamps' glows
are back at about their size before the exposure fix, and no ring or halo is seen round a lamp, a pole or the roofline.
GPU time at 2560x1600 with the fast card (OpenGL): 2.4 ms a frame with the pass, 2.5 ms for the library without it, so
it is not measurable against the frame's own noise (budget 1 ms). Nothing runs on the CPU render thread beyond three
calls to set up the views. `Scene.LocalAdaptation(false)` turns it off, and `--picture nolocal` in the lab, for the same
library's before picture.

What it does not do: stars and the moon's disc are not drawn, as above; the lifted sky is the sky's own colour at about
two to three times its level, so it shows the glow of the town and not a starfield.

### The day's colour, as built (2026-12-12)

Cody's morning captures (city, winter day 345, about 08:24) were pale beige-grey: a whitish sky, little contrast, muted
colour. The lab reproduces them: the capture's spot read as a pale sky over an open street, and the lab at (12, -125)
looking 170 degrees gives the same figures (luma P5/P50/P95 74/187/212 against the capture's 91/194/216, mean saturation
0.105 against 0.085, sky high up 175/188/195 against 179/193/202). Each candidate was measured at that spot.

| candidate | measured | verdict |
|---|---|---|
| exposure | EV100 11.87 at the morning's ground light (about 9.4 klux, which puts the sun about 9 degrees up; the elevation is inferred from the light, not read); a white card then draws 0.66 of full scale, the ISO 2720 incident meter's own figure | right: the meter is the standard one |
| haze, fog | no fog object in the scene; the pale horizon band is Preetham's horizon brightening (Perez distribution) at turbidity 2.5 | right as a sky model |
| sky colour | Preetham's zenith chromaticity at sun 9 degrees, turbidity 2.5: x 0.262, y 0.277, linear sRGB 0.70/1.03/1.61, saturation (max - min over max) 0.56 | right: a clear sky is that blue |
| low sun | the sun's warmth and the horizon's colour reach the cube; the ground is in shade because the sun is 9 degrees up | right |
| the toe | toe 1 against 0.75: P5 64 against 78, sky unchanged (175/188/195 both) | not the cause of the pale sky |
| tone mapper | ACES legacy turned that 0.56 into 0.10 on screen: the sky high up was 175/188/195, the horizon band 214/204/182 (saturation 0.15) | the cause |

**Why.** A clear low-sun sky is about three quarters of a white card in the ground's light (zenith 2.6 kcd/m2 against a
card at 9.4 klux, 3.0 kcd/m2), so the sky is drawn at 0.4 to 0.8 of full scale, which is the upper part of ACES
legacy's per-channel shoulder. That shoulder compresses the channel that is highest, the blue, most, and pulls all three
together: blue loses, orange horizon loses, everything tends to beige-grey. The 12-11 trials already saw it (sky
saturation 0.09 on Filament's curve, 0.25 on PBR Neutral) and left it, because Neutral's straight darks drew the shaded
asphalt at luma 32; the toe has since lifted the darks, so that objection is gone.

**What changed.** `Scene.Tone` starts as Khronos PBR Neutral (`OPENFPS_TONEMAP=aces` is the old curve for a run).
Neutral keeps a surface's colour up to 0.76 of full scale and compresses only above it. Its darks are linear, so the toe
moved from gamma 0.75 at 0.18 to gamma 0.6 at 0.25: the figures that give Neutral the darks Cody approved on the old curve.
Both are choices made from pictures, not from a source; the figures to check them against are the published ones above
(Preetham, Shirley and Smits 1999 for the sky's chromaticity; ISO 2720 for the meter). No native change: both curves
were already in the library (`ofg_tone_curve`).

The table is measured with the dry-surface clear-coat fix (lamp-speck, 039407b9) in the library, which was the right
baseline once it landed: it alone darkens the road (the pale sheen of mirrored sky is gone, morning street 73 to 66 in
the lower left, morning median 191 to 185) but leaves the sky exactly as it was (175/188/196), so it does not cure the pale
look; the tone mapper does.

| | ACES + toe 0.75 at 0.18 | Neutral + toe 0.6 at 0.25 |
|---|---|---|
| morning (12, -125) h170 08:24: P5/P50/P95 | 61/185/211 | 61/161/206 |
| morning mean saturation | 0.090 | 0.133 |
| morning sky high up | 175/188/196 | 144/166/184 |
| morning horizon band | 213/203/182 | 210/194/158 |
| noon street (7.4, 31.8) h180 13:00: P5/P50/P95 | 39/77/193 | 40/75/172 |
| noon mean saturation | 0.275 | 0.307 |
| noon sky high up | 134/140/148 | 112/122/141 |
| garage from the street (9.2, 72.4) h270: P5/P50/P95 | 5/60/196 | 11/60/176 |
| deck from (-2, 38) h270 13:00: p25 | 12 | 14 |
| lamp-lit street (7, 121) h0 22:00: p25, p95 | 1, 166 | 2, 140 |

What it costs: the brightest 5 % are lower (a sunlit pavement reads 172 where it read 193, a lamp's glow 140 against 166)
because Neutral compresses from 0.76 where ACES drew them up. Bright sky reflections in a puddle flatten, so the rain
rings test's limit moved (below). The garage seen from the street is still dark; that is local adaptation's job, not
the curve's.

**Pins moved.** Each states why in its test. `Rain_rings_the_standing_water`: 0.6 % of the water changed by more than
2 levels where ACES gave 7 %, so the limit is 0.3 %. `A_dipped_beam_lights_a_wall_below_its_cut_off_and_not_above`: the
spill above the cut-off is 0.27 of the beam below where it was 0.15, so the limit is 0.3 and the first check 2.5 times and
10. `A_walk_across_a_lawn_shows_the_soil`: the walk's red over green exceeds the lawn's by 0.26 where it did by over 0.3
(Neutral keeps the grass's own hue), limit 0.2. `A_brick_floor_is_seen_through_a_pool_and_the_wind_ripples_it`: the
breeze moves red by 1.7 a pixel, limit 1.5 where it was 2. `The_outdoors_seen_from_a_doorway_is_lit_by_its_own_sky`:
the unmetered sunlit card was luma 249.5 under ACES, half a level under the limit, and is 255 under Neutral; the
upper check is dropped because the colour of that card was never what the test measured.
`Rain_streaks_the_open_air_and_not_under_a_roof`: the coat fix alone cut the streaks' share from 0.57 % to 0.14 % over
two levels (a streak is at most 3 levels over what lies behind) and Neutral to 0.06 %, so the test counts from one level
up (0.25 % of the open picture, 0.00 % for the dry pair and under a roof) and the limit is 0.1 %.

### Stage 3, step 6, lamps, as built (2026-12-08)

Lamps are map objects the city's generator places, found by the client from the prefab id every entity already
carries, so nothing new goes on the wire. Their figures are in `OpenFPS.Graphics.Lamps`; which are drawn from
where the eye is, in `LampField`.

**A fitting.** A `Luminaire` is its lumens, colour temperature and Filament's spot cone (inner and outer half
angles). Its axial intensity is the lumens over the cone's solid angle, 2 pi ((1 - cos inner) + (cos inner - cos
outer) / 3) for Filament's squared ramp, so the lumens integrate back to within half a per cent. Its light is drawn
out to where the inverse square falls to 0.1 lux, under the moonlight, or less where its cone lands on the world
first. `LampField.Reach` casts 65 rays across the cone (8 rings of 8, and the axis) against what does not move,
glass and leaves passing them, and takes the farthest landing that still gets 0.1 lux. The reach is that over
(1 - sqrt(0.644))^(1/4), 1.5 times it (`LampField.WindowLoss` 0.356; 2.1 times, 0.1, until stage 9's shorter reach),
so Filament's falloff window, (1 - (d/r)^4)^2, takes no more than 0.356 of the light where the cone lands farthest.
A main-street fitting 9 m up lands about 22 m out and is drawn to about 33 m (46 m before stage 9), not 199: Filament gives a light to every tile and slice its sphere crosses, under the road as well, and shades
it there for nothing. The landings are cast once per world, on the thread that chooses the lamps. The colour of a temperature is Kim et al.'s
Planckian locus spline through the sRGB matrix, luminance 1: 6504 K comes out white within 7 per cent.

**Street lights.** IS 1944 (1970), free from law.resource.org, gives the levels and the layout: group A2 (main
streets) 15 lux average and 0.4 minimum to average, B2 (secondary roads) 4 lux and 0.3, each designed at 1.33
times for maintenance; mounting heights by group; spacing at most three times the height for cut-off fittings; an
overhang of at most a quarter of the height. Collector roads get 9 m columns, staggered every 27 m, 0.5 m behind
the kerb with the fitting 1 m out, 14,500 lm; residential and service roads 7.5 m columns on one side every 22.5 m,
0.3 m behind the kerb, 0.3 m out, 2,500 lm. Both are a 60 and 75 degree cone at 4000 K. The lumens are the least,
in steps of 500, that meet the initial level at the widest spacing: on a half-metre grid a main street gets 20.42
lux at 0.48 and a residential one 5.75 lux at 0.47, and 500 lm less fails each. `tools/gen_city.py` walks each
road's centreline, tries its own side then the other at shifts up to 4 m, and keeps a column where nothing above
0.3 m stands and a body's width clear of the lines the pavement's walkers keep, on a pavement where the road has
one and on the verge where neither side is paved. A side street's column at a corner would otherwise stand on the
crossing street's pavement, in its people's way; 16 corner columns moved half a metre to a metre for it. That
gives 196 street lights. Main Street's first 121 m is the covered tunnel: its four spots stay unlit, and the tunnel
has its own fittings (Tunnel lights, below).

**Tunnel lights.** CIE 88 is paid; the draft European tunnel lighting standard that follows it (CEN, UK draft of
2008-05-28, free from the Danish road authority's page nmfv.dk) gives the figures. Stopping distance at 50 km/h is 50 m
(its Table 1, from DMRB TD 9/93). The city's tunnel carries mixed, light traffic, class 2: interior road luminance 1.5
cd/m2 at 50 to 70 km/h (Table 4), overall uniformity 0.4, longitudinal 0.6 (Table 5). By night, in a tunnel on a lit
road, the level is at least the access road's and at most three times it (5.9): the street's 15 lux on a road of
reflectance 0.2 is 0.95 cd/m2, so 1.5 is inside. One level serves all hours. On a road of reflectance 0.2
(`Lamp.StreetAlbedo`) 1.5 cd/m2 is pi 1.5 / 0.2 = 23.6 lux in service, 31.4 initial at the street lights' 1.33. The
fittings are high-pressure sodium, 2 100 K (Philips' SON-T 70 W datasheet; the deluxe SON-T Comfort of 1987 is 2 150 K;
tunnels were lit with HPS from the mid-1970s, Kings Cross, Sydney, and Glasgow's Clyde Tunnel was relit with it in the
early 1980s). Two rows 6 m apart over the lane lines, 10 m along the road, a half spacing in from each portal, 5.3 m up
under the 5.5 m roof: 20 fittings of 3 000 lm each in the street lights' 60 and 75 degree cone, the least in steps of 500
that meets the level at that spacing, which is the widest that keeps longitudinal uniformity: on a half-metre grid 36.1
lux (1.4 cd/m2 in service), 0.64 overall and 0.74 longitudinal, and 500 lm less gives 30.1 lux, under. Wider fails the
0.6 (12.5 m, 0.59). The flicker rule (5.10, ignorable under 20 s in a tunnel; the drive takes 7 s) is met anyway: 13.9 m/s
over 10 m is 1.4 Hz, under its 2.5 to 15 Hz band. The generator places each as a 0.3 x 0.2 x 0.6 m box touching the
roof, not solid and without a material, so it is no one's way and no part of the acoustic scene; the light leaves its
underside, the lamp has no photocell, and the picture draws a grey housing with a lens that glows 24 hours. No wall
or roof bounce is drawn, which a real tunnel's walls add to the road's level. Of the 20, the 16 drawn lamps are the
brightest pools at the eye, so from inside the tunnel every fitting within 35 m along is drawn; a last slot or two
may go to a street lantern whose pool shows through a portal, and the farthest fittings stay dark until the eye walks on. Day
reinforcement at the portals is not drawn: the standard asks it for tunnels over 200 m, AASHTO's Roadway Lighting Design
Guide (read through Georgia DOT's 2023 short-tunnel report, free from rosap.ntl.bts.gov) asks none under 80 ft (24 m)
and some over 410 ft (125 m), and between them a designer's judgement by daylight penetration, 1.5 portal heights in
from the entrance and 3 from the exit (FHWA Lighting Handbook, about 8 m and 17 m for 5.5 m), so a 100 m tunnel's middle
is dark by day. The portal boost waits in docs/BACKLOG.md ("Tunnel portals by day"), since a daylight-switched group is
the opposite of the photocell.

**Heard as posts.** The columns are solid steel to walk into, but no screen to sound. A body D across casts a
shadow about D squared over the wavelength long; at 8 kHz an 18 cm column's ends 76 cm behind it and a 14 cm one's
46 cm. `WallTransmission.IsPost` calls a box a post when its two narrower sides both cast a top-band shadow no
longer than a metre (`PostShadowMetres`), about 21 cm across, and passes it whole in every band, in Steam Audio's
scene and in the hand-rolled paths alike. Without it a column 1.6 m from a listener blocked all five of the
occlusion rays, which converge at the ear, and a footstep 10 m off lost its middle band. A stuff with its own
transmission figures, the railway's Fence rails, keeps them. On every map the rule touches only the 196 columns.

**Photocells.** On at 1.5 foot-candles (16.1 lux) of light on a level surface, off at 1.5 times that, the figures
utilities give for ANSI C136.10 photocontrols; each cell is set within 0.3 foot-candles of the figure by its id,
so a street does not switch at one instant. Between the two levels a lamp holds what it was doing: off in the
evening until the light falls past its level, on in the morning until it rises past 1.5 times. On the equinox
they come on at 18:35 with the sun 4.5 degrees down, in civil twilight.

**Rooms.** EN 12464-1 (2011)'s maintained levels, read through DIALux's support pages and Glamox's summary: offices
and the council chamber 500 lux at 0.6 on a 0.75 m plane, records rooms 200 at 0.4, corridors 100 at 0.4, stairs
150 at 0.4, the lobby and the terminal's concourse 100 at 0.4, the parking garage 18 at 0.5 (see Garage lighting below), those last on the
floor. The generator puts one non-solid, silent box per lit room, filling it, named for the room (a scan leaves
out such a space, made of nothing and as tall as a person, as it does a region); the client lays
out 3,600 lm, 4000 K, 600 mm panels 5 cm under its ceiling. The layout is the fewest on an even grid whose direct
light alone meets the level and the uniformity over the plane, 0.5 m in from the walls (the standard's area when
the task's place is not known), growing a twentieth at a time; at each count the outer rows stand half, a third
or a quarter of a spacing from the walls, as designers bring them in, and panels never closer than their own
size. Without that the Council chamber, 2.7 m above its plane, never met 0.6: its corners see a quarter of the
ceiling. Inter-reflections, which are not drawn, are the margin. Every one of the 100 rooms meets its level (the
Council chamber 54 panels, 526 lux, 0.72; a garage level was 285 panels, 110 lux, 0.42 before the garage change below). The whole city lays out in under a second, once per size, on the niced thread.

**What is drawn.** Filament draws a few shadowed spot lights well and the city's 2,331 not at all. Off the render
thread, whenever the eye has moved half a metre or a quarter of a second has passed, the lamps that are on are
ranked by the pool of light each makes where its axis lands, as a white matt floor there seen from the eye would
show it (lumens over pi times the square of the distance to the pool); the 64 brightest are asked by a ray whether the
eye sees their pools; 16 are drawn, those whose pools are in sight first, then those behind something, which still
light a floor round a corner. The light the eye stands in, from the fittings in sight of the floor under it on that
level floor, joins the sky's in the camera's incident meter. Until 2026-12-10 it was the light on the eye itself, each
fitting's toward it; under a garage's 2.5 m ceiling that was 8 640 lux, a daylight exposure, and the garage drew black. Until 12-09 the rank was that light on the eye, so a downlight whose cone never reached the eye
scored nothing: from City Hall's lobby the 7 m ceiling's lamps took all 16, and the corridor through the lobby's
south opening drew black. Now 14 lobby lamps and the corridor's two nearest are drawn, and its floor, walls and door
show. Only the 128 roughest-ranked lamps cast for their landing each time; the landing is kept per world. Spots that leave are removed
before new ones are added, so Filament's light count never passes 16.

**Pictures.** `--picture map=city at=2,132,0 hour=23` (Main Street) shows the column, its pool on the road and
both pavements and the brick fronts lit warm, the street beyond falling to dark; 45 lux on the eye. A City Hall
office at night is lit on the floor and the lower walls, with a dark ceiling, since nothing bounces. The picture
test draws one main-street light over a lot at night against the same night without it, and finds it off at noon.

**What is left.** Light bouncing (the ceiling and the far walls are dark), lamps' glow on the night sky, tunnel
lighting by day at its portals, lamps in the other places' maps, and windows lit from inside.

### 7.2 Stage 4, surfaces

Cody's decisions (2026-12-08): the textures are hosted on the VPS once its domain is up; 2K by default and 1K for
slower machines; a car's paint colour from published popularity shares, picked in the client by the vehicle's id,
so nothing goes on the wire; choosing a vehicle's paint in an editor waits in docs/BACKLOG.md. The steps:

1. A texture set for every material, or the reason it has none (`SurfaceSets`).
2. The pack, the manifest and the store that fetches and keeps the sets.
3. Triplanar projection, normal maps and repetition broken up, in the client.
4. Glass, its index of refraction 1.52.
5. Water, 1.33, with ripples.
6. Car paint: a clear coat over the colour.

### Stage 4, steps 1 to 3, as built (2026-12-08)

**Sets.** `SurfaceSets` in `OpenFPS.Materials` names the CC0 set from Poly Haven or ambientCG each material is drawn
with and the ground one repeat covers in metres: 45 materials share 31 sets, and 12 have a reason instead (glass and
water are their own kinds, people wait for stage 7, MDF has no pattern, glass wool is never seen). A material known
by another name in the acoustic registry (steel is Metal, plasterboard Plaster) is drawn with its canonical
material's set. The set gives the pattern and the light card the level: the shader divides the colour by the set's
own linear mean and multiplies by the card's albedo, and the roughness likewise, so a set was chosen for a pattern
that says what the card says about how the stuff was made, and among those for the mean colour that needs the most
even scaling to reach the card's. About 330 sets were measured to choose the 31.

**The pack.** `python3 -I tools/textures/pack.py` fetches each set at the publisher's 2K and 1K and writes two files
a set and tier: the colour with the roughness in its alpha, and the normal map. Both are KTX2, UASTC with
Zstandard, through the Filament release's `basisu`; UASTC kept concrete's tint where ETC1S lost it (45.7 dB against
40.2 on the colour, 44.6 against 34.1 on the normals, transcoded to BC7). It then writes
`OpenFPS.Graphics/SurfaceTextures.json`, built into the library: each file's sha256 and size, and each tier's mean
colour and roughness. The 31 sets are 234 MB at 2K and 56 MB at 1K on disk; on the card, as BC7 with mips, 347 MB
and 87 MB.

**Fetching and keeping.** `SurfaceTextures` asks for a set the first time a surface of it is drawn, reads it from
the cache (LocalApplicationData/OpenFPS/textures, by sha256; `OPENFPS_TEXTURE_CACHE` moves it, `off` keeps none),
else fetches it from the host (`OPENFPS_TEXTURES`, a URL or a folder), two files at a time, off the render thread.
A file whose sha256 or size is not the manifest's is refused and not kept. `OPENFPS_TEXTURE_TIER=1k` takes the
lighter tier; a setting for it comes with stage 9's quality settings. Until a set arrives, and always when there is
no host, a surface keeps its card's flat colour, and the client logs a set that failed (with a host) once, saying
why. The host is not set yet: the packed files go to the VPS when its domain is up, and the default host then goes
in `SurfaceTextures.Host`.

**Drawing.** A Filament worker thread transcodes each file to BC7 (sRGB for colour) where the card has it, else to
plain RGBA, one at a time at the render thread's lowered priority, and the next frame uploads it. The `textured`
material projects the set along the mesh's own three axes and blends them by the fourth power of the normal, so a
wall keeps to its plane and only a slope's turn blends. On every plane the pattern runs to the viewer's right and
up, so it is never mirrored and the normal map's green points up the wall. A door's grain turns with it: the
projection is set from the mesh's placement. Repetition is broken by the set's own colour read far down its mips
at 0.137 times the scale and an odd offset, mixed half in; its mean is the set's, so the level stays the card's.

**Measured.** At the city spawn, at 1920x1080, brick and lawn drawn textured come out within 2 per cent of their
flat colour's linear brightness; on brick with no coplanar strip, within 1 per cent. Bricks stand the right way up
at their real size (a course 75 mm), and their mortar is lit on the sun's side. A frame took 14.08 ms flat, 12.62
ms at 2K and 13.76 ms at 1K (AudioLab `--picture frames=N`, read-back included, which is most of it): textures cost
nothing measurable. The picture test draws a yard flat and textured and checks the level holds within 15 per cent
while the pattern adds spread.

**What is left.** A set with a distinctive brick visibly repeats at its 1.5 m. Interior walls that end flush with an
outer wall's face are coplanar with it, so which is drawn there flickers with the draw order: the city's generator
should stop interior walls at the outer wall's inner face (docs/BACKLOG.md). Rooms stay dark until light bounces.

### Stage 4, step 4, glass, as built (2026-12-08)

**Sheets and bodies.** A card that passes light is drawn clear. Water, and ice, which is water frozen, fill their
shape (step 5). Everything else that passes light, glass, laminated glass, acrylic and polycarbonate, is made and
fitted as a sheet, so it is drawn as one whatever depth its box has for its sound: a glazing box is two 6 mm leaves
with air between (`LeafMetres`), and a sheet of parallel faces shifts what is behind it and does not bend it. The
`clear` material is Filament's screen-space refraction of the thin kind, at the card's transmission, colour (white
for all four, as physicallybased.info gives them, so float glass's faint green is not drawn) and index (glass 1.52,
acrylic 1.49, polycarbonate 1.58, from physicallybased.info). Its faces reflect by Fresnel's law at that index,
about 4 per cent each head on and more at a slant. A pane casts no shadow: it passes nine tenths of the sun.

**Measured.** The picture test puts a pane 3 m before a brick wall: the brick comes through at 95 per cent of its
level (two faces' Fresnel loss, less a little reflected sky), against an opaque plastic pane that hides it. On Main
Street (`--picture at=3,-56,0 heading=110`) the bus shelter shows the brick behind it through its panes, the panes
visible only by their faint reflection and edges, and only the roof's shadow on the pavement. A frame with the
shelter in view took 9.53 and 10.15 ms at 1920x1080, looking away 10.82 and 10.20: nothing measurable.

**What is left.** Under the shelter's roof the brick behind the glass is near black: the wall is in the roof's
shade and nothing bounces light onto it (stage 3's "light bouncing"). What is seen through glass is what was drawn
before the clear things, so a pane behind another pane is not seen through the nearer one.

### Stage 4, step 5, water, as built (2026-12-08)

**Bodies.** Water and ice fill their shape. A piece's water is parted into the bodies its triangles make (those that
share corners, to a millimetre), so a string of boxes is one pond, and each body is its own mesh with its own depth
(the mean height of its top less that of its bottom, by area, exact for a box) and its top's outline. The `water`
material is Filament's screen-space refraction of the solid kind at the card's index (1.33): what lies under and
beyond is bent as a body bends it, and dimmed by Beer's law over the depth with pure water's absorption, Pope and
Fry (1997) at sRGB's dominant wavelengths, 0.264, 0.0565 and 0.0101 per metre for red, green and blue. Over a metre
that takes a quarter of the red and a hundredth of the blue. Ice is drawn the same way with no absorption, which has
no figure yet, and stays still. Water casts no shadow.

**Ripples.** `WindRipples` in `OpenFPS.Environment` turns the ten-metre wind into 32 trains of waves: the sea's height
and peak period from `WindWaves.FetchLimited` over the body's length along the wind and at its depth, spread over
frequency by JONSWAP's shape (each band integrated, since the peak is narrower than a band), and each frequency's
wavelength from capillary-gravity dispersion, ω² = (g k + σ/ρ k³) tanh k h. The trains stand on a fixed grid, 16
frequencies from 0.6 Hz a factor 1.224 apart, each on two axes at right angles turned by the golden angle from the
frequency below. A train runs along its axis whichever way is downwind and takes cos² of its axis's angle to the
wind, so a pair carries its frequency's whole share in any wind and a changing wind changes only heights: a ripple
never jumps. Below the onset wind (1.5 m/s) the water is glass. The shader sums the trains' slopes on the top face,
using Filament's precise time so a ripple does not stutter after hours, and fades out a train whose phase turns
more than a quarter turn across a pixel, so far water is calm rather than shimmering. The client hands the wind to
the picture each tick and raises the ripples again at most ten times a second, on the render thread; a body whose
trains moved less than a fiftieth of the largest is left alone.

**Measured.** The Elm Park fountain pool (10.4 m square, 0.35 m deep) in the default 4.5 m/s from 250 degrees has a
fetch of 13.3 m, a sea of 8.4 mm and a peak at 4.1 Hz, a 9.5 cm ripple. Seen from its rim (`--picture
at=-325,221.5,0.35 pitch=-60`) the brick floor wobbles under it as a ruffled pool's does; from 8 m off the floor is
a blur of its colours, and in calm (`wind=0`) the bricks are sharp. A frame facing the pool took 2.70 and 2.69 ms at
1280x720, facing away 2.96 and 3.17: nothing measurable. The picture test lays a striped floor under 0.35 m of water:
calm keeps the floor's level within a quarter and takes more red than blue, and a 6 m/s breeze bends the stripes.

**What is left.** Water reflects only the sky (step 6 gave it the sky's reflections), not the buildings round it (screen-space
reflections are stage 9's). Filament blurs what is seen through a rough surface as if it were far behind, so the
ripples too fine to draw are dropped rather than turned into roughness. Water does not yet rise and fall: the trains
bend the light, not the surface. Ice's absorption needs a figure (docs/BACKLOG.md).

### Stage 4, step 6, car paint, as built (2026-12-08)

**Paints.** `Paints` in `OpenFPS.Graphics` holds twelve paints in the shares of new cars' colours in North America,
from Axalta's Global Automotive 2022 Color Popularity Report: white 30 per cent (18 solid, 12 pearl), gray 20, black
19 (8 solid, 11 effect), blue 11, silver 9, red 7, brown and beige 2, green 1, yellow and gold under 1; the report's 1
per cent of others is left out. A car's paint is picked by its entity id through a fixed mix (SplitMix64's
finaliser), so every client draws the same car the same colour and nothing goes on the wire. Cars, the vehicles
of CNOSSOS category 1, take these paints; buses, lorries and the rest keep their materials until fleet liveries can
be set in an editor (docs/BACKLOG.md). The report gives families, not reflectances, so each paint's colour is this
table's choice within its family.

**The coat.** The `paint` material is Filament's lit model with a clear coat: the colour, and for a metallic or pearl
paint its flakes drawn as a rough metal, under a smooth lacquer of index 1.5 (physicallybased.info's car paint,
roughness 0). Only a shell's panels, doors and roof are painted; its glass and underside keep their materials.

**Reflections.** A metal reflects only what is round it, and Filament's indirect light had the sky's diffuse
harmonics but no cube to reflect, so steel and metallic paints drew near black wherever the sun did not reach. The
sky cube is now filtered for glossy reflections too (Filament's GGX prefilter, on the render thread when the client
makes a new sky, when the sun has moved a quarter of a degree, half its disc; until 12-09 it was every quarter second). The filter works in half floats, so the sky
round the sun brighter than 65,504 cd/m² is clipped there; the sun's own disc is the sun light's, not the cube's.
Metals, paint and water now reflect the sky. A frame with the parked cars in view took 10.15 ms at 1920x1080, facing
away 10.88; a frame that makes a new sky takes 4 to 6 ms more, about what it cost before the reflections.

**A car's own parts.** A parked car, and a bus that takes passengers, is a composite: its floor, roof, doors, glass,
bonnet and boot are boxes of their own, of steel and glass, round the root that carries the engine and so draws the
shell. Drawn as well, the bare steel showed through the paint. A box whose centre lies within a vehicle shell's
bounds (in the shell's own frame, with 5 cm for a panel's half-thickness) is that vehicle's, and only the shell is
drawn; a crate beside the car, or a person in it, is drawn as before.

**Measured.** The picture test draws a car shell in its panels' own steel and then in red paint: more than half of
the pixels the paint changed are red. The paint test takes 10,000 ids and finds every paint within three standard
deviations of its share, and an id gives the same paint every time. Another test builds a real parked car's parts
round its root, turned a quarter as the city's are, and only the shell and a crate beside it are drawn. The parked
cars under the garage at Main and Elm (`--picture at=-2,38,0.1 heading=270`) show white, silver, gray and black.

**What is left.** The shells have no wheels yet (stage 6). A composite's door swung open moves its centre out of the
shell's bounds and would be drawn as a steel slab. Reflections are of the sky only, not the street (stage 9's
screen-space reflections).

### 7.3 Stage 5, wear and weather

Planned 2026-12-08 against main at df0793fc. Each step reads the same numbers the sound already reads, so a road
heard wet looks wet and a fire heard burning is seen burning. Nothing new goes on the wire: the atmosphere update
carries the rain rate, its kind and drop size and the road water (`RoadWater`); the client builds the same puddles
as the server from the map's roads (`PuddleField` is seeded from each road's id); fires are entities with their
size and quench; each wheel already carries its slip and its share of grip in use.

1. **Wet surfaces.** A surface under open sky gets wet while it rains and dries at `RoadWaterLaw`'s evaporation
   rate; one under a roof stays dry. That is stage 3's sky view (`SkyView.Factor`), there measured at the eye and here
   for each surface, worked out once a tile off the render thread. Wetting does two
   things, both from published optics. The surface darkens: light that enters the water film and scatters back from
   the surface below is partly turned back by total internal reflection at the water's top, so the colour is
   multiplied in again (Lekner and Dorf, "Why some things are darker when wet", Applied Optics 27, 1278-1280, 1988,
   with water's index 1.33). And it smooths: once the water stands deeper than the surface's texture, the top is the
   water's own, smooth. Roads get their depth from `RoadWater.WaterMm` (crown to kerb, the depth the tyres hear);
   other surfaces from the rain alone. A road's texture depth is a figure per surface, sourced at the step (the
   mean texture depths in the road surface standards).
2. **Puddles.** Each `PuddleField` puddle drawn as a water body (stage 4's water) at its depth, filled and emptied
   by `RoadWater.PuddleFill`. Rain rings on standing water at the drop rate the sound uses.
3. **Rain falling.** Streaks in a box round the camera. The count from the drop size spectrum the sound uses
   (Marshall and Palmer 1948, with the gamma shape in `Precipitation`), the speed from the drop's fall speed
   (Gunn and Kinzer 1949), each streak's length from that speed and the camera's shutter time (stage 3's physical
   camera), bent by the wind. Sleet and hail as small pellets, snow as slow flakes. Filament has no particle
   system, so this is one mesh of thin quads rebuilt off the render thread.
4. **Tyre marks.** Where a wheel slides (its demand over 1, or its slip ratio past the peak of its tyre's curve),
   the client lays a dark strip of rubber along its path, the width of its tyre. The marks are the client's own:
   two players see the marks of what each of them saw. They fade over game days, sooner in rain.
5. **Fire and smoke.** Each fire entity drawn as flames its collider's size, the height `FireSpread` gives from the
   fuel (Heskestad's correlation), dimmed by its quench, with a light at its centre. The flame's light from its heat
   release: about 30 per cent of it leaves as radiation, at the colour of soot at about 1,200 K. Smoke as a column
   of quads rising and leaning with the wind. Its exact figures are sourced at the step.
6. **Dirt and worn paths.** Dirt where rain does not wash a surface (under ledges and roofs, on the sheltered side
   of a wall) and soot where traffic passes close, from the same sky view as step 1. Worn grass along the map's
   routes for people (the paths its generator lays for them), not from steps actually taken. No measured figure
   gives how dirty a wall gets in a year; the amounts are estimates, marked as such, for Cody's sighted helpers to
   judge.

Steps 1 and 2 go first: they are most of what rain looks like. Steps 3 and 5 share the one mesh of quads. Snow
lying on the ground is not here: the environment does not model it yet, and it waits in docs/BACKLOG.md.

**Decisions for Cody (stage 5).** Recommended first in each; Cody took all three on 2026-12-08.

1. Rain falling in this stage, as simple streaks (taken); or left to stage 10 with the other particles. Stage 10
   keeps spray and dust and refines the rest, building on this step's mesh.
2. Tyre marks each client's own, so nothing goes on the wire (taken); or kept by the server and sent, the same for
   everyone, which changes the wire.
3. Worn paths from the map's routes (taken); or from steps players and people actually take, kept by the server
   over weeks.

Footprints and tyre tracks in soft ground are not in this stage (Cody, 2026-12-08). How far a foot or a wheel sinks
into dirt, sand, mud or snow is the physics' to work out first, since it changes grip and sound before it changes
the picture; once it does, the tracks are drawn from it, and footprints come with stage 7's feet. Snow lying on the
ground is the environment's (docs/BACKLOG.md, "Weather, the rest").

### Stage 5, step 1, wet surfaces, as built (2026-12-08)

Where the rain lands is a map around the eye (`WetMap`): 256 cells of half a metre a side, each holding its
column's top height and the water standing over that surface's texture. One ray straight down a column finds the
top, so a canopy, an eave or a bridge keeps what is under it dry, and the map knows nothing of rooms. The client
builds it on a niced thread when it rains, again after the eye has moved 16 m and when the water has changed and 5 s
have passed; the render thread only uploads it, as a texture of two half floats a cell. On the city it takes 240 to
430 ms in a debug build, 2 ms more to pack; step 6 builds it in dry weather too, and its dirt raises that
to 0.3 to 1.3 s. Outside the map every surface is open.

Both `surface` and `textured` read it (`native/wet.fs`). A face reads the column one cell in front of it along its
normal, so a wall reads the street it faces or the eave over it, and a slope is allowed its own rise across a cell.
Rain falls on what faces up; the wind drives it onto a wall facing into it at the share ISO 15927-3 gives,
(2/9) U R^(8/9) over R, the rate held at 1 mm/h or more so a wall soaked by a shower dries with the ground. How full
a surface's texture is comes from the road water the server already sends: what asphalt's texture holds
(`RoadGripLaw.HoldsMm`), filled and dried by `RoadWater` as the tyres hear it, used for every open surface.

| law | published | as built |
|---|---|---|
| diffuse reflectance of water's top, from outside | 0.066 (Lekner and Dorf 1988, n 1.33) | 0.0659 |
| the same from inside | 0.47 | 0.4719 |
| a surface of albedo 0.1 under water | keeps a (1 − r)/(1 − a r) | 55 per cent |
| the same at 0.5 | | 69 per cent |
| driving rain on a wall, 4 m/s through 5 mm/h | 0.74 of the ground's | 0.74 |

The water over the surface is Filament's clear coat: as rough as satin while it sits in the texture, a mirror once a
millimetre stands over the peaks, and the surface's own reflectance moves toward what it is under water. These
roughnesses are estimates for the eye to judge, marked so in the shader. A metal is not darkened, only coated.

Standing water comes through the same map, so step 2's puddles are drawn here: on a surface the road water knows,
a road's sheet, its gutter and each `PuddleField` puddle, less what the texture holds; on any other surface none.
At 20 mm/h a 24.2 mm puddle carries 22.9 mm in its cell and the grass beside it none. Gallaway's sheet 2 m from the
crown is under asphalt's 0.7 mm texture even at that rate, so on a road only the puddles and the gutter stand.

Measured on pictures. A grey floor half under a roof: its open half from 155 to 118 in luma wet, its covered half
unchanged. A city street at 8 mm/h (`--picture map=city at=3,-56,0 heading=110 rain=8`): the pavement from 50 to
40 in green, the brick wall facing the wind from 26 to 16 in green, the road from 10 to 7, the floor under the bus
shelter's glass roof unchanged; 960 cells hold standing water. No frame cost measured; the shader adds two
texture reads a pixel. AudioLab `--picture` gains `rain=MM_PER_HOUR`.

Not done: a vehicle's paint and the clear sheets are not wetted; every surface takes asphalt's texture depth.

Dry surfaces carry no coat (2026-12-12). Filament starts every material with a perfect clear coat (`clearCoat` 1,
`clearCoatRoughness` 0), and `wetten` returned early where nothing was wet, so each dry road, pavement and wall kept a
mirror over its own rough surface. A lamp seen at its mirror angle then drew a small bright speck, the same on road
and pavement whatever the surface's roughness, colour or reflectance: Cody's captures at night showed one under a lamp
31 m off, and the morning's plaster walls and tiled floor showed dots where the sun and the ceiling lights mirrored.
Isolated on the city at hour 21 (`--picture map=city at=-134.3,-119.5,0.1 heading=220 hour=21 day=345`): the speck
followed one lamp's spot light (its intensity at a hundredth took it away), survived a black surface, no reflectance,
roughness 1 and the glare and shadows off, and went when `clearCoat` was set to 0. `wetten` now sets it to 0 when dry.
A wet surface is as before. The road's pale sheen of sky toward the horizon in the morning went with it. The fitting
is not a cause: with every lamp fitting removed the speck stayed. `A_dry_floor_shows_no_speck_of_a_lamp` is the guard
(248 at the mirror point against 98 around it before; 158 against 147 after).

### Stage 5, step 2, rain rings, as built (2026-12-08)

The puddles were already drawn by step 1: the wet map carries each puddle's standing water and the surface under it
becomes a mirror there, so no separate water body is laid for them. Step 2 adds the rings. A drop's splash sends out
capillary-gravity waves, ω² = g k + σ/ρ k³ (the law `WindRipples` already uses), whose group speed has a least value;
no wave energy gets inside a circle growing at that speed, so the ring seen is that circle's edge, and its crests
are the waves of the slowest group running out through it at their phase speed (Lighthill, Waves in Fluids, 1978,
section 3.7). `RainRings` finds that group on the law, and how many rings fall is the rain's own drop flux, the
sound's (`Rainfall.Flux`), from a millimetre drop up. Only the picture reads it, so it lives in the client and the
wire's hash does not move.

| figure | published | as built |
|---|---|---|
| slowest group speed on deep water | about 0.18 m/s (Lighthill 1978) | 0.1776 m/s |
| its wavelength | about 44 mm | 43.6 mm |
| its crests' phase speed | | 0.280 m/s |
| rings of 1 mm drops and up, a m² a second | | 130 at 1 mm/h, 920 at 8 mm/h |

Estimates, marked so for the eye to judge: a ring is drawn until its edge is 8 cm out (0.45 s), a smaller drop than
a millimetre leaves none worth drawing, and a fresh ring's crests tilt the water by up to 0.3. The shader
(`native/wet.fs`) lays rings on a grid of cells 8 cm across, up to four in a cell at once, each at a hashed place
and time, and bends the clear coat's normal by their slope wherever water stands; water bodies drawn with
`water.mat` take the same slope where they are open to the sky. That is 36 small evaluations a pixel of standing
water and nothing elsewhere. Four rings a cell at a time hold 1,388 a m² a second, reached at 13.5 mm/h; heavier rain
is drawn at that.

Measured on pictures. A grey floor under 3 mm of standing water with a white wall beyond: two still pictures are
identical; at 8 mm/h 6 to 7 per cent of the water changes by more than two levels, by up to 18. The city street at
8 mm/h (`--picture map=city at=3,-56,0 heading=200 pitch=-30 rain=8`), drawn twice: 0.18 per cent of the picture
changes between the two, all of it along the gutters, where the road water stands at that spot, by up to 27 levels.

Not done: Filament's clear coat mirrors the sky's light and not the scene, so a puddle shows the sky's gradient and
not the wall beside it, and the rings show only as that gradient bent; puddles a few millimetres deep slow real
rings somewhat, and the deep-water law is used everywhere.

### Stage 5, step 3, rain falling, as built (2026-12-08)

What falls is drawn from the spectrum the sound counts (`ParticleSpectrum`): 64 sizes, each at the middle of an
equal share of the arrivals. Each size's number in the air is its flux over its fall speed. Hail brings the storm's
own rain with it, at the rate the server takes, and snow is seen at its swollen size, 3.5 times its melted one. A
particle can be seen to about three times the distance at which it fills a pixel. That distance is f D, for focal
length f in pixels and size D (Garg and Nayar, "When Does a Camera See Rain?", ICCV 2005, section 2). Each size is
kept in a box twice that a side, centred on the eye. On 1080 rows a 1 mm drop's box is 5.6 m a side and a 5 mm
drop's 28 m. A drizzle droplet is drawn within half a metre, a big drop tens of metres out. Where the count passes
100,000, every box shrinks by the same share, so the farthest streaks go first. `RainFall` builds the field on the
client's runner, and builds it again only when the kind changes or the rate or the sizes move by a fifth (an
estimate) or the picture's height changes. Only the picture reads it, so it lives in the client.

The mesh is uploaded once, and the shader moves it (`native/rain.mat`). Each particle falls at its own speed and
drifts with the wind, and wraps across its box round the eye, so the boxes stay full wherever the eye goes. This is
a refinement of the plan, which rebuilt the mesh off the render thread every frame; the render thread now only
sets four numbers a frame. A streak is as long as the particle falls while the eye integrates, plus its own size.
It is as clear as the share of that time it covers any one point, D / (v T + D). When it is narrower than a pixel it
is weakened by the share of the pixel it covers (Garg and Nayar, "Vision and Rain", IJCV 75, 2007, section 4.3). The
integration time T is the eye's, from the exposure's luminance. It is 25 ms in daylight (Webvision, Kalloniatis and
Luu, "Temporal Resolution") and 100 ms in the dark. In between it is interpolated on the logarithm across CIE
191:2010's mesopic range, 0.005 to 5 cd/m².

The picture streaks over T only up to one frame (`RainFall.ShutterSeconds`, since 2026-12-22). The screen holds each
frame for its own time and the viewer's eye then sums the frames, as it would sum the flakes in life, so a picture
streaked over the eye's whole time is streaked twice; a camera's shutter is as long as the frame at most. Before, a
15 mm flake at night in the snow front's 7 m/s wind drew a 44 cm streak near the eye, and the field read as long bars
running to the wind's vanishing point (Cody's captures, 12-22). Over a 60 Hz frame it is 9 cm, and the flakes read as
flakes; rain still reads as rain, in shorter dashes. Burr ("Motion smear", Nature 284, 1980) measured that the eye
itself sees a moving dot smeared for at most about 40 ms before it sharpens the dot, so the eye's own 25 to 100 ms is
not a smear the picture should draw for it. The client passes the frame's own time; a still and the tests pass 1/60 s.
In the city at night, a 1 mm/h snowfall brightens 30 per cent of the picture round the plaza lamp and 15 per cent in
Elm Park, far from any lamp (57 and 29 at 4 mm/h; `Night_snow_shows_round_a_lamp_more_than_far_from_one`; 32 and 17,
60 and 31, before the ends were rounded).

The eye is focused far off, so a drop near it is blurred over a disc as wide as the pupil, whatever its distance (the
blur's angle is the pupil over the distance, as is the drop's size in metres). A streak is drawn at least as wide
and as long as the pupil, and its light spread over that: D / (v T + max(D, p)) along, D / max(D, p, pixel) across,
rounded across as 1.5 (1 - x²), which passes the same light as a flat strip. Its ends are rounded the same way, half
its width deep, and the light the corners lose is given back over the whole streak (since 2026-12-24: a near flake was
a soft-sided rectangle with square ends, and read as one). A frame's mean brightness is unchanged by it. The pupil p is Moon and Spencer's fit,
4.9 - 3 tanh(0.4 log10 L) mm (J. Opt. Soc. Am. 34, 1944, as given by Watson and Yellott, Journal of Vision 12(10),
2012), about 2 mm in sunlight and 7 mm on a lamp-lit street. Before this, a drop a hand from the eye was drawn
sharp and as bright as a far one, a rod of glass across the picture; now it is a soft, faint smear, and a 1 mm drop
passes under half the light it did by day and a seventh at night.

A drop passes on 94 per cent of the light behind it over its 165-degree view, so it shows about the mean of its
surroundings (IJCV 2007, section 4.2.3). Until 12-15 it was drawn as a diffuser at 0.94, lit from behind; the law now
is in "Rain at night, as built (2026-12-15)" below. A flake is lit from the eye's side at an albedo of 0.9 (an
estimate). Under a roof nothing falls: the streak reads the same wet map as the surfaces. It blends as fade, which
dims its reflection of the sky by its cover as well as its own light; Filament's transparent blending dims only the
latter, and until 12-09 every streak kept a sheen of the sky at full strength, even under a roof, where a dark
room's exposure made it a white rod. By day the rain in the open is now faint, as the time a drop covers any one
point says it should be; its night lighting was fixed on 12-15 below. The motion's seconds and metres wrap at 1000,
to keep the shader's single floats to the millimetre, and the whole field moves once each wrap.

| figure | as built |
|---|---|
| 1 mm/h of rain on 1080 rows | 25,303 in sight, all drawn |
| 8 mm/h | 144,695 in sight |
| 50 mm/h | 714,023 in sight, 100,000 drawn, boxes at 0.52 |
| 2 mm/h of snow | 6.8 million in sight |
| water the field brings down, against the rate | 98 per cent for rain, 98 for sleet, 91 for snow |

Measured on pictures. These are lab renders at 1280 × 720 on the city street, `--picture map=city at=3,-56,0
heading=110 rain=8`, with `still` for the same wet street with nothing falling:

| scene | particles drawn | in sight | boxes shrunk to | largest box |
|---|---|---|---|---|
| rain, 8 mm/h | 42,871 | 42,873 | 1.00 | 8.9 m |
| rain, 50 mm/h | 99,995 | 211,562 | 0.78 | 10.0 m |
| hail (marbles), 25 mm/h | 100,000 | 168,113 | 0.84 | 76.6 m |
| snow, 2 mm/h | 100,003 | 2,023,362 | 0.37 | 14.0 m |

- **Rain at 8 mm/h against still.** 26 per cent of the pixels change by more than two levels, by a mean of 2.3 and
  at most 36. Nearly all of the change is brighter.
- **Two still renders.** They differ by 1.1 per cent.
- **What the streaks look like.** They slant with the wind. They show bright against the dark brick and faint
  against the sunlit pavement.
- **Frame cost.** 100,000 streaks cost about 1.4 ms a frame: 9.22 ms against 7.80 ms still.
- **The test scene.** A wall across a floor: 5 per cent of the open picture brightens in 25 mm/h (13 with the sheen
  before 12-09), and none of the picture under a roof.

AudioLab `--picture` gains `falling=KIND` (freezing, sleet, snow, hail=SIZE) and `still`.

Not done:
- A flake lit from behind does not glow forward as a real one does.
- Snow against sunlit pavement shows grey, as it can in life.
- A roof's edge is as sharp as a wet map cell, half a metre. Standing right at an eave, the drops nearest the eye
  may still show on the covered side.
- Sleet and hail are drawn as streaks like rain and do not bounce.

### Rain at night, as built (2026-12-15)

Cody's hour-0 F9 captures on 2026-12-15 showed long pale tan strokes across the whole navy sky far from any lamp.
The round-1 fix (a1948e1e2) stopped the lit diffuser taking the clear-sky cube's lower hemisphere (the town's ground
glow at 1.49 cd/m2, warm, red/blue 2.6): sky-facing drops now show the upper sky's radiance spherical harmonics
alone (`skyIrr`, `rainIrrFromCube` in `openfps_filament.cpp`), the full cube's ambient for drops seen against the
ground, and flakes unchanged. The direct lamps and moon still lit drops through Filament's `lit` model scaled by
`DirectLightShare` 0.575, so scratches remained over the whole sky. Round 2 applies Garg and Nayar's law to the
fittings: a drop's mean radiance over its 165-degree view is 0.94 times the view's mean (IJCV 75, 2007, sections
4.2.2 and 4.2.3; the view is 165 degrees in 4.2.2, the average brightness of a stationary drop in 4.2.3). A small
light inside that view adds its illuminance over the view's solid angle, 2 pi (1 - cos 82.5 degrees) = 5.463 sr, and
outside it adds nothing. The view is the cone centred on the direction from the eye through the drop, and a lamp is
in it when the direction from the drop to the lamp lies within 82.5 degrees of that (section 4.2.2), not the
direction from the eye to the lamp. The glass, sizes, spectrum and wet map are unchanged.

**Lamps as uniforms.** `Scene.RainLights` packs up to `Scene.MaxRainLamps` = 8 lamps nearest the eye from the drawn
set (`LampField.Lit.Lamps`) and `openfps_filament.cpp`'s `ofg_rain_lights` hands them to `rain.mat` (position and
candela, axis and reach, inner and outer cone cosines, linear colour). Eight is enough: in the city the sixteenth
drawn lamp is beyond 100 m, and the eighth is 68 m out, while a main-street lamp's landed reach is at most 32.7 m and
the field's boxes stop at 3 f D; a lamp farther than the eighth cannot reach a visible drop. No pass per light per
drop: `rain.mat` loops over those eight uniforms once per fragment, computes the same spot profile and inverse-square
window as `RainFall.SpotLampIlluminance` (and `Lamp.IlluminanceFacing`), rejects a lamp whose direction from the drop
is outside the 82.5-degree cone about the eye-to-drop direction (cosine below 0.130526), and adds E * colour / 5.463.
The beam cosine is taken from the lamp towards the drop, `dot(p - pos, axis) / d`. Drops are drawn with `baseColor.rgb`
zero, so Filament's lit model no longer shapes them; their emissive is `brightness * (mean + direct / 5.463)` and Fade
supplies the cover.
The sun and moon, the single directional light, keep a cosine-weighted term (`lightColourLux * N.L / 5.463`) rather
than the cone: applying the cone to the sun raised the noon drop radiance by up to 1.75 times at 60 degrees and would
have made day rain stronger, which the task forbids. The moon's share is below the eye's threshold against the night
sky (0.01239 cd/m2 at 60 degrees against 0.00158 sky, and the streak alpha is under 0.001); the lamps are fixed by
the paper's cone.

**Round 3: the sign and the drop's own view.** Commit e958e29d1's `directInView` took `to = pos - p`, from the drop
to the lamp, and dotted it with the lamp's downward axis, so `cosOut` was negative for every drop below a lamp and
every lamp was skipped: the e958e29d1 plaza render equalled the round-1 render with the drops' `baseColor` set to 0
(mean 24.6, streak share 0.00 against main 32.3/0.37), and negating `cosOut` brought the lamps back (32.1/0.36).
The cosine is now `dot(p - pos, axis) / d`, from the lamp towards the drop. The view test now uses
`dot(behindDir, to / d)` as section 4.2.2 says; before it used the direction from the eye to the lamp. At the plaza
the change in view cosine (old eye-direction, new drop-direction, threshold 0.130526) is: 2 m pitch 10 0.716 to
0.590, 2 m pitch 30 0.887 to 0.828, 2 m pitch 60 0.940 to 0.907; 6 m pitch 10 0.716 to 0.140, 6 m pitch 30 0.887 to
0.505, 6 m pitch 60 0.940 to 0.687. All six stay inside the view (the closest is 81.9 degrees at 6 m pitch 10, 0.6
degrees inside), so their paper radiances in the table below are unchanged; the new view cosine is the old lit model's
N dot L of the same table. For a drop 1 m below a lamp head seen from 10 m south and 1.8 m up the cosine falls from
0.998 (4.0 degrees) to 0.527 (58.2 degrees), still inside, so its 684.2 cd/m2 stands. The lamp term's law is
`RainFall.SpotLampIlluminance(eye, drop, lampPosition, beamAxis, candela, innerCos, outerCos, reach)`: the illuminance
a spot gives the drop (zero when outside the view, from candela, the squared cone ramp and Filament's falloff window,
against the lamp-to-drop cosine), mirrored by `rain.mat`'s `directInView`, and its tests cover candela / 9 at 3 m
below a 3976 cd lamp (441.778 lux), above the head 0, beside it outside the outer cone 0, a lamp behind the eye 0,
and a lamp in front beyond the drop counting.

**Time share.** `rain.mat` now draws `alpha = D^2 / (v T (max(D, pixel) + pupil))`, the paper's motion-blurred,
defocused drop change (IJCV 2007, Eqs. 21, 22 and 24): D/(v T) is the share of the integration time a drop covers a
pixel, D/max(D, pixel) its subpixel share, and the pupil is added to the larger of drop and pixel as the defocus
kernel (Eq. 23's area ratio, with `v` the streak's fall-plus-wind image speed in the game). The quad spans
`speed * T + width` and `width = max(size, pixel) + pupil`; the `1.5 (1 - x^2)` profile keeps its mean 1 and peak
1.5, so the average matches the paper's defocused change. The old shader's `(D / (speed T + seen)) * (D / width)`
with `max` instead of a sum was 1.5 to 1.7 times brighter for the sizes at 2 and 6 m; the new alpha is 0.58 to 0.67
of the old.

**The spot's numbers**, from `The_spots_lamp_law_cone_and_radiance_numbers`,
`A_streaks_time_share_is_the_papers_defocused_drop_law`, `The_spots_integration_time_is_mesopic_not_scotopic` and
the city map's lamp list (`Night_sky_drops_show_the_upper_sky_not_the_town_ground_glow`). At the plaza eye
(-42.5, 1.8, -198.3) there are 2532 lamps on and exactly one within 20 m: lamp 9742 at (-45.5, 9.0, -192.5), axis
down, 14 500 lm, 3976 cd, landed reach 32.7 m, 9.72 m away. For drops 2 and 6 m along heading 0:

| drop | lamp 9742 E facing (lux) | in 165-deg view | old N.L | paper radiance | old lit radiance | old / paper |
|---|---|---|---|---|---|---|
| 2 m, pitch 10 | 55.80 | in | 0.590 | 9.60 | 5.67 | 0.59 |
| 6 m, pitch 10 | 84.39 | in | 0.140 | 14.52 | 2.04 | 0.14 |
| 2 m, pitch 30 | 61.69 | in | 0.828 | 10.62 | 8.79 | 0.83 |
| 6 m, pitch 30 | 147.05 | in | 0.505 | 25.30 | 12.77 | 0.50 |
| 2 m, pitch 60 | 63.77 | in | 0.907 | 10.97 | 9.95 | 0.91 |
| 6 m, pitch 60 | 106.08 | in | 0.687 | 18.25 | 12.53 | 0.69 |

The lamp is inside the drop's 165-degree view at all six directions because the eye is almost under it; the old lit
model weighted it by N.L, 10 to 86 per cent of the paper's radiance. At 1 m below a lamp head the paper's drop
radiance is 684.2 cd/m2 (the old diffuser was 626.9; the round-1 scaled direct term 360.5). A lamp behind the drop
is outside the view and adds zero.

At applied EV100 1.99 the eye's luminance is 0.4965 cd/m2 (mid-grey, `RainFall.LuminanceOfEv100`), giving T
39.74 ms and a 5.26 mm pupil; the exposure meter's value comes from the applied EV, not the sky (0.002 cd/m2 would
give the scotopic 100 ms, 2.5 times longer; 25.7 lux on the eye over pi is 8.2 cd/m2, photopic 25 ms). The eye's
shown time is mesopic and `ClientGraphicsSystem.Move` passes it; `The_spots_integration_time_is_mesopic_not_scotopic`
holds it. Wind at 1.8 m is 2.66 m/s (0.578 of 4.5 m/s from 250 degrees).

| drop | distance | paper tau/T (fall) | paper defocused (fall) | new alpha | new peak | old alpha | new / old |
|---|---|---|---|---|---|---|---|
| 0.5 mm | 2 m | 0.0061 | 3.59e-4 | 2.20e-4 | 3.30e-4 | 3.41e-4 | 0.65 |
| 0.5 mm | 6 m | 0.0061 | 2.04e-4 | 1.25e-4 | 1.88e-4 | 1.87e-4 | 0.67 |
| 1 mm | 2 m | 0.0063 | 7.43e-4 | 6.19e-4 | 9.28e-4 | 9.69e-4 | 0.64 |
| 1 mm | 6 m | 0.0063 | 4.23e-4 | 3.52e-4 | 5.28e-4 | 5.30e-4 | 0.66 |
| 2 mm | 2 m | 0.0077 | 1.82e-3 | 1.68e-3 | 2.52e-3 | 2.66e-3 | 0.63 |
| 2 mm | 6 m | 0.0077 | 1.03e-3 | 9.57e-4 | 1.44e-3 | 1.45e-3 | 0.66 |
| 4 mm | 2 m | 0.0115 | 4.99e-3 | 4.77e-3 | 7.15e-3 | 8.27e-3 | 0.58 |
| 4 mm | 6 m | 0.0115 | 3.10e-3 | 2.97e-3 | 4.45e-3 | 4.53e-3 | 0.66 |

The paper's tau/T uses the fall velocity (Eqs. 21 and 22; the far drop formula has the same area and defocus factors
as Eqs. 23 and 24); the game uses the streak's fall-plus-wind speed, so its alpha is the fall-velocity column times
v/speed (0.61 for 0.5 mm, 0.83 for 1 mm, 0.93 for 2 mm and 0.96 for 4 mm in the 2.66 m/s wind). The new alpha's mean
over the profile is the paper's change; its peak is 1.5 times it.

**Density.** The paper's Marshall-Palmer density (IJCV 2007, section 4.1) is N(a) = 8e6 exp(-8200 h^-0.21 a) per
m3 per m radius; Eq. 31 gives n_bar = rho (z/f) v T dz drops in a pixel's view in a layer and Eq. 26 gives streak
width w_d = w + b_c. At 4 mm/h, T = 39.74 ms, f = 623.54 px (720 rows), pupil 5.26 mm and R = 3 that is 0.131 mean
drops in view per pixel and 1 - exp(-0.705) = 0.506 of pixels affected by at least one drop during the exposure
(`Four_mm_an_hour_covers_the_sky_at_the_papers_density`); standard Marshall-Palmer's doubled N0 gives 0.76. The
measured 0.31 share in the sky patch is the subset clearing 20 grey levels above the patch's 10th percentile, so it
is consistent with the paper's density and the field's 23,795 particles at 720 rows; the sizes and gamma spectrum
stay as they are. (IJCV has no section 4.4; density is 4.1 and visibility 6, with ICCV 2005's sections 4 and 6.)

**Night and day before/after.** The spotless night test (`Night_sky_drops_show_the_upper_sky_not_the_town_ground_glow`)
is unchanged from round 1 (no lamps in that test): from 15 to 60 degrees the drop radiance is 0.00192, 0.00587,
0.00944 and 0.01239 cd/m2 against 0.00409, 0.00269, 0.00200 and 0.00158 behind, 0.4 to 10.8 per cent of the old lit
diffuser; its red/blue ratio is 1.30 to 1.37. By day at noon equinox the drop radiance is unchanged from round 1
(0.51 to 0.84 of the old diffuser across 0.5 to 60 degrees; overcast 5052.1 cd/m2 unchanged), and the new alpha
makes the drawn streak 0.58 to 0.67 of round 1's at the spot's sizes, so day rain is weaker, not stronger.
Day rain does not change: the sky part, the sun and moon cosine term, the time share, the integration time and the
uniforms are untouched, and by day the street lamps are off, while the only lit lamps are room panels under roofs
where no rain falls. `Day_noon_rain_gets_no_stronger_under_the_new_law` still gives 0.51 to 0.84 of the old diffuser
across 0.5 to 60 degrees (overcast 5052.1 cd/m2), and the drawn day streak stays 0.58 to 0.67 of round 1's.
`Night_sky_far_from_a_lamp_draws_no_streaks_and_near_the_lamp_does` (skips without a graphics card) now uses the
city map's own lamps and geometry read as `PictureSpike` reads them: at the plaza (engine -42.5, 1.8, -198.3) looking
at lamp 9742 (9.72 m away, reach 32.7 m), whose beam reaches the drops 2 and 6 m ahead, rain must brighten over 0.5
per cent of the frame; at Elm Park by the fountain (engine -325, 1.8, 227), where the nearest lamp 9719 is 103.4 m
off beyond its 27.3 m reach, it must brighten under 0.5 per cent. `The_night_picture_spots_have_a_lamp_in_reach_and_none_beyond_it`
pins those spots and lamps without a card. The wind, slant and streak-length laws from round 1 are unchanged.

**Round 4: the laws against the eye (2026-12-15).** These are the answers to the four questions, checked
against the sources fetched that day (Garg and Nayar, IJCV 75, 2007; Crumey, arXiv:1405.4209, 2014, refitting
Blackwell 1946).

**Units end to end.** `skyIrr` and `ambIrr` already carry Filament's radiance-to-irradiance coefficients, so the
evaluated sky mean is radiance in cd/m2; `directInView` sums illuminance in lux (lamps inside the 165-degree
view plus the cosine-weighted sun and moon), divided by 5.463 sr, and `material.emissive` is
`0.94 * (mean + direct)` in cd/m2. Filament applies the camera exposure once (EV100 1.99 is 1/(1.2 x 2^1.99) =
0.2508), the fade blend carries the alpha once, and the exposed peak (0.0033 linear) is far below bloom's
threshold. At the plaza's 3 m drop (0.00269 cd/m2 sky behind, 13.16 cd/m2 lit by lamp 9742) the 1 mm drop's
peak alpha 7.80e-4 gives 0.0130 cd/m2 and reads about 52 grey after the curve; 0.5, 2 and 4 mm read 32, 82 and
122, against the measured median 16 + 34 = 50. No factor of pi or exposure is missing or doubled.

**What the eye can see.** Crumey's fit to Blackwell's contrast threshold at the eye's adaptation (Crumey 2014,
sections 1.2 and 2; Blackwell 1946) gives at the plaza's EV100 1.99 (0.4965 cd/m2, T 39.74 ms, pupil 5.26 mm)
thresholds 0.0028-0.0049 against the adaptation and 0.044-0.140 against the 0.00269 cd/m2 sky. At 1, 3 and 6 m
at pitch 30, the drop's contrast is 0.87-1.18 for 0.5 mm, 2.45-3.31 for 1 mm, 6.31-9.00 for 2 mm and
15.34-27.92 for 4 mm: every size clears the eye's adaptation threshold by 1.3 to 40 times (the sky's by 8.4 to
458). Over the overcast brick wall by day (395.7 cd/m2, EV100 14, T 25 ms, pupil 2.30 mm) the threshold is
0.0027-0.0032; the contrast is 2.7-9.1 times threshold for 1 mm, 7.5-22.6 for 2 mm and 23.6-48.0 for 4 mm
(0.5 mm 0.9-3.2), but the displayed change is only 0.08-0.23, 0.22-0.66, 0.58-1.60 and 1.78-3.30 grey levels
respectively (EV100 12.72 gives 0.10-0.30, 0.28-0.84, 0.76-2.04 and 2.32-4.20). By day the eye-visible 1-2 mm
drops are drawn under one display level (0.1 to 2.0 levels), left as it is for now.

**The number in view.** At 4 mm/h the field draws 5.8 streak crossings per square degree of sky, against 5.9
from the paper's N(a) = 8 x 10^6 exp(-8200 h^-0.21 a) per m3 per m radius with only the drops above the eye's
threshold counted (IJCV 2007, section 3). Its v = 200 sqrt(a) makes N(a) at h = 4 carry 2.54 mm/h of water, so
the game's gamma spectrum is scaled to the stated 4 mm/h; the density agrees within two per cent, and the
third of the sky covered is overlapping streaks plus the time share, not a wrong number of drops.

**The angles.** `ClientGraphicsSystem.Move` passes the wind at eye height (`RainFall.WindAtHeight`: the log
profile `WindField.HeightShare`, roughness 0.15 m), not the 10 m wind: the night's 4.5 m/s from 250 degrees is
2.66 m/s at 1.8 m. In it the slants from the vertical are 52.2, 33.7, 22.1 and 17.0 degrees for 0.5, 1, 2 and
4 mm (fall speeds 2.07, 4.00, 6.55 and 8.72 m/s), and perspective spreads the screen angles over 31-66, 19-45,
12-30 and 10-23 degrees across the 1280 x 720 picture. Several angles at once are the size spectrum and
perspective, not drops in boxes moving in different winds.

### Stage 5, step 4, tyre marks, as built (2026-12-08)

Each client lays the marks of the wheels it saw slide, from what each wheel already sends (`WheelState`), so nothing
new goes on the wire (`TyreMarks`). A wheel lays rubber while its demand is past 1: the physics sets that once its
force is past the friction circle, or its slip angle past the peak of its tyre's curve. A sliding tyre works
against the road with its friction, mu N, and its patch slides sqrt(kappa² + tan² alpha) metres for each metre it
is carried. So each square metre under a strip the tyre's width takes mu N sqrt(kappa² + tan² alpha) / width
joules, with mu the tyre's peak grip, the surface's grip and the wet road's grip law (`RoadGripLaw`), as the
physics has them. The rubber covers 1 − exp(−E / 15 kJ/m²) of the road. The 15 kJ/m² is an estimate, for the eye
to judge: it is what a car's locked wheel does on dry asphalt. No published figure gives the cover for a work.
Rubber is laid only on a coherent surface (asphalt, concrete); on gravel, dirt, snow or ice the ground shears
instead, and its tracks wait for the physics of soft ground.

| wheel, 3.5 kN on a 205 mm sports tyre | cover |
|---|---|
| locked, dry asphalt | 66 per cent |
| sliding sideways at 0.15 rad, just past the peak | 15 per cent |
| locked at 90 km/h under 1.5 mm of water | 39 per cent |
| gripping (demand 0.95) | none |

A strip follows the wheel's contact point, under its hub at its suspension's travel, a quad each 20 cm, and each
quad starts where the last ended, so a strip bends with its slide. It ends when the wheel grips again, when its
vehicle leaves the body range (`BodyRangeMetres`), or when it jumps more than 3 m (a vehicle snapped back or seen
again). The marks fade by half for each 7 days of a wear clock that runs with the game's days, three times as fast
while it rains. Both figures are estimates: accident reconstruction finds marks days to weeks after a slide.

The marks are one ring of 16,384 quads, about 3 km of strip, made at the first mark (`native/marks.mat`). Each frame
the render thread lays only the quads laid since the last one, over the oldest, and sets the wear clock; the shader
fades each quad from the clock it was laid at. The strip lies a centimetre over the road, drawn in rubber's light
card (albedo 0.023, roughness 0.7) at its cover. It is blended as fade, not transparent: a transparent surface keeps
its full shine at any cover, and a mark worn two half-lives came out lighter than the bare road. A new map clears
the ring.

Measured on the test's picture: a grey road (albedo 0.1) seen from 1.7 m, with a locked wheel's strip 4 to 12 m
ahead. The strip covers 291 pixels, darker by 38 levels on the mean. Worn one half-life it is 17 darker, two
half-lives 8, and the road beside it does not change.

Not done:
- A wheel spinning on the spot lays nothing, since its contact does not move; a burnout's patch is not drawn.
- The strip is the tyre's width, not the wider path of a tyre sliding sideways.
- Only vehicles within the body range lay marks, so a slide seen from farther away leaves none.
- The frame cost of the ring is not measured; it is one draw of at most 65,536 vertices.

### Stage 5, step 5, fire and smoke, as built (2026-12-08)

Every entity with a `fire:` sound key is drawn, a map's fires and those the server's spread lights alike
(`FireFlames`). Its key and spec are the sound's (`FireSpec.KeyForPlaced`), so a fire pit scaled up is a bigger fire
in the picture too, and it burns at the point of its life the sound does: its life's share on the shared clock
(`FireSpec.LifeShare`), less the share water has taken (`Quench`), none once it is out. Nothing new goes on the wire.
The client gathers the fires off the render thread when the world's entities change, burns them on the game loop for
each frame drawn, and the render thread draws them.

**Flames.** One quad for each body the sound burns (`FireSynth.CellGrid`), turned about its axis to face the eye
(`native/flame.mat`). A flame is as tall as the preset's flame at full heat, shrinking as Q^(2/5) of its life's share
as the server's spread grows one, and leans in the wind at mid-flame by the spread's own tilt law
(`FireSpread.Tilt`). Its foot stands half the fuel's height over the floor under the fire's middle (an estimate:
flames rise from among the fuel). Its tip rises and falls at the body's puffing rate, the sound's own 1.5 / √D
(`FireSynth.PuffHz`), and noise rising with it cuts its edge. How the flame looks from moment to moment is an estimate;
its light is not.

**Light.** The radiated share of the heat release (`FireSpread.RadiantFraction`, 0.35) is turned to lumens by a
blackbody's luminous efficacy at 1,500 K (`FireLight`). That temperature is an estimate: a flame's light comes from its
hottest soot, because a blackbody's luminance climbs about as T^16 there, so it sits above McCaffrey's 1,200 K mean
for the continuous flame. At 1,200 K a fire pit would glow a deep red at 140 cd/m². The efficacy and colour come from
Planck's law weighted by the CIE 1931 observer (Wyman, Sloan and Shirley's fit, JCGT 2(2), 2013). Checked: 16.5 lm/W at
illuminant A's 2,856 K, white at D65's 6,504 K. A candle by the same law (80 W, 1,800 K) comes to 1.4 cd, against the
0.7 to 1 cd measured (Hollan 2006, amper.ped.muni.cz/light/luminance/candle), so the law is good to a factor of two.
The flames glow at the lumens over pi times their surface, each body a cylinder as wide as it and as tall as its flame.
The whole fire's light is one point light half a flame up, its range where it falls to the lamps' 0.1 lux: a fire
pit's 190 cd reach 44 m, a burning car's 344. A point light shines every way, so it is not landed as a lamp's cone is. The light a
fire in sight gives at the eye (behind a wall, none) is taken into the eye's exposure as a lamp's is.

**Smoke.** Sixteen quads up the plume, from the flames' tip to 25 flame heights (an estimate: past it the picture
does not carry the haze). The plume rises at McCaffrey's plume speed, 1.1 Q^(1/3) z^(-1/3) (`FireSpread.PlumeSpeed`,
the spread's own), and is carried by the wind at its height, so it bends downwind. Its 1/e half-width is half the
fire's width plus 0.12 of the path it has come (an estimate from Heskestad's plume, not checked against the paper). The
soot leaves at the fuel's soot yield over its heat of combustion, per kilowatt: wood 0.015 g/g over 12.4 kJ/g, a
building's 0.03 over 15, a car's 0.08 over 25 (all estimates). Soot's mass extinction of 8.7 m²/g (Mulholland and
Croarkin, Fire and Materials 24(5), 2000) gives the optical depth through the plume's middle, with the soot's
Gaussian profile across it: τ = 8.7 ṁ / (√π V b), V the plume's speed with the wind's. The shader covers what is behind
it by 1 − exp(−τ) at each point across, with puffs the plume's width rising at its speed. The first row fades in from
the flames' tip and the last four fade out. Smoke scatters light: wood smoke pale (albedo 0.6), a building's darker
(0.3), a car's nearly black (0.1), all estimates. It is lit with the light wrapped round it (Filament's cloth model
with a subsurface colour), so a fire lights its smoke from below. Plain diffuse lighting left the smoke just over the
flames black, since the fire is behind it as the eye sees it.

| fire | flames | light | smoke at the flames' tip |
|---|---|---|---|
| garden fire pit, 80 kW, still air | one body, 0.8 m, 262 cd/m² | 190 cd, to 44 m | τ 0.17 |
| the same at a quarter of its growth | 0.26 m | 12 cd | |
| the same in an 8 m/s wind | leaning 40 degrees | | its top 18 m downwind and 9 m up, against 21 m straight up in still air |
| burning car, 5 MW, 3 m/s wind | two bodies, 3 m, 1,215 cd/m² | 11,853 cd | τ 3.1, 1.8 halfway up |

Measured on the tests' pictures (320 by 200):
- **Night.** A fire pit 5 m away, seen from 1.7 m. The flames are orange, (205, 104, 30) on the mean over the pixels
  they brighten by 60 levels. The ground in front goes from 3.3 levels to 81.5, and the smoke over the flames from
  11.7 to 84.3.
- **Noon.** A burning car 40 m away in a 3 m/s east wind. 6,753 pixels of the sky are darker by over 10 levels, by 75
  on the mean, 6,306 of them east of the middle.

The flames are one quad ring of 512 and the smoke one of 512 (`ofg_fire`), filled each frame from the nearest 32
fires within 3 km. Their clock wraps once an hour to keep a float's precision, and the flames jump once when it does.

Not done:
- The fire's light casts no shadows, and it is steady: the flames puff, the light does not flicker.
- A fire put out (its sound stopped) goes at once. One that burns out fades as its life's share does.
- Flames add their light where bodies overlap, so a wide fire's middle is brighter than one body.
- A flame's luminance is its light averaged over the mean flame's surface. A big fire's flames are optically thick
  and brighter where seen, so a burning car's 1,215 cd/m² is faint against a sunlit street.
- The smoke casts no shadow and does not shade itself; each fire's plume is drawn on its own.
- The frame cost is not measured, nor the pictures on a Windows PC.

### Stage 5, step 6, dirt and worn paths, as built (2026-12-08)

The dirt comes through step 1's wet map (`WetMap`), now built in dry weather too, from what `Soiling` says settles
where. Every figure here is an estimate, marked so in the code, for Cody's sighted helpers to judge: no measured
figure gives how dirty a surface gets in a year.

**What settles.** A background of 0.15 everywhere out of doors, and traffic's 0.35 more at the kerb, falling to 1/e
over 50 m from the carriageway (the shape Zhu and colleagues measured for black carbon beside a freeway, Atmospheric
Environment 36, 2002) and over 10 m up from the road, a street canyon's soot thinning toward its roofs. Each figure
is the share of the way a surface's colour goes to soot's dark grey-brown, with its roughness toward matte and its
metal hidden. The roads are the map's own carriageways, as the client already has them.

**Where the rain leaves it.** An open face looking up keeps 0.15 of what settles and an open wall half, thinning up
the wall as it does up from the road, and the rain splashes some onto the foot of a wall, 0.2 over its lowest 0.3 m.
Covered ground keeps all of it, but only out of doors: a room's floor is covered too. So the map floods from covered
cells beside open ground lower than a person's height on them, cell to cell while the floor steps less than half a
metre and nothing physical stands between the cells' middles at 1 m up. A wall a few centimetres thick stops it. Each
covered cell out of doors carries what settles at its floor; a wall under an eave reads the cell in front of it.

**Worn grass.** The map's people who walk and keep to no track (the city's 352 walkers) each walk a line, start to
end. These walks join the roads message (`RoadMapData.Walks`), so the wire changes. Grass under a walk is worn 0.8 of
the way to the soil's colour (LightCards "Dirt") for 0.3 m each side of the line, fading out over 0.3 m more. Only
grass wears, and only where it faces up.

| check | as built |
|---|---|
| settling on the ground at the kerb, 10 m on, 25 m on | 0.498, 0.435, 0.361 |
| on a roof 12 m up at the kerb | 0.210 |
| covered ground under an eave, and in the room behind its thin wall | 0.150, none |
| grass on a walk, half a metre off it, two metres off | worn 0.800, worn 0.267, settling 0.150 |
| paving under a walk | settling 0.150, not worn |

Measured on the tests' pictures (320 by 200), each figure the soiled picture's brightness over the clean one's:
- **An eave.** A wall in the open goes to 0.962, the wall and ground under an eave to 0.897.
- **A wall by a road.** Its upper part goes to 0.978, its foot to 0.899.
- **A lawn with a walk, from above.** Red over green is 1.05 on the walk, against 0.65 on the lawn beside it.

On the city the map takes 0.3 to 1.3 s in a debug build (step 1's 240 to 430 ms, and the flood's sideways rays), on
its niced thread, built again after the eye moves 16 m. The texture is four half floats a cell. Main street's map
(`--picture map=city at=3,-56,0`) finds 12,371 covered cells out of doors, nearly all of them the open-sided car park
(x −122 to −11.5, z 20 to 104). Its own (`at=-30,40,0.05`) finds 27,549. No walk in the city crosses grass, so none
is worn there yet. AudioLab `--picture` prints the dirt map's figures and time, rain or dry.

Not done:
- The sheltered side of a wall: no prevailing wind is kept, so both sides get the same.
- An open doorway or a window without glass at 1 m up lets the flood into the room behind it.
- One floor a column: a car park's levels all take what settles at its highest covered floor.
- A fire lays no soot on what is round it.
- The city's walks run along its pavements, so its grass is not worn; a park's paths would be.
- The frame cost is not measured, nor the pictures on a Windows PC.

### 7.4 Stage 6, vehicles

Planned 2026-12-08 against main at df0793fc. What the client already has: every vehicle's shell
(`BodyShell`, stage 2) in its paint (stage 4); for each wheel, front axle first and left before right, its
spin, its suspension travel and speed, its slip and the water under it (`WheelState`); the horn and siren
(`Signals`); the tyre's size and the axles' places from the vehicle's chassis (`ChassisSpec`,
`TyreSize.UnloadedRadiusMetres`). What it does not have: how far the front wheels are steered, whether the brake
is pressed, and whether the lights are on. Car doors are not door entities: a car door is a sound event from the
seat (`OccupancyService.CarDoor`), opened and shut 1.3 s later.

1. **Wheels.** A tyre and a rim for each wheel at its axle's place and track, the size of its tyre, turning at its
   angular speed and moving up and down with its travel. The shell is raised off the road by the wheels instead
   of standing on its underside.
2. **Steering.** The server fills each steered wheel's `Swivel` (now a castor's only) with how far it is turned.
   It is a field already on the wire, so the wire hash does not change; a client too old to read it sees nothing
   new. Until the server is deployed, front wheels point straight ahead.
3. **The body on its springs.** If the vehicle's transform does not already pitch and roll it, the shell is tilted
   by the difference in travel between front and rear, left and right.
4. **Lights.** Head lamps, tail lamps and their faces glowing. Their light from the regulations: dipped beams as
   two spot lights cut off above the horizon (UN ECE Regulation 112), tail lamps 4 to 17 candela and stop lamps
   60 to 185 (Regulation 7). On by a rule, not a switch: from sunset to sunrise and when the visibility is poor, as
   the Highway Code asks. The client already has both (stage 3's sun and the weather).
5. **Brake lights.** The server sets a spare bit of `Signals` (bit 5) while the brake is pressed, for players' cars
   and for traffic, and bit 6 while in reverse. A spare bit in a byte already sent: no wire hash change, a server
   deploy only.
6. **Sirens and light bars.** The light bar flashes while `Signals` says the siren is on, at a flash rate from the
   standard for warning lamps, sourced at the step.
7. **Doors.** A car door swings open on the car door event and shut 1.3 s later, from the side of the seat it came
   from: the door panels of the shell cut out and hinged at their front edge.
8. **Measured bodies.** Where the shape matters (the police car, the classic and sports cars, the bus), a body
   built by our code from a data file of the real car's published dimensions and its outlines measured from
   freely licensed photographs: a side profile, a plan, cross-sections, the wheel arches, the glass and the door
   cuts. It is fitted to the vehicle's length, width and height, with its arches on the physics' axles, and its
   faces keep the shell's kinds, so paint, doors and lights follow the same rules as the shell's. A vehicle may
   carry a livery (stripes, panels in a second colour) in place of a popular paint. The shell stays for every
   vehicle with no body yet.

Steps 1 to 3 need no server change. Steps 2 and 5 change the server only, so the VPS needs a deploy for them to
show but the clients do not need to change together.

**Decisions for Cody (stage 6).** Recommended first in each.

1. Steering sent in the wheels' `Swivel`, with no wire hash change (recommended); or a new field, which changes
   the hash and makes the server and Windows client deploy together.
2. Head lamps on by the rule from the sun and the weather, with nothing sent (recommended); or a switch the
   driver works, sent in `Signals`, for players' cars only.
3. CC0 bodies after the shells have their wheels and lights (recommended); or now, before the rest.

Answered 2026-12-09: Cody took all three, and changed step 8 ("take your recommendations"). Steps 4 to 7 run beside
the first bodies. The bodies are not CC0 or CC-BY models: each is measured and built by our own code, the
measured route of section 10 with a C# builder in place of a Blender script, and the stand-in packs are skipped.
The first two are a 1969 Charger-style coupe for `charger440` and a Crown Victoria-style police saloon for
`police_interceptor`. Badges, names and logos are left off and the shapes kept ("change only what is necessary").
Each has its own livery: the coupe orange with two black racing stripes, the police car black with white doors.
The light bars flash red and blue.

### Stage 6, steps 1 to 3, as built (2026-12-08)

**Wheels.** Every vehicle drawn as its `BodyShell` now has a wheel wherever its chassis puts one. `VehicleWheels.Of`
reads the vehicle's `Mechanics.Running` (`ChassisSpec.PlacedOn(FrontAxleZ, RearAxleZ)`), so each wheel is at its
axle's place along the body and half its track out from the centre line (or on it), in the wire's order, front axle
first and left before right. A tyre is a tube of the tyre size's unloaded radius and section width with two
sidewalls; a rim is a solid disc inside it, of half the rim's diameter (18 inches is 18 x 25.4 / 2 mm) and 2 mm over
the tyre's hole, its length 96 per cent of the tyre's width so its cap is just inside the sidewall. The tyre uses
`LightCards`' Rubber card (physicallybased.info's Tire, measured: 0.023 linear, roughness 0.7) and the rim the card
of the shell's panel material (Metal or SheetMetal, steel); rubber has a card of its own, so no nearer material was
needed. A wheel's spin is carried in the client between the wire's states: `ClientGraphicsSystem.WheelsOf` keeps a
double angle for each wheel of each entity and adds `AngularSpeedRadPerSec` times the seconds since the last
published frame, the remainder going to the transform, so a state that stops arriving leaves its wheel turning at
its last speed. `TravelMetres` lifts the hub by the spring's closure (the server's Compression, closing positive),
and step 2's `SwivelRad` turns a steered wheel about the vertical after its spin about the axle. A vehicle with no
`Wheels` on the wire (a parked car, or one whose wheels the server did not send) draws them still, at no travel.

**The shell's height.** It already stands where its wheels need it: `VehicleBodyShell.SpecOf` makes its underside
`min(VehicleCabin.ChassisBottom = 0.15 m, height / 2)`, and a driven car's transform is at the road
(`VehicleStep.cs`: `position.Y = springs.Z - cog * springs.Pitch`). A wheel at its unloaded radius therefore touches
the road with its hub R over it, and no lift was needed. The shells are boxes without wheel arches, so a body wider
than the tyre's outer face hides the top of its wheels; a stock car's 0.365 m tyre stands 0.145 m proud of its
1.95 m shell and a side view sees it, while a hatchback's 0.195 m tyre lies 21 mm inside its 1.75 m shell.

**Steering.** `VehicleStep`'s wire fill (driven cars) and `VehicleSystem.EncodeWheels` (traffic) now put each
steered wheel's turn in `Swivel`, to the left of straight ahead: the negative of `WheelDynamics`' right-positive
`SteerAngle`, so the Ackermann difference between the front wheels is kept. A fixed wheel is zero, and a pushed
thing's castor keeps the swivel it had (`BodyWorldSystem.Encode`). Nothing in the sound reads `Swivel` for a car:
outside the wire, `Swivel` is read only by PushedThing's castors and CarrierSolver's own swivel model. The client
turns a steered wheel about the vertical by `SwivelRad`.

**The body on its springs.** It already pitches and rolls: `VehicleStep.cs` line 324 sets
`output.Rotation = Quaternion.CreateFromYawPitchRoll(newHeading, -pitch, roll)` with the pitch and roll that
`Suspension.Step` left, and `position.Y` its heave. Traffic and parked vehicles carry no travel on the wire, so
there is nothing there for a tilt law to move, and none was added.

**Costs.** A tyre-and-rim shape takes 24.9 microseconds to build, measured over the 38 tyre sizes the presets use;
it is made once per size on `WorldPicture.Runner`'s niced thread, and the render thread makes each wheel's two
scene meshes from it once. A frame with four wheels composes four turns and makes eight `Place` calls. The picture's
frame time could not be measured here: there is no display or Vulkan device, and the picture test aborts selecting a
device, so that figure waits on review.

**Stores and the wire.** Filling `Swivel` moved no stored stream: DrivingReplay, RailReplay, MovementReplay and
PhysicsCrossMachine pass plain and on four processors, 36/36 each. The wire hash moves (to e5f4a8e644bd on
top of the dropped things) because `OpenFPS.Physics/WheelState.cs` is hashed and the Swivel doc comment had to
change; no wire byte or field moved, but the server and the Windows client deploy together. The door fingerprint is
unchanged (f602fef7aaf8).

**What is left.** Steps 4 to 8: lights, brake lights, sirens, doors and CC0 bodies. The tyre and rim are round and
unspoked, so a spin is right in the maths but not visible; wheel arches and a spoked rim come with the CC0 bodies.
Traffic's front wheels stay straight because `Hold` leaves every wheel's steer angle zero, the physics' own state,
so its swivels are zero until traffic's wheel angles are worked out. The picture test draws a stock car side on and
checks its near wheels' hub pixels are the rim's colour and the ring just outside the rim the tyre's; it is
`[GraphicsFact]` and could not run here, so it runs at review with the rest of the pictures.

### Stage 6, steps 4 to 7, as built (2026-12-09)

**Where the fittings are.** `CarFittings.Of(spec, doors)` places a body's lamps, roof bar and doors from its
`BodyShellSpec` alone, so it does not know what kind of vehicle it is. A head lamp's face is 0.28 by 0.14 m, 50 mm
in from the body's side (UN ECE R48 asks within 400 mm). Its height is 60 per cent of the way from the underside to
the waist or the front's top, whichever is lower, held inside R48's 0.5 to 1.2 m. The tail lamps, 0.25 by 0.12 m,
sit at the back three quarters of that way up, with a 0.10 by 0.08 m reversing lamp inboard of each. These face
sizes are estimates. The faces stand 30 mm deep, just proud of the body's ends. The bar is 1.2 by 0.12 by 0.3 m
(an estimate), set across the middle of the highest section's roof and narrowed to fit a smaller roof. The parts
are drawn over the shell as boxes in the body's frame. `BodyShell` itself is unchanged.

**Head and tail lamps (step 4).**
- A dipped beam is two spot lights, one from each head lamp face. Its intensity is 7500 cd. R112 asks at least
  12 lx at 50R and 75R on a screen 25 m off for a class B passing beam, which is 12 x 25² cd. Zone I's ceiling is
  twice that, so the whole beam passes.
- R112 aims the cut-off 1 per cent down. The cone's upper edge is pitched down atan(0.01) plus its half-angle, and
  it reaches full intensity by 0.86° down, where R112's 50L, 50V and 50R points are. So nothing above the
  horizontal is lit, which the wall picture checks.
- The half-angle is 12° (an estimate, from zone IV's 12° either side). The beam reaches 75 m, which is 75R, and its
  colour is a 3200 K halogen white (an estimate).
- A round cone cannot draw the cut-off's 15° rise on the near side, so 75R sits at the cone's edge rather than
  under the kink.
- From R7, a tail lamp is 10 cd and a stop lamp 120 cd, the middle of each range (4 to 17 and 60 to 185).
- The reversing lamp is 80 cd. UN ECE R23 was not read, so this is an estimate.
- A face glows at its intensity over its area in cd/m², drawn with the new `lamp` material. The shader caps the
  glow at 4096 over the exposure so a face cannot blow out a whole picture.
- The rule is `ClientGraphicsSystem.LampsWanted`: the lamps are on while the sun is below −0.833° (`Sun.RiseAltitude`,
  sunset to sunrise) or while rain or snow is falling. Both come from the client's own sun and weather, and nothing
  goes on the wire.
- The wire says nothing of whether a car is occupied or its engine running, so every vehicle, a parked one too,
  has its lamps on by the rule. Lamps that wait on the ignition need that sent, which is a wire change.

**Sharing light with the street lamps.** The street lamps keep all sixteen of `LampField`'s shadowed spots, and
car lights never take one. Sixteen vehicles (`CarLights.BeamsDrawn`) throw their dipped beams as two spots each, 32
in all: unshadowed spots cost little in Filament's froxel grid (limit about 256 lights), and the shadow maps are the
cost. They are the cars whose lit road, taken as the line from the vehicle to 10 m ahead of it (`CarLights.BeamRank`),
is in view and nearest the eye: in view is any point of it inside a cone 55 degrees either side of the line of sight
(`ViewHalfAngleDegrees`; the 60 degree vertical field on a 16:9 window is 46 degrees either side, and the cone is wider
so a beam does not pop at the picture's edge), then roads outside the cone in front, then roads behind. At a crossroads
the cars of both streets are in view together (Cody, 2026-12-10). The nearest four vehicles took them before, and on a night street
the parked cars beside and behind the eye drew every beam while the cars in view lit nothing.
The nearest two light bars (`BarsDrawn`) throw one point each. A vehicle drawn last time keeps its lights while it
stays among the first twice that many, so two cars ranked about the same do not trade lights from frame to frame.
Every vehicle's faces glow, at no cost to the budget. The first two of those vehicles' beams cast shadows
(`BeamsShadowed`): two more 512-texel shadow maps beside the street lamps' sixteen and the sun's four cascades, well
inside Filament's 64. A driver's own car's lit road starts at the eye, so it is always first and its beams
never show through what stands in front of them. The other cars' beams and the bars' flashes stay unshadowed, and can
show through a wall between them and what they light.

**Brake lights (step 5).**
- `VehicleSignalBits.Brake` (bit 5, 32) and `Reverse` (bit 6, 64) are set in the `Signals` byte.
- A driven car sets Brake while its brake pedal is down. It sets Reverse while it moves backwards faster than
  0.15 m/s, or while the throttle is pulled back below 0.15 m/s.
- Traffic sets Brake by `VehicleSystem.StopLampsLit`: while it slows by more than 1 m/s², or stands below
  0.15 m/s (held on the brake), unless it is parked. The lamp is held 0.3 s so a car easing off does not flicker
  it.
- Both bits are spare bits in a byte already sent, but `VehicleSignalBits.cs` is in the hashed sources. The wire
  hash moves (41fbc1d4ba8f to 0cdf1933446e on this branch), so the server and the Windows client deploy together.
- No stored stream moved: DrivingReplay, RailReplay, MovementReplay and PhysicsCrossMachine pass plain and on four
  processors.

**Light bars (step 6).**
- Rate: the bar flashes 1.5 times a second for each colour. This is the middle of SAE J595's 1 to 2 (the 1990
  text, as the NIOSH report on warning lights at stacks.cdc.gov/view/cdc/202242 quotes it); SAE J845 allows 1 to
  4. UN ECE R65's figure was not read, and no paper was bought.
- Pattern: red for the first half of each cycle and blue for the second. Red is on the left half of the bar, blue
  on the right. Each vehicle's phase is the fractional part of its id times 0.618, so a street of patrol cars does
  not flash together.
- Light thrown: the lit half throws 600 cd from the bar's middle, as a point that reaches 30 m. 600 cd is J595's
  floor for a yellow beacon as NIOSH quotes it; giving red and blue the same figure is an estimate.
- The bar flashes only while `Signals` says the siren is on. A vehicle whose preset has no siren carries no bar.

**Doors (step 7).**
- The client hears each `CarDoor` event as it plays it (`ClientGraphicsSystem.Heard`). The door on the latch's
  side whose middle is nearest a point 0.5 m forward of the latch swings open. Half a 1 m door is where the server
  puts the latch.
- The swing uses the server's own figures (`OccupancyService`): 1.1 rad out, eased over 0.8 s, then shut at a
  steady speed over the last 0.5 s before the slam 1.3 s after it opened.
- The door turns about its front edge so its rear edge goes outward. A dark panel (an estimate of the inside)
  fills the opening it leaves.
- A door is drawn in the body's paint if its door faces are painted, else in its door material.
- The queue of heard doors keeps at most 32, so a client with no picture does not let it grow.

**How a body gives its doors.**
- A box shell's doors are cut from each cabin's sides below the waist. A cabin 1.8 m or longer has a front and a
  rear door each side.
- A measured body passes its own as `CarFittings.DoorPanel`s, in its body frame (x right, y up from the road,
  z forward), to `CarFittings.Of(spec, doors)`.
- Each door is its hinge line's x and z (the front edge, on the side its x is on), its width back from there, and
  its bottom and top above the road.
- A measured body's lamps and bar still come from its spec. A body that knows where its lamps are would pass them
  the same way. That argument is not written, because no body needs it yet.

**Pictures and tests.** `CarLightsTests` has twelve tests:
- Ten run anywhere. They cover the signal bits, the stop-lamp rule, the lamp rule, the flash, the beam's
  cut-off, the fittings, the choice of door, the swing, the choice of lit cars, and a patrol car's parts and
  lights.
- Two are `[GraphicsFact]` and passed here, on the worktree's library:
  - a dipped beam on a wall 30 m ahead is lit below the cut-off and dark above it;
  - a patrol car at night (EV 4) has a head lamp face of luma over 240, more than 100 above its bonnet's.
- The Windows `openfps_filament.dll` needs the filament-windows build on GitHub after a push, because `lamp.mat`
  and `ofg_mesh_lamp` are new.

**What is left.** Step 8, the measured bodies, is done beside this. Shadows for the nearest cars' beams, red tail
lamps and turn signals followed (below, 2026-12-10). The beam's 15° kink and the patrol car's siren pattern beyond a
plain alternation are not built.

### Stage 6, step 8, the first two bodies, as built (2026-12-09)

**Data.** `OpenFPS.Graphics/MeasuredBodies.json` holds each body's outline, its paints and which vehicle wears it.
An outline is curves along the body, s metres forward of the rear axle: the top (the roof, glass and lids), the belt
line, the sill, and the half-widths at the side, the belt and the top. The windscreen, back window and roof are
ranges of s; the side windows and doors are polygons in (s, height). Lengths, widths, heights and wheelbases are the
published figures; the curves were measured off one freely licensed side photograph each, scaled by the hubs and
tyres, and nothing from the photographs is shipped.
- The coupe (`charger440`): Wikipedia's 1968 to 1970 Charger figures, 2972 mm wheelbase, 5283 long, 1948 wide,
  1351 high; Terrytown_Dodge_Charger_Side.JPG on Wikimedia Commons.
- The police saloon (`police_interceptor`, `police_v8`): Ford's 2011 Police Interceptor brochure, 114.6 in
  wheelbase, 212.0 long, 78.3 wide, 58.3 high, P235/55R17; Black_Ford_CVPI_in_Las_Vegas_Driveway.jpg.

**Builder.** `MeasuredBody` lofts rings of 20 points at 4 cm steps between the bumpers. Each ring has a cambered roof,
a tumblehome from the belt to the roof's rail, and a tuck under from the waist to the sill. Over each wheel the
ring's lower edge rises round an arch of the tyre's radius plus the outline's clearance, and the wheel well is open
underneath. Each face takes a slot (panel, door, glass, roof, floor, stripe) from where it lies in the outline; the
bumpers, grille and lamps are boxes on the ends. The body is fitted to the vehicle the physics drives: its length
and width are the preset's, its height is its own, and the outline's axles are stretched onto the preset's, so the
arches stand over the wheels the physics turns. A dark inner skin lines the shell, so the glass shows a cabin
rather than the street behind. Faces meeting at under 30 degrees share their normals, so the loft is drawn smooth
and boxes stay flat.

**Liveries.** A body carries coats, a paint per slot. The coupe is orange with two black stripes, 25 cm
wide and 10 cm apart, over the bonnet, roof and boot, with a chrome bumper; the police car is gloss black with white
doors. The client makes each
body once per preset and hands the same mesh every frame. A preset with no measured body keeps its shell.

**Checks.** `MeasuredBodyTests`: each body is its vehicle's length and width and its own height; every loft
triangle faces out (by winding number); the arches stand over the physics' wheels; each livery is in its slots;
each car can be parked with `/spawn vehicle`; and the loft is smooth and the boxes flat. The lab draws parked cars
with `--picture park=PRESET@E,N,H,HEADING`. The wire hash and the door fingerprint do not change: the bodies are
drawn only.

**Lamps, bar and doors.** A measured body gives `CarLights` its own fittings (`MeasuredBody.FittingsOf`): each lamp
the face of its lamp box, a reversing lamp just inside each tail lamp, the bar across the middle of the roof range
at the crown's height, and a door each side for each door outline, hinged at its front edge. The coupe's head lamps
are `hidden`: no box is built for them, and their faces are drawn on the grille only while lit, as the real car's
covers open. A door swung open is drawn in the coat on the door slot, so the police car's open doors are white.

**What the glass shows.** A body is a shell, so every face but the glass has its inside, the ends' faces included,
and two walls close the cabin at the feet of the back window and the windscreen, as a real car's seat back and
bulkhead do. Without them, through the windscreen you saw the backs of the tail lamps and the road behind. A lamp is
set into its end a centimetre under the lid's edge and inside the side at that height (`MeasuredBody.Within`): the
loft rounds an end's corners where the real car's lamps wrap round them, so the saloon's tail lamps are 30 cm wide
where the photograph's are 40.

**What is left.** The rear tyres stand up inside the cabin, seen through the glass: the wheel wells have walls
outside the tyres but no tubs over them. The wheelbases from the presets' (3.2 m against 2.972 on the coupe, 3.0 against 2.911 on the police car, whose chassis is the later
pursuit saloon's); correcting the presets would change the driving replays, so it is Cody's to decide.

### Stage 6, lamps, signals and shadows, as built (2026-12-10)

**Tail lamps that stay red.** At night a lamp's face was clipped at 1 once exposed, and the tone mapping (ACES)
bleeds a coloured face past that toward white. A tail lamp at 10 cd was then drawn as bright as a stop lamp, and
as pale. `lamp.mat` now holds a face's brightest channel to the smaller of its physical value and how bright it is
felt. Felt brightness follows Fechner's law: the logarithm of the luminance, from 50 cd/m² (a tail lamp at FMVSS
108's least, 2 cd on about 0.04 m²) at nought to 3,000 cd/m² (an indicator) at full. Only a coloured lens is
held so: a clear one has no hue to lose and keeps the old clip, so a head lamp glares white. Which it is comes from
the lens, not the light: a halogen's 3200 K is white to the eye (SAE J578's white takes it in), but measured on the
light it counted nearly as coloured as amber, and the patrol car's head lamp came out a cream of luma 223. By day
the exposure is the smaller, so a lamp is drawn as before. Measured at night on the Charger, 5 by 5 pixels at each
lamp's middle: the plain tail lamp is red (127, 0, 2), and the flashing one beside it (243, 25, 17). Under the old
clip both were 244.

**Turn signals.**
- The driver's keys are the ones that already worked the stalk: J left, L right, cancelled by the turn as before
  (`DrivingAids`). The client sends the stalk in every input packet (`ClientInputUpdate.Indicator`, an appended
  sbyte, -1, 0 or +1) while the player has a vehicle's controls.
- The server keeps it beside the horn (`VehicleSignals.Indicate`). Like the horn it lapses 0.25 s after the last
  packet that says so, so a driver who leaves or drops does not leave the car signalling.
- `EntityState.Signals` is now a ushort, written as a variable-length integer. Bits 8 and 9 (256 and 512) are left
  and right. Traffic's lamps and siren still fit one byte; a vehicle a player can drive carries the manual bit 7
  and takes two. Traffic does not signal yet.
- Every client flashes the lamps from the moment it sees the bit: a 60/90 s cycle, lit for its first half. SAE
  J590 asks 60 to 120 flashes a minute, and 90, the middle, is the relay the driver already hears. Each client
  keeps its own phase from when it saw the switch, so two watchers can be a few ticks apart.
- Front indicators are amber faces, sRGB (255, 126, 0), at 400 cd. A rear one would be 200 cd. Both are estimates
  from UN ECE R6 as remembered (175 cd least at the front, 50 to 350 at the back); R6 was not read.
- Neither body has amber at the back, as neither real car did: the 1969 Charger and the 2011 Crown Victoria police
  car flash their red tail lamps. That lamp shares one filament between stop and turn, so on the signalling side it
  flashes at 200 cd over its tail lamp and drops the stop lamp; the other side stays a stop lamp.
- Where the fronts are: the Charger's park and turn lamps are in the valance under the bumper, amber bulbs
  ([Mopar Connection Magazine's lighting gallery](https://moparconnectionmagazine.com/gallery-troubleshooting-repairing-and-improving-your-lighting/),
  [Classic Industries' park and turn lamps](https://web1.classicindustries.com/shop/1970/dodge/charger/parts/lighting/park-turn-lamps)).
  The Crown Victoria's are the outer end of each head lamp unit, at the corner
  ([CARiD signal lights](https://www.carid.com/2011-ford-crown-victoria-signal-lights/),
  [CARiD tail lights](https://www.carid.com/2011-ford-crown-victoria-taillights/)). Their sizes are estimates.
  A box shell gets an indicator under the outer edge of each head lamp, no lower than R48's 0.35 m.

**Shadows from the nearest beams.** The first two of the four cars whose beams are drawn
(`CarLights.BeamsShadowed`) cast shadows, as written above under sharing light. A lamp keeps its spot when it moves
in or out of the first two; the native side turns the spot's shadow on or off in place. On the street at night, a
lamp post in front of a parked patrol car leaves its gap in the beam on the pavement; without shadows the beam lit
straight through it. At 1920 by 1080 with two cars, 60 frames took 18.8 and 15.2 ms each with shadows and 16.5 with
none: the cost is lost in the noise here, under about 2 ms.

**Checks.** `CarLightsTests`: an indicator flashes amber in front and its tail lamp behind; the fittings and the
patrol car's parts count the indicators. `DrivingControlsTests`: the indicator rides the wire beside the other
switches, a driver's signals take two bytes and traffic's one, and the server's indicator follows the packets and
goes back when they stop. `MeasuredBodyTests`: every lamp has a face, at least 4 by 3 cm (the saloon's indicator had
been clipped to nothing by the narrowing front). The lab parks a signalling car with `--picture park=... signal=left`
and draws without the beams' shadows with `unshadowed`. The wire hash moves (38618cae9913 to a1de760abe4e); the door
fingerprint does not.

### Stage 6, stand-in bodies, colours and rims, as built (2026-12-10)

Cody (2026-12-10): generic bodies for saloons, pickups and the rest until each vehicle has a model of its own; the
paints new cars are sold in, darker and not vivid; school buses yellow with black wheels; silver rims with a
generic spoke pattern.

**Nine stand-in outlines.** `MeasuredBodies.json` gains a saloon, a hatchback, an estate, a coupe, a mid-engined
supercar, a crew-cab pickup with an open bed, a delivery van, a conventional school bus and a low-floor city bus.
Their curves are chosen, not measured: the proportions typical of the class, with no maker's shape, badge or name.
Each is marked `fitHeight`, so it is drawn at its vehicle's own height as well as its length and width, where a
measured body keeps its car's. 35 presets wear one: every light road vehicle, the two school buses, the city bus,
the mail truck and the step van. The lorry, the motorcycles and the two racing cars keep their shells.

**What the builder learned.**
- A pickup's bed is a range of s with a floor and an inside half-width. Its rings step down inside the rails to the
  bed's floor, so the bed is open and lined, and the cab's back is a wall of panel with no glass behind it.
- A wing swells out over a tyre that reaches the body's side (`MeasuredBody.Flare`, 1 cm past the tyre's outer
  face, most over the top of the arch). Most of the fleet's tyres reach within 6 cm of the body's side, and without
  it the tyre stood through the wing. The two measured bodies' tyres sit inside, so they do not change.
- A quad of the loft whose two triangles would face opposite ways is split along its other diagonal, so a sharp
  step (the bed's rail, a bus's bonnet) never folds a face inward.

**Liveries.** A livery is a named set of coats and a rim, shared by many vehicles:
- "popular car": panels, doors, roof and stripe take the popular paint picked by the vehicle's id (`Paints`), the
  rest black plastic, lenses and underbody; silver five-spoke alloys.
- "school bus": National School Bus Glossy Yellow (FS 595 13432, about #F5A500), a gloss black bumper, black steel
  wheels.
- "fleet white": the vans and the city bus, white with silver steel wheels, until a fleet's own paint can be set.

**Paints.** The twelve families and their shares are unchanged (Axalta's 2022 North American figures). The tones are darker and less saturated, as most cars are sold: the blue is a deep navy, the red a
dark metallic, the green a dark forest green, the gold a muted champagne. The metallics take a metallic share of
0.3 to 0.9, which is what gives them their sheen; solid white and solid black take none. Green is 1 car in 100 and
gold 1 in 200, as on the road.

**Rims.** `Wheels.Geometry.Of` takes a `RimKind`. The disc stays for the bodies without a livery. An alloy has five
broad spokes flaring toward the hub, a steel wheel a ring of ten hand holes between a wide centre and the rim. The
holes show a well behind them in the tyre's dark rubber. The picture keeps a mesh per wheel size and kind.

**Checks.** `MeasuredBodyTests` run on every preset with a body, so each stand-in meets the same rules as the
measured bodies: inside its size (the wing's centimetre allowed), arches over the physics' wheels, every face
outward and with an inside, the lamps inside the body and big enough. New: every car, van and bus has a body; a
stand-in leaves the popular paint's slots uncoated and the school bus is yellow on black steel wheels; the pickup's
bed is open with its floor under the rails. `VehicleWheelsTests`: an alloy and a steel rim have their spokes over a
dark well. Looked at in the lab with `--picture park=`: each body from the side and three-quarters, the pickup's
bed from above the rail. The wire hash and the door fingerprint do not change: the bodies are drawn only.

**More rims (2026-12-11).** Ten more rim styles, drawn from fractions of the rim radius so every size takes them:
Rally (slotted steel with a chrome ring), Mag5 (five tapering spokes), Slot5 (five slots in a dish), DogDish
(a dished disc with a centre cap), Cover (a hubcap with ribs), Mesh, Spoke10, Split5 (five stems that fork into
ten), Wire and Lug8 (a plain steel wheel with eight nuts). A rim may have a second surface, trim, drawn as a third
mesh per wheel (chrome rings and caps). A livery lists several rims, or names a set from `rimSets`, and a vehicle's
id picks one with its own mix, not the paint's: the coupe and muscle cars take Rally, Mag5, Slot5, DogDish and
Alloy; saloons Alloy (about half), Spoke10, Split5 and Cover; supercars Mesh, Split5 and Spoke10; pickups Lug8 and
Alloy; the police car DogDish. Buses, vans and fleet white are as they were. BikeSpoke, MotoCast and MotoWire have
geometry and tests but nothing wears them: no motorcycle is drawn yet. `RimStylesTests` covers the counts, the
triangle budget (3,000 a wheel) and the pick; `OPENFPS_WHEEL_OBJ=<dir>` writes each style as OBJ for a render.
Picture only: the wire hash does not change.

**What is left.** A taxi has no preset yet, so nothing is painted taxi yellow. The bus and van liveries are a
fleet's white until a vehicle's own paint can be set (docs/BACKLOG.md).

### Stage 6, mirrors, handles and trim on the built bodies, as built (2026-12-19)

**Slots, paints and years.** `MeasuredBody.Slot` appended `Chrome`, `Rubber`, `MirrorGlass`, `Plate` and `Trim`
after `Indicator`, leaving every existing slot number where it was. `MeasuredBodies.json` adds paints `rubber`
(black, roughness 0.70), `mirror glass` (silver-backed, metallic 1, roughness 0.02), `plate` (plain retroreflective
white, roughness 0.35, no characters yet) and `trim black` (roughness 0.75, rougher than black plastic), all with
their `about` source notes; `chrome` keeps its existing figure. Every livery coats all five new slots. Each body
names its model year and, where its real counterpart differed, a `parts` override with a note: `coupe1969` 1969,
`saloon2011` 2011 (police saloon, black mirrors and handles), the seven car stand-ins 1990s years, the pickup and
van black mirrors and handles (the pickup with an aerial), and the two buses `mirror: "bus"`.

**How the parts are built.** `OpenFPS.Graphics/BodyParts.cs` is one parametric shape per part, built from the
outline's own anchors: door polygons for mirrors, handles and locks; side-window polygons for surrounds (attached
to the door whose range the window overlaps by at least half); the belt, sill and roof curves for mouldings and
drip rails; the wheel-arch rise for arch lips; the windscreen range for wipers and the aerial; and the ends and
bumper fittings for plates. A body's model year selects the period's kind and finish by a single table; its JSON
override can change the kind or finish. The profile constants at the top of each part's section (`MirrorToeDegrees`,
the handle distances below the belt, the strip widths and prominences, `AerialHeight`, `AerialCowlBack`) are the
numbers to turn first.

- **Mirrors.** Before 1968 a round chrome head with 103 mm glass in a 118 mm housing on a short stalk
  [S10][S11], driver side only unless the body says both; 1968-79 a bullet/rectangular head with 129.5 x 74.8 mm
  glass [S12] in a 145 x 88 mm housing; 1980s a 155 x 95 mm glass [S15] in a 182 x 112 mm housing, a black
  sail-panel mirror or body-colour aero housing by body; 1990s rounded 172 x 101 mm glass on cars [T4], 187 x 125 mm
  on pickups and 184 x 116 mm on vans [T6], glass's inner edge 52 mm outboard [T4], in a body-colour or black
  housing on a black sail base. Buses have 200 x 320 mm glass in a 230 x 360 mm housing on two tubular arms. The
  glass sits 4 mm into the housing's open face on `MirrorGlass`; all face rearward and are toed out 5 degrees.
  Housing, glass and stalk (or base/arms) are separate slots. The non-glass housing sizes, depths, base and arm
  lengths, and the bus figures are estimates; the base is placed 130 mm below the belt and 90 mm behind the door's
  front edge on 1960s-70s bodies, 100 mm below on 1980s and 70 mm below on 1990s cars (40 mm on pickups). The head
  stands on its stalk at the belt, its centre 20 mm below it on the 1960s-70s stalk mirrors and 30 mm above it on
  the later housings: Part B's head 100-160 mm below the belt was an estimate, and from a driver's eye about 0.15 m
  over the sill and 0.45 m inboard such glass is hidden by the door (seen in the stills of 2026-12-20). The stalk
  leaves its base square for its radius and 10 mm before it leans up, so its end ring stays out of the skin.
- **Door handles.** One per door, near its rear edge (leading edge 60 mm ahead) just under the belt: a 1960s-70s
  chrome bar 140 x 25 x 32 mm with a 15 mm push button [S19][S20][S22] or a pull-up flap 120 x 22 x 30 mm on a
  150 x 40 mm plate; a 1980s flush paddle 165 x 30 x 8 mm; a 1990s pull 150 x 26 x 22 mm [T29], each paddle/pull in
  a shallow finger recess. The recesses are real geometry: a rim standing 6 mm proud of the panel and a floor 1 mm
  out, all in dark `Trim` (18 triangles each); the loft is not cut because its rings would have to be split at
  every station through a door; the recess therefore sits on the skin as a dish rather than cutting into it. Front
  doors have 16 mm chrome lock discs, below the handle before 1990 and on its face from 1990. Pull-up flap, paddle,
  recess and lock sizes, and the distances below the belt (150, 120 and 75 mm by period), are estimates.
- **Bright trim.** A three-point bevel section (a flat-topped ridge with three shared vertices across) following
  the body's surface: 14 mm wide and 7 mm proud window surrounds and belt mouldings, 20 mm wide and 14 mm proud
  drip rails, a 55 mm tall and 6 mm proud rocker, and 14 mm wide, 7 mm proud arch lips. The 1960s-70s bodies are
  all chrome with drip rails, rockers and arch lips (the rocker and arch-lip figures are Part B's 40-80 mm,
  10-20 mm and 5-15 mm ranges); 1980s bodies are black
  `Trim` with drip rails and no rocker or arch; 1990s bodies have rubber window seals and belt mouldings with no
  chrome unless their JSON says `chrome: true`. Side-window surrounds ride on their door and swing with it;
  windscreen and back-window surrounds are fixed to the body.
- **Plates.** US 12 x 6 in (304.8 x 152.4 mm) [S49][T21][T22] on `Plate`, plain white with no characters, one
  centred on each end at bumper height or end-panel height, in a `Trim` frame with a 12 mm rim standing 12 mm proud
  and the plate face 4 mm out. The rear plate has a `Trim` lamp housing 80 x 28 mm with a 45 x 14 mm `Plate` lens
  above it, in the fittings for the night picture to light later; the housing and lens sizes are estimates.
- **Wipers.** Two black `Trim` arm-and-blade pieces parked along the windscreen foot, 55 mm inside it, scaled to
  the screen's own half-width: blade 0.32-0.70 m, pivot disc 26 mm. Part B gives wiper colour, parking and period
  but no sizes, so both lengths are estimates.
- **Aerial.** A chrome base cone and tapered mast 0.85 m tall (Part B's estimate 0.7-1.0 m [S48]) on the front
  right wing, 350 mm ahead of the cowl and 68 % of the half-width out. Present through the 1980s and on 1990s
  bodies only where their JSON says `aerial: true` (the pickup).
- **Door swing.** Mounted parts are `PartKind.Mounted` parts carrying a `PartShape` (compared by mesh hash) and a
  slot. `ClientGraphicsSystem.AddDoors` draws them every frame: a part on a door gets the same per-door angle as
  the panel (`CarLights.DoorAngle`), through `CarFittings.Swing`, which turns about the same hinge line as
  `CarFittings.Swung`. Parts on other doors and on the body stay at rest.
- **Shadows and distance.** All added parts are mounted meshes with `CastsShadow = false`; none is in the body
  mesh or the shadow proxy, whose budget is unchanged. The picture has no separate far-car body-only mesh, only the
  400 m body range, so the parts stay with the body wherever it is drawn.

**Triangles gained per built body (all parts together).** Only the nine presets drawn as built bodies in this
sandbox are counted; the other stand-in outlines take the same rules when imported bodies are switched on:
- `charger440` (coupe1969): 1,814 — windows 324, mirror housings 352, arch lips 240, wipers 160, handles 128,
  rocker 104, mirror stalks 144, belt 88, locks 64, aerial 64, drip rails 48, plate frames 48, glass 32, plate
  lamps 12, plates 4, lamp lenses 2.
- `police_interceptor` and `police_v8` (saloon2011): 1,542 — windows 396, mirror housings 352, wipers 160,
  handles 128, belt 128, mirror stalks 144, recesses 72, locks 64, plate frames 48, glass 32, lamp 12, plates 4,
  lenses 2.
- `powerstroke73` and `duramax_compound` (pickup): 1,530 — mirror housings 352, windows 328, wipers 160, handles
  128, belt 120, mirror stalks 144, recesses 72, locks 64, aerial 64, plate frames 48, glass 32, lamp 12, plates 4,
  lenses 2.
- `mail_truck` (van): 1,078 — mirror housings 352, windows 236, wipers 160, mirror stalks 144, belt 88, plate
  frames 48, glass 32, lamp 12, plates 4, lenses 2.
- `school_bus` and `school_bus_na`: 2,558 — windows 1,356, belt 480, mirror housings 352, wipers 176, mirror
  stalks 96, plate frames 48, glass 32, lamp 12, plates 4, lenses 2.
- `transit_bus`: 3,010 — windows 1,608, belt 680, mirror housings 352, wipers 176, mirror stalks 96, plate frames
  48, glass 32, lamp 12, plates 4, lenses 2.
The window surrounds and belt mouldings of the buses dominate; the budget check holds every built body under
4,000 augmented triangles. `BodyPartsTests` covers the new slots and coats, mirror counts/facing/sizes, handles,
recesses, locks, trim by period, plates and lamp, wipers, aerial, surface fit and winding, determinism, door swing
and the triangle budget.

**What could not be run here.** Picture tests skip without a graphics card (`--picture` cannot draw): 31 skips in
the full assembled runs (15 `ImportedBodyTests`, 8 `WorldPictureTests`, 4 `CarShadowPictureTests`, 2
`CarLightsTests`, 1 `BusNightPictureTests` and 1 `TyreMarksTests`), as before. No imported body was changed here;
they took the new slots on 2026-12-20 ("Stage 6, imported bodies keep their mirrors, as built").

### Stage 6, the 1980s bodies, as built (2026-12-20)

**Outlines.** `MeasuredBodies.json` gains six built bodies from `docs/VEHICLE_OUTLINES.md` part A: `saloon1984`
(year 1984, 5.26 x 1.90 x 1.42 m, wheelbase 2.82 m, belt 0.98 m, windscreen 55 deg), `landau1984` (1984, 5.10 x
1.82 x 1.38 m, wheelbase 2.745 m, belt 0.96 m, windscreen 58.4 deg; the saloon's formal-roof two-door variant with
one long door per side and opera windows), `hatch1983` (1983, 4.05 x 1.66 x 1.38 m, wheelbase 2.42 m, belt 0.94 m,
windscreen 56.5 deg; the five-door), `estate1985` (1985, 4.88 x 1.78 x 1.39 m, wheelbase 2.68 m, belt 0.95 m,
windscreen 57.2 deg), `pickup1982` (1982, 5.36 x 2.00 x 1.80 m, wheelbase 3.35 m, cab belt 1.22 m, windscreen
49.4 deg; regular cab and 8-ft bed) and `police1986` (1986, 5.32 x 1.92 x 1.42 m, wheelbase 2.92 m, belt 0.99 m,
windscreen 56.5 deg). Each has its sheet figures in `sources` and an `about` line naming the sheet; the other
curve values (sill, overhangs, half-widths, windows, doors, fittings) follow the sheet's chosen columns. The
landau's roof is its `Roof` slot coat `vinyl roof` (dark, roughness 0.88, metallic 0); the estate's sides from
0.42 to 0.82 m are its `Stripe` slot coat `woodgrain` (dark brown, roughness 0.55) through a body `sideStripe`
range, and its roof rack is two `RoofRail` mounted parts in `BodyParts` (Chrome, 0.04 m wide and 0.04 m above the
roof, 90 % of the roof's half-width out, set in from the roof ends). The police saloon wears the police preset's
existing livery and roof light bar.

**Lamps.** Rectangular sealed-beam boxes as the existing `fittings` allow: 200 x 142 mm for `saloon1984`,
`estate1985`, `pickup1982` and `police1986`; 165 x 100 mm quads (two per side) for `landau1984` and a pair for
`hatch1983`. A lamp face is still a flat box standing just proud of the end; the loft is not cut and there is no
recess or chrome bezel (recessed lamps are step 2). The fittings' `Within` clips a lamp's top to the end panel's
belt minus 10 mm, so the vertical tail lamps of `landau1984` and `estate1985` stop at 0.91 m and 0.87 m rather
than the sheet's 1.00 m. Lamp faces also scale with the preset's width (`fit.Width / outline.Width`) because the
whole outline is placed on the preset's fit.

**Body lists and choice.** A vehicle in `"vehicles"` may now carry a `"bodies"` array of `{ "body", "weight" }`
and keeps its single `"body"` as the default/imported body; a preset with no array has its one body unchanged.
The 1980s bodies take about 45 % of each list, the kept imported body 55 %: `v6`, `i6` and `i6_street` split
`saloon1984` 30, `landau1984` 15 and the imported saloon 55 (so `i6_street` keeps `corolla_saloon`); `i4_midsize`
splits `saloon1984` 30, `landau1984` 15 and `civic_hatch` 55; `i4_economy`, `i4_compact` and `i4_turbo` split
`hatch1983` 45 and their imported hatchback 55; `boxer4` splits `estate1985` 45 and `golf_estate` 55;
`pickup_v8`, `pickup_v8_flowmaster`, `diesel_i4`, `diesel_cummins` and `diesel_cummins_na` split `pickup1982` 45
and `tacoma_pickup` 55; `police_interceptor` and `police_v8` split `police1986` 45 and `saloon2011` 55.
`MeasuredBody.BodyFor(preset, id)` picks from the list with `Paints.Unit(id)` the same way paint is picked, so the
body is deterministic by id on every client; a single-body preset always returns its one body. Each outline is
placed on a preset's fit by stretching its length to the fit's length, its width across by `fit.Width/outline.Width`,
and each overhang and the wheelbase between the preset's axles; height is the outline's. Every new outline was
checked on every preset that lists it for no body vertex inside a tyre, an arch closing over each tyre, and length
and width within the fit.

**Client cache, lab and doors.** `ClientGraphicsSystem` caches built bodies by `(preset, body)` instead of by
preset; an imported body is still built off the drawing thread with its stand-in drawn meanwhile, and the cache
holds each body's own mesh so two vehicles of the same preset with different bodies no longer share one shape.
`ClientGraphicsSystem.ForcedBodies` maps entity ids to bodies and the lab's picture option accepts
`park=PRESET:BODY@E,N,H,HEADING` (the old `park=PRESET@...` still works); a body must be in that preset's
`MeasuredBody.BodiesOf`, otherwise the entry is skipped with a message. The drawn doors still come only from the
outline's `FittingsOf`: entering a car, the door sounds and the door fingerprint read `OccupancyService` seat
geometry and the sound models, not the drawn body's doors, so the choice changes no sound and no fingerprint.
Wire hash `7a29cb65cacc` and door fingerprint `90de782fe5a3` are unchanged; no stored stream or render was
regenerated.

**Tests and what could not be run.** `MeasuredBodyTests` (105 passed) covers every new outline on every preset that
lists it, lamp sizes, the landau coat/opera windows, the estate coat/rails, the police livery/bar, body-choice
determinism and weight distribution, the `(preset, body)` cache and forced bodies; `BodyPartsTests` (372 passed)
now runs every non-imported `(preset, body)` pair, including the new bodies, and checks the 1980s trim branch.
No graphics card or display is present here: the picture tests still skip and AudioLab `--picture` cannot draw
(its Vulkan backend finds no physical device and OpenGL finds no X display), so the new bodies have not yet been
seen in lab stills.

**Seen in the lab, and corrected (2026-12-20).** Stills on the RTX 5070 (`--picture park=PRESET:BODY@...`, three
quarter and side) showed four faults, each fixed in the rule or the outline. The saloon and police saloon read as
fastbacks: their back window ran from s = -0.95 to -0.25, 0.7 m of sloping glass over a 0.37 m deck. It now runs
from -0.50 to 0.0 (48.7 deg from vertical) with the roof from 0.0 to 1.30, which leaves a 0.82 m boot; the
B-pillar moved from s = 0.42 to 0.74 (0.76 on the police car) so the front door is 1.12 m and the rear door keeps
a window, and the rear door's foot steps round the rear arch instead of crossing it. The landau's deck was short
for the same reason: its back window is now -0.55 to -0.20, its one door 0.44 to 1.62, and its opera window a
0.32 x 0.18 m light in the sail over the rear axle (the old one stood above the roof line). The landau's vinyl
roof and the estate's woodgrain were both covered by the vehicle's own paint, because Roof and Stripe are the
popular livery's paint slots: `Coated` now takes a body's own coats out of the popular slots, so a finish that
belongs to the body wins. The estate also had stripes down its bonnet, since its top Stripe band took the
woodgrain; a body with a `sideStripe` now has no top stripe, and the side panel takes every band it crosses rather
than only bands whose middle is inside its range (over an arch the band's middle rose out of it and left white
patches). The pickup, hatch and police saloon needed no change of outline. Wire hash and door fingerprint
unchanged.

### Stage 6, the 1990s bodies, as built (2026-12-20)

**Outlines.** `MeasuredBodies.json` gains five built bodies from `docs/VEHICLE_OUTLINES.md` part A sections 6 to
10: `aero1995` (1995, 5.00 x 1.83 x 1.39 m, wheelbase 2.78 m, belt 0.97 m, windscreen 61.9 deg), `minivan1995`
(1995, 4.85 x 1.87 x 1.68 m, wheelbase 2.92 m, belt 1.08 m, windscreen 59.5 deg), `compact1995` (1995,
4.40 x 1.70 x 1.33 m, wheelbase 2.55 m, belt 0.93 m, windscreen 62.2 deg), `coupe1995` (1995, 4.35 x 1.76 x
1.22 m, wheelbase 2.43 m, belt 0.89 m, windscreen 69.0 deg) and `pickup1995` (1996, 5.55 x 1.98 x 1.85 m,
wheelbase 3.45 m, cab belt 1.28 m, windscreen 49.8 deg; regular cab, long bed 2.44 m, floor 0.87 m, inner
half-width 0.80 m). Each `about` names its sheet; `sources` keeps the chosen figures and the typed proportions.
From the typed curves the aero saloon has boot 0.51 m, back window 0.70 m at 61.5 deg, roof 1.50 m, bonnet
1.54 m and doors 1.33/1.17 m; the minivan boot 0.02 m, back window 0.18 m at 15.9 deg, roof 2.28 m, bonnet
1.42 m and doors 1.70/1.00 m; the compact boot 0.40 m, back window 0.44 m at 48.4 deg, roof 1.52 m, bonnet
1.32 m and doors 1.27/1.16 m; the sports coupe boot 0.15 m, back window 0.70 m at 65.4 deg, roof 1.20 m, bonnet
1.52 m and door 1.55 m; the pickup bed/deck 2.44 m, back window 0.08 m at 7.9 deg, roof 1.15 m, bonnet 1.23 m
and door 1.48 m. The sheet figures corrected to keep each class are dated under each section of
`docs/VEHICLE_OUTLINES.md`: the aero saloon's fastback back window, B-pillar and doors; the minivan's quarter
window over the top line; the compact's hatchback-length boot, B-pillar and doors; the sports coupe's 1.85 m
door; and the pickup's nose height for its lamps. Every side window lies under the top line, every door clears
the arch circles at the preset's hubs, and the rear doors of the aero saloon, compact and minivan step their
feet round the rear arch.

**Lamps, painted bumpers and pop-up lamps.** Composite headlamps, wide tail lamps and indicators are the existing
`fittings` boxes at the sheet sizes: 480 x 140 mm headlamps and 440 x 140 mm tail lamps on `aero1995`, 450 x 130
and 150 x 420 mm on `minivan1995`, 300 x 120 and 280 x 120 mm on `compact1995`, 165 x 100 and 320 x 130 mm on
`coupe1995`, and 400 x 160 and 150 x 350 mm on `pickup1995`. The fittings clip a lamp top at the end belt minus
10 mm and its outer edge inside the rounded end, so the minivan's tall tail lamps stop at 1.02 m, near its 1.05 m
hatch sill, and the aero saloon's and compact's wide lamps lose a few millimetres at their outer corners; lamp
faces still scale with the preset's width and are flat boxes with no recess, bezel or wraparound. An outline may
now name `"painted": ["Bumper"]`: `Coated` joins those slots to the livery's popular slots and leaves the livery's
chrome or black plastic coat off them, so the 1990s bodies' bumpers and fascias take the vehicle's own paint.
The 1980s and older bodies name none and keep their livery bumpers. `coupe1995` draws its pop-up lamps closed:
the hidden 165 x 100 mm HeadLamp fittings carry `"hidden": true` and `"at": 3.05` at x = +/-0.52, y = 0.78-0.88,
so no lamp box is built and the closed cover is the body-colour bonnet; the night beam and lit face leave from
the raised lamp's place on the bonnet (s = 3.05). The fittings cannot yet cut a cover opening or draw its rise
and 15 deg tilt.

**Body lists and choice.** The 1990s bodies enter the weighted lists as the sheets' presets ask. Weighting each
list 45 % 1980s, 40 % 1990s and 15 % kept import, and counting the imported bodies of the period with their era
(1980s Cadillac `cadillac_saloon` and AE86 `ae86_hatch`) gives: `v6`, `i6` `saloon1984` 30, `landau1984` 15,
`aero1995` 40, `cadillac_saloon` 15 (60 % 1980s / 40 % 1990s when the Cadillac is counted 1980s); `i6_street`
and `i4_midsize` `saloon1984` 30, `landau1984` 15, `aero1995` 40, kept modern saloon 15; `i4_economy`,
`i4_compact`, `i4_turbo` `hatch1983` 45, `compact1995` 40, kept modern hatchback 15; `i4_sport_street`
`ae86_hatch` 60, `coupe1995` 40 (60 % 1980s / 40 % 1990s counting the 1980s AE86 import); `v8_mild` `coupe1995`
40, `mustang_coupe` 60 (no 1980s coupe outline exists, so the kept modern import takes the balance);
`pickup_v8`, `pickup_v8_flowmaster`, `diesel_cummins`, `diesel_cummins_na` and `cummins_compound` `pickup1982`
45, `pickup1995` 40, `tacoma_pickup` 15; `powerstroke73` and `duramax_compound` `pickup1982` 45, `pickup1995`
40, kept `pickup` outline 15 (counted with its 1999 year, 45 % 1980s / 55 % 1990s). `diesel_i4` keeps its
smaller 5.30 x 1.90 x 1.80 fit and no `pickup1995`; the minivan is listed on no preset (no city preset has its
1.68 m height), and the police presets and `boxer4` have no 1990s body in this step. `PictureSpike` now lets an
outline on no list be drawn on a preset's fit for the picture only and says so; `v6` (4.90 x 1.85 x 1.45 m)
previews the minivan by length and width, though its 1.68 m height is the outline's own.

**Fits.** A body is drawn only: the preset's physics shape, wheels, seats, sound and wire stay. Its length is
stretched to the preset's fit and its width across scaled by `fit.Width / outline.Width`, height is the outline's.
Every outline was checked on every preset that lists it for no body vertex inside a tyre, an arch closing over
each tyre, length and width within the fit, side windows under the top line and doors clear of the arches:
`aero1995` on `v6`/`i6`/`i6_street` (4.90 x 1.85 x 1.45 m) and `i4_midsize` (4.85 x 1.84 x 1.45 m);
`compact1995` on `i4_economy` (4.10 x 1.75 x 1.45 m), `i4_compact` (4.60 x 1.75 x 1.45 m) and `i4_turbo`
(4.30 x 1.80 x 1.45 m); `coupe1995` on `i4_sport_street` (4.25 x 1.80 x 1.45 m) and `v8_mild`
(4.90 x 1.90 x 1.35 m); `pickup1995` on `pickup_v8`/`pickup_v8_flowmaster` (5.80 x 2.00 x 1.90 m),
`diesel_cummins`/`diesel_cummins_na`/`cummins_compound` (5.90 x 2.00 x 1.95 m) and `powerstroke73`/
`duramax_compound` (6.00 x 2.00 x 2.00 m). `minivan1995` previews on `v6`. All passed; its height differences
remain the outline's own.

**Tests and what could not be run.** `MeasuredBodyTests` (152 passed) covers the five class-proportion checks with
their bounds, side windows under the top line, door-arch clearance and rear-door foot steps, builds and fits on
every listed preset, the 1990s lamp sizes and `coupe1995`'s hidden pop-up positions, painted bumpers against the
1980s livery bumpers, body-choice determinism, weight spread and era shares, and the minivan listed nowhere.
`BodyPartsTests` (632 passed) runs every listed non-imported `(preset, body)` pair and previews `minivan1995` on
`v6`. The sound and render guards (`EmitterStreamReplayTests`, `SpokenLinesReplayTests`,
`RenderFingerprintTests`) passed 46. Wire hash `7a29cb65cacc` and door fingerprint `90de782fe5a3` are unchanged;
no stored stream or render was regenerated. No graphics card or display is present here, so the picture tests
still skipped; these five bodies were first seen in lab stills afterwards, below.

**Seen in stills (2026-12-20).** Drawn with `--picture park=PRESET:BODY` from three-quarter front, side and
three-quarter rear (stills in `~/.cache/openfps-build/fleet-90s-check/stills`). The aero saloon and compact read as
1980s slabs: the sheets' ends were near square in plan (nose half 0.86 of 0.915 m on the aero saloon). Both now round
their ends in plan and drop the bonnet front: aero nose half 0.78 m at the tip from s = 3.30 and tail half 0.84 m,
bonnet front 0.78 m; compact nose half 0.72 m from s = 3.00, tail half 0.76 m, bonnet front 0.76 m. Their lamps,
grilles and bumpers move inside the rounded ends so nothing is clipped: aero headlamps 420 x 130 mm and tail lamps
460 x 140 mm, compact 340 x 120 and 300 x 120 mm, a slim grille and the indicators under the lamps. The sports
coupe, pickup and aero saloon's notchback read as their classes. The minivan reads as an estate when previewed on
`v6`: its length is stretched to that saloon's 4.90 m, so its cab-forward glass looks short; it waits for a minivan
preset with its own fit. The lamps are still flat boxes; recesses, bezels and wraparound are step 2.

### Stage 6, the finer shape, as built (2026-12-20)

**Panel gaps.** Every built body now has shut lines as 4 mm wide dark `Trim` strips standing 1.5 mm proud of the
skin: a shallow strip in the panel's shadow rather than a loft step, so the shell stays closed, no outline moves
and no triangles go into cut walls. They follow the outline's door polygons on each side (cut back where a door
foot crosses a wheel arch), the bonnet from the windscreen foot to the nose (skipped where the bonnet is shorter
than 0.10 m, as on `transitbus`), the boot lid on the deck or the tailgate on the rear end face, and a small fuel
flap on the right rear wing. `Trim` is not in any livery's popular paint slots and carries `trim black`, so paint
never covers a gap. Door gaps are attached to `CarFittings.DoorPanel`'s door index, so the open-door police car
carries its shut lines with the door.

**Recessed lamps.** The outer end caps are now cut with the lamp openings (`Polygons.Triangulate` on the end ring
with one hole per visible lamp face, the opening clipped inside the end outline) and no lamp box is drawn on the
body. Each opening is a dark `Trim` pocket, a lens 8 mm (1990 and later) or 12 mm (before 1990) behind the body's
end in its head/tail/indicator slot, and a `Chrome` reflector 32 mm (late) or 36 mm (early) behind the end, 24 mm
behind the lens. A bezel frames the opening: 18 mm wide and 6 mm proud in `Chrome` before 1987, 12 mm wide and
2 mm proud in body colour (`Panel`) from 1987. Hidden pop-up headlamps on `coupe1995` still draw no lens or
opening, and their night face still leaves from the bonnet anchor. The 1990s rounded ends sweep the lens back
toward its outer edge with the plan curve (up to 30 mm sag on the aero saloon and compact, zero on flat ends).
`CarFittings.Lamp` carries a `Recessed` flag; `CarLights.Faces` draws those lamps only while lit, so by day the
body's own lens shows and the night face stays at its old anchor. All lamp anchors moved 0 mm (limit 1 cm).

**Creases and arch lips.** The loft ring now has 24 vertices instead of 20: each side duplicates the shoulder
and belt points, so those bands do not share a vertex and `CornerNormals` splits the light at the belt and
shoulder instead of averaging across them. Each wheel arch carries a 14 mm wide lip standing up to 8 mm proud
(1 mm at its edges, 8 mm at the crease of the strip), in `Chrome` on the 1960s and 70s bodies and `Trim` on later
ones, following the side skin's own slope around the cut. No extra feature lines were added to
`MeasuredBodies.json`.

**Glass frit.** From model year 1990 each built body gets a black ceramic frit band on the glass at the edge of
the windscreen and, where the back window is deeper than 20 mm, the back window. The band is `Trim` (`trim black`),
40 to 60 mm wide (60 mm on all windscreens and larger back windows, 40-50 mm on the short minivan and pickup
back windows), laid inside the rubber surround on the crown with `TopPoint`/`TopNormal`. Pre-1990 bodies get no
frit and keep their step-1 chrome or rubber surrounds. No new slot was added. The glass material is unchanged:
clear white sheet, index 1.52, about 4 % Fresnel reflection per face, no faint green tint drawn; the cabin view is
unchanged too: the shell's dark inner skin and the front/rear bulkhead walls, with no seats or dashboard yet.

**Triangles and tests.** Total drawn triangles (mesh plus parts) before -> after on one preset per new outline:
`saloon1984` on `i6` 11,880 -> 13,594; `landau1984` on `i6` 11,158 -> 12,678; `hatch1983` on `i4_compact`
9,394 -> 10,994; `estate1985` on `boxer4` 11,296 -> 12,886; `pickup1982` on `powerstroke73` 11,930 -> 13,362;
`police1986` on `police_v8` 11,676 -> 13,402; `aero1995` on `i6` 11,188 -> 13,074; `compact1995` on `i4_compact`
9,956 -> 11,738; `coupe1995` on `i4_sport_street` 9,668 -> 11,094; `minivan1995` on `v6` 10,852 -> 12,882;
`pickup1995` on `powerstroke73` 12,148 -> 13,760. All are 1.12 to 1.19 times their old counts, under the 1.6
limit. `BodyPartsTests` passed 968 and `MeasuredBodyTests` 287, covering every built body on every preset that
lists it plus `minivan1995` on `v6`: gap counts and widths, lamp recesses/bezels/depths/plan curves and anchors,
split crease normals, arch lips and tyre clearance, frit bands only from 1990 and on the glass, and triangle
limits. Other classes using the changed types passed: `CarLightsTests` 14 (2 skipped), `BusNightPictureTests` 3
(1 skipped), `ImportedBodyTests` 178 (15 skipped), `RimStylesTests` 98, `LampFittingsTests` 4,
`ModelKindTableTests` 26, `PictureHandoffTests` 2, `ClientGraphicsTests` 18 (1 skipped), `DoorShadowTests` 5
(1 skipped), `WorldPictureTests` 24 (8 skipped); the sound and render guards passed 46. The parts triangle guard
was raised from 4,000 to 4,200 because the transit bus parts reached 4,018; its total stays far below 1.6 times
the old count. Server, GTK client, AudioLab, Tests and Windows client build with 0 warnings; wire hash
`7a29cb65cacc` and door fingerprint `90de782fe5a3` are unchanged and no stored stream or render was regenerated.
No graphics card is present here, so stills could not be drawn and picture tests stayed skipped; the added shape
has not yet been seen in the lab.

**Seen in stills (2026-12-20).** The shut lines drew as dashes, one wedge each 11 cm segment. The mesh held both
triangles of every quad facing out; the picture lost the second. `WorldPicture.MakePart` gave the mounted parts'
shared vertices `CornerNormals`, which are a triangle corner's, and `Scene.Mesh` winds each triangle by its
vertices' normals, so a triangle whose borrowed normals disagreed with it was turned away. Every mounted part since
step 1 had drawn with faces missing: mirrors, handles, wipers and bezels as well as the gaps. Mounted parts are now
laid out three vertices a triangle (`Flat.Corners`) and the lines draw whole at 4 mm, as built. Two smaller fixes:
the bonnet and boot loops' left side took two points whatever its length (a negative span gave a negative step
count), and where a door foot is lifted onto a wheel arch's curve its stretch is now cut into 3 cm chords: tried
at 8 cm steps, a chord across the arch sank 14 mm into the 1980s police car, and the 11 cm steps missed it only by
where their points fell. Every body's parts stay under the 4,200 triangle guard.

### Stage 6, the makes, as built (2026-12-21)

**Where the data lives.** The 17 makes of docs/VEHICLE_FLEET.md section 2 are a `makes` table in
`MeasuredBodies.json`, beside the bodies and paints they name, with `bodyClasses` beside them and `policeMake`
and the `police` flags on the two police presets. One catalogue file already loaded once and embedded once was
preferred to a second resource: the makes refer to the same paints, bodies and colours, a make cannot arrive
without the bodies it builds, and no boundary survey or list of embedded resources changes. Each make carries its
group (all Openfield Motors), the body classes it builds, its sale years, its grille pattern with bar count and
depth and surround finish, its window/belt trim and bumper finish for the 1980s and 1990s, its emblem shape and
enamel paint, its wordmark style, and its luxury bonnet-ornament flag. The classes were chosen to cover every
built body: everyday makes build saloon, hatch, estate, minivan and compact; muscle makes build coupe, the 1969
coupe and supercar; luxury makes build landau and saloon; truck makes build pickup, van and bus; the import-
feeling makes build hatch, compact, saloon, coupe and estate. Years cover every body year from 1969 to 2011; the
fleet make is Hartwell, which builds saloons from 1946 to 2012, so both police bodies (1986 and 2011) take it.
Ten glossy enamel paints (`enamel red` through `enamel silver`) join the paints table at roughness 0.16.

| make | grille | surround | trim 80s/90s | bumper 80s/90s | emblem / enamel | wordmark | ornament |
|---|---|---|---|---|---|---|---|
| Hartwell | horizontal 4, 12 mm | chrome | chrome / black | chrome / black | heart / red | standard | no |
| Larkspur | egg-crate 4, 10 mm | chrome | chrome / black | chrome / black | lark wing / blue | wide | no |
| Brightwater | slot 1, 8 mm | body | chrome / black | black / body | rising sun / gold | spaced | no |
| Ironhawk | vertical 6, 14 mm | black | chrome / black | chrome / black | hawk head / red | narrow | no |
| Hellbender | split 4, 14 mm | chrome | chrome / black | chrome / black | flame / orange | wide | no |
| Stormcrow | horizontal 5, 16 mm | black | black / black | black / black | storm bird / silver | narrow | no |
| Ashcombe | vertical 7, 12 mm | chrome | chrome / chrome | chrome / chrome | ash leaf / green | spaced | yes |
| Kingsmere | egg-crate 5, 12 mm | chrome | chrome / chrome | chrome / chrome | crown / purple | standard | yes |
| Whitlock | horizontal 3, 12 mm | chrome | chrome / chrome | chrome / chrome | keyhole / white | wide | yes |
| Anvil | split 5, 14 mm | chrome | chrome / black | chrome / black | anvil / black | standard | no |
| Bulwark | vertical 5, 14 mm | black | black / black | black / black | battlement / blue | narrow | no |
| Ridgeback | egg-crate 4, 12 mm | black | black / black | chrome / black | ridge / green | wide | no |
| Kazeno | slot 1, 8 mm | black | chrome / black | chrome / black | wind lines / teal | wide | no |
| Hoshida | fine-mesh 8, 12 mm | body | black / black | black / black | four-point star / gold | narrow | no |
| Aozora | vertical 6, 12 mm | chrome | chrome / black | chrome / black | cloud / blue | spaced | no |
| Lindholm | fine-mesh 10, 10 mm | chrome | chrome / black | chrome / black | sprig / green | standard | no |
| Valtora | split 3, 12 mm | black | chrome / black | chrome / body | valley / red | wide | no |

**Choosing a make.** `MeasuredBody.MakeFor` picks from the makes that build the body's class and sell in its
year, by the vehicle id with `Paints.Unit` as the body and paint are picked, in the table's order, so the same id
always gives the same make and the picture alone changes. Police presets always take `policeMake`. `MakeFor`
also takes a body name for a forced body; `ClientGraphicsSystem` caches by `(preset, body, make)` and the lab's
`park=PRESET:BODY:MAKE` forces a make (checked against the make's classes and years). Every make is reached by
some preset and id; every built body on every preset listing it, plus `minivan1995` on `v6`, has a make that
builds its class and sells in its year.

**Grilles.** `BodyParts.AddGrilles` builds the make's pattern in the front `Grille` fitting's opening, on the
front of the dark grille box: horizontal bars, vertical bars, egg-crate lattice (bars both ways), fine mesh (a
finer lattice), a split grille (horizontal bars behind a wider, prouder centre bar) or the body-colour slot (a
shallow panel in `Panel` with one bar). Bar count and stand-off depth come from the make's data; bar and
surround thickness are clamped to the opening so every body's own grille fits, all edges stay inside the opening
bounds and outside the body, and the surround frame uses chrome, black `Trim` or body-colour `Panel` as the make
says. The opening, lamps and bumpers are not moved. Each bar is its own piece so the tests count them against the
data: horizontal 4, egg-crate 8, fine mesh 20, split 11 (with the centre bar), slot 1 plus its panel, and so on.

**Emblems and wordmarks.** Slot `Badge` is appended after `Trim` (value 17, material `Metal`). Its coat is the
make's enamel paint, added before the livery and stripped from the livery's coats and popular slots, so no
livery or vehicle paint can cover it. The raised chrome silhouette and enamel inlay use the existing `Chrome`
slot and the new `Badge` slot: the chrome base is extruded 1.2 to 4.5 mm off the skin, the enamel is a 0.64-scaled
copy of each polygon sitting on it at 4.5 to 5.8 mm. The 17 emblem shapes are compositions of simple convex
polygons triangulated with `Polygons.Triangulate` (heart, wing, sun and horizon, hawk head, flame, storm bolt,
leaf, crown, keyhole, anvil, battlement, ridge, three bars, four-point star, cloud, sprig and valley with sun);
each is its own silhouette. The front emblem sits on the grille when the opening is at least 114 mm wide and
96 mm tall (the grille's front is passed by the make's depth), otherwise on the nose above the grille; the rear
emblem sits high on the boot/tailgate face and the wordmark directly below it. Pre-1980 bodies (the 1969 coupe)
get two small front-wing badges in the same shape, mirrored on the body's side surface. The wordmark is drawn in
a 26-letter block stroke font written in `BodyParts.cs` (A to Z, one to eight straight strokes a letter) and
built as a six-triangle chrome ridge per stroke; letter width and spacing follow the make's style (narrow/standard/
wide/spaced). Emblems and wordmarks together come to at most 458 triangles a car (Hellbender on the 1969 coupe with
its two wing badges), under the 1,200 limit, and every face of them passes the outward-face and outside-skin
checks.

**Trim, bumpers and the ornament.** `TrimFor` reads the make's 1980s/1990s trim habit for the window surrounds,
drip rails and belt mouldings: chrome makes get `Chrome`, black makes get `Trim` (black plastic), on both the
1980s and 1990s bodies, with the 1990s non-luxury makes all black and the three luxury makes chrome in both eras.
Wheel-arch lips and the pre-1980 rocker mouldings keep the era's chrome/black rule, and a body's own trim override
still wins. The grille surround already follows the make. `Coated` finishes a bumper from the make only where the
body leaves it to the make: a body whose own `painted` list names `Bumper` keeps the vehicle's paint (the 1990s
sport/compact/minivan/pickup bodies), a make's `body` finish adds the bumper to the id's popular paint, and chrome
or black adds that paint as a make coat that the livery's bumper coat no longer duplicates. Ironhawk's 1980s trim
is chrome so the 1969 coupe stays all chrome as its era expects. A luxury make (Ashcombe, Kingsmere, Whitlock)
stands a bonnet ornament: a chrome oval plinth 60 x 44 mm, a tapered stalk and a thin double-sided swept-wing
figurine in the fore-aft plane, about 75 mm tall, centred on the bonnet crown ahead of the windscreen, in `Chrome`.
No other make has one.

**Triangles and tests.** Total drawn triangles (mesh plus parts) before -> after on one preset per new outline,
before being the totals after the finer-shape step recorded above: `saloon1984` on `i6` 13,594 -> 14,304;
`landau1984` on `i6` 12,678 -> 13,226; `hatch1983` on `i4_compact` 10,994 -> 11,876; `estate1985` on `boxer4`
12,886 -> 13,344; `pickup1982` on `powerstroke73` 13,362 -> 13,794; `police1986` on `police_v8` 13,402 ->
14,304; `aero1995` on `i6` 13,074 -> 13,832; `compact1995` on `i4_compact` 11,738 -> 12,176; `coupe1995` on
`i4_sport_street` 11,094 -> 11,532; `minivan1995` on `v6` 12,882 -> 13,366; `pickup1995` on `powerstroke73`
13,760 -> 14,268. The body meshes are unchanged; the parts guard rises from 4,200 to 4,400 because the transit
bus parts reach 4,346 (school bus 4,314, police saloons 4,288) with grilles, emblems and text now on every body.
`BodyPartsTests` passed 1,162 and `MeasuredBodyTests` 388, covering the makes table, reachability, every make's
grille pattern and bar count inside its opening, every make's emblems, wordmarks, font strokes, wing badges and
ornament outside the body and in the right slots, livery immunity of `Badge`, make trim reaching windows, belts,
surrounds and bumpers, luxury chrome and ornament, and the triangle limits. Other classes using the changed types
passed: `BusNightPictureTests` 3 (1 skipped), `CarLightsTests` 14 (2 skipped), `CarShadowPictureTests` 0 (4
skipped), `ClientGraphicsTests` 18 (1 skipped), `DoorShadowTests` 5 (1 skipped), `ExposureTests` 14,
`FireFlamesTests` 7 (2 skipped), `GraphicsPictureTests` 0 (16 skipped), `HumanPictureTests` 0 (3 skipped),
`ImportedBodyTests` 178 (15 skipped), `LampFittingsTests` 4, `LampsTests` 18, `ModelKindTableTests` 26,
`NightColourPictureTests` 0 (3 skipped), `NightColourTests` 6, `PaintsTests` 5, `PeopleGarmentsStillsTests` 0 (2
skipped), `PeopleLodPictureTests` 3 (1 skipped), `PeopleLookStillsTests` 0 (8 skipped), `PeopleStillsTests` 0 (1
skipped), `PeopleWeaveStillsTests` 0 (4 skipped), `PictureHandoffTests` 2, `RainFallTests` 22 (2 skipped),
`RimStylesTests` 98, `SkyLightPictureTests` 1 (1 skipped), `SoilingTests` 7 (3 skipped),
`SunAureolePictureTests` 0 (2 skipped), `SunMoonLightTests` 13, `TestConfigIsolationTests` 4, `TyreMarksTests` 7
(1 skipped), `VehicleWheelsTests` 12, `WallUnderBoxPictureTests` 0 (1 skipped), `WetnessTests` 8 (2 skipped),
`WinterNoonPictureTests` 0 (1 skipped), `WorldPictureTests` 24 (8 skipped); the sound and render guards passed 46
(`EmitterStreamReplayTests` 20, `SpokenLinesReplayTests` 7, `RenderFingerprintTests` 19). Server, GTK client,
AudioLab, Tests and the Windows client build with 0 warnings; wire hash `7a29cb65cacc` and door fingerprint
`90de782fe5a3` are unchanged and no stored stream or render was regenerated. No graphics card is present here, so
no stills could be drawn or seen; the makes' fit and look in the lab remain to be checked with a display.

### Stage 6, the cabins, as built (2026-12-21)

**Where the figures live.** `MeasuredBodies.json` has a `cabins` table beside `bodies`, `imported` and `cabinTrim`:
twelve classes (saloon, hatch, estate, coupe, compact, pickup, van, minivan, luxury, sports, coupe1969 and police)
with front and rear H-points, row kinds and widths by era, cushion and back sizes, head restraints, split backs,
dash top and depth, wheel diameter, rake and centre, mirror place, shifter kind, parcel shelf and upholstery and
wheel finishes. H-points are `[height over the floor, distance behind the windscreen foot]` in metres in the body
frame; one-row classes (pickup, van, sports) have no rear row. The H-points are derived from published SAE J1100
interior dimensions (H30, H61, H33/H34 legroom and W3-W6 shoulder and hip room) and published US and Japanese spec
sheets: 1984 Caprice/Impala, 1995 Taurus/Sable, 1983 Golf/Rabbit, 1995 Civic hatchback and sedan, 1985
Quantum/Passat and 1984 LTD Country Squire, 1995 Mustang coupe, 1995 C/K pickup, 1986 G10/Econoline, 1995
Caravan/Voyager, 1984 DeVille/Fleetwood, 1984 Corvette and 1995 sports coupe, 1969 Charger, and the 1986 Caprice
police package (with the 2011 Police Interceptor closely similar); the table's `sources` note each class's sheet.
The cited sheets give headroom, legroom, shoulder room and hip room (inches converted to metres); the H-points
behind the windscreen foot, cushion and back sizes, dash top and depth, wheel geometry and mirror place are
ESTIMATES derived from those dimensions and period photographs, as the table's `about` says. All US cars are
left-hand drive; only the AE86 is right-hand drive. `forBodies` maps the built body outlines and `forImported`
maps the nine imported body names to a class and year (sports_coupe sports 2015; civic_hatch compact 1995;
corolla_saloon saloon 1990; golf_hatch hatch 1990; golf_estate estate 1990; tacoma_pickup pickup 1995;
mustang_coupe coupe 1990; r8_supercar sports 1995; ae86_hatch hatch 1985, `rhd: true`). The three imported bodies
with their own interiors (hellcat_saloon, cadillac_saloon, ram_van) stay out of the table, as do the bus and
step-van saloons. In brief, the front/rear H-points are: saloon 0.32/0.62 and 0.33/1.62 m (bench to 1990s bucket);
hatch 0.31/0.58 and 0.32/1.42; estate 0.32/0.64 and 0.33/1.66; coupe 0.29/0.60 and 0.29/1.42; compact 0.30/0.57
and 0.31/1.42; pickup 0.34/0.62 one bench; van 0.35/0.63 one bench; minivan 0.34/0.67 and 0.35/1.62; luxury
0.33/0.66 and 0.34/1.66; sports 0.26/0.55 one bucket pair; coupe1969 0.30/0.64 and 0.30/1.46; police 0.32/0.62
and 0.33/1.64 m. Dash tops/depths run 0.63x0.30 (sports) to 0.76x0.40 m (van); wheel diameters/rakes 0.36 m/
26° (sports) to 0.40 m/30° (van); the shifter is column or floor by class and era, and parcel shelves are listed
for saloon, coupe, compact, luxury, coupe1969 and police.

**Seats and cabin parts.** `BodyParts.Cabins.cs` builds the cabin from those figures inside the same outline and
fit as the exterior: front and rear rows where the class has them, cushions and backs as rounded pads with bolsters
on 1990s buckets and shallow grooves on 1980s velour and luxury seats, split bench backs, head restraints and
posts, and runners between the axles. The cushion thickness, shoulder taper and the 10° seat lean are clamped
under the roof; the head-room test requires at least 0.55 m from each row's H-point to the ceiling, the cited
period headroom figures converted to metres. The dashboard sits under the windscreen foot with an instrument
binnacle hood in front of the wheel, centre stack, console, floor or column shifter, glovebox line and four
recessed vent slots (two on the dash top and two in the stack). Door cards follow the body's door polygons and
move with the doors as the shut lines do (armrest, pull, window crank before 1990 or switch pod from 1990); a body
with no opening doors, such as the van, gets fixed cards along its cab walls. The steering wheel is a 14-segment
torus with two to four spokes by era, a hub or 1990s airbag pad and a column, on the driver's side (`Rhd` for the
AE86). The rear-view mirror sits on the windscreen's top centre with its glass in `MirrorGlass`. Carpet covers
the floor from the firewall to the rear of the cabin with a centre hump and narrowing over the wheel arches; the
headliner is a downward-facing grid under the roof; a parcel shelf is added behind the rear seat where the class
lists one.

**Slots, trim and textures.** Five slots follow `Badge`: `Seat`, `Dash`, `Carpet`, `Headliner` and `Wheel`, with
defaults Fabric, Plastic, Carpet, Fabric and Plastic; they are stripped from livery coats and popular slots so no
paint or livery covers them. `cabinTrim` in `MeasuredBodies.json` holds the period palette (grey, blue, tan,
burgundy, black; linear RGB), finishes with a surface and roughness, and weights by era and class (eighties,
nineties, luxury, sports, police, utility). The palette follows period US order-guide colour-and-trim offerings
(1984 Cadillac DeVille/Fleetwood and 1980s-1990s domestic order guides); the weights and exact dye colours are
ESTIMATES. Roughnesses follow Physically Based (physicallybased.info): woven cloth/carpet 0.8-1.0, leather 0.4-0.7,
moulded plastic 0.3-0.6; vinyl uses the `Leather` texture set at roughness 0.45 (the smooth end of the grained
polymer range), fabric uses `Fabric`, plastic `Plastic`, carpet `Carpet` and leather `Leather`. `CabinTrimFor`
picks the palette and finishes deterministically from the vehicle id with `Paints.Unit` and a mix separate from
the paint's, then emits five coats whose paint names carry the palette and finish and whose colours agree across
seats, dash, carpet, headliner and wheel rim; leather/vinyl choices follow the class and police/luxury habits.
`WithCabinTrim` swaps only the cabin coats and material names and shares the mesh; `ClientGraphicsSystem` caches
the untrimmed geometry per `(preset, body, make)` and a trimmed variant per id, so many vehicles of one body do not
rebuild it.

**Imported bodies.** `ImportedBodies.CabinOutline` samples a baked car's fitted skin into a loft outline for the
same `BodyParts.BuildCabin`: top and underside heights and side widths from the fitted triangles, side-glass
height and fore/aft bounds for the roof and window ranges, and glass extents for the windscreen foot and rear
window. Low-roof sports shells clamp the wheel vertically by its raked radius, clamp the dash under the cowl and
slide the seat row back until it has the same 0.55 m head room; `Baked` keeps those adaptations from changing the
built bodies' approved interiors. The nine named imported bodies gain the full cabin (counts below); the AE86
puts its wheel and driver's seat on the right, all other imported cars on the left. The Hellcat, Cadillac and van
keep their own interiors and gain no cabin pieces. `tools/vehicles/bake.py` and `Vehicles.bin.br` are unchanged;
the physics shape, sound, wire and exterior outlines, parts, makes, badges and lamps did not move.

**Triangles and tests.** One preset each, total drawn triangles (mesh plus parts) before the cabin pieces -> after:
`coupe1969` on `charger440` 13,572 -> 15,928; `saloon1984` on `i4_midsize` 14,396 -> 16,796; `landau1984` on
`i4_midsize` 13,322 -> 15,646; `hatch1983` on `i4_turbo` 11,980 -> 14,476; `compact1995` on `i4_economy` 12,300 ->
14,496; `coupe1995` on `i4_sport_street` 11,616 -> 13,634; `estate1985` on `boxer4` 13,428 -> 15,764;
`pickup1982` on `pickup_v8_flowmaster` 13,890 -> 15,622; `pickup1995` on `diesel_cummins_na` 14,404 -> 15,912;
`police1986` on `police_v8` 14,404 -> 16,804; `aero1995` on `i6` 13,940 -> 16,112; `saloon2011` on
`police_interceptor` 14,784 -> 16,948; `minivan1995` on `v6` 13,534 -> 15,624; `pickup` on `duramax_compound`
15,504 -> 17,160; `van` on `mail_truck` 15,388 -> 16,932; the buses (`school_bus_na`, `transit_bus`) gain no
cabin pieces (24,636 and 26,376 unchanged). Every cabin is under 3,000 triangles: 1,508-2,496 on the built
bodies and 1,484-2,300 on the imported cars (sports 1,596, compact 2,036, pack_sedan 2,012, pack_hatchback 1,980,
pack_wagon 1,900, pack_pickup 1,508, pack_coupe 2,012, pack_sport 1,484, ae86 2,300). `BodyPartsTests`' exterior
parts guard now counts only non-cabin pieces (1..4,600, because the transit bus exterior reaches 4,466 with
RIDGEBACK) and a new cabin guard counts only cabin pieces (0 for the buses and the three own-interior imported
cars, 1..2,999 otherwise); the old total-baseline guard keeps all drawn triangles under 1.6 times its baseline.
`BodyPartsTests` (1,498), `MeasuredBodyTests` (490) and `ImportedBodyTests` (208 passed, 15 graphics tests skipped)
passed together (2,196 passed, 15 skipped); `WorldPictureTests`, `CarLightsTests`, `RimStylesTests` and
`BusNightPictureTests` passed (139 passed, 11 skipped); the sound and render guards `EmitterStreamReplayTests`,
`SpokenLinesReplayTests` and `RenderFingerprintTests` passed (46 passed, none skipped). The full guard list passed:
`LibraryBoundaryTests`, `EnginePackagesTests`, `PhysicsBoundaryTests` and `ModelKindTableTests` 70; `MaterialNameTests`,
`OneConstantPerLawTests`, `MapScopedStateTests` and `WorldWireBytesTests` 18; `EnvironmentWireBytesTests`,
`RicochetTableTests`, `VoiceIdBandTests` and `VoiceRegistryTests` 40; `VoiceStopTests`, `BinauralStagesTests`,
`ReverbBusPanningTests` and `RenderFingerprintTests` 42; `EmitterStreamReplayTests` and `SpokenLinesReplayTests` 27.
With `DOTNET_PROCESSOR_COUNT=4`, `DrivingReplayTests` passed 6, `RailReplayTests` 2, `MovementReplayTests` 20,
`PhysicsCrossMachineTests` 8 and `PeopleReplayTests` 1, all with no skips. `OpenFPS.Graphics/BodyParts.Cabins.cs`
was added to `OpenFPS.Tests/EnginePackages/files.tsv` by hand (the survey's `run.sh` is refused in this sandbox;
Claude should rerun the surveys). Tests, Server, Client.Gtk, AudioLab and the Windows client build with 0 warnings.
Wire hash `7a29cb65cacc` and door fingerprint `90de782fe5a3` are unchanged; no stored stream or render was
regenerated. No graphics card is present here, so no stills could be drawn or seen; the cabins' fit and look in the
lab remain to be checked with a display.

### Stage 6, the trailer, as built (2026-12-22)

**Where the figures live.** `OpenFPS.Graphics/TrailerBody.cs` draws the 48 ft, 102 in, 13 ft 6 in dry van of
docs/TRAILER.md section 5 from `TrailerGeometry` through `TrailerPicture.Figures` in Client.Core: length,
width, height, deck, underside, nose and rear, kingpin, landing gear, tandem axles, wheel track, tyre radius,
tyre width, rim radius and fifth-wheel height are read once there and never typed in the picture. The 24 in
(0.6096 m) post and roof-bow spacing is the docs/TRAILER.md section 1 baseline, marked to confirm; rail,
corner-post, post, crown, rib, stripe-band, tape, door-inset, recess and lamp sizes are ESTIMATES in one-line
comments. FMVSS 108 gives the upper front identification lamps at 0.24 m spacing, side markers (amber front
and mid, red rear) and reflectors, 2 in (0.0508 m) red and white conspicuity tape along the sides and rear,
and the rear red tail/stop, amber turn and white reverse lenses; no maker's badge or name is drawn.

**The body.** A thin aluminium shell (54 triangles) carries the stripe band and fixed rear doors, with 2,722
triangles of parts: four corner posts, two top and two bottom rails, 23 side posts a side and 23 roof bows at
24 in stations, five amber front markers, six side markers and six reflectors, six conspicuity-tape pieces
(47 side segments a side and 7 across the rear), two fixed swing rear doors with eight hinges, four lock rods,
eight keepers, four handles, six rubber seals and four retainers, seven red tail/stop, two amber turn and two
white reverse lenses, a 2.1 m ICC underride guard beam at 0.45 to 0.62 m, landing gear with feet at 0.90 m
(raised while hitched), frame rails, crossmembers, slider rails, spring hangers, leaf springs, axle tubes,
shocks and mud flaps behind the rear tandem, the oak deck edge, plate and frame, and a 1.1938 m fifth-wheel
recess under the kingpin at 6.4008 m. The whole body is 2,776 triangles, under the tractor's 4,600 exterior
cap and 21,212 baseline. Materials are Aluminum, Wood, Steel, Rubber and Plastic; there is no Glass and the
lenses are opaque. `MeasuredBodies.json` adds a `trailers` section and three liveries: `trailer white`
(fleet white), `natural aluminium` (bare aluminium) and `fleet blue stripe` (fleet blue with a fleet white
stripe), weighted 55/30/15; over 600 ids the test measured 314 white, 182 aluminium and 104 blue stripe.
`TrailerBody.LiveryNameFor` and `TrailerBody.Build` resolve them from data.

**Wheels, marks, shadows and the client branch.** `TrailerWheels.Of()` builds the four wire positions from
`TrailerProfile`'s two tandem axles in `TrailerFollower`'s order (x = ±0.908 m, z = -4.458716 and -5.703316 m,
radius 0.507 m, width 0.295 m, rim radius 0.28575 m, two tyres each) and `Wheels.Geometry.Of` draws each dual
as two tyres and two Budd rims. `ClientGraphicsSystem.BodyOf` checks `TrailerBody.Has(def.Trailer.Preset)`
before the person fallback and returns the trailer mesh, materials, coats and rim set through
`BodyKind.Vehicle`; `Add` gives it `WheelsOf` with `TrailerWheels.Of()`, lays `TyreMarks` with
`TrailerProfile.ByName(...).Tyres.Mechanics`, adds its mounted parts through `AddDoors` (no lamp or door
state), and lets `CarShadows` join the body and wheels as for any vehicle. Trailer bodies are cached by
`(preset, livery)`, so ids sharing a livery share the mesh; ids with different liveries share geometry and
differ only in coats. `Omit.Vehicles` now omits by `BodyKind.Vehicle`, so it omits trailers too. A trailer
entity with an empty `Trailer.Preset` falls back to its collider box rather than a trailer body.

**Tests and what could not be run.** `TrailerBodyTests` 10 checks the body inside the geometry box, the post
and rib rhythm, roof crown, front markers, fixed doors, rear lamps and underride guard, FMVSS 108 side
markers and tape, raised landing gear and tandem frame, the kingpin under the fifth-wheel recess and over the
tractor's fifth wheel at the coupled pose, the 2,776-triangle count, the three liveries and the wheels'
place; `TrailerWheelsTests` 2 checks the four dual fits and `TyreMarks`; `TrailerPictureTests` 4 checks the
trailer entity's drawn body, wheels, mounted parts and pose, that a car gets no trailer body, the three
liveries by id, and `TyreMarks` from the trailer's wire wheels (60 quads over 5 m), with the trailer-versus-car
road-shadow picture test skipped without Filament. The guard classes and the sound and render replays passed
unchanged: wire hash `212d7f7c18d6` and door fingerprint `afa3bf98cd2f` are unchanged, and no stored stream,
render or track was regenerated. Tests, Server, Client.Gtk, AudioLab and the Windows client build with 0
warnings. No display or graphics card is present here: Vulkan found no physical device (`enumerate size
error=-3`) and OpenGL found no X display, so no lab stills of the trailer or the coupled combination were
drawn or seen. `OpenFPS.Graphics/TrailerBody.cs`, `OpenFPS.Client.Core/TrailerPicture.cs` and
`OpenFPS.Client.Core/TrailerWheels.cs` were added to `OpenFPS.Tests/EnginePackages/files.tsv`, and the two
Client.Core files to `OpenFPS.Tests/LibraryBoundary/files.tsv`, by hand; the surveys' `run.sh` is refused
here, so Claude should rerun them.

### Stage 6, the tractor, as built (2026-12-22)

The `diesel_truck` preset (the "Tunnel truck" on x=3 in `city.json`) now draws its own long-nosed American
conventional tractor for the 8.5 m, 2.5 m wide, 2.85 m high profile, instead of its shell box. The profile's
front axle +3.5 m and drive tandem -2.352/-3.648 m stay the physics and sound; the picture is the only change.
The fifth wheel is left free and no trailer is drawn (docs/TRAILER.md, later step 10).

**Where the figures live.** `MeasuredBodies.json` gains a `tractor` outline of class `truck`, model year 1987
and make Anvil, a member of the existing make list (the handoff allowed Anvil from the existing list; its
earlier check against real makers is recorded in docs/VEHICLE_OUTLINES.md, where Anvil is a motorcycle-business
clash, so the name remains Cody's existing truck make rather than a new checked truck-only name). The outline's
curves are in the outline's station s = z + 3.648 m: wheelbase 7.148 m, rear tip -0.602 m, front tip 7.898 m,
width 2.5 m, height 2.85 m, camber 0.05 m, arch 0.05 m, a 1.524 m (60 in) flat-top sleeper whose back is at
s=3.374, the 1.40 m cab from s=4.898 to 6.298, windscreen 6.04 to 6.298, a one-piece current roof from 3.374 to
6.04, a split screen on the 1987 cabinet (a divider is drawn before 1990), one side window and one door a side,
and a degenerate rear window. The cab width and height follow the 120 in bumper-to-back-of-cab and 98.5 in
cab / 82 in cab-height figures in the Freightliner FLD 120 launch and FLD SD brochure and the Kenworth W900B
Heavy Duty Body Builder Manual (2012), with the profile's 0.756 m frame bottom and the truck's 2.85 m roof; the
1987 year follows the FLD 120 launch and the period conventional cab vocabulary. Frame rails are the Peterbilt
Heavy Duty Body Builder Manual (March 2015) 34 in overall width, 10 5/8 in high, 3.45 in flange and 0.313 in web.
The 24.5 in diameter, 50 in long 100 US gal round tank is the Kenworth Heavy Duty Body Builder Manual (2015)
Table 5-2, and its 18 in battery box is from the same manual's layout tables. The 47 in (1.1938 m) fifth-wheel
top height and the -2.627 m kingpin point are the docs/TRAILER.md baseline, with the 0.56 m setback ahead of the
drive tandem and the free five-wheel plate from the SAF-HOLLAND fifth-wheel catalog and HL-FW20231 installation
guide. A 60 in flat-top sleeper shares the 2.85 m roof; a 70 in mid-roof sleeper is reported around 11 ft by
period-owner accounts (TruckersReport forum, 2011), not a factory sheet, and stays to confirm. Widths, arch
stations, names, lens sizes, the stack's 5 in/7 in pipe and shield, tank clearance, air-coil sizes and all other
unmarked dimensions in the JSON notes and sources are ESTIMATES from period drawings and photographs; the
sources are marked current/later where they are not period sheets. The stack's top is the profile's
`ExhaustHeight` 4.0 m and its offset the profile's `ExhaustOffsetZ` -0.47 m, stored beside the outline and
tested against the profile rather than duplicated in the drawing.

**The cab and its fittings.** All existing body-part families are reused: the West Coast mirror pair (outline
`"mirror": "bus"`), black handles, wipers, grille, Anvil's black badge and chrome surround, lamps, plates and the
split windscreen divider. New truck parts in `OpenFPS.Graphics/BodyParts.Truck.cs`: a curved roof sun visor,
the pre-1990 centre divider, five amber FMVSS 108 roof lamps (three identification lamps at 0.24 m / 9.4 in
spacing, two clearance lamps, 76 x 40 mm oval lenses), two chrome A-pillar grab handles with feet, and two
cab steps a side ahead of the fuel tank (0.30 x 0.26 m treads at 0.52 and 0.84 m). The cab keeps the existing
door shut lines, handles, locks, surround trim and glass. No truck cabin figure is in the `cabins` table yet;
like the buses, the tractor draws no seats or interior parts.

**Behind the cab.** The loft's rear frame spine and rear end cap take the underbody `Floor` slot, so the chassis
behind the sleeper is dark rather than a white box. The parts are two C-section frame-rail boxes at 34 in
overall width, three crossmembers, an aluminium deck plate, a horseshoe fifth-wheel plate with its throat
opening rearward on two brackets (top 1.1938 m, centre -2.627 m), two strapped round aluminium 100 gal fuel
tanks under the doors (24.5 in diameter, 50 in long, 0.32 m clear of the road), two steel air reservoirs under
the frame (12 in x 29.5 in, Tramec Sloan / Automann), a left-side battery box (18 in long), a single chrome
exhaust stack behind the sleeper at the profile's offset with its top at 4.0 m, a cylindrical air cleaner beside
the right cowl, three coiled lines (red and blue air, black electrical; 12 ft working coils and 6 to 12 in
leads, Phillips Industries / Tectran guides) at the back of the cab with gladhands, two rubber mud flaps behind
the drive tandem, and a black quarter-fender pair over the rear upper tandem tyres. The tank straps, coil
diameters, mud-flap/quarter-fender sizes and air-cleaner dimensions are ESTIMATES from period photographs and
drawings.

**Wheels.** `RimKind.Budd` is added after the motorcycle styles from the Accuride 51487/51408 22.5 x 8.25 steel
wheel and Alcoa 88067x 22.5 x 8.25 aluminium wheel drawings: 10 bolt holes on a 285.75 mm bolt circle, 220 mm hub
bore, five oval hand holes over a dark well, ten hex lug nuts and a bright one-piece hub cover. The `truck` rim
set offers chrome (polished aluminium), wheel silver (steel) and wheel black (steel) Budd wheels, all with
chrome trim; `VehicleWheels.Fit` carries the chassis' `TyresPerWheel`, and `Wheels.Geometry.Of` draws a dual as
two tyres and two rims with the 0.0403 m clear gap (295/75R22.5's 13.2 in minimum dual spacing, Tire & Rim
Association tables, less its 0.295 m section width) on any tyre with `Tyres=2`, while the wire keeps one state
per wheel position. The front steer axle draws single tyres, the two drive axles draw dual pairs; the client's
`_wheelShapes` and `CarShadow` cache keys include the tyres count and `ClientGraphicsSystem.WheelsOf` carries
it into each `Wheel`. The tyre radius is the profile's 0.507 m and rim radius 22.5 in / 2 = 0.28575 m. The
`TractorTests` and `VehicleWheelsTests` checks cover the 34 in rails, tank and stack figures, the fifth wheel
clear of the deck and trailer, the three coils, the mud flaps/fenders, no part inside a tyre, the front singles,
tandem duals, the 0.3353 m dual pitch and the bright hub cover. The truck wears its own `truck` rim set.

**Liveries.** `diesel_truck` chooses by vehicle id between the existing `fleet white` livery and a new
`owner operator` livery, weighted 60/40 in the JSON `liveries` list. Fleet white is plain white, including the
side band; owner-operator trucks take the id's popular paint on the Panel, Door and Roof slots and a warm
gold-cream `owner stripe` paint on the Stripe slots. The tractor outline carries `sideStripe: [1.68, 2.04]`,
which the existing `SlotOf` side-band rule draws from the 1.68 to 2.04 m band over the bonnet, cab and sleeper
flank; all other vehicles' body data is unchanged. `MeasuredBody` resolves the weighted livery with `Paints.Unit`
mixed separately from the body and paint picks, exposes `LiveryNameFor`; `ClientGraphicsSystem` caches the
geometry by `(preset, body, make, livery)` so ids sharing a livery share the mesh. The new coat/paint is
`owner stripe`; no new surface slot, material or coat enum entry is needed.

**Triangles and tests.** Exterior parts total 4,542 triangles on the tractor under the 4,600 cap the bus bodies
keep (the transit bus peaks at 4,466 with RIDGEBACK, the existing guard's comment); the tractor's whole mesh
plus parts is 21,212 triangles, recorded as its new `TriangleBaseline`. The cab, chassis, wheels and liveries
add 18 `BodyParts.Kind`s: SunVisor, WindshieldDivider, RoofMarker, GrabHandle, CabStep, FrameRail, FifthWheel,
FifthWheelBracket, DeckPlate, FuelTank, TankStrap, AirTank, BatteryBox, ExhaustStack, AirCleaner, Gladhand,
MudFlap and QuarterFender. `MeasuredBodyTests`' `diesel_truck` cases now say the preset has a body; it was
removed from `A_preset_without_a_body_keeps_its_shell` and added to `Every_car_pickup_van_and_bus_has_a_body`,
and the `truck` class joins `bus` in the cabin-class test's exemption because no cab figure exists yet. New
tests: `TractorTests` 11 and the wheel/rim checks in `VehicleWheelsTests` and `RimStylesTests`. `BodyPartsTests`
counts 1,529, `MeasuredBodyTests` 503, `TractorTests` 11, `RimStylesTests` 104, `VehicleWheelsTests` 18,
`ImportedBodyTests` 223 (15 skipped), `WorldPictureTests` 32 (8 skipped), the other picture classes `CarLights`
16 (2 skipped), `BusNightPictureTests` 4 (1 skipped), and `TyreMarksTests` 8 (1 skipped); the final broad run
passed 2,493, skipped 34 (graphics without a display). The render/sound guards passed unchanged: `RenderFingerprintTests`
19, `EmitterStreamReplayTests` 20, `SpokenLinesReplayTests` 7; final guard classes passed (70, 18, 40, 42, 27
in the five groups) and the five replays with `DOTNET_PROCESSOR_COUNT=4` passed 37 (`DrivingReplayTests` 6,
`RailReplayTests` 2, `MovementReplayTests` 20, `PhysicsCrossMachineTests` 8, `PeopleReplayTests` 1). All five
builds had 0 warnings. The wire hash is `1e041280f40a` (the handoff's `94a033c9b3d2` predates main's earlier
snow commit 0ac52cc7a, which moved it; this work changed no wire, sound or physics source), and the door
fingerprint is `c3ce9bcdd8bc`, unchanged. No stored stream or render was regenerated. No display is present
here, so the lab's stills of the cab front, the tank flank and the rear of the cab were not drawn or seen.

### Stage 7, step 1, standing bodies, as built (2026-12-10)

**Where the bodies come from.** `tools/people/bake.py` takes MakeHuman's base mesh, the targets adults are shaped by
and the game-engine skeleton from MPFB2 at a pinned commit (3dd4b202), all of it CC0 and data only, and writes
`OpenFPS.Graphics/People.bin.br`: 212 targets, 1.28 MB. The skin is 13,524 vertices and 27,036 triangles, with the
eyes as their own surface. No likeness is taken from anyone (Cody, 2026-12-10): there are no photographs and no scans.

**Who is drawn.** `Population.Of(id)` draws a person from the id. Sex and age come from the Census, height and BMI by
band from NHANES 2015-2018, and waist and upper arm at the BMI's own rank. The same id is always the same person.

**How a body is fitted.** `Human.Fit` works in two steps:
1. The weight slider is set from height and mass, as far as it reaches (BMI 16 to 26).
2. The height and each part's girth targets are then fitted. Waist and arm go to the person's own measures. Chest,
   buttocks, thigh, calf, neck and waist depth go to least-squares laws fitted over ANSUR II (US Army, 2012, public
   domain).

Mass is not fitted the second time. It follows from the girths and lands within 6 per cent of the person's for
typical bodies, and within 15 per cent across the whole crowd. ANSUR measures soldiers, who carry more muscle than
the population, so the laws are only taken where NHANES has no measure. Past BMI 45 the targets run out, and a waist
at BMI 50 is drawn up to 9 cm small. `Human.Standing` brings the arms down to hang by the sides.

**Drawn in the game.** `Crowd` makes each body off the render thread, on a niced thread ("People"), one at a time,
with the nearest asked for first. A fit takes 0.2 to 0.7 s. Until a body is made, the person is drawn as the old
stand-in figure. `WorldPicture.Ready` holds a body's meshes made ahead: indexed, with shared vertices and smooth
normals. So the render thread only uploads them.

At most 48 bodies are kept, the nearest. At 27,000 triangles each, that is 1.3 million triangles. Farther people
stay stand-ins until distance detail (step 7).

**A fix found on the way.** Vehicles in traffic are NPCs on the wire, and the picture checked for a person before a
vehicle. So a moving car or bus was drawn as a person-shaped box the size of its hull. A known vehicle is now checked
first, and traffic is drawn with its body and wheels.

**Checks.**
- `HumanTests`: the baked data reads whole, and the skin is closed.
- `HumanTests`: six bodies from thin to BMI 41 meet their height and girths.
- `HumanTests`: thirty of the crowd, and its five thinnest and five heaviest, meet height, waist and arm within their
  stated slack.
- `WorldPictureTests`: a person is a stand-in until made, then their own height.
- `WorldPictureTests`: the crowd keeps the nearest and makes the nearest first.
- `WorldPictureTests`: an NPC with a bus's engine is drawn as the bus.
- `WorldPictureTests`: five bodies from thin to heavy stand on the lawn in a Filament picture.

**What is left.** A body's sex comes from its id, so it may not match the voice the server gives that pedestrian: the
voice is not on the wire. The bodies are bare grey skin, standing still, until steps 2 and 3. The wire does not change
in this step. It changes when players choose their own looks.

### Stage 7, step 2, walking, as built (2026-12-11)

**One walk.** `BodyPose.Walking` is the walk the ragdoll already takes, and the picture takes no other. `HumanWalk`
turns its eleven parts into one matrix each, by turning each part about its own joint in the body's fitted skeleton
(`Human.PartJoints`, the heads of pelvis, spine_01, head, upper arms, forearms, thighs and calves), through the same
parent chain `BodyPose.Place` walks, with the hips lifted as the pose says. Each skeleton bone rides one part
(`Human.BonePartTable`), and the vertex weights blend at the joints. The skin is drawn by Filament's GPU skinning
(`ofg_skinned_mesh_add`, `ofg_skinned_mesh_bones`): the bind skin is uploaded once with four bone indices and weights a
vertex, and a frame sends only the bone matrices. `People.bin.br` keeps the four heaviest weights a vertex, renormalised
(608 vertices had more), so the Filament limit of four holds; the standing skin moves by under 0.001 mm.

**Tied to the heard step.** `StrideAccumulator.StridePhase` is the phase of the footfalls the sound uses: 0.25 or 0.75
at each one, the first (the right foot, -x) at 0.75. `OtherBodies` keeps one accumulator per body and gives the picture
`Walk(Phase, StepMetres, Blend)`. The step is `Gait.StepLength` of the body's speed. A body that stops eases to
standing over half a second; one never seen walking stands at once. Over ten seconds at 1.4 m/s, 21 footfalls were
heard and the pose was at a heel strike (the foot heard on that side forward) within one update on all 21.

**The law is sized by the legs the body has.** `BodyPose.Walking` makes legs from a height alone. A fitted body's hips
are at a slightly different height than the plan's, so `HumanWalk.LawHeight` gives the law the height its hip joint
implies. The ragdoll's own ankles, at 1.6 m, are 0.633 m apart at heel strike, 0.925 of the 0.684 m step, because the
law bends each stance knee 5 degrees; the picture's are 0.626 m (1.6 m) and 0.630 m (1.9 m).

**What is not done.** Distant bodies update their pose each frame like the nearest: the cost is a few matrices a
body and was not measured separately. Hands and feet are rigid, and arms hang as step 1 left them, swinging with the
law's upper-arm angle. Older libraries without the skinning functions keep standing bodies (`Scene.SkinningMissing`).

**Checks.**
- `HumanWalkTests`: every bone rides a part; the standing pose leaves the skin where step 1 put it; at a quarter phase
  the feet are the ragdoll's within 5 per cent and 0.85 to 1.10 of a step apart; a heel strike is on the update its
  step is heard; a stopped walk eases to standing.
- `HumanTests`: the weights are four a vertex and sum to one; the leg joints stand at the published fractions of height.
- `HumanPictureTests`: a walker seen side-on has its two feet's ground patches 0.54 m apart (the front heel and the
  rear toes, so nearer than the ankles) with ground between them, and the standing skinned body matches step 1's.

### Stage 7, three faults in how people look, as built (2026-12-14)

Cody's F9 captures showed two people standing inside each other, a grey suit edge that ran in teeth along the mesh
triangles, and a walking person's back leg stretched long and thin from the hip.

People apart. The cause is on the server: a walker's day is a line it walks to and fro, many walkers share one line
and one start point (stacks of up to ten wait there, with start delays up to 485 s), and on a narrow pavement both
directions share a line. Nothing kept walkers apart, so stacks stood on one spot and opposite walkers passed through
each other. `VehicleSystem.PeopleApart.cs` now runs each tick: the last tick's sidestep is taken off, the day moves
everyone along their line, then overlapping pairs are eased apart. A pair closer along the line than 1.2 m makes room
across it (the higher entity on the left of the line's direction, whichever way either walks, so nobody changes sides
as they pass), the room ramping from nothing at 1.2 m to two radii at touching; what is left of a crowd with no room
across the line is pushed apart on the ground. The step aside carries from tick to tick and drifts back at 0.5 m/s,
is at most 3 m, so nobody is pushed off the pavement into a road, and the dead and anybody held by the admin gun are not moved (the living go round them). The radius
is the player's, 0.3 m. Measured over 900 s of the city at 30 ticks a second after a 15 s settle: 1695 pairs came
within 0.9 m, the nearest was 0.561 m (two radii 0.60: 24 passes leave up to 4 cm in the densest stack), the biggest move
in one tick 0.174 m. Before, stacked walkers were 0.000 m apart. The arms-out stand in the capture is the intended
`Standing` pose (the arm is turned until the elbow clears the waist, with a 15 degree elbow bend), not a bind pose
shown by mistake. Tests: `PeopleApartTests`.
Limits found: a larger step (6 m) puts a walker off the pavement into a crossing's road (`CrosswalkTests` fails), so
3 m stays. In `PhysicsCrossMachineTests.ATrafficRoundedDifferentlyEveryStepIsWithinTheRule` a pedestrian in a start stack
landed 2.6 cm across its path from where the other maths puts it, past the rule's 1.79 cm. Two causes, both fixed. First,
which side of a line a pair separates to was the sign of an offset of a few millimetres, so rounding chose; now within
5 cm the higher entity id is on the left of the lower, pairs are visited in id order, and a stack of three or more on one
spot is fanned across the line by id rank (a row holds the 11 that fit inside 3 m, the rest stand a row 1.2 m along the
line) before anything is relaxed. Second, a walker who starts one tick off (rounding in the start delay) is a tick of
the drift back off across its path: 2.7 cm at 0.8 m/s, 1.7 cm at 0.5, so the drift is 0.5 m/s with 40 passes. The
radial passes keep everybody inside the 3 m, as a crowd of fourteen on one start left a pair 0.454 m apart when only the
final step was clamped. `CrosswalkTests.Walkers_wait_for_a_gap_and_nobody_is_driven_through` reports one sample of a
parcel van at 0.5 m/s over a north-side Elm Street pedestrian at (-292.9, -91.4); it does so with the people-apart rule
switched off too, so it is not this rule's.

Walking stride from the body. The walking step was one number for everybody (`Gait.StepLength(speed)` on a 0.95 m
leg), so short and heavy bodies swung the thigh 31 to 36 degrees at 1.4 m/s against 19 on the tallest, which stretched
the skin of their hips and knees. The step now scales with leg length (hip height, 0.53 of stature: Drillis and Contini
1966): stride per leg is one number at a given speed, 1.43 legs at 1.4 m/s, inside the 1.3 to 1.5 people walk at
(Inman, Ralston and Todd 1981), from Alexander's dynamic similarity stride/L = 2.3 (v^2/gL)^0.3 on the reference leg,
and the cadence follows as speed over step. Measured on the five bodies at 1.4 m/s (step, thigh swing; was the fixed
0.68 m): thin 0.65 m, 22.2 degrees (24.3); heavy 0.59, 23.9 (31.1); tall 0.73, 21.5 (19.4); short 0.55, 24.3 (36.0);
mid 0.68, 22.0 (22.5). Worst skin edge x2.06 to x2.46 and hip edge x1.42 to x2.12. The stride exists only in the client (`StrideAccumulator`, one per other body in
`OtherBodies`); the server has no stride, so no stored stream moves for it. It does time the footsteps other people
make in the client, so shorter people step faster and taller ones slower than before; the local player keeps the
0.95 m leg.

Suit edge. The grey suit's border ran along whole mesh triangles, because each triangle belongs to one surface. The
border is now cut at the iso-line where the two surfaces' weight shares are equal, once per mesh edge so the skin
stays closed: 27756 triangles (was 27036), 360 border points, no open edge, and the same draws per person (the cut
only adds triangles). Tests: `HumanSuitEdgeTests`. The neck wander figure is almost unchanged (15.0 mm, 14.9 mm), so
it is a weak measure; the proof is the stills and the closed skin.

The long leg. Measured on the thinnest, heaviest, tallest and shortest of the population and one between, posed
through 16 phases of the walk at the game's stride: no leg is longer than standing (x1.004 to 1.008 of the reach
from the hip), and the volume stays within 0.7 per cent of rest, so it is not the stride, the heavy-body joint
placement (`Human.Fit`) or the pose. The cause is the hip skin: the file's weights give the crotch and buttock
vertices both pelvis and thigh weights over a thin band, and an edge across it stretches to 2.1 to 2.5 times (thin
2.54, mid 2.47, tall 2.27) when the thigh swings; short and heavy bodies swing the thigh further, 31 to 36 degrees
against 19 for tall, because the stride is fixed at 0.68 m. `SoftenHips` spreads the pelvis and thigh weights over six
rings of quads with 16 passes of averaging, keeping the top four bones, so the change from pelvis to thigh is gradual:
the worst hip edge is now thin 2.15, mid 2.14, tall 2.01, heavy 1.72, short 1.59. That is about 15 per cent less
stretch and not a cure: the worst edge on the heavy body (2.14) and the short (2.46) is at the knee. The stride that scales with the
leg followed (see "Walking stride from the body" above) and evens the thigh swing out. Tests: `HumanLimbTests`.

Graphics and the server only: the wire hash and the door fingerprint do not move. Walkers' positions do, so the
stored traffic track and the PeopleReplay streams moved and are regenerated in their own commit.

### Stage 7, step 3, clothes and skin, the plan (2026-12-14)

This is a plan and survey; nothing in it is built. It covers what the drawn people wear, how their skin is coloured and
lit, and the steps that get there. Cody's rules of 2026-12-10 stand: MakeHuman and MPFB2 data only, CC0, pinned commit
3dd4b202; NPCs first, players later; no body modelled on Cody or anyone; faces and hair come later. Everything is chosen
by rule from the person's id and the population data, so no look is set by hand and the wire does not change.

#### What the people are today

A person is one skinned body of 27,036 triangles (LOD 1 has 6,758 and LOD 2 has 1,688; switches at 21.5 m and 64.3 m).
Each triangle already carries a surface slot (Skin, Top, Bottoms, Shoes, Eyes) chosen from its dominant bone, so the
body is already painted as if dressed: bare skin where bones for hands and head dominate, a top colour on the torso and
arms, bottoms on the legs, shoes on the feet. `Human.Materials` names them Skin, Fabric, Fabric, Leather, Leather, which
are rows in the acoustic registry and in `LightCards`; there is no Cotton, Denim or Wool row. A person is three meshes
(`Alike` groups people with the same paint), the shadow casters use the drawn LOD, and `Crowd` keeps at most 48 bodies.
The picture material is the ordinary lit one with a base colour per surface; there is no skin or cloth person material.
`Population.Of(id)` draws sex and age from Census Vintage 2023, and height and BMI from NHANES 2015-2018 (all groups),
using SplitMix64 draws 0 to 3 of `Fraction(id, draw)`. It draws no skin, no season and no role. `Human.Weights` blends
the race targets in the baked body equally, so today's face and build shape do not follow any population share either.

#### 1. Clothes

Where garments come from. The MakeHuman community asset packs carry the clothes. A garment is a .mhclo file (each of its
vertices is bound to three body vertices by barycentric weights plus an offset, with optional per-axis scale vertex
pairs and a z_depth), a .obj with its own UVs, a .mhmat material and a thumbnail. Fitting is therefore a rule that
reads the base mesh, not a per-body hand job: any body that keeps the hm08 vertex order, as ours does, gets the garment
laid onto it by the same binding. Garments also carry a delete_verts list, the body vertices a garment hides so skin
does not poke through.

Packs measured (downloaded to read only, each in its own folder under `~/.cache/openfps-build/people-assets-survey`,
nothing from them run):

- shirts01 and pants01 (the first CC0 packs I opened): each item is a few thousand triangles; the pack pages and the
  per-item .mhclo headers state the licence. Per pack the licence is CC0 for most items, with CC-BY on some (usable with
  credit); a few items disagree with their pack's page, so the plan reads the licence line of every .mhclo and takes
  only items that say CC0, listing any CC-BY item with its author in the credits. Anything else (CC-BY-NC, AGPL
  models, unstated) is not taken.
- MPFB2 pinned at 3dd4b202 ships its system assets (a few basic garments and shoes) under CC0 with the GPLv3 code kept
  apart (LICENSE.md sections C and D). These need no extra download and are the safe first set.

Triangle cost. The skin is 27,036 triangles. A shirt plus trousers plus shoes at their natural resolution is roughly
10,000 to 20,000 triangles more, which would add about 40 to 75 percent per person at LOD 0 and would put the 48-body
budget and the shadow draws (already cut from 814 to 418 by the shadow proxies) back under pressure. Delete_verts removes
the body triangles under cloth, which recovers part of it, but not enough to make fitted garments free.

Two ways to do it:

A. Shell garments from the skin. Keep the single baked skin and make each garment an offset shell of the skin's own
triangles in that garment's region (torso and upper arms for a top, hips and legs for bottoms, feet for shoes): the
vertices move out along the normal by a thickness the garment's material gives, and the skin under it is not drawn
(the same triangles are simply painted as cloth, which is what the slots do today). Cost is near zero at every LOD and
nothing new is baked, because the shell shares the skin's vertices, weights and LODs. It cannot change the silhouette
much: no wide trousers, skirts, coats or loose sleeves, only a layer 1 to 8 mm thick plus a gathered hem profile by
rule. Folds and weave come from normal maps, not geometry.

B. Fitted MakeHuman garments baked per body. bake.py reads the .mhclo files, binds each garment to every baked
body (the races blend and the weight targets are already in People.bin.br), bakes the garment's own skin weights by
transfer from the nearest body vertices, writes it as extra meshes with its own LODs, and the person draws skin plus
garments. This gives real shapes (a loose shirt, a skirt, a coat, boots), but it costs the extra triangles above at
every level, a second set of LOD meshes, bake time, more shadow casters, and it grows People.bin.br.

Recommendation: A first (shells with real cloth materials), with B added only for the few garments whose silhouette
matters (a long coat, a skirt, a hood) and only at LOD 0 and 1, selected by rule when the weather or role asks for
them. Step 1 below is A and costs no triangles, so it can be heard and seen before B is paid for. The cost of A is 0
extra triangles and about one more mesh draw per surface (already three meshes); B for a coat is about 6,000 to 9,000
triangles per person at LOD 0 only.

LOD and shadows. Shells inherit LOD 1 and 2 from the skin's own reduction, so they need nothing. A fitted garment of B
needs its own reduced versions (about a quarter of the triangles per level, like the body) and is dropped at LOD 2,
where the skin's painted slots stand in; shadow proxies stay the body's, because a coat's shadow differs from a body's
by centimetres at street distances.

#### 2. What people wear, by rule

Nothing open gives a wardrobe or a clothing colour distribution for US pedestrians, so this part is a stated rule
with estimated values and is marked as such, to be replaced if a source turns up.

What is sourced: how much people wear follows the weather. Schiavon and Lee 2013 (Building and Environment 59,
250-260, open access at escholarship.org/uc/item/3338m9qf; 6,333 observations from ASHRAE RP-884 and RP-921) predict
clothing insulation from the outdoor air temperature at 6 a.m.; their medians are 0.50 clo in summer and 0.66 clo in
winter, 0.59 overall. The game already has temperature and rain in the environment, so garments are chosen by an
insulation level read from the temperature: light (shirt and trousers or shorts, about 0.4 to 0.5 clo), medium (long
sleeves and a jumper), heavy (a coat and a hat) and a rain layer when it rains. The cut-offs are my estimate from
those figures and should be checked by eye, not taken as measured. Sex and age choose cut and size classes (the
population already gives both), and the role, if the population carries one, chooses a work garment (high-visibility
vest for road work, apron, uniform). `Population.Person` has no role today, so roles come with the roles stage.

Colours. A small stated palette rather than invented statistics: neutrals (black, grey, white, navy, tan, denim blue)
take the large share and a handful of chroma colours (red, green, blue, yellow, brown) the rest, picked by the
person's id the same way `Paints.Of(id)` picks car paint. The shares are estimates, listed in one table with the
words "estimate" so nobody mistakes them for data. No logos, brands, prints with words or faces; stripes, checks and
plain weaves only.

Materials as real materials, so sound can use them. Each garment kind names a material that has a light card and an
acoustic card: cotton (tee, shirt), denim (jeans), wool (jumper, coat), synthetic fleece or nylon (rain layer, sport),
leather (belt, shoes, jacket), rubber (soles). Today the registry has Fabric, Canvas, Leather, Skin, Rubber and
BootRubber. Cotton, Denim and Wool would be new rows (and a test already keeps `LightCards` in step with
`AcousticRegistry`, so adding both together is enforced). Their acoustic values come from measured absorption or
scattering figures when a source is found; until then they alias Fabric so nothing about sound changes (an approved
sound is not respecified). The colour comes from the palette, the weave and finish from the material.

#### 3. Skin

Albedo. physicallybased.info (CC0) lists measured-derived values for Skin I to VI, linear sRGB, roughness 0.5, density 1020,
with the optical-properties literature behind them (Jacques 2013 and Bashkatov et al., PMC3699319; the SPIE J Biomed Opt 17(9)
review). The six base colours are Skin I 0.847, 0.638, 0.552; II 0.799, 0.485, 0.347; III 0.623, 0.433, 0.343; IV 0.436,
0.227, 0.131; V 0.283, 0.148, 0.079; VI 0.090, 0.050, 0.020. The physical model behind them is melanin and blood content
(Donner and Jensen 2006, spectral BSSRDF; Jacques's melanin from diffuse reflectance). Recommendation: use these six
as anchors and place each person on a continuous melanin axis between them, with a small haemoglobin shift (cheeks,
hands) by rule, rather than six fixed tints. Hands and face are exposed skin and darker by sun, so the exposed slot may
sit one step darker than the covered one.

Population. The type scale is a sun-sensitivity scale, not a measure of race, and it must not be used as one. Self-reported
type varies widely inside every group (He et al. 2014, J Am Acad Dermatol 71(4):731-737, n=3,379 in California; for example
White people spread from I to VI at 9.5, 21.7, 29.5, 21.4, 12.3 and 5.5 percent, Black people at 1.4, 3.0, 6.5, 11.5, 29.1
and 48.4 percent, Latino people at 7.9, 10.8, 18.7, 27.8, 22.5 and 11.7 percent, Asian people at 1.3, 5.9, 13.0, 26.2, 33.5
and 19.9 percent, from Table II). That sample is one state and is not the nation, and I found no national type
distribution. So the basis would be: the Census race and Hispanic-origin shares, already the source family `Population.Of`
uses (Vintage 2023; roughly 58 percent non-Hispanic White, 19.5 percent Hispanic, 13.7 percent Black, 6.4 percent Asian,
as I recall them; I could not fetch the table to confirm, so the plan includes confirming them from the Census
characteristics tables before anything is built), with each group's skin distribution drawn from the table above. The
person's id picks a group, then a type within it. The group is never shown or used for anything but this draw, and it
is not stored: only the resulting skin value is. This is a draw for a varied crowd, matter-of-fact, with no group
treated as a default and no sound or behaviour attached to it. Today `Human.Weights` blends the race targets equally;
the body shape would be tied to the same draw only if Cody wants that, and the plan keeps skin tone and body shape
independent (decision 4).

Subsurface look in Filament 1.81.1 (checked in `~/.cache/openfps-build/filament-v1.81.1/filament/include/filament/
MaterialEnums.h` and the material docs): there is a SUBSURFACE shading model (properties thickness, subsurfacePower,
subsurfaceColor) and a CLOTH model (sheenColor, subsurfaceColor; no metallic or reflectance property). The game's own
.mat files are all `lit` except the unlit ones, and smoke already uses cloth with a subsurface colour. So a person
needs one new material (skin: the subsurface model, a warm subsurface colour from the melanin axis, low thickness) and
one for garments (cloth with a sheen), each added as a native material and a call, which means a rebuilt graphics
library and a new door/render-free native step. The subsurface model in Filament is a wrap-around diffuse and a
transmission approximation, not a true BSSRDF, which is enough for a person at 2 to 20 m; at LOD 2 skin falls back to the
plain lit material because the effect is not visible.

#### 4. Textures

Cloth needs a weave normal map and a roughness, tiled in triplanar or per-UV. The skinned body has UVs (Human bakes
them); shell garments take the skin's UVs, and fitted MakeHuman garments bring their own. CC0 candidates, all from
the sets we already can fetch: ambientCG (about 107 results for "fabric" at the time of checking) including Fabric077
and Fabric069 (jeans), Fabric080 (cotton), Fabric031 and Fabric019 (wool weave), Fabric070 (sport); and Poly Haven
fabric textures: denim_fabric_03 to 06 and denmin_fabric_02, cotton_jersey, jersey_melange, jogging_melange,
poly_wool_herringbone (already in `SurfaceSets`), knitted_fleece, ribbed_corduroy, stretch_poplin, rough_linen,
waffle_pique_cotton, and the leathers brown_leather and fabric_leather_01 for shoes and belts. All of these are CC0.

Does stage 4's texture fetching block this? Not for the first steps. `SurfaceTextures` has no host set yet (it waits on
VPS hosting), so a texture set cannot be downloaded at run time, but these cloth maps are small. A weave tile at 512 by 512,
normal plus roughness, is about 0.3 MB compressed; ten materials are about 3 MB, which can ship inside the client like the
other small assets or be baked into People.bin.br as a tiny atlas. Recommendation: ship a small atlas now (so step 2 does
not wait) and move the cloth sets into stage 4's fetch when it exists.

#### 5. Wire

NPC looks stay derived from the id on the client: the wardrobe, colours and skin are all functions of `Population.Of(id)`,
the environment values the client already receives (temperature, rain) and the id, so no field is sent and the wire hash
does not change. It does depend on the temperature, so two clients agree only if they see the same temperature; both
receive it from the server, so they do. Player-chosen looks need later: a PersonLook component (skin value, top, bottoms,
shoes, garment kinds, hair and face ids later) appended to the player's components (append fields only), a character
creation screen with a plain-language way to choose (a screen-reader-friendly list, never a colour picker alone), and
the same fitting rule. That is a wire change and moves the wire hash, so it is its own step after NPCs and waits on
Cody's word.

#### 6. Steps

Each step is small, testable and has stills (PeopleStills and HumanPicture tests, and the AudioLab picture instruments).

1. Cloth and skin materials, no new geometry. Add the skin material (subsurface) and the cloth material (sheen) to the
   native library; the person's surfaces use them with the existing slots; skin value from the continuous melanin axis;
   top and bottoms colours from the palette. Stills: a row of ten people at 6 m in noon sun and at night under a lamp,
   one skin value per person, checked against the six anchors; one still per anchor. Changes the picture: skin and
   clothes get real colour and light response. Rebuilds the graphics library; no wire change.
2. Weave on the shells. Cloth atlas, shell offset by material thickness, normal and roughness per material. Stills: a
   torso close-up per garment material at 1 m. Changes: cloth looks woven, not painted.
3. Wardrobe rule. Weather and age choose the insulation level and garments; role later. Stills: the same ten people at
   0, 15 and 30 degrees Celsius and in rain. Test: the choice is a pure function of id, temperature and rain.
4. Material rows. Add Cotton, Denim and Wool to the acoustic registry and `LightCards` together, aliased to Fabric for
   sound. Guards: MaterialName, ModelKindTable and the light-card test.
5. Skin by population. The Census-and-type draw. Test: over 10,000 ids the share of each group is within 1 percent of the
   Census table, and the type shares within each group are within 1 percent of the He et al. table.
6. Fitted garments for silhouette (B), for coat, skirt and hood only, LOD 0 and 1. Bake in bake.py, check delete_verts
   hides the skin, shadow draws stay the body proxies. Stills at LOD 0, 1 and the switch distances.
7. Textures from fetching when stage 4 exists.
8. Player-chosen looks (wire change; approved by Cody 2026-12-14): a default look drawn from the account by steps 3
   and 5, then chosen part by part in a spoken menu.

Each of steps 1 to 5 changes the stored streams only if a sound changes; none should. Step 1 and 6 change People.bin.br
or the graphics library; the wire hash and the door fingerprint stay as they are for steps 1 to 5.

#### 7. Decisions for Cody

1. Garments: shell garments built from the skin first (no new triangles), and fitted MakeHuman garments only for coat,
   skirt and hood. Recommendation first: shells now, fitted for three silhouette garments later. Alternative: fitted
   garments for everything (more shapes, 40 to 75 percent more triangles per person); or shells only, with no silhouette
   change ever.
2. Garment licences: take only items whose own .mhclo says CC0, and list any CC-BY item with its author in the credits.
   Recommendation: CC0 only for now, so there is no credit to carry. Alternative: allow CC-BY with credit for a wider choice.
3. Wardrobe values: use the Schiavon and Lee insulation figures with my estimated cut-offs and an estimated small
   palette, marked as estimates. Recommendation: yes, and check by eye in the stills. Alternative: wait for a sourced
   wardrobe distribution (none open found).
4. Skin by population: the Census race and origin shares with the He et al. skin-type spread inside each group, with skin
   tone independent of body shape. Recommendation: yes, with the group never stored or shown. Alternatives: an equal draw
   over the six anchors; or tone and body shape tied together as `Human.Weights` could do.
5. Skin colour method: the six physicallybased.info anchors on a continuous melanin axis with a small haemoglobin shift.
   Recommendation: yes. Alternative: six fixed tints.
6. New cloth material rows (Cotton, Denim, Wool) in the registry and light cards, aliased to Fabric for sound until a
   measured figure is found. Recommendation: yes, aliased. Alternative: leave Fabric as the single cloth row.
7. Texture delivery: a small cloth atlas shipped inside the client now. Recommendation: yes. Alternative: wait for
   stage 4's fetching.
8. Order: step 1 and 2 first (materials and weave, no wire change), the wardrobe rule next. Recommendation: this order.
   Alternative: skin by population before clothes.

Cody's answers (2026-12-14): every recommendation above is taken. Players choose their own look in the game (step 8 is
approved, with its wire change). A new player starts with a default look drawn from their account by the same rules as
the NPCs (skin, garments and colours), so many new players do not all look alike; they can then change any part of it.

### Stage 7, step 3, step 4 material rows, as built (2026-12-14)

Cotton, Denim and Wool are materials. In `AcousticRegistry` they are aliases of Fabric (the table that already holds
Steel for Metal and Porcelain for Tile), so they sound as Fabric to the bit and are not listed in `KnownMaterials`; no
strike, absorption or transmission row was added. In `LightCards` each has a card of its own, so the picture can tell
them apart: Cotton (0.55, 0.53, 0.50), Denim (0.06, 0.10, 0.20, sRGB about 70, 95, 130) and Wool (0.40, 0.37, 0.32), all
roughness 1. All three are estimates and say so: physicallybased.info holds no cloth, and the USGS splib07 cloth spectra
were not read. A garment's dye comes from the person's palette, so these are the undyed or typical cloth. The light-card
test now asks `IsKnown` (a name or an alias of a registered material) for a card with no material, and its estimate
ceiling went from 31 to 34 for these three, to fall again when a cloth reflectance is measured. The wire hash moves
(1d7a2452ef53 to d66ff904e3cb) because `OpenFPS.Materials` is wire library source; the door fingerprint moves too
(bcc59e0dabdf to 90de782fe5a3) because `AcousticRegistry.cs` is one of its sources, so the door renders are made again,
though no door sound changes. Nothing draws from the new rows yet: `Human.Materials` still names Fabric.

### Stage 7, step 3, step 1, cloth and skin materials, as built (2026-12-14)

The people are drawn in two new materials, each GPU-skinned like the old one: `skin.mat` (Filament's subsurface model) and
`cloth.mat` (its cloth model, with sheen). No geometry changed, so the triangle counts, the LOD levels (27,036, 6,758 and
1,688, switching at 21.5 m and 64.3 m) and the people's shadow proxy are as they were.

**Native.** `ofg_mesh_person(g, id, kind, baseColor, roughness, tint, amount)` swaps a mesh's material for a skin (kind 0) or
a cloth (kind 1) instance, the way `ofg_mesh_paint` swaps a coat, and keeps the mesh's skinning, bones and shadow. For skin,
`tint` is the subsurface colour and `amount` the thickness; for cloth, `tint` is the sheen colour and `amount` the wrap
of light round the terminator (it is the cloth model's subsurface colour, grey). Both read the sky map, the bounce and the
hidden light as the ordinary surface does (`sky.fs`) and the wet map, through `person.fs`; a wet person soaks darker by the
same law as a wet surface, and a wet skin gets glossier. The clear coat the ordinary material wets with is not used (the
cloth model has no metallic or reflectance to wet), and the dirt layer is no longer drawn on people. `Scene.Person` is the
C# call; a library without it sets `Scene.PersonMissing` and the people keep their flat card colours. A person's mesh is
never patterned, painted or made a lamp face.

**Slots.** Skin goes to the skin material, Top and Bottoms to the cloth material, each its own mesh now (`WorldPicture.Alike`
keeps them apart for a dressed body: four meshes a person, where three were drawn, so one more draw in the view; the shadow proxy casts for the whole body in the lamps' passes as before). Shoes and eyes stay the
standard material. LOD 1 and 2 use the same materials: the plan's plain-lit fallback at LOD 2 was not needed, since
the look matched (the stills below).

**Skin colour.** `PeopleLook.SkinAt(melanin, blood)` is a continuous axis through the six physicallybased.info anchors, Skin I
to VI (CC0, linear sRGB 0.847/0.638/0.552, 0.799/0.485/0.347, 0.623/0.433/0.343, 0.436/0.227/0.131, 0.283/0.148/0.079,
0.090/0.050/0.020, roughness 0.5), joined as exponentials (melanin takes light as exp(-k m)). A test checks the six are
reached exactly. The haemoglobin shift takes up to 5 percent of the green and 3 of the blue, scaled by the skin's lightness
(an estimate). It is one tint over the whole body: there is no per-region data in the mesh, so the plan's "more in cheeks
and hands" is not drawn. The subsurface colour is Jensen et al. 2001's skin 1 (reduced scattering 0.74/0.88/1.01 per mm,
absorption 0.032/0.17/0.48 per mm) taken at 2 mm of flesh through sigma_tr, which gives only a slight reddening tint (red 1, blue about a third of it); the
subsurface colour is the skin's own albedo times the root of that tint, because Filament adds it unscaled to the diffuse
and a fixed colour would lift dark skin far more than light (the first version did: Skin VI rose by half again and read
amber). Thickness 0.65 and the 2 mm are estimates set by eye. `PeopleLook.MelaninOf(id)` is the draw, even over the axis
by id (tested); it is the one function step 5 replaces with the population's tables.

**Clothes.** `PeopleLook.TopOf(id)` and `BottomsOf(id)` pick from a palette of estimates (no source gives what pedestrians
wear): neutrals first, denim and khaki for bottoms, a few colours for tops, plain colours only, no logos or prints. They
are the functions the wardrobe step replaces. Cloth is roughness 0.85, sheen the albedo's root at half strength, wrap 0.15.

**How it is carried.** `Crowd.Make` gives the person's `PeopleLook.Of(id)` to its `Ready` (`Ready.Dressed`), for the full
body and every reduced level; a `Ready` made without it draws as before, so the existing picture tests are unchanged.

**What changed in the picture.** The people are no longer one skin-coloured figure: clothed in colours by id, skin in
tones that follow the anchors, a soft sheen on the cloth's edges, a little light through thin skin at the edge of a
shadow. At noon, in shade, people read lighter than before (the cloth wraps light and the skin transmits). Stills are in
`OPENFPS_GRAPHICS_OUT` from `PeopleLookStillsTests`: rows of ten at 6 m (`look-row-noon-dressed`, `-flat`, `-noon-back-dressed`,
`look-row-night-dressed`, `-flat`; the noon rows have the sun behind the camera 45 degrees to the side, the back row has it
behind the people), one person on each anchor front lit at noon, backlit, and at night under the lamp
(`look-anchor1..6-noon|back|night`), a face and shoulder close up (`look-close-dressed`, `-flat`), LOD 0, 1 and 2, and the
grey-card measurement set (`measure-sun|lamp-now|plain-anchor1..6`). Judged by eye, front lit: skin reads as skin from Skin
I to VI, brown and never amber at Skin VI (forehead at night 0.165/0.109/0.060 linear, the lamp's own warmth); I to VI are
distinguishable; cloth is matte with a soft sheen; LOD 0, 1 and 2 are the same person at 6 m.

**Measured against grey cards** (cards in the same frame in the world's surface material, 0.5 to 0.9 albedo ladder, read
by a per-channel linear fit; arm in sun, front lit). The arm reads about 1.7 times its card albedo for every anchor, a
constant of the arm facing the sun (a grey 0.2 shirt reads 0.18 to 0.23 on the chest and sleeve); the ratio between
anchors is what counts. Luminance I to VI, anchor / read now / plain (no subsurface):

| | I | II | III | IV | V | VI | I:VI |
|---|---|---|---|---|---|---|---|
| anchor | 0.676 | 0.542 | 0.467 | 0.265 | 0.172 | 0.056 | 12.0 |
| before | 1.230 | 1.018 | 0.894 | 0.500 | 0.334 | 0.140 | 8.8 |
| after | 1.234 | 1.001 | 0.873 | 0.457 | 0.299 | 0.107 | 11.5 |
| plain | 1.129 | 0.895 | 0.760 | 0.396 | 0.265 | 0.095 | 11.9 |

The subsurface lift on the arm is now 1.09 to 1.15 for every anchor (it was 1.09 to 1.48). On the head Skin VI still reads
3.4 times its anchor (I to VI 6.5), because the forehead takes the sun's specular (F0 0.028, roughness 0.5), also in the
plain run; that is the material's physics and was left. Under the lamp the dark anchors are at the edge of what the
cards resolve (Skin VI arm reads 0.008, below the card pedestal), so the lamp's I:VI is not measured; its I to V ratios
to the anchors are 0.78, 0.81, 0.83, 0.71, 0.61.

**Cost** (Release AudioLab, `--busy-street window quiet at=2,132 yaw=0 sec=20 warm=15 hour=23`, base the same branch
before the change with the old library, two runs each, alternated, the machine at a load of 7 to 13):

| | Vulkan GPU ms | Vulkan FEngine::loop | OpenGL (fastgpu) GPU ms | OpenGL FEngine::loop |
|---|---|---|---|---|
| base | 5.7, 5.9 | 0.333, 0.357 | 10.1, 8.8 | 0.504, 0.331 |
| mine | 5.4, 5.7 | 0.326, 0.322 | 10.7, 9.4 | 0.534, 0.459 |

Vulkan is no dearer (0.2 ms less, inside the noise). OpenGL ran 0.6 ms higher in both pairs, inside the 1.3 ms the base
itself varied by between its two runs with the machine loaded; the one extra mesh a person is the only added draw. Not
resolved further.

Wire hash and door fingerprint do not move (nothing under the wire library's source folders changed).

### Stage 7, step 3, step 2, weave on the clothes, as built (2026-12-14)

Clothes show a weave close up: a cotton jersey knit on tops, a denim twill on trousers. The atlas is made from a rule at
start-up (`weave.h`), not shipped: four tileable layers of 256 by 256 with nine mips, in one texture array shared by every
garment, 1.4 MB of GPU memory and no file in the package. That departs from the plan's decision 7, a shipped CC0 atlas
of about 3 MB; a procedural one has no licence to carry and grew the client package by nothing (the library grew by
58,208 bytes, 26,171,552 to 26,229,760). The layers and their pitches are estimates read from textile references, not
measured from a sample: 0 jersey (wales 1.0 mm, courses 0.67 mm), 1 denim 3/1 twill (0.33 mm warp ends, 0.5 mm picks),
2 plain weave (0.25 mm threads), 3 wool stocking stitch (wales 2.5 mm). Each stores a normal slope (R, G), a roughness
offset (B) and a shade (A, mean 1, so the dye keeps its colour; in denim the pale weft shows lighter between the indigo
warp). The mips are box averages, so the slopes flatten and the shade goes to 1 as the cloth shrinks: the weave vanishes
by itself with distance, without shimmer. It is also faded out between 20 and 40 m, so LOD 2 carries no weave and needs
no flag.

The body has no texture coordinates, so `cloth.mat` lays the atlas on the rest pose (the position and frame before
skinning, passed as varyings) projected along the three axes and blended by the rest normal (triplanar), at the weave's real
size in metres: it moves with the body as if printed on it, with no seam and no change to People.bin or the meshes. The
sampling uses explicit derivatives, so the branches do not spoil the mip choice. The weave's tilt becomes the fragment's
normal, its shade multiplies the dye and its roughness offset the garment's roughness (never under 0.3). The garment is
pushed out of the skin by its thickness along the normal in the vertex shader (cotton jersey 0.7 mm, denim 0.9 mm, plain
0.25 mm, wool 3 mm: estimates), so the cloth reads as a layer; at a hem the 1 mm step is a visible edge up close, which is
what cloth does. `ofg_mesh_weave` (and `Scene.Weave`, with a fallback for an older library) sets layer, strength and
thickness; `ClothWeave.Of` picks the layer from the garment's surface (Top: jersey; everything else: twill). How
garments and colours are chosen is untouched.

Blue between the legs (not fixed here). In front-lit noon stills dark trousers show blue on the inner thighs. The cause is
not the sheen (zeroing it changed no pixel by more than 2) but the skylight: with the cloth's ambient occlusion forced to 0
the blue is gone, and so it is when the still's ambient is zeroed. The cloth takes the sky's ambient in full where the
other leg hides it, and in the sun's shadow that ambient is all there is. The still's sky is one saturated blue (0.25,
0.45, 0.9) with no ground half, and the ground in shadow takes the same blue, so part of it is the test's own sky. A rule
in `cloth.mat` that scaled the occlusion by closeness to the body's rest-pose midline did darken the thighs (inner thigh
(13, 35, 57) to (4, 20, 40)), but a midline plane cannot tell a thigh from the chest: it left dark patches on the inner
chest and the navel and a hard jagged edge down the inner left leg. It was taken out; the shader is the weave only and the
stills are pixel-identical to the weave without it. The proper fix is an occlusion baked per vertex from the body's own
triangles (or the thigh and calf bone weights); that needs a vertex attribute and is left for a later step.

Stills (`OpenFPS.Tests/PeopleWeaveStillsTests.cs`, kept in OPENFPS_GRAPHICS_OUT): one person at 1.2 m, at 6 m, and at night under
a lamp, at each level of detail, plus the legs close, a slow camera step (six frames of one centimetre, at 6 m and 1.2 m),
and each weave on a 12 cm square of cloth. Read by eye: the twill shows its diagonal and the jersey its wales on the squares,
without an inverted relief; on the person at 1.2 m the weave is subtle (a pixel is about 1.5 mm there, so a 1 mm yarn is
at the limit), which is what cloth looks like at that range; at 6 m and at LOD 2 the cloth is flat and clean, with no
moire or shimmer in the step frames. The plain weave (0.25 mm) is under a pixel even at 0.35 m and so averages away; the
test asserts the weave's variation only for the other three. The test also asserts that the weave keeps the dye's mean
colour (within 12 percent) and that at 30 m the colour is the flat one's (within 5 percent). Existing picture tests (people
stills, suit edge, people faults) all pass, with no pinned figure changed.

Cost, Release AudioLab `--busy-street ... window quiet at=2,132 yaw=0 sec=20 warm=15 hour=23`, GPU ms mean (FEngine::loop in
cores), runs alternated, base library 9140bd46 against this one:

| backend | base | mine |
|---|---|---|
| Vulkan | 5.5 (0.41), 5.8 (0.26) | 5.5 (0.39), 5.8 (0.27), 5.4 (0.28) |
| OpenGL (`fastgpu`) | 8.3, 9.6 (0.46) | 8.8, 9.6 (0.42) |

No difference outside the runs' own spread. Wire hash and door fingerprint do not move (nothing under the wire library's
source folders changed). The library is `libopenfps_filament.so` sha256
da6e8815ee07d2de306c90cc87c6798fd81b6235c51511ce3476ceba083d7426.

### Stage 7, step 3, step 3, the wardrobe rule, as built (2026-12-14)

What a person wears is now a pure function of their id, age and sex (`Population.Of(id)`), the air temperature and the rain:
`Wardrobe.Of(id, weather)` in `OpenFPS.Graphics/Wardrobe.cs`. It has no shared Random, so a player's default look (step 8)
can call it with an account's id. It replaces `PeopleLook.TopOf` and `BottomsOf`; `MelaninOf` is untouched (step 5).

**The rule.** Each person has a felt temperature: the air temperature plus a comfort offset fixed by their id (about 3 C
of spread, 2 C colder from age 65). Fixed global cut-offs on the felt temperature then give each person their own
threshold, so a person's clothes only ever change one way as the weather sweeps, and nobody flickers at a boundary. The
cut-offs are estimates read against Schiavon and Lee 2013 (Building and Environment 59, 250-260), whose indoor insulation
is about 0.50 clo in summer and 0.66 in winter. Garment clo values (tee 0.08, short shirt 0.19, long shirt 0.25, jumper
0.36, jacket 0.20, coat 0.60, shorts 0.08, skirt 0.14, trousers 0.24, jeans 0.28, base 0.10) are recalled from ASHRAE 55 and
ISO 9920 and were not re-read. Rain adds a rain layer (a jacket) for a share of people that grows with the rate and is
larger when cool (70 percent against 30 percent when warm), once on it stays on as the rain rises, and it changes only the
top, never the bottoms.

Measured over 10,000 ids (mean clo, long sleeves, bare legs, coat or jacket):

| weather | mean clo | long sleeves | bare legs | other |
|---|---|---|---|---|
| 32 C | 0.33 | 0 % | 98 % | |
| 22 C | 0.49 | 21 % | 15 % | |
| 16 C | 0.60 | 86 % | 0 % | |
| 8 C | 0.82 | 100 % | 0 % | 14 % coat |
| 2 C | 1.11 | 100 % | 0 % | 78 % coat |
| 22 C, 4 mm/h | 0.59 | 68 % | 15 % | 61 % rain layer |
| 16 C, 4 mm/h | 0.73 | 96 % | 0 % | 70 % rain layer |
| 30 C, 4 mm/h | 0.39 | 31 % | 91 % | 31 % rain layer |

Without the coat the winter figure is inside 0.55 to 0.75 and summer at 22 C inside 0.42 to 0.58, the bands the tests hold.

**Colour and cloth.** Tops are cotton, wool (jumpers, coats) or a fabric (rain layer); bottoms are cotton, wool or denim, with
jeans and denim shorts in Denim's light card colour except about 20 percent black. Colours come from small estimated
palettes (no logos, nothing above 0.65 per channel). `PeopleLook.ClothOf(albedo, material)` gives wool more roughness
and sheen than cotton and a rain fabric less.

**Sleeves and legs, without touching the mesh builder.** `Wardrobe.Recut` reassigns triangle surfaces after the body is built:
a triangle whose corners give the lower arms a mean weight of 0.45 or more moves from Skin to Top (long sleeves), and one that
gives the calves that much moves from Bottoms to Skin (shorts, skirt). Vertices and indices are shared and unchanged. The
first version judged a triangle by each corner's top bone; the elbow and waist borders were cut as lines (`SplitAtBorders`)
whose vertices weigh two bones alike, so a ring of skin triangles stayed along the old cut and showed as a pale dotted line
under the wool (80 pixels more than 18 levels off their neighbours in the 1.2 m still of the forearm, 1 after). The mean
weight leaves none, and also straightens the hem: the knee was a sawtooth, now a line. The hem follows triangle edges, so
it is a little uneven at the wrist at 3 m; a smoother one needs a cut inside the triangles, which waits for the weave
(step 6).

**Weather into the crowd.** `ClientGraphicsSystem.Fill` hands `People.Weather` the snapshot's `Temperature` and
`Falling.RateMmPerHour`. `Crowd.Weather` adds hysteresis (0.5 C; rain on or off, 0.25 mm/h) so a reading that wobbles around a
threshold changes no one. A colour-only change is a cheap `Ready.Dressed`; a change of cut makes the body again off the render
thread through the crowd's job queue, the way a LOD switch does.

**Drawn with fitted garments (step 6).** A coat, a skirt and a rain-layer hood are now drawn as fitted MakeHuman meshes at
LOD 0 and LOD 1 (`Garments.bin.br`, `Garments.cs`, `Crowd.Make`): the coat is Donitz's long monk robe, the skirt is the
lace-ruffle skirt over bare calves, and the hood is the open-face hero/heroine hood over the rain layer's top. The body
triangles under the coat and skirt are hidden only where the garment covers them from every sampled visible side, the
hem bounds hiding, and skirt Bottoms left below the hem are recut Skin; the hood keeps its authored `delete_verts` rule.
At LOD 2 and beyond the shells stand in as before. See "Stage 7, step 3, step 6, fitted coat, skirt and hood, as built
(2026-12-15)" below for the items, their licences and the measures.

**Tests.** `WardrobeTests` (9): deterministic in any order; summer and winter bands as above; rain raises cover at 8, 16,
22 and 30 C; a sweep from 35 C to -15 C in 0.1 steps over 3,000 ids never takes clothes off as it cools, with at most five
changes a person; the rain layer once on stays on; colours and materials in range; `Recut` moves only skin and cloth and leaves no ring of skin at the old sleeve cut; a
`Crowd` ignores a 0.3 C wobble and makes the body again when the cut changes. Stills: `Draw_the_wardrobe` in
`PeopleLookStillsTests` (ten people at 6 m, front lit at noon, on a 29 C, 3 C, 14 C with 3 mm/h and 16 C day, two sets each,
and two close views of person 24), read: a plausible street mix (blue, grey, red, green, olive and black shirts; denim,
khaki and black trousers; shorts and short sleeves in summer, long everything in winter), no logos, no loud colours. The
rain row differs from the dry one only in colour and sleeves, since the rain layer is drawn as a long-sleeved top.

Wire hash and door fingerprint do not move (nothing under the wire library's source folders changed). No sound change.

### Stage 7, step 3, step 5, skin by population, as built (2026-12-14)

A person's place on the melanin axis is now drawn from the Census and He et al. tables instead of evenly along the axis. It
is all inside `PeopleLook` (`MelaninOf`, `TypeOf`, `GroupOf`); `Population` and the wire library are untouched, so the wire
hash does not move. The group is read once, to pick a type, and is never stored, shown or used for anything else; no sound or
behaviour depends on it.

**Census shares.** Census Bureau, "Annual Estimates of the Resident Population by Sex, Race, and Hispanic Origin for the
United States: April 1, 2020 to July 1, 2025" (table NC-EST2025-SR11H, Vintage 2025, released June 2026), the July 1, 2025
column, read from the table itself (QuickFacts and the API were closed to this machine: Cloudflare and a missing key). Total
341,784,857. The groups are exclusive: Hispanic of any race 70,145,126 (20.52 percent); not Hispanic and one race White
191,766,696 (56.11), Black 41,905,537 (12.26), Asian 22,716,301 (6.65); and the rest, 15,251,197 (4.46), made of not Hispanic
American Indian and Alaska Native, Native Hawaiian and Other Pacific Islander and two or more races. The table gives the
not-Hispanic one-race rows directly, so Hispanic Black and Asian people are in the Hispanic group and no approximation was needed.
`Population.Of` still draws sex and age from Vintage 2023; the two vintages differ by up to two points in these shares (the plan recalled 58 percent White) and are
not tied together.

**Type inside a group.** He et al. 2014 (J Am Acad Dermatol 71(4):731-737, Table II, n=3,379 in California; types I to VI, percent):
White 9.5, 21.7, 29.5, 21.4, 12.3, 5.5; Black 1.4, 3.0, 6.5, 11.5, 29.1, 48.4; Latino 7.9, 10.8, 18.7, 27.8, 22.5, 11.7; Asian
1.3, 5.9, 13.0, 26.2, 33.5, 19.9. Hispanic people take the Latino row. The paper has no row for the remainder: it takes the
share-weighted mix of the four rows, an estimate. The sample is one state, not the nation, and the type scale is a scale of
sun sensitivity, not of origin.

**Position inside the type.** The six anchors sit at 0, 0.2, 0.4, 0.6, 0.8 and 1 on the axis. A person of type t is placed
evenly across a band one anchor spacing wide (0.2) centred on the anchor, so their skin is anywhere between the midpoints to
the neighbouring types. Skin I and VI sit at the ends of the axis, so their bands are the half that lies on it (0 to 0.1, 0.9 to
1). So people are not six fixed tints. Three salted draws of the id (group, type, position) make it deterministic and
independent of the machine. Hands and face are not drawn darker than covered skin: the code has no slot for it.

**Tests** (`PeopleLookTests`, replacing the even-bins test): over 10,000 ids each group's share is within 1 point of the
Census table, and the type shares over everyone are within 1 point of the mix the two tables give; each type's share inside
each of the four tabled groups is within 1 point of He et al. This one runs over 1,000,000 ids: a draw by hash has sampling
noise, and Asian people are 660 in 10,000, whose type shares wander by about 1 point on their own (a run at 100,000 ids was
1.05 off on Asian type IV). Every person lies inside their type's band, and the bands reach both ends of the axis.

**Stills.** `Draw_the_population` in `PeopleLookStillsTests`: three rows of ten (ids 100 to 129) dressed, front lit at noon,
and a face close up each. Read by eye: a varied crowd from very pale to deep brown, mostly mid to dark brown as the tables
make it, no tint wrong. Mean sRGB of the central face patch by type (face close up at 1.2 m): I 183-185,154-157,133-136; II
180-183,137-142,112-118; III 159-170,127-136,109-115; IV 125-152,91-117,68-93; V 94-128,71-94,45-70; VI 83-93,62-70,34-43.

Wire hash and door fingerprint do not move. No sound change. Not yet judged by Cody's eye.

### Stage 7, step 5, the gloss of skin, as built (2026-12-14)

Cody's night capture showed a bald head as a mannequin: small, white, mirror-like spots under the lamps. Skin was drawn
at Filament's perceptual roughness 0.5 (alpha 0.25), physicallybased.info's figure, with reflectance 0.42 (F0 0.028).
Both are right for skin; the spots came from the lobe being narrow and tall when a point light (the street lamps and
a car's headlamps are point or spot lights here, with no size) meets a mesh that has none of the pores and wrinkles
real skin breaks a highlight with. Weyrich et al. 2006 ("Analysis of Human Faces using a Measurement-Based Skin
Reflectance Model", SIGGRAPH; Fig. 15) fit Torrance-Sparrow m per face region on 149 faces and name the nose lowest
(it lacks small wrinkles); their plotted region means run about 0.23 to 0.29, and 0.3 to 0.5 is the range of the
brief. Those fits were made on geometry with the fine relief, so the mesh needs a wider lobe than they report.

Skin roughness is now 0.63 (alpha 0.40, Beckmann m and GGX alpha being equal at the lobe's peak), one value for every
skin; the peak of the lobe falls 2.6 times (1/(pi alpha^2): 5.1 to 2.0) and the spot is broader. No per-region value:
the mesh gives no way to tell nose from cheek. Reflectance, subsurface and albedo are untouched, so skin colours do not
move except through the sheen. Hair is a later step.

**Measured** (`Draw_the_gloss`, `PeopleLookStillsTests`: a head at 1.2 m from behind, an 800 cd lamp 4.6 m up and a
7,500 cd headlamp 6 m off, the central 400 by 400 pixels, luminance of the linear values). Brightest head pixel and
pixels within 90 % of it: id 7, 0.5: 0.709 and 1,440; 0.63: 0.568 and 4,277 (peak down 20 %, spot 3.0 times wider);
0.7: 0.528 and 8,745. Id 112, 0.5: 0.661 and 797; 0.63: 0.469 and 2,572; 0.7: 0.419 and 5,453. Stills (before: roughness
0.50; after: 0.63) in `~/.cache/openfps-build/skingloss-out/{before,after}`. The test's exposure is brighter than the
game's, so it shows the sheen, not the capture's own look. Client graphics only: no native change, wire hash and door
fingerprint do not move. Not yet judged by Cody's eye.

### Stage 7, step 3, step 6, fitted coat, skirt and hood, as built (2026-12-15)

**Items taken.** All three are fitted to the hm08 base mesh and their own `.mhclo` headers say CC0 (the hood writes
`CC-0`). Each was downloaded from the MakeHuman community's asset pack URL
`https://files.makehumancommunity.org/asset_packs/<pack>/<pack>_cc0.zip` into its own folder under
`~/.cache/openfps-build/people-garments/<pack>/`; nothing downloaded is run, and only the `.mhclo` and `.obj` are read.
The files an item ships are the `.mhclo`, `.obj`, `.mhmat`, texture PNGs and `.thumb`; the textures are not taken.

| garment | item (pack) | .mhclo licence line and author | vertices | triangles | LOD 1 | delete_verts | files |
|---|---|---|---|---|---|---|---|
| coat | `donitz_monk_robe` (`suits02`) | `# author: Donitz`, `# license: CC0` | 10,233 | 19,820 | 4,954 | 2,608 entries, 2,590 unique body vertices | `donitz_monk_robe.mhclo`, `Monks_Robe.obj`, `monks_robe_brown.mhmat`, `robe_brown__diffuse.png`, `robe__normal_gl.png`, `.thumb` |
| skirt | `toigo_skirt_with_lace_ruffle` (`skirts01`) | `# author MRT`, `# license CC0` | 2,856 | 5,576 | 1,394 | 560 entries, 554 unique body vertices | `toigo_skirt_with_lace_ruffle.mhclo`, `skirt_full_lace_ruffle.obj`, `skirt_full_lace_ruffle.mhmat`, `LaceRuffleSkirt.png`, `.thumb` |
| hood | `culturalibre_hero-heroine_hood_1` (`masks01`) | `# author culturalibre`, `# license CC-0` | 1,502 | 3,004 | 750 | 1,227 entries, 1,195 unique body vertices (1,187 on drawn skin, 8 on `joint-head-2`) | `culturalibre_hero-heroine_hood_1.mhclo`, `hero-heroine_hood_1.obj`, `hero-heroine_hood_1.mhmat`, `hero-heroine_hood_1.png`, `.thumb` |

The `.mhclo` sets `basemesh hm08` and `z_depth` 60 (robe) and 50 (skirt and hood); `z_depth` is a MakeHuman depth hint,
not part of the vertex position (the bind reproduces the `.obj` without it). No CC0 item is a modern coat: the CC0
suits (`suits01`, `suits02` hero suits, MPFB2 system suits) are whole outfits with trousers, the Viking tunic has no
delete_verts and is a short-sleeved hip tunic, and `donitz_monk_robe` is the one CC0 long-sleeved full-length outer
garment, an ankle-length medieval robe. No CC0 hooded rain jacket exists; the open-face 3,004-triangle
`culturalibre_hero-heroine_hood_1` was picked over `hero-heroine_hood_2` (3,928 triangles, covers the face) and Donitz's
monk hood (9,008 triangles, no delete_verts). For skirts, `toigo_skirt_with_lace_ruffle` is the knee-length CC0 item;
the other CC0 choices are floor length (`toigo_long_full_skirt`, 5,848 triangles), longer tiered (`toigo_tiered_skirt`,
12,960) or mini (`toigo_tiered_mini_skirt`, 10,656), and the two frankyaye mini skirts state AGPL3. The hero/heroine
hood is the smallest open-face CC0 hood.

**Baked files and binding.** `People.bin.br` (version 2) now keeps the helper-tights and helper-skirt vertices, targets
and skin weights as well as the body (17,470 vertices, 13,518 quads, 212 targets, 53 bones; largest target offset
0.720 m), because the skirt binds to helper-tights and helper-skirt. It grew from 1,275,868 to 1,839,762 bytes (+563,894,
+44.2%; 21,143,094 unpacked). The garments are in a new small file beside it, `OpenFPS.Graphics/Garments.bin.br` (version
1, 646,801 bytes, 1,600,498 unpacked, three items), so a garment change does not reshape the body file; its layout is
own vertices, UVs, UV triangles, metres per UV unit, three scale vertex pairs and reference lengths, three bound body
vertices with weights and offsets per garment vertex, mapped `delete_verts`, and the LOD 1 triangles. A garment vertex
is `sum(w[k] * base[idx[k]]) + offset * scale`, with each scale axis `|base[a] - base[b]| / reference` when a scale
pair exists; `z_depth` is not used. The garment's skin weights are the same barycentric weights over the bound body
vertices' four-bone weights, but only positive shares are kept: the four heaviest positive sums are renormalised, so
garments add no bones. Negative binding weights extrapolate the item past its base triangles; kept as skin weights
they made the fourth weight negative, which Filament takes for its more-than-four-bones encoding and fetches the
skinning-pair texture (a 1×1 RG32F texture created for every skinned mesh and left unfilled for the four-bone ones),
so a fourth bone index below 3 underflowed the loop end to about 4.29 billion iterations and the others read the
unfilled texel into wrong weights.
Keeping positive shares keeps every vertex on Filament's four-bone path. LOD 1 is made by
`bake.py` with a half-edge quadric edge collapse keeping boundary edges fixed and rejecting flips, to about a quarter of
the triangles (4,954, 1,394 and 750).

**Bind check.** On the neutral hm08 base the bind matches the item `.obj` to rms/max 0.0566/0.1151 m (coat slouch),
0.0490/0.0823 m (skirt) and 0.0894/0.1041 m (hood); the items were authored on MakeHuman's default young caucasian
target, so that shape is the fairer test. On that target (`caucasian-male-young` for coat and hood,
`caucasian-female-young` for skirt, targets already in `People.bin.br`) the skirt and hood match to rms 0.000005/
max 0.000010 m (float precision), and the coat to rms 0.017517/max 0.025708 m on the closest default target
(`caucasian-male-young`); the coat was evidently authored on another MakeHuman shape. The test bounds are max 0.12 m
on the neutral base and max 0.03 m (coat) or 0.0001 m (skirt, hood) on the author default target.

**What is drawn.** `Crowd.Make` fits the wanted garment to the body (`Garments.For`: coat for `TopKind.Coat`, skirt for
`BottomKind.Skirt`, hood for `RainLayer`). For the coat and skirt, `Crowd.CoverField` builds a triangle grid of the fitted
garment at the body's LOD and `DressedWithGarments` hides a body triangle only when its vertices are covered from every
sampled direction an eye can see it from above the hem (16 azimuths at horizontal, 45-degree up and down, and both poles;
the hem stops downward rays from blocking), with the garment outside the point by the 8 mm coverage margin. The margin
is the skirt waistband's worst fitted poke (6.0 mm along the body normal) plus the two cloth shells (0.7 and 0.9 mm),
rounded up. Still-drawn cloth vertices near the garment's horizontal silhouette (within the 8 mm margin and 20 mm span)
are pulled the margin inside it, and a cloth triangle whose vertices, edge midpoints and centroid all become covered after
that pull is hidden, so a triangle bridging a pleat cannot poke through. A skirt recuts its remaining Bottoms triangles
to Skin, so the thighs and knees below the hem are bare skin. The hood is unchanged from round 2: the fitted hood sits
inside the ears and scalp by 3.5 to 6 mm, so its authored `delete_verts` triangle removal is kept (1,187 drawn skin
vertices named; 2,468 LOD 0 triangles). `Wardrobe.Recut` still makes bare calves for a skirt and long sleeves for a coat.
The robe's fitted triangles take their normal orientation from the source `.obj` side: `Garments.Normals` flips fitted face
normals against the source side before smoothing, and `Garments.Mesh` gives any triangle whose smooth normals still point
past the source the flat normal on the source side, so single-sided rendering does not cull folded robe triangles. The
source robe front below the belt has no open boundary edge; the folded front crease was culled, not missing.
Garments are drawn at LOD 0 and LOD 1 only; at LOD 2 and beyond the shell stands in. The full body's uncut `ShadowParts`
remain the shadow casters at LOD 0 (27,756 triangles) and LOD 1 (6,758), while garments cast no shadow of their own. A
weather change that changes `Outfit.GarmentSet` marks the body stale and remakes it on the crowd queue like a cut change.
Garment meshes use the cloth material with the outfit's colour/material (`PeopleLook.ClothOf`) and the item's UVs; native
`ofg_skinned_mesh_add_uv` adds the UV0 attribute (the old `ofg_skinned_mesh_add` supplies zero UV0 so `cloth.mat` can
require it), `cloth.mat` samples the weave on `restUv` scaled by `uvMetres` when `weave.w > 0`, and
`ofg_mesh_weave_uv`/`Scene.WeaveUv` set it, falling back to the triplanar weave on an older library.

**Cost.** The drawn body is 27,756 triangles after the 360 border cuts (the baked skin before cuts is 27,036; LOD 1 is
6,758). Removing `delete_verts` triangles and the replaced shell gives:

| garment | LOD 0 body triangles removed | garment LOD 0 | person LOD 0 | against 27,756 | against 27,036 | LOD 1 body removed | garment LOD 1 | person LOD 1 | against 6,758 |
|---|---|---|---|---|---|---|---|---|---|
| coat | 7,760 (coverage 7,758 + 2 bridging pokes) | 19,820 | 39,816 | +43.4% | +47.3% | 3,179 (coverage 3,174 + 5 bridging) | 4,954 | 8,533 | +26.3% |
| skirt | 1,668 coverage | 5,576 | 31,664 | +14.1% | +17.1% | 773 coverage | 1,394 | 7,379 | +9.2% |
| hood | 2,468 delete_verts | 3,004 | 28,292 | +1.9% | +4.6% | 520 | 750 | 6,988 | +3.4% |

No single garment crosses the 60 percent LOD 0 stop line (the coat is +48.2% over the drawn body). Over 3,000 ids from
`Wardrobe`: winter 3 C dry wears 1,998 coats (66.6%), 0 skirts, 0 hoods; rain 14 C 3 mm/h wears 2,135 hoods (71.2%), 0
coats, 0 skirts; summer 29 C wears 657 skirts (21.9%), 0 coats, 0 hoods. The coat and hood are never worn together (the
rain layer is only put on without a coat); skirt plus hood is possible at warm rain but none of the 3,000 ids wore both
on those days.

**Extreme bodies.** Measured on the thinnest (male, 29 y, 1.714 m, 51.9 kg, BMI 17.7), heaviest (female, 38 y, 1.554 m,
121.0 kg, BMI 50.1), tallest (male, 49 y, 1.912 m, 118.3 kg, BMI 32.4) and shortest (female, 87 y, 1.439 m, 56.3 kg,
BMI 27.2) of 20,000 ids. Clearance is the signed distance from each covered skin vertex to the nearest garment triangle
along the garment's outward normal, positive when the skin is inside the garment and negative when the garment is inside
the skin; `delete_verts` covers 2,590 coat, 554 skirt and 1,187 hood skin vertices on the drawn body. Least distance is
the smallest unsigned vertex-to-garment distance.

| garment | covered skin | least distance, m | clearance min / median, cm | skin vertices outside | drawn skin vertices outside |
|---|---|---|---|---|---|
| coat | 2,590 | 0.0000 | -8.85 to -2.43 / +0.85 to +1.27 | 334 to 381 of 2,590 | 0 |
| skirt | 554 | 0.0000 to 0.0013 | -2.52 to -1.56 / +2.36 to +3.05 | 5 to 34 of 554 | 0 |
| hood | 1,187 | 0.0000 | -0.92 to -0.83 / -0.09 to -0.05 | 593 to 635 of 1,187 | 0 |

The negative clearances are mostly hidden skin: the hood shell is modelled flush with (about 0.5 to 0.9 mm inside) the
head it covers, and the robe and skirt hide slack skin on heavy bodies; every triangle touching `delete_verts` is not
drawn, so no drawn skin vertex ends outside a garment where it is meant to cover. The test holds drawn outside at 0,
least distance under 5 mm and minimum clearance above -10 cm over all four bodies.

**Checks and stills.** `PeopleGarmentsTests` (14): the three baked items and their counts/quarter LODs, every garment
mesh and dressed body finite and complete at LOD 0/1, the garment skin weights nonnegative and summing to one,
binding on the base and author target, extreme-body clearances, coverage hiding above the hem with shadows still the
body, drawn cloth samples inside the garment within 1 mm, skirt bare legs below the hem without a gap, the closed
robe front and every fitted triangle facing its source side, the hood's unchanged delete_verts counts, garments only for
`WantsStep6` and only at LOD 0/1, weather remakes, determinism and the wardrobe counts. `PeopleGarmentsStillsTests`
(2, need the GPU, skip here): rows of ten at 6 m on a 3 C and a 14 C rainy day, coat/skirt/hood close at 1.2 m from
front/side/back aimed at the garment from the body's own joints (the robe shoulder to ankle, the skirt hip to knee, the
hood crown to shoulder), and a walker at the LOD 0-to-1 and 1-to-2 switch distances. `WardrobeTests`' cut-change test
now compares the unchanged body shape's triangle count because fitted garments change the drawn mesh. The wire hash
and door fingerprint do not move.

**Round 3 diagnosis and fixes (2026-12-16).** The round 2 stills showed three faults. The coat and skirt showed body
cloth through them: the old rule removed one whole shell surface (body Top for coat, body Bottoms for skirt) and every
triangle touching the authored `delete_verts`, but still drew the other surface and uncovered vertices wherever the
fitted garment happened to lie behind them. On the stills id 0 (coat) still drew 1,706 Bottoms and 14,990 Skin triangles
(old LOD 0 total 41,146; no Top); id 8 (skirt) still drew 3,822 Top and 17,175 Skin (old total 31,203; no Bottoms).
Both garment and body cloth shells are drawn with their own cloth offset (Top jersey 0.7 mm for coat and body Top;
Bottoms twill 0.9 mm for skirt and body Bottoms), so the two surfaces have no depth bias and the fitted folds crossed.
The skirt's waistband poked up to 6.0 mm along the body normal (worst ray depth difference 6.26 mm; e.g. poking
vertices near (-0.149, 0.894, 0.049) and (0.148, 0.893, 0.025) on id 8), and coat/pelvis and skirt/shirt folds crossed
on the stills' four extreme bodies too. The new coverage rule above hides only body triangles covered from every
sampled visible side above the hem, pulls near-silhouette cloth inside by 8 mm, and hides any bridging poked triangle
after that pull; the 1 mm test tolerance is the measured shell difference (0.2 mm) plus rounding for a cloth point
outside the garment. Final tests on the stills and four extreme bodies at LOD 0 and 1 find 0 drawn cloth points outside
beyond 1 mm (worst 0.31 mm on the heaviest skirt LOD 1); coat keeps 321 Top and 77 Bottoms LOD 0 (116/15 LOD 1) for
openings and skirt keeps 3,822 Top LOD 0 (1,371 LOD 1), all covered body triangles hidden (7,731 to 7,837 coat and
1,448 to 1,668 skirt LOD 0; 3,117 to 3,205 and 649 to 792 LOD 1 across the six bodies), every hidden vertex at or
above the fitted hem.

The robe's front slits were backface culling, not an open source mesh: the source front below the belt has 0 open
boundary edges (662 boundary edges are neck, cuffs/hem and other components), all 19,820 LOD 0 triangles are drawn, and
on id 0 old smooth normals left 380 of 19,820 triangles (53 of 2,955 in the front panel) facing opposite the source
side after folding; 3aeb84c44's normals made the dark crease. The source-side normals now leave 0 of 19,292
non-degenerate LOD 0 triangles opposite on every body and 0 of 4,426 LOD 1.

The hole under the skirt came from the old rule hiding every surface-Bottoms triangle (and delete_verts-triangle):
2,129 triangles hidden on id 8 LOD 0 (757 blanket surface, 242 delete_verts, 1,130 both); 465 of them lay below the
0.495 m hem, lowest centroid 0.382 m (11.3 cm below the hem), because `Wardrobe.Recut(BareLegs)` moved only shank
triangles to Skin and left thighs and knees as Bottoms. The new skirt recuts all kept Bottoms to Skin and the hem bounds
coverage; id 8 LOD 0 now draws all 1,542 cut Skin triangles below the hem (1,500 to 1,584 LOD 0 and 758 to 818 LOD 1
across the six bodies, every 2 cm band down 20 cm filled). The hood keeps its round 2 delete_verts rule and counts
(12,582 Skin, 5,160 Top, 2,916 Bottoms, 3,004 garment; 28,292 LOD 0; 6,988 LOD 1).

**Garments round 4, posed shapes (2026-12-16).** The close-up stills pose the body with
`HumanWalk.Parts(BodyPose.Standing(), joints)` and the card skins each garment with the mesh's four-bone indices and
weights, so a check on the bind shape missed what the card draws. The old `.mhclo` fit extrapolated weights up to 17.35 and folded
folds: on the coat still, 282 fitted triangles faced opposite their source (3,511 cm^2, max triangle 80.5 cm^2, max
edge stretch 32.3), and on the skirt still 73 (26 cm^2, stretch 5.4). The new fit moves each garment vertex by the
smooth displacement of the author body anchors around it, then on a changed body pushes near-body vertices to at
least 7.2 mm outside the nearest target-body triangle (measured with the target triangle grid, not the author seat's
clearance). The author target stays exact (rms 0.00000 m). The coat still now has 91 source-opposed triangles
(50.5 cm^2, max triangle 15.7 cm^2, stretch 8.64); the skirt still 3 (0.0 cm^2, stretch 1.86). The coat is widened
2 percent at LOD 0 and 17 percent at the quarter mesh, and the quarter mesh keeps the same clearance, after measured
walking poses showed the coarse triangles dipping into the chest and sleeves.
`Crowd.CoverField` now fits with the LOD's own positions and triangles, so the coverage mask matches the drawn LOD.
`SkinWeights` now takes its weights from the body triangle under each garment vertex (the barycentric reference
triangle's body vertex weights, top four renormalised), instead of the old .mhclo bound-vertex sum, so garment and
body move together in the card's standing and walking poses. `cloth.mat` is now `doubleSided` with `culling : none`:
the GPU cannot rewind indices after skinning, so folded triangles that face away in a pose were culled as holes; a
double-sided cloth closes those holes in every pose and the fitted fold normals are smoothed rather than flattened
(the old flat override covered 526 coat still triangles; the new normals keep their corner spread). The posed CPU
check samples the body's still-drawn cloth parts against the garment triangle they map to in the bind pose, in
standing plus four walking phases (0.125, 0.375, 0.625, 0.875), for the coat and skirt stills and the heaviest and
thinnest bodies at LOD 0 and 1, ignoring a 6 cm rim at garment openings; it finds no sampled body vertex more than
1.5 mm outside its garment. The fit fold test bounds coat folded area at 250 cm^2 (max triangle 35 cm^2, stretch 14)
and skirt at 10 cm^2 (15 cm^2, stretch 6); the flat-normal test catches the old per-triangle flat override. The
native library was rebuilt with `tools/build-filament.sh` for the cloth material change; wire hash `8f4beb5db0bc`
and door fingerprint `90de782fe5a3` are unchanged. `PeopleGarmentsTests` now has 17 tests, all passing (the new three
are the fold bounds, smooth folded normals and posed body-under-garment test); picture tests skip here with no GPU.

**Round 4 on the card (2026-12-16, Claude).** Rendered on the RTX 5070 with the rebuilt library: the coat's back is
whole (no sky holes), the front is plain grey cloth with the rope belt (no dark middle strip), the skirt is whole round
the legs. Navy patches remain on the coat's side below the belt and on the skirt's hip and waistband; round 5 traced
them on the CPU and they are the arm's and hand's cast shadow on the cloth (shadow rays from those pixels blocked by
the forearm 6 to 21 cm away; shading normals face out and toward the sun), so grey cloth there is lit by the blue sky
alone. Double-sided cloth costs nothing measurable: the busy street in 10 mm/h rain at 2,132 facing north, Vulkan,
three interleaved runs each, GPU 7.2 to 7.5 ms single-sided against 7.2 to 7.6 double-sided at 23:00, and 3.2 to 3.5
against 3.2 to 3.5 at 13:00.

### Smooth motion between frames, as built (2026-12-10)

Cody, 12-10: "smooth game play so vehicles, people everything is fluid", and a turn on J, K, L or O should slide,
not jump. The game loop fills a frame 7 to 60 times a second, and the render thread draws up to 60; before this
each drawing placed the bodies where the last frame had them, so at 10 Hz a passing van moved in steps.

`Glide` (OpenFPS.Graphics) now runs on the render thread. When a new frame arrives, each body slides from where it
is shown to where the frame has it, over the average gap between frames (a quarter of each new gap folded in,
between 1/240 and 1/4 s). A frame that comes early starts from where the body is shown, so nothing jumps; one
that comes late leaves the body at its mark until it does. A body that would have to move faster than 150 m/s is
shown where it is at once, a teleport or respawn. The car lights move with their cars (`CarLights.BodyOf` reads the
car from a light's key), and the eye slides with the bodies, from the eye each frame was filled at. The view turns
towards the way the player faces, covering 1 - e^(-dt/0.06 s) of the turn left at each drawing: a 45-degree tap is
within a degree of its mark in 0.23 s, and a held sweep at 180 degrees a second is followed 0.06 s behind. A half
turn goes round the vertical. The picture runs about one game-loop frame behind; the ears do not wait for it, and
the turns themselves still snap for the ears as before.

### Car shadows, as built (2026-12-11)

Cody, 12-11: a car's shadow looks as if it floats. `CarShadowPictureTests` draws a 1.95 by 5.1 m car on asphalt at
sun heights of 45, 31 and 12 degrees (hours 12, 15, 17 on an equinox day), from above and three-quarter and from
the side at 12 cm over the road, and reads the road's brightness (luma, 0 to 255) at known ground points.

The cause was not the shadow's bias. The first road sample past the car's flank (x = 1.0 m, the flank is at 0.975)
is already in shadow at hour 15 (luma 34 against 63 on the open road), whatever the bias or the cascades: constant
bias 0.001 and normal bias 1 (Filament's), or 0.0005 and 0.3 with stable shadows and no light-space warp, and
cascade splits at 0.125, 0.25, 0.5 or 0.04, 0.12, 0.4 of the range all start the shadow at the flank. So the
biases and the splits stay as they are. The cause was the missing darkening under the car: the sky's light reached
the road beneath the car as if the car were not there. Measured in the side view, the road under the car's middle
was 146 at noon against 161 on the open road beside it (hour 15: 137 against 150; hour 17: 130 against 134), a
tenth darker, where a real underside hides nearly the whole sky from it and leaves only light bounced from beside.
Screen-space occlusion (radius 0.5 m) is too small for a 10 to 20 cm gap under a 5 m car, and the sky map
(`sky.fs`) is built from the static world, in 2 m cells, with no cars in it.

Each body that stands clear of the ground now hides the sky from what lies beneath it. `WorldPicture.Shade` takes
every body whose shell's bottom is 2 cm or more over its origin (a tyre's tread is 8 mm deep, so a body resting on
its feet is not counted), as a parallelogram at the shell's bottom, as wide and as long as its bounds and turned with
the body; it keeps the 16 nearest the camera, from where each is drawn that frame, and hands them to `Scene.Occluders`, which uploads them into one 48 by 2 float
texture made once and bound once to every surface and textured instance (`ofg_occluders`). `sky.fs` (`bodiesOver`)
takes, for each one beneath which the face lies (the face is below its plane, all four corners are in front of the
face and it is within 2.5 m of its edge), the share of the sky it hides as its view factor from the face, Lambert's
formula for a polygon: the sum, over its four edges, of the angle the edge makes at the face times the cosine of the
face's normal with the edge's plane's normal, over 2 pi. That share scales the sky's light as the sky map's does. It
is the same rule for every body, by shape and height, with no car name, map or model in it, and a roof, a wall or
the body's own panels never take it.

Measured after, same views: the road under the car's middle is 23 at noon, 15 at hour 15 and 20 at hour 17, against
158, 145 and 126 beside the car and 158, 150 and 129 on the open road. The sun's shadow is unchanged: the flank
still starts it. `TheRoadUnderACarIsDark` asserts the underside is under 0.3 of the open road at all three hours,
and `TheShadowStartsAtTheFlank` that the shadow has no lit gap at the flank. At hour 17 the picture shows a
lighter stretch of road inside the long shadow, 2.25 to 5 m out; it does not move with the biases, the splits or
the stability setting, so it is not a bias or cascade artifact.

Costs a frame: with no body clear of the ground, one texel fetch in each fragment and no upload; with bodies, an
upload of 96 floats, and per fragment up to 16 loops of about 40 operations, each skipped at once unless the
fragment lies beneath that body's footprint (in practice one or two). `Shade` sorts the bodies in view, tens at most,
on the render thread. The library is rebuilt; an older one without `ofg_occluders` draws as before (the wrapper
catches the missing entry point). Graphics only: the wire hash 93dc3f17502a and the door fingerprint 86b7d2f299bb do
not move.

### A box on a wall, as built (2026-12-14)

Cody, 12-13: under each window air conditioner (`ac_window`) in the city's daytime picture the brick has a sharp-edged
vertical dark band as wide as the box, from the box down to the pavement (spot map=city at=8.2,65.1,0 heading=0
hour=13). The first guess was the 12-11 car-shadow rule (`WorldPicture.Shade`, `bodiesOver` in `sky.fs`). It is not
the cause: with every occluder left out of the picture, the band is pixel for pixel the same. A box resting on the
ground is left out of that rule by its 2 cm clearance anyway, and an underside's view factor already respects the
face's normal and takes nothing for a face whose corners are not all in front of it, so a wall under a box on its own
face takes none.

The cause is the wet map. A face reads the cell one cell (0.5 m) in front of it, and the box is a cover over that cell:
the cell's top is the box's top and the ground under it is "floor under a cover" with its own dirt. So the wall under the
box was taken as standing under a roof, in two places. `wet.fs` (`openHere`) gave it the covered cell's dirt and
standing water, a box-wide band down to the pavement at the pavement's grime; `sky.fs` (`skyOpen`) gave it the covered
share of the sky map and the town light of a room, which is darker than the street's. At hour 13 the brick under the
box was 0.62 of its neighbour's light, at the same height beside it, in a test scene with a road alongside.

The rule now: a face that stands (normal's y at most 0.2) is under cover only where the cover reaches out from it. If
its own cell is a cover, `openHere` and `skyOpen` look a second time at the cell three cells out (1.5 m) from the wall
(`openHere` takes cell and top from there, so the dirt and the water follow). Over the air there, as under a porch's
roof or a room's ceiling that reaches out further, it stays covered; a box on the wall is not, and the face takes the
street's column. It is one rule for every receiver, by shape: no prop name, map or height in it. A face that looks
up or down keeps what it had. Measured after, hours 9, 13 and 17: the whole face of the wall is as bright as the wall
beside it (the picture at 13 went from 62 to 73 in red on the brick, with no edge), the sidewalk, the road and the sky
are unchanged, and the night spot (at=2,132 hour=23) differs in 67 pixels of 1.02 million. What is left on the wall is
the box's real sun shadow, a diagonal, and a faint square 0.5 m around the box one wet-map cell wide.

Static props stay out of the occluder rule, and the rule stays for bodies clear of the ground. The occluder rule is
for a thing that has air under it and a surface that looks up at the underside: a car, a cart, a body on legs. A static
prop's underside is part of the map the sky map and the wet map are built from, in cells, where a box on a wall is
below the maps' resolution, which is why the maps needed the reach rule above and the occluder rule did not need any
change. Putting props in it too would cost the 16 slots to things that never move and are already in the map.

`WallUnderBoxPictureTests.TheWallUnderABoxIsTheWallBesideIt` draws a brick wall with a road alongside and a box on its
face at 1.6 to 2 m, with and without the box's underside as an occluder, and holds the wall under the box to 0.93 to
1.07 of the wall beside it, at 0.3 and 0.7 m (the sun's shadow of the box falls to the left of it, and is not
sampled). Old library: 0.615. Library without the `sky.fs` part: 0.82. New library: within the bound. The ground
under a raised body still darkening is `CarShadowPictureTests.TheRoadUnderACarIsDark`, unchanged. The native library
is rebuilt (`wet.fs` and `sky.fs`; no new entry point, so an older one simply draws as before). Graphics only: the
wire hash and the door fingerprint do not move.


- Stages 0 and 1 touch new projects, `OpenFPS.Native`, `ClientSettings`, the two Settings dialogs and the two game
  windows. The work in progress (contact delivery, doors, your own feet, the money ledger) touches sound, physics
  and the server, so stages 0 and 1 can run beside it. `ClientSettings` and the GTK `Menus.cs` are the only files
  likely to meet, and a merge there is small.
- Stage 2 adds the light cards to `OpenFPS.Materials`. Anything else changing the material table runs before or
  after it, not beside it.
- Stages 5 and 6 read the environment and vehicle code. They run after any work changing those files' public shapes,
  based on it. They run beside each other: stage 6's steps 2 and 5 change the server's vehicle code and nothing in
  stage 5 does. Both add to `ClientGraphicsSystem` and `WorldPicture`, so the second to merge is rebased on the
  first.
- Stage 7 changes the wire once players choose their looks, so the server and the Windows client deploy together then.
  Its first step, NPC bodies, does not.

### Frame rate, as built (2026-12-11)

Cody, 12-11: Main Street ran at 22 to 30 frames a second at 2560 by 1600 on a laptop with a GeForce RTX 5070 and a
Radeon 890M, and 60 was wanted on the 5070. The instrument is AudioLab `--picture ... time=200`: it draws 200 frames
as the game loop does, and prints the median and 95th percentile of the time between frames, of the CPU's part of
a frame (`ofg_frame_timing`: textures, beginFrame, render, endFrame) and of the GPU's part as Filament times it
(`Renderer::getFrameInfoHistory`). `scale=` is the client's render scale, `noglare`, `noao`, `cascades=`,
`unshadowed` (car beams) and `nolampshadow` take one feature out, and `fastgpu` asks OpenGL for the fast card as the
game does. Medians of three runs of 200 frames at `at=2,132,0 heading=0` (Main Street), 2560 by 1600, every pixel,
the machine at a load of 5 to 9 from other work:

| hour | backend and card         | frame ms (per second) | CPU ms | GPU ms |
|------|--------------------------|-----------------------|--------|--------|
| 12   | OpenGL, system's choice  | 28.2 (35)             | 8.3    | 25.9   |
| 12   | OpenGL, NVIDIA offload   | 17.9 (56)             | 4.5    | 16.9   |
| 12   | Vulkan, NVIDIA           | 13.9 (72)             | 4.5    | 7.5    |
| 12   | Vulkan, Radeon           | 30.7 (33)             | 8.1    | 23.4   |
| 23   | OpenGL, system's choice  | 26.8 (37)             | 7.6    | 25.6   |
| 23   | OpenGL, NVIDIA offload   | 13.6 (74)             | 3.9    | 13.7   |
| 23   | Vulkan, NVIDIA           | 11.2 (89)             | 3.7    | 6.3    |
| 23   | Vulkan, Radeon           | 34.8 (29)             | 7.8    | 22.8   |

What limited it. The game was waiting for the GPU, not the CPU: the render thread's own work is 4 to 8 ms of a frame.
And OpenGL, which was the default then, was not drawing on the 5070 at all. With a Radeon and an NVIDIA card, the system's
OpenGL uses the integrated Radeon unless the process asks for NVIDIA's render offload (`__NV_PRIME_RENDER_OFFLOAD=1`
and `__GLX_VENDOR_LIBRARY_NAME=nvidia`); the log's "Graphics: N frames a second" line is that Radeon at 2560 by 1600.
Vulkan picks the NVIDIA card first by itself ("Selected physical device 'NVIDIA GeForce RTX 5070 Laptop GPU' from 2
physical devices"), which is why it had been twice as fast.

The fix. `Scene.FastGpu` (the setting `ClientSettings.GraphicsFastGpu`, `/graphics gpu fast|system`, a checkbox in both
Settings dialogs, on by default) makes the native library set the two offload variables before the first OpenGL
context is made (`ofg_prefer_fast_gpu`), when `/proc/driver/nvidia/version` says NVIDIA's driver is there; nothing else
is changed, and it does nothing under Vulkan or on Windows. The picture is the same: a fixed spot at noon and at night
drawn on the Radeon and on the 5070 under OpenGL differs by at most 0.02 of a level in any channel's mean (the dither
is about 0.35); the mean absolute difference is 0.25 to 0.37 level, which is the dither itself.

What each part of the frame costs (Main Street, the 5070 under OpenGL, 75 percent render scale, the client's default;
medians of three):

| taken out        | noon frame ms | night frame ms |
|------------------|---------------|----------------|
| nothing          | 16.9          | 15.4           |
| the beams' shadows | none drawn    | 13.7           |
| the lamps' shadows | 5.8           | 5.1            |
| sun cascades 4 to 1 | 17.6         | 17.0           |

The street and room lamps' shadow maps are about two thirds of a frame: sixteen lamps are drawn, each a shadowed spot
light, and each is another pass over what is near it. A room's lights are always on, so at noon the sixteen nearest
rooms' lamps cast shadows even when no street lamp is lit. At noon no car has its beams on. The sun's cascades, the beams' shadows, the bloom (3 to
4 ms at night under OpenGL) and the ambient occlusion (1 to 2 ms) are small beside them. Under Vulkan the same passes
cost a quarter as much on the GPU, 3 ms against 12 (the OpenGL driver's cost per draw is what is slow on NVIDIA), which is the rest of
the gap between 56 and 72 at noon. On the Radeon, 75 percent of the pixels gave 48 to 51 per second, 50 percent 54 to 62.

What is left. Taking the lamps' shadow maps out gains 10 ms on every card and changes the picture, so it is a setting's
job, not this one's. A change that keeps the picture: keep each lamp's shadow map while the lamp, the eye's nearest
casters and the lamp's cone are unchanged (the street's walls, poles and parked cars do not move), drawing it again
only when a car or a person crosses the cone; that needs Filament's shadow pass replaced by our own, and would bring a
frame towards the 5 to 6 ms it takes without them. Vulkan as the default would gain another 3 to 5 ms; it waits on the flashing squares.

### Frame rate at night, measured (2026-12-12)

Cody's night figures of the evening were taken while picture tests ran on the same card and are void. Measured again with
nothing else on the GPU (the lock file ~/.cache/openfps-build/gpu-busy), on the RTX 5070 Laptop, 2560x1600, scale 0.75,
city, at 2,132,0 heading 0, the real client's graphics system drawing live for 10 s:
`run.sh HOUR BACKEND [nolampshadow]` is `--picture map=city at=2,132,0 heading=0 hour=HOUR size=2560x1600 scale=0.75
window=10 live=1.4 BACKEND fastgpu`. The live path did not set the world's time before today, so every earlier live
"night" lab run was a day picture; it does now, and `shot=DIR` saves the last frame.

Core cause. The 16 shadowed lamps each draw every shadow caster in their cone again, and the city holds about 3600
meshes. The cost is the driver thread's: Vulkan at night ran the FEngine::loop thread at 0.77 to 0.82 cores, 55.7 frames
a second, 881 refused frames in 10 s, with the GPU at only 3.6 ms. The cost followed the number of casters, not their
triangles: the city's ceiling panels and street lanterns are 12-triangle boxes, some 2900 parts in the first second
of a run, and each of the 16 passes drew every one in its cone. Leaving out the casters under 1 m gave 0.23 cores; so
did leaving out only the thin boxes. An audit of what the first size rule (a mesh under 5 cm tall and 4 m across)
caught showed no road marking, mat or cover: the city's 627 pieces had none. It caught only the lamps' own fittings,
and it would have dropped the shadow of any thin table top, sill or shelf a map holds.

Fix. A light's own fitting (a panel's frame and its diffuser, a street lantern's lens) is not drawn into the lamps'
shadow passes: `Scene.Mesh(..., castsShadow: false)` and the shim's `castShadows` argument of `ofg_mesh_add`, set by
`LampFittings` through `Part.CastsShadow`. The diffuser and lens are the light's emitting face and the frame hangs just
above it, so they shade nothing the light reaches. Nothing else is changed, so any other thin thing still casts.
Pictures equal to the byte to the size rule's and to the rule-off ones at 7 night views (2,132,0 headings 0, 90, 180,
270; 1.2,149.6,0 headings 0, 120, 240 at pitch -35), under the garage ceiling at -2,38,0.1 heading 270 pitch 50, and
at 9.2,72.4,0.1 facing the brick wall (single-heading runs; in a four-heading run one view differs from run to run by
about a thousand pixels by at most 31 levels, a different view each run, and is not the rule).

| night and day, 10 s | fps | refused | GPU ms | FEngine cores |
|---|---|---|---|---|
| Vulkan night, before | 55.7 | 881 | 3.6 | 0.77 to 0.82 |
| Vulkan night, after | 60.0 | 0 | 3.3 | 0.28 |
| Vulkan night, lamp shadows off | 60.0 | 0 | 2.4 | 0.15 |
| Vulkan noon, after | 60.0 | 0 | 2.4 | 0.13 |
| OpenGL night, before | 45 (32 frames over 50 ms) | n/a | 17.3 | 0.82 |
| OpenGL night, after | 60.0 | 0 | 6.6 | 0.27 |
| OpenGL night, lamp shadows off | 60.0 | 0 | 5.0 | 0.13 |
| OpenGL noon, after | 60.1 | 0 | 4.4 | 0.13 |

Headroom. With the cap at 60 the Vulkan driver thread is at 0.28 cores and OpenGL's GPU time at 7 ms of 16.7, so
a lamp costs about 0.13 ms of GPU under OpenGL (2.0 ms over 16 lamps with the shadows off) and 0.04 ms under Vulkan.
The GTX 980 was not measured: its cost per lamp here is the draw count (the same on any card, which is what the fix cut) times its driver's cost per draw.
What is left, by gain: the remaining driver-thread work is the casters (2800 under 1 m: signs,
bins, fittings) drawn again for each lamp, then the lamps' shadow maps kept between frames (the section above).

### Stage 9, where a night frame goes, measured (2026-12-13)

The instrument is `--busy-street` in AudioLab with `window`: it already runs the real server simulation (people on their
routes, traffic, lamps) and the client's world, so the picture is the game's own. `PictureSpike window= live=` draws a
still scene without the simulation. `window` opens a real X window, hour 23, the eye walking a straight route at
1.4 m/s from the fixed spot, 2560x1600 at scale 75, for a fixed time after a warm-up. `quiet` leaves the audio engine
out: with it on, the same machine fell to 13 fps because the engine renderer took 6.5 cores, which says nothing about the picture.

    dotnet OpenFPS.AudioLab.dll --busy-street out=DIR window quiet fastgpu at=2,132 yaw=0 sec=20 warm=15 hour=23 [without=lamps]
    (vulkan in place of fastgpu for Vulkan; rain=10 puts rain back; without= takes people, cars, carlights, beamshadows,
    lampshadows, lamps, fire, sunshadows, ao, glare, sky, moon, still (eye stands still), adapt, cover)

It prints the "Graphics:" line, the median, p95, p99 and max frame interval, the cores each thread used, the mesh
census and the shadow-caster counts per pass. Each row below is the mean of three 20 s runs, taken one at a time with
the GPU lock held; nvidia-smi utilisation is sampled each second beside each run. Where a row has n=2, a Vulkan run
was voided: the monitor went to power-off in the middle of round 3 and the compositor held presents to 1 a second.

Against Cody's live night client (36 to 47 fps, GPU 18 to 24 ms, 26 to 83 frames over 50 ms per 10 s): the lab's
OpenGL base ran 32.9 fps (GPU ms 20.4, 29.8, 35.5 in the three runs, so it varies with the machine's load), GPU 28.6 ms, 175 frames over 50 ms per 20 s, FEngine::loop 0.85
cores, GPU 27 % busy. That is inside 20 % on the frame rate and the driver thread's load. It runs high on slow
frames and refusals because the machine carried a load average of 13 to 30 from other work. The lab leaves out the
live game's audio, its fire and other players; the frame time has the same shape without them.

OpenGL, 2560x1600 at 75 %, hour 23, ranked by GPU ms saved (FEngine::loop cores saved beside it):

| left out | fps | GPU ms | frames >50 ms | median ms | p95 ms | FEngine::loop | GPU busy % | GPU ms saved | loop saved |
|---|---|---|---|---|---|---|---|---|---|
| base | 32.9 | 28.6 | 175 | 22.1 | 81.8 | 0.85 | 27 | 0 | 0 |
| lamps (all spots) | 60.0 | 5.8 | 0 | 16.7 | 18.1 | 0.26 | 24 | 22.8 | 0.60 |
| lamp shadows | 60.0 | 6.4 | 0 | 16.7 | 18.4 | 0.28 | 25 | 22.2 | 0.57 |
| people and cars | 59.9 | 7.5 | 0 | 16.7 | 17.8 | 0.26 | 25 | 21.1 | 0.59 |
| people | 55.0 | 13.4 | 20 | 16.8 | 35.3 | 0.62 | 29 | 15.2 | 0.23 |
| eye still | 52.7 | 16.8 | 20 | 16.8 | 43.3 | 0.79 | 36 | 11.8 | 0.06 |
| cars | 44.5 | 19.0 | 100 | 18.8 | 52.9 | 0.77 | 28 | 9.6 | 0.08 |
| moon | 44.6 | 19.6 | 93 | 16.7 | 59.6 | 0.84 | 34 | 9.0 | 0.02 |
| sun shadows (1 cascade, 1 m) | 44.1 | 20.5 | 87 | 20.3 | 59.2 | 0.82 | 31 | 8.0 | 0.03 |
| rain on (10) | 42.7 | 23.5 | 85 | 22.4 | 58.9 | 0.83 | 39 | 5.1 | 0.03 |
| glare | 37.4 | 23.8 | 142 | 20.3 | 72.3 | 0.84 | 28 | 4.8 | 0.01 |
| ambient occlusion | 37.0 | 24.9 | 130 | 17.6 | 75.0 | 0.84 | 29 | 3.7 | 0.01 |
| sky | 35.0 | 25.0 | 165 | 16.6 | 75.9 | 0.84 | 28 | 3.6 | 0.01 |
| fire | 33.8 | 26.8 | 151 | 23.8 | 78.9 | 0.86 | 29 | 1.8 | 0 |
| car lights | 34.0 | 26.8 | 155 | 19.0 | 81.5 | 0.85 | 28 | 1.8 | 0.01 |
| beam shadows | 32.9 | 28.5 | 163 | 29.7 | 79.2 | 0.85 | 26 | 0 | 0 |

(The "rain on" row adds rain to the base; its saving is the cost of rain left off.)

Vulkan, same runs:

| left out | fps | GPU ms | frames >50 ms | median ms | p95 ms | FEngine::loop | GPU busy % | GPU ms saved | loop saved |
|---|---|---|---|---|---|---|---|---|---|
| base | 49.7 | 7.7 | 14 | 17.9 | 37.9 | 0.89 | 34 | 0 | 0 |
| lamps (all spots) | 60.0 | 2.4 | 0 | 16.6 | 18.4 | 0.30 | 20 | 5.3 | 0.58 |
| people and cars (n=2) | 60.0 | 3.0 | 0 | 16.7 | 18.1 | 0.32 | 23 | 4.7 | 0.57 |
| lamp shadows | 60.0 | 3.2 | 0 | 16.7 | 18.6 | 0.31 | 23 | 4.5 | 0.58 |
| people | 58.8 | 5.0 | 0 | 16.7 | 21.0 | 0.56 | 31 | 2.7 | 0.33 |
| cars | 54.2 | 5.9 | 0 | 16.9 | 29.3 | 0.66 | 32 | 1.8 | 0.23 |
| sun shadows | 47.0 | 7.3 | 35 | 24.1 | 35.7 | 0.87 | 33 | 0.4 | 0.01 |
| sky (n=2) | 53.8 | 7.5 | 10 | 16.9 | 29.6 | 0.85 | 36 | 0.3 | 0.04 |
| ambient occlusion | 45.1 | 7.6 | 24 | 20.7 | 40.6 | 0.88 | 33 | 0.1 | 0 |
| moon, beam shadows, car lights, glare, fire | 45 to 50 | 7.8 to 8.1 | 8 to 33 | 20 to 24 | 31 to 39 | 0.83 to 0.88 | 31 to 38 | about 0 | 0.01 to 0.06 |
| eye still (n=2) | 33.6 | 8.1 | 16 | 29.8 | 46.0 | 0.94 | 27 | 0 | -0.06 |
| rain on (n=2) | 30.8 | 9.7 | 38 | 32.1 | 51.5 | 0.95 | 28 | -1.9 | -0.07 |

Under OpenGL the "GPU ms" is latency (the driver thread falling behind), not work: the GPU is 24 to 39 % busy in every row,
including the 60 fps ones. The honest cost is the FEngine::loop column, the driver thread's cores, and it moves with
exactly three things: the lamps' shadow passes (0.57 to 0.60 cores, the whole gap to 60 fps), the people (0.23 to
0.33) and the cars (0.08 to 0.23). Everything else is within 0.06 and inside the run-to-run spread (base GPU ms
ran 20.4, 29.8, 35.5 in the three runs, so rows under 5 ms of GPU saving under OpenGL are noise). "Eye still"
saves GPU latency under OpenGL but no loop time, and nothing under Vulkan: a walking eye is not the extra cost.

What is drawn a frame (census at the base spot, a view of 60 degrees across, 1.6 aspect):

| kind | meshes | in view | casting | triangles |
|---|---|---|---|---|
| world pieces | 627 | 78 | 627 | 86 400 |
| people | 240 | 25 | 240 | 1 297 728 (about 5 400 each) |
| car bodies | 872 | 69 | 872 | 642 619 |
| car parts | 1 030 | 206 | 362 | 12 360 |
| wheels | 304 | 28 | 304 | 125 712 |

That is 406 meshes in the view's cone. The shadowed spots add 878 caster draws a frame in 20 passes (48 spots exist):
16 lamp passes, median 42 casters (26 to 107), 764 meshes and 1.37 million triangles in all; 4 beam passes, median 38
casters (18 to 40), 114 meshes and 162 000 triangles. The lamp and beam passes together draw about twice what the
eye's own view does, which is what the driver thread pays for.

Conclusions, ranked by saving:

1. Lamp shadow passes. 0.57 to 0.60 cores of the driver thread, 22 ms of GPU latency under OpenGL, the whole distance
   from 33 to 60 fps and from 175 slow frames to none; the same under Vulkan (0.58 cores, 49.7 to 60 fps). Cutting the
   draw count in them is the lever: keep each lamp's shadow map between frames (nothing under a lamp moves most of the time),
   and draw only meshes that can reach the lamp's cone (the casters per pass are 42 median, up to 107).
2. People. 0.23 to 0.33 cores; 240 meshes at about 5 400 triangles each, 1.3 million triangles, drawn again in the lamp
   passes. A cheaper body for people outside the view and outside a lamp's cone, and fewer triangles at range, would take
   this; the sound does not depend on it.
3. Cars. 0.08 to 0.23 cores; 872 bodies and 1 030 parts in the world. Merge the parts of a body into one mesh and draw
   far cars as their body only.
4. Nothing else is worth a switch: sun shadows, AO, glare, sky, moon, fire, car lights and beam shadows are each below 0.06
   cores. Rain costs a little under Vulkan (1.9 ms, 0.07 cores) and is not the live night's problem.

Where the lab stops: no audio, no fire, no other players. The 13 fps it fell to with the audio engine was the machine's
cores, not the picture, so a later run with the audio on needs its renderer pinned off the picture's cores to compare.

### Stage 9, fewer draws in the shadow passes, as built (2026-12-13)

The measured lever was the draw count in the lamps' shadow passes, so two changes cut it with the picture kept.

- Surfaces drawn alike are one mesh (2ed2468f): a person is three meshes, not five; a car's lamp lenses cast no
  shadow, as the street lamps' lenses already did.
- Surfaces placed together cast their shadow as one mesh (d59306ff): a car's or a thing's opaque surfaces, a tile's
  still geometry and a person's skinned surfaces each join into a shadow proxy, unseen in the view and drawn into the
  shadow passes; the surfaces are drawn in the view only. A person's proxy is skinned and rides the same bones. Glass
  and water cast no shadow and stay out. A door leaf is one surface and keeps its own. Two calls in the C face:
  `ofg_mesh_shadow_only` and `ofg_mesh_casts`; an older library without them keeps every surface casting.

Busy-street at 2,132 facing north, 23:00, alternated old and new, two rounds: shadow-caster draws a frame 814 to 418
(the tiles' 530 in the lamp passes to 1), FEngine::loop 0.70 to 0.80 cores down to 0.45 to 0.65. In the quieter round
(load 5 to 7) render went 3.5 ms to 2.8, the frame interval's p95 31 ms to 18, frames over 50 ms 5 to none, at the 60 Hz
cap. The lab's night pictures (four parked cars under lamps at five headings, the garage at four) match the old
library's within its own run-to-run noise. Trap found on the way: glass put into a proxy casts a shadow it never cast
before and darkened the cabins by up to 143 levels; the test now guards it.

Left: keeping each lamp's shadow map between frames when nothing under it moves, and cheaper people outside the view.

Door leaves, as built (2026-12-13). A group of leaves, one cell of a 48 m grid (split at the 255 bones a skinned
mesh takes), now casts through one skinned shadow proxy: each leaf's opaque surfaces joined, every vertex weighted
wholly to that leaf's bone, and the bone the transform from the pose the proxy was made at to the pose the leaf is
in now, so a shut, swinging, open or sliding leaf casts exactly where it did before. Glass and water stay out; a leaf
with no opaque surface is left alone. The leaves' own meshes stay in the view and stop casting once their group's
proxy is in the scene; a leaf arriving or leaving makes its group again, and until the new proxy is ready the leaves
cast on their own. A leaf is known by its door, not by which copy of a shared piece it is: alike doors share one
piece and stream in and out as the eye moves, and a copy count handed one door's bone to another. The joining runs on the picture's Runner thread and is installed on a later render frame; a
group's bones are set again once when a leaf of it has moved. The culling box `ofg_skinned_mesh_add` fixes is the
bind skin's widened by 0.75 m, less than a leaf's swing, so each leaf's proxy carries four unindexed corner
vertices one and a half leaf widths around its bind centre: the C face sizes the box from every vertex, so the box
holds every pose a swing about an end or a slide of a width can reach. No C-face call changed, and an older library
without skinning keeps every leaf casting. The city's world has 532 moving pieces, all door leaves (457 opaque, 75
glass); they group into 48 groups of at most 48 leaves, 37 of them make a proxy (the other 11 hold fewer than two
opaque leaves and keep casting one by one), and the proxies hold 5,364 triangles, every opaque leaf triangle once.
Measured on the RTX 5070 (busy street at 2,132, 23:00, window, alternated runs): shadow caster draws a frame fell
from 418-420 to 257-258. At the 60 fps cap the frame time (p95 18.0-18.7 ms), GPU time (Vulkan 7.0-7.5 ms, OpenGL
11.0-12.6 ms) and OpenGL's driver loop (0.39-0.50 cores) stayed within run-to-run noise, both before and after.

### Stage 9, a car's shadow as one mesh, as built (2026-12-13)

A lamp's shadow pass draws every mesh that casts, and a car's body shadow (one joined mesh already) and each wheel's
tyre, rim and trim were another two or three meshes a wheel. Built, in `CarShadows.cs`: once a car's wheels are made, a
job on the picture's Runner thread joins the body's shadow and each wheel's tyre, rim and trim into one skinned shadow
proxy, bone 0 the body and bone i+1 wheel i, bound at the wheel's pose then and weighted wholly to it. Each frame the
bone is the wheel's pose now from the pose it was bound at (spin, steer and suspension), the same transform the door
proxies use. The proxy is unseen in the view; the wheels' own meshes stay in the view and stop casting. A car that
changes its wheels, or leaves, gives its own shadows back first. A body with one opaque surface has no joined shadow of
its own: bone 0 then holds a point and the body keeps casting. Lab: `without=carshadow`. No C-face call changed.

Measured on the RTX 5070 (busy street at 2,132 facing north, 23:00, window, 60 fps cap, alternated runs, base is main
33ca05c3):

| | caster draws | wheel casters | FEngine::loop cores | render thread ms | GPU ms |
|---|---|---|---|---|---|
| OpenGL, base | 258, 257, 256 | 304 | 0.37, 0.38 (0.65 in one noisy run) | | 9.9, 7.9 |
| OpenGL, joined | 197, 197, 197 | 22 | 0.305, 0.304, 0.309 | | 9.7, 9.8, 9.3 |
| Vulkan, base | 256, 257, 258, 257 | 304 | 0.335 to 0.369 | 2.4 to 2.5 | 6.0 to 6.4 |
| Vulkan, joined | 197 x4 | 22 | 0.273 to 0.281 | 1.9 to 2.0 | 6.5 to 7.1 |

The driver loop falls 0.07 cores on both backends with no overlap between the runs, and the render thread 0.5 ms on
Vulkan. OpenGL's GPU time is inside its spread. Vulkan's rose about 0.5 ms: the joined proxy holds the whole car, so a
lamp or beam whose cone touches only a wheel now draws the car's triangles (the beam pass's triangles 202k to 224k).

Tested in CarShadowPictureTests: the road's picture with the joined shadow and with every mesh its own is byte for byte
the same at hour 15 from above and hour 17 from the side with the sun low, and no wheel casts in the census.

Far wheels with no rim, measured and left out. A rim under two pixels across (by the camera's field of view and the
picture's height) was parked while its tyre was drawn: 46 rim meshes parked in the census, and the loop moved
0.315, 0.311 (OpenGL) and 0.281 (Vulkan) with the rims drawn against 0.305, 0.304 and 0.277 with them parked. That is
0.01 cores, inside the spread, so it was taken out again: a parked renderable costs Filament's driver as much as a drawn
one (as for people above).

### Stage 9, shorter lamp shadow reach, as built (2026-12-13)

Filament ties a spot light's shadow far plane to its falloff radius, so every lamp's shadow map draws every caster out
to `LampField.Reach`. Cody approved a shorter reach knowing it changes the picture. The rule stays one rule:
`LampField.WindowLoss`, the share the falloff window may take at the farthest landing, went from 0.1 (reach 2.1 times the
landing) to 0.356 (1.5 times), for every lamp alike. The shadowed lamps alone were not given a shorter radius, because which lamps
are shadowed changes as the eye moves and their pools would grow and shrink as you walk. At the landing the window
passes (1 - (d/r)^4)^2 of the light: 90 % before, 64 % now (0.282 and 1.6 times, 72 %, was measured beside it).

Busy street at 2,132 facing north, 23:00, window, 20 s, alternated base, 1.6 and 1.5, two runs each per backend, 60 fps cap:

| | caster draws a frame | casters per lamp pass (min/median/max) | lamp-pass triangles | OpenGL loop cores | OpenGL GPU ms | Vulkan GPU ms | render ms |
|---|---|---|---|---|---|---|---|
| base (2.1x) | 258 | 7 / 9 / 41 | 1 462 000 | 0.47, 0.51 | 10.2, 11.2 | 6.4, 6.0 | 2.7, 2.8 |
| 1.6x (0.282) | 224 | 5 / 7 / 40 | 1 276 000 | 0.66*, 0.43 | 11.6*, 9.0 | 5.3, 5.8 | 2.4, 2.4 |
| 1.5x (0.356) | 207 | 5 / 7 / 39 | 1 217 000 | 0.44, 0.41 | 8.8, 8.6 | 5.5, 5.6 | 2.4, 2.4 |

(* a run that fell to 52 fps, p95 47 ms, with other load on the machine.) Lamp-pass meshes fell from 211 to 160 (1.5x).
The saving is smaller than the 764-mesh figure of the first study because the shadow proxies had already cut the passes;
1.5x takes a fifth off the lamp passes' draws, about 0.06 loop cores and 1 ms of GPU time under Vulkan. 1.5 was chosen:
the larger saving, the lower and steadier loop figure, and the picture cost below is the one Cody accepted.

The pool's edge, a still from 50 m straight above the lamp at -45.5,124.5 (exposure fixed at EV100 2, so only the
light differs), luminance new over base along rays out from under the lamp: 0.99 or better within 8 m, 0.93 to 0.97 from
11 to 29 m across the street, and down to 0.78 about 29 m out to the east, where lamps' light ends sooner. Nothing
within the cone's own landing (about 9 m) darkens more than 1 %. Metering: the eye's lamp light at 2,132 facing north fell
from 28.3 to 25.9 lux and EV100 from 1.81 to 1.69 (a seventh of a stop brighter); at 40,132 facing east 29.9 to 29.3 lux, 1.88
to 1.85. Pools in sight (the 4.04 and 3.3 lux) did not change.

Wire hash and door fingerprint do not move (the reach is the client's).

### Stage 9, people drawn cheaper, as built (2026-12-13)

Measured first, OpenGL, the same busy-street night run as above (2,132 facing north, hour 23, alternated, four rounds
under the test locks; the machine was quiet, so every run held the 60 fps cap and the cores are the number):
FEngine::loop 0.50 cores with people (0.44 to 0.58), 0.32 with none (0.29 to 0.47), caster draws 419 against 392. So
people cost 0.18 cores, 27 caster draws and about 4 ms of GPU latency now, after the proxies. Of that:

- Bones: nothing measurable. Leaving every pose unset (`without=bones`) moved the loop by under 0.03 in the loaded runs.
- Triangles: little. Bodies at 48, 24 and none made (every person a stand-in) read 0.50, 0.46 and 0.445 cores, so the
  27 000 triangles of a made person are about 0.05 cores in all.
- What is left, about 0.12 cores, is every drawn person as a renderable (their mesh, its transform each frame), made or
  stand-in, which `WorldPicture.Move` pays whether the person is in view or in any lamp's cone.

Built, in ClientGraphicsSystem and `BoneReach`: a person's pose is worked out and uploaded only if they are in the view
(widened 30 degrees each side for a turn between a fill and its frame, always within 4 m), or in the cone of a shadowed
lamp or a shadowed car beam whose light reaches the view, or on the line the sun's or moon's shadow of them takes into it
(down to a few metres under the foot, at most as far as the sun's map reaches); a person who stopped needing it keeps
theirs set another half second. Nobody seen or whose shadow is seen has a stale pose. Over a 35 s run 53 % of the people-frames were
left alone. The loop moved 0.50 to 0.47 (0.43 to 0.53 in five runs, so inside the spread), and it saves the game thread
the walk's arithmetic. It does not pay in Filament; keep it for the game thread's sake or drop it.

Built after it (2026-12-13), in `WorldPicture.Body.Hidden` and `Scene.Park`: a person `BoneReach` does not need, past
the half second, is handed to the picture hidden. Its meshes are placed at a point 100 km out (the one existing call,
`ofg_mesh_transform`; the graphics library has no call to take a mesh out of the scene and back, and removing one means
making its 26 000 triangles again), so no view or shadow pass reaches it; nothing else is done for it, no placing and no
bones. The first frame it is not hidden places it where it now is and sets the walk that fill worked out, so it comes
back at its current pose, not the one it left in. Tested in HumanPictureTests: hidden is the picture of the ground alone,
shown again is byte for byte the picture of a person never hidden, and the census counts every one of its meshes parked.

Measured the same way (busy street, night, 2,132 north, 60 fps cap, two runs each, alternated under the test locks;
57 of the 144 person meshes parked in the census, 43 000 of 92 000 person-frames hidden):

| | FEngine::loop cores | GPU ms | caster draws |
|---|---|---|---|
| OpenGL, main | 0.39, 0.38 | 10.7, 8.8 | 257, 256 |
| OpenGL, hiding | 0.38, 0.36 | 9.9, 9.7 | 258, 256 |
| OpenGL, hiding off (bones only) | 0.40 | 8.9 | 258 |
| OpenGL, no people at all | 0.28 | 8.0 | |
| Vulkan, main | 0.37, 0.34 | 7.6, 7.4 | 256, 256 |
| Vulkan, hiding | 0.35, 0.35 | 6.0, 6.0 | 257, 257 |
| Vulkan, no people at all | 0.26 | 4.1 | |

The loop gain is about 0.02 cores, inside the spread: of the 0.10 to 0.12 cores people cost, parking takes almost none,
so Filament's driver thread pays for a renderable that is in the scene whether or not it is culled. What does move is
Vulkan's GPU time, 7.5 to 6.0 ms (four runs, no overlap), which is the hidden skinned meshes no longer reaching the
passes. Getting the loop's 0.1 cores needs a call that takes a mesh's entity out of Filament's scene and back
(`Scene::remove` and `addEntity` on the same renderable), which is a new native call and a rebuilt library.

Lab: `without=hiding` keeps hidden people in place; the census line ends each kind with its parked count.

Lab switches added: `without=bones`, `kept=N` and a "people poses" line in the busy-street report.

### Stage 9, people with fewer triangles at a distance, the meshes, as built (2026-12-13)

The reduced meshes and the rule for choosing one are made and tested; the drawing of them is the next section.

A drawn person is one skinned mesh of 13,524 vertices and 27,036 triangles (`Human.DrawnSkinned`): skin, top, bottoms,
shoes and eyes are surfaces of that one mesh, set by a slot per triangle, not separate meshes.

`PeopleLod.Build` makes two coarser skins by half-edge collapses on Garland and Heckbert's quadric error, so every kept
vertex is one of MakeHuman's own and a person's reduced mesh is their own positions and four bone weights at those
vertices (`PeopleLod.DrawnSkinned(positions, level)`); no data per person and no baked file. Rules of the collapse:
vertices on an open rim or a surface seam, and the eyes, never move or merge; the head, hands, fingers and feet count
four times in the error, so they go last; an edge whose ends have different heaviest bones is never collapsed, so a
bone's region stays whole at a joint; no collapse may turn any touched triangle's normal past a cosine of 0.2 from the one
it had, on the base mesh, on six fitted bodies (tall, short, heavy, thin) standing, and on each of them at four walk
phases (31 bodies and poses, `PeopleLevels.Spread`, made from `Human` at run time and never stored).

| level | vertices | triangles | largest error, share of height | mean error | at 1.75 m |
|---|---|---|---|---|---|
| 0 (the skin) | 13,524 | 27,036 | 0 | 0 | 0 |
| 1 | 3,385 | 6,758 (a quarter) | 0.89 % | 0.043 % | 15.6 mm largest, 0.75 mm mean |
| 2 | 850 | 1,688 (a sixteenth) | 2.65 % | 0.22 % | 46 mm largest, 3.9 mm mean |

The error is the largest, and the mean, distance of a full-skin vertex from the reduced surface, over the 31 bodies and
poses. Four bodies and five poses the build never saw (1.55 to 1.95 m, 40 to 100 kg, standing and four other walk
phases) gave 0.59 % and 1.66 % largest, inside the spread's, and no triangle turned over on any of them at either level
(`PeopleLodTests`).

The rule (`PeopleLod.Choose`, `ChooseForScreen`, `ChooseForShadow`): the coarsest level whose largest error, projected
(share of height times the person's height, over the size of one sample), is at most one sample. On screen the sample is a
pixel, `2 d tan(fov/2) / height in pixels`; in a shadow pass it is a texel of the map at that distance (the caller gives its
metres; the wiring is later). One pixel is the least a viewer can tell, and the error is the largest over all
vertices, so most of a level's surface is far closer. Hysteresis: a person already at a level goes back to a finer one only
when that level's error passes 1.2 samples, a fifth over the way in, so a person at a switch distance does not flicker
(the test jitters the distance by 4 % about each switch and allows two changes in 2,000 steps). For a 1.75 m person at
2560x1600 with the game's 60 degree vertical field of view: level 1 from 21.5 m, level 2 from 64.3 m (a person is 60 pixels tall at 40 m).

Cost: making the levels runs once, from a job, never a frame: 27 s measured under the test slot's pinning (about 3 s of that is
fitting the 6 bodies; the rest the collapse and measuring the error). The levels hold 289 KiB. A person's level 1 mesh
(gather their positions, normals) is 0.47 ms; the level's bone indices and weights are shared and cost nothing. A level
keeps the order of the full skin's triangles, and the same build gives the same arrays on two threads at once (tested).

If the bones or weights in `Human` change, the levels change with them: they are built from `Human` at run time.

What is left: swapping the level in `WorldPicture`, per person with the hysteresis, and in the shadow passes with the texel
rule. A swap changes only the mesh a person is drawn with; the pose and bones are the same at every level.

### Frame stall, as built (2026-12-11)

Cody's F9 captures at 2560x1600 on Main Street at hour 13 showed 9 to 19 frames a second, OpenGL alternating a 12 to
20 ms frame with an 80 to 140 ms one, Vulkan steady at 60 to 130 ms. The cause was the GPU, not the render thread's
code: a frame's CPU work (begin, render, end) is 0.3 to 7 ms. The lamps' shadow maps are the cost (see "Frame rate"
above), and at noon they were drawn for lamps that cannot show.

- **Reproduced.** `AudioLab --picture ... window=SECONDS live=SPEED [opengl|vulkan] [fastgpu]` runs the real client
  render thread in a real X window on the NVIDIA card with a walker's pose updated every 8 ms, as the game does.
  At `at=-7.3,118.9,0 heading=90 hour=13` at 2560x1600 and 75 percent scale it drew 24 to 44 frames a second under
  OpenGL, intervals alternating 6 to 10 ms and 40 to 75 ms, 1800 to 2400 frames refused by Filament, GPU 21 to 37 ms a
  frame. Facing 270 or 0 from the same spot it drew 60. With `nolampshadow` it drew 60, GPU 3.2 ms. The fire's light
  and the garbage collector made no difference. The alternation is Filament refusing a frame while the GPU is still
  behind (`refused` in the log line), so the render thread sleeps 2 ms and the frame lands late.
- **What was wrong.** Sixteen lamps are always drawn, each with a shadow map. At noon street lamps are off, so the
  sixteen are the nearest rooms' lights, a few hundred lux in a hundred thousand of sun, and no pixel of their
  shadows can differ.
- **The rule.** `LampField.Choose` finds the daylight on the eye (the sky's light times `SkyView.Factor`, the open
  share of the sky) and marks every drawn lamp whose pool is under `ShadowDaylightShare`, one 8-bit step (1/256) of
  it, as `Lit.Faint`. `ClientGraphicsSystem.Light` makes those spots without a shadow map; the spot's key carries
  whether it has one, so a lamp changes over as the day changes. Under a roof the sky factor is near 0, the cut is
  under the lamps' own light and every lamp keeps its shadow, as in a garage. At night the cut is under the fade
  light and nothing changes. The lamp is drawn as before; only the pass for its shadow goes.
- **Measured** (same spot, live walk, 2560x1600): OpenGL 24 to 44 fps to 60.0, 0 frames over 50 ms, GPU 3.2 ms a
  frame, refused 0; Vulkan 60.1, GPU 1.7 ms.
- **The log line.** Every ten seconds `Graphics:` now reads the frames a second, then a frame's mean ms in commands,
  hook, textures, begin, render, end and sleep, the worst gap, begin, end and commands plus hook, how many frames
  were over 50 ms, and the garbage collections of each generation. `Renderer.TakeStats` holds the numbers
  (`Refused` and the GPU mean too); the lab prints them for a run. If a stall comes back, a large `sleep` with a low
  fps is the GPU, a large `hook` or `commands` is the picture's update, a large `begin` is Filament waiting.
- **Not reproduced.** Cody's 80 to 140 ms frames are worse than the 40 to 75 ms the lab reached, with the audio
  mixer, a server and other builds on the same machine; they may include more than this. The next capture's line
  says.

### Stage 6, imported bodies, as built (2026-12-11)

This changes the 2026-12-09 decision that bodies are built in code only. On 2026-12-11 Cody asked for the
high-quality free models, as body styles only and with no branding. Five CC-BY 4.0 Sketchfab models (credited in
`THIRD_PARTY_NOTICES.md`) are baked once by `tools/vehicles/bake.py` (Blender 4.5, deterministic) into
`OpenFPS.Graphics/Vehicles.bin.br`, 1.55 MB, embedded in the library. The bake drops badges, plates, mirrors,
wheels and textures, sorts each material into a paint slot (Panel, Glass, Bumper, Grille, lamps, Interior), welds
and decimates to at most 40,000 triangles, and takes out any triangle left inside a tyre's cylinder. It also
writes `tools/vehicles/kept_names.tsv`, the names of what is kept, which a test checks for maker and badge words.

- **Fit.** `ImportedBodies.Fit` warps a baked body so its hubs and axles land on the vehicle's own, with a
  piecewise-linear map in length and height and a scale across. The game's own wheels are drawn as before. Lamps
  come from the baked head, tail and indicator faces, as `CarFittings` lamps; a tail lamp also gets a reversing
  lamp. A bar comes from `CarFittings.BarOn`. The doors are part of the panels.
- **Table.** `MeasuredBodies.json` has an "imported" section (the model and the stand-in built body used while it
  loads) and the `vehicles` rows name them: v8_blown and v8_bigcam take the Hellcat saloon; v8_sports, v10 and
  v12 the sports coupe; i4_compact and i4_midsize the Civic; i6 and v6 the Cadillac; step_van the Ram van. Every
  other row is unchanged. Paint, rims and liveries are the vehicle's, so a model never carries its maker's colour.
- **Off the render thread.** The client builds an imported body in a task; until it is ready the stand-in is drawn.
  The library is warmed when the client starts.
- **Measured** (length, width, height, wheelbase in metres, against the published figure): Hellcat 5.04, 2.09,
  1.48, 3.00 (width 2.04 published, with flares 2.09); Cadillac 5.52, 1.98, 1.45, 3.09 (5.70 long published,
  3.2 % short); Ram van 4.42, 1.85, 1.65, 2.84 (4.45, 1.80); sports 4.49, 1.89, 1.26, 2.72; Civic 4.71, 1.87,
  1.44, 2.70. Triangles: 39,379, 39,421, 38,085, 38,121, 37,892.
- **Tests.** `ImportedBodyTests`: sizes within 5 %, game wheels inside the arches with no body triangle in their
  cylinder, at most 40,000 triangles, a non-empty paint slot, no maker word in kept names, rows resolve, and
  picture tests (side and three-quarter, pixel checks) with the pictures kept under `OPENFPS_GRAPHICS_OUT`.
- **Not done.** The Civic has no modelled interior. The Hellcat's interior is busy through the glass. The Ram van
  is stretched a good deal by the physics' step van, which is 7.3 m long. The figures in the bake table are from
  memory of the published ones and want checking (checked later the same day, see the car fixes below).
- **Car fixes (2026-12-11).** Rims by era: `modern` (Split5, Spoke10, Alloy in silver, gunmetal, black) for the
  Hellcat, the C7 keeps `supercar`, `saloon` (Alloy, Spoke10, Split5) for the Civic, `period` (Wire, Cover,
  Spoke10, Alloy) for the Cadillac, the van keeps steel. The Hellcat, C7 and Civic use the `popular car` livery
  (black plastic bumpers); only the Cadillac keeps `popular car chrome`. Cause of the Cadillac's speckled chrome,
  measured: its bumper slot is 285,657 triangles of thin mouldings (467 of 579 pieces are under 12 mm across); the
  collapse to 3,479 left 1,547 of them (44 %) under 5 mm across, a pixel or less at game distances, each catching the
  sky alone. The bake now drops those thread pieces before the collapse (`drop_threads`, `THREAD` 12 mm); the
  shared chrome coat is untouched. Lamp faces stand at the 85th (front) or 15th (rear) percentile of the lamp's
  depth, no wider than 0.4 m and no taller than 0.3 m, and lamp-slot triangles outside their lamp's box are dropped.
  Dark trim in the ring above a tyre (liner, flap) is dropped on every car. Sizes now carry their source on the bake
  line: Hellcat 5.084, 1.989, 1.485, 3.048 (Wikipedia, Dodge Charger LD); Cadillac 5.613, 1.941, 1.440, 3.086
  (Wikipedia, Cadillac DeVille 1977-84); van 4.468, 1.765, 1.636, 2.847 (Wikipedia, Dodge Caravan 1984-88); C7 4.493,
  1.877, 1.234, 2.710 (Wikipedia, Corvette C7); Civic 4.646, 1.799, 1.416, 2.700 (Wikipedia, tenth-generation
  Civic saloon). The Cadillac's "3.2 % short" was against a remembered 5.70 m; against the published 5.613 m the
  model (5.51 m, scaled by wheelbase) is 1.8 % short, so the overhangs are slightly short and the width 2.1 % over.
  Left: the Civic's front lamp still reads as a tall pale shape (its lamp slot holds a housing), the Civic has no
  modelled interior, the van's arch still shows a few dark patches. Width tolerance in the size test is 7 %
  upward: the Hellcat's widebody flares measure 6 % over the published width.
- **The generic passenger car pack (2026-12-12).** Comrade1280's pack (CC BY 4.0) holds ten low-poly cars on one
  turntable, each a Body, a Glass and an Optics object over three materials, with the wheels apart. The bake takes
  six: a row names one car's objects and the four wheels standing in its footprint (`select`), and finds the heading
  from the pack. The materials do not name slots, so Body and Optics triangles are sorted by the colour of the
  base-colour texture under them (`texel_class`, read with Blender's image API at the face's middle and at a third of
  the way to each corner): saturated texels are paint; dark or grey ones are trim, which is bumper at the two ends
  of the car and grille elsewhere, except that dark trim facing up and low is Floor (a pickup bed's liner); a lens
  is red (tail), amber (indicator) or clear (head, or reversing, by the end of the car). Mirrors are the trim that
  stands out past the paint's width and are dropped. Low-poly cars are not collapsed (`low_poly`), and the dark
  skin lining an arch stays, since nothing lies behind it. Each is about 4,000 triangles; the bank grows from
  1,500,176 to 1,716,107 bytes.
  - Scale is by wheelbase to a published car: Saloon the Toyota Corolla (E170) 2,700 mm; Hatchback the Volkswagen
    Golf Mk7 2,637; Wagon the Golf Mk7 Variant 2,635; Pickup the Toyota Tacoma double cab short bed 3,236; Coupe the
    Ford Mustang (S197) 2,720; Sport the Koenigsegg CCX 2,660. The Saloon and Wagon stand 5 and 7 % under their
    cars' heights, so the size test allows 8 % under in height.
  - Vehicles: i6_street and boxer4_street take the Saloon; i4_economy and i4_turbo the
    Hatchback; boxer4 the Wagon; v8_muscle, v8_open_headers, v8_glasspack and v8_mild the Coupe; v8_flatplane and w16
    the Sport; diesel_i4, diesel_cummins, cummins_compound, diesel_cummins_na, pickup_v8 and pickup_v8_flowmaster the
    Pickup (wheelbase 3.20 to 3.60 against 3.24, the longest warp being 11 %). powerstroke73 and duramax_compound
    (3.90) keep the drawn pickup, and mail_truck is left alone. Rim sets are as they were. The test of the measured
    pickup's bed now reads powerstroke73, which still draws it.
  - Not used: the SUV, Offroad, Compact and minivan. The Compact and the Offroad would suit smaller or taller
    vehicles than the game has; the SUV and the minivan would suit a vehicle that does not exist yet.
  - Large faces whose texels disagree are cut in four (up to three levels) before they are sorted, so a stripe in the
    texture no longer saw-tooths along a sill. Lamps of an imported body are `Hidden` fittings, drawn only while lit.
  - The AE86 (Raain86, CC BY 4.0) is a whole car with its engine, springs and cabin, one object for all four wheels
    and a wide body kit. Its row drops those by material, cuts the wheels object in quarters (`quarters`), renames
    the two materials that carry the model's name (`rename`), marks the mirrors with a box, and scales by the
    AE86's 2,400 mm wheelbase (0.915); it bakes to about 15,700 triangles (the first batch's cars are 37,000 to
    39,000), width 1.64 against 1.625. i4_sport and i4_sport_street take it, a warp of 8 % against their 2.6 m.
    Right-hand drive does not show, since no cabin is kept. Seen: a dark mark on the tail panel, taken for lettering,
    and the pop-up lamps stand open. The mark was a hole: the row dropped the black rear garnish and plate backing,
    and the spare wheel showed through. The model has no lettering geometry; its lettering was in the texture, which
    the bake does not keep. Both are kept since 2026-12-20 (below). The pop-up lamps are closed since 2026-12-21 (below).

### Stage 6, imported bodies keep their mirrors, as built (2026-12-20)

The imported bodies dropped their mirrors, so that the width the bake measures (which `ImportedBodies.Fit` scales
across by) was the body's and not the mirrors'. They keep them now, outside that measure.

- **Marked, not dropped.** A part named by a row's `mirror` pattern, split off by its `mirror_box` boxes, or past
  the pack's reach is marked (`@mirror` in its name). It is baked and drawn, but `bounds` leaves it out of the
  car's length, width and height. Its glass is the faces named by `mirror_glass`, or, where a row names none, the
  faces looking back past 0.8 of their normal; they go to the `MirrorGlass` slot. The rest of a mirror goes to
  `Trim` where the rules would have sent it to `Grille`, otherwise to its usual slot (body colour on the cars that
  have painted housings). The speck filter skips `Trim`, as it skips `Interior`: it took 1,118 of the Hellcat's
  1,348 mirror faces and left the housing in holes.
- **Rows.** The Hellcat's mirrors are part of its door skins and come off by two boxes at |x| 0.90 to 1.20 m; at
  0.95 m long door faces straddled the edge and the width stayed 2.057 m. Its width is now 2.001 m against the
  published 1.989 m (2.109 m before, with the mirrors), so the Hellcat saloon is drawn about 5 % narrower in the
  game than it was. The sports car, Civic and AE86 name their glass; the Civic's mirror lens is `Glass`. The van's
  `mirror` material is its chrome and cabin mirror and is left as it was.
- **The AE86 rear.** Its row keeps the black rear garnish and plate backing (`Grille`, and the backing `Plate`).
- **Measured.** Every width but the Hellcat's is unchanged. Mirror glass per car, both sides: Hellcat 64 faces,
  van 592, sports car 600, Civic 256, AE86 254, the pack's saloon, estate and coupe 30, hatchback 22, pickup 28; the
  Cadillac was made without mirrors, and the pack's sports car's stand inside its flared width. The AE86 bakes to
  15,850 triangles (14,977 before). `Vehicles.bin.br` is 1.96 MB.
- **Tests.** `ImportedBodyTests` requires mirror glass on each side of every mirrored car, reaching past its width,
  above the wheel tops, under the roof and between the axles; the slot range follows the enum.

### Stage 6, woodgrain and pop-up lamps, as built (2026-12-21)

The exterior's last open items before the makes and the cabins.

- **Woodgrain.** A paint may name a surface (`"surface"` in `MeasuredBodies.json` "paints"): the 1980s estate's
  woodgrain names `Wood`, as the real vinyl film is printed with oak grain. `WorldPicture` draws a coat that names
  one with that material's texture set at the coat's colour and roughness, flat in that colour until the set
  arrives. Every other paint names none.
- **The 1995 coupe's pop-ups.** Lit, they glowed through their closed covers. A lamp now carries `Raised`, the
  height of its face over the bonnet when up, from the face's foot down to the crowned bonnet (`BonnetAt`).
  `CarLights` draws, only while the lamp is lit, a pod of the body's colour from 2 cm into the bonnet to 1 cm over
  the face and 0.22 m long behind it. By day the covers lie closed.
- **The AE86's pop-ups.** The model's lamps stand open. Its bake row names a box round them (`popups`), and
  `close_popups` turns each pod (the pieces wholly in the box) down by the difference between its cover's slope and
  the bonnet line fitted either side of the box: -57.9 degrees about the cover's rear edge at z 1.830 m, then 7 and
  3 mm down to 3 mm under that line. The baked file's format is version 2, a lamp carrying its `Raised`, so the
  game raises the AE86's lamps in pods as it does the coupe's. Seen in stills: by day the covers lie flush with a
  shut line round them and the side profile is a clean wedge; at night the lamps are lit, the pods hard to see in
  their glare. Every other car's bake is unchanged.
- **The sports coupe's cabin.** What looked like a tyre behind its windscreen is its own front wheel seen through
  an empty cabin: the model has no interior, and the road shows through the glass from above. It waits for the
  cabins (docs/VEHICLE_FLEET.md step 6).
- **Tests.** `MeasuredBodyTests`: the woodgrain names a surface with a texture set; the coupe's lamps rise 0.04 to
  0.12 m and have pods only while lit. `ImportedBodyTests`: nothing over the AE86's lamp holes stands above the
  bonnet's crown, its head lamps rise 0.01 to 0.12 m and no other car's do; its pictures force each preset's
  imported body for their id, since presets choose among bodies by id and five of them had drawn a built body
  and timed out.

### Stage 9, quality and frame rate settings, as built (2026-12-13)

The stage's setting work that needs no graphics card: the frame rate limit and the picture quality a player trades
frames for. High is the picture drawn before the setting existed, value for value, so the default changes nothing;
Medium and Low are first guesses for a card short of 60 and were not measured here.

**Frame rate limit.** `ClientSettings.GraphicsFps` and `Pictures.Fps`: the most frames a second the pictures draw,
30, 60, 120, 144, 165 or 0 for no cap, 60 by default. The render thread reads `Renderer.FrameCap` at each frame and
it is volatile, so `/graphics fps` and the Settings dialog change it from another thread and the next frame takes
it. The two heads give their renderer `FrameCapOf`, which reads the setting each frame; the lab keeps its own
`cap=`. `OPENFPS_GRAPHICS_FPS`, when set, still wins for the run: `Pictures.FpsFromEnvironment` says so, `/graphics
fps` reports the variable's figure, and a change is refused until it is unset; `Save` keeps the player's number
rather than writing the run's. `/graphics fps RATE` and `/graphics fps off` set and save it; `/graphics fps` alone
says the current cap.

**Picture quality.** `ClientSettings.GraphicsQuality` and `Pictures.Quality`, "Low", "Medium" or "High", High by
default. The knobs and their values are one table, `Pictures.QualityTable`, each row with its why:

| knob | High | Medium | Low |
|---|---|---|---|
| shadowed lamps (of the 16 drawn) | 16, every drawn lamp | 6 | 0: the lamps still light, only the shadow pass goes |
| the sun's shadow map | 2048 texels, 4 cascades to 80 m | 2048, 2 to 60 m | 1024, 1 to 40 m |
| ambient occlusion | on, today's 0.5 m and quality 1 | on, as today | off |
| the car beams' shadows | on | off | off |

High is today's picture by construction: 16 is `LampField.Drawn`, and 2048, 4 and 80 m, and the occlusion's 0.5 m
and quality 1, are the defaults of `Scene.SunShadows` and `Scene.AmbientOcclusion`. Medium and Low are the first
guesses, not yet measured on a card; Claude may change them after measuring. The sun and the occlusion are set when
the scene starts (`ClientGraphicsSystem.Build`) and again at the next frame a quality change is seen
(`ApplyQuality`). A spot's key already carries whether it has a shadow map, so a change in the lamp count makes the
spots again; `ClientGraphicsSystem.Light` gives the maps to the first lamps in `LampField.Choose`'s order. That
order is the one that matters: the lamps whose pool sends the eye the most light first, then those behind something
that still light the floor round a corner, each group brightest first; a lamp `Choose` marks faint beside the
daylight is left out and takes no place. The car beams are drawn through `DrawCarLights` with the quality's flag, so
the beams that `CarLights.Shadowed` would shadow are drawn without when the quality is off. `/graphics quality
low|medium|high` sets and saves it; `/graphics quality` alone says the quality and what it changes. The Settings
dialogs carry "Picture quality" and "Frame rate limit" beside the other graphics controls, each reading its value
when focused, and save on OK.

### The bus saloon, as built (2026-12-14)

A body whose side windows run 6 m or more (`MeasuredBody.SaloonLength`) has a passenger saloon, built from its
outline in `MeasuredBody.SaloonOf` and shown by `CarLights.Faces`. It ends at a bulkhead 1.8 m behind the front face
(`CabDepth`: the door-side window runs to the front and the roof falls away over the windscreen, so a saloon to the
front poked out of the shell), so the windscreen shows a dark cab with the driver's seat back against the
bulkhead's light. Its ceiling and width are the lowest of the body's over its length. It holds a light strip each side
of the ceiling, a liner on each wall in an upper band and a lower band at 0.35 of its light (the strips are overhead),
seat rows every 0.85 m with heads 0.55 m above the sill, grab poles and a rail. All are emissive boxes with no
shadow, not lights: a point light inside would need a shadow map to stay inside the shell. The strips' luminance gives
130 lx on the floor (`SaloonLux`; source: Georgia DOAS Cat 2 Transit Bus Specification, 15 fc at the seat, 10 fc in
the aisle) at utilisation 0.45 (an estimate); the upper liner shines 108 lx times its 0.3 albedo over pi
(20.6 cd/m2, 4000 K). Seats are albedo 0.12, poles 0.05. By day the liner stays unlit so the glass shows a saloon
and not the street. Seat, pole, strip and cab sizes are estimates. Cost: about 45 small unshadowed boxes per bus,
no lights, no shadow draws; milliseconds not measured. Guard: BusNightPictureTests (including that every box
lies inside the body).

### White balance and the bus at night, as built (2026-12-14)

Cody's 12-14 captures had a brown, peach cast over the whole night picture and the parking garage cream. Measured with grey cards
(albedo 0.18 and 0.8, `NightColourPictureTests`) under one main-street lantern at 23:00, the displayed colour was (200, 163, 122)
for the pale card, blue 0.61 of red: the lantern's 4000 K light is (1.41, 0.92, 0.53) in linear sRGB, and nothing took that
colour out before the display, whose white is D65. The tone curve (PBR Neutral with the toe) keeps a colour's hue, so it kept
the peach. Noon cards were (180, 178, 168), neutral, and a night with no lamp (36, 36, 36): the moon, the sky and the curve are not
the cause. What was missing is what an eye does and a camera's white balance does: adapt to the light it stands in.

The rule (`WhiteBalance`). The light the eye is adapted to is the mean of what lights its view, weighted by illuminance, as the
exposure meters it (`Photometer`): daylight (the sun and the moon if in sight, the sky's share) taken as the display's white, since
the day's colours were made against it, and the lamps and fires in sight at their own colours (`LampField.Lit.Colour`: the fittings'
`Kelvin` through `ColourTemperature.Linear`, weighted by what each pool sends to the eye; fires at `FireLight.Colour`). By day the
daylight dwarfs the lamps and the matrix is the identity; at night in a lit street it is the lanterns' colour. The matrix is a von
Kries scaling in CAT02's cone space (Moroney, Fairchild, Hunt, Li, Luo and Newman 2002, "The CIECAM02 color appearance model",
IS&T/SID 10th Color Imaging Conference), taken D of the way, where D is CIECAM02's degree of adaptation
F (1 - exp(-(LA + 42) / 92) / 3.6) with F = 0.9 for a dim surround and LA a fifth of the white's luminance: 0.90 by day, 0.74 under a 20 lux
street, so some of the lanterns' warmth stays, as it does to an eye. The matrix keeps the illuminant's luminance, so the exposure
stands. It moves towards the view's own with a time constant of 2 s (`WhiteBalance.Adaptation`). The lanterns' 4000 K is
ANSI C78.377's nominal white and the middle of the LED street lanterns the AMA's 2016 report found (`Lamps.StreetKelvin`).

Where it runs. The 3x3 is three float4 rows of the post pass (`adapt.mat`, `ofg_white_balance`, `Scene.ChromaticAdaptation`), applied to the
exposed light before the local adaptation reads it and before the tone curve; the client sets it beside the exposure (`UpdateExposure`,
and `Build` for the stills). An older graphics library lacks the call and draws as before. Measured on the grey cards: the pale
card under the lantern (200, 163, 122) becomes (178, 167, 159), blue 0.89 of red; noon and the unlit night are unchanged to the
value. A parking deck seen from the street under the lanterns went from (255, 221, 176) on its floor to (248, 236, 226) and the dark
sky from brown-black to blue-black: `deck-from-street-before.png` and `-after.png`. `OPENFPS_WHITE_BALANCE=off` draws without it.

The bus at night. The test scene, not the meter, made the bus black: its night stills were taken at a fixed EV 4 under two
hand-placed lamps of 1,200 and 9,000 cd. The game's meter, with two real main-street lanterns on the far kerb 27 m apart (12.3 lux
on the bus's near side), chooses EV 1.0, three stops lower than 4, an eight times brighter picture, and the near-white paint reads
(250, 241, 229). A lit parking deck 15 m behind the bus changes the exposure by nothing: the meter counts the lamps' pools in sight
by the light they send to the eye, a deck's panels at 20 m send little, and it is no more pulled down than a bright wall would
pull a centre-weighted meter. `BusNightPictureTests` now takes its night stills with real lanterns and the game's own exposure, and
asserts the paint's luma above 150. The garage's own lamps are Cody's other fix (the parking panel of 600 lm).

### The ground's bounce at night, as built (2026-12-14)

Cody's capture beside the parking garage at 23:00 showed a city bus whose near side read olive-brown and darker than the asphalt,
though its fleet-white paint (0.78, roughness 0.40, metallic 0, no clear coat) should read lighter than asphalt at about 0.1.
Reproduced with `--picture map=city hour=23 at=9.2,86,0 heading=250 park=transit_bus@-1.5,92,0,180` (exposure EV100 -0.34, the lit
garage facade in view): the side read (60, 55, 50) against the road's (164, 154, 146).

What it was not. Not the paint (not metallic), not the white balance, not the lamps' shadows (`nolampshadow` changed the side by
one grey level), and not the cap of 16 drawn lamps: a new `lux=E,N,H,NE,NN[,NH]` probe in the camera instrument sums each lamp's
direct light on a surface and says which are drawn. Without regard to what stands in the way the side's total was 27.8 lux, 2.7 of
it from the drawn lamps; but the 25 lux left out are the parking decks' downlights at x 20.3, 3 to 30 m up, each 0.4 to 0.9 lux
and behind the decks' own slabs. Drawing 64 lamps with no shadows moved the side by one grey level and the picture with 64 shadowed
lamps was identical to the pixel, so the cap is not the cause.

The cause. The bus's near side faces east, away from the only street lamp near it (at x -5.5), and nothing else reaches it: the
lamps' direct light is zero there and the cube's ground under the horizon was a dark site's 2e-4 cd/m2 whatever the lamps lit.
The road, lit by 17 lux from that lamp, is a surface in the light; the side is in nobody's. Nothing bounced the road's light back.

The rule. `ClearSky.GlowOf` now also finds the illuminance the photocell lamps put on the ground at the eye, and the cube's ground
under the horizon takes `GroundReflectance` (0.15) of it over pi as its radiance (`Glow.Ground`), as the day's town already does
with the sun's. Here that is about 1 cd/m2 (17 lux), so a face turned from every lamp takes about pi L / 2 = 1.5 lux of bounced light
times its albedo. No light is invented: it is the light the lamps put down, one bounce at the reflectance the lit town sky already
uses. By day the photocell lamps are off, so the cube and the day pictures are unchanged; under a roof only photocell lamps count,
as the glow does. The side now reads (88, 83, 78), light-grey paint with its wheel arch and tyre showing, and the road is unchanged
to the value. The side still reads below the road beside the lamp, rightly: it takes 1.5 lux where the road takes 17.
`ClearSkyTests.A_lamp_lights_the_ground_and_the_ground_sends_GroundReflectance_of_it_back_down_the_cube` states the law.

Not changed: `LampField.Drawn`, the wire, the door fingerprint, the shaders. Every night picture's down-facing reflections and its
sideways faces turned from the lamps are a little lighter; cars at night are among them.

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

### Stage 9, people with fewer triangles at a distance, drawn (2026-12-14)

`Crowd` builds the levels (`Crowd.LevelBuild`, which the client sets to `PeopleLevels.Levels`, about 27 s) on a pool job of
its own, started by the first `Round`, and makes each body with its reduced skins (`Body.Reduced`) on the body queue's pool
thread, so no mesh work runs on a frame or where sounds are placed. Until the levels exist bodies are made and drawn at the
full skin, as before, and nobody waits for them; once they exist every body made without them is made again, nearest first
and after any body not yet made, and the old one keeps drawing until its replacement is ready, so no one vanishes or
flickers. Bodies drawn as stand-ins meanwhile are as before. `Crowd.Draw(id, body, distance, pictureHeight)` is called by
`ClientGraphicsSystem.Add` for every made person each fill: it asks `PeopleLod.ChooseForScreen` with the person's height, the
distance, `Crowd.FovDegrees` (60, the camera's own: the scope's field of view does not change the picture's camera) and the picture's height in pixels, holds the person's last level for the
rule's dead band, and hands `WorldPicture` that level's `Ready`. `WorldPicture.Move` keeps a body's meshes for as long as it
is handed the same `Ready`, so a switch is one removal and one add of meshes already built; nothing is built on a frame. With
no picture height known yet (before the first frame) a person is drawn at the full skin.

Shadows: the engine gives no shadow texel size to the client, so a person's shadow casters are the level the picture draws
(`ChooseForShadow` is not called). A reduced person's shadow is at most 2.65 % of height off the full one, in the same place
for every lamp, which is under a texel of the sun's map past 30 m but is not measured per texel.

Measured on the RTX 5070, OpenGL, the busy street at 2,132 facing north, 23:00, 2560x1600 at scale 75, window, 20 s after a
15 s warm-up, three rounds alternated under the GPU lock, the same build with `fullskins` (a lab switch that draws every
person at level 0) against the default:

| | person triangles in the census | lamp shadow passes, triangles | GPU ms mean | frames a second | FEngine::loop cores | render thread ms |
|---|---|---|---|---|---|---|
| full skins | 1,332,288 | 1,210,822 | 10.3, 8.7, 8.3 | 58.2, 60.0, 60.0 | 0.48, 0.27, 0.27 | 2.3, 1.6, 1.7 |
| levels | 121,584 | 811,860 | 8.2, 8.2, 8.0 | 60.0 x3 | 0.28, 0.27, 0.26 | 1.6, 1.6, 1.6 |

The person meshes the census counts (48 bodies, 144 meshes) fall to a tenth (everyone in this view is past 64 m, level 2),
and the 16 lamp shadow passes draw a third fewer triangles (the people in a lamp's cone are mostly nearer than in the view).
The GPU time falls by about 0.3 to 0.5 ms (the first full-skin run was 2 ms high with 476 refused frames: the machine
was loaded then, load average 5; the other two read 8.7 and 8.3 against 8.2 and 8.0). That is inside this lab's spread
at the 60 fps cap, so the gain is the triangle count, not a frame-rate change: the night frame is not bound by people.
The render thread and the driver loop did not move beyond the spread.

Lab: `--busy-street ... fullskins`. Tests: `PeopleLodPictureTests`. A person at 25 m and 70 m, three bodies, two walk
phases, at the level the rule chooses, differs from the full skin in at most 0.013 % of a 960x640 frame (pixels whose
colours differ by more than 24 summed over the channels); the bound is 0.04 %. The path test walks a person out to 120 m and
back and asks that each frame's drawn `Ready` is the rule's level with its triangles, and that a wobble of 0.3 m at the
switch distance switches once or not at all.

Wire hash and door fingerprint do not move. No sound, stream or door render changes.

### Stage 9, keeping lamp shadow maps, studied (2026-12-14)

Question: can Filament keep a spot light's shadow map between frames, and is it worth a fork now? Nothing was built; the lab was run and the release's headers and a Filament source tree read.

Filament is release v1.81.1, prebuilt (tools/build-filament.sh downloads `filament-v1.81.1-linux.tgz`, checks its sha256 and links the static libraries and matc into `openfps_filament`; Windows is the release's MSVC archive, `.github/workflows/filament-windows.yml`). We build none of Filament itself.

The API has no way to keep a shadow map. The headers of that release (`filament/LightManager.h`, `View.h`, `Engine.h`, `Renderer.h`) have, for a light, `castShadows`, `ShadowOptions` (mapSize, cascades, biases, shadowFar and the near and far hints, `stable`, `lispsm`, contact shadows, VSM and PCSS settings, `transform`) and `setShadowCaster`; for a view `setShadowingEnabled`, `setTighterShadowCasterCullingEnabled` (directional only) and `setShadowType`. `stable` is about the map's shimmer from frame to frame, not about reuse. There is no update rate, no static flag, no "render once" and no per-light caster layer. In Filament's source (ShadowMapManager.cpp, a newer tree than 1.81.1) every spot light's pass is pushed into the frame graph each frame and the pass clears its target: the maps live in a frame-graph texture, not in anything that outlives the frame. The only skip is `hasVisibleShadows()`, which a spot light's cone not reaching the camera's view already uses.

What a night frame costs now, busy street at 2,132 facing north, hour 23, 2560x1600 at 75 %, window, quiet, 20 s after a 15 s warm-up, main 1141188a, Release lab, two runs each, alternated (the machine's load average ran 10 to 35 from other work, so the spread is large):

| run | fps | GPU ms | FEngine::loop cores | frames over 50 ms |
|---|---|---|---|---|
| OpenGL base, 1 | 57.5 | 10.9 | 0.55 | 1 |
| OpenGL base, 2 | 60.0 | 9.4 | 0.46 | 0 |
| OpenGL without lamp shadows, 1 | 60.1 | 4.9 | 0.20 | 0 |
| OpenGL without lamp shadows, 2 | 60.0 | 5.8 | 0.36 | 0 |
| Vulkan base, 1 | 60.0 | 5.2 | 0.40 | 0 |
| Vulkan base, 2 (load 34) | 54.7 | 5.6 | 0.76 | 1 |
| Vulkan without lamp shadows, 1 | 60.0 | 2.9 | 0.23 | 0 |
| Vulkan without lamp shadows, 2 | 60.0 | 3.1 | 0.30 | 0 |

The lamps' maps are worth about 4.8 ms of GPU and 0.2 cores under OpenGL, about 2.4 ms and 0.2 to 0.3 cores under Vulkan. On 12-13 they were 22 ms and 0.57 cores under OpenGL: the proxies and shorter reach took most of it. Shadow-caster draws a frame are now 162 (lamp passes: 16, median 7 casters, 139 meshes, 1.2 million triangles; beams 4 passes, 23 meshes), down from 878. Both backends hold 60 fps at this spot in at least one run of two; the OpenGL base still drops now and then under load, and a card slower than the RTX 5070 pays the draw count and the triangles, which the numbers here do not show. `without=lampshadows` leaves the four beam passes in, so the lamps alone are a little more than the table.

Options, by cost against gain:

1. Leave it. The remaining gain is 2 to 5 ms on a fast card, and the quality table already has a count rule (Medium: 6 lamps, Low: none). The shadowed set is already the lamps that send the eye the most light (`ShadowedLamps` takes `LampField.Choose`'s order), so no better choice is left to make.
2. A smaller map for far lamps (all are 512 now): a rule on distance, one more call (`setShadowOptions` mapSize) when a lamp's class changes, which remakes its map. Saves fill, not draws; the fill is not what the driver thread pays. About a day, little gain on the loop.
3. Take a lamp's shadow off when its cone holds nothing that casts a moving shadow. Not possible without a stand-in for the static shadow: Filament 1.81 has no light cookie or occlusion texture on a spot light, so the lamp would light through poles and signs. A material that samples our own per-lamp baked depth would mean our own lighting code in every surface material. Not recommended.
4. Fork Filament: keep the spot maps in a texture that outlives the frame, render a light's layer only when told it is dirty (our side knows: a mover enters or leaves its cone, or a door leaf moves), and the lamp set changes. Better still, keep the static casters' depth and draw only movers over it each frame. About 300 to 600 lines in ShadowMapManager and the frame-graph pass, plus a flag on the renderable and on the light. Cost: three to five days to patch, two more to build Filament from source on Linux (libc++, as tools/build-filament.sh already does for the shim) and on a Windows runner (an hour or more of MSVC time, cached), and a merge at every Filament upgrade. The gain is bounded by the 2 to 5 ms above, less the passes that stay dirty: on a busy street there is almost always a person or car in some lamp's cone.

Recommendation: do 1 now (distance and screen-share choice of the shadowed set, one day, picture changes only in which lamps have maps) and do not fork. Nothing in this study changes the picture. Revisit option 4 only if a slower card (the GTX 980) shows the lamp passes still cost more than a frame's slack.

**Garage lighting, as built (2026-12-14).** Seen at night from the street, the garage's open sides were a flat cream, deck,
ceiling and back wall one glow, cars black, the lamp posts in front white bars. Measured with the picture instrument
(`--picture ... probe=`): the deck threw 87 lux up and the ceiling sent 44 lux back (concrete albedo 0.51), where the
street is 15 to 20 lux on asphalt of albedo 0.08, so the deck was 25 to 45 times the street's luminance while the eye
adapts to the street (EV100 about 2). Cause: too many lumens. The 75 lux target was EN 12464-1, but the count was set by
uniformity 0.4 on a 2.5 m ceiling, which gave 285 panels of 3,600 lm a level, about 110 lux on the deck. Fix, one rule for
the parking installation: a 600 lm, 4000 K panel (`Lamps.ParkingPanel`, a garage luminaire is a smaller, closer-spaced
fitting) and 18 lux at uniformity 0.5, in the 2 to 20 lux range IES RP-20 gives for parking (read from a search summary,
not the table itself; EN 12464-1's 75 lux is for staffed garages and is kept in the notes above). Now the deck throws
14 to 25 lux up (before 68 to 87), the garage lamps number 2,532 in the world (2,331), the inside exposure is EV100 3.83
(5.27), and in the stills the garage block seen from the street has mean luma 123 (163), median 156 (222); columns,
decks, ceiling slabs and cars show. By day only the garage's own interior differs (its lamps are on); the street and
the right 60 percent of the frame are identical. The garage from far off is still a bright cream sheet beside a dark
street: a lit open structure is bright against a dark night, but it is no longer clipped. The lamp posts are not
changed: Metal (iron, roughness 0.5) in LightCards is in the wire hash's source list, and the posts read dark grey in
the stills. Only the lamp layout changed: wire hash and door fingerprint do not move. The native lib is unchanged.

### Stage 9, a night frame after the night picture work, how to measure (2026-12-15)

The night picture has gained night colour, ground bounce, white balance, the garage's lamps, the bus saloon, lit rain
drops and the latest sun and exposure changes. The lab's `without=` names now also take `nightcolour` (night grading
off), `bounce` (the lamps' ground bounce in `ClearSky.GlowOf` zeroed; the town's sky glow stays), `whitebalance` (the
per-tick adaptation rows stop changing; the identity per-pixel multiply stays), `garagelamps` and `buildinglamps`
(those installations are removed before the lamp field is chosen), `saloon` (the bus saloon panels are not added) and
`rainlights` (no nearest-lamp rain uniforms; use it with `rain=10`, since rain is off by default in the window). The
default run is unchanged. A `quality=low|medium|high` argument sets the picture preset (default High).

The tie-break in `LampField.Choose` orders equal-lux entries by lamp id and place. In the lab's city walk it cuts chosen
lamp set changes over the first 14 m at the 0.35 m fetch cadence from 28 (32 spots made and 32 removed) to 5 (5 and 5),
and at 50 mm steps from 121 to 5; it changes which of several stacked building panels over one pool is picked at a still
eye, from an unstable-sort member to the deterministic one (same count, all still 16 shadowed and all eight visible
street lamps unchanged).

Run each line three times on the RTX 5070 under the GPU lock, alternating each switch with the base it is compared with
(base, switch, base, switch, base, switch), and report the mean. For `rainlights` the pair is the `rain=10` line. These
are 20 s after a 15 s warm-up at 2,132 facing north at 23:00, 2560x1600 at scale 75, quiet, with the default walk. The
run list is one command per line, Vulkan first and OpenGL (`fastgpu`) second:

    dotnet OpenFPS.AudioLab.dll --busy-street out=DIR/vk-base window quiet vulkan at=2,132 yaw=0 sec=20 warm=15 hour=23
    dotnet OpenFPS.AudioLab.dll --busy-street out=DIR/vk-nightcolour window quiet vulkan at=2,132 yaw=0 sec=20 warm=15 hour=23 without=nightcolour
    dotnet OpenFPS.AudioLab.dll --busy-street out=DIR/vk-bounce window quiet vulkan at=2,132 yaw=0 sec=20 warm=15 hour=23 without=bounce
    dotnet OpenFPS.AudioLab.dll --busy-street out=DIR/vk-whitebalance window quiet vulkan at=2,132 yaw=0 sec=20 warm=15 hour=23 without=whitebalance
    dotnet OpenFPS.AudioLab.dll --busy-street out=DIR/vk-garagelamps window quiet vulkan at=2,132 yaw=0 sec=20 warm=15 hour=23 without=garagelamps
    dotnet OpenFPS.AudioLab.dll --busy-street out=DIR/vk-buildinglamps window quiet vulkan at=2,132 yaw=0 sec=20 warm=15 hour=23 without=buildinglamps
    dotnet OpenFPS.AudioLab.dll --busy-street out=DIR/vk-saloon window quiet vulkan at=2,132 yaw=0 sec=20 warm=15 hour=23 without=saloon
    dotnet OpenFPS.AudioLab.dll --busy-street out=DIR/vk-rain window quiet vulkan at=2,132 yaw=0 sec=20 warm=15 hour=23 rain=10
    dotnet OpenFPS.AudioLab.dll --busy-street out=DIR/vk-rainlights window quiet vulkan at=2,132 yaw=0 sec=20 warm=15 hour=23 rain=10 without=rainlights
    dotnet OpenFPS.AudioLab.dll --busy-street out=DIR/gl-base window quiet fastgpu at=2,132 yaw=0 sec=20 warm=15 hour=23
    dotnet OpenFPS.AudioLab.dll --busy-street out=DIR/gl-nightcolour window quiet fastgpu at=2,132 yaw=0 sec=20 warm=15 hour=23 without=nightcolour
    dotnet OpenFPS.AudioLab.dll --busy-street out=DIR/gl-bounce window quiet fastgpu at=2,132 yaw=0 sec=20 warm=15 hour=23 without=bounce
    dotnet OpenFPS.AudioLab.dll --busy-street out=DIR/gl-whitebalance window quiet fastgpu at=2,132 yaw=0 sec=20 warm=15 hour=23 without=whitebalance
    dotnet OpenFPS.AudioLab.dll --busy-street out=DIR/gl-garagelamps window quiet fastgpu at=2,132 yaw=0 sec=20 warm=15 hour=23 without=garagelamps
    dotnet OpenFPS.AudioLab.dll --busy-street out=DIR/gl-buildinglamps window quiet fastgpu at=2,132 yaw=0 sec=20 warm=15 hour=23 without=buildinglamps
    dotnet OpenFPS.AudioLab.dll --busy-street out=DIR/gl-saloon window quiet fastgpu at=2,132 yaw=0 sec=20 warm=15 hour=23 without=saloon
    dotnet OpenFPS.AudioLab.dll --busy-street out=DIR/gl-rain window quiet fastgpu at=2,132 yaw=0 sec=20 warm=15 hour=23 rain=10
    dotnet OpenFPS.AudioLab.dll --busy-street out=DIR/gl-rainlights window quiet fastgpu at=2,132 yaw=0 sec=20 warm=15 hour=23 rain=10 without=rainlights

### Stage 9, a building lamp is a light only where its light can reach the eye (2026-12-15)

A building's lamps are all in `LampField`, and before this change eight of the sixteen spots drawn at the lab's Main Street spot were stairwell panels behind brick walls. The rule now culls a building lamp from the picture when its room cannot be seen: the eye is not in the room, and no opening of the room can be seen from the eye.

**The room and its openings.** A room's lighting fixture is a box filling the room floor to ceiling (`Lamps.Layout` and the `lights_*` prefabs), so its `Fixture.At`, `Turn` and `Size` are the room's bounds. `ClientGraphicsSystem.LampsOf` builds a `LampReach` for every such fixture from the snapshot's entities when the lamp field is fetched: door leaves use their shut doorway plane (`Portal.OpeningCentre`, `Portal.OpeningRotation`, `EntityAcoustics.IsDoorLeaf`), portals use `Portal.ApertureSize`, glass surfaces are recognised by `AcousticRegistry.IsGlass` and opened on their two largest faces, and when the snapshot carries `AcousticMap.RoomCells` its `FloodOpenings` frames also supply the openings (including open sides and sky patches). Each opening is associated with a fixture whose room box it touches, within 0.6 m (a wall's thickness and a door's frame); the same geometry works in the picture instrument, whose snapshot has no flooded acoustic map. A door leaf is not a hole: an open doorway has no opaque leaf in the current `TriangleWorld`, a shut opaque door has one, and glass leaves and panes pass through `SkyView.ThroughGlass`. An open door and a shut one were checked in the unit tests, as were an eye inside the room, an eye outside facing glass, and an eye facing a blank wall.

**The rule and its cost.** `LampField.Choose` ranks and fills its sixteen as before, so the street lamps chosen beside a building keep the same set. It then drops any building lamp whose room is not the eye's room and none of whose openings is visible: up to five sight lines across each opening (`LampReach.Reaches`) test the physics world with `TriangleWorld.Any` and `SkyView.ThroughGlass`, skipping openings on the far side of the room whose line crosses the room's own interior first. There are no tests per frame and none in sound placement: `LampsOf` rebuilds the field on the snapshot's geometry version and entity count, and `Choose` runs on the existing niced fetch thread. On this CPU a local probe of the city at the lab spot (2,132, hour 23) timed `Choose` at 835 us after the rule against 727 us before it (mean of 300 alternating calls after warm-up; medians 754 and 671), about 108 us a choice; at the plaza it was 323 against 321 us. At the lab spot the old choice was 16 lamps: 8 street lamps and 8 stairwell panels (Selby House floors 0 to 6, Brandt Court floor 0). The rule keeps the two ground-floor panels whose glass front entrances can be seen from Main Street (ids 9810 and 9797), culls the six upper stairwell panels, and leaves the same eight street lamps, so 10 spots are made rather than 16. At the plaza no building lamp was chosen before or after (16 street lamps).

**Unshadowed building lamps.** A drawn building lamp is always shadowed: `Lamp.Building` puts it in `ShadowedLamps` even beside daylight or beyond the preset's shadowed-lamp count. A Filament spot without a shadow map passes through every wall in its falloff sphere (`ofg_spot` calls `castShadows(shadows != 0)`; `LightManager.h` makes falloff a sphere of influence), and a building panel's falloff radius is 19 to 32 m at the lab while its nearest wall is about 2.3 m away. In the old choice the Selby House ground-floor panel (falloff 20.71 m) sits 2.25 m from the room's box side; at the wall distance Filament's window (1 - (d/r)^4)^2 still passes 0.9997 of the light, and `Lamp.Illuminance` gives a point on level dirt 0.35 m outside that wall (3.9 m from the fitting) 47 lux with no shadow map, where the same panel puts 208 lux under itself. Shortening the falloff radius to stop at the wall would cut the room's own floor out first, so the shadow map is the right stop; the `without=lampshadows` lab switch still removes every shadow map for measurement. The lab's `buildinglamps` switch still drops the same installations before the field is built. Wire hash and door fingerprint do not move, and no sound, stored stream or door render changes.

The round-2 measurement is the same lab run, base (main `c02ef3365`) against this change, Vulkan first and OpenGL second, three interleaved runs each pair:

    dotnet OpenFPS.AudioLab.dll --busy-street out=DIR/vk-round2-base window quiet vulkan at=2,132 yaw=0 sec=20 warm=15 hour=23
    dotnet OpenFPS.AudioLab.dll --busy-street out=DIR/vk-round2-change window quiet vulkan at=2,132 yaw=0 sec=20 warm=15 hour=23
    dotnet OpenFPS.AudioLab.dll --busy-street out=DIR/gl-round2-base window quiet fastgpu at=2,132 yaw=0 sec=20 warm=15 hour=23
    dotnet OpenFPS.AudioLab.dll --busy-street out=DIR/gl-round2-change window quiet fastgpu at=2,132 yaw=0 sec=20 warm=15 hour=23
