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

using System.Collections.Concurrent;
using NoMercy.Database.Viewers;
using NoMercy.NmSystem.Domain;
using NoMercy.NmSystem.Information;
using NoMercy.NmSystem.SystemCalls;
using NoMercy.Pages.Media.Cards;
using NoMercy.Providers.TMDB.Client;
using NoMercy.Providers.TMDB.Models.Movies;
using NoMercy.Providers.TMDB.Models.Season;
using NoMercy.Providers.TMDB.Models.TV;
using Serilog.Events;

namespace NoMercy.Pages.Media.Info.Remote;

/// <summary>The titles the server does not hold, read from TMDB in the language and country of the viewer.</summary>
public sealed class RemoteTitles(
    IMovieMetadataProvider movieMetadata,
    ITvShowMetadataProvider showMetadata,
    IServerConfiguration config,
    Viewer viewer
)
{
    private const string DefaultLanguage = "en";

    // Every row of a page asks for the same title, so one request reads it once.
    private readonly ConcurrentDictionary<(string Kind, int Id), Task<RemoteTitle?>> _titles = [];

    private string Language => viewer.Language ?? DefaultLanguage;

    /// <summary>The title, or null when TMDB does not know it or it is an adult title this server does not show.</summary>
    public Task<RemoteTitle?> FindAsync(string kind, int id, CancellationToken ct) =>
        _titles.GetOrAdd((kind, id), _ =>
            kind switch
            {
                MediaTypes.MovieMediaType => MovieAsync(id, ct),
                MediaTypes.TvMediaType => ShowAsync(id, ct),
                _ => Task.FromResult<RemoteTitle?>(null),
            }
        );

    private async Task<RemoteTitle?> MovieAsync(int id, CancellationToken ct)
    {
        TmdbMovieAppends? movie = await TryReadAsync(
            MediaTypes.MovieMediaType,
            id,
            () => movieMetadata.GetMovieAsync(id, Language, ct),
            ct
        );

        return movie switch
        {
            null => null,
            { Adult: true } when !config.ShowAdultContent => null,
            _ => RemoteRows.From(RemoteSource.Of(movie, viewer.Country), viewer.Country),
        };
    }

    private async Task<RemoteTitle?> ShowAsync(int id, CancellationToken ct)
    {
        TmdbTvShowAppends? show = await TryReadAsync(
            MediaTypes.TvMediaType,
            id,
            () => showMetadata.GetTvShowAsync(id, Language, ct),
            ct
        );

        return show switch
        {
            null => null,
            { Adult: true } when !config.ShowAdultContent => null,
            _ => RemoteRows.From(RemoteSource.Of(show, viewer.Country), viewer.Country),
        };
    }

    /// <summary>The seasons of a show with their episodes, none of which can play. A season TMDB cannot give is left out.</summary>
    public async Task<ShowSeasons> SeasonsAsync(int showId, CancellationToken ct)
    {
        RemoteTitle? show = await FindAsync(MediaTypes.TvMediaType, showId, ct);
        TmdbSeasonDetails?[] answers = await Task.WhenAll(
            (show?.SeasonNumbers ?? []).Select(number =>
                TryReadAsync(
                    MediaTypes.TvMediaType,
                    showId,
                    () => showMetadata.GetSeasonAsync(showId, number, Language, ct),
                    ct
                )
            )
        );
        List<TmdbSeasonDetails> seasons = [.. answers.OfType<TmdbSeasonDetails>()];

        return new(
            [.. seasons.Select(RemoteSeason.RowOf)],
            [.. seasons.SelectMany(season => RemoteSeason.EpisodesOf(showId, season))],
            NextUp: null,
            IsHeld: false
        );
    }

    // A provider that is down is the same answer as a title that is not there, as the old endpoint gives.
    // The failure is logged: it is the only trace of why a title is missing.
    private static async Task<T?> TryReadAsync<T>(
        string kind,
        int id,
        Func<Task<T?>> read,
        CancellationToken ct
    )
        where T : class
    {
        try
        {
            return await read();
        }
        catch (Exception failure) when (!ct.IsCancellationRequested)
        {
            Logger.MovieDb($"TMDB {kind} {id} failed: {failure.Message}", LogEventLevel.Warning);
            return null;
        }
    }
}
