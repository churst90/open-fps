# Sound from physics

The plan for every sound in the game to take its level from what the thing is and what it is doing, with no level
set by hand for an object or a kind of object. Written 2026-11-27 from Cody's direction, the survey in
[HAND_SET_LEVELS.md](HAND_SET_LEVELS.md) and the sources below. Nothing is built.

## Contents

1. Summary
2. Cody's direction
3. Three layers
4. Layer 1: a source's power, one law per mechanism
5. Layer 2: the way to the ear
6. Layer 3: playback, one rule
7. The first case: the economy car at cruise
8. Stages
9. Decisions for Cody
10. Sources

## 1. Summary

- Every sound passes through three layers: how much sound the thing gives off, how that sound travels to the ear,
  and how the ear's level is played on headphones. Only the first and the third hold numbers set by hand.
- The survey counts 100 hand-set levels, anchors or per-kind numbers in the sound path, 24 of them already derived
  from the object's physics. The derived ones show the rule works: the jets by one Lighthill law for all 28 aircraft,
  the engine's pulse from its charge, impacts from their energy through one constant (74 dB per joule), loudspeakers
  from their rated level, ground channels from their flow.
- The rule this plan proposes: each mechanism of sound (a vibrating surface, a pulsing flow, flow over a body, a
  jet, a loudspeaker or horn, a voice, an explosion) has one law and one constant, set once from a sourced
  measurement. An object supplies only quantities it already carries: mass, size, material, speed, flow, power,
  the energy of an impact. Nothing is set per object or per kind.
- The way to the ear is already physical (spreading, air, ground, walls, blocking). The one open part is a moving
  source heard ahead and behind (todo item 2).
- Playback has one deliberate departure from life, because headphones cannot play 30 to 140 dB: the compression
  about a pivot (approved). Its per-kind working distance (1.2 m a person, 7.5 m a vehicle or train) can come from
  the source's size instead of a table, by the measuring standards' own rule (ISO 3744, radius twice the source's
  size). A second way, DICE's HDR window, plays real levels and lets the loudest sound heard set the top; it is
  written up as an alternative for Cody to hear.
- The economy car is the first case. Its exhaust falls 19.7 dB from full load to cruise at the same rpm, where the
  one rule of thumb found gives about 10; its block and intake are anchored at full load only; and the tyre anchor
  is set by hand. The corrected CNOSSOS table puts a car's engine 6.9 dB under its tyres at 50 km/h, not 5.3; the
  game has it 17.5 under. The next stage measures which of these is the law that is off, against a sourced figure.

## 2. Cody's direction

Cody, 2026-11-27, after the cruise fix he approved turned out to rest on a wrong cause: "sound in general should be
implemented with properties of sound that follows the object. But we're special casing, AC's sirens, engines and
this obviously isn't the right answer ... It seem the 7.5m figure for vehicles is just one example of a broader
rule ... It almost seems like sound is a resulting fall out property of the physics ... each thing that produces
sound that is created should also have the resulting sound to adjust in volume without anyone having to set this
variable manually." And: "remember this isn't just for vehicles, this is for anything in the game that is made that
makes sound."

## 3. Three layers

| layer | what it is | today | hand-set |
|---|---|---|---|
| 1. source power | how much sound the thing gives off, from what it is doing | per mechanism; derived for jets, engine pulse, impacts, loudspeakers, ground water | 76 of 100 rows |
| 2. the way to the ear | spreading, air absorption (ISO 9613), ground, walls, blocking, reflections | physical | none counted |
| 3. playback | the ear's level onto headphones | one compression (c 0.45, pivot 70 dB, ceiling 112) and per-kind working distances | pivot, ceiling, compression, makeup, W table |

Counts per mechanism, from the survey: conventions 11 (3 derived); vibrating surfaces and impacts 26 (6); pulsating
flow 23 (5); flow over bodies 12 rows holding about 60 values (1); jets 4 (3); electroacoustic 10 (1); voice 9 (3);
explosive 5 (2). The survey did not read the door model's levels, UI sounds and beacons, Alex's voicing, the car door
bands, or the fire, foliage and wave presets; its counts came from search and may miss a few values.

The ten numbers with the most effect on the mix (HAND_SET_LEVELS.md, Part A):

1. Working distances 1.2 / 7.5 / 7.5 m, Loudness.cs:128-132.
2. The declared `SourceLevelDb` of each vehicle, 47 sites in Vehicles.cs (economy 99.5 at :820).
3. The tyre `ReferenceDb` 84 dB, Vehicles.cs:176, overridden at :271, :281, :289.
4. `PivotDb` 70, `ShippedCeilingDb` 112, `DefaultCompression` 0.45, Loudness.cs:59, 60, 72.
5. `MasterMakeupDb` +6 dB, FmodAudioProvider.cs:986.
6. `TyreMix` 1.4 and `PerAxle` 0.6 x 1.414, EngineProcessor.cs:268, 278.
7. `BlockRadiationGain` 2.371, EngineSynth.cs:69.
8. `FootstepDb` 68 dB, Loudness.cs:48.
9. Firearm levels 157 to 167 dB, Loudness.cs:23-35.
10. Speech `NormalDb` 62.35 and `ReferenceRmsDbfs` -28, ReferenceVoice.cs:12, 19.

## 4. Layer 1: a source's power, one law per mechanism

Sound is a small share of the energy a thing moves, and the share follows known laws for each way sound is made.
Each row is one law with one constant; the object supplies the rest.

| mechanism | law | the object supplies | the constant, and where it comes from | in the game |
|---|---|---|---|---|
| vibrating surface, impact | W = rho c S sigma v^2: power from area, surface speed and radiation efficiency sigma, which rises to about 1 above the coincidence frequency and is set by the edges below it (Maidanik, Leppington). For an impact, a share of the impact energy | area, material (stiffness, damping, thickness), the impact's energy and speed | sigma from geometry; the share of impact energy in sound (sourced for a hard sphere stopped suddenly, Sarradj 2001) | impacts derived through `ImpactReferenceDb` 74 dB per joule; footsteps 68 dB, doors and rain by hand |
| pulsing flow (exhaust, intake, burners, brakes) | a monopole: power grows as the fourth power of flow speed; the pulse follows the gas pushed out each cycle | charge, cylinder pressure when the valve opens, flow, pipe and silencer geometry | none beyond the gas laws if the pulse is modelled; Bies and Hansen give exhaust LW = 120 + 10 log kW - K for a whole engine, a check | the pulse derived; the block and intake anchored by hand at full load |
| flow over a body (fans, tyres, wind, water, fire, rotors) | a dipole: power as the sixth power of speed times the size squared; a flame radiates 1e-6 to 1e-5 of its heat (Strahle 1977) | speed, size, heat release, flow | one per law, from one measured case; tyres from CNOSSOS rolling coefficients | tyres anchored by hand (84 dB); fans, wind, water, fire mostly by hand |
| jet | a quadrupole: Lighthill, the eighth power of jet speed | jet speed and diameter | one, already set | derived for every aircraft |
| loudspeaker, horn, siren | electrical power times efficiency, with the horn's directivity | input power, driver and horn size | efficiency from the driver and horn geometry | loudspeakers derived; sirens (120 dB at 3 m) and horns by hand |
| voice | a talker's power by vocal effort, from casual to shouted | the person's effort and state | measured sound power by vocal effort (Hopkins, Graetzer and Seiffert 2026, not yet read) | speech 62.35 dB at 1 m (ANSI S3.5) and the effort steps by hand |
| explosion (gunfire, thunder) | a share of the energy released becomes the blast | charge or muzzle energy | one share, to be sourced | firearms 157 to 167 dB by hand |

Rules that come with this:

- One law, one constant, as the `OneConstantPerLaw` guard already checks. A constant is set from one sourced
  measurement of one case, then every object of that mechanism takes it.
- An object never carries a level. It carries what it physically is. A new object that makes sound gets its level
  by being made of something, having a size and doing something; nobody sets a number.
- A thing with several mechanisms (an engine: pulse, block, intake, fan; a car: engine and tyres) sums its parts in
  power, each from its own law. A balance between parts is a result, never a gain.
- A law that disagrees with a sourced measurement of a real thing is the fault, never the object.

What is not yet sourced, and blocks the stage that needs it: the impact-to-sound share beyond Sarradj's hard
sphere; radiation efficiency curves below coincidence for the game's panels; exhaust orifice power against mass flow
and load; silencer loss against flow; a siren's or horn's efficiency; a muzzle blast's share of the propellant's
energy; the vocal efforts' sound powers in full. The research notes behind this section are partial and say so.

## 5. Layer 2: the way to the ear

Already physical: 1/r from the source's size and extent, ISO 9613 air, the ground inside each voice, walls by a
per-band panel model, blocking by diffraction, vehicles shadowing each other, reflections and the traced reverb.
Nothing here is set per kind.

Open: a moving source. Today a continuous voice is heard where its source is now and its level has no motion term.
In life it is louder ahead and quieter behind by a power of (1 - M cos theta) and heard from where it was when the
sound left it. Todo item 2 measures and builds that, one rule for everything that moves.

## 6. Layer 3: playback, one rule

Headphones cannot play the range of life. The game compresses source against source about a pivot (70 dB, c 0.45,
ceiling 112) and keeps the full 6 dB per doubling of distance (Cody, 2026-11-17), so distance cues stay true. This
is the one place the game departs from life on purpose, and it is one rule for every sound.

What is per kind today is the working distance W of rule (e), where the compression is taken: 1.2 m for a person,
7.5 m for a road vehicle or a train, from ANSI S3.5, ISO 362 and ISO 3095. Two ways to make it one rule:

### 6.1 The working distance from the source's size (recommended first)

ISO 3744:2010 (read in full) measures a source's power on a hemisphere of radius r >= 2 d0, never under 1 m, where
d0 is the distance from the centre of the source's reference box on the ground to its farthest corner (clause 3.11,
7.2.3). That is the standards' own rule for where a source is heard as a whole, and the game already knows every
source's size (its extent). So: W = max(1.2 m, 2 d0), for everything.

Estimates, to be measured in stage 2 against each source's real extent:

| source | box (m) | d0 (m) | W today | W from size |
|---|---|---|---|---|
| a person | 0.5 x 0.3 x 1.8 | about 1.8 | 1.2 | about 3.7 |
| a car | 4.5 x 1.8 x 1.5 | 2.85 | 7.5 | 5.7 |
| a bus | 12 x 2.5 x 3 | 6.8 | 7.5 | 13.6 |
| a siren on a car roof | the horn, about 0.3 | under 0.6 | (law's own) | 1.2 |

The person shows what has to be settled first: a talker's sound comes from a mouth, not the whole body, so d0 must
be the size of the part that radiates (the source's extent in the sound model, not its collision box). With the
mouth as the radiating part a talker stays at 1.2 m, today's. The car's W from size is 5.7 m, which plays a car
about 1.5 dB under rule (e)'s approved 7.5 m; a bus would gain about 5 dB. Stage 2 measures this for every kind
before anything changes.

### 6.2 Real levels in a moving window (DICE's HDR audio, for Cody to hear)

Battlefield's engine (Clerwall, GDC 2009) gives each sound its real level in dB SPL and computes its level at the
listener from distance and angle. A window on the loudness scale follows the loudest sound heard, with a release
time; sounds inside play at their real differences, sounds under its floor are dropped. It is not a compressor, and
it takes loudness as importance. For this game it would mean a gunshot or a passing bus pushes footsteps and
beacons out of hearing for a moment, as in life. For a blind player that cost is real: quiet cues are the map. It is
written up so Cody can hear it, not recommended.

## 7. The first case: the economy car at cruise

From HAND_SET_LEVELS.md Part B, i4_economy at 1920 rpm, cruise (throttle 0.06, MAP 0.26 bar, 10 Nm) against full
load (166 Nm):

| stage | cruise | full load | change |
|---|---|---|---|
| charge, MAP | 0.26 bar | about 1 bar | 12 dB |
| port peak (EngineSynth.cs:1471) | 0.03 bar | 0.19 bar | 16 dB |
| runner, collector, pipe, silencer | not tapped | not tapped | |
| tailpipe (`--engine-trace`) | 66.0 dB | 85.7 dB | 19.7 dB |
| at 1 m, A-weighted (`--car-fronts`) | 51.8 dB(A) | 70.8 dB(A) | 19.0 |
| block at 1 m | 70.8 dB | 85.2 dB | 14.4 |
| intake | 49.4 dB | 65.2 dB | 15.8 |

The pickup, for contrast, falls only 5.8 dB at the tailpipe for 9.2 at the port. At 10 m the economy car's exhaust
is worth 0.0 to 0.2 dB of what is heard and its tyres 14.5 to 21; the pickup is the other way round. The 51.8 dB(A)
and 66.0 dB readings are the same pulse: 12.5 dB of the difference is A-weighting (the economy exhaust is nearly all
under 300 Hz) and 1.6 dB directivity and scale.

Leads, none yet a finding:

1. The exhaust falls 19.7 dB from full load to cruise at the same rpm. The one rule of thumb found puts full-load
   exhaust about 10 dB over no load (JGL Acoustics, a large diesel); a petrol engine is said to be "considerably
   less at low load" than a diesel (SAE 590127). The port peak already falls faster than the charge (16 dB for 12),
   and the tailpipe falls faster than the port. Physically a light load's blowdown is weak: cylinder pressure when
   the valve opens scales with the charge. Which way the model errs needs a sourced part-load tailpipe figure for a
   small petrol car and the untapped stages between port and tailpipe.
2. The block and intake are anchored at full load only (`BlockRadiationGain`, the declared level pinned at 99.5
   against 99.6 measured). Nothing tests part load. The block falls 14.4 dB with load at fixed rpm; its
   valvetrain share is load-free (EngineSynth.cs:955), its thud and knock follow combustion. Whether a petrol
   block at fixed rpm falls that far with load is to be sourced (Priede, Anderton).
3. The tyre level is an anchor by hand (84 dB), not CNOSSOS's rolling law with its speed term; it is within 2 to 3 dB of
   CNOSSOS rolling at 1 m in section 5 of LOUDNESS_AT_THE_EAR.md, so it is not the lead suspect.
4. CNOSSOS correction: the amended Directive 2021/1226 Table F-1 puts car propulsion 1.7, 4.8, 6.9 and 9.6 dB under
   rolling at 30, 40, 50 and 70 km/h (crossover near 26 km/h). LOUDNESS_AT_THE_EAR.md section 5 used the superseded
   table (5.3 at 50). The economy car's 17.5 is 10.6 dB past the corrected figure; the pickup's 5.0 is 1.9 short.

## 8. Stages

Each stage measures before it changes, changes one law at a time, says what every approved sound does, and brings
renders when anything audible moves.

0. This plan and the survey. Done 2026-11-27.
1. The engine at part load. Tap the exhaust network's stages (collector, pipe, silencer, the jet against the shell)
   at cruise and full load; source a petrol car's tailpipe and block level against load at fixed rpm (ISO 5130
   stationary levels, Priede, Anderton, SAE part-load tailpipe measurements); name the law that is off, by a
   sourced figure, or say none is. Fix that law for every engine, with renders of the economy car, pickup and bus
   at cruise, idle and full throttle.
2. The working distance from the source's size (section 6.1). Measure W = max(1.2, 2 d0) on every kind with the
   radiating part's extent, and what each kind's level does against rule (e); then, if Cody agrees, replace the
   kind table, with renders.
3. Hand-set levels to laws, one mechanism at a time, in order of what the mix hears most: flow over bodies (tyres
   by CNOSSOS rolling, fans, wind, water, fire); electroacoustic (siren and horn by input power); voice (effort to
   power); explosive; vibrating surfaces (footsteps and doors through the impact law that already exists). Each
   step: the constant sourced, every approved sound in the mechanism measured before and after, renders for any
   that moves audibly.
4. A ratchet. The survey becomes a checked list (like the boundary surveys' ratchets): the count of hand-set levels
   can only fall, and a new sound that carries a level of its own fails the guard.
5. The HDR window, as a listening experiment only, if Cody wants to hear it (section 6.2).

Stage 1 may run beside todo item 2 (moving sources); they touch different files. Stage 2 waits on stage 1 only if
both change the car's level at once, which would make the renders impossible to judge.

## 9. Decisions for Cody

1. The direction: every sound's power from one law per mechanism, with nothing set per object or kind. It will
   move approved sounds group by group, each by ear first.
2. Where a law and an approved sound disagree: proposed, the law wins only where a sourced measurement of the real
   thing agrees with the law; otherwise Cody's ear decides and the law's constant is questioned.
3. The working distance from size (6.1): measure it, then decide.
4. The order of stage 3's mechanisms.
5. Whether to hear the HDR window (6.2).

## 10. Sources

- ISO 3744:2010, clauses 3.11 and 7.2.3 (read in full): r >= 2 d0, at least 1 m, at most 16 m.
- Directive (EU) 2021/1226 amending 2015/996, point 19(a), Annex II Table F-1 (read, Polish OJ text; RIVM 2019-0023
  section 16.29): CNOSSOS propulsion and rolling.
- Clerwall, "HDR Audio", GDC 2009, https://media.gdcvault.com/gdc09/slides/GDC09_Clerwall_HDRAudio.pdf (summary of
  the slides; not read in full).
- Strahle, NASA CR-162571, 1977 (read; exponents partly garbled in the scan): flame acoustic efficiency.
- Sarradj, ICA 2001 (read): airborne impact energy of a hard sphere.
- Bies and Hansen, Engineering Noise Control, as quoted by Arup Strutt (the book not read): machine and exhaust power
  formulas.
- JGL Acoustics, "Engine Exhaust Noise Control" (snippet): full load about 10 dB over no load.
- SAE 590127, "Origins of Diesel Engine Noise", 1959 (snippet).
- Hopkins, Graetzer and Seiffert, Acta Acustica 2026, doi 10.1051/aacus/2026053 (not read): speech sound power.
- The research notes in full, saying what was read and what was only a snippet:
  [research_notes/Sound from physics/notes.md](../research_notes/Sound%20from%20physics/notes.md). The survey is
  [HAND_SET_LEVELS.md](HAND_SET_LEVELS.md).
