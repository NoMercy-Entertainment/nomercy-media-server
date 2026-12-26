# Outbound calls

Every host the server names in a URL, why it calls it and how to stop the call.
`OutboundHostMapTests` fails when the source names a host this page lacks, so
the list cannot drift.

"Off switch today" is what a self-hosted owner can do now. "None" means the
call has no switch; #741 tracks one switch per group.

## NoMercy

| Host | Why | Sent | Off switch today |
|------|-----|------|------------------|
| `api.nomercy.tv` | Register, address assignment, tunnel availability, network-change update, certificate, plugin index | Device id, ports, addresses, server version, Keycloak token | `NOMERCY_SKIP_REGISTER=true` stops register, assign, tunnel and network updates. The plugin index stops with plugin offline mode. |
| `auth.nomercy.tv` | Keycloak sign-in and token refresh | Token requests | None. The server cannot sign users in without it. |
| `app.nomercy.tv`, `cast.nomercy.tv` | The web app and cast receiver; the server lists them as allowed CORS origins and links to them | Nothing | None needed: the server makes no request to them. |
| `image.nomercy.tv` | Artwork downloads | The image path | None. |
| `docs.nomercy.tv`, `nomercy.tv` | Links in messages and generated schemas | Nothing | None needed. |
| `api-dev.nomercy.tv`, `app-dev.nomercy.tv`, `auth-dev.nomercy.tv` | The same three, for `--dev` | As above | Not used outside `--dev`. |
| `storage.nomercy.tv` | An old host a migration removes from stored image paths | Nothing | None needed. |

## Updates and downloads

| Host | Why | Sent | Off switch today |
|------|-----|------|------------------|
| `api.github.com`, `github.com` | Update check, release channel list, download of the server, ffmpeg, tesseract, model files, yt-dlp, cloudflared and shaka-packager | A plain request, the server version in the user agent | None. |
| `raw.githubusercontent.com` | The community plugin index | A plain request | Plugin offline mode. |
| `s3.amazonaws.com` | An XML namespace in the S3 storage driver, not a host the server calls | Nothing | Not a call. |

## Metadata providers

Each provider is called when a library item is scanned or refreshed, with
the title, year or ids being looked up.

| Host | Provider | Off switch today |
|------|----------|------------------|
| `api.themoviedb.org`, `image.tmdb.org`, `developer.themoviedb.org`, `www.themoviedb.org` | TMDB metadata and images (the last two are links) | None. |
| `api4.thetvdb.com` | TVDB | None. |
| `musicbrainz.org`, `coverartarchive.org` | MusicBrainz and cover art | None. |
| `api.acoustid.org` | AcoustID audio fingerprint lookup (sends the fingerprint) | None. |
| `webservice.fanart.tv`, `assets.fanart.tv` | Fan art | None. |
| `www.theaudiodb.com` | Music metadata | None. |
| `lrclib.net`, `apic-desktop.musixmatch.com` | Lyrics | None. |
| `api.opensubtitles.org` | Subtitle search and download | None. |
| `graphql.anilist.co`, `api.jikan.moe` | Anime metadata | None. |
| `youtube.com` | Trailer download | None. |

## Network discovery and tunnels

| Host | Why | Sent | Off switch today |
|------|-----|------|------------------|
| `api64.ipify.org`, `v6.ident.me`, `ipv6.icanhazip.com` | Find the public IPv6 address | A plain request | None. |
| `cloudflare-dns.com` | Resolve the quick-tunnel host over DNS-over-HTTPS | The tunnel host name | `NOMERCY_SKIP_REGISTER=true` stops both tunnel strategies. |
| `www.noip.com` | A link in a log message | Nothing | Not a call. |

## Links only

These appear in source as a link, a namespace or a sample, never as a request:
`json-schema.org`, `www.apple.com`, `learn.microsoft.com`,
`developer.microsoft.com`, `hlsjs.video-dev.org`, `shaka-project.github.io`,
`abc123.nomercy.app`, `media.example.com`, `nextcloud.example.com`.

The info page links each title to `themoviedb.org`, `imdb.com` and
`thetvdb.com`. The person page links to `www.themoviedb.org`,
`www.facebook.com`, `twitter.com`, `instagram.com`, `youtube.com`,
`tiktok.com`, `www.imdb.com` and `www.wikidata.org`. The client opens them;
the server never requests them.
