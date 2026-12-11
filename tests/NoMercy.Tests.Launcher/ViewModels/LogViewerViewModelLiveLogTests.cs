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

using NoMercy.Launcher.Models;
using NoMercy.Launcher.Services;
using NoMercy.Launcher.ViewModels;
using Xunit;

namespace NoMercy.Tests.Launcher.ViewModels;

public sealed class LogViewerViewModelLiveLogTests
{
    private static readonly DateTime Start = new(2026, 1, 2, 3, 4, 5, DateTimeKind.Utc);

    private static LogEntryResponse Entry(int i) =>
        new()
        {
            Type = "setup",
            Message = $"line {i}",
            Level = "Information",
            Color = "#FFFFFF",
            ThreadId = 1,
            Time = Start.AddMilliseconds(i),
        };

    [Fact]
    public void AddEntries_EveryLineFromTheFirst_IsKeptWithoutACap()
    {
        LogViewerViewModel viewModel = new(new ServerConnection());

        viewModel.AddEntries(Enumerable.Range(0, 20_000).Select(Entry).ToList());

        viewModel.LogEntries.Should().HaveCount(20_000);
        viewModel.FilteredEntries.Should().HaveCount(20_000);
        viewModel.FilteredEntries[0].Message.Should().Be("line 0");
    }

    // A live line can land before the history read from disk; the list stays in time order.
    [Fact]
    public void AddEntries_HistoryArrivingAfterALiveLine_IsShownBeforeIt()
    {
        LogViewerViewModel viewModel = new(new ServerConnection());
        viewModel.AddEntries([Entry(50)]);

        viewModel.AddEntries(Enumerable.Range(0, 3).Select(Entry).ToList());

        viewModel
            .FilteredEntries.Select(e => e.Message)
            .Should()
            .Equal("line 0", "line 1", "line 2", "line 50");
        viewModel
            .LogEntries.Select(e => e.Message)
            .Should()
            .Equal("line 0", "line 1", "line 2", "line 50");
    }

    [Fact]
    public void AddEntries_ABackfillReplayedAfterAReconnect_ShowsEachLineOnce()
    {
        LogViewerViewModel viewModel = new(new ServerConnection());
        viewModel.AddEntries(Enumerable.Range(0, 100).Select(Entry).ToList());

        viewModel.AddEntries(Enumerable.Range(0, 101).Select(Entry).ToList());

        viewModel.FilteredEntries.Should().HaveCount(101);
    }

    [Fact]
    public void AddEntries_ALineTheStreamSendsQuoted_IsTheSameLine()
    {
        LogViewerViewModel viewModel = new(new ServerConnection());
        LogEntryResponse quoted = Entry(1);
        quoted.Message = "\"line 1\"";

        viewModel.AddEntries([Entry(1), quoted]);

        viewModel.FilteredEntries.Should().ContainSingle();
    }
}
