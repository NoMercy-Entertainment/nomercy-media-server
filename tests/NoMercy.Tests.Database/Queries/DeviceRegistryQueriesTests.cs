// -----------------------------------------------------------------------------
//  Copyright (c) 2024-present NoMercy Entertainment. All rights reserved.
//
//  This file is part of NoMercy MediaServer, source-available software (NOT open
//  source). Personal use and contributions are welcome; distribution, resale,
//  relicensing, and commercial exploitation are prohibited without explicit
//  written consent. See LICENSE for full terms. Distributed WITHOUT ANY WARRANTY.
//  SPDX-License-Identifier: LicenseRef-NoMercy-Proprietary
// -----------------------------------------------------------------------------

using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using NoMercy.Database;
using NoMercy.Database.Models.Users;
using NoMercy.Database.Queries.Devices;

namespace NoMercy.Tests.Database.Queries;

public sealed class DeviceRegistryQueriesTests
{
    private readonly User _owner = new()
    {
        Id = Guid.NewGuid(),
        Name = "Example",
        Email = "owner@example.com",
    };

    private Device Sample() =>
        new()
        {
            DeviceId = "sample",
            OwnerUserId = _owner.Id,
            Type = "browser",
            Name = "Example browser",
        };

    [Fact]
    public async Task New_device_is_visible_to_its_owner_after_save()
    {
        using InMemoryMedia media = new(_owner);
        await using MediaContext context = media.CreateDbContext();
        Device row = Sample();
        DeviceRegistryQueries.Add(context, row);
        await context.SaveChangesAsync();
        Device? stored = await DeviceRegistryQueries.FindOwnedAsync(
            context,
            row.DeviceId,
            _owner.Id
        );
        stored?.Id.Should().Be(row.Id);
        stored.Should().NotBeNull();
    }

    [Fact]
    public async Task Last_seen_is_saved_in_utc()
    {
        Device row = Sample();
        using InMemoryMedia media = new(_owner, row);
        await using MediaContext context = media.CreateDbContext();
        DateTimeOffset seen = new(2025, 2, 1, 1, 0, 0, TimeSpan.FromHours(1));
        (await DeviceRegistryQueries.SeenAsync(context, row.DeviceId, seen)).Should().Be(1);
        (await context.Devices.AsNoTracking().SingleAsync()).LastSeen.Should().Be(seen.UtcDateTime);
    }

    [Fact]
    public async Task Acknowledgment_only_affects_displayed_notices_of_the_owner()
    {
        DeviceDropNotice first = new()
        {
            UserId = _owner.Id,
            DeviceName = "First",
            Reason = "manual",
        };
        DeviceDropNotice second = new()
        {
            UserId = _owner.Id,
            DeviceName = "Second",
            Reason = "manual",
        };
        using InMemoryMedia media = new(_owner, first, second);
        await using MediaContext context = media.CreateDbContext();
        (await DeviceNoticeQueries.AcknowledgeAsync(context, Guid.NewGuid(), [first.Id]))
            .Should()
            .Be(0);
        (await DeviceNoticeQueries.AcknowledgeAsync(context, _owner.Id, [first.Id])).Should().Be(1);
        (await DeviceNoticeQueries.PendingAsync(context, _owner.Id))
            .Single()
            .Id.Should()
            .Be(second.Id);
    }
}
