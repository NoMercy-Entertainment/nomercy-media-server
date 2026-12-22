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

using Microsoft.EntityFrameworkCore;
using NoMercy.Database;
using NoMercy.Database.Models.Users;
using NoMercy.Realtime.Devices;

namespace NoMercy.Service.Devices;

/// <summary>The device rows of /realtime: a hello writes the typed columns, an old row is read with its kind from Type.</summary>
internal sealed class DeviceRowStore(IDbContextFactory<MediaContext> contexts) : IDeviceStore
{
    private static readonly IReadOnlyList<string> EveryKind = ["music", "video"];

    public async Task Save(Guid ownerId, string deviceId, DeviceHello hello, DateTimeOffset seen)
    {
        await using MediaContext context = await contexts.CreateDbContextAsync();
        Device? row = await context.Devices.FirstOrDefaultAsync(device =>
            device.DeviceId == deviceId
        );

        if (row is null)
        {
            row = new()
            {
                DeviceId = deviceId,
                Type = hello.Kind!,
                IsActive = true,
            };
            context.Devices.Add(row);
        }

        row.OwnerUserId = ownerId;
        row.Name = hello.Name!;
        row.Kind = hello.Kind;
        ApplyCapabilities(row, hello.Capabilities!);
        row.LastSeen = seen.UtcDateTime;

        if (hello.Lan is { } lan)
        {
            row.LanIp = lan.Ip;
            row.LanPort = lan.Port;
        }

        await context.SaveChangesAsync();
    }

    private static void ApplyCapabilities(Device row, DeviceCapabilities capabilities)
    {
        row.Kinds = [.. capabilities.Kinds];
        row.Screen = capabilities.Screen;
        row.Input = [.. capabilities.Input];
        row.AudioCodecs = [.. capabilities.Audio?.Codecs ?? []];
        row.AudioChannels = capabilities.Audio?.Channels;
        row.VideoMaxHeight = capabilities.Video?.MaxHeight;
        row.Hdr = [.. capabilities.Video?.Hdr ?? []];
        row.VideoCodecs = [.. capabilities.Video?.Codecs ?? []];
        row.CastTarget = capabilities.CastTarget;
    }

    public async Task Seen(string deviceId, DateTimeOffset at)
    {
        await using MediaContext context = await contexts.CreateDbContextAsync();
        await context
            .Devices.Where(device => device.DeviceId == deviceId)
            .ExecuteUpdateAsync(set => set.SetProperty(device => device.LastSeen, at.UtcDateTime));
    }

    public async Task<StoredDevice?> Find(string deviceId)
    {
        await using MediaContext context = await contexts.CreateDbContextAsync();
        Device? row = await context
            .Devices.AsNoTracking()
            .FirstOrDefaultAsync(device => device.DeviceId == deviceId);

        return row switch
        {
            { OwnerUserId: not null } => Stored(row),
            _ => null,
        };
    }

    public async Task<IReadOnlyList<StoredDevice>> OwnedBy(Guid ownerId)
    {
        await using MediaContext context = await contexts.CreateDbContextAsync();
        List<Device> rows = await context
            .Devices.AsNoTracking()
            .Where(device => device.OwnerUserId == ownerId)
            .ToListAsync();

        return rows.Select(Stored).ToList();
    }

    public async Task<IReadOnlyList<StoredDevice>> All()
    {
        await using MediaContext context = await contexts.CreateDbContextAsync();
        List<Device> rows = await context
            .Devices.AsNoTracking()
            .Where(device => device.OwnerUserId != null)
            .ToListAsync();

        return rows.Select(Stored).ToList();
    }

    private static StoredDevice Stored(Device row) =>
        new(
            row.DeviceId,
            row.OwnerUserId!.Value,
            row.CustomName ?? row.Name,
            row.Kind ?? KindOf(row.Type),
            (row.Kinds.Count > 0) switch
            {
                true => row.Kinds,
                false => KindsOf(row.Type),
            },
            row.LastSeen is not null,
            row.LastSeen switch
            {
                { } seen => new DateTimeOffset(DateTime.SpecifyKind(seen, DateTimeKind.Utc)),
                _ => null,
            }
        )
        {
            Lan = row switch
            {
                { LanIp: { } ip, LanPort: { } port } => new() { Ip = ip, Port = port },
                _ => null,
            },
        };

    // The same mapping as the AddDeviceTypedCapabilities migration, for rows an old hub writes after it.
    private static string KindOf(string type) =>
        type.ToLowerInvariant() switch
        {
            "mobile" or "android" or "ios" => "phone",
            var other => other,
        };

    private static IReadOnlyList<string> KindsOf(string type) =>
        KindOf(type) switch
        {
            "speaker" => ["music"],
            _ => EveryKind,
        };
}
