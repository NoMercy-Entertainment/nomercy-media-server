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
using NoMercy.Events.Media;
using NoMercy.Rune;

namespace NoMercy.Pages.Media.Changes;

/// <summary>
/// An add to or a remove from the watch list tells every device of that user that its watch list
/// changed, so the slots that show it load again without a page reload.
/// </summary>
public sealed class WatchListChange : EventSubscriber
{
    private readonly IChangePublisher _publisher;

    public WatchListChange(IEventBus eventBus, IChangePublisher publisher)
    {
        _publisher = publisher;
        Track(eventBus.Subscribe<WatchListChangedEvent>(OnWatchListChanged));
    }

    private Task OnWatchListChanged(WatchListChangedEvent changed, CancellationToken ct) =>
        _publisher.ToUser(changed.UserId.ToString(), Change.Of<WatchList>());
}
