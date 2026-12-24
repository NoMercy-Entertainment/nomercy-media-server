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
using NoMercy.Events.Music;
using NoMercy.Pages.Media.Cards;
using NoMercy.Pages.Media.Changes;
using NoMercy.Rune;

namespace NoMercy.Api.EventHandlers;

/// <summary>
/// A like of a track, album or artist tells every device of that user that its music likes
/// changed: the liked thing loads again alone, and the rows of liked music load whole.
/// </summary>
public sealed class MusicLikeChange : EventSubscriber
{
    private readonly IChangePublisher _publisher;

    public MusicLikeChange(IEventBus eventBus, IChangePublisher publisher)
    {
        _publisher = publisher;
        Track(eventBus.Subscribe<MusicItemLikedEvent>(OnMusicItemLiked));
    }

    private Task OnMusicItemLiked(MusicItemLikedEvent liked, CancellationToken ct) =>
        _publisher.ToUser(
            liked.UserId.ToString(),
            Change.Of<MusicLike>() with
            {
                Updated = [Shown.As(liked.ItemType, liked.ItemId.ToString())],
            }
        );
}
