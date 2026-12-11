using FluentAssertions;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using NoMercy.Database;
using NoMercy.Database.Models.Users;

namespace NoMercy.Tests.Database.Migrations;

[Trait("Category", "Integration")]
public class AddDeviceTypedCapabilitiesMigrationTests : IDisposable
{
    private const string PreviousMigration = "20261206031517_BackfillUserAllLibraries";

    private static readonly Guid Owner = Guid.Parse("00000000-0000-4000-8000-000000000001");

    private readonly string _databasePath = Path.Combine(
        Path.GetTempPath(),
        $"nm_device_typed_capabilities_migration_{Guid.NewGuid():N}.db"
    );

    private sealed record OldRow(
        string Id,
        string DeviceId,
        string Name,
        string Type,
        string? LanIp,
        int? LanPort
    );

    // One row per old client_type the apps send today (web app, cast, kmp, iOS) plus an unknown one.
    private static readonly OldRow[] OldRows =
    [
        new("01JAAAAAAAAAAAAAAAAAAAAAA1", "web-device-1", "Chrome on Linux", "web", null, null),
        new(
            "01JAAAAAAAAAAAAAAAAAAAAAA2",
            "tv-device-2",
            "Living room TV",
            "tv",
            "192.168.2.21",
            7700
        ),
        new("01JAAAAAAAAAAAAAAAAAAAAAA3", "ios-device-3", "iPhone", "ios", null, null),
        new(
            "01JAAAAAAAAAAAAAAAAAAAAAA4",
            "speaker-device-4",
            "Kitchen",
            "speaker",
            "192.168.2.50",
            7700
        ),
        new("01JAAAAAAAAAAAAAAAAAAAAAA5", "odd-device-5", "Odd", "Fridge", null, null),
    ];

    public void Dispose()
    {
        // Pooled handles keep the file locked on Windows past Dispose().
        SqliteConnection.ClearAllPools();

        if (File.Exists(_databasePath))
            File.Delete(_databasePath);

        GC.SuppressFinalize(this);
    }

    private MediaContext OpenContext()
    {
        DbContextOptionsBuilder<MediaContext> builder = new();
        builder.UseSqlite($"Data Source={_databasePath}");

        return new(builder.Options);
    }

    private async Task SeedOldShapeAsync()
    {
        await using MediaContext old = OpenContext();
        await old.GetService<IMigrator>().MigrateAsync(PreviousMigration);
        await old.Database.ExecuteSqlRawAsync("PRAGMA foreign_keys = OFF");

        foreach (OldRow row in OldRows)
            await old.Database.ExecuteSqlAsync(
                $"""
                INSERT INTO Devices (Id, DeviceId, Browser, Os, Device, Type, Name, Version, Ip, IsActive, OwnerUserId, LanIp, LanPort, CreatedAt, UpdatedAt)
                VALUES ({row.Id}, {row.DeviceId}, '', '', '', {row.Type}, {row.Name}, '1.0', '', 1, {Owner}, {row.LanIp}, {row.LanPort}, '2026-01-01 00:00:00', '2026-01-01 00:00:00')
                """
            );
    }

    [Fact]
    public async Task Every_old_device_row_keeps_its_ids_name_owner_and_lan_after_the_upgrade()
    {
        await SeedOldShapeAsync();

        await using (MediaContext upgrade = OpenContext())
            await upgrade.Database.MigrateAsync();

        await using MediaContext read = OpenContext();
        List<Device> rows = await read
            .Devices.AsNoTracking()
            .OrderBy(device => device.DeviceId)
            .ToListAsync();

        rows.Should().HaveCount(OldRows.Length);
        int equal = OldRows.Count(old =>
            rows.Any(row =>
                row.Id.ToString() == old.Id
                && row.DeviceId == old.DeviceId
                && row.Name == old.Name
                && row.OwnerUserId == Owner
                && row.Type == old.Type
                && row.LanIp == old.LanIp
                && row.LanPort == old.LanPort
            )
        );
        equal
            .Should()
            .Be(OldRows.Length, $"{equal} of {OldRows.Length} rows are equal field by field");
    }

    [Theory]
    [InlineData("web-device-1", "web", new[] { "music", "video" })]
    [InlineData("tv-device-2", "tv", new[] { "music", "video" })]
    [InlineData("ios-device-3", "phone", new[] { "music", "video" })]
    [InlineData("speaker-device-4", "speaker", new[] { "music" })]
    [InlineData("odd-device-5", "fridge", new[] { "music", "video" })]
    public async Task The_kind_and_kinds_are_filled_once_from_the_old_type(
        string deviceId,
        string kind,
        string[] kinds
    )
    {
        await SeedOldShapeAsync();

        await using (MediaContext upgrade = OpenContext())
            await upgrade.Database.MigrateAsync();

        await using MediaContext read = OpenContext();
        Device row = await read
            .Devices.AsNoTracking()
            .SingleAsync(device => device.DeviceId == deviceId);

        row.Kind.Should().Be(kind);
        row.Kinds.Should().Equal(kinds);
        row.LastSeen.Should().BeNull("an old client never sent device.hello");
    }
}
