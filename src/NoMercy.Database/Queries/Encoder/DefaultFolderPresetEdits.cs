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

namespace NoMercy.Database.Queries.Encoder;

public static class DefaultFolderPresetEdits
{
    public static Task<bool> IsLinkedAsync(
        MediaContext context,
        Ulid folderId,
        CancellationToken ct
    ) =>
        context
            .EncodingPresetFolders.AsNoTracking()
            .AnyAsync(link => link.FolderId == folderId, ct);

    public static async Task AttachAsync(
        MediaContext context,
        EncodingPresetFolder link,
        CancellationToken ct
    )
    {
        context.EncodingPresetFolders.Add(link);
        await context.SaveChangesAsync(ct);
    }

    public static async Task AttachManyAsync(
        MediaContext context,
        IEnumerable<EncodingPresetFolder> links,
        CancellationToken ct
    )
    {
        context.EncodingPresetFolders.AddRange(links);

        await context.SaveChangesAsync(ct);
    }

    public static Task<List<Ulid>> ExistingPresetIdsAsync(
        MediaContext context,
        IReadOnlyList<Ulid> ids,
        CancellationToken ct
    ) =>
        context
            .EncodingPresets.AsNoTracking()
            .Where(preset => ids.Contains(preset.Id))
            .Select(preset => preset.Id)
            .ToListAsync(ct);

    public static Task<EncodingPreset?> FindBuiltinAsync(
        MediaContext context,
        string name,
        CancellationToken ct
    ) =>
        context
            .EncodingPresets.AsNoTracking()
            .FirstOrDefaultAsync(preset => preset.Name == name && preset.IsBuiltIn, ct);

    public static async Task<Ulid?> FindLinkedDefaultAsync(
        MediaContext context,
        CancellationToken ct
    )
    {
        List<Ulid> matches = await context
            .EncodingPresetFolders.AsNoTracking()
            .Where(link => link.IsDefault)
            .Select(link => link.PresetId)
            .Distinct()
            .Take(1)
            .ToListAsync(ct);
        if (matches.Count == 0)
            return null;

        return matches[0];
    }
}
