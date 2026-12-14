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

namespace NoMercy.Pages.Media.Cards;

/// <summary>Sets a field of a kit head only when the data has it.</summary>
public static class HeadOptional
{
    public static THead Set<THead>(THead head, string? value, Func<THead, string, THead> with) =>
        value switch
        {
            null => head,
            _ => with(head, value),
        };
}
