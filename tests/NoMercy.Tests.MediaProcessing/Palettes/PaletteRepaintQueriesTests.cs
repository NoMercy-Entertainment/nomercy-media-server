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
using NoMercy.Database.Models.Media;
using NoMercy.Database.Models.Music;
using NoMercy.Database.Queries.Images;
using NoMercy.MediaProcessing.Images.Palettes;
using NoMercy.MediaProcessing.Images.Palettes.Sources;

namespace NoMercy.Tests.MediaProcessing.Palettes;

[Trait("Category", "Unit")]
public sealed class PaletteRepaintQueriesTests
{
    private const string Painted = """{"cover":{"dominant":"#0D36A4FF"}}""";

    [Fact]
    public async Task Every_track_is_handed_out_once_also_when_it_has_colors()
    {
        Track[] tracks =
        [
            .. Enumerable
                .Range(0, 7)
                .Select(index => new Track
                {
                    Id = Guid.NewGuid(),
                    Name = index.ToString(),
                    _colorPalette = Painted,
                }),
        ];
        await using MediaContext context = await LibraryWithAsync(tracks);

        List<string> handedOut = [];
        for (int offset = 0; offset < 9; offset += 3)
            handedOut.AddRange(
                await PaletteRepaintQueries.PageAsync(context, "track", offset, batchSize: 3)
            );

        handedOut.Should().BeEquivalentTo(tracks.Select(track => track.Id.ToString()));
        List<string> afterTheLast = await PaletteRepaintQueries.PageAsync(context, "track", 9, 3);
        afterTheLast.Should().BeEmpty();
    }

    [Fact]
    public void Every_type_it_walks_has_a_painter()
    {
        PaletteRepaintQueries
            .Types.Should()
            .OnlyContain(type => DefaultPaletteSourceRegistry.Instance.Resolve(type) != null);
    }

    [Fact]
    public async Task Every_type_it_walks_can_be_read()
    {
        await using MediaContext context = await LibraryWithAsync(
            new Image { FilePath = "/a.jpg", Type = "still" }
        );

        foreach (string type in PaletteRepaintQueries.Types)
            (await PaletteRepaintQueries.PageAsync(context, type, 0, 10)).Should().BeEmpty(type);
    }

    [Fact]
    public void A_backdrop_is_read_from_its_small_copy()
    {
        Image backdrop = new() { FilePath = "/a.jpg", Type = "backdrop" };

        ImagePaletteSource
            .PictureUrl(backdrop)
            .Should()
            .Be("https://image.tmdb.org/t/p/w342/a.jpg");
    }

    private static async Task<MediaContext> LibraryWithAsync(params object[] rows)
    {
        DbContextOptions<MediaContext> options = new DbContextOptionsBuilder<MediaContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;
        MediaContext context = new(options);
        context.AddRange(rows);
        await context.SaveChangesAsync();
        return context;
    }
}
