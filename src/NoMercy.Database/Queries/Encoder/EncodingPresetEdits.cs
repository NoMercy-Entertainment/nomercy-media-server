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

/// <summary>Writes to the shareable preset library; a built-in preset is never changed or deleted in place.</summary>
public sealed class EncodingPresetEdits(IDbContextFactory<MediaContext> contextFactory)
{
    public async Task<EncodingPreset> CreateAsync(EncodingPreset preset)
    {
        await using MediaContext context = await contextFactory.CreateDbContextAsync();

        preset.CreatedAt = DateTime.UtcNow;
        preset.UpdatedAt = preset.CreatedAt;
        context.EncodingPresets.Add(preset);
        await context.SaveChangesAsync();
        return preset;
    }

    public async Task<EncodingPreset?> UpdateAsync(Ulid id, Action<EncodingPreset> apply)
    {
        await using MediaContext context = await contextFactory.CreateDbContextAsync();

        EncodingPreset? existing = await Find(context, id);
        if (existing is null)
            return null;

        if (existing.IsBuiltIn)
            throw new InvalidOperationException(
                "Built-in presets cannot be modified in place — clone and edit instead."
            );

        apply(existing);
        existing.UpdatedAt = DateTime.UtcNow;
        await context.SaveChangesAsync();
        return existing;
    }

    public async Task<bool> DeleteAsync(Ulid id)
    {
        await using MediaContext context = await contextFactory.CreateDbContextAsync();

        EncodingPreset? existing = await Find(context, id);
        if (existing is null)
            return false;

        if (existing.IsBuiltIn)
            throw new InvalidOperationException("Built-in presets cannot be deleted.");

        context.EncodingPresets.Remove(existing);
        await context.SaveChangesAsync();
        return true;
    }

    private static Task<EncodingPreset?> Find(MediaContext context, Ulid id) =>
        context.EncodingPresets.FirstOrDefaultAsync(p => p.Id == id);
}
