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

namespace NoMercy.Database.Models.Media;

/// <summary>
/// The kinds the metadata names. Sprite, thumbnails, chapters and fonts are spelled
/// as a scanned <see cref="VideoTrack"/> spells them, so both sources share one row.
/// </summary>
public static class VideoFileStreamKind
{
    public const string Video = "video";
    public const string Audio = "audio";
    public const string Subtitle = "subtitle";
    public const string Sprite = "sprite";
    public const string Thumbnails = "thumbnails";
    public const string Font = "font";
    public const string FontList = "fonts";
    public const string ChapterFile = "chapters";
    public const string ChapterMarker = "chapter_marker";
}
