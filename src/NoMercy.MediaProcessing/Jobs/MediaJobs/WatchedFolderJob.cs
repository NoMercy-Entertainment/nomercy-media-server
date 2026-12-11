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

using Microsoft.Extensions.DependencyInjection;
using Newtonsoft.Json;
using NoMercy.Events.FileWatcher;
using NoMercy.MediaProcessing.EventHandlers;
using NoMercy.NmSystem.Domain;

namespace NoMercy.MediaProcessing.Jobs.MediaJobs;

/// <summary>
/// New content in a watched folder. It is a stored job, not work done in the event itself:
/// the server pause holds it, and a restart during the pause does not lose it.
/// </summary>
[Serializable]
public class WatchedFolderJob : AbstractMediaJob
{
    public override string QueueName => "import";
    public override int Priority => 5;

    public string FolderPath { get; set; } = string.Empty;
    public string LibraryType { get; set; } = string.Empty;

    [JsonIgnore]
    private FileWatcherEventHandler Watcher { get; set; } = null!;

    [JsonIgnore]
    private InboxClassifierEventHandler Inbox { get; set; } = null!;

    public static WatchedFolderJob For(FileCreatedEvent created) =>
        new()
        {
            LibraryId = created.LibraryId,
            FolderPath = created.FolderPath,
            LibraryType = created.LibraryType,
        };

    public override void InjectStorageServices(IServiceProvider serviceProvider)
    {
        base.InjectStorageServices(serviceProvider);
        Watcher = serviceProvider.GetRequiredService<FileWatcherEventHandler>();
        Inbox = serviceProvider.GetRequiredService<InboxClassifierEventHandler>();
    }

    public override Task Handle()
    {
        FileCreatedEvent created = new()
        {
            LibraryId = LibraryId,
            FolderPath = FolderPath,
            LibraryType = LibraryType,
        };

        return (LibraryType == MediaTypes.InboxMediaType) switch
        {
            true => Inbox.ClassifyFolderAsync(created, CancellationToken.None),
            false => Watcher.ImportFolderAsync(created),
        };
    }
}
