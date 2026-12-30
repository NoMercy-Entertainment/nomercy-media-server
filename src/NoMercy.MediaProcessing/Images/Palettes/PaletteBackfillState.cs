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

using NoMercy.Database;
using NoMercy.Database.Queries.Settings;

namespace NoMercy.MediaProcessing.Images.Palettes;

/// <summary>
/// Reads and writes the backfill cursor and completion flag in the
/// <see cref="AppDbContext"/> Configuration table. Keys are prefixed with
/// "palette_backfill_" so they are isolated from other configuration entries.
/// </summary>
public class PaletteBackfillState
{
    private const string CompleteKey = "palette_backfill_complete";
    private const string VersionKey = "palette_backfill_version";

    private static string CursorKey(string entityType) => $"palette_backfill_cursor_{entityType}";

    /// <summary>
    /// Re-opens the one-shot backfill when a new entity type has been added since
    /// the library last drained. If the stored schema version is behind
    /// <paramref name="currentVersion"/>, the completion flag and every per-type
    /// cursor are reset so the drain walks all tables again — already-filled rows
    /// are skipped by the pending-palette filter, so only the new type does work.
    /// </summary>
    /// <returns><c>true</c> when the stored version was behind and the drain was
    /// re-opened, <c>false</c> when nothing changed.</returns>
    public static async Task<bool> EnsureVersionAsync(
        AppDbContext db,
        int currentVersion,
        IEnumerable<string> entityTypes,
        CancellationToken ct
    )
    {
        int stored = await GetVersionAsync(db, ct);
        if (stored >= currentVersion)
            return false;

        await db.SetValueAsync(CompleteKey, "false", ct: ct);
        foreach (string entityType in entityTypes)
            await db.SetValueAsync(CursorKey(entityType), "0", ct: ct);
        await db.SetValueAsync(VersionKey, currentVersion.ToString(), ct: ct);
        return true;
    }

    private static Task<int> GetVersionAsync(AppDbContext db, CancellationToken ct) =>
        ServerConfigurationQueries.GetNumberAsync(
            context: db,
            key: VersionKey,
            fallback: 1,
            ct: ct
        );

    public static Task<long> GetCursorAsync(
        AppDbContext db,
        string entityType,
        CancellationToken ct
    ) =>
        ServerConfigurationQueries.GetNumberAsync(
            context: db,
            key: CursorKey(entityType),
            fallback: 0L,
            ct: ct
        );

    public static Task SetCursorAsync(
        AppDbContext db,
        string entityType,
        long cursor,
        CancellationToken ct
    ) => db.SetValueAsync(CursorKey(entityType), cursor.ToString(), ct: ct);

    public static Task<bool> IsCompleteAsync(AppDbContext db, CancellationToken ct) =>
        ServerConfigurationQueries.IsEnabledAsync(db, CompleteKey, ct);

    public static Task SetCompleteAsync(AppDbContext db, CancellationToken ct) =>
        db.SetValueAsync(CompleteKey, "true", ct: ct);
}
