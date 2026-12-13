# Repository consolidation and hub hardening: status

Decision for issues 108 and 109. Checked against dev on 2026-12-12.

## Done on dev

| Item | Evidence |
|------|----------|
| Zero `new MediaContext()` in controllers | `grep -rn "new MediaContext()" src/NoMercy.Api/Controllers` finds 0 |
| Interfaces for the `NoMercy.Data` repositories | `src/NoMercy.Data/Repositories/I*Repository.cs` exist next to each repository |
| Cascade delete is no longer global | `MediaContext.cs` sets `DeleteBehavior.Restrict` as the default and names each cascade |
| Dead files in the hardening list | `SocketHub.cs`, `Wip.cs` and `ConsoleLetters.cs` are gone; `Dev.cs` runs only through `--dev` |
| Wrong `JsonProperty` on `MusicGenreReleaseGroup.ReleaseGroupId` | fixed in this change; no API DTO uses the entity |

## Kept on purpose

- `ServerController` start, stop and shutdown answer plain `Done`. Clients read the status code only. Changing the body is a contract change with no gain, so it stays until a v2 route.
- `dynamic` listId in `VideoHub` is a hub method signature. Old clients send numbers and strings, so the type stays until a v2 hub method.
- `Startup.cs` is used by the API test factory.

## Open, tracked as separate issues

- Request validation attributes on request DTOs (none today).
- `Album.Library` and `Album.LibraryFolder` initialized with `new()`.
- `UserData.LastPlayedDate` stored as text.
- Squash the early migrations into one baseline.
- Merge or rename the two repository layers.
