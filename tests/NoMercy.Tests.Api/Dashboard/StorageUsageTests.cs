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
using Moq;
using NoMercy.Api.DashboardWrites;
using NoMercy.Api.Services;
using NoMercy.Pages.Dashboard.Actions;
using Xunit;

namespace NoMercy.Tests.Api.Dashboard;

[Trait("Category", "Unit")]
public sealed class StorageUsageTests
{
    private readonly Mock<IStorageReportService> _report = new();
    private readonly Mock<IStorageCleanupService> _cleanup = new();
    private readonly Mock<IStorageSettingsService> _settings = new();

    private StorageUsage Usage() => new(_report.Object, _cleanup.Object, _settings.Object);

    [Fact]
    public async Task Report_MapsEveryPartAndTheFreeDisk()
    {
        _report
            .Setup(value => value.ReadAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(new StorageReport([new("images", "cache", 100, 40)], 900));

        UsageReport report = await Usage().Report(CancellationToken.None);

        report
            .Parts.Should()
            .ContainSingle()
            .Which.Should()
            .Be(new UsagePart("images", "cache", 100, 40));
        report.FreeDiskBytes.Should().Be(900);
    }

    [Fact]
    public async Task Cleanup_AlreadyRunning_IsAConflict()
    {
        _cleanup
            .Setup(value => value.RunAsync(false, It.IsAny<CancellationToken>()))
            .ReturnsAsync((StorageCleanupResult?)null);

        WriteResult<long> result = await Usage().Cleanup(false, CancellationToken.None);

        result.Status.Should().Be(WriteStatus.Conflict);
        result.Message.Should().Be("A clean-up or the nightly maintenance is already running.");
    }

    [Fact]
    public async Task Cleanup_Finished_ReturnsTheBytesFreedAcrossParts()
    {
        _cleanup
            .Setup(value => value.RunAsync(true, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new StorageCleanupResult([new("images", 30), new("backups", 12)], 0));

        WriteResult<long> result = await Usage().Cleanup(true, CancellationToken.None);

        result.Data.Should().Be(42);
    }

    [Fact]
    public async Task Save_WithAProblem_IsRefusedWithThatProblem()
    {
        _settings
            .Setup(value => value.ApplyAsync(It.IsAny<StorageSettingsPatch>(), It.IsAny<Guid>()))
            .ReturnsAsync(new StorageSettingsChange(null, "Hour must be 0 to 23.", false));

        WriteResult<bool> result = await Usage()
            .Save(Guid.NewGuid(), new(), CancellationToken.None);

        result.Status.Should().Be(WriteStatus.BadRequest);
        result.Message.Should().Be("Hour must be 0 to 23.");
    }
}
