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

/// <summary>Pauses and resumes the whole encoder: the queues and the encodes already running.</summary>
public interface IEncoderQueueWrites
{
    /// <summary>True when every encoder queue is paused; false when the queue runner cannot answer.</summary>
    bool IsPaused();

    /// <summary>Stops new encoder jobs and suspends the ffmpeg processes already running.</summary>
    Task Pause(CancellationToken ct);

    /// <summary>Wakes the suspended encodes, then starts the encoder queues again.</summary>
    Task Resume(CancellationToken ct);
}
