# The trailer: a dry van for the tractor

Planned 2026-12-21 from `main` at `04388e167`, on branch `trailer-plan`. Documentation only: nothing in
this plan is built yet, and the profiles, wire and stored streams stay as they are until their stage.
Cody asked for a trailer on 2026-12-21 (docs/VEHICLE_FLEET.md, decision 5): a US dry van of 1985 to 1995,
articulated on the fifth wheel, with its own collider, its own physics, its own sound and its own
part of the wire, and its eight tyres moved from the tractor's count to its own.

The baseline is a 48-foot, 102-inch, 13-foot-6-inch, tandem-axle box van on the existing long-nosed
American tractor (`diesel_truck`). Before the 1982 STAA the common US van envelope was 45 ft by 96 in;
the act set the 48-ft floor and 102-in width on the National Network, and 53-ft vans arrived late in
the 1980s (about 1989, to confirm), reaching about 30 % of the fleet by 1994. The 1985-to-1995 baseline
is therefore 48 ft by 102 in, with 45-ft and 53-ft vans bounding it in time (section 1). The figures
below are a proposed period baseline, not a claim that every van sold from 1985 to 1995 had them. A
figure marked "to confirm" is an estimate or comes from a later sheet, and must not be presented as a
measured period fact. A source marked current is used only to show how a part is built today.

## 1. The trailer, in figures, each cited

All lengths are metres unless the source's inches, feet or pounds are named. The last column says whether
the number is measured on a period vehicle, a derived length, or still to confirm.

| Figure | Baseline | Basis and status |
|---|---|---|
| Length, rear of body to front | 48 ft = 14.6304 m | 1988 Lufkin TFV-1P ST listing; 1988 Trailmobile listing; 48 ft floor in 23 CFR 658.13(b)(1). Period measured. |
| Width | 102 in = 2.5908 m | 1988 Lufkin; 1988 Trailmobile; 102 in allowance in 23 CFR part 658 subpart B. Period measured. |
| Height, road to roof | 13 ft 6 in = 4.1148 m | 1988 Lufkin listing. Period measured. |
| Kingpin setback, nose to kingpin centre | 36 in = 0.9144 m | Current Roadlinx, Utility and Hale sheets; the 1988 listings do not print it. Standard period value, to confirm. |
| Kingpin to tandem centre, `L` | 37.67 ft = 11.481816 m | The 1988 Pines 48-ft test trailer in the Phase B report lists a 37.67 ft trailer wheelbase; read as kingpin to tandem centre, to confirm. Take as the period measured value. |
| Tandem spread | 49 in = 1.2446 m | Current Utility specification sheet. The FHWA 1998 model used 48 in (1.2192 m); period used both, so 49 in is the baseline and 48 in the alternative, to confirm. |
| Trailer tandem centre, body frame | 5.081016 m behind body centre | Derived: 11.481816 − 6.4008. Paired with the 49 in spread, axles at 4.458716 and 5.703316 m behind centre. |
| Rear overhang behind tandem centre | 2.234184 m | Derived: 7.3152 − 5.081016. |
| Fifth-wheel height | 47 in = 1.1938 m | Current Roadlinx and Hale sheets; 47 in was the common US tractor setting, to confirm as a period figure. |
| Deck height, road to floor top | 50 in = 1.27 m | Current Roadlinx sheet; the 1988 listings give no deck height. To confirm. |
| Underside of the box | about 42 in = 1.0668 m | Derived from the 50 in deck less frame depth, not a measured 1980s figure. To confirm. |
| Empty trailer mass | 6,030 kg (13,300 lb) | Typical 48-ft semitrailer in the Phase B report; a measured test estimate, not a federal rating. |
| Trailer GVWR, 1988 example | 65,000 lb = 29,484 kg | 1988 Lufkin listing. Crew and cargo are not the empty mass. |
| Laden combination mass | no factory laden mass found; test combinations 36,153 kg (79,705 lb) and 36,200 kg (79,807 lb) | Phase B report crash-test and finite-element combinations, both around the 36,287 kg (80,000 lb) federal cap. Behind the arithmetic 7,970 kg tractor the cap leaves 28,317 kg for trailer plus payload; the correct laden mass depends on Cody's payload, to confirm. |
| Axles | 2 tandem axles, 4 wheel positions, dual wheels, 8 tyres | Period listings (Spring suspension tandem in 1988); 1990 Stoughton test van in the Phase B report has 4 dual wheel positions on its bogie. |
| Tyre fitment | 295/75R22.5, 8 tyres | The tractor already uses it (OpenFPS.Physics/RunningGear.cs, Cascadia6x4); a 1984 Lufkin listing also gives 295/75R22.5, and a 1988 Lufkin listing gives 11R22.5. Both are period possibilities; 295/75R22.5 is the baseline, to confirm. |
| Trailer wheel track | about 71.5 in = 1.816 m | Estimated inside a 102 in body; no period sheet found. To confirm. |
| Suspension | sliding spring tandem | 1988 Lufkin and Trailmobile listings; the 1990 Stoughton test trailer had Airide air suspension. Spring is the baseline; air is the alternative. |
| Slider travel | 96 in = 2.4384 m, from 70 in behind the rear to 166 in forward | Current Utility sheet; period range to confirm. |
| Landing gear | two legs, fixed at about 102 in = 2.5908 m behind the kingpin | Hale sheets give 95, 102 and 107 in; current Roadlinx gives 105 in. No 1985-to-1995 sheet was read, so 102 in is the baseline, to confirm. The 1988 Lufkin listing's "single drop-leg jack" needs a photograph or a period sheet before being taken literally. |
| Floor | 1 1/4 in (31.75 mm) laminated oak, 10 in (254 mm) planks, long direction | Measured 1990 Stoughton box in the Phase B report. Oak floor also in 1988 Lufkin and Trailmobile listings. |
| Floor support | transverse steel I-beams, crossmembers at about 12 in (0.305 m) centres | Current Roadlinx sheet; the 1990 Stoughton floor was oak on lateral steel beams. Exact 1980s beam depth and spacing to confirm. |
| Side walls | riveted thin aluminium sheet on vertical galvanized hat-section posts, about 24 in (0.61 m) centres | Measured 1990 Stoughton construction in the Phase B report; Hale current sheet gives 24 in bow spacing. Period spacing to confirm. |
| Roof | thin aluminium sheet on transverse galvanized hat-section roof bows, adhesive-bonded to the upper rails | Measured 1990 Stoughton construction in the Phase B report; current Hale gives 0.040 in (1.016 mm) sheet and 24 in bow spacing. Period thickness and spacing to confirm. |
| Inner lining | about 1/4 in plywood | Measured 1990 Stoughton box in the Phase B report. |
| Rear doors | two outward-swinging doors | 1988 Lufkin listing gives two swinging rear doors; 1988 Trailmobile gives a roll-up. Swing is the baseline; roll-up is the alternative. |
| Door opening | not established for 1985 to 1995 | Current sheets give different roll-up and swing openings (Roadlinx about 94 by 104 in; XTRA about 98.5 by 110 in). The period opening is to confirm before a picture or body model locks it. |

Mass arithmetic, not a legal weighing:

- The current `diesel_truck` profile is 14,000 kg, and its own comment says that includes the trailer's
  share on the fifth wheel (OpenFPS.Sound/Vehicles.cs, `Truck`). Subtracting the 6,030 kg empty trailer
  leaves 7,970 kg (17,570 lb) as the arithmetic tractor tare. That is only arithmetic; the tractor's own
  mass is to confirm.
- The same comment records 4,042 kg (8,912 lb) on the steer axle, and calls the 28.9 % front share the
  share of the 14,000 kg combination. A solo 7,970 kg tractor with 4,042 kg on its steer axle is 50.7 %
  front, so moving the trailer mass to its own entity needs the solo front share and centre of gravity
  reworked, not just a lower total. The chassis comment calls the height 1.1 m "to confirm".
- At the federal 36,287 kg (80,000 lb) combination limit and a 7,970 kg tractor tare, the trailer plus
  cargo is capped at 36,287 − 7,970 = 28,317 kg. With the 6,030 kg empty trailer that leaves 22,287 kg
  of payload. A 1988 Lufkin trailer rated 65,000 lb GVWR (29,484 kg) is rated 1,167 kg above that
  cap-limited trailer plus cargo figure, so its GVWR cannot be filled behind this tractor without
  exceeding 80,000 lb; with a heavier tractor the trailer-side allowance is smaller still. The
  trailer's rating and the legal combination cap are different limits. The configured tractor's
  legal tractor, fuel, crew and cargo split is to confirm.
- The Phase B report also gives a crash test combination of 36,153 kg (79,705 lb), and its
  finite-element combination of 36,200 kg (79,807 lb), both at the federal cap. Use the report's empty
  6,030 kg and test masses as the anchors; do not assume a loaded trailer is 6,030 kg.

Geometry in the two frames, with `+Z` forward, `+X` right, `+Y` up and the origin on the road under the
body's centre:

- Tractor: 8.5 m long, 2.5 m wide, 2.85 m high; front axle at `z=+3.5`, tandem axles at `z=-2.352` and
  `z=-3.648`, tandem centre `z=-3.0`; its fifth-wheel kingpin point is `z=-2.627`, which is 0.373 m
  ahead of the tandem centre; `FrontWeightShare=0.289` puts its computed `CentreOfGravityZ` at
  `-1.1215`, with `MassKg=14000`, `DragArea=5.5` (OpenFPS.Sound/Vehicles.cs `Truck`;
  OpenFPS.Physics/RunningGear.cs `Cascadia6x4`). Body length and the front share are seat-of-pants
  candidates until the split mass above is settled.
- Trailer body: 14.6304 m long, 2.5908 m wide, 4.1148 m high; origin at body centre and the road;
  nose `z=+7.3152`, rear `z=-7.3152`; kingpin `z=+6.4008`; tandem centre `z=-5.081016`; tandem axles
  `z=-4.458716` and `z=-5.703316` for a 49 in spread. Landing gear at 102 in (2.5908 m) behind the
  kingpin is `z=+3.81` in the body frame. On an empty trailer, use 6,030 kg; on a loaded trailer,
  use the chosen load and set the mass and the tractor's front share together.
- Coupled straight, trailer body centre is `z=-9.0278` from the tractor origin: nose `-1.7126`, rear
  `-16.343`. Tractor front is `+4.25` and tractor rear `-4.25`, so the combination is 20.593 m long
  (67.56 ft) from bumper to trailer rear, the trailer's nose overlaps the tractor frame from `-1.7126`
  back to `-4.25`, and the trailer extends 12.093 m behind the tractor's rear. Do not set a symmetric
  half-length of 20.593 m on either origin: the two ends are 4.25 m ahead and 16.343 m behind the
  tractor origin when hitched, and 4.25 m each when bobtail.

Sources, with what each is used for and how far it was checked:

- [1988 Lufkin TFV-1P ST, BigIron auction listing](https://www.bigiron.com/Lots/1988-lufkin-tfv-1p-st-48-t-a-enclosed-dry-van-trailer):
  48 by 102 by 13 ft 6 in, 65,000 lb GVWR, two swinging rear doors, sliding spring tandem, single
  drop-leg jack, 11R22.5, aluminium sides, wood floor. Period listing, not a factory sheet.
- [1988 Trailmobile 48-ft dry van, TrailerSource](https://www.trailersource.net/for-sale/1988-trailmobile-48-ft-dry-van-trailer-roll-up-door-spring-sliding-axle-11954458):
  48 ft by 102 in, roll-up and side doors, spring sliding tandem, aluminium roof, hardwood floor,
  plywood lining. Period listing; the roll-up door is the alternative to the Lufkin's swing doors.
- [1984 Lufkin 53-ft dry van, Purplewave](https://www.purplewave.com/auction/260528/item/EF1071/1984-Lufkin-Trailers-Dry_Van_Trailer-Georgia):
  53 ft, 65,000 lb GVWR, 295/75R22.5, tandem spring, wood deck, door/ramp 111 by 98 in. Seen in a search
  summary only (the page did not return readable text); use only as a lead to confirm.
- [FHWA Truck Size and Weight Study, volume 2 chapter 3](https://www.fhwa.dot.gov/reports/tswstudy/vol2-chapter3.pdf):
  45-ft trailers from 1970, 48 ft the 1980s standard, 53 ft about 30 % of the fleet by 1994. Historical
  context, not a 1985-to-1995 build sheet.
- [23 CFR 658.13, eCFR](https://www.ecfr.gov/current/title-23/chapter-I/subchapter-G/part-658/section-658.13):
  48-ft semitrailer minimum on the National Network and the STAA length provisions; 23 CFR part 658
  subpart B also carries the 102 in width and 80,000 lb combination limit. Current regulation; confirm
  the exact subsection wording before quoting a subsection number.
- [FHWA-RD-97-123, Influence of a Trailer's Axle Arrangement and Loads on the Stability and Control of
  a Tractor/Semitrailer, September 1998](https://rosap.ntl.bts.gov/view/dot/43762/dot_43762_DS1.pdf):
  the reference 5/6-axle tractor/semitrailer uses a 14.6 m (48 ft) van, a fifth-wheel lead 373 mm
  (14.7 in) ahead of the drive tandem centre and a 48 in tandem spread. The report models low-speed
  off-tracking on that geometry.
- [Phase B report, Finite Element Analysis Crash Model of Tractor-Trailers (Phase B), Plaxico, Miele,
  Kennedy, Simunovic and Zisi, August 2009](https://rosap.ntl.bts.gov/view/dot/16961): the 1990
  Stoughton 14.6 m (48 ft), dual-tyre, tandem-axle test van with its sliding Airide bogie, four main
  crossmembers, suspension pivot arms, airbags and shocks; the 1988 Pines 48-ft trailer in the crash
  test; the oak floor on lateral steel I-beams, the galvanized hat-section posts and roof bows, the
  thin aluminium roof bonded to the top rails, the 1/4 in plywood lining; the typical 6,030 kg empty
  trailer and the test/FE combination masses. The report's test trailer is a 1990 Stoughton, within
  the period in its construction, but a 1985-to-1989 van may differ.
- Current specification sheets, used only for how a part is made or a range now:
  [Roadlinx 48-ft dry van](https://roadlinx.com/equipment/dry-van/48-lv-air-ride-roll-door),
  [Utility dry vans](https://www.utilitytrailer.com/dry-vans/specifications),
  [Hale trailer sheets](https://trailerimages.haletrailer.com/inv/docs/series/027259-027260-1.pdf)
  and [Hale second sheet](https://trailerimages.haletrailer.com/inv/docs/series/029484-029492-1.pdf),
  and the [XTRA 48-ft plate van sheet](https://cdn.xtralease.com/siteresources/docs/default-source/trailer-types/dry-van/plate_48_sr_roll_pintle.pdf?sfvrsn=e23554cb_10).
  The exact opening sizes, landing-gear setting and fifth-wheel height from these sheets are not period
  measurements.

What the sources do not settle is listed in section 7 for Cody: the exact rear-door type and opening,
the landing-gear and slider settings, the fifth-wheel height, the roof-bow spacing, the 53-ft start
date, the period air-brake layout, and the trailer's empty mass beyond the one report typical. The
unverified identifiers ISO 1726:1989 and NHTSA 811467 should not be quoted as facts until their text is
read; the Phase B report is the source actually read here.

## 2. How it moves

Today the tractor has two different motion paths and the trailer should use one law in both. Traffic in
`VehicleSystem` is kinematic: `DemoVehicle` carries `Speed`, `Heading`, `Lap`, a `RaceLine` and optional
route lanes; it turns round a track or lane and at a shuttle's end it stops, then rotates 180 degrees
in place over `TurnSeconds=2.5` (OpenFPS.Server/Systems/VehicleSystem.cs:402 and 731-773). A driven car
is a physics body: `DrivingSystem.Step` builds `VehicleStep.Input` from the `DriveComponent` and the
world, calls `VehicleStep.Step`, and writes back speed, heading, pose, `Velocity` and wheel states
(OpenFPS.Server/Systems/DrivingSystem.cs:176-299; OpenFPS.Physics/VehicleStep.cs:136-356). The trailer
must not have a third law.

The standard no-slip trailer law is one scalar heading. Let the tractor pose be position `P`, heading
`theta`, yaw rate `r = theta_dot`, and let the kingpin be `K = P + z_K f(theta)` with
`f(theta)=(sin theta,0,cos theta)`, `right(theta)=(cos theta,0,-sin theta)` and `z_K=-2.627`. Let the
trailer heading be `phi` and the kingpin-to-trailer-tandem length be `L=11.481816`. The trailer tandem
is `Q = K - L f(phi)`. No lateral slip at the trailer tandem gives
`K_dot · right(phi) = L * phi_dot`, so `phi_dot = (K_dot · right(phi)) / L`.

With `K_dot = v_K` read from the tractor's actual kingpin motion, this is the law to implement. When the
tractor's forward speed `u` is read at its drive-tandem centre, the same equation is
`phi_dot = (u * sin(theta - phi) + a * r * cos(theta - phi)) / L`, with `a = 0.373 m`.

The 0.373 m lead and the 48 in reference spread are the FHWA-RD-97-123 reference geometry; the equation
itself is the no-slip constraint above, not a fitted law. If the tractor's speed is read at its body
origin, use `K_dot = P_dot + z_K * r * right(theta)` including the sideways velocity `Vy` if the wheel
model gives one; a body-origin speed is not the drive-tandem speed.

Implementation, in stages 1 and 2 (geometry and follower first, then mass and the attached entity):

- Add `TrailerGeometry` in `OpenFPS.Physics`: the dimensions above, kingpin/tandem/axle offsets, body
  extents, mass, drag area (to measure), axle/tyre layout and no reference to Sound, Models, Server,
  Common or Audio. Add `TrailerFollower` in the same assembly: scalar state `{ float Heading; bool
  Jackknifed; }`, previous kingpin point, and a `Step(ref ..., tractorPose, tractorVelocity,
  tractorYawRate, dt)`. `Load`/spawn starts it aligned behind the tractor (`phi=theta`), and a teleport
  or reseat resets it aligned at the new pose; it never remembers an old pose across a map load.
- Advance `phi` from the actual kingpin path over the tick, with a fixed-order midpoint integration
  and a fixed number of substeps chosen in code. The substepping may not depend on wall time, thread
  count, CPU count or frame hitch. Tests compare the 1/30 s result with a smaller analytic/reference
  step. Use the same routine in `VehicleSystem` for traffic and `DrivingSystem` for driven cars; a
  vehicle with no trailer does not call it. The state is per tractor/trailer pair in the server's own
  map state, not in a static; `TrailerFollower` takes no lock and does no parallel reduction.
- Trailer pose and velocity from the follower: trailer body centre `C = K - 6.4008 f(phi)` (6.4008 =
  `L - 5.081016`), and `C_dot = K_dot - 6.4008 * phi_dot * right(phi)`. The four trailer wheel positions spin at
  the trailer tandem's forward speed `K_dot · f(phi) / unloaded radius`; fixed wheels, no swivel, no
  tyre lateral force in the first follower. Write them as `WheelState`s of the trailer entity so the
  client can draw spin and the sound can use surface, water and load. The trailer's load per wheel
  position is the baseline mass split across four positions, with the loaded case set when Cody chooses
  it; do not claim an axle-load distribution the chassis model has not worked out.
- Driven combination mass and drag: either the trailer adds its mass to `VehicleStep` or the existing
  `diesel_truck` 14,000 kg stays the combination's mass and the trailer contributes nothing again; the
  two must not be mixed. The first is recommended, with the tractor profile corrected to its own mass
  and front share (section 1), adding trailer mass and drag area to total mass/rolling/braking and
  scaling tractive acceleration by total mass. `VehicleStep` already uses total mass in its
  longitudinal, rolling and braking terms (OpenFPS.Physics/VehicleStep.cs:142-165); pass
  `TrailerMassKg` and `TrailerDragArea` in `VehicleStep.Input`, defaulting to zero, and keep the
  arithmetic as floats. Do not just add 6,030 kg to the existing 14,000 kg. The present `DragArea=5.5`
  has no evidence whether it is tractor alone or combination; measure it before adding the box's
  frontal area of 2.5908 by 4.1148 m. Trailer service brakes are part of the combination's capacity,
  so `Brakes.Capacity` need not be multiplied by the extra tyres; if a test removes trailer brakes, do
  not credit them.
- Traffic speed, acceleration and braking numbers come from the map's `VehicleData`; adding a trailer
  does not turn a traffic truck into a tyre-force model. The follower still puts the trailer where the
  no-slip law says, so the traffic's curves produce the right cut-in and offtracking. The driven truck's
  `VehicleStep` supplies speed and yaw; the trailer's pose is then followed. In both cases the tractor's
  tractor-only collider remains 8.5 m long, the trailer has its own box, and the tractor's own
  obstruction test must ignore its attached trailer. `VehicleStep.Blocked` skips `Input.Self` and
  `Input.Aboard` (OpenFPS.Physics/VehicleStep.cs:390-405); add the attached trailer id to the
  `aboard` list in `DrivingSystem.Step`, next to `CompositeService.MembersOf`/`OccupantsOf`, or the
  overlapping tractor and trailer boxes stop the truck dead at spawn. The trailer is not a composite
  part for every seam; this is its one obstruction exception.

Reverse, limits and instability:

- For straight reverse, take `phi = theta + epsilon` with `a=0`; then
  `epsilon_dot = -(u/L) sin(epsilon) ≈ -(u/L) epsilon`. With `u<0`, a small articulation grows at
  rate `|u|/L` (about 11.48 m divided by reverse speed: roughly 1.4 s per e-fold at 8 m/s, 2.3 s at
  5 m/s). A no-slip trailer cannot be steered stably in reverse without a controller; the follower
  alone will jackknife. Do not write an automatic reverse controller silently into the first stage.
- Set an articulation limit of ±90 degrees from straight. On a forward turn the steady law loses its
  positive axle radius below `R_min = sqrt(L^2 - a^2) = 11.4758 m`; at that radius the trailer tandem
  has zero radius and the articulation is about 88.1 degrees. Reverse reaches the limit much sooner.
  When the limit is reached, clamp the articulation, set `Jackknifed`, retain the last legal pose, and
  stop further articulation; do not snap the trailer to a new pose. Whether the driver's truck refuses
  reverse with a trailer, or permits it up to that clamp, is Cody's decision in section 7.
- The tractor's at-the-kerb and tunnel reversals need special handling. In-place rotation is not
  driving: rotating the 2.627 m kingpin offset around a stationary tractor origin drags the kingpin
  sideways while `VehicleStep` speed is zero, so the no-slip follower would swing the trailer around
  or jackknife it in 2.5 s. That is not a legal tractor-trailer turn. The city tunnel truck does not
  back up at its ends: it shuttles on x=3 between z=380 and z=-292, stops, and turns 180 degrees in
  place (`VehicleSystem.cs:731-773`; the route is in `tools/gen_city.py:2197-2198`). Do not attach a
  trailer to that route as it is. Keep that truck bobtail, or route a combination only on a closed
  loop, or make Cody's explicit drop before the end. A 20.593 m combination cannot pivot inside that
  tunnel and its 180-degree turn cannot be faked by sliding the trailer across the road.

Low-speed offtracking, from the same geometry (`R` is the radius of the tractor drive-tandem centre's
path; `R_Q` is the trailer tandem centre's radius; articulation is `|atan(a/R) - atan(L/R_Q)|`):

| Tractor tandem path `R` | Trailer tandem `R_Q = sqrt(R^2 + a^2 - L^2)` | Offtracking `R - R_Q` | Articulation |
|---|---|---|---|
| 12.0 m | 3.508 m | 8.492 m | 71.2 degrees |
| 15.0 m | 9.660 m | 5.340 m | 48.5 degrees |
| 20.0 m | 16.380 m | 3.620 m | 34.0 degrees |
| 25.0 m | 22.211 m | 2.789 m | 26.5 degrees |

The minimum steady forward radius is `11.4758 m`; a turn tighter than that cannot be held at low
speed by this trailer without the tandem losing its no-slip radius. A 48-ft van needs generous corners:
at 15 m tandem radius it cuts 5.34 m inside the tractor, and at 20 m it cuts 3.62 m. These are
kinematic, steady, low-speed figures, not a high-speed handling prediction.

Replays and determinism:

- Add a driven trailer case to `OpenFPS.AudioLab/Spikes/PhysicsReplays.Vehicles.cs`: an optional
  `TrailerPreset` on `DriveScript`, a separate `TrailerDrives` set and its own stored
  `PhysicsBoundary/drives` file with a trailer section for pose and wheel states, compared by a new
  case in `DrivingReplayTests` and a new case in `PhysicsCrossMachineTests`. A separate file and
  parser path avoid changing the existing four drive tracks' header and rows. `PhysicsReplays.Drive`
  currently creates one `Drive` entity and one `OccupantComponent`; for the trailer case add the
  trailer entity and attach it before the run, clean both up in `finally`, and round trailer values
  explicitly. Compare the same run at `DOTNET_PROCESSOR_COUNT=4`; the follower does not depend on a
  thread count.
- `traffic.tsv.gz` changes only when the city actually gains its first trailer in stage 9; regenerate
  it intentionally with `OPENFPS_PHYSICS_WRITE=1` then, in that map-placement commit, and update
  `PhysicsCrossMachineTests` if its mover list changes. Do not bundle that regeneration with a stage
  where the city has no trailer. The train tracks and walks do not depend on the trailer and must not
  change; a changed `rail.tsv.gz` or `walks.tsv.gz` is a failure to fix, not a baseline to accept.
- A trailer's own wheels and body are dynamic wire state; the audio and physics replay tolerance must
  treat the additional values in the same fixed units (`load_daN`, radians, etc.) as the tractor's,
  and a trailer with no engine must never be read as an engine voice by a replay parser.

## 3. What the world sees

The trailer is its own entity, not a box glued into the tractor's collider and not a second half of
the `diesel_truck` preset.

- Add `TrailerComponent` in `OpenFPS.Common/Components.cs`: `{ string Preset = ""; int TowedById = -1; }`.
  `Preset` is a trailer profile key such as `dry_van_48`; `TowedById` is the tractor entity id in that
  world, or -1 when uncoupled. Append its field to `EntityDefinition` in
  `OpenFPS.Common/Messages.cs` after the existing append-only fields, and copy it in
  `OpenFPS.Server/Core/EntityDefinitionFactory.cs`. Components serialise by position; never insert a
  field before an existing one. A new component on an entity definition also moves the wire format by
  adding the definition's field, so `WorldWireBytesTests` expected hashes change deliberately.
- The trailer definition carries its own `Transform` (origin on the road under its body centre),
  `Velocity`, `ColliderComponent` box `(2.5908, 4.1148, 14.6304)` at its own pose, its own
  `EntityState.Wheels` (four positions, dual wheels), `SoundEmitterComponent` with
  `SoundId="trailer:dry_van_48"` and `IsSynth=true`, and `NameComponent`/`IdentityComponent` for a
  spoken name. It has no `DriveComponent`, no `VehicleComponent` seats, no engine and no `OccupantComponent`.
  The existing `VehicleSystem.cs:262-265` builds a vehicle's hull from its preset for the spatial grid
  and earshot; the trailer builds its own box from `TrailerGeometry` in the same spawn path
  (`VehicleSystem.cs:359-381`). Keep `EntityType.NPC` as vehicles already use; do not add a new
  `EntityType` enum value (the `WorldWireBytesTests` entity-type bytes are a fixed list). Its
  collider is solid for the world and for other bodies, while the attached tractor ignores it as
  above.
- `SoundId` uses a new prefix `trailer:`. Add `ModelSynth.Trailer` to `OpenFPS.Models/ModelKindTable.cs`,
  a table row with prefix `trailer`, `Body = ModelBody.Rolls`, a level resolver for the trailer profile
  and the same road-vehicle working distance as an engine. Do not put a trailer into
  `VehicleProfile.Presets`: its `VehicleProfile.VehicleFor`/`KnownVehiclePreset` path assumes an engine,
  horn, gearbox and cabin. Add `TrailerProfile.ByName(key)`/`ModelKindTable.TrailerPreset`/
  `KnownTrailerPreset` alongside the vehicle lookups, make `IsVehicle`/`BodyOf` return rolls for a
  trailer, and audit every caller that calls `KnownVehiclePreset` or `Vehicle` (for example
  `ModelKindTable.KnownVehiclePreset`, `AudioWorld`, `CabinWalls`, `VehicleShadow`, `VehicleShells`,
  `ClientGraphicsSystem`) so a trailer is not sent through the engine path and logged as an unknown
  vehicle every frame. `ModelKindTable.VehiclePreset("trailer:dry_van_48")` should return the trailer
  key only through the trailer-specific API, not through `MachineRegistry.VehicleFor`.
- Server ownership: `VehicleSystem` spawns the tractor, then, when the map's `VehicleData` carries a
  trailer or a later attach request says so, spawns a trailer entity at the coupled pose with
  `TowedById=tractor.Id`. It keeps one follower per attached pair and steps it after the tractor each
  tick, writing the trailer's transform/rotation/velocity/wheels. The client does not simulate a
  traffic trailer's pose; it receives the trailer entity's transform and wheel state like any other
  moving entity, and its `SoundEmitter` makes the trailer voice. For a player-driven tractor, the
  server remains authoritative; if local prediction needs a predicted trailer pose later, it uses the
  same `TrailerFollower` in Physics, never a client-only alternative law. One trailer per tractor is
  the first scope; a second attach is rejected with a log, not stacked.
- `VehicleData` in `OpenFPS.World/Repositories/MapRepository.cs` gets an optional `TrailerPreset` string
  property at the end of its existing serialised fields (null/empty means none). Every shipped map is
  generated: edit `tools/gen_city.py` and regenerate, never hand-edit `OpenFPS.Server/maps/city.json`
  or the places' maps. The generated city change belongs in stage 9, after a trailer can be seen and
  heard; no shipped map gets a trailer before then.
- Extents must become asymmetric before any combination appears in traffic. `DemoVehicle.LengthMetres`
  is currently used as half-length in every gap and stop calculation; setting it to 20.593 would make
  the truck's nose 10.3 m ahead of its origin and make it stop half a trailer too early. Add explicit
  front and rear extents (`FrontMetres=4.25`, `RearMetres=4.25` bobtail; with a 49-in trailer attached,
  `FrontMetres=4.25`, `RearMetres=16.343`; the combination's total is 20.593), derived from the tractor
  profile and the trailer geometry. Replace, with a test for a car, a bobtail, a combination and a
  mixed car/combination pair:
  - `OpenFPS.Server/Systems/VehicleSystem.Following.cs:47`: gap is `gap - lead.RearMetres - v.FrontMetres`.
  - `OpenFPS.Server/Systems/VehicleSystem.Routes.cs:74` and `:97`: same rear-of-lead/front-of-follower
    formula at junctions and on route legs.
  - `OpenFPS.Server/Systems/VehicleSystem.Junctions.cs:86`: line stop is `toLine - 1 - v.FrontMetres`;
    `:112` and `:114` use the follower's front extent, not half a symmetric length. `:44`, `:52` and
    `:77` are segment distances (`LengthMetres` there is an aggregate, not vehicle length); leave them.
  - `OpenFPS.Server/Systems/VehicleSystem.Crosswalks.cs:176`, `:209`, `:219` and `:252`;
    `OpenFPS.Agents/CrossingRules.cs:99` `Reach` and `:122` `Stand`: use `FrontMetres` for the vehicle's
    nose, never half the combination length. Preserve the existing `Reach(length, halfBand)` and
    `Stand(ahead, halfBand, length)` call shapes for a symmetric body by adding front-extent overloads,
    or rename the parameter and update every caller and test.
  - The trailer's own origin is at its body centre; gap and stop tests are anchored on the tractor
    origin plus `FrontMetres`/`RearMetres`, not on the trailer origin separately.
- Collision and streaming: the trailer collider enters the server's spatial grid and the client's
  moving set so it blocks players/other sources and is heard behind as a body. It does not become a
  force on the tractor in this plan; the tractor's `Blocked` ignores it while attached. A trailer
  striking a wall is a later physics step if Cody wants damage or a jackknife stop; the follower must
  not tunnel the trailer through a wall silently because `VehicleStep` only tests the tractor box. At
  minimum stage 2/3 tests must state this limitation and detect a trailer body overlapping a solid
  (log/test failure) so the absence is deliberate.
- The tunnel truck's in-place turn: reject an attached trailer at load/attach when its vehicle has
  no closed route and its shuttle turns in place (`VehicleSystem.State.Turning`), unless Cody has
  chosen an explicit decoupling rule. The checker belongs in `VehicleSystem.Spawn`/attach (not a
  per-map special case), and a test loads a trailer on a shuttle and sees the refusal. The city
  combination, when Cody enables it in stage 9, goes on a generated loop route where every steady
  turn radius is comfortably above 11.48 m; the tunnel truck stays bobtail until Cody chooses
  otherwise.

Wire and tests for the world stage:

- `OpenFPS.Common/OpenFPS.Common.csproj` hashes its own sources plus Geometry, Materials, Acoustics,
  Sound (except `Sound/Core`), Schema, Physics, Environment, Models and World. Adding
  `TrailerGeometry`/`TrailerFollower` in Physics or `TrailerProfile` in Sound/Models changes
  `WireContract.Hash` even before a trailer exists in a map. Adding `TrailerComponent`/definition field
  also changes the wire format. Therefore stage 1 and stage 2 both require the server and Windows
  client deployed together; a solo client with an old hash is refused, not partially compatible.
- Update `OpenFPS.Tests/WorldWireBytesTests.cs` expected `EntityDefinition` hash after appending the
  field; keep `ATileStreamsUpdateIsTheSameBytes` and `TheCitysRoadsMessageIsTheSameText` unchanged
  unless roads or tiles actually change. `VehicleData.TrailerPreset` is map data, not in the city roads
  message, so road bytes should not move for a trailer; if they do, stop and inspect the generator.
- Add tests for `TrailerComponent` copy in `EntityDefinitionFactory`, spawn/attach/detach, one-trailer
  limit, follower reset on teleport, trailer wheel state on the wire, the tractor's own obstruction
  ignoring its trailer, a solid trailer collider blocking a player/other source, and the asymmetric
  extent formulas in following/routes/junction/crosswalk. Name them per the behaviour in the test
  class; do not fold them into a generic vehicle test that only checks non-null.
- Adding files under OpenFPS.Physics, OpenFPS.Sound root, OpenFPS.Models or OpenFPS.World changes the
  wire hash source set; run the existing `LibraryBoundary`, `EnginePackages`, `PhysicsBoundary` and
  `WorldWireBytes` guards, and refresh any survey tables (`tools/sound_boundary` / package survey
  lists) that name the files, as the guards require. Do not edit maps by hand to silence a guard.

## 4. What is heard

A trailer is its own acoustic source and resonator, not a second engine. Its voice is a separate
`TrailerVoiceState : PhysicalVoiceState` in `OpenFPS.Audio/Fmod` (or the existing physical-voice home)
fed by a `TrailerProfile` in `OpenFPS.Sound`, with its own emitters and its own rendering budget. The
tractor keeps its engine voice; no trailer engine, exhaust, cooling fan, intake, gearbox or horn is
created.

- Complete the `TrailerProfile` started as a skeleton in stage 2 at `OpenFPS.Sound/TrailerProfile.cs`
  (a wire-hashed Sound source). It holds a `TrailerGeometry`, a `TyreProfile` (`TruckOnAsphalt`, same
  reference as the truck), `TyreCount=8`, two axles with dual wheels and the baseline `295/75R22.5`
  size, a body preset and a shell/material recipe. It has no `VehicleProfile` engine, gearbox, horn
  or cabin. It feeds the `ModelSynth.Trailer` row added in stage 2, which has `ModelBody.Rolls`,
  level/work-distance resolution from the profile, and a `trailer:dry_van_48` sound id.
  `ModelBody.Rolls` and `IsVehicle` remain true for scope/placement, but the type must dispatch to
  the trailer code path, not `VehicleProfile.ByName`.
- The tyre count is split, not duplicated. The current `diesel_truck` preset has `TyreCount=18`; change
  the tractor to `10` (the Cascadia 6x4 has two steer tyres and eight drive tyres in four dual
  positions) and give the trailer `TyreCount=8`. `EngineProcessor` derives rolling-tyre power from
  `TyreCount` (OpenFPS.Audio/Fmod/EngineProcessor.cs:802-804); with the same `TyreProfile.ReferenceDb`
  the tractor alone loses 20*log10(18/10) = 2.55 dB of tyre power, while the eight-trailer tyres are
  a separate emitter and sum back toward the old 18-tyre total when the trailer is within earshot.
  That is a model statement, not an approved level.
  Update `FanClutchAndRollingNoiseTests.cs:171` (expected 18 becomes 10 for the tractor) and measure
  the new combination by ear before changing `CityFleetVoiceTests` approved values. A bobtail city
  truck now genuinely has ten tyres and sounds lighter; if Cody wants today's approved bobtail cruise
  unchanged, keep a separate bobtail preset or leave the city truck unchanged until a trailer is
  attached. Do not pretend the trailer is present in the tractor's `TyreCount`.
- The trailer voice uses the existing tyre and body machinery, not a new engine model:
  - Reuse `VehicleSynth.Tyre`/`TyreVoice` and `TyreProfile.TruckOnAsphalt` for rolling noise, with
    eight tyres at four dual positions, each sharing its axle's speed and surface. The trailer's wire
    wheels supply surface and water, and its own `WheelState` spin gives tread phase. Use
    `WetTyres`/the existing water law for spray and wet rolling on each trailer tyre; read road water
    from the trailer's wheel positions when the server writes them. No engine, fan, exhaust or horn
    band is synthesized in this voice.
  - Reuse `WheelStrikes` for joints, slabs, kerbs and potholes under the trailer axles (the same
    deterministic joint/patch stream as the tractor, seeded for the trailer entity) and drive the
    body resonator from those wheel impulses. `LabLevers.SlabJoints` and the stored driving replay
    should let the trailer's four wheels strike independently of the tractor's. Two existing
    assumptions need a trailer branch: `AudioWorld.RoadStrikes` is called only when `engineKey` is set
    and its `WheelLayout(preset)` resolves a `VehicleProfile` through `MachineRegistry.VehicleFor`
    (OpenFPS.Audio/Core/AudioWorld.cs:2925-2944 and 3871). Add a trailer wheel layout from
    `TrailerGeometry` (four positions, tyre size, load and radius) and call `RoadStrikes` for a
    trailer's physical key too, or its slab and rail strikes will never be sent. The trailer's
    physical `SoundId`/`PhysicalKey` must still take the non-engine physical path in `AudioWorld`,
    not the `KnownVehiclePreset` engine path at `AudioWorld.cs:3679-3750`.
  - Add a `VehicleBody` trailer box preset in `OpenFPS.Sound/VehicleBody.cs` or a dedicated
    `TrailerBodySpec` type if the `VehicleBody` record needs cabin-specific fields. It needs the measured
    large flat sides (about 14.63 m long by 2.84 m above the floor), the 2.59 m wide thin roof, the
    oak floor, the rear doors and the open, undamped empty cavity: long free panel spans and low
    panel loss make the box boom and
    drum, unlike a car's small damped panels. Use the existing panel span/mass/damping law; do not
    copy `VehicleBody.Van` unchanged and do not put a passenger cabin in it (no `CabinLengthM` used by
    `CabinWalls`/`CarWindow`). Measure the empty box's modes by ear in AudioLab and record the
    accepted values; this is a resonator and shell, not a recording.
  - `VehicleBodyShell` gains a trailer recipe: a closed box from underside 1.0668 m to top 4.1148 m,
    width 2.5908 m, length 14.6304 m, with `Panel` walls and roof of thin aluminium, `Floor` underside
    Wood and no Glass. Its sources include the four trailer tyre ground contacts; the trailer's body
    drum point is inside the empty box and uses `VehicleShells.Outside` to leave toward the ear. The
    existing `VehicleBodyShell.For(VehicleProfile, MachineDefinition)` is engine-shaped; add a separate
    trailer builder and resolver (`ForTrailer`/`SpecOf(TrailerGeometry)`) and use the same
    `BodyShell.Build` and Material names. Do not require a `MachineDefinition` or
    `MachineRegistry.Shell(trailer)` that only knows vehicles.
- Voice registration and replay plumbing:
  - `VoiceBuilds.Makes` currently lists Siren, Bell, Horn, Machine, Aircraft and Contact
    (OpenFPS.Audio/Fmod/VoiceBuilds.cs:28-30); add `ModelSynth.Trailer` with a `MakeAlone` case that
    constructs the `TrailerVoiceState` from the trailer profile, sample rate and seed, and make sure
    `VoiceBuilds.Take` goes through the off-thread build. Rendering a fresh trailer voice is
    `PlacementThread.Heavy` and must not run from `ClientAudioSystem.Update` or `AudioWorld.Tick`
    under it. A new trailer voice is made ahead or before it is first audible; it initializes
    pressure to zero and warms up like every `PhysicalVoiceState` (the ring rules are the same as
    Machine/Aircraft).
  - `FmodAudioProvider`'s physical-model branch currently handles `PhysicalKey` via
    `ModelKindTable.KindOf` and a `switch` that returns null for unknown synths
    (OpenFPS.Audio/Fmod/FmodAudioProvider.cs:3591-3643). Add the trailer case there and register
    `trailer:<preset>` as `PhysicalKey` with `EngineKey=""`; `FmodAudioProvider` must not send it down
    the engine branch. `ModelKindTable` already has the prefix dispatch, and `AudioWorld`'s
    `VoiceKey`/`PhysicsEmitter` path must emit the trailer's `PhysicalKey` and `SoundId`. The trailer
    uses the existing `Wheels`, `WheelStrikes`, `EngineSpeed` (as road speed for the voice; do not add
    fields unless a measured need is proven) and `Velocity` emitter fields. `SpatialEmitter` is
    serialised positionally and `EmitterStreamReplayTests` logs fields in declaration order; adding a
    field there changes the stored emitter stream, so prefer reusing existing fields that mean road
    speed, wheel state, strikes and water.
  - `EngineProcessor`/`AudioWorld` currently assume any road-vehicle voice has an engine and calls
    `EngineProcessor.CreateDSP`, `AirSystemSpec.TractorTrailer` and `EngineVoiceState`. The new voice
    must be created by `MachineProcessor.CreateDSP`/its physical-voice path or a dedicated
    `TrailerProcessor` with the same buffering contract, never by `EngineProcessor`. Give the trailer
    emitter an `EngineRunning` equivalent only for its own render gate; do not give the tractor's
    `CoolingFan`, `Exhaust`, `Intake`, `EngineBay` or `Compartment` to it. A trailer with no engine
    must not consume engine voice budget or play a silent idle.
  - `VoiceBuilds`, `AudioWorld`, `ClientAudioSystem` and `FmodAudioProvider` all have per-emitter
    update loops that decide whether a source is near/audible and update its state. Ensure the new
    trailer ID is admitted as a vehicle voice for budget/range but recognized as `Trailer` for its
    processor. Add a `VoiceRegistry`/`EmitterStreamReplay` case so a trailer source is registered,
    stopped when it leaves earshot, and can be revived; no security/voice-id assumptions should change.
- Air brakes are currently one whole-vehicle voice: `AirSystemSpec.TractorTrailer` is declared in
  `OpenFPS.Sound/Pneumatics.cs:86-113` with a 120 L reservoir, cut-in 690 kPa, cut-out 827 kPa, and
  four ports: service_release (26 L, orifice 0.0105, valve 90 dB), tractor_release (11 L, 0.0085,
  88 dB), parking (40 L, 0.014, 96 dB), dryer_purge (2.2 L, 0.012, 99 dB). `EngineProcessor` owns it
  and `AirEvents` vents it from the tractor's speed/decel (`EngineProcessor.cs:1340-1413`). Split it
  by the part that owns the sound, not into two unrelated air systems:
  - By its name, 26 L volume and 12 m placement behind the nose, the `service_release` port is the
    trailer's service chambers; confirm its exact valve position by ear. Move that sound to the trailer
    voice at its tandem/service valve location. Keep the compressor (which is engine-driven on the tractor),
    `tractor_release`, `parking` and `dryer_purge` on the tractor. The trailer's own parking/spring
    brake dump should be at the trailer bogie if the loaded/empty choice uses spring chambers; if it
    shares the existing 40 L `parking` volume, do not double it. Preserve the exact volumes,
    orifices and valve clacks for the first split so the sum of the two voices matches today's
    approved air sound as closely as the spatial separation allows; changing those values is a later
    ear decision.
  - One pressure model, two output points: the compressor and reservoir state is the tractor's, and
    trailer brake releases are events derived deterministically from the same speed/braking state (the
    server can send state; the client's existing `AirEvents` logic is the model). Do not instantiate
    two independent reservoirs that drift and hiss twice. Implement the split either by keeping one
    `AirSystem` stepping on one render voice and passing a copy/event stream to the trailer voice, or
    by factoring the port outputs into per-port signals owned by their part; either way one port is
    rendered once and no shared mutable state is touched by two render threads. Prefer a pure,
    deterministic per-port event/state function in `OpenFPS.Sound/Core` so the trailer and tractor can
    each render their own port from the same state, and keep the first test comparing the combined
    power/time against the old single-vehicle render before ear tuning. The old `service_release`
    `AlongMetres=12` was measured back from the tractor's nose and must be replaced by the trailer's
    actual tandem-local position, not left as a combination-length guess.
  - The same air model on the tractor alone (bobtail) must not keep dumping 26 L of trailer service air
    from the tractor's location; after the split, a bobtail only has its tractor ports.
- Fifth-wheel slack and hitch clunk: the trailer is not fully rigid on the tractor. For the air/lash
  sound stage add a small deterministic lash model at the hitch (longitudinal about 10 mm and angular
  about 0.5 degrees are starting hypotheses, not approved values) with a deadband that is taken up on
  drive/brake/road-bump reversals and releases a short metallic clunk at the fifth wheel (tractor
  local `z=-2.627`, height about 1.19 m). This is a state in `TrailerFollower` or the server's
  combination state, not random audio; if lash changes the pose, all trailer replays and cross-machine
  tracks regenerate in the same commit and the physics change is stated. Start with the lash quiet
  and measured through the existing body/contact path; no hitch clunk is allowed to become a new
  engine sound. `docs/BACKLOG.md`'s trailer suspension/hitch joint work later replaces the simple
  take-up with the stage-6 Jolt rigid-body joint (docs/PHYSICS_BOUNDARY.md decision 14); this plan's
  follower is explicitly the interim usable model, not the final suspension or jackknife physics.
- Sound tests to add or update after the sound stages, all played through the real providers:
  - A trailer voice fingerprint (band levels and spectral peaks) with the tractor absent, and a
    combined tractor plus trailer fingerprint at a measured distance, approved by ear before
    `CityFleetVoiceTests` or a new `TrailerVoiceTests` locks it. Keep a bobtail fingerprint separately
    so the 18-to-10 tyre split is visible.
  - Tyre-count split: `FanClutchAndRollingNoiseTests` uses 10 for `diesel_truck`, a trailer profile
    reports 8, and the combination's free-field tyre power is compared with the old 18 at one
    reference point. `SoundCardsTests`/`SoundCards/ratchet.tsv` must classify the tractor and trailer
    explicitly; add trailer cards only where a card is meaningful (CNOSSOS/rwtuv class of the power
    unit, no engine card). `TyreAndTurboTests` stays a tractor-tyre test.
  - `EmitterStreamReplayTests`, `SpokenLinesReplayTests`, `VoiceIdBand`, `VoiceRegistry`, `VoiceStop`,
    `BinauralStages`, `ReverbBusPanning`, `ModelKindTable`, `MaterialName`, `OneConstantPerLaw`,
    `WorldWireBytes`, `EnvironmentWireBytes` and `RicochetTable` run every time; a trailer source must
    have a stable voice id/registry entry and be stoppable without leaking a voice. Update stored
    streams only when the sound of an existing source genuinely changes, and describe each voice
    changed in the commit message (the 18-to-10 tractor tyres, any trailer air port moved). The
    body/voice tests (`VehicleBodyShellTests`, `VehicleWheelsTests`, `PresetHalvesTests`,
    `VehicleBodyTests`) gain trailer cases; `BinauralStages`/`ReverbBusPanning` gain a trailer body
    at left/right bearings.
  - `AirPortPlacementTests` and `BusStopTests` must still pass: the bus's door/kneel/front placement
    and the truck's air system test currently use `diesel_truck`; a trailer split changes
    `diesel_truck`'s remaining ports, so update those expectations by ear and measure the trailer's
    port separately. Only call `PlaceAtFront` for the ports a body owns; the trailer has no door or
    cab chime.
- Where Cody should listen once the stages build the combination:
  - At `/tp 7.0 121.0 0.2` on the Main Street pavement (x east, y north, z floor height; checked with
    StandingSpots in `CartPlacesTests`, quoted at `docs/LISTEN_QUEUE.md:157` and used for Main Street
    traffic there), let a generated combination pass in stage 9. Before stage 4 the
    lorry is one engine wearing 18 tyres; after the split a bobtail is ten tyres, and a hitched
    trailer must be heard as ten tractor tyres and engine ahead followed by eight trailer tyres, a
    separate long empty-box boom and slab-joint drumming behind, its own low body shadow across the
    street, its brake release behind the cab and a short fifth-wheel clack when drive and brake
    reverse. The trailer must add no engine, fan, exhaust or horn voice.
  - At `/tp 0.0 -212.5 0.1`, the tunnel's north portal (checked in `ListeningSpotsTests`), the city
    tunnel truck should remain a bobtail: ten own tyres, no trailer box behind it, no trailer air
    and no trailer shadow through the tunnel. If Cody instead chooses a loop, check that route's
    same pass-by in the open rather than putting a combination on the shuttle.
  - In AudioLab, the standable ear used for the city pavement,
    `--walk-pair map=city ears=7.5,1.7,30` (checked standable in `docs/PHYSICS_BOUNDARY.md:4180`),
    auditions the trailer alone and the tractor plus trailer before stage 9. Compare the combined
    tyre power with the old 18-tyre truck at one point, the 2.55 dB fall of the 10-tyre bobtail, the
    empty-box resonance on slab joints, and the service-release port at the trailer tandem rather
    than the tractor nose. These are audition checks, not replacements for the game pass-by.

## 5. What is seen

The trailer gets its own generated picture body and wheels; this is the picture-only stage and
must not change physics, wire, sound or door fingerprints. The rear cargo doors are fixed exterior
panels in the first picture (closed swing doors, or the chosen roll-up), with no operable door state;
nothing in the door fingerprint changes unless Cody later asks for openable cargo doors, which would
be a separate step.

- Add `TrailerBody` in `OpenFPS.Graphics` (with its shape data in the same generated/data-driven
  style as `MeasuredBody`; a new file is fine, and it is not in the wire hash source list). It is a
  rectangular dry-van box rather than a lofted car:
  - Shell: 14.6304 m long, 2.5908 m wide, underside about 1.0668 m, roof 4.1148 m; thin aluminium side
    panels with vertical rivet/post rhythm at the measured/approved bow spacing (24 in baseline),
    top and bottom rails, aluminium roof with a shallow crown and visible roof-bow ribs or seams, front
    wall and corner posts, plywood-lined inner surfaces only where visible through the doors if
    doors are ever opened, oak deck edge showing at the rear.
  - Rear: two outward-swinging doors (baseline) as panel meshes with vertical lock rods, hinges,
    handles, rubber seals, door retainers and an underride guard/bumper; or the roll-up alternative
    with slats if chosen. Door frames and opening dimensions use the confirmed period figure; until
    then the profile values are explicitly marked to confirm. The doors are static parts.
  - Chassis and running gear: two longitudinal frame rails, floor crossmembers (visible from the side
    below the floor), sliding tandem bogie with spring hangers, leaf springs, axle tubes, differential
    housings if visible, shocks, mud flaps, four dual wheel positions (eight tyres) with rims, lug
    pattern and appropriate tyre sidewalls, landing gear with two legs, feet and a crank at 102 in
    baseline, and the fifth-wheel plate contact gap hidden where appropriate. No air-ride bags on the
    spring baseline; if air ride is chosen, draw the bags and links instead.
  - Lamps and trim: clearance/marker lamps front, side and rear, red rear tail/stop lenses and amber
    turn lenses as static lenses, white reverse lenses, reflectors and conspicuity strips only if a
    period source confirms them; licence plate recess and a generic plate, mud flaps, rear step, and
    the trailer electrical cable/gladhand bundle. No dynamic lamp state is added in the picture stage:
    static lenses are drawn, and wiring brake/turn lamp logic later would be a separate wire change
    if it illuminates rather than merely paints them. The 1988 Lufkin listing's white aluminium exterior
    is the baseline; a plain period livery without a maker's logo (no maker badge or name; keep the
    rules in docs/VEHICLE_FLEET.md section 8).
- `MeasuredBody`/`ClientGraphicsSystem` currently expect a `VehicleProfile`:
  - `ClientGraphicsSystem.BodyOf` / `Add` resolves `MachineRegistry.VehicleFor(preset)` and
    `MachineRegistry.Shell(preset)` and returns `BodyKind.Vehicle`; it has no trailer branch
    (OpenFPS.Client.Core/ClientGraphicsSystem.cs around 1921-2092). Add a trailer branch keyed by
    `EntityDefinition.Trailer` (not a new entity type), returning the trailer `MeshAsset`/materials
    through `BodyKind.Vehicle`, and a `TrailerBody.Has/Preset` check before the car fallback.
  - `VehicleWheels.Of(VehicleProfile)` produces wheel fits from `ChassisSpec.Axles` in the order the
    wire uses, with a fit per wheel position (`WheelsPerAxle` positions, each dual where
    `TyresPerWheel=2`), and `WheelsOf` takes a `VehicleProfile` plus `FitsOf(vehicle)`. Add
    `TrailerWheels.Of(TrailerGeometry)` returning the same `Fit` layout for two tandem axles, four
    positions, with dual-tyre rendering: either extend the wheel renderer to draw the two tyres of a
    dual pair side by side or give the trailer wheel generator two adjacent contact widths while
    keeping the wire's four wheel states. Do not double the wire wheel count: the wire has four
    positions, each dual. `TyreMarks`/`TyreMarks.Lay` must include the trailer's four fits and its
    wire wheel states so the picture marks match the trailer tyres, and its wheel spin uses the
    trailer's `EntityState.Wheels` angular speed.
  - `BodyFitOf` and `MeasuredBody` loft fitting are for imported/generated car bodies; the trailer
    uses its own integer dimensions and its own body, not a fit to a car chassis. Keep the trailer's
    body dimensions from `TrailerGeometry`/`TrailerProfile` (one source in Physics/Sound) so the
    picture cannot disagree with the collider or shell by a few centimetres.
  - `WorldPicture` draws `Wheel` (centre, radius, width, rim radius, spin, steer), shadows and body
    meshes identically once the trailer is added as a `Body`; trailer lamps that are not switched are
    part of the mesh/material, so no lamp state controller is added. Keep the picture vans' material
    names in `MaterialNameTests` (`Aluminum`, `Wood`, `Steel`, `Rubber`, `Glass` only if glazing is
    present; the trailer has no glass, so use opaque lamp lenses/reflectors). `WorldPicture` /
    `CarShadows` should cast trailer tyre and body shadows at the new size; test a trailer beside a
    car so the road shadow shows the longer box and the underbody gap (1.0668 m, not 0.2 m).
- Picture verification: stills from the lab (`--picture park=`, with the trailer in frame beside the
  tractor), a sighted description to Cody, and `RenderFingerprint`/`MaterialName` guards. The trailer
  body is new picture geometry, so the render baseline changes intentionally in this stage; the door
  fingerprint does not, because no opener/portal/door state is added. No new texture or model-file
  dependency is required; a generated mesh keeps the build self-contained.

## 6. Stages

Every stage leaves the game working: after each one the existing maps and saves load, the current
trucks are bobtail as before unless the stage's placement is accepted, and no half-made voice or
missing model is heard. Order is physics/wire first, then sound, then picture, with the first city
placement after those. Run the standard guards on every stage: `LibraryBoundary`, `EnginePackages`,
`PhysicsBoundary`, `RenderFingerprint`, `EmitterStreamReplay`, `SpokenLinesReplay`, `VoiceIdBand`,
`VoiceRegistry`, `VoiceStop`, `BinauralStages`, `ReverbBusPanning`, `ModelKindTable`, `MaterialName`,
`OneConstantPerLaw`, `MapScoped`, `WorldWireBytes`, `EnvironmentWireBytes` and `RicochetTable`, plus
the named physics replays `DrivingReplayTests`, `RailReplayTests`, `MovementReplayTests` and
`PhysicsCrossMachineTests`;
name replay classes individually in the filter. Run the physics replays with
`DOTNET_PROCESSOR_COUNT=4` as well, and through `tools/test-local.sh` for every filtered run. Builds
must stay at 0 warnings on server, GTK client, AudioLab, Tests and the Windows client with
`-p:EnableWindowsTargeting=true`; build only through `tools/build-local.sh`, and never run the whole
suite locally. The exact commands and test names are checked in each stage's commit; a test class that
changed since the last push is swept before a push.

1. Geometry and follower. Add `TrailerGeometry` and `TrailerFollower` to `OpenFPS.Physics`, the pure
   follower with fixed-order integration, articulation limit, reset/teleport and trailer pose/velocity
   outputs, plus unit tests for straight, steady circles, the four table radii, the 11.4758 m minimum,
   reverse divergence, the ±90 degree clamp, and determinism across ticks and CPU counts. No entity,
   wire field or sound yet. This stage changes the wire source hash (new Physics sources), so the
   server and Windows client travel together; no door fingerprint or stored stream changes. Guards:
   the standard set, especially `PhysicsBoundary` and the four replays unchanged.

   As built (2026-12-22): `OpenFPS.Physics/TrailerGeometry.cs` holds the 48 ft van's figures with their
   sources, including the tractor kingpin offset -2.627 m and lead 0.373 m. `OpenFPS.Physics/TrailerFollower.cs`
   holds the follower state (heading, jackknife flag, previous kingpin point), `Reset` aligned behind the
   tractor, and `Step` with eight fixed explicit-midpoint substeps per tick, the ±90 degree clamp, body
   centre and velocity, tandem centre, four wheel positions and spin rate. Its tests measured the steady
   circles at 12, 15, 20 and 25 m as trailer tandem radii 3.5087, 9.6598, 16.3804 and 22.2107 m,
   offtracking 8.4913, 5.3402, 3.6196 and 2.7893 m, and articulations 71.227, 48.501, 33.959 and 26.481
   degrees; the 11.475756 m minimum radius gave a trailer tandem radius of 0.0631 m (articulation 87.825
   degrees) after 36,000 ticks; straight reverse at 8 m/s grew at 0.696672 per second (e-fold 1.4354 s
   against L/8 = 1.4352 s) and reached the clamp at 7.6333 s with heading 1.570796 rad; and the 1/30 s
   city turn differed from the 1/3000 s reference by 3.705e-4 rad (0.0212 degrees), 2.37 mm in body
   centre and 0.0229 rad/s in wheel spin. The wire hash moved from 1e041280f40a to bbd007506de3; the
   door fingerprint did not move and no stored stream or render was regenerated.
2. Trailer entity, wire, driven hitch and collision exception. Add the component/definition field,
   entity factory copy, `ModelSynth.Trailer` and a minimal `TrailerProfile` skeleton (geometry, name,
   provisional level; no voice yet) in Sound, and the trailer spawn/attach helper owned by
   `VehicleSystem` for tests and AudioLab (the map field arrives in stage 3). Add trailer wheel state,
   velocity/transform stepping and the tractor's own-body obstruction exception; add a driven trailer
   replay with stored track/tolerance and cross-machine test. The tractor and trailer are physics
   entities; the trailer's voice is not built yet, so it is silent or a clearly marked placeholder
   only in a test, never a fake engine. This stage changes the wire format and source hash (Common,
   Sound, Models); both sides deploy together. Update `WorldWireBytesTests`; traffic/replays unchanged
   because no map has a trailer yet. Guards: standard plus `WorldWireBytes`, the new
   `DrivingReplayTests` trailer case and `PhysicsCrossMachineTests`, and the entity-factory tests.

   As built (2026-12-22): `TrailerComponent` (`Preset`, `TowedById`) is appended to `EntityDefinition`
   after `LoadKg` and copied by `EntityDefinitionFactory`; the definition sample hash moved
   `6fca3b09e3dc5b01ff49a00bdf51da81348528037971db631dd2519228563e0f` to
   `47bc3af2d04648565d2504e4c0adea9f0832bd9cd3d98d5a188d297ad82ac304`. `ModelSynth.Trailer` has a
   `trailer` row (Body `Rolls`, road-vehicle working distance 7.5 m) and a minimal
   `OpenFPS.Sound/TrailerProfile.cs` with `dry_van_48` (the 48 ft geometry, name, eight
   `TruckOnAsphalt` tyres and a provisional 94 dB level, no voice). `VehiclePreset`/`KnownVehiclePreset`/
   `Vehicle` return null for a trailer; `TrailerPreset`/`KnownTrailerPreset`/`Trailer` resolve it.
   `AudioWorld` skips a trailer in the machine ranking and emitter pass and `VoiceBuilds.Make` returns
   null, so `trailer:dry_van_48` builds no voice; `ClientGraphicsSystem.cs` gained a two-line guard
   keeping a trailer off the NPC person stand-in (Claude merges this with the other client change).
   `VehicleSystem.Trailers` attaches a trailer as its own NPC entity at the coupled pose with the solid
   2.5908 x 4.1148 x 14.6304 m box, `TrailerComponent`, `Velocity`, `trailer:dry_van_48` sound emitter,
   name/identity and no drive, seats, engine or occupant; it keeps the follower state by world, steps
   after the tractor in `DrivingSystem` (adding the trailer id to the tractor's aboard list) and for
   traffic on a closed route, resets on spawn and teleport, refuses a second trailer and a shuttle,
   writes four wire wheels, and logs an overlap with another solid (the follower tests no walls in
   this stage). `TrailerEntityTests` 10 passed; `WorldWireBytesTests` 4, `ModelKindTableTests` with
   `LoudnessWorkingDistanceTests` and `TrailerEntityTests` 60, the entity and vehicle classes 120 and
   the sound guards 46 passed. The driven replay adds `TrailerDrives`/`TrailerDrive` and
   `OpenFPS.Tests/PhysicsBoundary/drives/city_trailer_turn.tsv` (305 ticks, 10.2 s: trailer pose,
   heading, velocity and four wheel states in fixed units; the four existing drive tracks are
   untouched), with `DrivingReplayTests` and `PhysicsCrossMachineTests` 16 passed. Wire hash moved
   `bbd007506de3` -> `0c9a631d3e30` -> `2bc905ce41dc`; the door fingerprint stayed `c3ce9bcdd8bc`;
   no existing stored track, stream or render changed.
3. Traffic extents, optional map field and turn refusal. Replace symmetric half-length arithmetic
   with explicit front/rear extents in following, routes, junctions and crosswalks; add the optional
   generated `VehicleData.TrailerPreset` field; add the shuttle/turn-in-place refusal; add synthetic
   tests for mixed car, bobtail and combination gaps, stops and turns. Do not add a trailer to any
   shipped map yet: it is not seen or heard until stages 4-8, so an invisible solid box in the city
   would not leave the game whole. The city traffic replay and city JSON stay unchanged in this stage;
   stage 3 changes the World source hash and the generated map field but not any shipped map. Guards:
   standard plus `MapScoped`, `WorldWireBytes`, `EnvironmentWireBytes`, and the replay classes with
   `DOTNET_PROCESSOR_COUNT=4` unchanged.

   As built (2026-12-22): `DemoVehicle` carries `FrontMetres` and `RearMetres`, set at spawn to half
   the vehicle profile's length (bit-for-bit the old symmetric value for a car or bobtail) and with
   `RearMetres` changed to the derived `TrailerGeometry` rear (16.343 m for `diesel_truck` with the
   48 ft van, front 4.25 m) while a trailer is attached and restored on detach. Following gaps, route
   gaps, junction line stops and crosswalk reach/stand use those extents; `CrossingRules` keeps its
   symmetric `Reach`/`Stand` call shapes and adds `ReachFront`/`StandFront`. `VehicleData.TrailerPreset`
   is appended after `Route`; spawn calls stage 2's `AttachTrailer` after the vehicle exists, refusing
   an unknown preset with a log and leaving a map shuttle bobtail with one warning, while a vehicle on
   a closed road route loads with its trailer. `tools/gen_city.py` writes the field only when a
   `car(...)` call passes `trailer=`; regenerated `city.json` and both place maps were byte-identical
   to the shipped ones. `MapManager.DestroyEntity` now removes an attached trailer with its tractor
   through `VehicleSystem.OnEntityDestroyed`, and `VehicleSystem.Trailers` names its follower
   `_follower`. `TrailerExtentsTests` 6, `TrailerMapTests` 4 and `TrailerEntityTests` 11 passed (with
   `TrafficRuleTests` 19 for the junction line and crosswalk stand); the city traffic replay,
   `PeopleReplayTests` and the other stored tracks passed unchanged, and `WorldWireBytesTests` kept
   its roads and tile bytes. The wire hash moved `2bc905ce41dc` -> `5476ce3d1ceb` (World map data);
   the door fingerprint stayed `c3ce9bcdd8bc`, and no stored track, stream or render was regenerated.
4. Trailer voice and tyres. Complete the stage-2 `TrailerProfile`; add `TrailerVoiceState` with the
   eight trailer tyres (rolling, wet spray and `WheelStrikes`), voice-build and provider registration,
   the 18-to-10 tractor tyre split, and the trailer-alone and combination voice fingerprints. No
   trailer body resonance, air split or acoustic occluder yet: this stage is a tyre-and-wheel-voice
   trailer, not an engine. This is an audio stage: no wire-format change, but Sound source edits
   change `WireContract.Hash` again and the tractor's stored emitter/voice streams change with the
   18-to-10 split; server and Windows client deploy together, regenerate streams deliberately one
   voice at a time, and state each in the commit. The 18-to-10 tractor change is heard even in the
   bobtail tunnel truck, so Cody's ear approval and the `CityFleetVoiceTests` update belong here.
   Guards: standard plus `VoiceBuilds`/sound card tests and all audio replays; update
   `FanClutchAndRollingNoiseTests` (10), `SoundCardsTests`/`ratchet.tsv`, and the new trailer
   fingerprints, and check the combined free-field tyre power against the old 18.

   As built (2026-12-22): `TrailerProfile` now carries the two tandem dual axles on the
   `TrailerGeometry` 295/75R22.5 tyres (eight tyres at four dual positions) and derives its
   `SourceLevelDb` as 85 + 10 log10(8) = 94.03 dB; it has no engine, gearbox, horn, cabin, body
   resonator or air. `TrailerVoiceState : PhysicalVoiceState` renders its eight tyres through
   `VehicleSynth.Tyre`/`TyreVoice`, with speed, surface, water and tread phase from the trailer's four
   wire wheels, `WetTyres` spray and `WheelStrikes` for its four wheels seeded by the trailer entity;
   `VehicleSynth.Tyre` gained the optional `wheelSpinRadPerSec`, `WetTyres` a `TyreProfile`/axle-list
   constructor, and `WheelStrikes` a seed. `VoiceBuilds` makes `ModelSynth.Trailer` off the placement
   thread (`PlacementThread.Heavy("A trailer's voice")`), `FmodAudioProvider` runs it in the physical
   branch with `PhysicalKey="trailer:dry_van_48"` and an empty `EngineKey`, and `AudioWorld` ranks it
   as a machine (never an engine, taking no engine budget), prepares it ahead, gives `RoadStrikes` a
   `TrailerGeometry` wheel layout and sends it down the physical path. `TrailerVoiceTests` 6 passed:
   the trailer alone at 20 m/s is RMS 93.59 dB SPL and peak 106.19 dB at 1 m (76.09/88.69 dB at
   7.5 m), with bands 57.2, 66.4, 76.3, 83.2, 90.5, 87.9, 83.9, 77.1 and 69.9 dB from 30 Hz to
   16 kHz and strongest peak 609.4 Hz at 84.6 dB; at 30 m/s it is 98.86/110.61 dB (5.27 dB over
   20 m/s). Wire wheels at 20 rad/s with a 40 m/s fallback gave 84.88 dB SPL and a 304.7 Hz tread peak,
   and 2 mm of wheel water raised it to 89.95 dB; each of the four wheels struck each rail in tandem
   order (front 1.571 s, rear 1.695 s, repeats 1.721/1.846 s at 10 m/s). The 18-to-10 split gives the
   tractor ten tyres and the dry van eight: old 18 = 97.5527 dB, bobtail = 95.0000 dB, trailer =
   94.0309 dB, combination = 97.5527 dB (the same as old 18); the bobtail falls 2.5527 dB. `diesel_truck`
   in `CityFleetVoiceTests` moved from 97.4/95.2/90.4 dB to 97.4/94.6/89.7 dB at 1531 rpm;
   `SoundCards.Of(TrailerProfile)` classifies the trailer as CNOSSOS 3, `tyre-c3`, with no engine card,
   and `SoundCards/ratchet.tsv` did not move because no failing state changed status (`--cards
   diesel_truck` showed the R117 tyre reading 81.7 -> 79.1 dB, still failing). Wire hash moved
   `2bc905ce41dc` -> `988a8d8eb329` -> `02e0651ce806`; the door fingerprint stayed `c3ce9bcdd8bc`;
   no stored stream, render or track changed (the 9 emitter streams, spoken lists, render
   fingerprints, drive/rail/walk/traffic/people replays all passed byte-identical, and no stored
   emitter or voice stream carries the tractor; its stored tracks `traffic.tsv.gz` and
   `city_trailer_turn.tsv` are physics and did not move). `OpenFPS.Audio/Fmod/TrailerVoiceState.cs`
   was added to `OpenFPS.Tests/EnginePackages/files.tsv` and `LibraryBoundary/files.tsv` by hand; the
   surveys were not runnable here, so Claude should rerun them.
5. Empty box body and shell recipe. Add the trailer `VehicleBody` box preset or a dedicated
   `TrailerBodySpec` resonator with the measured flat panels, roof, oak floor, low damping and open
   cavity; add `VehicleBodyShell.ForTrailer`/`SpecOf(TrailerGeometry)` with the closed box, its
   `Panel` aluminium, `Floor` wood, no glass, four tyre source points and the body drum point; add
   the body and shell tests and a body-included trailer voice fingerprint. Do not wire the shell into
   `VehicleShells`/`VehicleShadow` yet; it becomes an occluder in stage 7. This is a Sound stage with
   source-hash changes again and no wire-format change; server and client deploy together. Guards:
   standard plus `VehicleBodyTests`, `VehicleBodyShellTests`, `VehicleWheelsTests`,
   `PresetHalvesTests`, `MaterialName`, `BinauralStages`/`ReverbBusPanning` and the trailer voice
   fingerprint. It can be developed beside stage 3 once stage 1's geometry exists, but follows
   stage 4 before its voice is complete.

   As built (2026-12-22): `OpenFPS.Sound/TrailerBodySpec.cs` is the empty 48 ft box: two flat aluminium
   sides at the 24 in post spacing, the thin 0.040 in aluminium roof at the 24 in bow spacing, the 10 in
   laminated oak floor on 12 in crossmembers, fitted panel loss 0.02 and the empty cavity's 60.3/66.2 Hz
   axial modes from Sabine's law with the plywood lining's absorption (0.666 s T60; loaded at 0.45
   absorption falls to 0.222 s by the same law). Its modes come from `PanelAcoustics.Modes` and
   `PanelAcoustics.RingSeconds`: the sides' lowest mode is 59.5 Hz (T60 1.839 s), the floor's is 1595.1 Hz
   (T60 0.043 s), capped at 16. `TrailerBodyResonator` carries the same two-pole bank as `BodyResonator`
   without editing `VehicleBody.cs`, which is a door model source (door fingerprint stayed
   `afa3bf98cd2f`). `TrailerProfile.Body` holds the spec; `TrailerVoiceState` builds the resonator off the
   placement thread, drives it from the rolling tyres and the wheel strikes, and adds it to the direct
   sound with a writable `BodyMix`. The stage 4 tyre-alone fingerprint is unchanged at 93.59/106.19 dB at
   1 m (76.09/88.69 dB at 7.5 m); with the body it is 93.65/106.05 dB (76.15/88.55 dB), bands 58.6, 66.7,
   76.4, 83.2, 90.5, 88.1, 83.9, 77.1 and 69.9 dB, strongest peak 609.4 Hz at 84.6 dB, and a strike leaves
   the box ringing after its 0.25 s strike ends. `VehicleBodyShell.ForTrailer` and
   `SpecOf(TrailerProfile)` build the closed box from 1.0668 m underside to 4.1148 m roof, 2.5908 m wide
   and 14.6304 m long, with `Panel` and roof aluminium, `Floor` oak, no glass, the four dual tyre contact
   points and the drum point at the centre of the empty cavity (2.6924 m high) carried out by
   `BodyShell.Outside`; `SpecOf` takes `TrailerProfile` because `TrailerGeometry` is a static class, and
   the shell is not wired into `VehicleShells`/`VehicleShadow` yet. `TrailerBodySpec.cs` was added to
   `EnginePackages/files.tsv` and `LibraryBoundary/files.tsv` by hand (Claude should rerun the surveys).
   `VehicleBodyTests` 25, `VehicleBodyShellTests` 14 and `TrailerVoiceTests` 8 passed; wire hash moved
   `212d7f7c18d6` -> `67dc31f5febe` -> `7c6a37e7a4d8` -> `0d69eaa551e6`; the door fingerprint stayed
   `afa3bf98cd2f`; no stored stream, render or track changed.
6. Trailer air and fifth-wheel take-up. Split the existing `TractorTrailer` ports by owner, put the
   trailer service/spring air on the trailer voice at its tandem, keep compressor/reservoir/tractor
   ports on the tractor, add the deterministic lash/deadband and fifth-wheel clunk, and add/update
   `AirPortPlacementTests`, `BusStopTests`, trailer air/voice tests and any changed physics replay.
   If lash changes pose, regenerate trailer physics tracks in this same commit and say so; if it does
   not, the physics tracks do not move. Sound streams for the truck air change deliberately; the
   trailer's air is no longer a tractor-only point source. Sound source edits change the wire source
   hash again (Physics also if the lash is in `TrailerFollower`), with no new wire fields; server and
   client deploy together. Guards: standard, bus/truck air tests and replays with
   `DOTNET_PROCESSOR_COUNT=4`.

   As built (2026-12-22): `AirEvents`/`AirEventState`/`AirEventActions` in `OpenFPS.Sound/Core` are the
   deterministic valve sequence shared by both voices; the tractor keeps the one 120 L reservoir and its
   three ports (`tractor_release` 11 L, `parking` 40 L, `dryer_purge` 2.2 L) while `TrailerProfile` owns
   the 26 L `service_release` at the tandem's actual trailer-local place (-0.9, 0.75, -5.081016) m, or
   12.396216 m behind its nose, replacing the old 12 m guess, and `TrailerVoiceState` renders it from the
   same speed history without a second reservoir. A bobtail `diesel_truck` has only the three tractor
   ports; shared volumes, orifices, mufflers and valve clacks are unchanged. Combined tractor-plus-trailer
   port power measured 49.323 dB against the old single-voice 49.312 dB (+0.010 dB, same 10 ms power
   window 589). `HitchLash`/`HitchLashState` in `OpenFPS.Physics` keep the deadband in
   `TrailerFollowerState` with the starting hypotheses of 10 mm along and 0.5 degrees angular, seated on
   the drive face while rolling and taken up with v = sqrt(2 a lash) once per drive/brake reversal; the
   pose does not move and no trailer physics track moved. `FifthWheelClunk` puts the take-up's short
   metallic contact through the existing `ImpactAcoustics` struck-contact knock and ring path at the
   tractor-local fifth wheel (0, 1.1938, -2.627) m, riding on the tractor (`OnBody`, same `BodyOffset`),
   using the 1.00 x 1.16 x 0.0488 m steel plate and the 14,000 kg tractor / 6,030 kg trailer reduced mass
   (4,214.68 kg): 81.2, 87.2, 93.3 and 99.3 dB at 0.05, 0.1, 0.2 and 0.4 m/s take-up speed on the
   `ImpactAcoustics`/`PanelAcoustics` law, emitted from `StepAttachedTrailer` through the existing heard
   callback. `TrailerAirTests` 4, `TrailerEntityTests` 15, `PhysicsTrailerFollowerTests` 8,
   `BusStopTests` 6 and `AirPortPlacementTests` 4 covered the split, bobtail, tandem placement, lash
   deadband, determinism (including `DOTNET_PROCESSOR_COUNT=4`), one clunk per reversal, none in steady
   drive, level rising with take-up speed and the fifth-wheel placement. `AirEvents.cs` and
   `FifthWheelClunk.cs` were added to `EnginePackages/files.tsv` and `LibraryBoundary/files.tsv`,
   `HitchLash.cs` to both file lists, and `HitchLashState`, `HitchTakeUp` and `HitchLash` to
   `PhysicsBoundary/types.tsv` by hand; Claude should rerun the surveys. Wire hash moved
   `0d69eaa551e6` -> `9179b6f3a576` -> `7809182a959d` -> `6fc6616a75bd`, the door fingerprint stayed
   `afa3bf98cd2f`, and no stored stream, render or track changed.
7. Acoustic shell and occluder. Wire the stage-5 trailer shell into the acoustic scene: add trailer
   source/breach points, `VehicleShells.Of`/`VehicleShadow` inclusion (with `KnownTrailerPreset` and
   its own leak/transmission law), underbody/1.0668 m detour height for the trailer instead of the
   fixed 0.2 m, and the `BodyShell`/Steam Audio scene tests. This is acoustic/spatial sound only in
   Audio files outside the wire hash: no physical pose, wire format or wire source-hash change. It
   changes how the trailer blocks other sources and how a listener inside/behind it hears the
   street; treat any changed stored stream as deliberate and measured. A tractor's stack behind the
   cab is heard round the trailer because the trailer is another moving body in
   `VehicleShells`/`VehicleShadow`, not the stack's own body: check the stack through the trailer's
   shell and round its end, with no own-body bypass. Guards: standard plus opt-in Steam Audio tests
   (`OPENFPS_STEAMAUDIO_TESTS=<repo>/lib`), shell apply tests, `VoiceRegistry`.

   As built (2026-12-22): `VehicleShells.Of` includes a trailer body through `KnownTrailerPreset` (the
   `trailer:dry_van_48` sound id resolves `dry_van_48`), with a cached `VehicleShells.TrailerShell` from the
   stage-5 `VehicleBodyShell.ForTrailer` closed box (1.0668 m underside to 4.1148 m roof, aluminium sides,
   ends and roof, oak floor, four dual tyre contacts and the drum point). `VehicleShadow` uses
   `TrailerGeometry.UndersideMetres` (1.0668 m) for a trailer's detour and its own crossing law from the
   shell recipe: area-combined aluminium skin and oak floor gains 0.8141/0.1230/0.0285, loss
   -1.79/-18.20/-30.92 dB, through-box gain 0.7346/0.0431/0.0048 (1.5 times the crossing).
   `TileSceneSet.CrossingGains` gives the Steam Audio shell the same law; the traced scene's transmission
   through the box measured -2.7/-27.3/-46.4 dB against -2.7/-27.3/-46.4 dB wanted. A source behind the
   trailer had a 0.354 m detour and Maekawa 4.86/11.69/15.00 dB at 150/1k/4k Hz; a road-level line passed
   under the 1.0668 m gap at 0 dB while a car's 0.2 m detour blocked the same line; the tractor's stack
   behind the trailer had a 0.640 m detour, 6.75/14.13/15.00 dB, the tractor's own-source carry left it
   unchanged (the trailer is another body) and a listener past its end heard it clear; a bobtail was
   unchanged. `TrailerShellTests` 7 and two new `VehicleShellSceneTests` passed with Steam Audio from
   `lib/`, and the old stack-over-roof check, stale since the long-nosed tractor, now sweeps every bearing
   (all 19 of the class and its neighbours pass with Steam Audio). Wire hash `f386bca3fc14` and
   door fingerprint `afa3bf98cd2f` are unchanged; no stored stream or render was regenerated.
8. Picture only. Add `TrailerBody`, `TrailerWheels`, dual-tyre rendering, static rear doors/lamp
   lenses, landing gear, underride guard, frame and shadows; add `ClientGraphicsSystem` trailer branch
   and `TyreMarks` fits; take lab stills, describe them to Cody, and update render baselines
   deliberately. No wire, physics, sound or door-hash change; `RenderFingerprint` and `MaterialName`
   pass at the new intentional picture baseline. Stages 4-6 share
   `TrailerVoiceState`/`EngineProcessor`/`AudioWorld` and run in order; stage 7 follows the shell
   recipe and air. Stage 8 touches Graphics/Client.Core and can be developed beside stages 4-7 once
   stage 2's profile/geometry interfaces are fixed, but its picture is merged only with sound
   complete, when stage 9 can place a trailer that is both seen and heard.

   As built (2026-12-22): `OpenFPS.Graphics/TrailerBody.cs` draws the 48 ft dry van from
   `TrailerGeometry` through `TrailerPicture.Figures` (Client.Core), never retyping a length, width,
   height, axle, kingpin or landing-gear position: a shell with 24 in side posts (23 a side, period
   spacing to confirm) and 23 roof bows, corner posts, top and bottom rails, a shallow-crowned roof,
   the front wall with five amber FMVSS 108 upper marker lamps, two fixed swing rear doors with
   eight hinges, four lock rods, eight keepers, four handles, six seals and four retainers, seven
   red tail/stop, two amber turn and two white reverse lenses, six reflectors, 2 in red and white
   conspicuity tape along both flanks and across the rear, a 2.1 m ICC underride guard, raised
   landing gear (feet at 0.90 m), a sliding tandem frame with frame rails, crossmembers, slider
   rails, spring hangers, leaf springs, axle tubes, shocks and mud flaps, a 1.1938 m fifth-wheel
   recess and the kingpin at 6.4008 m. The shell is 54 triangles and the parts 2,722, 2,776 in all,
   under the tractor's 4,600 exterior cap and 21,212 whole-mesh baseline. `MeasuredBodies.json`
   adds three liveries weighted 55/30/15: `trailer white` (fleet white), `natural aluminium` (bare
   aluminium) and `fleet blue stripe` (fleet blue with a fleet white stripe); over 600 ids the test
   measured 314, 182 and 104. The materials are Aluminum, Wood, Steel, Rubber and Plastic, with no
   Glass and opaque lenses. `TrailerWheels` builds four positions from `TrailerProfile`'s two
   tandem axles in the follower's order: x = ±0.908 m, z = -4.458716 and -5.703316 m, radius
   0.507 m, width 0.295 m, rim radius 0.28575 m, two tyres each. `ClientGraphicsSystem` keys its
   trailer branch by `EntityDefinition.Trailer.Preset`, returns `BodyKind.Vehicle`, draws the body
   at the wire pose with its mounted parts, wheels, Budd rims and livery by id, and lays
   `TyreMarks` with `TrailerProfile`'s `TruckOnAsphalt` mechanics. `TrailerBodyTests` 10,
   `TrailerWheelsTests` 2 and `TrailerPictureTests` 6 pass on the RTX 5070; `TyreMarks` measured 60
   quads over 5 m from the four dual positions. The shadow test was written without a card and first
   failed on one: from an eye 2 m up the car's side hides the road under its middle (that pixel read
   2.150 of open road), while the trailer's 1.0668 m underside shows the road there in the box's
   shade (0.475); it now asserts that, and the trailer's shadow covers 9,655 pixels to the car's 855.
   Stills of the coupled pair in each livery from front, flank, rear, close behind the doors and
   beside the tandem showed the kingpin seated on the fifth wheel and every part in place; at a
   distance the 0.04 m side posts alias into uneven marks, and the blue livery's stripe runs about
   1.4-1.7 m up, broken by the posts. Wire hash `212d7f7c18d6` and door fingerprint `afa3bf98cd2f`
   are unchanged; no stored stream or render was regenerated.
9. The tunnel truck on a loop with a trailer (decisions 6 and 8, answered). Move the Tunnel truck from its
   shuttle to a generated closed-loop route with turn radii above 15 m through `tools/gen_city.py`, hitch a
   trailer to it, regenerate `city.json` and `PhysicsBoundary/traffic.tsv.gz`, and verify the combination is
   drawn and heard through stages 2-8. It is the city's first trailer and stands in for a traffic trailer. This
   changes generated map data and the stored traffic track; it adds no wire format or source hash change (the
   field exists from stage 3). No hand editing of `city.json`; regenerate only the affected stored streams and
   explain them. Guards: standard plus `MapScoped`, `WorldWireBytes`, `EnvironmentWireBytes`,
   `DrivingReplayTests`, `RailReplayTests`, `MovementReplayTests`, `PhysicsCrossMachineTests` and the traffic
   replay at `DOTNET_PROCESSOR_COUNT=4`.

   As built (2026-12-22): `tools/gen_city.py` adds the `tunnel_loop` track (228 waypoints, 3.0 m wide, 2041.9 m round,
   2031.25 m RaceLine) and puts the Tunnel truck on it with `trailer="dry_van_48"` (46 km/h top, 0.30 g cornering,
   0.70 g truck grip, 1.6 m/s² acceleration, 1.03 m/s² braking, every corner filleted at 16 m; one lap simulated at
   195.1 s). The loop leaves the tunnel's dead end through the open dirt south of the portal (z -358 to -321, x
   -1.5 to 38.5), runs north on Main's right-hand lane through the tunnel, turns left round Foundry, Wharf,
   Central, Calder and North in the right-hand lanes, and returns south on Main into the tunnel. Every city turn is
   a left turn because a 48 ft trailer turning right from the right-hand lane drags its wheels across the inside
   pavement; the only right turn is on the dirt, clear of the portal. The Tunnel car keeps its shuttle, its
   `RoadStart` and `RoadEnd` unchanged. `city.json` is regenerated from the generator. `TrailerMapTests` 5 (the new
   test loads the city, spawns the Truck through `SpawnOne`, finds its `dry_van_48` trailer on `tunnel_loop`, a
   waypoint in the tunnel, and every consecutive-triple radius above 15 m), `RoadNetworkTests` 13, and the standard
   guards and city-loading sweep passed (1563 passed, 5 skipped for Filament); `WorldWireBytesTests`' city-roads hash
   moves for the added drive track, while the wire hash `f386bca3fc14` and door fingerprint `afa3bf98cd2f` stay.
   The stored traffic track is regenerated in a last commit alone: 23,772 to 23,820 data rows, Tunnel truck mover 388
   now on the loop, new mover 389 the 48 ft dry van, Tunnel car and six later movers renumbered with data unchanged,
   and seven other cars plus one departed driver changed later in the minute as traffic reacted to the truck.
   Then (2026-12-23): `CrosswalkTests` failed with the loop, the truck driving through people on crossings, because
   crossings were found only on lane-route vehicles' lines. `BuildCrosswalks` now gives every line-driving vehicle
   its crossings. With the truck stopping, `CarFollowingTests` found a car changing lanes across a junction drawing
   up beside one standing there; `AheadOnRoute` now follows whatever came in from the same lane ahead. That timing
   in turn had a walker hop past one standing at a corner (`PeopleApartTests`): a pair is now judged across whichever
   of their lines they are more beside each other on. The traffic track, door events and square speech were
   regenerated once more for all three.
10. Hitching and unhitching (decision 4). A driven `diesel_truck` starts without a trailer. Trailers stand parked
   on their landing gear; backing the fifth wheel under a kingpin within a tolerance couples it, and a key uncouples
   it and lowers the landing gear. Sounds of the jaws locking, the gladhands and the landing-gear crank come from
   their parts. Needs a parked-trailer state on the wire and a place on the city to leave trailers; planned in
   detail before it is built.
11. Reversing with a trailer (decision 5). After stage 10: reverse allowed under the ±90 degree clamp, with the
   jack-knife heard and stopped rather than passed through walls. Until then reverse is refused while hitched.
12. Later, each its own plan: cargo doors that open, and other door types such as a roll-up door (decision 3,
   moves the door fingerprint); a reefer unit (decision 10).

## 7. Decisions for Cody

Answered by Cody on 2026-12-22.

1. Body and era: a 48 ft by 102 in by 13 ft 6 in dry van, empty for the first playable trailer (6,030 kg). Yes.
2. Running gear: the sliding spring tandem at 49 in and 295/75R22.5 tyres stand as the baseline; the figures marked
   "to confirm" stay estimates until a period sheet or photograph settles them.
3. Rear doors: two outward-swinging doors, closed and fixed for the first trailer. Cody also wants doors that open
   and other door types, a roll-up door among them, later (stage 12, its own door plan).
4. Hitch: the player's own truck starts without a trailer and picks one up later; hitching and unhitching in play
   are wanted (stage 10).
5. Reversing with a trailer is wanted, and may wait: forward-only while hitched until stage 11.
6. The tunnel truck moves to a loop route (stage 9).
7. The tyre split is approved: a bobtail tractor has ten tyres and the trailer carries its own eight.
8. The tunnel truck with its trailer is the first trailer on the city (stage 9).
9. Sources: the estimates stand, marked "to confirm", until a free period sheet is found.
10. A reefer unit: yes, eventually (stage 12), its own unit, power and sound.
