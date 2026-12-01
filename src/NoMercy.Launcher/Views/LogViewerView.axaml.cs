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

using System.Collections;
using System.Globalization;
using System.Text;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Interactivity;
using Avalonia.Threading;
using NoMercy.Launcher.Models;
using NoMercy.Launcher.ViewModels;

namespace NoMercy.Launcher.Views;

public partial class LogViewerView : UserControl
{
    public LogViewerView()
    {
        InitializeComponent();
        LogList.ContainerPrepared += OnRowPrepared;
    }

    private LogViewerViewModel? ViewModel => DataContext as LogViewerViewModel;

    /// <summary>What a screen reader says for a log row.</summary>
    internal static string RowName(LogEntryResponse entry) =>
        string.Create(
            CultureInfo.InvariantCulture,
            $"{entry.Level}, {entry.Time:HH:mm:ss.fff}, {entry.Type}, {entry.Message}"
        );

    // Runs again when the list reuses a row container for another entry.
    private void OnRowPrepared(object? sender, ContainerPreparedEventArgs e)
    {
        if (LogList.Items[e.Index] is LogEntryResponse entry)
            AutomationProperties.SetName(e.Container, RowName(entry));
    }

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);

        if (ViewModel is not null)
            ViewModel.FilteredEntries.CollectionChanged += (_, _) => ScrollToBottom();
    }

    private bool _followTail = true;
    private bool _scrollQueued;

    protected override void OnLoaded(RoutedEventArgs e)
    {
        base.OnLoaded(e);
        if (LogList.Scroll is ScrollViewer viewer)
            viewer.ScrollChanged += OnListScrolled;
    }

    // Only a scroll the user made (no new lines) decides whether the view follows the tail.
    private void OnListScrolled(object? sender, ScrollChangedEventArgs e)
    {
        if (sender is not ScrollViewer viewer || e.ExtentDelta.Y != 0 || e.OffsetDelta.Y == 0)
            return;

        _followTail = IsAtBottom(viewer.Offset.Y, viewer.Viewport.Height, viewer.Extent.Height);
    }

    internal static bool IsAtBottom(double offset, double viewport, double extent) =>
        offset + viewport >= extent - 4;

    private void ScrollToBottom()
    {
        if (!_followTail || _scrollQueued)
            return;

        _scrollQueued = true;
        Dispatcher.UIThread.Post(
            () =>
            {
                _scrollQueued = false;
                if (LogList.ItemCount > 0)
                    LogList.ScrollIntoView(LogList.ItemCount - 1);
            },
            DispatcherPriority.Background
        );
    }

    /// <summary>Below this page width the message gets its own line under the other columns.</summary>
    private const double NarrowBelowWidth = 640;

    protected override void OnSizeChanged(SizeChangedEventArgs e)
    {
        base.OnSizeChanged(e);

        Classes.Set("narrow", e.NewSize.Width < NarrowBelowWidth);
    }

    private void OnClearFiltersClick(object? sender, RoutedEventArgs e)
    {
        ViewModel?.ClearFilters();
    }

    protected override async void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);

        if (e.Key == Key.C && e.KeyModifiers.HasFlag(KeyModifiers.Control))
        {
            IList? selectedItems = LogList.SelectedItems;

            if (selectedItems is null || selectedItems.Count == 0)
                return;

            StringBuilder sb = new();

            foreach (object? item in selectedItems)
            {
                if (item is not LogEntryResponse entry)
                    continue;

                sb.AppendLine(
                    $"{entry.Time:HH:mm:ss.fff}\t{entry.Level}\t{entry.Type}\t{entry.Message}"
                );
            }

            if (sb.Length > 0)
            {
                TopLevel? topLevel = TopLevel.GetTopLevel(this);

                if (topLevel?.Clipboard is not null)
                {
                    await topLevel.Clipboard.SetValueAsync(DataFormat.Text, sb.ToString());
                    e.Handled = true;
                }
            }
        }
    }
}
