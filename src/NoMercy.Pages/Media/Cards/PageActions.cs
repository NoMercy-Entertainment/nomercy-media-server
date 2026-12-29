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

namespace NoMercy.Pages.Media.Cards;

/// <summary>What the viewer does with a page itself.</summary>
public static class PageActions
{
    /// <summary>The kind of the action that closes the page; a client that does not know it hides the button.</summary>
    public const string LeaveKind = "page.leave";
    public const string BackId = "back";
    public const string BackTitle = "common.back";

    /// <summary>The button that goes back to the page before; its page gives it the arrow it has today.</summary>
    [Words(BackTitle)]
    public static UiAction Back() =>
        new UiAction
        {
            Id = BackId,
            Action = new() { Kind = LeaveKind, Target = string.Empty },
        }.WithTitle(BackTitle);
}
