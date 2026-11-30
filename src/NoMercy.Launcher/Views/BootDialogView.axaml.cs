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

public partial class BootDialogView : UserControl
{
    public BootDialogView()
    {
        InitializeComponent();
    }

    private ServerControlViewModel? ViewModel => DataContext as ServerControlViewModel;

    // An exception from the awaited task lands in the log instead of crashing the launcher.
    private static async void SafeRun(string label, Func<Task> action)
    {
        try
        {
            await action();
        }
        catch (Exception ex)
        {
            LauncherLog.Error($"BootDialogView.{label} failed: {ex.Message}", ex);
        }
    }

    private void OnSignIn(object? sender, RoutedEventArgs e) =>
        SafeRun(nameof(OnSignIn), () => ViewModel?.SignIn.SignInAsync() ?? Task.CompletedTask);

    private void OnViewLogs(object? sender, RoutedEventArgs e) => ViewModel?.ViewLogs();

    private void OnRetry(object? sender, RoutedEventArgs e) =>
        SafeRun(nameof(OnRetry), () => ViewModel?.RetryAsync() ?? Task.CompletedTask);
}
