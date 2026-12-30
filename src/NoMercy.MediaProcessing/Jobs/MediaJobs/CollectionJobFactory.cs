// -----------------------------------------------------------------------------
//  Copyright (c) 2024-present NoMercy Entertainment. All rights reserved.
//
//  This file is part of NoMercy MediaServer, source-available software (NOT open
//  source). Personal use and contributions are welcome; distribution, resale,
//  relicensing, and commercial exploitation are prohibited without explicit
//  written consent. See LICENSE for full terms. Distributed WITHOUT ANY WARRANTY.
//  SPDX-License-Identifier: LicenseRef-NoMercy-Proprietary
// -----------------------------------------------------------------------------

using Microsoft.Extensions.Logging;
using NoMercy.Database;
using NoMercy.Database.Models.Libraries;
using NoMercy.Database.Queries.Libraries;
using NoMercy.MediaProcessing.Collections;
using NoMercy.MediaProcessing.Movies;
using NoMercy.MediaProcessing.Shows;
using NoMercy.PluginSdk.Hooks;
using NoMercy.Providers.AniList;
using NoMercy.Providers.Jikan;
using NoMercy.Storage;

namespace NoMercy.MediaProcessing.Jobs.MediaJobs;

internal sealed class CollectionJobFactory(
    IStorageFactory storage,
    ILoggerFactory logging,
    IPluginMetadataResolver metadata
)
{
    internal async Task<(CollectionManager Manager, Library Library)> CreateForImportAsync(
        MediaContext context,
        Ulid libraryId
    )
    {
        CollectionManager manager = Create(context);
        Library library = await LibraryScanQueries.RequireTrackedWithFoldersAsync(
            context,
            libraryId
        );
        return (manager, library);
    }

    internal CollectionManager Create(MediaContext context)
    {
        JobDispatcher dispatcher = new();
        MovieRepository movies = new(context);
        AnimeEnrichmentService enrichment = CreateEnrichment(context, movies);
        MovieManager manager = new(
            movieRepository: movies,
            jobDispatcher: dispatcher,
            storageFactory: storage,
            logger: logging.CreateLogger<MovieManager>(),
            animeEnrichmentService: enrichment,
            pluginMetadata: metadata
        );
        return new(
            collectionRepository: new CollectionRepository(context),
            movieManager: manager,
            jobDispatcher: dispatcher,
            logger: logging.CreateLogger<CollectionManager>()
        );
    }

    private static AnimeEnrichmentService CreateEnrichment(
        MediaContext context,
        MovieRepository movies
    ) =>
        new(
            mediaTypeClassifier: new MediaTypeClassifier(
                new AniListMetadataProvider(),
                new JikanMetadataProvider()
            ),
            aniListMetadataProvider: new AniListMetadataProvider(),
            jikanMetadataProvider: new JikanMetadataProvider(),
            showRepository: new ShowRepository(context),
            movieRepository: movies
        );
}
