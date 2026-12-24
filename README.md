<!-- lang: en-GB -->
# FocusDesk

A Windows tray application that holds the machine in a chosen state for a chosen length of time.

A focus session runs for one duration and is one of two kinds, chosen when it starts:

- **Program focus.** Runs on one of up to five named sessions, in the session's mode:
  - "Allow only listed programs": only the programs the session ticks "Allowed" can be worked in;
    every other program's window is minimised.
  - "Open marked, allow only listed": the same, and the programs ticked "Autostart" are opened when
    the session starts.
  - "Open marked, allow all others": the marked programs are opened and nothing is limited.
  - "Block only listed programs": only the programs the session ticks "Blocked" are minimised; every
    other program stays usable.

  A program already open is left alone, and a session resumed after a restart opens nothing. While
  programs open, a window lists each one over a see-through cover on every display, then reads
  "Completed" with any program that could not be started and why. The cover comes down at
  "Completed"; the window stays until it is closed, and closing it earlier closes the cover. With
  the focus point window shown, the programs open behind it with the cover on the other displays, and
  the list shows when it ends. The Start button's menu picks another mode for one start. "Save
  program positions" stores each program's window place and virtual desktop for the monitors
  connected now, and a start opens each program on that desktop and in that place. Program focus
  never blocks the network.
- **Screen break.** Every display is covered with a black window. The mouse and keyboard can be
  blocked and the screen dimmed as well, and every network connection can be blocked except the MQTT
  server and the programs on the Screen break exception list. The list is kept on the Screen break
  page, under "Blocks the network", and holds program files only.

A session ends when its time runs out, or early from Home Assistant through a staged cancel. For a
grace period after a fresh start (30 seconds, 1, 2 or 5 minutes, set on the Focus session page; 2
minutes by default) the dashboard shows Cancel counting down, which ends the session at once. In
Program focus the same period lets the mode change on the dashboard and the session's programs
change in Settings, so a program found blocked can be added. During the period Settings opens on the
Program focus page, from the tray menu as well as the dashboard. A change from "Allow only listed programs" to a mode that opens programs opens
them then. In a screen break the displays stay uncovered and undimmed, and the mouse, keyboard and
network stay free, until the period ends, so Cancel can be reached. A resumed session has no grace
period. After it, the machine itself offers no way to end
a session.

A named session marked Test (a switch on its row on the Program focus page, locked while a session
runs) is for trying FocusDesk out. A session started on it shows "Test session" in the tray and the
status window, and test sessions behave differently: a stop ends one at once, from the local control
pipe, from Home Assistant's session switch or from the tray menu's "End test session", which shows
only while one runs. Every other session keeps the staged cancel. FocusDesk does not defend against a determined
administrator, never closes a program, and does not block per site.

## Install

Download `FocusDesk-Setup-<version>.exe` from the latest release and run it. It installs for the
current user only and needs no administrator rights to install. The application itself needs them,
so each start asks for consent once, unless it starts at sign-in through the logon task the
installer offers.

Releases are signed by `CN=ZeroZero Software`, and the application installs an update only when it
carries that signature. Updates are checked for from the menu or the About page. A switch on the
About page, off until turned on, lets them install by themselves while the screen is locked or the
machine has been left alone for ten minutes. No update installs during a focus session, whether it
was started by hand or by itself.

## Home Assistant

FocusDesk connects to an MQTT server and appears in Home Assistant as one device carrying the
session switch, its length, the kind of session it starts, the named session and the mode Program
focus runs in, a switch per optional lever, the session's state, its remaining time and the screen brightness. The server is set on the MQTT page in
Settings. Each entity carries a one-sentence help text, in English, which a dashboard shows under the
entity's name with `secondary_info: description` on an entities card or `state_content: description`
on a tile card.

The kind is the select "Focus session type", with the options "Program focus" and "Screen break" in
English whatever language FocusDesk runs in. The select "Named session" picks the named session
Program focus runs on, and refuses a change while a session runs. Starting a Screen break is two
calls in order: set "Focus session type", then turn the session switch on. Starting Program focus
sets "Named session" between the two.

The select "Program focus mode" shows and sets the mode of the named session in use, with the options
"Allow only listed programs", "Open marked, allow only listed", "Open marked, allow all others" and "Block only listed" in English
whatever language FocusDesk runs in. A mode set while no session runs is the mode Settings shows. In the grace
period after a start it changes the running session's mode only, and opens programs as the dashboard
does; at any other time a change while a session runs is refused.

## Local control pipe

Another program on the same machine, run by the signed-in user, can list what can be started, start
it, read the session's state and ask it to stop through the named pipe `\\.\pipe\FocusDesk.Control`.
Administrator rights are not needed, and no other account and no other machine can connect. Each
connection sends one line of UTF-8 JSON of at most 256 bytes and gets one JSON line back:

- `{"cmd":"sessions"}` lists each named session and the Screen break (key `screen`) with its key,
  name, kind, mode, whether it is in use, whether it is marked Test, and how it can be stopped.
- `{"cmd":"start","session":"<key>","minutes":25}` starts the entry with that key, never its name.
  The minutes are optional, 1 to 240. The reply states the kind, the Test mark, the length and how
  the session can be stopped.
- `{"cmd":"state"}` reads the state (`off`, `active`, `ending` or `confirm`), the minutes left, the
  kind, the named session, the Test mark and the seconds left of a cancel wait.
- `{"cmd":"stop"}` makes the same request as Home Assistant's session switch turned off. Test
  sessions behave differently: a stop ends one at once. Any other session starts the five-minute
  wait, and a further stop in the ten seconds after it ends the session; the reply carries the
  seconds.
- `{"cmd":"version"}` and `{"cmd":"schema"}` describe the pipe; the schema gives every request and
  reply as JSON Schema.

A refusal is `{"ok":false,"reason":"<sentence>"}`. A start makes the same settings changes as a
start from Home Assistant, and is refused where that start would be, for example while a session
runs. The pipe has no pause.

## Build

Building needs the .NET 11 SDK and read access to the ZeroZero package feed. The installer and the
release process are described in `installer\README.md`; a release is made only by pushing a
`v*.*.*` tag.

## Licence

MIT, see `LICENSE`.
