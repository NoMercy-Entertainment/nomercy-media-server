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
using NoMercy.Database.Streams;
using NoMercy.MediaProcessing.Files;
using NoMercy.MediaProcessing.Files.FileStreams;
using NoMercy.Storage;

namespace NoMercy.Tests.MediaProcessing.Files.FileStreams;

[Trait("Category", "Unit")]
public sealed class VideoFileStreamTests : IDisposable
{
    private const string HostFolder = "/films/Paper.Lanterns";
    private const string FileFields = "\"file_hash\":\"0a1b\",\"file_size\":2048";

    private readonly SqliteConnection _connection = new("Data Source=:memory:");
    private readonly DbContextOptions<MediaContext> _options;

    public VideoFileStreamTests()
    {
        _connection.Open();
        _options = new DbContextOptionsBuilder<MediaContext>().UseSqlite(_connection).Options;
        using MediaContext context = new(_options);
        context.Database.EnsureCreated();
    }

    public void Dispose() => _connection.Dispose();

    // The shapes come from a census of a real library; every name is made up.
    private static Metadata ScannedMetadata() =>
        new()
        {
            Filename = "/Paper.Lanterns.m3u8",
            Folder = "/Paper.Lanterns",
            HostFolder = HostFolder,
            _video =
                $$"""[{"width":1920,"height":1080,"codec":null,"bit_rate":null,"file_name":"/video_1920x1080/a.m3u8",{{FileFields}}}]""",
            _audio =
                $$"""[{"language":"jpn","codec":"aac","bit_rate":null,"channels":null,"channel_layout":null,"sample_rate":null,"file_name":"/audio_jpn_aac/a.m3u8",{{FileFields}}},{"language":"eng","codec":"eac3","bit_rate":640,"channels":6,"channel_layout":"5.1","sample_rate":48000,"file_name":"/audio_eng_eac3/a.m3u8",{{FileFields}}}]""",
            _subtitles =
                $$"""[{"language":"eng","codec":"ass","type":"full","file_name":"/subtitles/a.eng.full.ass",{{FileFields}}},{"language":"eng","codec":"vtt","type":"full","file_name":"/subtitles/a.eng.full.vtt",{{FileFields}}}]""",
            _previews =
                """[{"width":320,"height":180,"image_file_name":"/thumbs_320x180.webp","image_file_hash":"1c","image_file_size":10,"time_file_name":"/thumbs_320x180.vtt","time_file_hash":"2d","time_file_size":20}]""",
            _fonts =
                $$"""[{"file_name":"/fonts/b.ttf",{{FileFields}}},{"file_name":"/fonts/a.ttf",{{FileFields}}}]""",
            _fonts_file = $$"""{"file_name":"/fonts.json",{{FileFields}}}""",
            _chapters_file =
                $$"""{"source":"analysis","file_name":"/chapters.vtt",{{FileFields}}}""",
            _chapters =
                """[{"id":1,"start_time":0,"end_time":90,"title":"Opening"},{"id":2,"start_time":90,"end_time":600,"title":"Part A"}]""",
        };

    private static VideoFile ScannedFile(Ulid? metadataId) =>
        new()
        {
            Filename = "/Paper.Lanterns.m3u8",
            Folder = "/Paper.Lanterns",
            HostFolder = HostFolder,
            Share = "share",
            MetadataId = metadataId,
            Subtitles =
                """[{"index":0,"language":"eng","type":"full","ext":"vtt"},{"index":0,"language":"eng","type":"full","ext":"ass"},{"language":"dut","type":"downloaded","ext":"vtt"}]""",
            _tracks =
                """[{"file":"/chapters.vtt","kind":"chapters"},{"file":"/thumbs_160x90.webp","kind":"sprite"},{"file":"/thumbs_320x180.webp","kind":"sprite"},{"file":"/fonts.json","kind":"fonts"},{"file":"/skipper.vtt","kind":"skippers"},{"file":"/b.vtt","kind":"subtitles","label":"Signs","language":"eng","ext":"vtt"},{"file":"/thumbs_320x180.vtt","kind":"thumbnails"}]""",
        };

    private async Task ScanAsync(Metadata metadata)
    {
        await using MediaContext context = new(_options);
        FileRepository repository = Repository(context);
        await repository.StoreVideoFile(ScannedFile(await repository.StoreMetadata(metadata)));
    }

    private async Task SeedUnfilledFileAsync()
    {
        await using MediaContext context = new(_options);
        Metadata metadata = ScannedMetadata();
        context.Metadata.Add(metadata);
        context.VideoFiles.Add(ScannedFile(metadata.Id));
        await context.SaveChangesAsync();
    }

    private static FileRepository Repository(MediaContext context) =>
        new(context, new Mock<IStorageDriver>().Object);

    private async Task<List<VideoFileStream>> ShouldMatchTheJsonAsync()
    {
        await using MediaContext context = new(_options);
        VideoFile file = await context.VideoFiles.Include(row => row.Metadata).SingleAsync();
        List<VideoFileStream> rows = await context.VideoFileStreams.AsNoTracking().ToListAsync();
        VideoFileStreamParity.Differences(file, file.Metadata, rows).Should().BeEmpty();
        return rows;
    }

    private VideoFileStreamBackfill Backfill()
    {
        Mock<IDbContextFactory<MediaContext>> contextFactory = new();
        contextFactory
            .Setup(factory => factory.CreateDbContextAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => new MediaContext(_options));
        return new(contextFactory.Object);
    }

    [Theory]
    [InlineData("video", 1)]
    [InlineData("audio", 2)]
    [InlineData("subtitle", 3)]
    [InlineData("sprite", 2)]
    [InlineData("thumbnails", 1)]
    [InlineData("font", 2)]
    [InlineData("fonts", 1)]
    [InlineData("chapters", 1)]
    [InlineData("chapter_marker", 2)]
    [InlineData("skippers", 1)]
    [InlineData("subtitles", 1)]
    public void Map_AFileNamedInTwoLists_BecomesOneRow(string kind, int expected)
    {
        Metadata metadata = ScannedMetadata();

        List<VideoFileStream> rows = VideoFileStreamMapper.Map(ScannedFile(metadata.Id), metadata);

        rows.Count(row => row.Kind == kind).Should().Be(expected);
    }

    [Fact]
    public void Map_EveryCensusShape_RebuildsTheSameJson()
    {
        Metadata metadata = ScannedMetadata();
        VideoFile file = ScannedFile(metadata.Id);

        List<VideoFileStream> rows = VideoFileStreamMapper.Map(file, metadata);

        VideoFileStreamParity.Differences(file, metadata, rows).Should().BeEmpty();
        rows.Should().OnlyContain(row => row.VideoFileId == file.Id);
    }

    [Fact]
    public void Differences_OneChangedField_NamesThatField()
    {
        Metadata metadata = ScannedMetadata();
        VideoFile file = ScannedFile(metadata.Id);
        List<VideoFileStream> rows = VideoFileStreamMapper.Map(file, metadata);
        rows.Single(row => row is { Kind: "audio", MetadataPosition: 1 }).Channels = 2;

        VideoFileStreamParity
            .Differences(file, metadata, rows)
            .Should()
            .Equal("Audio [1].channels");
    }

    [Fact]
    public async Task StoreVideoFile_FirstScan_WritesTheRowsBesideTheJson()
    {
        await ScanAsync(ScannedMetadata());

        (await ShouldMatchTheJsonAsync()).Should().HaveCount(17);
    }

    [Fact]
    public async Task StoreVideoFile_Rescan_ReplacesTheRowsWithoutDoubles()
    {
        await ScanAsync(ScannedMetadata());
        Metadata rescanned = ScannedMetadata();
        rescanned._fonts = "[]";

        await ScanAsync(rescanned);

        (await ShouldMatchTheJsonAsync()).Should().HaveCount(15);
    }

    [Fact]
    public async Task StoreMetadata_OfAKnownFile_RefreshesItsRows()
    {
        await ScanAsync(ScannedMetadata());
        Metadata changed = ScannedMetadata();
        changed._chapters = "[]";
        await using MediaContext context = new(_options);

        await Repository(context).StoreMetadata(changed);

        (await ShouldMatchTheJsonAsync()).Should().HaveCount(15);
    }

    [Fact]
    public async Task UpdateVideoFileSubtitles_WritesTheNewSubtitleRow()
    {
        await ScanAsync(ScannedMetadata());
        await using MediaContext context = new(_options);
        Ulid fileId = await context.VideoFiles.Select(file => file.Id).SingleAsync();

        int updated = await Repository(context)
            .UpdateVideoFileSubtitlesAsync(
                fileId,
                """[{"language":"fre","type":"downloaded","ext":"vtt"}]"""
            );

        updated.Should().Be(1);
        (await ShouldMatchTheJsonAsync()).Should().ContainSingle(row => row.Language == "fre");
    }

    [Fact]
    public async Task RepointPreviewTracks_PointsTheRowsAtTheNewSheet()
    {
        await ScanAsync(ScannedMetadata());
        await using MediaContext context = new(_options);

        await Repository(context).RepointPreviewTracksAsync(HostFolder, "wide.webp", "wide.vtt");

        (await ShouldMatchTheJsonAsync())
            .Should()
            .ContainSingle(row => row.Kind == "thumbnails" && row.FileName == "/wide.vtt");
    }

    [Fact]
    public async Task Backfill_RunTwice_LeavesTheRowsOfTheFirstRun()
    {
        await SeedUnfilledFileAsync();

        int first = await Backfill().RunAsync();
        List<VideoFileStream> filled = await ShouldMatchTheJsonAsync();
        int second = await Backfill().RunAsync();

        (first, second).Should().Be((1, 0));
        filled.Should().HaveCount(17);
        (await ShouldMatchTheJsonAsync()).Should().BeEquivalentTo(filled);
    }

    [Fact]
    public async Task Backfill_WhenAWriteStopsHalfway_LeavesNoRowsAndFillsLater()
    {
        await SeedUnfilledFileAsync();
        await ExecuteAsync(
            "CREATE TRIGGER stop BEFORE INSERT ON VideoFileStreams WHEN NEW.Kind = 'skippers' BEGIN SELECT RAISE(ABORT, 'stopped'); END"
        );
        Func<Task> interrupted = () => Backfill().RunAsync();
        await interrupted.Should().ThrowAsync<DbUpdateException>();
        await using (MediaContext context = new(_options))
            (await context.VideoFileStreams.CountAsync()).Should().Be(0);

        await ExecuteAsync("DROP TRIGGER stop");
        await Backfill().RunAsync();

        (await ShouldMatchTheJsonAsync()).Should().HaveCount(17);
    }

    private async Task ExecuteAsync(string sql)
    {
        await using SqliteCommand command = _connection.CreateCommand();
        command.CommandText = sql;
        await command.ExecuteNonQueryAsync();
    }
}
