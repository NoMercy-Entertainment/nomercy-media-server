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

namespace NoMercy.MediaProcessing.Files.Fonts;

/// <summary>
/// The completion flag of the font manifest repair, kept in the Configuration table.
/// Set only after a run that reached every folder, so a run that skipped an offline
/// folder is tried again on the next boot.
/// </summary>
public static class FontManifestRepairState
{
    public const string DoneKey = "font_manifest_repair_done";

    public static async Task<bool> IsDoneAsync(AppDbContext db, CancellationToken ct)
    {
        string? value = await db
            .Configuration.Where(c => c.Key == DoneKey)
            .Select(c => c.Value)
            .FirstOrDefaultAsync(ct);
        return value == "true";
    }

    public static Task MarkDoneAsync(AppDbContext db, CancellationToken ct) =>
        db.SetValueAsync(DoneKey, "true", ct: ct);

    public static Task ClearDoneAsync(AppDbContext db, CancellationToken ct) =>
        db.SetValueAsync(DoneKey, "false", ct: ct);
}
