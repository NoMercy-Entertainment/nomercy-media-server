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

using NoMercy.Database.Queries.Music;
using NoMercy.Kit.Own;
using NoMercy.Rune;

namespace NoMercy.Pages.Media.Music;

/// <summary>A row of music cards under a title, or nothing when there are none.</summary>
public static class MusicCarousels
{
    public static NMCarousel? From(string id, string title, IReadOnlyList<MusicCardRow> rows) =>
        rows.Count switch
        {
            0 => null,
            _ => new NMCarousel()
                .WithId(id)
                .WithTitle(new Text(title))
                .WithItems(rows.Select(MusicStartPageController.Card)),
        };
}
