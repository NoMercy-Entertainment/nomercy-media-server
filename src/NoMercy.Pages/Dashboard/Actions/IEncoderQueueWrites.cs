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

/// <summary>Pauses and resumes all background work: every queue and the jobs already running.</summary>
public interface IEncoderQueueWrites
{
    /// <summary>True when every encoder queue is paused; false when the queue runner cannot answer.</summary>
    bool IsPaused();

    /// <summary>No queue starts a job; running jobs wait and their processes are frozen. Playback goes on.</summary>
    Task Pause(CancellationToken ct);

    /// <summary>Ends the pause: every queue and every held job goes on.</summary>
    Task Resume(CancellationToken ct);
}
