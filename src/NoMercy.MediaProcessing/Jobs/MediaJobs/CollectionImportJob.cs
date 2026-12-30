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

// ---------------------------------------------------------------------------------------------------------------------
// Imports
// ---------------------------------------------------------------------------------------------------------------------

using Microsoft.Extensions.Logging;
using NoMercy.Database;
using NoMercy.Database.Models.Libraries;
using NoMercy.Events;
using NoMercy.Events.Library;
using NoMercy.MediaProcessing.Collections;
using NoMercy.Providers.TMDB.Models.Collections;
using NoMercy.Storage;

namespace NoMercy.MediaProcessing.Jobs.MediaJobs;

// ---------------------------------------------------------------------------------------------------------------------
// Code
// ---------------------------------------------------------------------------------------------------------------------
[Serializable]
public class CollectionImportJob : AbstractMediaJob
{
    public CollectionImportJob() { }

    public CollectionImportJob(
        IStorageFactory storageFactory,
        IStorageDriver storageDriver,
        ILoggerFactory loggerFactory
    )
        : base(storageFactory, storageDriver, loggerFactory) { }

    public override string QueueName => "import";
    public override int Priority => 4;

    public override async Task Handle()
    {
        await using MediaContext context = new();
        CollectionJobFactory factory = new(StorageFactory, LoggerFactory, PluginMetadata);
        (CollectionManager collectionManager, Library collectionLibrary) =
            await factory.CreateForImportAsync(context, LibraryId);

        TmdbCollectionAppends? collectionAppends = await collectionManager.Add(
            Id,
            collectionLibrary
        );
        if (collectionAppends is null)
            return;

        await collectionManager.AddCollectionMovies(collectionAppends, collectionLibrary);

        if (EventBusProvider.IsConfigured)
            await PublishRefreshAsync();
    }

    private async Task PublishRefreshAsync()
    {
        await EventBusProvider.Current.PublishAsync(
            new LibraryRefreshedEvent { QueryKey = ["libraries", LibraryId.ToString()] }
        );

        await LibraryRefreshKeys.PublishListsAsync(EventBusProvider.Current);

        await EventBusProvider.Current.PublishAsync(
            new LibraryRefreshedEvent { QueryKey = ["collection"] }
        );

        await EventBusProvider.Current.PublishAsync(
            new LibraryRefreshedEvent { QueryKey = ["collection", Id.ToString()] }
        );
    }
}
