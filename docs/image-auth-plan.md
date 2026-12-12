# Image URLs: move to authenticated requests

Decision for issue 485. This is a plan. The server behavior does not change until step 3.

## Today

`GET /images/{type}/{path}` is `[AllowAnonymous]` (`ImageController.cs`). `AccessLogMiddleware` lists `/images` in its ignored routes. Clients load these URLs in `img` tags and CSS backgrounds without a token. Requiring auth now would break every installed client.

## Steps

1. Server: keep anonymous access. Add nothing a client must use yet. The server already accepts `?access_token=` (`TokenParamAuthMiddleware`), so a client can append it today.
2. Clients (web, KMP, cast): append `?access_token=` to every image URL, or move to signed image URLs. Ship it. Each client reports the version that has it.
3. Server, after a compat window of two client releases: add a setting `images.require_auth`, default off. An owner turns it on once all their clients are updated.
4. Server, one release later: change the default to on. Old clients that still send no token get 401 and the owner can turn the setting off.

## Compatibility

- Steps 1 and 2 break nothing.
- Step 3 is opt-in.
- Step 4 changes a default and needs compat-gate and a release note.

## Follow-up issues

- Web, KMP and cast: append the token to image URLs (one issue per client repo).
- Server: the `images.require_auth` setting (step 3).
