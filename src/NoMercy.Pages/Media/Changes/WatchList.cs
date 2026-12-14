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

namespace NoMercy.Pages.Media.Changes;

/// <summary>
/// The name of the data "the titles on a user's watch list".
/// A slot that shows it says [UpdateOn&lt;WatchList&gt;]; a watch list write sends Change.Of&lt;WatchList&gt;().
/// </summary>
public sealed record WatchList;
