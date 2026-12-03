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
using NoMercy.Database;

namespace NoMercy.MediaProcessing.Libraries;

/// <summary>
/// <see cref="ILibraryProfileMemory"/> in the Configuration table: one
/// comma-separated list of preset ids per library type.
/// </summary>
public sealed class ConfigurationLibraryProfileMemory(
    IDbContextFactory<AppDbContext> contextFactory
) : ILibraryProfileMemory
{
    private const string KeyPrefix = "library_profile_choice.";

    public async Task<IReadOnlyList<Ulid>> RecalledAsync(string libraryType, CancellationToken ct)
    {
        await using AppDbContext db = await contextFactory.CreateDbContextAsync(ct);
        string? raw = await db
            .Configuration.AsNoTracking()
            .Where(c => c.Key == KeyPrefix + libraryType)
            .Select(c => c.Value)
            .FirstOrDefaultAsync(ct);

        List<Ulid> ids = [];
        foreach (
            string part in (raw ?? string.Empty).Split(',', StringSplitOptions.RemoveEmptyEntries)
        )
        {
            if (!Ulid.TryParse(part, out Ulid id))
                return [];
            ids.Add(id);
        }

        return ids;
    }

    public async Task RememberAsync(
        string libraryType,
        IReadOnlyList<Ulid> presetIds,
        CancellationToken ct
    )
    {
        await using AppDbContext db = await contextFactory.CreateDbContextAsync(ct);
        await db.SetValueAsync(
            KeyPrefix + libraryType,
            string.Join(',', presetIds.Select(id => id.ToString())),
            ct: ct
        );
    }
}
