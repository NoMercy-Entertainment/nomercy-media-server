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
using NoMercy.Database.Queries.Movies;
using NoMercy.NmSystem.Domain;

namespace NoMercy.Database.Queries.Titles;

/// <summary>The stored recommendations and similar titles of one title, in the stored order.</summary>
internal static class RelatedTitles
{
    /// <summary>Every stored show with a poster, held by the server or not, when the viewer can see the show they belong to.</summary>
    public static Task<List<TitleCardRow>> OfShow(
        MediaContext context,
        RelatedKind related,
        int id,
        CancellationToken ct
    ) =>
        Stored(context, related)
            .Where(row => row.TvFromId == id && row.Poster != null)
            .Where(row => context.Tvs.Any(show => show.Id == row.TvFromId))
            .OrderBy(row => row.Id)
            .Select(row => new TitleCardRow
            {
                Kind = MediaTypes.TvMediaType,
                Id = row.MediaId,
                Title = row.Title ?? "",
                TitleSort = row.TitleSort ?? "",
                Poster = row.Poster,
                Backdrop = row.Backdrop,
                ColorPalette = row.Palette,
                HaveItems = 0,
                NumberOfItems = 0,
            })
            .ToListAsync(ct);

    /// <summary>The stored movies the viewer can play. Adult movies stay out.</summary>
    public static async Task<List<TitleCardRow>> OfMovie(
        MediaContext context,
        RelatedKind related,
        int id,
        string? language,
        CancellationToken ct
    )
    {
        List<int> stored = await Stored(context, related)
            .Where(row => row.MovieFromId == id)
            .OrderBy(row => row.Id)
            .Select(row => row.MediaId)
            .ToListAsync(ct);
        List<int> playable = await context
            .Movies.Playable()
            .Where(movie => stored.Contains(movie.Id) && !movie.Adult)
            .Select(movie => movie.Id)
            .ToListAsync(ct);
        List<TitleCardRow> cards = await TitleLists.CardsOf(context, playable, [], language, ct);

        return
        [
            .. stored
                .Select(one => cards.FirstOrDefault(card => card.Id == one))
                .OfType<TitleCardRow>(),
        ];
    }

    private static IQueryable<StoredRelation> Stored(MediaContext context, RelatedKind related) =>
        related switch
        {
            RelatedKind.Recommendations => Relations(context.Recommendations),
            _ => Relations(context.Similar),
        };

    // Recommendation and Similar have the same columns but no shared type, so the columns are read by name.
    private static IQueryable<StoredRelation> Relations<TRow>(IQueryable<TRow> rows)
        where TRow : ColorPaletteTimeStamps =>
        rows.Select(row => new StoredRelation
        {
            Id = EF.Property<int>(row, nameof(Similar.Id)),
            MediaId = EF.Property<int>(row, nameof(Similar.MediaId)),
            TvFromId = EF.Property<int?>(row, nameof(Similar.TvFromId)),
            MovieFromId = EF.Property<int?>(row, nameof(Similar.MovieFromId)),
            Title = EF.Property<string?>(row, nameof(Similar.Title)),
            TitleSort = EF.Property<string?>(row, nameof(Similar.TitleSort)),
            Poster = EF.Property<string?>(row, nameof(Similar.Poster)),
            Backdrop = EF.Property<string?>(row, nameof(Similar.Backdrop)),
            Palette = row._colorPalette,
        });

    // A member-initialized projection, because EF cannot compare a member of a constructor call.
    private sealed class StoredRelation
    {
        public int Id { get; init; }
        public int MediaId { get; init; }
        public int? TvFromId { get; init; }
        public int? MovieFromId { get; init; }
        public string? Title { get; init; }
        public string? TitleSort { get; init; }
        public string? Poster { get; init; }
        public string? Backdrop { get; init; }
        public string? Palette { get; init; }
    }
}
