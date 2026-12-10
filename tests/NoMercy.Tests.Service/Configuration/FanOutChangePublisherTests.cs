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
using NoMercy.Rune;
using NoMercy.Service.Configuration;
using Xunit;

namespace NoMercy.Tests.Service.Configuration;

[Trait("Category", "Unit")]
public sealed class FanOutChangePublisherTests
{
    private static readonly Guid Me = Guid.Parse("00000000-0000-4000-8000-000000000001");

    private sealed record MusicLike;

    private readonly Mock<IChangePublisher> _realtime = new();
    private readonly Mock<IChangePublisher> _deviceHub = new();

    private FanOutChangePublisher Both() => new(_realtime.Object, _deviceHub.Object);

    [Fact]
    public async Task A_change_of_one_user_reaches_realtime_and_the_device_hub()
    {
        Change change = Change.Of<MusicLike>();

        await Both().ToUser(Me.ToString(), change);

        _realtime.Verify(value => value.ToUser(Me.ToString(), change), Times.Once);
        _deviceHub.Verify(value => value.ToUser(Me.ToString(), change), Times.Once);
    }

    [Fact]
    public async Task A_change_of_shared_data_reaches_realtime_and_the_device_hub()
    {
        Change change = Change.Gone("movie/42");

        await Both().ToEveryone(change);

        _realtime.Verify(value => value.ToEveryone(change), Times.Once);
        _deviceHub.Verify(value => value.ToEveryone(change), Times.Once);
    }
}
