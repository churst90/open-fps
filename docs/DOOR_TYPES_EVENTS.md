# Door types and their sound events

Cody's decision, 2026-10-02. Each door has a kind. The kind decides how it is opened, how it
moves, what it does by itself, and which mechanical events it sends. Push and pull sides, the key
sequence and obstruction were added 2026-10-05.

Every kind has a physical sound model in `OpenFPS.Common`: `KnobDoor`, `PushBarDoor`, `SlidingDoor`
(patio, automatic), `GlassDoor` (glass-pushbar, glass-pull), `ElevatorDoor`, and `LockCylinder` for a
key in any keyed hinged door. Cody approved by ear: the knob door (round 4), the push-bar door
(round 8), the patio and automatic sliders (round 2), all 2026-10-03 and 2026-10-04, and the key in
the lock with one spare key on the ring (2026-10-05). The glass doors, the lift door, the knob door's
push opening and the push-bar door's pull opening were merged on 2026-10-05 (ee03b6ed) and are unheard
in the game. Events with no sound of
their own are still sent (see the table below).

## The kinds

| Kind (`DoorKind`) | Prefab | Moves | Opened by | By itself |
|---|---|---|---|---|
| `knob` | `door` | swings 90°, 0.9 s | hand (E, `/open`): pushed from its +Z face, pulled from the other | nothing |
| `pushbar` | `steel_door` | swings 90°, 1.4 s | hand: bar pushed from inside (-Z face), pull handle outside (+Z face) | closer: 1 s after the doorway is clear, sweep 4.5 s, latch at 1.4 s |
| `glass-pushbar` | `glass_front_door` | swings 90°, 1.1 s | hand: key and pull outside (+Z), bar inside | closer: 1 s, sweep 4.5 s, latch at 1.1 s |
| `glass-pull` | `glass_pull_door` | swings 90°, 1.0 s | hand: pulled outside (+Z), pushed inside | closer: 1 s, sweep 4.0 s, latch at 1.0 s |
| `auto-slide` | `auto_sliding_door` | slides its width at its controller's speeds (0.7 m/s open, 0.3 m/s shut, a creep into each end: about 3.3 s and 5.3 s for the city's 1.15 m leaves; `SlidingDoor.AutomaticSeconds`) | anyone within 2.5 m in front, either side | shuts 2 s after clear; reverses for anyone in the doorway |
| `patio-slide` | `patio_door` | slides its width, 1.4 s | hand | nothing |
| `elevator` | `elevator_door` | slides its width, 1.8 s | the lift (`DoorSystem.Set`), never by hand | shuts 4 s after clear, over 2.5 s; reverses for anyone in the doorway |

No lift is built and no map places an `elevator_door` yet.

- A bi-parting door is two leaves, the second turned half a turn so it slides the other way.
  `tools/gen_city.py` `bi_parting()` places a pair.
- A closer sweeps at `CloseSeconds` and does the last 12 % (`DoorSystem.LatchZone`, about the
  last 10 degrees) at `SwingSeconds`, to carry the latch.
- "In the doorway": within the leaf's width plus 0.4 m across it, and within 0.8 m through it
  (a swinging leaf: its own width). "Anyone" is a player on foot or a person in the street
  (city walkers, drivers who parked).
- Parked drivers open hand doors by hand and leave closers and automatic doors to shut
  themselves. They wait for a door to be open before walking through it.

## Push and pull

Every hinged leaf has a push side, `PushSide` on the prefab (and on `DoorComponent`): +1 means it
is pushed from its own +Z face, -1 from its -Z face. It swings away from the push side, so from the
other side it is pulled. A door saved before this existed reads 0, which means +1: the way every
door swung before.

The convention is that a door's +Z face is its outside:

- A room door (`door`, `PushSide` 1) is pushed from the corridor or the street and swings into
  the room. From inside it is pulled.
- An exit door (`steel_door`, `glass_front_door`, `glass_pull_door`, `PushSide` -1) is pushed from
  inside and swings out, toward the street or the roof, the way an exit swings. Its push bar, if it
  has one, is on the inside face only. From outside it has a pull handle.

`tools/gen_city.py` `door()` turns every hinged leaf so its +Z face points away from its first
place (`a`, the room it belongs to). So the flats' and houses' doors swing into the flat or house,
and the tower entrances, roof doors, the terminal's road door and the hangar's back door swing out.
`DoorSidesTests.TheCitysDoorsSwingTheRightWay` checks all 409.

The side someone opens a door from is where they stand (`DoorSystem.Set`'s `by`, or the position of
`who`). If nobody is known, it is the push side. The side used last is kept in
`DoorComponent.OpenedFrom`: +1 pushed, -1 pulled, 0 not by hand (a slider, the lift, a sensor).
Whose hand is moving the leaf is `DoorComponent.HandId` (entity id plus one, 0 for nobody); it is
cleared when the leaf arrives.

A map entity can override `KeyedSide` and `PushSide` for one door, for example to key a fire exit
from outside on one map only.

## The key

`KeyedSide` (prefab or map entity) says which face is locked: +1 the +Z face, -1 the other, 0
neither. The glass front door is keyed on its +Z face, the street.

From the keyed side a shut door is locked. Opening it takes `DoorSystem.KeySequenceSeconds` (1 s)
before the leaf moves. `DoorComponent.KeySeconds` counts down the time left, and `KeyTurned` says the
last opening used the key:

| Time | Event |
|---|---|
| 0 s | `key-insert`: carries the whole `LockCylinder` render, timed to the two events below |
| 0.45 s (`KeyTurnSeconds`) | `key-turn` (silent; in the key's render) |
| 0.7 s (`UnlockSeconds`) | `unlock`: the latch drawn back (silent; in the key's render) |
| 1.0 s | the leaf starts to move: `pull` (or `push` when the keyed side is the push side). A knob door sends `latch-retract` first, because its knob is still turned after the key |

When it shuts again it is locked again. A door that is not fully shut is not locked. Shutting it
while the key is still turning leaves it shut.

Every player and every resident has the key, so it always opens. A real lock needs a key item:
`DoorComponent` would get a lock id, an inventory item would carry the same id, and
`DoorSystem.Set` would refuse from the keyed side without it. That is not built, and who holds keys
is Cody's decision.

What a player hears said:

- "You unlock the Brandt Court front entrance with your key and pull it open."
- "You push the bar and the stair door swings open."
- "You pull the flat 2A door open." / "You push the flat 2A door open."
- "The back door slides open."

## Nobody is swept aside

No leaf moves into a space a person occupies, whatever moves it: a hand, a closer or a motor.
"A person" is a player on foot or a pedestrian, counted with a body radius of 0.3 m
(`DoorSystem.BodyRadiusMetres`), on the same floor.

- A hinged leaf sweeps a slice of a disc about its hinge, as wide as the leaf, between where it is
  and where it is going. Only what is ahead of it counts: someone behind an open leaf, between it
  and the wall, is not in the way of it shutting. Someone within a body's radius of where it ends
  up is (the doorway when shutting, the wall when opening).
- A sliding leaf sweeps the strip its leading edge runs along, the leaf's thickness and a body
  either side.
- The leaf moves until it reaches the person and stops there. When they move, it carries on.
- A closer waits. It also still waits for anyone in the doorway box above, as before.
- A motor closing on someone reverses (`reopen`).
- A hand close is refused while someone else is in the way: "Someone is in the way of the X." The
  person closing it walks it shut, so they are only in the way standing in the doorway itself: "You
  are in the way of the X. Step out of the doorway first." If someone steps in while a hand is
  shutting it, the leaf stops against them and goes on when they move.
- A door pushed open into someone behind it stops against them. Whoever pulls a door open steps
  back with it and does not stop it.

`DoorSystem.InTheWay(world, door, to, who)` says who is in the way. `DoorSystem.Set` refuses a hand
close by itself, so every caller (E, `/close`, parked drivers) gets the rule.

## What the server's people do with a door

Cody, 2026-10-08 (docs/CODY_ASKS_2026-10-08.md section 9). `DoorManners` in `OpenFPS.Server/Systems`.
It covers everybody the server walks through a door: Alex going in and out of a lobby, and the driver
of a parked car going into a building and coming back out. The 352 city walkers keep to the
pavements and go through no door.

When they reach a door they note whether it is open, and open it if it is shut and opens by hand (a
door with a sensor opens for them by itself). Once they are through, what they do depends on the door:

| The door | What they do |
|---|---|
| Shuts itself: a closer, a motor or a sensor (push bar, glass front, glass pull, automatic, lift) | Let it go. A closer starts it back 1 s after the last person is out of the doorway; an automatic door keeps its own sensor timing |
| Outside door with no closer (one side is the outside or a region that is not indoors) | Shut it behind them, however they found it |
| Inside door, going in | Leave it as they found it: shut again if they opened it, open if it was open |
| Inside door, going out | Shut it behind them |

"In" is away from the street. The side further from the outside, counted in doorways through the
map's portals, is in; if both sides are the same number of doorways from the outside, the smaller
room is in. A door that cannot be told about is treated as going in, so it is left as found.

They shut it by hand, the way a player does (`DoorSystem.Set`), so it makes the same swing and latch
sounds from the same door model. Who is about does not change the rule (Cody, 2026-10-10: "the rule of
what the npc does should take precedence, regardless of a player is around or not"). This reverses
2026-10-02, when a door found open was left open because a rider had shut Brandt Court's front door
on Cody, who had opened it to listen to the street. Only a body stops the leaf, because it cannot
swing through one: it waits while anybody, player or not, the person shutting it included, is in the
doorway (the `DoorSystem.InDoorway` box) or in the leaf's way (`DoorSystem.InTheWay`). It is shut 0.4
to 0.9 s after the doorway is clear, the pause fixed for each person and door. If somebody else has
shut it or has hold of it meanwhile, or the person is killed on the way, nothing more is done.

A closer has no timer: a spring pushing oil through a valve takes the leaf as soon as nobody holds it.
The leaf is held only while somebody stands in the frame, a body and an arm (0.6 m) either side of the
door's plane, and starts back as soon as the last of them is out of it; anyone else in the leaf's sweep stops
it where it meets them. Cody, 2026-10-10: "close on their own after a second of them leaving"; until
2026-12-05 the hold was a second after the last person left a box a leaf's width deep, and with the silent
4.5 s sweep the steel door shut about five seconds behind you ("the door should close behind you"). Until
somebody has come into the frame since it opened, it waits `CloseAfterSeconds` and 2 s more
(`DoorSystem.ReachSeconds`) for whoever opened it to walk up, so a door opened and never gone through starts
back 3 s after it is fully open. A motor still holds `CloseAfterSeconds` after its whole doorway is clear. The sweep and the latch are the closer's two
valves, `CloseSeconds` and `SwingSeconds` over the last `DoorSystem.LatchZone`, measured at 3.6 to 4.1 s
together.

## Event keys

Each event is a world sound whose label is `door:KIND:EVENT`. An event with no sound yet is
still fired (the server drops it before sending, as it does any empty sound).

| Key | When it fires | Sound now |
|---|---|---|
| `door:knob:latch-retract` | a shut door starts to open, either side | `KnobDoor` model, opening (`knobdoor:open:...`; from the push side `...:push`, turned and pushed) |
| `door:knob:push` / `door:knob:pull` | the leaf starts moving open by hand, from the push or the pull side | none (in the model's opening) |
| `door:knob:swing` | it starts moving shut by hand, or open with no side known | none |
| `door:knob:latch` | it arrives shut | `KnobDoor` model, closing (`knobdoor:close:...`) |
| `door:pushbar:bar` | a shut door is opened from the push side: the bar pushed in | `PushBarDoor` model, opening (`pushbardoor:open:...`) |
| `door:pushbar:latch-retract` | a shut door is opened from the pull side: the handle's trim draws the latch | `PushBarDoor` model, the trim's lever pulled (`pushbardoor:open:...:pull`) |
| `door:pushbar:push` / `door:pushbar:pull` | the leaf starts moving open by hand | none |
| `door:pushbar:swing` | it starts moving shut by hand | none |
| `door:pushbar:closer` | the closer starts to shut it | none |
| `door:pushbar:latch` | it arrives shut | `PushBarDoor` model, closing (`pushbardoor:close:...`) |
| `door:glass-pushbar:key-insert` | opened from the keyed side: the key goes in | `LockCylinder`, the whole key: in, turned at 0.45 s, latch drawn by 0.7 s (`lockcylinder:unlock:aluminium:V`) |
| `door:glass-pushbar:key-turn` | the key turns, 0.45 s later | none |
| `door:glass-pushbar:unlock` | the latch is drawn back, 0.7 s after the key went in | none (in the key's render) |
| `door:glass-pushbar:bar` | opened from inside, the push side | `GlassDoor`, the bar shoved (`glassdoor:bar:open:push:...`) |
| `door:glass-pushbar:latch-retract` | opened from outside with no key (only if a map unkeys it) | `GlassDoor`, pulled with the latch held back (`glassdoor:bar:open:pull:...`) |
| `door:glass-pushbar:push` / `door:glass-pushbar:pull` | the leaf starts moving open by hand | after the key: `GlassDoor`, pulled with the key held, the key let go (`glassdoor:bar:open:key:...`); otherwise none |
| `door:glass-pushbar:swing` | it starts moving shut by hand | none |
| `door:glass-pushbar:closer` | the closer starts to shut it | none |
| `door:glass-pushbar:latch` | it arrives shut | `GlassDoor`, the closer into the seal and the latch (`glassdoor:bar:close:...`) |
| `door:glass-pull:push` / `door:glass-pull:pull` | a shut door starts to open by hand (no latch: the hand is the first sound) | `GlassDoor`, the handle shoved or pulled (`glassdoor:pull:open:push|pull:...`) |
| `door:glass-pull:swing` | it starts moving shut by hand | none |
| `door:glass-pull:closer` | the closer starts to shut it | none |
| `door:glass-pull:latch` | it arrives shut | `GlassDoor`, the closer onto the seal (`glassdoor:pull:close:...`) |
| `door:KIND:key-insert`, `key-turn`, `unlock` | any kind opened from a keyed side | `LockCylinder` at `key-insert` (aluminium stile on glass doors, steel on the push-bar door, wood otherwise; none on a sliding door); `key-turn` and `unlock` none |
| `door:auto-slide:motor-start` | the motor starts, opening or closing | the whole run, `SlidingDoor` (`slidingdoor:auto:...`) |
| `door:auto-slide:rollers` | the leaf starts travelling (lasts the travel) | none |
| `door:auto-slide:stop` | it arrives fully open | none |
| `door:auto-slide:reopen` | it reverses for someone while closing | none |
| `door:auto-slide:shut` | it arrives shut | none (in the run) |
| `door:patio-slide:latch-retract` | a shut door starts to open (the thumb latch) | the whole opening, `SlidingDoor` (`slidingdoor:patio:open:...`) |
| `door:patio-slide:rollers` | the leaf starts travelling, either way | shutting: the whole shut, roll to latch, `SlidingDoor` |
| `door:patio-slide:stop` | it arrives fully open | none |
| `door:patio-slide:latch` | it arrives shut | none (in the run) |
| `door:elevator:motor-start` | the motor starts, opening or closing | the whole run, `ElevatorDoor` (`elevatordoor:open|close:...:op|leaf`; the leaf with HingeSide 1 carries the operator) |
| `door:elevator:rollers` | the leaves start travelling | none |
| `door:elevator:stop` | it arrives fully open | none |
| `door:elevator:reopen` | it reverses for someone while closing | none |
| `door:elevator:shut` | it arrives shut | none (in the run) |

The old event `key` is gone; `DoorEvents.Key` is kept in code as another name for `KeyTurn`.

Order for one open and shut (tested in `DoorTypeTests.EachKindNamesItsEvents` and `DoorSidesTests`):

- knob: `latch-retract push` (or `pull`) ... `swing latch`
- pushbar: `bar push` from inside, `latch-retract pull` from outside ... `closer latch`
- glass-pushbar: `key-insert key-turn unlock pull` from outside, `bar push` from inside ... `closer latch`
- glass-pull: `push` from inside, `pull` from outside ... `closer latch`
- auto-slide, elevator: `motor-start rollers stop` ... `motor-start rollers shut`
- patio-slide: `latch-retract rollers stop` ... `rollers latch`

A bi-parting pair sends each event from each leaf.

## Where it lives

- The keys are built by `DoorEvents.Of(kind, event)` in `OpenFPS.Common/Doors.cs`. The events are
  fired in `DoorSystem.Events`, `DoorSystem.OpenStart` and `DoorSystem.TurnTheKey`.
- Each model's sound is made by one helper in `DoorSystem`: `KnobDoorSound`, `PushBarSound`,
  `GlassDoorSound`, `SlidingSound`, `ElevatorSound` and `KeySound`. Each sends a `TransientSound`
  with a `SynthKey` (`knobdoor:`, `pushbardoor:`, `glassdoor:`, `slidingdoor:`, `elevatordoor:`,
  `lockcylinder:`). Push or pull is in the key (`:push` on a knob door, `:pull` on a push-bar door,
  `push|pull|key` on a glass door).
- The client renders those keys in `WorldAudioPlayer.RenderDoorKey`, one buffer per key, and plays
  each at its own render's peak.
- Every door sound goes out through `DoorSystem.OnTheLeaf`: placed at the handle of the shut leaf,
  25 cm off the face on the listener's side.
- A kind with no model of its own falls back to `DoorAcoustics` (`DoorSystem.Sounds`). Every kind
  in the table has a model now.
- AudioLab: `--knob-door`, `--pushbar-door`, `--sliding-door` and `--door-models` render each model.

## A door is part of its wall (2026-12-05)

Cody, 2026-12-05, on the knob door's hand shuts: "the knob gentle hand on latch sounds like 2 marbles clinking
together; the door sounds small, or at least the latch does. The door closing in the medium and harder clips sound
good but the gentle clip is quite quiet. ... the doors should probably be modeled better because the latches are in
the wall/door frame, right now the doors sound isolated not like they're part of a wall structure. This matters I
think more for indoor doors."

The medium and hard shuts are approved by ear and are not respecified. The gentle shut is the pilot. Measured with
`AudioLab --knob-renders key=... stems=`, a 0.9 by 2.1 m hollow-core leaf (the `door` prefab), each of the four
characters, `RenderGameClose` (the last 12 degrees the game sends). One full scale is 20 Pa at a metre; the bands
are octaves from 44 Hz to 22.6 kHz; peaks come from the stems; LAFmax is the lab's A-weighted 125 ms meter.

| Shut | Peak, dB SPL at 1 m (four characters) | LAFmax, dBA (four) |
|---|---|---|
| gentle | 105.1 to 106.2 | 77.3 to 89.0 |
| normal | 105.9 to 108.3 | 80.4 to 90.2 |
| hard | 127.2 to 132.7 | 106.4 to 108.7 |

The gentle shut's peak is within 3 dB of the normal one and 21 to 27 dB under the hard one, but its LAFmax is 1 to
8 dB under the normal one and 18 to 31 under the hard one: the gentle shut is a bright click with little body. It is
also declared 2.5 dB lower than the normal close (107 against 109.5 dB). The open recording search found no
measurement of an interior latch closed gently at a known distance: the open Chalmers thesis on door closing sound
(cars, 1 m/s) has no gentle-latch figure. The model's 60 to 70 dBA gentle range is still the research note's
estimate, not a recording.

Peaks by part, first character (dB SPL at 1 m):

| Part | Gentle | Normal | Hard |
|---|---|---|---|
| leaf | 103.0 | 105.2 | 129.3 |
| piston | 86.4 | 97.6 | 122.5 |
| frame and panel (the wall) | 87.4 | 99.7 | 123.6 |
| strike | 80.3 | 85.9 | 97.0 |
| latch (housing, faceplate, bolt) | 105.6 | 105.4 | 105.7 |
| knob | 46.9 | 46.9 | 101.9 |
| stop mouldings | 58.8 | 75.8 | 95.5 |

The latch part is the gentle shut's peak, and it is the same at every shut speed (105.4 to 105.7 dB): it is the bolt
snapping out, not the hand. In the gentle shut the leaf peaks 2.6 dB under it; in the normal and hard shuts the leaf
and the wall peak 5 to 23 dB over it. That is why the gentle shut is the latch alone, and why it sounds small: its
loudest part is four small steel pieces, not the door or the wall.

Octave-band energy of the whole render, first character (dB SPL, energy over the render):

| Band, Hz | 63 | 125 | 250 | 500 | 1k | 2k | 4k | 8k | 16k |
|---|---|---|---|---|---|---|---|---|---|
| gentle | 62.5 | 56.6 | 51.7 | 54.5 | 55.0 | 52.7 | 49.7 | 46.8 | 44.7 |
| normal | 79.1 | 73.2 | 67.8 | 67.9 | 66.3 | 65.4 | 56.9 | 51.6 | 48.8 |
| hard | 97.2 | 92.9 | 87.5 | 90.1 | 87.5 | 87.0 | 79.7 | 68.9 | 57.2 |

The gentle shut is 13 to 17 dB under the normal one below 500 Hz but only 4 to 7 dB under it above 2 kHz. Its
balance tilts the wrong way for a guided close: the recordings' main hit (docs/DOOR_TYPES.md, type 1) peaks at 1 kHz
and stays within 12 dB from 63 Hz to 8 kHz.

Each part's own octave-band energy, gentle shut, first character (dB SPL; the parts are pressures, so they add with
phase and do not sum to the whole):

| Part | 63 | 125 | 250 | 500 | 1k | 2k | 4k | 8k | 16k |
|---|---|---|---|---|---|---|---|---|---|
| leaf | 53.6 | 58.3 | 56.7 | 60.2 | 61.3 | 59.0 | 51.0 | 48.3 | 41.3 |
| piston | 56.9 | 52.2 | 39.5 | 28.7 | 21.4 | 18.3 | 7.3 | -3.4 | -17.2 |
| frame and panel (the wall) | 68.8 | 61.2 | 49.0 | 47.2 | 45.8 | 51.3 | 39.2 | 24.9 | 12.0 |
| strike | -13.5 | -9.3 | -2.8 | 7.7 | 21.1 | 31.7 | 37.8 | 29.2 | 22.3 |
| latch | -14.0 | -2.3 | 8.8 | 20.7 | 32.6 | 43.6 | 56.3 | 52.2 | 54.5 |
| knob | -7.9 | -12.4 | -15.4 | -15.3 | -7.8 | -2.9 | -4.1 | -6.6 | -13.4 |
| stop mouldings | -18.8 | -18.0 | -9.5 | -3.1 | 4.6 | 18.4 | 8.6 | 14.5 | 5.7 |

The "two marbles" are the strike plate's two close bending modes at 3.06 and 3.38 kHz, with its free lip at 9.31 kHz,
and the latch housing's 4.31 and 12.19 kHz rings (a 1.5 mm steel strike plate 70 by 28 mm between screws 48 mm
apart; a 0.8 mm tube of 22 mm; both radiate from their own small faces). The plate's loss is 0.1 (Q 10) and the
housing's 0.15 (Q 6.7), so each ring would be short; what makes the click a chatter is the bolt's eight contacts on
its stop between 1059.4 and 1082.2 ms, 1512 N down to 18 N, each re-striking the same metal. Band-limited at 4.31
and 12.19 kHz, the stems fall 37 to 42 dB over the 18 ms after the last contact (T60 25 to 29 ms). The latch part
carries 56.3 dB in the 4 kHz octave and 52.2 and 54.5 dB in the 8 and 16 kHz ones; the strike carries 37.8, 29.2 and
22.3 there. Below 1 kHz the wall is not missing: the frame and panel carry 68.8 and 61.2 dB in the 63 and 125 Hz
bands, and 45 to 51 dB through 2 kHz, but the wall's first contact is the leaf's stop at 1151 ms, 85 ms after the
latch, and its A-weighted LAFmax is 13 dB under the latch's (34.1 against 47.2 on the same meter). The ear hears the
bright metal first and the wall after, 19 dB lower in peak.

The fix, then, is not a filter on the result: the strike plate, its faceplate and the housing are screwed into wood,
so the jamb and the board on its studs must load and damp their modes and radiate what they take; the latch's blow
must reach the jamb and the stud at once, not only through the 25 g strike mount, and the wall must radiate from its
surface. That is the model changed next; the normal and hard shuts must stay within 1 dB of the figures above, or
the change stops and is reported.

The first try at that change was measured and not taken (branch `doors-in-wall`, 72401a9a). It damped the strike's
modes by its screwed joint (loss 0.05) and passed part of the latch body's mounting force through a 0.19 kg jamb
patch into the stud and the existing plasterboard panel. Within the 1 dB the normal and hard shuts allow, the gentle
shut moved by under 1.2 dB in any octave band and 0.1 dB in peak, and its rings at 3 to 4.7 kHz and 11 to 13 kHz
fell 20 dB in the same 11 to 160 ms as before: nothing the ear would hear, for a door fingerprint that would have
made every knob close render again. The chatter is the bolt's eight contacts on its stop, and the leaf meets its stop
85 ms after them; a model that changes what Cody hears has to change those, not the plate's loss.

Cody chose the hand instead (2026-12-05: "have the hand release the knob after it latches"). A gentle hand holds the
knob turned to its stop on the way in, sets the leaf on its stop, and lets the knob back once it is home, so the bolt
goes into the keeper under the cam rather than over the lip. With nothing on the way to slow it, a leaf brought in at
the gentle shut's 0.08 m/s met its stop at 166 N and the shut came out as loud as a normal one (LAFmax 88.7 against
80.2); the hand sets it down at 0.034 m/s, the speed the lip used to leave it at, so the thump is the one it was.
Measured on hollow-core variant 0, 1.1 m: the bolt's eight contacts from 1519 N become one of 42 N and two after it
under 30 N, 266 ms after the leaf touches; the knob reaches its rest at 63 N 43 ms later. LAFmax 78.2, peak 101.6 dB
at a metre (80.2 and 108.4 before). Landing at 0.05 and 0.08 m/s gave 83.8 and 88.7; Cody picks among the three.

