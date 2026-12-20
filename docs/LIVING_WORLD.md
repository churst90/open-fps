# A living world

People, vehicles and places that answer what a player does: a fight picked with a stranger, a car taken from
its driver, a shop robbed, the police called by whoever heard it. Then missions and scenes staged on the real
maps. Design only, filed 2026-11-27 from Cody's direction; nothing is built from it yet, and its stages wait for
their place in todo.md.

## Contents

1. Summary
2. What Cody asked
3. What exists
4. People: one kind of body, one mind each
5. Perception through the world's own sound
6. Speech by intent
7. Drivers in seats, and vehicles taken
8. Crime, witnesses and the police
9. Ownership, money and places of business
10. Things to do
11. Missions
12. Scenes on the map
13. Many players in one world
14. Stages
15. Decisions for Cody

## 1. Summary

- Nothing is scripted per situation. A clerk who opens a safe at gunpoint is a frightened person with a job, a
  safe is a mechanism with a lock, and the robbery falls out of the two. This is the rule the sound already
  keeps ("no special cases"), applied to behaviour.
- Three seams have to change before more is built on them: a traffic driver is a voice name on the vehicle and
  must become a person in the driving seat (section 7); people follow shared rules with no state of their own
  and need a mind each (section 4); people hear by distance cut-offs and need to hear by the same propagation
  the player's ears use (section 5). The third needs a query in the sound library, so it bears on the library
  work now.
- Speech is recorded by intent (pleading, threatening, calling for help, describing someone), not by scenario,
  so a few hundred lines a voice covers every situation the minds can reach.
- The police are a consequence, not a meter: a crime exists for the world only once somebody heard or saw it
  and told someone. Units come by road from where they are, with the siren the game already has.
- Missions give people roles and goals and watch for outcomes; they do not move people by hand. Scenes are
  performances on the live map, recorded with the replay streams the server already writes and played back
  through the real acoustics, with optional spoken description of what cannot be heard.
- Players play themselves. Their voice is their voice chat; a story's main character says little, and others
  speak to them.

## 2. What Cody asked

Cody, 2026-11-27, after GTA 6's release: everything interactable, people included. Picking a fight with a
stranger; a crime bringing the police, their cars and officers who shoot; forcing people out of vehicles and
taking them; shop owners and clerks with safes to rob. "Not trying to copy GTA", but those kinds of play: "a
good solid audio fps open world type fun experience". A story mode with missions, and cutscenes made "on the
actual game map as if they were recorded segments of the character in the game". On playing a chosen NPC
personality: "be their own since they have voice chat and having 2 voices play at the same time would ruin the
experience". Filed for now; NPC design changes to be settled before the library work goes further.

## 3. What exists

Read 2026-11-27 on main 9b2f82d5.
- Walkers (`PedestrianSpeech`, the city's walks) greet, apologise, phone, mutter, react to horns and shots, and
  can be shot dead (`VehicleSystem.Casualties`: the body stays as an item, a replacement walks in a minute
  later from far round the walk). Their speech categories include `react_gunshot_near`, `react_gunshot_far`,
  `react_horn`, `yell`, `annoyed`, `polite_watch_it` and the phone lines.
- How they hear: `PedestrianSpeech.Heard` keeps any server sound whose synth key starts with `weapon:` or whose
  label is `horn`, and `React` lets the nearest three within 400 m of a shot speak, "near" under 40 m. A wall,
  a closed door or a building between makes no difference, and a sound not named a weapon is never heard. This
  is the clearest example of what section 5 replaces.
- Alex (`CharacterSystem`, `AlexDay`, `Haunts`): one named character with a day of places chosen by hour and
  weather, reached on foot or by bus, his own voice and thirteen categories of lines. The only person with a
  schedule of his own.
- People's laws are in `OpenFPS.Agents` (crossing, doors, junctions, routes, haunts, street events), reading the
  world through `IPeopleWorld`. A `PersonBody` already carries `RootId` and `SeatIndex`: a person can ride in a
  vehicle's seat (bus riders do).
- Drivers (`VehicleSystem.Drivers`): "every car on the street has a driver with a voice", but the driver is the
  vehicle's `DriverVoice`, heard from the left window. There is no body in the seat; `VirtualDriver` drives.
- Players have `HealthComponent` and so do Alex and prefabs that declare it. Players can drive parked cars and
  board buses (`DrivingSystem`, `OccupancySystem`).
- Sirens, horns, car doors, locks, glass, footsteps on every material, the police car's model, fire and the
  aircraft exist as sounds. Route stops exist (buses stop and kneel).

## 4. People: one kind of body, one mind each

Every person, walker, driver, clerk, officer or named character, is the same kind of body as a player's: health,
a place, seats it can take, hands that can hold things, and the same ears. What differs is what decides their
next move.

A mind holds:
- traits, fixed for the person: courage, temper, honesty, sociability, attachment to their work or property;
- states that rise and fall: fear, anger, pain, fatigue, with real decay times;
- memory: who did what, where and when, with how sure they are (heard it, saw it, were told it), forgotten over
  time unless it was serious;
- what they are doing: their day (Alex's haunts are the first), a job's place and hours, a vehicle they own.

Each tick a person scores a handful of drives against their state and what they perceive: go about the day,
flee, hide, comply, fight, call for help, follow, talk. The strongest acts, with some hysteresis so nobody
dithers. The same drives serve a robbery, a fight in a bar and a car taken at a junction; a mission changes a
person's goals, never their drives. Randomness is seeded per person and per map so the stored replays stay
machine-independent (PeopleReplay, the streams' guards).

Not every walker needs a full mind at all times. A person far from every player keeps their schedule and
memory but is not perceiving; the mind wakes when a player is within hearing. This is the cost rule the
engines already follow (far voices at a lower rate).

## 5. Perception through the world's own sound

A person hears what reaches them, by the same paths, walls, doors and air the player's ears use. A shot inside a
shop is heard by the street only as loud as the shop's door and glass let it be; a whisper in an alley is not
heard across a road; footsteps on gravel give a sneaking player away where carpet would not. Sight is a line of
sight with light and distance (night, fog). Nothing is heard by its name: a smashed window, a car alarm, a
scream and a shot are all heard because they are loud, sudden and of a kind a person knows.

What the library must offer for this: a server-side query, "how loud, in dB at this point, is this source", from
the same propagation that places voices on the client (paths through openings, the panel transmission, distance
and air), cheap enough to ask for a few dozen listeners per sudden sound, and never on the client's placement
thread. The sound library boundary (docs/SOUND_LIBRARY_BOUNDARY.md) is where it is shaped, so it is noted here
before the library's next tag. A person's own hearing threshold and attention (busy on the phone, asleep) then
decide whether a level is noticed.

## 6. Speech by intent

Lines are recorded per voice by intent, not by scenario, from the same TTS pipeline as the walkers and Alex:
greeting, refusing, pleading, threatening, panicking, calling for help, reporting to the police by phone or face
to face, describing a person, giving directions, surrendering, taunting, pain, and the existing categories.
Effort (normal, raised, shouting) is already in the speech placement. Facts that vary, a street name, a car's
colour, which way someone ran, are the hard part: recorded pieces joined (a short closed list of streets per
map, colours, directions), or spoken live by a local TTS voice of the same person later. Recommended: joined
pieces first, since they keep the voice; decision 3.

## 7. Drivers in seats, and vehicles taken

Every driver becomes a person sitting in the vehicle's controlling seat, with a mind. `VirtualDriver` keeps
driving, now as that person's hands. Then, with nothing specific to theft:
- a door is a door: locked or not, opened from outside by whoever reaches it;
- a person in a seat can be pulled out (strength against their grip and fear), or step out when threatened,
  stopped by a crash, or to argue; once out they are a walker with a mind and a memory of who did it;
- the controls go to whoever takes the seat; a car with the key in drives, one without needs one or a hot-wire,
  each a mechanism with its own sounds;
- an alarm is a fitted part that sounds when a door or glass is forced, heard by perception like anything else.

This is the change to make before more traffic work, since drivers, parking and street life would otherwise
keep growing around the voice name.

## 8. Crime, witnesses and the police

A crime is an act some person perceived and judged wrong: a shot, a blow, a theft, a smashed window, a car
taken. What they do is their drives': flee, hide, intervene, or call. A call is a phone line of the witness's
own, and what it reports is only what they perceived, so a shot heard through a wall gives a block, not a
face.

Dispatch is a small server system: calls come in, units are sent from where they are (patrol cars on the roads,
officers on foot) along the real routes, with the siren on when the call is urgent. An officer is a person with
a mind and a job: approaches, orders, chases on foot or by car, arrests a player who surrenders and shoots one
who shoots. Units search from the last report and from what they themselves perceive; a player out of sight and
quiet is lost. Interest fades when nothing new is reported. A police scanner, an item a player can carry, plays
the dispatch traffic: tension, and a way to know where the police are without seeing them. A helicopter (the
aircraft model) and fire and ambulance crews answering fires and casualties are the same system with other jobs.

Small offences go through the same witnesses. Littering (Cody, 2026-12-01): a player who drops a plastic cup, paper, a
can or a cigarette butt where an officer sees or hears it is fined. Litter is loose things, not a kind of rubbish:
each item is a thing with its own mass, shape and material, it stays where it fell, and the wind moves whatever its
drag can lift (BACKLOG, "Air moved by things, leaves, impacts"). A cup rolls and skitters, paper lifts and slaps, a
butt barely moves. Money is a loose thing too: a note dropped on a windy day blows away and is anyone's who picks it
up, coins stay put. Ashtrays (on a bar's tables, by doors, on a bin's lid) are where butts go lawfully, so a butt
dropped beside one is the offence.

## 9. Ownership, money and places of business

People and players own things: money, vehicles, a shop's till, a safe, a house. Ownership is data on the thing,
saved with the world. A shop is a place with a keeper whose job is the shop: a till that opens with a sale, a
safe in the back room with a lock, stock on shelves, opening hours, a door that is locked after them. A safe is
a mechanism like the doors: a dial with detents, a bolt, a handle, a door of steel on hinges, heard by its parts
so it can be opened by ear. Players earn by jobs and lose by being robbed, fined or killed.

### Money (Cody, 2026-12-20)

Money comes in two forms: cash you carry and an account you don't. Read 2026-12-20 on main cf4d9a87f: the
ledger is built (docs/OPEN_WORLD.md 4.6), with each player's wallet an account in it, `/wallet`, `/pay` within
3 m and an administrator's `/mint`; every payment is two entries that sum to zero, written in one transaction.
The notes ($1 to $100) and coins (penny to quarter) are prefabs, each a thing with its mass, size and material,
and every prefab carries `ItemWorth` in cents. Nothing is bought or sold yet, and the wallet is a number.
- The account is the ledger's. Today's wallet account becomes the player's bank account, and "wallet" goes to
  the thing. It cannot be dropped or picked up; robbing it takes making its owner use an ATM or a card.
- Cash is things in the world, as section 8 says: a note dropped on a windy day blows away, coins stay put, and
  what a dead or robbed person carried is anyone's who picks it up. A wallet is a small leather container (as
  the backpack is a container) holding notes, coins and a card, so a pickpocket takes a wallet, not a number.
- Cash stays in the ledger's sums: the notes and coins out in the world are one account of the world's, so an
  ATM withdrawal is a transfer from the player's account to it, made as notes in the drawer, and a deposit is
  the other way. Losing a note in the wind loses its owner money but makes or destroys none.
- One currency for the whole server, dollars, as the notes are, so money goes with a player from map to map as
  their inventory does (decision of 2026-12-04).
- An ATM: withdraw and deposit; its keypad, card reader and note counter are its sound (docs/OPEN_WORLD.md 5).
  A card at a till takes from the account.
- Prices are worth: a thing's price is its `ItemWorth`, a shop marks it up and a pawn shop pays a fraction.
- Earned by jobs (section 10: a taxi fare in cash, a delivery into the account), by recycling at the recycling
  center (docs/NEXT_CITY_10KM.md), by selling, and by crime (cash only). Spent at shops, on fares, on fines, on
  coming back after death or arrest (decision 7) and on a tow (decision 10).

### What a new player carries (proposed 2026-12-20)

A new player arrives with nothing and can walk and look; carried things are only taken, slung and dropped,
except guns and cooking. Cody asked whether a new player should start with something. The rule for the kit is
that each thing in it does something when used; a thing with no use is only more to drop. No thing waits on its
picture: a prefab is its material, mass, shape, size and worth, its sound comes from those, and it is drawn as a
stand-in until a model batch makes it.

The kit belongs to the player, not the map (Cody, 2026-12-20): it is data, a list of prefabs and a sum of money,
given once, the first time the player arrives anywhere, into their inventory and their account. From then on it
is theirs like anything else they carry, and goes with them from map to map. What it holds, in the order it can
be built:
- A watch (the prefab exists). Used, it speaks the time of the world's clock. Using it needs a use key for what
  is in hand or worn, which the game does not have yet; it must not be a screen reader's key (Control, Insert,
  Caps Lock).
- A phone, a thing with a speaker: a spoken menu read by the screen reader. First it gives directions to a
  named place and the time. Later each stage adds to it: the balance and paying another player with money
  (stage 5), calling the police and a taxi (stage 6 and the taxi job), and mission calls (stage 7). It rings out
  of its own speaker, so a ringing phone can give a hiding player away through the perception query, and it can
  be dropped or stolen like anything else.
- A thousand dollars (Cody, 2026-12-20), issued from the mint once. It can go into the ledger now, before
  anything is sold. When cash is things (stage 5) part of it comes as notes and coins in a wallet with a bank
  card, and the rest stays in the account (decision 14).
- A transit card, once fares exist. Boarding is free today, so before fares a card adds nothing; what makes the
  bus worth riding now is hearing its stops called from its own speaker, which is not a kit item.

Left out, and why:
- A gun. If everyone starts armed, carrying one says nothing; bought or found, carrying one is a choice that
  witnesses perceive and answer.
- A car key. A car from the start makes the bus and the walk pointless; a car is earned, borrowed or taken.
- Hunger and thirst. The food in the prefabs can heal a little or give back stamina (stage 3) without a meter
  that turns into a chore.

Finding your way must not depend on a thing that can be stolen: where you are and which way you face stay the
player's own keys, as C and F are now, and the phone adds directions and calls on top (decision 13).

## 10. Things to do

Each listed by what it already has in the engine; none is a special case.
- Pick a fight: a shove or a word raises a stranger's anger by their temper; a crowd watches or joins by theirs.
- Rob a shop, a till, a safe, a walker; pickpocket in a crowd by sound and timing.
- Take a car, a bus or a train cab; drive away from the police; lose them by being unheard.
- Crack safes and pick locks by ear (detents, tumblers, the bolt's give).
- Jobs: taxi or bus driver on the route stops; deliveries; a tow truck; a security guard; races at the speedway
  and on the city's roads; a heist on the freight train.
- Collect litter for recycling (Cody, 2026-12-01): any player who finds cups, paper and cans blowing about can pick
  them up and is paid for them at a recycling center (docs/NEXT_CITY_10KM.md) by what they are made of. Litter is
  heard where it skitters, by the same air that moves the leaves.
- Services that answer: fire crews to fires, ambulances to the hurt, the police to calls.
- Places with life: a bar, a diner, a market square, a shop with music on its ceiling speakers (the sound sources
  plan), a pawn shop, an ATM, vending machines.
- Animals: dogs that bark at strangers and give a sneaking player away; the birds already startle.
- Reputation: a shopkeeper remembers being robbed; Alex remembers who gave him money.

## 11. Missions

A mission is data: the people it casts (an existing person or one made for it), the goals it gives them, the
places and things it marks, and the outcomes it watches for (a person dead or alive, a thing held, a place
reached, a time passed). It never moves a person by hand; it changes what they want. Missions can be for one
player or a party, and a story is an order of missions with what each leaves behind in the world. A player's
choices in it are their acts, and where the story asks something of them, a short spoken menu read by the screen
reader.

## 12. Scenes on the map

A scene is a performance on the real map, heard through the real acoustics: actors are bodies in real rooms,
speaking, moving, driving; the "camera" is a pair of ears placed or moved along a path. Two ways to make one:
- recorded: the server already records exact streams of what happened (the traffic, rail and people streams and
  the replays' guards). A scene is acted by puppeteering bodies and vehicles in the world, recorded as such a
  stream, and played back on the client from the stream, the map's geometry giving every echo;
- authored: a timeline of actors' marks, lines and sounds, written as data, for what cannot be acted.

Playback is on the client, with the player's body held still and safe, or in a private copy of the place for a
story played alone. Description: an optional spoken line for what cannot be heard ("she slides an envelope
across the table"), by the screen reader or a narrator voice, a setting on by default.

## 13. Many players in one world

A crime by one player has consequences for that player, and witnesses describe whoever they perceived. Open
questions for Cody (decision 5): whether other players can join a chase on either side; whether some zones
forbid crime (the Zones item in the backlog); whether a story mission runs in the shared world or a private copy;
how a player killed by the police comes back (a hospital, a cost).

## 14. Stages

Each its own branch and plan section when its turn comes; guards as in CLAUDE.md, PeopleReplay and the traffic
streams on every stage that touches people or vehicles.
1. Drivers as people in the controlling seat (section 7), the voice name retired; nothing heard differently.
   Traffic and people streams regenerate, explained.
2. The perception query in the sound library (section 5) and the walkers' reactions moved onto it from the
   distance cut-offs and the `weapon:` prefix. Changes who reacts to what; renders of reactions behind walls.
3. Minds: traits, states, memory and drives for walkers, drivers and Alex (section 4), with flee, comply, call
   and fight. Getting a driver out of a car (section 7).
4. Speech by intent: the line list per voice, recorded with Cody's TTS, and joined pieces for streets and
   colours (section 6).
5. Ownership and money; one shop with a keeper, a till and a safe with its mechanism (section 9).
6. Dispatch and officers (section 8), then the scanner.
7. Missions as data (section 11), then scenes (section 12).
Stages 1 and 2 touch different files (VehicleSystem and Agents; the library's acoustics) and may run beside
each other. Physics stage 4 (bodies) helps pulling a person from a seat and fights; it is not required first.

### Stage 1 as built (2026-12-04)

A street vehicle's driver is now a person in its controlling seat. When a map's traffic first runs, every
street vehicle gets a body with a walker's health and the voice `NextDriverVoice` gives it, drawn in the order
the map's vehicles were made, so each vehicle keeps the voice it had. The seat is the left of the front row
(seat 0 on a body with no cabin, or a seat appended after a shell's passenger seats so their indices stay);
`OccupancySystem` carries the person with the car. The voice lives on that person, in `VehicleDriver.Voice`,
not on the vehicle. `VirtualDriver` still drives: the person in the seat is its hands. A car whose controlling
seat is empty is not driven, and a car that is removed takes its driver with it. Drivers are people to the
people's view (seated, not on foot), but not `Pedestrian`s yet, so they join no crossing, haunt or walker
reaction until stage 3. A yell keeps the old driver's window as its place and the car as its source, so it is
heard exactly where it was; the seat itself is lower and inboard of that window.

Nothing heard changed. The emitter stream, spoken-lines replay, render fingerprints and physics replays pass,
the wire hash stays 301607c2b810 and the door fingerprint 2d28dcef761d. The people store moved only in its
entity-id columns, because the drivers are entities made before the characters and the runtime people:
`door-events.tsv.gz` (the hands that moved doors, 37 ids higher) and `speech-square.tsv.gz` (Alex's speaker
id, 9266 to 9303); haunts, doors, Alex's rows and both speech lists are otherwise identical, and the store was
refreshed for the ids alone. On the city (37 street vehicles; 9,266 entities before the drivers), the traffic tick
(VehicleSystem.Update and OccupancySystem.Update) measured 402.8 us before and 387.7, 405.2, 405.9 and
413.1 us after: three runs 0.6 to 2.5 % above the old one, inside the 10 % rule.

### Stage 2 as built (2026-12-04)

People now hear and see through the world's own geometry, and the walkers' reactions come from that. In the sound
library, `OpenFPS.Acoustics.Hearing` answers one ear (`At(sourceId, source, SourceLevel, ear)`) or many
(`At(sourceId, source, SourceLevel, ears, into)`): dB SPL per band, the broadband occlusion and the apparent
direction, by the same hand-rolled path the client's voices fall back to. That path goes through the walls
(`WallTransmission`), by the openings and their door gaps (`OpeningRoutes`), over the ground and round edges
(`Diffraction`), from the source's reference distance (`SourceLevel.ReferenceMetres`) and through the air
(`AirAbsorption`, ISO 9613-1); a small room's pressure lift is in it too. The source's own id is left out of its
rays, so a shot is not blocked by the shooter, and the many-ears call works the source's half of the routes once
for every ear. `SourceLevel` is the source's own level, not the player's: the loudness law's compression and the
player's ear are not in it. The server keeps one `Hearing` per map, made from its own fixed things — the same
solids, rooms, openings and doors a client builds — and remade in the background when a fixed thing changes or a
door swings; the last good graph answers until the new one lands. Doors and the fixed geometry are on the server's
`ServerGeometry.Version`, so a door opening changes what the next sound does.

`OpenFPS.Acoustics.Sight` answers whether a person at an eye and facing sees a point: a line of sight through the
world's boxes, with glass and open doorways letting it through and walls, closed doors and vehicles' bodies not;
200 degrees across, the binocular field of the two eyes (Spector, "Visual Fields", in Clinical Methods, 3rd ed.,
1990; Strasburger, Rentschler and Jüttner, Journal of Vision 11(5):13, 2011); and 1 km, where a 1.7 m person is
5.8 arcminutes tall, above the eye's one arcminute (20/20 Snellen acuity, ANSI Z80.1) but a speck. Light and fog
are not in the world yet: `Sight.Light` is the one place they will gate it. Nothing uses `Sight` in a reaction yet:
no existing reaction was a sighted one to put it behind.

A walker hears a world sound when it reaches their ear over 65 dB SPL, about 10 dB over a city street's 55 dB(A)
(U.S. EPA, Information on Levels of Environmental Noise Requisite to Protect Public Health, 550/9-74-004, 1974).
What they say comes from the sound's physics, never its name: a short loud knock (a crack, at least 110 dB at a
metre) is a shot, and a loud lasting sound (at least 100 dB at a metre) is a horn. A crack at 108 dB or more at the
ear (about 40 m from a 140 dB shot in the open, or closer behind a wall) gets the "near" lines and the raised
voice; a quieter one that still reached the ear gets the "far" lines; a lasting sound gets the horn lines. The
nearest three that heard a crack, or the nearest one that heard a lasting sound, speak, and only where a player is
within 40 m as before; Alex only answers a near crack. The `weapon:` prefix and the `horn` label are gone from the
decision. The 65 dB and the two source figures are the host's, in `PedestrianSpeech`; the library answers only the
physical level.

The cost was measured on the city (test `HearingCostTests`): 30 ears and one sound cost 3.4 ms at once, 0.64 ms
when four ears are asked a tick, against 4.0 us for the old distance-and-nearest loop. The reactions therefore
freeze their ears where the people stood when the sound came and ask four a tick, so the answer is the same as
one call and only the words arrive a few ticks later.

Neither store moved. The people store's runs send no world sound to `PedestrianSpeech.Heard` (its vehicles' `Heard`
is null), so no reaction row exists to change; the spoken-lines replay walks and drives, and its speech is the
aid's lines, not the walkers' reactions. Both were run and both compare exactly; neither was refreshed. The wire
hash moves to 52d1c7299c71 (on top of the cart as a body, 2026-12-04) because `OpenFPS.Acoustics` is hashed, so
the server and the Windows client deploy together; the door fingerprint stays 2d28dcef761d.

### Stage 3, first half, as built (2026-12-04)

Every person now has a mind (`OpenFPS.Agents.Mind`, section 4): traits fixed for the person, states that decay,
memory, and a short list of drives scored every tick. The host gives the mind the tick's time and what it can
reach; the mind reads no clock, environment or static. The walkers' minds are the server's (`PeopleMinds`), shared
by the ears (`PedestrianSpeech`), the walk bodies (`VehicleSystem`) and Alex (`CharacterSystem`), and nothing of
them goes on a wire.

Traits are courage, temper, honesty, sociability and attachment, each 0.15 to 0.85 (an estimate of the range
between people). A walker's or driver's five are drawn from `MindTraits.SeedFor(map, entity, voice)`; the draw is
integer arithmetic, so the same person has the same traits every run and on every machine. Alex's are drawn
never: they are five fields in his `CharacterData`, the quiet defaults 0.45 courage, 0.45 temper, 0.6 honesty,
0.6 sociability and 0.4 attachment.

States are fear, anger, pain and fatigue, 0 to 1. A sudden loud sound raises fear by its severity and the person's
courage: 0.8 for a near crack (at least 108 dB at the ear), 0.45 for a far one, 0.2 for a horn; a body seen falling
raises it by 0.8. Fear halves in 60 s, anger in 120 s and pain in 30 s (estimates; no published figure fits a
street's startle). Memory holds what, where, when, who if a body was seen, and how sure they are (heard, saw,
told); an event below 0.7 serious is forgotten after 2 to 10 minutes (estimate), a serious one never.

The drives are `GoAboutTheDay` (the walk and Alex's day exactly as they were), `Flee`, `Hide` and `CallForHelp`.
Each tick scores them from the states and the strongest threat within 30 m over the last 20 s. The drive already
chosen keeps a 0.15 bonus, so nobody dithers. A brave person (courage near 0.85) hears a shot and stays about the
day, or calls; a timid one (near 0.15) runs. `Flee` runs a walker 25 m along its own line, away from the sound's
place, at the run speeds below; Alex walks to a haunt farther from the threat on his pavements, crossings and
doors. `Hide` is used when there is no farther place: the nearest door within 30 m for a walker (one that is open,
or its doorway), the nearest doorway or lobby haunt within 40 m for Alex. `CallForHelp` stands the person, waits
two seconds and makes the call, which is heard as nothing: no voice has recorded an emergency call, and the
ordinary phone lines ("hey man, you busy Saturday?") after a shot were wrong, so the call is silent until such
lines exist. The call is kept in `PedestrianSpeech.HelpCalls` (map, person, voice, place, what they perceived,
when) and logged as `HELP CALL`; nothing answers it yet. Alex recorded no phone lines, so his call drive never
acts, while his flee and hide do.

Running and stamina: the mind's walk is 1.4 m/s (Bohannon, "Comfortable and maximum walking speed of adults aged
20-79 years", Age and Ageing 26:15-19, 1997); its run is 4.5 m/s, the game's brisk jog and `BodyConstants.WalkSpeed`
(`BodyConstants` calls 4.5 a brisk jog and 7.2 a hard run a fit person sustains; ACSM, Guidelines for Exercise
Testing and Prescription, 11th ed., 2018, for the running intensities); its sprint is 7.2 m/s,
`BodyConstants.SprintSpeed`, the player's own Shift run. The sprint spends the first half of the stamina in 10 s,
the run the second half in 60 s, and recovery to half takes 150 s of the 300 s the mind needs from empty; the
durations are estimates from maximal-exercise studies (Gastin, "Energy system interaction and relative
contribution during maximal exercise", Sports Medicine 31:725-741, 2001) and heart-rate recovery (Cole et al.,
"Heart-rate recovery immediately after exercise as a predictor of mortality", NEJM 341:1351-1357, 1999). The
client's gait law is unchanged: at 7.2 m/s a step is 1.82 m, about four a second, exactly the player's run.

The stage 2 reactions now consult the mind. Every ear that heard a sound records it before the nearest speak; a
person at fear 0.5 or more, or a crack at 108 dB or more at the ear, gets the near lines and a raised voice; a
calm one gets the far lines and a normal voice; a lasting sound gets the horn lines. A body seen falling is
looked at only by people within 100 m of it and 40 m of a player, through `Sight`.

Perception enters only through `PedestrianSpeech`'s reaction ears: people within 40 m of a player, for a sudden
sound or a horn above 65 dB SPL. Everyone else keeps their day and their old memories but perceives nothing, as
section 4's cost rule says. On the city with all 352 walkers, `MindCostTests` measured 141.9 us a tick for every
mind (0.40 us a person) in the warmed run, and 790.9 us in a first, cooled run; both are under the millisecond.
The corpse scan looks once at each new body, not every tick.

Neither store moved. `PeopleReplayTests` compares exactly: its city sends no world sound to `PedestrianSpeech.Heard`
(as stage 2 found) and no body falls, so every mind stays on its day and Alex's day is untouched.
`SpokenLinesReplayTests` is unchanged too, its speech being the aids' lines. Neither store was refreshed. The wire
hash moves from 128956efc2fa to d848bb06f9e3 because `OpenFPS.World` is hashed and `CharacterData` gained the five
trait fields; no wire bytes changed and the mind itself is server-only. The door fingerprint stays 2d28dcef761d,
and all four physics replays pass plain and with four processors.

## 15. Decisions for Cody

1. The order: drivers as people (stage 1) and the perception query (stage 2) before the remaining library and
   physics stages, or after? Recommended: stage 2's query is designed into the library now (it shapes its API),
   built when stage 2 comes; stage 1 after the loudness work.
2. How far the police go: arrest and shoot as in life, or lighter? And whether a player can be a police officer.
3. Facts in speech: joined recorded pieces (recommended) or live TTS of the person's voice.
4. Scenes: recorded by acting them in the world (recommended first), authored timelines, or both.
5. Many players: joining chases, crime-free zones, shared or private story missions, coming back after death.
6. Story mode: one written story with Cody's characters, or missions any map's owner can write in the editor, or
   both.

Cody, 2026-12-03:
1. As recommended: the perception query is designed into the library before its next tag and built in stage 2;
   stage 1 after the loudness work.
2. Wanted levels: the more wanted a player is, the more the police send (more units, then more resources). Officers
   run, shoot, drive and talk on the radio. A player can take a police car but cannot be an officer. The level is
   the dispatch's response to what has been reported and seen (section 8), not a counter of its own, and a player
   can ask for it by a key and hear it in the scanner and the sirens.
3. As recommended: joined recorded pieces.
4. Both in the end: acted and recorded first, and authored timelines for custom story lines.
5. Many players:
   - Another player may join a chase and report to the police (a call, as any witness makes), but going after a
     wanted player is the police's job; the police respond either way.
   - Safe zones: a place where guns do not fire and no crime can be done. A zone is map data (BACKLOG, "Zones").
   - Story missions run both in the shared world and alone. On a team, everyone finishes a mission before the next
     scene plays for all of them. Play offline (a local server) would be a good aside.
   - A player killed comes back as decision 7 says.
6. All three: one main story written by Claude, stories by map authors, and stories made in the map editor.

Proposed to Cody 2026-12-03, and Cody said yes the same day:
7. Coming back: a player killed comes back at the nearest place of a kind the map declares (a hospital) and an
   arrested one at the nearest police station, each with a cost (money, the weapons carried); a map that declares
   none brings them back at its spawn point.
8. Names: a "mission" is one piece with its goals; a "story" is missions in order with scenes between them; a
   "job" is repeatable work (taxi, deliveries, recycling). The editor uses the same three words.

Cody, 2026-12-04, and the answers given the same day:
- Every person has full senses: hearing and sight both, so stage 2 builds a sight query beside the hearing one (a
  line of sight with distance and a field of view first; light and fog when the world has them). A bump is felt
  by the body that was bumped, through the physics that already makes the bump sound.
- People are real bodies and so is every vehicle and object; nothing a person does is scripted. They walk and
  run (the gait already follows speed; a person needs a run speed and the stamina to keep it), drive, park, get
  out and go about their day, and use vehicles and things as players do.
- Personality is traits, and what a person does falls out of them. Some are dishonest: they try doors, take an
  unlocked car, break into a building, and an armed one defends themselves by shooting. Two people who walk
  into each other each answer by their own temper and courage (apologise, glare, shove, argue). A driver whose
  parked car is gone answers by theirs too: one calls the police and reports it, one searches the street for it,
  one takes someone else's. None of these is a rule of its own; each is the drives of section 4 meeting what the
  person perceives.
- Lines (section 6): each person needs different lines covering many situations. The answer that keeps this to
  a chore of a manageable size: a voice is one person with fixed traits, so a voice records only its own
  personality's lines, per intent, a few variants each, about 30 intents and 120 to 150 lines a voice. The
  text is written per voice from that person's traits (so a timid voice pleads and a hothead taunts), and the
  same intent list serves every situation. A line sheet per voice keeps each clip's state, so a clip that does
  not come out right is marked and made again without touching the rest.
- People are not the city's. The map editor places people, vehicles and things on any map, and a map's roads,
  rail and places are its own data. A person on a map with no streets walks the ground the map has (the
  physics' walkable ground, not a street graph); one put in water swims to the nearest shore and tires; one in a
  forest with no places to go wanders, rests, and takes shelter in rain and at night. Traffic keeps to roads
  where a map has them; players and people can drive any vehicle anywhere its physics lets it go. A train needs
  track. Not every road has lines or signs: an unmarked road is driven keeping to its side, and an unmarked
  junction by the give-way rule of the map's country (in the United States, the first to arrive goes, the right
  if together).
- Off road there are no lanes, so no lane cues and no lane assist; the ground is heard through the tyres (the
  contact sound on gravel, grass and mud), and what the car is about to hit is warned of as walls are now.
- Players keep their inventory and what they own (money, vehicles) when they change maps. A vehicle stays on
  the map where it was left.
- Places of a kind. A map's owner marks a building (or its rooms, or an area) as a place of a kind in the editor,
  and the kind brings its people and its vehicles: a police station its officers and patrol cars, kept in its
  garage or car park; a hospital its doctors, nurses and ambulances; a fire station its crew and engines; a shop
  its keeper; a safe zone its rule that guns do not fire. A map with no police station has no police: crime is
  answered only by witnesses and players there. So each map is what its places make it, and decision 7's
  hospital and station are two of these kinds. The Zones item in the backlog becomes this.

Open, proposed 2026-12-04:
9. How many people a place brings: from its size (desks, beds, bays in the garage), with the editor able to set
   it. Recommended: from its size, set in the editor when wanted.
10. A player's vehicle left on another map: only on that map until they go back for it (as Cody said), or also
    fetched for a fee by a towing job. Recommended: on that map; a towing job later.

Stages after 2026-12-04: stage 2 builds the sight query beside the hearing query. Stage 3 adds running and
stamina, walking any map's ground and swimming, and the dishonest drives (trying doors, taking a car). Places of a
kind come before stage 5 (a shop is one) and stage 6 (a station is one).

The new player's kit (section 9, 2026-12-20) comes in three parts. The first needs nothing from the stages and
may come before them: the use key, the kit as data given on first arrival, the watch, and the phone with
directions, and the thousand dollars into the ledger. The second is money with stage 5: cash as things, the
wallet, the card, the ATM, fares and the transit card. The third is the phone's calls with stages 6 and 7.

Open, proposed 2026-12-20:
11. What the kit holds. Recommended: the watch and the phone now; the wallet, the money and the transit card with
    stage 5; no gun, no car key.
12. Decided by Cody, 2026-12-20: the kit is part of the player's inventory, tied to the player and not to a map.
13. After death: the kit given again, or lost with everything else carried. Recommended: lost (the body's things
    are anyone's, the account stays), with a cheap phone sold at any shop; finding your way never depends on it.
14. A new player starts with a thousand dollars (Cody, 2026-12-20). Open: how much of it is cash once cash is
    things. Recommended: 40 dollars in mixed notes and coins in the wallet, enough for a few fares and a meal,
    and the rest in the account, so a new player robbed on the first street does not lose it all.
