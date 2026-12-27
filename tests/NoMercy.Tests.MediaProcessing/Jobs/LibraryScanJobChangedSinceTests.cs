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

/// <summary>A queued scan keeps its "changed since" time; an older payload has none.</summary>
[Trait("Category", "Unit")]
public class LibraryScanJobChangedSinceTests
{
    [Fact]
    public void LibraryScanJob_PayloadWithoutChangedSince_ReadsBackAsAFullScan()
    {
        string oldPayload = SerializationHelper.Serialize(
            new LibraryScanJob { LibraryId = Ulid.NewUlid() }
        );

        oldPayload.Should().NotContain("changedSince");
        SerializationHelper.Deserialize<LibraryScanJob>(oldPayload).ChangedSince.Should().BeNull();
    }

    [Fact]
    public void LibraryScanJob_ChangedSince_SurvivesTheQueueRoundTripAsUtc()
    {
        DateTime changedSince = new(2030, 1, 1, 12, 0, 0, DateTimeKind.Utc);

        LibraryScanJob read = SerializationHelper.Deserialize<LibraryScanJob>(
            SerializationHelper.Serialize(
                new LibraryScanJob { LibraryId = Ulid.NewUlid(), ChangedSince = changedSince }
            )
        );

        read.ChangedSince.Should().Be(changedSince);
        read.ChangedSince!.Value.Kind.Should().Be(DateTimeKind.Utc);
    }
}
