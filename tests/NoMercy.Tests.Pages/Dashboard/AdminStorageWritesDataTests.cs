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
using NoMercy.Authorization;
using NoMercy.Database.Models.Storage;
using NoMercy.Pages.Dashboard;
using NoMercy.Pages.Dashboard.Actions;
using NoMercy.Rune;
using Xunit;

namespace NoMercy.Tests.Pages.Dashboard;

[Trait("Category", "Unit")]
public sealed class AdminStorageWritesDataTests
{
    private const string DriverName = "Archive";
    private const string ReclaimablePart = "image_cache";
    private const long Reclaimable = 4096;
    private const int NewHour = 3;

    private sealed class StoredDrivers : IDriverWrites
    {
        private readonly List<DriverView> _held = [];

        public Task<IReadOnlyList<DriverView>> List(CancellationToken ct) =>
            Task.FromResult<IReadOnlyList<DriverView>>([.. _held]);

        public IReadOnlyList<string> Types() => ["local"];

        public Task<DriverView?> Find(Ulid id, CancellationToken ct) =>
            Task.FromResult(_held.FirstOrDefault(held => held.Id == id));

        public Task<WriteResult<DriverView>> Create(DriverInput input, CancellationToken ct)
        {
            DriverView made = Held(Ulid.NewUlid(), input.Name!);
            _held.Add(made);
            return Task.FromResult(WriteResult<DriverView>.Done(made, "Driver saved"));
        }

        public Task<WriteResult<DriverView>> Update(
            Ulid id,
            DriverInput input,
            CancellationToken ct
        ) => throw new NotSupportedException();

        public Task<WriteResult<DriverView>> UpdateCredentials(
            Ulid id,
            DriverSecret secret,
            CancellationToken ct
        ) => throw new NotSupportedException();

        public Task<WriteResult<bool>> Delete(Ulid id, CancellationToken ct)
        {
            _held.RemoveAll(held => held.Id == id);
            return Task.FromResult(WriteResult<bool>.Done(true, "Driver deleted"));
        }

        public static DriverView Held(Ulid id, string name) =>
            new(
                id,
                name,
                "local",
                null,
                false,
                false,
                0,
                DateTimeOffset.UnixEpoch,
                DateTimeOffset.UnixEpoch
            );

        public void Seed(DriverView view) => _held.Add(view);
    }

    private sealed class StoredUsage : IStorageUsage
    {
        private long _reclaimable = Reclaimable;
        private StorageSettingsPatch _settings = new() { DatabaseHour = 1 };

        public Task<UsageReport> Report(CancellationToken ct) =>
            Task.FromResult(
                new UsageReport([new(ReclaimablePart, "cache", 9000, _reclaimable)], null)
            );

        public StorageSettingsPatch Settings() => _settings;

        public Task<WriteResult<long>> Cleanup(bool includeHandMadeCopies, CancellationToken ct)
        {
            long freed = _reclaimable;
            _reclaimable = 0;
            return Task.FromResult(WriteResult<long>.Done(freed, "Cleaned"));
        }

        public Task<WriteResult<bool>> Save(
            Guid userId,
            StorageSettingsPatch settings,
            CancellationToken ct
        )
        {
            _settings = settings;
            return Task.FromResult(WriteResult<bool>.Done(true, "Saved"));
        }
    }

    private static StoragePageController DriversPage(
        StoredDrivers drivers,
        IChangePublisher publisher
    ) =>
        new(drivers)
        {
            ControllerContext = DashboardPages.As(
                publisher,
                MediaPermissionKeys.DriversRead,
                MediaPermissionKeys.DriversManage
            ),
        };

    private static StorageUsagePageController UsagePage(
        StoredUsage usage,
        IChangePublisher publisher
    ) =>
        new(usage)
        {
            ControllerContext = DashboardPages.As(publisher, MediaPermissionKeys.StorageManage),
        };

    [Fact]
    public async Task Save_ANewDriver_TheDriversSlotListsItAndDriverChangeGoesOut()
    {
        RecordingPublisher publisher = new();
        StoragePageController page = DriversPage(new(), publisher);

        await page.Save(new() { Name = DriverName, Type = "local" });

        DashboardPages.Column(await page.Drivers(null), "name").Should().Equal(DriverName);
        publisher.Sent<Driver>().Should().BeTrue(nameof(Driver));
    }

    [Fact]
    public async Task Act_DeleteOfADriver_TheDriversSlotNoLongerListsIt()
    {
        StoredDrivers drivers = new();
        Ulid doomed = Ulid.NewUlid();
        drivers.Seed(StoredDrivers.Held(doomed, "Doomed"));
        drivers.Seed(StoredDrivers.Held(Ulid.NewUlid(), DriverName));
        RecordingPublisher publisher = new();
        StoragePageController page = DriversPage(drivers, publisher);

        await page.Act(new() { RowId = $"driver_{doomed}", Action = StoragePageController.Delete });

        DashboardPages.Column(await page.Drivers(null), "name").Should().Equal(DriverName);
        publisher.Sent<Driver>().Should().BeTrue(nameof(Driver));
    }

    [Fact]
    public async Task Cleanup_OfTheReclaimableParts_ThePartsSlotShowsNothingLeftToFree()
    {
        RecordingPublisher publisher = new();
        StorageUsagePageController page = UsagePage(new(), publisher);
        string before = DashboardSlotReads.ById(await page.Parts(null), "reclaimable")[
            ReclaimablePart
        ];

        await page.Cleanup(new());

        string after = DashboardSlotReads.ById(await page.Parts(null), "reclaimable")[
            ReclaimablePart
        ];
        after.Should().NotBe(before);
        after.Should().Be("0");
        publisher.Sent<UsageReport>().Should().BeTrue(nameof(UsageReport));
    }

    [Fact]
    public async Task Save_ANewDatabaseHour_TheSettingsFormShowsItAndUsageReportGoesOut()
    {
        RecordingPublisher publisher = new();
        StorageUsagePageController page = UsagePage(new(), publisher);

        await page.Save(new() { DatabaseHour = NewHour });

        DashboardSlotReads
            .FieldValues(page.Settings())["database_hour"]
            .Should()
            .Be(NewHour.ToString());
        publisher.Sent<UsageReport>().Should().BeTrue(nameof(UsageReport));
    }
}
