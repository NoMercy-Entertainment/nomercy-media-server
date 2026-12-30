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

using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.IdentityModel.JsonWebTokens;

namespace NoMercy.Api.Services.Cast;

// What a TV said when it refused a forwarded request. Only short words pass, never a token.
internal sealed partial record CastRefusalReport(string Reason, string TvEnv, long? SecondsLeft)
{
    private const string NotStated = "not stated";

    public static CastRefusalReport From(byte[] body, string? authorization)
    {
        string reason = NotStated;
        string tvEnv = NotStated;
        try
        {
            using JsonDocument document = JsonDocument.Parse(body);
            if (
                document.RootElement.ValueKind == JsonValueKind.Object
                && document.RootElement.TryGetProperty("params", out JsonElement parameters)
                && parameters.ValueKind == JsonValueKind.Object
            )
            {
                reason = Word(parameters, "reason");
                tvEnv = Word(parameters, "tvEnv");
            }
        }
        catch (JsonException)
        {
            // An older TV may answer without a problem body: the status is still logged.
        }

        return new(reason, tvEnv, SecondsUntilExpiry(authorization));
    }

    private static string Word(JsonElement parameters, string name) =>
        parameters.TryGetProperty(name, out JsonElement value)
        && value.ValueKind == JsonValueKind.String
        && value.GetString() is string text
        && ShortWord().IsMatch(text)
            ? text
            : NotStated;

    private static long? SecondsUntilExpiry(string? authorization)
    {
        string token = authorization?.Split(' ')[^1] ?? string.Empty;
        JsonWebTokenHandler handler = new();
        if (!handler.CanReadToken(token))
            return null;

        DateTime expiresAt = handler.ReadJsonWebToken(token).ValidTo;
        return expiresAt == DateTime.MinValue
            ? null
            : (long)(expiresAt - DateTime.UtcNow).TotalSeconds;
    }

    [GeneratedRegex("^[A-Za-z_-]{0,40}$", RegexOptions.None, matchTimeoutMilliseconds: 1000)]
    private static partial Regex ShortWord();
}
