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

using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Interactivity;
using NoMercy.Launcher.Services;
using NoMercy.Launcher.ViewModels;

namespace NoMercy.Launcher.Views;

public partial class ServerControlView : UserControl
{
    public ServerControlView()
    {
        InitializeComponent();
        string helper = AutoStartHelperText(OperatingSystem.IsLinux());
        AutoStartHelper.Text = helper;
        AutomationProperties.SetHelpText(AutoStartSwitch, helper);
        DataContextChanged += OnDataContextChanged;
    }

    private ServerControlViewModel? ViewModel => DataContext as ServerControlViewModel;

    internal static string AutoStartHelperText(bool linux) =>
        "Starts NoMercy MediaServer when you sign in to this computer."
        + (
            linux switch
            {
                true => " Without a desktop, it starts when the computer starts.",
                false => string.Empty,
            }
        );

    private void OnDataContextChanged(object? sender, EventArgs e)
    {
        if (ViewModel is null)
            return;

        ViewModel.ShowActiveSessionDialog = async activity =>
        {
            Window? owner = TopLevel.GetTopLevel(this) as Window;
            if (owner is null)
                return false;

            return await ActiveSessionDialog.ShowAsync(owner, activity);
        };
    }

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
            LauncherLog.Error($"ServerControlView.{label} failed: {ex.Message}", ex);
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

    private void OnApplyUpdate(object? sender, RoutedEventArgs e) =>
        SafeRun(nameof(OnApplyUpdate), () => ViewModel?.ApplyUpdateAsync() ?? Task.CompletedTask);

    private void OnAutoStartToggle(object? sender, RoutedEventArgs e)
    {
        // The poll sets the switch to the view model's value; only a user change differs.
        if (
            ViewModel is not { } viewModel
            || sender is not ToggleSwitch toggle
            || toggle.IsChecked == viewModel.AutoStartEnabled
        )
            return;

        bool enabled = toggle.IsChecked == true;
        // Kept in step with the switch, so a poll that reports the old value moves it back.
        viewModel.AutoStartEnabled = enabled;
        SafeRun(nameof(OnAutoStartToggle), () => viewModel.ToggleAutoStartAsync(enabled));
    }
}
