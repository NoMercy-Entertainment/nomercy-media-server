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

using NoMercy.Database.Queries.Libraries;
using NoMercy.Rune;

namespace NoMercy.Pages.Media.Cards;

/// <summary>Who looks at an info hero: the screen in use and what the account may do with the title.</summary>
public sealed record HeroViewer(Screen Screen, bool CanManage, bool CanWriteHistory)
{
    /// <summary>The libraries a manager can put the title in; only the desktop page offers them.</summary>
    public IReadOnlyList<LibraryMenuRow> Libraries { get; init; } = [];

    /// <summary>Whether the page offers what only the menu of a manager on the desktop has.</summary>
    public bool ManagesOnDesktop => CanManage && Screen == Screen.Desktop;
}
