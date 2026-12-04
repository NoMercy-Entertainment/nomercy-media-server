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

using NoMercy.Events;
using NoMercy.Events.Library;

namespace NoMercy.MediaProcessing.Files;

/// <summary>
/// Keeps the file watchers in step with the libraries: a deleted library stops being
/// watched at once, and a folder added to or removed from a library is picked up
/// without a restart.
/// </summary>
public sealed class LibraryWatcherEventHandler : EventSubscriber
{
    public LibraryWatcherEventHandler(IEventBus eventBus)
    {
        Track(eventBus.Subscribe<LibraryDeletedEvent>(OnLibraryDeleted));
        Track(eventBus.Subscribe<FolderPathAddedEvent>(OnFolderChanged));
        Track(eventBus.Subscribe<FolderPathRemovedEvent>(OnFolderChanged));
    }

    internal Task OnLibraryDeleted(LibraryDeletedEvent @event, CancellationToken ct)
    {
        LibraryFileWatcher.StopLibraryWatcher(@event.LibraryId);
        return Task.CompletedTask;
    }

    internal Task OnFolderChanged(IEvent @event, CancellationToken ct)
    {
        LibraryFileWatcher.SyncLibraryWatchers();
        return Task.CompletedTask;
    }
}
