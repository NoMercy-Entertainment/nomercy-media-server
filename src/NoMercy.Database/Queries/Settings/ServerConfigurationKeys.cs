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

using NoMercy.Database.Queries.Anime;
using NoMercy.Database.Queries.Dashboard;

namespace NoMercy.Database.Queries.Settings;

/// <summary>Keys of server-wide settings stored in the Configuration table.</summary>
public static class ServerConfigurationKeys
{
    public const string ServerName = ServerNameSetting.Key;

    public const string AnimeCarouselOrderThemes = AnimeCarouselSettings.ThemesKey;
    public const string AnimeCarouselOrderDemographics = AnimeCarouselSettings.DemographicsKey;
    public const string AnimeCarouselOrderSeasons = AnimeCarouselSettings.SeasonsKey;
}
