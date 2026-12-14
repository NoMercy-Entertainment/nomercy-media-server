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
/// A write to a video list tells every device of that user that its lists changed, so the slots
/// that show them load again without a page reload.
/// </summary>
public sealed class VideoListChange : EventSubscriber
{
    private readonly IChangePublisher _publisher;

    public VideoListChange(IEventBus eventBus, IChangePublisher publisher)
    {
        _publisher = publisher;
        Track(eventBus.Subscribe<VideoListChangedEvent>(OnVideoListChanged));
    }

    private Task OnVideoListChanged(VideoListChangedEvent changed, CancellationToken ct) =>
        _publisher.ToUser(changed.UserId.ToString(), Change.Of<VideoList>());
}
