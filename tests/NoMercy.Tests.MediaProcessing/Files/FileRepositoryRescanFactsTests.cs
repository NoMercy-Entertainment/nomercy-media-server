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

using FluentAssertions;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Moq;
using NoMercy.Database;
using NoMercy.Database.Models.Media;
using NoMercy.MediaProcessing.Files;
using NoMercy.Storage;

namespace NoMercy.Tests.MediaProcessing.Files;

public class FileRepositoryRescanFactsTests : IDisposable
{
    private const string FileName = "/film.mkv";

    private readonly SqliteConnection _connection = new("Data Source=:memory:");
    private readonly MediaContext _context;

    public FileRepositoryRescanFactsTests()
    {
        _connection.Open();
        _context = new(new DbContextOptionsBuilder<MediaContext>().UseSqlite(_connection).Options);
        _context.Database.EnsureCreated();
    }

    public void Dispose()
    {
        _context.Dispose();
        _connection.Dispose();
        GC.SuppressFinalize(this);
    }

    private static Metadata MakeRow(List<StoredVideo> videos, List<StoredAudio> sounds) =>
        new()
        {
            Filename = FileName,
            Folder = "/film",
            HostFolder = "/media/film",
            Type = MediaType.Movie,
            StoredVideos = videos,
            StoredAudios = sounds,
        };

    private static StoredVideo ScanFile(long size) =>
        new()
        {
            IsSourceFile = true,
            FileName = FileName,
            FileSize = size,
        };

    private static StoredAudio ScanSoundFolder(string hash) =>
        new()
        {
            Language = "eng",
            FileName = "/audio_eng/audio_eng.m3u8",
            FileHash = hash,
            FileSize = 10,
        };

    private async Task<Metadata> StoreAsync(Metadata scanned)
    {
        await new FileRepository(_context, new Mock<IStorageDriver>().Object).StoreMetadata(
            scanned
        );
        _context.ChangeTracker.Clear();
        return await _context.Metadata.AsNoTracking().SingleAsync();
    }

    private Task<Metadata> StoreProbedRowAsync()
    {
        StoredVideo file = ScanFile(size: 1000);
        file.Container = "mkv";
        file.TotalKbps = 9500;
        file.Facts = new() { Codec = "H264", BitDepth = 10 };
        StoredAudio inside = new()
        {
            IsSourceFile = true,
            Language = "eng",
            FileName = FileName,
            Facts = new() { Codec = "Dts", Channels = 6 },
        };
        StoredAudio folder = ScanSoundFolder(hash: "a");
        folder.Facts = new() { Codec = "Aac", Channels = 2 };
        return StoreAsync(MakeRow([file], [folder, inside]));
    }

    [Fact]
    public async Task StoreMetadata_RescanOfTheSameFiles_KeepsWhatTheProbeFound()
    {
        Metadata probed = await StoreProbedRowAsync();

        Metadata rescanned = await StoreAsync(
            MakeRow([ScanFile(size: 1000)], [ScanSoundFolder(hash: "a")])
        );

        rescanned.StoredVideos.Should().BeEquivalentTo(probed.StoredVideos);
        rescanned.StoredAudios.Should().BeEquivalentTo(probed.StoredAudios);
        rescanned.StoredAudios.Should().HaveCount(2);
    }

    [Fact]
    public async Task StoreMetadata_RescanOfAReplacedFile_DropsItsFactsOnly()
    {
        await StoreProbedRowAsync();

        Metadata rescanned = await StoreAsync(
            MakeRow([ScanFile(size: 2000)], [ScanSoundFolder(hash: "a")])
        );

        StoredVideo file = rescanned.StoredVideos.Should().ContainSingle().Subject;
        file.IsProbed.Should().BeFalse();
        file.Facts.Should().BeNull();
        file.FileSize.Should().Be(2000);
        rescanned
            .StoredAudios.Should()
            .ContainSingle()
            .Which.Facts.Should()
            .Be(new SoundFacts { Codec = "Aac", Channels = 2 });
    }

    [Fact]
    public async Task StoreMetadata_RescanOfAReplacedSoundFolder_DropsItsFacts()
    {
        await StoreProbedRowAsync();

        Metadata rescanned = await StoreAsync(
            MakeRow([ScanFile(size: 1000)], [ScanSoundFolder(hash: "b")])
        );

        rescanned.StoredAudios[0].Facts.Should().BeNull();
        rescanned.StoredVideos[0].Facts?.BitDepth.Should().Be(10);
    }
}
