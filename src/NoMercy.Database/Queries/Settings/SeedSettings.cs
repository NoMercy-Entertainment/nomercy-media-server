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

namespace NoMercy.Database.Queries.Settings;

public static class SeedSettings
{
    public static Task<Configuration?> FindAsync(
        AppDbContext context,
        string key,
        CancellationToken ct = default
    ) => context.Configuration.FirstOrDefaultAsync(row => row.Key == key, ct);

    public static void Add(AppDbContext context, string key, string value) =>
        context.Configuration.Add(new() { Key = key, Value = value });

    private const string Done = "true";

    public static bool IsDone(Configuration? flag) => flag?.Value == Done;

    public static async Task MarkDoneAsync(
        AppDbContext context,
        Configuration? flag,
        string key,
        CancellationToken ct
    )
    {
        if (flag is null)
            Add(context, key, Done);
        else
            flag.Value = Done;
        await context.SaveChangesAsync(ct);
    }

    public static Task<int> DeleteAsync(AppDbContext context, string key) =>
        context.Configuration.Where(row => row.Key == key).ExecuteDeleteAsync();

    public static Task<List<string>> KeysAsync(AppDbContext context, string prefix) =>
        context
            .Configuration.AsNoTracking()
            .Where(row => row.Key.StartsWith(prefix))
            .Select(row => row.Key)
            .ToListAsync();

    public static Task<bool> ContainsAsync(AppDbContext context, string key) =>
        context.Configuration.AnyAsync(row => row.Key == key);

    public static Task StoreAsync(AppDbContext context, IEnumerable<Configuration> configs) =>
        context
            .Configuration.UpsertRange(configs)
            .On(row => new { row.Key })
            .WhenMatched((_, incoming) => new() { Key = incoming.Key, Value = incoming.Value })
            .RunAsync();
}
