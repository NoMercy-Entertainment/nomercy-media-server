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
using NoMercy.Database.Models.Media;
using NoMercy.Database.Models.People;
using NoMercy.Database.Queries.Overview;
using NoMercy.Database.Queries.People;
using NoMercy.Database.Viewers;

namespace NoMercy.Database.Queries.Titles;

/// <summary>
/// The blocks of the page of a collection or a special. Every read is empty for a set the viewer cannot see:
/// today's routes send its people to anyone who asks.
/// </summary>
public abstract class TitleSetQueries(ViewerContexts contexts)
{
    private const string English = "en";

    /// <summary>How many posters, and how many backdrops, each title of the set gives.</summary>
    protected abstract int PicturesPerTitle { get; }

    /// <summary>How many of the cast, and how many of the crew, each title of the set gives; null is all of them.</summary>
    protected virtual int? PeoplePerTitle => null;

    /// <summary>Whether today's page shows the average length of a title, not the total.</summary>
    protected virtual bool AveragesLength => false;

    /// <summary>Whether today's page lists the keywords of the titles.</summary>
    protected virtual bool ListsKeywords => false;

    protected Viewer Viewer => contexts.Viewer;

    /// <summary>The set with this id; null when the text is no id of its kind.</summary>
    protected abstract TitleSet? SetOf(MediaContext context, string id);

    /// <summary>The hero of the page, or null when the viewer cannot see the set.</summary>
    public async Task<TitleSetHead?> Head(string id, CancellationToken ct)
    {
        await using MediaContext context = await contexts.Open(ct);

        return SetOf(context, id) switch
        {
            null => null,
            { } set => await HeadOf(context, set, ct),
        };
    }

    /// <summary>The people who act in the titles, by the order of their role, each once.</summary>
    public Task<List<PersonRow>> Cast(string id, CancellationToken ct) =>
        Read(
            id,
            (context, set) =>
            {
                IQueryable<Cast> casts = context.Casts.Where(cast =>
                    set.MovieIds.Contains(cast.MovieId) || set.ShowIds.Contains(cast.TvId)
                );

                return PeoplePerTitle switch
                {
                    null => casts.ByRole().EachOnce(PersonRows.NoLimit, ct),
                    { } count => casts.FirstOfEachTitle(count, ct),
                };
            },
            ct
        );

    /// <summary>The people who made the titles, by the order of their job, each once.</summary>
    public Task<List<PersonRow>> Crew(string id, CancellationToken ct) =>
        Read(
            id,
            (context, set) =>
            {
                IQueryable<Crew> crews = context.Crews.Where(crew =>
                    set.MovieIds.Contains(crew.MovieId) || set.ShowIds.Contains(crew.TvId)
                );

                return PeoplePerTitle switch
                {
                    null => crews.ByJob().EachOnce(PersonRows.NoLimit, ct),
                    { } count => crews.FirstOfEachTitle(count, ct),
                };
            },
            ct
        );

    /// <summary>The pictures of one type that read in English or in no language, best vote first.</summary>
    public Task<List<TitlePicture>> Images(string id, string type, CancellationToken ct) =>
        Read(id, (context, set) => ImagesOf(context, set, type, ct), ct);

    private async Task<List<T>> Read<T>(
        string id,
        Func<MediaContext, TitleSet, Task<List<T>>> read,
        CancellationToken ct
    )
    {
        await using MediaContext context = await contexts.Open(ct);

        return SetOf(context, id) switch
        {
            null => [],
            { } set => await read(context, set),
        };
    }

    private async Task<TitleSetHead?> HeadOf(
        MediaContext context,
        TitleSet set,
        CancellationToken ct
    )
    {
        OverviewCardRow? card = await set
            .Card.AsNoTracking()
            .AsSingleQuery()
            .FirstOrDefaultAsync(ct);
        if (card is null)
            return null;

        return new(
            card,
            await TitleSetFactsRead.Read(
                context,
                set,
                new RatingRules(Viewer.Country),
                AveragesLength,
                ListsKeywords,
                ct
            ),
            await set.Likes.ContainsAsync(Viewer.UserId, ct),
            await set.Watchers.ContainsAsync(Viewer.UserId, ct)
        );
    }

    private async Task<List<TitlePicture>> ImagesOf(
        MediaContext context,
        TitleSet set,
        string type,
        CancellationToken ct
    )
    {
        IQueryable<Image> ranked = context
            .Images.Where(image => image.Type == type)
            .Where(image => image.Iso6391 == English || image.Iso6391 == null)
            .OrderByDescending(image => image.VoteAverage)
            .ThenBy(image => image.Id);
        IQueryable<Image> ofMovies = set.Movies.SelectMany(movie =>
            ranked.Where(image => image.MovieId == movie.Id).Take(PicturesPerTitle)
        );
        IQueryable<Image> ofShows = set.Shows.SelectMany(show =>
            ranked.Where(image => image.TvId == show.Id).Take(PicturesPerTitle)
        );
        List<Image> images =
        [
            .. await ofMovies.AsNoTracking().ToListAsync(ct),
            .. await ofShows.AsNoTracking().ToListAsync(ct),
        ];

        return
        [
            .. images
                .OrderByDescending(image => image.VoteAverage)
                .ThenBy(image => image.Id)
                .Select(image => new TitlePicture(image.FilePath, image._colorPalette)),
        ];
    }
}
