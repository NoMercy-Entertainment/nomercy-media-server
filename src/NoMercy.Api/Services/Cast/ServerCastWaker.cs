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

using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using NoMercy.Api.WebSockets;
using NoMercy.Database.Models.Users;
using NoMercy.Networking.Cast;
using NoMercy.Networking.Discovery;
using NoMercy.NmSystem.Information;
using NoMercy.Setup.Cast;

namespace NoMercy.Api.Services.Cast;

/// <summary>
/// Wakes a TV the server cannot reach over its own bus, from the server.
///
/// Casting used to be every client's own problem: the hubs answered
/// <c>cast_fallback</c> and each app drove a Cast SDK itself. That makes the
/// feature only as reliable as the weakest sender on the network, and every sender
/// is a different implementation of the same idea — an Android MediaRouter here, a
/// Chrome Cast SDK there, nothing at all on a platform that has neither. The server
/// sits on the same LAN, already holds the device's address and the token to mint,
/// and can do it once on behalf of all of them.
/// </summary>
public class ServerCastWaker(
    CastPanelWakeLauncher launcher,
    CastSessionTokenService tokens,
    IHttpContextAccessor httpContextAccessor,
    ILogger<ServerCastWaker> logger,
    INetworkDiscovery? networkDiscovery = null,
    DeviceBusRegistry? busRegistry = null
) : IServerCastWaker
{
    /// <summary>
    /// Dispatches a Cast launch at <paramref name="tv" />.
    ///
    /// Returns true only when the launch was sent to the receiver. No address, no
    /// receiver found and a failed launch all return false. Whether the TV then
    /// came up is answered by it reappearing on the bus, which the caller waits on.
    /// </summary>
    public async Task<bool> WakeAsync(
        Device tv,
        Guid userId,
        CastIntent intent,
        string? callerBearer,
        bool useAndroidReceiver = true
    )
    {
        string? targetIp = busRegistry switch
        {
            null => CastAddress.Resolve(tv.LanIp, tv.Ip),
            _ => busRegistry.ResolveCastAddress(tv),
        };
        if (targetIp is null)
        {
            logger.LogWarning(
                "[ServerCastWaker] no LAN address for '{Name}' — nothing to cast at",
                tv.Name
            );
            return false;
        }

        logger.LogInformation(
            "[ServerCastWaker] waking '{Name}' at {TargetIp} via Cast",
            [tv.Name, targetIp]
        );

        Ulid deviceId = tv.Id;
        string serverUrl = CastLaunchOrigin.ServerUrl(networkDiscovery);
        string locale = CastLaunchOrigin.SenderLocale(
            httpContextAccessor.HttpContext?.Request.Headers.AcceptLanguage.ToString()
        );

        // Android receiver, not the Web Receiver. The bus-registry check the music
        // panel wake uses as a proxy for "our app is installed" is exactly wrong
        // here: a TV asleep with its app closed is off the bus, and that is the one
        // case Cast Connect exists for. This is a registered TV of ours, so the
        // native app is what should come up.
        bool hasApp = CastAppPresence.HasApp(
            busRegistry?.AppSeenAt(tv.Id),
            DateTime.UtcNow,
            onDeviceBus: busRegistry?.IsOnline(tv.Id) ?? false
        );
        CastLaunchOutcome outcome = await launcher.LaunchIfColdAsync(
            targetIsLive: false,
            targetIp: targetIp,
            // A TV found only by its Cast name, or whose app never joined the bus, has no
            // NoMercy app: start the Web Receiver at once, not after the Cast Connect timeout.
            useAndroidReceiver: useAndroidReceiver
                && CastAddress.Resolve(tv.LanIp, tv.Ip) is not null
                && (busRegistry is null || hasApp),
            isAppOnlineNow: busRegistry switch
            {
                null => null,
                _ => () => busRegistry.IsAppConnected(tv),
            },
            targetHasApp: hasApp,
            resolveLaunchData: () =>
                tokens.MintAsync(
                    callerBearer: callerBearer,
                    userId: userId,
                    serverId: Info.DeviceId.ToString(),
                    serverUrl: serverUrl,
                    deviceId: deviceId,
                    intent: intent,
                    clientLocale: locale,
                    deviceFingerprint: tv.DeviceId,
                    deviceName: tv.CustomName ?? tv.Name
                )
        );

        if (outcome != CastLaunchOutcome.Launched)
            logger.LogWarning(
                "[ServerCastWaker] '{Name}' at {TargetIp}: nothing was launched, outcome {Outcome}",
                tv.Name,
                targetIp,
                outcome
            );

        return outcome == CastLaunchOutcome.Launched;
    }
}
