# FocusDesk release notes

The one source for what a release changed. The release workflow publishes the section for the tag it
is building as that release's body, and the About page's "What's new" opens that release's page, so
the application's report and the release cannot say different things.

**One sentence per change**, saying what is better for someone using the application, not what moved
in the code. Newest version first; the heading is the version alone, exactly as it appears in
`FocusDesk.csproj`. A section never carries an installer hash: the workflow adds the one hash the
updater reads.

## 1.4.0

- A named session can run in the new mode "Block only listed programs", where only the programs
  ticked "Blocked" are minimised and every other program stays usable; the mode can be chosen in
  Settings, over MQTT and through the local control pipe.

## 1.3.0

- Another program on the same machine can list the named sessions and the Screen break with how each
  can be ended, start one, read the session's state, ask a session to stop, and read the pipe's
  version and a JSON Schema of every request and reply, through a local named pipe without
  administrator rights.
- A named session can be marked Test in Settings: a session started on it is shown as a test
  session and ends at once when stopped from the pipe, from Home Assistant or from the tray menu's
  "End test session", while every other session keeps the five-minute wait.

## 1.2.3

- The shared libraries FocusDesk is built on are at their latest stable releases.
- The windows use the studio's typeface Cascadia Code.

## 1.2.2

- During the grace period of a Program focus session, "Settings…" in the tray menu and the gear on
  the dashboard open Settings directly on the Program focus page, so a program can be added or
  changed in time.
- FocusDesk runs on .NET 11 and Windows App SDK 2.7.0, and the installer carries everything the
  application needs, so nothing has to be installed beforehand.
- The libraries FocusDesk is built on are at their latest stable releases.

## 1.2.1

- The Settings window always opens inside a display, a display at 200 % scaling included.
- Without a usable saved place, the Settings window opens at a default size and position near the
  notification-area icon; a saved size and position that is too small, too large or outside the
  screen gives way to the default.
- A saved Settings window size outside the allowed range is replaced by the new default size, so the
  window is sized again once where another size is wanted.
- The Program focus rows are tighter, and the Settings pages use the full width of the window.
- Each program's ticks are named "Allowed" and "Autostart", and a program is removed with a trash
  icon.
- The Start menu list is read once when FocusDesk starts, so the program picker opens with it at once.

## 1.2.0

- Each named session runs in one of three Program focus modes, chosen on the Program focus page:
  "Allow only listed programs", "Open marked, allow only listed" and "Open marked, allow all others".
- A program ticked "Start with the session" is opened when a session in either "Open marked" mode
  starts; a program already open is left alone, and a session resumed after a restart opens nothing.
- The program picker lists the programs open now first, under "Running now", followed by every other
  program, and never offers one the list already holds.
- "Save open programs as a new session", on the Program focus page and on the dashboard, makes a
  named session from the programs open now, each ticked "Can run" and "Start with the session".
- While programs open, a window lists each one with its state over a see-through cover on every
  display, then reads "Completed" with any program that could not be started and why; the cover
  comes down at "Completed" and the window stays until it is closed.
- With the focus point window shown, the programs open behind it, and the starting window shows the
  result when it ends.
- The dashboard's Start button has a menu with the three modes, which picks another mode for one
  start without changing the saved one.
- For a grace period after a fresh start, 2 minutes by default and set on the Focus session page,
  the dashboard shows Cancel counting down, which ends the session at once.
- In Program focus the grace period lets the mode change on the dashboard and the session's programs
  change in Settings; in a screen break the displays stay uncovered and the mouse, keyboard and
  network stay free until the period ends.
- The MQTT select "Program focus mode" shows and sets the mode of the named session in use, and
  during the grace period changes the running session's mode.
- "Save program positions", on the dashboard during a session and on each named session in Settings,
  stores each program's window place and virtual desktop for the monitors connected now.
- At a start, each program opens on its saved virtual desktop and its window goes to the place saved
  for the monitors connected at that moment.
- Screen break keeps the network for the programs on its own exception list, kept on the Screen break
  page under "Blocks the network" and independent of the named sessions.
- The Screen break exception list starts empty, so the programs that keep the network during a screen
  break are added to it once more.
- The settings file has a new shape: where a 1.1.0 build on another machine writes the old shape
  back, the Program focus choices are set again.

## 1.1.0

- Program focus runs on a named session, each with its own list of allowed programs, and up to five
  named sessions can be kept.
- The Program focus page in Settings lists the named sessions: Activate makes one the session in use,
  marked In use, and sessions are renamed, added and deleted there.
- On the dashboard opened from the notification-area icon, choosing Program focus shows one button
  per named session to pick the one it runs on; Screen break keeps the goal field in that place.
- The MQTT select "Named session" picks the named session a Program focus session uses, and refuses a
  change while a session runs.
- Settings has seven pages: Focus session, Program focus, Screen break, MQTT, Appearance, About and
  Diagnostics.
- The dashboard's Restrictions card and Recent sessions rows use short wording, and every text in them
  follows the interface language, Norwegian included.
- Program focus never blocks the network. The network block belongs to Screen break, set on the
  Screen break page or with the MQTT switch "Focus session blocks network", and lets through the MQTT
  server and the programs ticked Can use the network in the named session in use.
- The existing program list carries over unchanged into a named session called "Default" ("Standard"
  in a Norwegian interface).

## 1.0.0

- FocusDesk is a Windows tray application that holds the computer in a chosen state for a chosen
  length of time, in one of two kinds of focus session: Program focus, where only the programs ticked
  Can run can be used and every other window is minimised, and Screen break, where every display is
  covered.
- A session has five levers: the program limit, the screen cover, the mouse and keyboard block,
  dimming of the built-in screen, and a network block that lets through only the MQTT server and the
  programs allowed the network. Program focus can add the network block; Screen break can add the
  input block, the dimming and the network block.
- Before a session starts from the pop-out, the full-screen focus point window runs a short breathing
  exercise. The Focus page sets whether it appears, how long it runs and whether the session then
  starts by itself; closing it early starts nothing.
- A session ends when its time runs out, or early by an MQTT command after a five-minute wait and a
  second request. Nothing on the computer ends one.
- Over MQTT, FocusDesk appears as one device carrying the session switch, its length, its kind, a
  switch per optional lever, the session's state, its remaining time and the screen brightness. Every
  entity carries a one-sentence help text, which a Home Assistant dashboard can show under its name.
- The Automatic session page in Settings opens a step-by-step guide to starting a focus session at a
  set time from a Home Assistant automation.
- While a session runs, the tray menu's Update available, Settings, Launch at startup, Check for
  updates, About and Exit rows are greyed out. So are the Settings controls that could weaken it: the
  brightness slider and its restore button, the update button and the settings-file actions on the
  Diagnostics page.
- No update installs while a session runs, whether it was chosen from the menu or the About page or
  arrived through automatic updates. Only a release signed by ZeroZero Software is installed.
- An automation or dashboard built on 0.4.3 or earlier that used the switches Focus session covers
  screen or Focus session limits programs has to be pointed at the select Focus session type instead.

## 0.5.2

- Started at sign-in, FocusDesk waits for the taskbar before putting its icon in the notification
  area. If the icon still cannot be placed, or the start fails in any other way, FocusDesk closes
  so a later start works.
- The screen cover and the pop-out window still open after Explorer has restarted and no taskbar
  exists; the log notes it once instead of the cover failing to appear.

## 0.5.1

- A click anywhere on the full-screen focus point no longer cancels the session about to start, so a
  stray click cannot undo it; Escape or Alt+F4 cancels it.
- A quotation from Andrew Huberman, in English in every language, stands under the focus point for the
  whole breathing exercise.
- On a computer with no display whose brightness Windows can set, the log no longer records an error
  about screen brightness; it notes once, as information, that no such display is present.

## 0.5.0

- FocusDesk holds the computer in a chosen state for a chosen length of time, in one of two kinds of
  session: Program focus, where only the programs ticked Can run in a list picked from the Start menu
  can be used and every other window is minimised, or Screen break, where every display is covered.
- A session can do five things: limit work to the chosen programs, cover every display, block the
  mouse and keyboard, dim the built-in screen, and block every network connection except the MQTT
  server and the programs allowed the network; Program focus can add the network block, and Screen
  break can add the mouse and keyboard block, the dimming and the network block.
- The Start button in the pop-out from the notification-area icon starts either kind, with an
  optional goal that takes the place of the standard text on the focus point and the screen cover and
  is never sent to Home Assistant or written to the history.
- Before a session starts from the pop-out, a full-screen focus point runs a short breathing
  exercise; the Focus page sets whether it appears, how many seconds it runs and whether the session
  then starts by itself, and closing it early starts nothing.
- The screen cover shows a ring that counts the session down and reads the last minute second by
  second.
- A session ends when its time runs out, or early from Home Assistant after a five-minute wait and a
  second request; nothing on the computer ends one, and while the mouse and keyboard are blocked,
  Ctrl+Alt+Delete still reaches Windows' own screen to sign out or restart.
- Exit is greyed out in the menu while a session runs, and an update chosen during a session does not
  install until it is chosen again after the session ends.
- The session, its kind, length, settings, state and remaining time appear in Home Assistant over
  MQTT as one device, from which a session of the chosen kind can be started.
- The pop-out shows the running session and the most recent ones, and every finished session is kept
  in a history file.
- Settings has seven pages, Focus, Automatic session, Screen, MQTT, Appearance, About and
  Diagnostics, and the Automatic session page opens a step-by-step guide to starting a session at a
  set time from Home Assistant.
- An update is checked for on request, from the menu or the About page, and only a release signed by
  ZeroZero Software is installed.
- A switch on the About page, off until turned on, lets updates install by themselves: checked once a
  day and installed while the screen is locked or nothing has been touched for ten minutes, never
  during a focus session.
- The application needs administrator rights, so each start asks for consent once, unless it starts
  at sign-in through the logon task the installer offers.
