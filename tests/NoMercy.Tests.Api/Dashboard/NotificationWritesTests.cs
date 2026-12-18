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
using NoMercy.Api.DashboardWrites;
using NoMercy.Database.Models.Users;
using NoMercy.Database.Queries.Users;
using NoMercy.Events;
using NoMercy.Events.Media;
using NoMercy.Networking.Messaging;
using NoMercy.Pages.Dashboard.Actions;
using NoMercy.Tests.Database.Queries;
using Xunit;

namespace NoMercy.Tests.Api.Dashboard;

[Trait("Category", "Unit")]
public sealed class NotificationWritesTests : IDisposable
{
    private static readonly Guid Known = Guid.Parse("00000000-0000-4000-8000-0000000000a1");

    private readonly InMemoryMedia _media = new(
        new User
        {
            Id = Known,
            Email = "known@example.test",
            Allowed = true,
        },
        new User
        {
            Id = Guid.NewGuid(),
            Email = "allowed@example.test",
            Allowed = true,
        },
        new User
        {
            Id = Guid.NewGuid(),
            Email = "owner@example.test",
            Owner = true,
        }
    );
    private readonly Mock<IEventBus> _bus = new();

    public void Dispose() => _media.Dispose();

    private NotificationWrites Writes() => new(new UserQueries(_media), _bus.Object, new());

    [Fact]
    public async Task Broadcast_BlankTitle_IsRefusedWithTheOldMessageAndPublishesNothing()
    {
        WriteResult<NotificationSent> result = await Writes()
            .Broadcast(new(null, " ", "Body", null, null), CancellationToken.None);

        result.Status.Should().Be(WriteStatus.BadRequest);
        result.Message.Should().Be("title is required.");
        _bus.Verify(value => value.PublishAsync(It.IsAny<UserNotifiedEvent>()), Times.Never);
    }

    [Fact]
    public async Task Broadcast_BlankBody_IsRefusedWithTheOldMessage()
    {
        WriteResult<NotificationSent> result = await Writes()
            .Broadcast(new(null, "Title", "", null, null), CancellationToken.None);

        result.Message.Should().Be("body is required.");
    }

    [Fact]
    public async Task Broadcast_NoType_SendsAnInfoNoticeToEveryoneAndCountsTheAllowedUsers()
    {
        WriteResult<NotificationSent> result = await Writes()
            .Broadcast(
                new(null, "Update", "Restart at noon", null, "/ignored"),
                CancellationToken.None
            );

        result.Data!.Type.Should().Be("info");
        result.Data.NotifiedUsers.Should().Be(3);
        _bus.Verify(value =>
            value.PublishAsync(
                It.Is<UserNotifiedEvent>(sent =>
                    sent.UserId == null && sent.Route == null && sent.Message == "Restart at noon"
                )
            )
        );
    }

    [Fact]
    public async Task Send_NoUser_IsRefusedWithTheOldMessage()
    {
        WriteResult<NotificationSent> result = await Writes()
            .Send(new(Guid.Empty, "Title", "Body", null, null), CancellationToken.None);

        result.Message.Should().Be("user_id is required.");
    }

    [Fact]
    public async Task Send_UnknownUser_IsNotFoundAndPublishesNothing()
    {
        WriteResult<NotificationSent> result = await Writes()
            .Send(new(Guid.NewGuid(), "Title", "Body", null, null), CancellationToken.None);

        result.Status.Should().Be(WriteStatus.NotFound);
        result.Message.Should().Be("User not found.");
        _bus.Verify(value => value.PublishAsync(It.IsAny<UserNotifiedEvent>()), Times.Never);
    }

    [Fact]
    public async Task Send_KnownUserWithoutASocket_PublishesToThatUserWithTheRouteAndReportsNotConnected()
    {
        WriteResult<NotificationSent> result = await Writes()
            .Send(
                new(Known, "Ready", "Your film is ready", "success", "/movie/1"),
                CancellationToken.None
            );

        result.Data!.Connected.Should().BeFalse();
        result.Data.Type.Should().Be("success");
        _bus.Verify(value =>
            value.PublishAsync(
                It.Is<UserNotifiedEvent>(sent => sent.UserId == Known && sent.Route == "/movie/1")
            )
        );
    }
}
