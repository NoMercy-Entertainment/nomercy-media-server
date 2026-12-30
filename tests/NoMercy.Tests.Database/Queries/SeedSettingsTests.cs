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
using NoMercy.Database.Models.Common;
using NoMercy.Database.Queries.Settings;

namespace NoMercy.Tests.Database.Queries;

public sealed class SeedSettingsTests
{
    private const string Key = "sample";
    private const string Value = "first";

    [Fact]
    public async Task Marking_a_repair_done_updates_the_same_flag_when_it_exists()
    {
        using InMemoryApp app = new();
        await using AppDbContext context = app.CreateDbContext();
        await SeedSettings.MarkDoneAsync(context, flag: null, key: Key, ct: default);
        Configuration flag = await context.Configuration.SingleAsync();
        SeedSettings.IsDone(flag).Should().BeTrue();
        flag.Value = Value;
        await context.SaveChangesAsync();

        await SeedSettings.MarkDoneAsync(context, flag, Key, default);
        Configuration stored = await context.Configuration.AsNoTracking().SingleAsync();
        stored.Id.Should().Be(flag.Id);
        stored.Value.Should().Be("true");
    }

    [Fact]
    public async Task Adding_a_flag_waits_for_the_callers_save()
    {
        using InMemoryApp app = new();
        await using AppDbContext context = app.CreateDbContext();
        SeedSettings.Add(context, Key, Value);
        (await SeedSettings.ContainsAsync(context, Key)).Should().BeFalse();
        await context.SaveChangesAsync();
        (await ServerConfigurationQueries.GetValueAsync(context, Key, default)).Should().Be(Value);
    }

    [Fact]
    public async Task Clearing_a_failure_leaves_the_success_flag()
    {
        using InMemoryApp app = new();
        await using AppDbContext context = app.CreateDbContext();
        const string failed = "failed";
        SeedSettings.Add(context, Key, Value);
        SeedSettings.Add(context, failed, Value);
        await context.SaveChangesAsync();
        (await SeedSettings.DeleteAsync(context, failed)).Should().Be(1);
        (await context.Configuration.AsNoTracking().SingleAsync()).Key.Should().Be(Key);
    }

    [Fact]
    public async Task Config_seed_replaces_the_value_for_an_existing_key()
    {
        using InMemoryApp app = new();
        await using AppDbContext context = app.CreateDbContext();
        Configuration row = new() { Key = Key, Value = Value };
        await SeedSettings.StoreAsync(context, [row]);
        row.Value = "revised";
        await SeedSettings.StoreAsync(context, [row]);
        (await context.Configuration.AsNoTracking().SingleAsync()).Value.Should().Be(row.Value);
    }
}
