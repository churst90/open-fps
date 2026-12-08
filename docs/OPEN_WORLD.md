# The open world: the engine first, then the things in it, then the roles

Cody's order of 2026-12-05, what each part needs, the questions it raises with a recommendation for each, and what
other plans had filed away that belongs here.

## Contents

1. The order
2. The physics to its end
3. The environment
4. Things: taking, carrying, using
5. The city as the test bed
6. The forest
7. The audio camera
8. Then the roles
9. Decisions for Cody
10. Filed elsewhere, gathered here

## 1. The order

Cody, 2026-12-05: "the goal right now is getting the core features of the game engine done before specific
gameplay." So:

1. The rest of the physics: steps 9, 10 and 11 (docs/PHYSICS_BOUNDARY.md section 18.2).
2. The environment: weather, leaves and loose things, the moving air (physics stage 5), water.
3. Things: an item catalogue as data, taking a thing from among several, carrying things in a cart, food and
   cooking, energy and health, money as a ledger with cash as things. No checkout and no transactions yet.
4. The audio camera: hearing round you, through a window or over an edge without moving (section 7).
5. The city as the test bed: city hall as the default spawn, a grocery store, a bank, a library, a park with a
   fountain and a pond, and the machines they need (a clock, an ATM, a vending machine, phones, an elevator).
6. A forest joined to the city: trees, brush, animals with their own footsteps and calls, and things to find.
7. Then the roles: the living world's stages 3 (second half) to 7, jobs, missions. Held until 1 to 6 are done.

The aim, in Cody's words: "detailed enough and accurate enough to where people can do different jobs in the
game that they like, mechanic, chef, hunter, criminal, etc."

## 2. The physics to its end

- Step 10, vehicles in the acoustic scene (geometry stage 6, second half): each vehicle's shell, built
  2026-10-12 (`BodyShell`), goes into the Steam Audio scene and moves with the vehicle, so a bus between you and
  a car hides it and a lorry beside you answers. `VehicleShadow` and `CabinWalls` retire or stay for far cars.
  Heard: yes; the engines were tuned with no body round them.
- Step 9, people as eleven parts (decisions 11 and 12): the body plan as data from published segment tables,
  driven to the walk's pose, falling when hit or shot in place of the scripted `BodyFall`. Heard: falls. The same
  format describes animals (section 6).
- Step 11, door leaves as hinged bodies, the closer a spring and damper, the latch a contact. Last, by ear: it
  changes the motion under every approved door sound and may move the door fingerprint.
- Steps 9 and 10 touch different code (the server's bodies; the client's acoustic scene) and run side by side.
  Step 11 follows both. Step 12 (soft bodies) waits for a first use; step 13 (cars striking people, damage) is
  Cody's pick later.

## 3. The environment

- Moving air and loose layers (physics stage 5, docs/BACKLOG.md "Air moved by things, leaves, impacts"): a
  moving body pushes air; leaf litter as a layer of data per ground cell, lifted and skittered by the local air;
  litter (cups, paper, cans) blowing about, which the recycling job later collects.
- Weather, the rest (docs/BACKLOG.md "Weather, the rest"; docs/REAL_WEATHER.md; docs/MATTER.md 5.3): wind on
  things, rain blown onto walls and windows, snow and ice underfoot and under tyres, fronts, cloud and fog, real
  weather for real places.
- Water: the park's pond and fountain (the running-water models exist, docs/RUNNING_WATER.md), water you are in
  (swimming, under water), boats later.
- Fire, the rest (docs/FIRE.md section 12.8 on): a forest burning, surface fire over the ground, buildings.

## 4. Things: taking, carrying, using

### 4.1 The catalogue

Every thing is data, as prefabs are: a name, the kind it is found under (comma and period), what it is made of,
its mass, its shape and size (which give its drop and strike sounds, docs/PHYSICS_BOUNDARY.md 18.12), what it is
worth, how it stacks, and what it does. Its sound falls out of the material and the shape, never a clip per item.

The kinds, to start:
- tools: hammer, screwdriver, wrench set, crowbar, saw, shovel, axe, torch, jack, tyre iron;
- valuables: coins, notes, gold bars and coins by mass and purity, jewellery;
- food and drink: tins, packets, fruit and vegetables, bread, meat, eggs, milk, bottled and canned drinks,
  energy bars, coffee;
- cookware: pans, pots, a kettle, lids, utensils, plates, cups;
- medical: a bandage, a first-aid kit, painkillers;
- found in nature: mushrooms (several kinds, some poisonous), flowers, berries, herbs, nuts, feathers, stones,
  firewood;
- containers: a basket, a bag, a backpack, a box, the cart;
- weapons (exist), and later clothing and carried gear (docs/SOUND_INVENTORY.md "Not built yet").

### 4.1 The catalogue as built (2026-12-07)

Section 4.1's kinds are data: 69 new item prefabs, every one a name, a description, a material, a mass, a
declared shape and size, a worth and what it does. The sound of a dropped thing is its material and shape
(docs/PHYSICS_BOUNDARY.md 18.12); no item has a clip or code of its own. The five shapes are the whole
vocabulary, so a coin is a Plate because there is no disc, and a shovel is the blade's Plate while its shaft
only carries it; the report records those approximations.

- Tools, ten: the eight new ones (hammer, screwdriver, wrench set, saw, shovel, axe, jack, tyre iron) and
  the existing crowbar and torch, now with worth. Masses are the makers' published figures: Estwing E3-16S
  16 oz head, Stanley 100 Plus 6-inch, Draper 8-piece set and 2-tonne bottle jack, Bahco 244 22-inch,
  Bulldog 2 kg spade, Gransfors Bruk Small Forest Axe 0.9 kg, an 18-inch tyre lever at 1.1 kg. A hammer is
  the bar its head makes (the head dominates the mass), a shovel the blade's plate, a jack a block.
- Valuables, sixteen, in the ledger's dollar: pennies, nickels, dimes and quarters; 1, 5, 10, 20, 50 and
  100 dollar notes; a 400 troy ounce London Good Delivery bar, a 1 kg 999.9 bar, a 1 oz American Gold Eagle
  and a 22-karat sovereign; an 18-karat 5 g ring and a steel watch. Coin and note masses are the United
  States Mint's and the Bureau of Engraving and Printing's; the bars and coins are the LBMA's and the
  mints' standards. Gold worth is its fine gold at the LBMA Gold Price PM of 2026-12-04, $3,725.60 a troy
  ounce, the one game constant `Money.GoldCentsPerTroyOunce` (372,560 cents) names with its date; cash is
  face value and the watch a retail price.
- Food and drink, nineteen new (twenty-two with beans, peas and rice): tins of tomatoes and sweetcorn, dry
  pasta, apple, banana, orange, potato, carrot, bread, raw chicken breast and minced beef, eggs, milk,
  bottled water, cola, orange juice, ginger beer, an energy bar and coffee. FoodKcal is USDA FoodData
  Central's figure per 100 g times the contents, as beans and peas were; the energy bar is its label and
  coffee is an ingredient with no eating value yet. Dry pasta, potato, raw meat and eggs need cooking.
  Packaging is the table's stuffs: Metal tins, an Aluminium can, Glass (Annealed) and Plastic bottles, a
  Fabric paper packet and a Generic carton.
- Cookware, eleven: a 24 cm frying pan with a 4.5 mm base, an 18 cm saucepan and a 24 cm stock pot with
  5 mm bases (Tefal and Vogue published figures), a kettle, a lid, a wooden spoon, a spatula, a ladle, a
  plate, a cup and a mug. The pan bases are the Plate shape's thickness, for the hob to read later;
  porcelain is the table's Tile. No cooking is built.
- Medical, three with the bandage and first-aid kit: painkillers, a blister pack in a carton. HealPoints
  are game figures, 5 beside the bandage's 10 and the kit's 50, not measurements.
- Containers, four with the bag and basket: a backpack (40 litres, 15 kg) and a cardboard box (30 litres,
  20 kg), both `Container` data. The box's cardboard is the table's Wood.
- Found in nature, thirteen with the stone: four mushrooms (field, chanterelle, fly agaric, death cap),
  blackberries, elderberries, wild garlic, hazelnuts, a daisy, a dandelion, a feather and firewood. Their
  look and smell are from Arora's Mushrooms Demystified; the poisonous ones from North Carolina State
  University Extension, and elderberries' cooking from Penn State Extension. A negative HealPoints is the
  poison, which never takes health below one, and edible finds carry USDA food energy. Nature is a new
  TrackCategory appended at the end of the Shift+comma ring, chosen by a prefab's BeaconCategory "nature"
  and never by a name list; comma and period step through it as items, Shift+comma says "Nature", E picks
  one up, and its beacon category is beside item. It shares the item's ring tone: new synthesis is not
  this task's.

Where they are in the world: the grocery shelf's stock is the food (22 lines, beans, peas and rice first)
and the hardware shelf's the tools (11 lines, paint, rope and screws first); the shelves that stand in
Magnolia's and Albany's shops take them from those prefabs, and the city has no shop premises to place
one. The city's Elm Park lawn and the ground under its trees hold two of each nature find, 24 entities at
the end of the map (ids 9,933 to 9,956; the city is 8,951 entities), laid by the generator, never by hand.
**Note:** the items are placed but not yet heard in play; the listening line says what to try.


### 4.2 Taking one thing from among several

Today G takes the nearest thing within reach. On a shelf that is a guess. Recommended:
- One thing in reach: G takes it, as now.
- Several: G opens a short list of what is in reach, the thing most nearly in front first, each read as its name
  and where it is in a few words ("beans, shelf at chest height, ahead left"). Up and down move, Enter or G takes,
  Escape closes. At most eight.
- A thing chosen with comma and period stays chosen: G takes it if it is in reach.
- A shop shelf holds stock, not one body per tin: a shelf lists its products and counts ("beans, 12"), so the
  list reads products, and taking one makes it a thing in your hands. The city already has 40,000 entities.

### 4.3 Carrying in a cart

Recommended: while you hold a cart's handle, G puts what you take straight into the cart (your hands are on the
handle) and says so ("into the cart: beans, 4 things in it"). The cart is a container with room by volume and
mass. Its contents are its load, and the load is already one of the cart's stored takes (docs/CONTACT_IN_TIME.md
section 20), so a full cart sounds full. Shift+I with a cart in hand reads what is in it. To take something out,
let go and press G at the cart: its contents are the list. A basket or a bag is the same container, carried.

### 4.4 Food, cooking, energy and health

- A body has energy as well as health. Food and drink restore energy; some things restore health (a bandage, a
  first-aid kit) and some take it (a poisonous mushroom). Low energy shortens the sprint, as the minds' stamina
  already does for walkers.
- Cooking on the gas hob (built and approved, docs/GAS_HOB.md): the knob's heat set in the game, a pan on the
  burner, food with a state (raw, cooked, burnt) from its heat and time. The sizzle comes from the pan's
  temperature and the food's water boiling off, the boil from the pot, a lid rattling from the steam: cookware as
  physics (docs/BACKLOG.md "Building services").

As built (2026-12-07), energy and eating; cooking is still to come:
- Energy is on the server, in kilocalories (`BodyEnergy`, `EnergySystem`). A full store is 2000 kcal, the
  reference day's intake food labels use. Being in the world spends the resting rate of the game's 70 kg body,
  1649 kcal a day (Mifflin and St Jeor 1990); moving on foot adds 1 kcal per kg per km (Margaria et al. 1963), so
  a full store falls to a quarter in about 48 minutes of running, 75 of walking (the game's walk is a jog), or 22
  hours standing. A seat or a teleport costs nothing, and the dead and the logged-out spend nothing.
- Below a quarter (a game figure, not a measurement) the run lasts the walkers' 120 s scaled by the share left,
  none at empty, and a spent body walks for half the walkers' 300 s recovery. The limit goes to the client as the
  stats' speed limit, so it predicts it. The player is told once at a quarter, a tenth and empty.
- Energy goes to the client as a whole percent in the stats (`StatsUpdate.Energy`, a new field, so the wire hash
  moves), which H says after health. It is saved with the player and kept through a death.
- What a thing does when used is in its prefab: `FoodKcal`, `FoodNeedsCooking`, `HealPoints`. Beans 350 kcal and
  peas 240 (USDA figures per 100 g times the tin's contents, estimated from the gross mass); rice 1825 and needs
  cooking. A bandage heals 10 points and a first-aid kit 50 (game figures). A negative HealPoints is a poison,
  which never takes health below 1. `/use` (U on foot, `/eat`, `/drink`) uses a thing up whole and refuses what
  would do nothing. `/feed [PLAYER] PERCENT` (Dev) sets energy for testing.
- Eating makes no sound yet.

### 4.5 Money

A ledger on the server in which every payment is two entries, so a bug never makes or loses money; a wallet per
player; prices on things; cash as things (coins, notes, gold). Accounts, the ATM and checkout come with the roles
(docs/PLAN_2026-10-05.md section 4).

### 4.6 The ledger as built (2026-12-05)

The ledger is on the server, in the accounts' own SQLite database. An account has an owner (a player, or the
world) and a kind (a wallet now; a bank account or a shop's till is a new kind of data, not a new class), and its
balance is never stored: it is the sum of the account's entries. A transfer is one row with its reason, the
server's tick and who caused it, and two entries against accounts that sum to zero, written together in one
database transaction. A transfer is all or nothing; a balance other than the world's mint can never go below
zero. New money is issued from the mint, an account of the world, so issuing shows as the mint going negative.
Money is a whole number of cents in a 64-bit integer, and the dollar is named in one place; an amount reads as
"12 dollars 50", "1 dollar", "50 cents" or "0 dollars".

The tables are `MoneyAccounts`, `MoneyTransfers` and `MoneyEntries`, made by the database's existing start-up
path: a fresh database gets them with its other tables, and an older one gets them from the same upgrade that
adds its newer columns, after a copy of the file is kept. Each transfer runs in one database transaction, and a
restart keeps every balance. Nothing is on the wire, so a player hears no difference.

Each player gets a wallet on first need. `/wallet` says the balance in words; `/pay PLAYER AMOUNT` hands money to
another player within 3 metres, the rule cash as things will keep; `/mint PLAYER AMOUNT [REASON]` is an
administrator's and issues new money from the mint, logged. Amounts are typed in dollars, or dollars and cents.
Prices, shops, checkout, banks and cash as things come later (docs/PLAN_2026-10-05.md section 4).

### 4.7 Taking and carrying as built (2026-12-05)

G asks the server what is in reach. One thing is taken at once. Several come back as a short list, the thing
most nearly in front first, each read as its name and where it is ("Beans, 12, shelf at chest height, left in
front", "Torch, on the floor, right"); Up and Down move, Enter or G takes, Escape closes, at most eight. A
thing chosen with comma or period stays chosen and G takes it directly. The client only shows the list; the
server checks reach again when the take is chosen.

A shop shelf is one body with stock data on it, not one body per tin. A product line names an item prefab,
which carries the name, material, mass, shape and worth; taking one makes that item in a hand and lowers the
count, and dropping the same product while facing the shelf raises it. The generator picks the shelf prefab by
the shop's kind and stands it inside against the wall farthest from the entrance, after the carts so no earlier
entity id moves. Magnolia now has four stock shelves at four shops (39,446 to 39,450 entities); Albany has two
at two shops; the city has no shop premises, so its 8,927 entities are unchanged. The stock lines are data:
a grocer's shelf holds beans, peas and rice; a hardware shelf holds paint, rope and screws.

The cart is a container of 100 litres and 40 kilograms. While both hands are on its handle, taking something
puts it in the cart ("Into the shopping cart: Beans, 1 thing in it"); a full cart refuses by mass or by volume
and says the arithmetic. Letting go and pressing G at the cart lists its contents; Shift+I reads them and the
load. A basket and a bag use the same container data and are carried, but none is placed. Contents are item
entities parented to the container, marked contained so E, G and the audio beacons do not find them loose.

The contents' mass is the cart's load, sent in `EntityDefinition.LoadKg`; the existing cart stored takes take a
load key, so a cart with a load is heard with the loaded cart's takes. No sound is added and the cart
fingerprint is unchanged. The load key is "loaded" from 0.1 kg, so one real thing is enough. Since 2026-12-07
the loaded takes are among the game's keys (`CartTakes.LoadsOf`), for the one pushed thing with a wire basket, the
cart, so they are made with the rest of the cart cache before play, and a cart is heard loaded from its first push.

The new wire messages are ReachRequest, ReachList and ReachTake (unions 48 to 50); the wire hash moved from
baa199a66463 to 0b1ebcc0060c. Nothing else a player hears changed. The guards and the physics replays stay
green; TakeFromSeveralTests covers one thing, three in facing order, a chosen thing, shelf counts up and down,
cart refusal by mass and volume, the load following contents, and two players racing for the last tin.

## 5. The city as the test bed

Built into today's city by its generator (tools/gen_city.py), never by hand. Places, each with what it holds:
- City hall, the new default spawn: a lobby with a wall clock (an escapement's tick and a strike, a struck-bar
  model), benches, people talking (a crowd murmur, section 9), clerks' windows, doors to the street with people
  coming and going, an ATM, a vending machine, phones ringing, an elevator.
- A grocery store: shelves with stock (4.2), carts and baskets, fridges and freezers humming, a checkout counter
  (silent until money moves).
- A bank: a counter, a vault door, an ATM outside.
- A library: quiet, carpet, shelves of books (paper, the contact model's thin sheets), a reading room.
- A park: paths, benches, trees and birds (BirdLife), a fountain (the city has one; another here), a pond with
  its shore (docs/WAVES_AND_SHORES.md), dogs.
- Machines these need, each a parts list with its mechanism:
  - the clock: escapement, pendulum and strike;
  - the ATM: keypad beeps, card reader, cash dispenser;
  - the vending machine: compressor, coin drop, the spiral's motor, the can falling into the tray;
  - the phone: ringer through a small speaker, vibration on a table (docs/BACKLOG.md "People, phones and
    characters");
  - the elevator: car, shaft, machine and doors; the lift doors exist, the signals are in `inbox/elevator sounds`.

Filed for later (Cody, 2026-12-05), each a shop of its kind with what makes it heard:
- a clothing store: rails of hangers that click and slide, racks of soft fabric that deaden the room, changing
  rooms with curtain rings on a rail, folded stock on tables;
- an electronics store: televisions and demo speakers playing (the ceiling-speaker music path,
  docs/SOUND_SOURCES.md), the hum and whine of screens and chargers, a games corner, shelves of boxed goods;
- a shoe store: a fitting bench, shoeboxes of card with tissue paper, a try-on floor of carpet with a hard strip,
  new shoes heard on each, the shoe bench's sizer.

The 10 km city (docs/NEXT_CITY_10KM.md) stays the later plan; this grows today's city first.

## 6. The forest

A generated place joined to the city's edge in the one world (docs/WORLD_STREAMING.md), walked or driven into
without `/join`: trees, brush, a creek, and the litter layer underfoot (section 3).
- Animals are bodies by the same plan as people (decision 12): deer, rabbits, squirrels, foxes, birds (built),
  later boar and bear; dogs in the city. Their minds are the walkers' (flee, hide) with their own senses.
- Footsteps from mass, foot area and gait, by one law (docs/CODY_ASKS_2026-10-08.md section 6 has it for the
  dinosaurs); synthetic footsteps failed by ear three times, so measure before synthesising.
- Calls: recorded single calls placed physically, as the birds are, unless a model is proven by ear.
- Things to find: section 4.1's "found in nature", stepped through with comma and period as a kind of its own.
- Hunting needs the animals, a rifle's ballistics against an animal's size (the table planned for Dinosaur
  World), and carrying the kill.

## 7. The audio camera

Cody, 2026-12-05: a way to explore the area round a player without moving the player, to look through a window
without going into a store, or to find a cliff in a dangerous place. A sighted player glances; this is the glance.

### 7.1 What it is

The listener leaves the body. The player's body stays where it is; a point (the camera) moves out from it, and
the client places every sound for ears at the camera instead of at the head: the same scene, occlusion, reflections
and reverb, so a room heard from the camera is that room. The player's own footsteps, breath and carried things
stay at the body, heard from the camera where it is. P, Shift+P, comma and period, narration and C work from the
camera ("8 metres north of you"). The client already places sound for any listener pose (AudioLab's `ears=` does
it), so this is a second listener pose in `ClientAudioSystem`, not a second engine.

### 7.2 What it can and cannot do

Recommended rules, so it is a glance and not a ghost:
- It moves like a small thing, not a person: through the air and doorways, never through a solid, a closed door,
  a window or a fence. It stops at glass.
- At glass it hears through it, by the same transmission as a building's walls, and P from the camera sees
  through it: glass is clear to sight, so "through the window: shelves of shoes, a clerk at a counter, 2 people".
  That is what a sighted passer-by gets from a shop window.
- It reaches only as far as the player can see from where they stand: 30 metres, and only to places in sight of
  the body (a line from the body's eyes, through open air or glass). Round a corner the body cannot see past, it
  stops.
- The body is still in the world. Anything that touches it, a hit, a shot, someone taking hold, a car coming at it,
  snaps the camera back with a cue, and a person walking up close is said from the camera ("someone beside you").
- The server checks it: the client sends the camera's place, and the server holds it to the same rules, so a
  changed client gains nothing. Only what the server already sends within the player's range is heard; nothing new
  is sent for the camera.

### 7.3 Moving it

`=` raises the camera (Cody's pick, 2026-12-05; `-` and `=` were bound to nothing, and neither is a screen
reader's key or the scope's numpad). While it is up, the movement keys move it, W A S D and the arrows alike as they
move the body, a tap a step of a metre, held a glide; Page Up and Page Down raise and lower it; the turn keys turn it, so its ears face where you look. A soft
tick marks where the body is, from the camera, so the way back is always heard. The key again, or Escape, brings it
home: `=` again, `-` or Escape. Stepping round it, "camera at 12 metres, inside the shoe store's window" says where it is.

### 7.4 Finding a cliff

Three ways, from cheapest to richest; recommended all three:
- An edge warning from the body itself, no camera: walking toward a drop deeper than a step (more than 0.5
  metres within a metre ahead), the client says "edge ahead, 6 metre drop" once and plays a soft scrape of the
  ground's own material at the edge's place. The movement code already knows the ground's height under every step
  (`--walk` drives it); this asks it a metre ahead.
- The camera over the edge: moved out past an edge, the camera says the ground's height below it as it moves
  ("ground 6 metres down", "water below"), and a low tone falls as the ground falls away under it.
- A stone thrown: pick one up (or any thing in hand) and throw it over; it falls by the physics, strikes what is
  below with its own impact sound (docs/PHYSICS_BOUNDARY.md 18.12), and the time to the strike and its sound tell
  the depth and what is down there, water or rock. This is how a person in the dark finds out.

### 7.5 What it needs

The listener pose apart from the body pose in the client; the server's check of the camera; P's sight ray passing
glass; the ground-height query ahead for the edge warning; throwing (carried things exist, a throw does not).
None of it needs a new sound. It comes after the physics steps (it uses the acoustic scene step 10 completes) and
before the city's new places, which it helps to explore.

### 7.6 Edge warnings as built (2026-12-05)

The first way of 7.4 is in the client; the camera and the thrown stone wait. On foot, grounded and moving, the
client reads the same collision geometry the movement walks. It reads the ground at the body's look-ahead point,
one second of its own speed ahead and at least 1 metre, with the body's footprint, then follows the way there in
25 cm point samples: a flight's treads and a walkable slope fall only a little between samples, a cliff falls more.
The look-ahead point must be more than 0.5 metres below the feet, the movement's step is 40 cm and its walkable
slope 45 degrees (a rise of one over one), so half a metre is deeper than a kerb, a step or a stair tread. A wall,
parapet or closed door between the body and the drop means there is nothing to walk off, and is not an edge.

A drop is said once, even while the body walks along it; three metres of walking with no edge ahead clears it, about
two strides at the game's 4.5 m/s walk, so turning at a parapet does not say it twice. The words are "Edge ahead,
N metre drop" in the player's units; water is "Edge ahead, water below"; no ground within 50 metres is "Edge ahead,
a long drop". The depth is rounded to the nearest whole metre or foot over two, to a half under two. `/edges
on|off` switches it and is saved with the other navigation aids; it is on by default. There is no new sound.

The query is `GroundAhead` in the client's core, for this and for the camera's own ground readout later. On the
city's static geometry a footprint probe averaged 21 microseconds; the rule cost 0.025 ms a look on the level and
0.092 ms (95th percentile 0.133 ms) while a roof edge was in view, under the 0.2 ms frame budget. It runs on the
game loop with the movement, not on the audio thread or where sounds are placed.

### 7.7 The audio camera as built (2026-12-07)

Sections 7.1 to 7.3 and the camera half of 7.4 are in. `=` raises the camera at the body's eyes; `=` again, `-` or
Escape brings it home. While it is up the movement keys (W A S D and the arrows as one set) move it, a tap a metre and
a hold a glide of about 4 m/s; Page Up and Page Down raise and lower it by a metre; J L K O turn it with the body's
own turn rate. The body's own input is cleared while it is up, so nothing walks off.

Placement is a second listener pose in `ClientAudioSystem`: the ears are at the camera, and the listener carries
`Away`, which sends the player's own footsteps, landings and one-off sounds through the paths a stranger's use, so they
are heard at the body from the camera, and stops the own breath voice. The camera has its own region name
(`CameraRegion`), so the body's region is not announced as the camera roams. There is no second engine and no new
sound; the body's tick is the Player-category beacon tone (`SYNTH/beacon_player`, the same a `/beacons` player ping
uses), played from the body's mouth height, heard from the camera when the camera goes up and each time it stops.

Rules (`CameraRules`, shared by client and server): at most 30 m from the body's eyes; a 0.2 m sphere swept on the
movement layer, so it stops at solids, closed doors, fences and glass; and the place must be seen from the eyes
through open air or glass (the sight ray skips glass but not walls). The server accepts `CameraPlace` (union tag 51,
`Up`, `At`, `Yaw`) with a 0.6 m slack for the difference of eye heights, clears the camera on a refusal, notes it in
the abuse log, and rate limits it (capacity 40, 20 a second). It sends nothing new; Scan on the server starts from
the camera when it is up. The wire hash moves (on main, after energy, from b877c78a515d to 4ddc06f21422), so the server and the Windows client
deploy together.

From the camera: P, Shift+P, comma, period, the narration and C. P sees through glass ("through the window: ..."). It
says where it is a fifth of a second after it stops ("camera at 12 metres, inside the shoe store's window"), and over
an edge the ground below (`GroundAhead`, "ground 6 metres down", "water below"), in the player's units.

Home with a cue: health lost (the hit cue), the body displaced more than 0.4 m (someone taking hold, a shove), a
vehicle within 14 m closing faster than 3 m/s and heading within 2.2 m of the body (the edge cue). Someone coming
within 1.8 m is said once from the camera, "someone beside you". Riding, a scope, death, a map change or leaving the
game bring it home too. A server event for "taking hold" is not separate: the displacement and the health cover it.

Not built: the falling low tone over an edge and the scrape at the edge. The thrown stone is 7.8.

Cost on the city (`AudioCameraCityTests`, a glide with the guards asked every frame): 0.010 ms a frame on average,
0.017 ms for the ground words at a stop. It runs on the game loop, not where sounds are placed.

### 7.8 The thrown stone as built (2026-12-07)

The throw was already in (physics stage 4 step 7): what you hold leaves the hand along where you look, pitch
included, at the speed a person throws its mass (`DroppedThings.ThrowSpeed`, Cross 2004) plus your own pace, as a
body in the server's body world, and each contact is heard from its own materials and speed. What 7.4 needed
besides: Shift+Q throws (Q drops, as before), and a stone to throw, `stone`, 0.3 kg of rock, about 8 by 6 by 5 cm,
which leaves the hand at 14 m/s. `/give stone` makes one; stones lying about to pick up come with the nature
finds (decision 5). A stone let go six metres above a floor is first heard when gravity gets it there, to a tick
of the body world (1/30 s): the depth read back as g t² / 2 is within two ticks' worth (DroppedThingsTests). There
is no new sound.

Water is not yet water to a thrown thing. Open water is a ground surface of the Water material, which people stand
on (there is no wading or swimming yet), so a stone meets it as a hard floor, knocks as one and bounces. A stone
into water must go under with a splash and sink; that waits for water you are in (section 2), and is filed in
docs/BACKLOG.md under Water.

## 8. Then the roles

Held until sections 2 to 7 are done: the living world's stages 3 (second half: complying, fighting back, pulling
a driver out, stamina, dishonest drives), 4 (speech by intent: recorded lines for interaction and generic
reactions, the AI characters for talk about places), 5 (ownership, money moving, a shop with a keeper), 6 (police)
and 7 (missions and scenes); jobs (mechanic, chef, hunter, driver, delivery, recycling, criminal); experience and
badges.

## 9. Decisions for Cody

1. Taking from several (4.2): a list of what is in reach when there is more than one, and a chosen thing taken
   directly. Recommended: yes. Approved by Cody 2026-12-05.
2. Shelves as stock lists rather than one body per thing. Recommended: yes. Approved by Cody 2026-12-05.
3. The cart (4.3): G into the cart while you hold it; G at the cart to take out. Recommended: yes. Approved by Cody
   2026-12-05.
4. Energy beside health, low energy shortening the sprint; nobody dies of hunger. Recommended: yes, no death.
   Approved by Cody 2026-12-05.
5. Found in nature as its own kind in the Shift+comma ring. Recommended: yes. Approved by Cody 2026-12-05.
6. City hall and the other places built into today's city, grown outward. Recommended: yes; the 10 km city later.
   Approved by Cody 2026-12-05.
7. The forest joined to the city in one world, not a map reached by `/join`. Recommended: joined. Approved by Cody
   2026-12-05.
8. Animal calls recorded as single calls, as the birds; footsteps by a law, measured first. Recommended: yes.
   Approved by Cody 2026-12-05.
9. The audio camera's limits (7.2): it stops at solids and glass, reaches 30 metres within the body's sight, and
   snaps back when the body is touched; the server checks it. Recommended: yes. Approved by Cody 2026-12-05.
10. The audio camera's key (7.3). Cody 2026-12-05: `=` out and home, `-` home too; W A S D and the arrows move it.
11. Edge warnings on by default, with a command to switch them off (7.4). Recommended: yes. Approved by Cody
    2026-12-05, with the camera over the edge and the thrown stone.

## 10. Filed elsewhere, gathered here

Not repeated above; the source says more.
- docs/BACKLOG.md: elevators; crowd murmur from recorded chatter and crowd reactions; a phone model; fridges,
  extractor fans, HVAC and a power grid with outages (building services); explosions; the sword and melee; flying
  a helicopter; experience and badges; held things that rattle; the footstep bank's labels to check; a map's own
  sound pack; walking inside a moving bus; getting into traffic cars.
- docs/LIVING_WORLD.md section 10: robbing, pickpocketing, safes and locks by ear, jobs, recycling litter, a bar,
  a diner, a market square, a pawn shop, dogs that bark at strangers, reputation.
- docs/NEXT_CITY_10KM.md: schools, a hospital, a fire station, a subway, a helipad, an airport, street lights,
  phone towers, hydrants, bins, manhole covers; maps joined in one coordinate space for phone coverage; building a
  map in the game.
- docs/PLAN_2026-10-05.md section 4: banks, shops and selling, mail and a post office, NPC days.
- docs/CODY_ASKS_2026-10-08.md section 6: enemies and Dinosaur World, with the footstep and call laws for big
  animals and an enemy scan.
- docs/SOUND_INVENTORY.md "Not built yet": clothing and gear rustle, water you touch.
- docs/RUNNING_WATER.md 15.9: crowds as seat blocks, far traffic along the roads.
- docs/GAS_HOB.md and docs/BACKLOG.md "The gas hob, the rest": a hob in the city's flats, an oven and a grill.
