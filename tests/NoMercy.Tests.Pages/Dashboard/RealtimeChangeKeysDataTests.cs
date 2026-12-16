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
using NoMercy.Events;
using NoMercy.Events.Encoding;
using NoMercy.Kit.Own;
using NoMercy.NmSystem.Dto;
using NoMercy.OpticalMedia.Drives;
using NoMercy.Pages.Dashboard.Actions;
using NoMercy.Pages.Dashboard.Admin;
using NoMercy.Pages.Dashboard.Changes;
using NoMercy.Rune;
using Xunit;

namespace NoMercy.Tests.Pages.Dashboard;

[Trait("Category", "Unit")]
public sealed class RealtimeChangeKeysDataTests
{
    private const string DrivePath = "/dev/sr0";

    private sealed class OneTrayDrive : IDriveMonitor, IRipperWrites
    {
        private bool _hasDisc = true;

        public IReadOnlyList<DiscDrive> GetDrives() =>
            [new(DrivePath, "DISC_ONE", _hasDisc, OpticalDiscType.BluRay)];

        public IAsyncEnumerable<DriveEvent> MonitorAsync(CancellationToken ct) =>
            throw new NotSupportedException();

        public WriteResult<string> OpenTray(string drivePath)
        {
            _hasDisc = false;
            return WriteResult<string>.Done(drivePath, "Tray opened");
        }

        public WriteResult<string> CloseTray(string drivePath) => throw new NotSupportedException();

        public Task<WriteResult<string>> Rip(RipChoice choice, CancellationToken ct) =>
            throw new NotSupportedException();
    }

    [Fact]
    public async Task Act_OpenTheTray_TheDrivesSlotShowsTheDriveWithoutADiscAndDiscDriveGoesOut()
    {
        OneTrayDrive tray = new();
        RecordingPublisher publisher = new();
        IChangePublisher changes = publisher;
        RipperPageController page = new(tray, tray, Mock.Of<IRipperDiscs>())
        {
            ControllerContext = DashboardPages.As(
                changes,
                MediaPermissionKeys.OpticalUse,
                MediaPermissionKeys.OpticalManage
            ),
        };
        DashboardPages.Column(await page.Drives(null), "has_disc").Should().Equal("true");

        await page.Act(new() { RowId = "drive_" + DrivePath, Action = RipperPageController.Open });

        DashboardPages.Column(await page.Drives(null), "has_disc").Should().Equal("false");
        publisher.Sent<DiscDrive>().Should().BeTrue(nameof(DiscDrive));
    }

    [Fact]
    public async Task Constructor_AnEncodeReportsProgress_TheProgressChangeGoesOutOnce()
    {
        RecordingPublisher publisher = new();
        IChangePublisher sender = publisher;
        InMemoryEventBus bus = new();
        using DashboardChanges changes = new(bus, sender);

        await bus.PublishAsync(new EncodingProgressUpdatedEvent { JobId = 7, Percentage = 41.5 });

        publisher
            .Sent<EncodingProgressUpdatedEvent>()
            .Should()
            .BeTrue(nameof(EncodingProgressUpdatedEvent));
        publisher.Count.Should().Be(1);
    }
}
