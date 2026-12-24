# OpenFPS manual

Part 1 is for players. Part 2 is for people running a server.

This manual describes the Linux (GTK) client. The Windows client has the same keys, lists, menus
and dialogs, with these differences:
- Its settings are in `%APPDATA%\openfps\client.json`. Its logs are in a `logs` folder beside the
  game, or in `%LOCALAPPDATA%\openfps\logs` if the game folder cannot be written to.
- It speaks through NVDA when NVDA is running, and through Windows' own voice (SAPI) when it is not.
  With NVDA running, the game leaves NVDA to read menus and dialogs and only plays the interface
  sounds.

---

# Part 1: Playing

## Starting the client

Run `./run-gtk-client.sh` from the OpenFPS folder. It builds the client and starts it. Speech goes
to Orca when Orca is running, and to speech-dispatcher otherwise.

The main menu has five items: **Connect**, **Create account**, **Saved Servers**, **Settings** and
**Quit**. Use Tab or the arrow keys to move and Enter to choose.

### Connecting

- **Connect** logs in to your preferred server. If its password is saved, you go straight in.
  Otherwise the Connect dialog opens with the cursor in the password field. If you have no saved
  server yet, Saved Servers opens instead.
- The **Connect dialog** has: a status line (it repeats the last message), Server address (for
  example `127.0.0.1:33288`), Username, Password, a "Remember password" checkbox, Connect, Create
  account and Cancel. Escape closes it. If the login fails, the cursor returns to Username.
- **Create account** on the main menu makes a new account on your preferred server. The Create
  Account dialog opens for that server with Username and Password blank and the cursor in Username.
  It has only Create account and Cancel. A password must be at least 8 characters, a username 3 to
  20. Some names are reserved (such as admin, server and staff).
- The account already saved for that server is not used or changed. Once the new account is made
  you are logged in with it, and it is saved as a second entry for that server; choose which entry
  is preferred in Saved Servers. With no saved server, Saved Servers opens instead. If the account
  cannot be made, the reason is said, the cursor goes to the status line (which repeats it), and
  nothing stays connected.
- **Create account** in the Connect dialog makes a new account with the username and password you
  typed.
- After you log in by hand, the server is saved for you. The first server you save becomes your
  preferred one.

While it connects, a small Connecting window takes focus. The client says "Connecting to" and the
saved server's name (or the address you typed), then "Escape to cancel". The arrow keys, Tab, Enter
and Space do nothing there, so the menu behind stays where it was. Control, Alt, Shift, Insert and the
keypad still reach your screen reader.

- If the server does not answer, the client keeps trying for about 30 seconds. It says "The server
  is not answering yet; still trying. Escape to cancel." once, then "Still trying, 15 seconds." and
  so on, no more often than every 10 seconds. A quiet low tick sounds with each try. It gets in as
  soon as the server answers.
- If the 30 seconds run out, it says why it could not connect ("The server did not answer. Check the
  address and that the server is running.") and the cursor is back where it was.
- **Escape** stops trying. It says "Cancelled." and the cursor is back where it was: on Connect, on
  the server in Saved Servers, or in the Connect dialog.
- A refusal (a wrong password, a full server, a different build) is said at once, with no retrying.

Login refusals you may hear:
- "This client does not match the server": your client was built from a different version than the
  server. Get a client built from the same version. The message gives both build numbers.
- "You are already logged in as NAME": an account can be in the game once at a time.
- "Too many attempts": wait a few seconds. Ten wrong passwords in a row lock a name for 15 minutes.
- "A new password is needed for this account. Choose a new password to finish logging in.": the
  account's password was reset with a one-time password. The Change Password dialog opens for that
  server with the current password filled in; type the new password twice and choose Change password.

### Saved servers

A list of servers. Move with the arrow keys; Enter on a server connects to it. The buttons are
Connect, Set as preferred, Add, Edit, Remove, Change password and Close. Each server is read as its
name, address, user name, and "preferred" if it is your preferred server. When the password is saved,
the list stays open while it connects and closes once you are logged in, so a connect that fails or
is cancelled leaves you on the same server. Without a saved password, the Connect dialog opens in
its place.

**Change password** opens a dialog for the selected server: Current password or one-time password,
New password, at least 8 characters, and New password again, all masked and read with their labels.
Change password connects, logs in, changes the password, says the result and disconnects. If the
password was remembered for that server it is updated; if the change fails the reason stays in the
status line and the dialog stays open. Escape or Cancel closes it.

### Entering the world

While the map loads, a soft note sounds at every tenth of the way, rising an octave from start to
finish; the loading window shows the same progress. Then a rising chord plays, the world fades in
over about a second, and the client says the map and the place you are in.

When you log out, the server keeps where you were, your health and what you carry. You come back
there next time. If you left in the world (see "The world"), you come back to the same spot: the
loading screen says "Building the world: 12 of 41 tiles." until the ground round you is ready. If it
cannot be built within 30 seconds, you arrive on the server's landing map instead.

### Leaving, and losing the connection

- **Escape** in game opens the game menu: **Keep playing**, **Main menu**, **Quit**, **Settings**
  and **Change password**. The cursor starts on Keep playing, and Escape closes the menu. Main menu
  and Quit log you out first; the world fades out over half a second. Settings opens the same window
  as the main menu's, over the game, and F2 opens it directly; saving applies the changes at once,
  Escape or Cancel closes it, and focus returns to the game. While it is open game keys do nothing.
  Change password changes the password over the live connection with the same Current password,
  New password and New password again fields, says the result and leaves you in the game; Escape or
  Cancel closes it and returns focus to the game.
- If the connection drops, the client says "Disconnected from the server", the reason, and
  "Reconnecting. Escape to cancel." It stops every sound in the world, the Connecting window takes
  focus, and it tries to log back in every 3 seconds with a quiet tick, saying "Still trying" no more
  often than every 10 seconds. When it gets back in it says "Reconnected" and loads the map again.
  After a minute without success it says "Could not reconnect" and goes back to the main menu.
  Escape during this stops trying: it says "Stopped reconnecting." and goes to the main menu.

## Keys

No game key uses Alt, and only one uses Control: Control+B, the build dialog, on a map you may edit.
So your screen reader keys keep working, and Control still silences speech as usual. Inside the world
editor dialog, Control+Tab changes tab.

### Moving

| Key | Action |
|---|---|
| W, S, A, D or the arrow keys | Walk forward, back, left, right |
| Shift with a movement key | Run (1.6 times walking speed) |
| Space | Jump |

A quick tap moves you a short step (about 15 cm). There is no crouch. Walking into the edge of the
map says "Edge of the map".

### Turning and looking

| Key | Action |
|---|---|
| J / L | Turn left / right |
| O / K | Look up / down |
| Shift with J, L, O or K | Fine turn: 1 degree per tap |

A tap turns you to the next 45-degree mark (north, north-east, east and so on). Holding the key
for more than a third of a second turns you smoothly at 180 degrees a second; with Shift held, 20
degrees a second. You cannot turn while riding in a vehicle: you face the way it faces.

With the pictures on, a left click in the game window captures the mouse: the pointer is hidden and
held to the window, and moving it turns and looks as J, L, O and K do, without snapping to the
45-degree marks. That click captures and does not also fire or interact; left clicks after it do
what Enter does (fire a gun, or interact with empty hands), and the right button raises and lowers
the scope as Numpad `*` does. Mouse look is ignored while riding, is divided by the scope's power
while the scope is raised, and turns the camera while it is up (`=`). Escape releases the mouse
(and opens the game menu); it also releases when the console, a menu or dialog opens, when the
window loses focus, when the pictures are turned off, and when you leave the game. It does not
capture again without a new click. "Mouse look sensitivity" (degrees per count, 0.07 by default) and
"Invert mouse up and down" are in Settings; the wheel is not used.

### Finding out where you are

| Key | Says |
|---|---|
| C | Your coordinates: east, north, height, in metres (the same numbers in both unit systems) |
| F | The way you are facing |
| Z | The area you are in. When driving: road, heading, lane and speed |
| P | What is ahead of you: name, material and distance, up to 20 m. With nothing ahead, the area and your facing |
| Shift+P | Named things within 20 m, with directions in words (in front, right, left behind and so on) |
| Comma, period | Step to the previous or next thing of the chosen kind, nearest first: its name, direction, distance and floor, and its beacon once |
| Shift+comma, Shift+period | Change the kind: doors, entrances, stairs, items, nature, people, vehicles, places |
| N | Narration of what is ahead on or off (on by default) |
| H | Health and energy, in percent (in the driver's seat H is the horn; Shift+H says them there) |
| U | Eat, drink or use what you hold (in the driver's seat U is the siren) |
| B | How out of breath you are |
| I | Your inventory as a list (see Lists) |
| Shift+I | What you are carrying, in one sentence. With both hands on a cart's handle, what is in the cart |
| = | Raises the audio camera, a place to listen from apart from your body (see The audio camera) |

- Comma and period look up to 100 m away. A thing one floor up or down counts as further than one
  on your floor. The kind you chose is saved.
- A push mower somebody walks behind is under People, not Vehicles; a machine nobody walks is in
  neither.
- A door with a wall between you and it is still named, but its beacon would not be heard through the
  wall, so you hear "behind a wall" instead. Find the way round to it: a barn's doorway, for example,
  may face the street, away from the house's doors.
- Narration (N): as you turn, look and walk, the client says what is now in front of you, and what
  passes in front of you. `/narrate on|off` does the same as N.
- Bumps: walking into something plays a knock from where you touched it and says its name. The knock
  is your hand, foot and shoulder striking the thing, so it sounds of what it is made of and its shape
  and size: a stud wall's board, a glass door in its latch, a car's panels. Only you hear it. `/bumps
  on|off` switches it.
- Edge warnings: walking toward a drop more than half a metre down, the client says how far it is once,
  in your units ("Edge ahead, 3 metre drop"). Over water it says "Edge ahead, water below"; with no
  ground within 50 metres, "Edge ahead, a long drop". A kerb, a step, a stair and a walkable slope are
  not edges, and neither is a drop behind a parapet or a closed door. `/edges on|off` switches it; it
  is on by default.
- The client also says the name of each area as you walk into it, and the name of certain objects
  when you come within 3 m of them.

### The audio camera

Equals raises a camera: a place to listen from that is not where you stand, for finding what is round a corner, across
a street or over an edge before you go there. Everything is then heard from it, with the doors, rooms and weather it
sits in. Your own feet, breath and what you carry stay at your body and are heard from the camera, and a soft tick
marks your body so the way back is always heard.

| Key | While the camera is up |
|---|---|
| W A S D, the arrows | Move the camera, not you. A tap is a metre; hold to glide |
| Page Up, Page Down | Raise and lower it |
| J L K O | Turn it, as they turn you |
| P, Shift+P | What is ahead of the camera, and the scan from it. P looks through glass: "through the window: shelves, a clerk" |
| Comma, period, C | The things near the camera, nearest first, and where the camera is |
| =, - or Escape | Bring it home |

- It stops at walls, closed doors, fences and windows, though it hears through a window. It goes no further than 30
  metres from you, and only to places you could see from where you stand.
- It says where it is when it stops: "camera at 12 metres, inside the shoe store's window". Over an edge it adds the
  ground below: "ground 6 metres down", or "water below". Distances are in your units.
- Anything that touches your body brings it home with a cue: a hit, a shot, someone taking hold of you or moving
  you, or a car coming at you. Someone walking up to you is said from the camera, "someone beside you".
- It cannot go up on a vehicle, at a scope or when dead, and a map change or logging out brings it home.

### Doing things

| Key | Action |
|---|---|
| E | Interact (see below) |
| Shift+E | At a basin you face: put its plug in or pull it out. Otherwise knock on the nearest door, or with no door in reach on whatever is in front of you |
| G | Pick up the nearest thing within reach. With several things in reach, a short list: Up and Down move, Enter or G takes, Escape closes. A thing you chose with comma or period is taken directly. At a shop shelf it takes one product; holding a cart's handle it puts what you take into the cart |
| Q | Drop what is in your hands. Facing a shelf that holds the same product, it puts the product back and raises the shelf's count |
| Shift+Q | Throw what is in your hands where you are looking, up or down included |
| R | With a gun in your hands: reload. In a vehicle: wind the windows. Otherwise: sling what you hold onto your back |
| Shift+R | Draw: take the first thing on your back into your hands |
| Enter | Fire the gun in your hands. With no gun, Enter interacts, like E |
| X / Shift+X | Move the fire selector on the gun in your hands on / back |
| Y / Shift+Y | The admin gun's calibre on / back (administrator only) |
| T | On foot: clap your hands. In the driver's seat: engine on |
| Shift+T | Engine off (driver's seat) |
| V | Voice chat on / off |
| Escape | Game menu: Keep playing, Main menu, Quit |

What E does, in order:
1. A thing on the ground within 2 m: picks it up. It takes the one you chose with comma or period,
   else the one in front of you, else it opens a list to choose from. It then says if others are
   still within reach.
2. A tap or a gas hob you are standing at (within about 1.3 m), the nearer of the two: turns the tap on
   or off, or on a hob lights the next burner (with every burner lit it turns them all off). Holding a pan
   or kettle at a tap, E fills it to three quarters instead. With a pan on the hob, E turns the knob under
   the pan you set down last: high, medium, low, off. The tap's plug is separate:
   Shift+E at a basin you face puts it in or pulls it out.
3. A shut door within reach: opens it. Between two doors (a corridor's doors facing each other), or a
   door and a vehicle, the one you face wins, else the nearer, measured to its doorway. A door on the
   floor above or below is never in reach.
4. In a seat: gets you out (if your door is shut, the first press opens it).
5. Beside a vehicle: gets you in (the first press opens its door).
6. An open door within reach: shuts it, chosen the same way.

Doors and vehicles are within reach up to about 5 m.

**Shelves and carts.** A shop shelf holds a list of products and counts instead of one body per tin.
G at a shelf takes one product into your hands and says how many are left; the product is read with
its count in G's list ("Beans, 12, shelf at chest height, left in front"). Q while facing a shelf of
the same product puts one back and raises its count. While both hands are on a cart's handle, G puts
what you take straight into the cart and says how many things are in it; its room is by volume and by
mass, and a full cart says which limit it has reached. Let go and press G at the cart to have its
contents as the list. Shift+I with a cart in your hands reads what is in it. A basket or a bag is the
same kind of container, carried.

**Knocking and tapping.** Shift+E (or `/knock`) knocks three times on the nearest door. With no door
within 5 m it knocks on the solid thing in front of you instead (a wall, a fence, a car), and
`/tap` taps it twice with a fingertip. Either sounds of what the thing is made of, its shape and its
size, so it is a way to hear what something is. Everyone near hears it. Nothing is said when it works;
with nothing in reach you are told so.

**A tap's plug.** Standing at a running water basin and facing it, Shift+E is the plug instead: it says
"plug in" or "plug out". A sink and a washbasin are placed with their plugs in, so E runs the tap and
fills the bowl, and shutting the tap leaves the water standing; pulling the plug drains it, gurgling.
A shower tray's plug starts out. A door you face still takes the knock, and a basin you are not facing
does not.

**Voice chat (V).** It uses the microphone chosen in Settings. While it is on, everyone on your map
can hear you, from where you stand: closer is louder, and walls muffle you as they would anyone
talking. You hear other players the same way. You also hear your own voice in the room you are in:
the surfaces round you answering it and the room's reverberation, never your voice itself. Use
headphones.

### Guns

- Only the AKM, the Glock 17 and the M700 exist as things you can hold. Staff give them with
  `/give`.
- Enter fires. On automatic, hold Enter; letting go stops it.
- X moves the fire selector; Shift+X moves it back. It says the setting. The AKM has safe, auto and
  semi. The M700 has a safety. The Glock has none ("This gun has no selector"). On safe, Enter does
  not fire.
- R reloads. It takes as long as the real thing, and you cannot fire until it is done. An empty gun
  clicks.
- After a hit you hear its chime and what you hit and how far: "Hit pedestrian at 17 metres.",
  "Killed sean at 40 metres.", "Hit concrete at 17 metres", in your units (feet and miles under US).
- Aim assistance: a shot from the hip near somebody in plain view is turned onto them. It is on by
  default. `/aimassist off` or the Settings checkbox turns it off.

**The admin gun** is the administrator's alone. It never runs dry and is never reloaded.
- X and Shift+X set what it does to what it hits: kill, vaporize, freeze or inspect.
  - Kill: a lethal round.
  - Vaporize: removes the thing hit. A vehicle goes whole, unless somebody is in it. Floors and
    ground are refused. A player is killed instead. Something from the map file comes back when the
    server restarts, unless the map is saved after.
  - Freeze: a person or vehicle cannot move for 10 seconds. A frozen player is told.
  - Inspect: says what the thing is, whose it is, and its id.
- Y and Shift+Y change the calibre: which gun's rounds and report it fires. `/calibre NAME` picks
  one by name. The calibres are the AKM, AR-15, Glock 17, service pistol (.45), pump shotgun, .357
  revolver and M700.
- `/admingun` says how it is set. `/admingun report 1` to `5` picks one of five report sounds;
  `/admingun report 0` goes back to the calibre's own.

### The scope

Only a scoped rifle has one; the M700 does. Turn Num Lock on: with it off your screen reader uses
the keypad. Raising the scope says so if Num Lock is off.

| Key | While the scope is up |
| --- | --- |
| Numpad * | Raise or lower the scope |
| Numpad 8 / 2 / 4 / 6 | Aim up / down / left / right. A tap is a small step, a held key sweeps; both get smaller as you zoom in. Without a keypad, J L K O do the same |
| Numpad 5 | What the crosshair is on: what, how far, how high, how it is moving |
| Numpad 7 / 9 | Previous / next person or vehicle in view; the aim does not move |
| Numpad + / - | Zoom: 4, 8 or 12 power |
| Numpad 1 / 3 | Turret down / up a click; says the distance you are zeroed for |
| Numpad . | Rangefinder |
| Numpad 0, held | Hold your breath: the crosshair steadies for about five seconds |
| Numpad / or Enter | Fire |

With the scope down, Numpad / opens the command line, like `/`.

A machine somebody walks behind, such as a push mower, is a person to the scope; a machine with
nobody at it is not picked out.

The guidance tone pulses faster and higher as you near someone and holds a note when you are on
them; `/scope tone off` silences it. Bullets fall and drift with the wind and take about a second
to reach 600 metres: set the turret for the range and aim ahead of anyone walking. Commands:
`/scope`, `/zoom in|out|N`, `/range`, `/zero DISTANCE`. `/zero` is typed in your units: feet in US,
metres in Metric, and the scope says the zero and the range back the same way.

### Doors

Doors come in kinds, and each works as the real one does.

- A door with a knob or lever (houses, flats): E opens it and E shuts it. It stays as you leave it.
- A steel door with a push bar (fire, stair and service doors): E opens it. Its closer starts it back
  a second after the last person leaves the doorway, slowly and then quickly for the latch. If nobody
  goes through, it starts back 3 seconds after it is fully open. In the city's towers every storey's
  corridor has one onto the stairs (since 2026-10-11): you push it from the corridor, it swings into
  the stairwell, and it shuts behind you, so the street's sound no longer comes up the stairs into the
  corridors.
- A glass front door (the towers' street doors): locked from the street. E unlocks it with your key
  and you pull it open. From inside you push the bar. It swings out over the pavement. Everyone has
  the key for now. A closer shuts it a second after the doorway is clear, and it locks again.
- A glass door you pull (some shops; none on the city yet): pulled from outside, pushed from
  inside; a closer shuts it a second after the doorway is clear.
- An automatic sliding door (the airport terminal's entrances): it opens by itself when anyone
  comes within 2.5 m of it, from either side, and shuts 2 seconds after they have gone. E does
  nothing to it.
- A patio door (each house's garden side): E slides it open and E slides it shut.
- A lift's doors: moved by the lift, never by hand. There are no lifts yet.

A hinged door is pushed from one side and pulled from the other. Room doors open into the room;
exit doors (push-bar doors, the towers' front entrances, the roof and terminal doors) open outward.
A push bar is only on the inside. E says how it opened: "You push the door open", "You pull the
door open", "You push the bar and the stair door swings open", "You unlock the front entrance with
your key and pull it open", "The patio door slides open".

No door moves into a person. A closer waits, an automatic door opens again, and you cannot shut a
door while someone is in the way of it ("Someone is in the way of the door"). If you are standing in
the doorway yourself, you are told to step out of it first. A door pushed open into someone stops
against them. People in the street use doors the same way.

### Lists

| Key | List |
|---|---|
| F5 | Players on the server |
| Shift+F5 | Players on this map |
| F6 | Maps |
| Shift+F6 | Your maps |
| F8 | Friends |
| F2 | Settings, in game (see "Settings"); not a list |
| F12 | The world editor dialog, on a map you may edit (see "The world editor"); not a list. Elsewhere it does nothing |
| Control+B | The build dialog, on a map you may edit (see "Building quickly"); not a list |
| I | Your inventory |

Inside a list:
- Up and Down move. Enter or Right chooses. Escape, Left or Backspace goes back.
- A letter jumps to the next item starting with that letter.
- You stand still while a list is open. F5, F6 and F8 switch straight to another list; F12 opens the
  editor dialog over it.
- Choosing a **player** or **friend** gives: Private message, View profile, and Add or Remove
  friend. Staff also get Where is.
- Choosing a **map** takes you there. A map is read as its name, how many players are on it,
  "private" if it is private, and "you are here" if you are on it.
- The **inventory** reads each thing and where it is: "AKM, 30 rounds, on your back". Choose one
  for what to do with it: take it in your hands or sling it on your back, or drop it. Ten rifles of
  the same name are ten entries.
- When E finds several things on the ground and none in front of you, it opens a **Take** list.
- G opens a **Take** list when several things are in reach: loose things, a shelf's products with
  their counts, or a cart's contents. It reads each as its name and where it is, most nearly in front
  first, at most eight. Up and Down move, Enter or G takes, Escape closes.

### Chat keys

| Key | Action |
|---|---|
| / | Open the command and chat line |
| [ and ] | Read the previous / next chat message |
| Shift+[ and Shift+] | Switch chat buffer |

## Interface sounds

- Moving in a list: a tick. At either end of a list: a low knock.
- Choosing: two rising notes. Going back: two falling notes.
- Loading a map: one soft note per tenth of the load, rising.
- Entering the world: a rising chord.
- Trying to connect again, or to reconnect: a quiet low tick with each try.
- Chat: one soft note for your map, two rising notes for everyone, three rising notes for a
  private message to you, three notes up and back down for your team, two falling notes for the
  server, a bright chord for an admin.
- Voice chat switched on: one short note. Switched off: the same note, then a lower one.
- Your shot hits someone: two high notes struck together. Your shot kills them: three quick rising
  notes. Only you hear these.
- Another player online: a chord rolling upward, on a hollow triangle tone. Logged out: the same
  chord rolling downward. Lost connection: a chord stopped short, then two broken stabs. Away: a soft
  chord sinking lower. Back: a soft chord rising.

You can turn these off or change their volume in Settings. "Online and offline sounds" turns off
only the presence sounds; the notices are still read in the All buffer.

## Chat

Press `/` to open the chat line. Type a message and press Enter.

- Plain text goes to everyone on **your map**.
- `/all message` goes to **everyone on the server**.
- `/pm name message` is a **private message**.
- `/t message` goes to **your team**, on any map.
- `/motd` repeats the message of the day. The server sends it to you once when you arrive.

A message is read with who said it: their name, their team in brackets, then their role if they are
not an ordinary player. For example "admin [Mafia] Owner: hello", "sean [Mafia]: hello",
"bob Developer to all: hello", "kim: hello". A team message leaves the team out.

There are four chat buffers: **All**, **Map**, **Private** and **Server**. Team messages go in
Private. Each keeps the last 500 messages. Use `[` and `]` to read messages in the current buffer
and Shift with them to change buffer. Private, team and server messages are always spoken. Other
messages are spoken when you are in their buffer or in All, which is the default.

## Commands

Type these on the chat line. The `/` is optional and case does not matter.

- `/help` (or `/commands`, `/?`) lists the commands you can use. `/help command` says how to type
  one and what it does. `/help settings` lists your own sound settings.
- A mistyped command is answered with the nearest one: "Did you mean /give?"
- A player can be named by the start of their name when only one player's name starts that way.
- `/afk` (or `/away`) marks you away; everyone hears "cody is away". After five minutes of doing
  nothing you are marked away anyway. Anything you do marks you back.

### Around you
- `/scan`: named things within 20 m (the same as Shift+P).
- `/doors`: doors within 20 m, whether each is open or shut, which way and how far.
- `/open [name]`, `/close [name]` (or `/shut`): a door.
- `/knock [name]`: knock on the nearest door, or the door named (the same as Shift+E). With no name and
  a basin you face within reach, it works the plug instead; with no name, no such basin and no door in
  reach, it knocks on whatever is in front of you.
- `/tap`: tap whatever is in front of you with a fingertip, to hear what it is made of.
- `/clap`: clap your hands (the same as T on foot).
- `/room [radius]`: whether the walls around you form a room, and what is missing if not. The
  radius is 12 m unless you give one.

### Vehicles
- `/enter [seat]` (or `/board`, `/getin`): get in. `/exit` (or `/getout`): get out.
- `/seats`: the seats and who is in them.
- `/ignition on|off` (or `/key on|off`): the engine, from the driver's seat.
- `/window [down|up|half]` (or `/windows`): the side windows. On its own it winds them the other way.
- `/horn`: a half-second blast on the horn, from the driver's seat (H held sounds it for as long as you hold it).
- `/siren [on|off|wail|yelp|phaser|hilo|next]`: the siren, on a vehicle that has one (U and Shift+U).
  On its own it switches the siren on or off. Naming a tone switches it on in that tone.
- `/drivecues`: which driving sounds are on. `/drivecues on` or `off` switches all of them (Shift+K);
  `/drivecues guide|lines|clicks|brake|speed [on|off]` switches one. Saved.

### Carrying
- `/take [name]` (or `/get`, `/grab`, `/pickup`). With both hands on a cart's handle, what you take
  goes into the cart.
- `/drop [name|left|right|all]` (or `/putdown`). Facing a shelf that holds the same product, a thing
  you drop goes back on the shelf and raises its count.
- `/stow [name|left|right|all]` (or `/sling`): put on your back.
- `/draw [name]` (or `/equip`, `/wield`, `/unsling`): take into your hands.
- `/hands`: what is in your hands. `/inv` (or `/i`, `/inventory`): everything you carry; with both
  hands on a cart's handle, what is in the cart.
- `/hand [name]` (or `/offer`): give what you hold to the person beside you, if they will take it. On
  the city that is Alex, who asks everybody for something; he keeps it and thanks you.
- `/use [name]` (or `/eat`, `/drink`, or U on foot): eat or use what you hold. Food puts back energy: a
  tin of beans about a sixth of a full store. A bandage gives back 10 points of health and a first-aid kit
  50. Rice, chicken and other raw food need cooking first, and burnt food is refused too.
- `/health` (or `/energy`, `/hp`): your health and your energy, as H says them.

### Cooking
Every flat in the city has a gas hob beside its kitchen sink.
- Put a pan down (Q or `/drop`) standing at a hob, and it goes on the free burner that suits it; the
  frying pan takes the large front left one. A lid put down there goes on the newest pan without one,
  and food put down goes into the newest pan with room.
- E at the hob turns the knob under the pan you set down last: high, medium, low, off.
  `/heat [BURNER or PAN] off|low|medium|high` turns a named one, as `/heat saucepan low` or
  `/heat front left high`.
- E at a tap holding a pan or kettle fills it to three quarters; the tap runs while it fills. `/fill [AMOUNT]`
  fills it by litres, or quarts in US units, and `/empty` (or `/pour`) pours it out.
- Shift+I at a hob reads each pan on it: its burner and knob, its heat, its water, its lid and its food.
- You are told when the water boils, a pan boils dry, food starts to burn, and food is cooked or burnt;
  anyone within 6 m hears the same. Cooked food is renamed ("Cooked chicken breast"); `/take chicken` or
  G takes it out of the pan, and U eats it.
- Chicken breast on medium takes about 11 minutes; rice, lidded and turned down to low once it boils,
  about 17 more. On high, chicken burns in under 10.

### Energy
You have food energy as well as health, a day's food when full. Being in the world spends it slowly, and
moving on foot spends it faster: about 48 minutes of running, or 75 of walking, takes a full store down to a
quarter; standing about, nearly a day. Above a quarter it changes nothing. Below a quarter your run is
shorter, two minutes at a quarter and less as it falls, and once you are out of breath you walk until you get
your breath back. You are told when you are hungry, very hungry and out of energy. Hunger never kills you.
Energy is kept when you log out and when you die.

### Money
- `/wallet`: how much money is in your wallet.
- `/pay PLAYER AMOUNT`: hand money to another player standing within 3 metres. The amount is in dollars,
  or dollars and cents: `12` or `12.50`. They hear that you paid them.

### Guns
- `/fire` (or `/shoot`): fire the gun in your hands.
- `/reload`, `/ammo`: reload; what is in your gun and the spare rounds you carry.
- `/selector [next|back|safe|semi|auto]`: the fire selector (X and Shift+X).
- `/cease`: let go of the trigger (letting go of Enter sends it).
- `/aimassist [on|off]`: aim assistance from the hip. Saved.
- `/units [us|metric]`: the units for what the game says and reads (see Settings). Saved.
- `/scope [tone on|off]`, `/zoom in|out|N`, `/range`, `/zero [metres]`: the scope (see The scope).
- `/calibre NAME|next|back` (or `/caliber`), `/admingun [report N]`: the admin gun (administrator).

### People
- `/friend add name`, `/friend remove name` (or `/unfriend name`), `/friends`.
- `/profile [name]` (or `/whois`): a player's role, real name, whether they are online, away or
  idle, and which map they are on.
- `/realname [name]`: the real name your profile shows. `/realname clear` removes it.
- `/perms`: what you can use. `/perms all` lists every permission.

### Teams
- `/team`: your team, who leads it, and how many are online.
- `/team create NAME`: start a team; you lead it. Names are 2 to 20 letters, digits, `-` or `_`.
- `/team invite PLAYER`: any member can invite.
- `/team join NAME`: join a team that invited you, or an open one.
- `/team leave`: if the leader leaves, the longest member leads.
- `/team list [NAME]`: members and who is online.
- `/team kick PLAYER`, `/team open`, `/team close`: the leader only.
- `/t MESSAGE` (or `/team chat MESSAGE`): talk to your team.

A team holds up to 16 players. Your team's player beacons sound on a different instrument.

### Maps
- `/join map` (or `/travel`): go to another map. With no map named, it lists the maps you can
  enter: public maps, your own maps, maps you are invited to, and, if you are a moderator or
  developer, any map.
- `/map`: the map you are on, whose it is, and whether it is public.
- `/map new NAME`: make a map of your own, flat ground 100 metres (328 feet) square, private, and go there. A name
  is 2 to 24 lower-case letters, digits, `_` or `-`, starting with a letter. Up to 3 each.
- `/map public`, `/map private`: let anybody in, or only you and the people you invite.
- `/map invite NAME`, `/map uninvite NAME`. The person is told.
- `/maps`: the maps you can go to. `/maps mine`: your own, and who is invited.
- `/setmapsize`: the size of the map you are on. `/setmapsize EAST NORTH HEIGHT`: change it, in
  your units (metres, or feet under US), on a map you own (or any map, with `maps-any`). The map's south-west corner at the ground
  stays where it is, so nothing on the map moves: a new map is 100 by 100, 40 high, from -50, -50, 0,
  and `/setmapsize 200 300 40` makes it reach 150 east and 250 north. East and north are 10 to 4,000,
  the height 5 to 1,000. If anything on the map, or the spawn point, would be left outside, it says
  how many and names up to three, and changes nothing; add `force` to do it anyway (nothing is moved
  or deleted, it is just past the edge). Anyone standing past the new edge is brought inside at their
  next step. Natural ground is laid again under the new size where the map's own ground does not
  reach. Kept in the map's overlay file, and the editor's undo takes it back. The server's own maps
  (the city, the speedway, the real places) are made by programs in `tools` and are refused. Also on
  the world editor's World tab: Map size.
- `/detail low|medium|high`: how much of a large map is loaded round you. The maps of real places
  (magnolia tx, albany or) are sent in 250 m tiles: everything within 150, 300 or 500 m, and the
  what sound notices from further off (the ground, roads, the outsides of buildings with their front
  doors, woods and trees, fences and hedges) out to 500, 800 or 1,200 m. Tiles load and drop as you
  move.
  Medium is the default. Saved. Other maps are always loaded whole.
- `/graphics on|off|auto|opengl|vulkan|gpu fast|gpu system|scale PERCENT`: the world drawn in the game window, what
  draws it, which graphics card OpenGL uses, and how many of the window's pixels it draws. Saved. Auto is the
  default: at the next start of the pictures it chooses Vulkan when the machine has a discrete graphics card and
  OpenGL when it has only an integrated one, and an unknown machine falls back to Vulkan. With no word, `/graphics`
  says whether the pictures are on, what the setting is, and what it resolved to. On a laptop with an NVIDIA card
  and an integrated chip, `gpu fast` (the default) has OpenGL draw on the NVIDIA card, from the next time graphics
  start; `gpu system` leaves the choice to the system, which usually picks the integrated chip. Vulkan already
  uses the NVIDIA card first.
- `/exposure gentle|steady|eye`: how the picture brightens and darkens with the light. Gentle (the default)
  follows it slowly, and only half as far when you look out of a door; Steady is set by the time of day and the
  place alone, never by where you look; Eye adapts quickly, as an eye does. Saved.
- `/glare on|off`: the soft halo round bright lights such as street lamps and headlights. On by default. Saved.
- On a map you own you have the building commands: `/spawn`, `/move x y z`, `/savemap`, the
  building verbs and the sound tools (see Staff commands).

### Teleporter
- `/tp PLACE`, `/tp PLAYER`, `/tp MAP`, `/tp x y z` (or `/goto`, `/teleport`): needs a teleporter in
  your hands or on your back. Without one: "You don't have a teleporter."
- A place is a named area or room, on your map or another you may enter. Part of the name is
  enough. A room puts you on its floor, at a clear spot near its middle.
- It has unlimited uses. It charges for two seconds, and people hear you leave and arrive.
- A teleporter is a premium item: only the administrator can give one.

### Building
- `/prefabs`: the objects that can be placed. `/composites`: saved groups of objects.

## Dying

- A player who is killed falls where they were. Their body stays there as an item: "body of NAME".
- Beside it is a bag of everything they carried: "NAME's belongings".
- You are told "You are dead. You come back in 60 seconds", and again at 10 seconds. You come back
  at the map's start with nothing.
- E near someone's belongings takes what is in the bag: into your hands, then onto your back while it
  takes the weight, and spare rounds into your pockets. What will not fit stays in the bag.
- E near a body lifts it over your shoulder. It takes both hands, will not go on your back, and you
  walk at 1 metre a second while you carry it. `/drop` or Q sets it down. A body is an item beacon.
- A pedestrian who is killed leaves a body too, and somebody else comes walking along later.
- A body or bag nobody carries is taken away after 30 minutes. A map keeps at most 30 of each.

## Travelling between maps

Choose a map in the F6 list, or type `/join` and the map name. The client says "Travelling to" the
map, loads it and puts you in. You stay logged in.

The F6 list has two parts when the server has the world open: **The world** (real places to arrive at)
and **Maps** (the game's maps and players' own).

## The world

One world of real places, built by the server the first time anyone goes near a place and kept after
that:
- The ground, from the US Geological Survey's elevation survey: hills, banks and creek beds.
- What the ground is (woods, grass, wetland, built-up land, water, fields and bare ground), from ESA
  WorldCover, with the woods' trees.
- OpenStreetMap's roads, each in its own width and surface, with sidewalks where they are mapped and a
  named place over each road and junction, and driveways.
- Buildings from Overture's footprints, each with walls, a floor, a roof, a room and a front door
  facing the nearest road; sheds, garages and barns are solid. Every outside door has a landing and
  steps up to it. A house without an address is "House off Main Street".
- Magnolia and Albany are in the world as their maps have them, with their houses, roads and traffic.

There is no traffic on the world's own roads yet, and no addresses, lots or lawns.

- Choose a place under "The world" in F6, or type `/join world magnolia`. `/join world` on its own
  lists the places.
- `/join world address 1042 Belmont Ave SW, Albany, OR` arrives at any US street address (the Census
  Bureau's geocoder is asked).
- The first visit to a place takes a moment: you hear "Building the world at ...". Arriving waits on the
  loading screen ("Building the world: 12 of 41 tiles.", said every 5 seconds) until the ground round you
  is built, then you arrive.
- Tiles are made round you as you go, 250 m at a time, the ones you could reach soonest first. If you
  walk to one that is not made yet, you are stopped at its edge with a short low tone and the words "Not
  built yet. Wait here, or turn back." When it arrives you walk on. A car you drive is braked to a stop
  short of it.
- `/map` says where you are by the place you arrived at ("the world, 1.2 kilometres north east of
  Magnolia, Texas, 31907 Bobcat Lane"). Builders also get the grid square, and may type a latitude and
  longitude: `/join world 30.1237, -95.7409`.
- A frame of the world reaches 6 km each way from where it was first arrived at; past that is its edge.

## The world editor

F12 opens the world editor dialog. It changes the map you are on, while you play: there is no build
mode, you walk and collide as usual. While the dialog is open you do not move, so "in front of you" is
from where you stood when you opened it. The design is in docs/WORLD_EDITOR.md.

Who may use it:
- Developers, the administrator and the owner role, on any map.
- A map's owner, on that map.
- People the owner names with `/map editor add NAME` (and `/map editor remove NAME`), on that map.
  `/map editor` lists them. Naming an editor also invites them in.
- For anyone else F12 does nothing: no sound and no words.

The dialog:
- Four tabs: Place, Edit, Build and World. Control+Tab and Control+Shift+Tab change tab, as do
  Control+Page Down and Control+Page Up. The focus goes to the first control of the tab.
- Tab and Shift+Tab move through the controls. Each box, list and drop-down is labelled, and its
  description has the range and a line of help.
- Enter in a box or a list presses the button it belongs to (Place in the prefab list, Apply in a
  setting's box). Space ticks a row of the things-near-you list or the placed-on-this-map list. Delete
  on the placed-on-this-map list removes the chosen thing, asking first.
- Undo, Redo and Close are under every tab. Undo and Redo say what they would undo or redo.
- F12, Escape or Close shuts it. Placing, applying and the other buttons keep it open, and the game
  says what happened ("Placed: Concrete Wall, 2 by 0.5 by 3 metres high, 0.65 metres in front of you,
  facing north."). A value out of range is said and shown, nothing is sent, and the focus goes to the
  box to correct.

| Tab | What is in it, in Tab order |
|---|---|
| Place | Search; Category (Buildings and Vehicles first); Prefabs (each with its size and description; vehicles and saved buildings and groups are in the same list); Where it goes (at your feet, at the build cursor, or preview only); Place; Preview; Place again. Then "Build a piece": What (floor, wall, roof, door, window, shape) and its fields as in Control+B, and Place the piece. Then "Lay a road, path or railway": What, Name, Width, Surface, A railway runs (on the ground, raised on pillars, underground), Height or depth, Train on it, a line saying what is being laid, Start here then walk it, Points typed and Add the points, Drop a point where you stand, Add a station or a level crossing where you stand, Take back the last point, Lay it, Cancel |
| Edit | Things near you (nearest first; Space ticks); Find by name or number; Find. Then "Placed on this map": Filter placed things, Filter, the list (everything placed with the editor, wherever it is, nearest first; Space ticks, Delete removes), Remove it, Go to it, Edit it, Tick all shown. Then "Changed on this map": Filter changed things, Filter, the list (things from the map file that were moved, changed or removed, with what was done and where), Put it back as the map has it (asks first), Go to it, Edit it. Then the chosen thing: Position (east, north, up), Facing in degrees, and its settings; Apply changes; Bring to me; Duplicate; Row of copies (how many, and spacing); Delete (asks first). With things ticked: move them together, turn them together, group them, save them as a building, delete them all (asks first), untick all |
| Build | Kind; Category (prefabs); Models. For the chosen one: Id for the copy and Duplicate; Fields and the value of the field chosen, with Set; Versions, with Use on every map, Pin on this map, Lift this map's pin; Where it is used; Replace it with, on this map or everywhere. Changes apply to every map that uses it, so duplicate first to try things |
| World | Weather, Time of day, Natural ground, Apply changes, Set spawn here; Map size (owner, not on the server's own maps); Versions of this map: Name for a new version, Save a version, the list, Restore the chosen version (asks first), Write the edits into the map file (your own map; asks first); Roads, paths and railways laid, with Go to it and Take it up; People: Walkers per 100 metres of pavement and Set walkers, People on this map, Places the chosen person goes (Space ticks), Name of a new person, Voice, Put the person on the map, Take the chosen person off the map; Rooms and areas, with Edit it; Beacon rules, one drop-down per kind of beacon, and Apply beacon rules; Editors (add and remove); Model versions pinned to this map; Map information and What is around me |

`/edit` typed on its own still opens the old menus as lists, with everything the dialog leaves out
(nudging by the step, a list's items added or taken out, retiring a model, new models from a template,
holding a placed group). Items that need a number or a name open a small dialog with one text box.

- Settings of a placed thing: name, width, height, depth; for a thing that makes a sound its model,
  volume, range and minimum distance; for a door the side that needs a key and the side you push it
  from; for a room or named place whether it is indoors and what each of its six faces is made of. A
  value outside the sensible range is refused and the range is said. A thing's model is chosen from the
  other models of its kind.
- A model's values are listed with their units. Values that are described can be changed: typed, or
  a step up or down. Changing a model changes it on every map and needs the `edit-models`
  permission (developers and the administrator). Each change is a new version; Versions lists them.
  Everyone hears the change at once.
- Versions (Build tab): choose one to use it on every map (edit-models), or to pin it on this map: then this map's players hear that version, whatever the others use. Pinning is a
  setting of the map, so a map's owner may do it. What the server simulates with a model (a vehicle's
  mass and gearbox, say) is the current version on every map; a pin is for what is heard.
- New models: Duplicate on the Build tab (or "Copy it" in the `/edit` menu) starts from a model as it
  is now, and the copy becomes the one shown; "New from a template" in the `/edit` menu starts from a
  built-in model as built. Type the new model's id (letters, digits, _ and -). A new prefab can be placed at once;
  give a thing a new sound model with its model setting, or replace one model with another.
- Replace it with another: every thing on this map (or every loaded map, with edit-models) that uses
  one model uses another. One undo puts them all back.
- Retire: a retired model is no longer offered for new things; things that use it keep it.
- Engines and vehicles are models too. Changing an engine changes every vehicle, machine and train that
  has it. A vehicle's mass, drag, axles, size, tyres, body, gearbox and where its exhaust and intake are
  can be changed; the rest (its siren, its air system) comes from the vehicle it is built on. Vehicles
  written as parts lists in `machines/` are in the Library with the built-in ones: version 0 is the parts
  list as written, and they have versions and pins like any other.
- Prefabs are models. Their fields come from prefab-schema.json, with its ranges; a new version makes
  every thing made from that prefab again, where it stands.
- A prefab's lists (the faces it leaves out) are listed item by item. Each item can be changed or taken
  out; Add puts more on the end (one or more values). A list of parts, such as a fountain's falls or a
  group's parts, adds a copy of its last part to change after. The prefab is checked whole each time, and
  what is wrong is said.
- A room has no materials to set (since 2026-10-11): the six face settings (floor, ceiling and four walls)
  are gone from a room's settings and from its prefab. A room sounds of what its walls, floor and ceiling
  are made of, so to change how it sounds, change them. A region is a room if it is set Indoor.
- A thing made again, by a new version of its prefab or a new model for its sound, carries on as it
  was: an open door stays open and keeps its lock, a fire keeps the moment it was lit and so how far it
  has grown, a machine or a tap that was off stays off.
- Search finds prefabs whose name has every word you type. Preview plays a prefab's sound two metres in
  front of you for six seconds, to you alone; nothing is placed. Again places the last prefab again
  where you stand. A row makes copies of the selected thing in a line the way you face.
- The build cursor: `/origin` sets it where you stand, `/at` moves it. With "Where it goes" set to the
  build cursor, Place puts the prefab there, for places you cannot walk to (a roof).
- Place lists, by category: Buildings, Vehicles, Walls and fences, Floors, roads and roofs, Doors,
  Stairs and ramps, Furniture and seating, Lights, Machines, Water, Fire, Trees and plants, Sounds, Places and
  markers, Things to carry, then Groups. A prefab's category comes from what it is (a door, a machine's
  sound, a room, its name), not from a list kept by hand.
- Vehicles: every vehicle `/spawn vehicle` takes, by its plain name ("1.6 hatchback", "Helicopter").
  Placing one parks it beside you on clear ground, facing your way, as `/spawn vehicle` does, or at the
  build cursor. It belongs to the map: anyone may get in and drive it. One undo takes it away. It is kept
  in the map's edits, not the map file, and parked again where it was put when the server restarts (a
  car somebody drove off goes back to its spot). A vehicle somebody is sitting in is not removed.
- Placed on this map (Edit tab, or `/edit placed`): everything placed with the editor on the map you
  are on, wherever it is, nearest first. Each row says what it is, how far and which way ("104 metres
  north east"), who placed it and when ("placed by cody, 9 October 14:02"; things placed before
  2026-10-09 say "placed earlier"). Type words in Filter placed things and press Enter to keep only what
  has every word in its name, kind or who placed it; "within 20" keeps what is within 20 of your units
  (metres, or feet under US). Remove
  it (or Delete in the list) takes the chosen one away after asking, and the next one is chosen, so
  Delete again removes the next. Go to it puts you beside it, facing it (on your own map, or with the
  move permission). Edit it chooses it, with its fields under Chosen. Tick all shown ticks every row,
  and "Delete the ticked things" removes them together. Every removal is one undo.
- Groups and buildings: tick some things on the Edit tab, type a group name and press Group them, or
  Save as a building. A building is a group listed under Buildings instead of Groups: build a house with
  Control+B, tick its pieces (Filter "within 20" and Tick all shown is quick when you stand in it), and
  save it as a building to place it again from Place, Buildings. Making either needs edit-models. The group is a
  model; on the Place tab the Groups category puts its things down in front of you, turned the way you
  face. A
  placed group is its things, each its own, and they are held as it is placed. Later, select any one of
  them and choose "Hold its whole group" (`/edit select group`): Held then moves, nudges or turns them
  all together, turning about their middle, and one undo puts them all back. A group's parts can be
  moved, added or taken out in the Library; that changes the next placing, not the ones already down.
- Map settings: the weather (the server's, or always clear, rain, snow or storm), the time of day (the
  server's clock, or an hour the map keeps), the natural ground laid where the map has none of its
  own, and the beacon rules (each kind of beacon on unless a player turns it off, off unless turned
  on, always, or never). The players on the map hear the change at once. A map that holds a weather
  has its own lightning: a held storm flashes over it whatever the server's sky is doing, and a held
  clear sky has none while the server storms.
- Changed on this map (Edit tab, or `/edit changed`): the things from the map file you or others moved,
  turned, resized, renamed, set or removed, nearest first, each saying what was done ("Old Wall,
  Concrete Wall, moved 2 metres east, turned 90 degrees clockwise, 7 metres north east"; "Brick Wall,
  removed, it was 15 metres north"). Filter as the placed list. Put it back as the map has it makes it
  what the map file says again, or brings a removed one back; one undo changes it again. Go to it takes
  you beside it, or where it was.
- Versions of this map (World tab, or `/edit map save NAME`, `/edit map versions`, `/edit map restore
  NUMBER`): a version is everything the editor has changed on the map, saved under a name. Restoring one
  makes the map's edits what it has, and one undo takes the restore back; what the map had is saved as a
  version first. On a map of your own, "Write the edits into the map file" (`/edit map bake now`) puts
  them into the map's file for good; a sound's volume, range and model, parked vehicles and pins stay
  in the edits. The file as it was is kept beside it. Undo cannot take that back, and the server's own
  maps cannot be written this way: their files are made by programs.
- Roads, paths and railways (Place tab, or `/edit route`): choose what, then Start here and walk it with
  the editor closed (a point every metre; every 20 metres you hear how far), or type the points. Lay it
  joins the straight stretches and lays it: a road or path is its surface (a path is pavement people
  walk); a railway is a loop with a gravel bed, or a deck on pillars, or a tunnel of its own underground,
  with platforms at its stations and its train running at once. Roads are the map's roads for traffic
  from the next start, but are not joined to other roads, and no traffic is put on them. One undo takes
  it all up; World tab lists them, to go to or take up.
- People (World tab, or `/edit person`, `/edit people`, `/edit walkers NUMBER`): put somebody on the
  map with a name and a voice; tick the places in their day from the places the map has (bus stops,
  front entrances, lobbies, squares); with none ticked they go anywhere. Walkers is how many people walk
  the map's pavements, per 100 metres, besides its own (the city has about 3).
- Undo and redo are your own. An undo is refused if somebody else has changed the thing since, and
  says who.
- A solid thing is never placed or moved into a player.
- On a map of your own you may place up to 5,000 things with the editor. Things to carry need the
  give permission, and premium items cannot be placed.
- Other editors on the map hear a few words about each change ("cody moved Fountain.").
- Edits are kept when the server restarts (see "Map edits" in Part 2). Undo history is not.

The same commands can be typed, and a text (MUD) player gets each menu as numbered lines with the
command for each:

| Command | What it does |
|---|---|
| `/edit` | The menu |
| `/edit select nearest`, `/edit select NAME`, `/edit select #ID`, `/edit select within DISTANCE` | Select; a typed distance is in your units |
| `/edit selected`, `/edit settings` | What is selected, and its settings |
| `/edit move EAST NORTH UP` | Move by your units; negative goes west, south, down |
| `/edit move to EAST NORTH UP` | Move to a place, in the coordinates C says (the dialog's Position box) |
| `/edit nudge DIRECTION [DISTANCE]`, `/edit step DISTANCE` | Move by the step, in your units (0.5 m, or 1.64 feet, to start with) |
| `/edit turn DEGREES`, `/edit face DIRECTION`, `/edit face DEGREES` | Turn clockwise (negative: anticlockwise), or to a compass direction, or to degrees from north (the dialog's Facing box) |
| `/edit bring`, `/edit duplicate`, `/edit delete` | Bring to you, copy, delete |
| `/edit placed [WORDS]` | Everything placed with the editor on this map, nearest first, with numbers, who and when; WORDS filter it (name, kind, who; `within 20`) |
| `/edit remove #ID [#ID ...]`, `/edit remove held` | Remove things wherever they are, by number, or everything ticked; one undo puts them back |
| `/edit goto #ID` | Stand beside a thing, facing it (your own map, or the move permission) |
| `/edit select add placed [WORDS]` | Tick everything the placed list shows |
| `/edit changed [WORDS]`, `/edit putback #ID [#ID ...]` | Things from the map file changed or removed; put them back as the map has them |
| `/edit map save NAME`, `/edit map versions`, `/edit map restore NUMBER\|NAME`, `/edit map bake [now]` | Versions of the map's edits; write them into your own map's file |
| `/edit route start road\|path\|railway [FIELD VALUE ...]`, `/edit route new ...` | Start laying one where you stand and walk it, or with no point, to type them. Fields: width, surface, level (ground, raised, underground), height, depth, train, speed, name |
| `/edit route points EAST NORTH; EAST NORTH ...`, `/edit route point`, `/edit route back` | Points typed, one where you stand, the last taken back |
| `/edit route set FIELD VALUE ...`, `/edit route` | Change a field of the one being laid; say what is being laid |
| `/edit route station [NAME]`, `/edit route crossing [NAME]` | A railway's station or level crossing, at the point of the line nearest you |
| `/edit route finish [FIELD VALUE ...]`, `/edit route cancel`, `/edit routes`, `/edit route remove NAME`, `/edit route goto NAME` | Lay it; drop it; list those laid; take one up; go to one |
| `/edit person add NAME [voice VOICE]`, `/edit person choose NAME`, `/edit person place add\|drop PLACE`, `/edit person voice VOICE`, `/edit person remove NAME`, `/edit people` | People who live on the map, and their places |
| `/edit walkers NUMBER` | People walking the pavements, per 100 metres, besides the map's own |
| `/edit set FIELD VALUE`, `/edit up FIELD`, `/edit down FIELD` | A setting: Name, Width, Height, Depth, Model, Volume, Range, MinDistance, KeyedSide (neither, front, back), PushSide (front, back), Indoor, Floor, Ceiling, North, South, East, West |
| `/edit build KIND FIELD VALUE ...`, `/edit build SHAPE PHRASE` | Build a floor, wall, roof, door, window, shape or prefab at a size (see "Building quickly") |
| `/edit place PREFAB [at cursor]`, `/edit prefabs [CATEGORY]` | Place a prefab, at your feet or at the build cursor; list them |
| `/edit place vehicle:PRESET [at cursor]`, `/edit place vehicle PRESET` | Park a vehicle beside you, or at the build cursor |
| `/edit find WORDS`, `/edit preview PREFAB`, `/edit again` | Search; hear a prefab; place the last one again |
| `/edit row COUNT [SPACING]` | Copies of the selected thing in a line the way you face |
| `/edit select add nearest\|NAME\|#ID`, `/edit select drop #ID`, `/edit select clear` | Hold things together (the dialog's ticks); let one go; let go of all |
| `/edit select group` | Hold every part of the placed group the selected thing belongs to |
| `/edit held move EAST NORTH UP`, `/edit held nudge DIRECTION [DISTANCE]`, `/edit held turn DEGREES` | Move or turn everything held together, one undo; turning is about their middle; distances are in your units |
| `/edit group NAME`, `/edit building NAME`, `/edit place group NAME` | Make a group, or a building, of what you hold; place one |
| `/edit map settings`, `/edit map set weather server\|clear\|rain\|snow\|storm`, `/edit map set time server\|HOUR`, `/edit map set ground PREFAB`, `/edit map set beacon CATEGORY on\|off\|always\|never` | The map's own settings |
| `/edit spawn here`, `/edit info` | Move the map's spawn point to you; map information |
| `/edit model show KIND ID`, `/edit model versions KIND ID` | A model and its versions |
| `/edit model set KIND ID FIELD VALUE`, `/edit model up KIND ID FIELD`, `/edit model down KIND ID FIELD` | Change a model: `/edit model set machine ac_condenser Compressor.HumDb 66` |
| `/edit model where KIND ID` | Where a model is used, map by map |
| `/edit model use KIND ID VERSION`, `/edit model pin KIND ID VERSION`, `/edit model unpin KIND ID` | Use a version everywhere; pin one on this map; lift the pin |
| `/edit model new KIND TEMPLATE NEWID`, `/edit model copy KIND ID NEWID` | A new model from a built-in as built, or a copy of one as it is |
| `/edit model replace KIND ID with OTHER [here\|everywhere]` | Every thing using one model uses another |
| `/edit model retire KIND ID`, `/edit model restore KIND ID` | Offer a model no longer for new things, or again |
| `/edit model remove KIND ID LIST[N]` | Take an item out of a model's list: `/edit model remove group yard Parts[1]` |
| `/edit model add KIND ID LIST [VALUES]` | Put values on the end of a list (`/edit model add prefab my_room MissingFaces North`), or add a copy of the last part of a list of parts (`/edit model add water my_fountain Falls`) |
| `/edit model set KIND ID LIST[N] VALUE` | Change one item of a list of values: `/edit model set prefab my_shed MissingFaces[0] South` |
| `/edit undo`, `/edit redo` | Undo and redo |

Direct keys (off unless you turn them on with `/editorkeys on`; they are new and have not been tried
with a screen reader yet): while an editor list is open, Shift with an arrow nudges the selected thing
forward, back, left or right; Shift with a bracket nudges it up or down; Shift with comma or period
turns it 15 degrees; Shift slash says where it is; Shift D duplicates; Shift Delete asks to delete it;
Shift Z undoes and Shift Y redoes. `/editorkeys off` turns them off again.

### Building quickly (Control+B)

Control+B opens the build dialog on a map you may edit; on any other map it does nothing. It puts down
a floor, wall, roof, door, window, shape or prefab at the size you type, in one go.

- What: floor, wall, roof, door, window, shape or prefab. For a prefab, its category and then the
  prefab.
- The size in your units (metres, or feet under US). Floor: width (left to right as you face), length
  (away from you), thickness. Roof: height above the floor, width, length, thickness. Wall: length, height, thickness. Door: width
  and height. Window: width, height, and height above the floor. Each box says its range.
- Material (floor, wall, roof, shape), or the door type. A material puts its own thickness in the box.
- Shape: stairs, a ramp, a round column, a cone, a ball, a dome, an arch or a roof, made of a wall's
  material. Choosing one puts its own sizes in the boxes and brings its own fields into use; the others
  are dimmed and skipped by Tab. Its fields are width, length, height, steps, landing at the top, top
  (a cone's top width against its base: 0 a point, 1 a column), thickness of the arch, roof style
  (gable, hip, shed or flat), roof over (the floor you stand on, or the width and length given), height
  above the floor, and rise to the ridge (0 for a quarter of its narrow side). Stairs climb the way they
  face, and each step may rise at most 0.4 m. A column, cone, ball or dome is as deep as it is wide. A
  roof over the floor takes that floor's own outline.
- Where: in front of you (and how far), at your feet, or at the build cursor. Facing: the way you face,
  or north, east, south, west.
- For a door or window, "Fit into the wall in front of you", on by default: the wall you face, within
  3 metres, has an opening cut where you look and the door or window put in it. A door opens away from
  you. If there is no wall in reach you are told so.
- Tab moves through the fields, Enter places, Escape, Cancel or Control+B closes the dialog.

Placing keeps the dialog open, with your values, and the focus back on What, so Enter places another.
The game says what was placed: "Placed: floor, 6 by 8 metres, concrete, at your feet." The next time
the dialog opens it has the values you last placed. Undo (in the F12 dialog, or `/edit undo`) takes a placing back,
including a wall that was cut for a door.

The same from the command line: `/edit build KIND FIELD VALUE ...`, for example
`/edit build wall length 6 height 2.7 material brick ahead 2`, `/edit build floor width 6 length 8 here`,
`/edit build door width 1 type pushbar`. The field words are width, length, height, thickness, depth,
above, material, type (a door's), category and prefab, where (ahead, here or cursor), distance,
facing (me, north, east, south, west), and fit yes or no for a door or window. Short forms: `here`,
`cursor`, `ahead 2`, `fit`, `free`. `/edit build` on its own says all this.

A shape can be said as a phrase, its word first and its sizes in the order it is said:

| Phrase | What it builds |
|---|---|
| `/edit build stairs 14 steps up north` | 14 steps of 18 cm on 28 cm goings, a metre wide, climbing north |
| `/edit build column 0.3 by 3` | A round column 0.3 m across and 3 m high |
| `/edit build ramp 1.5 by 6 by 0.5 wood` | A ramp 1.5 m wide, 6 m long, rising 0.5 m, of wood |
| `/edit build cone 1 by 2 top 0.5` | A cone 1 m across and 2 m high, its top half as wide |
| `/edit build ball 0.5 here` | A ball 0.5 m across, at your feet |
| `/edit build arch 3 by 0.6 by 3.5 thickness 0.5` | An arch 3 m wide, 0.6 m deep, 3.5 m high |
| `/edit build roof gable over the floor` | A gable roof over the floor you stand on |
| `/edit build roof hip 8 by 10 by 2 cursor` | A hip roof 8 by 10 m rising 2 m, at the build cursor |

- The shape words: stairs (or staircase, steps, flight), ramp, column (or pillar, post, trunk), cone,
  ball (or sphere), dome, arch, and roof followed by a style (gable, hip, shed, flat). `roof` with no
  style is the plain roof slab, as before.
- The sizes, in order: a column, cone or dome across and high; a ball across; stairs, a ramp and an
  arch across, along and high; a roof across, along and its rise. A number before `steps` is the
  count of steps; stairs with a count and no sizes are 18 cm rises on 28 cm goings, a metre wide.
- Also read: `up NORTH` or a compass word for the way it faces, `over the floor`, `here`, `cursor`,
  `ahead`, any field word with its value (`distance 2`, `landing 1`, `material brick`), and a
  material's name on its own.
- A shape that cannot be made is refused and the reason said ("Not built: each rise is 0.667 m, over
  the 0.4 m a body can step."). One undo takes a shape away.

## Stairs

Walk up and down stairs with W and S; there are no special keys. In a block of flats the stairs are a
dog-leg: at the top of a flight, turn round and the next flight is beside you. When you reach the foot
or the top of a flight facing along it you hear "Stairs up, 10 steps, to floor 3" or "Stairs down, 10
steps, to floor 2", once, and again only after you walk away and come back. The last flight goes "to
the roof": keep walking at the top, through the steel door, and you are on the roof. A parapet runs
round the edge, so you cannot walk off it.

## Beacons

Beacons are sounds that mark useful things near you.

| Kind | Sound | Heard |
|---|---|---|
| Door | Two soft notes rising (a gentle ding-dong, upward) | The 3 nearest within 12 m |
| Item | One small ring that dies away | The 3 nearest within 10 m |
| Nature | Two soft notes rising a fifth | The 3 nearest within 10 m |
| Vehicle | A low warm note, twice | The 2 nearest within 25 m |
| Stairs | Four quick rising notes | The way up or down from your floor, within 15 m |
| Player | Two soft notes going down; your team on a hollower instrument | The 4 nearest within 30 m |

- Each keeps sounding from the thing itself, every 1.6 seconds unless you choose otherwise. A door's
  hangs on the door at face height, on your side of it.
- You never hear your own player beacon. A dead player has none; their body is an item.
- A beacon that is mostly hidden behind a wall is not played.
- Maps can also place beacons for exits and waypoints.

Commands (all saved):
- `/beacons` (or `/beacon`): each kind of beacon, whether it is on, and why.
- `/beacons door`: switch door beacons on or off. `/beacons door on` or `off` sets it. The same works
  for `exit`, `stairs`, `item`, `nature`, `vehicle`, `waypoint` and `player`.
- `/beacons every 3`: the gap between soundings in seconds, from half a second to ten.
- `/beacons louder` and `/beacons quieter`: every beacon 2 dB up or down. They start 4 dB above a
  doorbell's level.

Each map decides, for each kind, whether it starts on or off, is always on, or is not allowed.
Within that, use `/beacons` to choose.

A vehicle's beacon sounds from the side of it facing you. The car you are sitting in has none.
Only parked cars you can get into have a beacon; moving traffic is heard by its engine.

## How loud the world is

Real sounds differ a lot in loudness: a hot rod is about 20 dB louder than an economy car, and
flooring an engine raises it by 15 dB or more. `/levels` sets how much of that difference reaches
you. Higher values let loud things carry further and make quiet things fade sooner. Lower values
squeeze loud and quiet together. It applies to every sound in the game.

- `/levels`: the current setting.
- `/levels default`: 45 percent, the setting the game ships with. Use this.
- `/levels 70`: set it to 70 percent. Any number from 20 to 100. Above the default, quiet sounds
  such as footsteps and an idling car get hard to hear on headphones.

The setting is saved.

The levels are worked out from how loud each sound is to the ear, not from its level in decibels:
an idling engine is mostly deep bass the ear hardly hears, and a beep is quieter to the ear than a
voice of the same level. Each sound also keeps its tone at the level it plays at: a loud car played
quieter than in life gets back the bass and treble a quiet sound loses.

## How loud your headphones are

The game assumes your headphones play a person talking normally an arm's length away about as loud
as a real one. If yours play louder or quieter, tell it once:

- `/listening`: a person talks to you from one step in front, again and again. Set your volume, or
  press Up (louder) and Down (quieter), until they sound like someone talking to you normally at
  arm's length. Shift with Up or Down moves five steps. Space says it again, R goes back to the
  default, Enter saves, Escape cancels. You stand still while it is open.
- `/listening 58`: set it directly, in decibels (40 to 90). `/listening default` is 62.
- `/ear off` and `/ear on`: the ear model off and on, to hear what it does. Not saved.

This changes no volume in the game: your volume is yours. It changes only how much bass and treble
the game gives back to sounds that play quieter or louder than they really are. It is saved.

## Your own sound settings

These change only what you hear. `/help settings` lists them. Each on its own says its current
value.

- `/tail [dB]`: everything traced, against the direct sound: every room's and street's tail and the
  echoes of far sources. Zero is the physical level; the default is -6.
- `/copies [dB]`: every reflection placed as a copy of the sound: the walls' first answers to a clap
  or a step, facade echoes, and the nearest walls and ceiling. Zero is the physical level; the
  default is -6.
- `/reflections [dB]`: sets both. -80 is off.
- `/cabin [dB]`: the inside of the vehicle you are riding in, against its traced level (default 0).
- `/echoes on|off`: the traced echoes of far, loud sources. `/echoes -12` turns them on and sets the
  tail level.
- `/reverb`: how the tracing is doing. The tail is traced from the geometry everywhere.
- `/valveflow on|off`: the rush of gas through each exhaust valve as it opens, on every engine.
- `/enginedetail on|half|off`: how engines far under the loudest machine run. On (the default), each reads its
  model's table, recorded from its own engine in the background, and runs at half rate until the table is ready;
  half keeps them at half rate; off runs every engine in full. It also says which tables are ready.

`/tail`, `/copies`, `/reflections`, `/cabin`, `/echoes`, `/valveflow` and `/enginedetail` last until you quit.
`/levels`, `/listening`, `/beacons`, `/narrate`, `/bumps`, `/edges`, `/aimassist`, `/units`, `/detail`, `/track`, `/drivecues`, `/graphics`, `/exposure` and `/glare` are saved.

`/track KIND` chooses what comma and period step through, like Shift+comma and Shift+period.

`/units us` and `/units metric` choose the units for everything the game says and reads: US is feet,
miles, miles an hour and degrees Fahrenheit; Metric is metres, kilometres, kilometres an hour and
degrees Celsius. US is the default. It changes only what is said and read: the engine, the wire, the
maps, the stored sounds and the logs stay metric. The choice is saved and is sent to the server, so
its own sentences, such as `/weather` and its answers to doors, people, combat and spawning, use it too.
The world editor follows it as well: its lengths and speeds, the build and place sizes, the map size, the
within filters and the typed moves are in your units, while map coordinates (C, `/tp`, `/edit move to`,
"from (x, y, z)" and the editor's position box) stay metres in both systems.

## People in the street

The pedestrians on the city talk. Each has a voice of their own.

- Walk towards one and they may say hello. Some say nothing. The same person greets you once, then
  not again for a minute and a half.
- Some add a goodbye as you part.
- Walk into one and they apologise, or tell you to watch it.
- Stand in front of someone who has stopped and they ask if they can help you.
- Now and then someone takes a phone call and you hear their half of it.
- Two pedestrians passing each other may greet each other.
- Some people tell a story on the phone.
- Drivers yell when something goes wrong: a hard stop, a car crossing in front of them at a junction,
  a car pulling out, a long wait at the level crossing. Stand in the road in front of a car and it
  brakes, honks, and the driver yells at you.

What they say fits the game's clock and weather: "Morning" only in the morning, "Looks like rain"
only when rain is coming in, "Cold out here today" only when it is cold.

In a text (MUD) session you are told the words of anything said within 10 metres.

## Driving

### Getting in and out
- Stand beside a car and press E to open its door, then E again to get in. You take the nearest
  free seat you are allowed, within 5 m.
- In the seat, E opens your door and E again gets you out.
- You cannot get into anything that is moving.
- Buses stop at bus stops. Press E or type `/enter` to board. You cannot get on or off while the
  bus moves faster than walking pace.

### Windows
- Press R in a vehicle, or type `/window`, to roll the side windows down; again to roll them up.
  `/window down`, `/window up` and `/window half` also work. Anyone in the vehicle can do it.
- With the windows down you hear the street, the wind and your engine much more, and people outside
  hear you talking much more clearly. With them up, a person talking in a car sounds muffled from
  outside.

### Controls

| Key | Action |
|---|---|
| W or Up | Accelerate |
| S or Down | Brake; when stopped, reverse (up to 8 m/s) |
| A / D, or Left / Right | Steer |
| Space | Brake (with neither W nor S held) |
| T / Shift+T | Engine on / off |
| H, held | Horn, for as long as you hold it |
| U | Siren on / off (vehicles that have one: the police car) |
| Shift+U | Next siren tone: wail, yelp, phaser |
| J / L | Left / right indicator on or off |
| K | Lane assist on / off |
| Shift+K | All driving sounds on / off (the spoken road stays) |
| R | Windows down / up |
| Z | Road, heading, lane, speed and limit, and the junction and crossing ahead |
| Shift+H | Your health and energy |

Let go of the keys to coast.

- **Horn.** Every vehicle has its own: a car's electric horn, an air horn on a truck or a bus.
  Everyone near hears it, from the front of the vehicle. From inside you hear it through the glass.
- **Siren.** It keeps sounding when you get out, until you switch it off. Wail is the long sweep,
  yelp the fast one, phaser the fastest.
- **Indicators.** The relay ticks in the dashboard. The indicator tells the driving sounds which
  way you mean to turn at the next junction. It switches itself off once you have turned through
  45 degrees and straightened up.

### Driving sounds

- **Guide beep** (high): placed on the middle of your lane ahead. Steer towards it. It beeps faster
  the faster you go.
- **Centre line** (middle pitch): beeps from that side as you get within 1.5 m of it, faster as
  you get closer. A steady tone means you are over the line.
- **Kerb** (low, buzzy): the same for the edge of the road. A steady tone means you are over it.
- **Turn clicks**: a click for every 15 degrees the car turns; six clicks make a right angle. A
  rising chime when you are lined up with the road.
- **Guide beep through turns**: on a map with road data the guide beep sits on the line you should
  drive: down your lane, and at a junction round the turn your indicator points to (straight on
  without one). Round a tight turn it sits closer to you.
- **Brake cue**: a short falling note from the direction of whatever you need to slow for: a bend,
  the turn you have indicated, a give-way line, a closed level crossing, the end of the road. It is
  silent while nothing ahead needs more than coasting. As the braking you need grows, the notes come
  faster and higher:
  - slow, low notes: lift off;
  - quicker notes: brake now, as for a junction;
  - fast, high notes: brake hard;
  - a near-continuous run of notes: you are near the limit of the tyres' grip and may not make it.

  It takes the road's wetness into account: on a wet road it starts sooner.
- **Rumble**: with a wheel on the centre line you hear raised markers clacking from that side; with
  a wheel on the kerb-side edge, a rumble strip. Both go faster the faster you drive. Standing still
  on a line you hear the steady tone as before.
- **Speed limit**: two falling notes when you are more than 5 km/h over the limit, and again every
  10 seconds while you stay over.
- **Rails**: crossing a level crossing you hear each tyre strike each rail.

### What is spoken
- The road name and your heading when you join a road.
- "Junction in" some metres, and which ways you can go.
- "Road ends in" some metres.
- "Off the road", then the nearest road and "Follow the beep".
- The speed limit, with the road name, and again when it changes ("Limit 40").
- "Junction in N metres, give way" when your road gives way there, and "Turning right onto ..." when
  your indicator is on.
- "Level crossing in N metres", and "closed. Stop before it." while its bells ring.

**Lane assist** is on when you start. It keeps you in the middle of your lane unless you steer.
Press K to switch it off or on.

## Settings

Choose Settings from the main menu, or press F2 in game, or choose Settings in the Escape menu.
In game it is the same window, opened over the game; saving applies the changes at once and closing
returns focus to the game window.
- **Output device**: where the sound goes. "System default" uses the system's.
- **Input device, for voice chat**: the microphone voice chat uses.
- **Interface sounds**: on or off.
- **Online and offline sounds**: the presence chords, on or off.
- **Say what is ahead as you turn and move**: the narration N switches.
- **Bump and name what you walk into**: the knock and name when you walk into something.
- **Warn when walking toward a drop**: the edge warning, on or off.
- **Aim assistance from the hip**: see Guns.
- **Units**: US or Metric, for everything the game says and reads. US is the default; `/units` changes
  it in game. It changes only what is said and read, and the server's own sentences and the world editor
  follow it; map coordinates stay metres.
- **Mouse look sensitivity, degrees per count**: how far the mouse turns you with the pictures on;
  0.07 by default.
- **Invert mouse up and down**: move the mouse down to look up, off by default.
- **Driving sounds**, and one switch each for **Driving: guide beep**, **line beeps and rumble**,
  **turn clicks**, **brake cue** and **speed limit warning**. Shift+K in the driver's seat switches
  them all; `/drivecues` switches one.
- **Interface sound volume, percent**: 0 to 100.
- **Open log folder**: opens the folder of the log file the client is writing (set by
  `run-gtk-client.sh`).
- **Save** and **Cancel**.

Settings and saved servers are kept in `~/.config/openfps/client.json`. The file can only be read
by you. A password is saved only if you ticked "Remember password". Beacon choices are kept in
`~/.config/openfps/beacons.json`.

## If something goes wrong

- The client's log is `/tmp/openfps-client.log`. The client also writes its own copy to
  `/tmp/openfps-client-client.log`, which survives the terminal closing.
- If the client crashes, a crash dump goes to `~/openfps-crashes` (`OPENFPS_CRASHDIR` moves it).
  When the client stops, the script says how: a clean exit, or the signal that killed it.
- `./run-gtk-client.sh capture` records what you hear to `/tmp/openfps-capture.wav` while it plays.
  Use it to catch a click, pop or dropout.
- Other modes for tracking down a fault: `on` and `off` (the Steam Audio simulation on or off,
  with an acoustic trace), `foot` (every footstep logged), `fmodlog` (FMOD's own logging build),
  `nohrtf`, `noecho`, `nophys`, `quiet`, `bare` and `nosplit`. The top of the script says what each
  one does.
- The log says at startup whether Steam Audio's scenes use Embree ("Steam Audio scenes use Embree")
  or the default tracer. `OPENFPS_EMBREE=0` before starting the client forces the default tracer,
  which rebuilds the whole scene for every change of tiles or doors: slower, but a way to tell whether
  a fault comes from Embree.

---

# Part 2: Running a server

## Starting and stopping

Run `./run-server.sh` from the OpenFPS folder. It builds the server and starts it.

- `./run-server.sh` lands players on the speedway.
- `./run-server.sh city` lands players on the city. Any map name works the same way.

Every map in the maps folder is loaded either way; the name only chooses where players arrive.

Other options go straight to the server:
- `--port N`: the game port (UDP). Default 33288.
- `--map name`: the same as naming the map.

The server is ready when it prints:
- `MapManager: N map(s) loaded; players will land on 'name'`
- `MUD Gateway listening on TCP port 33289`
- `NetworkService started on port 33288`

Stop it with Ctrl-C. It tells every player the server is shutting down, stores what each player is
carrying, closes its connections, and prints "Server stopped cleanly".

### A server is already running

Before starting, the script checks whether something is already listening on the port. If so, it
prints that process and stops. Stop the old server first (`kill` and its process number), or run
the new one on another port:

    ./run-server.sh city --port 33290

`OPENFPS_PORT=33290 ./run-server.sh city` does the same: the script passes it on as `--port`.

### Always restart after editing

Maps, prefabs and machines are read once, when the server starts. After changing any of them,
stop the server and start it again. The message of the day is the exception: it is read each time
it is needed.

### Client and server builds must match

A client logs in only to a server built from the same `OpenFPS.Common`. The build is a 12-character
hash; a client that does not match is refused with both hashes in the message. After updating the
server, give players a new client.

- `./publish-windows.sh` makes `dist/OpenFPS-windows-<build>.zip`, with `BUILD.txt` and this
  folder's `WINDOWS_README.txt` inside.
- `./publish-server.sh` makes `dist/openfps-server-linux-x64-<build>.tar.gz`. It leaves out
  `openfps.db`, `friends.json` and the players' own maps, so unpacking an update keeps them.
- Setting up a server on a VPS: [WINDOWS_AND_SERVER.md](WINDOWS_AND_SERVER.md).

## Maps

Maps are JSON files in `OpenFPS.Server/maps/`. Every `.json` file there, and in `maps/players/`,
is loaded at start.

| Map | What it is |
|---|---|
| `speedway` | A 1.25-mile banked oval with named zones and a race. Players land here by default. |
| `city` | Towers, avenues, houses with gardens, a parking garage, a plaza, a tunnel, a light rail loop with three stations, an airport, Elm Park with its fountain, traffic and aircraft. |
| `default` | Rooms, doors and materials to try, with a car driving past the start. |

- The map with `"IsDefault": true` is where players arrive. If more than one says so, the first
  wins and the server warns you.
- Files may contain comments and trailing commas.
- A file that cannot be read is skipped with an error. Unknown fields are reported and ignored.
- If the folder has no maps, the server makes an empty one called `default`.
- Each map can be public or private and can have an owner. Players can enter public maps, their
  own, and maps they are invited to. Moderators, developers and the administrator can enter any
  map. All shipped maps are public.

- A map with `"TileMetres"` above 0 (the real places, made by tools/gen_osm.py) is streamed: each
  client is sent the tiles near it and the rest as it moves (docs/WORLD_STREAMING.md). The server
  log says what each join and each set of tiles cost ("Join of ...", "Tiles for ...").

### The world's tiles

The server makes the world's tiles itself and keeps them in `world/` in its folder (beside
`openfps.db`). It needs the internet the first time anybody goes somewhere new. Besides the tiles it
keeps what it read from the sources, so a region is fetched once: OpenStreetMap in
`world/sources/osm`, ESA WorldCover in `world/sources/worldcover` and Overture's buildings in
`world/sources/overture`. Settings, all optional, in `world.json` beside it:

    { "StorePath": "world", "CapGigabytes": 20, "Generate": true, "MaxAtOnce": 2, "Prebuild": true,
      "LandCover": true, "OpenStreetMap": true, "Buildings": true }

- `StorePath`: where the tiles are kept: a folder relative to the server's folder (`world`, the
  default), or a full path such as `/var/lib/openfps/world`. The server's user must be able to write
  there. An update never touches it: the package carries no `world/`.
- `CapGigabytes`: the most the tiles may take on disk (20 GB to start). Past it, the tiles nobody has
  visited for longest are dropped, never one somebody is standing near; a dropped tile is made again
  when somebody next goes there. A tile of ground is about 20 KB, so 20 GB is about a million tiles.
  The server warns at start if the disk under the store has less free space than the cap.
- The real places copied into the world (Magnolia and Albany, from their maps) are kept in the store too,
  about 5 MB each, and the cap never drops them. They are copied again when their map changes.
- `Generate`: false serves only tiles already made; players are stopped at the edge of the rest.
- `MaxAtOnce`: how many tiles are made at the same time.
- `Prebuild`: false leaves the tiles round each place in `world_places.json` to be made when somebody
  first goes there, instead of at start.
- `LandCover`: false makes new tiles' ground all dirt instead of reading ESA WorldCover.
- `OpenStreetMap`: false makes new tiles of ground alone, without roads.
- `Buildings`: false makes new tiles without buildings. Buildings need the roads.
- The places to arrive at are in `world_places.json` (an id, a name, a latitude and a longitude each).
  Arriving waits on the loading screen ("Building the world: 12 of 41 tiles.") until the ground round you
  is built.
- The server log says where the tiles are kept and how much they take ("World: tiles kept in ...").

### Players' own maps

- Any player can make up to 3 maps with `/map new NAME`; the server holds 100 player maps in all.
- They are kept in `OpenFPS.Server/maps/players/`. `/savemap` on one writes it there.
- Who owns each map, whether it is public, and who is invited are kept in `map_access.json`.

### The city

The city map is generated by `tools/gen_city.py`. Anyone can rebuild it, and the result is the same
file byte for byte (a test checks this):

    python3 tools/gen_city.py                  # from the repository folder; writes OpenFPS.Server/maps/city.json
    python3 tools/gen_city.py --out=city.json  # somewhere else

Change the generator, not `city.json`: a hand edit is undone the next time the city is generated.

### Map edits

What the world editor changes is kept in `OpenFPS.Server/maps/overlays/MAP.json`, one file per map,
and laid over the map file when the server starts. The editor never writes a map file, so a
generated map stays what its generator wrote. The one exception is `/edit map bake now` on a
player's own map, which writes the edits into its file and keeps the file as it was beside it, as
`MAP.json.before-bake-` and the date and time.

- Each entry names the thing by its number in the map file, its prefab and where the file had it. If
  the map is generated again and the numbers change, the thing is found by its prefab and place; if
  it is gone, the entry is skipped and the log says so.
- Things the editor places are numbered from 900,000,000.
- Models changed in the editor are kept in `OpenFPS.Server/model_versions/KIND.ID.json`, every
  version, and loaded at start. New models, prefab versions and groups are kept there too.
- A map's pins and its settings (weather, time, ground, beacon rules, size) are in its overlay file.
  So are the roads, paths and railways laid with the editor, and its people and walkers.
- Saved versions of a map's edits (`/edit map save NAME`) are in
  `OpenFPS.Server/maps/overlays/versions/MAP.json`, up to 100 for each map.
- To undo every edit on a map, stop the server and delete its overlay file.

### What a map file contains

- `Id`, `Description`, `IsDefault`, `IsPublic`, `OwnerId`.
- `Size`, `MinBound`, `MaxBound`, `MinimumY`, `SpawnPoint`.
- Weather and air: `Temperature`, `Humidity` (0 to 1), `AirPressure` (millibars),
  `AirAbsorptionMultiplier`, `Gravity`. Values out of range are corrected with a warning.
- `BeaconPolicy`: for each beacon kind (door, exit, stairs, item, nature, vehicle, waypoint, player), one of
  `default_on`, `default_off`, `forced_on` or `forbidden`. A kind not listed is on.
- `Entities`: the objects, each with `PrefabId`, `Position`, `Rotation`, `Scale`, `Name`, and a door's
  sides or a place's indoor setting where they differ from the prefab. A room is a name and a point:
  its size, shape and materials are measured from the walls round it, and nothing in the file needs
  to set them (since 2026-10-11).
- `Vehicles`, `Trains`, `Tracks` (routes with waypoints, width, banking and stops), `Crossings`.
  A crossing is a point on a rail line; the server works out the rest. Each road through it gets a
  gate on each approach (on the right of the traffic, 3.7 m before the nearest rail); the gates go
  down 4 s after the bells start, in 12 s, and rise in 9 s once the train has cleared.
- An aircraft vehicle whose road comes down from the air to within 5 m of the ground is an
  approach: it lands there, rolls out down the runway on its type's landing roll, turns round,
  waits `WaitSeconds`, and takes off back up the same line. The runway must be long enough for the
  type: about 300 m for the light single, 1,000 m for the turboprop, 1,900 m for the airliner. A
  helicopter, and an aircraft flying level, turn round at the end of their line as before.
- `Roads` (centreline, type, lanes with direction, width and speed limit, surface stretches) and
  `Junctions` (where roads meet: a point, a radius, a control, the `PriorityRoads` whose traffic
  does not give way, and `GiveWaySeconds`). The server works out the lanes between junctions and
  which turns each can take, and logs any problem at load.
- `RoadStops`: places on the roads where vehicles stop (a bus stop: `Position`, `Kind`,
  `DwellSeconds`, `ForPreset`). Every vehicle whose way passes one, and whose preset matches, stops.
- A vehicle drives the roads with a `Route` instead of a `Track`: `Via` (junction ids in order, back to
  the first: a bus route), or a wander (`StartRoad`, `Direction`, `Seed`, `WanderMetres`: turns chosen
  at random, the same every time the map loads). It gives way where its road does not have priority,
  stops at the road stops it passes and at level crossings on its way, and keeps a gap to the vehicle
  in front on the same lane.
- `StreetLife`: how drivers behave.
  - How often, on average, a horn sounds (`HornEverySeconds`), a car brakes hard
    (`HardBrakeEverySeconds`) and a car parks (`ParkEverySeconds`). 0 turns one off.
  - The gap they keep to the vehicle in front (`FollowHeadwaySeconds`, `FollowMinGapMetres`).
  - How they give way at junctions: the critical gaps (`CriticalGapRightSeconds`,
    `CriticalGapStraightSeconds`, `CriticalGapLeftSeconds`, `CriticalGapMajorLeftSeconds`), the
    speed they arrive at a give-way line (`GiveWayApproachKmh`), and how long they wait before going
    anyway when everyone is waiting (`GiveWayPatienceSeconds`).
- `Composites`: saved groups of objects.

Map and prefab authoring is described in more detail in [AUTHORING.md](AUTHORING.md).

## Other data files

All in `OpenFPS.Server/`:

| File or folder | What it is |
|---|---|
| `prefabs/*.json` | Object types. Checked against `prefab-schema.json`; a bad prefab is rejected at start with the reason. |
| `composites/*.json` | Saved groups of objects, written by `/saveas`. Not meant to be edited by hand. |
| `machines/*.json` | Extra vehicle and engine presets. |
| `maps/players/*.json` | Maps players made with `/map new`. |
| `motd.txt` | The message of the day. |
| `openfps.db` | Accounts (SQLite), with each player's place, health, belongings and single permissions. |
| `friends.json` | Friends lists. |
| `password_resets.json` | One-time passwords from `/resetpassword`, stored as bcrypt hashes, good for 24 hours and used once. |
| `teams.json` | Teams. |
| `roles.json` | Custom roles. |
| `map_access.json` | Map owners, public or private, and invitations. |
| `logs/` | Server logs, one file per day. |

### Pedestrian voices

The recorded lines are in `OpenFPS.Client/ASSETS/SOUNDS/VOICES/<voice>/`, and the list the server
picks from is `OpenFPS.Common/Speech/voices.csv`. Both are written by the importer from a folder with
a `manifest.csv`:

    tools/import_npc_voices.py inbox/npc-voices-2026-09-26 --clones=seanterry,jimdale,joeb,joel,tim,ben,alec,fluke,camel,tyler

It encodes the lines to Ogg Vorbis. Voices cloned from real people are left out unless named with
`--clones`. A voice whose folder is removed from the inbox is removed from the game. The recordings
in a `<voice>_preview` folder become that voice's stories, with their words from `stories.json`.
Rebuild the server and client afterwards, since the list is built into both.

## Accounts

- Accounts are stored in `openfps.db`, created on first start if it is missing.
- If there are no accounts, the server creates `admin` with the password `admin123`. **Change this
  before letting anyone else connect.** Start the server once with `OPENFPS_ADMIN_PASSWORD` set:
  on a new database that is the admin's password, and on an existing one it resets the admin's
  password. After that you can leave it unset; the password stays. The server warns at every start
  while the password is still `admin123`.
- Anyone can register; new accounts are players.
- User names are stored in lower case. A name that is taken or reserved is refused.
- Logins and registrations are limited per address: 6 quick tries, then one every 5 seconds. New
  accounts: 3, then one every 20 minutes.
- Ten wrong passwords in a row lock a name for 15 minutes. The address that last logged in to it
  successfully is not locked out.
- A player changes their password from Saved Servers or the Escape menu. An administrator can give
  a forgotten-password account a one-time password with `/resetpassword NAME`; it is good for 24
  hours and one login, which must set the new password. The old password still works until the new
  one is set.
- An account can be logged in once at a time.

### Roles

There are five roles:
- **Player**: the game, and building on maps of their own.
- **Moderator**: looks after people, never the world.
- **Dev** (developer): builds and tests the world, on any map. No power over people.
- **Admin** (administrator): everything except making or changing owners.
- **Owner**: everything. The `admin` account is the owner.

Making somebody an owner, or changing an owner's role, is the `owners` permission, which only owners
have; it cannot be granted or put in a custom role. Banning is the `ban` permission, which moderators
and everyone above them have; it can be granted and put in a custom role.

What you can do comes only from your role and any single permissions granted to you.

The Owner role cannot be changed, renamed or removed. Only an owner can make somebody an owner or
change an owner's role, and the last owner always stays one. You cannot change your own role. A
server started on an older database makes the `admin` account the owner if no account is one.

On a map you own, every player has the building commands. Administrators change roles with
`/setrole NAME player|moderator|dev|admin|owner`, and can make custom roles with `/role`. The full
table of permissions is in [SERVER_SECURITY.md](SERVER_SECURITY.md).

## The message of the day

Put it in `OpenFPS.Server/motd.txt`. Each player hears it once when they arrive. Players can hear
it again with `/motd`. Moderators can change it with `/setmotd text`; `/setmotd` on its own clears
it. Changes take effect straight away.

## Staff commands

A player who tries a command without the permission gets "You do not have permission to execute
this command." `/help` lists only the commands you may use.

### Moderators (and the administrator)
- `/announce message`: a message to everyone, from "Server".
- `/setmotd [text]`.
- `/where NAME` (or `/locate`): which way and how far, if they are on your map; which map otherwise.
  `/where alex` finds Alex, says where he is (x east, y north, height) and what he is doing.
- `/bring NAME`: bring a player to you.
- `/kick NAME [reason]`: disconnect a player.
- `/mute NAME [minutes]`: stop a player chatting, 10 minutes if not said. `/unmute NAME`.
- `/ban NAME [DURATION] [REASON]` (the `ban` permission): ban an account. A duration is `30m`,
  `2h`, `7d` or `4w`; without one the ban lasts until it is lifted. If they are on, they are removed
  at once and told why. At login they are told "You are banned until 14 October, 18:00 UTC:
  spamming." or "You are banned: no reason given." A ban that has run out lifts itself. The account
  need not be online.
- `/unban NAME`: lift a ban.
- `/bans`: who is banned, one line each: by whom, when, until when, and why.
- Go to any map, private or not (developers too).

The administrator cannot be kicked, muted or banned by a moderator. Nobody can ban an owner or
themselves, and below the owner you can ban only somebody whose role is below yours.

### Developers (and the administrator), on any map; everyone on maps they own

Moving:
- `/move x y z`: go to a point. x is east, y is north, z is height. It refuses a point inside
  something solid.
- `/move NAME`: go to a player (developers only, not map owners).

Spawning:
- `/spawn walker [NAME]` (or `person`, `pedestrian`): a person who walks back and forth in front of
  you.
- `/spawn vehicle PRESET` (or `car`), `/spawn helicopter`, `/spawn aircraft PRESET`: parked beside
  you. On your own map it is yours. Aircraft cannot be flown yet. No airliner.
- `/spawn train PRESET`: onto the nearest track that already has a train. `/spawn train out` takes
  the nearest train put on that way off again (`/spawn train out NAME` the one named); the map's own
  trains stay.
- `/spawn fire PRESET`: a fire lit now a few metres in front of you (a crown fire's front 100 m), for
  testing. It grows, burns, dies down and smoulders as the real one does, everyone hears it at the same
  point of its life, and what is near it can catch from it. The presets: campfire, fire_pit, bonfire,
  burning_car, house_fire, burning_trees, crown_fire, stump, wood_pile, tree_crown, tree_trunk and
  litter. `/spawn fire` on its own lists them.
- `/spawn fire lightning`: lightning strikes whatever stands highest 15 m ahead and sets it burning.
- `/spawn fire water`: a hose's worth of water (two litres a second for a minute) on the nearest thing
  ahead. Rain reaches a small fire too: a cloudburst puts a campfire out, light rain barely touches
  it.
- `/spawn fire out`: puts out the nearest fire lit with `/spawn fire`, within 400 m. Fires lit this way
  are never kept by `/savemap`.
- On a map a player made, `/savemap` keeps walkers, vehicles, aircraft and trains spawned there. On
  the server's own maps (the city, the speedway, the real places) they last until the server
  restarts: those files are made by generators and are not written with them.
- `/spawn Box|Cylinder MATERIAL sx sy sz`: an object 3 m in front of you.

Building:
- `/place id [yaw]`: place a composite. It lasts until the server stops unless you save the map.
- `/origin`, `/at ...`, `/put prefab [turn N] [run N [dir]]`, `/undo`: place prefabs in rows.
- `/group name [radius=12] [free]`, `/ungroup`, `/saveas id`: make a composite from what is around
  you and save it to `composites/`.
- `/addseat name [drive]`, `/removeseat name`, `/drivable preset`: make something into a vehicle you
  can sit in or drive.
- `/savemap`: write the current map back to its JSON file. This removes any comments in the file,
  so keep a copy of a hand-written map first.
- Changing what somebody else built needs `edit-any` (developers), or owning the map.

Sound on the nearest object:
- `/set_sound SoundId [Volume]`
- `/set_audio_mode LoopOne|LoopFolder|OneShot|StateMachine`
- `/play_folder FolderId`
- `/start_state StartId LoopId`

### Developers only (and the administrator)
- `/give [NAME] ITEM [COUNT]`: ordinary items, up to 50 at once. They go into the hands, then onto
  the back, then at the feet. Items: the AKM, Glock 17, M700, crowbar, sword and torch.
- `/give [NAME] [ammo] KIND [COUNT]`: spare rounds: 9mm, .45, .357, 5.56, 7.62x39, .308, 12 gauge.
- `/fire WEAPON`: fire a named weapon from where you stand, with empty hands.
- `/grant NAME PERMISSION`, `/revoke NAME PERMISSION`: only to players, and only permissions you
  have yourself.
- `/perms NAME`: a player's permissions.
- `/weather`: the weather over your map now, the wind and the temperature, and what is falling. It
  names the front: "Rain coming in" (or snow, or storm) while a front has come but nothing falls yet,
  and "Clearing" while a cleared front's rain is still falling. `/weather clear`, `rain`, `snow` or
  `storm` sets that weather; `/weather wind 20 north west gusty` sets the wind (in your units: miles
  an hour in US, kilometres an hour in Metric; where it blows from, and steady, gusty or very gusty,
  the last two optional); `/weather temperature 25` sets the air on every map (in your degrees, or
  say which: `25f`, `-4c`; from 40 below to 50 Celsius). While the air is set by hand, rain or snow
  set by hand follows it: rain turns to snow in cold air and snow turns to rain in warm air, while
  freezing rain, sleet and hail stay as asked. Snow brings every map's air below freezing
  over about half a minute, and lets it warm as slowly when it clears. The temperature is said in
  Fahrenheit or Celsius, and the wind in miles or kilometres an hour. What you set reaches
  everybody in a few seconds and stays until `/weather auto`, which lets the weather change on its
  own again.

### The administrator only
- `/mint PLAYER AMOUNT [REASON]`: issue new money from the world's mint into a player's wallet, for
  testing and for the server's owner. The amount is in dollars or dollars and cents, and every mint is
  logged with who did it and why.
- `/setrole NAME ROLE`: player, moderator, dev, admin, owner, or a custom role. Only an owner can
  make an owner or change an owner's role, and the last owner stays one.
- `/role list|create|add|remove|show|delete ...`: custom roles, kept in `roles.json`. The built-in
  roles cannot be changed.
- `/grant` and `/revoke` of any permission, for anybody.
- `/give [NAME] teleporter`, `/give [NAME] vehicle PRESET` (parks one beside them, theirs): premium
  items.
- The admin gun: `/give admin_gun`, then its keys and commands (see Guns). Nobody else can hold it.
- `/tp` without a teleporter.
- `/move NAME x y z`, `/move NAME to OTHER`: move somebody else.
- `/map public|private|invite|uninvite` on a map that is not yours.
- `/sessions`: who is connected, from where.
- `/user NAME` (or `/account`): an account's details.
- `/resetpassword NAME`: make a one-time password for a player who forgot theirs. It is said only
  to you, works once with a new password for 24 hours, and does not cancel the old password until
  the new one is set. Only an owner can reset an owner's password.
- `/throttled` (or `/ratelimit`): addresses being held back. `/unlock NAME|ADDRESS`: lift a lock.

## The text (MUD) interface

The server also listens for plain text connections on the game port plus one (33289 by default),
for testing a server without the game client. Connect with a tool such as `telnet` or `nc`. It listens
on the machine itself (127.0.0.1) unless `OPENFPS_MUD_BIND` names an address or `any`. A connection
with no line for 30 minutes is closed.

- `login name password`
- `say text`, `who`, `who_map`, `maps`, `mymaps`, `friends`
- Anything else is treated as a command from the lists above. The scope works only in the game
  client.

You cannot register through it. It is plain, unencrypted text, so do not expose it on a public
network unless you mean to.

## Logs

- The server logs to the terminal and to `OpenFPS.Server/logs/server` plus the date `.log`, rolled at
  10 MB with at most 7 files kept; a `Health:` line is logged every minute with players, tick time, drops,
  system faults and awake maps.
- If the server fails to start it prints `[FATAL ERROR] Server failed to start:` and the reason.
- Admin gun vaporizations, kicks and mutes are logged with who did them.

## Environment switches

Set these in the environment before starting the server or the client. The client logs a warning
for each of its switches that is set, so a forgotten one shows up in the log.

### Server

| Variable | Effect |
|---|---|
| `OPENFPS_ADMIN_PASSWORD=...` | Sets the admin password (see Accounts) |
| `OPENFPS_MUD_BIND=ADDRESS` | Address the text gateway listens on (default `127.0.0.1`; `0.0.0.0` or `any` for all) |
| `OPENFPS_WEATHER=Clear\|Rain\|Snow\|Storm` | Fixes the weather; no fronts roll in |
| `OPENFPS_TRACE_SHUTTLE=name` | Logs where matching vehicles are, twice a second |
| `OPENFPS_TRACE_CROSSING=name` | Logs a matching level crossing's state once a second |
| `OPENFPS_PROFILE=1` | Logs a performance summary every 30 seconds (the client too) |
| `OPENFPS_PORT=N` | `run-server.sh` only: the port to check and to pass on as `--port` |

### Client

| Variable | Effect |
|---|---|
| `OPENFPS_AUDIO_DEBUG=1` | Logs the acoustic trace, your footsteps (`[FOOT]`) and world sounds (`[WAUDIO]`) |
| `OPENFPS_AUDIO_CAPTURE=file.wav` | Records the mix to a file while it plays |
| `OPENFPS_LEVEL_COMPRESSION=0.45` | Sets `/levels` for this run only (0.2 to 1); it is not saved |
| `OPENFPS_TAIL_DB=-6`, `OPENFPS_COPIES_DB=-6` | Start `/tail` and `/copies` at these levels |
| `OPENFPS_ECHOES=off` | Start with the traced echoes off |
| `OPENFPS_EAR_WIND=0` | No wind at your ears (for listening without it) |
| `OPENFPS_EAR_MODEL=0` | Start with the ear model off (`/ear on` turns it on) |
| `OPENFPS_LISTENING_LEVEL=58` | Sets `/listening` for this run only (40 to 90); it is not saved |
| `OPENFPS_ENGINE_DETAIL=0` | Start with every engine in full detail, as `/enginedetail off`; `always` puts every engine at reduced detail (listening tests only) |
| `OPENFPS_ENGINE_TABLES=0` | Far engines run at half rate instead of reading their tables, as `/enginedetail half` |
| `OPENFPS_ENGINE_TABLES_MB=512` | The most memory the engine tables may hold, MB; a model past it stays at half rate |
| (the render cache's folder) | Engine tables are kept in its `engine-` folder beside the door renders and recorded once; `OPENFPS_RENDER_CACHE=off` keeps none, so each run records them again |
| `OPENFPS_CYCLE_CACHE=0` | Engines at reduced detail run without the per-engine cycle cache (for comparing) |
| `OPENFPS_CRASHDIR=folder` | `run-gtk-client.sh` only: where crash dumps go |

The rest of the client's switches are for tracking down audio faults; they are listed in
`OpenFPS.Client.Core/DiagnosticSwitches.cs`.
