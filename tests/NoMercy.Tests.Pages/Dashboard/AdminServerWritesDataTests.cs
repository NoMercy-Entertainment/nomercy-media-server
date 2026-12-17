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
using NoMercy.Authorization;
using NoMercy.Database.Models.Common;
using NoMercy.Pages.Dashboard;
using NoMercy.Pages.Dashboard.Actions;
using NoMercy.Rune;
using Xunit;

namespace NoMercy.Tests.Pages.Dashboard;

[Trait("Category", "Unit")]
public sealed class AdminServerWritesDataTests
{
    private static readonly CancellationToken Any = It.IsAny<CancellationToken>();

    private sealed class StoredSettings : IConfigurationWrites
    {
        public ServerSettings Now { get; private set; } = new() { Name = "Old name" };

        public Task<ServerSettings> Read(CancellationToken ct) => Task.FromResult(Now);

        public Task<WriteResult<bool>> Save(
            Guid userId,
            ServerSettings settings,
            CancellationToken ct
        )
        {
            Now = settings;
            return Task.FromResult(WriteResult<bool>.Done(false, "saved"));
        }
    }

    [Fact]
    public async Task Save_NewServerName_TheSettingsSlotShowsItAndEveryoneHearsConfiguration()
    {
        RecordingPublisher publisher = new();
        ConfigurationPageController page = new(new StoredSettings())
        {
            ControllerContext = DashboardPages.As(publisher, MediaPermissionKeys.ServerConfigure),
        };

        await page.Save(new() { Name = "Living room server" });

        System
            .Text.Json.JsonSerializer.Serialize(await page.Settings())
            .Should()
            .Contain("Living room server");
        publisher.Sent<Configuration>().Should().BeTrue();
    }

    [Fact]
    public async Task Save_NewServerName_TellsEveryoneNotOnlyTheSavingUser()
    {
        Mock<IChangePublisher> publisher = new();
        publisher.Setup(value => value.ToEveryone(It.IsAny<Change>())).Returns(Task.CompletedTask);
        ConfigurationPageController page = new(new StoredSettings())
        {
            ControllerContext = DashboardPages.As(
                publisher.Object,
                MediaPermissionKeys.ServerConfigure
            ),
        };

        await page.Save(new() { Name = "Living room server" });

        publisher.Verify(
            value =>
                value.ToEveryone(It.Is<Change>(c => c.Changed!.Contains(nameof(Configuration)))),
            Times.Once
        );
        publisher.Verify(
            value => value.ToUser(It.IsAny<string>(), It.IsAny<Change>()),
            Times.Never
        );
    }

    [Fact]
    public async Task RunBenchmark_Started_TellsEveryoneBenchmarkFacts()
    {
        Mock<IServerStatus> status = new();
        status.Setup(value => value.RunBenchmark(Any)).ReturnsAsync(WriteResult<int>.Done(1, "ok"));
        Mock<IChangePublisher> publisher = new();
        publisher.Setup(value => value.ToEveryone(It.IsAny<Change>())).Returns(Task.CompletedTask);
        SystemPageController page = new(status.Object, null!)
        {
            ControllerContext = DashboardPages.As(
                publisher.Object,
                MediaPermissionKeys.EncoderAdmin
            ),
        };

        await page.RunBenchmark();

        publisher.Verify(
            value =>
                value.ToEveryone(It.Is<Change>(c => c.Changed!.Contains(nameof(BenchmarkFacts)))),
            Times.Once
        );
        publisher.Verify(
            value => value.ToUser(It.IsAny<string>(), It.IsAny<Change>()),
            Times.Never
        );
    }

    [Fact]
    public async Task Cleanup_Done_TellsEveryoneUsageReport()
    {
        Mock<IStorageUsage> usage = new();
        usage
            .Setup(value => value.Cleanup(false, Any))
            .ReturnsAsync(WriteResult<long>.Done(5, "ok"));
        Mock<IChangePublisher> publisher = new();
        publisher.Setup(value => value.ToEveryone(It.IsAny<Change>())).Returns(Task.CompletedTask);
        StorageUsagePageController page = new(usage.Object)
        {
            ControllerContext = DashboardPages.As(
                publisher.Object,
                MediaPermissionKeys.StorageManage
            ),
        };

        await page.Cleanup(new());

        publisher.Verify(
            value => value.ToEveryone(It.Is<Change>(c => c.Changed!.Contains(nameof(UsageReport)))),
            Times.Once
        );
        publisher.Verify(
            value => value.ToUser(It.IsAny<string>(), It.IsAny<Change>()),
            Times.Never
        );
    }

    [Fact]
    public async Task Save_NewHour_TellsEveryoneUsageReportAndTheSettingsSlotShowsIt()
    {
        StorageSettingsPatch saved = new() { DatabaseHour = 4 };
        Mock<IStorageUsage> usage = new();
        usage.Setup(value => value.Settings()).Returns(() => saved);
        usage
            .Setup(value => value.Save(It.IsAny<Guid>(), It.IsAny<StorageSettingsPatch>(), Any))
            .Callback<Guid, StorageSettingsPatch, CancellationToken>((_, patch, _) => saved = patch)
            .ReturnsAsync(WriteResult<bool>.Done(false, "ok"));
        Mock<IChangePublisher> publisher = new();
        publisher.Setup(value => value.ToEveryone(It.IsAny<Change>())).Returns(Task.CompletedTask);
        StorageUsagePageController page = new(usage.Object)
        {
            ControllerContext = DashboardPages.As(
                publisher.Object,
                MediaPermissionKeys.StorageManage
            ),
        };

        await page.Save(new() { DatabaseHour = 23 });

        System.Text.Json.JsonSerializer.Serialize(page.Settings()).Should().Contain("23");
        publisher.Verify(
            value => value.ToEveryone(It.Is<Change>(c => c.Changed!.Contains(nameof(UsageReport)))),
            Times.Once
        );
    }
}
