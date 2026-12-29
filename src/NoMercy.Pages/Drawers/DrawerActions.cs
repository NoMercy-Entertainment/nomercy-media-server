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
using NoMercy.Rune;

namespace NoMercy.Pages.Drawers;

/// <summary>
/// The two actions that open and shut a drawer. The target is the id the server gave the NMDrawer;
/// the client's drawer host keeps the open state by that id.
/// </summary>
public static class DrawerActions
{
    public const string OpenKind = "openDrawer";
    public const string CloseKind = "closeDrawer";
    public const string OpenId = "open-drawer";
    public const string CloseId = "close-drawer";

    /// <summary>
    /// The id the engine gives a drawer that is the top component of a default slot:
    /// the page link, the slot name, then the name the page gave it with WithId.
    /// </summary>
    public static string IdOf<TPage>(string slot, string name, params object[] ids)
        where TPage : PageController => $"{PageLink.Of<TPage>(ids).OriginalString}/{slot}#{name}";

    public static UiAction Open(string drawerId) => Of(OpenId, OpenKind, drawerId);

    public static UiAction Close(string drawerId) => Of(CloseId, CloseKind, drawerId);

    /// <summary>The icon of the close button, the same on every drawer.</summary>
    public static NMIcon CloseIcon() => new NMIcon().WithName("cross");

    private static UiAction Of(string id, string kind, string drawerId) =>
        new()
        {
            Id = id,
            Action = new() { Kind = kind, Target = drawerId },
        };
}
