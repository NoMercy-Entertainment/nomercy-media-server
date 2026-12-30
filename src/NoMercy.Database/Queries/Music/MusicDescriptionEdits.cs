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

namespace NoMercy.Database.Queries.Music;

public static class MusicDescriptionEdits
{
    public static async Task StoreArtistAsync(
        MediaContext context,
        Guid artistId,
        Func<(string? Description, int? Year)> readDetails,
        Func<IReadOnlyList<Translation>> createTranslations,
        CancellationToken ct = default
    )
    {
        Artist? artist = await context.Artists.FindAsync([artistId], ct);
        if (artist is null)
            return;

        (artist.Description, artist.Year) = readDetails();
        await context.SaveChangesAsync(ct);
        await StoreArtistTranslationsAsync(context, createTranslations(), ct);
    }

    public static async Task StoreReleaseGroupAsync(
        MediaContext context,
        Guid releaseGroupId,
        Func<string?> readDescription,
        Func<IReadOnlyList<Translation>> createTranslations,
        CancellationToken ct = default
    )
    {
        ReleaseGroup? group = await context.ReleaseGroups.FindAsync([releaseGroupId], ct);
        if (group is null)
            return;

        string? description = readDescription();
        bool shouldSave = !string.IsNullOrEmpty(description) && group.Description != description;
        group.Description = description;
        if (shouldSave)
            await context.SaveChangesAsync(ct);

        await StoreReleaseTranslationsAsync(context, createTranslations(), ct);
    }

    private static Task<int> StoreArtistTranslationsAsync(
        MediaContext context,
        IReadOnlyList<Translation> translations,
        CancellationToken ct
    ) =>
        context
            .Translations.UpsertRange(translations)
            .On(row => new { row.ArtistId, row.Iso31661 })
            .WhenMatched(
                (stored, incoming) =>
                    new()
                    {
                        ArtistId = stored.ArtistId,
                        Iso31661 = stored.Iso31661,
                        Description = stored.Description,
                    }
            )
            .RunAsync(ct);

    private static Task<int> StoreReleaseTranslationsAsync(
        MediaContext context,
        IReadOnlyList<Translation> translations,
        CancellationToken ct
    ) =>
        context
            .Translations.UpsertRange(translations)
            .On(row => new { row.ReleaseGroupId, row.Iso31661 })
            .WhenMatched(
                (stored, incoming) =>
                    new()
                    {
                        ReleaseGroupId = stored.ReleaseGroupId,
                        Iso31661 = stored.Iso31661,
                        Description = stored.Description,
                    }
            )
            .RunAsync(ct);
}
