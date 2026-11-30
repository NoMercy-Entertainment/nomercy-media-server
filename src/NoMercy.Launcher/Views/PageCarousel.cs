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

using Avalonia.Controls;
using Avalonia.Input;

namespace NoMercy.Launcher.Views;

/// <summary>Holds the pages behind the rail.</summary>
public class PageCarousel : Carousel
{
    protected override Type StyleKeyOverride => typeof(Carousel);

    // Only the rail changes the page. The base turns a key a control ignored into a page change.
    protected override void OnKeyDown(KeyEventArgs e) { }
}
