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

using NoMercy.Kit;

namespace NoMercy.Pages.Texts;

/// <summary>The words an app adds around a page: its question before a write, its trailer button, its menu bar.</summary>
public static class AppWords
{
    private static readonly string[] Own =
    [
        "common.cancel",
        "common.profile",
        "dashboard.jobs.fps",
        "dashboard.jobs.speed",
        "info.checking",
        "info.processing",
        "info.trailer_checking",
        "info.trailer_processing",
        "info.trailer_queued",
        "info.trailer_unavailable",
        "info.unavailable",
        "layout.desktop.main_navigation",
        "library.base.watch_trailer",
        "runeConfirm.accept",
        "runeConfirm.header",
    ];

    /// <summary>The words that travel with every page: those of the app and those the shared parts of the kit show.</summary>
    public static IReadOnlyList<string> Everywhere { get; } =
    [
        .. Own,
        .. KitWords.Keys,
    ];
}
