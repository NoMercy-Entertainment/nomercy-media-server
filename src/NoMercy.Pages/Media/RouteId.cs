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

namespace NoMercy.Pages.Media;

/// <summary>The id of a route, read as the number it names.</summary>
public static class RouteId
{
    // An id that is no number names nothing, as 0 does.
    public static int Number(string id) => int.TryParse(id, out int number) switch
    {
        true => number,
        false => 0,
    };
}
