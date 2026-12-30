// -----------------------------------------------------------------------------
//  Copyright (c) 2024-present NoMercy Entertainment. All rights reserved.
//
//  This file is part of NoMercy MediaServer, source-available software (NOT open
//  source). Personal use and contributions are welcome; distribution, resale,
//  relicensing, and commercial exploitation are prohibited without explicit
//  written consent. See LICENSE for full terms. Distributed WITHOUT ANY WARRANTY.
//  SPDX-License-Identifier: LicenseRef-NoMercy-Proprietary
// -----------------------------------------------------------------------------

using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using NoMercy.Database;
using NoMercy.Database.Models.Libraries;
using NoMercy.Database.Queries.Libraries;

namespace NoMercy.Tests.Database.Queries.Libraries;

public sealed class ImportFailureEditsTests
{
    private const string JobType = "ExampleMovieImportJob";
    private const string SourcePath = "/example/film.mkv";
    private const string OriginalError = "First attempt failed";
    private const string RetryError = "Retry failed";

    [Fact]
    public async Task Repeated_failure_updates_the_open_row_and_keeps_resolved_history()
    {
        ImportFailure resolved = Failure(OriginalError);
        resolved.Resolved = true;
        ImportFailure open = Failure(OriginalError);
        using InMemoryMedia media = new(resolved, open);
        await using MediaContext writer = media.CreateDbContext();

        Ulid libraryId = Ulid.NewUlid();
        await ImportFailureEdits.RecordAsync(
            context: writer,
            key: (JobType, SourcePath),
            details: (libraryId, RetryError)
        );

        await using MediaContext reader = media.CreateDbContext();
        List<ImportFailure> rows = await reader.ImportFailures.AsNoTracking().ToListAsync();
        ImportFailure updated = rows.Should().ContainSingle(row => !row.Resolved).Which;
        updated.Id.Should().Be(open.Id);
        updated.RetryCount.Should().Be(1);
        updated.ErrorMessage.Should().Be(RetryError);
        updated.LibraryId.Should().Be(libraryId);
        rows.Should()
            .ContainSingle(row => row.Resolved)
            .Which.ErrorMessage.Should()
            .Be(OriginalError);
    }

    private static ImportFailure Failure(string error) =>
        new()
        {
            JobType = JobType,
            FilePath = SourcePath,
            ErrorMessage = error,
        };
}
