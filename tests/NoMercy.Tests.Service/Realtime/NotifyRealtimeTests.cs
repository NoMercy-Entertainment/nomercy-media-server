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
using NoMercy.Networking.Dto;
using NoMercy.Realtime;
using NoMercy.Service.Realtime;

namespace NoMercy.Tests.Service.Realtime;

[Trait("Category", "Unit")]
public sealed class NotifyRealtimeTests
{
    private static readonly Guid Owner = Guid.Parse("00000000-0000-4000-8000-000000000001");

    private readonly InMemoryEventBus _bus = new();
    private readonly Mock<IRealtimePublisher> _realtime = new();

    private static UserNotifiedEvent Notified(Guid? userId) =>
        new()
        {
            Title = "Ready",
            Message = "The movie is ready",
            Type = "success",
            UserId = userId,
            Route = "/movie/1",
            TitleKey = "notify.ready.title",
            MessageKey = "notify.ready.message",
            Args = ["1"],
        };

    private static bool IsTheNotice(object? payload) =>
        payload is NotifyDto
        {
            Title: "Ready",
            Message: "The movie is ready",
            Type: "success",
            Route: "/movie/1",
            TitleKey: "notify.ready.title",
            MessageKey: "notify.ready.message",
        } dto
        && dto.Args!.SequenceEqual(["1"]);

    [Fact]
    public async Task ANotificationForOneUser_GoesToThatUsersRoomAsNotify()
    {
        using NotifyRealtime handler = new(_bus, _realtime.Object);

        await _bus.PublishAsync(Notified(Owner));

        _realtime.Verify(
            realtime => realtime.ToUser(Owner, "Notify", It.Is<object?>(p => IsTheNotice(p))),
            Times.Once
        );
        _realtime.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task ABroadcastNotification_GoesToEveryoneAsNotify()
    {
        using NotifyRealtime handler = new(_bus, _realtime.Object);

        await _bus.PublishAsync(Notified(null));

        _realtime.Verify(
            realtime => realtime.ToEveryone("Notify", It.Is<object?>(p => IsTheNotice(p))),
            Times.Once
        );
        _realtime.VerifyNoOtherCalls();
    }
}
