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

using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using NoMercy.Database;
using NoMercy.Database.Models.Libraries;
using NoMercy.Database.Models.Media;
using NoMercy.Encoder.Profiles;
using NoMercy.MediaProcessing.Libraries;
using NoMercy.NmSystem.Domain;

namespace NoMercy.Tests.MediaProcessing.Libraries;

public class DefaultEncodingPresetLinkerRememberTests : IDisposable
{
    private readonly SqliteConnection _connection;
    private readonly MediaContext _context;
    private readonly InMemoryProfileMemory _memory = new();

    public DefaultEncodingPresetLinkerRememberTests()
    {
        _connection = new("DataSource=:memory:");
        _connection.Open();

        using (SqliteCommand pragma = _connection.CreateCommand())
        {
            pragma.CommandText = "PRAGMA foreign_keys = OFF;";
            pragma.ExecuteNonQuery();
        }

        DbContextOptions<MediaContext> options = new DbContextOptionsBuilder<MediaContext>()
            .UseSqlite(_connection)
            .Options;

        _context = new(options);
        _context.Database.EnsureCreated();
    }

    public void Dispose()
    {
        _context.Dispose();
        _connection.Dispose();
    }

    private sealed class InMemoryProfileMemory : ILibraryProfileMemory
    {
        private readonly Dictionary<string, IReadOnlyList<Ulid>> _store = [];

        public Task<IReadOnlyList<Ulid>> RecalledAsync(string libraryType, CancellationToken ct) =>
            Task.FromResult(_store.GetValueOrDefault(libraryType) ?? []);

        public Task RememberAsync(
            string libraryType,
            IReadOnlyList<Ulid> presetIds,
            CancellationToken ct
        )
        {
            _store[libraryType] = presetIds;
            return Task.CompletedTask;
        }
    }

    private EncodingPreset SeedPreset(string name)
    {
        EncodingPreset preset = new()
        {
            Id = Ulid.NewUlid(),
            Name = name,
            ProfileJson = "{}",
            IsBuiltIn = true,
        };
        _context.EncodingPresets.Add(preset);
        _context.SaveChanges();
        return preset;
    }

    private async Task<Folder> SeedFolderAsync()
    {
        Folder folder = new()
        {
            Id = Ulid.NewUlid(),
            Path = $"/media/{Ulid.NewUlid()}",
            DriverId = Ulid.NewUlid(),
        };
        _context.Folders.Add(folder);
        await _context.SaveChangesAsync();
        return folder;
    }

    private DefaultEncodingPresetLinker NewLinker() =>
        new(_context, NullLogger<DefaultEncodingPresetLinker>.Instance, _memory);

    private async Task<List<Ulid>> LinkedAsync(Ulid folderId) =>
        await _context
            .EncodingPresetFolders.Where(l => l.FolderId == folderId)
            .Select(l => l.PresetId)
            .ToListAsync();

    [Fact]
    public async Task AttachDefaultIfMissingAsync_TypeWithRememberedChoice_LinksTheRememberedPresets()
    {
        SeedPreset(BuiltinPresets.DefaultPresetName);
        EncodingPreset hevc = SeedPreset("1080p HEVC 10-bit");
        EncodingPreset hdr = SeedPreset("4K HDR HEVC");
        await _memory.RememberAsync(MediaTypes.MovieMediaType, [hevc.Id, hdr.Id], default);
        Folder folder = await SeedFolderAsync();

        bool attached = await NewLinker()
            .AttachDefaultIfMissingAsync(folder.Id, MediaTypes.MovieMediaType);

        attached.Should().BeTrue();
        (await LinkedAsync(folder.Id)).Should().BeEquivalentTo(new[] { hevc.Id, hdr.Id });
    }

    [Fact]
    public async Task AttachDefaultIfMissingAsync_OtherTypeHasNoMemory_StillGetsRemuxFactoryDefault()
    {
        EncodingPreset remux = SeedPreset(BuiltinPresets.DefaultPresetName);
        EncodingPreset hevc = SeedPreset("1080p HEVC 10-bit");
        await _memory.RememberAsync(MediaTypes.MovieMediaType, [hevc.Id], default);
        Folder folder = await SeedFolderAsync();

        await NewLinker().AttachDefaultIfMissingAsync(folder.Id, MediaTypes.TvMediaType);

        (await LinkedAsync(folder.Id)).Should().Equal(remux.Id);
    }

    [Fact]
    public async Task AttachDefaultIfMissingAsync_RememberedPresetWasDeleted_FallsBackToFactoryDefault()
    {
        EncodingPreset remux = SeedPreset(BuiltinPresets.DefaultPresetName);
        await _memory.RememberAsync(MediaTypes.MovieMediaType, [Ulid.NewUlid()], default);
        Folder folder = await SeedFolderAsync();

        await NewLinker().AttachDefaultIfMissingAsync(folder.Id, MediaTypes.MovieMediaType);

        (await LinkedAsync(folder.Id)).Should().Equal(remux.Id);
    }

    [Fact]
    public async Task AttachDefaultIfMissingAsync_MusicLibrary_LinksTheMusicDefaultNotRemux()
    {
        SeedPreset(BuiltinPresets.DefaultPresetName);
        EncodingPreset flac = SeedPreset(BuiltinPresets.DefaultMusicPresetName);
        Folder folder = await SeedFolderAsync();

        await NewLinker().AttachDefaultIfMissingAsync(folder.Id, MediaTypes.MusicMediaType);

        (await LinkedAsync(folder.Id)).Should().Equal(flac.Id);
    }

    [Fact]
    public async Task RememberChoiceAsync_PresetIds_AreRecalledForThatTypeOnly()
    {
        EncodingPreset hevc = SeedPreset("1080p HEVC 10-bit");

        await NewLinker().RememberChoiceAsync(MediaTypes.TvMediaType, [hevc.Id]);

        (await _memory.RecalledAsync(MediaTypes.TvMediaType, default)).Should().Equal(hevc.Id);
        (await _memory.RecalledAsync(MediaTypes.MovieMediaType, default)).Should().BeEmpty();
    }

    [Fact]
    public async Task RememberChoiceAsync_EmptyChoice_KeepsThePreviousMemory()
    {
        EncodingPreset hevc = SeedPreset("1080p HEVC 10-bit");
        await _memory.RememberAsync(MediaTypes.TvMediaType, [hevc.Id], default);

        await NewLinker().RememberChoiceAsync(MediaTypes.TvMediaType, []);

        (await _memory.RecalledAsync(MediaTypes.TvMediaType, default)).Should().Equal(hevc.Id);
    }
}
