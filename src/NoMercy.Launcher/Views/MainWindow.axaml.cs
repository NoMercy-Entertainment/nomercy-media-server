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
using Avalonia.Platform;
using NoMercy.Launcher.Models;
using NoMercy.Launcher.Services;
using NoMercy.Launcher.ViewModels;

namespace NoMercy.Launcher.Views;

public partial class MainWindow : Window
{
    private readonly MainViewModel? _viewModel;

    /// <summary>The footer's Quit. The tray owns quitting the launcher.</summary>
    public event EventHandler? QuitRequested;

    public MainWindow()
    {
        InitializeComponent();
        InitializeFrame();
    }

    public MainWindow(MainViewModel viewModel)
    {
        _viewModel = viewModel;
        DataContext = _viewModel;
        InitializeComponent();
        InitializeFrame();

        Opened += OnWindowOpened;
        Closing += OnWindowClosing;
    }

    private void InitializeFrame()
    {
        // macOS cannot start a resize drag from code, so it keeps the system's resize border.
        if (OperatingSystem.IsMacOS())
            WindowDecorations = WindowDecorations.BorderOnly;

        BrandRow.PointerPressed += OnBrandRowPressed;
        PageTitle.PointerPressed += OnBrandRowPressed;

        foreach (Control grip in Grips.Children)
            grip.PointerPressed += OnGripPressed;

        ShowScheme(Services.LauncherSettings.Load().ColorScheme);

        SettingsSave.Save = () =>
            (DataContext as MainViewModel)?.SettingsViewModel.SaveConfigAsync()
            ?? Task.CompletedTask;
        StartupSave.Save = () =>
            (DataContext as MainViewModel)?.StartupArgumentsViewModel.SaveAsync()
            ?? Task.CompletedTask;

        Opened += (_, _) => ApplySurfaceMode(ActualTransparencyLevel);
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);

        if (
            change.Property == ActualTransparencyLevelProperty
            || change.Property == WindowStateProperty
        )
            ApplySurfaceMode(ActualTransparencyLevel);
    }

    // Escape is the close cross. An open dropdown handles it first, so it never gets here.
    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);

        if (e is { Key: Key.Escape, Handled: false })
        {
            e.Handled = true;
            Close();
        }
    }

    // Without transparency (some Linux window managers) the margin and shadow would show as a
    // black rim, so the surface then fills the window. The same when maximized.
    internal void ApplySurfaceMode(WindowTransparencyLevel level)
    {
        bool maximized = IsFilled || WindowState == WindowState.Maximized;
        Classes.Set("opaque", maximized || NeedsOpaqueSurface(level, WindowState));

        string label = maximized switch
        {
            true => "Restore",
            false => "Maximize",
        };
        MaximizeIcon.Kind = maximized switch
        {
            true => "arrowCollapse",
            false => "arrowExpand",
        };
        ToolTip.SetTip(MaximizeButton, label);
        AutomationProperties.SetName(MaximizeButton, label);
    }

    internal static bool NeedsOpaqueSurface(WindowTransparencyLevel level, WindowState state) =>
        level != WindowTransparencyLevel.Transparent
        || state == WindowState.Maximized
        || OperatingSystem.IsMacOS();

    internal static (PixelPoint Position, Size Size) MaximizedBounds(
        PixelRect workArea,
        double scaling
    ) => (workArea.Position, new Size(workArea.Width / scaling, workArea.Height / scaling));

    internal bool IsFilled { get; private set; }

    private PixelPoint _restorePosition;
    private Size _restoreSize;

    // A borderless window in WindowState.Maximized covers the taskbar, so fill the work area instead.
    internal void ToggleMaximized()
    {
        if (IsFilled || WindowState == WindowState.Maximized)
        {
            IsFilled = false;
            WindowState = WindowState.Normal;
            if (_restoreSize != default)
            {
                Position = _restorePosition;
                Width = _restoreSize.Width;
                Height = _restoreSize.Height;
            }
        }
        else
        {
            _restorePosition = Position;
            _restoreSize = new Size(Width, Height);
            Screen? screen = Screens.ScreenFromWindow(this) ?? Screens.Primary;
            if (screen is not null)
            {
                (PixelPoint position, Size size) = MaximizedBounds(
                    screen.WorkingArea,
                    screen.Scaling
                );
                Position = position;
                Width = size.Width;
                Height = size.Height;
            }
            IsFilled = true;
        }

        ApplySurfaceMode(ActualTransparencyLevel);
    }

    private void OnSchemeClick(object? sender, RoutedEventArgs e)
    {
        Models.TraySettings settings = Services.LauncherSettings.Load();
        settings.ColorScheme = settings.ColorScheme.Next();
        Services.LauncherSettings.Save(settings);
        if (Application.Current is { } app)
            app.RequestedThemeVariant = settings.ColorScheme.Variant();
        ShowScheme(settings.ColorScheme);
    }

    private void ShowScheme(Models.ColorScheme scheme)
    {
        SchemeIcon.Kind = scheme.Icon();
        string label = scheme switch
        {
            Models.ColorScheme.Light => "Light mode (click for dark)",
            Models.ColorScheme.Dark => "Dark mode (click to follow the system)",
            _ => "Follows the system (click for light)",
        };
        ToolTip.SetTip(SchemeButton, label);
        AutomationProperties.SetName(SchemeButton, label);
    }

    private void OnMinimizeClick(object? sender, RoutedEventArgs e) =>
        WindowState = WindowState.Minimized;

    private void OnMaximizeClick(object? sender, RoutedEventArgs e) => ToggleMaximized();

    private void OnBrandRowPressed(object? sender, PointerPressedEventArgs e)
    {
        PointerPointProperties properties = e.GetCurrentPoint(this).Properties;
        if (!properties.IsLeftButtonPressed)
            return;

        if (e.ClickCount == 2)
            ToggleMaximized();
        else
            BeginMoveDrag(e);
    }

    private void OnGripPressed(object? sender, PointerPressedEventArgs e)
    {
        if (
            sender is Control { Tag: string edge }
            && e.GetCurrentPoint(this).Properties.IsLeftButtonPressed
        )
            BeginResizeDrag(Enum.Parse<WindowEdge>(edge), e);
    }

    private void OnCloseClick(object? sender, RoutedEventArgs e) => Close();

    private void OnQuitClick(object? sender, RoutedEventArgs e) =>
        QuitRequested?.Invoke(this, EventArgs.Empty);

    private async void OnWindowOpened(object? sender, EventArgs e)
    {
        RestoreSavedPlace();

        if (_viewModel is null || !_viewModel.ServerControlViewModel.LiveStatus)
            return;

        await _viewModel.ServerControlViewModel.RefreshStatusAsync();
        _viewModel.ServerControlViewModel.StartPolling();

        if (_viewModel.ServerControlViewModel.IsServerRunning)
            await _viewModel.SettingsViewModel.LoadConfigAsync();

        await _viewModel.StartupArgumentsViewModel.LoadAsync();

        _viewModel.LogViewerViewModel.Start();
    }

    private void RestoreSavedPlace()
    {
        TraySettings saved = LauncherSettings.Load();
        PixelPoint? place = WindowPlacement.Restore(
            saved.WindowX,
            saved.WindowY,
            (int)(Width * RenderScaling),
            (int)(Height * RenderScaling),
            Screens.All.Select(screen => screen.WorkingArea).ToList()
        );
        if (place is not null)
            Position = place.Value;
    }

    private void SaveCurrentPlace()
    {
        if (IsFilled || WindowState != WindowState.Normal)
            return;

        TraySettings settings = LauncherSettings.Load();
        settings.WindowX = Position.X;
        settings.WindowY = Position.Y;
        LauncherSettings.Save(settings);
    }

    private void OnWindowClosing(object? sender, WindowClosingEventArgs e)
    {
        SaveCurrentPlace();
        _viewModel?.ServerControlViewModel.StopPolling();
        _viewModel?.LogViewerViewModel.Stop();
    }

    public void SelectTab(int index)
    {
        if (_viewModel is not null)
            _viewModel.SelectedTabIndex = index;
    }
}
