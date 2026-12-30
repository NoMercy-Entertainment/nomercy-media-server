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

using Newtonsoft.Json.Linq;

namespace NoMercy.Encoder.LiveTranscode.Offers;

/// <summary>Names the container of a single file as the playback contract does.</summary>
public static class ContainerNameReader
{
    private const string Unknown = "other";
    private const string QuickTimeBrand = "qt";

    private static readonly Dictionary<string, string> Names = new()
    {
        ["avi"] = "avi",
        ["flv"] = "flv",
        ["asf"] = "asf",
        ["ogg"] = "ogg",
        ["mpeg"] = "mpeg_ps",
        ["mp3"] = "mp3",
        ["flac"] = "flac",
        ["wav"] = "wav",
    };

    public static string Read(JObject ffprobe, string fileName, bool hasPicture)
    {
        string format = ffprobe["format"]?.Value<string>("format_name") ?? "";
        string extension = fileName[(fileName.LastIndexOf('.') + 1)..].ToLowerInvariant();
        return format.Split(',')[0] switch
        {
            "mov" => ReadMovFamily(ffprobe, hasPicture),
            "matroska" => extension is "webm" or "mka" ? extension : "mkv",
            "mpegts" => extension is "m2ts" ? extension : "ts",
            string name => Names.GetValueOrDefault(name, Unknown),
        };
    }

    private static string ReadMovFamily(JObject ffprobe, bool hasPicture)
    {
        string? brand = ffprobe["format"]?["tags"]?.Value<string>("major_brand")?.Trim();
        if (brand is QuickTimeBrand)
            return "mov";
        return hasPicture ? "mp4" : "m4a";
    }
}
