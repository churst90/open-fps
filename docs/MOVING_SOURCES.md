# A moving source

A moving source is heard from where its sound left it, and is louder toward where it heads. Built 2026-11-30 (todo
item 3, Cody 2026-11-27); one rule for every voice that moves, nothing changed for a still one.

## The law

Both parts come from Rienstra and Hirschberg, An Introduction to Acoustics (TU Eindhoven, free), section 9.2.

- Emission time, eq. 9.19: the sound reaching the listener at t left the source at te, with c(t - te) = |L - P(te)|.
  Carried back in a straight line at its present velocity, the lag Δ = t - te solves
  (c² - v²)Δ² - 2(d·v)Δ - d² = 0, d = L - P, the positive root (`AudioPhysics.Emission`).
- Convective gain, eqs. 9.20 and 9.24: the far field of a moving point volume source and of a moving point force
  both carry (1 - M cos θ)^-2 against the same source standing still at the emission point, θ seen from there.
  One power is the squeeze in time that the Doppler pitch already plays; the other is heard only as level
  (`AudioPhysics.ConvectiveGain`). Higher multipoles carry more powers; a car's parts are taken as monopoles and
  forces, so the exponent is 2 for every voice.
- Doppler from the emission point, (1 - M cos θ)^-1 there, is exactly the rate the emitted signal arrives
  (eq. 9.21), so the existing `DopplerFactor` is right once it is given that point.

Head on, the gain is about +0.7 and -0.7 dB at 50 km/h, +1.6 and -1.5 at 110, and +4.8 and -3.8 at 300.

## What the mixer does

`FmodAudioProvider.UpdateSpatialPositioning` sets each voice's `HeardFrom` (the emission point, from the
dead-reckoned position and the voice's velocity) and `Convective` every tick. `HeardFrom` places the voice (and is
the end of the apparent point's lerp round a corner), sets its Doppler, its distance law, its cone and its room
sends; the volume is multiplied by `Convective`, raw, as the distance and cone gains are. A voice with no
velocity, one pinned to the listener, the engine you sit in and its cabin paths are heard where they are, with a
gain of 1. Reflections carry no velocity, so they are unchanged. The rule costs a few flops per voice.

The lab's `--car-fronts cruise` pass already placed the car at its emission time; it now takes the same
convective gain, so its renders match the game.

## Measured

`OpenFPS.AudioLab --moving-source [speeds=50,110,300] [miss=7.5,50]` drives a source straight past a still
listener and compares three placements against the emission time solved on the path itself: where the mixer put
it before (the present position, no convective gain), the rule, and the exact. The rule matches the exact to
0.00 dB, under 0.3 cents and the same bearing. Before it, the mixer was off by:

| Pass | Bearing | Pitch | Level |
|---|---|---|---|
| 50 km/h, 7.5 m | up to 2.3 degrees | 2.8 cents | 0.36 dB |
| 110 km/h, 7.5 m | 5 degrees | 14 cents | 0.8 dB either way |
| 300 km/h, 7.5 m | 14 degrees abeam | 105 cents | 2.4 dB low coming, 1.9 dB high going |
| 300 km/h, 50 m | 14 degrees | 106 cents | 2.3 dB low ahead, 1.6 high behind |

At 300 km/h, 50 m off, the pitch used to fall a semitone before the sound from abeam arrived. MovingSourceTests
keeps the rule against the exact solution.

## Left as it is

- A synthesised voice (an engine, tyres, wind) renders the source's present state; only where and how loud it is
  heard is retarded. Its rpm content reaches the ear the flight time early, 0.15 s at 50 m. Retarding the state
  needs a history of it per voice; not done.
- The flight time to the listener is still taken once, at the start (`AudioEngineFacade.Submit` and `Sustain`), as
  before; the emission point changes where the voice is heard from, not when it starts.
- `BulletFlyby` bakes the same law into its render and is an approved sound; it is not changed.
