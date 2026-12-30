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

using NoMercy.Database;
using NoMercy.Database.Models.Libraries;
using NoMercy.Database.Models.Media;
using NoMercy.Database.Models.Movies;
using NoMercy.Database.Queries.Imports;
using NoMercy.Database.Queries.Movies;
using NoMercy.Providers.TMDB.Models.Collections;

namespace NoMercy.MediaProcessing.Collections;

public class CollectionRepository(MediaContext context) : ICollectionRepository
{
    public Task Store(Collection collection) => CollectionImportEdits.Store(context, collection);

    public async Task Remove(int id) => await TitleImportRemoval.RemoveCollectionAsync(context, id);

    public Task LinkToMovies(TmdbCollectionAppends collection) =>
        CollectionImportEdits.LinkToMovies(
            context,
            collection.Parts.Select(movie => new CollectionMovie
            {
                MovieId = movie.Id,
                CollectionId = collection.Id,
            })
        );

    public Task LinkToLibrary(Library library, Collection collection) =>
        CollectionImportEdits.LinkToLibrary(context, library, collection);

    public Task StoreAlternativeTitles(IEnumerable<AlternativeTitle> alternativeTitles)
    {
        return Task.CompletedTask;
    }

    public Task StoreTranslations(IEnumerable<Translation> translations) =>
        ImportedTranslationEdits.StoreCollectionAsync(context, translations);

    public Task StoreImages(IEnumerable<Image> images) =>
        ImportedTitleArtworkEdits.StoreCollectionImagesAsync(context, images);
}
