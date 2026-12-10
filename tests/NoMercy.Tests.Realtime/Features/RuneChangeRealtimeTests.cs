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
using NoMercy.Realtime;
using NoMercy.Realtime.Features;
using NoMercy.Rune;
using Xunit;

namespace NoMercy.Tests.Realtime.Features;

[Trait("Category", "Unit")]
public sealed class RuneChangeRealtimeTests
{
    private static readonly Guid Me = Guid.Parse("00000000-0000-4000-8000-000000000001");

    private sealed record MusicLike;

    [Fact]
    public async Task A_change_of_one_user_goes_to_that_users_room()
    {
        Mock<IRealtimePublisher> publisher = new();
        Change change = Change.Of<MusicLike>();

        await new RuneChangeRealtime(publisher.Object).ToUser(Me.ToString(), change);

        publisher.Verify(value => value.ToUser(Me, RuneChangeRealtime.Event, change), Times.Once);
    }

    [Fact]
    public async Task A_change_of_shared_data_goes_to_the_server_room()
    {
        Mock<IRealtimePublisher> publisher = new();
        Change change = Change.Gone("movie/42");

        await new RuneChangeRealtime(publisher.Object).ToEveryone(change);

        publisher.Verify(value => value.ToEveryone(RuneChangeRealtime.Event, change), Times.Once);
    }
}
