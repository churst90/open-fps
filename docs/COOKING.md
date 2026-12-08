# Cooking

Cooking on the gas hob (docs/OPEN_WORLD.md 4.4): a pan on a burner heats by the burner's real output, its water
boils and boils away, and the food in it cooks from its heat and time, or burns. One law for every pan and every
food (`OpenFPS.Environment.Cooking`); the server runs it and says what happens. Stage 1, built 2026-12-07, is the
heat and the words. The sound of it (the sizzle, the boil, a lid rattling) is stage 2.

## 1. The pan

A pan is a body that holds heat (`PanBody`): its base's diameter (the prefab's `ItemSize.X`), its inside depth,
its mass (`ItemWeight`), its material's specific heat from the materials table, and its outside's emissivity. What
it holds to the brim is its base's area times its depth. A prefab is cookware through its `Cookware` block:

| Prefab | Base | Depth | Emissivity | Holds |
|---|---|---|---|---|
| frying_pan | 24 cm | 4.5 cm | 0.8 (coated) | 2.0 L |
| saucepan | 18 cm | 9 cm | 0.3 | 2.3 L |
| stock_pot | 24 cm | 16 cm | 0.3 | 7.2 L |
| kettle | its size | 4.5 cm | 0.3 | |
| pan_lid | a lid (`IsLid`) | | | |

The heat that reaches the pan is the burner's heat (`GasHobSpec.HeatWatts`: the hob's own flow at the knob's
setting) times 62.4 per cent, the average efficiency of gas hobs sold new in 2020 measured by EN 30-2-1, scaled by
how far the pan is below the 1000 °C gases under it (an estimate between the flame's 1900 and the 200 to 300 that
leaves round the rim). The pan loses heat by free convection from its base's top and its side and by radiation.
Water holds everything at 100 °C until it has boiled away; below the boil it evaporates from an open pan by the
Lewis analogy, and not under a lid.

## 2. The food

A food that must be cooked carries a `Cooking` block and `FoodNeedsCooking`. Fried and boiled food is a slab
heated from one face or a ball heated all round, and heat is conducted to its middle by its diffusivity. It is
cooked when its middle has reached its safe temperature. Rice and pasta are cooked by time at a simmer (95 °C
water or hotter), and soak up water as they do. A dry surface over 200 °C chars, black in two minutes at 250 °C (a
game figure); a food with no water under it is burnt when its char is complete.

| Food | Shape, size | Cooked at |
|---|---|---|
| chicken_breast | slab 25 mm | 74 °C in the middle, loses a quarter of its mass |
| minced_beef | slab 10 mm | 71 °C |
| eggs | ball 43 mm | 71 °C |
| potato | ball 68 mm | 85 °C |
| elderberries | ball 5 mm | 85 °C, heated through (an estimate: Penn State Extension says only that they must be cooked) |
| rice | grain | 18 minutes at a simmer, soaks up 1.75 kg per kg |
| pasta | grain | 10 minutes at a simmer, soaks up 1.4 kg per kg |

Raw or partly cooked food is refused by `/use` ("needs cooking first"), and so is burnt food. Raw rice is refused
like any other uncooked food.

## 3. In the game

- Every flat in the city has a gas hob a metre along the worktop from the kitchen sink (tools/gen_city.py).
- Put a pan down standing at a hob, and it goes on the free burner that suits it: the one whose crown is nearest a
  third of the pan's base, so the frying pan takes the large front left burner. Put a lid down there and it goes
  on the newest pan without one; put food down and it goes into the newest pan with room.
- E at a hob with a pan on it turns the knob under the pan set down last: off, high, medium, low, off. With no pan
  on it, E lights the next burner as before. `/heat [BURNER or PAN] off|low|medium|high` turns a named one. Beside
  a sink, E works whichever of the tap and the hob is nearer.
- E at a tap holding a pan or kettle fills it to three quarters of its room. The tap runs at its own flow,
  0.12 L/s, for as long as that takes, so everybody hears it, and is left as it was. `/fill [AMOUNT]` fills it
  by litres or quarts in your units, and `/empty` pours it out.
- Shift+I at a hob with pans on it reads what is on it: each pan, its burner and knob, its heat in your units, its
  water, its lid and its food as a cook would say it ("chicken breast, 52 °C in the middle").
- Anybody within 6 m is told when the water boils, when a pan boils dry, when a food starts to burn ("You can smell
  it"), and when it is cooked or burnt. A cooked or burnt food is renamed ("Cooked chicken breast").
- `/take chicken` takes it out of the pan, as G does.
- A pan taken off its burner stops heating and cools. A cooked food kept in your hands or on your back is still
  cooked after a logout, and a pan keeps its water.
- The server steps every pan once a second (`CookingSystem`, after energy).

## 4. Against what is known

CookingTests, on the city's four-burner hob (`GasHobSpec.FourBurnerNatural`):
- An empty coated frying pan on the large burner at full (2686 W) is at 326 °C at five minutes and settles at
  406 °C. The Environmental Working Group (2003) measured 383 °C in five minutes on a conventional stove, whose
  large burner is 3 to 4 kW against this hob's 2.7. On low it settles at 203 °C, on medium 310.
- 1.5 L comes to the boil in a saucepan in 5.8 minutes on the large burner and 11.1 on a middle one.
- 0.3 kg of boiling water boils dry on full in 7.4 minutes, and the pan then heats past 150 °C.
- Ten minutes off the heat from 80 °C, an open pan is at 67.9 °C with 984 g left and a lidded one at 75.8 °C
  with all of it.
- A 300 g chicken breast on medium is cooked in 11 minutes, its surface held at 100 °C by its own water, unburnt.
  On high it is burnt in 9.6 minutes.
- Rice, lidded, brought to the boil and turned down to low, is cooked 17.1 minutes after the boil. In 0.4 L on
  full and open, the pot is dry at 11.8 minutes and the rice burnt at 17.9.

PlayerPersistenceTests drives the hands: a pan put down at a hob goes on the front left burner, chicken goes into
it, medium cooks it, Shift+I reads it as cooked, `/take chicken` takes it out and it is eaten; rice simmered
through is still cooked after a logout.

## 5. Later

- Stage 2, the sound: the sizzle from the pan's heat and the water leaving the food, the boil from the pot, a lid
  rattling from the steam; cookware as physics (docs/BACKLOG.md "Building services").
- An oven and a grill (docs/GAS_HOB.md, docs/BACKLOG.md "The gas hob, the rest"), plates and utensils.
- The kitchen's own air temperature in place of one room temperature (20 °C).
- Pans and food on the shops' shelves (the catalogue's stocking) or in the kitchens; until then `/give frying_pan`
  and `/give chicken_breast` (Dev).
