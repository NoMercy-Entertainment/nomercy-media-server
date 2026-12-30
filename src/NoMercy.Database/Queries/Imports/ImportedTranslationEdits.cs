// -----------------------------------------------------------------------------
//  Copyright (c) 2024-present NoMercy Entertainment. All rights reserved.
//
//  This file is part of NoMercy MediaServer, source-available software (NOT open
//  source). Personal use and contributions are welcome; distribution, resale,
//  relicensing, and commercial exploitation are prohibited without explicit
//  written consent. See LICENSE for full terms. Distributed WITHOUT ANY WARRANTY.
//  SPDX-License-Identifier: LicenseRef-NoMercy-Proprietary
// -----------------------------------------------------------------------------

using System.Linq.Expressions;
using NoMercy.Database.Models.Media;

namespace NoMercy.Database.Queries.Imports;

public static class ImportedTranslationEdits
{
    private static readonly string[] SharedColumns =
    [
        nameof(Translation.Iso31661),
        nameof(Translation.Iso6391),
        nameof(Translation.Name),
        nameof(Translation.EnglishName),
        nameof(Translation.Title),
        nameof(Translation.Overview),
        nameof(Translation.Homepage),
        nameof(Translation.Biography),
    ];

    private static readonly string[] DetailOwners =
    [
        nameof(Translation.SeasonId),
        nameof(Translation.EpisodeId),
        nameof(Translation.CollectionId),
        nameof(Translation.PersonId),
    ];

    private static readonly Expression<Func<Translation, Translation, Translation>> Movie =
        ImportRowUpserts.Copy<Translation>([
            .. SharedColumns,
            nameof(Translation.MovieId),
            .. DetailOwners,
        ]);

    private static readonly Expression<Func<Translation, Translation, Translation>> Collection =
        ImportRowUpserts.Copy<Translation>([.. SharedColumns, .. DetailOwners]);

    private static readonly Expression<Func<Translation, Translation, Translation>> AllOwners =
        ImportRowUpserts.Copy<Translation>([
            .. SharedColumns,
            nameof(Translation.TvId),
            nameof(Translation.MovieId),
            .. DetailOwners,
        ]);

    public static Task StoreMovieAsync(MediaContext context, IEnumerable<Translation> rows) =>
        ImportRowUpserts.StoreAsync(
            context.Translations,
            rows.Where(row => row.Title != "" || row.Overview != ""),
            row => new
            {
                row.Iso31661,
                row.Iso6391,
                row.MovieId,
            },
            Movie
        );

    public static Task StoreCollectionAsync(MediaContext context, IEnumerable<Translation> rows) =>
        ImportRowUpserts.StoreAsync(
            context.Translations,
            rows.Where(row => row.Title != null || row.Overview != ""),
            row => new
            {
                row.Iso31661,
                row.Iso6391,
                row.CollectionId,
            },
            Collection
        );

    public static Task StoreShowAsync(MediaContext context, IEnumerable<Translation> rows) =>
        StoreWithOwnersAsync(context, rows, row => new
        {
            row.Iso31661,
            row.Iso6391,
            row.TvId,
        });

    public static Task StoreSeasonAsync(MediaContext context, IEnumerable<Translation> rows) =>
        StoreWithOwnersAsync(context, rows, row => new
        {
            row.Iso31661,
            row.Iso6391,
            row.SeasonId,
        });

    public static Task StoreEpisodeAsync(MediaContext context, List<Translation> rows) =>
        ImportRowUpserts.StoreAsync(
            context.Translations,
            rows,
            row => new
            {
                row.Iso31661,
                row.Iso6391,
                row.EpisodeId,
            },
            AllOwners
        );

    public static Task StorePersonAsync(MediaContext context, IEnumerable<Translation> rows) =>
        StoreWithOwnersAsync(context, rows, row => new
        {
            row.Iso31661,
            row.Iso6391,
            row.PersonId,
        });

    private static Task StoreWithOwnersAsync(
        MediaContext context,
        IEnumerable<Translation> rows,
        Expression<Func<Translation, object>> key
    ) => ImportRowUpserts.StoreAsync(context.Translations, rows.ToArray(), key, AllOwners);
}
