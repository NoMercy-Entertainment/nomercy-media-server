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

using Microsoft.Extensions.Logging;

namespace NoMercy.Realtime.Devices;

/// <summary>
/// The picker list: this server's devices plus the user's devices on their other servers, read from the account
/// with the user's own token. An unreachable or slow account gives this server's devices only.
/// </summary>
public sealed class AccountDeviceList(
    DeviceRegistry devices,
    IAccountDevices account,
    IDeviceSigns signs,
    RealtimeOptions options,
    TimeProvider time,
    ILogger<AccountDeviceList> logger
)
{
    public sealed record Answer(
        IReadOnlyList<DeviceRegistry.ListedDevice> Devices,
        bool RemoteUnavailable
    );

    public async Task<Answer> For(Guid userId, string? userToken, string? kind)
    {
        DeviceServer here = account.ThisServer;
        List<DeviceRegistry.ListedDevice> local = (await devices.For(userId, kind))
            .Signed(await signs.Of(userId), devices.Find, kind)
            .Select(device => device with { Server = here })
            .ToList();

        if (string.IsNullOrEmpty(userToken) || await Remote(userToken, kind) is not { } remote)
            return new(local, true);

        // This server's own account rows are older than its live list.
        HashSet<string> localIds = local.Select(device => device.Id).ToHashSet();
        IEnumerable<DeviceRegistry.ListedDevice> others = remote.Where(device =>
            device.Server?.Id != here.Id || !localIds.Contains(device.Id)
        );

        return new([.. local, .. others], false);
    }

    // Null when the account is unreachable or slow.
    private async Task<IReadOnlyList<DeviceRegistry.ListedDevice>?> Remote(
        string userToken,
        string? kind
    )
    {
        try
        {
            using CancellationTokenSource timeout = new(
                options.DeviceUplink.RemoteListTimeout,
                time
            );
            return await account.Of(userToken, kind, timeout.Token).WaitAsync(timeout.Token);
        }
        catch (Exception exception)
        {
            logger.LogInformation(
                "The account device list is unavailable: {Message}",
                exception.Message
            );
            return null;
        }
    }
}
