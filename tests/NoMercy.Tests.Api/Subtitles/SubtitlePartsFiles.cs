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

using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Newtonsoft.Json.Linq;
using NoMercy.Api.Middleware;
using NoMercy.Api.Services.Subtitles;
using NoMercy.NmSystem.Monitoring;
using NoMercy.Storage;

namespace NoMercy.Tests.Api.Subtitles;

/// <summary>A served folder on real temporary files, asked through the real file middleware.</summary>
internal sealed class SubtitlePartsFiles : IDisposable
{
    private readonly ServedFolderRegistry _registry = new();
    private readonly Mock<IStorage> _storage = new();
    private int _opened;

    public SubtitlePartsFiles(SubtitleWindowSettings? settings = null)
    {
        Root = Directory.CreateTempSubdirectory("nm-subtitle-parts-").FullName;
        Library = Directory.CreateDirectory(Path.Combine(Root, "library")).FullName;
        CacheFolder = Path.Combine(Root, "cache");
        Settings = settings ?? new SubtitleWindowSettings();
        Indexes = new(CacheFolder, Settings);
        FolderId = Ulid.NewUlid();
        _registry.Add(FolderId, Ulid.NewUlid(), string.Empty);

        _storage
            .Setup(s => s.Exists(It.IsAny<string>()))
            .Returns(
                (string path) =>
                    StorageFails ? throw new IOException("made up") : File.Exists(FullPath(path))
            );
        _storage
            .Setup(s => s.Size(It.IsAny<string>()))
            .Returns((string path) => new FileInfo(FullPath(path)).Length);
        _storage
            .Setup(s => s.LastModified(It.IsAny<string>()))
            .Returns((string path) => File.GetLastWriteTimeUtc(FullPath(path)));
        _storage
            .Setup(s => s.OpenRead(It.IsAny<string>()))
            .Returns(
                (string path) =>
                {
                    Interlocked.Increment(ref _opened);
                    BeforeOpen?.Invoke();
                    return File.OpenRead(FullPath(path));
                }
            );
    }

    public string Root { get; }

    public string Library { get; }

    public string CacheFolder { get; }

    public Ulid FolderId { get; }

    public SubtitleWindowSettings Settings { get; }

    public SubtitleIndexStore Indexes { get; set; }

    public Action? BeforeOpen { get; set; }

    public bool StorageFails { get; set; }

    public IServedFolderRegistry Folders => _registry;

    public void Delete(string name) => File.Delete(FullPath(name));

    public SubtitleIndexSweep Sweep() => new(CacheFolder, _registry, StorageFactory());

    private IStorageFactory StorageFactory()
    {
        Mock<IStorageFactory> factory = new();
        factory
            .Setup(f => f.For(It.IsAny<Ulid>(), It.IsAny<Ulid>(), It.IsAny<string>()))
            .Returns(_storage.Object);
        return factory.Object;
    }

    public int Opened => Volatile.Read(ref _opened);

    public void Write(string name, byte[] bytes) => File.WriteAllBytes(FullPath(name), bytes);

    public void Write(string name, string text) => File.WriteAllText(FullPath(name), text);

    public async Task<(int Status, JObject Body)> GetAsync(string path, string query = "")
    {
        DefaultHttpContext context = new();
        context.Request.Path = $"/{FolderId}/{path}";
        context.Request.QueryString = new(query);
        context.Response.Body = new MemoryStream();

        DynamicStaticFilesMiddleware middleware = new(
            next =>
            {
                next.Response.StatusCode = StatusCodes.Status404NotFound;
                return Task.CompletedTask;
            },
            _registry,
            NullLogger<DynamicStaticFilesMiddleware>.Instance,
            subtitleIndexes: Indexes
        );
        await middleware.InvokeAsync(context, StorageFactory(), new MediaActivityMonitor());

        context.Response.Body.Position = 0;
        using StreamReader reader = new(context.Response.Body);
        string text = await reader.ReadToEndAsync();
        return (context.Response.StatusCode, text.StartsWith('{') ? JObject.Parse(text) : []);
    }

    public void Dispose() => Directory.Delete(Root, recursive: true);

    private string FullPath(string name) => Path.Combine(Library, name);
}
