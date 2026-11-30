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

using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using Avalonia.Threading;
using NoMercy.Launcher.Models;
using NoMercy.Launcher.Services;
using NoMercy.NmSystem.Dto;
using NoMercy.NmSystem.Information;
using NoMercy.NmSystem.Logging;
using NoMercy.Storage;
using NoMercy.Storage.Drivers.Local;

namespace NoMercy.Launcher.ViewModels;

public partial class LogViewerViewModel : INotifyPropertyChanged
{
    private readonly ServerConnection _serverConnection;
    private CancellationTokenSource? _streamCts;

    [GeneratedRegex(
        @"(\x1b|\\u001[bB])\[[0-9;]*[A-Za-z]",
        RegexOptions.None,
        matchTimeoutMilliseconds: 1000
    )]
    private static partial Regex AnsiEscapeRegex();

    private string _searchText = string.Empty;
    private string _selectedLevel = "All";
    private int _tailCount = 200;
    private bool _autoRefresh = true;

    public ObservableCollection<LogEntryResponse> LogEntries { get; } = [];
    public ObservableCollection<LogEntryResponse> FilteredEntries { get; } = [];

    public List<string> LevelOptions { get; } =
    ["All", "Verbose", "Debug", "Information", "Warning", "Error", "Fatal"];

    public List<int> TailOptions { get; } = [100, 200, 500, 1000];

    public string SearchText
    {
        get => _searchText;
        set
        {
            _searchText = value;
            OnPropertyChanged();
            ApplyFilter();
        }
    }

    public string SelectedLevel
    {
        get => _selectedLevel;
        set
        {
            _selectedLevel = value;
            OnPropertyChanged();
            ApplyFilter();
        }
    }

    public int TailCount
    {
        get => _tailCount;
        set
        {
            _tailCount = value;
            OnPropertyChanged();
            _ = RestartStreamAsync();
        }
    }

    public bool AutoRefresh
    {
        get => _autoRefresh;
        set
        {
            _autoRefresh = value;
            OnPropertyChanged();

            if (value)
                StartAutoRefresh();
            else
                StopAutoRefresh();
        }
    }

    public bool IsLoading
    {
        get;
        set
        {
            field = value;
            OnPropertyChanged();
        }
    }

    public string StatusText
    {
        get;
        set
        {
            field = value;
            OnPropertyChanged();
            OnEmptyStateChanged();
        }
    } = string.Empty;

    internal bool ReadFailed { get; set; }

    /// <summary>What a screen reader announces: only the stream's state, never the entry count.</summary>
    public string StreamAnnouncement
    {
        get;
        private set
        {
            if (field == value)
                return;

            field = value;
            OnPropertyChanged();
        }
    } = string.Empty;

    internal void ReportStreaming() => ReportStream("streaming", "Streaming logs.");

    internal void ReportReconnecting() =>
        ReportStream("reconnecting...", "Reconnecting to the log stream.");

    internal void ReportWaiting() => ReportStream("waiting for server", "Waiting for the server.");

    internal void ReportReadError()
    {
        ReadFailed = true;
        // An empty list says it itself; with old rows still shown, only the footer can.
        StatusText = FilteredEntries.Count > 0 ? ReadErrorText : string.Empty;
        StreamAnnouncement = ReadErrorText;
    }

    private void ReportStream(string state, string announcement)
    {
        StatusText = $"{FilteredEntries.Count} entries ({state})";
        StreamAnnouncement = announcement;
    }

    private const string NoMatchText = "No entries match the filters.";
    private const string ReadErrorText = "Could not read the logs.";

    /// <summary>What the empty list says. Empty while it shows rows.</summary>
    public string EmptyText
    {
        get
        {
            if (FilteredEntries.Count > 0)
                return string.Empty;
            if (ReadFailed)
                return ReadErrorText;
            if (LogEntries.Count > 0)
                return NoMatchText;
            if (!_serverConnection.IsConnected)
                return "Waiting for the server.";

            bool filtering = _selectedLevel != "All" || !string.IsNullOrWhiteSpace(_searchText);
            return filtering ? NoMatchText : "No log entries yet.";
        }
    }

    public bool IsEmpty => EmptyText.Length > 0;

    private void OnEmptyStateChanged()
    {
        OnPropertyChanged(nameof(EmptyText));
        OnPropertyChanged(nameof(IsEmpty));
    }

    public LogViewerViewModel(ServerConnection serverConnection)
    {
        _serverConnection = serverConnection;
        FilteredEntries.CollectionChanged += (_, _) => OnEmptyStateChanged();
    }

    public async Task RefreshLogsAsync(CancellationToken cancellationToken = default)
    {
        IsLoading = true;

        try
        {
            string path = $"/manage/logs?tail={_tailCount}";

            if (_selectedLevel != "All")
                path += $"&levels={_selectedLevel}";

            List<LogEntryResponse>? logs = await _serverConnection.GetAsync<List<LogEntryResponse>>(
                path,
                cancellationToken
            );

            if (logs is null)
            {
                // Fall back to reading log files from disk
                await LoadLogsFromDiskAsync(cancellationToken);
                return;
            }

            ReadFailed = false;
            LogEntries.Clear();

            foreach (LogEntryResponse entry in logs)
            {
                CleanMessage(entry);
                LogEntries.Add(entry);
            }

            ApplyFilter();
            StatusText =
                $"{FilteredEntries.Count} entries"
                + $" (fetched {logs.Count} at {DateTime.Now:HH:mm:ss})";
        }
        catch (OperationCanceledException)
        {
            // Expected on shutdown
        }
        catch
        {
            await LoadLogsFromDiskAsync(cancellationToken);
        }
        finally
        {
            IsLoading = false;
        }
    }

    private async Task LoadLogsFromDiskAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            string logPath = AppFiles.LogPath;
            // LOCAL-ONLY: Launcher is a separate GUI process; NoMercy.Service DI is not available here.
            IStorageDriver driver = new LocalStorageDriver();
            IStorage storage = new LocalStorage(driver, new([], driver));
            ReadFailed = false;
            if (!driver.DirectoryExists(logPath))
            {
                StatusText = "No log directory found";
                return;
            }

            List<LogEntry> diskLogs = await LogReader.GetLatestRunLogsAsync(storage, logPath);
            diskLogs = diskLogs
                .OrderByDescending(e => e.Time)
                .Take(_tailCount)
                .OrderBy(e => e.Time)
                .ToList();

            LogEntries.Clear();
            foreach (LogEntry entry in diskLogs)
            {
                LogEntryResponse response = new()
                {
                    Type = entry.Type,
                    Message = entry.Message,
                    Color = entry.Color,
                    ThreadId = entry.ThreadId,
                    Time = entry.Time,
                    Level = entry.Level,
                };
                CleanMessage(response);
                LogEntries.Add(response);
            }

            ApplyFilter();
            StatusText = $"{FilteredEntries.Count} entries (from disk at {DateTime.Now:HH:mm:ss})";
        }
        catch
        {
            ReportReadError();
        }
    }

    public void StartAutoRefresh()
    {
        StopAutoRefresh();
        _ = StartStreamAsync();
    }

    private async Task StartStreamAsync()
    {
        _streamCts = new();
        CancellationToken token = _streamCts.Token;

        // Load initial history (from server if connected, disk otherwise)
        await RefreshLogsAsync(token);

        if (!_serverConnection.IsConnected)
            ReportWaiting();
        else
            ReportStreaming();

        // Open SSE stream for real-time updates.
        // StreamLogsAsync handles reconnection with backoff internally,
        // so this works even if the server isn't up yet.
        _ = Task.Run(
            async () =>
            {
                await _serverConnection.StreamLogsAsync(
                    entry =>
                    {
                        CleanMessage(entry);

                        // Filter by level client-side
                        if (
                            _selectedLevel != "All"
                            && !string.Equals(
                                entry.Level,
                                _selectedLevel,
                                StringComparison.OrdinalIgnoreCase
                            )
                        )
                        {
                            return;
                        }

                        Dispatcher.UIThread.Post(() => AddStreamedEntry(entry));
                    },
                    token,
                    onConnected: () => Dispatcher.UIThread.Post(ReportStreaming),
                    onDisconnected: () => Dispatcher.UIThread.Post(ReportReconnecting)
                );
            },
            token
        );
    }

    private async Task RestartStreamAsync()
    {
        StopAutoRefresh();
        if (_autoRefresh)
            await StartStreamAsync();
        else
            await RefreshLogsAsync();
    }

    public void StopAutoRefresh()
    {
        _streamCts?.Cancel();
        _streamCts?.Dispose();
        _streamCts = null;
    }

    internal void AddStreamedEntry(LogEntryResponse entry)
    {
        // The stream replays the last lines the history call already loaded.
        if (
            LogEntries.Any(shown =>
                shown.Time == entry.Time
                && shown.Type == entry.Type
                && shown.Message == entry.Message
            )
        )
            return;

        LogEntries.Add(entry);

        // Check if entry matches current filter
        if (MatchesFilter(entry))
        {
            FilteredEntries.Add(entry);
            ReportStreaming();
        }

        // Trim old entries to keep memory bounded
        while (LogEntries.Count > _tailCount * 2)
            LogEntries.RemoveAt(0);
        while (FilteredEntries.Count > _tailCount * 2)
            FilteredEntries.RemoveAt(0);
    }

    private bool MatchesFilter(LogEntryResponse entry)
    {
        if (string.IsNullOrWhiteSpace(_searchText))
            return true;

        return entry.Message.Contains(_searchText, StringComparison.OrdinalIgnoreCase)
            || entry.Type.Contains(_searchText, StringComparison.OrdinalIgnoreCase);
    }

    internal void ApplyFilter()
    {
        FilteredEntries.Clear();

        IEnumerable<LogEntryResponse> filtered = LogEntries.AsEnumerable();

        if (_selectedLevel != "All")
        {
            filtered = filtered.Where(e =>
                string.Equals(e.Level, _selectedLevel, StringComparison.OrdinalIgnoreCase)
            );
        }

        if (!string.IsNullOrWhiteSpace(_searchText))
        {
            filtered = filtered.Where(e =>
                e.Message.Contains(_searchText, StringComparison.OrdinalIgnoreCase)
                || e.Type.Contains(_searchText, StringComparison.OrdinalIgnoreCase)
            );
        }

        foreach (LogEntryResponse entry in filtered)
            FilteredEntries.Add(entry);
    }

    private static void CleanMessage(LogEntryResponse entry)
    {
        string message = entry.Message;

        // Strip surrounding quotes from double-serialization
        if (message is ['"', _, ..] && message[^1] == '"')
        {
            message = message[1..^1];
        }

        // Strip ANSI escape codes
        message = AnsiEscapeRegex().Replace(message, "");

        // Unescape any remaining JSON escapes from double-serialization
        message = message
            .Replace("\\n", "\n")
            .Replace("\\r", "\r")
            .Replace("\\t", "\t")
            .Replace("\\\"", "\"")
            .Replace(@"\\", "\\");

        entry.Message = message;
    }

    public void ClearFilters()
    {
        SearchText = string.Empty;
        SelectedLevel = "All";
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    protected void OnPropertyChanged([CallerMemberName] string? propertyName = null)
    {
        PropertyChanged?.Invoke(this, new(propertyName));
    }
}
