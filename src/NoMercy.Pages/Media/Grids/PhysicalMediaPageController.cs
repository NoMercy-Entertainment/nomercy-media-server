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

using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using NoMercy.Authorization;
using NoMercy.Kit.Own;
using NoMercy.OpticalMedia.Drives;
using NoMercy.Pages.Media.Cards;
using NoMercy.Rune;

namespace NoMercy.Pages.Media.Grids;

/// <summary>The optical drives of the server as a Rune page, beside today's GET /dashboard/optical/drives.</summary>
[Tags("Media")]
[Page("pages/physical-media")]
[Authorize(Policy = MediaPermissionKeys.OpticalUse)]
public class PhysicalMediaPageController(IDriveMonitor monitor) : MediaPage
{
    public const string NothingTitle = "library.discs.no_drives";
    public const string NothingMessage = "library.discs.no_drives_message";
    public const string DrivesTitle = "components.drives";

    // The drive list has no change sender yet: the drive monitor only feeds the DriveState hub event.
    // Kit type owed: drive-card path, label, open, has_disc, disc_type.
    [Slot]
    [UpdateOn(When.PageLoad)]
    [Words(DrivesTitle)]
    public NMCarousel? Drives()
    {
        IReadOnlyList<DiscDrive> found = monitor.GetDrives();

        return found.Count switch
        {
            0 => null,
            _ => new NMCarousel()
                .WithId("physical-media-drives")
                .WithTitle(new Text(DrivesTitle))
                .WithItems(found.Select(Card)),
        };
    }

    [Slot]
    [UpdateOn(When.PageLoad)]
    [Words(NothingTitle, NothingMessage)]
    public NMEmptyState? NothingToShow() =>
        monitor.GetDrives().Count switch
        {
            0 => new NMEmptyState()
                .WithTitle(NothingTitle)
                .WithMessage(NothingMessage)
                .WithIcon("disc"),
            _ => null,
        };

    // The path is the id, trimmed as the old answer trims it.
    private static IComponent Card(DiscDrive drive)
    {
        string path = drive.Path.TrimEnd(Path.DirectorySeparatorChar);

        return KitCards.Card(
            new PageCard
            {
                Kind = "drive",
                Id = path,
                Title = drive.Label ?? path,
                Link = $"/physical-media?drive={Uri.EscapeDataString(path)}",
                Subtitle = drive.HasDisc switch
                {
                    true => NoMercy.Rune.Words.Verbatim(
                        drive.DiscType.ToString().ToLowerInvariant()
                    ),
                    false => null,
                },
            }
        );
    }
}
