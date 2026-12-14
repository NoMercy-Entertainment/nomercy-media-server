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
using NoMercy.Events;
using NoMercy.Events.Media;
using NoMercy.Pages.Media.Changes;
using NoMercy.Rune;
using Xunit;

namespace NoMercy.Tests.Api.EventHandlers;

[Trait("Category", "Unit")]
public sealed class WatchListChangeTests
{
    private static readonly Guid Owner = Guid.Parse("00000000-0000-4000-8000-000000000001");

    [Fact]
    public async Task A_watch_list_write_tells_only_the_owner_that_the_watch_list_changed()
    {
        InMemoryEventBus bus = new();
        Mock<IChangePublisher> publisher = new();
        using WatchListChange handler = new(bus, publisher.Object);

        await bus.PublishAsync(new WatchListChangedEvent { UserId = Owner });

        publisher.Verify(
            value =>
                value.ToUser(
                    Owner.ToString(),
                    It.Is<Change>(change =>
                        change.Changed != null
                        && change.Changed.SequenceEqual(new[] { nameof(WatchList) })
                    )
                ),
            Times.Once
        );
        publisher.VerifyNoOtherCalls();
    }
}
