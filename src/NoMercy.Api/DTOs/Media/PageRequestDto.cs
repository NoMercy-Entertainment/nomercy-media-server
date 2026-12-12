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

using Microsoft.AspNetCore.Mvc;
using NoMercy.NmSystem.Configuration;

namespace NoMercy.Api.DTOs.Media;

public class PageRequestDto
{
    private int _page;
    private int _take = RuntimeServerSettings.Current.TitlesPerPage;

    [FromQuery(Name = "page")]
    public int Page
    {
        get => _page;
        set =>
            _page = (value < 0) switch
            {
                true => 0,
                false => value,
            };
    }

    // Clamp so a caller can't force an unbounded materialization with e.g.
    // ?take=500000. The maximum is generous relative to the default, so normal
    // paging is unaffected; a non-positive take falls back to the setting.
    [FromQuery(Name = "take")]
    public int Take
    {
        get => _take;
        set =>
            _take = (value < 1) switch
            {
                true => RuntimeServerSettings.Current.TitlesPerPage,
                false => Math.Min(value, RuntimeServerSettings.MaximumTitlesPerPage),
            };
    }

    [FromQuery(Name = "version")]
    public string? Version { get; set; }
}
