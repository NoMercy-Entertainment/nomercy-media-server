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

using NoMercy.Api.Components;
using NoMercy.Events;
using NoMercy.Events.Media;
using NoMercy.Rune;

namespace NoMercy.Api.EventHandlers;

/// <summary>
/// A like of a movie, show, collection or special tells every device of that user that its video likes
/// changed, so the slots that show them load again without a page reload.
/// </summary>
public sealed class VideoLikeChange : EventSubscriber
{
    private readonly IChangePublisher _publisher;

    public VideoLikeChange(IEventBus eventBus, IChangePublisher publisher)
    {
        _publisher = publisher;
        Track(eventBus.Subscribe<VideoItemLikedEvent>(OnVideoItemLiked));
    }

    private Task OnVideoItemLiked(VideoItemLikedEvent liked, CancellationToken ct) =>
        _publisher.ToUser(liked.UserId.ToString(), Change.Of<VideoLike>());
}
