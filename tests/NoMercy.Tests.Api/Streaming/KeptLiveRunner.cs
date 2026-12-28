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

using System.Threading.Channels;
using NoMercy.Encoder.LiveTranscode;

namespace NoMercy.Tests.Api.Streaming;

/// <summary>Stands in for ffmpeg: keeps the command of each run, and runs until the session ends.</summary>
public sealed class KeptLiveRunner : ILiveFfmpegRunner
{
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(20);

    private readonly Channel<LiveRunInput> _runs = Channel.CreateUnbounded<LiveRunInput>();

    public int Count => _runs.Reader.Count;

    public async Task RunAsync(LiveRunInput input, LiveSession session, CancellationToken ct)
    {
        _runs.Writer.TryWrite(input);
        await Task.Delay(Timeout.InfiniteTimeSpan, ct);
    }

    /// <returns>The next runs, each as the text of its ffmpeg arguments, in a fixed order.</returns>
    public async Task<string[]> ReadCommandsAsync(int count)
    {
        using CancellationTokenSource timeLimit = new(Patience);
        List<string> commands = [];
        while (commands.Count < count)
        {
            LiveRunInput input = await _runs.Reader.ReadAsync(timeLimit.Token);
            commands.Add(string.Join(' ', LiveFfmpegArgumentBuilder.Build(input)));
        }
        return [.. commands.Order(StringComparer.Ordinal)];
    }
}
