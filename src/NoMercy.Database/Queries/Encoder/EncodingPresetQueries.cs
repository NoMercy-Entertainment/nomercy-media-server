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
using NoMercy.Database.Models.Media;

namespace NoMercy.Database.Queries.Encoder;

/// <summary>The shareable preset library, read; callers hold only a preset's id and resolve its profile fresh each time.</summary>
public sealed class EncodingPresetQueries(IDbContextFactory<MediaContext> contextFactory)
{
    /// <summary>Every preset the tag filter keeps, in no set order; the caller ranks and pages them.</summary>
    public async Task<List<EncodingPreset>> Matching(string? tagFilter)
    {
        await using MediaContext context = await contextFactory.CreateDbContextAsync();

        return await ApplyTagFilter(context.EncodingPresets.AsNoTracking(), tagFilter)
            .ToListAsync();
    }

    public async Task<IReadOnlyList<string>> GetAllTagsAsync()
    {
        await using MediaContext context = await contextFactory.CreateDbContextAsync();

        List<string?> rows = await context
            .EncodingPresets.AsNoTracking()
            .Where(p => p.Tags != null && p.Tags != "")
            .Select(p => p.Tags)
            .ToListAsync();

        HashSet<string> tags = new(StringComparer.OrdinalIgnoreCase);
        foreach (string? row in rows)
        {
            if (string.IsNullOrWhiteSpace(row))
                continue;

            foreach (string tag in row.Split(',', StringSplitOptions.RemoveEmptyEntries))
                tags.Add(tag.Trim());
        }

        return [.. tags.OrderBy(t => t)];
    }

    public async Task<EncodingPreset?> GetByIdAsync(Ulid id)
    {
        await using MediaContext context = await contextFactory.CreateDbContextAsync();

        return await context.EncodingPresets.AsNoTracking().FirstOrDefaultAsync(p => p.Id == id);
    }

    public async Task<EncodingPreset?> GetByNameAsync(string name)
    {
        await using MediaContext context = await contextFactory.CreateDbContextAsync();

        return await context
            .EncodingPresets.AsNoTracking()
            .FirstOrDefaultAsync(p => p.Name == name);
    }

    /// <summary>Whether any preset inherits from the preset with this id.</summary>
    public async Task<bool> HasChildrenAsync(Ulid id, CancellationToken ct = default)
    {
        await using MediaContext context = await contextFactory.CreateDbContextAsync(ct);

        return await context
            .EncodingPresets.AsNoTracking()
            .AnyAsync(p => p.ParentPresetId == id, ct);
    }

    /// <summary>Counts presets, narrowed by the same filter <see cref="Matching"/> applies so paging totals match the listed page.</summary>
    public async Task<int> GetTotalCountAsync(string? tagFilter = null)
    {
        await using MediaContext context = await contextFactory.CreateDbContextAsync();

        return await ApplyTagFilter(context.EncodingPresets.AsNoTracking(), tagFilter).CountAsync();
    }

    private static IQueryable<EncodingPreset> ApplyTagFilter(
        IQueryable<EncodingPreset> query,
        string? tagFilter
    )
    {
        if (string.IsNullOrWhiteSpace(tagFilter))
            return query;

        // Tags are stored as a comma-separated string (see model). Matching
        // on substring is fine for now — the tag list is small and the
        // column isn't indexed anyway. If the preset library grows past
        // a few hundred entries we'd normalize into a join table.
        string normalized = tagFilter.Trim().ToLower();
        return query.Where(p => p.Tags != null && p.Tags.ToLower().Contains(normalized));
    }
}
