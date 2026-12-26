# How a relayed answer ends

A link from `context.Media.Proxy` is fetched by the server and relayed to the
viewer. This page says what the server does when a provider stops, and how a
plugin hears about it.

## A provider that goes silent

When a provider sends nothing for 10 seconds in the middle of an answer, the
server breaks the connection to the viewer. The player sees an error at once
and asks again, instead of waiting out its own limit.

- Only a wait on the provider counts. A viewer who pauses is not cut off.
- The wait for the first response headers has no limit.
- When nothing reached the viewer yet, the next link in `Links` gets its turn.
  With no link left the viewer gets status 504, or 502 when the provider could
  not be reached.

The owner can change the limit with `Plugins:Host:MediaSilenceLimit`, for
example `"00:00:20"`.

## Hearing how a fetch ended

Set `ReportAsync` on a link (ABI 13.2). The server calls it once for every
fetch of that link, and for every child of a playlist it rewrote.

```csharp
PluginProxyLink link = new()
{
    Url = new("https://provider.example/live.m3u8"),
    ReportAsync = report =>
    {
        if (report.Outcome is PluginFetchOutcome.Silent or PluginFetchOutcome.Broken)
            health.Failed(report.Url);

        return Task.CompletedTask;
    },
};
```

| Outcome      | Meaning                                                        |
| ------------ | -------------------------------------------------------------- |
| `Whole`      | The provider sent everything it had.                           |
| `Silent`     | It stopped sending, and the server ended the answer.           |
| `Broken`     | It could not be reached, or the connection broke.              |
| `Refused`    | It answered with an error status. See `StatusCode`.            |
| `ViewerLeft` | The viewer stopped reading: a seek, a channel change, a close. |

`Bytes` is what the provider sent. `Duration` runs from the request to the end,
the viewer's own pauses included. `StatusCode` is null when the provider never
answered. `Url` is the link's own address, never the one `ResolveAsync` gave.

The call runs beside the viewer's answer. A slow or failing handler never holds
or breaks playback; the server logs the failure. Like `ResolveAsync`, it works
only for a plugin that runs in the server's own process.
