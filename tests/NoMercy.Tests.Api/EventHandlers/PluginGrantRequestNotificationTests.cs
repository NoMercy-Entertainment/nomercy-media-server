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
using NoMercy.Authorization;
using NoMercy.Database.Models.Users;
using NoMercy.Events;
using NoMercy.Events.Library;
using NoMercy.Events.Media;
using NoMercy.Events.Plugins;
using NoMercy.PluginSdk.Abstractions;
using NoMercy.PluginSdk.Capabilities;
using Xunit;

namespace NoMercy.Tests.Api.EventHandlers;

public sealed class PluginGrantRequestNotificationTests
{
    private static readonly Ulid PluginId = Ulid.NewUlid();

    private readonly InMemoryEventBus _bus = new();
    private readonly List<UserNotifiedEvent> _notices = [];
    private readonly List<LibraryRefreshedEvent> _refreshes = [];
    private readonly Guid _ownerId = Guid.NewGuid();

    private PluginGrantRequestEventHandler Build(bool withOwner = true)
    {
        Mock<IUserCache> users = new();
        users
            .SetupGet(cache => cache.Users)
            .Returns(
                withOwner switch
                {
                    true => [new User { Id = _ownerId, Owner = true }],
                    false => [],
                }
            );

        Mock<IPluginManifestSource> manifests = new();
        manifests
            .Setup(source => source.Find(PluginId))
            .Returns(
                new PluginInfo
                {
                    Id = PluginId,
                    Name = "Example plugin",
                    Description = "",
                    Version = new(1, 0, 0),
                    Status = PluginStatus.Active,
                }
            );

        _bus.Subscribe<UserNotifiedEvent>(
            (notice, _) =>
            {
                _notices.Add(notice);
                return Task.CompletedTask;
            }
        );
        _bus.Subscribe<LibraryRefreshedEvent>(
            (refresh, _) =>
            {
                _refreshes.Add(refresh);
                return Task.CompletedTask;
            }
        );

        return new(_bus, users.Object, manifests.Object);
    }

    private Task Request() =>
        _bus.PublishAsync(
            new PluginGrantRequestedEvent
            {
                PluginId = PluginId.ToString(),
                Kind = "player.source",
                Value = "radio.example",
            }
        );

    [Fact]
    public async Task ANewRequest_SendsTheOwnerOneNoticeWithTheAgreedWords()
    {
        using PluginGrantRequestEventHandler handler = Build();

        await Request();

        UserNotifiedEvent sent = Assert.Single(_notices);
        Assert.Equal("notifications.plugin_request.title", sent.TitleKey);
        Assert.Equal("notifications.plugin_request.message", sent.MessageKey);
        Assert.Equal(["Example plugin"], sent.Args);
        Assert.Equal("warning", sent.Type);
        Assert.Equal("/dashboard/plugins", sent.Route);
        Assert.Equal(_ownerId, sent.UserId);
    }

    [Fact]
    public async Task ANewRequest_TellsOpenDashboardsToRefreshThePendingList()
    {
        using PluginGrantRequestEventHandler handler = Build();

        await Request();

        LibraryRefreshedEvent refresh = Assert.Single(_refreshes);
        Assert.Equal(["dashboard", "plugins", "grants"], refresh.QueryKey);
    }

    [Fact]
    public async Task WithNoOwnerKnown_DashboardsStillRefresh()
    {
        using PluginGrantRequestEventHandler handler = Build(withOwner: false);

        await Request();

        Assert.Empty(_notices);
        Assert.Single(_refreshes);
    }
}
