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

using NoMercy.Launcher.Views;
using Xunit;

namespace NoMercy.Tests.Launcher.Views;

public sealed class LogRowNameTests
{
    [Fact]
    public void RowName_ReadsLevelTimeTypeAndMessage()
    {
        string name = LogViewerView.RowName(
            new()
            {
                Level = "Error",
                Time = new(2030, 1, 1, 12, 3, 4, 56),
                Type = "queue",
                Message = "Made-up message",
            }
        );

        name.Should().Be("Error, 12:03:04.056, queue, Made-up message");
    }
}
