# Docs index

- [`backups.md`](backups.md) — what a backup holds, when backups are made,
  and how a restore works and is undone.
- [`distributed-encoding.md`](distributed-encoding.md) — running encode jobs
  across a coordinator and remote workers.
- [`encoder-errors.md`](encoder-errors.md) — the catalog of every
  `EncoderRuleId` / `EncoderRuntimeErrorId` constant the encoder pipeline can
  emit.
- [`outbound-calls.md`](outbound-calls.md) — every host the server calls, why,
  and the off switch each call has today. A test keeps it in step with the source.
- [`connect-conformance.md`](connect-conformance.md) — the NoMercy Connect
  rules, the server tests that enforce them and the checks a client passes.
- [`subtitles-ass.md`](subtitles-ass.md) — what the server does for styled
  subtitles and why the render worker is not in the server.
- [`store-listings.md`](store-listings.md) — the order and the assets for
  desktop and NAS store listings after 1.0.
- [`segments.md`](segments.md) — for client teams: content segment sources,
  which one wins, confidence, `credits_start` and `content_end`.
- [`plugins/manifest.md`](plugins/manifest.md) — the fields of a plugin's
  `plugin.json`, its dependencies and its translations.
- [`plugins/migration.md`](plugins/migration.md) — moving a plugin built
  against an SDK older than 12 to SDK 12.
- [`plugins/plugin-info.md`](plugins/plugin-info.md) — what the dashboard's
  plugin info says about where a plugin came from and the grants it holds,
  and how one grant is taken back.
- [`plugins/audio-tools.md`](plugins/audio-tools.md) — how a plugin runs
  the server's ffmpeg over a track and keeps what a graph renders, and what
  ABI 13.0 took out of the server (its own music analysis).
- [`plugins/music-playback.md`](plugins/music-playback.md) — how a plugin
  follows what a listener plays, puts the upcoming tracks in another order
  and supplies the audio that joins two tracks, and what the players are
  sent for such a join.
- [`plugins/shelves-and-paging.md`](plugins/shelves-and-paging.md) — the
  app's grid, card, row and page for a plugin, and the paging contract the
  clients build against.
- [`plugins/versioning.md`](plugins/versioning.md) — the plugin ABI, what a
  major and a minor mean, and which `targetAbi` to set.

Refusals link these pages through `PluginDocs`
(`src/NoMercy.PluginSdk.Abstractions/PluginDocs.cs`). Most plugin docs live on
the docs site, https://docs.nomercy.tv/nomercy-plugins/overview.
- [`refactor/wave2-runbook.md`](refactor/wave2-runbook.md) — the wave-2
  autonomous refactor execution runbook.
