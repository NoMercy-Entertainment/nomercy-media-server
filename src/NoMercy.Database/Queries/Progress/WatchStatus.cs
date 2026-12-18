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

namespace NoMercy.Database.Queries.Progress;

/// <summary>
/// The watched mark of a title. For a show, <see cref="PlayCount"/> is the number of times
/// every episode with a file was finished; it is 0 while any such episode is unwatched.
/// </summary>
public sealed record WatchStatus(bool Watched, int PlayCount, DateTime? LastWatchedAt);
