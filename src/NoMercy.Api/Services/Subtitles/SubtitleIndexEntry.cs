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

namespace NoMercy.Api.Services.Subtitles;

/// <summary>One event of the index: its times and where its line is in the file.</summary>
public readonly record struct SubtitleIndexEntry(
    int Number,
    long StartMs,
    long EndMs,
    long Offset,
    int Length,
    int DataBytes
);
