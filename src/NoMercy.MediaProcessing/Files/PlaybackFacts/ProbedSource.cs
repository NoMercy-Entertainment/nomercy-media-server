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
using NoMercy.Database.Models.Media;

namespace NoMercy.MediaProcessing.Files.PlaybackFacts;

/// <summary>What ffprobe said about one input, raw and as facts.</summary>
public sealed record ProbedSource(JObject Ffprobe, VideoFacts? Video, List<SoundFacts> Sounds);
