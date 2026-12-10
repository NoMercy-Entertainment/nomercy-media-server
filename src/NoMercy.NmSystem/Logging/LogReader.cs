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

using System.Text.Json;
using NoMercy.NmSystem.Dto;
using NoMercy.NmSystem.SystemCalls;
using NoMercy.Storage;
using Serilog.Events;

namespace NoMercy.NmSystem.Logging;

public static class LogReader
{
    /// <summary>The most lines one request can hold in memory.</summary>
    public const int MaxNewestLines = 10_000;

    private static readonly byte[] ByteOrderMark = [0xEF, 0xBB, 0xBF];

    /// <summary>The newest matching lines, oldest first, read from the end of each file.</summary>
    public static async Task<List<LogEntry>> GetNewestLogsAsync(
        IStorage storage,
        string logDirectoryPath,
        int limit,
        Func<LogEntry, bool>? filter = null,
        CancellationToken ct = default
    )
    {
        if (!await storage.ExistsAsync(logDirectoryPath, ct))
            throw new DirectoryNotFoundException($"Log directory not found: {logDirectoryPath}");

        limit = Math.Clamp(limit, 0, MaxNewestLines);
        if (limit == 0)
            return [];

        List<LogEntry> runLines = await NewestOfAsync("run-*.jsonl");
        List<LogEntry> textLines = await NewestOfAsync("*.txt");

        return
        [
            .. runLines
                .Concat(WithoutRunFileTwins(textLines, runLines))
                .OrderByDescending(entry => entry.Time)
                .DistinctBy(Identity)
                .Take(limit)
                .Reverse(),
        ];

        async Task<List<LogEntry>> NewestOfAsync(string pattern)
        {
            List<LogEntry> newest = [];
            // The dates in the names sort the files; the newest one sets the bar for the rest.
            foreach (
                StorageEntry file in storage
                    .List(logDirectoryPath, pattern, false)
                    .OrderByDescending(entry => entry.Path, StringComparer.Ordinal)
            )
            {
                DateTime oldestWanted = (newest.Count < limit) switch
                {
                    true => DateTime.MinValue,
                    false => newest[^1].Time - TwinWindow,
                };
                List<LogEntry> lines = await ReadNewestAsync(
                    file.Path,
                    limit,
                    oldestWanted,
                    filter,
                    ct
                );
                newest =
                [
                    .. newest
                        .Concat(lines)
                        .OrderByDescending(entry => entry.Time)
                        .DistinctBy(Identity)
                        .Take(limit),
                ];
            }

            return newest;
        }
    }

    private static (string, string, string, long) Identity(LogEntry entry) =>
        (entry.Type, entry.Level, entry.Message, entry.Time.Ticks / TimeSpan.TicksPerSecond);

    private static async Task<List<LogEntry>> ReadNewestAsync(
        string path,
        int limit,
        DateTime oldestWanted,
        Func<LogEntry, bool>? filter,
        CancellationToken ct
    )
    {
        Dictionary<(string, string, string, long), LogEntry> found = [];
        try
        {
            // Serilog keeps the live file open for writing, so share it.
            await using FileStream stream = new(
                path,
                FileMode.Open,
                FileAccess.Read,
                FileShare.ReadWrite | FileShare.Delete
            );

            await foreach (ReadOnlyMemory<byte> line in ReverseLineReader.ReadAsync(stream, ct))
            {
                if (Parse(line.Span) is not { } entry)
                    continue;

                Unquoted(entry);
                if (entry.Time < oldestWanted)
                    break;

                if (filter is not null && !filter(entry))
                    continue;

                if (found.TryAdd(Identity(entry), entry) && found.Count == limit)
                    break;
            }
        }
        catch (IOException exception)
        {
            Logger.App($"Error reading {path}: {exception.Message}", LogEventLevel.Error);
        }

        return [.. found.Values];
    }

    private static LogEntry? Parse(ReadOnlySpan<byte> line)
    {
        if (line.StartsWith(ByteOrderMark))
            line = line[ByteOrderMark.Length..];
        if (line.Length < 2)
            return null;

        try
        {
            return JsonSerializer.Deserialize<LogEntry>(line);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>
    /// Reads every entry across both log formats the server writes: the legacy
    /// rolling <c>log*.txt</c> files (still the only sink for the static
    /// <see cref="Logger"/> API) and the current per-run <c>run-*.jsonl</c> files
    /// (the sink for every <c>ILogger&lt;T&gt;</c> call site, i.e. the majority of
    /// the codebase since the L1-L8 logging migration). Reading only <c>*.txt</c>
    /// made the dashboard's log search blind to almost everything actually logged
    /// today. Entries mirrored into a run file from the legacy bridge (same log
    /// call, two sinks) are deduplicated by (type, level, message, second).
    /// </summary>
    public static async Task<List<LogEntry>> GetLogsAsync(
        IStorage storage,
        string logDirectoryPath,
        Func<LogEntry, bool>? filter = null
    )
    {
        bool dirExists = await storage.ExistsAsync(logDirectoryPath, CancellationToken.None);
        if (!dirExists)
            throw new DirectoryNotFoundException($"Log directory not found: {logDirectoryPath}");

        IReadOnlyList<StorageEntry> textEntries = storage.List(logDirectoryPath, "*.txt", false);
        IReadOnlyList<StorageEntry> jsonlEntries = storage.List(
            logDirectoryPath,
            "run-*.jsonl",
            false
        );
        IEnumerable<LogEntry>[] textChunks = await Task.WhenAll(
            textEntries.Select(entry => ProcessFileAsync(storage, entry.Path, null))
        );
        IEnumerable<LogEntry>[] runChunks = await Task.WhenAll(
            jsonlEntries.Select(entry => ProcessFileAsync(storage, entry.Path, null))
        );

        List<LogEntry> runLines = [.. runChunks.SelectMany(chunk => chunk)];
        foreach (LogEntry entry in runLines)
            entry.Time = entry.Time.ToUniversalTime();

        List<LogEntry> logEntries = [.. runLines];
        logEntries.AddRange(
            WithoutRunFileTwins(textChunks.SelectMany(chunk => chunk).Select(Unquoted), runLines)
        );

        return
        [
            .. logEntries
                .Where(entry => filter is null || filter(entry))
                .DistinctBy(entry =>
                    (
                        entry.Type,
                        entry.Level,
                        entry.Message,
                        Second: entry.Time.Ticks / TimeSpan.TicksPerSecond
                    )
                ),
        ];
    }

    // Older servers wrote each bridged line to both files; the text twin is
    // JSON-quoted and stamped a few milliseconds later.
    private static readonly TimeSpan TwinWindow = TimeSpan.FromSeconds(2);

    private static IEnumerable<LogEntry> WithoutRunFileTwins(
        IEnumerable<LogEntry> textLines,
        List<LogEntry> runLines
    )
    {
        ILookup<(string, string, string), DateTime> runTimes = runLines.ToLookup(
            entry => (entry.Type, entry.Level, entry.Message),
            entry => entry.Time
        );

        return textLines.Where(entry =>
            !runTimes[(entry.Type, entry.Level, entry.Message)]
                .Any(time => (time - entry.Time).Duration() <= TwinWindow)
        );
    }

    private static LogEntry Unquoted(LogEntry entry)
    {
        entry.Time = entry.Time.ToUniversalTime();
        string message = entry.Message;
        if (message.Length < 2 || message[0] != '"' || message[^1] != '"')
            return entry;

        try
        {
            entry.Message = JsonSerializer.Deserialize<string>(message) ?? message;
        }
        catch (JsonException)
        {
            // Not a JSON string after all; keep it as written.
        }

        return entry;
    }

    public static async Task<List<LogEntry>> GetLatestRunLogsAsync(
        IStorage storage,
        string logDirectoryPath,
        Func<LogEntry, bool>? filter = null
    )
    {
        bool dirExists = await storage.ExistsAsync(logDirectoryPath, CancellationToken.None);
        if (!dirExists)
            return [];

        IReadOnlyList<StorageEntry> entries = storage.List(logDirectoryPath, "run-*.jsonl", false);
        StorageEntry? latest = entries
            .OrderByDescending(e => e.LastModified)
            .ThenByDescending(e => e.Path, StringComparer.Ordinal)
            .FirstOrDefault();
        if (latest is null)
            return [];

        IEnumerable<LogEntry> logs = await ProcessFileAsync(storage, latest.Path, filter);
        return [.. logs];
    }

    private static async Task<IEnumerable<LogEntry>> ProcessFileAsync(
        IStorage storage,
        string filePath,
        Func<LogEntry, bool>? filter
    )
    {
        List<LogEntry> logEntries = [];

        if (!storage.Exists(filePath))
        {
            Logger.App($"File not found: {filePath}", LogEventLevel.Warning);
            return logEntries;
        }

        try
        {
            // Serilog holds log.txt open with FileShare.ReadWrite|Delete (we
            // pass shared:true to the file sink). storage.OpenRead defaults
            // to FileShare.Read, which the OS rejects against Serilog's live
            // writer — every reload of the dashboard's log view hit
            // 'The process cannot access the file ... because it is being
            // used by another process'. Open the log file directly with
            // ReadWrite|Delete so co-existing readers/writers don't collide.
            await using FileStream fileStream = new(
                filePath,
                FileMode.Open,
                FileAccess.Read,
                FileShare.ReadWrite | FileShare.Delete
            );
            using StreamReader reader = new(fileStream);

            while (await reader.ReadLineAsync() is { } line)
                try
                {
                    LogEntry? logEntry = JsonSerializer.Deserialize<LogEntry>(line);
                    if (logEntry != null && (filter == null || filter(logEntry)))
                        logEntries.Add(logEntry);
                }
                catch (JsonException)
                {
                    // Skip malformed lines
                }
        }
        catch (Exception ex)
        {
            Logger.App($"Error processing file {filePath}: {ex.Message}", LogEventLevel.Error);
        }

        return logEntries;
    }
}
