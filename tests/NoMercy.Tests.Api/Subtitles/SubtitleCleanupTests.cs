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
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Newtonsoft.Json.Linq;
using NoMercy.Api.Services.Subtitles;
using NoMercy.Database;
using NoMercy.Queue.MediaServer.Jobs;
using NoMercy.Storage;
using NoMercy.Tests.Api.Infrastructure;
using NoMercyQueue.Core.Interfaces;
using Xunit;

namespace NoMercy.Tests.Api.Subtitles;

public sealed class SubtitleCleanupTests
{
    private const string Name = "Made.Up.eng.full.ass";
    private const string Other = "Other.eng.full.ass";

    private const string Script =
        "[Events]\n"
        + "Format: Layer, Start, End, Style, Name, MarginL, MarginR, MarginV, Effect, Text\n"
        + "Dialogue: 0,0:00:01.00,0:00:02.00,Default,,0,0,0,,one\n";

    private const string Longer =
        Script + "Dialogue: 0,0:00:03.00,0:00:04.00,Default,,0,0,0,,two\n";

    private static async Task<SubtitlePartsFiles> IndexedAsync()
    {
        SubtitlePartsFiles files = new();
        files.Write(Name, Script);
        files.Write(Other, Script);
        await files.GetAsync(Name + "/parts");
        await files.GetAsync(Other + "/parts");
        return files;
    }

    private static string[] Indexes(SubtitlePartsFiles files) =>
        Directory.GetFiles(files.CacheFolder);

    // The image pass of the job fails here: the other caches are swept all the same.
    private static ImageCacheMaintenanceCronJob NightlyCleanUp(ICacheSweep sweep)
    {
        Mock<IDbContextFactory<MediaContext>> broken = new();
        broken
            .Setup(x => x.CreateDbContextAsync(It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException("made up"));
        Mock<IConfigurationStore> store = new();
        return new(
            new(store.Object),
            new(broken.Object),
            new(Mock.Of<IStorage>(), NullLogger<ImageCacheSweeper>.Instance),
            new(),
            NullLogger<ImageCacheMaintenanceCronJob>.Instance,
            [sweep]
        );
    }

    [Fact]
    public async Task ExecuteAsync_ASubtitleThatWasRemoved_LeavesNoIndexOfIt()
    {
        using SubtitlePartsFiles files = await IndexedAsync();
        files.Delete(Name);

        await NightlyCleanUp(files.Sweep()).ExecuteAsync(string.Empty);

        Indexes(files).Should().HaveCount(1);
        (int status, _) = await files.GetAsync(Other + "/parts");
        status.Should().Be(200);
    }

    [Fact]
    public async Task SweepAsync_ASubtitleThatChanged_DropsItsOldIndex()
    {
        using SubtitlePartsFiles files = await IndexedAsync();
        files.Write(Name, Longer);

        await files.Sweep().SweepAsync(CancellationToken.None);

        Indexes(files).Should().HaveCount(1);
    }

    [Fact]
    public async Task Get_AChangedSubtitle_ReplacesItsIndex()
    {
        using SubtitlePartsFiles files = await IndexedAsync();
        files.Write(Name, Longer);

        (_, JObject header) = await files.GetAsync(Name + "/parts");

        header.Value<int>("events").Should().Be(2);
        Indexes(files).Should().HaveCount(2);
    }

    [Fact]
    public async Task SweepAsync_UnchangedSubtitles_KeepsTheirIndexes()
    {
        using SubtitlePartsFiles files = await IndexedAsync();
        string[] before = Indexes(files);

        await files.Sweep().SweepAsync(CancellationToken.None);

        Indexes(files).Should().BeEquivalentTo(before);
    }

    [Fact]
    public async Task SweepAsync_AFolderNoLongerServed_DropsItsIndexes()
    {
        using SubtitlePartsFiles files = await IndexedAsync();
        files.Folders.Remove(files.FolderId);

        await files.Sweep().SweepAsync(CancellationToken.None);

        Indexes(files).Should().BeEmpty();
    }

    [Fact]
    public async Task SweepAsync_AStorageThatCannotBeRead_KeepsTheIndexes()
    {
        using SubtitlePartsFiles files = await IndexedAsync();
        files.StorageFails = true;

        await files.Sweep().SweepAsync(CancellationToken.None);

        Indexes(files).Should().HaveCount(2);
    }

    [Fact]
    public async Task SweepAsync_LeftOverPartialFiles_DropsOnlyTheOldOnes()
    {
        using SubtitlePartsFiles files = await IndexedAsync();
        string old = Path.Combine(files.CacheFolder, "left.idx.old.tmp");
        string fresh = Path.Combine(files.CacheFolder, "left.idx.new.tmp");
        File.WriteAllText(old, "half");
        File.WriteAllText(fresh, "half");
        File.SetLastWriteTimeUtc(old, DateTime.UtcNow.AddDays(-1));

        await files.Sweep().SweepAsync(CancellationToken.None);

        File.Exists(old).Should().BeFalse();
        File.Exists(fresh).Should().BeTrue();
    }

    [Fact]
    public async Task Get_ARefusedRequest_CarriesNoSignInError()
    {
        using SubtitlePartsFiles files = await IndexedAsync();

        (int status, JObject body) = await files.GetAsync(Name + "/parts", "?from=-1");

        status.Should().Be(400);
        body.Properties()
            .Select(property => property.Name)
            .Should()
            .Equal("type", "title", "status", "detail", "instance");
    }

    [Fact]
    public void Services_TheNightlyCleanUp_SweepsTheSubtitleIndexes()
    {
        using NoMercyApiFactory factory = new();
        using IServiceScope scope = factory.Services.CreateScope();

        scope
            .ServiceProvider.GetServices<ICacheSweep>()
            .Should()
            .ContainSingle(sweep => sweep is SubtitleIndexSweep);
    }
}
