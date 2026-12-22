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

using Microsoft.Extensions.Time.Testing;
using NoMercy.Realtime.Resync;
using NoMercy.Rune.Realtime;
using NoMercy.Tests.Realtime.Fakes;
using Xunit;

namespace NoMercy.Tests.Realtime.Resync;

[Trait("Category", "Unit")]
public sealed class VersionStoreTests
{
    private static VersionStore Store(int history = 3) =>
        VersionStores.CountingFromOne(new() { HistoryPerRoom = history });

    [Fact]
    public void A_server_that_started_again_numbers_a_room_above_everything_it_sent_before()
    {
        FakeTimeProvider time = new();
        VersionStore before = new(new(), time);
        before.Stamp(new() { Topic = "room-a", Event = "one" });
        Envelope last = before.Stamp(new() { Topic = "room-a", Event = "two" });
        time.Advance(TimeSpan.FromSeconds(1));

        VersionStore after = new(new(), time);
        Envelope first = after.Stamp(new() { Topic = "room-a", Event = "three" });

        first.Version.Should().BeGreaterThan(last.Version!.Value);
        after.Since("room-a", last.Version.Value).Reload.Should().BeTrue();
    }

    [Fact]
    public void Each_message_of_a_room_gets_the_next_version_of_that_room()
    {
        VersionStore store = Store();

        Envelope first = store.Stamp(new() { Topic = "room-a", Event = "changed" });
        Envelope second = store.Stamp(new() { Topic = "room-a", Event = "changed" });
        Envelope other = store.Stamp(new() { Topic = "room-b", Event = "changed" });

        first.Version.Should().Be(1);
        second.Version.Should().Be(2);
        other.Version.Should().Be(1);
    }

    [Fact]
    public void A_resync_answers_the_messages_after_the_version_the_client_saw()
    {
        VersionStore store = Store();
        store.Stamp(new() { Topic = "room-a", Event = "one" });
        store.Stamp(new() { Topic = "room-a", Event = "two" });
        store.Stamp(new() { Topic = "room-a", Event = "three" });

        RoomResync resync = store.Since("room-a", 1);

        resync.Reload.Should().BeFalse();
        resync.Envelopes.Select(envelope => envelope.Event).Should().Equal("two", "three");
    }

    [Fact]
    public void A_resync_asks_to_load_again_when_the_missed_messages_are_no_longer_kept()
    {
        VersionStore store = Store(history: 2);
        store.Stamp(new() { Topic = "room-a", Event = "one" });
        store.Stamp(new() { Topic = "room-a", Event = "two" });
        store.Stamp(new() { Topic = "room-a", Event = "three" });
        store.Stamp(new() { Topic = "room-a", Event = "four" });

        RoomResync resync = store.Since("room-a", 1);

        resync.Reload.Should().BeTrue();
        resync.Envelopes.Should().BeEmpty();
    }

    [Fact]
    public void A_client_that_saw_everything_gets_nothing()
    {
        VersionStore store = Store();
        store.Stamp(new() { Topic = "room-a", Event = "one" });

        RoomResync resync = store.Since("room-a", 1);

        resync.Reload.Should().BeFalse();
        resync.Envelopes.Should().BeEmpty();
    }

    [Fact]
    public void A_client_ahead_of_the_server_loads_again_because_the_server_restarted()
    {
        RoomResync resync = Store().Since("room-a", 9);

        resync.Reload.Should().BeTrue();
    }
}
