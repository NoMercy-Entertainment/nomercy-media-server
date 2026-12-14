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

using NoMercy.Data.Repositories;
using NoMercy.Database.Models.Libraries;
using NoMercy.MediaProcessing.Jobs;
using NoMercy.MediaProcessing.Jobs.MediaJobs;
using NoMercy.NmSystem.Domain;
using NoMercy.Pages.Dashboard.Actions;

namespace NoMercy.Api.DashboardWrites;

/// <summary>Queues the import of a recommended title, as the old movie and show add routes do.</summary>
public sealed class RecommendationAdds(ILibraryRepository libraries, IJobDispatcher jobs) : IRecommendationAdds
{
    public const string LibraryMissing = "Library not found";
    public const string NoLibraryOfKind = "No library found for this kind of title";
    public const string BadType = "Type must be 'movie', 'tv', or 'anime'";

    public async Task<WriteResult<string>> Add(string type, int id, Ulid? libraryId, CancellationToken ct)
    {
        if (type is not (MediaTypes.MovieMediaType or MediaTypes.TvMediaType or "anime"))
            return WriteResult<string>.Refused(WriteStatus.BadRequest, BadType);

        Library? library = await Resolve(type, libraryId, ct);
        if (library is null)
            return WriteResult<string>.Refused(
                libraryId is null ? WriteStatus.Unprocessable : WriteStatus.NotFound,
                libraryId is null ? NoLibraryOfKind : LibraryMissing
            );

        Queue(type, id, library.Id);
        return WriteResult<string>.Done(library.Title, $"Adding {library.Title} in the background");
    }

    private Task<Library?> Resolve(string type, Ulid? libraryId, CancellationToken ct) =>
        libraryId is { } chosen
            ? libraries.GetLibraryByIdLiteAsync(chosen, ct)
            : libraries.GetLibraryByTypeAsync(type, type == MediaTypes.MovieMediaType ? null : MediaTypes.TvMediaType, ct);

    private void Queue(string type, int id, Ulid libraryId)
    {
        if (type == MediaTypes.MovieMediaType)
            jobs.DispatchJob<MovieImportJob>(id, libraryId);
        else
            jobs.DispatchJob(new ShowImportJob { Id = id, LibraryId = libraryId, AddedBy = LibraryLinkOrigin.Manual });
    }
}
