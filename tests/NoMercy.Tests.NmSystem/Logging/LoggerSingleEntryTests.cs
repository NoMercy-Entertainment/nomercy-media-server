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
using NoMercy.NmSystem.Information;
using NoMercy.NmSystem.Logging;
using NoMercy.NmSystem.SystemCalls;

namespace NoMercy.Tests.NmSystem;

[Trait("Category", "Unit")]
public class LoggerSingleEntryTests
{
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(15);

    [Theory]
    [InlineData("setup")]
    [InlineData("app")]
    [InlineData("auth")]
    [InlineData("register")]
    [InlineData("queue")]
    public async Task LogCall_WithTheBridgeAttached_YieldsOneEventOneConsoleLineOneStoredEntry(
        string type
    )
    {
        string message = $"single-entry probe {type} {Guid.NewGuid():N}";
        List<LogEntry> emitted = [];
        void OnEmitted(LogEntry entry)
        {
            if (entry.Message == message)
                lock (emitted)
                    emitted.Add(entry);
        }

        StringWriter console = new();
        NoMercyLoggerOptions options = new()
        {
            Color = false,
            LogDirectory = AppFiles.LogPath,
            BridgeLegacyLogger = true,
        };

        using (NoMercyLoggerProvider provider = new(options, console))
        {
            Logger.LogEmitted += OnEmitted;
            try
            {
                Logger.Write(type, message, Serilog.Events.LogEventLevel.Warning);
            }
            finally
            {
                Logger.LogEmitted -= OnEmitted;
            }
        }

        emitted.Should().HaveCount(1);
        console.ToString().Split('\n').Count(line => line.Contains(message)).Should().Be(1);

        List<LogEntry> stored = [];
        DateTime deadline = DateTime.UtcNow + Patience;
        while (DateTime.UtcNow < deadline && stored.Count == 0)
        {
            await Task.Delay(250);
            stored = await Logger.GetLogs(1000, entry => entry.Message.Contains(message));
        }

        // Contains, not ==: the legacy text file stores the message JSON-quoted.
        await Task.Delay(TimeSpan.FromSeconds(3));
        stored = await Logger.GetLogs(1000, entry => entry.Message.Contains(message));
        stored.Should().HaveCount(1);
    }
}
