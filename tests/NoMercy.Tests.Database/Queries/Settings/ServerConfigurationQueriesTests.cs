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
using NoMercy.Database;
using NoMercy.Database.Models.Common;
using NoMercy.Database.Queries.Settings;

namespace NoMercy.Tests.Database.Queries.Settings;

public sealed class ServerConfigurationQueriesTests
{
    private const string Key = "example-state";

    [Theory]
    [InlineData("true", true)]
    [InlineData("false", false)]
    [InlineData("True", false)]
    [InlineData(null, false)]
    public async Task Enabled_flag_matches_the_stored_lowercase_value(string? value, bool expected)
    {
        using InMemoryApp database = new();
        await using AppDbContext context = database.CreateDbContext();
        await SaveValueAsync(context, value);

        bool enabled = await ServerConfigurationQueries.IsEnabledAsync(
            context,
            Key,
            CancellationToken.None
        );

        enabled.Should().Be(expected);
    }

    [Fact]
    public async Task A_missing_number_uses_the_caller_default_and_a_long_value_keeps_its_range()
    {
        using InMemoryApp database = new();
        await using AppDbContext context = database.CreateDbContext();

        int missing = await ServerConfigurationQueries.GetNumberAsync(
            context: context,
            key: Key,
            fallback: 1,
            ct: CancellationToken.None
        );
        await SaveValueAsync(context, "2147483648");
        long stored = await ServerConfigurationQueries.GetNumberAsync(
            context: context,
            key: Key,
            fallback: 0L,
            ct: CancellationToken.None
        );

        missing.Should().Be(1);
        stored.Should().Be(2147483648L);
    }

    private static async Task SaveValueAsync(AppDbContext context, string? value)
    {
        if (value is null)
            return;

        context.Configuration.Add(new Configuration { Key = Key, Value = value });
        await context.SaveChangesAsync();
    }
}
