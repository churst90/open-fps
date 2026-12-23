# Waiting on the ear

What is built and measured but not yet heard by Cody in the game, with where to stand to hear it. Moved out of
todo.md on 2026-11-27 word for word. Restart the server and update the client first. Clear items as they are
heard: approved goes to changes.md, a note goes back to todo.md as work.

- The semi truck as a long-nosed tractor (2026-12-21, changes.md). Restart the server and update the client (the wire
  hash moves). The Tunnel truck runs north and south on x 3 between y 380 and y -292. Beside its lane on Main Street
  (`/tp 7.0 100.0 0.2`) let it pass both ways: the engine should now be heard from under a bonnet ahead of the cab, as
  a car's is, and the stack from behind the cab; its cruise is about half a dB brighter than before. At the tunnel's
  north mouth (`/tp 7.0 -199.5 0.2`) hear it go in and come out. Say whether the engine sits in the right place, and
  whether the brighter cruise is right. Both spots checked with AudioLab `--walk-pair ears=`.
- City Hall's sliding doors and the login's footsteps (2026-12-16, changes.md). Update the client; the server is
  unchanged. Stand in the lobby (`/tp 60.0 109.6 0.1`) and walk out through the entrance to the street
  (`/tp 60.0 122.0 0.2`) and back: the leaves' run should stay even from start to end, with no jump in level partway
  through. At login, the first steps should be plain footsteps with their echoes, with no doubled or cut step.
- A pushed cart held steadily (2026-12-15, changes.md). Restart the server only; the client is unchanged. In the
  garage's cart shelter, where Cody stood on 2026-12-15, E takes hold of the flat-bed trolley or the shopping cart:
  walking with it, its wheels should roll under your steps, with no metal bumps against it and no stutter in the walk.
- Near engines (2026-12-12, changes.md). Renders in ~/openfps-listen/starve-hold/: clean, drop (as it was) and hold
  for two cars. In the game, `/tp 13.5 -98.5 0` by the garage with the graphics on: engines that cut in and out
  should now hold through short stalls. Let the client run a few minutes first so the tables are built; `/enginedetail`
  says how many are ready.
- A thrown thing sliding on the floor (2026-12-09, docs/PHYSICS_BOUNDARY.md 18.25). Restart the server and update the
  client (the wire hash moves). `/give cardboard_box`, `/give first_aid_kit`, `/give water_bottle` and `/give basket`,
  and Shift+Q each to throw it. In the hangar's middle (`/tp 254.0 190.0 0.1`, 260 mm of concrete under a steel roof,
  empty for 24 m each way), face any way: after the landing, a scrape that runs a second or two along the floor and
  slows to a stop, following the thing as it goes, not a loop. Then on Main Street's asphalt (`/tp 3.0 -120.0 0.1`,
  mind the traffic), the same things: rougher and louder than the hangar's smooth slab. On the clerks' carpet in City
  Hall (`/tp 47.0 111.6 0.1`) a soft brush, and on a house's wooden floor (`/tp -415.0 106.0 0.1`) a short skid, if
  there is room. Say whether each is too loud or too quiet: on smooth concrete and wood they are 20 to 40 dB under the
  old scrape law, on asphalt within a few dB of it. A crowbar or the shovel is heard landing and hopping, not sliding.
  Only the two nearest slides are heard at once. Each slide starts about a tenth of a second to 0.7 s after it begins
  (a rifle on wood is the slowest), and is heard stopping up to 0.7 s late. (Spots from the drop entries below, checked
  there.)
- Cooking on the gas hob (2026-12-07, docs/COOKING.md). Words only, no sound yet beyond the burners and the tap.
  Restart the server and update the client (the wire hash moves). In the first ground-floor flat's kitchen,
  `/tp -29.5 -96.8 0.1`, facing west: the hob is 0.6 m in front, the sink 1.1 m away to the right (checked by
  CookingTests with StandingSpots). `/give frying_pan` and `/give chicken_breast`, Q the pan ("on the front left
  burner"), Q the chicken ("in the frying pan"), E twice for medium; about 11 minutes later "The chicken breast is
  cooked." Shift+I reads the pan as it goes. G or `/take chicken`, then U. For water, `/give saucepan`, stand by the
  sink and E to fill it while the tap runs, then Q it at the hob and `/heat saucepan high`: it boils in about six
  minutes. Check E there works the hob, and that from the sink's side it works the tap.
- APPROVED by Cody 2026-12-09 (renders heard: "the stone splashes sound great"; in-game check still open): a stone
  into water (2026-12-07, docs/OPEN_WORLD.md 7.8). Renders, not the game yet: ~/openfps-listen/stone-splash/
  has thrown-14ms-from-2m-5m.wav (a 14 m/s throw from 2 m up, heard from 5 m) and dropped-from-1m-5m.wav (from 1 m),
  and the same from 20 m, at game level, with a README.txt. Listen for a splash with a low bubble ring and drops falling
  back, no knock like a stone on a floor, the throw bigger than the drop. In the game (city, Elm Park fountain), restart
  the server and `/give stone`. Throw: `/tp -328.5 220.9 0.2`, south of the basin and west of the rocks, face north,
  Shift+Q; it lands about 7 m out, clear of the pedestal. Drop: `/tp -328.5 224.0 0.4` stands on the pool itself, Q
  drops it at your feet. Then try E on what sank (it cannot be taken). A can of beans (`/give beans`) floats by its
  declared size and weight (888 kg/m3; a real full can is near neutral) and can be taken. To hear it from 5 m, a
  second player at `/tp -328.5 215.9 0.2`. All three checked with `--walk-pair ears=`.
- City Hall (2026-12-07, docs/OPEN_WORLD.md 5.1). Walk in from the Foundry Street forecourt: the automatic glass
  doors, then a tall Tile-and-plaster lobby, the clerks' counter and glazing on the west, the shut lift doors on the
  east, the carpeted offices and records rooms under acoustic tile, the stair to the upper corridor, and the council
  chamber upstairs with its wood dais and rows of soft seats. The clock, ATM, vending machine, phones and lift
  machinery are not there yet. Listen for the size and materials of each room, the entrance leaves, the steel stair
  and back doors, the knob doors and the chamber's double doors. Start at the spawn in the lobby: the entrance is
  behind you to the north, through the brick forecourt.
- The catalogue of things (2026-12-07, docs/OPEN_WORLD.md 4.1). On the city, walk Elm Park's lawn and
  the ground under its trees and step through Nature with comma and period: fields, chanterelles, a fly
  agaric and a death cap, berries, wild garlic, hazelnuts, flowers, a feather and firewood, each named and
  placed. Take one with E and use a mushroom with U: an edible one puts back energy, a poisonous one says
  you feel sick (never below one point of health). On Magnolia or Albany, press G at a grocery shelf and
  hear the tins, packets, fruit, bread, meat, eggs, milk, drinks and coffee among beans, peas and rice; at
  a hardware shelf, the hammer, screwdriver, wrench set, saw, shovel, axe, jack and tyre iron among paint,
  rope and screws. Drop a few from a height and listen for the shape and material doing the sound: a bar
  rings, a tin shell, a paper packet thuds, a glass bottle rings. Shift+comma should say "Nature, none
  nearby" on bare pavement. Spots to be added by Claude.
- APPROVED for now by Cody 2026-12-09 ("generally better"; the cardboard and plastic boxes on wood sound small,
  docs/BACKLOG.md "Scrapes, rolls and boxes heard"): drops on the floor as built (2026-12-08, docs/PHYSICS_BOUNDARY.md 18.22). Restart the server and update the
  client (the wire hash moves). `/give crowbar`, `/give cardboard_box` and `/give first_aid_kit`, and Q each to drop
  it. On a house floor `/tp -415.0 106.0 0.1` or the council chamber's dais `/tp 65.0 100.7 4.1`: the floor's knock,
  hollow and woody, should lead and the crowbar's ring sit under it. On the garage's concrete `/tp -66.0 62.0 0.3`
  or the hangar `/tp 254.0 190.0 0.1`: a hard short tick and the crowbar ringing on. On carpet, City Hall's clerks'
  office `/tp 47.0 111.6 0.1`: the crowbar goes through the pile to the slab, a duller knock than the garage's; a
  bottle stops in the pile, soft. The carton should be a dull thump everywhere. On by default since 2026-12-08 (start
  the server with `OPENFPS_DROP_INTIME=0` to compare the half-sine drops); say whether the drops are too loud: they
  are 15 to 40 dB above the half-sine ones. Every landing now renders inside the 0.4 s a strike waits (at most 0.26 s
  in Release), carpet included. Renders, half-sine and in time on four floors, in ~/openfps-listen/drop-floors/ with
  a README.txt (made before the switch: the stops of large things and carpet have changed since). The floor under
  each spot was checked with `DroppedThings.FloorUnder` on the city map: the house wood 60 mm on the ground, the dais
  wood 450 mm on carpet on concrete, the garage concrete 250 mm on the ground, the hangar concrete 260 mm, the
  clerks' office carpet 50 mm on concrete 170 mm.
- APPROVED for now by Cody 2026-12-09 ("generally better"; the cardboard and plastic boxes on wood sound small,
  docs/BACKLOG.md "Scrapes, rolls and boxes heard"): the cardboard box as cardboard (2026-12-08, docs/MATTER.md). Restart the server and update the client (the wire
  hash moves). `/give cardboard_box` and Q to drop it on the garage's concrete `/tp -66.0 62.0 0.3` and on the
  house floor `/tp -415.0 106.0 0.1`: a short papery knock near 1 kHz over a dull drum, gone in a tenth of a second,
  not the wooden crate's second-long ring. Renders before (as Wood) and after in ~/openfps-listen/cardboard/, files
  106 and 112. (Spots from the drop-laws entry below, checked there.)
- APPROVED for now by Cody 2026-12-09 ("generally better"; the cardboard and plastic boxes on wood sound small,
  docs/BACKLOG.md "Scrapes, rolls and boxes heard"): dropped things, three laws (2026-12-08, docs/PHYSICS_BOUNDARY.md 18.21). Restart the server and update the client
  (the wire hash moves). `/give crowbar`, `/give first_aid_kit` and `/give cardboard_box`, and Q each to drop it. On
  concrete, the parking garage, `/tp -66.0 62.0 0.3` (or by its edge, `/tp -118.0 62.0 0.3`), the hangar
  `/tp 254.0 190.0 0.1` or the Union roof `/tp 12.0 29.0 30.3`: the crowbar should clang and ring on for a second
  or more, with no low floor thud under it; the kit a short hollow plastic knock, the carton a dull hollow thump. On
  wood, the council chamber's dais `/tp 65.0 100.7 4.1` or a house floor `/tp -415.0 106.0 0.1`: the crowbar rings
  shorter and the floor answers a little more. On carpet, City Hall's clerks' office `/tp 47.0 111.6 0.1`: as
  before, dead. Body falls on concrete are a few dB quieter. Renders, before and after, in
  ~/openfps-listen/drop-laws/ with a README.txt. (x east, y north, z floor height; each checked with AudioLab
  `--walk-pair map=city ears=`, which names the floor under it.)

- The audio camera (2026-12-07, docs/OPEN_WORLD.md 7.7). Restart the server and update the client first. Press `=`
  in the street (Main Street, `/tp 4.0 120.2 0.2`), then W or the up arrow: the sound should move with the camera, your own footsteps stay where your
  body was, with a soft tick from your body. At a shop window the camera stops at the glass and still hears in; P
  reads "through the window: ...". From the middle of 49 Alder Street's
  flat roof (`/tp -413.0 109.4 2.9`) face east and move the camera off the edge, about 7 metres: "ground 3 metres
  down"; from the parking garage's roof by its east edge (`/tp -12.0 40.0 8.3`), about 8. A hit or a car coming at you
  should bring it home with a cue. The camera now reads shelter and indoor where it is, so a camera out of a doorway
  sounds outdoors while the body is still inside: in 49 Alder Street at its front door (`/tp -413.0 112.2 0.2`,
  facing north), open the door with E first (the camera stops at a closed door), press `=`, push the camera out with W
  about 4 metres to the pavement: the room's muffling and reverb should fall away as it passes the door, and come
  back as it returns. The pavement outside is `/tp -413.0 116.2 0.2`. Both spots are standable (checked by
  CheckCollision and the ground height in AudioCameraListenerTests).
- Moving air: the walk on leaves (2026-12-07, docs/PHYSICS_BOUNDARY.md 18.20). Cody heard the ear, the tree and the
  flame as fine. The first walk pair was the lab's synthesized footstep model and sounded "too white noisy, not
  crunchy"; the game does not use it: a step on the litter plays the recorded leaf footsteps. Files in
  ~/openfps-listen/moving-air/: walker_leaves_game.wav (the recordings the game plays) beside walker_road_game.wav.
  Listen for whether that walk is crunchy leaves. In the game, start both the server and the client with
  `OPENFPS_MOVING_AIR=1`. The moving air near things you can stand beside, each spot checked standable (the city, with
  both server and client started with `OPENFPS_MOVING_AIR=1`): the kerb at the Main Street bus stop
  (`/tp 5.8 -60.0 0.2`), when a bus pulls in or passes, a push of air ahead and a wake behind on the ear wind; under a
  tree in Elm Park (`/tp -340.0 168.0 0.1`), the leaves in the crown and the gusts through them (the nearest road is
  50 m away, so a passing car is only a faint addition here); the fire pit at 58 Alder Street
  (`/tp -325.0 141.0 0.1`), the flame leaning and flickering with the wind and a passing bus. Leaf litter now falls
  from the trees (2026-12-09, 18.26): walk on the Elm Park lawn under the trees (`/tp -340.0 168.0 0.1`, 2.8 m from a
  tree, checked standable) and the steps should be the leaf recordings; step onto the path at x -325 and they should
  be asphalt again.
- The apartment towers' front doors (2026-12-07): leaving, the push bar; coming in, the key and the pull. At Marlow
  Tower, stand in the lobby (`/tp -11.6 -102.0 0.1`), face east and open the front entrance with the door key: the bar
  goes in and the glass door swings out. Wait for the closer to latch it, then from the street (`/tp -7.6 -102.7 0.2`)
  open it again: the key goes in, turns, and you pull it, with no bar. Both spots were reached by /tp on a city
  server, which checks them with StandingSpots. If the door is already open nothing is pushed.
- A closer shuts behind you (2026-12-05, docs/DOOR_TYPES_EVENTS.md). The steel, glass front and glass pull doors start back as
  soon as you are out of their frame, 0.6 m past the door, instead of a second after you left a box a leaf's width deep; with the
  silent sweep that was about five seconds. A leaf still stops at anyone in its sweep, and a door opened and never gone through
  still waits 3 s. In Selby House, go out through the glass front door from the lobby (`/tp 11.8 157.4 0.1`) to the street
  (`/tp 8.0 157.5 0.2`), and through the stairwell's steel door from beside it (`/tp 17.5 157.5 0.1`) into the corridor
  (`/tp 20.3 157.5 0.1`); the latch should land about four seconds after you step through, while you are still close.
- Taking from several, shop shelves and a loaded cart (2026-12-05, changes.md; docs/OPEN_WORLD.md 4.7).
  On Magnolia (`/join magnolia tx`), at the Dollar General's shelf (`/tp -1179.1 1193.2 -2.6`, or the Country
  Food Market's `/tp -1033.3 1095.5 -3.0`; Albany's 7-Eleven `/tp 225.4 43.3 -0.5`; x east, y north, z floor
  height, checked with StandingSpots in ShelfStandingSpotTests), press G: the products should list "Beans, 12,
  shelf at chest height, ..." and so on, most nearly in front first; Enter or G takes one, and Q facing the shelf
  puts it back and raises the count. `/spawn trolley` puts a cart at your feet; take its handle, take one product
  from the shelf, and it goes into the cart. The cart's sound, empty and loaded, was heard good in the game on
  2026-12-10 (changes.md). Let go, press G at
  the cart for its contents, and Shift+I to hear what is in it.
- APPROVED by Cody 2026-12-08 (renders heard; in-game check still open): door leaves as hinged bodies (2026-12-05,
  changes.md; docs/PHYSICS_BOUNDARY.md 18.19). On by default since the approval; `OPENFPS_DOOR_BODIES=0` for the old lerp. Files in ~/openfps-listen/door-bodies/ (README.txt there), lever off beside lever on. In the city, beside a door
  in Marlow Tower: knob door (flat 00B) `/tp -20.7 -101.5 0.1`, steel push-bar (stairwell, floor 0) `/tp -18.2 -101.5 0.1`, glass push-bar
  (front entrance) `/tp -9.2 -101.2 0.2`; the glass pull door is on Magnolia (`/join magnolia tx`), the Dollar General's entrance
  `/tp -1179.2 1172.0 -2.6` (x east, y north, z floor height; all checked with StandingSpots through AudioLab `--walk-pair ears=`). Open each and let it go, or shut the knob door
  by hand. Listen for the closer's latch landing a little later than before (about half a second), the knob door's shut following how hard you
  shut it, a thing on the floor stopping a closing leaf, and a door held open while somebody stands in it. A gentle hand shut takes about 2.7 s.
- A person as eleven parts going down (2026-12-05, changes.md; docs/PHYSICS_BOUNDARY.md 18.16). Start the server
  with `OPENFPS_BODY_FALLS=1`; without it the old two-thud fall plays. Main Street, concrete, a clear stretch:
  `/tp 7.0 121.0 0.2` (x east, y north, z floor height; checked with StandingSpots in CartPlacesTests), and the
  parking garage: `/tp -119.6 60.0 0.3`. Shoot a walker there and listen for a run of separate knocks (knees and
  hips, trunk, arms, the head last and loudest) in place of two thuds, and for a walker shot while walking carrying
  forward. A hit that does not kill should jolt the person and make no floor sound. Lab files, parts beside scripted:
  ~/openfps-listen/body-falls/README.txt.
  Cody 12-05: "too hollow and fake, like it's a bunch of small tubes". The rework is parked (docs/BACKLOG.md,
  "Bodies and wheels"); this stays behind its lever, off, until then.
- The thrown stone (2026-12-07, changes.md). `/give stone`, then on the parking garage's roof half a metre from its
  east edge (`/tp -12.0 40.0 8.3`) face east and press Shift+Q: about a second and a half later the stone should
  knock on the street 8 metres down, out in front of you. Throw again from the middle of the roof (`/tp -16.0 40.0
  8.3`), looking a little down, and it should land on the roof itself, sooner and nearer.
- Edge warnings (2026-12-05, changes.md). On the city, from the middle of 49 Alder Street's flat roof
  (`/tp -413.0 109.4 2.9`) walk east: once, a second or so before the edge, it should say "Edge ahead, 3 metre
  drop", and not again while you stay there. On the parking garage's roof (`/tp -16.0 40.0 8.3`) walk east to its
  edge, then north along it: one warning; walk well away and back and it should say it again. From the top of Elm
  Park's fountain bowl (`/tp -325.0 227.0 1.7`) walk north: "Edge ahead, water below". A kerb or the Marlow Tower
  stairs walked down should stay silent. Try `/edges off` and the roof should be silent; in US units the depth
  should be in feet, not metres. Spots checked with AudioLab `--walk-pair ears=`.
- Walkers' minds and running (2026-12-04, changes.md). The city's Wharf Avenue, west pavement, where the most
  walkers pass: `/tp -137.8 0.0 0.2` (x east, y north, z floor height). Fire a shot and listen for the timid
  running away along their walk at the player's own run gait, a scatter of steps rather than one steady walk; a
  doorway hides those with nowhere farther, and after the danger some stand still a moment (a silent call for
  help). A shot should leave the brave ones about their day, and the city should not become a chorus of runners.
- Taking hold of a cart (2026-12-04, changes.md; docs/CONTACT_IN_TIME.md section 16). The cart makes no sound of its
  own until step 5; this is for the keys and the walk. On Main Street at `/tp 7.0 121.0 0.2` face north (the street
  is clear for 11 m ahead) and `/spawn cart`. Step forward and press E: you should be told you take hold. W walks you
  behind it, Shift runs, A and D turn you both, and J and L should do nothing. Your footsteps should follow the
  cart's pace and turn with it, and E lets go. Push it into a wall to hear your steps stop with it.
- Carts in the places (2026-12-04, changes.md): `/tp` to a spot a metre and a half beside a cart, and it is there:
  Magnolia's Dollar General bay, `/join magnolia tx` then `/tp -1175.8 1171.1 -2.9`; the city's parking garage, `/tp
  -119.6 60.0 0.3`. Both spots are checked with StandingSpots (CartPlacesTests). The cart can be bumped and walked
  round. E takes hold of it (step 4), and nothing is heard of it yet (step 5).
- Walker reactions through walls and doors (2026-12-04, changes.md): a shot or a horn now reaches a walker only as
  loud as the walls, doors and air let it, and what they say follows from how loud and sudden it is. Fire a shot or
  sound a horn from inside a shop or behind a building and listen to who answers and how muffled it is; the place to
  stand for each is not written yet.
- Canopies as roofs and every entrance as Alex's (2026-12-03, changes.md): invite Alex to a back door or an
  opening (the hangar's, the garage's street side, a tunnel mouth) and he should treat it as one of his places,
  named by the door or by the room it leads into; a person on a canopy that shelters a floor below should be
  said to be on a roof, while a wall's top or a suspended ceiling is not. The sound of the place is unchanged.
- The W16's sequential turbos (2026-12-02, changes.md): lab renders in ~/.cache/openfps-build/w16/renders,
  `--start-launch w16` from the kerb at 3 m, at the game's level with one gain for the folder. Tag main is the engine
  before, sequential is the new one, open is the new one with the flaps held open (it should match main). Listen to
  the idle and the pull-away: one turbo a bank should be a little quieter and drier until about 17 s into the launch,
  where the second pair comes in at 3,800 rpm, and then the files are the same. In the game, on Main Street at
  `/tp 7 121 0.2`, `/spawn vehicle w16` parks one beside you; start it and walk round it at idle for the two banks'
  pipes on either side, then drive it off and listen for the second pair coming in as it pulls through 3,800 rpm.

- A contact's floor as a real floor, lab renders only (docs/CONTACT_IN_TIME.md stage 2): in
  ~/.cache/openfps-build/contact-floor/renders, stage 1's cases beside the same cases on a board floor on joists and
  a slab on the ground, and the four new suspended-slab cases. All files are at the game's level, one folder gain of
  0 dB, no file trimmed per level or normalised. Listen to a dragged block and box on the boards against the slab:
  the boards should ring at their own note, about 16 Hz under the boards between the joists and a bright board bay
  near 200 Hz, and the slab should answer with a short thud and no ring. The suspended slab should sit between them,
  a low ring a little under half a second. The stage-1 before files are the same things on the old 20 cm plate; the
  wood ones are louder there because that plate was a gong, not a floor. No places to stand: lab only.

- The freight's EMD holding its notch, in the game (2026-12-02, changes.md): stand on the east footway beside the
  Main Street level crossing, `/tp 8 -184 0.2`, and `/spawn train freight`. As it comes up and pulls away on the low
  notches the two engines should beat steadily, not swing up and down two or three times a second.
- The liked levers, in the game (2026-12-02, changes.md): every engine now runs with the ten switches on. Start a
  car in the parking garage, `/tp -16 32 0.3`, and drive it out; stand on Main Street, `/tp 7 121 0.2`, for the
  traffic. Engines should start, idle and pull as in the levers-on renders; say if any car's cruise sounds wrong. A
  car slowing for the lights or a stop should come down to its idle with no stumble and no rev flare after it; in
  your own car, lift off at 50 km/h and brake, `/tp -16 32 0.3` and out of the garage.

- The mowers on Honda's torque, in the game (2026-12-02, changes.md): the blade and the grass now load each engine
  as hard as its published figure says. Stand in garden 2 beside the push mower's run (/tp -413.0 -70.0 0.2) and
  listen for it slowing a little in its passes and catching up at each end; then at the airport verge beside the
  riding mower (/tp 150.0 90.0 0.2) and listen for a steady drone, not a speed that swings up and down every
  second or so.
- Cars already moving when you first hear them, in the game (2026-12-02, changes.md): stand on Main Street,
  `/tp 7 121 0.2`, and turn about or walk along it as cars come into hearing. A car should come in at its cruise, not
  with a second of full throttle followed by two seconds of a lifted foot. Inside a car at speed, the closed cabin has
  the engine's load in it now, a little more boom through the floor.
- City cars stopping and pulling away, in the game (2026-12-03, changes.md "City engines no longer stall at a stop"):
  stand on Main Street, `/tp 7 121 0.2`, and wait out a light or two. A car at the stop line should hold its idle and
  pull away with a short sag as the clutch comes in, never fade to nothing and crank again. The sport four still
  hunts at a stop more than the others, about a third either side of its idle, where it used to collapse; say if
  that is too much.
- A carburettor's set and the launch that holds it off, lab renders only (CARB, SCREW and BREAKUP stay off in the
  game; docs/STARTERS_AND_FUEL.md §4): in ~/.cache/openfps-build/carb-on/renders, the v8_bigcam and charger440 launch
  and 60 s start-stop clips at the game's level, tag on-lab with the levers on and tag off with the game's current
  defaults. On-lab both catch and idle on the set; the big cam's first rev reaches 49 rpm and both cars' third idle
  dips to 50 rpm, the lab driver's blips. The game's own driver pull-away flood is not in these files; listen for the
  set holding the idle and for the blip stalls. No places to stand: lab only.

- A carburettor's pump shot and where it goes, lab renders only (LAB_BREAKUP, off in the game;
  docs/STARTERS_AND_FUEL.md section 3): in ~/.cache/openfps-build/carb-pump/renders, the v8_bigcam and charger440
  launch and start-stop clips at the game's level, tag 1_film without the rule and 2_breakup with it. The big cam's
  1_film start cranks and never idles; 2_breakup catches in 0.7 s on the film, settles about 900 rpm and then the
  screw set leans it into a stall (the bench; the launch clip keeps running). The Charger's 2_breakup start no longer
  falls to 74 rpm; its blips put more fuel on the walls, so the second idle and rev after the first blip fall to 50
  and 180 rpm. Listen for the big cam's cranking turning into an idle and for the pump's rich flare, not an instant
  wet misfire.

- Concrete streets and their slab joints, in the game (approved from renders 2026-12-01, docs/VEHICLE_PARTS.md
  decision 5 and stage 1): Mill Road, Kiln Street,
  Tanner Road and Terminal Approach are broomed concrete. Drive a car from the parking garage, `/tp -16 32 0.3`, south
  to Southgate's square and round it, or stand beside one: Mill Road's east footway `/tp -152.5 -200 0.1`, its west
  `/tp -167.5 -200 0.1`, Kiln Street's north footway `/tp -100 -253 0.1`, Terminal Approach `/tp 197.5 85 0.1`. Tyres
  should sound a little coarser than on asphalt, a couple of dB more in the low and the upper middle, a touch less hiss.
  Driving, a double knock about three times a second at 50 km/h, front wheels then rear, its thump a little fuller
  than in the first renders (the hub path); from the footways, little or nothing over the tyres. The sewer covers and
  the level crossings' rails thump the same few dB more from the seat, and are the same from outside.

- The car door as a mechanism, in the game (approved from renders 2026-12-01, docs/VEHICLE_PARTS.md stage 5): get
  into and out of a car in the city's parking garage, `/tp -16 32 0.3`, or stand beside one parked on a street. It
  should sound like the door before: the rattle after the shut a little duller, the settling knocks a little quieter.

- Tyres over sewer covers, in the game (approved from renders 2026-12-01, docs/VEHICLE_PARTS.md stage 1): the
  covers sit on each street's centreline at junctions and road ends. Take a car from the parking garage,
  `/tp -16 32 0.3`, out onto Main Street, and drive along the centre line or through the middle of a junction. A
  car keeping to its lane straddles them and hears nothing; a turning car drops a wheel into the junction's cover.

- Tyres over a crossing's rails, each tyre wrapping the rail by its own size, pressure and load (approved from
  renders 2026-11-30, docs/VEHICLE_PARTS.md stage 1): on the east footway beside the Main Street level crossing,
  `/tp 8 -184 0.2`, 4 m south of the rails. Cars sound as before; buses and trucks strike a little softer and
  shorter (about 1.5 dB, 20 ms instead of 28). The city's crossings are square, so the angled crossing's softer
  roll is not in the game yet.

- The tyre's air cavity in the cabin (approved from renders 2026-11-30, docs/VEHICLE_PARTS.md stage 1): in the
  city's parking garage, `/tp -16 32 0.3` between the economy car and the V6; E to get into the economy car and
  drive out onto Main Street. A narrow low hum under the road roar, about 215 Hz, that splits into two notes
  parting as you speed up (206 and 224 Hz at 50 km/h, 198 and 233 at 100). Clearest above about 80 km/h.

- Tyres by octave band, now the game's rolling noise (approved from renders 2026-11-30, docs/VEHICLE_PARTS.md
  stage 1): passing traffic at `/tp 12 60 0.1` on the city. A broad road roar centred near 1 kHz instead of two
  steady tread tones; the same level. The tread's blocks are in it at 0.3 of the power in a patent's pitch
  sequence (approved from renders the same day): a rough band near 400 to 800 Hz that rises with speed, no note.
  The speedway pace car's tyres now have 60 blocks instead of 4.

- Loudness rule (e) (approved from renders 2026-11-27, docs/LOUDNESS_AT_THE_EAR.md section 8): passing traffic
  in the game, `/tp 12 60 0.1` (7.5 m from Main Street's outer lane) and `/tp 19.5 60 0.1` (15 m). Cars 5 to 9
  dB louder than before, light rail about 3 dB, a car horn under 1 dB; sirens, other trains, talkers and guns
  unchanged.
- Everything of 2026-10-14 to 17 is unheard. It is listed with its /tp spots at the top of "Listen in the game"
  (Now, below): doorways, the ground, the wind and the air, running water, the binaural pool, stops without a
  click, your own room's reverb, a car's roof.
- Door renders run on until they are 60 dB under their peak (2026-12-04, changes.md; found 2026-10-17, Cody
  2026-12-03: yes). Every sample a door made before is kept to the bit; the render only goes on past where it was
  cut. Before, 125 of the 130 knob door renders, 15 of the 28 glass door renders and 5 of the 6 push bar closes
  ended above that (over their last 60 ms): the worst a glass pull door's close, cut 17 dB under its peak, and knob
  door closes 24 dB under in the frame's 33 Hz ring. Now each ends at 60 dB under, within a dB. Knob door renders
  are about twice as long (a close 2.1 to 4.0 s on average, an opening 1.8 to 3.2 s), glass doors 1.5 to 1.9 s, push
  bar closes 1.0 to 1.25 s. The patio, automatic, lock and car window renders already ended 87 dB or more under and
  are unchanged. The door renders are made again once (all 220 took 15 minutes on six threads in a debug lab build;
  the Windows client ships them). Listen for the end of each door: the ring should die away, with no click or sudden
  stop. In Selby House on the city, flat 00B's door between the corridor (`/tp 20.3 157.5 0.1`) and the flat (`/tp
  23.0 157.5 0.1`) is a knob door: open it and let it close, then shut it by hand. The stairwell's steel door, a
  push bar, is beside the corridor spot (`/tp 17.5 157.5 0.1`). The glass front door is between the lobby (`/tp 11.8
  157.4 0.1`) and the street (`/tp 8.0 157.5 0.2`).

Approved 2026-10-09 to 11, so off this list: the hull's blows in time; the cheaper reverb tail; the
shut glass door leak fix (inbox/pa-leak-2026-10-09); the loudspeaker (inbox/loudspeaker-2026-10-10); the
gas hob round 2 (inbox/gas-stove-2026-10-10/round2, "sounds great now"); the four probable-bug
fixes of 2026-10-09 with recorded sounds' echoes smeared off rough walls (inbox/probable-bugs-2026-10-09,
"the probable bugs sound good"); water over the ground
(inbox/water-over-terrain-2026-10-10); fire by fuel, stage 1 (inbox/fire-fuel-2026-10-10); rooms from
walls switched on (2026-10-10, "everything sounds good"); rooms measured from their floods with the ground
graded under the places' floors (2026-10-10, "everything sounds great. no complaints"); regions become
places, steps 2 and 3 (2026-10-11, "complete, success everything sounds good"); Marlow Tower's leak fixes
(2026-10-11).
Heard, with notes and nothing to listen to again: the engine CPU renders (inbox/engine-cpu-2026-10-09;
the phased pass-by that did not sweep was the lab's panned capture, not the game); struck things and
bumps (inbox/struck-things-2026-10-10; notes under "Bump sounds", low priority).

Renders not yet heard:
- Floors, round 2 (inbox/floors-2026-10-10; merged 8406509a): one 15 cm slab, a shout overhead 12.5 dB
  louder and clean, footsteps without the end-of-voice clicks. Round 1 (inbox/floors-2026-10-09) was
  heard 10-10: silent at game level, the +40 dB copies fuzzy (16-bit capture) and cutting out (the
  clicks).
- The probable-bug fixes of 2026-10-07, before and after (inbox/probable-bugs-2026-10-07).
- Driving cues and horns: H horn, U siren, J and L indicators, the brake cue, line rumble, the speed
  limit, rails, gates, aircraft roll-out (inbox/driving-2026-10-06). The brake cue's notes, the rail
  strike level and the gate motor and clunk are assumptions.
- Trains' own horn, whistle and bell; air conditioners cycling with the weather
  (inbox/fault-fixes-2026-10-06).
- Downpipes, round 2: the flange should be gone (inbox/water-smoothing-2026-10-06/round2).

With a screen reader: the editor (the F12 dialog, Control+B and its Shape kind, the typed-value box,
phase 3's controls) works with Orca (Cody, 2026-10-10); NVDA on the Windows client is untried. Direct
keys (`/editorkeys on`) stay off until tried with Orca, then NVDA (docs/WORLD_EDITOR.md 12).

## Lab renders
Rendered files in ~/openfps-listen, each folder with a README.txt saying what to listen for. Not in the game yet.
- APPROVED by Cody 2026-12-11 ("they sound so close that who's going to know the difference really at that
  distance"; in the game since, see the first item): wavetables (2026-12-11, docs/EFFICIENCY.md stage 4): three city cars (i4_midsize, v6, step_van) on a 24 s town
  drive at 150 m and 300 m, each as 1_full (the synthesis), 2_far_tier (the half-rate engine far cars use now) and
  3_table (the car's own engine recorded on a dyno and read back), at game level; "louder" is the same files 28 dB
  up. Listen for whether the table sounds like the same engine, and for a loop or sameness in it. It costs 3 to 5 %
  of a core a car against 10 to 13 for the far tier.
- carts (2026-12-04, docs/CONTACT_IN_TIME.md sections 12 and 13): a shopping cart pushed at a walk for 4 s over a
  shop floor, a car park, tiles, paving flags and a lab slab, empty and with a tin and a wine bottle in the basket, at
  the game's level. Cody heard 1_before as too deep and too smooth. 2_wire is the cart as wire: no bass, the gate,
  flap and tray rattling loose, the bottle full. Listen for a metal clatter with no rumble under it, and whether it
  is still too dark (its loudest octave is 2 kHz, the recordings' 4 to 8 kHz). Cody heard 3_swivel, the castors
  turning, as "sounds great" (2026-12-04).
- carts, the rest (2026-12-04, docs/CONTACT_IN_TIME.md section 14): 4_twist_walk and 5_twist_run are the cart with
  its frame able to twist, at a walk and a run; at a run the castors flutter over flags and the car park, and once
  (loaded, flags) one swings 144 degrees and back. Listen for whether the run's chatter sounds like a real wobbly
  wheel. 6_more_things, a hand truck, a wheelie bin, a flat-bed, a pram, a luggage trolley and a hospital bed at a
  walk, was approved by Cody 2026-12-05 ("they sound good"); they go into the game as the cart did.
- single-packed (2026-12-03, docs/EXHAUST_CARDS.md section 34): the single's launch and start-stop with its silencer
  as a plain pipe (1_now), as a packed can (2_packed), and packed with a stepped header (3_packed_stepped), at the
  game's level. Listen for whether the straw is gone, and whether the bike is now too boomy or too dull at idle. The
  law would change every packed silencer, the V-twin and the glasspack 11 to 15 dB(A) quieter, so those are rendered
  before it goes on.
- packed-fleet (2026-12-03, docs/EXHAUST_CARDS.md section 34): ten of the 31 presets the packed-core law reaches,
  launch and start-stop, off (1_now) and on (2_packed), at the game's level. At the kerb they are 0 to 3.6 dB
  quieter whole and 0.7 to 5.3 dB above 500 Hz; the slip-on's largest limiter cut falls from 21.5 dB to 4.7 and the
  V10's from 13.1 to 0.2. Listen for whether the cars are smothered and whether the buses are too tame (no card for
  them), and whether the slip-on still clips on its revs.
- levers-on (2026-12-02): key, starter, idle and launches for eleven cars at the game's level, the ten liked levers
  on as the game now plays them. Listen for every car starting and settling, the diesel truck restarting after it is
  switched off, and the mild V8 and the diesel pickup, whose levels changed (up 4.5 dB, down 3.5 dB). Added the
  same day: nine city cars passing at 50 km/h, before and after, for the city fleet's table, which moved up to 3 dB.
- carb-idle (2026-12-01): the big cam and the Charger on their carburettors, the screws set to lean best idle, at
  the game's level. Listen for the idle settling on its own after each rev with nothing holding it. The Charger
  floods after its start (docs/STARTERS_AND_FUEL.md, "Left open"). Added the same day: the launches with tyres that
  keep squealing on dry concrete instead of hissing, and the Charger's launch with exhaust alone and tyres alone, to
  tell which carries any hiss left at take-off.
- start-and-launch/4_game_level (2026-12-01): key, starter, idle and launches for seven cars at the game's level,
  the idle lift and the master limiter included. Replaces 2_starters and 3_w16_exhaust, which were 10 to 30 dB too
  quiet. Listen for the idle's loudness against the launches, and the W16's exhaust behind with its intake in front.
- engine-tune-5b (2026-12-01, DeepSeek): the stage-5 laws off and on, slap and game folders. The whole folder was
  turned down 14 dB, so the idles are very quiet; turn up to hear them. Listen for the i6 and pickup V8 idles holding
  with the laws on, and the v6's surge.
- engine-tune-bigcam and idle-as-the-game-plays (2026-12-01): the big cam's idle and lope, and the idles as the game
  places them, front and rear at 2 m.

- contact-in-time (2026-12-01, docs/CONTACT_IN_TIME.md stage 1): the same block, box and bar dragged at 0.5 m/s, and
  a round steel bar, a steel pipe and a glass bottle rolled at 1 m/s, on wood, concrete and carpet, the contact
  worked out sample by sample instead of played as noise; 19 rolls the bar slowly over concrete. Replaces
  scrape-roll, which Cody heard as white noise. Listen for the rolled things on concrete rattling as separate
  hops and landings, each ringing the thing, and on wood as a rumble. The drags are quiet and plain on purpose
  (friction rings nothing until the tyres' stage); carpet is wrong (a hard rough floor, not a soft pile).

## Listen in the game
Built and measured, not heard in the game. Restart the server and update the client first. The /tp spots
here are checked to stand on (docs/LISTENING_SPOTS.md).
- Snow brings the air below freezing (2026-12-22). On the city, `/tp 7.5 30.0 0.2` (the Main Street east
  pavement, checked with AudioLab walk-pair), `/weather snow`: `/weather` says about 45 degrees at once, then
  falls; within half a minute it says 30 degrees Fahrenheit (minus 1 Celsius) or below, and snow starts to lie
  and footsteps turn to snow. `/weather clear`: it warms back over about half a minute. `/weather temperature 25`
  says "The air is 25 degrees Fahrenheit on every map until /weather auto", and `/weather` then says 25;
  `/weather temperature 77`, then `/weather snow`: snow falls in warm air because you said so; `/weather auto`
  lets the air follow the day again.
- Tyres on leaves (2026-12-22, docs/SNOW_AND_TRACTION.md step 5). Run the server and client with
  `OPENFPS_MOVING_AIR=1`, which turns the leaves on, in autumn or with fallen leaves lying, and dry weather. On the
  city, `/tp 7.5 30.0 0.2` is the Main Street east pavement beside a street tree, checked with AudioLab
  --walk-pair. As a car passes on the kerb side, its wheels on the leaves should sound like the leaves under
  feet, only many more of them, coming from where the wheels are and moving with the car. A fast car should also
  lift some leaves you then hear settle. Over many passes the lane loses its leaves and the crunch fades there;
  how long that takes in the game has not been heard. Leaves after rain should stay quiet under the tyres.
- Deep snow slows cars (2026-12-22, docs/SNOW_AND_TRACTION.md step 4). Nothing new to hear in itself: this is how
  the cars move. On the city, `/tp 7.5 108.0 0.2` is the Main Street pavement, open sky. Set `/weather snow heavy`
  and let it lie until `/weather` says about 10 cm: a car you drive off the street, across open ground, should pull
  away slower than on packed snow and coast to a stop sooner. Where the traffic has run its lanes the snow is
  packed, so on the roads the cars should keep their pace. In half a metre a car should not move at all; how the
  engine and the tyres sound while it is stuck has not been looked at, so say what you hear. Checked with AudioLab
  --walk-pair.
- Lanes packed to black ice (2026-12-22, docs/SNOW_AND_TRACTION.md step 3). Packed snow still reads as Snow, so
  under `/weather snow` nothing should sound different from step 2: on the city, `/tp 7.5 108.0 0.2` is the Main
  Street pavement, open sky; listen that the traffic, your steps and a car you drive are as they were, and that
  nothing stutters as the cars press their lanes. The black ice itself needs a real thaw (above 0 °C while snow lies)
  and then a frost, which no command sets yet: then the lanes the traffic ran in, and the paths you walked, should
  turn to ice (your steps on the tile recordings, a stand-in; a car you drive sliding) while the snow a metre aside
  stays snow. Checked with AudioLab --walk-pair.
- Snow quietens the street (2026-12-22, docs/SNOW_AND_TRACTION.md step 2), the first snow to hear. On the city,
  `/tp 7.5 108.0 0.2` is the Main Street pavement, open sky. Listen to the street first, then `/weather snow` and wait
  until `/weather` says over a centimetre lies (ten minutes or so). The traffic should lose its hard edge off the
  ground, your steps should be in snow, and a car you drive should slide where it gripped. Then `/tp -66.0 62.0 0.3`,
  level 0 of the parking garage under its deck: your steps on concrete, as before. Ice steps play the tile
  recordings, a stand-in. Both spots checked with AudioLab --walk-pair.
- Snow lies (2026-12-21, docs/SNOW_AND_TRACTION.md step 1). Nothing sounds different yet; this is a check of the
  words. On the city, `/tp 7.5 108.0 0.2` is the Main Street pavement. Type `/weather snow`, wait a few minutes,
  then `/weather`: it should end with the snow lying, about a centimetre for each ten minutes of the front, "powder",
  and less on the roads. `/weather auto` ends it; what lies melts slowly in warm air, and the roads are clear a
  day (on the clock) after their deepest.
- A hand reaches through no wall (2026-12-10, `HandReach`). On the city, `/tp -31.5 -25.35 0.1` is outside the west wall
  of Marlow Tower, 1.4 m from a ground-floor flat's gas hob through the wall: nothing is named there now, where
  "Gas hob" was. Then `/tp -29.4 -25.35 0.1` is in that flat's kitchen: "Gas hob" is named, and facing west E lights
  it (a step west puts it under your hand, against the wall). Both checked with AudioLab --walk-pair.
- APPROVED by Cody 2026-12-05 (renders heard; in-game check still open): vehicle shells (docs/PHYSICS_BOUNDARY.md 18.15; on by default from the approval, `OPENFPS_VEHICLE_SHELLS=0` for the old Maekawa shadow alone).
  On the city, stand on a street with buses and cars about and let a bus pass between you and a car: the car should
  dull behind it, mostly the top, and come back clear as the bus passes. Standing beside a parked lorry, a car on
  its far side should be dull and low-heavy. In a cab, the street should come through as through glass and doors.
  A car passing close in the open should sound as it did. The renders are in ~/openfps-listen/vehicle-shells/
  (see its README.txt); no in-game /tp spot is checked yet, so say where you stood.
- A driven car on its suspension (2026-12-03, docs/VEHICLE_PARTS.md stage 2). On the city, take a parked car on
  the garage's level 0 (`/tp -66.0 62.0 0.3`) and drive it to Main Street (its south end is
  `/tp 3.0 -120.0 0.1`), then north through the Central Street junction at speed: the junction's 3.5 cm edges, about
  8 m before and 9 m past its middle, throw the car for a tick or two. Brake hard and turn hard on the way. Listen
  for the squeal following each wheel's load: lighter on the side that lifts in a corner and on the rear under
  braking, and silent for a wheel in the air. Say whether a fast kerb or junction edge should be felt more, or
  less. Nothing new sounds yet: the bump stops and the thump in the cabin are stage 3.
- Speakers sharing a program keep one track clock (2026-10-17, docs/CLIENT_NOTES.md "Speakers sharing a program").
  On the speedway, in the infield 5 m east of the PA pole (`/tp 5.0 0.0 0.2`): the announcement is one voice from
  the pole, every 20 s, where it was four of the same line 0.9 s apart (a chant, 2.7 s from first to last). The
  first line after you arrive can take up to 20 s now (its turn is on the world's clock, the same for everyone).
  Then 60 m east (`/tp 60.0 0.0 0.2`): one line still, the horn facing you plainest, about 0.18 s after it leaves
  the pole. Two players together hear it at the same moment, each by their distance. Two speakers playing one loop
  (none on a map: place two Space Megaphones about 40 m apart with the editor, F12): both say the same moment of
  it, the far one later only by its distance, and walking between them never starts either from its top; one coming
  back fades in rather than clicking. Lab: AudioLab `--resonance-maybes track`, `old` for before.
- Whitecaps over open water (2026-10-17, docs/RUNNING_WATER.md 15.11). On Albany (`/join albany_or`), its biggest pond:
  `/weather wind 12 west` (or a stormy front), stand on its downwind shore, the east one, 2 m back
  (`/tp -729.4 613.6 -7.3`), and walk west out over the water (solid underfoot) to the point furthest from any edge
  (`/tp -945.5 592.5 -7.6`). A soft hiss of small breaking crests over the pond, more of it out on the water and
  downwind, swelling where a gust crosses; nothing at all in a light wind, and no point where it switches on: as the
  wind rises from calm it fades in from nothing, and out as it drops (`/weather wind 4 west`, then 8, then 12). Say
  whether it should be louder or brighter, and whether the onset (about 8 m/s on these narrow ponds) is right. On
  Magnolia, its pond from `/tp 563.4 -999.7 0.2` and out at `/tp 394.2 -972.2 -0.1`: plainer, with more water upwind.
  Lab: AudioLab `--waves open ramp`, `--extent-walk open,open-ramp render`.
- A wide creek's banks (2026-10-17, docs/RUNNING_WATER.md 15.10). On Albany after heavy rain (`/weather rain heavy`
  for half an hour or more), beside Oak Creek 1.5 m out from its edge (`/tp 689.4 1142.1 -6.3`), walking east along it
  to `/tp 748.6 1147.3 -6.5`: the near edge a finer, brighter babble close to you, the middle's deeper gurgle a little
  further off, the far bank fainter; the whole about 1 dB quieter than before. Lab: AudioLab `--running-water banks`,
  `--extent-walk oak,oak-out render`.
- A moving one-off's echoes move with it (2026-10-17, docs/CLIENT_NOTES.md "One-off sounds: why the echoes are as
  they are"). In 1 Elm Street's living room (`/tp -414.2 -108.0 0.2`), slide the patio door (the back door, 2.9 m
  south-west) open and shut a few times, facing north: its answer off the west wall, on your left, should go with
  the panel and thin out as the panel reaches the jamb, not stay where the run began; the front wall's, ahead of
  you, goes with it too. Small: the panel moves a metre and the walls are 4 and 6 m from you. Then on Main Street
  (`/tp 7.0 121.0 0.2`), `/weather storm`, walk along the street while thunder rolls: the facades' answers to it
  keep their direction as you walk instead of staying where you first heard them. Lab: AudioLab
  `--moving-echoes door` and `pass`, each with `before`.
- A restarted outlet no longer doubles its engine (2026-10-17, docs/CLIENT_NOTES.md "A voice that reads another's").
  On Main Street in traffic (`/tp 7.0 121.0 0.2`): as cars pass close and their fronts split off and merge again, no
  quarter-second swell or brightening of a car's engine as it does. In the parking garage (`/tp -66.0 62.0 0.3`), get
  into a parked car, out, and into another: the cabin sounds the same each time, with nothing of the first car left.
  By the fire at 58 Alder Street (`/tp -325.0 141.0 0.2`): the fire as before, and when it goes out all of it goes
  out. Lab: AudioLab `--resonance-maybes outlet`.
- A doorway route leaves from the wall's face (2026-10-17, docs/CLIENT_NOTES.md "A doorway route leaves from the
  wall's face"). Nothing on the maps should change: every door hangs at its wall's middle. In Selby House, with
  flat 00B's door open, someone talking in the corridor (`/tp 20.3 157.5 0.1`) heard in the flat (`/tp 23.5 157.5
  0.1`) as before. A map or a Resonance scene with a leaf at a face of a thick wall is where it is heard.
- The street heard indoors is traced from the street again (2026-10-17, docs/CLIENT_NOTES.md "A doorway route leaves
  from the wall's face"). In Selby House's lobby (`/tp 11.8 157.4 0.1`), with the glass front door shut and then
  open, in traffic (`/weather rain heavy` helps): the street's reverberant tail through the door is the open
  street's, coming from outside it, where it was traced from 2 m inside the lobby (the street with the lobby's
  echoes in it). The same at most doors of the city, Albany and Magnolia; the lobby's own reverb is unchanged.
- A shut door lets through its gaps (2026-10-17, docs/CLIENT_NOTES.md "A shut door leaks by its gaps"). In
  Selby House, ground floor: stand in flat 00B (`/tp 23.5 157.5 0.1`) with its door shut and have someone talk
  or fire in the corridor (`/tp 20.3 157.5 0.1`): heard through the door, muffled but clear, about 16 dB down
  and no longer dull (the corridor's top band was 55 dB down, now 16); open the door and it is about 16 dB louder.
  In the lobby (`/tp 11.8 157.4 0.1`) with the glass front door shut, the street (`/tp 8.0 157.5 0.2`) is as
  before in its body but has a little more hiss and sparkle (high band -32 dB, was -45). Standing in the lobby by
  the shut steel door to the corridor (`/tp 17.5 157.5 0.1`), the corridor beyond it (`/tp 20.3 157.5 0.1`) is
  much louder than before (mid -19 dB, was -48; it is a fire door with smoke seals, 3 mm round and under, since
  2026-10-17): say whether it should sound more sealed than that. Then the roof: at the stair head of Selby
  House's roof access (`/tp 10.6 155.5 21.3`), in `/weather rain heavy`, with the roof access door shut, the rain
  on the roof outside (`/tp 10.6 159.5 21.3`) is a dull distant patter, its hiss gone (mid -41 dB, was -17; the
  door is weatherstripped like a street door since 2026-10-17); open the door and the roof is suddenly there, 25 dB
  louder in the middle.
- Your own room's reverb stays binaural (2026-10-17, the fault Cody found 2026-10-17 00:40). On Main Street in
  traffic, `/weather rain heavy` (`/tp 7.0 121.0 0.2`), then walk into Selby House's lobby (`/tp 15.2 157.1 0.1`)
  and clap (T), and shut a door: the lobby's reflections and tail are wide round you, not the same in both
  ears. Lab: AudioLab `--clap-city busy`.
- No voice stops with a click (2026-10-17, docs/CLIENT_NOTES.md "A voice is never cut off"). On Main Street in
  traffic and rain (`/tp 7.0 121.0 0.2`, `/weather rain heavy`): as cars come and go out of earshot, as walkers'
  steps are dropped and taken up, and as the rain's patches move round you, no ticks at the ends of sounds. Walk
  into Selby House's lobby (`/tp 15.2 157.1 0.1`) and out again: no tick as the street's voices change. Then
  `/join speedway` from the city: the city fades out over half a second rather than stopping. Log out to the menu
  and quit: no click at the end of either. Each voice now takes 80 ms longer to go; a sound that used to stop at once
  (a horn let go, a siren switched off) has that much of a tail.
- The binaural pool by rank (2026-10-17, docs/CLIENT_NOTES.md "The binaural pool"). On Main Street in traffic,
  `/weather rain heavy`, at `/tp 7.0 121.0 0.2`: cars passing close are outside the head, left to right with no
  jump inside or above it; the rain is wide all round; a bus's horn and the drops at your feet always sound; no
  clicks or dropouts as cars come and go (a voice let go fades over 80 ms). Far walkers' steps you could not make
  out under the traffic are no longer played; the near ones are. The log's "Mixer load" line should read
  "0 refused for want of one".
- No rush stepping out of a doorway (2026-10-14). With traffic on Main Street, inside Marlow Tower's front
  entrance (`/tp -12.0 -103.0 0.1`), the door open, walk east out to the pavement (`/tp -7.0 -103.0 0.2`)
  and back, a few times: the street's reverb comes in as you cross, with no burst of it for a moment at the
  threshold.
- No closing-in standing in a doorway (2026-10-16). Marlow Tower's front entrance, the door open, stand in
  the doorway (`/tp -9.7 -103.0 0.12`, solid while the door is shut) and turn about: it should sound like
  standing in a doorway, not in a narrow cupboard, and no louder than a step either side. Also flat 00B's
  doorway off the ground-floor corridor (door open, `/tp -21.3 -102.7 0.1`). In rooms and along walls nothing
  should have changed, turning toward a wall included. In Selby House's lobby: from the lobby (`/tp 15.2 157.1 0.1`) walk out through the open front door to Main
  Street and back: no closing-in in the doorway and no burst of the street's reverb at the threshold.
- Running water heard from the whole of itself (2026-10-16 and 17, docs/RUNNING_WATER.md 15): a re-listen of the
  approved creek, gutter, waves, fountain and fire, not a re-fit.
  - Albany, the drainage creek of step 1: beside it at `/tp 931.4 -1274.8 1.7`, walk west along it to
    `/tp 871.9 -1284.5 1.5`, then out from it to `/tp 912.4 -1339.0 2.3`. The level no longer swells every 20 m;
    it is 2.5 dB quieter than on 10-16, and its water gathers down it (`/tp 929.8 -1272.3 1.7`).
  - Albany, Oak Creek: it sounds where the map draws it (it was silent), louder in riffles than over pools, rising
    in rain: `/tp 719.3 1143.7 -6.6`, walk east to `/tp 748.6 1147.3 -6.5`.
  - Albany, a pond: its shore one even sound all the way round, lapping on the shore the wind blows onto
    (`/tp -412.1 1373.7 -9.5`).
  - The city, Foundry Street's gutter in rain (`/weather rain heavy`): flat along its length, `/tp 44.5 122.2 0.2`
    east to `/tp 74.0 122.2 0.2`, its middle at `/tp 59.0 122.2 0.2`. With the road as dense asphalt it keeps its
    top heard along the road.
  - The city, the Elm Park fountain: the rim jets from near the kerb (`/tp -325.0 220.0 0.2`), and one voice from
    about 80 m (`/tp -325.0 140.0 0.2`).
- The ground by its impedance (2026-10-16, docs/CLIENT_NOTES.md "The ground by its impedance"). In Elm Park on the
  lawn (`/tp -350.0 240.0 0.2`): the fountain's low splashes across the grass a little thinner in the middle, the
  train beyond the park 3 to 4 dB less of its middle, a garden mower far off thinner; a car on Alder Street, heard
  off the pavement's concrete, unchanged. Close by, nothing changes.
- Sound bent by the wind and the air's layers, and the air's stir (2026-10-16, docs/CLIENT_NOTES.md). From Elm
  Park's lawn (`/tp -350.0 240.0 0.2`), `/weather wind 5 west`, on a sunny afternoon: the light rail and the traffic
  150 to 300 m upwind lose their treble first and go into a shadow; downwind they keep it. Past 100 m a far
  sound rises and falls a little with the gusts. On a calm clear night (`/weather wind calm`): far sounds steady,
  the treble barely flickering (Cody asked to hear this first). Within 50 m nothing changes. The thunder is
  unchanged. On the airport side of the rail's east leg (the train runs north and south at x = 178, dirt
  between), checked standable: `/tp 330 -100 0.1` (152 m off), `/tp 380 -100 0.1` (202 m, on the runway) and
  `/tp 470 -100 0.1` (292 m). With `/weather wind 5 east steady` and `/edit map set time 15` the passing train
  is dull and much quieter at 292 m than at 152 m, swelling as gusts move the shadow's edge; with a west wind
  or at night it is fuller, the middle carrying. `/edit map set time server` puts the clock back.
- The wind's direction (2026-10-16, docs/CLIENT_NOTES.md "Where the wind comes from"). In Elm Park among the
  trees (`/tp -375.0 195.0 0.2`), `/weather wind 5 west gusty`, stand facing north: the wind in the left ear,
  swinging a little toward the face and the back over tens of seconds, never from the right; turn to face west
  and it is in both ears. `/weather wind 5 west steady`: the same, with less swing. `/weather wind calm`: nothing
  at the ears standing still. Then `/weather storm`: `/weather` says it is turning to come from the north west
  while it comes round, and the ears follow it. By the fountain (`/tp -325.0 219.0 0.2`) and at
  `/tp -350.0 240.0 0.2`, the trees with `/weather auto`: no change of level you would notice (under 1 dB).
- Standing on a car's roof (2026-10-16, physics stage 3, docs/PHYSICS_BOUNDARY.md 17.3). From the spawn,
  `/tp 60 122 0.12`, face north and `/spawn vehicle i4_economy`; then `/tp 62.4 121.8 1.6` stands you on its roof.
  Stand still: no steps and landings (before, the client stepped and landed every round trip). Walk north or
  south off its end: the fall and landing heard once. With a second player: their jump no longer steps in
  mid-air at its top.
- The audio world split (2026-10-17, library stage 7): nothing should change. The spots in
  docs/SOUND_LIBRARY_BOUNDARY.md 20.11: Main Street before Marlow Tower, the Mill Road crossing, Elm Park by the
  fountain, Marlow Tower's floor 1 stairwell (a door's copies gone behind a shut door), Foundry Street in rain,
  and a parked car in the garage.
- Nothing standing still when a train first blows (2026-10-12). At the Mill Road crossing (`/tp -160.0
  -175.0 0.1`) with traffic about, the first train to blow and ring for it: the cars keep moving through the
  horn's first blast, the bell starts with the crossing closing. Also at the Main Street crossing (`/tp 0.0
  -180.0 0.2`). A patrol car's siren switching on, and a car horn, without the street stopping.
- The play fixes of 2026-10-11. E between two doors: in Marlow Tower's floor 3 corridor (`/tp -19.95
  -101.5 9.29`) the flats' doors face each other; E opens the one you face. Walking into every room on
  Magnolia and Albany: the back door on Bobcat Lane at Magnolia's spawn (`/join magnolia tx`), clear of the
  counter, and steps at the outside doors; 19617 Turtle Dove Lane (`/tp -301.4 -268.7 5.2`). The tracker:
  from the barn at 19415 Turtle Dove Lane (`/tp -88.8 -253.0 3.9`), comma or period to the house's doors
  says "behind a wall".
- Connecting: start the client before the server. The Connecting window takes focus, says "Escape to
  cancel", and keeps trying for 30 seconds ("Still trying, N seconds."); Escape says "Cancelled." and puts
  you back on the menu item. Drop the connection in game: "Reconnecting. Escape to cancel."
- The pops (audit P1): on the Main Street pavement before Marlow Tower's entrance (`/tp -6.4 -103.5
  0.12`) with traffic, no pops from the cars on Wharf Avenue over the car park and the tower. Marlow
  Tower's floor 1 stairwell (`/tp -10.8 -104.2 3.28`, the pop hunt's ear `/tp -11.0 -100.8 3.3`): no pops
  from cars on Dock Street since the barrier model and the slab's edge (2026-10-11), and no dip in their
  low end as they pass the stair's head (an edge buried in the front, gone round through the brick). The
  street through a front just over a floor slab's edge, heard now: Brandt Court flat 33F `/tp -10.6 203.5
  9.4`, Selby House flat 31F `/tp 12.9 183.9 9.4` (Main Street, south). Nothing under a slab or a barn
  through the earth: Albany 1303 Tamarack Court `/tp -385.4 276.6 -1.1` (the street below), Magnolia 17902
  Country Fields `/tp -819.5 984.7 0.6` (outside to the west); two walls at a corner, through the one
  beside it: Magnolia 26522 South Barnett Lane `/tp -340.3 1060.0 -2.5`. Lines along walls and slabs
  elsewhere, quieter now: Brandt Court flat 30B `/tp -27.6 161.6 9.4` (Main Street), Marlow Tower corridor
  floor 4 `/tp -20.5 -50.0 12.4`;
  Magnolia 26706 Barnett Lane `/tp -357.1 1336.6 -4.2`; Albany 6229 Warwick Court's bathroom `/tp -142.1
  -35.1 0.0`, 1333 Morse Lane `/tp -377.0 204.6 -1.1`.
- State by map: with someone on another map at the same time (the speedway while you drive on the city),
  nothing of theirs turns up on yours: no siren on a car nobody switched on, no tyres or skids on the wrong
  thing, the seat's heading steady while you ride.
- The world (`/join world magnolia`, `/join world address 401 Market St, Tomball, TX`): the loading
  screen ("Building the world: 12 of 41 tiles."), the ground's land cover, the roads, woods, buildings
  and driveways outside the places, no crack where far ground meets near ground, and logging out and
  back in to the same spot.
- Shapes: walk round a house on Magnolia (its real outline) and onto its roof; kerbs on Albany;
  `/edit build stairs 14 steps up north`, a roof over a floor, Control+B's Shape kind.
- NPC doors: Alex and the drivers from parked cars shutting doors behind them; closers starting back a
  second after the doorway clears.
- Far things sent less often: the city's far traffic, trains and the airliner (no audible difference by
  the acceptance test).
- Far engines at half rate and their replayed cycles on a busy street (`/enginedetail off` to compare).
- Fire by fuel in the game (`/spawn fire PRESET` by trees, `/spawn fire lightning`, `/spawn fire
  water`), water over the ground on Magnolia in rain, the PA and the megaphone in the city: approved as
  renders, not yet heard in play.
- The gas hob: a `gas_hob` placed in a kitchen and lit with the interact key (approved as renders; not on
  any map).
- The editor: Place's Buildings and Vehicles, Placed on this map, Changed on this map, map versions,
  laying a road or railway by walking it, people and walkers.
- Doors: push and pull sides, the tower front doors locked from the street (key, then pull), nothing
  shutting on a person. The glass front door, glass shop door and lift door models
  (inbox/door-models-2026-10-05).
- Bodies and carrying: carrying slows you to 1 m/s against a 4.5 m/s walk. Is the pace right?
- The trees in the wind, rounds 2 and 3 (inbox/nature-round2/3-2026-10-05). Round 2: "almost there".
- The six Resonance-port fixes (tyres at the device rate, the bus compressor at the back, rail axles from
  the model file, machines on a base, the air horn, the bell's headroom) and the diesel locomotives.
- After a map change sounds keep their direction: travel city, speedway, city.
- Car fronts: the engine bay and radiator fans, re-rendered at game level (inbox/car-fronts-2026-10-05).
- Thunder round 2 and lightning (`/weather storm`; inbox/thunder-round2-2026-10-05).
- Magnolia and Albany (`/join magnolia tx`, `/join albany or`), streamed as you move.
- The cab heard from where each sound comes in (inbox/cabin-2026-10-06); wet roads
  (inbox/wet-roads-2026-10-06); distant woods; Alex on the city; ramps, stairs and arches.
- The ear model's effects (idles louder, birds quieter) and `/listening`; the 48 kHz mixer and limiter.
- Older: arriving speech ("You're in <map>, at <zone>", no "Under Shelter" at doorways); street life
  (honks, hard stops, parking); pedestrian and driver speech; driving aids in the head; the car starter
  (inbox/starter-2026-10-02); the street through an open lobby door, and two rooms in; bus air brakes;
  the airliner's whine; walls (lows through, top not).

