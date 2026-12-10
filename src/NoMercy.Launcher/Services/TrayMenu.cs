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
using Avalonia.Media.Imaging;

namespace NoMercy.Launcher.Services;

/// <summary>The menu of the tray icon: its items, and what they show for each server state.</summary>
public sealed class TrayMenu
{
    public NativeMenu Menu { get; } = new();

    public NativeMenuItem Status { get; } = new("Disconnected") { IsEnabled = false };
    public NativeMenuItem OpenLauncher { get; } = new("Open launcher");
    public NativeMenuItem Logs { get; } = new("Logs");
    public NativeMenuItem OpenApp { get; } = new("Open app");
    public NativeMenuItem OpenDashboard { get; } = new("Open dashboard");
    public NativeMenuItem StartServer { get; } = new("Start server");
    public NativeMenuItem StopServer { get; } = new("Stop server") { IsVisible = false };
    public NativeMenuItem ShowOnStartup { get; } =
        new("Show window on startup") { ToggleType = MenuItemToggleType.CheckBox };
    public NativeMenuItem Quit { get; } = new("Quit launcher");

    public TrayMenu(bool showOnStartup)
    {
        ShowOnStartup.IsChecked = showOnStartup;

        NativeMenuItemBase[] items =
        [
            Status,
            new NativeMenuItemSeparator(),
            OpenLauncher,
            Logs,
            OpenApp,
            OpenDashboard,
            new NativeMenuItemSeparator(),
            StartServer,
            StopServer,
            new NativeMenuItemSeparator(),
            ShowOnStartup,
            Quit,
        ];

        foreach (NativeMenuItemBase item in items)
            Menu.Items.Add(item);
    }

    /// <summary>Gives the actions their Moooom icons; needs a running render platform.</summary>
    public void SetIcons(Func<string, Bitmap> icon)
    {
        OpenLauncher.Icon = icon("server");
        Logs.Icon = icon("fileLines");
        OpenApp.Icon = icon("monitor");
        OpenDashboard.Icon = icon("dashboard");
        StartServer.Icon = icon("play");
        StopServer.Icon = icon("stop");
        ShowOnStartup.Icon = icon("settings");
        Quit.Icon = icon("cross");
    }

    public void Show(ServerState state, string phase, string? version, string? uptime)
    {
        Status.Header = StatusLine(state, phase, version, uptime);
        StartServer.IsVisible = state == ServerState.Disconnected;
        StopServer.IsVisible = state != ServerState.Disconnected;
    }

    private static string StatusLine(
        ServerState state,
        string phase,
        string? version,
        string? uptime
    )
    {
        string label = state switch
        {
            ServerState.Running => "Running",
            ServerState.Starting => "Starting",
            _ => "Disconnected",
        };

        string?[] parts =
        [
            label,
            phase,
            version,
            uptime switch
            {
                null => null,
                _ => $"up {uptime}",
            },
        ];

        return string.Join(" · ", parts.Where(part => !string.IsNullOrEmpty(part)));
    }
}
