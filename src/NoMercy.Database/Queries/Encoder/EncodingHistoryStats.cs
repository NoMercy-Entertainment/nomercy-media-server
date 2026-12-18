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

namespace NoMercy.Database.Queries.Encoder;

public record EncodingHistoryStats(
    [property: JsonProperty("total_encodes")] int TotalEncodes,
    [property: JsonProperty("total_input_bytes")] long TotalInputBytes,
    [property: JsonProperty("total_output_bytes")] long TotalOutputBytes,
    [property: JsonProperty("average_speed")] double AverageSpeed,
    [property: JsonProperty("average_compression_ratio")] double AverageCompressionRatio,
    [property: JsonProperty("average_fps")] double AverageFps
);
