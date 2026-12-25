# What's new in 0.11.2

Released 2026-12-25. Fixes since 0.11.1 (released 2026-12-24).

- Fewer stalls where sounds are placed: the pass that places each sound no longer waits on the sound engine's busy
  lock to ask which sounds are playing. That wait could hold it up to 47 ms at a time on a busy street.
- A car's horn sounds from the right place while you brush against the car, instead of from a guess in front of it.
- With the pictures on, the window units, signs and other things fixed to a building no longer stand in rows in the
  empty sky while you join; each appears with the wall it hangs on.
- With the pictures on, a light rail train's sound sources are no longer drawn as giant people floating along its
  street.
- For those building on the sound library: the reverb threads stop when the audio world is closed, and two new ways
  to play a sound (heard through walls, or carried with the listener). See docs/LIBRARY_CHANGES.md.
- The build is unchanged (f386bca3fc14), so 0.11.0, 0.11.1 and 0.11.2 clients and servers play together. The server
  is the same as 0.11.0's.

# What's new in 0.11.1

Released 2026-12-24. Fixes to the pictures and the Linux sound engine since 0.11.0, released the same day.

- The road tunnel's roof is no longer sky blue at noon. Light thrown up from the road under a roof took one colour for
  the whole city, daylight's by day; each covered place now has its own, so the tunnel's roof is lit by the colour of
  its sodium lamps at any hour (pictures only).
- People riding in a car or bus that your client has not received yet are no longer drawn standing in the air over the
  street (pictures only).
- An F9 capture records more of what each frame was drawn with, and lists the people drawn high above your feet, so a
  report of a colour flash or a floating person says what caused it.
- The Linux client carries FMOD 2.03.16, the version the Windows client has carried since 0.10.1.
- The build is unchanged (f386bca3fc14), so 0.11.0 and 0.11.1 clients and servers play together. The server is the
  same as 0.11.0's.

# What's new in 0.11.0

Released 2026-12-24. This covers changes since 0.10.1 (released 2026-12-19).

## Highlights

- Snow lies on the ground and the roads, settles, melts and refreezes. Footsteps, landings and tyres hear it, wheels and feet pack it down until a busy lane turns to ice, loose snow slows a car and deep snow stops it, and a thaw runs off into the gutters.
- A semi truck with a 48 ft trailer loops through the city: out of the tunnel's dead end, north on Main Street through the tunnel and round the city's left turns. The trailer has its own eight tyres, its own air and a clunk at the fifth wheel when the slack takes up, and it blocks sound like the closed box it is.
- The traffic is 1980s and 1990s cars of 17 makes of our own, with their own grilles, emblems, trim and interiors (pictures only).
- `/weather temperature` (or `temp`) sets the air on every map in your own degrees, and rain or snow set by hand follows it: rain turns to snow in held cold air and back again.
- The road tunnel is lit by 20 sodium lamps.

## Sound

- Snow under you: footsteps and landings on snow, the ground's answer softer off snow (about 10 dB less treble back), and a driven car's tyres on snow or ice. Ice footsteps play as tile for now (not yet heard).
- The semi truck is a long-nosed American tractor: its engine is under a bonnet ahead of the cab and the stack stands behind the sleeper. With the trailer hitched its eighteen tyres sound as before; without it the tractor is 2.6 dB quieter (not yet heard).
- The trailer's own tyres, its empty box ringing when a wheel strikes, its brake air released at the tandem, and the fifth-wheel clunk when the truck pulls away or brakes (not yet heard).
- A trailer stands between you and what is behind it, with sound passing under its box (not yet heard).
- From Sean's traffic notes: a vehicle's own engine and tailpipe are never heard through its own body, so a lorry's stack heard from behind no longer drops, and a pickup's tailpipe no longer flickers as you walk round it. Intake and engine voices let go before they started no longer stand in the road for seconds, and a voice waiting on its model is built before a map load's queue.

## Pictures

- The 1980s and 1990s fleet: eleven built bodies (saloons, a formal two-door, a hatchback, an estate with woodgrain, pickups, a police saloon, an aero saloon, a compact, a coupe and a minivan), each with mirrors, handles, trim, plates, wipers, shut lines, recessed lamps and arch lips. Cars choose a body of their class and a make that built it that year; the same car is always the same.
- Interiors: seats, dash, steering wheel, mirror, carpet and headliner in every built and imported car.
- Pop-up lamps rise when lit; the AE86's rear is closed and imported bodies keep their mirrors.
- Tyres are rounded in section and no longer look tan in low sun.
- The tractor and the 48 ft dry van are drawn with their liveries, wheels and parts.
- Falling snow is drawn as flakes with rounded ends instead of streaks rushing at the eye.
- People riding in a car, bus or aircraft are no longer drawn standing through the roof.
- The road tunnel is lit to class 2 of the draft European tunnel standard (about 31 lux on the road).

## The world and the server

- Snow brings every map's air below freezing, so the city no longer reports 45 °F while it snows.
- `/weather` says the snow lying, its feel and the roads, and says when rain turns to snow or snow to rain.
- A truck on a fixed track stops for people on the crossings.
- In a junction, a car follows whatever came in from its own lane ahead of it instead of drawing up beside it.
- People walking at right angles to someone standing step round them smoothly instead of hopping past.

## Before you update

The build is **f386bca3fc14** (0.10.1 was 7a29cb65cacc), so 0.11.0 clients play only with 0.11.0 servers: update the server and every client together. Door renders, cart takes and engine tables are made again once, at the first start.

# What's new in 0.10.1

Released 2026-12-19. One fix since 0.10.0, for the Windows client.

- On Windows, a car near you no longer stays silent for seconds after the game starts. The Windows download carried
  FMOD 2.03.09, whose scheduled starts sometimes waited from zero instead of starting at once: a nearby car's
  engine stayed silent for as long as the mixer had been running, 3 to 12 seconds in the tests. The
  Windows client now carries FMOD 2.03.16, which fixes it; Linux already had a fixed FMOD and does not change.
- The build is unchanged (7a29cb65cacc), so 0.10.0 and 0.10.1 clients and servers play together.

# What's new in 0.10.0

Released 2026-12-17. This covers changes since 0.9.0 (released 2026-12-12).

## Highlights

- Each room has its own reverb tail again, and long rooms ring their whole decay: the City Hall lobby now rings up to about 4.5 seconds instead of going silent at 2 seconds.
- Night pictures are darker and more accurate: the exposure is corrected, lamps no longer tint the night brown, the night sky is visible, lit ground bounces light back, the garage is not blown out, and a city bus has a lit interior behind its glass.
- People are drawn with skin and cloth materials, skin tones varied across the crowd, clothes that change with the weather and show a weave, and a softer skin sheen.
- Six more real car bodies and the AE86 body for the two sport fours replace stand-ins, with no maker badges.
- Night frames run at 60 again and more smoothly: Vulkan draws on a discrete graphics card, lamp and shadow work is lighter, building lamps light only where you can see them, and distant people use fewer triangles.
- Mouse look for sighted players with the pictures on: click in the game window to turn and look with the mouse, fire with the left button and use the secondary with the right. Keyboard play is unchanged.
- The server keeps up under load and turning no longer lags behind the keys; empty maps sleep, gunfire no longer stalls the server, and players are saved every five minutes.
- Closer doors shut again: all 51 of the city's closer doors now open fully and close behind you.
- Change your password from Saved Servers or the Escape menu; an admin can give a player who forgot theirs a one-time password, which asks for a new one at login. Settings opens in game from the Escape menu or F2.
- A pushed cart is held steadily: taking hold of the flat-bed trolley or the shopping cart no longer lets go and takes hold again with every packet, so you hear it roll instead of only your steps.
- The first gunshot or one-off sound after login no longer lags while its code warms up.

## Sound

- Each room's reverb tail is its own again, and long rooms play their whole decay: the City Hall lobby rings at about 4.5 seconds instead of stopping at 2 seconds. Its first 2 seconds are unchanged, and the Selby House lobby's stored render gains a tail past 1 second.
- Engines near you hold their last cycle through short stalls and ease back in instead of cutting out and clicking; a starved engine that left 940 ms of holes and 4 to 10 clicks in 12 seconds now leaves about 20 ms and no clicks (not yet heard).
- Recorded engine tables build up to three at a time with a larger 512 MB budget, so more cars have their tables sooner and the engine pool at the garage takes about 3 cores instead of 7.
- Quiet far engines read their tables whenever their high notes are below hearing, cutting engine cost at the garage from 10.9 to 6.5 cores on arrival and from 5.6 to 3.0 after, with no audible change (`/enginedetail quiet off` compares).
- City drivers follow a change in target speed again: the throttle leads and the brake answers in full; braking to a stop no longer opens the throttle and stalls the engine, and the sport four holds about 730 to 950 rpm at a light instead of hunting or stalling.
- A car's tyres are ready in about 2 ms instead of 30 to 40 ms, with strike peaks shared by tyre size and octave bands built ahead; every strike is unchanged to the sample.

## Pictures

- White balance now adapts to lamp colour, so night is no longer brown or peach and a grey card under a lantern reads neutral (not yet seen).
- The night sky is visible now: the picture lifts a dark sky beside lit roads, looking up from a lit street opens the exposure (the sky goes from about 5 to 45 of 255), and the exposure holds at the night sky's light instead of going black.
- Lamp-lit ground bounces light back up at night, so faces turned away from every lamp are no longer black.
- The parking garage is lit to parking levels, so the deck is no longer 25 to 45 times the street's brightness and the decks, columns, ceilings and cars show (not yet seen).
- A city bus, and the school bus, now has a lit saloon behind its glass at night: a liner, ceiling light strips, seats and poles, with a dark cab behind the windscreen instead of the street showing through.
- The sun and daytime sky are in their correct places, using a physical sky colour with a soft glow around the sun drawn per pixel; the rings and faint hard-edged disc around the sun are gone, and the glow no longer leaks into reflections or darkens shade under cars.
- The day's colour uses a PBR Neutral tone curve, so mornings are less beige and the sky keeps its colour; the horizon is more saturated, and `OPENFPS_TONEMAP=aces` gives the old curve.
- Bright lamps keep their colour when the night view lifts the shadows: a red tail lamp stays red instead of washing pink.
- People have skin and cloth materials instead of flat colours: skin uses subsurface scattering, tones vary across a crowd from pale to deep brown by population tables, and skin takes a broad sheen under night lamps instead of small mirror spots (not yet seen).
- People dress for the weather: clothes range from tees and shirts to jumpers, coats, shorts, trousers, jeans and a rain layer with temperature and rain, sleeves and legs are cut to match, and clothes show a cotton jersey or denim twill weave.
- People wear fitted coats, skirts and hoods (CC0 MakeHuman garments) that follow the body as it walks, with cloth drawn on both sides.
- The grey suit's border follows the surface weights in a clean line, hip skin stretches less when walking, and a recut garment leaves no ring of skin at the old cut.
- Six more real car bodies (Saloon, Hatchback, Wagon, Pickup, Coupe, Sport) and the AE86 for the two sport fours replace stand-ins; imported cars show their own lamp lenses by day, and the AE86 has no maker badges or lettering.
- New picture settings: `/graphics quality low|medium|high` and `/graphics fps 30|60|120|144|165|off` (60 by default), with controls in both Settings dialogs. Medium and Low are first guesses not yet measured on a card.
- The pictures choose their backend from the graphics card: Auto, the new default, draws with Vulkan on a discrete card, which was faster at night in the lab (49.7 frames a second against 32.9 on OpenGL), and with OpenGL on an integrated chip. A saved OpenGL or Vulkan setting still wins, and `/graphics auto` goes back to the card's choice.
- With the pictures on, a left click in the game window captures the mouse: moving it turns and looks up and down, the left button does Enter's action and the right Numpad star's. Escape, the console, a menu, losing focus or turning the pictures off release it, and each is spoken. Sensitivity and invert Y are in Settings; nothing changes without a click, with the pictures off, or on Wayland.
- Lamps light 1.5 times their cone's landing instead of 2.1, so the outer part of lamp pools is 3 to 7 per cent darker and shadow work is lighter.
- Night colour follows each pixel's own light: dark places shift towards blue and lose some colour as the eye does at night, while lamp-lit surfaces keep theirs (a quarter of the full rod share, Cody's pick; `OPENFPS_NIGHT_COLOUR=off` turns it off).

## Smoother play

- Stalls with the pictures on are fewer: snapshots copy less and write positions in place, the traced reverb keeps its buffers, the far-echo search for a one-off runs on a worker, stair beacons are cached until markers change, and the audio thread sleeps to a deadline.
- The game loop hands picture work and the audio update to their own threads and waits to a 200 Hz deadline instead of sleeping 5 ms after its work; its work per iteration fell to about 0.6 ms in the lab, and its rate rose from about 83-96 to 158-170 times a second.
- Pauses from garbage collection are almost gone: collections of longer-lived data fell from about 1.3-1.6 a second to almost none, and a city login's load collections fell from 153 to 15 with the pause from 592 to 190 ms.
- The client's world updates carry only what moved, the traced reverb reuses its response buffers, and the room flood keeps its scratch grids, lists and page store between loads, cutting city login pauses from about 570-590 ms to about 150-245 ms.
- Cars parked with their engines off stop synthesizing silence, freeing sound CPU with no audible change except -106 dBFS noise becoming digital silence.
- The first one-off of a login no longer compiles its placement code on the placement pass: the first gunshot after login fell from 11-24 ms to about 5-6 ms, and its play from about 8.8 ms to 3.4-4.1 ms.
- Night frames hold 60 again: lamps no longer draw their own fittings as shadow casters; Vulkan went from 55.7 frames a second with 881 refused frames to 60 with none, and OpenGL from 45 to 60, with GPU time falling from 17 to 7 ms.
- The picture and graphics backend threads are raised in priority, so busy sound workers no longer make the GPU time read high; GPU time read 10.6 ms with 1352 refused frames before and 8.1 ms with none after.
- Surfaces placed together, cars and groups of door leaves cast their shadows through one joined mesh per group, and a car's lamp lenses cast no shadow; shadow drawing in a night frame fell from about 814 draws to 197.
- People nothing shows are parked out of the scene and their bones are set only when seen, and people at a distance use reduced triangle levels; person triangles in the night view fell from about 1.33 million to 122 thousand and Vulkan GPU time fell from 8.7 to 8.2 ms, with at most 0.013 % of the picture differing at 25 m and 70 m.
- Reverb traces are read directly from Steam Audio's result on Linux, cutting a trace's read from 111 ms to 7.5 ms and the reverb thread from 0.47 to 0.16 of a core; Windows keeps the old read and nothing audible moves.
- The traced reverb's read-back and tail build cost less with the same result to the bit: the read-back and build take about 26-34 ms instead of 32-48, and the tail's smoothing about 20-25 ms instead of 24-35.
- A building's lamp lights only when you are in its room or can see one of its openings (glass, an open doorway), so no lamp lights through a wall: at night the GPU time fell from about 5.9 to 3.3 ms under Vulkan and from 8.8 to 6.4 ms under OpenGL, and lamp shadows from 16 to 5. Lamps tied for a place are chosen the same way every frame.
- Tyre and engine sound calculations use about 20 % and 18 % fewer operations in matched traces, with every sample unchanged.
- When sound work runs short, the quietest sources give way first: each tracing system (paths, echoes, late field, reverb) has a share of a placement pass, and over it the least heard sources are refreshed less often and quiet engines read their tables. On a busy street it took the game from 7.4 to 6.9 cores and the path worker from 0.9 to 0.5 of a core at the same placement rate. It is on in the game since Cody heard it and found nothing lost; `/budgets off` turns it off for the session.

## The server

- The server keeps up and inputs no longer lag behind the keys: time the loop drops is credited back to players, a full input queue drops its oldest input, catch-up is at most three ticks, and run-server.sh now builds Release.
- Players are saved every five minutes while they play, longest unsaved first and at most one a second, with things left in their hands; the server exits with code 1 on a crash, an orderly shutdown stores players, and log lines are written off the tick thread.
- Maps nobody is on sleep after their first five seconds, so an empty server fell from 9 ms a tick with 100 ms peaks to 0.45 ms with 3 ms peaks; trains and traffic resume where they stopped, fires wait, and rain on the roads and ground continues.
- Gunfire no longer stalls the server: a frightened walker asks for shelter once in two seconds of its own time instead of searching every door every tick, and under a firing bot the server runs 3.6-4.5 ms a tick with a 52 ms worst.
- Each system on each map has its own error boundary, so one that throws misses only its own step, is logged once and counted every ten seconds, and the rest keep running.
- Doors at rest are not stepped every tick, the body world's tile and leaf sets are kept while the geometry stands, and tile unloads have a 6 ms budget with at least one tile a pass, cutting map work and avoiding spikes.
- Keeping people apart finds neighbours on a grid without allocating memory and fans stacks out by neighbours, cutting the rule from about 0.6-0.8 ms a tick to 0.3-0.5 ms with the same positions to the last bit.
- Alex's places are found a step a tick over nearby solids instead of all at once, and the first shot's hearing is asked once off the tick thread; Alex's first finding fell from 211 ms to 19-25 ms and the first hearing from 118 ms to 15-18 ms.
- The accounts database runs in WAL mode with a schema version, and a copy is kept each day (seven kept); the friends, roles, teams and map-access files are written whole and flushed before they replace the old one, so a crash cannot leave half a file.
- The seeded admin/admin123 login is refused from anywhere but the server machine itself, until the password is changed there.
- The text gateway listens on the machine itself unless `OPENFPS_MUD_BIND` names an address, and closes a connection idle for 30 minutes.
- The log rolls at 10 MB and keeps seven files, and a health line every minute gives players online, tick time, drops, faults and awake maps.
- Many players cost the server less: each player is sent only what they can perceive, a player's voice goes only to listeners in earshot, send buffers are pooled, entity definitions are built once a map pass, and map data streams on its own channel. With 50 bots on the city the broadcast fell from about 19 to 15 ms, the mean tick from 23 to 17 ms, loop drops from 33 to 20 (all at startup), memory churn from 75 to 33 MB a second and traffic from 186 to 141 KiB a second (not yet felt).

## People and the world

- Walkers keep apart: overlapping pairs ease apart so walkers no longer stand inside or pass through each other on narrow pavements, and nobody on a crossing's road is stepped towards a vehicle. This slightly changes walker positions and the stored walker streams.
- Other people's stride now follows leg length, so shorter people step faster and their footsteps change timing.
- Closer doors shut again: all 51 of the city's closer doors now open fully and shut behind you where only 5 did before, so the Selby House lobby no longer stands open onto Main Street; a door driven open short also starts its closer.

## Fixes

- Night scenes were drawn up to 5 stops too bright because the exposure key was folded in the wrong direction; an underpass at midnight looked like a sunny day. The key now darkens the picture, so night is darker and the sky through an opening is grey instead of day blue, while day is unchanged.
- A car body's leak raised sound that never crossed it, so an outside lorry behind a building or heard through a door could play near full scale inside a lobby and bury the room's reverb; the leak now raises only the share that crossed the body.
- A pushed cart let go with every packet of a split world update, so the cart's rolling never sounded; every packet now carries what you are pushing, and a test checks that no field of an update is lost in the split.
- Walls under wall-mounted boxes such as window air conditioners no longer have a dark vertical band down to the pavement; a standing face counts as covered only when the cover reaches out 1.5 m from it.
- A walled-in spot facing a lamp-lit wall no longer washes out to 48 % white: the exposure meter now counts the light lamp-lit ground in view sends to the eye, and the same spot draws 0 % white.
- Joining at night no longer draws every open matt face white: a scene's first frame always sends the hidden light (bottom quarter mean grey fell from 253 to 175), a restarted scene sends it again, and the meter holds at the night sky's light instead of a 1e-9 lux floor.
- Dry roads, pavements and plaster no longer show tight mirror specks from lamps and the sun; dry surfaces no longer keep a perfect clear coat, wet ones are unchanged, and car paint sets its own.
- With the budgets on, a quiet place with no source for the late field broke every placement pass, so no sound there was placed, filtered or routed and no reverb was applied; it now keeps the loudest only when there is one.
- A sliding door's sound no longer jumps 12 to 17 dB for about 170 ms partway through its run: a moving one-off asks for its answer at the speed it moves, so the leaf's sound is not dropped and asked again.
- The first footsteps' echoes at login no longer cut each other off: a sound still waiting for the audio thread to start it keeps its id, so the next echo is not given the same one.
- Thunder and shattering glass no longer split their work by the machine's core count, so they sound the same on machines with fewer cores (4 fixed thunder buffers and 6 glass workers, as a 24-core machine picked).

## For developers and Resonance

- The sound library now uses a shared work pool in OpenFPS.Native/Platform: a host starts it with `WorkPool.Start(cores)` before the audio engine and stops it with `Stop(drain: false)` after the mixer stops. With no pool started the old threads run and stored streams are unchanged.
- The pool has five job classes (Mix, Placement, Query, Trace, Build), a floor of workers for Mix and Placement, trace leases, promotion after 2 s for Trace and 10 s for Build, late counts, stepped jobs and a Manual mode for replays. It also has `StartLanes` for the reverb tail workers, `IsStarted` for hosts, and a census log of cores by job name every 10 s.
- `WorkPool.DefaultCores` leaves a third of the CPUs out of the pool, at least 3 and at most 7, and `OPENFPS_POOL_CORES` overrides the count.
- Build and load work, engine tables, engine voices as Mix jobs, traced echoes as Trace jobs and the acoustic worker as a Query job run on the pool; the reverb tail workers use `StartLanes`. Traced echo answers are about 3 ms older (13-16 ms of a 125 ms refresh) with one simulator thread; no stored or rendered change.
- The acoustic worker starts no thread when the pool is started: it is one Query job running whole runs for up to 30 ms a step, with answers 34-36 ms old on the busy street against 22-30 before and 64 against 97 at 17 workers (not yet heard).
- The traced reverb, the late field and the traced stage builder run as pool jobs too (no `TracedReverb` or `LateField` thread with a pool started). Stage 2 adds `AudioSource.Significance` (the level at the ear as the binaural pool ranks it) and per-system shares of a placement pass that shed the least significant sources first, behind `/budgets`. Both game heads turn them on when they build the audio facade; the lab's `budgets=on` and every test keep them off, so no stored stream or render moves.
- New messages `ChangePasswordRequest` (53) and `ChangePasswordResponse` (54), and two fields appended to the login messages for a one-time password; `IUserRepository.SetPassword` and `BackupIfDue` are new.
- New settings: `OPENFPS_ENGINE_QUIET=0` (or `/enginedetail quiet off`) turns off quiet engines' reduced table reading; `OPENFPS_TAIL_BAKE=<folder>` names the baked tail folder (`/bakedtail on|off`, off by default; it says when it cannot turn on without a folder).
- More settings: `OPENFPS_GRAPHICS_FPS` overrides the frame cap for one run; `OPENFPS_GRAPHICS_THREADS=plain` turns off raised render and backend thread priorities; `OPENFPS_TONEMAP=aces` gives the old day tone curve.
- The baked tail can be read from Steam Audio's own probes: `TailBakeReader` loads 64 m cells and their neighbours as Build jobs, checks a geometry key, and a missing or stale cell traces live. `AudioWorldOptions.TailBakeFolder` and `TailBakeOn` are off by default; not yet heard.
- Library changes: `ScoredCandidate` is now a struct value, not a class; `EngineProfile.IdleRateDamping` is new (0 by default, 3 on the 2.0 sport four; stored profiles omit it at 0, so only the two sport fours' engine tables are recorded again).
- `Thunder.Buffers` = 4 and `GlassFracture.Workers` = 6 are fixed constants, and `Thunder.Options.Threads` still overrides.
- Graphics hosts: `ClientSettings` has `GraphicsFps` (60) and `GraphicsQuality` (High) with `/graphics fps` and `/graphics quality` commands; `Renderer.FrameCap` and `FrameCapOf` read the cap each frame.
- A light's fitting stays out of shadow passes through a new `castsShadow` flag on `Scene.Mesh` and `Part` (through `ofg_mesh_add`), and people use `ofg_mesh_person`; a host that draws rebuilds the graphics library.
- Cotton, Denim and Wool are new material rows, aliases of Fabric for sound, with their own light cards; because OpenFPS.Materials is wire source and AcousticRegistry is a door source, the wire hash and door fingerprint moved and the server and Windows client deploy together.
- `ClientSettings.GraphicsBackend` gains Auto, the default: Linux reads `/sys/class/drm` and Windows DXGI's adapter list for a discrete card. Mouse look adds two settings, sensitivity (0.07 degrees per count) and invert Y.
- The people's garments (Garments.bin.br, People.bin.br version 2) and double-sided cloth changed `openfps_filament.cpp` and `cloth.mat`: a host that draws rebuilds the graphics library, and the Windows DLL comes from GitHub Actions.
- The server's `GameServer` is split into files by part, a move only; nothing it does changes.
- New lab switches, none of them in the game: the busy street's `blocks` (late mixer blocks), `--bake-field`, `--room-echoes order=`, and the headroom switches (echo order, budget shares, engine echoes and voices, `people=off`, `speech=off`, extra cars).
- The direct tail read-back is allowed only on Linux with the exact `libphonon.so` it was tested on, checked by the mapped file's SHA-256; anything else, Windows included, convolves as before and says so once in the log.

## Before you update

The server and the Windows client must be updated together because the wire hash changed. Before an updated server is reached from outside, start it once on its own machine with `OPENFPS_ADMIN_PASSWORD` set, or log in there as admin and choose Change password: admin/admin123 is refused from any other address. The text gateway now listens on the machine itself; set `OPENFPS_MUD_BIND` to reach it from outside. Door and engine-table renders are made again on first run. The old engine table folder `engine-0b1eade9a3ab-v1` in the render cache can be deleted.

Final hashes: wire 7a29cb65cacc (was 728751ba4533), door fingerprint 90de782fe5a3 (was 86b7d2f299bb), cart fingerprint e4432880b7d3 (was 65bbeb01e294), engine table fingerprint f0b25e2c973e.
