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
/// The name of the data "a user's video lists and their items".
/// A slot that shows it says [UpdateOn&lt;VideoList&gt;]; a list write sends Change.Of&lt;VideoList&gt;().
/// </summary>
public sealed record VideoList;
