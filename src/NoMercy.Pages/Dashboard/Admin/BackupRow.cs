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

namespace NoMercy.Pages.Dashboard.Admin;

/// <summary>One backup set of the server, raw: bytes and a UTC time.</summary>
public sealed record BackupRow(
    string Id,
    DateTime CreatedAt,
    string Reason,
    string ServerVersion,
    long SizeBytes,
    int DatabaseCount,
    int ConfigFileCount
);
