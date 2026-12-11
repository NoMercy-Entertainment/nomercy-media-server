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
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using NoMercy.Realtime;
using NoMercy.Realtime.Features;
using NoMercy.Rune;
using Xunit;

namespace NoMercy.Tests.Realtime.Features;

/// <summary>A scan that reports every item sends one change per kind per window, never one per item.</summary>
[Trait("Category", "Unit")]
public sealed class CoalescedChangesTests
{
    private const string Me = "00000000-0000-4000-8000-000000000001";
    private const string Other = "00000000-0000-4000-8000-000000000002";
    private static readonly TimeSpan Window = TimeSpan.FromSeconds(10);

    private readonly FakeTimeProvider _time = new();
    private readonly Sent _sent = new();
    private readonly CoalescedChanges _changes;

    public CoalescedChangesTests() =>
        _changes = new(
            _sent,
            new RealtimeOptions { Changes = new() { Window = Window } },
            _time,
            NullLogger<CoalescedChanges>.Instance
        );

    [Fact]
    public async Task The_first_change_of_a_kind_goes_out_at_once()
    {
        await _changes.ToEveryone(Kind("Library"));

        _sent.ToAll.Should().Equal("Library");
    }

    [Fact]
    public async Task Two_hundred_changes_of_one_kind_in_a_window_are_two_events()
    {
        for (int item = 0; item < 200; item++)
            await _changes.ToEveryone(Kind("Library"));

        _sent.ToAll.Should().Equal("Library");

        _time.Advance(Window);

        _sent.ToAll.Should().Equal("Library", "Library");
    }

    [Fact]
    public async Task A_quiet_window_sends_nothing_more_and_the_next_change_goes_out_at_once()
    {
        await _changes.ToEveryone(Kind("Library"));
        _time.Advance(Window);
        _time.Advance(Window);

        _sent.ToAll.Should().Equal("Library");

        await _changes.ToEveryone(Kind("Library"));

        _sent.ToAll.Should().Equal("Library", "Library");
    }

    [Fact]
    public async Task A_scan_longer_than_one_window_sends_one_event_per_window()
    {
        await _changes.ToEveryone(Kind("Library"));

        for (int window = 0; window < 3; window++)
        {
            await _changes.ToEveryone(Kind("Library"));
            await _changes.ToEveryone(Kind("Library"));
            _time.Advance(Window);
        }

        _sent.ToAll.Should().HaveCount(4);
    }

    [Fact]
    public async Task Another_kind_and_another_user_each_have_their_own_window()
    {
        await _changes.ToEveryone(Kind("Library"));
        await _changes.ToEveryone(Kind("ActivityLog"));
        await _changes.ToUser(Me, Kind("VideoLike"));
        await _changes.ToUser(Me, Kind("VideoLike"));
        await _changes.ToUser(Other, Kind("VideoLike"));

        _sent.ToAll.Should().Equal("Library", "ActivityLog");
        _sent.ToUsers.Should().Equal((Me, "VideoLike"), (Other, "VideoLike"));
    }

    [Fact]
    public async Task A_change_that_names_its_items_is_never_held_back()
    {
        Change named = new() { Updated = ["movie/1"], Changed = ["Library"] };

        await _changes.ToEveryone(named);
        await _changes.ToEveryone(named);

        _sent.Whole.Should().Equal(named, named);
    }

    private static Change Kind(string name) => new() { Changed = [name] };

    private sealed class Sent : IChangePublisher
    {
        public List<string> ToAll { get; } = [];
        public List<(string User, string Kind)> ToUsers { get; } = [];
        public List<Change> Whole { get; } = [];

        public Task ToUser(string userId, Change change)
        {
            ToUsers.AddRange((change.Changed ?? []).Select(kind => (userId, kind)));

            return Task.CompletedTask;
        }

        public Task ToEveryone(Change change)
        {
            Whole.Add(change);
            ToAll.AddRange(change.Changed ?? []);

            return Task.CompletedTask;
        }
    }
}
