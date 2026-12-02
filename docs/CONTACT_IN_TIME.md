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
   dropped thing's" (docs/DONE_2026-11.md, item 9).
3. **Enclosed air.** The ball, the bottle, the drum and the tyre's cavity as air bodies in the same sum.
4. **Light sheets and the air beside them.** Paper and card: the air's mass, radiation damping, the squeeze film on
   landing.
5. **Yield and crumple.** Hardness lengthens and dulls a blow; a thin sheet past its buckling load snaps through.
6. **Tyres.** Tread blocks over the road's texture (RoadSurfaces), squeal as their stick-slip, and the gear-change
   chirp from the torque step against the grip at that speed. This is the start of todo item 4, "the tyre and the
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
- The wire hash does not move in stages 1 to 6: nothing on the wire changes and no material field is added. Stage 7
  may move it (section 6, decision 2).

## 6. Decisions (Cody)

1. Drops are approved. They stay on the half-sine unless Cody hears the solver's drop beside them and prefers it.
2. How a lasting contact reaches the client: a contact message on the wire (moves the wire hash; the server and the
   Windows client go out together), or the client working the contact out from the bodies' motion it already gets.
3. Once the solver's scrape and roll are approved, ContactNoise's sound is retired and its law kept as the level
   check.
4. Sheets that crumple (paper, card, foil) need items that declare a thin Plate; which items to declare first.
