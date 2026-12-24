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
using NoMercy.NmSystem.Domain;
using NoMercy.Pages.Media.Cards;
using NoMercy.Rune;

namespace NoMercy.Pages.Media.Changes;

/// <summary>
/// A like of a movie, show, collection or special tells every device of that user that its video likes
/// changed: the liked title loads again alone, and the rows of liked titles load whole.
/// </summary>
public sealed class VideoLikeChange : EventSubscriber
{
    private const string SpecialItemType = "special";

    private readonly IChangePublisher _publisher;

    public VideoLikeChange(IEventBus eventBus, IChangePublisher publisher)
    {
        _publisher = publisher;
        Track(eventBus.Subscribe<VideoItemLikedEvent>(OnVideoItemLiked));
    }

    private Task OnVideoItemLiked(VideoItemLikedEvent liked, CancellationToken ct) =>
        _publisher.ToUser(
            liked.UserId.ToString(),
            Change.Of<VideoLike>() with
            {
                Updated = [Shown.As(KindOf(liked.ItemType), liked.ItemId)],
            }
        );

    // The event says "special", the card of a special says "specials", as its address does.
    private static string KindOf(string itemType) =>
        itemType switch
        {
            SpecialItemType => MediaTypes.SpecialMediaType,
            _ => itemType,
        };
}
