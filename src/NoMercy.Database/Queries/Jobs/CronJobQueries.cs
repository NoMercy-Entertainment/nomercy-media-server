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

namespace NoMercy.Database.Queries.Jobs;

public static class CronJobQueries
{
    public static IQueryable<CronJob> Enabled(QueueContext context) =>
        context.CronJobs.Where(job => job.IsEnabled);

    public static CronJob? ByName(QueueContext context, string name) =>
        context.CronJobs.FirstOrDefault(job => job.Name == name);

    public static void Add(QueueContext context, CronJob entity) => context.CronJobs.Add(entity);

    public static CronJob? Find(QueueContext context, int id) => context.CronJobs.Find(id);

    public static void Remove(QueueContext context, CronJob entity) =>
        context.CronJobs.Remove(entity);
}
