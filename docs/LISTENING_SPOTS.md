# Listening spots on the city map

Places to check rooms, reflections and the outdoors quickly. Type `/tp` and the three numbers: east,
north, height (the same order C reads out). Heights are just above the floor; you land on it.

`/tp` needs a teleporter in your hands or on your back. An admin has `tp-free` and needs none. The
teleporter charges for two seconds before it moves you. `/tp` also takes a place name, for example
`/tp Elm Park`.

The city spawn is in the City Hall lobby, `/tp 60 114 0.1`, facing south into it; the automatic entrance is north
behind you, across the brick forecourt.

## Spots checked to stand on (2026-10-11)

Each is on its room's floor and clear to the server's teleport check (`ListeningSpotsTests`). A room's middle
is often no such spot: half its height is above the ceiling's reach, a narrow room's middle can be in a wall,
and furniture stands there. To make another, give AudioLab the room's id from the map file:
`--walk-pair map=magnolia_tx room=16390` prints `/tp` for the nearest clear spot to its middle
(`StandingSpots.InRoom`: in a room the server finds you in by its flood, on its floor, to the tenth, the height rounded up).

| Map | Where | /tp |
|---|---|---|
| city | Marlow Tower stairwell, floor 3 | `/tp -14.2 -102.7 9.3` |
| city | Marlow Tower roof access, by the top of the stairs | `/tp -10.6 -105.5 24.1` |
| city | Tunnel, north portal | `/tp 0.0 -212.5 0.1` |
| magnolia tx | 19415 Turtle Dove Lane, the barn | `/tp -88.8 -253.0 3.9` |
| magnolia tx | 19617 Turtle Dove Lane, the house | `/tp -301.4 -268.7 5.2` |
| magnolia tx | 16510 Country Star, the house | `/tp -333.3 697.2 -0.5` |
| albany or | Linn County Juvenile Detention | `/tp 1464.5 1274.2 0.1` |
| albany or | Favorite Mistake | `/tp -82.3 628.8 -1.3` |

## To hear now (unheard work)

| Where | /tp | Listen for |
|---|---|---|
| Selby House flat 00B, its door to the corridor shut | `/tp 23.5 157.5 0.1` | A voice or shot in the corridor (`/tp 20.3 157.5 0.1`) through the shut door: about 16 dB down by its gaps, no longer dull; opened, about 16 dB louder |
| Selby House lobby, the glass front door shut | `/tp 11.8 157.4 0.1` | The street (`/tp 8.0 157.5 0.2`) as before in its body, with a little more hiss through the door's seals |
| Elm Park, by the fountain | `/tp -325 219 0.2` | Water falling into the basin; the trees round the park |
| Elm Park, among the trees | `/tp -375 195 0.2` | Wind in the leaves; a gust reaches the west trees first |
| 58 Alder Street back garden, by the fire | `/tp -325 141 0.2` | The fire pit: flames, crackle, hiss; the timber fence as the near wall |
| Foundry Street pavement outside City Hall, in rain | `/tp 60 122 0.15` | Only when it rains, and for a while after: the gutter at your feet running east, the drain 7 m to your right (east) gurgling into its pot; drips from the grate as it dries. The spawn is in the lobby now; this is the pavement outside its forecourt |
| Foundry Street drain | `/tp 67.3 122.8 0.15` | The drain close, in rain: water pouring between the bars into the pot below |
| Union Building flat 11F, at the kitchen sink | `/tp 10.8 55.3 3.3` | The tap that drips, onto the steel. Press E at the sink: the tap runs and the bowl fills; E again: it drains and gurgles |
| Any flat's kitchen, washbasin or shower | the far end of the flat from its sofa, against the outer wall | Each tap is off until you press E standing at it (within 1.3 m) |
| 58 Alder Street back garden, at the downpipe | `/tp -320.5 136.5 0.2` | Only in rain: the downpipe onto the paving; in a downpour the gutter outlet gurgling up at the eaves; drips for half an hour after |
| 58 Alder Street garden gate | `/tp -330 148.8 0.2` | The fire through the open gate, against the fence beside it |
| Marlow Tower front entrance, outside | `/tp -7 -103 0.5` | The glass front door: keyed from the street, pulled open, swings out |
| Marlow Tower front entrance, inside | `/tp -12 -103 0.5` | The same door from the stairwell: push bar, swings out |
| Marlow Tower floor 3 corridor, by the stair door | `/tp -19.95 -101.5 9.29` | Between two flats' doors: E opens the one you face, else the nearer (2026-10-11) |
| Main Street pavement before Marlow Tower's entrance | `/tp -6.4 -103.5 0.12` | With traffic: no pops from the cars on Wharf Avenue over the car park and the tower (audit P1, 2026-10-11) |
| Marlow Tower floor 1 stairwell | `/tp -10.8 -104.2 3.28` | Still there: 4 to 11 pops a minute from a car on Dock Street, the barrier model's (todo, Acoustics) |
| 19415 Turtle Dove Lane, the barn (magnolia tx) | `/tp -88.8 -253.0 3.9` | Comma or period to the house's doors: "behind a wall" instead of a beacon that never comes |
| 19617 Turtle Dove Lane, the house (magnolia tx) | `/tp -301.4 -268.7 5.2` | Walking in and out of every room; the back door clear of the counter, steps at the outside doors |
| Union Building roof | `/tp 12 29 30.3` | Open air ten storeys up; the roof access door (steel, push bar) a few steps away |
| Union Building stairwell, floor 1 | `/tp 12 30 3.3` | The stairs: a flight up, a flight down, the open well |

City Hall's lift doors are the first `elevator_door` pair placed, in the lobby's east wall (`/tp 69 109.4 0.1`);
they are shut, with no car or machinery behind them yet.
The level crossing bells ring at the two Southgate crossings, on Mill Road (`/tp -160 -175 0.5`) and
Tanner Road (`/tp -40 -175 0.5`); the Main Street crossing has no bell.

## Indoors

| Where | /tp | Listen for |
|---|---|---|
| Airport terminal, middle of the concourse | `/tp 216 58 0.5` | A big hall with an acoustic ceiling: a long room, but not a cathedral |
| Airport terminal, by the glass doors to the apron | `/tp 223 30 0.5` | The same hall, one side of glass |
| Hangar | `/tp 254 190 0.5` | A steel box the size of a church |
| Parking garage, level 0, middle | `/tp -66 62 0.5` | Low concrete ceiling, open sides |
| Parking garage, level 0, by the open edge | `/tp -118 62 0.5` | The street coming in over the parapet |
| Union Building, ground floor corridor | `/tp 20 67 0.5` | A long narrow corridor |
| Union Building, flat 00B | `/tp 26 28 0.5` | A furnished flat |
| City Hall lobby | `/tp 60 109.6 0.1` | A tall Tile-and-plaster hall; the automatic entrance north, the clerks' counter west, the shut lift doors east |
| City Hall clerks' office | `/tp 47 111.6 0.1` | Behind the counter: carpet, acoustic tile, the glazing to the lobby |
| City Hall council chamber | `/tp 64.2 95.4 3.6` | Upstairs: carpet, plaster, the wood dais and five rows of soft seats |
| City Hall upper corridor | `/tp 62.8 87.4 3.6` | The chamber's double doors, the stairwell, acoustic tile above |
| Union Building, stairwell | `/tp 14 28 0.5` | A hard stairwell |
| Marlow Tower, flat 01F | `/tp -14 -85 0.5` | Another flat, the other side of Main Street |
| 64 Alder Street, living room | `/tp -215 130.5 0.5` | A small furnished house; front door on the street side |
| Calder Road station platform | `/tp 170 60 1.5` | A platform shelter |
| Tunnel, middle | `/tp 0 -250 0.5` | A road tunnel (traffic comes through) |

## Outdoors

| Where | /tp | Listen for |
|---|---|---|
| Main Street between Marlow Tower and Kestrel House | `/tp 8 -67 0.5` | A street canyon: facades both sides |
| Market Square | `/tp -66 190 0.5` | An open square |
| Calder Avenue pavement | `/tp 122 50 0.5` | A wide avenue with lawns, little to reflect |
| Alder Street, on the pavement | `/tp -296 124.5 0.5` | A quiet residential street |
| 49 Alder Street, back garden | `/tp -413 98 0.5` | A garden behind a house, hedges either side |
| The Main Street level crossing | `/tp 0 -180 0.5` | Open, the railway and the road |
| The apron | `/tp 258 59 0.5` | Wide open tarmac beside the terminal |

A clap (T) and a knock (Shift+E, beside a door) are the quickest way to hear a place.
