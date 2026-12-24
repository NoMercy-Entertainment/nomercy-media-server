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
using NoMercy.Events.Music;
using NoMercy.Pages.Media.Changes;
using NoMercy.Rune;
using Xunit;

namespace NoMercy.Tests.Api.EventHandlers;

[Trait("Category", "Unit")]
public sealed class MusicLikeChangeTests
{
    private static readonly Guid Owner = Guid.Parse("00000000-0000-4000-8000-000000000001");

    [Theory]
    [InlineData("track", true)]
    [InlineData("album", false)]
    [InlineData("artist", true)]
    public async Task A_like_tells_every_device_of_that_user_which_thing_changed(
        string itemType,
        bool liked
    )
    {
        InMemoryEventBus bus = new();
        Mock<IChangePublisher> publisher = new();
        using MusicLikeChange handler = new(bus, publisher.Object);

        await bus.PublishAsync(
            new MusicItemLikedEvent
            {
                UserId = Owner,
                ItemId = Guid.Parse("00000000-0000-4000-8000-000000000002"),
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
                        && change.Changed.SequenceEqual(new[] { nameof(MusicLike) })
                        && change.Updated != null
                        && change.Updated.SequenceEqual(
                            new[] { $"{itemType}/00000000-0000-4000-8000-000000000002" }
                        )
                    )
                ),
            Times.Once
        );
        publisher.VerifyNoOtherCalls();
    }
}
