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
using NoMercy.NmSystem.Dto;
using NoMercy.OpticalMedia.Drives;
using NoMercy.OpticalMedia.Rip;
using NoMercy.Pages.Dashboard.Actions;
using NoMercyQueue.Core.Interfaces;
using Xunit;

namespace NoMercy.Tests.Api.Dashboard;

[Trait("Category", "Unit")]
public sealed class RipperWritesTests
{
    private const string DrivePath = "/dev/sr0";

    private static RipperWrites Writes(
        IReadOnlyList<DiscDrive> drives,
        Mock<IDriveTray>? tray = null,
        Mock<IJobDispatcher>? dispatcher = null
    )
    {
        Mock<IDriveMonitor> monitor = new();
        monitor.Setup(value => value.GetDrives()).Returns(drives);

        return new(
            monitor.Object,
            (tray ?? new()).Object,
            new Mock<IDiscRipPreparationService>().Object,
            (dispatcher ?? new()).Object
        );
    }

    private static RipChoice Choice(params int[] titles) =>
        new(DrivePath, titles, Ulid.NewUlid(), Ulid.NewUlid(), null, false);

    [Fact]
    public void OpenTray_TrayRefuses_IsBadRequestWithTheOldMessage()
    {
        Mock<IDriveTray> tray = new();
        tray.Setup(value => value.Open(DrivePath)).Returns(false);

        WriteResult<string> result = Writes([], tray).OpenTray(DrivePath);

        result.Status.Should().Be(WriteStatus.BadRequest);
        result.Message.Should().Be("Failed to open drive");
    }

    [Fact]
    public void CloseTray_TrayCloses_AnswersTheOldMessage()
    {
        Mock<IDriveTray> tray = new();
        tray.Setup(value => value.Close(DrivePath)).Returns(true);

        WriteResult<string> result = Writes([], tray).CloseTray(DrivePath);

        result.Message.Should().Be("Drive closed.");
    }

    [Fact]
    public async Task Rip_NoDiscInTheDrive_IsNotFoundAndNothingIsQueued()
    {
        Mock<IJobDispatcher> dispatcher = new();
        RipperWrites writes = Writes([new(DrivePath, null, false, OpticalDiscType.None)], null, dispatcher);

        WriteResult<string> result = await writes.Rip(Choice(1), CancellationToken.None);

        result.Status.Should().Be(WriteStatus.NotFound);
        result.Message.Should().Be($"No disc loaded in {DrivePath}");
        dispatcher.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task Rip_VideoDiscWithNoTitles_IsBadRequestWithTheOldMessage()
    {
        RipperWrites writes = Writes([new(DrivePath, "DISC_ONE", true, OpticalDiscType.BluRay)]);

        WriteResult<string> result = await writes.Rip(Choice(), CancellationToken.None);

        result.Message.Should().Be(RipperWrites.NoTitle);
    }
}
