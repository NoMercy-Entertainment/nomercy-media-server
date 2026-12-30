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
using NoMercy.Database.Models.TvShows;

namespace NoMercy.Database.Queries.TvShows;

public static class TvImportMetadataEdits
{
    public static Task StoreAlternativeTitles(
        MediaContext context,
        IEnumerable<AlternativeTitle> alternativeTitles
    )
    {
        return context
            .AlternativeTitles.UpsertRange(alternativeTitles.ToArray())
            .On(a => new { a.Title, a.TvId })
            .WhenMatched(
                (stored, incoming) =>
                    new()
                    {
                        Title = incoming.Title,
                        Iso31661 = incoming.Iso31661,
                        TvId = incoming.TvId,
                    }
            )
            .RunAsync();
    }

    public static Task StoreContentRatings(
        MediaContext context,
        IEnumerable<CertificationTv> certifications
    )
    {
        return context
            .CertificationTv.UpsertRange(certifications.ToArray())
            .On(v => new { v.CertificationId, v.TvId })
            .WhenMatched(
                (stored, incoming) =>
                    new() { CertificationId = incoming.CertificationId, TvId = incoming.TvId }
            )
            .RunAsync();
    }

    public static Task LinkKeywordsToTv(MediaContext context, IEnumerable<KeywordTv> keywordTvs)
    {
        return context
            .KeywordTv.UpsertRange(keywordTvs.ToArray())
            .On(v => new { v.KeywordId, v.TvId })
            .WhenMatched(
                (stored, incoming) => new() { KeywordId = incoming.KeywordId, TvId = incoming.TvId }
            )
            .RunAsync();
    }

    public static Task StoreGenres(MediaContext context, IEnumerable<GenreTv> genreTvs)
    {
        return context
            .GenreTv.UpsertRange(genreTvs.ToArray())
            .On(v => new { v.GenreId, v.TvId })
            .WhenMatched(
                (stored, incoming) => new() { GenreId = incoming.GenreId, TvId = incoming.TvId }
            )
            .RunAsync();
    }
}
