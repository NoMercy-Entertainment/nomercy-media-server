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

using System.Net;

namespace NoMercy.Notifications.Push;

/// <summary>How long to wait before each new try; the length is the number of retries.</summary>
public sealed record PushRetrySettings(params TimeSpan[] Delays)
{
    public static PushRetrySettings Default { get; } =
        new(TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(5));
}

/// <summary>
/// Tries again only when the relay cannot have taken the message: no connection, or a
/// refusal (429, 503). After a timeout it may have, and a second try would notify twice.
/// </summary>
public class RetryingPushRelayClient(
    IPushRelayClient inner,
    PushHealth health,
    PushRetrySettings? settings = null
) : IPushRelayClient
{
    private readonly TimeSpan[] _delays = (settings ?? PushRetrySettings.Default).Delays;

    public async Task DispatchAsync(
        string channel,
        IReadOnlyList<PushRelayEntry> entries,
        string accessToken,
        string? audience = null,
        CancellationToken cancellationToken = default
    )
    {
        for (int attempt = 0; ; attempt++)
        {
            try
            {
                await inner.DispatchAsync(
                    channel,
                    entries,
                    accessToken,
                    audience,
                    cancellationToken
                );
                health.Delivered();
                return;
            }
            catch (HttpRequestException exception)
                when (attempt < _delays.Length && NeverTaken(exception)) { }
            catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
            {
                await health.FailedAsync("relay", exception);
                throw;
            }

            await Task.Delay(_delays[attempt], cancellationToken);
        }
    }

    private static bool NeverTaken(HttpRequestException exception) =>
        exception.StatusCode is HttpStatusCode.TooManyRequests or HttpStatusCode.ServiceUnavailable
        || exception.HttpRequestError
            is HttpRequestError.ConnectionError
                or HttpRequestError.NameResolutionError
                or HttpRequestError.SecureConnectionError;
}
