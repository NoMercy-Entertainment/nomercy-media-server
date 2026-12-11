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

using System.Diagnostics;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Threading;
using NoMercy.Launcher.Models;
using NoMercy.Launcher.ViewModels;
using NoMercy.Launcher.Views;

namespace NoMercy.Launcher.Services;

public class TrayIconManager
{
    private const string DefaultAppUrl = "https://app.nomercy.tv/";

    private readonly ServerConnection _serverConnection;
    private readonly ServerProcessLauncher _processLauncher;
    private readonly IClassicDesktopStyleApplicationLifetime _lifetime;
    private TrayIcon? _trayIcon;
    private TrayMenu? _menu;
    private ServerState _currentState = ServerState.Disconnected;
    private string? _appUrl;
    private string? _serverId;
    private MainWindow? _mainWindow;
    private bool _autoStartAttempted;
    private bool _startupWindowOpened;
    private bool _showOnStartup;
    private readonly bool _isDev;

    public TrayIconManager(
        ServerConnection serverConnection,
        ServerProcessLauncher processLauncher,
        IClassicDesktopStyleApplicationLifetime lifetime,
        bool showOnStartup = false,
        bool isDev = false
    )
    {
        _serverConnection = serverConnection;
        _processLauncher = processLauncher;
        _lifetime = lifetime;
        _showOnStartup = showOnStartup || LoadShowOnStartup();
        _isDev = isDev;
        ShowPage = OpenMainWindow;
        ShowSplash = OpenSplashWindow;
        HideSplash = CloseSplashWindow;
    }

    /// <summary>How long the splash waits for the main window before it leaves on its own.</summary>
    internal static readonly TimeSpan SplashTimeout = TimeSpan.FromSeconds(45);

    private SplashWindow? _splash;

    /// <summary>Opens the splash. Tests replace it, so no window opens.</summary>
    internal Action ShowSplash { get; init; }

    internal Action HideSplash { get; init; }

    /// <summary>Tells whether setup finished on an earlier run. Tests replace it.</summary>
    internal Func<bool> SetupComplete { get; init; } = () => LauncherSettings.Load().SetupComplete;

    // The window opens for show-on-startup and for an unfinished setup; only a finished one starts hidden.
    internal static bool ShouldShowSplash(bool showOnStartup, bool setupComplete) =>
        showOnStartup || !setupComplete;

    internal void ShowSplashIfNeeded()
    {
        if (!ShouldShowSplash(_showOnStartup, SetupComplete()))
            return;

        ShowSplash();
        _ = Task.Delay(SplashTimeout).ContinueWith(_ => HideSplash());
    }

    private void OpenSplashWindow()
    {
        _splash = new();
        _splash.Closed += (_, _) => _splash = null;
        _splash.Show();
    }

    private void CloseSplashWindow()
    {
        Dispatcher.UIThread.Post(() => _splash?.Close());
    }

    /// <summary>Opens the main window on a page. Tests replace it, so no window opens.</summary>
    internal Action<LauncherPage> ShowPage { get; init; }

    // Setup not finished means the user still has to sign in here, so the window opens unasked.
    internal static bool ShouldOpenWindow(bool showOnStartup, string? setupPhase) =>
        showOnStartup || (!string.IsNullOrEmpty(setupPhase) && setupPhase != "Complete");

    internal static LauncherPage PageToOpenOnStartup(ServerState state) =>
        state switch
        {
            ServerState.Starting => LauncherPage.Logs,
            _ => LauncherPage.Server,
        };

    /// <summary>Tells whether the Windows service is installed. Tests replace it.</summary>
    internal Func<bool> ServiceInstalled { get; init; } = WindowsServiceProbe.IsInstalled;

    // An installed service starts the server itself; a second process would fight it for the ports.
    internal static bool ShouldAutoStartServer(
        bool alreadyAttempted,
        bool isDev,
        bool serviceInstalled
    ) => !alreadyAttempted && !isDev && !serviceInstalled;

    public void Initialize()
    {
        ShowSplashIfNeeded();

        _menu = new(_showOnStartup);
        _menu.SetIcons(TrayIconFactory.CreateMenuIcon);
        _menu.Status.Icon = TrayIconFactory.CreateStateDot(_currentState);
        _menu.OpenLauncher.Click += OnServerControl;
        _menu.Logs.Click += OnViewLogs;
        _menu.OpenApp.Click += OnOpenApp;
        _menu.OpenDashboard.Click += OnOpenDashboard;
        _menu.StartServer.Click += OnStartServer;
        _menu.StopServer.Click += OnStopServer;
        _menu.ShowOnStartup.Click += OnToggleShowOnStartup;
        _menu.Quit.Click += OnQuit;

        WindowIcon initialIcon = TrayIconFactory.CreateIcon(ServerState.Disconnected);

        _trayIcon = new()
        {
            Icon = initialIcon,
            ToolTipText = "NoMercy MediaServer - Disconnected",
            Menu = _menu.Menu,
            IsVisible = true,
        };
        MacOSProperties.SetIsTemplateIcon(_trayIcon, TrayIconFactory.UsesTemplateIcon);

        _trayIcon.Clicked += OnTrayIconClicked;

        _ = PollServerStatusAsync();
    }

    private async Task PollServerStatusAsync()
    {
        while (_trayIcon?.IsVisible == true)
        {
            await UpdateStatusAsync();

            int delaySeconds = _currentState switch
            {
                ServerState.Starting => 2,
                ServerState.Disconnected => 2,
                _ => 10,
            };

            await Task.Delay(TimeSpan.FromSeconds(delaySeconds));
        }
    }

    /// <summary>Tells whether the server's boot channel answers. Tests replace it.</summary>
    internal Func<CancellationToken, Task<bool>> BootChannelAnswers { get; init; } =
        DefaultBootChannelAnswers;

    private static async Task<bool> DefaultBootChannelAnswers(CancellationToken ct)
    {
        try
        {
            using ServerConnection connection = new(BootSignInClient.DefaultEndpoint());
            return await new BootSignInClient(connection).GetStatusAsync(ct) is not null;
        }
        catch (Exception) when (!ct.IsCancellationRequested)
        {
            return false;
        }
    }

    internal async Task UpdateStatusAsync()
    {
        ServerStatusResponse? status = await _serverConnection.GetAsync<ServerStatusResponse>(
            "/manage/status"
        );

        if (status is null)
        {
            bool wasConnected = await _serverConnection.ConnectAsync();

            if (!wasConnected)
            {
                // The boot channel answers long before the management API: open the window then.
                if (
                    !_startupWindowOpened
                    && ShouldShowSplash(_showOnStartup, SetupComplete())
                    && await BootChannelAnswers(CancellationToken.None)
                )
                {
                    _startupWindowOpened = true;
                    ShowPage(LauncherPage.Server);
                    SetState(ServerState.Starting, "Starting", null, null, null);
                    return;
                }

                if (ShouldAutoStartServer(_autoStartAttempted, _isDev, ServiceInstalled()))
                {
                    _autoStartAttempted = true;
                    string extraArgs = LauncherSettings.Load().StartupArguments;
                    await _processLauncher.StartServerAsync(extraArgs);
                }

                SetState(ServerState.Disconnected, "Disconnected", null, null, null);
                return;
            }

            status = await _serverConnection.GetAsync<ServerStatusResponse>("/manage/status");
        }

        if (status is null)
        {
            SetState(ServerState.Disconnected, "Disconnected", null, null, null);
            return;
        }

        ServerState state = status.Status switch
        {
            "running" => ServerState.Running,
            "starting" => ServerState.Starting,
            _ => ServerState.Running,
        };

        RememberSetupComplete(status.SetupPhase);

        // Auto-open log window when first detecting startup (if show on startup is enabled)
        if (!_startupWindowOpened && ShouldOpenWindow(_showOnStartup, status.SetupPhase))
        {
            _startupWindowOpened = true;
            ShowPage(PageToOpenOnStartup(state));
        }
        else if (!_startupWindowOpened)
        {
            HideSplash();
        }

        _appUrl = status.AppUrl;
        _serverId = status.ServerId;
        _processLauncher.OwnServerId = status.ServerId;

        string uptimeText = FormatUptime(status.UptimeSeconds);
        string versionText = string.IsNullOrEmpty(status.Version) switch
        {
            true => null!,
            false => status.Version,
        };

        SetState(
            state,
            status.Status,
            versionText,
            uptimeText,
            status.SetupPhase,
            status.SetupLabel
        );
    }

    private static void RememberSetupComplete(string? setupPhase)
    {
        if (string.IsNullOrEmpty(setupPhase))
            return;

        TraySettings settings = LauncherSettings.Load();
        bool complete = setupPhase == "Complete";
        if (settings.SetupComplete == complete)
            return;

        settings.SetupComplete = complete;
        LauncherSettings.Save(settings);
    }

    /// <summary>
    /// The tray keeps no table of setup phase words: the server sends them in
    /// /manage/status as setup_label (issue #438). An older server sends no
    /// label, so the raw phase name is shown rather than nothing.
    /// </summary>
    internal static string ResolveSetupPhaseLabel(string? setupPhase, string? setupLabel)
    {
        if (!string.IsNullOrEmpty(setupLabel))
            return setupLabel;

        return setupPhase ?? "";
    }

    private void SetState(
        ServerState state,
        string statusText,
        string? version,
        string? uptime,
        string? setupPhase,
        string? setupLabel = null
    )
    {
        if (_trayIcon is null)
            return;

        if (state != _currentState)
        {
            _currentState = state;
            _trayIcon.Icon = TrayIconFactory.CreateIcon(state);

            if (_menu is not null)
                _menu.Status.Icon = TrayIconFactory.CreateStateDot(state);
        }

        string stateLabel = state switch
        {
            ServerState.Running => "Running",
            ServerState.Starting => "Starting",
            ServerState.Disconnected => "Disconnected",
            _ => "Unknown",
        };

        string phaseDetail = "";
        if (
            state == ServerState.Starting
            && !string.IsNullOrEmpty(setupPhase)
            && setupPhase != "Complete"
        )
        {
            phaseDetail = ResolveSetupPhaseLabel(setupPhase, setupLabel);
        }

        string tooltipText = string.IsNullOrEmpty(phaseDetail) switch
        {
            true => $"NoMercy MediaServer - {stateLabel}",
            false => $"NoMercy MediaServer - {stateLabel} - {phaseDetail}",
        };

        _trayIcon.ToolTipText = tooltipText;

        _menu?.Show(state, phaseDetail, version, uptime);
    }

    internal static WindowState StateWhenOpened(WindowState current) =>
        current switch
        {
            WindowState.Minimized => WindowState.Normal,
            _ => current,
        };

    internal static string FormatUptime(long totalSeconds)
    {
        TimeSpan span = TimeSpan.FromSeconds(totalSeconds);

        if (span.TotalDays >= 1)
            return $"{(int)span.TotalDays}d {span.Hours}h {span.Minutes}m";

        if (span.TotalHours >= 1)
            return $"{span.Hours}h {span.Minutes}m";

        return $"{span.Minutes}m {span.Seconds}s";
    }

    private void OpenMainWindow(LauncherPage page)
    {
        int selectedTab = (int)page;

        Dispatcher.UIThread.Post(() =>
        {
            if (_mainWindow is { IsVisible: true })
            {
                _mainWindow.SelectTab(selectedTab);
                _mainWindow.WindowState = StateWhenOpened(_mainWindow.WindowState);
                _mainWindow.Activate();
                return;
            }

            MainViewModel viewModel = new(_serverConnection, _processLauncher)
            {
                SelectedTabIndex = selectedTab,
            };
            viewModel.ServerControlViewModel.UserAutoStart = ServiceInstalled() switch
            {
                true => new LocalUserAutoStart(),
                false => null,
            };
            _mainWindow = new(viewModel);
            _mainWindow.Closed += (_, _) => _mainWindow = null;
            _mainWindow.QuitRequested += OnQuit;
            _mainWindow.Show();
            HideSplash();
        });
    }

    private void OnTrayIconClicked(object? sender, EventArgs e)
    {
        ShowPage(LauncherPage.Server);
    }

    private async void OnOpenApp(object? sender, EventArgs e)
    {
        try
        {
            if (_serverConnection.IsConnected)
                await _serverConnection.PostAsync("/manage/app/start");
            else
                await _processLauncher.LaunchAppAsync();
        }
        catch (Exception ex)
        {
            LauncherLog.Error($"Tray OnOpenApp failed: {ex.Message}", ex);
        }
    }

    private void OnOpenDashboard(object? sender, EventArgs e)
    {
        OpenUrl(BuildDashboardUrl(_appUrl, _serverId));
    }

    /// <summary>
    /// "Open Dashboard" goes to the app, never to the server's own address: that
    /// origin serves the API (Swagger at /), not the client (issue #447). The
    /// server names the app in /manage/status as app_url, the same value the
    /// setup page hands off to; an older server sends none, so the public app
    /// is the fallback.
    /// </summary>
    internal static string BuildDashboardUrl(string? appUrl, string? serverId = null)
    {
        string baseUrl = string.IsNullOrWhiteSpace(appUrl) switch
        {
            true => DefaultAppUrl,
            false => appUrl,
        };
        string url = $"{baseUrl.TrimEnd('/')}/dashboard/system";

        // The app opens this server first and skips its picker; older servers send no id.
        return string.IsNullOrWhiteSpace(serverId) switch
        {
            true => url,
            false => $"{url}?server={Uri.EscapeDataString(serverId)}",
        };
    }

    internal void OnViewLogs(object? sender, EventArgs e)
    {
        ShowPage(LauncherPage.Logs);
    }

    private void OnServerControl(object? sender, EventArgs e)
    {
        ShowPage(LauncherPage.Server);
    }

    private async void OnStartServer(object? sender, EventArgs e)
    {
        try
        {
            string extraArgs = LauncherSettings.Load().StartupArguments;
            await _processLauncher.StartServerAsync(extraArgs);
        }
        catch (Exception ex)
        {
            LauncherLog.Error($"Tray OnStartServer failed: {ex.Message}", ex);
        }
    }

    private async void OnStopServer(object? sender, EventArgs e)
    {
        try
        {
            await _serverConnection.PostAsync("/manage/stop");
        }
        catch (Exception ex)
        {
            LauncherLog.Error($"Tray OnStopServer failed: {ex.Message}", ex);
        }
    }

    private void OnToggleShowOnStartup(object? sender, EventArgs e)
    {
        _showOnStartup = !_showOnStartup;
        SaveShowOnStartup(_showOnStartup);

        if (_menu is not null)
            _menu.ShowOnStartup.IsChecked = _showOnStartup;
    }

    private static bool LoadShowOnStartup()
    {
        return LauncherSettings.Load().ShowOnStartup;
    }

    private static void SaveShowOnStartup(bool value)
    {
        TraySettings settings = LauncherSettings.Load();
        settings.ShowOnStartup = value;
        LauncherSettings.Save(settings);
    }

    private void OnQuit(object? sender, EventArgs e)
    {
        if (_trayIcon is not null)
        {
            _trayIcon.Clicked -= OnTrayIconClicked;
            _trayIcon.IsVisible = false;
            _trayIcon.Dispose();
            _trayIcon = null;
        }

        _serverConnection.Dispose();
        _lifetime.Shutdown();
    }

    private static void OpenUrl(string url)
    {
        using Process? proc = Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
    }
}
