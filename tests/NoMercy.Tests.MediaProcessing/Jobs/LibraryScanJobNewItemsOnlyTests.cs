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
using Newtonsoft.Json.Linq;
using NoMercy.MediaProcessing.Jobs.MediaJobs;
using NoMercyQueue;

namespace NoMercy.Tests.MediaProcessing.Jobs;

/// <summary>The scan job travels through the queue as JSON; old payloads must stay full scans.</summary>
[Trait("Category", "Unit")]
public sealed class LibraryScanJobNewItemsOnlyTests
{
    [Fact]
    public void Deserialize_PayloadWithoutNewItemsOnly_ReadsBackAsAFullScan()
    {
        JObject written = JObject.Parse(
            SerializationHelper.Serialize(
                new LibraryScanJob { LibraryId = Ulid.NewUlid(), NewItemsOnly = true }
            )
        );
        written
            .Properties()
            .Single(property =>
                property.Name.EndsWith("NewItemsOnly", StringComparison.OrdinalIgnoreCase)
            )
            .Remove();

        SerializationHelper
            .Deserialize<LibraryScanJob>(written.ToString())
            .NewItemsOnly.Should()
            .BeFalse();
    }

    [Fact]
    public void Deserialize_NewItemsOnlyPayload_SurvivesTheQueueRoundTrip()
    {
        string payload = SerializationHelper.Serialize(
            new LibraryScanJob { LibraryId = Ulid.NewUlid(), NewItemsOnly = true }
        );

        SerializationHelper.Deserialize<LibraryScanJob>(payload).NewItemsOnly.Should().BeTrue();
    }
}
