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
using NoMercy.Launcher.ViewModels;
using Xunit;

namespace NoMercy.Tests.Launcher.ViewModels;

public sealed class EmptyStateTests
{
    private static ServerConnection Unreachable() => new($"nomercy-test-{Guid.NewGuid():N}");

    [Fact]
    public void SettingsLoadState_ServerStopped_SaysWhy()
    {
        SettingsViewModel viewModel = new(Unreachable());

        viewModel
            .LoadStateText.Should()
            .Be("The server is not running. Start it to see its settings.");
        viewModel.CanRetry.Should().BeFalse();
    }

    [Fact]
    public void SettingsLoadState_Loading_SaysLoading()
    {
        SettingsViewModel viewModel = new(Unreachable()) { IsServerRunning = true };

        viewModel.IsLoading = true;

        viewModel.LoadStateText.Should().Be("Loading settings...");
        viewModel.CanRetry.Should().BeFalse();
    }

    [Fact]
    public async Task SettingsLoadState_LoadFailed_OffersRetry()
    {
        using ServerConnection connection = Unreachable();
        SettingsViewModel viewModel = new(connection) { IsServerRunning = true };

        await viewModel.LoadConfigAsync();

        viewModel.LoadStateText.Should().Be("Could not load settings.");
        viewModel.CanRetry.Should().BeTrue();
        viewModel.IsLoading.Should().BeFalse();
    }

    [Fact]
    public void SettingsLoadState_LoadedAndStopped_SaysWhyFieldsAreDisabled()
    {
        SettingsViewModel viewModel = new(Unreachable()) { ConfigLoaded = true };

        viewModel
            .LoadStateText.Should()
            .Be(
                "The server is not running, so these settings cannot be changed. Start the server to edit them."
            );
    }

    [Fact]
    public void SettingsLoadState_LoadedAndRunning_IsEmpty()
    {
        SettingsViewModel viewModel = new(Unreachable())
        {
            ConfigLoaded = true,
            IsServerRunning = true,
        };

        viewModel.LoadStateText.Should().BeEmpty();
    }

    [Theory]
    [InlineData(false, true, false)]
    [InlineData(true, false, false)]
    [InlineData(true, true, true)]
    public void SettingsCanSave_OnlyWhenLoadedAndRunning(bool loaded, bool running, bool expected)
    {
        SettingsViewModel viewModel = new(Unreachable())
        {
            ConfigLoaded = loaded,
            IsServerRunning = running,
        };

        viewModel.CanSave.Should().Be(expected);
    }

    [Fact]
    public void LogEmptyText_NoServer_SaysWaiting()
    {
        LogViewerViewModel viewModel = new(Unreachable());

        viewModel.EmptyText.Should().Be("Waiting for the server.");
        viewModel.CanClearFromEmpty.Should().BeFalse();
    }

    [Fact]
    public void LogEmptyText_ConnectedWithoutEntries_SaysNoEntries()
    {
        ServerConnection connection = Unreachable();
        connection.IsConnected = true;
        LogViewerViewModel viewModel = new(connection);

        viewModel.EmptyText.Should().Be("No log entries yet.");
    }

    [Fact]
    public void LogEmptyText_FilterHidesEveryEntry_OffersClearFilters()
    {
        LogViewerViewModel viewModel = new(Unreachable());
        viewModel.LogEntries.Add(new() { Message = "alpha", Level = "Error" });
        List<string?> changed = [];
        viewModel.PropertyChanged += (_, e) => changed.Add(e.PropertyName);

        viewModel.SearchText = "zzz";

        viewModel.EmptyText.Should().Be("No entries match the filters.");
        viewModel.CanClearFromEmpty.Should().BeTrue();
        changed.Should().Contain(nameof(LogViewerViewModel.EmptyText));
    }

    [Fact]
    public void LogEmptyText_ReadError_SaysSo()
    {
        LogViewerViewModel viewModel = new(Unreachable()) { ReadFailed = true };

        viewModel.EmptyText.Should().Be("Could not read the logs.");
    }

    [Fact]
    public void LogStatusText_BeforeAnyRead_IsEmpty()
    {
        new LogViewerViewModel(Unreachable()).StatusText.Should().BeEmpty();
    }
}
