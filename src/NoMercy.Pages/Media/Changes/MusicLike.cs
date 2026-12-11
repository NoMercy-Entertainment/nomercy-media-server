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
/// The name of the data "a user's liked tracks, albums and artists".
/// A slot that shows it says [UpdateOn&lt;MusicLike&gt;]; a like sends Change.Of&lt;MusicLike&gt;().
/// </summary>
public sealed record MusicLike;
