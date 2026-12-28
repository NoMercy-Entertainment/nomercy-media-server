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

using System.Text.Json.Nodes;
using Json.Schema;

namespace NoMercy.Tests.Common.Contracts.Handshake;

/// <summary>The schema and the shared cases of the playback handshake, as every player repo holds them.</summary>
public static class HandshakeContract
{
    private const string SchemaFile = "handshake.schema.json";
    private const string CasesFile = "cases.json";

    private static readonly JsonSchema OfferSchema = ReadDefinition("offer");
    private static readonly JsonSchema CaseFileSchema = ReadDefinition("case_file");
    private static readonly JsonSchema StaleProblemSchema = ReadDefinition("stale_problem");

    public static JsonObject Cases { get; } = ReadResource(CasesFile);

    /// <returns>What is wrong with the offer by the contract. Empty when it is valid.</returns>
    public static List<string> FindOfferErrors(string offerJson) =>
        FindErrors(OfferSchema, JsonNode.Parse(offerJson));

    public static List<string> FindCaseFileErrors() => FindErrors(CaseFileSchema, Cases);

    /// <returns>What is wrong with the body of a refused choice. Empty when it is valid.</returns>
    public static List<string> FindStaleProblemErrors(string problemJson) =>
        FindErrors(StaleProblemSchema, JsonNode.Parse(problemJson));

    /// <returns>Every word the contract allows for this definition, for example reason_code.</returns>
    public static List<string> ReadWords(string name)
    {
        JsonNode definition =
            ReadResource(SchemaFile)["$defs"]?[name]
            ?? throw new InvalidOperationException($"{name} is not in {SchemaFile}.");
        if (definition["enum"] is JsonArray words)
            return [.. words.Select(word => $"{word}")];

        return
        [
            .. definition["anyOf"]!
                .AsArray()
                .SelectMany(part => ReadWords($"{part?["$ref"]}"["#/$defs/".Length..])),
        ];
    }

    private static List<string> FindErrors(JsonSchema schema, JsonNode? json)
    {
        EvaluationResults result = schema.Evaluate(
            json,
            new() { OutputFormat = OutputFormat.List }
        );
        if (result.IsValid)
            return [];

        return
        [
            $"not valid by {SchemaFile}",
            .. result
                .Details.Where(detail => detail.HasErrors)
                .SelectMany(detail =>
                    detail.Errors?.Select(error => $"{detail.InstanceLocation}: {error.Value}")
                    ?? []
                ),
        ];
    }

    private static JsonSchema ReadDefinition(string name)
    {
        JsonObject schema = ReadResource(SchemaFile);
        schema.Remove("$id");
        schema.Remove("anyOf");
        schema["$ref"] = $"#/$defs/{name}";
        return JsonSchema.FromText(schema.ToJsonString());
    }

    private static JsonObject ReadResource(string name)
    {
        using Stream stream =
            typeof(HandshakeContract).Assembly.GetManifestResourceStream(name)
            ?? throw new InvalidOperationException($"{name} is not in the test assembly.");
        return JsonNode.Parse(stream)?.AsObject()
            ?? throw new InvalidOperationException($"{name} is empty.");
    }
}
