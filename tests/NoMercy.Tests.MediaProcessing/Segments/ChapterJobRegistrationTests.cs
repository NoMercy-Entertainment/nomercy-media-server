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

using Microsoft.Extensions.Hosting;
using NoMercy.MediaProcessing.EventHandlers;
using NoMercyQueue.Core.Interfaces;

namespace NoMercy.Tests.MediaProcessing.Segments;

[Trait("Category", "Unit")]
public sealed class ChapterJobRegistrationTests
{
    [Fact]
    public void MediaProcessing_ChapterBackgroundWork_IsOnlyTheEncodeSubscriberAndTheStartupPass()
    {
        string[] names =
        [
            .. typeof(ChapterSegmentSubscriber)
                .Assembly.GetTypes()
                .Where(t =>
                    typeof(ICronJobExecutor).IsAssignableFrom(t)
                    || typeof(IHostedService).IsAssignableFrom(t)
                    || typeof(IShouldQueue).IsAssignableFrom(t)
                )
                .Select(t => t.Name)
                .Where(n => n.Contains("Chapter", StringComparison.Ordinal))
                .Order(),
        ];

        names.Should().Equal("AnalysisChaptersStartupService", "ChapterSegmentSubscriber");
    }
}
