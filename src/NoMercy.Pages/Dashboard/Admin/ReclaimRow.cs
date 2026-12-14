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

/// <summary>One title whose served copy leaves a source file to reclaim, raw: bytes and counts.</summary>
public sealed record ReclaimRow(
    string Id,
    string Title,
    string MediaType,
    string Folder,
    string ServedCopy,
    string Kind,
    int TargetCount,
    long ReclaimableBytes
);
