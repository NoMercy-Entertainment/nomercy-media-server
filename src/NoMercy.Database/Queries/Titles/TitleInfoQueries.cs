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
using NoMercy.Database.Models.Movies;
using NoMercy.Database.Models.People;
using NoMercy.Database.Models.TvShows;
using NoMercy.Database.Queries.Movies;
using NoMercy.Database.Queries.People;
using NoMercy.Database.Queries.TvShows;
using NoMercy.Database.Viewers;
using NoMercy.NmSystem.Domain;

namespace NoMercy.Database.Queries.Titles;

/// <summary>Which stored list of related titles to read.</summary>
public enum RelatedKind
{
    Recommendations,
    Similar,
}

/// <summary>One season of a show, as the season picker names it.</summary>
public sealed record SeasonRow(int SeasonNumber, string? Title);

/// <summary>The blocks of one movie or show page. The viewer's context holds only the titles the viewer can see.</summary>
public sealed class TitleInfoQueries(ViewerContexts contexts)
{
    // How many people a row holds, as today's info page.
    private const int CastLimit = 150;
    private const int CrewLimit = 50;

    private Guid UserId => contexts.Viewer.UserId;

    private string? Language => contexts.Viewer.Language;

    /// <summary>The title itself, or null when the viewer cannot see it.</summary>
    public async Task<TitleCardRow?> Title(string kind, int id, CancellationToken ct) =>
        (await Read(ct, context => CardsOf(context, kind, [id], Language, ct))).FirstOrDefault();

    /// <summary>Whether the title is on the watch list of the viewer.</summary>
    public async Task<bool> OnWatchList(string kind, int id, CancellationToken ct)
    {
        await using MediaContext context = await contexts.Open(ct);

        return await OnWatchListOf(context, UserId, kind, id, ct);
    }

    /// <summary>The info hero on one context; null when the viewer cannot see the title or it does not exist.</summary>
    public async Task<InfoHeroRow?> Hero(string kind, int id, CancellationToken ct)
    {
        await using MediaContext context = await contexts.Open(ct);
        HeroCore? core = await HeroCoreRead.Read(context, contexts.Viewer, kind, id, ct);

        return core switch
        {
            null => null,
            _ => await HeroOf(context, core, kind, id, ct),
        };
    }

    private async Task<InfoHeroRow> HeroOf(
        MediaContext context,
        HeroCore core,
        string kind,
        int id,
        CancellationToken ct
    )
    {
        bool isShow = kind == MediaTypes.TvMediaType;
        TitleHeadFacts facts = await TitleHeadQueries.WithLists(
            context,
            core.Facts,
            isShow,
            id,
            ct
        );

        return new InfoHeroRow(
            core.Title,
            OfCountry(facts, contexts.Viewer.Country),
            core.OnWatchList,
            core.Watched,
            await CanPlay(context, kind, id, ct),
            await ListsOf(context, UserId, ct),
            await NextUpOf(context, kind, id, ct),
            await TitleHeadLists.UntaggedBackdrop(context, isShow, id, ct)
        );
    }

    /// <summary>What the main button plays for the viewer; null when nothing is left to watch.</summary>
    public async Task<ContinueTarget?> NextUp(string kind, int id, CancellationToken ct)
    {
        await using MediaContext context = await contexts.Open(ct);

        return await NextUpOf(context, kind, id, ct);
    }

    // The same continue-watching rule as the info response: what the main button plays for the viewer.
    private Task<ContinueTarget?> NextUpOf(
        MediaContext context,
        string kind,
        int id,
        CancellationToken ct
    ) =>
        kind switch
        {
            MediaTypes.TvMediaType => ShowNextUp(context, id, ct),
            _ => MovieNextUp(context, id, ct),
        };

    private async Task<ContinueTarget?> ShowNextUp(
        MediaContext context,
        int id,
        CancellationToken ct
    )
    {
        Guid userId = UserId;

        List<Episode> episodes = await context
            .Episodes.Where(episode => episode.TvId == id && episode.SeasonNumber > 0)
            .Include(episode =>
                episode.Translations.Where(translation => translation.Iso6391 == Language)
            )
            .Include(episode => episode.VideoFiles)
                .ThenInclude(file => file.UserData.Where(data => data.UserId == userId))
            .AsNoTracking()
            .ToListAsync(ct);

        return ContinueTarget.ForShow(id, episodes);
    }

    private async Task<ContinueTarget?> MovieNextUp(
        MediaContext context,
        int id,
        CancellationToken ct
    )
    {
        Guid userId = UserId;

        Movie? movie = await context
            .Movies.Where(row => row.Id == id)
            .Include(row => row.VideoFiles)
                .ThenInclude(file => file.UserData.Where(data => data.UserId == userId))
            .AsNoTracking()
            .FirstOrDefaultAsync(ct);

        return movie switch
        {
            null => null,
            _ => ContinueTarget.ForMovie(movie),
        };
    }

    private static Task<bool> CanPlay(
        MediaContext context,
        string kind,
        int id,
        CancellationToken ct
    ) =>
        kind switch
        {
            MediaTypes.TvMediaType => context.Tvs.Playable().AnyAsync(tv => tv.Id == id, ct),
            _ => context.Movies.Playable().AnyAsync(movie => movie.Id == id, ct),
        };

    // The hero names each service of the viewer's country once, however many offers it has.
    private static TitleHeadFacts OfCountry(TitleHeadFacts facts, string country) =>
        facts with
        {
            Providers =
            [
                .. facts
                    .Providers.Where(provider => provider.CountryCode == country)
                    .DistinctBy(provider => provider.ProviderId),
            ],
        };

    private static Task<List<HeroList>> ListsOf(
        MediaContext context,
        Guid userId,
        CancellationToken ct
    ) =>
        context
            .UserPlaylists.Where(list => list.UserId == userId)
            .OrderBy(list => list.Name)
            .ThenBy(list => list.Id)
            .Select(list => new HeroList(list.Id, list.Name))
            .AsNoTracking()
            .ToListAsync(ct);

    /// <summary>The images of one type that read in English or in no language, best vote first.</summary>
    public Task<List<TitlePicture>> Images(
        string kind,
        int id,
        string type,
        CancellationToken ct
    ) =>
        Read(ct, context =>
            TitleHeadLists
                .Ranked(context, kind == MediaTypes.TvMediaType, id, type)
                .Where(image => image.Iso6391 == "en" || image.Iso6391 == null)
                .Select(image => new TitlePicture(image.FilePath, image._colorPalette))
                .AsNoTracking()
                .ToListAsync(ct)
        );

    private static Task<bool> OnWatchListOf(
        MediaContext context,
        Guid userId,
        string kind,
        int id,
        CancellationToken ct
    ) =>
        context.WatchListItems.AnyAsync(
            item =>
                item.UserId == userId
                && (kind == MediaTypes.TvMediaType ? item.TvId == id : item.MovieId == id),
            ct
        );

    /// <summary>The people who act in the title, by the order of their role, each once.</summary>
    public Task<List<PersonRow>> Cast(string kind, int id, CancellationToken ct) =>
        Read(ct, context =>
            context
                .Casts.Where(cast =>
                    kind == MediaTypes.TvMediaType ? cast.TvId == id : cast.MovieId == id
                )
                .ByRole()
                .EachOnce(CastLimit, ct)
        );

    /// <summary>The people who made the title, by the order of their job, each once.</summary>
    public Task<List<PersonRow>> Crew(string kind, int id, CancellationToken ct) =>
        Read(ct, context => CrewOf(context, kind, id).ByJob().EachOnce(CrewLimit, ct));

    /// <summary>The first writer, then the first director; one card when that is the same person.</summary>
    public Task<List<PersonRow>> WriterAndDirector(string kind, int id, CancellationToken ct) =>
        Read<PersonRow>(ct, async context =>
        {
            List<PersonRow> writers = await FirstWith(
                context,
                kind,
                id,
                TitleHeadLists.WriterTask,
                ct
            );
            List<PersonRow> directors = await FirstWith(
                context,
                kind,
                id,
                TitleHeadLists.DirectorTask,
                ct
            );

            return [.. writers.Concat(directors).DistinctBy(person => person.Id)];
        });

    private static Task<List<PersonRow>> FirstWith(
        MediaContext context,
        string kind,
        int id,
        string task,
        CancellationToken ct
    ) =>
        CrewOf(context, kind, id)
            .Where(crew => crew.Job.Task == task)
            .ByJob()
            .Take(1)
            .EachOnce(1, ct);

    private static IQueryable<Crew> CrewOf(MediaContext context, string kind, int id) =>
        context.Crews.Where(crew =>
            kind == MediaTypes.TvMediaType ? crew.TvId == id : crew.MovieId == id
        );

    /// <summary>The seasons of a show, in order. A movie has none.</summary>
    public Task<List<SeasonRow>> Seasons(string kind, int id, CancellationToken ct) =>
        Read(ct, context =>
            context
                .Seasons.Where(season => kind == MediaTypes.TvMediaType && season.TvId == id)
                .OrderBy(season => season.SeasonNumber)
                .Select(season => new SeasonRow(season.SeasonNumber, season.Title))
                .AsNoTracking()
                .ToListAsync(ct)
        );

    /// <summary>The related titles the user owns and can play, in the stored order. Adult movies stay out.</summary>
    public Task<List<TitleCardRow>> Related(
        RelatedKind related,
        string kind,
        int id,
        CancellationToken ct
    ) => Read<TitleCardRow>(ct, async context =>
        {
            List<int> stored = await StoredIds(context, related, kind, id, ct);
            List<int> owned = await Owned(context, kind, stored, ct);
            List<TitleCardRow> cards = await CardsOf(context, kind, owned, Language, ct);

            return
            [
                .. stored
                    .Select(one => cards.FirstOrDefault(card => card.Id == one))
                    .OfType<TitleCardRow>(),
            ];
        });

    private async Task<List<T>> Read<T>(
        CancellationToken ct,
        Func<MediaContext, Task<List<T>>> read
    )
    {
        await using MediaContext context = await contexts.Open(ct);

        return await read(context);
    }

    private static Task<List<int>> StoredIds(
        MediaContext context,
        RelatedKind related,
        string kind,
        int id,
        CancellationToken ct
    )
    {
        IQueryable<StoredRelation> rows = related switch
        {
            RelatedKind.Recommendations => context.Recommendations.Select(row => new StoredRelation
            {
                Id = row.Id,
                MediaId = row.MediaId,
                TvFromId = row.TvFromId,
                MovieFromId = row.MovieFromId,
            }),
            _ => context.Similar.Select(row => new StoredRelation
            {
                Id = row.Id,
                MediaId = row.MediaId,
                TvFromId = row.TvFromId,
                MovieFromId = row.MovieFromId,
            }),
        };

        return rows.Where(row =>
                kind == MediaTypes.TvMediaType ? row.TvFromId == id : row.MovieFromId == id
            )
            .OrderBy(row => row.Id)
            .Select(row => row.MediaId)
            .ToListAsync(ct);
    }

    // A member-initialized projection, because EF cannot compare a member of a constructor call.
    private sealed class StoredRelation
    {
        public int Id { get; init; }
        public int MediaId { get; init; }
        public int? TvFromId { get; init; }
        public int? MovieFromId { get; init; }
    }

    private static Task<List<int>> Owned(
        MediaContext context,
        string kind,
        List<int> ids,
        CancellationToken ct
    ) =>
        kind switch
        {
            MediaTypes.TvMediaType => context
                .Tvs.Playable()
                .Where(tv => ids.Contains(tv.Id))
                .Select(tv => tv.Id)
                .ToListAsync(ct),
            _ => context
                .Movies.Playable()
                .Where(movie => ids.Contains(movie.Id) && !movie.Adult)
                .Select(movie => movie.Id)
                .ToListAsync(ct),
        };

    private static Task<List<TitleCardRow>> CardsOf(
        MediaContext context,
        string kind,
        List<int> ids,
        string? language,
        CancellationToken ct
    ) =>
        kind switch
        {
            MediaTypes.TvMediaType => TitleLists.CardsOf(context, [], ids, language, ct),
            _ => TitleLists.CardsOf(context, ids, [], language, ct),
        };
}
