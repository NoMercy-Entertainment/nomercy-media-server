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
using NoMercy.Database.Segments;

namespace NoMercy.Database.Queries.Segments;

/// <summary>
/// Writes of timeline segments: manual edits from the dashboard and the plans
/// of <see cref="ContentSegmentPrecedence"/> from the automatic analysis.
/// </summary>
public sealed class SegmentEdits(IDbContextFactory<MediaContext> contextFactory)
{
    public async Task<ContentSegment> CreateAsync(ContentSegment segment)
    {
        await using MediaContext context = await contextFactory.CreateDbContextAsync();

        segment.CreatedAt = DateTime.UtcNow;
        segment.UpdatedAt = segment.CreatedAt;
        context.ContentSegments.Add(segment);
        await context.SaveChangesAsync();
        return segment;
    }

    public Task<ContentSegment?> UpdateAsync(Ulid id, Action<ContentSegment> apply) =>
        WithExistingAsync<ContentSegment?>(id, whenMissing: null, async (context, existing) =>
        {
            apply(existing);
            existing.UpdatedAt = DateTime.UtcNow;
            await context.SaveChangesAsync();
            return existing;
        });

    public Task<bool> DeleteAsync(Ulid id) =>
        WithExistingAsync(id, whenMissing: false, async (context, existing) =>
        {
            context.ContentSegments.Remove(existing);
            await context.SaveChangesAsync();
            return true;
        });

    private async Task<TResult> WithExistingAsync<TResult>(
        Ulid id,
        TResult whenMissing,
        Func<MediaContext, ContentSegment, Task<TResult>> change
    )
    {
        await using MediaContext context = await contextFactory.CreateDbContextAsync();

        ContentSegment? existing = await Find(context, id);
        return existing switch
        {
            null => whenMissing,
            _ => await change(context, existing),
        };
    }

    private static Task<ContentSegment?> Find(MediaContext context, Ulid id) =>
        context.ContentSegments.FirstOrDefaultAsync(s => s.Id == id);

    /// <summary>Applies precedence plans in one SaveChanges.</summary>
    public async Task ApplyAsync(IReadOnlyList<ContentSegmentWritePlan> plans)
    {
        await using MediaContext context = await contextFactory.CreateDbContextAsync();

        await context.ApplySegmentPlansAsync(plans, CancellationToken.None);
    }
}
