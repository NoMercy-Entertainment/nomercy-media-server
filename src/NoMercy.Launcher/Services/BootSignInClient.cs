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

using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using NoMercy.Launcher.Models;
using NoMercy.NmSystem.Information;

namespace NoMercy.Launcher.Services;

/// <summary>
/// Reads and starts the server's device-code sign-in over its boot channel, so the
/// launcher window can show the code itself instead of sending the user to a browser tab.
/// </summary>
public sealed class BootSignInClient(ServerConnection connection)
{
    private const string StatusPath = "/boot/status";

    /// <summary>The boot channel pipe on Windows, the socket path elsewhere.</summary>
    public static string DefaultEndpoint() =>
        OperatingSystem.IsWindows() switch
        {
            true => $"{Config.ManagementPipeName}-boot",
            false => $"{Config.ManagementSocketPath}-boot",
        };

    public async Task<SignInPrompt?> GetCurrentAsync(CancellationToken ct = default)
    {
        if (!await EnsureConnectedAsync(ct))
            return null;

        JObject? status = await connection.GetAsync<JObject>(StatusPath, ct);
        return status?["sign_in"]?.ToObject<SignInPrompt>();
    }

    public async Task<BootStatus?> GetStatusAsync(CancellationToken ct = default)
    {
        if (!await EnsureConnectedAsync(ct))
            return null;

        return await connection.GetAsync<BootStatus>(StatusPath, ct);
    }

    public async Task<SignInPrompt?> StartAsync(CancellationToken ct = default)
    {
        if (!await EnsureConnectedAsync(ct))
            return null;

        (bool success, string? body) = await connection.PostWithBodyAsync("/boot/sign-in", ct);
        return (success && body is not null) switch
        {
            true => JsonConvert.DeserializeObject<SignInPrompt>(body),
            false => null,
        };
    }

    private async Task<bool> EnsureConnectedAsync(CancellationToken ct) =>
        connection.IsConnected || await connection.ConnectAsync(StatusPath, ct);
}
