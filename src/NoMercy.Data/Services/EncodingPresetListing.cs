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

using NoMercy.Database.Models.Media;
using NoMercy.Encoder.Profiles;

namespace NoMercy.Data.Services;

/// <summary>The list order of the preset library: built-in rank, then name, then id.</summary>
public static class EncodingPresetListing
{
    public static List<EncodingPreset> Page(
        IEnumerable<EncodingPreset> presets,
        int pageSize = 100,
        int pageIndex = 0
    )
    {
        if (pageSize <= 0)
            pageSize = 100;
        if (pageIndex < 0)
            pageIndex = 0;

        return presets
            .OrderBy(p => BuiltinPresets.ListRank(p.Name, p.IsBuiltIn))
            .ThenBy(p => p.Name, StringComparer.Ordinal)
            .ThenBy(p => p.Id)
            .Skip(pageIndex * pageSize)
            .Take(pageSize)
            .ToList();
    }
}
