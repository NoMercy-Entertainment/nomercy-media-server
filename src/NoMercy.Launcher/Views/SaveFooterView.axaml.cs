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
using Avalonia.Controls;
using Avalonia.Interactivity;
using NoMercy.Launcher.Services;
using NoMercy.Launcher.ViewModels;

namespace NoMercy.Launcher.Views;

public partial class SaveFooterView : UserControl
{
    public static readonly StyledProperty<string?> StatusProperty = AvaloniaProperty.Register<
        SaveFooterView,
        string?
    >(nameof(Status));

    public static readonly StyledProperty<bool> CanSaveProperty = AvaloniaProperty.Register<
        SaveFooterView,
        bool
    >(nameof(CanSave), defaultValue: true);

    public string? Status
    {
        get => GetValue(StatusProperty);
        set => SetValue(StatusProperty, value);
    }

    public bool CanSave
    {
        get => GetValue(CanSaveProperty);
        set => SetValue(CanSaveProperty, value);
    }

    /// <summary>What Save does on this page. The window sets it.</summary>
    public Func<Task>? Save { get; set; }

    public SaveFooterView()
    {
        InitializeComponent();
    }

    private bool _saveThrew;

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);

        if (change.Property == StatusProperty)
            ShowStatus();
    }

    private void ShowStatus()
    {
        string? text = _saveThrew switch
        {
            true => StartupArgumentsViewModel.SaveFailedStatus,
            false => Status,
        };
        SaveStatusText.Text = text;
        SaveStatusText.Classes.Set("failed", text == StartupArgumentsViewModel.SaveFailedStatus);
    }

    private async void OnSaveClick(object? sender, RoutedEventArgs e)
    {
        _saveThrew = false;
        ShowStatus();

        try
        {
            if (Save is not null)
                await Save();
        }
        catch (Exception ex)
        {
            LauncherLog.Error($"{Name} save failed: {ex.Message}", ex);
            _saveThrew = true;
            ShowStatus();
        }
    }
}
