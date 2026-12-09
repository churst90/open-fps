# A contact solved in time

The one rule under drops, scrapes, rolls, squeals and crumples: a sound is a contact force worked out sample by
sample between two surfaces, driving bodies that answer with their own structure, with what the contact cannot give
back going into the material. Planned 2026-12-01 after Cody heard step 8's scrape and roll (docs/PHYSICS_BOUNDARY.md
18.14) and said it "just sounds like white noise".

## 1. Why

Cody's question (2026-12-01): a piece of paper dropped on the ground and a steel bar that clangs because of its
shape and material; a bar rolled on concrete that sounds like a bar rolling over uneven, slightly bumpy concrete; a
bouncy ball that rings because of the air inside. Is there a larger rule?

There is, and the game has half of it. The response half is built: ItemModes gives a declared shape's modes from its
material, their radiation and what the floor takes from them (PHYSICS_BOUNDARY 18.12 and 18.13). The excitation half
is a different guess for each sound:

- a drop is a half-sine blow of the Hertz contact's length (ImpactAcoustics, ItemModes.ForceSpectrum);
- a scrape or a roll is an averaged power spectrum played through noise (ContactNoise, 18.14);
- a tyre squeal is filtered noise and a stick-slip tone (VehicleSynth), and a gear change adds a fixed chirp of slip
  whatever the speed or the grip (TyreFriction.ShiftChirp);
- a footstep has its own.

The averaged spectra had the right levels and the wrong sound. The ear hears events: a corner catching on a grain
and letting go, a box juddering as it sticks and slips, a bar leaving the floor over a bump and landing again a few
milliseconds later. None of those is in an average. They are all in the force, worked out in time.

## 2. The rule

Three parts, each from the materials and shapes the game already declares.

1. **The contact force, at audio rate.** Two surfaces press together by how far they overlap: Hertz's stiffness from
   both moduli and the contact's curvature, with Hunt and Crossley's damping so the force is zero on touching and
   leaving and the pair loses what its materials lose. The contact can open, and then nothing passes until it
   closes again: that is a bounce, a hop, a rattle. The floor is not flat: its height is a fixed field over the
   world, made from the material's roughness (RoughnessMm) and a waviness, so the same spot of concrete sounds the
   same every time and going faster plays the same bumps faster.
   - Rolling: a round body cannot reach into a hollow narrower than itself, so it rides the envelope of the profile
     under its curvature (Rath's rolling model). Where that envelope falls faster than gravity can follow, the body
     leaves the floor and lands: a bar on rough concrete hops, and each landing is a small drop.
   - Sliding: a corner or an edge is sharp, so it follows the fine roughness, and friction acts along the floor. The
     friction is a bristle law (the elasto-plastic model) that sticks below a breakaway force and slips above it;
     against the give of whatever pulls (a hand, a rope) that is stick-slip, so a dragged box judders and a bar
     shoved fast skips.
   - The tyre is the same: tread blocks stick, are carried and snap free, and the road's texture is the profile.
2. **The bodies answer with their structure.** The force drives the modes of both bodies at the contact point, by
   their modal mass and their shape there; each mode radiates from its surface velocity by its radiation efficiency.
   - Solids, bars, tubes, plates and shells: ItemModes' laws, as they are.
   - Enclosed air: a ball's gas is a spring (gamma times the pressure times the contact area squared over the
     volume) and its cavity rings; a bottle and a drum hold a column of air; the tyre's torus already rings
     (TyreCavity). The air is one more body in the same sum.
   - Light sheets: paper weighs about what the air beside it does, so the air's mass loads it, its radiation damps
     it in a few cycles, and it lands on a cushion of air squeezed out from under it. That is why paper whispers and
     a steel sheet of the same size booms.
3. **Where the energy goes.** A contact pressed past the softer surface's hardness (HardnessMPa) flows instead of
   springing back: the blow lengthens, dulls and returns less (Johnson's elastic-plastic impact). A thin sheet
   loaded past its buckling load snaps through, again and again as it is pushed further, each snap a tiny impact of
   its own: crumpling is a sequence of snaps, their sizes spread over a power law (Houle and Sethna). The material
   table already carries hardness and strength; crumpling needs the shape's thickness, which a Plate declares.

Gross motion stays where it is: the physics steps bodies at 60 Hz (BodyWorld). The solver fills in what happens
between two of those ticks, from the load, the speed and the slip the tick gave it.

## 3. Sources

- Hertz contact and its length: K. L. Johnson, Contact Mechanics, 1985, chapters 4, 5 and 11 (already the source of
  ItemModes.ContactSeconds); elastic-plastic impact, section 11.5.
- Damping in the contact: K. H. Hunt and F. R. E. Crossley, "Coefficient of restitution interpreted as damping in
  vibroimpact", J. Appl. Mech. 42 (1975) 440; D. W. Marhefka and D. E. Orin, IEEE Trans. Syst. Man Cybern. A 29
  (1999) 566.
- Contact sound from modal bodies driven by a solved force: K. van den Doel, P. G. Kry and D. K. Pai,
  "FoleyAutomatic", SIGGRAPH 2001; F. Avanzini and D. Rocchesso, "Modeling collision sounds: non-linear contact
  force", DAFx 2001; D. Rocchesso and F. Fontana (eds.), The Sounding Object, 2003, its chapters on impact, on rolling
  (M. Rath) and on crumpling (F. Fontana and R. Bresin). The book is free from the editors.
- Friction: P. Dupont, V. Hayward, B. Armstrong and F. Altpeter, "Single state elastoplastic friction models", IEEE
  Trans. Autom. Control 47 (2002) 787; F. Avanzini, S. Serafin and D. Rocchesso, "Interactive simulation of rigid
  body interaction with friction-induced sound generation", IEEE Trans. Speech Audio Process. 13 (2005) 1073.
- Rough surfaces: B. N. J. Persson et al., "On the nature of surface roughness with application to contact
  mechanics, sealing, rubber friction and adhesion", J. Phys.: Condens. Matter 17 (2005) R1 (self-affine profiles,
  their spectra).
- Crumpling noise: P. A. Houle and J. P. Sethna, "Acoustic emission from crumpling paper", Phys. Rev. E 54 (1996)
  278.
- Rolling noise: D. J. Thompson, Railway Noise and Vibration, 2009, chapter 5 (the contact filter and the roughness
  spectrum), the same law a wheel on any rough floor follows.
- Radiation from a vibrating surface: F. Fahy, Sound and Structural Vibration, 2nd ed., section 4.5 (as ItemModes).

All are open or in the books the game already cites; nothing is bought.

## 4. Stages

Each stage is built in the lab, rendered at game level, measured and listened to before the next. Nothing in the
game calls the solver until stage 7.

1. **The solver on one body.** A body's vertical motion and its modes, the Hunt-Crossley contact against a floor
   profile, the radiated pressure from each mode's velocity. ItemModes gains a public face that gives each mode's
   modal mass and its shape at the contact point, the figures it already works out; nothing it gives today
   changes. Lab: a wooden block, a plastic box and a steel bar dragged by a hand's spring over wood, concrete and
   carpet; a steel bar, a pipe and a bottle rolled over them. Checked against ContactNoise's levels (its published
   power shares), which stay as the check on loudness only.
2. **The floor answers.** The floor's own panel driven by the same force at the same point: a wooden floor's boards
   ring under a dragged box, a slab hardly does. This is the law step 7 left open, "the floor's ring against the
   dropped thing's" (docs/DONE_2026-11.md, item 9). Stage 1 already drives the panel (section 7); what is left is
   a floor's own build (boards on joists, a slab on the ground) instead of one 20 cm plate of its material.
3. **Enclosed air.** The ball, the bottle, the drum and the tyre's cavity as air bodies in the same sum.
4. **Light sheets and the air beside them.** Paper and card: the air's mass, radiation damping, the squeeze film on
   landing.
5. **Yield and crumple.** Hardness lengthens and dulls a blow; a thin sheet past its buckling load snaps through.
6. **Tyres.** Tread blocks over the road's texture (RoadSurfaces), squeal as their stick-slip, and the gear-change
   chirp from the torque step against the grip at that speed. This is the start of todo item 3, "the tyre and the
   road first".
7. **Delivery to the game.** On the client, a few solvers for the contacts nearest the listener, fed each tick from
   the contacts the server sends, run off the placement thread (PlacementThread, VoiceBuilds). How the contacts
   reach the client is Cody's decision (section 6).

## 5. Cost, risks and what runs beside what

- One solver is a few dozen modes and a contact at four times the sample rate (192 kHz, so a steel contact of 50 µs
  has ten steps): about five million multiply-adds a second. A handful near the listener is affordable; the rest of
  the world stays on today's laws.
- The contact is stiff. The modes are stepped exactly (each a decaying rotation) and only the contact is explicit,
  so the step is bounded by the contact's own frequency, not the modes'.
- Two machines must render the same stream: every random draw comes from a seeded hash of the place, not from a
  shared generator.
- Stages 1 to 5 touch new files in OpenFPS.Sound/Core, a public addition to ItemModes and the lab. They may run
  beside the carburettor's idle (carb-idle) and the idle controller (stage 5c), which change EngineSynth and the
  bench. Stage 6 changes VehicleSynth and TyreFriction and runs after both.
- Nothing on the wire changes in stages 1 to 6 and no material field is added, but the wire hash covers every file
  of OpenFPS.Acoustics, so ItemModes' new public face moves it (stage 1: 6697bea49384 to 941dac43d108) and the
  server and the Windows client go out together. Stage 7 may change the wire itself (section 6, decision 2).

## 6. Decisions (Cody)

1. Drops are approved. They stay on the half-sine unless Cody hears the solver's drop beside them and prefers it.
2. How a lasting contact reaches the client: a contact message on the wire (moves the wire hash; the server and the
   Windows client go out together), or the client working the contact out from the bodies' motion it already gets.
3. Once the solver's scrape and roll are approved, ContactNoise's sound is retired and its law kept as the level
   check.
4. Sheets that crumple (paper, card, foil) need items that declare a thin Plate; which items to declare first.

Cody, 2026-12-01: the drags and the rolls both pass. 2, a contact message on the wire, as recommended. 3, as
recommended: ContactNoise's sound retires once the solver reaches the game, its law kept as the level check. The
levels are too loud for Cody (PHYSICS_BOUNDARY.md 18.14, decision 4). 4, thin metal first, related to what exists:
foil and cans, and a car's body panels as the same thin steel or aluminium Plate, so the crumpling law later serves a
crash's panels (PHYSICS_BOUNDARY.md stage 19, damage and deformation). Crashes make no sound yet: vehicles have no
collision voice.

## 7. Stage 1 as built (2026-12-01)

Lab: `--contact [out=DIR] [only=WORD]` in AudioLab, nineteen cases, written at game level. Nothing in the game calls
it. Files: OpenFPS.Sound/Core/SurfaceProfile.cs, ProfileTrack.cs and ContactSolver.cs; ItemModes.Body; the tests
in OpenFPS.Tests/ContactSolverTests.cs.

How it differs from the plan above, and why:

- **The floor answers already.** The force has to push on something, and a rigid floor rang the thing's modes
  louder than any floor would let it. The floor is the drops' 2 m panel of the floor's material, struck where the
  thing is, losing across its edges what walks on into the rest of the floor (Lyon and DeJong's edge loss, near one
  for a slab). Without that loss the panel rang on like a gong and was the loudest thing in every file.
- **A contact per lane.** A bar lying across its way touches along its length: one lane every roughness cut-off,
  up to sixteen, each its own Hertz contact with its own height. The thing rises, falls and tips across its way
  from the lanes' forces, and each lane's force drives the modes by their shape at that point. One contact at the
  highest lane, as first built, read the bar's bending at a different point each time the highest lane changed
  and pumped the modes until bars flew half a metre.
- **One damping for every blow.** Hunt and Crossley's damping is fixed by the pair's table restitution at 1 m/s.
  Taking each landing's own speed, as Lankarani and Nikravesh do for single impacts, made a resting contact a stiff
  rod whenever a bump rose under it, and the floor threw the thing.
- **The modes are stepped exactly under the step's force.** Putting the force in as an impulse left every mode
  moving a little at rest, a steady pressure that read as 29 dB of sound from a bar lying still.
- **Settling is a hand letting it down.** The thing is lowered for a quarter of a second, its motion held back
  over 5 ms, so a bar balanced on one summit tips onto the next before anyone listens.

Measured (dB at 1 m, the loudest second, against step 8's ContactNoise for the same thing where it has one):

| case | solver | ContactNoise |
|---|---|---|
| wooden block dragged on wood | 46 | 75 |
| steel bar dragged on wood | 46 | 66 |
| steel pipe rolled on wood | 78 | 75 |
| glass bottle rolled on wood | 71 | 67 |
| wooden block dragged on concrete | 64 | 68 |
| steel bar dragged on concrete | 76 | 69 |
| steel pipe rolled on concrete | 98 | 78 |
| glass bottle rolled on concrete | 92 | 72 |
| wooden block dragged on carpet | 67 | 56 |

What the numbers say:

- Rolled on concrete, the bar, the pipe and the bottle are off the floor more than nine tenths of the time, hopping
  up to 8 to 10 mm and landing sixty to ninety times a second; each landing rings the thing, so the file is a
  rattle of separate blows, not a hiss. The hops follow from concrete's declared roughness (Ra 0.5 mm, the bumps
  about 25 mm long): at 1 m/s a 0.6 mm bump that long lifts the thing at about 0.15 m/s, past what gravity can
  hold down. It is 20 dB over ContactNoise because ContactNoise averages and never leaves the floor. Whether a
  broom-finished slab is the right floor for every concrete in the game is a materials question, not the solver's.
- Rolled on wood, the bar and the pipe stay down and chatter on the fine grain: a low rumble with their modes over
  it, within 4 dB of ContactNoise.
- Dragged things are quiet: friction carries the thing and makes it stick and slip (the steel bar's speed swings
  from 0.23 to 0.70 m/s), but in stage 1 friction drives no modes, only the thing's travel. Rubbing that rings a
  body (a squeal, a squeak) is friction pushing the modes along the surface, and the dragged thing's own face is
  smooth here; both come with the tyres (stage 6), where the same law is needed.
- Carpet is treated as a hard, rough floor of carpet's modulus. Real carpet is a soft pile over a hard floor; things
  rolled on it hop 10 to 26 mm, which no carpet allows. A pile layer is its own law, for a later stage.
- Cost: one solver takes 0.7 s of one core for each second of sound (the pipe on concrete, sixteen lanes, 2.8 s for
  4 s). Stage 7 needs it several times cheaper, or fewer lanes, before more than one or two can run in the game.

## 8. Stage 2 as built (2026-12-02)

Lab: `--contact [out=DIR] [only=WORD]` in AudioLab, twenty-three cases, written at game level. Nothing in the game
calls it. Files: OpenFPS.Sound/Core/FloorBuild.cs (new), ContactSolver.cs, OpenFPS.AudioLab/Spikes/ContactSpike.cs and
OpenFPS.Tests/ContactSolverTests.cs. The floor's modes radiate by ItemModes' own laws (`Dipole` and `PlateSigma`, made
public for it), so the wire hash moves 4bdfba6f59ec to cb5d52b54ec8; the door fingerprint stays d163818bf3ff.

**The floor's build.** A floor is now the build a real floor has, not one 20 cm plate of its material. The deck or
slab is a simply supported plate between its supports (Leissa's plate law, the one ItemModes already uses); under a
timber deck the joists are simply supported beams carrying one bay of deck and ceiling (Rayleigh I section 170;
Blevins table 8-1). The force that touches the deck drives the deck's own bay modes and the joists' whole-floor modes;
the deck's edge loss is how its bending gets into the joists and on into the rest of the floor. A slab on the ground
loses its bending wave into the soil as a half-space takes it, the impedance rho c per unit area, so its modes are
heavy damped and it hardly answers; a suspended slab loses across its edges like stage 1's panel and keeps the
damping real concrete floors have. The lab names the build; the solver never looks at a material's or a case's name.
Carpet keeps stage 1's plate: a carpet's pile is its own law, still a later stage, and the note in section 7 stands.

The figures in the build are open ones: 16 mm OSB on 38 x 235 mm joists at 400 mm, screwed at 300 mm (Nightingale and
Bosmans, Building Acoustics 6 (1999) 269, section 2); a 4.2 m span and bare-floor damping about 2 % of critical
(SR079, The vibration performance of timber floors, BRANZ, 1998, section 3.3); light-frame floors 10 to 30 Hz (NRC,
Control of Floor Vibration, 1999); 120 mm slab on the ground and a 150 m/s soil wave with the soil carrying the wave
below 100 Hz (Amick and Monteiro, SPIE 5933, 2005); suspended concrete floors damped at 2 to 5 % of critical
(Structure Magazine, "Vibration of Reinforced Concrete Floor Systems", 2015); a 200 mm suspended slab on 9 m, in the
150 to 250 mm and domestic span range (estimate). The soil density, 1,800 kg/m3, is an estimate for a compact
sub-base; the half-space impedance is Richart, Hall and Woods, Vibrations of Soils and Foundations, 1970, chapter 4.
The library is described in FloorBuild's summary comment, source by source.

How the game could know a floor's build from geometry, without building it here: a floor brush already carries its
thickness and the material of its top surface, and the room or ground below it says whether it is over air or on the
ground. A slab is the floor's own thickness; a timber deck is the top board or sheet, with the joist section, spacing
and span coming from the building's construction (the generator that lays the floor out), not from a per-map table.
The solver needs only the deck material and thickness, the panel span and width, what is under it, the joist section
and spacing, the ceiling's weight per square metre and the build's damping.

Measured (dB at 1 m, the loudest second; stage 1's figures are the same cases before this build; floor share is the
floor's pressure against the thing's, modes and whole body together; ring is the longest T60 of the floor's driven
modes, seconds; cost is the solver's wall time for the five-second lab render):

| case | stage 1 | stage 2 | floor share dB | ring s | cost s |
|---|---:|---:|---:|---:|---:|
| wooden block dragged on wood | 46.2 | 40.5 | 19.1 | 3.33 | 3.2 |
| plastic box dragged on wood | 48.7 | 42.3 | 24.9 | 3.33 | 3.0 |
| steel bar dragged on wood | 45.8 | 36.9 | 13.6 | 3.35 | 7.2 |
| steel bar rolled on wood | 78.7 | 74.9 | 9.8 | 3.34 | 8.1 |
| steel pipe rolled on wood | 78.2 | 74.0 | 6.2 | 3.33 | 6.9 |
| glass bottle rolled on wood | 70.6 | 69.0 | 7.1 | 3.34 | 3.6 |
| wooden block dragged on concrete | 64.0 | 63.0 | 5.2 | 0.01 | 2.2 |
| plastic box dragged on concrete | 64.5 | 60.4 | 3.6 | 0.01 | 1.9 |
| steel bar dragged on concrete | 76.2 | 71.2 | -6.9 | 0.01 | 1.3 |
| steel bar rolled on concrete | 95.4 | 96.2 | -22.5 | 0.01 | 3.4 |
| steel pipe rolled on concrete | 98.1 | 99.6 | -28.8 | 0.01 | 3.5 |
| glass bottle rolled on concrete | 91.5 | 91.1 | -34.1 | 0.01 | 3.0 |
| wooden block dragged on carpet | 66.9 | 69.6 | 20.9 | 0.08 | 2.6 |
| plastic box dragged on carpet | 64.7 | 68.5 | 27.1 | 0.08 | 2.1 |
| steel bar dragged on carpet | 51.4 | 59.5 | 4.4 | 0.08 | 1.0 |
| steel bar rolled on carpet | 79.8 | 81.6 | 18.1 | 0.08 | 4.0 |
| steel pipe rolled on carpet | 78.5 | 79.3 | 18.6 | 0.08 | 4.2 |
| glass bottle rolled on carpet | 71.0 | 73.5 | 26.4 | 0.08 | 2.5 |
| steel bar rolled slowly on concrete | 87.0 | 87.1 | -19.0 | 0.01 | 3.2 |
| wooden block dragged on suspended slab | — | 70.6 | 13.5 | 0.43 | 1.6 |
| plastic box dragged on suspended slab | — | 66.9 | 10.9 | 0.43 | 1.6 |
| steel pipe rolled on suspended slab | — | 100.2 | -21.2 | 0.42 | 3.5 |
| glass bottle rolled on suspended slab | — | 92.6 | -26.9 | 0.42 | 2.1 |

What the numbers say:

- The board floor stands on its false floor at 16.0 Hz, its boards between 400 mm joists at 197.4 Hz. The sources put
  a light-frame floor's fundamental at 10 to 30 Hz, SR079's 4.2 m floors at 11.6 to 15.3 Hz, and Nightingale's 16 mm
  deck over 400 mm bays changes its behaviour at 200 to 250 Hz, where the fasteners stop acting as points. The deck
  bay is the plate law's first mode on those figures; both checks pass.
- A dragged thing puts far more of its level into the board floor than into the slab: the wooden block's floor share
  is 19.1 dB on the boards and 5.2 dB on the slab, the plastic box's 24.9 against 3.6. The boards ring for 3.33 s
  after the thing stops; the slab on the ground rings 0.01 s, its ground loss above critical at these notes.
- The slab on the ground answers less than stage 1's plate: its share is 5.2 dB against the old plate's 11.1 dB for
  the same dragged block, 5.9 dB less; the test's same-lane comparison is 5.0 dB. Its absolute floor pressure is
  higher (78.8 against 63.0 dB) because the thing itself moves more on the softer slab (its whole-body source is 73.6
  against 51.9 dB), and the file is 1 dB quieter, not louder. The share, which is what "answers" means here, falls.
- The suspended slab is between the two: 8.3 Hz, a 0.43 s ring, a floor share of 10.9 to 13.5 dB for the drags.
  Its rolled pipe and bottle are thing-dominated, as on concrete (-21 and -27 dB).
- Cost: the most expensive case is the steel bar rolled on the board floor, 8.1 s for five seconds of sound (1.6 s
  of one core per second); the same case before the build took 3.5 s for four seconds (0.9). The two explanations are
  the floor's two mode families, 24 modes against stage 1's 12, and the lab's extra second of tail. The pipe on
  concrete, stage 1's quoted 0.7 s per second, is 2.7 s for four seconds before and 3.4 s for five seconds after,
  0.68 either way. The new suspended-slab cases cost 1.6 to 3.5 s for five seconds (0.32 to 0.70 s per second).
- The stage-1 figures that move because the floor is now built: the wood dragged and rolled cases fall 1.6 to 8.9 dB
  (the old 20 cm wood plate was a gong under a light board floor's place), concrete's dragged cases fall 1.0 to 5.0
  dB and its rolled rise 0.8 to 1.5 dB, and the carpet cases, whose plate is unchanged, rise 0.8 to 8.1 dB because the
  solver now settles every mode at the load it carries before the drag starts; the quiet start is what lets the rest
  test stay at 20 µPa.

What differs from the plan, and why:

- The plan asked for the deck, joists and what is under it; built as two mode families driven by one force. They are
  component modes, not a coupled solution: the deck's edge loss stands for what its bending hands to the joists, and
  the joist modes carry the deck's mass. A full coupled plate-on-beams solve would be a later refinement; it would
  move the levels, not the qualitative answer this stage was asked for.
- The slab on the ground's loss is the soil's radiation, not a loss factor fitted to make it quiet. Its low modes are
  over-damped (loss above one, the stepping caps the damping ratio at a half) and its high modes lose less, so the
  slab's answer is all transient and no ring.
- The ring column is the floor's own longest mode decay, T60 = 2.2 / (loss * Hz), not the file tail. The tail also
  holds the thing coming to rest on the floor, and on the slab that is the only thing left after a few hundredths of
  a second; the floor itself has stopped. The wood case's file tail and its mode agree (about 3 s).
- Carpet is not a structural floor here; it keeps stage 1's plate until the pile law arrives. Its file levels moved
  with the solver's settling, not with a build.

## 9. The level (2026-12-02)

The solver was asked for the level of a dragged or rolled thing, against measured figures (handoff
`HANDOFF-contact-level.md`). The work found the term, bracketed it in the lab, and stopped at the material table:
the floor's declared roughness is the term, and the handoff says not to change that table. Nothing in the game
calls the solver, so nothing the game plays changed.

**Sources.** Lesser, Wells, Vigeant and Celmer, "Contribution of Floor Treatment Characteristics to Background Noise
Levels in Elementary School Classrooms, Part 2", University of Hartford Acoustics Laboratory report EAC-2011-18,
30 June 2011: a child-size wooden classroom chair drawn back and forth at about 2 Hz with a 6 to 8 inch stroke over
floor samples on 3 inch concrete, in a reverberation room by ISO 3741. The A-weighted sound power levels are 55.9
to 78.0 dBA; VCT 77.3 dBA, polyurethane 78.0 dBA, VCTT carpet 55.9 dBA. At 1 m over a reflecting floor a power
level reads 8 dB lower (half space), so 48 to 70 dBA; the figure is a power level, not a free-field pressure.

Edwards, Chevillotte, Bécot, Jaouen and Totaro, "Development of a Prediction Model for Indoor Rolling Noise",
arXiv:2105.04365, 2021: a two-wheel test trolley, 7 kg plus 10 to 30 kg added load (17 to 37 kg), smooth plastic
wheels 100 mm in diameter, 0.5 to 1.6 m/s, on a 100 mm concrete slab in a two-room ISO 10140-3 transmission suite
(80 m3 each). The measured normalized level Ln for the smooth wheel on smooth concrete (Fig. 9a, read from the
figure, +/-2 dB) is about 70 dB overall, with 60 to 62 dB bands at 200 to 400 Hz. A free-field level at 1 m is
taken as Ln - 4 (the normalized level's reference area and a half space), about 66 dB unweighted. The paper's
measured relative interpenetration profile (Fig. 11a) for the same smooth wheel and polished concrete is +/-0.05 mm
over one 0.314 m circumference, low-pass filtered at 20 mm (50 Hz at 1 m/s).

`OpenFPS.Sound/Core/ContactNoise.cs` already holds the measured range the roughness table is used to: 1 to 15 um,
with the comment that "a concrete slab's 0.5 mm Ra is its trowel marks, not the asperities that rub." The sliding
law clamps to that range; the solver's rolling profile does not.

**The lab's before table.** All 23 cases are the committed solver: dB at 1 m for the loudest second (the stage 2
table above has the same before figures, with the floor share, ring and cost). The loudest cases are the steel rolls
on concrete and the suspended slab, 100.2 dB for the pipe on the suspended slab, 99.6 for the pipe on concrete, 96.2
for the bar on concrete; the dragged cases are 36.9 to 71.2. The before table is kept in
`~/.cache/openfps-build/contact-level/scratch/before/table.txt`, with the game-level files beside it.

**Brackets, and the term.** The brackets were run with environment multipliers in trial copies of
`ContactSolver.cs` and `SurfaceProfile.cs`, then reverted; none is in the tree. On case 11 (steel pipe rolled on
concrete) the committed before is 99.6 dB; the bracket build's baseline was 100.2 dB, a 0.6 dB difference from a
semantic no-op in the trial code that was not explained, so the bracket figures below are from their own 100.2 dB
baseline.

| bracket | case 11 dB | change |
|---|---:|---:|
| none | 100.2 | 0 |
| support loss through the floor (`ItemModes.SupportLoss`, the drop's rule) | 87.9 | -12.3 |
| floor profile amplitude x 0.5 | 93.5 | -6.7 |
| floor profile amplitude x 0.1 | 84.3 | -15.9 |
| contact stiffness x 0.1 / x 10 | 93.9 / 105.7 | -6.3 / +5.5 |
| Hunt-Crossley damping x 4 | 93.4 | -6.8 |
| contact force cap x 0.3 of the weight | 95.6 | -4.6 |
| contact force cap x 3 / x 1 of the weight | 85.6 / 57.9 | -14.6 / -42.3 |
| body radius x 0.316 / floor radius x 0.316 | 90.2 / 100.2 | -10.0 / 0 |
| tilt x 10 / jerk off | 98.9 / 100.2 | -1.3 / 0 |
| roll-off 2.5 mm instead of 25 mm | 98.8 | -1.4 |
| finest content held to 15 um RMS | 86.5 (from the support build's 88.9) | -2.4 |
| whole profile held to 15 um Ra | 78.6 (with support loss) | -21.6 from 100.2 |

What the brackets say. The contact's stiffness, damping, force limit and the long waves (the roll-off) are not the
level: each moves it 0 to 7 dB, and the force limit that would reach the source (one to three weights) is a fitted
cap, not a law. The floor/thing split and the body's radiation are second order (10 dB for the body radius, none for
the floor radius). The modes' loss through the floor is a real missing law, the same one the drops take: it lowers
every steel case by 0.5 to 12 dB (the pipe on concrete 99.6 to 88.9, the bar on concrete 96.2 to 83.8, the slowly
rolled bar 87.1 to 75.4, the bar dragged on concrete 71.2 to 61.9). It is not enough and it is not the term; the
plastic box on concrete even rises 2.6 dB (60.4 to 63.0) because the changed modal phase moves the contact, a sign
that the loss is not the lever. The term is the floor profile's amplitude: scaling the whole profile by 0.1 lowers
the pipe 15.9 dB, and holding it to the measured contact-scale roughness lowers it to 78.6, within 13 dB of the
trolley's 66 dB free-field and 8 dB over it once the steel item's own radiation against the trolley's plastic wheel
is allowed. Holding only the finest content to 15 um lowers it 2.4 dB, so it is the 12.5 to 25 mm waves, not the
finest bumps, that carry the hops.

**The stop.** The solver's profile is the material table's Ra: `slab on the ground` is 0.5 mm Ra with a 25 mm
roll-off, Rq 0.625 mm, and a steel item's relative profile is about that Rq. The measured polished concrete profile
is +/-0.05 mm, Rq of the order of 0.02 mm, ten to thirty times finer, and the measured smooth trolley is about 70 dB
Ln, not 96 to 100 dB. The only bracket that comes near the source is the contact-scale roughness, the 1 to 15 um
range ContactNoise already uses. That is a material question: the declared 0.5 mm is a broom or trowel finish, not the
asperities a rolling contact feels. The handoff says: if the honest answer is that a material's declared roughness is
wrong, do not change the material table; report it with its source and stop. That is what this section does. The
support loss is a real law and should go in with the material decision, but alone it leaves the loudest steel rolls
18 to 24 dB over the trolley and the dragged concrete cases 6 to 7 dB under the chair, so it was not committed as
the fix.

**Before, brackets and the sourced figures.** The after column is the shipped solver: no rule was applied, so it
equals the before. `support` is the support-loss bracket above, `15 um` the whole-profile bracket; both are
measurements, not the code. The source column uses the chair's 69 dBA at 1 m (A-weighted, over a reflecting floor)
for the dragged hard-floor cases and the trolley's 66 dB at 1 m (unweighted, Ln - 4) for the rolled concrete and
suspended-slab cases; the solver's table is unweighted dB at 1 m, so the chair comparison is a bound with the
weighting stated. The difference is the 15 um bracket against the source.

| case | before | after | support | 15 um | source | 15 um - source |
|---|---:|---:|---:|---:|---:|---:|
| wooden block dragged on wood | 40.5 | 40.5 | 40.5 | 40.5 | — | — |
| plastic box dragged on wood | 42.3 | 42.3 | 42.3 | 42.3 | — | — |
| steel bar dragged on wood | 36.9 | 36.9 | 36.1 | 36.1 | — | — |
| steel bar rolled on wood | 74.9 | 74.9 | 74.0 | 74.0 | — | — |
| steel pipe rolled on wood | 74.0 | 74.0 | 73.3 | 73.3 | — | — |
| glass bottle rolled on wood | 69.0 | 69.0 | 68.5 | 68.5 | — | — |
| wooden block dragged on concrete | 63.0 | 63.0 | 63.0 | 45.8 | 69 | -23.2 |
| plastic box dragged on concrete | 60.4 | 60.4 | 63.0 | 47.1 | 69 | -21.9 |
| steel bar dragged on concrete | 71.2 | 71.2 | 61.9 | 41.2 | 69 | -27.8 |
| steel bar rolled on concrete | 96.2 | 96.2 | 83.8 | 74.4 | 66 | +8.4 |
| steel pipe rolled on concrete | 99.6 | 99.6 | 88.9 | 78.6 | 66 | +12.6 |
| glass bottle rolled on concrete | 91.1 | 91.1 | 83.8 | 74.3 | 66 | +8.3 |
| wooden block dragged on carpet | 69.6 | 69.6 | 69.6 | 37.9 | — | — |
| plastic box dragged on carpet | 68.5 | 68.5 | 68.5 | 34.9 | — | — |
| steel bar dragged on carpet | 59.5 | 59.5 | 58.2 | 39.7 | — | — |
| steel bar rolled on carpet | 81.6 | 81.6 | 80.6 | 57.7 | — | — |
| steel pipe rolled on carpet | 79.3 | 79.3 | 78.7 | 57.9 | — | — |
| glass bottle rolled on carpet | 73.5 | 73.5 | 73.8 | 54.5 | — | — |
| steel bar rolled slowly on concrete | 87.1 | 87.1 | 75.4 | 65.2 | 66 | -0.8 |
| wooden block dragged on suspended slab | 70.6 | 70.6 | 70.6 | 52.6 | 69 | -16.4 |
| plastic box dragged on suspended slab | 66.9 | 66.9 | 67.6 | 49.9 | 69 | -19.1 |
| steel pipe rolled on suspended slab | 100.2 | 100.2 | 90.1 | 79.6 | 66 | +13.6 |
| glass bottle rolled on suspended slab | 92.6 | 92.6 | 84.3 | 75.1 | 66 | +9.1 |

The table says the drags were not the complaint, but the chair is the only dragged figure and it is A-weighted
while the solver's level is not, so the before and support columns are a bound, not a like-for-like check; the 15 um
clamp's dragged concrete cases are 22 to 28 dB below even that bound and its carpet cases 20 to 35 dB below their
before. The rolls are 20 to 34 dB over the trolley. The support loss closes 6 to 12 dB of that; the contact-scale
roughness closes it to 1 to 14 dB, with the remaining few dB the difference between a steel bar or pipe and the
trolley's plastic wheel. One Ra cannot be both the trowel form the drag rides and the fine asperities the roll
feels.

**Cost.** No rule shipped, so every case's cost is the before cost in the stage 2 table; the 23 cases stay 1.0 to
8.1 s for five seconds of sound. The support and 15 um brackets each add 0.0 to 0.3 s (the same solver loop; the
clamp changes the profile's curvature, not the loop's length). The term's fix would not need a new pass.

**Renders.** None for the ear: no case moved in the shipped code, so there is no after beside a before and no folder
gain to state. The support bracket's game-level files are in
`~/.cache/openfps-build/contact-level/scratch/support-renders` for the measurements above; they are not a shipped
change and have no README. The committed before files stay in `~/.cache/openfps-build/contact-level/scratch/before`.

**Tests and guards.** No new test: there is no rule to pin, and a test of a bracket would pin the table's declared
roughness, which is the question. The committed solver's tests pass: `ContactSolverTests` 9 of 9, and the guard
runs below. The full guard list and the replays (each named, plain and with `DOTNET_PROCESSOR_COUNT=4`) pass:
`ContactSolverTests`, `ContactNoiseTests`, `MaterialContactTests`, `UnderfootMaterialTests` 24; `MaterialNameTests`,
`MaterialStrikeTests`, `BodyContactsTests`, `LayersInContactTests` 97 (3 skipped Steam Audio); `DroppedThingsTests`,
`DroppedItemBeaconTests`, `ItemShapeTests`, `HeldItemTests` 49; `LibraryBoundaryTests`, `EnginePackagesTests`,
`PhysicsBoundaryTests`, `RenderFingerprintTests` 61; `EmitterStreamReplayTests`, `SpokenLinesReplayTests`,
`VoiceIdBandTests`, `VoiceRegistryTests`, `VoiceStopTests` 73; `BinauralStagesTests`, `ReverbBusPanningTests`,
`ModelKindTableTests`, `OneConstantPerLawTests`, `MapScopedStateTests` 45; `WorldWireBytesTests`,
`EnvironmentWireBytesTests`, `RicochetTableTests` 8; `DrivingReplayTests` 6 and 6; `RailReplayTests` 2 and 2;
`MovementReplayTests` 20 and 20; `PhysicsCrossMachineTests` 8 and 8. No file was added, so the boundary surveys and
their ratchets are unchanged.

**What is left.** Done in section 10: the finish is the build's. The material table's concrete roughness, or a floor-build field that says which finish a floor
has; then the support loss and the contact-scale profile can go in together and the rolled cases can be rechecked
against the trolley. Until then the shipped solver's rolls on concrete are 20 to 34 dB over the measured trolley,
and the support loss alone is not a fix. Nothing in the game changed; the wire hash is still cb5d52b54ec8 and the
door fingerprint d163818bf3ff.

## 10. The level as built (2026-12-03)

Cody, 2026-12-01: the levels are "a bit loud" and come down to a sourced figure, not by ear. Section 9 stopped at the
material table; the answer is that the finish belongs to the build, not to the material, so the table is unchanged.
Three laws and one fault went in, and the lab gained the one case with a measurement beside it. Nothing in the game
calls the solver yet, so nothing the game plays changed.

**The finish is the build's.** A slab's surface is what was done to it while it set: trowelled indoors, broomed
outdoors (ACI 302.1R-15, Guide to Concrete Floor and Slab Construction). `FloorBuild` gains `FinishRaMm` and
`RoughnessMm`; with no finish the floor keeps its material's Ra. `FloorBuild.TrowelledRaMm` is 0.005 mm, read from
Edwards et al.'s measured interpenetration profile for their polished slab (Fig. 11a, about 6 um RMS). The table's
0.5 mm stays as concrete's own, the broom's, and the outdoor slab keeps it.

**A thing feels both faces.** The profile under a thing is the two surfaces' roughness summed in power,
sqrt(floor^2 + item^2) Ra (Edwards et al., eq. 1), as ContactNoise already sums them. The things' own Ra are the table's:
wood 0.01 mm, plastic 0.0008, metal 0.0016, glass 0.00001.

**What the floor takes from a thing on it.** Each of the thing's modes now loses into the floor what a dropped thing's
does, `ItemModes.SupportLoss`, the drops' law. The floor's 24 modes cannot carry that loss themselves. Without it a
steel bar's own 0.0002 lets the friction build its ring: the bar dragged on trowelled concrete reached 85.7 dB.

**A fault: the plate's modal mass.** A plate mode's shape is 2 sin sin, whose mean square is one, so its modal mass is
the whole plate's, as the joists' sqrt 2 sin already carried the whole joist. The code had a quarter of it, so every
slab and deck answered four times too freely. Only the solver and the lab use `FloorBuild.Modes`; the drops do not.

**Edwards et al.'s trolley.** The lab's last case is their measured configuration (arXiv:2105.04365, Tables 2 and 3):
a smooth plastic wheel, 50 mm radius, 35 mm wide, E 0.2 GPa, 1,428 kg/m3, Poisson 0.3, their damping ratio 0.4 as a
loss of 0.8, carrying half of the trolley's 7 kg and the 10 kg added load, at 0.9 m/s over a 100 mm slab 3 m
square, trowelled. Its floor's level at 1 m is turned into their normalised level: the solver's floor pressure is the
power of both faces, Lw = Lp + 11 over a sphere; the room below hears one face, -3; Ln = Lw - 10 log(A0 / 4) with
A0 = 10 m2, -4; two wheels, +3. So Ln = Lp + 7. The floor reads 69.0 dB at 1 m, Ln 72.9 dB against the measured
70 dB (Fig. 9a, read to +/-2 dB). The slab's own loss near 250 Hz is 0.24 against their measured mean 0.32, about
1.2 dB of the 2.9. Without the mass fix the trolley's Ln was 81.3.

Section 9 compared the rolls with "66 dB free field", Ln - 4. That ignored that the solver's floor level counts both
faces of the slab; the like-for-like conversion is the one above.

**The table.** dB at 1 m, the loudest second, unweighted unless marked. `no mass` is the after without the mass fix,
`no support` without the support loss. `off` is the share of the time the thing was off the floor, `share` the floor's
level over the thing's. The before is the committed solver of section 9.

| case | before | no mass | no support | after | dBA | off % | share |
|---|---:|---:|---:|---:|---:|---:|---:|
| wooden block dragged on wood | 40.5 | 40.5 | 40.2 | 43.1 | 34.0 | 0.0 | 17.9 |
| plastic box dragged on wood | 42.3 | 42.3 | 41.9 | 40.8 | 34.4 | 0.0 | 21.7 |
| steel bar dragged on wood | 36.9 | 36.1 | 36.3 | 33.9 | 26.6 | 0.0 | 17.8 |
| steel bar rolled on wood | 74.9 | 74.0 | 73.6 | 69.6 | 65.0 | 0.0 | 13.8 |
| steel pipe rolled on wood | 74.0 | 73.3 | 73.6 | 69.6 | 65.0 | 0.2 | 8.1 |
| glass bottle rolled on wood | 69.0 | 68.5 | 68.6 | 63.1 | 58.2 | 11.0 | 11.4 |
| wooden block dragged on trowelled concrete | 63.0 | 40.7 | 39.1 | 39.0 | 29.0 | 0.0 | -12.3 |
| plastic box dragged on trowelled concrete | 60.4 | 42.9 | 39.7 | 39.2 | 34.5 | 0.0 | -17.5 |
| steel bar dragged on trowelled concrete | 71.2 | 39.0 | 85.7 | 38.4 | 37.9 | 0.0 | -15.6 |
| steel bar rolled on trowelled concrete | 96.2 | 72.9 | 86.2 | 72.8 | 72.9 | 51.7 | -22.7 |
| steel pipe rolled on trowelled concrete | 99.6 | 77.1 | 88.8 | 77.1 | 77.2 | 55.9 | -30.5 |
| glass bottle rolled on trowelled concrete | 91.1 | 73.8 | 82.7 | 73.3 | 74.1 | 74.8 | -40.5 |
| wooden block dragged on carpet | 69.6 | 69.6 | 58.2 | 58.2 | 40.3 | 2.7 | 8.9 |
| plastic box dragged on carpet | 68.5 | 68.5 | 54.1 | 54.1 | 31.3 | 6.0 | 15.1 |
| steel bar dragged on carpet | 59.5 | 58.2 | 54.3 | 46.5 | 30.1 | 0.0 | 13.6 |
| steel bar rolled on carpet | 81.6 | 80.6 | 71.3 | 70.4 | 44.2 | 40.4 | 18.8 |
| steel pipe rolled on carpet | 79.3 | 78.7 | 69.1 | 68.4 | 41.8 | 42.5 | 19.5 |
| glass bottle rolled on carpet | 73.5 | 73.8 | 59.7 | 59.4 | 35.8 | 63.7 | 20.0 |
| steel bar rolled slowly on trowelled concrete | 87.1 | 64.7 | 80.8 | 64.0 | 63.9 | 9.1 | -21.3 |
| wooden block dragged on trowelled suspended slab | 70.6 | 47.1 | 42.6 | 41.6 | 31.5 | 0.0 | -6.7 |
| plastic box dragged on trowelled suspended slab | 66.9 | 43.3 | 41.0 | 39.8 | 34.7 | 0.0 | -16.6 |
| steel pipe rolled on trowelled suspended slab | 100.2 | 77.2 | 88.1 | 77.0 | 77.1 | 55.6 | -19.3 |
| glass bottle rolled on trowelled suspended slab | 92.6 | 73.4 | 82.8 | 74.0 | 74.8 | 75.1 | -31.0 |
| wooden block dragged on broomed slab | new | 62.7 | 56.3 | 59.1 | 49.9 | 40.1 | -7.8 |
| plastic box dragged on broomed slab | new | 60.1 | 58.4 | 56.0 | 50.6 | 64.0 | -9.7 |
| steel pipe rolled on broomed slab | new | 89.1 | 98.6 | 88.4 | 86.9 | 92.8 | -30.8 |
| glass bottle rolled on broomed slab | new | 82.8 | 90.6 | 83.2 | 83.7 | 95.7 | -39.3 |
| trolley wheel rolled on the test slab | new | 77.2 | 70.6 | 69.0 | 52.6 | 0.0 | 19.1 |

**What moved what.** The finish is the big lever on concrete, about 22 dB. The support loss takes 9 to 14 dB off steel
on concrete and is the main lever on carpet, 10 to 14 dB. The mass fix takes up to 8 dB (the bar on carpet) and
6.6 dB off the trolley's floor. The wood cases cross a step in the roll-off: their relative roughness is 10.1 um,
just over the 10 um where ISO 4288's cut-off goes from 2.5 to 8 mm, and their rolls fell 4 to 5 dB with it.

**Cost.** The 28 cases take 1.0 to 6.0 s to solve five seconds of sound, as before: the laws change the figures in
the loop, not its length.

**Findings, reported and not tuned.**
- The drags on trowelled concrete are 29 to 38 dBA, 10 to 40 dB under section 9's chair. The chair is a power level in
  a reverberation room with stick-slip and the legs' impacts, so it is a bound, not a like-for-like figure.
- The trolley's spectrum is the wrong shape. Against Fig. 9a it is 15 to 25 dB hot at 80 to 125 Hz, the 8.5 kg
  wheel's contact resonance on a 0.2 GPa tyre, and 10 to 20 dB short above 250 Hz. The floor's mode cap is not the
  cause: 96 modes gave 2 to 4 dB more at three times the cost and was not kept. The paper's damping ratio 0.4 is
  their model's fitted value, not a measurement.
- The ISO 4288 cut-off step makes the level jump where an Ra crosses 10 um.
- Steel things still leave a 5 um floor 50 to 75 % of the time when rolled. The trolley's plastic wheel does not.
- Carpet still has no pile of its own; its modulus is the later law Cody chose (section 6).

**Tests.** `ContactSolverTests` gains four: a floor feels its finish and the thing its own face; a plate mode carries
the whole plate; a steel bar dragged on a trowelled slab stays under 47 dB at 1 m (33.5 with the support loss, 60.3
without, within that test's second); and the trolley's Ln is 65 to 75 dB (81.0 without the mass fix). Each fails
with its law taken out.
The guard list passes, 192; the sweep by subject (the contact, drop, material and item shape classes) 169, with 3
Steam Audio tests skipped; `DrivingReplayTests`, `RailReplayTests`, `MovementReplayTests` and
`PhysicsCrossMachineTests` 36, plain and with `DOTNET_PROCESSOR_COUNT=4`. Five builds at 0 warnings. No file was
added, so the boundary surveys are unchanged.

**Renders.** Before in `~/.cache/openfps-build/cl2/before`, after in `~/.cache/openfps-build/cl2/after` (log.txt
beside them), with `no-mass` and `no-support` for the attribution; all at game level, no folder gain.

The wire hash stays d360396bba75 and the door fingerprint d163818bf3ff: no file of OpenFPS.Acoustics or of the door
models changed. Next is stage 7, the delivery: a contact message on the wire and the client's solvers off the
placement thread.

## 11. Stage 7 planned: delivery, with things a player pushes (2026-12-04)

Cody, 2026-12-04: "shopping carts and related first", before the ship. The cart is the first use of the delivery
because it is all four of the solver's cases at once: each caster rolls over the floor, the frame and the wire basket
answer as one body, what is in the basket rests on it and hops off it, and a swivel caster that flutters is a stick
and release of its own. Nothing in the game is pushed by a player today: the push mowers drive themselves along
tracks (docs/YARD_MACHINES.md), and an item body only falls and stops (PHYSICS_BOUNDARY 18.11).

**What is built and what is missing.** The solver rolls one round thing along a line under one load
(`ContactSolver.Roll`), with its lanes across one point. A cart needs several contacts under one body: four casters
at two places along it and two across, each its own wheel of tread on a hub, all driving the frame's modes, and the
basket's contents as further contacts on the frame's surface. `BodyWorld` has boxes, spheres, capsules and meshes,
no joints, and no way to push a body but to set its velocity. No wire message carries a lasting contact.

**The steps.** Each is one session or less; the lab steps first, as every stage before.

1. **A cart in the lab.** The solver gains a carrier: one body standing on several wheels, each wheel a rolling
   contact with its own tread and its own profile track, all loading the body's modes where they stand. A cart is
   a parts list in data (the frame and basket as steel wire, the casters' tread, radius, width and trail, fixed
   or swivelling, the empty mass), from a maker's published sheet. The contents are things resting on the
   basket's floor, each a contact against the frame's motion, so a tin hops and lands as the cart goes over a
   joint in the paving. Rendered at game level: pushed at a walk over a shop's trowelled floor, a car park's
   broomed slab, a tiled floor and a pavement's joints, empty and with a load. Checked against Edwards et al.'s
   trolley (section 10) for the floor and against a published level for a pushed cart where one is found.
   Lab and `OpenFPS.Sound/Core` only; nothing heard in the game, wire hash unchanged.
2. **The swivel caster.** A swivelling wheel trails its pivot, and above a speed it flutters: the shopping cart's
   wobbly wheel. The law is the towed wheel with an elastic tyre and its delay (Takács and Stépán, Vehicle System
   Dynamics 47 (2009) and 50 (2012), open on the authors' pages): stable below a speed set by the trail, the tread's
   relaxation length and the pivot's friction, a limit cycle above it, and each swing a slip across the floor that
   the solver hears as a scrape. Lab, rendered at a walk and a run. After 1.
3. **The cart as a body.** `BodyWorld` gains a force (`AddForce` at a point, applied over the next steps), and
   `OpenFPS.Physics` a pushed thing's step: the body is the cart's box in the Jolt world, so it meets walls, items,
   people and cars as everything else does; each caster pushes up from the floor under it and sideways by its
   slip, a fixed caster resisting sideways, a swivelling one turning to trail (step 2's law at 120 Hz). The hand is
   the solver's hand, a spring and damper from where the person holds it. Tests: pushed straight it goes straight;
   it turns about its fixed axle; it rolls down a ramp and stops against a wall; let go, it rolls on and stops by
   its rolling resistance. Wire hash moves (Physics). Beside 1 and 2: different files.
4. **Taking hold.** On the server a cart is an entity of its parts list, stepped by step 3. Beside a cart, E takes
   its handle and E again lets go, as E gets into a seat; walking pushes, and the person is held back by what the
   cart will not do (a wall, a kerb). The server sends each caster as a wheel already is for a vehicle
   (`EntityState.Wheels`: load, speed, slip, surface), with the swivel angle appended to `WheelState`. Wire hash
   moves; the server and the Windows client go out together. After 3.
5. **The client hears it.** For the few carts nearest the listener, the client builds step 1's carrier off the
   placement thread (`VoiceBuilds`) and feeds it each tick from the wheel states; farther carts get today's laws.
   `PlacementThread.Heavy()` marks the build. Needs Cody's ear in the game. After 1, 2 and 4.
6. **Where carts are.** A rule in the place generators: a shop that sells food has carts in a bay by its door and a
   car park's cart shelter, so Magnolia's and Albany's supermarkets get them from their OpenStreetMap tags, and the
   city's parking garage a few. Generated, never hand-placed. After 4.
7. **The rest as data.** A pram (four wheels, swivelling front pair, a sprung body, a soft load), a two-wheeled hand
   truck (tipped back onto its wheels, the load on the nose plate), a wheelie bin (two wheels, tipped back, a hollow
   plastic shell that booms), a flat-bed trolley, a luggage trolley, a hospital bed. Each a parts list; nothing new
   in the code unless a part needs a law the cart did not.

The loose things' lasting contacts (a box dragged, a barrel rolled) are the same delivery's second use: the contact
message Cody chose, for an item body that slides or rolls. They follow the cart, since the cart's wheels already have
the vehicle's channel.

**Decisions (Cody, 2026-12-04: yes to all three).**
1. A cart's casters go on the wire as a vehicle's wheels do (`EntityState.Wheels`, the swivel angle appended), not
   as the contact message: a wheel is a wheel, and the client already reads wheel states each tick. The contact
   message stays for loose items.
2. Taking hold: E beside a cart takes the handle, and E again lets go.
3. While you hold a cart you can still run, at the cart's own pace: running pushes it harder, and the casters
   flutter, as they do.

## 12. Step 1 as built: a cart in the lab (2026-12-04)

`CarrierSolver` is section 11's carrier, and `AudioLab --cart` renders it. Lab and `OpenFPS.Sound/Core` only:
nothing the game plays changed, and the wire hash is unchanged.

**The cart.** `PushedBuild` is a pushed thing's parts list; `PushedBuild.ShoppingCart` is Wanzl's ELT7/130 from
their brochure: 984 x 592 x 1,095 mm, 131 litres, 21.0 kg, four swivelling 125 mm castors with rubber treads on
plastic wheels, Tente's 32 mm tread for the width. The basket's 4 mm wire at a 25 mm pitch, the chassis tube, the
wheel's and fork's masses, the trail, the swivel's 0.2 mm play and where the castors stand are estimates, marked so in
the code. The basket's floor then weighs 3.5 kg and the frame without its castors 19.4 kg.

**Floors in pieces.** `FloorBuild` gains `FloorJoints`: a square grid of pieces at a pitch, each at its own level
within the step a laying standard allows between neighbours, the joints between them a width and a depth below the
lower edge. Tile lippage is ANSI A108.02's 0.8 mm for joints under 6 mm; flags take 2 mm with recessed joints, from
a UK paving specification (BS 7533 itself was not found open); a sawn slab's cuts have no step. The profile track
under each wheel carries the joints as it carries the finish, so ContactSolver's floors could have them too.

**The frame.** One rigid body in heave, pitch and roll, its inertias a box's, standing on four wheels. Its modes are
two families. The chassis is a free-free tube carrying the rest of the cart, so its modes are lowered by the square
root of what it carries over its own mass: 83 Hz to 4 kHz at a modal mass of 16 kg. The basket's floor is a wire grid
simply supported at the chassis, a plate whose bending stiffness is one wire's per pitch: 51 to 272 Hz at 3.5 kg, and
still at the wheels. The air passes through a grid, so it is heard through the wires' own area as line dipoles (Fahy,
Sound and Structural Vibration, section 4.5), not as a panel. The welds add a loss of 0.005 (Cremer and Heckl's range
for built-up structures).

**A wheel.** Each castor is a wheel that moves up and down under its swivel. The tread meets the floor as
ContactSolver's roll does, in lanes across its width over the floor's own profile and joints, loading the floor's
modes where it stands; the wheel's own modes are its plastic hub's. The swivel is a steel ball race with play: the
frame's weight closes it, and when a bump throws the frame up faster than the wheel follows, the wheel drops through
the play and knocks as the frame comes back down. The knocks are counted.

**What rides in it.** A thing in the basket rests on a Hertz contact against the wire, the wire's radius against
the thing's face, and rings in its own modes (`ItemModes.Body`). It leaves the wire when the frame drops away faster
than it can follow and lands again; the landings are counted. The lab's load is a 450 g tin and a filled 75 cl wine
bottle lying down, each `ItemShapeKind.Shell`, the closed thin shell, not `Tube`'s open pipe: as a tube the tin's
0.2 mm wall bent by centimetres under its own weight.

**Two faults found on the way.**
- A cart let down at its lowest wheel pressed the other swivels millimetres into their races, about 900 kN, and the
  solve ran away on the jointed floors. It is now let down on the least-squares plane through what each wheel would
  stand on, then settled.
- The tin's ring modes put about two grams under a steel contact as stiff as 6.5e9 N/m^1.5. Stepped as ContactSolver
  steps its modes, with the force held through the step, a mode moves a little ahead of the contact and gains energy
  every step; the loaded cart standing still chattered at 81 dB with 5,467 landings in four seconds. Two changes fix
  it: the contacts' damping is solved implicitly against how much each side yields at that point (its inverse mass,
  rigid and modal), and the carrier's modes take each step's force as a kick to their speed before they turn, which
  is symplectic and keeps the energy. Standing still the loaded cart is now 17 dB at a metre in its loudest second,
  what is left of being let down, and under 10 dB after half a second. ContactSolver keeps
  the held step and is bit-identical.

**Levels.** Pushed at 1.2 m/s for 4 s, loudest second at 1 m, unweighted:

| Floor | Empty | Knocks | Loaded | Landings |
|---|---|---|---|---|
| Trowelled shop slab | 53.4 dB | 0 | 57.0 dB | 26 |
| Broomed car park, saw cuts at 3.6 m | 80.5 | 477 | 90.2 | 3,122 |
| Porcelain tiles, 600 mm, 0.8 mm lippage | 75.6 | 102 | 77.8 | 6,345 |
| Paving flags, 600 mm, 2 mm lippage | 80.5 | 449 | 90.6 | 2,749 |

On the smooth shop floor the cart is quiet and the tin barely lifts. On the rough floors the frame carries it (73 to
79 dB of it, the floor 58 to 69, the wheels 34 to 41), and the knocks are its texture. Loaded, the tin and bottle
rattling on the wire add 2 to 10 dB.

**Against a measurement.** On Edwards et al.'s slab (100 mm, 3 m square, polished, over a room; section 10), the
empty cart's floor term is 55.8 dB at 1 m, about 60 dB as their Ln by the trolley test's conversion, against their
measured 70 dB for a 17 kg trolley on smooth plastic wheels of 0.2 GPa. The tread is the difference: with the
registry's plastic (2.5 GPa) in place of rubber (0.02 GPa) the same cart's floor reads about 79 dB Ln. Their wheel's
modulus is the geometric middle of the two, and so is their level (69.5 against 70). No published level for a pushed
shopping cart was found.

**Left for later.** The swivels do not turn yet (step 2's flutter); the cart goes straight. The level on the rough
floors is the frame's, from an estimated wire and tube, and is not measured anywhere; Cody's ear decides it. The tin
is a shell lying on its side in one place, its contact one point.

## 13. The cart as wire: loose panels, the wire's own radiation, the push and the fill (2026-12-04)

Cody, 2026-12-04, on section 12's renders: "too deep ... there isn't really any base at all to the carts in real life
just the clattering of the metal really"; the bottle "rings like a bell"; the flap where a child sits "clangs around
as you walk", and in a car park a cart "shouldn't sound quiet and smooth". Lab and `OpenFPS.Sound/Core` only, as
section 12.

**Recordings.** Six recordings of carts pushed outdoors, from Freesound, for analysis only (kyles 453553, enric592
185729, ryanlouis 366983, Sonicorchestra 434885, Twiggie2000 366131, Robinhood76 389391). Over the whole of each file
five put 4 to 27 % of their energy under 500 Hz and 11 to 58 % over 5 kHz, their loudest octave 2 to 8 kHz and their
centroid 2.6 to 6.8 kHz; the sixth, close to a cart on a hollow ramp, is 77 % under 500 Hz. Section 12's cart put 9 to
14 % under 500 Hz and 0.2 % over 5 kHz on the rough floors, and over 90 % under 500 Hz on the quiet ones, its centroid
150 Hz to 1.6 kHz.

**A wire is a line, not a ball.** Section 12 heard every frame mode through `ItemModes.Dipole`, a compact body's
efficiency, (ka)^2 / (1 + (ka)^2). A wire shaken across itself is a two-dimensional dipole: the air slips round it in
the plane, and its efficiency over its projected area is pi^2 (ka)^3 / 4, levelling at one (Morse and Ingard,
Theoretical Acoustics, section 7.3). At 100 Hz on a 2 mm radius that is a hundredth of the ball's. The basket floor,
the chassis tubes and the loose panels now radiate by it (`CarrierSolver.Wire`). This is most of the bass gone.

**Loose panels.** A nesting cart has three panels that hang with play (`LoosePanel`, `LooseSeat`; estimates, none
published): the back gate, 520 x 400 mm and 2 kg, hung in loops round the top rail and leaning 5 degrees onto its
stops; the child seat's flap, 400 x 220 mm and 0.8 kg, hung in loops on the handle's rail and lying 10 degrees on the
gate; the tray under the basket, 700 x 420 mm and 1.5 kg, lying in its brackets. Each seat is a gapped steel contact,
the wire's radius on wire, which a panel's weight closes; a leaning panel presses its stop with half the sine of its
lean of its weight and moves there as a third of its mass. A seat moves along its normal as one rigid coordinate under
the contact and the panel's weight, and when the frame drops away or is shoved under it the contact opens and closes
again: a rattle, counted. Each panel rings in every mode of its own wire grid up to where a bending wave is a pitch
long (Mead's periodic beam) or `ItemModes.MaxHz`, simply supported shapes standing for the panel's: past a few
kilohertz they overlap and the knock is a clatter, not a note. The flap's stop is on the gate, so the flap knocks on
the gate as the gate knocks on the frame.

**The push.** A cart is not a heave alone: a bump also shoves it back against the hand. Each tread lane's force on the
floor's slope under it, the height change over what the cart moves in a step, pushes the cart along; the hand holds it
as a spring and damper, 500 N/m and 20 N s/m, an arm's stiffness and viscosity at rest posture (Mussa-Ivaldi, Hogan
and Bizzi 1985; Tsuji et al. 1995). The surge is what shoves the gate and flap along their normals, and its jerk is
heard with the rest of the whole body's.

**The fill.** A full bottle is not an empty one. Liquid inside a shell moves with the wall as an added mass of rho a /
n per square metre for ring order n (Lamb, Hydrodynamics, section 68; Junger and Feit, chapter 9), 2 fill / n over the
wall; each mode's order is read from its note over the lowest by the thin ring's law. Each ring mode's note falls by
the root of one plus that over the shell's mass, and its modal mass rises by it. A thing in the basket also takes
`JointLoss` for its dry joint on the wire. The wine bottle's lowest ring (n = 2) falls by the root of 2.5, from about
1.9 kHz to 1,174 Hz, and in the basket its loss is its own 0.0015, the support's and the joint's 0.005; the tin's 0.2
mm wall carrying 400 g falls by a factor of three, to 107 Hz: a clunk, not a bell.

**What it cost.** The gate has 304 modes, the flap 121 and the tray 368; each step the frame's points load only the
modes that move there (`ModalBody`, bit-identical), which took a render from 138 s to about 45 s in Debug for 5 s of
sound. In Release on one core the loaded cart on the shop floor took 36.4 s for its 5 s; with the shapes packed by
point and by mode, the modes stepped four at a time, every point of the frame worked out in one pass and a contact
that is open loading nothing, it takes 14.9 s (about 3 s of it letting the cart down) and the file is the same to the
last sample. That is still about two and a half times slower than the sound plays, so step 5 cannot run this carrier
live as it stands.

**Levels.** Pushed at 1.2 m/s for 4 s, loudest second at 1 m, unweighted, with the share of each file's energy under
500 Hz and over 5 kHz; section 12's in brackets:

| Floor | Empty | Loaded | Under 500 Hz | Over 5 kHz | Rattles, empty |
|---|---|---|---|---|---|
| Trowelled shop slab | 53.0 dB (53.4) | 52.3 (57.0) | 28 to 30 % | 17 % | 1,413 |
| Broomed car park | 82.0 (80.5) | 81.3 (90.2) | 4 % (9) | 6 to 12 % (0.2) | 805 |
| Porcelain tiles | 71.6 (75.6) | 71.6 (77.8) | 6 to 8 % | 6 to 7 % | 2,084 |
| Paving flags | 83.0 (80.5) | 82.7 (90.6) | 5 % (14) | 6 to 9 % (0.2) | 699 |
| Edwards et al.'s slab | 56.5 | 56.7 | 72 to 74 % | 7 % | 1,418 |

On the rough floors the frame is still the loudest source (78 to 79 dB), the whole body's jerk next (77), the panels
70 and the floor 63 to 67. Its octaves now rise from -25 dB at 63 Hz to a peak at 2 kHz and fall to -15 at 16 kHz,
Twiggie2000's shape; the other four recordings peak an octave or two higher. On the quiet floors the low end that is
left is the floor's own slab and the whole body, at a level 30 dB under the rough floors'; Edwards et al.'s slab is a
drum over a room, and its 72 % is the slab. Loaded, the tin and bottle are 67 dB on the rough floors against the
frame's 78, where section 12's added 2 to 10 dB. The panels count more rattles on the smooth floors (1,400 to 2,100)
than on the rough (700 to 800); why is not yet traced.

**Left for later.** The basket floor is still driven only where it is loaded: its shapes are zero at the wheels, so
the empty basket's floor is never rung through its welds. A weld spring of about 3 E I / p^3, 4.8e5 N/m, between the
chassis and the basket as its own body would ring it; that is the next step if the empty cart is still too smooth. The
panels' sizes, masses and play are estimates; the lean angles are guesses at what a used cart's look like. The cart
is still an octave or two darker than most of the recordings: its loudest octave is 2 kHz, theirs 4 to 8 kHz.

## 14. Steps 2 and 7 as built: castors that turn, a frame that twists, and the other pushed things (2026-12-04)

Cody, 2026-12-04, on the cart with turning castors (3_swivel): "sounds great. the brightness can wait"; the
brightness and the weld spring of section 13 went to the backlog. Lab and `OpenFPS.Sound/Core` only: nothing the game
plays changed, and the wire hash (301607c2b810) and the door fingerprint (2d28dcef761d) are unchanged.

**The castor.** A swivelling castor turns about its kingpin and its wheel trails it. Its tyre's patch is a brush of
eight bristles, each laid down at the front where the floor is, bent as the wheel moves across, and carried back at
the rolling speed to leave at the rear (Pacejka, Tire and Vehicle Dynamics, chapter 3); the delay across the patch is
what lets a towed wheel shimmy (Takacs, Orosz and Stepan, Eur. J. Mech. A 28 (2009) 516). A bristle bent past what
friction holds slips, and that slip is a scrape. The patch's side force acts a trail behind the kingpin and turns
the wheel; the swivel race's friction, 0.0013 of the joint's load at the race's radius (SKF's thrust ball bearings),
holds the turn back. Sideways the kingpin rides on the fork's legs, each held square at both ends (12 E I / L^3), and
its head in the race's play; past the play the race's balls take it, and that knock loads the frame's modes where the
castor stands. Each tread lane is pushed down its own cross slope by its own force. The fork's legs, the race's
size and the tyre's depth are estimates, marked so in the code.

**The twist.** The first castors flew round at a run: the front wheel the cart rocked off carried 3 % of the weight
over flags, hung for tens of milliseconds, kept turning in the air and landed further round, hundreds of degrees in
a few seconds. A cart's frame is not rigid across its corners: the chassis twists, so all four castors stay on the
floor over uneven paving. The frame now has a fourth rigid coordinate, its twist, with the inertia of its mass spread
through the box of its length and width (M L^2 W^2 / 144) and the stiffness of its tube's torsion, G J times the
length of tube that twists (`PushedBuild.TwistingTube`, 0.34 m for the cart: the rails between the cross tubes). A
thing with no chassis tube (a bin) is its shell and does not twist.

**The hand on one axle.** A hand truck or a wheelie bin stands on one axle and the hand holds the rest of it up at
the handle: the hand carries the weight by the lever about the axle (about 47 % of it for both), and holds that place
as the same spring and damper as section 13's push, 500 N/m and 20 N s/m. Standing on one axle a thing has no pitch
of its own to fit, so it sets down level.

**Plates fixed to the frame.** A hand truck's nose plate, a bin's walls, a flat-bed's deck and a bed's platform are
plates on the frame (`BodyPanel`), simply supported (Leissa, Vibration of Plates), each with its modes' masses. The
frame shakes them where they are fixed; the wheels do not load them, since a wheel stands on the frame, not on a
plate. Each odd mode moves at the plate's own point by the share of its mass it carries, 8 / (pi^2 m n), and the frame
loads it there with that mass times its acceleration at the plate (Thomson, Theory of Vibration, section 5.3, base
excitation). A deck is also touched by what lies on it. A plate radiates as a plate from both faces, at most its 48
lowest modes. This was found the hard way: with the wheels loading them, a 2 mm platform's 6 Hz modes carried the
bed's weight and the bin's walls rang at 48 dB standing still.

**At a run.** The cart at 3 m/s with the twist, loudest second at 1 m, unweighted, and how far any castor turned:

| Floor | Walk, empty | Walk, loaded | Run, empty | Run, loaded |
|---|---|---|---|---|
| Trowelled shop slab | 53.1 dB, 0 deg | 52.2, 0 | 54.2, 0 | 53.7, 0 |
| Broomed car park | 81.1, 1.9 | 81.9, 1.8 | 87.0, 36.8 | 87.7, 28.5 |
| Porcelain tiles | 70.2, 0 | 70.4, 0 | 78.6, 0 | 77.7, 0 |
| Paving flags | 82.4, 1.2 | 82.2, 1.2 | 88.0, 47.9 | 87.9, 144 |
| Edwards et al.'s slab | 56.6, 0 | 56.7, 0 | 58.0, 0 | 57.4, 0 |

At a walk the twist moved the levels by a dB or less from 3_swivel. At a run the castors flutter over the rough floors
and knock in their races 2,400 to 3,000 times in 5 s. Once, loaded over flags, one castor swings 144 degrees and back;
whether a real castor does that over 2 mm steps at a run is not known, and it is left for Cody's ear.

**The other pushed things (step 7).** Six parts lists in `PushedBuild`, all their figures estimates, marked so: a
13 kg hand truck on two 250 mm wheels with a 5 mm steel nose plate; a 12.5 kg, 240 litre wheelie bin on two 200 mm
wheels with six 3.5 mm plastic walls; a 20 kg flat-bed trolley with a 2.5 mm steel deck, its handle pair swivelling;
an 11 kg aluminium pram with swivelling 180 mm front wheels; a 25 kg steel luggage trolley; and a 120 kg hospital bed
on four 150 mm castors with a steel platform. `AudioLab --cart build=KEY|all` renders them. At a walk, loudest second
at 1 m:

| Thing | Shop slab, empty | Car park | Tiles | Flags | Loaded on flags |
|---|---|---|---|---|---|
| Hand truck | 56.7 dB | 91.7 | 87.2 | 94.7 | 93.2 |
| Wheelie bin | 70.8 | 78.6 | 80.9 | 79.9 | 81.3 |
| Flat-bed | 53.3 | 79.6 | 73.3 | 80.3 | 91.5 |
| Pram | 53.8 | 71.4 | 65.4 | 71.6 | 82.8 |
| Luggage trolley | 54.9 | 80.6 | 75.9 | 80.1 | 92.5 |
| Hospital bed | 52.9 | 75.7 | 70.4 | 80.4 | 84.3 |

Standing, each is under 10 dB at a metre once it has settled. Two of them ring as single notes, and both come from
their plates' figures: the bin hums at 63 Hz on smooth floors, 20 dB over its neighbouring bands, where a wall's mode
meets the bin's bounce on its tyres; the hand truck's nose plate rings at its first mode, 402 Hz by Leissa's formula
for 5 mm steel. A real bin's walls are curved and ribbed, which would raise their lowest modes far above a flat
plate's; that is a shell's law, not yet here. The hand truck is the loudest thing over rough floors, its frame
hopping on two hard wheels. Nothing in this table is checked against a recording.

**Left for later.** The bin's walls as a curved shell; the deck driven by the tube's modes as well as the frame's
rigid motion; a recording of each thing pushed, to check its level. Then step 3, the cart as a body in the physics.

## 15. Step 3 as built: the cart as a body in the physics (2026-12-04)

Files: OpenFPS.Physics/BodyWorld.Forces.cs and PushedThing.cs (new), `PushedBuild.Body` in OpenFPS.Sound/Core, and
OpenFPS.Tests/PushedThingTests.cs. Nothing in the game makes a pushed thing yet; step 4 does. The wire hash covers
all of OpenFPS.Physics, so it moves from 301607c2b810 to 8284c768d4ba; the door fingerprint stays 2d28dcef761d.

**What the world gained.** `BodyWorld` can push a body at a point for the next step (`AddForce`), say how fast a
point of it moves, where its centre of mass is and its inverse inertia, and cast a ray that passes through one body,
so a thing's rays do not find the thing. A point's velocity is worked out here as v + w x (p - c): the binding's own
`GetPointVelocity` answered 4.2 m/s along x for a point 1 m along x of a body turning at about 0.4 rad/s about z,
where the answer is about 0.4 m/s along y. Damping read through it pumped energy in, and the first carts flew off the floor.

**The thing.** A pushed thing is its frame's box, dynamic in the Jolt world, so it meets walls, items, people and
cars as everything else does. Its parts list gives the box (`PushedFrame`) and its wheels (`PushedWheel`: where
each stands, its radius, whether it swivels, its trail, its tread and the tread's rolling figure). Before each step
`PushedThing.Push` adds what the wheels and the hands do:
- Under each wheel a ray finds the floor from above the wheel's patch, a trail behind its kingpin. The wheel pushes
  up as a spring and damper, as stiff as the step carries and critically damped; a tyre's own bounce is the
  sound's, not the body's. A kerb is met by the ray at once, so a wheel steps up it in a step rather than rolling
  onto its edge; that waits for a kerb in the game to be heard.
- Along its heading each wheel resists rolling by its figure times its load: soft rubber 0.06 (CasterHQ's table,
  the low end, on a smooth floor). A fixed wheel also resists sliding sideways, up to its tread's friction on the
  floor. Both are friction, solved together over the wheels by sequential impulses in eight rounds, so a cart at
  rest on a gentle slope stays and one let go stops.
- A swivelling castor gives nothing sideways and turns to trail its kingpin by section 14's law with a rigid tyre:
  tan(a/2) falls by exp(-v dt / trail) each step, exact at any speed.
- The hands are two arms, 0.2 m either side of the handle's middle (about half a shoulder's breadth, ANSUR II), each
  section 13's arm of 500 N/m. On one axle they also hold up what the axle does not, by the lever about it.

**Findings on the way.**
- A cart rests with 55 N on each front wheel and 47 N on each back one, not half and half: each castor's patch is
  its trail behind the kingpin.
- Pushed sideways at a standstill, a cart does not turn: its castors' rolling resistance on a 0.7 m lever holds it.
  A sideways push at the handle tips it at about m g (track / 2) / h, 37 to 47 N for the cart. A person steers a
  cart by twisting the handle with both hands as they walk, and the tests do so.
- With section 13's measured arm damping, 20 N s/m, a 21 kg cart behind a hand at 1.2 m/s is damped at a tenth of
  critical, and it surged to 1.9 m/s. The pair's damping here is critical for the thing's mass, 2 sqrt(k m). That is
  a choice, not a measurement: a person walking behind a cart holds it closer than a still arm does, and no figure
  for it was found. The sound's carrier keeps section 13's 20 N s/m, so no render changes.
- Behind its fixed axle the handle steers backwards: pushing the handle left swings the nose right. A person who
  carried the hands round their own curve took the cart onto its two outer wheels (0 N on the inner pair for two
  seconds) and turned it 26 degrees of 30. The person in the test follows the handle across their facing, as a
  person does, and twists it; the cart turns 27 to 33 degrees with every wheel on the floor and the fixed pair
  sliding under 0.02 m/s. Step 4 must hold the player the same way: across their facing they go where the handle
  goes.

**Tests** (six): a cart let alone stands on its wheels and they carry its weight within 2 %; pushed straight at a
walk for 6 s it keeps 1.08 to 1.32 m/s, drifts under 1 cm and turns under half a degree, its castors under one
degree; on a fixed back axle it turns 30 degrees, as above; let go on a 5 degree ramp it rolls to a wall and stops
within 5 cm of it, never more than 2 cm into it; let go at a walk it rolls on and stops within 15 % of v^2 / (2
C_rr g); a hand truck held still stands on its axle and the hand, the hand taking between a fifth and four fifths of
its weight. Two runs side by side give the same trace.

## 16. Step 4 as built: taking hold (2026-12-04)

Cody, 2026-12-04, on the lab's clips: "The cart clips sound good in the 4 5 and 6 folders, aside from the harmonics
resonance ... they sound really good". The resonance is the one already known (the wire's ring between the panels'
rattles) and waits; the clips are approved, so nothing here changes the carrier or its renders. And on the keys:
"Turning carts etc should work like cars, where a and d turn, not j and l, keep it consistent."

Files: OpenFPS.Physics/Pusher.cs and OpenFPS.Server/Core/PushingService.cs (new), PushedThing.cs, OnFoot.cs,
WheelState.cs, BodyWorldSystem, MovementSystem, Program's E and broadcast, `/spawn cart`, ServerStateUpdate's
`PushingEntityId`, and the client's pushing mode. The wire hash moves from 9636d7d8153e to 6ef78a1485b3 (Physics and
the state message), so the server and the Windows client go out together; the door fingerprint stays 2d28dcef761d.

**The keys.** E beside a cart's handle (within a metre of it along the floor) takes hold, and E again lets go; E
looks for a handle after a seat, a door and a hob, so nothing E did before changes. Hands holding something cannot
take a handle ("Your hands are full"). While held, W pushes at a walk (1.2 m/s, the lab's approved walk), S pulls
back at half that, Shift runs (3 m/s, the lab's run, where the castors flutter), and A and D steer at 60 degrees a
second, as a car's keys do; J and L turn nothing and Space does not jump. The client stops predicting the walk while
it holds a cart, as in a seat: the handle leads the body, which only the server knows. Its heading is the server's
each state, a few degrees at a time, rather than corrected once it is three degrees behind.

**The person behind it.** `Pusher` makes the keys into where the hands are each step. Along their facing the hands
move at the pace; across it they follow the handle (section 15's finding), and they never lead it by more than 0.2
m, 200 N on both arms, so against a wall the person leans on it and is held back. The body walks to its place half a
metre behind the hands through the ordinary movement step, so walls hold the body too, and a body held back holds
the cart back. Carried more than a metre from that place (a cart rolling away downhill while its pusher is caught on
a post), the person lets go and is told so. A person who dies lets go.

**Findings on the way.**
- Steered, the cart lagged the person's turn by 28 degrees: each hand's damper fought the turn as if it were a
  twist. Each hand now moves as the person turns (its velocity has the turn's w x r), so the dampers hold only the
  twist. After a second of D the cart had turned 57.6 degrees and the person 58.0.
- Run, the cart stuck at 2.4 m/s with its back wheels off the floor: the hands held the top of the handle only
  along the floor, and the push at that height pitched it onto its nose. The hands now hold the handle at its height
  as well, the height they took it at above the floor they stand on. It runs at 3.00 m/s on four wheels.
- Against a wall the cart then stood on its nose: the person's body, touching the cart's back at full lead, stepped
  up onto it and the hands lifted the handle. A person does not walk into what they hold, so `OnFoot.Step` takes a
  list of bodies to walk through, and the pusher's is the cart. The nose stops 1 cm short of the wall's face.
- A cart at rest is no Jolt body; it becomes one when taken hold of and stays one while it rolls.

**On the wire.** A held or rolling cart sends its four castors as `EntityState.Wheels`, as a car's: load, roll as a
spin of the castor's own radius (19.2 rad/s at a walk on a 125 mm wheel), sideways slip as an angle (fixed wheels
only), the surface, and the swivel, appended to `WheelState` in its spare byte (to the left of straight ahead, steps
of 1.4 degrees). At rest it sends none. `ServerStateUpdate.PushingEntityId` names the cart in the player's hands.

**Tests** (PushedHoldTests, fourteen runs, and one in AdminGunTests beside the held client): E at the handle takes hold, W pushes at a walk within 10 % and drifts under 5
cm, the wire's four wheels roll and carry the weight, E lets go and it rolls on 0.05 to 4 m and stops, sending no
wheels; Shift runs at the run's pace; a second of D turns cart and person together and a second of A brings them back,
J and L turn neither; a wall stops cart and person; carried off, the person lets go and is told; full hands cannot
take it; nothing in reach leaves E to the rest; the swivel goes on the wire to within a step at five angles. A client
told it pushes predicts no walk and sends no turn for J and L, and walks again once let go.
`/spawn cart` (the spawn permission) sets one down ahead of you, its handle toward you.
## 17. Step 6 as built: where carts are (2026-12-04)

The place generators put the carts in; none is placed by hand. A shop that sells food by the trolleyful gets a bay of
four to six nested carts on the ground just outside its entrance, clear of the door's swing and its footway; a car
park within 60 m of such a shop gets a shelter row of three or four at its edge. Which shops: OpenStreetMap's
supermarket and variety store (a Dollar General), Overture's grocery and discount store, and a department store
(`CART_SHOPS` in `tools/gen_osm.py`; `place.json` may say otherwise with `CartShops`). Convenience stores hand out
baskets and are left out. Each cart's box is its own solid, so the row's pitch is the box's length plus 4 cm, and each
cart's yaw lies along the row (`cart_row` and `cart_size` in `tools/mapgen.py`, the size read from `PushedBuild.cs`).

Counts on the places as they stand: Magnolia 5 (the Dollar General's bay, 2 m east of its entrance along the south
wall), Albany 0, the city 4. Albany's mapped area has no food shop (an industrial estate, a college and houses; its
only Target is a distribution centre), so the rule puts none there. Run with convenience stores allowed, the same code
laid a 5-cart bay at each of two shops on Albany and a 4-cart shelter at a car park, and the boxes cleared every
building, road, fence and trunk; that run was thrown away. The city's four are in the parking garage, nested along the
west wall of the ground deck between two piers (x -121.05, z 59.0 to 62.1, floor 0.25), the side away from the parked
cars and from the way out onto Main Street. They are the last entities written in both generators, so no other id
moves. `city.json` and `magnolia_tx.json` are regenerated; `albany_or.json` is byte-identical.

A bay stands on a thin concrete apron a hand wider than its carts, its top the highest survey ground under any of
them. Without it the carts floated: by a building the server grades its terrain to the floor slabs and blends it
back over some metres (`TerrainBuilder.Grade`), and the bare ground under Magnolia's bay measured 19 cm under the
survey the generator knows. Under the apron the ground is its top, which is the carts' feet. The garage needs none
(its floor is a slab).

`OpenFPS.Tests/CartPlacesTests.cs` loads the maps as the server does and checks every cart on Magnolia, Albany and
the city: the floor under its corners and middle is within 4 cm of its foot, nothing solid is inside its box, and no
cart's corner is in another's box. It also holds that Magnolia has 4 to 6 carts within 8 m of the Dollar General
entrance, the city 3 to 5 on the garage's ground deck, and Albany none (the range there is 0 to 40, so a food shop
added by a later survey is checked and not refused). The test cannot ask for a cart on Albany.

One stored stream moved, in its own commit: the spoken-lines replay `garage_drive`. The vehicle beacon's first hum
is staggered by the vehicle's entity id (`BeaconAids`, id mod 16); four more static entities shift the cars' ids by
four, and the hum moved from tick 19 to tick 31, after the hatchback's line instead of before it. Nothing else in
any stream moved. The wire hash (the code in `OpenFPS.Common`) and the door fingerprint are unchanged.

## 18. A wheel meets a kerb

**Why.** The wheels of a pushed thing used to be rays straight down, so any step was under a wheel at once and
the frame stepped up it, a 15 cm kerb as easily as a sill. A wheel meets a step at its edge.

**The statics.** A wheel of radius r and load W meets a step of height h with its tyre on the edge, a horizontal
sqrt(2rh - h^2) ahead of the floor. The edge pushes along the line from the edge to the axle, so three forces meet
at the axle: the load W, the push P along the floor and the edge's N (the three-force body in Beer and Johnston,
Vector Mechanics for Engineers: Statics, and the wheel on a step in Meriam and Kraige, Engineering Mechanics:
Statics). Then N = W r / (r - h) and P = W sqrt(2rh - h^2) / (r - h). P grows without limit as h nears r: no wheel
climbs a step as high as its radius, where the edge is level with the axle and N is horizontal.

**The code.** `PushedThing` casts a ray along the floor, 5 mm above it, in the way the wheel travels, for the
step's face, and one down just beyond the face for its top. If the edge is inside the tyre it pushes on the axle
along the edge-to-axle line, never pulling, as a hard contact solved with the friction (the floor's spring would
shift the line by millimetres). Climbing falls out of the push, the load and the radius; there is no height in the
code. A floor with no step in reach has no edge, and flat-floor runs are bit-identical.

**What each wheel climbs at a walk** (Pusher at 1.4 m/s, 200 N at most; 20 kg box, push through the axles' height,
rising 20 N a second, the push at which the front wheels carry nothing): a 125 mm castor 10 mm at 28 N (the
statics of the front pair 69 N), 20 mm at 52 N, 30 mm at 88 N; a 250 mm wheel 30 mm at 49 N, 60 mm at 109 N. A
125 mm castor never climbs 70 mm. The push found is 0.4 to 0.65 of the static push, as a push that rises through
time carries speed over the edge.

The cart, walked by Pusher: 2 to 3 cm climbed, 4 cm and more flips it; at 15 cm it stops at the kerb. The hand
truck climbs 4 cm and flips at 6 cm. A cart coasting into 15 cm is thrown back and rests on the floor.

**Not done.** Pusher leans on the handle up to its 0.2 m lead, 200 N, so a cart caught on a kerb tips nose-down
about 14 degrees (the frame's wheels rise to 124 mm) before it falls back; it does not stop within a few mm. A person
eases off or tilts the handle, which Pusher does not.

**Tests** (PushedKerbTests, eleven runs): the push that lifts the front wheels is within 0.3 to 1.1 of the
statics at five radius and height pairs; a larger wheel and a lower step need less push; a 125 mm castor cannot
climb 70 mm; a cart stops at 15 cm and ends on the floor, goes over 2 cm, a truck climbs 4 cm where a cart
does not, and a coasting cart is thrown back from 15 cm.

## 19. The two known rings, shortened (2026-12-04)

Cody heard the clips in 4, 5 and 6 and approved them, apart from two rings already known (section 14): the hand
truck's nose plate at about 402 Hz and the wheelie bin's hum at 63 Hz. Both are fixed by two laws that every pushed
thing now takes from its parts and materials, so the other five builds change too (the last part of this section).

The nose plate. A 5 mm steel plate of 0.20 by 0.35 m lost only its material (0.0002) and the joint's 0.005, so a
mode driven by the frame's broadband shaking stood about 30 dB over its neighbouring third octaves and rang for a
second. A plate welded into a frame also gives its energy to the tubes along its edges. That is the coupling loss
factor of a line junction, c_g L tau / (pi omega A), with the bending group speed c_g, edge length L, area A and
tau about 0.2 for two equal plates meeting at a right angle (statistical energy analysis; Wilson, Liverpool thesis
2014, chapter 3). For this plate it is about 0.1 at 402 Hz. Measured welded frames lose a loss factor of 0.024 to
0.044 and bolted ones 0.044 to 0.1 (Irvine, "The damping characteristics of bolted and welded joints", open), so
0.1 is at the top of the measured range for a thin plate with a long edge, as it should be. The same law is in
`CarrierSolver.EdgeLoss`, and every panel fixed to a frame takes it; a big thin deck, whose edges are short for its
area, loses little. Third-octave levels at 1 m (dB), 400 Hz
band, before and after: shop slab 56 to 47, flags 94 to 75. Loudest second at 1 m: shop 56.7 to 49.8, flags 94.7 to
81.8. The 400 Hz band stands about 20 dB over the 318 Hz band on the flags instead of about 30.

The bin's hum. It was not the walls alone. The whole bin bouncing on its two tyres sits at about 64 Hz, and that
bounce was a 1.7 Hz wide line, because the tread contact's damping is Hunt-Crossley's impact law, which is set by what
one blow loses (0.74 s/m at the default restitution) and is only 0.5 to 0.7 % of critical for a small oscillation
about the load. Rubber's loss factor is 0.25 in the registry, a damping ratio of 0.125, which is far more. The wheel
now adds a force k d^0.5 tau v, tau 1.5 times the loss factor over the bounce's radians per second (the 1.5 because
the tread's stiffness about its load is the tangent of Hertz's law, 1.5 k d^0.5), acting on the slow part of the
closing speed only (a one pole low pass at twice the bounce), so a knock or a texture keeps the damping it had
(Nashif, Jones and Henderson, Vibration Damping, chapter 1, for a constant loss factor as a damping force). The bounce
is found from the load per wheel and the tread's tangent stiffness, and every tread takes the law from its own
material. Result at 1 m (dB), 63 Hz third octave: shop 70 to 62, tile 79 to 73, flags unchanged (72, no hum there); 79
Hz band: shop 63 to 58, tile 75 to 68. The narrow 64.0 Hz line is gone; what is left is the side walls' own 66 to 70
Hz modes, the plastic panels' real low notes, so a soft low rumble remains and the 63 band is still about 20 dB over
the 100 Hz band on the smooth floors. Loudest second at 1 m: shop 70.8 to 63.6, tile 80.9 to 74.3.

**Every pushed thing, from its parts.** Both laws were first given only to things held on one axle, the two Cody had
heard ring. Cody's rule (2026-12-04): how an object sounds comes from its parts and materials, never from what kind of
thing it is. So the gate is gone, and the hysteresis takes the full tangent (the first cut used k d^0.5 for the
stiffness and so took two thirds of the loss). Clips: `~/openfps-listen/carts/8_parts_and_materials`, all seven
builds. Loudest second at 1 m, before and after, dB:

| | shop empty | shop loaded | flags empty | flags loaded | tile loaded |
|---|---|---|---|---|---|
| cart | 53.1 to 49.7 | 52.2 to 49.9 | 82.4 to 80.2 | 82.2 to 80.6 | 70.4 to 64.7 |
| flat-bed | 53.3 to 48.8 | 59.3 to 53.4 | 80.3 to 78.7 | 91.5 to 84.0 | 78.7 to 70.6 |
| luggage | 54.9 to 50.5 | 63.1 to 55.3 | 80.1 to 79.5 | 92.5 to 84.1 | 79.5 to 72.9 |
| bed | 52.9 to 50.2 | 59.5 to 53.4 | 80.4 to 77.4 | 84.3 to 78.3 | 79.7 to 70.2 |
| pram | 53.8 to 55.0 | 55.4 to 55.6 | 71.6 to 71.0 | 82.8 to 80.8 | 71.6 to 67.7 |

The hand truck and the bin are within 1 to 2 dB of the first cut. Fewer wheels leave the floor: the cart's knocks on
the flags fall from 663 to 492 and on the car park from 613 to 468, and the loaded pram's wheels no longer leave the
shop slab at all (523 landings to none; they were bursts near 8 kHz). The loaded flat-bed and luggage trolley lose 6
to 8 dB below 500 Hz on the rough floors and gain 3 to 5 dB above 1 kHz on the smooth ones. The two laws were not
measured apart.

The wire hash is unchanged (`CarrierSolver` is in `OpenFPS.Sound/Core`, outside it) and no door render changes. The
first cut's clips are in `~/openfps-listen/carts/7_rings_fixed`.

## 20. Step 5 as built: the cart heard from stored takes (2026-12-04)

A pushed cart is heard from stored recordings of the CarrierSolver's output, placed live (Cody, 2026-12-04: "Yes, the
carts should be stored recordings for now"). The solver takes about as long as the cart rolls, so the game's frame
has no core for it; each take is simulated once ahead of time, kept on disk and replayed with live placement,
occlusion and reverb, as the doors are. The stored audio is the solver's pascals unchanged: the approved sound is not
respecified.

**The key** (CartTakes): build x floor x load x pace x take. Builds: the shopping cart (the only pushed thing the
maps place). Floors: car park (sawn concrete), tile (porcelain on a slab) and flags (paving), 18 takes in all with
load empty (the load is not on the wire yet) and walk (1.2 m/s) and run (3.0 m/s), three takes each. A take is 10 s
after a 1 s warm-up, so the solver's contact has settled and a loop of three joined by 1.5 s equal-power crossfades
is 25.5 s; fewer than three takes would repeat inside a minute. Each take has its own seed, so the takes differ in
their joints, and a loop's seam is inside the file.

**The floor is a rule over the registry**, never a map's: the material the ray finds under the cart is a stone with
scattering at most 0.06 (tile, marble, granite: glazed or polished) for tile, at least 0.3 (brick, sandstone) for
flags, and anything else, concrete, asphalt, soft ground and a name the registry does not know, for the car park.
The limit: soft ground has no take of its own, so a cart over grass is heard as the car park's concrete, louder than
it is.

**The cache** (CartRenderCache, RenderFiles): the door cache's file format and prune, in a folder named
cart-FINGERPRINT-v1 beside the doors', shipped folder read before the player's. The fingerprint is its own, over the
cart model's sources (CartTakes, CarrierSolver, PushedBuild, FloorBuild, SurfaceProfile, ProfileTrack, ModalBody,
ContactSolver, TransientSynth, ItemModes, the acoustic constants and registry, PushedThing, Earth and Air), so a
change to any of them renames the folder, a door change renames no cart folder and neither cache prunes the
other's.

**Making them:** `OpenFPS.AudioLab --prerender-carts out=DIR [threads=N] [hear=DIR]` renders the 18 takes on several
cores (23 threads in publish-windows.sh, with section 19's damping: 16.5 MB, 44 s, 33 s of a core per take on
average, the hyperthreads sharing cores). publish-windows.sh ships them with the doors'
and run-gtk-client.sh renders them for the player. `hear=` writes the crossed loop of each floor and pace as a WAV.

**Playing them** (AudioWorld.Carts, CartVoices): a pushed thing's emitter ("pushed:cart") was a non-synth source with
no sound; ProcessAudioEmitter now hands it to ProcessCart. Below 0.15 m/s it is silent. The walk loop comes up from
0.15 to 1.2 m/s, crosses to the run loop at equal power between 1.2 and 3.0 and the run plays alone from 3.0. Each
cart starts its loop at its own phase (SharedPrograms.Phase, by its id), so two carts do not move together. Only the
nearest four are voiced; a pace that falls to zero weight, or a cart
that leaves hearing, is retired with the short voice fade, and nothing is added after it. The voice is a VoiceKind.Cart, an edge-heard recording that takes the owner's path, with no ground
reflection as a recording has none. The loops are loaded or rendered on a worker (FlushToZero.Ahead, marked
PlacementThread.Heavy) and registered on the engine thread when ready; a standing cart near you has both its loops
made ahead, so the first push is not silent. If a take is missing at run time it is rendered, which takes up to
19 s on a core, and the cart is silent until then.

**Level:** the declared level is the loudest second of a loop at a metre, less the 16 dB headroom of a vehicle's
peak. Loops measure 80 to 92 dB at a metre (tile walk the quietest, flags run the loudest); that is the solver's.

**Tests** (CartTakesTests): the key space and its parse; the floor rule over every material the registry names;
every cart a map places is a build the game has takes of, on the sound id the client reads (and the prefix the
server writes); a cache round trip, the shipped folder first, and the prune sparing the other cache; a loop has no
seam and is never over full scale. The existing VoiceRegistry and survey guards cover VoiceKind.Cart.

## 21. The six in the game (2026-12-05)

Cody approved the six by ear on 2026-12-05 (hand truck, wheelie bin, flat-bed trolley, pram, luggage trolley and hospital
bed), and they are now things in the game as the shopping cart is. Their sound is not respecified.

**Stored takes.** `CartTakes.GameBuilds` is every `PushedBuild` (seven), so the key space is 7 builds x 3 floors x 1
load x 2 paces x 3 takes = 126 keys. A take's seed now names its build; the cart's seeds are the ones it always had, so
its takes render as they did. Rendered by the lab's `--prerender-carts` in a Release build, 12 at a time on a machine
with other work running: 126 takes, 115.4 MB (0.92 MB a take), 14 s of a core each on average, 192 s in all, none
silent. The crossed loops measure 72.9 to 95.8 dB at a metre (cart 80.9 to 91.0, hand truck 83.6 to 91.2, bin 74.7 to
82.2, flat-bed 82.6 to 95.8, pram 72.9 to 84.4, luggage trolley 81.0 to 90.8, bed 73.9 to 81.1), each build playing
all six of its floor and pace loops. They are rendered where the cart's were: by publish-windows.sh for the zip and by
run-gtk-client.sh on a first run, into the cache named by the cart model's fingerprint. There is one fingerprint for all
builds, made at build from the sources the solver reads (and `CartTakes.cs` is one), so a change to any build's
parts list renders every take again. It moves from b7e456acabc5 to cart-44aa37215864 here because `CartTakes.cs` changed;
the cart's own takes come out the same.

**Prefabs.** `hand_truck`, `wheelie_bin`, `flatbed_trolley`, `pram`, `luggage_trolley` and `hospital_bed`, each a
`Pushed` key and nothing else of shape: the box is the parts list's. `/spawn handtruck|bin|flatbed|pram|luggage|bed`
(and `cart`) puts one ahead of the player, its far end a metre clear.

**Taking hold.** `PushedHoldTests` takes hold of each build, pushes it four seconds at a walk, checks its speed, that it
does not drift, that every wheel is on the floor, and lets go until it stops. The two-wheeled hand truck and the bin
needed no change.

**Where they are** (generators only; each rule was written after the earlier ones so no id moves, and
`city.json`, `magnolia_tx.json` and `albany_or.json` are regenerated):
- Wheelie bins stand by 7 houses in 10, half a metre off a wall that is not the front and clear of its doors, on a
  concrete apron.
- Prams stand by the door of 1 house in 10.
- A hand truck and a flat-bed trolley stand on the back wall of each food shop (the wall farthest from the entrance)
  and, in the city, in the garage's next bay.
- Luggage trolleys stand in the city's terminal, two rows of four either side of the west door.
- Hospital beds only where a map has a hospital: none has, so none is placed.

A thing is laid only on level ground (within 5 cm over a 2 m square round it, and within 5 cm of the house's pad), clear
of fences, steps and landings, and on a 2 m apron: the server grades its ground to slabs and blends it back over
metres, which the generator cannot repeat, so a thing that is not on flat survey ground by a house would hang or sink.
So that none hangs or sinks, the server rests every pushed thing on the highest floor under its footprint when a map
loads (`MapManager.SettlePushed`, after the statics and ground are in place; the floor is read under the four corners,
inset 5 cm, and the middle, not counting pushed things). The generators' floors were off by up to 13.5 cm beside houses
(a bin in the grade, a pram on the apron); carts and every other kind in the city were already within a millimetre,
except the city's seven prams, which the generator set 3 cm low. `CartPlacesTests` holds every kind to 4 cm.
Counts: Magnolia 182 bins, 15 prams, 1 hand truck, 1 flat-bed; Albany 172 bins, 3 prams; the city
46 bins, 7 prams, 8 luggage trolleys, 1 hand truck, 1 flat-bed. Most houses get none: 562 and 669 of them (Magnolia and
Albany) had no clear spot for a bin, because the survey is rarely flat to 5 cm by a house.

**Tests.** `CartPlacesTests` stands every kind on the floor in clear air and apart from the others, holds each kind to
the count its rule gives, and checks a /tp spot beside each kind is standable. `CartTakesTests` and `WorldEditorPlacedTests`
cover the key space and the editor's category.

The wire hash and the door fingerprint are unchanged; the cart fingerprint changes, as above.

## 22. Loose things sliding, in the game (2026-12-09)

A dropped or thrown thing sliding on a floor is now heard through the solver in the game (PHYSICS_BOUNDARY.md 18.25 for the
server, the wire and the client). Decision 2 of section 6 is built: a contact message on the wire (`ContactSlides`), the
slip from the server each tick. Decision 3 needed nothing retired, since `ContactNoise` was never heard in the game; its law
is the level check in `LooseContactsTests`. Stage 7's plan for this (section 11): a few solvers, for the contacts nearest
the listener, fed each tick from the server, made off the threads that place sounds. It is two (`LooseContacts.VoicesAtOnce`).

`LooseContacts` (OpenFPS.Sound) turns a slide into a key and back, and the key into a solver. The thing is the drop's
(`Drops.ShapeOf`, its modes on resting points as 18.24 gives them), the floor the one it lands on (`FloorBuild` from the
landings; a paved floor a 12 cm slab on the ground, jointed every 30 thicknesses, trowelled under a roof; carpet the lab's
pad), the drag lanes across its widest face.

Three changes to the solver, found by rendering the game's things:
- **`ContactSolver.Sliding`.** A thrown thing is already sliding when it is first heard. From rest, the first fifth of a
  second was the hand's spring taking up the static friction, and a basket sat 60 dB under its own slide. `Sliding` sets
  the hand and the bristles where the kinetic friction leaves them.
- **`ProfileTrack` behind a flat face.** The floor's grid began at the face's middle, so for its first half length the face
  rode the one highest summit ahead and nothing behind: a basket was silent for its first 17 cm. A flat face now has floor
  under all of it from the start. A round body (every wheel, the carts) keeps the grid it had, so the carts' takes render
  byte for byte as before; lab drags of a flat face change over their first half length.
- **Headroom.** A slide's peak is held 48 dB over its measured level (`LooseContacts.PeakHeadroomDb`): a contact's first
  touches are far over its running level.

The voice (`ContactVoiceState`, OpenFPS.Audio) plays the first 0.2 s rendered when it is made (`HeadSeconds`, the stretch
its level is measured on), then the solver on from there in blocks of 256, dragged at the slip sent.

`ContactSolver.cs` and `ProfileTrack.cs` are among the cart model's sources, so the cart fingerprint moves and clients
render the carts' takes once more. The takes are the same: the pram's 18, rendered by the lab before and after, are
identical byte for byte, and every build's wheels take the round body's path, which did not change.
