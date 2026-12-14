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

using NoMercy.Database.Models.Queue;
using NoMercy.Realtime.Jobs;
using NoMercy.Rune;

namespace NoMercy.Pages.Dashboard;

/// <summary>A job start or end loads the running jobs list again on every open jobs page.
/// The change names no job; the slot itself checks who may see the list.</summary>
public sealed class JobsListChange(IChangePublisher publisher) : IJobListWatcher
{
    public Task JobListChanged() => publisher.ToEveryone(Change.Of<QueueJob>());
}
