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

namespace NoMercy.Encoder.PostProcess;

/// <summary>
/// The WEBVTT NOTE line that tells a chapters.vtt built from the segment
/// analysis from one that came from the source file. Only a marked file may be
/// replaced by a later analysis, and the chapter classifier never reads it.
/// </summary>
public static class ChapterFileMark
{
    public const string FromAnalysis = "NOTE nomercy:chapters-from-analysis";

    public static bool IsFromAnalysis(string vtt) =>
        vtt.Split('\n').Any(line => line.Trim() == FromAnalysis);
}
