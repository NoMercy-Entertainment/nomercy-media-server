# Watch together and disc menus in the browser: scope and slices

Two epics were seeded from the 2026-09-27 work inventory with no done-when
(nomercy-media-server #153 and #156, parents in NoMercy-Entertainment/.github#48).
This file is the decision that turns each into slices that can be built and closed one by one.

## Watch together (#153)

The server decides who may join, what each participant may stream, and the shared
commands (play, pause, seek). Each player renders an independently authorized stream
and reports the position it observes. Joining a room never widens what a user can
already watch.

Slices, in build order. Each is its own issue (label `not-scheduled`):

1. Room model: create, join, leave, with a per-user access check on the title.
2. Shared commands over SignalR on the existing hub contract, additive methods only.
3. Position reports and drift correction (the server sends the target time, the
   player seeks when it drifts past a named tolerance setting).
4. Client work in `nomercy-app-web`, `nomercy-app-kmp` and the cast receiver.

Nothing here changes an existing hub method or REST route. Old clients never see a
room, because rooms are opt-in through new methods.

## Disc menus in the browser (#156)

The disc format is NMDF (`server/media/nomercy-disc-format`). Menus are structural
data in the `.nmdf` file (boot manifest, titles, navigation), so a browser can draw
them without a Java VM on the client. BD-J menus that need program logic stay out
of the first slice.

Slices, in build order:

1. Server serves the parsed menu structure of an NMDF title (read-only REST route).
2. Web player draws the menu and sends the chosen title back.
3. HDMV command menus (button commands, simple state).
4. BD-J menus: decision after slices 1 to 3 show how many discs need them.

## Why these two issues close with this file

Both issues state no done-when, so there is nothing to test against. The slices above
carry the done-when. Open the slice issues when Stoney schedules the feature; until
then this file is the single source for the scope.
