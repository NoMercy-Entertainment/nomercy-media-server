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

using System.Reflection;
using NoMercy.Api.Controllers.V1.Music;
using NoMercy.Database.Queries.Music;
using NoMercy.Rune;
using Xunit;

namespace NoMercy.Tests.Api.Music;

/// <summary>The music start page: which slots a change refreshes, in today's order.</summary>
[Trait("Category", "Music")]
public class MusicStartPageTests
{
    private static readonly MethodInfo[] Slots =
    [
        .. typeof(MusicStartPageController)
            .GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly)
            .Where(method => method.GetCustomAttribute<SlotAttribute>() is not null)
            .OrderBy(method => method.MetadataToken),
    ];

    private static string[] SlotsChangedBy(string data) =>
        [
            .. Slots
                .Where(slot =>
                    slot.GetCustomAttributes()
                        .OfType<IUpdateRule>()
                        .Any(rule => rule.Rule.When == "changed" && rule.Rule.Data == data)
                )
                .Select(slot => slot.Name),
        ];

    [Fact]
    public void AMusicLike_RefreshesTheTopItemsAndTheFavoriteRows()
    {
        Assert.Equal(
            ["TopItems", "FavoriteArtists", "FavoriteAlbums"],
            SlotsChangedBy("MusicLike")
        );
    }

    [Fact]
    public void APlaylistChange_RefreshesThePlaylistRow()
    {
        Assert.Equal(["Playlists"], SlotsChangedBy("Playlist"));
    }

    [Fact]
    public void ALibraryChange_RefreshesTheNewestRows()
    {
        Assert.Equal(["Artists", "Albums", "Genres"], SlotsChangedBy("Library"));
    }

    // The store keeps "/name.jpg"; the server serves music images under /images/music, as every other music answer says.
    [Theory]
    [InlineData(MusicKind.Album)]
    [InlineData(MusicKind.Artist)]
    [InlineData(MusicKind.Playlist)]
    public void ACard_SendsItsCoverAsTheAddressTheServerServes(MusicKind kind)
    {
        MusicCardRow row = new(kind, "made-up-id", "Made-up", "/made-up.jpg", null, null, 3);

        Assert.Equal("/images/music/made-up.jpg", MusicStartPageController.Card(row).Cover);
    }

    [Fact]
    public void ACard_WithoutACover_SendsNone()
    {
        MusicCardRow row = new(MusicKind.Album, "made-up-id", "Made-up", "", null, null, 3);

        Assert.Null(MusicStartPageController.Card(row).Cover);
    }

    [Fact]
    public void ThePage_HasTodaysSevenParts_InTodaysOrder()
    {
        Assert.Equal(
            [
                "TopItems",
                "FavoriteArtists",
                "FavoriteAlbums",
                "Playlists",
                "Artists",
                "Albums",
                "Genres",
            ],
            Slots.Select(slot => slot.Name)
        );
    }
}
