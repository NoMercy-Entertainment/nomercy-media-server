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

using NoMercy.Authorization;
using NoMercy.Kit.Own;
using NoMercy.Pages.Frame;
using NoMercy.Rune;
using Library = NoMercy.Database.Models.Libraries.Library;

namespace NoMercy.Pages.Media.Libraries;

/// <summary>A page about one library: a phone and a tablet draw the library pills above it.</summary>
public abstract class OneLibraryPage(IFrameFacts frame) : MediaPage
{
    [Slot(Order = AbovePageSlots)]
    [ShowFor(Screen.Phone, Screen.Tablet)]
    [UpdateOn<Library>]
    [Words("nav.libraries")]
    public Task<NMSectionTabs> Tabs(Ulid libraryId) =>
        LibraryTabs(frame, $"/libraries/{libraryId}");
}
