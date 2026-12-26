// -----------------------------------------------------------------------------
//  Copyright (c) 2024-present NoMercy Entertainment. All rights reserved.
//
//  This file is part of NoMercy MediaServer, source-available software (NOT open
//  source). Personal use and contributions are welcome; distribution, resale,
//  relicensing, and commercial exploitation are prohibited without explicit
//  written consent. See LICENSE for full terms. Distributed WITHOUT ANY WARRANTY.
//
//  SPDX-License-Identifier: LicenseRef-NoMercy-Proprietary
// -----------------------------------------------------------------------------

using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Logging;
using NoMercy.PluginSdk.Abstractions;
using NoMercy.PluginSdk.Capabilities;
using NoMercy.PluginSdk.Lan;
using NoMercy.PluginSdk.Network;
using NoMercy.PluginSdk.Quotas;
using NoMercy.Storage;

namespace NoMercy.PluginSdk.Media;

/// <summary>
/// What a plugin gets when it asks for a media URL: one on this server.
/// <para>
/// The plugin never builds the address a client sees and never hands a client
/// the upstream. It gives the server somewhere to fetch from, and gets back a
/// link that is checked, short-lived and bound to the one account that asked.
/// </para>
/// </summary>
public partial class PluginMediaProxy(
    Ulid pluginId,
    IPluginCallerAccessor caller,
    IPluginCapabilityBroker broker,
    PluginMediaTicketMinter minter,
    HttpClient http,
    ILogger logger,
    PluginQuotaMeter? quotas = null,
    string? dataFolder = null,
    IStorage? files = null,
    IPluginLanCallerAccessor? lanCaller = null,
    PluginHostOptions? options = null
) : IPluginMediaProxy, IPluginMediaFetcher
{
    private readonly TimeSpan _silenceLimit = (options ?? new()).MediaSilenceLimit;

    // Enough for a byte order mark, a little whitespace and "#EXTM3U".
    private const int SniffLength = 64;

    private const string RewrittenPlaylistType = "application/vnd.apple.mpegurl";

    private static readonly string[] PlaylistTypes =
    [
        "application/vnd.apple.mpegurl",
        "application/x-mpegurl",
        "audio/mpegurl",
        "audio/x-mpegurl",
    ];

    // IPTV panels and CDNs serve playlists under these as often as under the
    // right type. An answer under one of them, or under none, is looked at
    // rather than trusted.
    private static readonly string[] SniffedTypes =
    [
        "application/octet-stream",
        "binary/octet-stream",
        "text/plain",
        "video/mp2t",
    ];

    private static readonly string[] NextChildTags =
    [
        "#EXTINF:",
        "#EXT-X-BYTERANGE:",
        "#EXT-X-PROGRAM-DATE-TIME:",
        "#EXT-X-STREAM-INF:",
    ];

    private static readonly byte[] PlaylistMarker = "#EXTM3U"u8.ToArray();

    public static TimeSpan TicketLifetime { get; } = TimeSpan.FromMinutes(15);

    /// <summary>
    /// A URI attribute in a tag line: EXT-X-KEY, EXT-X-MAP, EXT-X-MEDIA,
    /// EXT-X-I-FRAME-STREAM-INF and the rest all name their address this way.
    /// </summary>
    [GeneratedRegex("URI=\"([^\"]*)\"", RegexOptions.None, matchTimeoutMilliseconds: 1000)]
    private static partial Regex UriAttribute();

    public Task<PluginMediaUrl> MintAsync(
        PluginProxyRequest request,
        CancellationToken ct = default
    )
    {
        if (request.Links.Count == 0)
            throw new PluginRefusedException(
                new(
                    PluginRefusalCodes.CapabilityScopeRefused,
                    pluginId.ToString(),
                    "The server did not mint a media link.",
                    "The request named no address to fetch from.",
                    "Give context.Media.Proxy at least one link.",
                    PluginRefusalSeverity.Blocked
                )
            );

        // Every host, not just the first. A request that falls through to a
        // second link must not reach a host the manifest never named, which is
        // what checking only the one being played would allow.
        foreach (PluginProxyLink link in request.Links)
        {
            if (
                broker.Check(pluginId, PluginCapabilityNames.MediaProxy, link.Url.Host) is
                { } refusal
            )
                throw new PluginRefusedException(refusal);
        }

        return Task.FromResult(Minted(request));
    }

    public Task<PluginMediaUrl> MintImageAsync(Uri source, CancellationToken ct = default) =>
        MintAsync(new() { Links = [new() { Url = source }], PassRange = false }, ct);

    /// <summary>
    /// A file the plugin wrote into its own folder. Checked through the
    /// folder's guard now and again on every request, so the ticket never
    /// holds a path that was only safe once.
    /// </summary>
    public Task<PluginMediaUrl> MintFileAsync(string path, CancellationToken ct = default)
    {
        if (broker.Check(pluginId, PluginCapabilityNames.MediaProxy) is { } refusal)
            throw new PluginRefusedException(refusal);

        PluginDataFolder folder = Folder();

        if (!folder.Holds(path))
            throw new PluginRefusedException(
                new(
                    PluginRefusalCodes.CapabilityScopeRefused,
                    pluginId.ToString(),
                    "The server did not mint a media link.",
                    $"There is no file at {path} in the plugin's own folder.",
                    "Mint the link for a file that exists, with its path relative to context.Storage.Private.",
                    PluginRefusalSeverity.Blocked
                )
            );

        DateTimeOffset expiresAt = DateTimeOffset.UtcNow.Add(TicketLifetime);
        string link = Asking() switch
        {
            { DeviceId: { } device } => DeviceLink(
                minter.MintFileForDevice(pluginId, device, path, TicketLifetime)
            ),
            { UserId: var user } => UserLink(minter.MintFile(pluginId, user, path, TicketLifetime)),
        };

        return Task.FromResult(
            PluginMediaUrl.Minted(new(link, UriKind.Relative), expiresAt, default)
        );
    }

    public Stream? OpenFile(string relativePath) => Folder().OpenRead(relativePath);

    /// <summary>
    /// The plugin's own folder. A host that wired no file access refuses by
    /// name, the way every facade it does not carry does.
    /// </summary>
    private PluginDataFolder Folder() =>
        (dataFolder is not null && files is not null) switch
        {
            true => new(pluginId, dataFolder, files),
            false => throw new PluginRefusedException(
                PluginRefusalMessages.FacadeNotOnThisHost(
                    pluginId.ToString(),
                    "IPluginContext.Media.Proxy.MintFileAsync"
                )
            ),
        };

    /// <summary>
    /// Fetches what a ticket points at, trying each link in turn. A provider
    /// that drops a connection falls through to the next rather than ending
    /// the viewer's playback.
    /// </summary>
    public async Task<HttpResponseMessage> FetchAsync(
        PluginProxyRequest request,
        string? range,
        CancellationToken ct
    )
    {
        HttpResponseMessage? last = null;

        foreach (PluginProxyLink link in request.Links)
        {
            last = await TryFetchOneAsync(request, link, range, ct);

            // 206 is a 2xx, so a range answer counts as working here without
            // naming it: a seek is the request being served, not one failing.
            if (last.IsSuccessStatusCode)
                return await MeteredAsync(last, ct);

            logger.LogInformation(
                "Plugin {PluginId}: a media link answered {StatusCode}, trying the next one.",
                pluginId,
                last.StatusCode
            );

            // The answer nobody is going to read still holds a connection, and
            // a provider with four dead links would hold four of them for as
            // long as the viewer keeps trying.
            if (link != request.Links[^1])
                last.Dispose();
        }

        return last ?? new(HttpStatusCode.NotFound);
    }

    /// <summary>
    /// Every byte the client is about to receive, counted against the plugin's
    /// uplink allowance. Counted here rather than from the length header: a
    /// live stream declares no length, and that is exactly the plugin that can
    /// spend an uplink all evening.
    /// </summary>
    private async Task<HttpResponseMessage> MeteredAsync(
        HttpResponseMessage response,
        CancellationToken ct
    )
    {
        if (quotas is null)
            return response;

        return WithBody(
            response,
            quotas.Metered(pluginId, await response.Content.ReadAsStreamAsync(ct))
        );
    }

    /// <summary>The same answer, headers included, read through another stream.</summary>
    private static HttpResponseMessage WithBody(HttpResponseMessage response, Stream body)
    {
        StreamContent content = new(body);

        foreach (KeyValuePair<string, IEnumerable<string>> header in response.Content.Headers)
            content.Headers.TryAddWithoutValidation(header.Key, header.Value);

        response.Content = content;

        return response;
    }

    /// <summary>One link. A provider that gives nothing usable is a failed link, not an exception.</summary>
    private async Task<HttpResponseMessage> TryFetchOneAsync(
        PluginProxyRequest request,
        PluginProxyLink link,
        string? range,
        CancellationToken ct
    )
    {
        try
        {
            return await FetchOneAsync(request, link, range, ct);
        }
        catch (Exception failure)
            when (failure is HttpRequestException or IOException or OperationCanceledException
                && !ct.IsCancellationRequested
            )
        {
            logger.LogInformation(
                "Plugin {PluginId}: a media link gave no usable answer: {Reason}",
                pluginId,
                failure.Message
            );

            return new(
                (failure is OperationCanceledException) switch
                {
                    true => HttpStatusCode.GatewayTimeout,
                    false => HttpStatusCode.BadGateway,
                }
            );
        }
    }

    /// <summary>Asks the provider. Its answer comes back watched for silence and reported on.</summary>
    private async Task<HttpResponseMessage> AskAsync(
        PluginProxyLink link,
        HttpRequestMessage message,
        CancellationToken ct
    )
    {
        PluginFetchReporter reporter = new(pluginId, link, logger);
        HttpResponseMessage response;

        try
        {
            response = await http.SendAsync(message, HttpCompletionOption.ResponseHeadersRead, ct);
        }
        catch (Exception failure)
            when (failure is HttpRequestException or OperationCanceledException)
        {
            reporter.Ended(
                status: null,
                ct.IsCancellationRequested switch
                {
                    true => PluginFetchOutcome.ViewerLeft,
                    false => PluginFetchOutcome.Broken,
                },
                bytes: 0
            );
            throw;
        }

        HttpStatusCode status = response.StatusCode;

        return WithBody(
            response,
            new PluginProviderStream(
                await response.Content.ReadAsStreamAsync(ct),
                _silenceLimit,
                response.Content.Headers.ContentLength,
                (outcome, bytes) => reporter.Ended(status, outcome, bytes)
            )
        );
    }

    private async Task<HttpResponseMessage> FetchOneAsync(
        PluginProxyRequest request,
        PluginProxyLink link,
        string? range,
        CancellationToken ct
    )
    {
        // Resolved here rather than when the ticket was minted: a credential
        // in an address has a shorter life than the ticket does, and this runs
        // on the server where the answer never reaches a client.
        Uri address = link.ResolveAsync switch
        {
            null => link.Url,
            _ => await link.ResolveAsync(ct),
        };

        HttpRequestMessage message = new(HttpMethod.Get, address);

        if (request.PassRange && range is { Length: > 0 })
            message.Headers.TryAddWithoutValidation("Range", range);

        if (link.Referer is not null)
            message.Headers.TryAddWithoutValidation("Referer", link.Referer);

        // The user agent this viewer's player would have sent. The handler
        // keeps it only because this option says the request is a media fetch
        // for a viewer; a plugin's own requests cannot set it.
        if (link.UserAgent is { Length: > 0 } agent && !agent.Any(char.IsControl))
        {
            message.Headers.TryAddWithoutValidation("User-Agent", agent);
            message.Options.Set(PluginUserAgentHandler.ViewerUserAgent, true);
        }

        // Owned by whoever asked: the body is a stream the viewer reads, so it
        // outlives this method and the caller disposes it.
        HttpResponseMessage response = await AskAsync(link, message, ct);

        if (!request.RewriteHlsPlaylists)
            return response;

        try
        {
            return await RewrittenAsync(request, link, address, response, ct);
        }
        catch
        {
            response.Dispose();
            throw;
        }
    }

    /// <summary>A playlist with its addresses rewritten, or any other answer as it came.</summary>
    private async Task<HttpResponseMessage> RewrittenAsync(
        PluginProxyRequest request,
        PluginProxyLink link,
        Uri address,
        HttpResponseMessage response,
        CancellationToken ct
    )
    {
        string? type = response.Content.Headers.ContentType?.MediaType;

        if (IsOneOf(type, PlaylistTypes))
            return RewritePlaylist(
                request,
                link,
                address,
                response,
                await response.Content.ReadAsStringAsync(ct),
                type!
            );

        if (!response.IsSuccessStatusCode || !(type is null || IsOneOf(type, SniffedTypes)))
            return response;

        return await SniffAsync(request, link, address, response, ct);
    }

    /// <summary>
    /// Looks at the first bytes of an answer whose type says nothing useful.
    /// A playlist is rewritten like any other. Anything else is handed on
    /// whole, the bytes already read put back in front of the rest.
    /// </summary>
    private async Task<HttpResponseMessage> SniffAsync(
        PluginProxyRequest request,
        PluginProxyLink link,
        Uri address,
        HttpResponseMessage response,
        CancellationToken ct
    )
    {
        Stream body = await response.Content.ReadAsStreamAsync(ct);
        byte[] head = new byte[SniffLength];
        int read = await ReadAtMostAsync(body, head, ct);

        if (StartsLikeAPlaylist(head.AsSpan(0, read)))
        {
            MemoryStream whole = new();
            await whole.WriteAsync(head.AsMemory(0, read), ct);
            await body.CopyToAsync(whole, ct);
            await body.DisposeAsync();
            whole.Position = 0;

            using StreamReader reader = new(whole, Encoding.UTF8);
            string text = await reader.ReadToEndAsync(ct);

            return RewritePlaylist(request, link, address, response, text, RewrittenPlaylistType);
        }

        return WithBody(response, new PrefixedStream(head, read, body));
    }

    /// <summary>Fills the buffer, or reads to the end of a shorter answer.</summary>
    private static async Task<int> ReadAtMostAsync(Stream body, byte[] buffer, CancellationToken ct)
    {
        int total = 0;

        while (total < buffer.Length)
        {
            int read = await body.ReadAsync(buffer.AsMemory(total), ct);

            if (read == 0)
                break;

            total += read;
        }

        return total;
    }

    /// <summary>"#EXTM3U", after an optional byte order mark and whitespace.</summary>
    private static bool StartsLikeAPlaylist(ReadOnlySpan<byte> head)
    {
        if (head.StartsWith((ReadOnlySpan<byte>)[0xEF, 0xBB, 0xBF]))
            head = head[3..];

        int start = 0;
        // Space, tab, carriage return, line feed.
        while (start < head.Length && head[start] is 0x20 or 0x09 or 0x0D or 0x0A)
            start++;

        return head[start..].StartsWith(PlaylistMarker);
    }

    private static bool IsOneOf(string? type, string[] types) =>
        type is not null && types.Contains(type, StringComparer.OrdinalIgnoreCase);

    private PluginMediaUrl Minted(PluginProxyRequest request)
    {
        DateTimeOffset expiresAt = DateTimeOffset.UtcNow.Add(TicketLifetime);

        return PluginMediaUrl.Minted(new(Link(request), UriKind.Relative), expiresAt, default);
    }

    /// <summary>
    /// A ticket for whoever is asking, as the address a client fetches: the
    /// user media route for an account, the LAN media route for a device.
    /// </summary>
    private string Link(PluginProxyRequest request) =>
        Asking() switch
        {
            { DeviceId: { } device } => DeviceLink(
                minter.MintForDevice(pluginId, device, request, TicketLifetime)
            ),
            { UserId: var user } => UserLink(minter.Mint(pluginId, user, request, TicketLifetime)),
        };

    private string UserLink(string ticket) => UserRoute(pluginId, ticket);

    /// <summary>
    /// The address an account fetches a ticket of <paramref name="pluginId" />
    /// at. Public for the server's own senders of a plugin's file, so the
    /// route is written down once.
    /// </summary>
    public static string UserRoute(Ulid pluginId, string ticket) =>
        $"/api/v1/plugins/{pluginId}/media/{ticket}";

    private string DeviceLink(string ticket) => $"/api/v1/plugins/{pluginId}/lan-media/{ticket}";

    /// <summary>
    /// Who this link is for: the LAN device a LAN route is serving, or else
    /// the account. Refused rather than minted for nobody: a ticket bound to
    /// the empty account is a ticket anybody can play, and a plugin minting
    /// one outside a request has nobody to play it.
    /// </summary>
    private (Guid UserId, string? DeviceId) Asking()
    {
        if (lanCaller?.Current is { } device)
        {
            // The server checked this device for one plugin. Another plugin's
            // facade has no business minting for it.
            if (device.PluginId != pluginId)
                throw new PluginRefusedException(
                    new(
                        PluginRefusalCodes.MediaTicketUserMismatch,
                        pluginId.ToString(),
                        "The server did not mint a media link.",
                        "The device asking reached a different plugin.",
                        "Mint links for a device only while serving its own LAN route.",
                        PluginRefusalSeverity.Blocked
                    )
                );

            return (Guid.Empty, device.DeviceId);
        }

        Guid userId = caller.CurrentUserId;

        if (userId != Guid.Empty)
            return (userId, null);

        throw new PluginRefusedException(
            new(
                PluginRefusalCodes.MediaTicketUserMismatch,
                pluginId.ToString(),
                "The server did not mint a media link.",
                "Nothing is asking for it, so there is no account to bind it to.",
                "Mint the link while serving a request. A scheduled job has no viewer to mint for.",
                PluginRefusalSeverity.Blocked
            )
        );
    }

    /// <summary>
    /// Every child address in a playlist becomes another ticket on this
    /// server. One that did not would send the client straight to the provider
    /// for the segments, which is the client holding the upstream after all.
    /// <para>
    /// That includes the addresses inside tag lines: an encryption key
    /// (EXT-X-KEY), an init segment (EXT-X-MAP) and an alternate audio or
    /// subtitle rendition (EXT-X-MEDIA) name theirs in a URI attribute. Left
    /// alone, the player fetches those from the provider, which the browser's
    /// content policy refuses and the provider usually does too without the
    /// headers the server sends.
    /// </para>
    /// <para>
    /// The children carry the headers of the link that answered, not of the
    /// first link. A channel whose first link is dead plays from its second,
    /// and the segments have to be asked for the way the playlist was.
    /// </para>
    /// </summary>
    private HttpResponseMessage RewritePlaylist(
        PluginProxyRequest request,
        PluginProxyLink answered,
        Uri address,
        HttpResponseMessage response,
        string body,
        string mediaType
    )
    {
        Uri baseUri = response.RequestMessage?.RequestUri ?? address;

        // One answer per host for the whole playlist: a thousand segments on
        // one refused host are one refusal, not a thousand.
        Dictionary<string, bool> hosts = new(StringComparer.OrdinalIgnoreCase);
        List<string> rewritten = [];
        int dropped = 0;

        foreach (string line in body.Split('\n'))
        {
            string trimmed = line.Trim();
            bool refused = false;
            string written = line;

            if (trimmed.StartsWith('#'))
                written = UriAttribute()
                    .Replace(line, match =>
                    {
                        string reference = match.Groups[1].Value;
                        string? ticket = ChildTicket(
                            request,
                            answered,
                            baseUri,
                            reference,
                            hosts,
                            out bool outside
                        );
                        refused |= outside;

                        return $"URI=\"{ticket ?? reference}\"";
                    });
            else if (trimmed.Length > 0)
                written = ChildTicket(request, answered, baseUri, trimmed, hosts, out refused)
                    ?? line;

            // Dropped whole, never passed on: the raw line would hand the
            // client the upstream address this proxy exists to keep from it.
            if (!refused)
            {
                rewritten.Add(written);
                continue;
            }

            dropped++;

            // An orphan tag would give its duration or range to the next child.
            while (!trimmed.StartsWith('#') && rewritten.Count > 0 && IsForNextChild(rewritten[^1]))
                rewritten.RemoveAt(rewritten.Count - 1);
        }

        if (dropped > 0)
            logger.LogWarning(
                "Plugin {PluginId}: dropped {Dropped} playlist line(s) naming a host outside its media.proxy scope: {Hosts}.",
                pluginId,
                dropped,
                string.Join(", ", hosts.Where(host => !host.Value).Select(host => host.Key))
            );

        string text = string.Join('\n', rewritten);
        HttpStatusCode status = response.StatusCode;

        // The upstream's answer is read and done with; what goes out is new.
        response.Dispose();

        return new(status) { Content = new StringContent(text, Encoding.UTF8, mediaType) };
    }

    // Tags for the one address line after them (RFC 8216 4.3.2, 4.3.4.2).
    // EXT-X-DISCONTINUITY, EXT-X-KEY and EXT-X-MAP reach past that line.
    private static bool IsForNextChild(string line)
    {
        string tag = line.Trim();

        return tag == "#EXT-X-GAP"
            || NextChildTags.Any(name => tag.StartsWith(name, StringComparison.Ordinal));
    }

    /// <summary>
    /// A ticket on this server for one address in a playlist, resolved
    /// against the playlist's own address. Null for anything that is not an
    /// http or https address, such as a FairPlay skd:// key or a data: URI,
    /// which the server has nothing to fetch for and leaves as it is.
    /// </summary>
    /// <param name="refused">The host is outside the media.proxy scope (AUD-1059).</param>
    private string? ChildTicket(
        PluginProxyRequest request,
        PluginProxyLink answered,
        Uri baseUri,
        string reference,
        Dictionary<string, bool> hosts,
        out bool refused
    )
    {
        refused = false;

        if (!Uri.TryCreate(baseUri, reference, out Uri? resolved))
            return null;

        if (resolved.Scheme != Uri.UriSchemeHttp && resolved.Scheme != Uri.UriSchemeHttps)
            return null;

        if (!hosts.TryGetValue(resolved.Host, out bool inScope))
        {
            inScope =
                broker.Check(pluginId, PluginCapabilityNames.MediaProxy, resolved.Host) is null;
            hosts[resolved.Host] = inScope;
        }

        if (!inScope)
        {
            refused = true;
            return null;
        }

        PluginProxyRequest child = request with
        {
            Links =
            [
                new()
                {
                    Url = resolved,
                    Referer = answered.Referer,
                    UserAgent = answered.UserAgent,
                    ReportAsync = answered.ReportAsync,
                },
            ],
        };

        return Link(child);
    }
}
