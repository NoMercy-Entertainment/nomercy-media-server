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
using NoMercy.Database.Models.Common;
using NoMercy.Database.Models.Movies;

namespace NoMercy.Database.Queries.Movies;

public static class MovieImportMetadataEdits
{
    public static Task StoreAlternativeTitles(
        MediaContext context,
        IEnumerable<AlternativeTitle> alternativeTitles
    )
    {
        return context
            .AlternativeTitles.UpsertRange(alternativeTitles)
            .On(a => new { a.Title, a.MovieId })
            .WhenMatched(
                (stored, incoming) =>
                    new()
                    {
                        Title = incoming.Title,
                        Iso31661 = incoming.Iso31661,
                        MovieId = incoming.MovieId,
                    }
            )
            .RunAsync();
    }

    public static Task StoreContentRatings(
        MediaContext context,
        IEnumerable<CertificationMovie> certifications
    )
    {
        return context
            .CertificationMovie.UpsertRange(certifications)
            .On(v => new { v.CertificationId, v.MovieId })
            .WhenMatched(
                (stored, incoming) =>
                    new() { CertificationId = incoming.CertificationId, MovieId = incoming.MovieId }
            )
            .RunAsync();
    }

    public static Task LinkKeywordsToMovie(
        MediaContext context,
        IEnumerable<KeywordMovie> keywordMovies
    )
    {
        return context
            .KeywordMovie.UpsertRange(keywordMovies)
            .On(v => new { v.KeywordId, v.MovieId })
            .WhenMatched(
                (stored, incoming) =>
                    new() { KeywordId = incoming.KeywordId, MovieId = incoming.MovieId }
            )
            .RunAsync();
    }

    public static Task StoreGenres(MediaContext context, IEnumerable<GenreMovie> genreMovies)
    {
        return context
            .GenreMovie.UpsertRange(genreMovies)
            .On(v => new { v.GenreId, v.MovieId })
            .WhenMatched(
                (stored, incoming) =>
                    new() { GenreId = incoming.GenreId, MovieId = incoming.MovieId }
            )
            .RunAsync();
    }

    public static Task StoreCompanyMovies(MediaContext context, List<CompanyMovie> companyMovies)
    {
        return context
            .CompanyMovie.UpsertRange(companyMovies)
            .On(v => new { v.CompanyId, v.MovieId })
            .WhenMatched(
                (stored, incoming) =>
                    new() { CompanyId = incoming.CompanyId, MovieId = incoming.MovieId }
            )
            .RunAsync();
    }
}
