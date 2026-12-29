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
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text.Json;
using Asp.Versioning;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging;
using NoMercy.Api.Services.Cast;
using NoMercy.Authorization;
using NoMercy.Data.Repositories;
using NoMercy.Database.Models.Users;
using NoMercy.Networking.Cast;
using NoMercy.Networking.Http;
using NoMercy.NmSystem.Information;
using NoMercyQueue.Core.Interfaces;

namespace NoMercy.Api.Controllers.V1;

/// <summary>
/// Reverse-proxy for a TV's own embedded <c>/v1</c> control server (Ktor, port
/// 7626). A browser served over HTTPS cannot reach <c>http://{lanIp}:7626</c>
/// directly (mixed-content + Private Network Access), so the web player casts
/// by talking to this endpoint over its existing HTTPS/JWT session; the server
/// forwards the request LAN-side to the TV and relays the reply back. This lets
/// the web reuse the exact <c>/v1</c> control surface the Android/KMP app uses
/// natively — <c>launch</c>, <c>session</c> polling, <c>session/transport/*</c>.
/// A TV that lists "tv-control-token" in its /v1/info gets a short control token,
/// from then on only that; a TV that never listed it gets the caller's own bearer.
/// </summary>
[ApiController]
[ApiVersion(1.0)]
[Authorize]
[ServiceFilter(typeof(NoMercy.Api.Filters.SessionRequestHttpLogFilter))]
[Route("api/v{version:apiVersion}/cast")]
public class CastProxyController(
    IDeviceRepository deviceRepository,
    IHttpClientFactory httpClientFactory,
    CastControlTokenService controlTokens,
    IConfigurationStore configurationStore,
    ILogger<CastProxyController> logger
) : BaseController
{
    private const int TvControlPort = 7626;

    /// <summary>
    /// The LAN address to forward to, and the port it answers on.
    ///
    /// <see cref="Device.Ip"/> is where the device was last SEEN from, which through
    /// the tunnel is the household's public address — it routes nowhere from inside
    /// the LAN and the forward simply times out. Only the address a device advertises
    /// over mDNS reaches its control server, and that is <see cref="Device.LanIp"/>.
    /// A device without one is unreachable, never a reason to try the public address.
    /// </summary>
    internal static (string? Host, int Port) ResolveLanTarget(Device tv) =>
        string.IsNullOrWhiteSpace(tv.LanIp)
            ? (CastAddress.Resolve(null, tv.Ip), TvControlPort)
            : (tv.LanIp, tv.LanPort ?? TvControlPort);

    // The LAN address comes from mDNS. Pointed at this machine, the proxy would reach the
    // loopback-only management API on behalf of any user.
    internal static bool IsDialableLanTarget(
        string host,
        IReadOnlyCollection<IPAddress> ownAddresses
    )
    {
        if (!IPAddress.TryParse(host, out IPAddress? address))
            return false;
        if (address.IsIPv4MappedToIPv6)
            address = address.MapToIPv4();

        if (
            IPAddress.IsLoopback(address)
            || address.Equals(IPAddress.Any)
            || address.Equals(IPAddress.IPv6Any)
            || address.IsIPv6LinkLocal
            || address.IsIPv6Multicast
        )
            return false;

        if (address.AddressFamily == AddressFamily.InterNetwork)
        {
            byte[] octets = address.GetAddressBytes();
            bool linkLocal = octets[0] == 169 && octets[1] == 254;
            if (octets[0] == 0 || linkLocal || octets[0] >= 224)
                return false;
        }

        return !ownAddresses.Any(own =>
            (own.IsIPv4MappedToIPv6 ? own.MapToIPv4() : own).Equals(address)
        );
    }

    private static IPAddress[] OwnAddresses() =>
        [
            .. NetworkInterface
                .GetAllNetworkInterfaces()
                .SelectMany(nic => nic.GetIPProperties().UnicastAddresses)
                .Select(unicast => unicast.Address),
        ];

    private const string ControlTokenCapability = "tv-control-token";
    private const string CapableTvKeyPrefix = "cast_control_capable_tv:";

    // Refused: nothing is sent. Otherwise a null ControlToken means the caller's own bearer.
    internal readonly record struct TvCredential(bool Refused, string? ControlToken);

    // Only a TV that has never listed the capability gets the user bearer. The answer is
    // kept per fingerprint in the app database, so it outlives restarts and device rows.
    internal static async Task<TvCredential> ResolveCredentialAsync(
        HttpClient client,
        string host,
        int port,
        string? fingerprint,
        IConfigurationStore store,
        Func<string?> mint
    )
    {
        string? key = string.IsNullOrWhiteSpace(fingerprint)
            ? null
            : CapableTvKeyPrefix + fingerprint.ToUpperInvariant();
        bool known = key is not null && store.HasKey(key);

        if (!await AnnouncesControlTokenAsync(client, host, port))
            return new(known, null);

        if (key is not null && !known)
            await store.SetValueAsync(key, bool.TrueString);

        string? token;
        try
        {
            token = mint();
        }
        catch (Exception)
        {
            token = null;
        }

        return new(string.IsNullOrEmpty(token), token);
    }

    // A TV lists what it accepts in the public /v1/info "auth" array.
    private static async Task<bool> AnnouncesControlTokenAsync(
        HttpClient client,
        string host,
        int port
    )
    {
        string targetHost = host.Contains(':') ? $"[{host}]" : host;
        try
        {
            using CancellationTokenSource timeout = new(TimeSpan.FromSeconds(3));
            using HttpResponseMessage response = await client.GetAsync(
                $"http://{targetHost}:{port}/v1/info",
                timeout.Token
            );
            if (!response.IsSuccessStatusCode)
                return false;

            using JsonDocument info = JsonDocument.Parse(
                await response.Content.ReadAsStringAsync(timeout.Token)
            );
            return info.RootElement.ValueKind == JsonValueKind.Object
                && info.RootElement.TryGetProperty("auth", out JsonElement auth)
                && auth.ValueKind == JsonValueKind.Array
                && auth.EnumerateArray()
                    .Any(a =>
                        a.ValueKind == JsonValueKind.String
                        && a.GetString() == ControlTokenCapability
                    );
        }
        catch (Exception ex)
            when (ex is HttpRequestException or JsonException or OperationCanceledException)
        {
            return false;
        }
    }

    // The TV's API lives under v1/. Anything that could resolve elsewhere, or that
    // carries an encoded delimiter, is not forwarded.
    internal static bool IsForwardablePath(string? path) =>
        path is not null
        && path.StartsWith("v1/", StringComparison.Ordinal)
        && path.IndexOfAny(['?', '#', '%', '\\']) < 0
        && !path.Split('/').Any(segment => segment is "." or "..");

    // A decoded delimiter can put query text inside the path, so the log stops there.
    private static string LoggablePath(string? path)
    {
        string value = path ?? string.Empty;
        int cut = value.IndexOfAny(['?', '#', '%']);
        return cut < 0 ? value : value[..cut];
    }

    internal static HttpRequestMessage BuildForward(
        HttpContext context,
        string targetUrl,
        string? controlToken = null
    )
    {
        HttpRequest request = context.Request;
        HttpRequestMessage forward = new(new HttpMethod(request.Method), targetUrl);

        if (request.ContentLength is > 0)
        {
            StreamContent content = new(request.Body);
            if (!string.IsNullOrEmpty(request.ContentType))
                content.Headers.TryAddWithoutValidation("Content-Type", request.ContentType);
            forward.Content = content;
        }

        // An older TV accepts the caller's own bearer verbatim; a TV that advertises
        // tv-control-token gets a short control token instead.
        string? authorization = string.IsNullOrEmpty(controlToken)
            ? request.Headers.Authorization.FirstOrDefault()
            : $"Bearer {controlToken}";
        if (!string.IsNullOrEmpty(authorization))
            forward.Headers.TryAddWithoutValidation("Authorization", authorization);

        // Marks the forward as relayed and names the original caller to the receiver.
        forward.Headers.TryAddWithoutValidation(
            "X-Forwarded-For",
            context.ClientIp()?.ToString() ?? "unknown"
        );

        return forward;
    }

    private void LogRefusal(
        string tvName,
        string path,
        int status,
        byte[] body,
        HttpRequestMessage forward,
        string credential
    )
    {
        CastRefusalReport report = CastRefusalReport.From(
            body,
            forward.Headers.Authorization?.ToString()
        );
        logger.LogWarning(
            "[CastProxy] TV '{Name}' refused /{Path} with {Status}: reason={Reason} tvEnv={TvEnv} credential={Credential} expiresInSeconds={SecondsLeft}",
            [
                tvName,
                LoggablePath(path),
                status,
                report.Reason,
                report.TvEnv,
                credential,
                report.SecondsLeft,
            ]
        );
    }

    // PATCH is not optional: every selection endpoint on the TV's /v1 surface —
    // subtitle, audio, quality, playlist, volume — is a PATCH. Omitting it made
    // the proxy answer 405 before the request ever reached the TV, so picking a
    // track from the web remote silently did nothing while the POST transport
    // controls (play/pause/seek) worked fine.
    [AcceptVerbs(["GET", "POST", "PUT", "PATCH", "DELETE"])]
    [Route("{deviceId}/{**path}")]
    public async Task<IActionResult> Proxy(string deviceId, string path)
    {
        Guid userId = User.UserId();
        logger.LogInformation(
            "[CastProxy] {Method} device={DeviceId} path=/{Path} user={User}",
            [Request.Method, deviceId, LoggablePath(path), userId]
        );

        if (userId == Guid.Empty)
            return UnauthenticatedResponse("No authenticated user on the cast proxy request");

        if (!IsForwardablePath(path))
            return NotFoundResponse("The cast proxy only reaches the TV's v1 API");

        Device? tv = await deviceRepository.GetOwnedDeviceAsync(deviceId, userId, "tv");

        if (tv is null)
        {
            logger.LogWarning(
                "[CastProxy] no owned TV device '{DeviceId}' for user {User}",
                [deviceId, userId]
            );
            return NotFoundResponse($"No owned TV device '{deviceId}' found");
        }

        (string? host, int port) = ResolveLanTarget(tv);

        if (host is null)
        {
            logger.LogWarning("[CastProxy] TV '{Name}' has no LAN IP", tv.Name);
            return ServiceUnavailableResponse("Target TV has no known LAN address");
        }

        // Transparent passthrough: the caller already includes the TV's API
        // version in the path (e.g. "v1/launch"), so forward it verbatim rather
        // than re-prefixing "/v1/" — doubling it (…/v1/v1/launch) 404s the TV.
        if (!IsDialableLanTarget(host, OwnAddresses()))
        {
            logger.LogWarning(
                "[CastProxy] refused TV '{Name}': {Ip} is not another device on the LAN",
                [tv.Name, host]
            );
            return ServiceUnavailableResponse("Target TV has no usable LAN address");
        }

        string query = Request.QueryString.HasValue ? Request.QueryString.Value! : string.Empty;
        string targetHost = host.Contains(':') ? $"[{host}]" : host;
        string targetPath = $"http://{targetHost}:{port}/{path}";
        string targetUrl = targetPath + query;
        logger.LogInformation("[CastProxy] forwarding to {TargetUrl}", targetPath);

        HttpClient client = httpClientFactory.CreateClient();
        client.Timeout = TimeSpan.FromSeconds(10);

        TvCredential credential = await ResolveCredentialAsync(
            client,
            host,
            port,
            tv.Fingerprint,
            configurationStore,
            () =>
                string.IsNullOrWhiteSpace(tv.Fingerprint)
                    ? null
                    : controlTokens
                        .Mint(Info.DeviceId.ToString(), userId, tv.DeviceId, tv.Fingerprint)
                        .Token
        );
        if (credential.Refused)
            return ServiceUnavailableResponse(
                $"TV '{tv.Name}' needs a control token and none could be used. "
                    + "Open NoMercy on the TV, check that it is signed in to this server, "
                    + "and try again."
            );

        using HttpRequestMessage forward = BuildForward(
            HttpContext,
            targetUrl,
            credential.ControlToken
        );

        try
        {
            using HttpResponseMessage upstream = await client.SendAsync(
                forward,
                HttpCompletionOption.ResponseHeadersRead
            );

            byte[] body = await upstream.Content.ReadAsByteArrayAsync();
            logger.LogInformation(
                "[CastProxy] TV {Ip} replied {Status} ({Bytes} bytes)",
                [host, (int)upstream.StatusCode, body.Length]
            );

            if (upstream.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
                LogRefusal(
                    tv.Name,
                    path,
                    (int)upstream.StatusCode,
                    body,
                    forward,
                    credential.ControlToken is null ? "caller bearer" : "control token"
                );

            Response.StatusCode = (int)upstream.StatusCode;
            Response.ContentType =
                upstream.Content.Headers.ContentType?.ToString() ?? "application/json";
            await Response.Body.WriteAsync(body);
            return new EmptyResult();
        }
        catch (TaskCanceledException)
        {
            logger.LogWarning("[CastProxy] TV '{Name}' ({Ip}) timed out", [tv.Name, host]);
            return GatewayTimeoutResponse($"TV '{tv.Name}' did not respond in time");
        }
        catch (HttpRequestException ex)
        {
            logger.LogWarning(
                "[CastProxy] could not reach TV '{Name}' ({Ip}): {Message}",
                [tv.Name, host, ex.Message]
            );
            return ServiceUnavailableResponse($"Could not reach TV '{tv.Name}'.");
        }
    }
}
