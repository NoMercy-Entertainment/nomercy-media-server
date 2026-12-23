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

namespace NoMercy.PluginSdk;

/// <summary>Copies a plugin package and stops at the size the server allows.</summary>
public static class PluginDownload
{
    private const int BufferBytes = 80 * 1024;
    private const long BytesPerMegabyte = 1024 * 1024;

    /// <exception cref="HttpRequestException">The source holds more than the maximum.</exception>
    public static async Task CopyWithinAsync(
        Stream source,
        Stream destination,
        long maximumBytes,
        CancellationToken ct = default
    )
    {
        byte[] buffer = new byte[BufferBytes];
        long copied = 0;
        int read;

        while ((read = await source.ReadAsync(buffer, ct)) > 0)
        {
            copied += read;
            ThrowWhenOver(copied, maximumBytes);
            await destination.WriteAsync(buffer.AsMemory(0, read), ct);
        }
    }

    /// <summary>Refuses a size the sender announced, before a byte is read.</summary>
    /// <exception cref="HttpRequestException">The size is over the maximum.</exception>
    public static void ThrowWhenOver(long? bytes, long maximumBytes)
    {
        if (bytes > maximumBytes)
            throw new HttpRequestException(
                HttpRequestError.ConfigurationLimitExceeded,
                $"The package is larger than {maximumBytes / BytesPerMegabyte} MB, the most this server downloads."
            );
    }
}
