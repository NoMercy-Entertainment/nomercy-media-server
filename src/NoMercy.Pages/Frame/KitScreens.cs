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

using NoMercy.Kit.Own;
using NoMercy.Rune;

namespace NoMercy.Pages.Frame;

/// <summary>
/// The screen classes a kit component has a case for. A component goes only to those screens;
/// any other screen keeps the component the app draws itself.
/// </summary>
public static class KitScreens
{
    // Counted from the kit definitions at ca867f10. A component that is not here has a case for every screen.
    private static readonly Dictionary<string, Screen[]> Limited = new()
    {
        [nameof(NMTvMenu)] = [Screen.Tv],
        [nameof(NMHero)] = [Screen.Tv],
        [nameof(NMNavbar)] = [Screen.Desktop],
        [nameof(NMSidebar)] = [Screen.Desktop],
        [nameof(NMBottomBar)] = [Screen.Phone],
        [nameof(NMProfileMenu)] = [Screen.Desktop, Screen.Phone],
        [nameof(NMActivityFilter)] = [Screen.Desktop, Screen.Phone, Screen.Tablet, Screen.Tv],
        [nameof(NMActivityItem)] = [Screen.Desktop, Screen.Phone, Screen.Tablet, Screen.Tv],
        [nameof(NMJobItem)] = [Screen.Desktop, Screen.Phone, Screen.Tv],
    };

    // The bars of the frame, in the order an app lays them out.
    private static readonly string[] FrameBars =
    [
        nameof(NMNavbar),
        nameof(NMSidebar),
        nameof(NMBottomBar),
        nameof(NMTvMenu),
    ];

    /// <summary>Has this component a case for this screen?</summary>
    public static bool Has(string component, Screen screen) =>
        !Limited.TryGetValue(component, out Screen[]? screens) || screens.Contains(screen);

    /// <summary>The frame bars an app of this screen draws from the kit. Empty: the app draws its own frame.</summary>
    public static IReadOnlyList<string> FrameOf(Screen screen) =>
        [.. FrameBars.Where(bar => Limited[bar].Contains(screen))];
}
