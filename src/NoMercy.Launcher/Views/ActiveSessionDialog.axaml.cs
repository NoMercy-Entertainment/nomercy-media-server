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

using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using NoMercy.Launcher.Models;

namespace NoMercy.Launcher.Views;

public partial class ActiveSessionDialog : Window
{
    private bool _interrupted;

    public ActiveSessionDialog()
    {
        InitializeComponent();

        // No OS frame: the title drags the window.
        TitleRow.PointerPressed += (_, e) =>
        {
            if (e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
                BeginMoveDrag(e);
        };
        Opened += (_, _) =>
        {
            ApplySurfaceMode(ActualTransparencyLevel);
            // As a Tab move, so the focus ring shows.
            WaitButton.Focus(NavigationMethod.Tab);
        };
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);

        if (change.Property == ActualTransparencyLevelProperty)
            ApplySurfaceMode(ActualTransparencyLevel);
    }

    // Without transparency the margin and shadow would show as a black rim.
    internal void ApplySurfaceMode(WindowTransparencyLevel level)
    {
        Classes.Set(
            "opaque",
            level != WindowTransparencyLevel.Transparent || OperatingSystem.IsMacOS()
        );
    }

    public static async Task<bool> ShowAsync(Window owner, ActivityInfo activity)
    {
        ActiveSessionDialog dialog = new();
        dialog.Configure(activity);
        await dialog.ShowDialog(owner);
        return dialog._interrupted;
    }

    private void Configure(ActivityInfo activity)
    {
        string summary = Describe(activity);
        ActivitySummary.Text = summary;
        AutomationProperties.SetHelpText(this, summary);
        AutomationProperties.SetHelpText(WaitButton, summary);
    }

    /// <summary>Everything the dialog says about the activity.</summary>
    internal static string Describe(ActivityInfo activity)
    {
        List<string> parts = [];

        if (activity.ActiveStreams > 0)
            parts.Add(
                $"{activity.ActiveStreams} active stream{(activity.ActiveStreams switch { 1 => "", _ => "s" })}. Updating now stops playback."
            );

        // No promise about resuming: many encodes start again from the beginning.
        if (activity.ActiveEncodes > 0)
            parts.Add(
                $"{activity.ActiveEncodes} active encode{(activity.ActiveEncodes switch { 1 => "", _ => "s" })}."
            );

        return string.Join("\n", parts);
    }

    private void OnWaitClick(object? sender, RoutedEventArgs e)
    {
        _interrupted = false;
        Close();
    }

    private void OnInterruptClick(object? sender, RoutedEventArgs e)
    {
        _interrupted = true;
        Close();
    }
}
