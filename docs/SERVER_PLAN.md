# The server: robust, efficient, and many players

Cody asked on 2026-12-14 for a whole-server audit: what to optimise, fix and change so the server is robust, runs
efficiently, manages its resources and holds any number of players. Four read-only audits (the loop, the network,
the world's systems, robustness) were checked against the code and the day's log. Cody approved the plan at large
the same day and asked for the first batch at once.

## What the day's log showed

Cody's server (run-server.sh, a Debug build) logged 3,996 "fell behind" lines on 2026-12-14, dropping one to six
ticks each time, and from 20:20 Cody's input queue stood full for minutes (496 inputs dropped). The two are one fault:
each tick grants a player one tick of input time (the speed-hack guard, MovementSystem), so a dropped tick is time
the player's inputs are never paid for. The queue grows by every dropped tick and never drains; full, it holds 64
inputs, about two seconds of turning and walking behind the keys. When full it dropped the newest input.

## Batch 1: what is felt, small and safe (Cody, 2026-12-14)

None of these change the wire.

1. run-server.sh builds Release. Debug runs the simulation several times slower.
2. A pass catches up at most three ticks (100 ms), reads the network between them, and sends the world once, after
   the last. Six back to back with a full broadcast each fed the next overrun.
3. Time the server drops is credited to every player's input budget, so a slow tick costs latency once and not
   for the rest of the session. A full queue drops its oldest input, not the newest; an input arriving older
   than one already queued is refused.
4. Log lines are written by a background thread, not the tick; "fell behind" is said once in ten seconds with
   its total.
5. Settings that never change while the server runs are read once, not per vehicle per tick.
6. A crash exits with code 1 (so a service manager restarts it) and the orderly shutdown (players stored) runs
   whatever ended the loop.
7. Players are stored while they play, every five minutes each, one at a time, not only when they leave.

## Batch 2: after measuring

Done 2026-12-14 (changes.md): maps nobody is on sleep, the shelter search is asked once in two seconds, one error
boundary per system, and the places to pull in are found at start. A sleeping map's clock stops instead of being
caught up: rail has no timetable (only dwell at stops), so trains and traffic go on from where they stopped, fires
wait, and only the weather on its roads and ground goes on, a second at a time. Done 2026-12-15 (changes.md): doors at rest and the body world's two map-wide sets are not
walked every tick (doors 0.32 to 0.08 ms and bodies 0.24 to 0.03 ms on albany_or), and a pass lets go at most 6 ms of
tiles. Parked cars were measured and left (about 0.1 ms each, and a parked car still has a state to step). Keeping people
apart is done too (0.6-0.8 to 0.3-0.5 ms a tick), and the two single spikes: the characters' first
finding, 211 ms to 25, and the first shot's hearing, 118 ms to 18. Batch 2 is done.

Measure first: a Release server on the city with test players (the other session's Bot.dll) and
`OPENFPS_PROFILE=1`, to rank these.

- Maps nobody is on. Every loaded map runs every tick: the speedway 179 entities, the city 9,836, albany_or 54,149
  and magnolia_tx 39,450, three of them empty. A map with nobody on it is not stepped at all; when somebody arrives
  it catches up what it can see in a second (traffic and trains set to where their timetable has them), rather than
  being stepped slowly in the dark. Cody, 2026-12-14: "maps with no one on them probably shouldn't even get
  updates".
- The frightened walker's shelter search (every door against every door, every tick, per walker), the one-off
  parking search at start, keeping people apart (every person against every other), the traffic's ten passes over
  every map's vehicles and the lane search for the car ahead.
- Static things visited every tick (building parts, every door, parked cars), and the physics' two map-wide sets
  rebuilt every tick.
- Large tile loads and unloads with no time budget.
- One error boundary per system instead of one per map: a system that throws skips every system after it on every
  tick today.

## Batch 3: many players

- What a player is sent is what they can perceive (Cody, 2026-12-14: an aeroplane taking off is heard across the
  city; somebody talking in a building on the other side of it is not). Each source carries how far it carries:
  its loudness at the source and the law it falls by, so a jet's reach is kilometres and a voice's tens of metres,
  and walls between cut it (the server already has the hearing graph, ServerHearing, for the walkers' ears). Things
  seen but silent go by sight distance. Built on a grid of cells per map, so a player looks only at the cells
  their widest reach covers, instead of every entity on the map, every tick.
- Voice to listeners in earshot only, the frame written once for all of them, flushed once a pass.
- Reused send buffers instead of new ones per message.
- New entities batched, and map streaming on its own channel, so one lost packet does not hold up chat and moves.
  This moves the wire: the server and the Windows client deploy together.
- Measured with 50 to 100 test players before and after.

## Alongside: safety and operations

- A daily copy of openfps.db, seven kept; a schema version; SQLite in WAL mode.
- The friends, roles, teams and map-access files flushed to disk before they replace the old one.
- The seeded admin/admin123: refuse outside connections while it is still the password.
- The text gateway: idle connections timed out; listening on the machine itself unless told.
- Log size kept; a health line (players, tick time, drops) every minute.
- Program.cs (2,700 lines) split into the tick's stages.

Done 2026-12-15 (changes.md): the accounts database is in WAL mode, carries schema version 1 in `user_version` (with the
step from no version to 1) and writes a consistent daily copy with SQLite's backup call, seven kept beside it.
The friends, roles, teams and map-access JSON files are written through one helper to a flushed temporary file and
renamed over the old one.
The default admin/admin123 login is refused from outside the server machine, with the refusal naming the game menu's
Change password action; loopback login still works.
The text gateway listens on loopback unless `OPENFPS_MUD_BIND` says otherwise and closes a connection idle for 30
minutes.
The server log is rolled at 10 MB with at most 7 files kept, and one health line a minute gives players, tick mean
and worst, drops, system faults and awake maps.
The broadcast now sends what each player can perceive: transients and long-range emitters come from their
physical level and the library's spreading law, cut by the walls in ServerHearing; silent things and anything
inside sight distance go by the 1 km sight range. Candidates sit in 50 m cells per map carrying each cell's widest
reach, so a player skips cells that cannot reach them, and a new sound source is defined before its event.
Voice chat is relayed only to same-map listeners in the normal voice's earshot and through walls as
ServerHearing allows; the frame is serialized once for all listeners and flushed once per pass.
Server send frames are written into one reused `ArrayPool` buffer instead of a new byte array per message
(1,000 936-byte state frames: 960,000 bytes before, 0 after warm-up).
New entity definitions go out in one `EntityDefinitionBatch` before a session's states, map data and tile
streaming use LiteNetLib channel 1, and `EntityDefinitionBatch.DeferredAcoustics` separates tile batches from
broadcast batches. The wire hash moved from `d66ff904e3cb` to `6fa68cb63056`; the door fingerprint did not move.
Measured 2026-12-15 with 50 bots on the city (Release, `OPENFPS_PROFILE=1`, 75 s after spawn, bot in
`~/.cache/openfps-build/server-b3-bot`, never committed): against `27ea8d58`, received bytes fell from 186.1 to
96.3 KiB/s per player and server allocation from 75.0 to 54.0 MB/s in the last steady 30 s window, tick average was
22.13 vs 20.30 ms, broadcast average 18.9 vs 29.4 ms and the minute's logged drops 33 vs 292. Batch 3 is done.
`GameServer` is split into a `partial` class under `OpenFPS.Server/Server/`: `GameServer.cs` holds the fields, constructor, `Start`, `Shutdown`, `StartWorld`/`Attach` and shared helpers; `GameServer.Loop.cs` the loop and the tick's named stages; `GameServer.Connections.cs` connections, login and sessions; `GameServer.Maps.cs` manifests, map data, tile streaming and moving between maps; `GameServer.Broadcast.cs` the world-state broadcast, removals and `BroadcastEnvironment`; `GameServer.Sound.cs` player sound, definitions, slides and lightning; `GameServer.Chat.cs` chat, presence and telling; and `GameServer.Interact.cs` the interact key and its helpers. `Program.cs` holds `Program`. Nothing changed in behaviour; the wire hash stayed `7a29cb65cacc`.

## Batch 3 follow-up: the 50-player broadcast cost (2026-12-15)

The first perception build cut bytes per player (186.1 to 96.3 KiB/s) but made `server.broadcast` slower (18.9 to
29.4 ms) and the minute health line dropped more ticks (33 to 292). Follow-up fixes, measured on the same 50-bot city
run (`OPENFPS_PROFILE=1`, Release, 75 s after spawn, bot outside the repository):

- The perception grid skips settled static entities before reading their components, and the resend set is tested
  once per map pass; state updates pack straight into split pieces and reuse a per-length slice buffer; resting
  wheel arrays are reused.
- Non-streamed map join data is cached per map version (geometry, rooms and definition versions), so 48 of 50 city
  joins hit the cache and join allocation fell from 1.12 GB to 125 MB; definitions are built once per map pass;
  body worlds and kerb-side parking places are prepared in Start before the tick loop.

Against `27ea8d58`, last steady 30 s window: `server.broadcast` 18.88 to 14.83 ms; health tick mean 23.05 to
17.13 ms; worst 773.95 to 745.07 ms; drops 33 to 20 (all on the startup tick, none at join or steady state);
allocation 75.0 to 33.0 MB/s; bot receive bytes 186.10 to 141.48 KiB/s. Per-broadcast state bytes per bot stayed
near the first perception build (5.79 to 5.83 KB); per-second bytes are higher than that overloaded build's 96.28
KiB/s because it now broadcasts 23 times a second instead of 15. Wire hash `6fa68cb63056`, door fingerprint
`90de782fe5a3`: server only.
