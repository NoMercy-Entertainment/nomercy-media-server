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

namespace NoMercy.Pages.Pictures;

public sealed record PictureOptions
{
    /// <summary>The folder the stored pictures live in, one sub folder per type (original, w500 ...).</summary>
    public required string SourceRoot { get; init; }

    /// <summary>The folder the resized pictures are kept in.</summary>
    public required string CacheRoot { get; init; }

    public string Format { get; init; } = "webp";

    /// <summary>How long a client may keep a picture. A rendition never changes, so this is long.</summary>
    public TimeSpan CacheFor { get; init; } = TimeSpan.FromDays(365);

    /// <summary>The widths each screen class may get. A request snaps up to the next width, so the cache stays small.</summary>
    public IReadOnlyDictionary<string, int[]> Widths { get; init; } =
        new Dictionary<string, int[]>
        {
            ["phone"] = [185, 342, 500, 780],
            ["tablet"] = [342, 500, 780, 1280],
            ["desktop"] = [342, 780, 1280, 1920],
            ["tv"] = [342, 780, 1280, 1920, 3840],
        };
}
