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
using NoMercy.Database.Viewers;
using NoMercy.NmSystem.Domain;
using NoMercy.NmSystem.Extensions;

namespace NoMercy.Database.Queries.Titles;

/// <summary>The facts of a movie or show head. Null for a title the user cannot see.</summary>
public sealed class TitleHeadQueries(ViewerContexts contexts)
{
    public async Task<TitleHeadFacts?> Facts(string kind, int id, CancellationToken ct)
    {
        await using MediaContext context = await contexts.Open(ct);

        return await FactsOn(context, contexts.Viewer, kind, id, ct);
    }

    /// <summary>The same facts on a context the caller already holds, so one page read shares it.</summary>
    internal static async Task<TitleHeadFacts?> FactsOn(
        MediaContext context,
        Viewer viewer,
        string kind,
        int id,
        CancellationToken ct
    )
    {
        bool isShow = kind == MediaTypes.TvMediaType;

        TitleHeadFacts? own = isShow switch
        {
            true => await ShowScalars(context, viewer, id, ct),
            false => await MovieScalars(context, viewer, id, ct),
        };

        return own switch
        {
            null => null,
            _ => await WithLists(context, own, isShow, id, ct),
        };
    }

    /// <summary>The facts with their lists filled in. The scalars, with the rating, come from the caller.</summary>
    internal static async Task<TitleHeadFacts> WithLists(
        MediaContext context,
        TitleHeadFacts own,
        bool isShow,
        int id,
        CancellationToken ct
    ) =>
        own with
        {
            Genres = await TitleHeadLists.Listed(TitleHeadLists.Genres(context, isShow, id), ct),
            Keywords = await TitleHeadLists.Listed(
                TitleHeadLists.Keywords(context, isShow, id),
                ct
            ),
            Companies = await TitleHeadLists.Listed(
                TitleHeadLists.Companies(context, isShow, id),
                ct
            ),
            Networks = isShow switch
            {
                true => await TitleHeadLists.Listed(TitleHeadLists.Networks(context, id), ct),
                false => [],
            },
            Creators = isShow switch
            {
                true => await TitleHeadLists.Listed(TitleHeadLists.Creators(context, id), ct),
                false => [],
            },
            Writers = await TitleHeadLists.CrewOf(
                context,
                isShow,
                id,
                TitleHeadLists.WriterTask,
                ct
            ),
            Directors = await TitleHeadLists.CrewOf(
                context,
                isShow,
                id,
                TitleHeadLists.DirectorTask,
                ct
            ),
            Videos = await TitleHeadLists.Videos(context, isShow, id, ct),
            Backdrops = await TitleHeadLists.Backdrops(context, isShow, id, ct),
            Providers = await TitleHeadLists.Providers(context, isShow, id, ct),
        };

    private static async Task<TitleHeadFacts?> MovieScalars(
        MediaContext context,
        Viewer viewer,
        int id,
        CancellationToken ct
    )
    {
        MovieScalar? movie = await HeroShapes
            .MovieScalars(context, viewer.UserId, id, viewer.Country)
            .AsNoTracking()
            .FirstOrDefaultAsync(ct);

        return movie?.ToFacts();
    }

    private static async Task<TitleHeadFacts?> ShowScalars(
        MediaContext context,
        Viewer viewer,
        int id,
        CancellationToken ct
    )
    {
        ShowScalar? show = await HeroShapes
            .ShowScalars(context, viewer.UserId, id, viewer.Country)
            .AsNoTracking()
            .FirstOrDefaultAsync(ct);

        return show?.ToFacts();
    }
}
