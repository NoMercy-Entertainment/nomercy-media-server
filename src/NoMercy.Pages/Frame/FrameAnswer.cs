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

using NoMercy.Rune;

namespace NoMercy.Pages.Frame;

// The app shell as data. Each app draws the sections its screen has room for:
// desktop navbar = "main", sidebar = the rest, profile menu = "profile";
// phone bottom bar = "main", flyout = the rest; TV side menu = "main" and "profile".
// Components names the kit bars this screen draws; a bar that is not named stays the app's own.

/// <summary>The whole frame for the user who asks. <see cref="Version"/> changes when anything in it changes.</summary>
public sealed record FrameAnswer(
    IReadOnlyList<FrameSection> Sections,
    IReadOnlyList<string> Routes,
    IReadOnlyList<string> Components,
    IReadOnlyList<string> UpdateOn,
    string Version,
    Translations? Words = null
);

/// <summary>One part of the frame, in its order. A title of null draws no heading.</summary>
public sealed record FrameSection(string Id, Text? Title, IReadOnlyList<FrameEntry> Entries);

/// <summary>One entry: what it says, its icon, and the relative route it opens.</summary>
/// <param name="Slot">Where a plugin entry asks to be drawn; null is a plain menu entry</param>
public sealed record FrameEntry(
    string Id,
    Text Title,
    string Icon,
    string Route,
    string? Slot = null
);
