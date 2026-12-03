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
using Microsoft.Extensions.Time.Testing;
using NoMercy.Events;
using NoMercy.Events.Library;
using NoMercy.Networking.Dto;
using NoMercy.Networking.Messaging;
using NoMercy.Networking.Messaging.EventHandlers;
using Xunit;

namespace NoMercy.Tests.Events;

public class SignalRLibraryRefreshCoalescingTests
{
    private sealed class RecordingMessenger : IClientMessenger
    {
        public List<(string Name, string Key)> Sent { get; } = [];

        public Task SendToAll(string name, string endpoint, object? data = null)
        {
            lock (Sent)
                Sent.Add((name, string.Join("/", ((RefreshLibraryDto)data!).QueryKey)));
            return Task.CompletedTask;
        }

        public Task SendToModerators(string name, string endpoint, object? data = null) =>
            Task.CompletedTask;

        public Task SendTo(string name, string endpoint, Guid userId, object? data = null) =>
            Task.CompletedTask;

        public Task<int> SendToDevice(
            string name,
            string endpoint,
            Guid userId,
            string deviceId,
            object? data = null
        ) => Task.FromResult(0);

        public Task SendToOthers(
            string name,
            string endpoint,
            Guid userId,
            string excludedConnectionId,
            object? data = null
        ) => Task.CompletedTask;
    }

    private static readonly TimeSpan Window = TimeSpan.FromSeconds(2);

    private static SignalRLibraryRefreshEventHandler Build(
        InMemoryEventBus bus,
        RecordingMessenger messenger,
        FakeTimeProvider time
    ) => new(bus, messenger, new() { Window = Window }, time);

    [Fact]
    public async Task OnLibraryRefresh_ListsPublished_SendsLibrariesAndHome()
    {
        InMemoryEventBus bus = new();
        RecordingMessenger messenger = new();
        using SignalRLibraryRefreshEventHandler handler = Build(bus, messenger, new());

        await LibraryRefreshKeys.PublishListsAsync(bus);

        messenger.Sent.Select(s => s.Key).Should().Equal("libraries", "home");
        messenger.Sent.Should().OnlyContain(s => s.Name == "RefreshLibrary");
    }

    [Fact]
    public async Task OnLibraryRefresh_BurstOfOneKey_SendsFirstThenOneTrailing()
    {
        InMemoryEventBus bus = new();
        RecordingMessenger messenger = new();
        FakeTimeProvider time = new();
        using SignalRLibraryRefreshEventHandler handler = Build(bus, messenger, time);

        for (int i = 0; i < 25; i++)
            await bus.PublishAsync(new LibraryRefreshedEvent { QueryKey = ["libraries"] });

        messenger.Sent.Should().HaveCount(1);

        time.Advance(Window);

        messenger.Sent.Select(s => s.Key).Should().Equal("libraries", "libraries");
    }

    [Fact]
    public async Task OnLibraryRefresh_BurstOfTwoKeys_CoalescesEachKeyIndependently()
    {
        InMemoryEventBus bus = new();
        RecordingMessenger messenger = new();
        FakeTimeProvider time = new();
        using SignalRLibraryRefreshEventHandler handler = Build(bus, messenger, time);

        for (int i = 0; i < 10; i++)
        {
            await bus.PublishAsync(new LibraryRefreshedEvent { QueryKey = ["libraries"] });
            await bus.PublishAsync(new LibraryRefreshedEvent { QueryKey = ["home"] });
        }

        time.Advance(Window);

        messenger.Sent.Count(s => s.Key == "libraries").Should().Be(2);
        messenger.Sent.Count(s => s.Key == "home").Should().Be(2);
    }

    [Fact]
    public async Task OnLibraryRefresh_EventAfterWindow_SendsImmediatelyWithoutTrailing()
    {
        InMemoryEventBus bus = new();
        RecordingMessenger messenger = new();
        FakeTimeProvider time = new();
        using SignalRLibraryRefreshEventHandler handler = Build(bus, messenger, time);

        await bus.PublishAsync(new LibraryRefreshedEvent { QueryKey = ["home"] });
        time.Advance(Window + TimeSpan.FromMilliseconds(1));
        await bus.PublishAsync(new LibraryRefreshedEvent { QueryKey = ["home"] });
        time.Advance(Window + TimeSpan.FromMilliseconds(1));

        messenger.Sent.Should().HaveCount(2);
    }
}
