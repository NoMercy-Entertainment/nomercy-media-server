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
using NoMercy.MediaProcessing.Images;

namespace NoMercy.Tests.MediaProcessing.Images;

[Trait("Category", "Unit")]
public sealed class MusicCoverNameKeyTests : IDisposable
{
    private const string AlbumId = "0a1b2c3d-1111-2222-3333-444455556666";

    private readonly string _dir = Path.Combine(
        Path.GetTempPath(),
        $"nm-covername-{Guid.NewGuid():N}"
    );

    public MusicCoverNameKeyTests() => Directory.CreateDirectory(_dir);

    public void Dispose()
    {
        if (Directory.Exists(_dir))
            Directory.Delete(_dir, recursive: true);
    }

    [Theory]
    [InlineData("album-" + AlbumId)]
    [InlineData("artist-" + AlbumId)]
    public void NameFor_AlbumOrArtist_HidesTheId(string slug)
    {
        MusicCoverNameKey key = new([1, 2, 3, 4]);

        string name = key.NameFor(slug);

        name.Should().NotContain(AlbumId);
        name.Should().MatchRegex("^[0-9a-f]{32}$");
        key.NameFor(slug).Should().Be(name);
    }

    [Fact]
    public void NameFor_DifferentSecret_GivesADifferentName()
    {
        new MusicCoverNameKey([1, 2, 3, 4])
            .NameFor("album-" + AlbumId)
            .Should()
            .NotBe(new MusicCoverNameKey([9, 9, 9, 9]).NameFor("album-" + AlbumId));
    }

    [Fact]
    public void NameFor_Playlist_KeepsTheRandomSlug()
    {
        new MusicCoverNameKey([1]).NameFor("playlist-abc").Should().Be("playlist-abc");
    }

    [Fact]
    public void LoadOrCreate_KeepsTheSameSecretAcrossLoads()
    {
        string path = Path.Combine(_dir, "cover.key");

        string first = MusicCoverNameKey.LoadOrCreate(path).NameFor("album-" + AlbumId);
        string second = MusicCoverNameKey.LoadOrCreate(path).NameFor("album-" + AlbumId);

        second.Should().Be(first);
    }

    [Fact]
    public void RenameFiles_RenamesGuessableFilesAndReportsTheStoredPaths()
    {
        MusicCoverNameKey key = new([1, 2, 3, 4]);
        File.WriteAllText(Path.Combine(_dir, $"album-{AlbumId}.jpg"), "a");
        File.WriteAllText(Path.Combine(_dir, "playlist-xyz.jpg"), "p");

        IReadOnlyDictionary<string, string> map = MusicCoverRenamer.RenameFiles(_dir, key);

        string hidden = $"/{key.NameFor("album-" + AlbumId)}.jpg";
        map.Should().ContainSingle();
        map[$"/album-{AlbumId}.jpg"].Should().Be(hidden);
        File.Exists(Path.Combine(_dir, $"album-{AlbumId}.jpg")).Should().BeFalse();
        File.ReadAllText(Path.Combine(_dir, hidden.TrimStart('/'))).Should().Be("a");
        File.Exists(Path.Combine(_dir, "playlist-xyz.jpg")).Should().BeTrue();
    }
}
