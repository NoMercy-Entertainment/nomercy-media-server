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

using NoMercy.Database.Models.Libraries;
using NoMercy.Database.Queries.Libraries;
using NoMercy.Events;
using NoMercy.Events.Library;
using NoMercy.Events.Media;
using NoMercy.Events.Music;
using NoMercy.Rune;

namespace NoMercy.Pages.Media.Changes;

/// <summary>
/// A title added or removed, an edited album, an import that added titles, and a library created or edited tell the users
/// who may see that library, so the slots that show its titles load again without a page reload.
/// </summary>
public sealed class LibraryChange : EventSubscriber
{
    private readonly IChangePublisher _publisher;
    private readonly LibraryViewers _viewers;

    public LibraryChange(IEventBus eventBus, IChangePublisher publisher, LibraryViewers viewers)
    {
        _publisher = publisher;
        _viewers = viewers;
        Track(eventBus.Subscribe<MediaAddedEvent>((added, ct) => Tell(added.LibraryId, ct)));
        Track(eventBus.Subscribe<MediaRemovedEvent>((removed, ct) => Tell(removed.LibraryId, ct)));
        Track(eventBus.Subscribe<LibraryChangedEvent>((edit, ct) => Tell(edit.LibraryId, ct)));
        Track(eventBus.Subscribe<MusicAlbumEditedEvent>((edit, ct) => Tell(edit.LibraryId, ct)));
        Track(eventBus.Subscribe<MediaImportFinishedEvent>(OnImportFinished));

        // The shares of a deleted library are gone with it, and the change names no title.
        Track(
            eventBus.Subscribe<LibraryDeletedEvent>(
                (_, _) => _publisher.ToEveryone(Change.Of<Library>())
            )
        );
    }

    private Task OnImportFinished(MediaImportFinishedEvent finished, CancellationToken ct) =>
        (finished.Added > 0) switch
        {
            true => Tell(finished.LibraryId, ct),
            false => Task.CompletedTask,
        };

    private async Task Tell(Ulid libraryId, CancellationToken ct)
    {
        foreach (Guid viewer in await _viewers.Of(libraryId, ct))
            await _publisher.ToUser(viewer.ToString(), Change.Of<Library>());
    }
}
