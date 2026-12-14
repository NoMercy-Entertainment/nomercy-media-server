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

namespace NoMercy.Database.Queries.Dashboard;

/// <summary>One encoding profile of the profiles table.</summary>
public sealed record EncoderProfileRow(
    Ulid Id,
    string Name,
    string? Description,
    string? Author,
    string? Tags,
    bool IsBuiltIn,
    string Source,
    Ulid? ParentPresetId,
    DateTime UpdatedAt
);

/// <summary>The stored form of one profile: what the edit form starts from.</summary>
public sealed record EncoderProfileDetail(
    Ulid Id,
    string Name,
    string? Description,
    string? Author,
    string? Tags,
    bool IsBuiltIn,
    Ulid? ParentPresetId,
    string ProfileJson
);

public sealed class EncoderQueries(IDbContextFactory<MediaContext> contextFactory)
{
    /// <summary>The profiles, narrowed by a tag the way the old profiles list narrows them, at most <paramref name="limit"/>.</summary>
    public async Task<List<EncoderProfileRow>> Profiles(string? tag, int limit, CancellationToken ct)
    {
        await using MediaContext context = await contextFactory.CreateDbContextAsync(ct);
        string normalized = tag?.Trim().ToLower() ?? string.Empty;

        return await context
            .EncodingPresets.AsNoTracking()
            .Where(preset =>
                normalized == string.Empty
                || (preset.Tags != null && preset.Tags.ToLower().Contains(normalized))
            )
            .OrderByDescending(preset => preset.IsBuiltIn)
            .ThenBy(preset => preset.Name)
            .ThenBy(preset => preset.Id)
            .Take(limit)
            .Select(preset => new EncoderProfileRow(
                preset.Id,
                preset.Name,
                preset.Description,
                preset.Author,
                preset.Tags,
                preset.IsBuiltIn,
                preset.Source,
                preset.ParentPresetId,
                preset.UpdatedAt
            ))
            .ToListAsync(ct);
    }

    /// <summary>The stored profile with this id, or null.</summary>
    public async Task<EncoderProfileDetail?> Profile(Ulid id, CancellationToken ct)
    {
        await using MediaContext context = await contextFactory.CreateDbContextAsync(ct);

        return await context
            .EncodingPresets.AsNoTracking()
            .Where(preset => preset.Id == id)
            .Select(preset => new EncoderProfileDetail(
                preset.Id,
                preset.Name,
                preset.Description,
                preset.Author,
                preset.Tags,
                preset.IsBuiltIn,
                preset.ParentPresetId,
                preset.ProfileJson
            ))
            .FirstOrDefaultAsync(ct);
    }
}
