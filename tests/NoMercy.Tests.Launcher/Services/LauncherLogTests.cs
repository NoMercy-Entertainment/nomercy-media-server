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

using NoMercy.Launcher.Services;
using NoMercy.NmSystem.Information;
using Xunit;

namespace NoMercy.Tests.Launcher.Services;

/// <summary>
/// The lines in <c>launcher.log</c>. Other tests write to the same file at the
/// same time, so each test reads only the lines that carry its own marker.
/// </summary>
public sealed class LauncherLogTests
{
    private readonly string _marker = Guid.NewGuid().ToString("N");

    private static string LogFilePath => Path.Combine(AppFiles.AppPath, "launcher.log");

    private string[] OwnLines() =>
        [.. File.ReadAllLines(LogFilePath).Where(line => line.Contains(_marker))];

    [Fact]
    public void Info_AppendsLineWithInfoLevelAndMessage()
    {
        LauncherLog.Info($"server started {_marker}");

        OwnLines().Should().ContainSingle().Which.Should().Contain("[INFO] server started");
    }

    [Fact]
    public void Error_WithoutException_AppendsLineWithErrorLevelAndMessage()
    {
        LauncherLog.Error($"stop command failed {_marker}");

        string line = OwnLines().Should().ContainSingle().Which;
        line.Should().Contain("[ERROR] stop command failed");
        line.Should().NotContain(" | ");
    }

    [Fact]
    public void Error_WithException_AppendsMessageAndExceptionDetails()
    {
        InvalidOperationException exception = new("pipe unavailable");

        LauncherLog.Error($"stop command failed {_marker}", exception);

        string line = OwnLines().Should().ContainSingle().Which;
        line.Should().Contain($"[ERROR] stop command failed {_marker} | ");
        line.Should().Contain("InvalidOperationException");
        line.Should().Contain("pipe unavailable");
    }

    [Fact]
    public void MultipleCalls_AppendRatherThanOverwrite()
    {
        LauncherLog.Info($"first line {_marker}");
        LauncherLog.Info($"second line {_marker}");

        string[] lines = OwnLines();
        lines.Should().HaveCount(2);
        lines[0].Should().Contain("first line");
        lines[1].Should().Contain("second line");
    }

    [Fact]
    public void Info_PrefixesLineWithTimestamp()
    {
        LauncherLog.Info($"timestamped {_marker}");

        string line = OwnLines().Should().ContainSingle().Which;

        // yyyy-MM-dd HH:mm:ss — verify the literal shape, not the exact clock value.
        line.Should()
            .MatchRegex(@"^\d{4}-\d{2}-\d{2} \d{2}:\d{2}:\d{2} \[INFO\] timestamped \w+$");
    }
}
