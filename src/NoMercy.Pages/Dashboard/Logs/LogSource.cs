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

namespace NoMercy.Pages.Dashboard.Logs;

/// <summary>Where the log page reads its lines and the types it filters on; a test swaps it for a fixed list.</summary>
public interface ILogSource
{
    Task<List<LogEntry>> Newest(int limit, Func<LogEntry, bool> match, CancellationToken ct);

    /// <summary>The filterable types in the order the dashboard shows them, without the group spacers.</summary>
    IReadOnlyList<Logger.LogType> Types();
}

internal sealed class LoggerLogSource : ILogSource
{
    private const string SpacerType = "spacer";

    public Task<List<LogEntry>> Newest(int limit, Func<LogEntry, bool> match, CancellationToken ct) =>
        Logger.GetLogs(limit, match, ct);

    public IReadOnlyList<Logger.LogType> Types() =>
        [.. Logger.LogTypes.Values.Where(type => type.Type != SpacerType)];
}
