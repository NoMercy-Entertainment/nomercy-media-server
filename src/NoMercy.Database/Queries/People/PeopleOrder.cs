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

namespace NoMercy.Database.Queries.People;

/// <summary>How today's clients sort a row of people; the people with a picture always come first.</summary>
public enum PeopleOrder
{
    /// <summary>By the order of the role; no order counts as 0, as the web page reads it.</summary>
    Role,

    /// <summary>By the path of the picture, the crew of a title on the web page.</summary>
    Picture,

    /// <summary>By name, the crew of a collection on the web page.</summary>
    Name,

    /// <summary>By the order of the role (none last), then by name, as the phone and TV app.</summary>
    RoleThenName,
}
