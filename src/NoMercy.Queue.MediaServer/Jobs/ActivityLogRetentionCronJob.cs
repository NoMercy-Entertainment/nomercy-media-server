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
using Microsoft.Extensions.Logging;
using NoMercy.Database;
using NoMercyQueue.Core;
using NoMercyQueue.Core.Interfaces;

namespace NoMercy.Queue.MediaServer.Jobs;

public class ActivityLogRetentionCronJob : ICronJobExecutor
{
    private readonly IDbContextFactory<MediaContext> _contextFactory;
    private readonly ILogger<ActivityLogRetentionCronJob> _logger;
    private readonly ActivityLogSettings _settings;

    public string CronExpression => new CronExpressionBuilder().Daily(3);
    public string JobName => "Activity Log Retention";

    public ActivityLogRetentionCronJob(
        IDbContextFactory<MediaContext> contextFactory,
        ILogger<ActivityLogRetentionCronJob> logger,
        ActivityLogSettings settings
    )
    {
        _contextFactory = contextFactory;
        _logger = logger;
        _settings = settings;
    }

    public async Task ExecuteAsync(string parameters, CancellationToken cancellationToken = default)
    {
        DateTime cutoff = DateTime.UtcNow - _settings.Retention;
        _logger.LogInformation(
            "Activity retention sweep starting; deleting rows older than {Cutoff}",
            cutoff
        );

        await using MediaContext ctx = await _contextFactory.CreateDbContextAsync(
            cancellationToken
        );
        int deleted = await ctx
            .ActivityLogs.Where(x => x.CreatedAt < cutoff)
            .ExecuteDeleteAsync(cancellationToken);

        _logger.LogInformation("Activity retention sweep complete; removed {Count} rows", deleted);
    }
}
