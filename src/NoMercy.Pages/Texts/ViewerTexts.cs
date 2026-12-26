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

namespace NoMercy.Pages.Texts;

/// <summary>The words in the language of one viewer, for a place of a component that takes data and no key.</summary>
public sealed class ViewerTexts(IPageTexts texts, string language)
{
    /// <summary>The text of this key; a key without a text shows as itself.</summary>
    public string Of(string key) => texts.TextOf(key, language) ?? key;
}
