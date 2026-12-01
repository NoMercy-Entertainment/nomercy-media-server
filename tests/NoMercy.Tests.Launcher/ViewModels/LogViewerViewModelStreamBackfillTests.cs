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

public sealed class LogViewerViewModelStreamBackfillTests
{
    private static readonly DateTime Moment = new(2026, 1, 2, 3, 4, 5, 678, DateTimeKind.Utc);

    private static LogViewerViewModel CreateViewModel() => new(new ServerConnection());

    private static LogEntryResponse Entry(string type, string message, DateTime time) =>
        new()
        {
            Type = type,
            Message = message,
            Level = "Information",
            Color = "#FFFFFF",
            ThreadId = 1,
            Time = time,
        };

    [Fact]
    public void AddStreamedEntry_SameLineAsHistory_IsShownOnce()
    {
        LogViewerViewModel viewModel = CreateViewModel();
        viewModel.AddEntries([Entry("setup", "Phase 2: Authentication...", Moment)]);

        viewModel.AddStreamedEntry(Entry("setup", "Phase 2: Authentication...", Moment));

        viewModel.LogEntries.Should().ContainSingle();
        viewModel.FilteredEntries.Should().ContainSingle();
    }

    [Fact]
    public void AddStreamedEntry_SameMessageAtAnotherTime_IsKept()
    {
        LogViewerViewModel viewModel = CreateViewModel();
        viewModel.AddEntries([Entry("queue", "tick", Moment)]);

        viewModel.AddStreamedEntry(Entry("queue", "tick", Moment.AddSeconds(1)));

        viewModel.LogEntries.Should().HaveCount(2);
    }

    [Fact]
    public void AddStreamedEntry_SameTimeButAnotherType_IsKept()
    {
        LogViewerViewModel viewModel = CreateViewModel();
        viewModel.AddEntries([Entry("setup", "ready", Moment)]);

        viewModel.AddStreamedEntry(Entry("app", "ready", Moment));

        viewModel.LogEntries.Should().HaveCount(2);
    }
}
