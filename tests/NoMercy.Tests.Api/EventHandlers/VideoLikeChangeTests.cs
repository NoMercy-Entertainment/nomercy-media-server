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
using NoMercy.Api.Components;
using NoMercy.Api.EventHandlers;
using NoMercy.Events;
using NoMercy.Events.Media;
using NoMercy.Pages.Media.Changes;
using NoMercy.Rune;
using Xunit;

namespace NoMercy.Tests.Api.EventHandlers;

[Trait("Category", "Unit")]
public sealed class VideoLikeChangeTests
{
    private static readonly Guid Owner = Guid.Parse("00000000-0000-4000-8000-000000000001");

    [Theory]
    [InlineData("movie", true, "movie/11")]
    [InlineData("tv", false, "tv/11")]
    [InlineData("collection", true, "collection/11")]
    [InlineData("special", true, "specials/11")]
    public async Task A_favorite_tells_every_device_of_that_user_which_title_changed(
        string itemType,
        bool liked,
        string shown
    )
    {
        InMemoryEventBus bus = new();
        Mock<IChangePublisher> publisher = new();
        using VideoLikeChange handler = new(bus, publisher.Object);

        await bus.PublishAsync(
            new VideoItemLikedEvent
            {
                UserId = Owner,
                ItemId = "11",
                ItemType = itemType,
                Liked = liked,
            }
        );

        publisher.Verify(
            value =>
                value.ToUser(
                    Owner.ToString(),
                    It.Is<Change>(change =>
                        change.Changed != null
                        && change.Changed.SequenceEqual(new[] { nameof(VideoLike) })
                        && change.Updated != null
                        && change.Updated.SequenceEqual(new[] { shown })
                    )
                ),
            Times.Once
        );
        publisher.VerifyNoOtherCalls();
    }
}
