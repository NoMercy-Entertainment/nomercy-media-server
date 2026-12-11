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

using System.Collections.Concurrent;
using System.Collections.ObjectModel;
using System.Collections.Specialized;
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

/// <summary>Every line the server wrote, oldest first: disk files, then the live stream.
/// The stream replays the whole history on each connect; each line is shown once.</summary>
public partial class LogViewerViewModel : INotifyPropertyChanged
{
    /// <summary>Asks the stream to replay every stored line before the live ones.</summary>
    internal const string StreamPath = "/manage/logs/stream?backfill=2147483647";

    private readonly ServerConnection _serverConnection;
    private readonly HashSet<(long Ticks, string Type, string Message)> _seen = [];
    private readonly ConcurrentQueue<LogEntryResponse> _incoming = new();
    private int _flushQueued;
    private CancellationTokenSource? _streamCts;

    [GeneratedRegex(
        @"(\x1b|\\u001[bB])\[[0-9;]*[A-Za-z]",
        RegexOptions.None,
        matchTimeoutMilliseconds: 1000
    )]
    private static partial Regex AnsiEscapeRegex();

    private string _searchText = string.Empty;
    private string _selectedLevel = "All";

    public BulkObservableCollection<LogEntryResponse> LogEntries { get; } = [];
    public BulkObservableCollection<LogEntryResponse> FilteredEntries { get; } = [];

    public List<string> LevelOptions { get; } =
    ["All", "Verbose", "Debug", "Information", "Warning", "Error", "Fatal"];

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

    private string _streamState = "waiting for server";

    internal void ReportStreaming() => ReportStream("streaming", "Streaming logs.");

    internal void ReportReconnecting() =>
        ReportStream("reconnecting...", "Reconnecting to the log stream.");

    internal void ReportWaiting() => ReportStream("waiting for server", "Waiting for the server.");

    internal void ReportReadError()
    {
        ReadFailed = true;
        // An empty list says it itself; with old rows still shown, only the footer can.
        StatusText = (FilteredEntries.Count > 0) switch
        {
            true => ReadErrorText,
            false => string.Empty,
        };
        StreamAnnouncement = ReadErrorText;
    }

    private void ReportStream(string state, string announcement)
    {
        _streamState = state;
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
            return filtering switch
            {
                true => NoMatchText,
                false => "No log entries yet.",
            };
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

    /// <summary>Starts the page: the files on disk first, then the live stream. Nothing to press.</summary>
    public void Start()
    {
        Stop();
        _streamCts = new();
        CancellationToken token = _streamCts.Token;
        ReportWaiting();

        _ = Task.Run(
            async () =>
            {
                List<LogEntryResponse> fromDisk = await ReadDiskAsync();
                Dispatcher.UIThread.Post(() => AddEntries(fromDisk));

                await _serverConnection.StreamLogsAsync(
                    Enqueue,
                    token,
                    onConnected: () => Dispatcher.UIThread.Post(ReportStreaming),
                    onDisconnected: () => Dispatcher.UIThread.Post(ReportReconnecting),
                    path: StreamPath
                );
            },
            token
        );
    }

    public void Stop()
    {
        _streamCts?.Cancel();
        _streamCts?.Dispose();
        _streamCts = null;
    }

    // Lines arrive one by one off the UI thread; the UI takes them in batches.
    private void Enqueue(LogEntryResponse entry)
    {
        _incoming.Enqueue(entry);
        if (Interlocked.Exchange(ref _flushQueued, 1) == 0)
            Dispatcher.UIThread.Post(FlushIncoming, DispatcherPriority.Background);
    }

    private void FlushIncoming()
    {
        Interlocked.Exchange(ref _flushQueued, 0);
        List<LogEntryResponse> batch = [];
        while (_incoming.TryDequeue(out LogEntryResponse? entry))
            batch.Add(entry);
        AddEntries(batch);
    }

    private static async Task<List<LogEntryResponse>> ReadDiskAsync()
    {
        try
        {
            string logPath = AppFiles.LogPath;
            // LOCAL-ONLY: Launcher is a separate GUI process; NoMercy.Service DI is not available here.
            IStorageDriver driver = new LocalStorageDriver();
            IStorage storage = new LocalStorage(driver, new([], driver));
            if (!driver.DirectoryExists(logPath))
                return [];

            List<LogEntry> diskLogs = await LogReader.GetLogsAsync(storage, logPath);
            return
            [
                .. diskLogs
                    .OrderBy(e => e.Time)
                    .Select(entry => new LogEntryResponse
                    {
                        Type = entry.Type,
                        Message = entry.Message,
                        Color = entry.Color,
                        ThreadId = entry.ThreadId,
                        Time = entry.Time,
                        Level = entry.Level,
                    }),
            ];
        }
        catch
        {
            return [];
        }
    }

    /// <summary>Adds lines in order; a line already shown (a replay after a reconnect) is skipped.</summary>
    internal void AddEntries(IReadOnlyList<LogEntryResponse> entries)
    {
        List<LogEntryResponse> fresh = [];
        foreach (LogEntryResponse entry in entries)
        {
            CleanMessage(entry);
            if (_seen.Add((entry.Time.ToUniversalTime().Ticks, entry.Type, entry.Message)))
                fresh.Add(entry);
        }

        if (fresh.Count == 0)
            return;

        ReadFailed = false;
        fresh.Sort((a, b) => a.Time.CompareTo(b.Time));
        AddInTimeOrder(LogEntries, fresh);
        AddInTimeOrder(FilteredEntries, fresh.Where(MatchesFilter).ToList());
        StatusText = $"{FilteredEntries.Count} entries ({_streamState})";
    }

    // A live line can land before the history from disk: an older line goes in at its place, newer lines append.
    private static void AddInTimeOrder(IList<LogEntryResponse> list, List<LogEntryResponse> sorted)
    {
        int firstOlder = sorted.FindIndex(e => list.Count > 0 && e.Time < list[^1].Time);
        if (firstOlder < 0)
        {
            foreach (LogEntryResponse entry in sorted)
                list.Add(entry);
            return;
        }

        foreach (LogEntryResponse entry in sorted)
        {
            int index = list.Count;
            while (index > 0 && list[index - 1].Time > entry.Time)
                index--;
            list.Insert(index, entry);
        }
    }

    internal void AddStreamedEntry(LogEntryResponse entry) => AddEntries([entry]);

    private bool MatchesFilter(LogEntryResponse entry)
    {
        if (
            _selectedLevel != "All"
            && !string.Equals(entry.Level, _selectedLevel, StringComparison.OrdinalIgnoreCase)
        )
            return false;

        if (string.IsNullOrWhiteSpace(_searchText))
            return true;

        return entry.Message.Contains(_searchText, StringComparison.OrdinalIgnoreCase)
            || entry.Type.Contains(_searchText, StringComparison.OrdinalIgnoreCase);
    }

    internal void ApplyFilter() => FilteredEntries.ReplaceAll(LogEntries.Where(MatchesFilter));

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

/// <summary>One change notice per batch, so tens of thousands of lines do not stall the list.</summary>
public sealed class BulkObservableCollection<T> : ObservableCollection<T>
{
    public void AddRange(IEnumerable<T> items)
    {
        int start = Count;
        List<T> added = [.. items];
        if (added.Count == 0)
            return;

        foreach (T item in added)
            Items.Add(item);

        OnPropertyChanged(new(nameof(Count)));
        OnPropertyChanged(new("Item[]"));
        OnCollectionChanged(
            new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Add, added, start)
        );
    }

    public void ReplaceAll(IEnumerable<T> items)
    {
        Items.Clear();
        foreach (T item in items)
            Items.Add(item);

        OnPropertyChanged(new(nameof(Count)));
        OnPropertyChanged(new("Item[]"));
        OnCollectionChanged(new(NotifyCollectionChangedAction.Reset));
    }
}
