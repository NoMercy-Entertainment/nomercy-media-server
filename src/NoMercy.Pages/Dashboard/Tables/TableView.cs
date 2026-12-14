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

namespace NoMercy.Pages.Dashboard.Tables;

/// <summary>What a table is apart from its rows: the right to read it, its columns, its row key, its first order and the actions it offers.</summary>
public sealed record TableView<T>(
    string Right,
    IReadOnlyList<Column<T>> Columns,
    Func<T, object> Key,
    TableSort Fallback,
    params string[] Offer
);
