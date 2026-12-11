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

using NoMercy.MediaProcessing.Jobs.MediaJobs;
using NoMercyQueue;

namespace NoMercy.Tests.MediaProcessing.Jobs;

/// <summary>
/// Issue #710: a job already in the queue from an older version has no FolderId in its
/// payload. It must come back with a null FolderId, which means "scan every folder".
/// </summary>
[Trait("Category", "Unit")]
public class LibraryScanJobFolderIdTests
{
    [Fact]
    public void LibraryScanJob_payload_without_a_folder_id_reads_back_as_all_folders()
    {
        string oldPayload = SerializationHelper.Serialize(
            new LibraryScanJob { LibraryId = Ulid.NewUlid() }
        );

        oldPayload.Should().NotContain("folderId");
        SerializationHelper.Deserialize<LibraryScanJob>(oldPayload).FolderId.Should().BeNull();
    }

    [Fact]
    public void LibraryRescanJob_payload_without_a_folder_id_reads_back_as_all_folders()
    {
        string oldPayload = SerializationHelper.Serialize(
            new LibraryRescanJob { LibraryId = Ulid.NewUlid() }
        );

        oldPayload.Should().NotContain("folderId");
        SerializationHelper.Deserialize<LibraryRescanJob>(oldPayload).FolderId.Should().BeNull();
    }

    [Fact]
    public void LibraryScanJob_folder_id_survives_the_queue_round_trip()
    {
        Ulid libraryId = Ulid.NewUlid();
        Ulid folderId = Ulid.NewUlid();

        LibraryScanJob read = SerializationHelper.Deserialize<LibraryScanJob>(
            SerializationHelper.Serialize(
                new LibraryScanJob { LibraryId = libraryId, FolderId = folderId }
            )
        );

        read.LibraryId.Should().Be(libraryId);
        read.FolderId.Should().Be(folderId);
    }

    [Fact]
    public void LibraryRescanJob_folder_id_survives_the_queue_round_trip()
    {
        Ulid folderId = Ulid.NewUlid();

        LibraryRescanJob read = SerializationHelper.Deserialize<LibraryRescanJob>(
            SerializationHelper.Serialize(
                new LibraryRescanJob { LibraryId = Ulid.NewUlid(), FolderId = folderId }
            )
        );

        read.FolderId.Should().Be(folderId);
    }
}
