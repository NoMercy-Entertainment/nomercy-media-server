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

namespace NoMercy.Pages.Dashboard.Actions;

/// <summary>One action a table row offers: it runs on the id of the row and needs one right. <paramref name="Applies"/> hides it on rows it does not fit.</summary>
public sealed record RowAction<T>(
    string Key,
    string Label,
    string Right,
    Func<string, CancellationToken, Task> Run,
    Func<T, bool>? Applies = null
);
