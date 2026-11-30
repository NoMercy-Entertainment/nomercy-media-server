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

using System.Xml.Linq;
using NoMercy.Launcher.ViewModels;
using NoMercy.Tests.Common;
using Xunit;

namespace NoMercy.Tests.Launcher.ViewModels;

public sealed class LogAnnouncementTests
{
    private static LogViewerViewModel Make() => new(new($"nomercy-test-{Guid.NewGuid():N}"));

    [Fact]
    public void ReportStreaming_MoreEntries_AnnouncesOnlyOnce()
    {
        LogViewerViewModel viewModel = Make();
        List<string?> changed = [];
        viewModel.PropertyChanged += (_, e) => changed.Add(e.PropertyName);

        viewModel.ReportStreaming();
        viewModel.FilteredEntries.Add(new());
        viewModel.ReportStreaming();

        viewModel.StatusText.Should().Be("1 entries (streaming)");
        viewModel.StreamAnnouncement.Should().Be("Streaming logs.");
        changed.Count(n => n == nameof(LogViewerViewModel.StreamAnnouncement)).Should().Be(1);
    }

    [Fact]
    public void ReportReconnecting_Announces()
    {
        LogViewerViewModel viewModel = Make();

        viewModel.ReportReconnecting();

        viewModel.StatusText.Should().Be("0 entries (reconnecting...)");
        viewModel.StreamAnnouncement.Should().Be("Reconnecting to the log stream.");
    }

    [Fact]
    public void ReportWaiting_Announces()
    {
        LogViewerViewModel viewModel = Make();

        viewModel.ReportWaiting();

        viewModel.StatusText.Should().Be("0 entries (waiting for server)");
        viewModel.StreamAnnouncement.Should().Be("Waiting for the server.");
    }

    [Fact]
    public void ReportReadError_EmptyList_SaysItOnlyInTheList()
    {
        LogViewerViewModel viewModel = Make();

        viewModel.ReportReadError();

        viewModel.EmptyText.Should().Be("Could not read the logs.");
        viewModel.StatusText.Should().BeEmpty();
        viewModel.StreamAnnouncement.Should().Be("Could not read the logs.");
    }

    [Fact]
    public void ReportReadError_RowsStillShown_SaysItInTheFooter()
    {
        LogViewerViewModel viewModel = Make();
        viewModel.FilteredEntries.Add(new() { Message = "alpha", Level = "Error" });

        viewModel.ReportReadError();

        viewModel.StatusText.Should().Be("Could not read the logs.");
    }

    [Fact]
    public void EmptyState_HasNoSecondClearFiltersButton()
    {
        XDocument
            .Load(RepoPaths.At("src", "NoMercy.Launcher", "Views", "LogViewerView.axaml"))
            .Descendants()
            .Single(e =>
                e.Attributes().Any(a => a.Name.LocalName == "Name" && a.Value == "EmptyState")
            )
            .Descendants()
            .Where(e => e.Name.LocalName == "Button")
            .Should()
            .BeEmpty();
    }

    [Theory]
    [InlineData("LogsStatusText", null, "{Binding LogViewerViewModel.StatusText}")]
    [InlineData(
        "LogsAnnouncementText",
        "Polite",
        "{Binding LogViewerViewModel.StreamAnnouncement}"
    )]
    public void LogsFooter_OnlyTheStateTextIsALiveRegion(string name, string? live, string text)
    {
        XElement element = XDocument
            .Load(RepoPaths.At("src", "NoMercy.Launcher", "Views", "MainWindow.axaml"))
            .Descendants()
            .Single(e => e.Attributes().Any(a => a.Name.LocalName == "Name" && a.Value == name));

        ((string?)element.Attribute("AutomationProperties.LiveSetting")).Should().Be(live);
        element.Attribute("Text")!.Value.Should().Be(text);
    }
}
