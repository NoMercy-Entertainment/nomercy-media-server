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
using Newtonsoft.Json.Linq;
using NoMercy.Rune;
using NoMercy.Rune.Engine;

namespace NoMercy.Problems;

/// <summary>Writes a <see cref="ServerError"/> as the engine's problem plus the catalogue fields as RFC 9457 extension members.</summary>
public static class ProblemAnswer
{
    public const string MediaType = "application/problem+json";

    private static readonly JsonSerializer Serializer = JsonSerializer.Create(RuneJson.Settings);

    public static JObject Body(ServerError error, string? instance, string? traceId)
    {
        ProblemCode code = error.Code;
        Problem problem = Problem.Plain(code.Status, error.Detail) with
        {
            Title = code.Title,
            Instance = instance,
            TraceId = traceId,
        };

        JObject body = JObject.FromObject(problem, Serializer);
        body["code"] = code.Code;
        body["id"] = code.Id;
        body["family"] = code.Family;
        body["severity"] = code.Severity.ToString().ToLowerInvariant();
        body["suggestion"] = code.Suggestion;

        // Context keys go out as written: the engine's camelCase resolver would rename them.
        if (error.Context.Count > 0)
            body["context"] = new JObject(
                error.Context.Select(entry => new JProperty(entry.Key, entry.Value))
            );

        return body;
    }

    public static string Write(ServerError error, string? instance, string? traceId) =>
        Body(error, instance, traceId).ToString(Formatting.None);
}
