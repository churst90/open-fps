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
7. Then the roles
8. Decisions for Cody
9. Filed elsewhere, gathered here

## 1. The order

Cody, 2026-12-05: "the goal right now is getting the core features of the game engine done before specific
gameplay." So:

1. The rest of the physics: steps 9, 10 and 11 (docs/PHYSICS_BOUNDARY.md section 18.2).
2. The environment: weather, leaves and loose things, the moving air (physics stage 5), water.
3. Things: an item catalogue as data, taking a thing from among several, carrying things in a cart, food and
   cooking, energy and health, money as a ledger with cash as things. No checkout and no transactions yet.
4. The city as the test bed: city hall as the default spawn, a grocery store, a bank, a library, a park with a
   fountain and a pond, and the machines they need (a clock, an ATM, a vending machine, phones, an elevator).
5. A forest joined to the city: trees, brush, animals with their own footsteps and calls, and things to find.
6. Then the roles: the living world's stages 3 (second half) to 7, jobs, missions. Held until 1 to 5 are done.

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

### 4.5 Money

A ledger on the server in which every payment is two entries, so a bug never makes or loses money; a wallet per
player; prices on things; cash as things (coins, notes, gold). Accounts, the ATM and checkout come with the roles
(docs/PLAN_2026-10-05.md section 4).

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

## 7. Then the roles

Held until sections 2 to 6 are done: the living world's stages 3 (second half: complying, fighting back, pulling
a driver out, stamina, dishonest drives), 4 (speech by intent: recorded lines for interaction and generic
reactions, the AI characters for talk about places), 5 (ownership, money moving, a shop with a keeper), 6 (police)
and 7 (missions and scenes); jobs (mechanic, chef, hunter, driver, delivery, recycling, criminal); experience and
badges.

## 8. Decisions for Cody

1. Taking from several (4.2): a list of what is in reach when there is more than one, and a chosen thing taken
   directly. Recommended: yes.
2. Shelves as stock lists rather than one body per thing. Recommended: yes.
3. The cart (4.3): G into the cart while you hold it; G at the cart to take out. Recommended: yes.
4. Energy beside health, low energy shortening the sprint; nobody dies of hunger. Recommended: yes, no death.
5. Found in nature as its own kind in the Shift+comma ring. Recommended: yes.
6. City hall and the other places built into today's city, grown outward. Recommended: yes; the 10 km city later.
7. The forest joined to the city in one world, not a map reached by `/join`. Recommended: joined.
8. Animal calls recorded as single calls, as the birds; footsteps by a law, measured first. Recommended: yes.

## 9. Filed elsewhere, gathered here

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
