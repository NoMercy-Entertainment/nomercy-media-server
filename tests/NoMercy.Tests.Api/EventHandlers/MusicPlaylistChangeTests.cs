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
using NoMercy.Api.EventHandlers;
using NoMercy.Events;
using NoMercy.Events.Music;
using NoMercy.Rune;
using Xunit;
using Playlist = NoMercy.Database.Models.Music.Playlist;

namespace NoMercy.Tests.Api.EventHandlers;

[Trait("Category", "Unit")]
public sealed class MusicPlaylistChangeTests
{
    private static readonly Guid Owner = Guid.Parse("00000000-0000-4000-8000-000000000001");

    [Fact]
    public async Task A_playlist_change_tells_every_device_of_that_user_that_its_playlists_changed()
    {
        InMemoryEventBus bus = new();
        Mock<IChangePublisher> publisher = new();
        using MusicPlaylistChange handler = new(bus, publisher.Object);

        await bus.PublishAsync(
            new MusicPlaylistChangedEvent
            {
                UserId = Owner,
                PlaylistId = Guid.Parse("00000000-0000-4000-8000-000000000002"),
            }
        );

        publisher.Verify(
            value =>
                value.ToUser(
                    Owner.ToString(),
                    It.Is<Change>(change =>
                        change.Changed != null
                        && change.Changed.SequenceEqual(new[] { nameof(Playlist) })
                    )
                ),
            Times.Once
        );
        publisher.VerifyNoOtherCalls();
    }
}
