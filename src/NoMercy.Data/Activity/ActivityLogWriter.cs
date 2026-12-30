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

using System.Text;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using NoMercy.Database;
using NoMercy.Database.Models.Users;
using NoMercy.Database.Queries.Activity;

namespace NoMercy.Data.Activity;

/// <summary>
/// The only code that inserts an ActivityLog row. ActivityEventHandler calls it for every
/// activity on the event bus; after the insert every broadcaster pushes the row out live.
/// </summary>
public class ActivityLogWriter(
    IDbContextFactory<MediaContext> contextFactory,
    ILogger<ActivityLogWriter> logger,
    IEnumerable<IActivityHubBroadcaster> broadcasters
)
{
    private const int MaxRetries = 3;
    private static readonly TimeSpan RetryDelay = TimeSpan.FromSeconds(1);

    private readonly IReadOnlyList<IActivityHubBroadcaster> _broadcasters = [.. broadcasters];

    public async Task WriteAsync(ActivityRecordedEvent activity, CancellationToken ct = default)
    {
        for (int attempt = 1; attempt <= MaxRetries; attempt++)
        {
            ActivityLog row = ToRow(activity);
            try
            {
                await using MediaContext context = await contextFactory.CreateDbContextAsync(ct);
                await ActivityLogEdits.AddAsync(context, row, ct);
                await context.SaveChangesAsync(ct);
                Broadcast(row);
                return;
            }
            catch (Exception ex) when (attempt < MaxRetries)
            {
                logger.LogWarning(
                    "Activity log write failed (attempt {Attempt}/{Max}) for {Type}: {ErrorChain}; retrying",
                    [attempt, MaxRetries, row.Type, FlattenError(ex)]
                );
                await Task.Delay(RetryDelay, ct);
            }
            catch (Exception ex)
            {
                logger.LogError(
                    "Activity log write failed after {Max} attempts; dropping row {Type}: {ErrorChain}",
                    [MaxRetries, row.Type, FlattenError(ex)]
                );
            }
        }
    }

    // An empty id means nobody could be named (a failed login, the server's own work); the
    // foreign key would refuse it on every retry, while null stores the truth.
    private static ActivityLog ToRow(ActivityRecordedEvent activity) =>
        new()
        {
            Category = activity.Category,
            Type = activity.Type,
            Time = activity.Time,
            UserId = (activity.UserId == Guid.Empty) switch
            {
                true => null,
                false => activity.UserId,
            },
            DeviceId = Present(activity.DeviceId),
            MediaId = Present(activity.MediaId),
            Success = activity.Success,
            ErrorCode = activity.ErrorCode,
            Metadata = activity.Metadata,
        };

    private static Ulid? Present(Ulid? id) =>
        (id == Ulid.Empty) switch
        {
            true => null,
            false => id,
        };

    private void Broadcast(ActivityLog row)
    {
        foreach (IActivityHubBroadcaster broadcaster in _broadcasters)
        {
            try
            {
                _ = broadcaster.BroadcastAsync(row);
            }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "Activity broadcast failed for {Type}", row.Type);
            }
        }
    }

    private static string FlattenError(Exception ex)
    {
        StringBuilder chain = new();
        for (Exception? current = ex; current is not null; current = current.InnerException)
        {
            if (chain.Length > 0)
                chain.Append(" -> ");
            chain.Append(current.GetType().Name).Append(": ").Append(current.Message);
        }
        return chain.ToString();
    }
}
