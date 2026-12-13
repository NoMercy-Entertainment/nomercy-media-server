# Watch history import (#77) and plugin accessibility score (#480): scope and slices

Both are features after v1. This file fixes the scope so each slice is one buildable,
testable issue, and so nothing here breaks a self-hosted server that runs today.

## Import watch history from another media server (#77)

Decision: the server reads one neutral JSON format, not another product's API. The
user exports from the other server with a small script, and the NoMercy import
endpoint reads that file. No user-facing string names another product, and no
credentials of another server ever reach this server.

Format (one item per title or episode):

- `type`: `movie` or `episode`
- ids: `tmdb_id`, `tvdb_id`, `imdb_id` (any subset), plus `title` and `year` as fallback
- for an episode: `season` and `episode`
- state: `watched` (bool), `resume_seconds`, `rating`, `last_played`

Matching order is the done-when of #77: provider ids first (TMDB, TVDB, IMDb), then
title and year through the shared `TitleMatchScorer`, so a file named only by title is
never guessed below its confidence floor.

Slices, in build order (each its own `not-scheduled` issue):

1. The neutral format and a matcher that returns matched, unmatched and conflicting
   items for one user, with no writes (the dry run).
2. The import that writes `UserData` for matched items, idempotent: a second run
   changes nothing, because a row is written only when it differs or is older.
3. The endpoint `POST /api/v1/userData/import` with `dry_run`, additive, behind the
   normal user authorization. Tests under `tests/NoMercy.Tests.Api`.
4. Collections, playlists and ratings from the same file.

## Runtime accessibility score for plugins and themes (#480)

Decision: score what a plugin actually sends, on the server, per plugin and version.
Accessibility is not enforced when the plugin is built, so the server counts rule
failures in the views a plugin returns and keeps a score from 0 to 100.

Rules for the first scorer (each is one named check, so a developer sees which failed):

- every image has alternative text
- every control has an accessible name
- a table has its roles and a heading row
- a form field has a label

Slices, in build order (each its own `not-scheduled` issue):

1. A pure scorer over the plugin view tree (`PluginComponent`), with one test per
   rule, each shown failing on a planted defect.
2. Record the score per plugin and version when a view is served; read endpoint
   `GET /api/v1/dashboard/plugins/{id}/accessibility`, additive.
3. Developer feedback: the failed checks in the plugin log and the marketplace review.
4. Clients show the score on the plugin page (web, KMP, cast).
5. Themes: the same score over the theme's token contrast pairs.
