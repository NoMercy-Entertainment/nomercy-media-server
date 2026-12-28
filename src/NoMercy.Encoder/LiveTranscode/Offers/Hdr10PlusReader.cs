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
using NoMercy.Encoder.Composition;
using NoMercy.Encoder.Infrastructure;

namespace NoMercy.Encoder.LiveTranscode.Offers;

/// <summary>Looks for HDR10+ on the first frame: ffprobe does not name it in the list of streams.</summary>
public sealed class Hdr10PlusReader(IProcessRunner processRunner, EncoderOptions options)
{
    private const string Hdr10PlusMark = "SMPTE2094-40";

    private static readonly string[] FirstFrameArguments =
    [
        "-v",
        "quiet",
        "-print_format",
        "json",
        "-select_streams",
        "v:0",
        "-read_intervals",
        "%+#1",
        "-show_frames",
        "-show_entries",
        "frame=side_data_list",
    ];

    /// <param name="inputArguments">What ffprobe needs before the input, for example its format.</param>
    /// <returns>False as well when the frame cannot be read: the picture then stays plain HDR10.</returns>
    public async Task<bool> IsOnFirstFrameAsync(
        string input,
        string[] inputArguments,
        CancellationToken ct
    )
    {
        ProcessResult result = await processRunner.RunAsync(
            options.FfprobePath,
            [.. FirstFrameArguments, .. inputArguments, input],
            workingDirectory: null,
            ct
        );
        return result.IsSuccess
            && JObject
                .Parse(result.StdOut)
                .SelectTokens("frames[*].side_data_list[*].side_data_type")
                .Any(type =>
                    type.Value<string>()?.Contains(Hdr10PlusMark, StringComparison.Ordinal) == true
                );
    }
}
