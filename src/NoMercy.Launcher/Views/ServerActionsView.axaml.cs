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

using Avalonia.Controls;
using Avalonia.Interactivity;
using NoMercy.Launcher.Services;
using NoMercy.Launcher.ViewModels;

namespace NoMercy.Launcher.Views;

public partial class ServerActionsView : UserControl
{
    public ServerActionsView()
    {
        InitializeComponent();
    }

    private ServerControlViewModel? ViewModel => DataContext as ServerControlViewModel;

    /// <summary>
    /// Wrap an async-void click handler so an exception from the awaited
    /// view-model task lands in LauncherLog instead of crashing the
    /// launcher via the AppDomain unhandled-exception path.
    /// </summary>
    private static async void SafeRun(string label, Func<Task> action)
    {
        try
        {
            await action();
        }
        catch (Exception ex)
        {
            LauncherLog.Error($"ServerActionsView.{label} failed: {ex.Message}", ex);
        }
    }

    private void OnOpenAppClick(object? sender, RoutedEventArgs e) =>
        SafeRun(nameof(OnOpenAppClick), () => ViewModel?.LaunchAppAsync() ?? Task.CompletedTask);

    private void OnStartClick(object? sender, RoutedEventArgs e) =>
        SafeRun(nameof(OnStartClick), () => ViewModel?.StartServerAsync() ?? Task.CompletedTask);

    private void OnStopClick(object? sender, RoutedEventArgs e) =>
        SafeRun(nameof(OnStopClick), () => ViewModel?.StopServerAsync() ?? Task.CompletedTask);

    private void OnRestartClick(object? sender, RoutedEventArgs e) =>
        SafeRun(
            nameof(OnRestartClick),
            () => ViewModel?.RestartServerAsync() ?? Task.CompletedTask
        );

    private void OnRefreshClick(object? sender, RoutedEventArgs e) =>
        SafeRun(
            nameof(OnRefreshClick),
            () => ViewModel?.CheckForUpdatesAndRefreshAsync() ?? Task.CompletedTask
        );
}
