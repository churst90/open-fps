# Mowers and air conditioners, from the mechanism (2026-09-19)

Two of the things the city plan said a city needs and the engine did not have: *"crowds,
air conditioners, lawn mowers"*. Neither needed a new kind of sound. A mower is an engine under a
governor with a blade in a pan; a condenser unit is a fan and a compressor in a box. Everything they
are made of already existed for cars, aircraft and trains — what was missing was the combination, a
governor, and the broadband half of a slow blade.

Hear them: `--yard [preset ...] [levels] [pass] [sec= dist=]`.
Presets: `mower_push`, `mower_riding`, `ac_condenser`, `ac_window`.

## What is new, and why each of it had to be

**A governor** (`GovernorSpec`). A car engine is asked for a throttle and does as it likes; a mower
is not. Flyweights pull against a spring, and when the engine slows the spring opens the throttle.
It is a proportional controller with no integral term, so it *cannot* return to its setting under
load — it can only trade speed for throttle, and a mechanical one trades five to ten per cent. That
droop is the bog you hear going into thick grass, and the recovery after it is the flyweights
catching up. Two numbers and a response rate; there is no fourth.

Measured, on the push mower: 2,800 rpm free, 2,640 in thick grass, back inside a second, governor
nearly wide open at the bottom of it (`--yard mower_push` prints the rpm a second at a time).

Measured again on 2026-12-03, with the engine model's physics in place: 2,849 rpm free and 2,777 in thick
grass. The 2,640 above was the older model's own reading, not a published figure, and the test that asks for a
150 rpm bog is held on it. The single's cylinder is not over: at 2,500 rpm it makes 10.4 N m, and Honda's GX160,
the same 68 by 45 mm cylinder at 9.0 to 1 with a butterfly carburettor, is rated 10.3 (SAE J1349 net). The
GXV160's 9.6 is the same cylinder at 8.0 to 1 behind a vertical-shaft intake and a multi-chamber exhaust; the
compression ratio is now Honda's, and the intake and exhaust are not yet parts of their own. At this load the bog
is set by how far the governor opens: the single gives 87 per cent of its torque at half throttle (`--load-sweep
mower_single scan rpms=2800`), so grass that needs nine tenths of the torque opens the governor about half way,
and half the droop is about 70 rpm.

**Broadband self-noise on a blade row** (`BladeRowSpec.SelfNoiseDb`). The aircraft's `BladeRow` made
only the tonal half — one pulse per blade per revolution. That is the right half for a propeller at
Mach 0.8, whose passage compresses by 1/(1−M) and concentrates everything into harmonics. It is the
*wrong* half for a mower blade at Mach 0.26 and hopeless for a condenser fan at Mach 0.06, where
almost all of what you hear is turbulence off the trailing edge and the tip. Added as a band placed
by a Strouhal number on the blade's own thickness (f = 0.2 U / t) and scaling with the cube of tip
speed — dipole radiation, power as the sixth. A thin fast fan hisses at 670 Hz; a blunt slow mower
blade roars at 1.6 kHz.

The aircraft presets declare none and are unchanged, bit for bit: at their tip speeds it would be
twenty decibels under the tone.

**Two small engines** (`mower_single`, `mower_twin`). A 163 cc OHV single, and a 500 cc 90-degree
V-twin. The single fires once every two revolutions — 24 Hz at its governed speed, below pitch,
which is why a push mower *chuffs*; the twin fires twice, 53 Hz, which is why a lawn tractor
*drones*. The twin's two bangs are 270 and 450 degrees apart because that is what a 90-degree vee on
one crankpin does, and the lope comes out of the firing table rather than being added.

**A deck** (`MowerDeckSpec`). A cylindrical pan, open at the bottom: a depth mode at a quarter wave
(903 Hz on a 21 inch deck) and one across it at a half wave (324 Hz). It **adds** — a resonator
gives energy back at its own frequencies, it does not consume it. Writing it as a blend of direct
and filtered made the deck a five-decibel *loss*, which is the opposite of why mower decks are loud.

**A compressor** (`CompressorSpec`). The hum is at **twice the line frequency** — 120 Hz in North
America, 100 Hz in Europe — because magnetic pull does not care which way round the field is. It has
nothing to do with how fast anything is turning, which is why every unit on a street hums the same
note. The pump is separate and lower: a two-pole motor under load turns near 3,450 rpm, so a scroll
compresses at 57 Hz, and the beat between 57 and 120 is why a compressor sounds restless rather than
steady. Both are inside a steel can, which passes them (it is far smaller than a wavelength) and
adds its own ring at 520 Hz.

## What it measures

`--yard levels`, each machine doing its job, RMS at one metre:

| preset | measured | engine | blade | cutting | compressor | casing |
|---|---|---|---|---|---|---|
| mower_push | **97.8 dB** | 97.8 | 85.4 | 46.4 | — | — |
| mower_riding | **100.7 dB** | 100.3 | 89.4 | 53.3 | — | — |
| ac_condenser | **65 dB** | — | 62 | — | 62 | 28 |
| ac_window | **59 dB** | — | 53 | — | 58 | 35 |

The mowers' figures are since the muffler's loss law went on in the game (2026-12-03). Unweighted at
a metre, they are 97.8 and 100.7 dB; A-weighted they are 88.6 and 92.3, against the EU outdoor
label's guaranteed 96 and 100 dB(A) sound power, which is 88 and 92 dB(A) at a metre over hard ground
(AL-KO 475 SP/GL 46; Masport TTM102RH). The unweighted figures sit 8 to 9 dB above those because a
mower's energy is at 125-250 Hz, where A-weighting takes it down. 65 dB at a metre for a condenser is
a modern quiet unit — manufacturers quote a sound *power* near 72 dB(A), and 72 less ten log of a
hemisphere at a metre is 64.

## The one counter-intuitive answer

**The cutting hiss is nearly inaudible, and that is correct.** A clipping weighs about five
milligrams; at the blade's eighty metres a second that is sixteen millijoules, which through the
same impact constant as every other struck thing here (`PanelAcoustics.ImpactReferenceDb`: one joule
is 74 dB at a metre) is a 57 dB tick. Ten thousand a second is a hiss in the fifties against a
machine in the nineties — forty decibels down.

That contradicts the obvious guess, so it is worth saying plainly what the difference you actually
hear between a mower in grass and a mower on a path is: **the engine bogging**. The load path, not a
hiss. The model is allowed to be as quiet as the arithmetic says instead of being propped up to meet
the expectation, and `SmallMachineTests.CuttingIsAsQuietAsTheEnergyArithmeticSaysItIs` holds it
there.

## A trap, paid for once

`AcousticRegistry.GetProperties("Steel")` returns **Generic** — 1,200 kg/m³ and 5 GPa, which is a
plastic — and says nothing about it. Steel is spelled `"Metal"`. Both the deck and the cabinet were
built out of a plastic until the mode series came out wrong (`0.8 x 0.9 m of 0.8 mm` ringing at one
mode instead of six). `SmallMachineTests.TheMetalPartsAreActuallyMetal` catches the next one.

## In the game

`SmallMachineSpec` is in the `ModelLibrary` under `small_machine`, so a map can name one or write its
own. The client renders it with `MachineVoiceState` (`AudioEngine/Fmod/MachineProcessor.cs`) under
the id `machine:<preset>`, placed by its level and extent like any physical voice.

- Air conditioners are prefabs: an entity with `PrefabId` `ac_condenser` or `ac_window`. The city
  puts them on roofs and walls (`tools/gen_city.py`).
- Mowers are `Vehicles` entries with `Preset` `mower_push` or `mower_riding`; they read their real
  ground speed. The city runs six push mowers in gardens and one riding mower on a verge.
