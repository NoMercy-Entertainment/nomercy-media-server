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

using I18N.DotNet;
using NoMercy.NmSystem.Extensions;
using NoMercy.Rune;

namespace NoMercy.Api.Components;

/// <summary>
/// The texts of the server for the Rune pages. The engine finds the keys of a page and asks here;
/// the localizer of the request already holds the language the client asked for.
/// </summary>
public sealed class ServerTexts : IPageTexts
{
    public string? TextOf(string key, string language) =>
        LocalizationHelper.CurrentLocalizer.Localize(key);
}
