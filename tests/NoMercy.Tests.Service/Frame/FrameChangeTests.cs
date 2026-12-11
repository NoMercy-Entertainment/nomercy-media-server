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

using NoMercy.Database.Models.Users;
using NoMercy.Events;
using NoMercy.Events.Library;
using NoMercy.Events.Playback;
using NoMercy.Pages.Frame;
using NoMercy.Pages.Media.Changes;
using NoMercy.Rune;
using NoMercy.Service.Frame;
using Xunit;

namespace NoMercy.Tests.Service.Frame;

/// <summary>The frame's Library change goes out for a change of the library lists only.</summary>
[Trait("Category", "Unit")]
public sealed class FrameChangeTests
{
    private readonly InMemoryEventBus _bus = new();
    private readonly Mock<IChangePublisher> _publisher = new();

    private Task Refresh(params object?[] key) =>
        _bus.PublishAsync(new LibraryRefreshedEvent { QueryKey = key });

    // A progress write refreshes "continue-watching" for the old clients: no library list changed.
    [Theory]
    [InlineData("continue-watching", null)]
    [InlineData("movie", "11")]
    [InlineData("tv", "12")]
    [InlineData("home", null)]
    [InlineData("dashboard", "plugins")]
    public async Task A_refresh_that_leaves_the_library_lists_alone_sends_no_Library_change(
        string first,
        string? second
    )
    {
        using FrameChange sender = new(_bus, _publisher.Object);

        await Refresh(first, second);

        _publisher.VerifyNoOtherCalls();
    }

    // What one progress write publishes: the progress event and the old clients' "continue-watching" refresh.
    [Fact]
    public async Task A_progress_write_sends_UserData_to_that_user_only_and_no_Library_change()
    {
        Guid me = Guid.Parse("00000000-0000-4000-8000-000000000001");
        using FrameChange frame = new(_bus, _publisher.Object);
        using UserDataChange userData = new(_bus, _publisher.Object);

        await _bus.PublishAsync(
            new PlaybackProgressUpdatedEvent
            {
                UserId = me,
                MediaId = 11,
                Position = TimeSpan.FromMinutes(5),
                Duration = TimeSpan.FromMinutes(90),
            }
        );
        await Refresh("continue-watching");

        _publisher.Verify(
            value =>
                value.ToUser(
                    me.ToString(),
                    It.Is<Change>(change =>
                        change.Changed != null
                        && change.Changed.SequenceEqual(new[] { nameof(UserData) })
                    )
                ),
            Times.Once
        );
        _publisher.VerifyNoOtherCalls();
    }

    [Theory]
    [InlineData("libraries", null)]
    [InlineData("libraries", "01JZ0000000000000000000001")]
    [InlineData("base", "libraries")]
    public async Task A_refresh_of_the_library_lists_tells_every_app_once(
        string first,
        string? second
    )
    {
        using FrameChange sender = new(_bus, _publisher.Object);

        await Refresh(first, second);

        _publisher.Verify(
            value =>
                value.ToEveryone(
                    It.Is<Change>(change =>
                        change.Changed != null
                        && change.Changed.SequenceEqual(new[] { AppFrame.LibraryData })
                    )
                ),
            Times.Once
        );
        _publisher.VerifyNoOtherCalls();
    }
}
