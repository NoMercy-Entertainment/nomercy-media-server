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

using FluentAssertions;
using NoMercy.Database.Models.Libraries;
using NoMercy.Database.Queries.Libraries;
using Xunit;

namespace NoMercy.Tests.Database.Queries.Libraries;

public sealed class FirstFolderOfLibraryTests : IDisposable
{
    private readonly InMemoryMedia _media = new();
    private readonly FolderQueries _queries;

    public FirstFolderOfLibraryTests() => _queries = new(_media);

    public void Dispose() => _media.Dispose();

    private static Folder MakeFolder(string path) =>
        new()
        {
            Id = Ulid.NewUlid(),
            Path = path,
            DriverId = Ulid.NewUlid(),
        };

    [Fact]
    public async Task GetFirstFolderOfLibraryAsync_LibraryWithTwoFolders_ReturnsTheLowestPath()
    {
        Ulid libraryId = Ulid.NewUlid();
        Folder low = MakeFolder("/media/a");
        Folder high = MakeFolder("/media/b");
        Folder decoy = MakeFolder("/media/0");
        _media.Seed(context =>
        {
            context.Folders.AddRange(high, low, decoy);
            context.FolderLibrary.AddRange(
                new() { LibraryId = libraryId, FolderId = high.Id },
                new() { LibraryId = libraryId, FolderId = low.Id },
                new() { LibraryId = Ulid.NewUlid(), FolderId = decoy.Id }
            );
        });

        Folder? result = await _queries.GetFirstFolderOfLibraryAsync(libraryId);

        result!.Id.Should().Be(low.Id);
    }

    [Fact]
    public async Task GetFirstFolderOfLibraryAsync_LibraryWithoutFolders_ReturnsNull()
    {
        Folder other = MakeFolder("/media/other");
        _media.Seed(context =>
        {
            context.Folders.Add(other);
            context.FolderLibrary.Add(new() { LibraryId = Ulid.NewUlid(), FolderId = other.Id });
        });

        Folder? result = await _queries.GetFirstFolderOfLibraryAsync(Ulid.NewUlid());

        result.Should().BeNull();
    }
}
