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

using Moq;
using NoMercy.Database.Viewers;
using NoMercy.NmSystem.Information;
using NoMercy.Pages.Media.Info.Remote;
using NoMercy.Providers.TMDB.Client;

namespace NoMercy.Tests.Pages.Media;

/// <summary>The remote side of the info page for a test that reads only what the server holds: TMDB knows no title and adult content is off.</summary>
internal static class NoTmdb
{
    public static IMovieMetadataProvider Movies => Mock.Of<IMovieMetadataProvider>();

    public static ITvShowMetadataProvider Shows => Mock.Of<ITvShowMetadataProvider>();

    public static IServerConfiguration Config =>
        Mock.Of<IServerConfiguration>(config => config.ShowAdultContent == false);

    public static RemotePeople People(Viewer viewer) =>
        new(Mock.Of<IPersonMetadataProvider>(), viewer);

    public static RemoteTitles Titles(Viewer viewer) => new(Movies, Shows, Config, viewer);
}
