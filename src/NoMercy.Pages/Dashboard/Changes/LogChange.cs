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

using NoMercy.NmSystem.Dto;
using NoMercy.NmSystem.SystemCalls;
using NoMercy.Rune;

namespace NoMercy.Pages.Dashboard.Changes;

/// <summary>
/// A new log line tells every client, so the log page loads again without a reload.
/// The coalescing publisher turns a burst of lines into one change per window.
/// </summary>
public sealed class LogChange : IDisposable
{
    private readonly IChangePublisher _publisher;

    public LogChange(IChangePublisher publisher)
    {
        _publisher = publisher;
        Logger.LogEmitted += OnLogEmitted;
    }

    internal void OnLogEmitted(LogEntry entry) => _ = _publisher.ToEveryone(Change.Of<LogEntry>());

    public void Dispose() => Logger.LogEmitted -= OnLogEmitted;
}
