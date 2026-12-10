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

using Microsoft.EntityFrameworkCore;
using NoMercy.Database;
using NoMercy.Database.Models.Libraries;
using NoMercy.Events;
using NoMercy.Events.FileWatcher;
using NoMercy.NmSystem.SystemCalls;
using NoMercy.Storage;
using NoMercy.Storage.Validation;
using Serilog.Events;

namespace NoMercy.MediaProcessing.Files;

public partial class LibraryFileWatcher
{
    // ReSharper disable once InconsistentNaming
    private static readonly Lazy<LibraryFileWatcher> _instance = new(() =>
        new(_driverStore!, _storageFactoryStore!)
    );
    public static LibraryFileWatcher Instance => _instance.Value;

    private static IStorageDriver? _driverStore;
    private static IStorageFactory? _storageFactoryStore;

    private static FolderWatcher Fs => field ??= new(_driverStore!);
    private static IStorageDriver StorageDriver => _driverStore!;
    private static IStorageFactory StorageFactory => _storageFactoryStore!;

    private const int Delay = 10;

    private static readonly FileChangeCollector Collector = new(
        PublishFileEvent,
        ServerWriteLedger.Shared,
        TimeProvider.System,
        TimeSpan.FromSeconds(Delay),
        transcodeRoot: () => StoragePaths.TranscodeRoot
    );

    private static Timer? _tick;

    private static List<Library> _libraries = [];

    public LibraryFileWatcher(IStorageDriver storageDriver, IStorageFactory storageFactory)
    {
        _driverStore = storageDriver;
        _storageFactoryStore = storageFactory;
        Logger.System("Starting FileSystem Watcher", LogEventLevel.Debug);

        Fs.OnChanged += _onFileChanged;
        Fs.OnCreated += _onFileCreated;
        Fs.OnDeleted += _onFileDeleted;
        Fs.OnRenamed += _onFileRenamed;
        Fs.OnError += _onError;

        RefreshLibraryCache();
        Parallel.ForEach(_libraries, StartLibraryWatcher);

        _tick ??= new(_ => _ = TickSafe(), null, TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(1));
    }

    private static async Task TickSafe()
    {
        try
        {
            await Collector.TickAsync();
        }
        catch (Exception ex)
        {
            Logger.System($"FileWatcher tick failed: {ex.Message}", LogEventLevel.Error);
        }
    }

    internal static void BindStorage(IStorageDriver storageDriver, IStorageFactory storageFactory)
    {
        _driverStore = storageDriver;
        _storageFactoryStore = storageFactory;
    }

    internal static void StartLibraryWatcher(Library library)
    {
        List<string> paths = ResolvePaths(library);
        lock (WatchesLock)
        {
            StopWatch(library.Id);
            Watches[library.Id] = new(library, paths, AddLibraryWatcher(library));
        }
    }

    // A folder shared with another library keeps being watched: FolderWatcher keeps one
    // watcher per folder, so the libraries that share a stopped path re-watch it.
    internal static void StopLibraryWatcher(Ulid libraryId)
    {
        lock (WatchesLock)
        {
            _libraries = [.. _libraries.Where(library => library.Id != libraryId)];
            List<string> stoppedPaths = Watches.TryGetValue(
                libraryId,
                out LibraryWatch? watch
            ) switch
            {
                true => watch.Paths,
                false => [],
            };
            StopWatch(libraryId);

            List<Library> sharing =
            [
                .. Watches
                    .Values.Where(other =>
                        other.Paths.Intersect(stoppedPaths, StringComparer.OrdinalIgnoreCase).Any()
                    )
                    .Select(other => other.Library),
            ];
            foreach (Library library in sharing)
                StartLibraryWatcher(library);
        }
    }

    // Reads the libraries again and makes the watchers match them: removed libraries stop,
    // new libraries start, and a library whose folders changed is watched again.
    internal static void SyncLibraryWatchers()
    {
        if (_storageFactoryStore is null)
            return;

        RefreshLibraryCache();
        lock (WatchesLock)
        {
            foreach (
                Ulid gone in Watches.Keys.Except(_libraries.Select(library => library.Id)).ToList()
            )
                StopLibraryWatcher(gone);

            foreach (Library library in _libraries)
            {
                if (
                    Watches.TryGetValue(library.Id, out LibraryWatch? current)
                    && current.Paths.SequenceEqual(
                        ResolvePaths(library),
                        StringComparer.OrdinalIgnoreCase
                    )
                )
                    continue;
                StartLibraryWatcher(library);
            }
        }
    }

    private static void StopWatch(Ulid libraryId)
    {
        if (!Watches.Remove(libraryId, out LibraryWatch? watch))
            return;
        watch.Stop();
    }

    private sealed record LibraryWatch(Library Library, List<string> Paths, Action Stop);

    private static readonly Dictionary<Ulid, LibraryWatch> Watches = [];
    private static readonly object WatchesLock = new();

    public static void RefreshLibraryCache()
    {
        using MediaContext mediaContext = new();
        _libraries =
        [
            .. mediaContext
                .Libraries.Include(library => library.FolderLibraries)
                    .ThenInclude(folderLibrary => folderLibrary.Folder),
        ];
    }

    public static void SetRealtime(Ulid libraryId, bool realtime)
    {
        Library? library = _libraries.FirstOrDefault(item => item.Id == libraryId);
        if (library is not null)
            library.Realtime = realtime;
    }

    private static List<string> ResolvePaths(Library library) =>
        [
            .. library.FolderLibraries.Select(folderLibrary =>
                StorageFactory
                    .For(folderLibrary.Folder.Id, folderLibrary.Folder.DriverId, string.Empty)
                    .Driver.GetFullPath(folderLibrary.Folder.Path)
            ),
        ];

    // ReSharper disable once MemberCanBePrivate.Global
    public static Action AddLibraryWatcher(Library library)
    {
        // Resolve through the driver, not the IStorage facade: the facade's
        // GetFullPath is a LocalStorage-only escape hatch that throws on every
        // remote backend. FolderWatcher.CreateWatcher supports network (UNC)
        // paths via IsNetworkPath, so this must resolve for NFS / SMB backends
        // too, not just LocalStorage.
        List<string> paths = [];
        foreach (string path in ResolvePaths(library))
        {
            LibraryFolderVerdict verdict = LibraryFolderRules.Evaluate(path);
            if (verdict.Allowed)
                paths.Add(path);
            else
                Logger.System(
                    $"Not watching a folder of library '{library.Title}': {verdict.Reason}",
                    LogEventLevel.Warning
                );
        }

        List<Action> disposers = [];

        Task.Run(() =>
            {
                disposers = Fs.Watch(paths);
            })
            .Wait();

        return () =>
        {
            foreach (Action disposer in disposers)
                disposer();
        };
    }

    private void _onFileChanged(FileWatcherEventArgs e) => HandleFileChange(e);

    private void _onFileCreated(FileWatcherEventArgs e) => HandleFileChange(e);

    private void _onFileDeleted(FileWatcherEventArgs e) => HandleFileChange(e);

    private void _onFileRenamed(FileWatcherEventArgs e) => HandleFileChange(e);

    private void _onError(FileWatcherEventArgs e)
    {
        Logger.System(e, LogEventLevel.Error);
    }

    private static Library? GetLibraryByPath(string path)
    {
        return _libraries.FirstOrDefault(library =>
            library.Realtime
            && library.FolderLibraries.Any(folderLibrary =>
            {
                // Resolve through the driver, not the IStorage facade: the
                // facade's GetFullPath is a LocalStorage-only escape hatch that
                // throws on every remote backend, so a facade call here killed
                // folder matching for NFS / SMB libraries.
                string driverRoot = StorageFactory
                    .For(folderLibrary.Folder.Id, folderLibrary.Folder.DriverId, string.Empty)
                    .Driver.GetFullPath(folderLibrary.Folder.Path);
                return path.StartsWith(driverRoot, StringComparison.OrdinalIgnoreCase);
            })
        );
    }

    private void HandleFileChange(FileWatcherEventArgs e)
    {
        Library? library = GetLibraryByPath(e.Path);
        if (library is null)
            return;

        Collector.Handle(
            library,
            e.ChangeType,
            e.FullPath,
            e.ChangeType switch
            {
                WatcherChangeTypes.Renamed => e.OldFullPath,
                _ => null,
            },
            StorageDriver.DirectoryExists
        );
    }

    private static async Task PublishFileEvent(FileChangeGroup group)
    {
        if (!EventBusProvider.IsConfigured)
            return;

        // Deletes and renames go out one by one, in order. Created and changed files
        // share one folder import, so the last of them stands for the rest.
        FileChange? import = group.Changes.LastOrDefault(change =>
            change.ChangeType is WatcherChangeTypes.Created or WatcherChangeTypes.Changed
        );
        foreach (
            FileChange change in group.Changes.Where(change =>
                change.ChangeType is not (WatcherChangeTypes.Created or WatcherChangeTypes.Changed)
            )
        )
            await PublishChange(group, change);

        if (import is not null)
            await PublishChange(group, import);
    }

    private static async Task PublishChange(FileChangeGroup group, FileChange change)
    {
        switch (change.ChangeType)
        {
            case WatcherChangeTypes.Created:
            case WatcherChangeTypes.Changed:
                Logger.System(
                    $"FileWatcher: Publishing FileCreatedEvent for {group.FolderPath}",
                    LogEventLevel.Debug
                );
                await EventBusProvider.Current.PublishAsync(
                    new FileCreatedEvent
                    {
                        FolderPath = group.FolderPath,
                        LibraryId = group.Library.Id,
                        LibraryType = group.Library.Type,
                    }
                );
                break;

            case WatcherChangeTypes.Deleted:
                Logger.System(
                    $"FileWatcher: Publishing FileDeletedEvent for {change.FullPath}",
                    LogEventLevel.Debug
                );
                await EventBusProvider.Current.PublishAsync(
                    new FileDeletedEvent
                    {
                        FullPath = change.FullPath,
                        LibraryId = group.Library.Id,
                        LibraryType = group.Library.Type,
                    }
                );
                break;

            case WatcherChangeTypes.Renamed when change.OldFullPath is not null:
                Logger.System(
                    $"FileWatcher: Publishing FileRenamedEvent from {change.OldFullPath} to {change.FullPath}",
                    LogEventLevel.Debug
                );
                await EventBusProvider.Current.PublishAsync(
                    new FileRenamedEvent
                    {
                        OldFullPath = change.OldFullPath,
                        NewFullPath = change.FullPath,
                        LibraryId = group.Library.Id,
                        LibraryType = group.Library.Type,
                    }
                );
                break;

            case WatcherChangeTypes.Renamed:
                Logger.System(
                    $"FileWatcher: Rename detected but no OldFullPath, treating as Created for {group.FolderPath}",
                    LogEventLevel.Debug
                );
                await EventBusProvider.Current.PublishAsync(
                    new FileCreatedEvent
                    {
                        FolderPath = group.FolderPath,
                        LibraryId = group.Library.Id,
                        LibraryType = group.Library.Type,
                    }
                );
                break;
        }
    }
}
