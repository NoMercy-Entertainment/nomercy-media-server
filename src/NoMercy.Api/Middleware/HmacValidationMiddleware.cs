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

using System.Text;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Primitives;
using Newtonsoft.Json;
using NoMercy.Encoder.Composition;
using NoMercy.Encoder.Distribution;

namespace NoMercy.Api.Middleware;

/// <summary>
/// Validates HMAC signatures on inbound requests routed to
/// /api/v1/distribution/* and /api/v1/worker/*.
///
/// Each request must carry:
///   X-NoMercy-Timestamp  — unix seconds (UTC)
///   X-NoMercy-Signature  — base64(hmac_sha256(key, stringToSign))
///
/// Replay window: 5 minutes either side of now (a worker's clock may run a
/// little ahead).  Requests outside it are rejected.  There is no nonce, so a
/// captured request can be replayed within the window.
///
/// Body size: at most <see cref="HmacValidationOptions.MaxBodyBytes"/> is read
/// before the signature is known to be good; larger bodies get 413.
///
/// Progress-push path is exempt (spec: anonymous):
///   /api/v1/distribution/workers/{id}/tasks/{id}/progress
///
/// Remote-worker token introspection (Phase 4.9)
/// ──────────────────────────────────────────────
/// When a request carries X-NoMercy-WorkerToken the middleware first
/// checks whether that token is active via
/// <see cref="ILicenseTokenClient.IntrospectAsync"/>.  If active the
/// token's secret is used to verify the HMAC; if not the request is
/// rejected with 401.  The introspect result is cached for 30 s inside
/// the client — this path does not block on network I/O for every request.
///
/// <see cref="EncoderOptions"/> is injected as the configured singleton that
/// AddNoMercyEncoder registers. It is not in the options system, so asking for
/// IOptions&lt;EncoderOptions&gt; would hand back an empty instance without the key.
/// </summary>
public class HmacValidationMiddleware(
    RequestDelegate next,
    EncoderOptions encoderOptions,
    IOptions<HmacValidationOptions> hmacOptions,
    ILicenseTokenClient? licenseTokenClient = null
)
{
    private static readonly TimeSpan ReplayWindow = TimeSpan.FromMinutes(5);

    // Paths exempt from HMAC (anonymous per spec).
    private static readonly string[] ExemptSuffixes = ["/progress"];

    // Private key object: only this middleware can mark a request as verified.
    private static readonly object VerifiedItemKey = new();

    /// <summary>
    /// True when this middleware checked the request's signature and it was valid.
    /// Exempt and unprotected paths are never marked.
    /// </summary>
    public static bool IsVerified(HttpContext context) =>
        context.Items.ContainsKey(VerifiedItemKey);

    public async Task InvokeAsync(HttpContext context)
    {
        string path = context.Request.Path.Value ?? string.Empty;

        if (!IsProtected(path) || IsExempt(path))
        {
            await next(context);
            return;
        }

        // Determine the signing secret.
        // Remote-worker path: X-NoMercy-WorkerToken is present → introspect it.
        string? workerToken = context.Request.Headers[HmacRequestHeaders.WorkerToken].ToString();
        string? secret;

        // Latent risk: any token the license service reports active becomes the HMAC
        // secret here, whichever cluster it was issued to. No ILicenseTokenClient is
        // registered today, so this branch never runs; before one is, introspection
        // must also check that the token was issued to THIS cluster.
        if (!string.IsNullOrWhiteSpace(workerToken) && licenseTokenClient is not null)
        {
            IntrospectResult introspect = await licenseTokenClient
                .IntrospectAsync(workerToken, context.RequestAborted)
                .ConfigureAwait(false);

            if (!introspect.Active)
            {
                await WriteHmacError(
                    context,
                    "worker_token_invalid",
                    introspect.Message ?? "Worker token is not active"
                );
                return;
            }

            // The worker token IS the secret used for HMAC on this request.
            secret = workerToken;
        }
        else
        {
            secret = encoderOptions.DistributedEncodingSigningKey;
        }

        if (string.IsNullOrWhiteSpace(secret))
        {
            // Signing key absent but path is protected — reject rather than
            // pass through. A missing key means distributed encoding is
            // misconfigured; passing through silently would bypass all HMAC
            // authentication on these endpoints.
            context.Response.StatusCode = StatusCodes.Status503ServiceUnavailable;
            context.Response.ContentType = "application/json";
            await context.Response.WriteAsync(
                "{\"error\":\"hmac_unavailable\",\"detail\":\"Distributed encoding signing key is not configured.\"}",
                Encoding.UTF8
            );
            return;
        }

        if (
            !context.Request.Headers.TryGetValue(
                HmacRequestHeaders.Timestamp,
                out StringValues tsHeader
            ) || !long.TryParse(tsHeader.ToString(), out long timestamp)
        )
        {
            await WriteHmacError(
                context,
                "missing_timestamp",
                "X-NoMercy-Timestamp header is required"
            );
            return;
        }

        if (
            !context.Request.Headers.TryGetValue(
                HmacRequestHeaders.Signature,
                out StringValues sigHeader
            ) || string.IsNullOrWhiteSpace(sigHeader.ToString())
        )
        {
            await WriteHmacError(
                context,
                "missing_signature",
                "X-NoMercy-Signature header is required"
            );
            return;
        }

        long maxBodyBytes = hmacOptions.Value.MaxBodyBytes;
        byte[]? body = (context.Request.ContentLength > maxBodyBytes) switch
        {
            true => null,
            false => await ReadBufferedBodyAsync(context.Request, maxBodyBytes),
        };
        if (body is null)
        {
            await WriteBodyTooLarge(context, maxBodyBytes);
            return;
        }

        HmacSigner signer = new(secret);
        bool valid = signer.Verify(
            context.Request.Method,
            path,
            timestamp,
            body,
            sigHeader.ToString(),
            ReplayWindow
        );

        if (!valid)
        {
            await WriteHmacError(
                context,
                "signature_invalid",
                "HMAC signature verification failed"
            );
            return;
        }

        context.Items[VerifiedItemKey] = true;
        await next(context);
    }

    private bool IsProtected(string path)
    {
        string routed = WithMajorVersion(path);
        return hmacOptions.Value.ProtectedPrefixes.Any(prefix =>
            routed.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)
        );
    }

    // The router reads v1, v1.0 and v01 as one API version; the prefix list names only v1.
    internal static string WithMajorVersion(string path)
    {
        const string api = "/api/v";
        if (!path.StartsWith(api, StringComparison.OrdinalIgnoreCase))
            return path;

        int end = path.IndexOf('/', api.Length);
        string version = (end < 0) switch
        {
            true => path[api.Length..],
            false => path[api.Length..end],
        };
        int digits = 0;
        while (digits < version.Length && char.IsAsciiDigit(version[digits]))
            digits++;

        if (digits == 0 || !int.TryParse(version[..digits], out int major))
            return path;

        return $"{api}{major}{((end < 0) switch { true => string.Empty, false => path[end..] })}";
    }

    private static bool IsExempt(string path) =>
        ExemptSuffixes.Any(suffix => path.EndsWith(suffix, StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// Reads the body for verification and rewinds it so the controller can still read it.
    /// Returns null, having read at most one chunk past the limit, when the body is
    /// larger than <paramref name="maxBytes"/>: a chunked request carries no
    /// Content-Length, so the limit is also enforced while reading.
    /// </summary>
    private static async Task<byte[]?> ReadBufferedBodyAsync(HttpRequest request, long maxBytes)
    {
        request.EnableBuffering();
        using MemoryStream buffer = new();
        byte[] chunk = new byte[81920];
        int read;
        while ((read = await request.Body.ReadAsync(chunk, request.HttpContext.RequestAborted)) > 0)
        {
            if (buffer.Length + read > maxBytes)
                return null;
            buffer.Write(chunk, 0, read);
        }

        request.Body.Position = 0;
        return buffer.ToArray();
    }

    private static async Task WriteBodyTooLarge(HttpContext context, long maxBytes)
    {
        context.Response.StatusCode = StatusCodes.Status413PayloadTooLarge;
        context.Response.ContentType = "application/json";

        object body = new
        {
            error = "payload_too_large",
            detail = $"Signed requests may carry at most {maxBytes} bytes.",
        };

        await context.Response.WriteAsync(JsonConvert.SerializeObject(body), Encoding.UTF8);
    }

    private static async Task WriteHmacError(HttpContext context, string reason, string detail)
    {
        context.Response.StatusCode = StatusCodes.Status401Unauthorized;
        context.Response.ContentType = "application/json";

        object body = new
        {
            error = "hmac_invalid",
            reason,
            detail,
        };

        await context.Response.WriteAsync(JsonConvert.SerializeObject(body), Encoding.UTF8);
    }
}
