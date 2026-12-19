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

using NoMercy.Database.Queries.People;
using NoMercy.Database.Queries.Titles;
using NoMercy.Database.Queries.TvShows;
using NoMercy.NmSystem.Domain;
using NoMercy.NmSystem.Information;
using NoMercy.Providers.TMDB.Client;
using NoMercy.Providers.TMDB.Models.Movies;

namespace NoMercy.Pages.Media.Info;

/// <summary>
/// Page data for the viewer of the request; empty or null for a title the viewer cannot see.
/// </summary>
public sealed class InfoPageProvider(
    TitleInfoQueries infoQueries,
    TitleQueries titleQueries,
    TitleHeadQueries headQueries,
    SeasonEpisodeQueries episodeQueries,
    IMovieMetadataProvider movieMetadata,
    IServerConfiguration config
)
{
    public Task<TitleCardRow?> Title(string kind, int id, CancellationToken ct) =>
        infoQueries.Title(kind, id, ct);

    /// <summary>The hero of a title; a movie not held here comes from TMDB, adult only if allowed.</summary>
    public async Task<InfoHeroRow?> Hero(string kind, int id, string language, CancellationToken ct)
    {
        InfoHeroRow? held = await infoQueries.Hero(kind, id, ct);

        return (held, kind) switch
        {
            ({ } row, _) => row,
            (null, MediaTypes.MovieMediaType) => await RemoteMovie(id, language, ct),
            _ => null,
        };
    }

    private async Task<InfoHeroRow?> RemoteMovie(int id, string language, CancellationToken ct)
    {
        TmdbMovieAppends? movie = await TryRemote(id, language, ct);

        return movie switch
        {
            null => null,
            { Adult: true } when !config.ShowAdultContent => null,
            _ => RemoteHero(movie),
        };
    }

    // A provider that is down is the same answer as a title that is not there, as the old endpoint gives.
    private async Task<TmdbMovieAppends?> TryRemote(int id, string language, CancellationToken ct)
    {
        try
        {
            return await movieMetadata.GetMovieAsync(id, language, ct);
        }
        catch (Exception) when (!ct.IsCancellationRequested)
        {
            return null;
        }
    }

    // Nothing of the viewer's own is known for a title the server does not hold, and it cannot play.
    private static InfoHeroRow RemoteHero(TmdbMovieAppends movie) =>
        new(
            new TitleCardRow
            {
                Kind = MediaTypes.MovieMediaType,
                Id = movie.Id,
                Title = movie.Title,
                TitleSort = movie.Title.ToLowerInvariant(),
                Overview = movie.Overview,
                Poster = movie.PosterPath,
                Backdrop = movie.BackdropPath,
                HaveItems = 0,
                NumberOfItems = 1,
            },
            new TitleHeadFacts
            {
                Year = movie.ReleaseDate?.Year ?? 0,
                DurationSeconds = movie.Runtime * 60,
                VoteAverage = movie.VoteAverage,
                ImdbId = movie.ImdbId,
                Genres = movie
                    .Genres.Where(genre => genre.Name is not null)
                    .Select(genre => new HeadTag(genre.Id, genre.Name!, null))
                    .ToList(),
            },
            OnWatchList: false,
            Available: false,
            Lists: [],
            NextUp: null,
            Backdrop: null
        );

    public Task<TitleHeadFacts?> Facts(string kind, int id, CancellationToken ct) =>
        headQueries.Facts(kind, id, ct);

    public Task<bool> IsLiked(string kind, int id, CancellationToken ct) =>
        titleQueries.IsLiked(kind, id, ct);

    public Task<bool> OnWatchList(string kind, int id, CancellationToken ct) =>
        infoQueries.OnWatchList(kind, id, ct);

    public Task<List<PersonRow>> Cast(string kind, int id, CancellationToken ct) =>
        infoQueries.Cast(kind, id, ct);

    public Task<List<PersonRow>> Crew(string kind, int id, CancellationToken ct) =>
        infoQueries.Crew(kind, id, ct);

    public Task<List<string>> Images(string kind, int id, string type, CancellationToken ct) =>
        infoQueries.Images(kind, id, type, ct);

    public Task<List<SeasonRow>> Seasons(string kind, int id, CancellationToken ct) =>
        infoQueries.Seasons(kind, id, ct);

    public Task<List<TitleCardRow>> Related(
        RelatedKind related,
        string kind,
        int id,
        CancellationToken ct
    ) => infoQueries.Related(related, kind, id, ct);

    public Task<List<EpisodeRow>> Episodes(int showId, CancellationToken ct) =>
        episodeQueries.Episodes(showId, null, ct);
}
