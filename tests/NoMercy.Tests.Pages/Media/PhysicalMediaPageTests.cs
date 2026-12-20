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

using Microsoft.AspNetCore.Mvc;
using Moq;
using Newtonsoft.Json.Linq;
using NoMercy.Api.Controllers.V1.Dashboard.Media;
using NoMercy.Kit.Own;
using NoMercy.NmSystem.Dto;
using NoMercy.OpticalMedia.Drives;
using NoMercy.Pages.Media.Grids;
using Xunit;

namespace NoMercy.Tests.Pages.Media;

/// <summary>The physical media page holds the drives of the endpoint it sits beside.</summary>
[Trait("Category", "MediaPages")]
public class PhysicalMediaPageTests
{
    private static IDriveMonitor Monitor(params DiscDrive[] drives)
    {
        Mock<IDriveMonitor> monitor = new();
        monitor.Setup(m => m.GetDrives()).Returns(drives);

        return monitor.Object;
    }

    private static readonly DiscDrive[] Two =
    [
        new("/dev/sr0/", "Made Up Disc", true, OpticalDiscType.Dvd),
        new("/dev/sr1/", null, false, OpticalDiscType.None),
    ];

    private static string PathOf(NMCard card) =>
        Uri.UnescapeDataString(card.Link![(card.Link!.IndexOf('=') + 1)..]);

    private static List<string> TodaysPaths(IDriveMonitor monitor)
    {
        OpticalMediaController old = new(
            null!,
            null!,
            monitor,
            null!,
            null!,
            null!,
            null!,
            null!,
            null!,
            null!,
            null!,
            null!,
            null!
        );
        OkObjectResult ok = Assert.IsType<OkObjectResult>(old.GetOpticalDrives());

        return [.. JArray.FromObject(ok.Value!).Select(drive => (string)drive["path"]!)];
    }

    [Fact]
    public void Drives_HoldsTheDrivesOfTodaysEndpoint()
    {
        IDriveMonitor monitor = Monitor(Two);
        List<string> today = TodaysPaths(monitor);

        NMCarousel? row = new PhysicalMediaPageController(monitor).Drives();
        List<string> shown =
        [
            .. row!.Items.Select(item => PathOf(Assert.IsType<NMCard>(item.Props))),
        ];

        Assert.Equal("components.drives", row.Title?.Key);
        Assert.Equal(2, today.Count);
        Assert.Equal(today, shown);
    }

    [Fact]
    public void WithNoDrive_HasNoRowAndShowsTheEmptyState()
    {
        PhysicalMediaPageController page = new(Monitor());

        Assert.Null(page.Drives());
        Assert.NotNull(page.NothingToShow());
        Assert.Null(new PhysicalMediaPageController(Monitor(Two)).NothingToShow());
    }
}
