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

namespace NoMercy.Authorization;

/// <summary>One named right. Sensitive reaches another user's data or the server's configuration. An add-on can be held without the rest of its level.</summary>
public sealed record MediaPermissionDefinition(
    string Key,
    string Category,
    MediaPermissionLevel Level,
    bool IsSensitive,
    bool IsAddOn
);
