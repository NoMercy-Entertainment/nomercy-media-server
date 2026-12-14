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
using NoMercy.Pages.Dashboard.Actions;

namespace NoMercy.Api.DashboardWrites;

/// <summary>The library writes the dashboard runs, with the jobs the old library routes dispatch.</summary>
public sealed class LibraryWrites(
    ILibraryRepository libraryRepository,
    IJobDispatcher jobDispatcher
) : ILibraryWrites
{
    public Task<bool> Rescan(Ulid libraryId, CancellationToken ct) =>
        With(libraryId, library => FileRescans.ForLibrary(jobDispatcher, library));

    public Task<bool> Refresh(Ulid libraryId, CancellationToken ct) =>
        With(libraryId, library => jobDispatcher.DispatchJob<LibraryRescanJob>(library.Id));

    public Task<bool> ScanNew(Ulid libraryId, CancellationToken ct) =>
        With(libraryId, library => jobDispatcher.DispatchJob<LibraryScanJob>(library.Id));

    private async Task<bool> With(Ulid libraryId, Action<Library> dispatch)
    {
        Library? library = await libraryRepository.GetLibraryByIdAsync(libraryId);

        if (library is null)
            return false;

        dispatch(library);
        return true;
    }
}
