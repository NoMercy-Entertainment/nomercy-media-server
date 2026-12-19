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
using NoMercy.Database;
using NoMercy.Database.Models.Libraries;
using NoMercy.Database.Models.Media;
using NoMercy.MediaProcessing.Jobs;
using NoMercy.MediaProcessing.Jobs.MediaJobs;
using NoMercy.MediaProcessing.Shows;
using NoMercy.NmSystem.Domain;
using NoMercy.NmSystem.Extensions;
using NoMercy.Providers.TMDB.Client;
using NoMercy.Providers.TMDB.Models.TV;

namespace NoMercy.Data.Services;

/// <summary>Queues the import of a movie or a show into the first library that fits.</summary>
public sealed class TitleImports(
    IDbContextFactory<MediaContext> contextFactory,
    IMediaTypeClassifier mediaTypeClassifier
)
{
    public async Task AddMovieAsync(int id, CancellationToken ct = default)
    {
        await using MediaContext context = await contextFactory.CreateDbContextAsync(ct);
        Library? movieLibrary = await context
            .Libraries.Where(f => f.Type == MediaTypes.MovieMediaType)
            .FirstOrDefaultAsync(ct);

        if (movieLibrary == null)
            return;

        JobDispatcher jobDispatcher = new();
        jobDispatcher.DispatchJob<MovieImportJob>(id, movieLibrary.Id);
    }

    public async Task AddTvShowAsync(int id)
    {
        await using MediaContext context = await contextFactory.CreateDbContextAsync();
        TmdbTvClient tvClient = new(id);
        TmdbTvShowDetails? show = await tvClient.Details(true);
        if (show == null)
            return;

        string? mediaType = await mediaTypeClassifier.ClassifyAsync(
            show.Name,
            show.FirstAirDate.ParseYear(),
            show.OriginCountry
        );

        Library? tvLibrary = await FindTvLibraryAsync(context, mediaType);

        if (tvLibrary == null)
            return;

        JobDispatcher jobDispatcher = new();
        jobDispatcher.DispatchJob(
            new ShowImportJob
            {
                Id = id,
                LibraryId = tvLibrary.Id,
                AddedBy = LibraryLinkOrigin.Manual,
            }
        );
    }

    // A null mediaType means the classifier was inconclusive: skip the typed match
    // and fall through to the "tv" default, also used when no library has that type.
    private static async Task<Library?> FindTvLibraryAsync(MediaContext context, string? mediaType)
    {
        Library? typed = mediaType switch
        {
            null => null,
            _ => await context.Libraries.Where(f => f.Type == mediaType).FirstOrDefaultAsync(),
        };

        return typed ?? await context.Libraries.Where(f => f.Type == "tv").FirstOrDefaultAsync();
    }
}
