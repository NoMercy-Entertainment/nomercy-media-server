# Styled (ASS) subtitles

Decision for #151: ship the sidecar ASS path, and keep the worker out of the
server.

## What the server does

- An ASS track in an HLS or DASH encode is extracted as a sidecar `.ass` file
  with a one-entry media playlist that advertises it
  (`PlaylistGenerator.GenerateAssMediaPlaylist`).
- The fonts the file needs are extracted next to it (`FontExtractor`) and listed
  in `fonts.json`, which the playlist response hands to the client as the
  `fonts` track (`VideoPlaylistResponseDto`).
- The encoder profile check `SubtitlesAssNeedsCapableClient` tells the profile
  author that a browser without a libass engine shows plain text, and offers
  the fix: render ASS at the client, or set the subtitle policy to `BurnIn`.

## What the server does not do

The server holds no subtitle worker, WebAssembly file or renderer. The rendering
engine (the octopus worker) belongs to the player libraries and the client apps
that bundle it. A legacy worker URL, if one is left, is a client-side file and
is removed in the client repository, not here.

## Why ship

Dropping the path would turn every styled anime or fansub track into plain
text, or force a burn-in on every device. Both lose a feature users have today.
