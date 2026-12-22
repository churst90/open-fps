# Snow lying, tyres in loose ground, traction, and flooding

Cody, 2026-12-09: "begin working on the other models like snow as well. how about vehicles driving over
crunchy leaves, vehicles driving on snow textures like fluffy, chunky, etc and traction....ice is slippery,
how about hydroplaning? Flooding?"

This is the plan for the loose layers after the leaf litter (docs/PHYSICS_BOUNDARY.md stage 5, item 7), the
tyre's side of them, and standing water. It is written against what is already built, which is more than it
looks from outside.

## 1. What is already there

- **Hydroplaning is built** (docs/WET_ROADS.md section 2). Rain makes a water film on the road
  (`RoadWater`). A film thicker than the road texture lifts a tyre by Gallaway's 1979 equation, which takes
  the tyre's pressure and tread (`RoadGripLaw.AquaplaningKmh`). The grip lost goes into `WheelDynamics`
  each step: a car at 110 km/h in violent rain keeps 0.45 of its dry grip, and kerbside puddles take more.
  Section 4 below adds the water that stands deeper than a puddle.
- **Packed snow and ice have their grip** in the road table (`RoadSurfaces`): 0.2 and 0.1 against dry
  asphalt's 0.85, from Wong. Nothing in the weather puts snow or ice on a road yet, so no wheel has ever
  stood on either.
- **Snow is a material**: its acoustic absorption, a flow resistivity of 12.5 kPa s/m² for the ground's
  answer (so fresh snow quietens a whole street, as it does), a footstep set (`snow_02`), a strike law and a
  light card. None of it is used, because no ground reads as Snow.
- **Snow falls**: the weather turns rain to snow below freezing, with Gunn and Marshall's size spectrum and
  fall speeds (`Precipitation`). It never lands.
- **The litter layer** (`LitterField`) has `LitterKind.Snow` already reserved, one store per map per 8 m
  cell, the same on server and client.

So the main job is a store that makes snow lie and makes the ground read as Snow where it lies. The footsteps,
grip, ground acoustics and picture then follow from rules already built. The rest is sizing that store by
physics: how deep, how dense, how wet, how packed.

## 2. Snow lying

A `SnowPack` beside the litter, in `OpenFPS.Environment`, per ground cell, as data. It is its own store, not a
litter kind: snow lies everywhere, on roads and roofs as well as under trees, and it buries the leaves.

Each cell holds four numbers, each with a published law:

- **Water held, mm.** Snowfall adds the precipitation rate in water mm. Melt takes it away by the degree-day
  law, about 3 to 5 mm a day for each degree above zero, and more in rain (Hock 2003, J. Hydrology 282).
- **Density, kg/m³.** Fresh snow by Hedstrom and Pomeroy (1998): 67.9 + 51.3 exp(T / 2.59), which is about
  70 at -10 °C (the fluffy kind) and 120 at 0 °C. It settles under its own weight over days, to 250 to 350
  (Anderson 1976's compaction, the one SNTHERM and Crocus use). Depth is water over density.
- **Liquid share.** Melt water held in the pack, up to about 5 % by volume before it drains. A wet pack
  balls up, slushes under a wheel and refreezes into ice at night.
- **Packed share.** What wheels and feet have pressed. A tyre presses the snow under it to about 500 kg/m³
  (the packed snow of the grip table). Traffic in a lane packs it in a few hundred passes, and a refreeze
  turns packed or wet snow to ice.

Cody's textures fall out of these:

| What it feels like | How the layer has it |
|---|---|
| fluffy powder | fresh, cold (density under 100), dry |
| settled | days old, 200-350 |
| wet, heavy, slushy | at or above 0 °C, liquid share up |
| chunky, crusted | refrozen after a thaw: an ice crust over softer snow |
| packed | under wheels or feet, about 500 |
| ice | packed or wet snow refrozen, or rain freezing on a cold road |

**Where it does not lie.** Rules, not maps:

- Indoors, and under a roof, by the sky ray the rain already uses.
- Water bodies.
- Very thin on a warm road for the first hours, because the ground holds heat. No ground temperature is
  modelled yet; to begin with, the road's first millimetres of water melt. That is a stand-in, named as one.

**What reads it.** Where a cell holds more than about 1 cm of snow, its top material is Snow, or Ice where
the ice share wins. That works the same way the litter's top already does for footsteps. Then:

- Footsteps read the snow set, with depth and density setting how far a foot sinks.
- Tyres read the Snow or Ice road surface.
- The ground's acoustic answer reads Snow's flow resistivity: fresh snow is the quiet street.
- The picture reads the Snow light card.

Under about 1 cm, the ground's own material still answers, with the snow only dusting it.

**Wire.** The server owns the pack; clients make the same from the same weather, as the road water is. If the
weather is sent already, nothing new crosses the wire. The packing by wheels is the one part that differs per
client, so either the server sends packed cells along a lane, or each client packs from the vehicles it sees
(they see the same ones). Decision 2.

**As built (step 1, 2026-12-21).** `OpenFPS.Environment/SnowPack.cs`, stepped by the server's `SnowSystem` with the
road water, heard by nothing yet.

- One column per bed, not per cell: the open ground and the roads. Every cell of a bed has had the same weather, so
  until step 2 reads roofs and water, and step 3 packs lanes, cells would only repeat one column.
- A column holds snow water, its density, liquid water and ice, in mm. The laws are the ones above: Hedstrom and
  Pomeroy's fresh density, mixed by volume into what lies; 4 mm a day a degree (Hock); rain's own heat, c_w T / L_f;
  liquid held to 5 % of the depth; HBV's refreeze, 0.05 of the melt rate per degree of frost (Bergström 1976), so a
  night at -8 °C freezes under a millimetre and a crust takes days; Anderson's settling with CLM 4.5's constants,
  the overburden in kg/m² as CLM takes it, fastest the first day.
- The road's two stand-ins, named in the code. The first 2 mm landing on a bare road melt (the ground's heat),
  given back once the road is bare in air above 0 °C. The ploughs (decision 3) take a day's share of the deepest the
  road has been each hour, so a road is clear a day after its deepest, while the open ground stays white.
- What reaches the roads' water and the ground water is now what drains out of the snow: rain through it and its
  melt. With no snow lying the rain passes through to the ulp, so the roads' water is as it was.
- A long step (a map asleep) is taken in ten-minute steps, at most a week.
- The pack is sent whole (`WorldStateUpdate.Snow`, ten floats appended), as the road water is, not remade on the
  client: snow set by `/weather snow` is the server's alone. An older server's nothing is no snow.
- `/weather` says it: "Snow lying 6 centimetres deep, powder; 3 centimetres on the roads." The feel is ice, wet,
  crusted, powder (under 100 kg/m³), fresh (under 200) or settled.
- Found on the way: snow set by `/weather snow` had counted as rain at its rate, wetting the roads, the fire's fuel
  and the leaves. Held snow is no rain now.

**As built (step 2, 2026-12-22).** The ground reads the pack; with nothing lying, no reader casts a ray or
changes a surface.

- `SnowGround` (in `SnowPack.cs`): a bed's top is Snow from 1 cm deep, or Ice where the ice outweighs the snow
  water. The road bed is the carriageway's material (the table's `Carriageway`, asphalt); everything else is open
  ground. Snow and Ice are `Frozen` in the material table, which is what buries the leaves (`LitterField.LiesOn`).
- `SnowLying` is the two tops, swapped whole into `WorldWeather.Snow` on each world update on the client, and kept
  per map by the server's `SnowSystem`. Water takes none.
- The sky test: the audio world casts one ray up, against the static geometry only, from 10 cm over the ground; a
  hit within 100 m is a roof and the floor's own material stands. The server's driven cars cast the same ray in
  its triangles. Indoors falls out of this.
- Footsteps and landings (yours and others') read it first, so snow wins over the leaves. The falling-snow stand-in
  that turned any step to Snow in cold precipitation is gone; snow is now where it lies.
- The ground's answer reads the bounce point's surface inside its existing 0.25 s, 1 m cache, so snow's flow
  resistivity (12.5 kPa s/m²) takes the bounce's treble off: the quieter street. Measured on a concrete yard, the
  reflected treble falls from 0.60 to 0.19, about 10 dB; under a roof it is unchanged.
- Tyres: a driven car's wheels take Snow or Ice as their surface and grip (`VehicleStep.Input.SnowAt`); the road
  water on the wheel is still the ground's own. Traffic reads the road bed with no sky test, as the road water
  does, because the roads know no tunnels or decks yet.
- Not yet: the trailer's wheels and the carts keep the ground's surface; the picture is left to the graphics
  session (the Snow light card is there); Ice footsteps play the Tile recordings, unheard, as none of ice was made.

**As built (step 3, 2026-12-22).** Wheels and feet press the snow, and a thaw then a frost turns what they pressed
to ice: the black ice. With nothing lying, nothing is pressed or kept, so the replays are as they were.

- `SnowTracks` (`OpenFPS.Environment/SnowTracks.cs`): metre cells, kept only where something pressed, each holding
  per bed the share of its snow pressed, the share of that wetted by a thaw, and the share refrozen. A metre is
  about a tyre's track across, so a lane's two wheel tracks are cells of their own and the crown between stays loose.
- Each pass presses a hundredth of the loose share left, so a lane is 26 % packed after 30 passes and 95 % after
  300: the plan's "a few hundred". Each point rolls over the cells between its last sample and this one, in half-cell
  pieces, so a far car sent five times a second presses the same cells as one sent every tick. Faster than 120 m/s
  between samples is a jump (a teleport, a respawn) and presses nothing.
- A foot presses as a tyre does: a stand-in until step 4 gives each its own pressure and sinkage.
- The weather on the cells, once a second: new snow buries what was pressed in the share it adds; a thaw wets the
  packed snow not yet ice while the bed holds water; a frost freezes the wetted share in the share the bed's own held
  water freezes (the pack's HBV refreeze), the water binding the grains it holds. A bed melted or cleared bare takes
  its cells with it.
- A cell reads Ice where its ice outweighs its snow, as a bed's top is read: the bed's ice plus the refrozen share
  against the rest. Measured: two hours of moderate snow at -5 °C, 300 passes, three hours at +2 °C and twelve at
  -8 °C leave the lane 76 % refrozen, Ice, and the snow a metre beside it Snow. The next snowfall covers it again.
- Packed snow reads as Snow, whose grip in the table is already packed snow's (0.2); loose snow's drag came with
  step 4, its own grip is still to come (section 3).
- Who presses (`SnowFootprints`, in `OpenFPS.Models`, so the server and the clients read the same): a known
  vehicle at each wheel, front axle first and left before right as the wire has them; a body on foot at its middle.
  Riders press nothing, nor a player in the air. Trailers keep the ground's surface, as their wheels did in step 2.
- Cody's decision 2: the server presses its own copy each tick after the traffic, from its entities
  (`SnowSystem.Press`), for the grip it drives with; each client presses from the states it is sent, as it folds
  them in (`ClientWorldState.HoldThrough`), and steps its copy with the weather on each world update. Nothing new
  crosses the wire. Fed the same states, server and client press the same cells to four places.
- Readers: `SnowLying.At(material, x, z)` is the top at a place, so footsteps, landings and the ground's answer
  (`AudioWorld.SurfaceAt`) and a driven car's tyres (`DrivingSystem.SnowUnder`) read the cell under them. Traffic
  reads the cell each of its wheels last pressed (`SnowTracks.TopUnder`), a tick behind.
- Where a client's copy differs, it is because it saw less: it joined late, or a thing was out of its range. A
  client knows another player is seated only from that player's definition, which boarding does not resend; a
  seated player it takes for a walker presses one point beside the car. Accepted with the decision.
- Not yet: the trailers and the carts press nothing; the picture of a lane is the graphics session's; ploughs and
  grit are decision 3's, later.

## 3. A tyre in loose ground

**On leaves.** A wheel over a litter cell:

- crushes some leaves, so the cell's cover falls a little at each pass;
- throws some up behind it, as the bus's air does now, but from the tread;
- sounds as the litter's own texture. The approved `LitterSynth` voice stays as it is; the tyre only drives
  it with a contact rate, the way a footstep would.

Dry leaves under a tyre are a crunch. Wet leaves are slick: a mat of wet leaves on a road is known to lose
grip, and the railways measure it on the rail. A figure for a road tyre on wet leaves is still to be found.
Until it is, wet leaves stay at the wet-road grip. That is decision 4.

**As built (step 5, 2026-12-22).** A wheel on dry leaves breaks some, throws some up and is heard crushing them. It
runs with the litter layer, behind the moving-air lever; nothing about it goes on the wire.

- Each tick the server, and each frame a client, rolls every vehicle's wheels over its own copy of the layer
  (`LitterField.Roll`, from `LitterSystem.Roll` and `ClientAudioSystem.RollLitter`). The wheels and their tread
  widths are the ones that press the snow (`SnowFootprints.Of`, `TreadsOf`); a dual wheel is two treads side by
  side. Each wheel's run since it was last seen is cut into half-cell pieces, and each piece adds its tread's
  width times its length to the pressed ground of the cell under it. A jump faster than any vehicle rolls nothing.
- The layer's once-a-second step takes what was pressed. In a dry cell, a quarter of the pressed share is
  thrown aloft, scaled by how far the wheel's speed is over the cell's lift threshold, the same law the air
  uses. Half of the rest is broken and leaves the cover for good (`ThrowSharePerPass`, `CrushSharePerPass`;
  both unsourced). Leaves thrown up do not settle in the step they were thrown, and the air carries them as
  any others. Wet leaves are pressed, not broken or thrown.
- A car crossing an 8 m cell at a walk presses about a tenth of it and breaks 4.9 % of its cover; thirty cars
  leave 22 %. At 20 m/s a pass throws up half as much as a pass at a walk breaks, and breaks a quarter
  less.
- Where a vehicle's wheels are on dry leaves now is its contact: the wheels' middle weighted by what each
  presses, their spread, and the covered ground they press a second (tread width times speed times cover,
  summed). A contact lasts a quarter of a second after its last roll.
- `MovingLitter` hears the two strongest contacts for their distance in two slots after the four cells'
  (`LitterFeeds.ContactSlots`). The approved `LitterSynth` voice is not changed; it is driven as a footstep
  would drive it. Its leaves strike at the heel's speed (the air is `LitterSynth.FootstepAir`). They strike
  as often as feet would on the same ground: the footstep recordings' 55 clicks a step, over a 0.025 m²
  sole, is 2,200 clicks for each square metre pressed (`MovingLitter.ClicksPerSquareMetre`; the sole is
  unsourced). The economy car at 10 m/s on full cover presses 7.8 m² a second: 17,160 clicks a second, over the
  voice's 6,000 written one by one, the rest made up in level.
- The tyre's own voice still takes gravel for leaves where a cell's cover is half or more (`SnapshotSources`), so
  a worn lane goes back to its road.
- Not yet: the trailers and the carts roll nothing; wet leaves keep the wet-road grip (decision 4); a leaf
  thrown up is not pushed back along the wheel's track, it goes where the air takes it.

**On snow.** Two things change. Sinkage and resistance come from CRREL's shallow snow model (Richmond, Shoop and
Blaisdell, CRREL Report 95-7, 1995), which is open and was fitted to wheeled vehicles in shallow snow. Bekker's
law with Wong's constants was planned first, but Wong's tables are not open.

- **Sinkage and resistance.** A tyre sinks until the snow under it is pressed to a final density set by its
  contact pressure. Pushing snow aside and compacting it is a rolling resistance that grows with depth. Fresh
  powder is deep and soft, so a car slows, and past about the ground clearance its underbody ploughs and it stops.
  Packed snow barely sinks.
- **Grip.** Packed snow and ice use the table's figures. In soft snow, traction is the snow's shear
  strength under the tread plus the packed track, which is more than packed snow in shallow fresh snow and
  far less in deep slush.
- **Temperature.** Ice near 0 °C has a water film and is the slipperiest: about 0.05, against 0.15 or more
  at -10 °C. The figure comes with a source when it is built.

**Sound on snow.** The ground answer quietens the tyre at once. The tyre's own sound on snow is crushing,
like the litter: bonds break between grains, so cold snow squeaks and wet snow hisses and slushes. The cold
squeak below about -10 °C is a known, measured effect and the deciding feature by ear. This is a new
synthesis, built the way the litter was: measured against open recordings, with Cody judging.

**As built (step 4, 2026-12-22).** Loose snow slows a car and deep snow stops it. With no snow under a wheel nothing
is worked out, so the replays are as they were.

- The law (`SnowSinkage`, `OpenFPS.Physics/SnowSinkage.cs`), from CRREL 95-7:
  - Sinkage z = h (1 - ρ0 / ρf). ρf is the final density from the report's table by contact pressure: 500 kg/m³ up
    to 210 kPa, 550 to 350, 600 to 700, 650 above. The tyre's inflation stands in for the contact pressure. The
    report's linear fit (eq 7) gives nearly ice's density as printed and sinks deeper than its measured ruts; the
    table fits them.
  - A tyre through untouched snow: 13.6041 (ρ0 w a)^1.26 newtons, with w the tread width and a the arc it sinks,
    r acos((r - z) / r). It gives 186 N where the report measured 175 (12.7 cm at 110 kg/m³) and 413 N where it
    measured 435 to 877 (15 cm at 230).
  - A tyre in the rut of one ahead on its side: 0.0475 of its load, and 0.0246 for a third; past 22 cm, times the
    depth over 22 cm, for the snow falling back in. A fourth adds nothing.
  - The underbody: once the deepest tyre has sunk past the ground clearance, the gap between the tyres ploughs the
    snow above it by the same law. For the report's Jeep (28 cm sinkage, 14 cm clearance, 160 kg/m³, an assumed
    1.2 m gap) that is 860 N against the 734 and 770 measured. The report also offers a flat 1.25 times the tyres'
    resistance. Carrying the body on the snow (high-centring) is not modelled; the plough's drag stops it.
  - Fitted for 10 to 37 cm at 110 to 250 kg/m³. Outside that it is taken as it stands.
- Ground clearance is the suspension's (`SuspensionSpec.GroundClearanceMetres`), from the ride-height table on
  Wikipedia's "Ride height": a car 165 mm, a sports car 135, a pickup 225. Trucks, buses and racers are stand-ins
  until their own are found.
- `WheelDynamics` works the drag out once a step from each wheel's loose snow (`SetSnow`). It slows the body
  whichever way it moves but never pushes it back, so a push the drag outweighs leaves the car where it is: stuck.
  The tyres are not asked for more.
- The loose snow is the bed's snow at its density less the share a lane has pressed there, and none where the top
  is ice (`SnowTracks.LooseAt`, `SnowLying.LooseAt`). A driven car reads it at each wheel under the open sky
  (`DrivingSystem.SnowUnder`); traffic reads the cell each wheel last pressed (`SnowTracks.LooseUnder`).
- Measured on the economy car: 10 cm of powder at 80 kg/m³ takes 364 N, 3.2 % of its weight; asking 2 m/s² for
  3 s it reaches 2.9 m/s against 3.8 on packed snow. In 50 cm at 100 kg/m³ the drag is 2.0 kN and it does not
  move. A lane of 300 passes leaves 5 % of the loose snow.
- Not yet: loose snow's grip (its shear strength) stays at packed snow's 0.2 until a figure is found; ice near
  0 °C keeps the table's 0.1; feet do not sink; the trailers, the carts and traffic held to a line feel no drag.

## 4. Flooding

The road water today is a film, the gutter flow and kerb puddles. Flooding is the water those cannot take:

- **Inlets fill.** Each kerb inlet captures what HEC-22's inlet law allows. The rest runs on down the kerb
  and gathers at low points.
- **Low points pond.** Water stands to a depth set by what runs in less what drains away, on the terrain's
  own low spots, found once from the height map (no hand-placed floods).
- **A vehicle in deep water:**
  - wades, with a drag that grows with depth and speed;
  - splashes, from the bow wave;
  - and floats past a depth set by its buoyancy against its weight. The US National Weather Service puts it
    at about 30 cm for many cars and 60 cm for most, and the game works it from each body's own volume and
    mass.
  - Water in the engine's intake stalls it.
- **Sound:** wading, the bow wave and splash, with drains gurgling at their capacity. The running water
  (docs/RUNNING_WATER.md) already has the pieces for flow and drains.

This is larger than the snow. It needs the terrain's low points and the inlets first.

## 5. Things to add to the catalogue

These are data in `OpenFPS.Models/Catalogue.cs`, each with a material, mass and shape, like the 69 of
2026-12-07 (docs/OPEN_WORLD.md 4.1). Their look is the graphics session's.

- **Drinks containers:**
  - an empty aluminium can (the full cola can exists);
  - glass and plastic bottles, full and empty, in a few sizes;
  - a red party cup of polystyrene, with its stack.
- **Bags:**
  - a plastic carrier bag and a paper grocery bag, both containers;
  - a bin bag.
- **Clothing:**
  - a coat, a jumper, a hat, gloves, a scarf, boots and trainers;
  - each with a warmth figure (clo, the measure of clothing insulation) for when the cold reads it;
  - fabric is already a material.
- **Boats:**
  - a rowing boat, a canoe and a small motor boat;
  - these need water to float on, so they are a vehicle task with buoyancy, not just catalogue entries;
  - filed in docs/BACKLOG.md.

The light things, the cups, bags and cans, are also the ones the moving air will lift: a can rolls and a bag
blows in a gust. That needs loose things to read `AirSample` (stage 5's last reader) and is listed there.

## 6. The order

1. **The snow pack as data.** It falls, settles, melts and refreezes per cell, on server and client, and is
   tested against the published laws. Nothing hears it yet. Done 2026-12-21, one column per bed (section 2).
2. **The ground reads it.**
   - Over 1 cm, the top material is Snow or Ice.
   - Footsteps, tyre grip, the ground's answer and the picture all follow.
   - This is the first step with something to hear: snow quietens the street.
   - Done 2026-12-22 for footsteps, the ground's answer and tyres; the picture waits on the graphics session
     (section 2).
3. **Wheels and feet pack it.** Lanes turn to packed snow, then to ice after a refreeze. This is the black
   ice. Done 2026-12-22: the server and each client press their own copy from the same things (section 2).
4. **Sinkage and rolling resistance.** CRREL's shallow snow model in `WheelDynamics`: deep powder slows and
   stops a car. Done 2026-12-22 (section 3).
5. **Tyres on leaves.** Crushing, throwing up, and driving `LitterSynth` from the contact. Done 2026-12-22
   (section 3).
6. **Snow's own crunch and squeak**, as a new synthesis, judged by ear.
7. **Flooding:** inlets, ponds, wading and floating.
8. **The catalogue additions**, which can run beside any of the above, with the graphics session alongside.

Steps 1 to 3 change only new files and the readers' choice of material. Step 4 changes `WheelDynamics`, so it
was done alone; with no snow it leaves the driving replays as they were. Step 5 touches the litter and the tyres. Step 8 touches only the
catalogue and can run in parallel.

## 7. Decisions for Cody

Cody took all four recommendations on 2026-12-10: snow by `/weather snow` first, each client packs the lanes, ploughs
and gritters later, and wet leaves keep the wet-road grip until a figure is found.

1. **Snow in the city.** The game takes the weather it is given. Should snow be tried by `/weather snow`,
   or should a winter be possible from the real weather? Recommended: the command first.
2. **Who packs the lanes.** The server sends packed cells, or each client packs from the vehicles it sees.
   Recommended: each client, since they see the same vehicles and nothing new crosses the wire. The server
   packs its own copy for the grip it drives with.
3. **Ploughs and gritters.** Real streets are cleared. Without them, a long snow buries every road.
   Recommended: later, as city vehicles running the bus routes; until then snow melts off the roads after a
   day.
4. **Wet leaves on the road.** Keep the wet-road grip until a measured figure for a road tyre on leaves is
   found, or take the railway's figure scaled. Recommended: wait for a figure.
