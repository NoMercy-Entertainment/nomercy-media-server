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

using FluentAssertions;
using Moq;
using NoMercy.Authorization;
using NoMercy.Encoder.LiveTranscode;
using NoMercy.Kit.Own;
using NoMercy.Pages.Dashboard.Encoding;
using Xunit;

namespace NoMercy.Tests.Pages.Dashboard;

[Trait("Category", "Unit")]
public sealed class LiveSessionsPageTests
{
    private static readonly DateTime Now = new(2026, 12, 10, 20, 0, 0, DateTimeKind.Utc);
    private static readonly Guid Other = Guid.Parse("00000000-0000-4000-8000-0000000000a2");

    private static LiveSessionSnapshot Session(string id, double position, int minutesAgo) =>
        new(id, LiveSessionState.Transcoding, "720p", "720p HD", 1280, 720, 2500, position, 12.5, 40, false, Now.AddMinutes(-minutesAgo));

    private static LiveSessionsPageController Page(Guid user, params string[] rights)
    {
        Mock<ILiveStreamingService> streaming = new();
        streaming
            .Setup(service => service.GetActiveSessions())
            .Returns([Session("mine", 9, 1), Session("theirs", 100, 2), Session("also-mine", 20, 3)]);
        Mock<ISessionManager> sessions = new();
        sessions.Setup(s => s.GetOwnerUserId("mine")).Returns(DashboardPages.Caller.ToString());
        sessions.Setup(s => s.GetOwnerUserId("also-mine")).Returns(DashboardPages.Caller.ToString().ToUpperInvariant());
        sessions.Setup(s => s.GetOwnerUserId("theirs")).Returns(Other.ToString());

        return new(streaming.Object, sessions.Object) { ControllerContext = DashboardPages.As(user, rights) };
    }

    [Fact]
    public void Sessions_Admin_SeesEverySessionLastAccessFirstWithRawCells()
    {
        NMDataTable? table = Page(DashboardPages.Caller, MediaPermissionKeys.PlaybackLive, MediaPermissionKeys.EncoderAdmin)
            .Sessions(null);

        DashboardPages.Ids(table).Should().Equal("session_mine", "session_theirs", "session_also-mine");
        DashboardPages.Cell(table!, 0, "position").Should().Be("9");
        DashboardPages.Cell(table!, 0, "state").Should().Be("Transcoding");
        DashboardPages.Cell(table!, 0, "complete").Should().Be("false");
        DashboardPages.Cell(table!, 0, "last_access").Should().Be("2026-12-10T19:59:00.0000000Z");
    }

    [Fact]
    public void Sessions_PlainViewer_SeesOnlyTheirOwnSessions()
    {
        NMDataTable? table = Page(DashboardPages.Caller, MediaPermissionKeys.PlaybackLive).Sessions(null);

        DashboardPages.Ids(table).Should().Equal("session_mine", "session_also-mine");
    }

    [Fact]
    public void Sessions_SortByPositionAscending_OrdersByNumber()
    {
        NMDataTable? table = Page(DashboardPages.Caller, MediaPermissionKeys.PlaybackLive, MediaPermissionKeys.EncoderAdmin)
            .Sessions(new() { Key = "position", Descending = false });

        DashboardPages.Ids(table).Should().Equal("session_mine", "session_also-mine", "session_theirs");
    }

    [Fact]
    public void Sessions_CallerWithoutThePlaybackLiveRight_GetsNoData()
    {
        NMDataTable? table = Page(DashboardPages.Caller, MediaPermissionKeys.EncoderAdmin).Sessions(null);

        table.Should().BeNull();
    }
}
