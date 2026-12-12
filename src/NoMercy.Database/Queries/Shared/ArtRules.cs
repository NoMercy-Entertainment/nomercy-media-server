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

namespace NoMercy.Database.Queries.Shared;

/// <summary>The fixed values the card reads share: which image is a poster or a logo, and the language a card falls back to.</summary>
public static class ArtRules
{
    public const string PosterType = "poster";
    public const string LogoType = "logo";
    public const string FallbackLanguage = "en";
}
