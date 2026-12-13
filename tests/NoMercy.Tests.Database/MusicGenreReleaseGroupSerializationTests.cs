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

using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using NoMercy.Database.Models.Music;

namespace NoMercy.Tests.Database;

[Trait("Category", "Unit")]
public class MusicGenreReleaseGroupSerializationTests
{
    [Fact]
    public void Serialize_ReleaseGroupId_UsesItsOwnFieldNameNotTheTrackOne()
    {
        Guid genreId = Guid.NewGuid();
        Guid releaseGroupId = Guid.NewGuid();

        JObject json = JObject.Parse(
            JsonConvert.SerializeObject(
                new MusicGenreReleaseGroup { GenreId = genreId, ReleaseGroupId = releaseGroupId }
            )
        );

        Assert.Equal(releaseGroupId, (Guid)json["release_group_id"]!);
        Assert.Equal(genreId, (Guid)json["genre_id"]!);
        Assert.Null(json["track_id"]);
    }
}
