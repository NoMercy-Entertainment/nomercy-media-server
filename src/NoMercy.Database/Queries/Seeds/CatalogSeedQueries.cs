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
using Microsoft.EntityFrameworkCore;

namespace NoMercy.Database.Queries.Seeds;

public static class CatalogSeedQueries
{
    public static Task<bool> HasCertificationRowsAsync(MediaContext context) =>
        context.Certifications.AnyAsync();

    public static Task StoreCertificationRowsAsync(
        MediaContext context,
        IEnumerable<Certification> certifications
    ) =>
        context
            .Certifications.UpsertRange(certifications)
            .On(stored => new { stored.Iso31661, stored.Rating })
            .WhenMatched(stored =>
                new()
                {
                    Iso31661 = stored.Iso31661,
                    Rating = stored.Rating,
                    Meaning = stored.Meaning,
                    Order = stored.Order,
                }
            )
            .RunAsync();

    public static Task<bool> HasCountryRowsAsync(MediaContext context) =>
        context.Countries.AnyAsync();

    public static Task StoreCountryRowsAsync(
        MediaContext context,
        IEnumerable<Country> countries
    ) =>
        context
            .Countries.UpsertRange(countries)
            .On(stored => new { stored.Iso31661 })
            .WhenMatched(stored =>
                new()
                {
                    Iso31661 = stored.Iso31661,
                    NativeName = stored.NativeName,
                    EnglishName = stored.EnglishName,
                }
            )
            .RunAsync();

    public static Task<bool> HasLanguageRowsAsync(MediaContext context) =>
        context.Languages.AnyAsync();

    public static Task StoreLanguageRowsAsync(
        MediaContext context,
        IEnumerable<Language> languages
    ) =>
        context
            .Languages.UpsertRange(languages)
            .On(stored => new { stored.Iso6391 })
            .WhenMatched(stored =>
                new()
                {
                    Iso6391 = stored.Iso6391,
                    Name = stored.Name,
                    EnglishName = stored.EnglishName,
                }
            )
            .RunAsync();

    public static Task<bool> HasMusicGenreRowsAsync(MediaContext context) =>
        context.MusicGenres.AnyAsync();

    public static Task StoreMusicGenreRowsAsync(
        MediaContext context,
        IEnumerable<MusicGenre> genres
    ) =>
        KeepNamesAsync(
            context.MusicGenres,
            genres,
            genre => new { genre.Id },
            stored => new() { Id = stored.Id, Name = stored.Name }
        );

    public static Task<bool> HasGenreRowsAsync(MediaContext context) => context.Genres.AnyAsync();

    public static Task StoreGenreRowsAsync(MediaContext context, IEnumerable<Genre> genres) =>
        KeepNamesAsync(
            context.Genres,
            genres,
            genre => new { genre.Id },
            stored => new() { Id = stored.Id, Name = stored.Name }
        );

    private static Task KeepNamesAsync<TRow>(
        DbSet<TRow> table,
        IEnumerable<TRow> rows,
        Expression<Func<TRow, object>> key,
        Expression<Func<TRow, TRow>> stored
    )
        where TRow : class => table.UpsertRange(rows).On(key).WhenMatched(stored).RunAsync();

    public static Task<List<Language>> TranslationLanguagesAsync(MediaContext context) =>
        context.Languages.AsNoTracking().Where(language => language.Iso6391 != "en").ToListAsync();

    public static Task<List<int>> GenreIdsAsync(MediaContext context) =>
        context.Genres.AsNoTracking().Select(genre => genre.Id).ToListAsync();

    public static Task<List<Translation>> TranslationsAsync(MediaContext context) =>
        context
            .Translations.AsNoTracking()
            .Where(translation => translation.GenreId != null)
            .Select(translation => new Translation
            {
                GenreId = translation.GenreId,
                Iso6391 = translation.Iso6391,
            })
            .ToListAsync();

    public static Task StoreTranslationsAsync(
        MediaContext context,
        IEnumerable<Translation> translations
    ) =>
        context
            .Translations.UpsertRange(translations.Where(genre => genre.Name != null))
            .On(stored => new { stored.GenreId, stored.Iso6391 })
            .WhenMatched(stored =>
                new()
                {
                    GenreId = stored.GenreId,
                    Name = stored.Name,
                    Iso6391 = stored.Iso6391,
                }
            )
            .RunAsync();
}
