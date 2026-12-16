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

using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Newtonsoft.Json;
using NoMercy.Database;
using NoMercy.Database.Models.Users;
using NoMercy.Tests.Database.Queries.Budget;

namespace NoMercy.Tests.Pages.Golden;

/// <summary>An empty in-memory database for a context the pages read but the golden seed does not fill.</summary>
internal sealed class SeededFactory<TContext> : IDbContextFactory<TContext>
    where TContext : DbContext
{
    private readonly SqliteConnection _keepAlive = new("DataSource=:memory:");
    private readonly DbContextOptions<TContext> _options;

    public SeededFactory()
    {
        _keepAlive.Open();
        _options = new DbContextOptionsBuilder<TContext>().UseSqlite(_keepAlive).Options;
        using TContext context = CreateDbContext();
        context.Database.EnsureCreated();
    }

    public TContext CreateDbContext() =>
        (TContext)Activator.CreateInstance(typeof(TContext), _options)!;
}

internal static class SeededFactories
{
    public static readonly SeededFactory<QueueContext> Queue = new();
    public static readonly SeededFactory<AppDbContext> App = new();
}

/// <summary>The made-up databases the golden pages render from, beside the ones the page tests already share.</summary>
internal static class GoldenDatabases
{
    public static readonly Guid Visitor = Guid.Parse("00000000-0000-4000-8000-0000000000b2");
    public static readonly Ulid PhoneId = Ulid.Parse("01JZ00000000000000000000D1");
    public static readonly Ulid TelevisionId = Ulid.Parse("01JZ00000000000000000000D2");

    private static readonly DateTime FirstRow = new(2026, 12, 10, 19, 0, 0, DateTimeKind.Utc);

    /// <summary>Two people with a device each, and an activity log of every kind of start the dashboard shows.</summary>
    public static readonly BudgetDatabase Dashboard = new(
        movies: 2,
        shows: 1,
        extra: SeedDashboard
    );

    private static void SeedDashboard(MediaContext context)
    {
        context.Users.Add(
            new()
            {
                Id = Visitor,
                Name = "Other Person",
                Email = "other-person@example.com",
                Allowed = true,
            }
        );
        context.Devices.AddRange(
            new Device
            {
                Id = PhoneId,
                DeviceId = "device-0001",
                Name = "Phone",
                Type = "mobile",
                OwnerUserId = BudgetDatabase.Caller,
            },
            new Device
            {
                Id = TelevisionId,
                DeviceId = "device-0002",
                Name = "Television",
                CustomName = "Living Room",
                Type = "tv",
                OwnerUserId = Visitor,
            }
        );
        context.ActivityLogs.AddRange(ActivityRows());
    }

    private static IEnumerable<ActivityLog> ActivityRows()
    {
        yield return Row(
            1,
            ActivityCategory.Playback,
            "playback.stream_started",
            PhoneId,
            BudgetDatabase.Caller,
            new { method = "direct_play", reason = (string?)null }
        );
        yield return Row(
            2,
            ActivityCategory.Playback,
            "playback.stream_started",
            TelevisionId,
            Visitor,
            new { method = "transcode", reason = "video codec not supported by the device" }
        );
        yield return Row(
            3,
            ActivityCategory.Playback,
            "music.album_started",
            PhoneId,
            BudgetDatabase.Caller,
            new
            {
                media_type = "audio",
                list_type = "album",
                list_id = "album-1",
                first_track = "Track One",
            }
        );
        yield return Row(
            4,
            ActivityCategory.Playback,
            "music.playlist_started",
            PhoneId,
            BudgetDatabase.Caller,
            new
            {
                media_type = "audio",
                list_type = "playlist",
                list_id = "playlist-1",
                first_track = "Track Two",
            }
        );
        yield return Row(
            5,
            ActivityCategory.Playback,
            "music.radio_started",
            TelevisionId,
            Visitor,
            new
            {
                media_type = "audio",
                list_type = "radio",
                list_id = "radio-1",
                first_track = "Track Three",
            }
        );
        yield return Row(
            6,
            ActivityCategory.Library,
            "library.scan_started",
            null,
            null,
            new { library = "Films" }
        );
        yield return Row(
            7,
            ActivityCategory.Library,
            "library.scan_completed",
            null,
            null,
            new
            {
                library = "Films",
                items = 12,
                duration_seconds = 90,
            }
        );
    }

    private static ActivityLog Row(
        int minute,
        ActivityCategory category,
        string type,
        Ulid? device,
        Guid? user,
        object metadata
    ) =>
        new()
        {
            Category = category,
            Type = type,
            Time = FirstRow.AddMinutes(minute),
            DeviceId = device,
            UserId = user,
            Metadata = JsonConvert.SerializeObject(metadata),
        };
}
