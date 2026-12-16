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

using NoMercy.Database.Viewers;

namespace NoMercy.Database.Queries.Titles;

/// <summary>Title search: the playable movies and shows of the libraries the user may see.</summary>
public sealed class TitleSearchQueries(ViewerContexts contexts)
{
    /// <summary>The titles whose name holds the query, in title order. An empty query finds nothing.</summary>
    public Task<List<TitleCardRow>> Titles(
        Guid userId,
        string query,
        string? language,
        CancellationToken ct
    ) =>
        SearchRun.Of(
            contexts,
            query,
            (context, needle) =>
                TitleLists.PlayableByTitle(
                    context
                        .Movies.VisibleTo(userId)
                        .Where(movie => movie.Title.ToLower().Contains(needle)),
                    context.Tvs.VisibleTo(userId).Where(tv => tv.Title.ToLower().Contains(needle)),
                    language,
                    ct
                ),
            ct
        );
}
