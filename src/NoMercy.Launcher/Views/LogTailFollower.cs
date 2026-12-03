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

namespace NoMercy.Launcher.Views;

/// <summary>
/// Decides whether a log list stays pinned to its newest line. Scrolling up releases the pin;
/// reaching the bottom pins it again; new lines alone change nothing.
/// </summary>
internal sealed class LogTailFollower
{
    private const double BottomTolerance = 4;

    public bool Following { get; private set; } = true;

    public void OnScrolled(
        double offsetDelta,
        double extentDelta,
        double offset,
        double viewport,
        double extent
    )
    {
        if (IsAtBottom(offset, viewport, extent))
            Following = true;
        else if (offsetDelta < 0)
            Following = false;
    }

    public static bool IsAtBottom(double offset, double viewport, double extent) =>
        offset + viewport >= extent - BottomTolerance;
}
