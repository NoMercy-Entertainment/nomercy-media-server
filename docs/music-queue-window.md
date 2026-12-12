# Music queue window contract

Decision for issue 135. The rule below is what the server sends today. The compatibility tests are in `tests/NoMercy.Tests.Api/MusicBroadcastPayloadTests.cs`.

## Rule

The `MusicPlayerState` broadcast carries a window of the queue, never the whole queue.

| Field | Meaning | Size |
|-------|---------|------|
| `playlist` | Upcoming tracks, next track first | first 100 |
| `backlog` | Played tracks, most recent last | last 20 |
| `playlist_total` | Full upcoming count on the server | whole number |
| `backlog_total` | Full played count on the server | whole number |

- The server keeps the full lists for auto-advance and previous. Only the wire copy is cut.
- A client shows more than the window by calling the REST endpoint `/music/{type}/{id}` that already feeds its list screens. It never asks the hub for the full queue.
- A queue entry carries cover, name, and album and artist names. Lyrics, color palette and descriptions are stripped. The `item` field keeps them.

## Compatibility

- `playlist_total` and `backlog_total` are additive. A client that ignores them keeps working.
- A client that does not know the totals treats `playlist.length` as the whole queue, as before.
- The window sizes are named constants in `MusicPlayerState`. Changing them is a contract change and goes through compat-gate.

## Client rule

A client compares `playlist_total` with `playlist.length`. When the total is larger, the queue view shows a "more" row and loads the rest from REST.
