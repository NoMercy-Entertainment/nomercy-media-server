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

using Moq;
using NoMercy.MediaProcessing.Files;
using NoMercy.Storage;

namespace NoMercy.Tests.MediaProcessing.Files;

/// <summary>
/// Realtime monitoring: a file dropped into a watched local folder raises the created event
/// the library watcher turns into a scan. Runs on every OS through a real FileSystemWatcher.
/// </summary>
[Trait("Category", "Unit")]
public class FolderWatcherDropFileTests
{
    [Fact]
    public async Task Watch_FileDroppedInWatchedFolder_RaisesCreatedWithItsPath()
    {
        string dir = Path.Combine(Path.GetTempPath(), "nm-fw-drop-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        // FolderWatcher routes every event through one static instance; an earlier test may hold it.
        typeof(FolderWatcher)
            .GetField(
                "_instance",
                System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static
            )!
            .SetValue(null, null);
        Mock<IStorageDriver> driver = new();
        driver.Setup(d => d.DirectoryExists(It.IsAny<string>())).Returns(true);
        using FolderWatcher watcher = new(driver.Object);
        TaskCompletionSource<string> created = new(
            TaskCreationOptions.RunContinuationsAsynchronously
        );
        watcher.OnCreated += args => created.TrySetResult(args.FileSystemEventArgs.FullPath);

        try
        {
            watcher.Watch([dir]);
            string dropped = Path.Combine(dir, "Heat (1995).mkv");
            await File.WriteAllTextAsync(dropped, "x");

            Task finished = await Task.WhenAny(created.Task, Task.Delay(TimeSpan.FromSeconds(10)));

            Assert.Same(created.Task, finished);
            Assert.Equal(dropped, await created.Task, ignoreCase: true);
        }
        finally
        {
            watcher.Dispose();
            Directory.Delete(dir, recursive: true);
        }
    }
}
