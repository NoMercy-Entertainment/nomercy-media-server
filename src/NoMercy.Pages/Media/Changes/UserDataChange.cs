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

using NoMercy.Database.Models.Users;
using NoMercy.Events;
using NoMercy.Events.Media;
using NoMercy.Events.Playback;
using NoMercy.Rune;

namespace NoMercy.Pages.Media.Changes;

/// <summary>
/// Saved watch progress, a finished title and a removed title tell every device of that user that its
/// watch data changed, so "Continue watching" moves without a page reload, one change per window.
/// </summary>
public sealed class UserDataChange : EventSubscriber
{
    private readonly IChangePublisher _publisher;

    public UserDataChange(IEventBus eventBus, IChangePublisher publisher)
    {
        _publisher = publisher;
        Track(eventBus.Subscribe<PlaybackProgressUpdatedEvent>((saved, _) => Tell(saved.UserId)));
        Track(eventBus.Subscribe<PlaybackCompletedEvent>((finished, _) => Tell(finished.UserId)));
        Track(
            eventBus.Subscribe<ContinueWatchingRemovedEvent>((removed, _) => Tell(removed.UserId))
        );
    }

    private Task Tell(Guid userId) => _publisher.ToUser(userId.ToString(), Change.Of<UserData>());
}
