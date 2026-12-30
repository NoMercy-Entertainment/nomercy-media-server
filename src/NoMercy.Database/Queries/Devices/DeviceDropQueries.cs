// -----------------------------------------------------------------------------
//  Copyright (c) 2024-present NoMercy Entertainment. All rights reserved.
//
//  This file is part of NoMercy MediaServer, source-available software (NOT open
//  source). Personal use and contributions are welcome; distribution, resale,
//  relicensing, and commercial exploitation are prohibited without explicit
//  written consent. See LICENSE for full terms. Distributed WITHOUT ANY WARRANTY.
//  SPDX-License-Identifier: LicenseRef-NoMercy-Proprietary
// -----------------------------------------------------------------------------

using Microsoft.EntityFrameworkCore;

namespace NoMercy.Database.Queries.Devices;

public static class DeviceDropQueries
{
    public static Task<List<Device>> CandidatesAsync(
        MediaContext context,
        CancellationToken cancellationToken
    ) =>
        context
            .Devices.Where(device => device.Fingerprint != null && device.OwnerUserId != null)
            .AsNoTracking()
            .ToListAsync(cancellationToken);

    public static Task<bool> ReclaimedAsync(
        MediaContext context,
        string lanIp,
        string? fingerprint,
        DateTime efuseCutoff,
        CancellationToken cancellationToken
    ) =>
        context
            .Devices.Where(other =>
                other.LanIp == lanIp
                && other.Fingerprint != fingerprint
                && other.MdnsSeenAt != null
                && other.MdnsSeenAt <= efuseCutoff
            )
            .AnyAsync(cancellationToken);

    public static Task<List<Device>> TrackedAsync(
        MediaContext context,
        List<Ulid> dropIds,
        CancellationToken cancellationToken
    ) =>
        context.Devices.Where(device => dropIds.Contains(device.Id)).ToListAsync(cancellationToken);

    public static void Notify(MediaContext context, Guid userId, string name, string reason) =>
        context.DeviceDropNotices.Add(
            new()
            {
                UserId = userId,
                DeviceName = name,
                Reason = reason,
            }
        );
}
