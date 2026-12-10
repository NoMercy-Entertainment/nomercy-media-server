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

using NoMercy.MediaProcessing.Files;

namespace NoMercy.Tests.MediaProcessing.Files;

/// <summary>
/// A network share that is offline when the watcher starts must still get the periodic
/// poll, so files are picked up once the share comes back. A missing local folder has
/// nothing to poll and stays skipped. Pure decision, so it runs on every OS.
/// </summary>
public class FolderWatcherNetworkRecoveryTests
{
    [Theory]
    [InlineData(@"\\nas\media\movies", false, true)]
    [InlineData(@"\\nas\media\movies", true, true)]
    [InlineData("/data/missing-local-folder", false, false)]
    [InlineData("/data/present-local-folder", true, true)]
    public void ShouldWatch_OfflineNetworkShareKeepsPolling(string folder, bool exists, bool expected)
    {
        Assert.Equal(expected, FolderWatcher.ShouldWatch(folder, exists));
    }
}
